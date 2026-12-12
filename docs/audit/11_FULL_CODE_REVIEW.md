# ContextMenuX 全量安全与兼容性代码审查报告（Swarm）

- **审查日期**：2026-12-12
- **审查范围**：当前工作区完整内容（只读审查，未修改任何生产代码、现有测试或配置，未提交或推送）
- **代码基线**：
  - `git rev-parse HEAD`：`f6b2b06c9f23ba519ad1460fa95b1b66e8a541c3`
  - `git status --short --branch`：`## master...origin/master [ahead 3]`，另有 **21 个已跟踪文件存在未提交改动**（见下表，全部已纳入本轮实读核查）
  - 源码盘点：`git ls-files -- '*.cs'` 共 **146 个**（`ContextMenuX/` 125、`ContextMenuX.ShellLauncher/` 2、`tools/` 19），`git ls-files --others --exclude-standard -- '*.cs'` 为 **0 个**；另含非 C# 项目/配置/清单/语言/字典/CI/脚本文件。
  - 验证回执参照：`.sandbox-test/validation-5b2bb677b36f/`（Debug/Release 实跑日志、SHA-256 清单与便携包归档，非本轮重跑；本轮仅执行只读盘点与 `rg` 反向搜索）。
- **审查组织（Swarm 4 节点并行只读审计 + 协调者抽核）**：
  - `reg-ops-auditor`：`ContextMenuX/Methods/`（23）+ `ContextMenuX/Common.Methods/` 核心持久化/注册表/路径（8）+ `docs/security/*.md`（7）
  - `shell-controls-auditor`：`ContextMenuX/Controls/Interfaces/`（16）+ `ContextMenuX/Controls/` 菜单/弹窗控件（34）
  - `ui-host-auditor`：入口/窗体/Properties（5）+ `ContextMenuX/Controls/` 其余控件（9）+ `ContextMenuX/Common.Controls/`（13）+ `ContextMenuX/Common.Methods/` 其余辅助（17）+ `ContextMenuX.ShellLauncher/`（2）
  - `qa-release-auditor`：`tools/MigrationSmoke/`（8）+ `tools/RegistrySafetySmoke/`（11）+ 非 C# 工程/CI/资源/文档/回执 + 全仓 `rg` 敏感 API 反向核查
- **总体结论**：**REQUEST CHANGES（先修复关键 P0/P1 缺陷后再进入实机验收）**。上轮 `09_SWARM_PROJECT_REVIEW` 的 6 项 Critical（Debug `EncodingType` 溢出、`SubItemsForm` 空悬停、`Updater` 远端覆盖停用、`SingleInstance` VBScript 移除、`DetailedEditList.MinValue` 与 `RuleItem` 构造隐式写、`DownloadDialog`）以及本轮未提交的 `ShellNew`/ShellEx/IE/OpenWith 删除保护均已落地；但全量审查仍发现 **6 项高影响 P0/数据完整性缺陷**（含配置目录迁移直删、历史恢复弹窗跳过状态检查、`ShellItem` 抹除 `CommandFlags` 与吞异常、删除二次取消却移出 UI、`EnhanceMenuPlan` `.bat`/`.cmd` 编码与只读覆写半成品、`Registry.GetValue` 丢失 `REG_EXPAND_SZ`）及多项中低危边界与测试缺口。

---

## 一、按影响排序的最优先修复项（Top Priority Remediation List）

| 优先级 | 编号 | 合并根因与问题摘要 | 核心影响文件 | 主要数据/安全后果 |
| --- | --- | --- | --- | --- |
| **P0-Critical** | **F-01** | `AppSettingBox.ChangeConfigDir` 使用无校验 `DirectoryEx.CopyTo` 后直接递归强删整个旧配置目录，且在调用无存在检查的 `SingleInstance.Restart()` 之前删盘 | `Controls/AppSettingBox.cs:245-247`<br>`Common.Methods/DirectoryEx.cs:5-24`<br>`Common.Methods/SingleInstance.cs:68` | 复制漏文件/重解析点或重启失败时，直接永久销毁旧 `ConfigDir`（包含 `Backup` 历史与 `Programs` 脚本） |
| **P0-Critical** | **F-02** | `ShellItem.ItemVisible.set` 吞没所有异常且误报 `AuthorityProtection`；`DeleteSomeValues()` 在 `CommandFlags` 含 bit `0x8`（如 `0x28`）或 `IsSubItem == true` 时仍整值删除 `CommandFlags`；`ShellSubMenuDialog` 把复合 `CommandFlags` 误判为分隔线 | `Controls/ShellItem.cs:185-245`<br>`Controls/ShellSubMenuDialog.cs:294-295,334`<br>`Controls/Interfaces/IChkVisibleItem.cs:24-25` | 抹除第三方/系统 `CommandFlags` 其他标志位；失败后残留半写入且复选框不回滚/不禁用；子菜单项被误认为分隔线 |
| **P0-Critical** | **F-03** | `RegistryHistoryDialog` 未校验 `info.State` 即启用 `restore`/`restoreOriginal`，且两类历史弹窗在 `Restore` 无操作返回 `null` 时仍提示“恢复完成” | `Controls/RegistryHistoryDialog.cs:109-112,166`<br>`Controls/FileHistoryDialog.cs:52` | 对 `Prepared`/`Failed`/`Unknown` 状态开放恢复按钮；`Move` 中途双份并存或未写入时误导用户已还原 |
| **P0-High** | **F-04** | 删除确认后的多处 TOCTOU 与 UI 假删除：`StoreShellItem.DeleteMe` 二次取消仍从列表移出；`ShellItem` 等 5 类项传 `expectedSource: null`；`UwpModeItem.RegPath` 动态计算退化为 `null`；`GuidBlockedItem` 未走 `ITsiDeleteItem` | `Controls/ShellStoreDialog.cs:181-186`<br>`Controls/Interfaces/ITsiDeleteItem.cs:38-73`<br>`Controls/UwpModeItem.cs:48`<br>`Controls/GuidBlockedItem.cs:92-102` | 取消删除却在 UI 消失；确认后同路径替换的新键/子项被连带删除；UWP 卸载后点右键菜单或删除直接 `NullReferenceException` |
| **P0-High** | **F-05** | `EnhanceMenuPlan.WriteScripts` 对 `.bat`/`.cmd` 使用 .NET 10 下等于 UTF-8 的 `Encoding.Default`（而非系统 ANSI 代码页），且 `File.WriteAllBytes` 遇只读/隐藏脚本中断导致多文件半覆写 | `Methods/EnhanceMenuPlan.cs:28-35,143` | 含中文路径的 `.bat`/`.cmd` 在 `cmd.exe` 下乱码失效；多脚本部分写入且准备阶段按设计不自动回滚 |
| **P0-High** | **F-06** | `ShellItem`、`OpenWithItem`、`IEItem`、`ShellNewItem`、`RuleItem`、`ITsiShortcutCommandItem`、`ShellExecuteDialog` 大量使用展开环境变量的 `Registry.GetValue` / `ExpandEnvironmentVariables` 且写回 `checkExpected: false` | `Controls/ShellItem.cs:290,312`<br>`Controls/RuleItem.cs:361-364`<br>`Controls/Interfaces/ITsiShortcutCommandItem.cs:46-48`<br>`Controls/ShellExecuteDialog.cs:35-39` | 编辑/保存时静默将 `REG_EXPAND_SZ` 展平降级为 `REG_SZ` 并覆盖打开弹窗期间的外部修改 |
| **P1-High** | **F-07** | `ShellNewList.SaveOrder` 加锁失败时跳过更新 `loadedOrder` 造成死锁；`ShellNewItem.ItemText` 先删 `MenuText` 再写 `FriendlyTypeName` 无补偿；`ShellSubMenuDialog` 先改 UI/列表再无保护写注册表 | `Controls/ShellNewList.cs:162-167`<br>`Controls/ShellNewItem.cs:156-161,337-349`<br>`Controls/ShellSubMenuDialog.cs:115-186,385-396` | 加锁失败后再次保存必定因旧期望值冲突失败；`DefaultOpenMode` 为空或双源时删掉 `MenuText` 后半成品 |
| **P1-High** | **F-08** | `ContextMenuX.ShellLauncher` 在 `%*` 末尾空格被裁剪时残留字面 `"%*"`、`ShellExecuteW` 前未展开环境变量、`Restart` 驱动器根目录/TOCTOU/无超时等待；`ShellList` 空 `GetOpenMode` 拼出 `HKEY_CLASSES_ROOT\` 与 `CommandStorePath` 未判空 | `ContextMenuX.ShellLauncher/ShellCommand.cs:62-63`<br>`ContextMenuX.ShellLauncher/Program.cs:38-41,62,70-71`<br>`Controls/ShellList.cs:169,383,432-446` | 新版右键命令执行失败或传参字面 `"%*"`；未关联扩展名或缺失 `CommandStore` 时 UI 加载/增强菜单直接异常 |

---

## 二、已确认缺陷详述（合并同根因，含复现条件与修复方向）

### [F-01] `AppSettingBox.ChangeConfigDir` 无校验迁移后直接递归删除旧配置目录（P0-Critical）
- **位置**：`ContextMenuX/Controls/AppSettingBox.cs:235-249`、`ContextMenuX/Common.Methods/DirectoryEx.cs:5-24`、`ContextMenuX/Common.Methods/SingleInstance.cs:68`
- **可达调用链**：设置页 `cmbConfigDir.SelectionChangeCommitted` → `ChangeConfigDir()` → `DirectoryEx.CopyTo(AppConfig.ConfigDir, newPath)` → `Directory.Delete(AppConfig.ConfigDir, true)` → `SingleInstance.Restart()`。
- **必要条件**：用户在程序设置中切换“配置文件保存路径”（旁置目录 ↔ `%AppData%\ContextMenuX\Config`），目标路径权限受限（如非可写安装目录）、存在重解析点、旧目录内文件被占用（如 `Updater` 正写语言包），或同目录下 `ContextMenuX.ShellLauncher.exe` 缺失。
- **代码证明与预期 vs 实际**：
  - 预期：迁移应校验无重解析点、目标可写、全部文件完整落盘、旧目录可保留备份或可安全回滚，且确认重启可执行后再清理。
  - 实际：`DirectoryEx.CopyTo` 直接 `Directory.CreateDirectory` + `File.Copy(..., true)`，无重解析点检查、无字节/SHA-256 校验、不保留属性；紧接着第 246 行无条件 `Directory.Delete(AppConfig.ConfigDir, true)` 递归强删包含 `Backup\RegistryOperations`、`Backup\FileOperations`、`Programs`、`Dictionaries\User` 与 `Config.ini` 的整个目录。若 `CopyTo` 静默异常/不完整或 `Delete` 部分删除后报错，或 `SingleInstance.Restart()` 在第 68 行因缺少启动器抛 `Win32Exception`，用户历史与配置直接受损且 `cmbConfigDir.SelectedIndex` 未回退。
- **影响数据与可恢复性**：整个配置与操作历史备份目录（**一旦被 `Directory.Delete(..., true)` 删除即不可通过内置历史恢复**）。
- **已有测试遗漏**：`DirectorySmoke` 与 `NavigationSmoke` 均未测试 `AppSettingBox.ChangeConfigDir`。
- **最小修复方向**：接入受边界/重解析点/哈希校验保护的目录迁移流程；先检查目标可写与非嵌套及 `ShellLauncher` 存在性，在确认目标文件完整核对前禁止删旧目录，加 `try/catch` 并在失败时回退下拉框索引（或保留旧目录副本提示用户手动清理）。
- **建议回归用例**：模拟只读目标目录、源目录含符号链接/占用文件、缺失 `ShellLauncher.exe` 切换配置目录，断言旧 `ConfigDir` 及内部 `Backup` 完好且 UI 索引回退。

### [F-02] `ShellItem` 吞异常并抹除 `CommandFlags` 其他位，及 `ShellSubMenuDialog` 复合位误判（P0-Critical）
- **位置**：`ContextMenuX/Controls/ShellItem.cs:180-245`、`ContextMenuX/Controls/ShellSubMenuDialog.cs:294-295,334`、`ContextMenuX/Controls/Interfaces/IChkVisibleItem.cs:19-38`
- **可达调用链**：`VisibleCheckBox.CheckChanged` → `ShellItem.ItemVisible = value` → `DeleteSomeValues()` / `RegistryEx.SetValue`；子菜单弹窗 `PrivateMultiItemsList.LoadItems()`。
- **必要条件**：(a) 普通项或子项 `CommandFlags` 为含 bit `0x8` 与其他标志位的 DWORD（如 `0x28`、`0x18`）；(b) `HideBasedOnVelocityId` 为非 `0x639bc8` 值；(c) 写/删多个值时发生 HKCR 双源冲突或权限异常。
- **代码证明与预期 vs 实际**：
  - `ShellItem.cs:191, 203` 使用 `Convert.ToInt32(...) % 16 >= 8`；`212` 行启用时调用 `DeleteSomeValues()` 未检查 `if(!IsSubItem)`，导致子菜单项的分割线 `CommandFlags` 也被删除（违背 190 行注释）；第 `205` 行命中即 `RegistryEx.DeleteValue(RegPath, "CommandFlags")`，直接抹除 `0x28` 中的 `0x20` 等无关位；第 `238` 行当 `ShowAsDisabledIfHidden == true` 时先写 `LegacyDisable`/`ProgrammaticAccessOnly` 再立刻 `DeleteSomeValues()` 删掉。
  - `ShellItem.cs:197-244` 的 `try { ... } catch` 吞掉所有异常并弹窗 `AuthorityProtection`，既掩盖双源冲突/格式异常，又使 `IChkVisibleItem.cs:24-25` 无法回滚复选框状态。
  - `ShellSubMenuDialog.cs:294-295` 同样用 `% 16 >= 8` 将 `0x28` 等复合子菜单项误加载为 `SeparatorItem`。
- **影响数据与可恢复性**：破坏原 `CommandFlags` 高位、非默认 `HideBasedOnVelocityId` 与部分写入残留；单值快照保留旧值，可在历史恢复中逐条还原。
- **已有测试遗漏**：`LegacyMenuSafetySmoke` 与 `ClassesViewSmoke` 未测 `CommandFlags = 0x28` 往返、子项启用、及异常时 `VisibleCheckBox` 回滚状态。
- **最小修复方向**：用 `(flags & 0x8) != 0` 替代 `% 16 >= 8`；`DeleteSomeValues` 仅在 `!IsSubItem` 时操作 `CommandFlags` 且保留非 `0x8` 比特位（写回 `flags & ~0x8`）；移除 `ItemVisible.set` 中吞异常的 `catch` 让 `VisibleCheckBox` 统一处理（或包装后重抛）；非整型 `CommandFlags` 安全解析。
- **建议回归用例**：构造 `CommandFlags=0x28` 普通项与子项分别执行禁用→启用往返，验证无关位 `0x20` 与子项分隔线位保持不变；注入异常验证 `VisibleCheckBox` 恢复原勾选态并禁用。

### [F-03] `RegistryHistoryDialog` 未按快照状态禁用恢复按钮与无操作误报（P0-Critical）
- **位置**：`ContextMenuX/Controls/RegistryHistoryDialog.cs:106-112,166`、`ContextMenuX/Controls/FileHistoryDialog.cs:52`
- **可达调用链**：设置页“操作历史 / 恢复…” → `RegistryHistoryDialog.SelectEntry()` → 点击 `restore` / `restoreOriginal` → `Restore(original)`。
- **必要条件**：历史列表中存在 `Prepared`、`DestinationVerified`、`Failed` 或 `Unknown` 状态的注册表快照。
- **代码证明与预期 vs 实际**：
  - 预期：参照 `FileHistoryDialog.cs:102`，仅允许安全已完成或明确可验证的记录触发对应恢复按钮，并在 `Restore` 返回 `null`（当前已处于还原后状态）时提示“无需写入/已匹配”，失败时刷新列表。
  - 实际：`RegistryHistoryDialog.cs:109` 仅检查 `info != null && (info.SnapshotKind != "Value" || info.HasOriginalValue)`；`111-112` 行对非 `CreatedTree` 项仅检查 `SnapshotKind == "Value" || Operation == "Move" || Operation == "Delete"`，**完全忽略 `info.State`**。对未写入的 `Prepared` 单值记录点原位恢复，`RestoreValue` 因当前值等于 `Before` 返回 `null`，而第 `166` 行仍向用户弹出“数据恢复完成”；对 `DestinationVerified` 的半完成 `Move` 开放恢复到新位置可能导致两份菜单并存。此外两处历史弹窗恢复异常后未刷新列表显示新增 `Failed` 记录。
- **影响数据与可恢复性**：操作状态误判与用户误导；底层 `RegistryTreeOperations` 仍校验目标不存在/当前值匹配，一般不覆盖新修改，但异常中间态缺乏 UI 阻断。
- **已有测试遗漏**：`HistorySmoke.cs` 仅测试加载与只读不改写，未断言 `Prepared`/`Failed`/`Unknown` 状态下的按钮禁用与 `null` 返回提示。
- **最小修复方向**：在 `SelectEntry` 中对 `Prepared`、`DestinationVerified`、`Unknown` 禁用 `restoreOriginal`（`Failed` 仅在明确允许的安全分支开放，如单值有 `AfterValue` 可校验），并在 `Restore` 返回 `null` 时给出准确提示；`catch` 块同步 `ReloadHistory()`。
- **建议回归用例**：分别构造 `Prepared`、`DestinationVerified`、`Failed`、`Completed` 快照加载 `RegistryHistoryDialog`，断言各按钮 `Enabled` 状态及幂等返回文案。

### [F-04] 删除确认后 TOCTOU、`StoreShellItem` 二次取消假删除及 `UwpModeItem` 动态路径（P0-High）
- **位置**：`ContextMenuX/Controls/ShellStoreDialog.cs:181-186`、`ContextMenuX/Controls/Interfaces/ITsiDeleteItem.cs:38-73`、`ContextMenuX/Controls/UwpModeItem.cs:48`、`ContextMenuX/Methods/UwpHelper.cs:13-35`、`ContextMenuX/Controls/GuidBlockedItem.cs:92-102`、`ContextMenuX/Methods/ShellExtensionOperations.cs:66-72`
- **可达调用链**：
  1. `CommandStore` 右键“删除” → `DeleteMeMenuItem` 首次确认并导出 `.reg` → `StoreShellItem.DeleteMe()` 二次确认 `ConfirmDeleteReferenced` 点 **No** → `return` 返回到 `ITsiDeleteItem.cs:70` → 仍执行 `list.Controls.Remove(listItem); listItem.Dispose();`。
  2. `ShellItem`/`IEItem`/`OpenWithItem`/`ShellNewItem`/`UwpModeItem` 删除时均调用 `RegistryEx.DeleteKeyTree(RegPath, true)`（`expectedSource: null`）；`ITsiDeleteItem` 导出 `.reg` 与 `DeleteChecked` 各自读取逻辑/物理路径，中间窗口若外部替换了键内容或新增子项，会被直接快照并连带删除。
  3. `ShellExItem` 若以 GUID 命名键名，外部篡改/清空默认值后添加子项，`MatchesHandler`（`ShellExtensionOperations.cs:70`）回退 `GuidEx.TryParse(name, out guid)` 仍判为匹配并删掉新子树。
  4. `UwpModeItem.RegPath` 每次实时调用 `UwpHelper.GetRegPath(UwpName, Guid)`（且 `StartsWith(uwpName)` 无下划线边界），包卸载后返回 `null`，导致弹出右键菜单时 `ITsiRegPathItem`/`ITsiRegExportItem` 立即 `NullReferenceException`；`GuidBlockedItem` 未走 `ITsiDeleteItem` 确认路径即删双处值。
- **影响数据与可恢复性**：`StoreShellItem` 误移除 UI 列表且留多余 `.reg`；TOCTOU 窗口下误删新替换键（虽有 `.registry.json` 快照，但与 `.reg` 不一致且无自动恢复）；UWP 右键菜单崩溃。
- **已有测试遗漏**：`LegacyMenuSafetySmoke`/`ShellExtensionSmoke` 未测 `StoreShellItem` 二次取消、内容同路径替换、GUID 项名默认值被改坏及 UWP 卸载后菜单打开。
- **最小修复方向**：`StoreShellItem` 实现 `ICancelableDeleteItem` 在取消时返回 `false`；`ShellItem` 等加载时捕获内容/文本摘要并传 `expectedSource` 给 `DeleteChecked`；`ITsiDeleteItem` 非注册表分支补齐控件在位复核；`UwpModeItem` 构造时固定 `RegPath`（且 `UwpHelper` 匹配 `uwpName + "_"`）并在菜单 Opening 时判空；`MatchesHandler` 对原通过默认值定位的扩展不允许回退键名绕过。
- **建议回归用例**：`StoreShellItem` 首次 Yes + 二次 No 验证控件保留；同路径替换内容后调用删除确认拒绝；UWP 卸载夹具验证打开菜单不崩溃。

### [F-05] `EnhanceMenuPlan.WriteScripts` `.bat`/`.cmd` UTF-8 错码与只读脚本覆写半失败（P0-High）
- **位置**：`ContextMenuX/Methods/EnhanceMenuPlan.cs:28-35,143`（对比 `Common.Methods/EncodingType.cs:42-43` 与 `docs/security/ENHANCE_MENU_OPERATIONS.md:9`）
- **可达调用链**：`EnhanceShellItem.ItemVisible = true` → `EnhanceMenuPlan.Create` → `CreateTree(..., WriteScripts, ...)` → `File.WriteAllBytes(file.Key, file.Value)`。
- **必要条件**：(a) 脚本为 `.bat`/`.cmd` 且含中文路径或非 ASCII 字符；(b) `ProgramsDir` 中目标脚本已存在且具有 `ReadOnly`/`Hidden` 属性（或 `ProgramsDir` 已被外部移除）。
- **代码证明与预期 vs 实际**：
  - 文档 `ENHANCE_MENU_OPERATIONS.md:9` 与代码假设 `Encoding.Default` 为 Windows ANSI 代码页；但 **.NET 10 下 `Encoding.Default` 恒为无 BOM UTF-8**（项目在 `EncodingType.cs:42-43` 已通过 `CodePagesEncodingProvider.Instance.GetEncoding(0)` 规避）。第 `143` 行写出的中文 `.bat`/`.cmd` 在 `cmd.exe` 默认代码页下乱码/找不到路径。
  - `WriteScripts` 未调用 `Directory.CreateDirectory(AppConfig.ProgramsDir)`，且 `File.WriteAllBytes` 遇到 `ReadOnly`/`Hidden` 目标直接抛 `UnauthorizedAccessException`；当计划含多脚本时，先写入的脚本已覆盖原文件，而按设计文件准备阶段失败不自动回滚，留下半覆盖状态。
- **影响数据与可恢复性**：多脚本覆盖半成品（可从 `GuardedFiles` 文件历史提取或恢复）；`.bat`/`.cmd` 功能失效。
- **已有测试遗漏**：`EnhanceScriptSmoke`/`EnhanceTreeSmoke` 未测只读目标脚本覆盖及中文字符 `.bat`/`.cmd` 字节编码。
- **最小修复方向**：`.bat`/`.cmd` 显式使用 `CodePagesEncodingProvider.Instance.GetEncoding(0)`（不可无损编码时明确报错）；写脚本前创建目录、预检只读/隐藏属性或走原子替换并保证同批可写性。
- **建议回归用例**：生成含中文回显与路径的 `.bat` 断言字节符合系统 ANSI 代码页（GBK/CP936 等）；预设目标脚本为 `ReadOnly` 运行多脚本 `EnhanceMenuPlan` 断言安全处理或全批拒写。

### [F-06] 单值编辑广泛展开 `REG_EXPAND_SZ` 且跳过写前基线校验（P0-High）
- **位置**：`ContextMenuX/Controls/ShellItem.cs:290,312`、`OpenWithItem.cs:70`、`IEItem.cs:70`、`ShellNewItem.cs:168,170,227`、`RuleItem.cs:361-364`、`ITsiShortcutCommandItem.cs:46-48`、`ShellExecuteDialog.cs:35-39`
- **可达调用链**：打开项属性/命令/图标编辑器读取值 → 修改保存 → `RegistryEx.SetValue`（`checkExpected: false`）或 `ShellLink.Save`。
- **必要条件**：原值为 `REG_EXPAND_SZ`（如 `%SystemRoot%\System32\...`）或包含环境变量，或编辑弹窗打开期间外部修改了注册表值。
- **代码证明与预期 vs 实际**：
  - 与已完成保护的 `ShellNewItem.TryReadInitialText/SaveInitialText`（使用 `DoNotExpandEnvironmentNames` + `checkExpected: true`）不同，上述大量调用点直接调用 `Microsoft.Win32.Registry.GetValue`（默认展开环境变量）或 `Environment.ExpandEnvironmentVariables`，并以 `RegistryValueKind.Unknown`（写回 `REG_SZ`）覆写，且 `checkExpected: false` 不核对弹窗打开时的初值。
  - 另：`RuleItem.VisibleRegRuleItem`（`RuleItem.cs:132-140`）用 `.ToString()` 比较 `REG_BINARY`（两侧均为 `"system.byte[]"` 致 `DetailedEditDic.xml:49` `Explorer\Link` 恒判启用），且多规则项（HKLM+HKCU）修改无第二处失败回滚；`RuleItem` 数值/文本写操作均无 `try/catch`，非整型值 `Convert.ToInt32` 在 `DetailedEditList.cs:232` 被静默吞掉导致整行消失。
- **影响数据与可恢复性**：`REG_EXPAND_SZ` 类型与可移植变量路径永久丢失；外部编辑被静默覆盖；单值历史保留 `Before` 快照可手动恢复。
- **已有测试遗漏**：`ValueSafetySmoke` 测试了底层 `RegistryValueOperations`，但未通过 `ShellItem`/`RuleItem`/`CommandEditorDialog`/`ShellExecuteDialog` UI 调用链验证 `REG_EXPAND_SZ` 与 `REG_BINARY` 规则。
- **最小修复方向**：统一提供不展开环境变量的 `RegistryEx.GetValueRaw`/`GetValueAndKind` 供控件层读取，写回保留原 `RegistryValueKind`（可选支持传入打开时基线）；`VisibleRegRuleItem` 使用字节序列比较处理 `Binary`；`RuleItem` 编辑器补齐 `try/catch` 与 `int.TryParse`。
- **建议回归用例**：向测试键写入 `REG_EXPAND_SZ` 值 `%SystemRoot%\notepad.exe`，经 `ShellItem.ItemCommand`/`RuleItem` 往返保存后验证类型仍为 `ExpandString` 且未展开；验证 `VisibleRegRuleItem` 对不同 `REG_BINARY` 字节的启用状态判断。

### [F-07] 排序/文本多步非原子写入与异常状态失步（P1-High）
- **位置**：`ContextMenuX/Controls/ShellNewList.cs:162-167,184-254`、`ShellNewItem.cs:156-161,337-349`、`ShellSubMenuDialog.cs:115-186,385-396,442`、`ITsiIconItem.cs:32-39`、`WinXItem.cs:46-55,178-192`、`SendToItem.cs:145-169`
- **关键缺陷归并**：
  1. `ShellNewList.SaveOrder`（`164-166`）：`ShellNewSorting.Save` 先写 `"Classes"` 再加锁，若加锁抛 `"顺序已保存，但未能加锁"`，`loadedOrder = order` 不执行，内存基线仍为旧值，此后每次保存都必因预期旧值不匹配失败。
  2. `ShellNewList.AddNewItem`：20s 异步下载期间 UI 未禁用；`CreateShellNew` 后写 `FriendlyTypeName` 与 `SaveSorting()` 分步且无补偿。
  3. `ShellNewItem.ItemText.set`（`156-161`）：先删 `MenuText` 再写 `DefaultOpenModePath\FriendlyTypeName`，当 `DefaultOpenMode` 为空（退化为 `HKEY_CLASSES_ROOT\` 根键）或双源存在时，第二步抛异常而 `MenuText` 已被删除。
  4. `ShellSubMenuDialog`：`PulicMultiItemsList` 先改 UI/`SubKeyNames` 并 `Dispose()` 再无 `try/catch` 调用 `SaveSorting()`；`PrivateMultiItemsList.MoveItem`（385-396）三步 `MoveTo` 失败后仅回退 UI 顺序并在注册表遗留 `tempPath`。
  5. `ITsiIconItem.cs:32-39`、`ShellItem.UseShieldIcon`、`SendToItem.IconLocation`、`WinXItem.ItemText` 均在持久化成功前先篡改控件内存字段且部分缺少 `try/catch`；`SendToItem` 非快捷方式修改图标直接写全局 `HKCR\{guid}\DefaultIcon`。
  6. `WinXItem.ChangeGroup` 移动项到不可排序组后未刷新目标组排序按钮可见性，后续点击可能因非 `01 - ` 前缀在 `Substring` 处越界；`WinXList.AddNewItem` 复制只读 `.lnk` 会导致后续写入失败。
- **最小修复方向**：持久化先于内存缓存与 UI 状态更新；`ShellNewList.SaveOrder` 区分部分成功并更新 `loadedOrder`；`ShellNewItem.ItemText` 预校验目标或补偿 `MenuText`；`WinXItem.ChangeGroup` 刷新目标组排序可见性；`WinXList` 复制后清除目标文件 `ReadOnly` 属性。

### [F-08] `ShellLauncher`、`ShellList` 与命令编辑器边界失效（P1-High）
- **位置**：`ContextMenuX.ShellLauncher/ShellCommand.cs:62-63`、`ContextMenuX.ShellLauncher/Program.cs:38-41,62,70-71`、`ContextMenuX/Controls/ShellList.cs:169,324,383,432-446,518-534`、`ContextMenuX/Controls/CommandEditorDialog.cs:80-81,123`、`ContextMenuX/Controls/ShellExecuteDialog.cs:35-41`、`ContextMenuX/Methods/ShellCommandMigration.cs:16-17`
- **关键缺陷归并**：
  1. `ShellCommand.Expand`（`62-63`）：`commandLine.IndexOf(" |*| ", Ordinal)` 在参数为空且 Windows/调用方裁剪末尾空格形成 `" |*|"` 时匹配失败，将字面 `"%*"` 传给目标程序。
  2. `ShellLauncher/Program.cs`（`38-41`）：`ShellExecuteW` 之前未调用 `Environment.ExpandEnvironmentVariables`；`Restart`（`62,70-71`）对驱动器根目录 `TrimEnd('\\')` 与 `Path.GetDirectoryName` 末尾斜杠不匹配、存在 `HasExited`/`StartTime` TOCTOU、`WaitForExit()` 无超时且父进程 `SingleInstance.Restart` 未处理缺少启动器异常。
  3. `ShellList.cs`：`GetOpenModePath`（169）在关联为 `null` 时返回 `"HKEY_CLASSES_ROOT\\"`；`LoadStoreItems`（383）及 `ShellStoreDialog.LoadItems`（119）未判 `shellKey == null` 空引用；`LoadShellExItems`（324）大小写敏感去重且同名启用/禁用共存时遮蔽禁用项（`IEList:34`、`ShellNewList:110-120` 类似）；`btnEnhanceMenu`（432-446）在场景键不存在时未捕获 `ExportRegistry` 异常并泄漏 2 个临时文件；`DragDrop` 缺失组键时新建成功但 UI 不展示。
  4. `CommandEditorDialog`/`ShellExecuteDialog`/`ShellCommandMigration`：`Browse` 在异常命令下丢弃原参数；含 `%V`/`%1` 工作目录误报不存在；`ShellExecuteDialog` 展平环境变量并把工作目录锁死在 exe 所在目录（如 `System32`）；`TryReadLegacy` 使用大小写敏感 `Ordinal` 漏匹配 `CreateObject` 等混合写旧命令。

### [F-09] 中/低危缺陷汇总（跨模块全仓清点）

| 编号 | 级别 | 位置 | 缺陷描述与最小修复方向 |
| --- | --- | --- | --- |
| **F-09a** | **中** | `Methods/WinXHasher.cs:221-223` | `GetGeneralizePath` 用 `OrdinalIgnoreCase` 匹配前缀后执行区分大小写的 `string.Replace`，导致小写系统路径（如 `c:\windows\system32\cmd.exe`）无法映射 KnownFolder GUID 而算出错误 WinX 哈希。改为 `kv.Value + filePath.Substring(dirPath.Length)`。 |
| **F-09b** | **中** | `Methods/AppConfig.cs:100-113,128` | `LoadLanguage` 找不到语言包时写属性 `Language = ""` 触发首次只读启动即写 `Config.ini`；`CreateDirectory` 退出清理由外到内无法删除空父目录。改为仅改私有字段、清理表逆序注册。 |
| **F-09c** | **中** | `Common.Methods/IniFileStorage.cs:39-51,150-157` | 未检查父目录 `ReparsePoint`，悬空符号链接误判为不存在；新建 `desktop.ini` 未设 `Hidden\|System` 属性。补齐父链重解析点检查。 |
| **F-09d** | **中** | `Methods/RegistryTreeOperations.cs:76-96` | `Move` 等价路径（如 `HKCR\foo` 与 `HKCU\Software\Classes\foo`）在解析物理路径后未判同址无操作，落入 `RejectOverlap` 误报异常。在 `96` 行前判 `move && physicalSource == physicalDestination` 返回 `null`。 |
| **F-09e** | **中** | `Common.Methods/ExternalProgram.cs:142-160` | `ShowOpenWithDialog` 异步启动 `openas` 后立刻 `File.Delete(tempPath)` 竞争删除且未校验扩展名字符与清理异常路径；`JumpRegEdit`/`JumpExplorer` 亦有进程退出异常与目录尾斜杠问题。 |
| **F-09f** | **中** | `Controls/DictionariesBox.cs:117-134`<br>`Controls/SwitchDicList.cs:24-35`<br>`Controls/ExplorerRestarter.cs:22-38`<br>`Common.Controls/MyMainForm.cs:81-113` | `DictionariesBox` `BeginInvoke` 快速触发致文本重复追加/已销毁异常；`SwitchDicList` 在 `SubItemsForm` 内同步自毁正在派发事件的下拉项；`ExplorerRestarter` 最大化时篡改 `Parent.Height`；`MyMainForm` 拖拽/缩放移除 `MainBody` 丢焦点（且 `ControlExtension.CanMoveForm:25` 未判 `FindForm()` 空）。 |
| **F-09g** | **中** | `Controls/LanguagesBox.cs:32,161-167,427,478`<br>`Controls/AppSettingBox.cs:81-90`<br>`MainForm.cs:570,585-593` | `LanguagesBox` 与 `MainForm` 含 `async void` 未兜底非网络异常；译者为空时 `top` 不推进导致 `lblLanguage` 重叠；`TranslateForm` 空节 `SelectedIndex = 0` 崩溃；`AppSettingBox` 复选框缺少 `try/catch`；`CloseMainForm` `RestartExplorer` 异常跳过保存窗体尺寸。 |
| **F-09h** | **中** | `Common.Methods/SingleInstance.cs:21-54`<br>`Common.Methods/ShellLink.cs:113,134,163,177` | `IsRunning` 未过滤 `SessionId`，提权态下跨用户会话误拦截同路径启动；`ShellLink` 使用固定 `MAX_PATH = 260` 截断长路径且构造加载失败依赖终结器释放 COM。 |
| **F-09i** | **中** | `Common.Methods/TextBoxExtension.cs:29,40`<br>`Common.Methods/FormExtension.cs:40`<br>`Controls/Interfaces/ITsiRegExportItem.cs:31`<br>`Controls/FileExtensionDialog.cs:12`<br>`Controls/Interfaces/ITsiGuidItem.cs:77` | `SetAutoShowScroll` 位或 `\|` 写错致 `ScrollBars.Both` 失效；`AddEscapeButton` 在 `FormClosing` 覆写 `DialogResult`；`RegExportMenuItem` 未对 `item.Text` 过滤非法路径字符；`FileExtensionDialog.Extension` 取消时空引用；`AddGuidDic` 无异常捕获且校验失败丢编辑态。 |
| **F-09j** | **中** | `tools/CleanMachineTest/GuestSmoke.ps1:82`<br>`Properties/Resources/Texts/AppLanguageDic.ini:290`<br>`languages/*.ini` & `.github/workflows/windows-validation.yml`<br>`tools/MigrationSmoke/NavigationSmoke.cs:374,479` | `GuestSmoke.ps1` 要求 ZIP 内含 `SHA256SUMS.txt`（实际在包外 `portable-sha256.csv`）；`AppLanguageDic.ini:290` 写“目标平台为 Windows 11 x64”与 README 矛盾；`languages/zh-CN.ini`/`en-US.ini` 仍写 Win7/Vista/32 位；CI 与 `Invoke-Validation.ps1` 未设 `CONTEXTMENUX_NAV_TIMINGS` 跳过 `Show()`/延迟菜单/句柄循环且不测发布；`NavigationSmoke` 无焦点时放宽 `editor.ContainsFocus` 且缺行静默跳过。 |
| **F-09k** | **低** | `Methods/ShellNewSorting.cs:125-131`、`RegistryValueOperations.cs:239`、`RegistryTreeOperations.cs:346,455`、`FileOperations.cs:194-198`、`Updater.cs:28,54`、`GuidInfo.cs:211-214`、`RegistryEx.cs:125`、`Common.Controls` 多处资源释放、`Common.Methods/ResourceIcon.cs:194` & `ResourceString.cs:24` | `ShellNewSorting.ReadState` 只查 `Everyone` Deny ACE；`ValidateBackup` v1 早退；`Tree.Children` 大小写敏感；`FileOperations.WriteChecked` 写 `.result.json` 与 `.sha256` 非联合原子；`Updater` 请求前即改检查时间且无 `.ini` 静默；`GuidInfo` 纯数字图标索引抛 `ArgumentOutOfRangeException`；`ReadOnlyTextBox`/`InputDialog`/`LanguagesBox`/`AppSettingBox`/`DictionariesBox` 泄漏 `Font`/`Icon`/`ToolTip`/`ContextMenuStrip`；未限定路径的 `"imageres.dll"`；`ResourceString` ≥1024 字符被截断；`Update.ini`/`App.config`/上游 URL 遗留。 |

---

## 三、交接清单逐项判定表（P0-01 ~ P2-01）

| 编号 | 判定结论 | 核心证据与说明 |
| --- | --- | --- |
| **P0-01** | **确认缺陷** | 见 **[F-02]**：`ShellItem.cs:185-245` `DeleteSomeValues` 整值删 `CommandFlags`、子菜单未跳过、吞异常绕过 `VisibleCheckBox` 回滚；`ShellSubMenuDialog.cs:294-295,334` 误判复合位为分隔线并先改 UI 再写。 |
| **P0-02** | **已有保护 + 确认缺陷** | **已有保护**：`ITsiDeleteItem.cs:40-53` 显示物理/逻辑路径并在导出后复核控件归属与 `RegPath`；`ShellExItem` 通过 `DeleteHandler` 校验 GUID；`DeleteChecked` 写前重检 `SameSnapshot`。**确认缺陷**：见 **[F-04]**（`StoreShellItem` 二次取消仍移出 UI；5 类普通项传 `expectedSource: null`；`UwpModeItem.RegPath` 卸载后为 `null`；非注册表分支缺控件归属复核）。 |
| **P0-03** | **已有保护 + 确认缺陷 + 设计限制** | **已有保护**：`RegistryTreeOperations` 与 `CreateTree` 严格划分 `Registry64`/`32`、禁用 `HKU`/`HKCC`、拒绝 `HKCR` 双源模糊修改并验证父子重叠。**确认缺陷**：`HKCR↔HKCU` 等价 `Move` 误报重叠异常（[F-09d]）；`RegistryEx.cs:125` 无斜杠小写根大小写敏感；`Transfer` `allowExistingEmpty` 并发删除 NRE。**设计限制**：`ResolveValuePath` 遇 HKCR 双源父键拒绝新建/改值；`CreateNew` 自动建出的空父键不在撤销范围。 |
| **P0-04** | **已有保护 + 确认缺陷 + 设计限制** | **已有保护**：`RegistryValueOperations.ChangeValue` 与 `ShellNewItem.SaveInitialText` 使用 `DoNotExpandEnvironmentNames`、JSON 往返/SDDL/写前后验证；不支持类型直接拒写。**确认缺陷**：见 **[F-06]**（UI 普遍调用展开环境变量的 `Registry.GetValue` 且写回 `REG_SZ`；`VisibleRegRuleItem` `REG_BINARY` `.ToString()` 失真；`ShellNewItem.ItemText` 两步无补偿）。**设计限制**：常规 `RegistryEx.SetValue` 不带 UI 加载基线（`checkExpected: false`）。 |
| **P0-05** | **已有保护 + 确认缺陷** | **已有保护**：`RegistryTreeOperations`/`FileOperations` 快照写前回读比对 + `.sha256`、`CreateNew` 禁覆盖、`UndoCreation` 严格 `SameSnapshot`、`FileHistoryDialog` 明确限制失败记录与 ACL 提示。**确认缺陷**：见 **[F-03]**（`RegistryHistoryDialog` 未按 `State` 禁用按钮及无写入仍报完成）；`ValidateBackup` v1 早退、`Tree.Children` 大小写敏感、`FileOperations.WriteChecked` `.result.json` 与 `.sha256` 非联合原子。 |
| **P0-06** | **已有保护 + 确认缺陷** | **已有保护**：`ShellNewSorting` 二进制保真 DACL、带标记锁识别、写前 SDDL 并发校验、`finally` 恢复锁、`MergeOrder` 保留不可见扩展名、坏类型拒绝覆盖。**确认缺陷**：`ShellNewList.SaveOrder`（[F-07]）加锁失败未同步 `loadedOrder` 致后续保存必冲突；`ReadState`（[F-09k]）仅过滤 `Everyone` Deny ACE。 |
| **P0-07** | **已有保护 + 确认缺陷** | **已有保护**：`CreateShellNew`、`SetExtensionBlocked`、`EnhanceMenuPlan`、`SetShellExtensionVisible` 均避免盲目回滚、保留独立快照及关联回执。**确认缺陷**：见 **[F-05]**（`EnhanceMenuPlan` 只读脚本半覆盖与 UTF-8 编码错误）、**[F-07]**（`AddNewItem` 多步不原子、`ShellNewItem.ItemText` 与 `MoveWithSeparator` 先改后存、`WinXItem.ChangeGroup` 与 `SendToItem` 异常）。 |
| **P0-08** | **已有保护 + 确认缺陷 + 设计限制** | **已有保护**：`App.manifest` (`requireAdministrator`) 与 `ShellLauncher` (`asInvoker`) 分离；`EnhanceMenusItem` 明确提示用户规则与脚本路径。**确认缺陷**：见 **[F-01]**（`AppSettingBox.ChangeConfigDir` 直删旧目录）、**[F-09b]**（`AppConfig` 无语言包首次启动写 `Config.ini`、退出清理顺序错）、`SingleInstance.Restart` 未判缺少启动器。**设计限制**：未对配置目录/字典做强制发布者签名或所有者 ACL 检查。 |
| **P0-09** | **已有保护 + 确认缺陷 + 设计限制** | **已有保护**：`FileOperations`/`DirectoryOperations`/`IniFileStorage` 均有重解析点/ADS/UNC/路径长度/大小上限、原子替换、`DesktopIni` 与 `WinX`/`SendTo` 接入 `GuardedFiles`。**确认缺陷**：[F-01] `DirectoryEx.CopyTo` + `Directory.Delete(..., true)`；[F-09c] `IniFileStorage` 缺父目录重解析点检查与 `desktop.ini` `Hidden\|System`；[F-09e] `ShowOpenWithDialog` 立刻删临时文件；`DictionariesBox`/`LanguagesBox` 另存直接 `File.WriteAllText`。 |
| **P1-01** | **确认缺陷 + 已有保护** | 见 **[F-04]/[F-08]**：`ShellList` `GetOpenModePath` 空关联拼出 `HKEY_CLASSES_ROOT\`、`CommandStorePath` 未判空、`ShellEx` 大小写去重且同项名禁用项被遮蔽（`IEList`/`ShellNewList` 同）、`DragDrop` 缺失组键不入 UI、`UwpModeItem` 卸载崩溃、`StoreShellItem` 假删除；`OpenWithList` 多 verb 仅显最高优先级属设计限制。 |
| **P1-02** | **已有保护 + 确认缺陷** | **已有保护**：`ShellCommand.Encode` Base64+`x` 尾缀保真引号/空格/中文/尾部反斜杠；`CommandTemplate` 跳过 CWD 劫持。**确认缺陷**：见 **[F-08]**（`%*` 裁剪尾空格失效、`ShellLauncher` 未展开环境变量与 `Restart` 边界、`CommandEditorDialog`/`ShellExecuteDialog`/`ShellCommandMigration` 与 `ITsiShortcutCommandItem` 展开环境变量）。 |
| **P1-03** | **已有保护 + 确认缺陷** | **已有保护**：`MainForm` 分页防重入、`ShellNewList` 取消句柄、延迟菜单与 `SubItemsForm` 空悬停修复。**确认缺陷**：见 **[F-09f]/[F-09g]**（`DictionariesBox` `BeginInvoke` 双追加、`SwitchDicList` 回调中自毁、`ExplorerRestarter` 最大化高度错乱、`MyMainForm` 脱体丢焦点、`DetailedEditList` 吞异常、`AppSettingBox`/`RuleItem` 无 `try/catch`）。 |
| **P1-04** | **已有保护 + 确认缺陷** | **已有保护**：`UAWebClient` 20s/2MiB、编码校验、原子替换、`ar-DZ عربية` 映射与 `ShellNewTemplates` SHA-1/长度限制。**确认缺陷**：见 **[F-09g]/[F-09k]**（`LanguagesBox` `async void`/空译者排版重叠/`TranslateForm` 空节崩溃、`Updater` 请求前写检查时间与空目录静默）。 |
| **P1-05** | **确认缺陷 + 设计限制 + 待验证** | **确认缺陷**：`WinXHasher`（[F-09a]）、`SingleInstance` 缺 `SessionId` 过滤（[F-09h]）、`ShellLink` 260 截断与 COM 终结器依赖、`Common.Controls` 多处 GDI/句柄泄漏、`"imageres.dll"` 未限定路径、`ResourceString` ≥1024 截断。**设计限制**：`HighDpi` 采用 `SystemAware` 单次缩放（跨屏不同 DPI 仅位图缩放）；不同目录多开共用 `%AppData%` 配置无跨进程锁。**待验证**：实机跨权限/跨账户/多屏 DPI 行为。 |
| **P2-01** | **已有保护 + 确认缺陷 + 待验证** | **已有保护**：`.sandbox-test/validation-5b2bb677b36f/` 实测计数（213/46/27/46/18/33）与便携包散列（290/288）全部核对真实且调用生产类。**确认缺陷**：见 **[F-09j]**（`GuestSmoke.ps1` 找 `SHA256SUMS.txt`、语言字典目标平台文字矛盾、CI/默认脚本跳过 `CONTEXTMENUX_NAV_TIMINGS` 与 publish、`NavigationSmoke` Tab 焦点条件放宽、遗留 `Update.ini`/`App.config`/上游 URL）。**待验证**：无全局 .NET 干净 Win10 x64 VM 启动与远端 CI 运行。 |

---

## 四、已验证的保护与明确排除的误报

1. **工作区 21 个未提交文件增量核查**：
   - `RegistryEx.cs`、`RegistryTreeOperations.cs`、`RegistryValueOperations.cs`、`ShellExtensionOperations.cs`、`ShellNewSorting.cs`、`MainForm.cs`、`OpenWithItem.cs`、`IEItem.cs`（除重命名冲突）、`ShellExItem.cs`、`UwpModeItem.cs`（仅 `DeleteMe` 部分）、`ClassesViewSmoke.cs`、`LegacyMenuSafetySmoke.cs`、`ShellExtensionSmoke.cs`、`ShellNewSortingSmoke.cs` 的增量修改均经逐行核对正确且有效。
   - **上轮 `09_SWARM_PROJECT_REVIEW` 确认已修项（不再作为现存缺陷）**：`EncodingType.cs` Debug 溢出、`SubItemsForm.cs:32` 空悬停 NRE、`DetailedEditList.cs:138` `MinValue`、`RuleItem.BindNumberEditor` 构造期隐式写、`SingleInstance.Restart` 废除 VBScript、`ResourceIcon.cs:163-184` `LoadLibraryEx` 数据标志、`ExternalProgram.ExportRegistry`/`OpenWebUrl`、`ElevatedFileDroper` 句柄与长路径、`UAWebClient` 编码校验与原子替换。
2. **明确排除的误报 / 可控安全机制**：
   - `WinXList`/`WinXItem`/`WinXGroupItem`/`SendToList`/`SendToItem`（除 `SendToItem.IconLocation` 非快捷方式分支外）的文件与目录直接 API 调用均已包裹在 `GuardedFiles.Run`/`GuardedFiles.History` 回调内。
   - `ShellLauncher/Program.cs:73`、`ExternalProgram.ExportRegistry`、`JumpRegEdit`、`OpenNotepadWithText` 均使用显式系统目录或同目录可执行路径；UAC 取消返回 `SE_ERR_ACCESSDENIED` (5) 不会崩溃。
   - `docs/audit/10_REMEDIATION_TRACKER.md` 声称的所有验证计数与便携包散列均与 `.sandbox-test/validation-5b2bb677b36f/` 日志一致，不存在伪造回执。

---

## 五、全仓审计覆盖盘点、执行命令与实机待验矩阵

### 1. 按目录审计覆盖率（146 / 146 `.cs` 文件 = 100%，0 跳过）

| 目录 / 类别 | 已审 / 总数 | 覆盖说明 |
| --- | --- | --- |
| `ContextMenuX/Methods/` | 23 / 23 | 全部通读，并交叉核对 `docs/security/*.md`（7 份） |
| `ContextMenuX/Common.Methods/` | 25 / 25 | 全部通读（含 `RegistryEx`、`Ini*`、`DirectoryEx`、`ExternalProgram`、`ShellLink`、`SingleInstance` 等） |
| `ContextMenuX/Controls/Interfaces/` | 16 / 16 | 全部通读（含 `ITsiDeleteItem`、`IChkVisibleItem`、`ITsiIconItem` 等） |
| `ContextMenuX/Controls/` | 43 / 43 | 全部通读（含 34 个菜单/弹窗控件 + 9 个设置/字典/规则/子项窗体控件） |
| `ContextMenuX/Common.Controls/` | 13 / 13 | 全部通读（含 `MyMainForm`、`MyListBox`、`UAWebClient`、`ReadOnlyTextBox` 等） |
| `ContextMenuX/` 根与 `Properties/` | 5 / 5 | `Program.cs`、`MainForm.cs`、`AssemblyInfo.cs`、`Resources.Designer.cs`、`Settings.Designer.cs` |
| `ContextMenuX.ShellLauncher/` | 2 / 2 | `Program.cs`、`ShellCommand.cs` |
| `tools/MigrationSmoke/` | 8 / 8 | 全部通读，并核对 `NavigationSmoke.cs` 等最新未提交 diff |
| `tools/RegistrySafetySmoke/` | 11 / 11 | 全部通读，并核对 `ClassesViewSmoke.cs` 等 4 个未提交 diff |
| 非 C# 工程/配置/CI/资源/文档/回执 | 全量核查 | `.sln`、`.csproj`、`.pubxml`、`.manifest`、`App.config`、`NuGet.Config`、`Update.ini`、`.github/workflows/windows-validation.yml`、`tools/*.ps1`、`languages/*`、`Properties/Resources/Texts/*`、`Properties/Resources/ShellNew/*`、`README*.md`、`docs/audit/*`、`docs/features/10_X_FEATURE_PROGRESS.md`、`.sandbox-test/validation-5b2bb677b36f/*` |
| 构建产物与二进制资产（`bin/`、`obj/`、`dist/`、`Logo/*.psd`、`Screenshot/*.png`、`Properties/Resources/Images/*.png`） | 依规范排除 | 仅作为发布清单与资源存在性核对，未做像素/二进制反编译 |

### 2. 本轮实际执行的只读命令与结果

| 命令 | 目的 | 结果 |
| --- | --- | --- |
| `git rev-parse HEAD` / `git status --short --branch` / `git diff HEAD --stat` | 核对代码基准与未提交改动范围 | 退出码 `0`：确认 `f6b2b06c9f23ba519ad1460fa95b1b66e8a541c3`，领先远端 3 提交，21 个文件未提交改动 |
| `git ls-files -- '*.cs'` / `git ls-files --others --exclude-standard -- '*.cs'` / `git ls-files` | 全仓源码与非源码文件盘点 | 退出码 `0`：确认 146 个受跟踪 `.cs` 文件、0 个未跟踪 `.cs` 文件 |
| `rg -n 'SetValue\|DeleteValue\|CreateSubKey\|DeleteSubKey\|SetAccessControl\|RegCreateKeyEx\|File\.\|Directory\.\|Process\.Start\|DllImport' ContextMenuX ContextMenuX.ShellLauncher` | 双向核查所有敏感 API 调用点 | 退出码 `0`：完整扫描并定位 `AppSettingBox.cs:245-247` 等未受保护直写及 `GuardedFiles` 覆盖情况 |

> 注：本轮严格遵守“只审查、不改代码/测试/配置、不重跑写盘测试”原则；构建与 Smoke 实测数据均引自工作区已有回执 `.sandbox-test/validation-5b2bb677b36f/`（Debug/Release 均通过）。

### 3. 仍需实机 / 干净机验证矩阵（待用户确定修复范围后执行）

| 验证维度 | 前置条件 | 预期行为与检查点 | 当前状态 |
| --- | --- | --- | --- |
| 干净 Win10 x64 VM 便携包启动 | 无全局 `.NET` 运行时；对齐 `GuestSmoke.ps1` 与校验清单（解决 `SHA256SUMS.txt` 缺失或改读 `portable-sha256.csv`） | 自包含 `ContextMenuX.exe` 正常启动渲染、语言文本与目标系统一致、关闭无残留进程 | **待验证** |
| 真实 Explorer 菜单与新建菜单 | 真实 HKLM/HKCU 混合环境（非测试根），测试 `ShellItem`（含 `CommandFlags=0x28`）、`ShellEx`、`ShellNew` 排序锁与 `.bat`/`.cmd` 中文增强菜单 | 启用/禁用/往返不丢高位或子菜单分隔线；中文脚本正常执行；`ShellLauncher` 传参空格/中文/末尾反斜杠/环境变量/UAC 取消行为正确 | **待验证** |
| 权限失败、HKCR 双源与重启流 | 管理员与标准账户交互、HKCR 同时存在 HKCU+HKLM 键、配置目录切换、缺少 `ShellLauncher.exe` | 拒绝覆盖外部改动、无假成功勾选、历史弹窗禁止对 `Prepared` 状态做无意义原位还原、切换配置目录不丢 `Backup` | **待验证** |
| 远端 CI 与多语言 / 多屏 DPI | GitHub Actions `windows-2022`（补充 `CONTEXTMENUX_NAV_TIMINGS` 与 Publish 步骤）；`en-US`/`ar-DZ` RTL 与 150%/双屏不同 DPI | CI 全绿无静默跳过；多语言界面无重叠截断、Tab 焦点在实际聚焦下通过 | **待验证** |

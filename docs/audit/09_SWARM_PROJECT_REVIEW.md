# ContextMenuX 项目多维审查报告（Swarm + Agent Skills）

- **审查日期**：2026-12-11
- **审查基准**：HEAD `f20eb1a` + 当前工作区未提交改动（`MyListBox.cs`、`MainForm.cs`、`NavigationSmoke.cs`、`RegistrySafetySmoke/Program.cs`、`ClassesViewSmoke.cs`、`README*.md`、`docs/`）
- **审查方法**：通过 Swarm 调度 3 名只读节点（`arch-ui-reviewer`、`security-ops-reviewer`、`qa-build-reviewer`），按 `agent-skills` 的 `code-review-and-quality`、`security-and-hardening`、`performance-optimization` 及测试工程规范并行审查，并对关键发现与构建/冒烟测试完成源码和实跑核验。
- **总体结论**：**REQUEST CHANGES**（存在阻断发布的 Critical 缺陷：Debug 构建运行即崩、未提交改动引入的 NRE 回归、未签名远端字典驱动管理员脚本写入与执行、命令/脚本注入、控件构造期隐式写注册表及下载弹窗生命周期错误）。

---

## 一、Critical（阻断发布 / 合并）

### 1. Debug 配置启动即触发 `OverflowException` 崩溃
- **位置**：`ContextMenuX/ContextMenuX.csproj:18`、`ContextMenuX/Common.Methods/EncodingType.cs:54`、`ContextMenuX/Methods/AppString.cs:10`
- **现象与根因**：`ContextMenuX.csproj` 在 Debug 配置开启了 `<CheckForOverflowUnderflow>true</CheckForOverflowUnderflow>`。`EncodingType.IsUTF8Bytes` 中 `while(((curByte <<= 1) & 0x80) != 0) count++;` 对 `curByte >= 0x80` 执行左移会在 checked 上下文抛出 `OverflowException`。由于 `AppString` 静态初始化会经由 `IniReader` 调用 `EncodingType.GetType`，Debug 模式下主程序、`MigrationSmoke` 与 `RegistrySafetySmoke` 遇到非 ASCII/无 BOM 字节即刻崩溃。此前文档与习惯仅运行 `-c Release` 冒烟测试掩盖了该缺陷。
- **修复建议**：将位检测循环包裹于 `unchecked { ... }`，或改为无位移掩码 `(curByte & (0x80 >> count)) != 0`；并将 `-c Debug` 纳入常规构建与冒烟测试验证。

### 2. 未提交改动在 `SubItemsForm.AddList` 引入 `NullReferenceException` 回归
- **位置**：`ContextMenuX/Common.Controls/MyListBox.cs:174-182`、`ContextMenuX/MainForm.cs:305`、`ContextMenuX/Controls/SubItemsForm.cs:28-38`
- **现象与根因**：工作区未提交修改在 `MyList.OnControlRemoved` 中新增 `if(HoveredItem == row) HoveredItem = null;`，触发 `HoveredItemChanged` 时 `HoveredItem` 可为 `null`。`MainForm.HoveredToShowItemPath` 已补充 `if(item == null)` 保护，但 `SubItemsForm.AddList` 遗漏该检查，直接调用 `item.GetType().GetProperty(prop)` 与 `item.Text`。在子菜单、增强菜单或详细编辑弹窗中删除或清空当前悬停项会直接抛出 `NullReferenceException`。
- **修复建议**：在 `SubItemsForm.cs:31` 添加 `if(item == null) { statusBar.Text = MyStatusBar.DefaultText; return; }`，并抽取基于接口（`ITsiFilePathItem`、`ITsiRegPathItem`、`FoldGroupItem`）的共享状态栏路径辅助方法替代重复反射。

### 3. 未签名远端字典直接驱动管理员权限脚本写入与执行（Tampering / EoP / RCE）
- **位置**：`ContextMenuX/Program.cs:20-21`、`ContextMenuX/Methods/Updater.cs:15-92`、`ContextMenuX/Methods/AppConfig.cs:24-46`、`ContextMenuX/Methods/EnhanceMenuPlan.cs:106-146`、`ContextMenuX/Properties/App.manifest:7`
- **现象与根因**：程序以 `requireAdministrator` 运行并在启动时后台执行 `Updater.PeriodicUpdate()`，从上游 `BluePointLilac/ContextMenuManager` URL 下载 `EnhanceMenusDic.xml` 等文件并直接非原子覆写本地字典，全程无签名、无固定 SHA-256 清单或结构校验。同时当 `Application.StartupPath\Config` 不存在时，`AppConfig.ConfigDir` 回退至普通用户可写的 `%AppData%\ContextMenuX\Config`。`EnhanceMenusDic.xml` 直接驱动 `EnhanceMenuPlan.BuildCommand` / `PlanScripts` 向 `ProgramsDir` 写入 `.bat`/`.cmd`/`.vbs` 并注册右键菜单命令；且 `PeriodicUpdate()` 与 `XmlDicHelper.ReloadDics()` 在启动时并发读写同一批文件。
- **修复建议**：禁止无签名/无哈希校验的后台自动覆写可执行字典（尤其 `EnhanceMenusDic.xml`），或迁移至受控仓库签名清单；字典更新需与 `ReloadDics()` 互斥并通过临时文件 + `File.Move(..., true)` 原子替换；提权运行期配置文件与脚本目录应考虑管理员独占 ACL 隔离。

### 4. VBScript / `mshta` 命令注入与未加引号路径执行
- **位置**：`ContextMenuX/Common.Methods/SingleInstance.cs:46-93`、`ContextMenuX/Controls/ShellExecuteDialog.cs:30-46`、`ContextMenuX/Methods/EnhanceMenuPlan.cs:114-121`
- **现象与根因**：
  - `SingleInstance.Restart` 在 `%TEMP%` 拼装 `.vbs`，未对 `appPath`/`updatePath`/`args` 做引号转义，拼接出 `appPath + "," + string.Join(" ", args)`，并启动裸 `"wscript.exe"` 传入未加引号的 `vbsPath`。
  - `ShellExecuteDialog.GetCommand` 拼接 `mshta vbscript:createobject("shell.application").shellexecute(...)`，在命令行参数拆分及脚本上下文下存在注入面。
  - `EnhanceMenuPlan.BuildCommand`（第 118 行）拼接 `file + " " + arguments` 时未对含空格路径（如用户目录中的 `ProgramsDir`）加引号（CWE-428）。
- **修复建议**：废除临时 `.vbs` 与 `mshta vbscript:` 命令模板，改用显式系统可执行路径 + `ProcessStartInfo.ArgumentList` 或 `CommandTemplate.Compose`；在 `EnhanceMenuPlan.BuildCommand` 对 `file` 强制加引号。

### 5. `DetailedEditList` 数值边界赋值错误与 `RuleItem` 构造期隐式写入
- **位置**：`ContextMenuX/Controls/DetailedEditList.cs:123`、`ContextMenuX/Controls/RuleItem.cs:260-274,409-423`
- **现象与根因**：
  - `DetailedEditList.LoadItems` 第 123 行将 `NumberIniRuleItem.IniRule.MinValue` 误赋为 `maxValue`，导致 `NumericUpDown` 的 `Minimum == Maximum == maxValue`，若读取值不等于 `maxValue` 即抛 `ArgumentOutOfRangeException`。
  - `NumberRegRuleItem` 与 `NumberIniRuleItem` 构造函数均先订阅 `NudValue.ValueChanged`（触发写回注册表/INI 并弹出 `ExplorerRestarter`），随后再执行 `NudValue.Value = ItemValue;`，导致仅浏览列表页面就会对非零项执行注册表/INI 写入并提示重启资源管理器。
- **修复建议**：将第 123 行改为 `MinValue = minValue`，赋值前钳位到 `[Minimum, Maximum]`，并确保先设初值与样式再挂载事件（同时排查 `StringRegRuleItem` / `StringIniRuleItem` 的双写）。

### 6. `DownloadDialog` 同步释放异步客户端且忽略失败/取消状态
- **位置**：`ContextMenuX/Common.Controls/DownloadDialog.cs:68-97`
- **现象与根因**：`using(UAWebClient client = new UAWebClient())` 在 `DownloadFileAsync` 发起后立即离开作用域并同步 `Dispose()`；`DownloadFileCompleted` 未判断 `e.Cancelled`/`e.Error` 就直接置 `DialogResult.OK`；`DownloadProgressChanged` 内直接 `File.Delete(FilePath)` 与异步写入流存在句柄冲突。
- **修复建议**：改为窗体字段级 `HttpClient` + `CancellationTokenSource`，在窗体释放时清理，严格检查异常/取消后再设置 `DialogResult` 并删除残留文件。

---

## 二、Required（高优先级问题）

### 安全与系统操作层
1. **`ResourceIcon.GetIcon` 直接 `LoadLibrary` 任意 DLL**（`ContextMenuX/Common.Methods/ResourceIcon.cs:87-95,149-159`）：`iconIndex == -1` 时未使用 `LoadLibraryEx(..., LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE)`，会在管理员进程上下文触发目标 DLL 的 `DllMain`；`SHGetFileInfo` 返回空 `hIcon` 也未保护。
2. **`RegTrustedInstaller` 权限永久变更、句柄泄漏与错误参数**（`ContextMenuX/Common.Methods/RegTrustedInstaller.cs:57-86,133-215`）：`TrySetPrivilege` 打开 `processToken` 后未调用 `CloseHandle`；`TokenAccessRights` 位掩码错误；`AdjustTokenPrivileges` 传固定 `16` 字节长度；`TakeRegKeyOwnerShip` 永久更改所有者为当前用户且吞掉安全异常。
3. **`ExternalProgram` 与 `ObjectPath` 边界缺陷**（`ContextMenuX/Common.Methods/ExternalProgram.cs:35,102,145-192`、`ContextMenuX/Methods/ObjectPath.cs:32-36,145`）：
   - `OpenWebUrl` 在提权下未限定 `http`/`https` scheme，`WebSearchMenuItem` 未对 `SearchText` URL 编码。
   - 多处裸名调用 `taskkill.exe`/`explorer.exe`/`regedit.exe`/`notepad.exe`（应使用 `Environment.SystemDirectory`）；`JumpExplorer` 传未引号参数；`JumpRegEdit` 存在早退句柄泄漏及 `Encoding.Default` 编码错位；`ObjectPath.GetFullFilePath` 探测当前工作目录且 `ObjectPathExist` 泄漏 `RegistryKey`。
4. **`ElevatedFileDroper` UIPI 与缓冲区缺陷**（`ContextMenuX/Common.Methods/ElevatedFileDroper.cs:76-137`、`ContextMenuX/MainForm.cs:322`）：放行未使用的 `WM_COPYDATA`、未过滤 `m.HWnd == ctr.Handle`、使用固定 260 字符缓冲区截断长路径、未在句柄重建后重注册；`MainForm.DragDropToAnalysis` 未校验 `DropFilePaths` 长度。
5. **跨介质局部故障缺少回滚与并发锁冲突**（`ContextMenuX/Methods/RegistryCreationOperations.cs:96-151`、`ContextMenuX/Methods/RegistryTreeOperations.cs:249,287-292`、`ContextMenuX/Methods/FileOperations.cs:19-53,218-229`）：
   - `CreateTree` 与 `UndoCreation` 在脚本写入与注册表操作半途失败时各自遗留孤立状态；`WriteTree` 子键失败不回滚已写键值。
   - `RegistryTreeOperations.SaveState` 单次 `File.Move(temp, ..., true)` 无短重试退避，在实时杀软环境下实测触发 `UnauthorizedAccessException`。
   - `GuidInfo` / `ObjectPath` 静态 `Dictionary` 无并发保护；`UAWebClient` 静默吞异常且 `AppConfig.GiteeShellNewApi` 错指向 `api.github.com`。

### UI 生命周期、性能与工程规范
6. **GDI 与原生资源泄漏**（`MySideBar.cs:110-148`、`PictureButton.cs:23,34`、`RichTextBoxExtension.cs:90`、各列表项 `.ToBitmap()` 前未释放 `Icon`）：切换标签与重绘频繁泄漏 `Bitmap`/`SolidBrush`/`Pen`/`Font`/`Icon`。
7. **UI 假死与阻塞**（`ShellList.cs:771-785`、`MyStatusBar.cs:26-46`、`ShellNewList.cs`、`LanguagesBox.cs`）：`CustomRegPath` 下 `frm.Hide()` 后 `index == -1` 直接 `return` 导致主窗体永久消失；网络请求与全量 `HKCR\.*` 枚举同步阻塞 UI 线程；`MyStatusBar.OnPaint` 逐字符循环 `MeasureText` 截断长路径（可替换为 `TextFormatFlags.EndEllipsis`）。
8. **WinForms 状态失步**（`IBtnShowMenuItem.cs:19-25`、`MyMainForm.cs:81-91`、`ExplorerRestarter.cs:29-43`、`MyListBox.cs:378`）：`MenuButton` 的 `isShow` 布尔值与系统关闭菜单行为失步；`MyMainForm` 在拖拽/缩放时将 `MainBody` 从 `Controls` 移除造成重建与重排抖动。
9. **版本、文档与工作区卫生**（`Update.ini:3`、`ContextMenuX.csproj:8-9`、`docs/audit/08_EXECUTION_BACKLOG.md:11`、`README.md`、`README-en.md`）：`Update.ini` 仍为 `1.0.0.0`；工作区残留未忽略的 `.sandbox-test/`、`dist/`（含本机 `Config/Config.ini` 与 `.pdb`，且 `dist/ContextMenuX.dll` SHA-256 与文档记录不一致）及无关 `docs/debug.log`；文档对“字典更新可用”和 `RegistrySafetySmoke` 的描述与实际代码/流程存在偏差。

---

## 三、构建与 Smoke 实测记录及覆盖缺口

### 实测汇总（2026-12-11，只读审查期间验证，HKCU 测试根已清理）
- **构建**：
  - `dotnet build ContextMenuX.sln -c Debug` / `-c Release`：均成功（`0 错误`，`2 警告`：`SYSLIB0001`、`SYSLIB0014`）。
  - `tools/RegistrySafetySmoke/RegistrySafetySmoke.csproj` & `tools/MigrationSmoke/MigrationSmoke.csproj`（Debug）：均成功（`0 错误`，`0 警告`）。
- **Debug 运行（全败）**：
  - `RegistrySafetySmoke -c Debug` 在第 67 项后于 `CreationSafetySmoke.cs:60` 抛出 `EncodingType.cs:54` `OverflowException`。
  - `MigrationSmoke -c Debug`（两组参数）均在 `Program.cs:35` 因同一 `OverflowException` 崩溃。
- **Release 运行**：
  - `RegistrySafetySmoke -c Release -- <temp> --classes-view`：首次运行于第 69 项后在 `RegistrationSafetySmoke.cs:16` 报 `RegistryTreeOperations.cs:249` `UnauthorizedAccessException`；第二次 `--no-build` 运行通过全部 **151 项**检查。
  - `MigrationSmoke -c Release`（拆分为两个进程）：`--commands --files --directories --history` 通过（Base + Command 33 + File 44 + Directory 27 + History 18）；`--navigation` 通过（Base + RapidScroll + WinX + 6 处注册表样本 + 快捷方式页 + 33 页导航与刷新）。

### 测试体系与覆盖缺口
- **缺少正式单元测试框架与 CI**：`ContextMenuX.sln` 未收录 Smoke 工程，无 `xUnit`/`NUnit`/`MSTest` 与 `.github` 工作流；Smoke 工具依赖 fail-fast 控制台脚本，且因 `AppConfig`、`SendToList.SendToPath`、`WinXList.WinXPath` 为 `static readonly` 无法在单进程隔离运行。
- **未覆盖关键域**：`DetailedEditList`、`RuleItem`、`GuidBlockedList`、`ShellExItem`、`OpenWithItem`、`IEItem`、`UwpModeItem`、`RegTrustedInstaller`、`ElevatedFileDroper`、`Updater` 异常恢复、真实 32 位注册表视图（`RegistryView.Registry32`）读写、历史恢复弹窗点击执行链路，以及英文/阿拉伯语等非简体中文词典加载。
- **未提交测试代码改进点**：`NavigationSmoke.cs:168-191` 依赖 `Application.DoEvents()` 轮询与硬编码像素偏移；`RegistrySafetySmoke/Program.cs:129` 假定 `args[0]` 必为输出目录，单独传 `--classes-view` 会被误建为目录。

---

## 四、正向实践与改进亮点

- **安全操作层防护体系完善**：`RegistryTreeOperations`、`RegistryValueOperations`、`RegistryCreationOperations`、`ShellExtensionOperations`、`FileOperations`、`DirectoryOperations` 均具备操作前快照、JSON 往返与 SHA-256 校验、深度/大小上限、`HKCR` 歧义拒绝、重解析点/ADS/UNC 校验及 `SOURCE.json` 安全提取能力。
- **安全的工具与命令检查器**：`ExternalProgram.ExportRegistry` 已示范安全进程调用范式；`EnhanceMenuPlan` 与 `CommandTemplate` 将规划与落地分离并校验潜在路径风险。
- **本次未提交 UI 重构方向正确**：`MainForm` 的 `switchingTab` 防重入与布局挂起、`MyList` 将 `MouseEnter`/`Resize` 事件上移至容器级管理以及 `MyListBox` 滚轮防抖均有效修复了旧架构的刷新冗余与闭包内存泄漏；新增 `ClassesViewSmoke.cs` 精准覆盖了 `HKCR` → `HKCU\Software\Classes` 隔离逻辑。

---

## 五、Optional / Nit 清单

- **架构重构**：逐步开启 `<Nullable>enable</Nullable>`；拆分 `ShellList`（953 行）、`ShellItem`（543 行）、`ShellSubMenuDialog`（517 行）、`RuleItem`（506 行）中的注册表/业务逻辑至纯服务层以便单测；收敛 `Controls/Interfaces/*.cs` 中的强转与 `MainForm.MainControls` 重复数组分配；清理 `Updater.MachinedInfo` 等死代码与拼写错误（`ElevatedFileDroper`、`PulicMultiItemsList`、`Secation`、`VisbleIniRuleItem`、`ReferentialWirter`、`SetSortabled`、`DefaultNameIndexs`、`defalutOpenMode`）。
- **跨模块细节**：`IniWriter` section 前缀精确匹配与 `null` 值防护；`IniReader.LoadStringBuilder` 修复无效 `line.Trim()`；`WinXHasher` COM 对象 `finally` 释放；`SingleInstance.IsRunning()` 访问 `MainModule` 增加权限异常处理；`DesktopIni.GetDesktopIniPath` 防护空目录；Smoke 工具运行时产生的本地目录在结束后清理。

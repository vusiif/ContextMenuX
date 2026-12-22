# ContextMenuX 全量代码审查报告（Swarm）

- **审查日期**：2026-12-15
- **审查方式**：Swarm 多节点只读并行审查（`arch-reviewer`、`security-reviewer`、`ui-reviewer`、`test-deploy-reviewer`）+ 独立核验（`verifier` 交叉核查源码行号、上下文守卫与构建结果，剔除误报并校准严重度）
- **代码基线**：
  - `git rev-parse HEAD`：`afca1297f93f80f0f035b99b542f82824dbdb488`
  - `git status --short --branch`：`## master...origin/master`，工作区包含大量未提交的修复改动及新增文件（`ContextMenuX/Methods/RegistryValueEdits.cs`、`ContextMenuX/Methods/ShellNewDiagnostics.cs`、`tools/Publish-Portable.ps1` 及 4 个新增冒烟测试文件）
- **构建检查**：
  - WSL Linux 环境未安装 `dotnet`；通过 WSL2 调用 Windows 主机 SDK（`.NET 10.0.403`）执行：
    `"/mnt/c/Program Files/dotnet/dotnet.exe" build ContextMenuX.sln --no-restore --no-incremental -v:minimal`
  - **结果**：退出码 `0`，**0 错误、1 警告**（`ContextMenuX/Common.Methods/EncodingType.cs(20,48): warning SYSLIB0001` — `Encoding.UTF7` 已过时）。
- **总体结论**：**需在修复高危项并重新构建验证后发布**。此前 `docs/audit/10_REMEDIATION_TRACKER.md` 跟踪的 `F-01`–`F-09k` 修复已基本落地，但仍存在 **0 个 Critical**、**13 类已确认 High** 问题以及若干 Medium/Low 缺陷，且 `artifacts/` 与 `dist/` 仍残留旧版二进制，尚未对便携包内的 `ContextMenuX.exe` 与 `ContextMenuX.ShellLauncher.exe` 进行实机启动冒烟测试。

---

## 一、已确认的高风险问题（High）

### 1. 架构与核心基础设施

1. **`SingleInstance` 竞态条件与重启超时**
   - **位置**：`ContextMenuX/Common.Methods/SingleInstance.cs:21-56,70-95`、`ContextMenuX/Program.cs:18-22`、`ContextMenuX.ShellLauncher/Program.cs:77`
   - **问题**：`SingleInstance.IsRunning()` 使用 `Process.GetProcessesByName` 而非命名 `Mutex`，存在 TOCTOU 竞态；首个实例在执行 `Updater.PeriodicUpdate()` / `XmlDicHelper.ReloadDics()` 尚未进入 `Application.Run(new MainForm())` 时 `MainWindowHandle == IntPtr.Zero`，导致窗口激活逻辑静默失效。此外 `SingleInstance.Restart()` 在 `Application.Exit` 之前启动 `ContextMenuX.ShellLauncher.exe --restart`（等待 120s），若 `MainForm.CloseMainForm()`（`ContextMenuX/MainForm.cs:596-597`）因 `explorerRestarter` 确认弹窗阻塞超过 120s，辅助进程将超时退出且无法完成重启。

2. **`FileExtension.GetExtentionInfo` 忽略 `AssocQueryString` 返回值**
   - **位置**：`ContextMenuX/Common.Methods/FileExtension.cs:41-54`
   - **问题**：两次调用 `AssocQueryString` 均未检查返回的 `uint` HRESULT；当第一次调用失败（如未知扩展名）时，`pcchOut` 仍为 `0`，随后分配 `new StringBuilder(0)` 并以 `pcchOut == 0` 再次调用。

3. **`ExternalProgram` 多处 UI 阻塞、未捕获异常与 Win11 兼容性缺陷**
   - **位置**：`ContextMenuX/Common.Methods/ExternalProgram.cs`
   - **问题**：
     - `JumpRegEditCore`（`30-96` 行）：在 UI 线程同步循环调用 `WaitForInputIdle(5000)` 与 `Thread.Sleep(100)`，依赖 `SysTreeView32` 的 `WM_CHAR` 输入，且无法识别 `HKCU` 等短根键名。
     - `OpenDirectory`（`137-146` 行）与 `OpenWebUrl`（`235-245` 行）：`process.Start()` 缺少 `try/catch`，直接调用方（如 `AppSettingBox.cs:81`、`LanguagesBox.cs:155`）可能因 `Win32Exception` 崩溃。
     - `RestartExplorer`（`215-231` 行）：`taskkill.exe` 缺少 `CreateNoWindow = true`（.NET 10 下会闪烁控制台窗口）、`WaitForExit()` 无超时（可能无限阻塞退出流程）、且同一个 `Process` 实例连续调用两次 `Start()` 未释放前者句柄。
     - `OpenNotepadWithText`（`294-302` 行）：未检查 `WaitForInputIdle()`，且硬编码 `"Edit"` 子窗口类名，在 Windows 11 Store/WinUI 记事本（`RichEditD2DPT`）中失效。

4. **`RichTextBoxExtension.LoadXml` 状态机越界崩溃**
   - **位置**：`ContextMenuX/Common.Methods/RichTextBoxExtension.cs:105-259`
   - **问题**：`XmlStateMachine.GetNextToken` 对 `IndexOf("]]>")`（123 行）、`IndexOf("[")`（135 行）、`IndexOf("]>")`（153 行）、`IndexOf("\"")`（173 行）和 `IndexOf("'")`（188 行）未检查 `-1` 即切片，且 `subString[0]`（165、180、218、231 行）缺乏边界校验，畸形或未闭合 XML 将引发 `ArgumentOutOfRangeException` 或 `IndexOutOfRangeException`。

### 2. 安全与核心业务逻辑

5. **语言包更新缺少完整性校验且目录查询失败时静默降级**
   - **位置**：`ContextMenuX/Methods/Updater.cs:58-70`、`ContextMenuX/Common.Controls/UAWebClient.cs:28-108`
   - **问题**：`UAWebClient.LanguageSources` 丢弃了 GitHub/Gitee API 返回的 `sha` 与 `size` 字段；`SaveLanguage` 仅验证文本解码与 `[General] Language` 非空即 `File.Move(..., true)` 覆盖写入，未调用 `FileOperations.CheckSafePath` 防护重解析点。同时 `Updater.UpdateLanguagesAsync` 在目录 API 请求失败或 `sources.Count == 0` 时，会跳过目录校验直接按 `{url}/{name}` 下载所有本地语言文件。

6. **正斜杠 UNC/设备路径与尾随反斜杠绕过路径边界校验**
   - **位置**：`ContextMenuX/Methods/FileOperations.cs:26,248-256`、`ContextMenuX/Methods/DirectoryOperations.cs:260`
   - **问题**：
     - `FileOperations.Normalize` 在 `Path.GetFullPath(path)` 之前判断 `path.StartsWith(@"\\")`，使得 `//server/share/...` 或 `//?/C:/...` 绕过前缀拦截并被规范化为 `\\...`（与 `docs/security/FILE_OPERATIONS.md` 的防御声明不符）。
     - `FileOperations.Execute`（`file.StartsWith(BackupDirectory + "\\")`）与 `DirectoryOperations.Within`（`path.StartsWith(root + "\\")`）未剥离末尾反斜杠，传入带尾斜杠的目录会拼出 `\\`，破坏 `BackupDirectory` 自保护与目录边界检查。

7. **`DesktopIni` 空值异常与跨模块 INI 换行注入**
   - **位置**：`ContextMenuX/Methods/DesktopIni.cs:26-31`、`ContextMenuX/Common.Methods/IniWriter.cs:18-58`、`ContextMenuX/Controls/WinXItem.cs:54`
   - **问题**：`DesktopIni.SetLocalizedFileNames` 缺少 `if(iniPath == null) return;` 守卫，传入 null/空白路径会在 `IniWriter.SetValue` 的 `Path.GetFullPath(FilePath)` 处抛 `ArgumentNullException`（注：`GetLocalizedFileNames` 通过 `IniWriter.GetValue` 已做空值判断）。此外，`IniWriter.SetValue` 未过滤值中的 `\r` 与 `\n`，导致 `WinXItem`、`AppConfig`、`LanguagesBox.TranslateForm`、`StringIniRuleItem` 及 `ITsiGuidItem.EditGuidDic` 等所有经由 `IniWriter` 的写入点均存在 INI 键/节注入风险。

8. **`WinXHasher` P/Invoke `PreserveSig = false` 签名错配与未检查 HRESULT**
   - **位置**：`ContextMenuX/Methods/WinXHasher.cs:22-24,169,176,189,196`
   - **问题**：`SHCreateItemFromParsingName` 声明了 `PreserveSig = false` 却保留了 `uint` 返回值及全部 4 个参数（`out IShellItem ppv`），正确签名应返回 `void`。另外 `HashLnk` 忽略了 `PSGetPropertyKeyFromName` 与 `HashData` 的 HRESULT，可能将零值或未初始化哈希写入 `System.Winx.Hash`。

### 3. UI 层交互与异常防护

9. **`ShellList` 事件处理多处未捕获异常与空串切片崩溃**
   - **位置**：`ContextMenuX/Controls/ShellList.cs:468,502,721,819,825-828`
   - **问题**：`Clipboard.GetText()`（468 行）、`RegistryEx.SetValue`（502 行）、`CurrentExtensionPerceivedType`（819 行）、`DefaultDropEffect`（825–828 行）均缺少 `try/catch`；若 `CurrentExtension == ""`，721 行 `CurrentExtension?.Substring(1)` 将抛 `ArgumentOutOfRangeException`。

10. **`ShellItem` 菜单属性与位置修改缺少异常捕获**
    - **位置**：`ContextMenuX/Controls/ShellItem.cs:379-385`
    - **问题**：`TsiSetTop`、`TsiSetBottom`、`TsiDefault`、`TsiOnlyInExplorer`、`TsiOnlyWithShift`、`TsiNoWorkDir`、`TsiNeverDefault` 的点击事件直接调用属性写注册表而无 `try/catch`（同类 `TsiShowAsDisabled` 与 `UpdateIcon` 已有异常弹窗保护）。

11. **`OpenWithItem` 在目标文件缺失或为空时崩溃**
    - **位置**：`ContextMenuX/Controls/OpenWithItem.cs:33-60`
    - **问题**：当 `ItemFilePath` 为 `null` 或文件不存在时，`Icon.ExtractAssociatedIcon`（45 行）与 `FileVersionInfo.GetVersionInfo`（57 行）缺乏兜底与 `try/catch`，会直接崩溃。

### 4. 测试覆盖、构建产物与打包验证

12. **关键运行链路缺少自动化测试覆盖**
    - **位置**：`ContextMenuX/Methods/Updater.cs:16-73`、`ContextMenuX.ShellLauncher/Program.cs:27-88`、`ContextMenuX/Common.Methods/SingleInstance.cs:21-95`、`ContextMenuX/Common.Methods/ElevatedFileDroper.cs:19-115`、`ContextMenuX/Controls/AppSettingBox.cs:254-335`、`ContextMenuX/Controls/LanguagesBox.cs:140-260`、`ContextMenuX/Controls/RegistryHistoryDialog.cs:138-180`、`ContextMenuX/Controls/FileHistoryDialog.cs:48-74`
    - **问题**：启动必跑的 `Updater.PeriodicUpdate`、`ShellLauncher.exe` 真实子进程调用与 `--restart`、`SingleInstance`、`ElevatedFileDroper` UIPI 拖放过滤、设置与语言切换流、历史恢复弹窗按钮点击端到端流程以及 `ShellNewList.AddNewItem` / `GuidBlockedItem.DeleteMe` 等关键 UI 删除流均无自动化覆盖。

13. **本地产物过期混杂且 CI/校验脚本未实测便携包启动**
    - **位置**：`artifacts/`、`dist/`、`tools/Invoke-Validation.ps1:55-57`、`tools/Publish-Portable.ps1:18-21`、`.github/workflows/windows-validation.yml:26-31`
    - **问题**：
      - `artifacts/` 下旧包缺失 `ContextMenuX.ShellLauncher.*`；`dist/` 混存 Dec 2 的 `ContextMenuX.exe` 与 Dec 12 的 `ContextMenuX.dll`、`.pdb` 文件及 3 个手工测试遗留目录。
      - `Invoke-Validation.ps1 -Publish` 与 CI 构建便携包后从未实际启动其中的 `ContextMenuX.exe` 或 `ContextMenuX.ShellLauncher.exe`。
      - `Publish-Portable.ps1` 的 `$required` 断言清单漏掉了 `ContextMenuX.ShellLauncher.runtimeconfig.json`、`.deps.json`、`ContextMenuX.runtimeconfig.json` 与 `Config\Languages\en-US.ini` 等关键启动文件（虽由 `dotnet publish` 打包入 ZIP，但清单校验本身存在盲区）。

---

## 二、中低风险问题摘要（Medium / Low）

### Medium
- **命令构造与增强菜单**：
  - `ContextMenuX/Methods/CommandTemplate.cs:11-20`：未阻止 `program` 中嵌入 `"`（引号逃逸）与换行符，且允许 `program` 为空直接返回裸参数。
  - `ContextMenuX/Methods/EnhanceMenuPlan.cs:147-169`：缺少 `<FileName>` 时会生成无可执行文件的命令；`Prefix`/`Suffix` 未展开环境变量；`ShellExecute` 的 `WindowStyle` 未校验 `0..11` 范围。
- **模板与注册表树备份**：
  - `ContextMenuX/Methods/ShellNewTemplates.cs:36,67-76`：允许 JSON 目录省略 `sha` 字段并在缺失时跳过哈希校验。
  - `ContextMenuX/Methods/RegistryTreeOperations.cs:287,320,355-377,433-438`：`SaveBackup` 未调用 `FileOperations.CheckSafePath(BackupDirectory)`；`ReadBackup` 无读取大小上限；`CaptureKey` 仅限制深度（`> 128`）而无条目数/总字节上限；`SameData` 与 `ContextMenuX/Methods/ShellNewDiagnostics.cs:47-61` 对注册表键/值名使用了大小写敏感比较。
- **可见性与更新弹窗**：
  - `ContextMenuX/Methods/ShellVisibilityOperations.cs:43-51`：恢复显示时若 `HideBasedOnVelocityId` 值不为 `0x639bc8` 会静默跳过，导致项目仍可能隐藏。
  - `ContextMenuX/Methods/Updater.cs:19,35-40`：`LastCheckUpdateTime.AddDays(days)` 缺少溢出防护；存在硬编码中文提示及双弹窗问题。
- **ShellLauncher 与基础控件**：
  - `ContextMenuX.ShellLauncher/ShellCommand.cs:44`：`TryDecodeTemplate(null, ...)` 抛出未捕获的 `NullReferenceException`。
  - `ContextMenuX.ShellLauncher/Program.cs:38,82-86`：`command.FileName` 未做 `EmptyToNull` 处理；`--restart` 使用 `UseShellExecute = false`，在非提权上下文调用将因 `ERROR_ELEVATION_REQUIRED` 失败。
  - `ContextMenuX/Common.Controls/MyMainForm.cs:46-119` & `ResizeLimitedForm.cs:21`：拖拽调整窗口大小/移动期间移除 `MainBody` 造成列表区域空白；`m.WParam.ToInt32()` 与 `(HitTest)m.Result` 在 x64 下存在溢出风险。
  - `ContextMenuX/MainForm.cs:23,303-309,499-567`：`AddContextMenus` 创建了 4 个未挂载/未释放的 `ContextMenuStrip`；刷新按钮 `MouseDown` 未限制左键；`LoadNextBatch` 异常弹窗期间仍处于 `SuspendLayout()` 状态。
  - `ContextMenuX/Common.Controls/MyCheckBox.cs:27-56`：属性变更回调抛异常时未回滚 `Image` 状态（由 `verifier` 从 High 降级为 Medium）。
  - `ContextMenuX/Common.Controls/InputDialog.cs:25` & `SelectDialog.cs:23-27,72,85`：`Items` 为 `null` 或空列表时分别抛 `ArgumentNullException` / `ArgumentOutOfRangeException`，Owner 强转 `(Form)` 缺少检查（由 `verifier` 降级为 Medium）。
  - `ContextMenuX/Common.Controls/MyListBox.cs:118,203,506`（行宽未减滚动条、悬停颜色硬编码、匿名 `Resize` 事件未退订）、`MyToolBar.cs:52,96,128`（`Opacity` 整数除法、`SelectedIndex` 绕过 `CanBeSelected`）、`ElevatedFileDroper.cs:85-86`、`RegistryEx.cs:57-66`（无 `\` 根路径抛越界）、`ResourceIcon.cs:119-130,196`、`IniReader.cs:42,57-83`、`UAWebClient.cs:35,123`。
- **UI 异常处理、释放、状态同步与本地化**：
  - 未 `Dispose` 资源：`SendToItem.cs:22-37` / `WinXItem.cs:22-33`（`ShellLink`）、`ShellExecuteDialog.cs:146`（`ToolTip`）、`ShellList.cs:715`（`SelectDialog`）。
  - 缺少 `try/catch`：`DictionariesBox.cs:63-95`、`AppSettingBox.cs:107-111`、`RuleItem.cs:463-532`（`NumberIniRuleItem`/`StringIniRuleItem`）、`ITsiGuidItem.cs:41`、`GuidBlockedList.cs:49`、`NewLnkFileDialog.cs:84-96`。
  - 状态与界面逻辑：`LanguagesBox.cs:444-455`（`TranslateForm` 中 `txtOld.TextChanged` 抢先覆写 `EditingDic` 及静态状态串台）、`EnhanceMenusList.cs:145`（读取 `"Text"` 而非 `"Value"`）、`NewShellDialog.cs:137-144,172`（勾选 `chkSE` 仍强校验 `ItemCommand`，`ScenePath == null` 时 NRE）、`IEItem.cs:43-53`、`ITsiGuidItem.cs:93`。
  - 本地化与元数据：`languages/zh-TW.ini` 缺失 11 个键且含过期键；`languages/pt-BR.ini` 与 `ru-RU.ini` 为 UTF-16 LE BOM + CRLF 且存在双倍空行；`languages/ar-DZ عربية` 源文件无 `.ini` 后缀且含双倍空行；10.x 新增 UI 存在多处硬编码中文；`Update.ini:3-4` 仍为过期 `Version=1.0.0.0` 且未被代码引用；`AppConfig.cs:21-33` 仍指向 `BluePointLilac/ContextMenuManager`。
- **测试套件与文档漂移**：
  - `ContextMenuX.sln:6` 未纳入 Smoke 工程；`MigrationSmoke --language` 仅测 `en-US` 与 `ar-DZ` 且仅断言 1 个字段；`NavigationSmoke` 的 `MeasureCycles` 无断言且 `Invoke-Validation.ps1` 默认跳过；`ConfigMigrationSmoke`/`IniWriteSmoke`/`RegistrySafetySmoke` 在条件不满足时静默 `SKIP`。
  - `tools/CleanMachineTest/GuestSmoke.ps1` 存在默认 ZIP 名过时、未检出额外未记录文件、预写 `Config.ini` 跳过首次启动、超时后遗留进程等缺陷。
  - 文档状态不一致：`docs/audit/11_FULL_CODE_REVIEW.md` 缺少已由 `10_REMEDIATION_TRACKER.md` 取代的标识；`docs/features/10_X_FEATURE_PROGRESS.md`、`docs/migration/CLEAN_MACHINE_RESULT.md`（未覆盖含 `ShellLauncher` 的 `10.0.0` 构建）与 `docs/ContextMenuX_开发与迁移实施方案.md` 内容过期。

### Low
- `ShellLink.cs:234`（`HotKey` 拒绝 `Keys.None`、终结器线程调用 `FinalReleaseComObject`）、`FormExtension.cs:18-21`、`MessageBoxEx.cs:126`、`ReadOnlyTextBox.cs:29-31,67-69`、`TextBoxExtension.cs:33`、`IconDialog.cs:22-24`、`MySideBar.cs:116`、`HighDpi.cs:41`。
- `GuidInfo.cs:31-36` 非线程安全字典缓存；`XmlDicHelper.cs:88,137-150` 解析边界；`ObjectPath.cs:93,154-167`；`DirectoryOperations.cs:29-30`；`ShellNewSorting.cs:69-144`（直写 `RegistryKey` 锁）；`GuidBlockedItem.cs:107-110`；`FoldSubItem.cs:123`；`SendToList.cs:16` / `WinXList.cs:132`；`ShellList.cs:950`；`ITsiTextItem.cs:44-49`；遗留未用文件（`App.config`、`Settings.*`、`README*.md` 尾行链接）。

---

## 三、核验剔除的误报（Verifier Filtered）

1. **`ShellNewList.cs:177-194` `async void` 经由 `ShowOpenWithDialog` 崩溃（已剔除）**：`ExternalProgram.ShowOpenWithDialog`（`167-184` 行）已用 `try/catch(Exception)` 完整包裹并弹窗，仅 `await` 前的同步代码缺少保护。
2. **`ExternalProgram.JumpExplorer` 未捕获 `OpenDirectory` 异常（已剔除）**：`JumpExplorer`（`117-130` 行）已捕获 `Win32Exception or InvalidOperationException`，仅直接调用 `OpenDirectory`/`OpenWebUrl` 的路径缺少保护。
3. **`MainForm.FirstRunDownloadLanguage` 未检查 `IsDisposed`（已剔除）**：`LanguagesBox.ShowLanguageDialogAsync`（`224, 246` 行）在两个 `await` 后均检查了 `if(IsDisposed) return;`，`MainForm.cs:584-587` 也检查了 `!IsDisposed && !Disposing`。
4. **细节/分类修正**：`pt-BR.ini` 与 `ru-RU.ini` 为 CRLF 而非 LF（问题在于双倍空行）；`DesktopIni.GetLocalizedFileNames` 不会抛 `ArgumentNullException`；`RegistryTreeOperations.Normalize`/`Parse` 无子键前缀限制属于通用树备份工具的预期设计。

---

## 四、优先修复建议

1. **P0（安全与崩溃边界）**：修复 `FileOperations.Normalize` 正斜杠 UNC/设备路径与尾随斜杠前缀检查；在 `IniWriter.SetValue` 统一拦截 `\r`/`\n` 并补齐 `DesktopIni.SetLocalizedFileNames` 空值守卫；修正 `WinXHasher.SHCreateItemFromParsingName` 返回类型为 `void` 并检查 HRESULT；为语言包更新补充 SHA/大小强制校验、安全路径检查并移除静默降级下载。
2. **P1（稳定性与 UI 防护）**：补全 `ShellList`、`ShellItem`、`OpenWithItem`、`ExternalProgram` 的异常捕获与资源释放；修复 `RichTextBoxExtension` 与 `FileExtension` 边界处理；改用命名 `Mutex` 实现 `SingleInstance`。
3. **P2（验证闭环与打包清理）**：清理 `dist/` 与 `artifacts/` 的过期产物；在 `Publish-Portable.ps1`、`Invoke-Validation.ps1` 与 CI 中增加便携包内 `ContextMenuX.exe` 与 `ContextMenuX.ShellLauncher.exe` 的实际启动冒烟验证，并更新干净 Win10 x64 虚拟机验收记录。

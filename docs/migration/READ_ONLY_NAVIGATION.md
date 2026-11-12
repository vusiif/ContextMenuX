# 只读路径整改与 .NET 10 主界面运行回归

## 最新补充：真实快捷方式与控件渲染（2026-11-03）

后续已将 SendTo/WinX 的空测试目录替换为四个真实 COM 创建的 `.lnk` 夹具：两个 SendTo（含只读文件），两个标准编号 WinX，均包含中文/空格路径及中文参数。测试先执行保存/重新加载、描述编辑/显式 Save/再次加载，确认普通文件可编辑，再对一个 SendTo 文件设置只读属性。

该测试实际复现旧 ShellLink.Load 的 STGM_READWRITE 在只读 `.lnk` 上抛出 E_ACCESSDENIED，导致 SendTo 页面加载失败。应用代码已改为 STGM_READ：扫描只需读取；保存仍由显式 Save 发起。本机重测已通过：目标路径（忽略 Windows 大小写规范化）、中文描述/参数往返一致；两个 SendTo 和两个 WinX 项均实际加载；浏览及渲染前后递归比较文件名、内容 SHA256、修改时间和属性均一致。33 页导航、刷新和六处注册表快照对比再次通过。

测试进程实际显示了主窗口；`wgc-window-screenshot` 捕获在 CreateForWindow 阶段失败，HRESULT 为 `0x8007000E`。`--doctor` 显示交互会话、WGC 和 D3D11 均可用，`--list` 能枚举到正常尺寸的唯一测试窗口；未提升截图权限，也没有将其定性为应用故障。

随后通过 WinForms DrawToBitmap 输出并人工查看以下三张**控件渲染图，非 WGC 窗口截图**：

- `artifacts/ui-review/sendto-20261103-204852.png`
- `artifacts/ui-review/winx-20261103-204853.png`
- `artifacts/ui-review/settings-20261103-204853.png`

当前系统 DPI 150%，渲染尺寸 1297×971，SendTo/WinX 的中文文字、图标、开关以及设置页主要布局没有明显遮挡。测试工具现在与实际入口使用相同的默认字体。渲染图的状态栏版本/产品来自 MigrationSmoke 入口程序集，不能作为实际应用版本或独立 EXE 的视觉验收证据。

实际执行：

```powershell
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --navigation --preview
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --navigation --render-dir=C:/Users/IceLolly/Music/Rider/ContextMenuX/artifacts/ui-review
```

两次修复后执行均退出 0。预览进程已自动退出；源码只修改 ShellLink 的加载模式，额外改动集中在测试工具。日志保留 `ContextMenuX/obj/shortcut-{navigation,render,debug,release,restore,publish}.log`。独立测试 profile 清理，渲染图和日志作为验收证据保留。自包含目录及 SHA256SUMS 随本轮修复更新。

尚未覆盖真实窗口像素截图、Windows 11、无全局 .NET 干净机、真实用户目录中的全部第三方快捷方式、实际系统菜单写入及恢复。以下为本轮扩充之前的测试记录，其中“空目录/未显示”的状态由本节更新。

日期：2026-11-03。接续 [NET10_MIGRATION.md](NET10_MIGRATION.md)，保留工作区既有迁移改动，未提交 Git。

## 修改范围

- RegistryEx.GetRegistryKey 不再隐式调用权限接管；只读和普通写入打开均按调用者既有权限执行。访问拒绝继续抛出，不伪装成成功或自动修改 ACL。
- 删除 ShellList、子菜单列表及 StoreShellItem 构造中的 TakeRegKeyOwnerShip/TakeRegTreeOwnerShip 调用。仍保留 SendToItem 的显式编辑接管逻辑，尚未完成其权限策略重构。
- SubCommands 子菜单读取不再以 create=true 打开 CommandStore；键缺失时显示无效引用，不创建系统键。缺失 SubCommands 字符串按空值处理。
- 新建菜单的排序锁键缺失时返回未锁定，不再对 null 调用 GetAccessControl。
- WinX 列表加载只枚举快捷方式，不再调用重命名/desktop.ini/快捷方式保存逻辑；目录缺失时允许空列表。
- WinX 原有交换排序依赖两位数字前缀。符合 `NN - Name.lnk` 且前缀唯一的组保留排序按钮；其他组隐藏排序按钮。此次不自动“修复”名称，也没有实现任意名称的安全重排。显式新增的按钮同样检查此条件。

## 实际验证

主执行者在 Windows 10.0.19045、x64、.NET SDK 10.0.403 / Desktop 10.0.14 环境执行：

```powershell
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --navigation
```

退出码 0，日志：`ContextMenuX/obj/navigation-smoke.log`。

- 原有资源、ANSI/UTF-8、基础窗口和输出文件 Smoke 通过。
- WinX 枚举夹具的文件名、修改时间、属性、SHA256 均未变化；标准、非标准、重复编号三种排序判断通过。
- 构造真实 MainForm，创建原生窗体句柄，通过 JumpItem 调用遍历 33 个非分隔导航条目，再调用 RefreshApp，全部完成且工具栏/侧栏选择状态匹配。
- 遍历范围含常规 14 页、类型 8 页、规则 7 页、关于 4 页：文件/目录/背景/磁盘/所有对象/此电脑/回收站/库/新建/发送到/打开方式/WinX，lnk/UWP lnk/EXE/自选格式/感知类型/目录类型/未知格式/菜单分析，以及增强/详细编辑/拖放/公共引用/自选路径/GUID 锁/IE、设置/语言/字典/关于。
- 遍历前后递归采样以下 6 个注册表位置，比较 Owner、DACL、原始值名称/类型/内容与键存在状态，结果一致；使用 DoNotExpandEnvironmentNames 保留 ExpandString 原始内容。采样权限拒绝会令测试失败，不当作空结果。

```text
HKCR\*\shell
HKCR\Directory\shell
HKCR\Directory\Background\shell
HKCR\Folder\shellex
HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell
HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew
```

测试将 APPDATA/LOCALAPPDATA 仅在测试进程内指向工具输出目录下的独立 profile；发送到和 WinX 页面使用空测试目录。注册表读取来自宿主真实菜单，未创建或写入注册表测试键。没有调用 Updater、菜单编辑或 Explorer 重启，也没有关闭真实应用。

这验证了控件初始化与页面加载，**没有显示完整窗体做人工视觉验收**；空文件目录也不能替代真实 SendTo/WinX 快捷方式、完整 COM 行为测试。六处注册表快照不能代表所有系统位置、ACL/权限拒绝矩阵或所有第三方扩展。

## 构建和发布

Debug/Release 构建、目录自包含发布日志保存在 `ContextMenuX/obj/navigation-{debug,release,restore,publish}.log`。两个既有告警仍为 UTF-7（SYSLIB0001）和 WebClient（SYSLIB0014）。发布目录沿用 `artifacts/ContextMenuX-net10-win-x64/`，本轮更新发布内容及完整 SHA256SUMS.txt。

最终 Debug/Release 增量构建均退出 0（增量未重编译时显示 0 warnings）。发布重编译时保留上述两条源码告警，另有 NU1900：本机沙盒无法连接 NuGet 漏洞数据接口。运行时包已从本地缓存还原，publish 退出 0；漏洞数据检查状态为未知，未关闭该检查。测试进程已退出，本次独立 profile 已清理，保留执行日志。

## 未完成

- Windows 11、未安装全局 .NET 的干净机启动、多 DPI 与视觉截图。
- 实际菜单启禁/编辑/删除/恢复、文件排序、权限拒绝和故障注入。
- 写入备份和补偿闭环、SendTo 显式权限接管及最小提权。
- 任意名称的 WinX 组重排；当前仅对符合旧交换命名约定的组启用按钮。

历史审计中的扫描接管和 WinX 自动重命名已在本轮改动；其他审计风险不能据此关闭。

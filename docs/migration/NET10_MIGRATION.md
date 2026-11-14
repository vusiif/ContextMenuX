# .NET 10 迁移结果

> 2026-11-13 最新：已先本地提交 `6a44418`（未推送），后续增强 ShellEx 状态/创建/移动保护仍在工作区。140 项 HKCU、33 项命令、18 项历史、33 页导航及 Debug/自包含发布通过。285 文件（不计清单），当前 DLL SHA256 `B905D12AEB6113FCB30D75A19BA4565DE231A7762AD09E7B8474B57B9E4F34A9`。详见 [最新交接](../audit/08_EXECUTION_BACKLOG.md)，真实系统矩阵仍待验收。

> 2026-11-13 最新增强批次：增强 Shell 整树与脚本先计划、分资源快照并关联历史。122 项 HKCU、44 项文件、33 项命令、18 项历史、33 页导航及 Debug/自包含发布通过。285 文件（不计清单），DLL SHA256 `E7E603599001D1E085727D8BC50A29EEBB2BB3C5CBD25CA188C3ACC535DC9329`。后续改动尚未提交，真实系统矩阵未验收。见 [最新交接](../audit/08_EXECUTION_BACKLOG.md)。

> 2026-11-13 最新：先本地提交 `fbb6fd7`（未推送），后续脚本快照、ShellNew 配置删除及原始路径别名检查改动仍在工作区。107 项 HKCU、44 项文件、27 项目录、33 项命令、17 项历史、33 页导航及 Debug/自包含发布通过。发布目录 285 文件（不计清单），DLL SHA256 `813F2A8BD47F75696EE8020C2E5713A9CD88D8743668377F8E3727BD53054A87`。详见 [最新交接](../audit/08_EXECUTION_BACKLOG.md)，下方旧哈希为历史结果。

> 2026-11-13：IE MenuExt 接入创建与撤销；子菜单加载自动补写已移除，增强 XML 显式写值接入历史。102 项 HKCU、33 项命令、17 项历史、33 页导航及 Debug/自包含发布通过。当前 285 文件（不计清单），DLL SHA256 `89632CB1953909ABEE751F2D993DCA364C750AC93EDA4D0A20A48CCFA7B1A408`。后续改动尚未提交，真实系统菜单/Win11/新版 VM 写入未验收，见 [最新交接](../audit/08_EXECUTION_BACKLOG.md)。

> 2026-11-11 最新批次：OpenWith 和 ShellNew 创建已接入计划、完成记录与撤销；关联补写单独记录。90 项 HKCU、32 项命令、17 项历史及 33 页导航通过，Debug/自包含发布通过。285 文件（不计清单），当前 DLL SHA256 `EB60FE7838320E7E0A30C0DBD13774A4AB22EF13E9ECCFD5B6757C1BB9C29E0D`。改动尚未再次提交，详见 [最新交接](../audit/08_EXECUTION_BACKLOG.md)。以下记录与哈希保留历史含义。

> 2026-11-11 最新：上阶段已提交推送 `a868de0`，随后新建 Shell 菜单接入计划及撤销（后续改动尚未提交）。75 项 HKCU、31 项命令、17 项历史、33 页导航通过；Debug/自包含发布通过。当前 DLL SHA256 `110A937928053ACD3FF2E7CE00886E2DC9DFC7B7A16BBA5D3B5DE3ADCAB79C19`，285 文件（不计清单）。见 [新建功能边界](../security/REGISTRY_CREATION_OPERATIONS.md) 与 [交接顶部](../audit/08_EXECUTION_BACKLOG.md)。真实 HKCR/Win11/新版 VM 写入未验收，以下旧哈希保留历史含义。

> 2026-11-11：目录组和两处恢复默认已接入有边界的目录快照，WinX 删除取消问题已修复；27 项目录、35 项文件、31 项命令、15 项历史及 33 页导航通过。当前发布 DLL SHA256 为 `4D42DAF68BAB61B077518AB89A2C7444BA88B28899ECB82DC705379D3F715EB2`，目录仍为 `artifacts/ContextMenuX-10.0.0-win-x64/`。详见 [目录操作范围](../security/DIRECTORY_OPERATIONS.md) 与 [最新交接](../audit/08_EXECUTION_BACKLOG.md)；真实 VM 写入尚未验收。

> 最新文件恢复批次：35 项文件、31 项命令、15 项注册表历史、33 页导航通过，Debug/自包含发布通过；当前 DLL SHA256 `EE53F039596336C887931A50490DE7728DB2C65F97ED90A212E23544516324DF`。详见 [文件恢复范围](../security/FILE_OPERATIONS.md) 和 [交接顶部](../audit/08_EXECUTION_BACKLOG.md)。下面旧哈希与测试归档保持历史含义，不能代替当前版本的 VM 写入验收。

> 2026-11-10：新版名称已落实为 ContextMenuX 10.0.0，发布目录改为 `artifacts/ContextMenuX-10.0.0-win-x64/`。新增单值快照与恢复；61 项集成、31 项命令、15 项历史 UI、33 页导航通过，Debug/自包含发布通过。当前 DLL SHA256 `A485A2E88B05F2E54C7F1D4495C1DA32B0D222019853B4AB10555FA6E533028D`。真实 VM 写入尚未验收。下文保留旧版本名称和批次结果，当前以 [执行交接顶部](../audit/08_EXECUTION_BACKLOG.md) 为准。

> 2026-11-09：新增命令编辑与操作历史恢复界面，31 项命令、13 项历史、33 页导航检查及 Debug/自包含发布通过；完整 4.0 仍在实施。当前 DLL SHA256 为 `9E93E335A0AA3CD042F500D378EE535610BB10FF1D880C51A7077E9807377B32`，详见 [功能进度](../features/10_X_FEATURE_PROGRESS.md) 和 [执行交接顶部](../audit/08_EXECUTION_BACKLOG.md)。下文保留旧批次 hash 和历史证据，不能用于标识当前新版。

> 当前开发目录已继续加入首批树级写入保护与数据恢复，24 项专用 HKCU 断言和导航通过，见 [REGISTRY_TREE_OPERATIONS.md](../security/REGISTRY_TREE_OPERATIONS.md)。本轮发布的 DLL SHA 为 95E1C0D2…09DA2；下述 Tiny10 结果仅属于原始干净机归档，不代表新版写入路径已在 guest 验收。

> 干净机后续结果：Tiny10 19044 无全局 .NET 环境下已由用户人工启动，主执行者独立查看实际主界面截图；人工启动检查通过，自动化启动链和完整功能仍待验证，见 [CLEAN_MACHINE_RESULT.md](CLEAN_MACHINE_RESULT.md)。

> 2026-11-03 更新：已继续整改扫描权限接管和 WinX 加载写入，并完成 MainForm 的 33 页导航及六处注册表快照对比。当前结果见 [READ_ONLY_NAVIGATION.md](READ_ONLY_NAVIGATION.md)。以下为 2026-11-02 的迁移基线记录，其中旧“未修复/未验证”状态按新报告更新；发布包和 SHA256SUMS 已重新生成。

日期：2026-11-02。基线：`e101b63a0c9deacd64436bb69c36974c872167b8`。用户明确决定跳过方案的阶段顺序，先迁移运行时。本轮完成工程转换、必要兼容修复、资源/基础窗口检查与目录发布；未提交 Git。

## 已实施

- 原单项目转换为 SDK-style，目标 `net10.0-windows`、Windows Forms、x64。保留命名空间、图标、requireAdministrator manifest、手写程序集标识和版本 3.3.3.1；4.0 产品版本与运行时迁移分开。
- 使用 SDK 默认源文件/资源包含；仅排除未使用的空 Framework Settings 生成类与 Framework App.config。没有删除原始配置/资源文件。
- 旧 xcopy/del 构建事件替换为 MSBuild 内容项，同时支持构建和发布；不回写源码中的中文语言文件。保留 9 个语言目录文件（其中阿拉伯语文件无 .ini 扩展名）、4 个 Web 字典、LICENSE；输出中文取内置 AppLanguageDic.ini。
- 移除 PresentationFramework 依赖，用桌面 Graphics 获取系统 DPI，入口显式 SystemAware；保留原默认字体和手工缩放策略。只对纯代码构造控件抑制 WFO1000 设计器序列化规则，其余告警保留。
- 替换 Delegate.BeginInvoke/EndInvoke，保留 WinForms Control.BeginInvoke。自动字典更新由 Task 调度，异常写 Trace。同步字典请求行为暂保留。
- 停用指向上游 Framework EXE 的应用在线升级；保留字典更新，手动检查会提示应用需手动更新。
- 目录/URL 启动显式使用 Windows shell；URL 保留原始 query/fragment，不再整体替换转义符。移除强制旧 TLS 协议位。
- 注册 CodePagesEncodingProvider，非 UTF-8 文本保留 Framework 的 Windows ANSI 回退，避免现代 Encoding.Default 变 UTF-8 导致旧字典乱码。
- 基础窗口测试发现 MySideBar 构造时 CreateGraphics().Clear 触发 GDI+ ExternalException；删除提前绘图，沿用 Refresh 的背景重绘。没有重写侧栏布局。
- 新增项目级 NuGet.Config（官方源）、Portable-win-x64 发布配置、无菜单副作用的 MigrationSmoke 工具及中英文构建说明。

## 独立执行证据

本机：Windows 10.0.19045、x64，SDK 10.0.403，Desktop Runtime 10.0.14。以下均为主执行者实际命令结果，无外部 Agent 报告。

| 检查 | 结果 |
|---|---|
| `dotnet build ContextMenuX.sln -c Debug` | 通过，0 errors，2 warnings |
| `dotnet build ContextMenuX.sln -c Release` | 通过，0 errors，2 warnings |
| `dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release` | 退出码 0：ANSI/UTF-8 检测、30 项资源（25 图片 + 5 文本）、基础 MyMainForm HWND、输出文件均通过；DPI 比例 1.5 |
| `dotnet restore ContextMenuX/ContextMenuX.csproj -r win-x64 -p:SelfContained=true --packages artifacts/nuget-packages` | 沙盒内 TLS/SSPI 失败；获自动批准后在沙盒外从官方源实际还原成功；未关闭证书校验或更改系统代理/杀软 |
| `dotnet publish ContextMenuX/ContextMenuX.csproj -c Release -p:PublishProfile=Portable-win-x64 --no-restore` | 退出码 0，自包含目录生成成功 |
| 发布配置检查 | runtimeconfig 无共享 framework 要求，includedFrameworks 为 NETCore.App/WindowsDesktop.App 10.0.14；coreclr/hostfxr/hostpolicy/WinForms DLL 均存在 |
| 内容与完整性 | 发布 DLL 与 RID Release 输出 SHA256 一致；中文语言文件与内置源文件 SHA256 一致；旧 Framework dll.config 未发布 |
| `git diff --check` | 通过；Git 另有既有用户级 ignore 访问警告及 CRLF 提示 |

日志在被忽略的 `ContextMenuX/obj/migration-{debug,release,smoke,restore,publish}.log`。这些是本机可再生产物，不是需要提交的源码。

## 产物

`artifacts/ContextMenuX-net10-win-x64/`：285 个文件，约 118.26 MiB（不含新生成的 SHA256SUMS.txt）。该目录携带运行时，分发时必须完整复制；这是目录版，不是单 EXE 版。

每个发布文件的 SHA-256 已写入目录内 SHA256SUMS.txt。EXE SHA-256：`f04c08617c456d9927f5d40347975f30092bc3ecab8a4e0ea30459c4324acd5f`。运行时代码在 DLL 中，单独 EXE 的哈希不能证明整个发布内容；应核对完整清单。

## 必须保留的限制

- 现有 UTF-7 检测和 WebClient 分别产生 SYSLIB0001、SYSLIB0014，尚未进行全面网络层替换。
- 未运行完整 MainForm、菜单扫描、菜单启禁/删除/恢复、Explorer 重启或在线字典更新。Smoke 仅创建公共基础窗体，没有触发应用启动路径或菜单加载。
- 旧扫描接管 Owner/DACL、WinX 加载改写文件、写入备份闭环等问题仍按 [注册表审计](../audit/03_REGISTRY_SECURITY.md) 和 [Shell 审计](../audit/04_SHELL_COMPATIBILITY.md) 记录；本轮没有将其标成已修复。
- 尚未验证 Windows 11、多 DPI 切屏、干净机无需安装 .NET 的实际启动、主 UI 外观和全部原功能。产物携带运行时的结构检查已通过，不等于干净机运行测试。
- 卡巴斯基曾删除一个 obj/Debug 编译 DLL，用户处理排除后授权继续；随后检查和构建已通过。没有对告警做误报定性，也没有更改杀软设置。

下一步宜在可恢复的 Windows 测试环境验证完整启动与导航；在宿主启动扫描前，应先处理或隔离已确认的读取副作用。

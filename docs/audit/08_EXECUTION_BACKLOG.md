# 执行顺序与交接

提交说明：用户已授权先提交并推送当前源码、测试工具和项目文档，再继续实现。下文“未提交”描述保留其记录时点含义，当前 Git 状态以实际提交历史为准。`.sandbox-test/`、bin/obj、artifacts 和本机快照结果不纳入提交。

## 当前状态（2026-11-11，10.0.0 目录组与恢复默认）

目录快照版本 2 已实现，旧文件版本 1 保持兼容。WinX 组的新建、改名、显示、删除、恢复默认，以及发送到整页恢复默认已接入；不再直接递归删除目录，按声明边界和条目清单处理。成功记录可在整树现场匹配时恢复，失败目录只提供副本提取，保留部分现场和额外文件，不把失败现场当成可自动覆盖的成功输出。详见 [DIRECTORY_OPERATIONS.md](../security/DIRECTORY_OPERATIONS.md)。

取消 WinX 删除现在通过明确结果传回外层菜单，不改文件、不移除组或子项行；成功后才清理行。组改名更新子快捷方式路径，点号名称完整保留，打开目录使用当前路径。目录操作限制：非驱动器根、声明边界内的 1–2 个互不重叠目录，最多 16 层/1024 条/64 MiB，不接受重解析点或末尾空格/句点路径别名。

主执行者实跑：**27 项目录、35 项文件、31 项命令、15 项注册表历史检查通过**；33 页导航/刷新通过，六处注册表 Owner/DACL/数据与四个快捷方式不变。包含实际 WinX 菜单取消/确认、带点组名和子项路径、同名文件模板覆盖、只读 INI/空目录恢复、整个发送到式边界替换、越界/深度限制、部分失败保留和副本提取。已看 150% 目录历史控件渲染图，非 WGC 截图。旧 61 项 HKCU 结果未重复执行；没有触碰真实 SendTo/WinX/Default 目录或 guest。

Debug、自包含发布及 diff 检查通过。发布目录 `artifacts/ContextMenuX-10.0.0-win-x64/`，285 文件（不计清单），DLL 与 RID 构建一致，SHA256 `4D42DAF68BAB61B077518AB89A2C7444BA88B28899ECB82DC705379D3F715EB2`；SHA256SUMS 已更新，旧 Tiny10 ZIP 的 F9C8DB65…CFFD 未变。保留 UTF7/WebClient 已有告警与 NU1900。摘要 `ContextMenuX/obj/feature-checks-result.json`。

目录/文件测试结果与清理证据在 `tools/MigrationSmoke/bin/Release/net10.0-windows/{directory,file}-safety-results/`；专用 GUID 夹具和命令/历史/导航临时 profile 已清理，保留必要快照、结果和含实际控件备份的专用 profile。目录渲染图 `artifacts/ui-review/10.0-directories/`，测试产物不提交。没有后台测试或外部 Agent，未提交 Git。

下一步：底层直接 RegistryKey 写入、整体新建/撤销和其他取消/失败结果回归，再做机制能力、现代菜单发现、文案/CI及真实 VM/Win11 验收。独立 SendTo 目录项删除/图标未全面开放；ACL/Owner、ADS、硬链接和完整 NTFS 语义未实现，不称完整 10.0 已完成。旧 guest 现场保持不变。

## 上一批状态（2026-11-10，文件与快捷方式恢复）

本批新增 `FileOperations` 与文件历史界面，设置页“操作历史 / 恢复…”现在弹出注册表/文件历史菜单。发送到/WinX 的已接入文件修改、删除、创建、换组和排序会保存普通文件与相关 desktop.ini 的修改前快照，支持校验后的原位恢复或提取副本。当前值/文件外部变化时拒绝覆盖，预检失败不把外部状态登记成应用操作结果。范围、未覆盖项见 [FILE_OPERATIONS.md](../security/FILE_OPERATIONS.md)。

实际 **35 项文件检查通过**，含真实 COM/SendTo/WinX 控件、INI/字节/时间属性恢复、排序恢复、故障与预检外部变化；31 项命令、15 项注册表历史、33 页导航也通过，导航中六处注册表及四个快捷方式不变。已查看 150% 文件历史控件渲染图。原 61 项注册表写入结果沿用上一批，本批未重复不相关的 HKCU 测试。移除发送到图标中的最后一个 TakeRegTreeOwnerShip 调用，已检索确认辅助类之外无接管调用；并修复 WinX 最后一项无法上移及另一项名称丢失的排序问题。

最终 Debug 构建、自包含发布及 diff 检查通过；`artifacts/ContextMenuX-10.0.0-win-x64/` 仍为 285 文件（不计校验清单），发布 DLL 与 RID 构建一致，SHA256 `EE53F039596336C887931A50490DE7728DB2C65F97ED90A212E23544516324DF`，SHA256SUMS 已更新。旧 Tiny10 ZIP 的 F9C8DB65…CFFD 未变。保留 UTF7/WebClient 旧告警和 NU1900。摘要 `ContextMenuX/obj/feature-checks-result.json`；文件测试结果/清理证据在 `tools/MigrationSmoke/bin/Release/net10.0-windows/file-safety-results/`（不提交）。GUID 文件夹具及命令/历史/导航临时 profile 已清理，保留必要快照、结果和文件测试 profile（包含实际控件备份），渲染图在 `artifacts/ui-review/10.0-files/`。

下一步优先目录组与整页恢复默认（含取消处理）、底层直接 RegistryKey 写入和整体新建/撤销，再推进其他核心动作、现代发现及 VM 验收。发送到目录属性/删除/图标按钮当前禁用，目录级恢复不属于本批；WinX 组和“恢复默认”旧路径仍待接入。完整 NTFS/ACL/硬链接、Win11/真实 Shell 写入未验收，不能称完整 10.0 已完成。guest 未操作，没有后台测试或外部 Agent，未提交 Git。

## 上一批状态（2026-11-10，版本与注册表单值恢复）

用户已将新版名称确定为 10.x，X 兼指扩展与罗马数字 10。程序集/文件版本改为 10.0.0.0，informational/MSBuild Version 为 10.0.0，主窗口标题和中文关于说明同步；当前发布目录改为 `artifacts/ContextMenuX-10.0.0-win-x64/`，旧基线归档不改。功能文档已更名为 [10.x 功能进度](../features/10_X_FEATURE_PROGRESS.md)，原总方案保留旧名称并加最新决策说明。

新增单值快照与恢复，Controls 原静态 Registry.SetValue 调用迁移至 RegistryEx.SetValue，DeleteValue 包装同步保护；恢复单值不覆盖无关值，当前值被外部改变时拒绝覆盖。历史界面支持新格式单值快照，旧树格式保持兼容。详情与剩余范围见 [REGISTRY_VALUE_OPERATIONS.md](../security/REGISTRY_VALUE_OPERATIONS.md)。实际 61 项 HKCU 专用树集成断言、31 项命令、15 项历史 UI、33 页导航通过；后者的六处注册表和四个快捷方式不变。真实 HKCR/ACL/VM 写入矩阵仍未验收，不宣称全部写入已保护。

最终交付：Debug 构建、Release 集成测试及自包含发布退出 0；新目录 `artifacts/ContextMenuX-10.0.0-win-x64/` 共 285 个文件（不计 SHA256SUMS），DLL 与 RID 构建一致，SHA256 `A485A2E88B05F2E54C7F1D4495C1DA32B0D222019853B4AB10555FA6E533028D`。发布文件元数据 ProductVersion=10.0.0、FileVersion=10.0.0.0，完整校验清单已生成；旧 Tiny10 ZIP F9C8DB65…CFFD 未变。汇总 `ContextMenuX/obj/feature-checks-result.json`。保留 UTF7/WebClient 旧告警与 NU1900（NuGet 漏洞数据未完成检查）。

最终 61 项测试的精确 GUID 根见 `.sandbox-test/results/registry-safety-10/result.json` 与 `cleanup.json`，已另行只读核实不存在。临时工具 profile、损坏文件及备份目录阻塞夹具已清理；保留必要备份/结果和 `artifacts/ui-review/10.0/` 渲染图。没有后台测试进程或外部 Agent，git diff --check 通过。测试产物不提交，不修改共享忽略规则。

下一步：底层直接 RegistryKey 写入与整体新建/撤销覆盖、文件/快捷方式恢复、显式接管整改和各页面核心动作回归，再推进机制能力与现代发现。guest 未操作，未提交 Git。下面保留历史版本记录。

## 先前状态（2026-11-09，原称 4.0）

用户最新要求按总方案完成 4.0，优先推进可用功能。本批新增命令编辑/静态校验/文本预览与快捷方式工作目录编辑，修复新建表单多参数被整段引用；设置页新增可见的操作历史/恢复按钮，显示校验树快照，支持向新位置或尚不存在的原物理位置恢复数据。详情及限制见 [10.x 功能进度](../features/10_X_FEATURE_PROGRESS.md)。

Release 命令功能 31 项、历史功能 13 项检查通过；最新 33 页导航和刷新、六处注册表与四个快捷方式不变检查通过，已查看 150% 控件渲染图。另保留 IE MenuExt 无参数脚本路径/URL 原始格式，避免命令引用修正改变非命令数据。历史测试未点击注册表恢复，不把旧 24 项树服务测试当作本批完整 UI 原位恢复验收。下一优先项为单值/文件编辑恢复闭环、核心写入动作回归，再推进机制能力、现代发现、文案和发布验收。完整 4.0 尚未完成，guest 不变，未提交 Git。

本批交付：Debug 构建与 win-x64 self-contained 发布退出 0，285 个文件，完整 SHA256SUMS 已重新生成，发布 DLL 与 RID 构建一致，SHA256 `9E93E335A0AA3CD042F500D378EE535610BB10FF1D880C51A7077E9807377B32`。旧干净机 ZIP 的 F9C8DB65…CFFD hash 未变。结果摘要在 `ContextMenuX/obj/feature-checks-result.json`；保留 UTF7/WebClient 旧告警与 NU1900（漏洞数据检查未完成）。测试 profile、GUID 历史夹具及重复临时渲染目录已清理，最终图保留于 `artifacts/ui-review/features/`。没有后台测试进程、未完成工具调用或外部 Agent。

## 先前状态（2026-11-03）

当前最新：首批注册表树级写入保护已实现，`RegistryTreeOperations` 接入 Copy/Move/Delete，强制数据快照+SHA、冲突/源变化校验、失败保留现场，并提供设置页备份图标右键“恢复数据到新位置”。不恢复 Owner/DACL，不宣称事务或整体回滚。24 项 HKCU GUID 专用树断言通过，树已清理，33 页导航回归通过；本轮不操作 guest。详情及未覆盖范围见 [REGISTRY_TREE_OPERATIONS.md](../security/REGISTRY_TREE_OPERATIONS.md)。单值写入、显式接管、真实 ACL/Win11/VM 写入验收仍待做。以下保留历次迁移和 VM 状态；当前新的发布目录与旧干净机归档不可混淆。

交付校验：新发布目录 285 文件，DLL SHA256 `95E1C0D2D8E0C3A66892EA0802E66EA2BFB57598DFCD593F931A621F44709DA2`，完整 SHA256SUMS 已更新。旧 F9C8DB65…CFFD 干净机 ZIP 保留未变。测试根已独立核实删除，临时 profile 与旧测试快照清理；必要证据在 `.sandbox-test/results/registry-safety/` 和 `ContextMenuX/obj/registry-safety-*.log`，不提交这些测试产物。没有未完成工具调用或后台 Agent。

最终更新：用户已在 Tiny10 人工启动应用，主执行者通过 VMware helper 导出并独立查看 `manual-main-window.png`，确认“Windows右键管理”实际主界面和文件菜单列表显示。结合无全局 .NET、285 项文件校验，**该 Tiny10 19044 的人工启动通过**。自动化启动失败记录保留，未伪造成功回执/PID/退出码；正常退出、标准 Win11、系统菜单写入恢复仍未验证。当前应用现场保留，不自动关闭或 Restore。详情见 [CLEAN_MACHINE_RESULT.md 最终确认](../migration/CLEAN_MACHINE_RESULT.md)。下文为历史状态。

最终交接：重新 Restore 后 Stage 已实际完成（attempt `0e6cf8a5-beb3-48ca-899b-18db2fa70972`，285 项文件、无全局 .NET、无应用 PID），helper uncertain=false、Offline。等待用户在 Tiny10 内人工启动 `C:\vm-test\ContextMenuX-net10-clean\app\ContextMenuX.exe` 核对权限/窗口；**不要再次自动 Launch 或 Restore**，保留该现场。详见 [CLEAN_MACHINE_RESULT.md](../migration/CLEAN_MACHINE_RESULT.md)。当前没有后台 Agent 或未完成的工具调用，应用启动尚未通过。

干净机已实际测试：Tiny10 19044 无全局 .NET、ZIP hash 和全部 285 项文件通过；首次 PowerShell 5.1 UTF8 清单问题已修正。后续启动返回“操作被用户取消”、未取得 PID，vmrun 90s 超时；已导出新回执和截图，再恢复 clean-base 清除 uncertain。**不得标记干净机启动通过**。详情及人工诊断目标见 [CLEAN_MACHINE_RESULT.md](../migration/CLEAN_MACHINE_RESULT.md)。当前仅重新 Stage 文件供 guest 内人工启动，不自动重复 Launch；没有外部 Agent 会话。

干净机测试已准备：生成 51,922,198-byte 便携 ZIP、带 hash/无全局 .NET 检查及 testId receipt 的 guest 启停脚本；仅做主机文件存在检查、ZIP 结构检查和脚本语法解析，未执行 VM helper。具体输入和流程见 [CLEAN_MACHINE_TASKCARD.md](../migration/CLEAN_MACHINE_TASKCARD.md)。恢复 Tiny10 clean-base 会丢弃 guest 当前变更，等待该动作的明确授权；尚无干净机执行结果，不得自动 Restore。

最新进展：SendTo/WinX 已使用四个真实 `.lnk` 夹具重测（中文路径/参数，其中一个只读），修复 ShellLink 以读写模式加载只读文件引发的页面异常。COM 保存重载、显式保存、33 页导航、六处注册表对比及文件哈希/属性/修改时间不变均通过；实际显示窗口，并查看了 150% DPI 的三张控件渲染图。WGC 窗口捕获失败（0x8007000E），不能将渲染图称为截图。详见 [READ_ONLY_NAVIGATION.md 最新补充](../migration/READ_ONLY_NAVIGATION.md)。测试进程已退出；仍未进行系统菜单写入、Win11 和干净机测试。下段保留前一次空目录测试时的状态。

已在既有 .NET 10 迁移上移除 RegistryEx、ShellList、子菜单及 Store 构造中的隐式权限接管，停止 WinX 加载时自动重命名；缺失 CommandStore/ShellNew 键按读取场景处理。MainForm 初始化、33 页导航、刷新、六处注册表 Owner/DACL/原始值快照一致和 WinX 文件枚举不变测试均实际通过。详细改动及覆盖限制见 [READ_ONLY_NAVIGATION.md](../migration/READ_ONLY_NAVIGATION.md)。保留 SendTo 的显式编辑接管，写操作恢复闭环仍未完成；文件菜单测试使用独立进程 profile 的空 SendTo/WinX 目录，未完成视觉/真实快捷方式/Win11/干净机验收。没有外部 Agent 或后台委派。产物继续更新到原 artifacts 目录；下文为历史状态。

## 后续迁移更新（2026-11-02）

用户明确覆盖原方案顺序，要求先迁移 .NET 10；原“等待审查后再修改”的安排已被该授权替代。当前已完成 SDK-style/net10.0-windows 转换、兼容修复、Debug/Release 编译、资源/编码/基础窗体 Smoke 与 win-x64 self-contained 目录发布。详细文件范围、真实命令、产物和未验证项见 [NET10_MIGRATION.md](../migration/NET10_MIGRATION.md)。

现有改动保留在 master 工作区，未提交。没有运行完整菜单扫描或写入测试；审计中的安全问题仍未解决。发布位于 `artifacts/ContextMenuX-net10-win-x64/`，携带 NETCore/WindowsDesktop 10.0.14 和 SHA256SUMS。后续不应重做阶段 0 或要求用户再次授权本轮迁移；优先按用户后续指示推进主 UI/菜单回归和安全整改。以下保留的是迁移前阶段 0 历史快照与原始建议。

## 当前状态

2026-11-02 完成阶段 0 首轮静态审计和环境检查，输出同目录 00–08 九份报告。HEAD 为 `e101b63a0c9deacd64436bb69c36974c872167b8`，分支 master。仅新增审计文档，不提交、不创建分支、不修改源码/工程/语言/资源/系统设置。

真实验证：111 个显式 C# 编译项与源文件一致；资源路径均存在；9 个语言文件；SDK/Desktop runtime/ref pack 存在。旧项目构建失败于 MSB3644（缺 Framework 4.0 引用包）；不是源码编译失败证据。`dotnet --info` 工作负载安装器异常未解决；`dotnet msbuild` 可启动并解析旧项目。

尚未验证：旧版启动、UI、所有注册表/文件行为、Win11、COM x64、.NET 10 编译、自包含发布及无运行时机器。阶段 0 的动态验收缺口必须保留，不以静态检索替代。

## 下一阶段最小任务包：阶段 1 旧版基线

输入：本目录报告和总方案第 30 节。范围限定基线文档、必要的可复现构建配置与无副作用检查；不同时重写架构/UI/业务操作。

1. 审查本轮 P0 发现；确认源码修改阶段的边界。按总方案第 18、1217、1268、1485 行，首次只执行审计，人工审查后再进入代码迁移。
2. 在后续实施开始时创建 `codex/migration-net10`（遵循当前环境分支前缀），基于固定 HEAD；不覆盖用户后续修改，不自行提交/tag。
3. 为旧版构建选择可追溯的 Framework 4.0 targeting pack / 旧编译工具链，或记录无法获得旧版基线并明确允许直接 SDK 转换；本轮不自动下载安装系统工具。
4. 原工程构建禁用有源码写回的 PostBuildEvent；保存编译器输出和资源布局校验；不要让 xcopy 覆盖 languages/zh-CN.ini。
5. 在隔离 Windows 环境建立可恢复快照，留存旧 UI 和主要页面行为；只读扫描会接管权限，不能在宿主直接运行建立基线。
6. 记录未能建立的基线及原因，再评审阶段 2 范围。

## 后续依赖与完成条件

| 阶段 / 任务 | 前置 | 范围 | 通过条件 |
|---|---|---|---|
| 2A SDK 转换 | 阶段 1 基线或明确记录缺口 | 单工程 net10.0-windows、WinForms、资源、版本和引用；不搬目录 | Debug/Release；输出资源保真 |
| 2B 运行阻塞 | 2A | 委托 async、配置、进程启动、DPI 兼容；关闭错误上游 EXE 更新入口 | VM 可启动、基本页面齐全；未知危险操作禁用 |
| 3 只读整改 | 2A，运行验证前可在同阶段分小补丁安全前置 | RegistryEx/ShellList/子菜单/Store 构造的接管；WinX 加载写文件 | VM 前后 Owner/DACL/值/文件一致；访问拒绝可解释 |
| 4 安全写入 | 3 | 预览、最小备份、类型保真、冲突校验、执行验证、日志、补偿；最小权限 | HKCU 专用树故障注入通过，VM ACL/拒绝测试通过 |
| 5 分层 | 2–4 | 渐进抽 Core/Windows，建立模型和纯单测 | 依赖方向清楚、功能不回退 |
| 6 现代发现 | 5 | Win11 来源/机制/视图、未知项只读 | 新旧菜单对照，不误宣称可修改 |
| 7 增强 | 安全和迁移门槛通过 | 按规格优先级逐项 | 每项功能独立回归 |
| 8 发布 | 前述必需项通过 | win-x64 self-contained 目录、CI、SHA256、GPL/兼容文档 | 无 .NET 干净 VM 启动；Windows 11 和支持的 Windows 10 分级验证 |

最小可运行里程碑是 2A+2B 的 VM 预览，**不等于 4.0 可发布**。安全扫描前置是为了避免现代版本首次启动复制既有副作用，不能借此把所有阶段混成一次大改。

## 工作记录约定

后续覆盖更新本文件的当前状态及真实测试证据，详细结果引用同目录文档；不要每轮创建新日志。没有外部 Agent 会话或后台任务。本轮未委派执行者。

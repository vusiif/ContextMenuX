# 执行顺序与交接

提交说明：用户已授权先提交并推送当前源码、测试工具和项目文档，再继续实现。下文“未提交”描述保留其记录时点含义，当前 Git 状态以实际提交历史为准。`.sandbox-test/`、bin/obj、artifacts 和本机快照结果不纳入提交。

## 当前状态（2026-12-15，Swarm 全量代码审查）

已完成新一轮只读全量代码审查与独立核验，完整报告见 [12_SWARM_CODE_REVIEW.md](12_SWARM_CODE_REVIEW.md)，后续整改与验证接续见 [统一问题清单与修复记录](10_REMEDIATION_TRACKER.md)。

- **代码基线与构建**：基线提交 `afca129`，工作区仍有大量未提交的整改与新增测试文件；通过 WSL2 调用 Windows `.NET 10.0.403` SDK 执行 `dotnet.exe build ContextMenuX.sln --no-restore --no-incremental -v:minimal` 通过（`0 错误`、`1 警告`：`EncodingType.cs:20` `SYSLIB0001`）。本轮未重跑自动化冒烟测试与便携发布脚本。
- **审查结论**：此前 `10_REMEDIATION_TRACKER.md` 记录的 `F-01`–`F-09k` 修复已核对落地；本轮确认 **0 个 Critical、13 类 High** 及若干 Medium/Low 问题（含路径边界绕过、`IniWriter` 换行注入、`WinXHasher` P/Invoke 签名、语言包更新缺少完整性校验、`ShellList`/`ShellItem`/`OpenWithItem`/`ExternalProgram` 异常崩溃、`SingleInstance` 竞态及 `artifacts/`/`dist/` 过期混杂等），并剔除 3 项误报。
- **接续重点**：优先处理 `12_SWARM_CODE_REVIEW.md` 中的 P0/P1 安全与崩溃缺陷，随后在干净工作树重跑 `./tools/Invoke-Validation.ps1 -Publish`、补测便携包内 `ContextMenuX.exe` 与 `ContextMenuX.ShellLauncher.exe` 实启，并清理/提交工作区。

## 上一批状态（2026-12-12）

以 [统一问题清单与修复记录](10_REMEDIATION_TRACKER.md) 为准。下方各批次保留当时的版本、测试数据与未验收事项。

## 上一批状态（2026-12-11，审查结论复核与修复）

修复 Debug 文本编码溢出、子列表空悬停状态、INI 数值下界错误和详编加载时写回。菜单规则改用内置字典与本地 `Dictionaries/User` 规则，旧远端规则缓存仅留在磁盘。在线更新只刷新显示语言，语言文件校验后原子替换。

新生成的 ShellExecute 命令和应用重启使用随包启动器，增强菜单生成命令时引用程序和脚本路径。已有 ShellExecute 注册表项仍沿用原命令。图标提取按资源加载，移除未调用的下载弹窗与注册表接管工具，收紧外部程序、网址和拖放入口，并修复注册表快照状态替换重试及确认过的列表、绘图和窗体生命周期问题。

Debug 和 Release 解决方案均通过重建，各有两条既有弃用警告（`SYSLIB0001`、`SYSLIB0014`）。两种配置分别通过 151 项注册表检查及 33 项命令、44 项文件、27 项目录、18 项历史和 33 页导航与刷新。注册表临时根均独立核实已删除。新增检查验证 INI 值加载保持文件内容、显式编辑可写回、移除悬停行会重置状态栏。

Win10 22H2 主机上的 x64 自包含便携发布通过，共 290 文件，包内 `ContextMenuX.ShellLauncher.exe` 实际调用 ShellExecute 并返回测试回执。保留既有 `dist` 和历史测试结果。构建、运行和发布回执见 [本轮验证目录](../../.sandbox-test/fix-20261211-0638bec8/)。干净机启动、真实 Explorer 菜单/UAC/实际应用重启以及在线源仍待实机验收。跨文件与注册表的失败恢复按既有独立快照语义处理。

## 上一批状态（2026-12-11，Swarm 多维项目审查）

基于 HEAD `f20eb1a` 与当前工作区未提交改动，通过 Swarm（`arch-ui-reviewer`、`security-ops-reviewer`、`qa-build-reviewer`）结合 `agent-skills` 五维审查与安全规范完成全项目只读审查与验证，完整报告见 [09_SWARM_PROJECT_REVIEW.md](09_SWARM_PROJECT_REVIEW.md)。仓库代码尚未修改。

当时的验证结论为 Debug 与 Release 构建均通过（`0 错误`、`2 警告`）。Release 下 `MigrationSmoke` 两进程拆分及 `RegistrySafetySmoke`（重跑 151 项）通过。首次 `RegistrySafetySmoke` 在 `RegistryTreeOperations.cs:249` 的状态文件替换处遇到 `UnauthorizedAccessException`，原因未确认。Debug 下两种冒烟工具均在 `EncodingType.cs:54` 触发 `OverflowException`。

阻断项（Critical）与优先处理顺序：
1. 修复 `EncodingType.cs:54` Debug `OverflowException`（使用 `unchecked` 或掩码位检测），并修复未提交改动引发的 `SubItemsForm.cs:31` `HoveredItem == null` 空引用回归。
2. 切断或签名校验 `Updater.PeriodicUpdate` 远端未认证字典覆盖 `EnhanceMenusDic.xml` → `EnhanceMenuPlan` 的管理员脚本执行链，并移除/加固 `SingleInstance.Restart`（`.vbs`）、`ShellExecuteDialog.GetCommand`（`mshta`）及 `EnhanceMenuPlan.BuildCommand` 的未引号/注入路径。
3. 修复 `DetailedEditList.cs:123`（`MinValue = maxValue`）、`RuleItem.cs:260-274,409-423`（构造期即触发写回注册表/INI）及 `DownloadDialog.cs:68-97`（提前释放 `UAWebClient` 且忽略失败/取消）。
4. 随后处理 Required 项：`ResourceIcon.GetIcon` 改用 `LoadLibraryEx(..., LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE)`、`RegTrustedInstaller` 句柄泄漏与权限恢复、`ExternalProgram` / `ObjectPath` 边界、GDI 资源泄漏、`RegistryTreeOperations.SaveState` 原子重命名短重试，以及清理工作区无关产物（`dist/`、`.sandbox-test/`、`docs/debug.log`、`Update.ini`）。

## 上一批状态（2026-12-02，页面切换性能）

消除程序跳转时对目标页的重复加载，合并页面重建的布局更新。列表只由一个尺寸事件调整现有行，移除时解除行事件并清掉悬停引用，排序不再拆卸并重新添加控件。刷新仍重新读取当前数据。

可见窗体的侧栏路径用旧 `dist` DLL 与新构建对比，同轮 33 页含绘制的中位耗时约 118 → 113 毫秒，另一次旧包中位为 135 毫秒。详细编辑约 1.06 秒，增强菜单约 0.73 秒，重页面同步加载仍待优化。原始记录位于 `.sandbox-test/results/navigation-performance/`。测量可用 `CONTEXTMENUX_NAV_TIMINGS=sidebar` 配合 `MigrationSmoke --navigation`，同组直接改变侧栏选中项，跨组使用程序跳转。

33 页导航和刷新、33 项命令、44 项文件、27 项目录及 18 项历史检查通过。导航前后的六处注册表样本、四条快捷方式一致，查看了 WinX 控件渲染。更新 `dist` 的程序 DLL 和 PDB，保留已有字典及语言文件的本地变化。285 项文件校验通过，发布 DLL SHA-256 为 `A73BBC3F54118E195E4F7924D0B5C8BD36D246935100048472D3F1982E76152F`。源码和测试改动尚未提交。

## 上一批状态（2026-12-02，标准 Windows 10 验收）

用户已确定 10.0 只面向 Windows 10 x64。Windows 11 的兼容性、现代菜单识别和验收均移出发版要求。剩余实机验收集中在 Win10 的真实菜单、权限失败和当前包干净启动。

源码基线为已同步的 `f20eb1a`。Windows 10 Pro for Workstations 22H2（19045.6466）上增加并运行了 `RegistrySafetySmoke` 的 `--classes-view` 验收。通过 151 项注册表检查，其中 11 项覆盖 64 位 HKCR 合并视图和当前用户 Classes 的对应关系、实际 ShellItem 启禁、移动、编辑冲突、删除、恢复和撤销。只用未关联到文件类型的临时 GUID 测试类和专用 HKCU 树，两轮测试根均独立核实已清理。

本机复测通过 44 项文件、27 项目录、33 项命令、18 项历史及 33 页导航和刷新。导航保持六处注册表样本和四个快捷方式不变。导航与文件/目录检查放在同一进程时会因静态配置路径导致 WinX 测试失败，单独进程复验通过。现有便携包 285 项文件 SHA-256 校验通过，DLL 与 win-x64 构建产物一致。回执在 `.sandbox-test/results/registry-classes-win10-final/acceptance.json`。

本批只新增测试与执行记录。真实 Explorer 菜单呈现、权限不足和 UAC 取消的系统验收、当前包无运行时启动以及 Windows 11 仍待验证。现有 Tiny10 人工启动记录仅适用此前测试的包。

复测时目录和导航使用不同进程，避免共享静态配置路径。输出目录应为本次测试专用目录。

```powershell
dotnet run --project tools/RegistrySafetySmoke/RegistrySafetySmoke.csproj -c Release -- .sandbox-test/results/registry-classes-retest --classes-view
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --commands --files --directories --history
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --navigation
```

## 上一批状态（2026-11-13，提交增强计划，修复增强 ShellEx 开关）

按用户要求先本地提交 `6a444189b50f5d8f3564122c584599a4bbecfd2e`（`feat: plan enhanced menu trees with linked script recovery`）：22 文件、506 行新增/167 行删除，暂存与 diff 检查通过，未包含测试/发布产物。本次未推送；最后经工具核对的已推送提交为 `a868de0`。下面 ShellEx 改动为提交后继续开发，尚未再次提交。

修复增强 ShellEx 把禁用注册算成启用、关闭时删除原注册的问题。状态仅看当前场景启用目录；重新启用/关闭用有快照的整树移动保留数据，全新处理程序用创建计划与撤销记录。同名项避让，多禁用匹配拒绝自动选择；移动前再核对源 GUID。多个移动中断时保留各自记录及部分现场，不宣称事务。详见 [SHELL_EXTENSION_OPERATIONS.md](../security/SHELL_EXTENSION_OPERATIONS.md)。

实跑 **140 项 HKCU 集成、33 项命令、18 项历史、33 页导航/刷新通过**。新增 18 项含真实增强 ShellEx 控件、重名/多匹配、备份失败、只读及第二次移动中断；六处注册表 Owner/DACL/原始值及四个快捷方式不变。旧 44 项文件/27 项目录沿用上一批，本批未重复不相关检查。Debug、自包含发布及 diff 检查通过；285 文件（不计 SHA256SUMS.txt），发布 DLL 与 RID 构建一致，SHA256 `B905D12AEB6113FCB30D75A19BA4565DE231A7762AD09E7B8474B57B9E4F34A9`，完整清单和 `ContextMenuX/obj/feature-checks-result.json` 已更新。保留 UTF7/WebClient 旧告警和 NU1900。

结果、独立核实 GUID 根不存在及清理证据在 `.sandbox-test/results/registry-handlers-10/`。本批临时增强脚本、导航/历史 profile 已清理；保留必要快照、回执及实际控件备份 profile。无后台测试或外部 Agent，未操作真实菜单/COM 或 guest。下一步补齐其他动作失败/取消回归、机制能力和现代发现、文案/CI，再推进真实系统与权限矩阵。完整 10.0 仍未完成。

## 上一批状态（2026-11-13，增强菜单整树与关联脚本计划）

增强 Shell 菜单现在先解析整棵树与脚本计划，再保存注册表创建计划，把脚本作为一次文件集合写入，最后创建并核对完整注册表树。创建成功的校验记录包含关联文件快照路径，历史详情和撤销确认说明需分别恢复文件。已有目标、后部 XML 无效或同名脚本内容冲突在文件写入前拒绝；文件准备失败不开始创建根键；注册表中断保留脚本/部分现场及文件记录路径，不盲目回滚。详见 [ENHANCE_MENU_OPERATIONS.md](../security/ENHANCE_MENU_OPERATIONS.md)。

实跑 **122 项 HKCU、44 项文件、33 项命令、18 项历史及 33 页导航通过**。本批新增 15 项增强计划/整树/脚本关联/失败及内置规则检查，原三项增强值检查改为真实控件的整树创建与撤销。内置字典兼容检查发现 RestartExplorer 的重复 Command 分支，已保留旧的按顺序覆盖/合并语义并完整重跑通过；中间失败回执保留，不计作最终通过。目录 27 项沿用上批，本批未重复。六处注册表 Owner/DACL/原始值与四个快捷方式导航中保持不变；查看了 150% 历史渲染图 `artifacts/ui-review/10.0-enhance/registry-history.png`，非 WGC 截图。

Debug 构建、自包含发布和 diff 检查通过；285 文件（不计 SHA256SUMS.txt），发布 DLL 与 RID 构建一致，SHA256 `E7E603599001D1E085727D8BC50A29EEBB2BB3C5CBD25CA188C3ACC535DC9329`。完整清单和 `ContextMenuX/obj/feature-checks-result.json` 已更新。保留 UTF7/WebClient 旧告警及 NU1900。最终注册表结果在 `.sandbox-test/results/registry-enhance-10-verified/`；三次注册表测试根均独立核实不存在，测试脚本副本、文件 GUID 夹具和历史/导航临时 profile 已清理。保留快照、回执和含实际 UI 备份的 profile，清理证据 `file-cleanup.json`。无后台测试或外部 Agent，guest 未操作。

本地提交仍为 `fbb6fd7`（尚未推送），上批脚本和本批计划改动均未再次提交。下一步：其他动作失败/取消、增强 ShellEx 等创建覆盖、机制能力与现代发现、文案及 CI，随后真实系统写入/恢复矩阵。尚不提供跨注册表与文件的一键事务撤销；共享脚本依赖、ACL、Win11 和新版 VM 仍待验收，完整 10.0 未完成。

## 上一批状态（2026-11-13，先提交，再补齐脚本和 ShellNew 配置）

已按用户要求先本地提交 `fbb6fd75b3fdbec44ebb02d69567138a1abf5971`（`feat: add guarded menu creation and conflict-checked undo`）：22 个源码、测试和文档文件，666 行新增/104 行删除；暂存检查通过，产物未纳入。本次未推送，最后远端提交仍是 `a868de0`。以下脚本和配置为提交后的继续开发，尚未再次提交。

增强菜单 CreateFile 改用文件快照，取消先删除旧文件的流程，保留原编码规则；新脚本可撤销，覆盖可恢复原字节/时间，外部变化拒绝恢复覆盖。文件名只接受 Programs 内单个文件名，拒绝路径、末尾句点/空格。测试发现原通用 Normalize 在规范化后才检查别名，可能掩盖原始输入，现改为规范化前检查原路径段（含正/反斜杠）。ShellNew 分隔线选项删除接入单值历史，缺失项是无操作，保留空 Config 方便恢复，不再裸删配置键。

验证：**107 项 HKCU、44 项文件、27 项目录、33 项命令、17 项历史及 33 页导航通过**。含新增 5 项配置、8 项脚本和 1 项通用别名断言；脚本不执行，真实菜单/guest 未操作。初次测试工具漏 using 已修正；脚本别名断言实际发现缺口后加了显式文件名检查和通用原始路径检查，完整文件/目录重跑通过。六处注册表 Owner/DACL/原始值和四个快捷方式在本批导航中保持不变。

Debug 和自包含发布通过，285 文件（不计 SHA256SUMS.txt），发布 DLL 与 RID 构建一致，SHA256 `813F2A8BD47F75696EE8020C2E5713A9CD88D8743668377F8E3727BD53054A87`。完整清单与 `ContextMenuX/obj/feature-checks-result.json` 已更新。保留 UTF7/WebClient 旧告警与 NU1900，漏洞数据检查未完成。注册表结果/独立确认根不存在证据 `.sandbox-test/results/registry-config-10/`；文件/目录结果在 `tools/MigrationSmoke/bin/Release/net10.0-windows/{file,directory}-safety-results/`，本批清理清单 `file-safety-results/cleanup-scripts.json`。

本批三个文件 GUID 夹具、一个目录 GUID 夹具及导航/历史临时 profile 已清理；保留必要快照、结果、含实际 UI 文件备份的 command-profile 和测试 profile。无后台测试或外部 Agent。下一步：增强菜单整树创建/脚本联合操作、剩余动作失败/取消回归，再做机制能力、现代发现、文案、CI 与真实系统矩阵；当前记录仍按单项恢复，不宣称跨注册表与文件的整体事务。完整 10.0 未完成。

## 上一批状态（2026-11-13，IE 创建与子菜单只读加载）

IE MenuExt 新建已接入完整树计划、完成记录与撤销；已有或禁用同名项拒绝覆盖，含反斜杠/NUL/空白名称拒绝，避免写到父项。保留脚本路径和 URL 原样数据，失败不返回成功路径，表单说明仅适用于旧版 IE。私有子菜单构造不再自动补写 MUIVerb，继续显示项名回退；增强 XML 四种显式值写入接入 RegistryEx 单值保护。增强动作的整树创建、生成脚本及多项联合恢复尚未覆盖，不能称整个动作可回滚。

实跑 **102 项 HKCU 集成、33 项命令、17 项历史和 33 页导航/刷新通过**；六处注册表 Owner/DACL/原始值及四个快捷方式不变。新增 12 项覆盖 IE 创建后端/拒绝覆盖/撤销、私有子菜单实际控件只读加载、增强值历史及逐项恢复。首轮新增显示断言误读 Control.Text 导致失败，已按 MyListItem.Text 修正并完整重跑通过；首次失败证据保留。结果 `.sandbox-test/results/registry-legacy-10-final/`，两轮测试 GUID 根均另行核实不存在。命令/历史/导航临时 profile 已清理，保留必要快照；无后台测试或外部 Agent。150% IE 表单渲染图 `artifacts/ui-review/10.0-legacy/command-ie.png` 已查看，非 WGC 截图。

Debug 构建、自包含发布通过；发布目录 285 文件（不计 SHA256SUMS.txt），版本 10.0.0 / 10.0.0.0，DLL 与 RID 构建一致，SHA256 `89632CB1953909ABEE751F2D993DCA364C750AC93EDA4D0A20A48CCFA7B1A408`。完整清单及 `ContextMenuX/obj/feature-checks-result.json` 已更新；目录 27/文件 35 项沿用既有结果，本批未重复。保留 UTF7/WebClient 旧告警和 NU1900（漏洞数据未完成检查）。未操作 guest、真实系统菜单或在线脚本。

最后已推送提交仍为 `a868de069876c47d3569d83928377ce243ee8cbe`，随后各批改动尚未提交。下一步推进增强菜单整树与脚本保护、其他失败/取消回归，再做机制能力、现代发现、文案及 CI。真实 ACL、Win11、新版 VM 写入/恢复仍待验收，完整 10.0 未完成。

## 上一批状态（2026-11-11，OpenWith 与 ShellNew 创建）

上阶段远端提交仍为 `a868de069876c47d3569d83928377ce243ee8cbe`；上批 Shell 创建及本批后续改动均尚未再次提交。OpenWith 完整应用注册改用创建计划及完成记录，可按未变数据/权限撤销，同名树拒绝覆盖；表单说明当前用户范围，Applications 缺失时列表能正常加载。ShellNew 新建 NullFile/Binary Data 同样接入，保留已有或禁用项。缺少默认关联时先用带预期值检查的单值操作补写，单独记录；界面说明分别恢复，失败不宣称整体回滚。详见 [创建与撤销边界](../security/REGISTRY_CREATION_OPERATIONS.md)。

实跑 **90 项 HKCU 集成、32 项命令、17 项历史、33 页导航/刷新通过**，包括新增 15 项 OpenWith 注册后端/ShellNew 服务检查。六处注册表 Owner/DACL/原始值及四个快捷方式不变。OpenWith 150% 控件渲染已查看，图在 `artifacts/ui-review/10.0-registration/`，非 WGC 截图；真实 HKCR 表单提交、在线模板下载和系统刷新未验收。结果和独立核实测试根不存在的证据在 `.sandbox-test/results/registry-registration-10/`。临时 command/history/navigation profile 已清理，保留实际后端快照与必要证据。目录 27/文件 35 项沿用旧批次结果，本批未重复。

Debug 构建、自包含发布通过；版本 10.0.0 / 10.0.0.0，285 文件（不计 SHA256SUMS.txt），DLL 与 RID 构建一致，SHA256 `EB60FE7838320E7E0A30C0DBD13774A4AB22EF13E9ECCFD5B6757C1BB9C29E0D`。完整清单已更新，摘要 `ContextMenuX/obj/feature-checks-result.json`。保留 UTF7/WebClient 旧告警与 NU1900。guest 未改动，无后台测试或外部 Agent。

下一步：继续其他整体创建（包括 IE MenuExt）、剩余直接 RegistryKey 写入和动作失败/取消回归，再推进机制能力、现代发现、文案与 CI。真实 HKCR/ACL、Win11、新版 VM 写入与恢复仍待验收，完整 10.0 未完成。

## 上一批状态（2026-11-11，先提交推送，再接入新建菜单）

已按用户要求提交并推送至 origin/master：`a868de069876c47d3569d83928377ce243ee8cbe`，`feat: migrate ContextMenuX 10.0 to .NET 10 with guarded recovery`。远端 ls-remote 与本地 HEAD 一致；90 个源码、测试工具及文档文件，不包含本机测试/发布产物。下述新建功能为推送后的继续开发，尚未提交。

NewShellForm 一级命令和多级菜单已改用 schema 3 创建计划，写入前保存计划、完成后保存校验记录；HKCR 新建明确写入当前用户 Classes。历史提供核对数据及权限后的撤销，新建中断或完成记录损坏时不开放自动删除。撤销另存删除快照，计划仍可复制到新位置。详见 [REGISTRY_CREATION_OPERATIONS.md](../security/REGISTRY_CREATION_OPERATIONS.md)。

本批实跑：**75 项 HKCU 集成（含 14 项新建检查）、31 项命令、17 项历史检查通过**；33 页导航/刷新、六处注册表 Owner/DACL/原始值与四个快捷方式不变。独立核实专用 GUID 注册表根已清理；命令/历史/导航临时 profile 已清理，保留注册表测试 profile 中的实际表单备份及必要结果。渲染图 `artifacts/ui-review/10.0-creation/` 已查看新建表单 150% 渲染，非 WGC 截图。旧目录 27/文件 35 项沿用上批结果，本批未重复。

Debug、自包含发布通过；版本 10.0.0 / 10.0.0.0，发布目录 `artifacts/ContextMenuX-10.0.0-win-x64/` 含 285 文件（不计 `SHA256SUMS.txt`），发布 DLL 与 RID 构建一致，SHA256 `110A937928053ACD3FF2E7CE00886E2DC9DFC7B7A16BBA5D3B5DE3ADCAB79C19`。清单已重生成，摘要 `ContextMenuX/obj/feature-checks-result.json`；注册表实测与清理证据 `.sandbox-test/results/registry-creation-10/`。保留 UTF7/WebClient 旧告警与 NU1900（漏洞数据检查未完成）。无后台测试或外部 Agent，guest 未操作。

下一步：继续 OpenWith/ShellNew 等整体创建及直接 RegistryKey 写入保护，补齐动作失败/取消回归，再推进机制能力与现代菜单发现、文案和 CI。真实 HKCR/ACL、Win11、新版虚拟机写入与恢复尚未验收，完整 10.0 未完成。

## 上一批状态（2026-11-11，10.0.0 目录组与恢复默认）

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

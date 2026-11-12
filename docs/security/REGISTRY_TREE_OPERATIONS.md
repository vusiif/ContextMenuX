# 注册表树级写入保护与数据恢复：首批实施

日期：2026-11-03。接续 .NET 10 迁移。范围限定注册表树的复制、移动、删除和数据恢复，以及相关 UI 失败反馈；**不是全部注册表写入或完整事务层**。

2026-11-09：设置页已新增可见的“操作历史 / 恢复…”按钮，列出并校验快照，支持在目标不存在时恢复到原物理路径。界面与校验测试 13 项通过，尚未 VM 验收原位恢复；历史状态不作为系统当前状态证明。详见 [10.x 功能进度](../features/10_X_FEATURE_PROGRESS.md)。本文件下面的 DLL hash 属于 11-03 旧批次，当前发布以执行交接顶部为准。

## 已实施

`Methods/RegistryTreeOperations.cs` 由 `RegistryEx.CopyTo/MoveTo/DeleteKeyTree` 接入。路径形式和注册表视图显式记录；默认采用当前进程的 64 位视图。基于已打开 RegistryKey 的重载保留视图，并拒绝不同视图之间的隐式传输。

操作顺序：

1. 验证路径，拒绝根项、源目标重叠、已有目标。显式传入已打开目标的 API 只允许空项。
2. HKCR 源仅在能确认单一 HKCU/HKLM 来源时转为物理路径；两份同时存在则拒绝修改。HKCR 新目标沿用源的用户/机器作用域；CommandStore 等 HKLM 来源复制到 HKCR 时写入 HKLM Software/Classes。HKU/HKCC 的别名尚未建模，树写入明确拒绝，读取 API 保留。
3. 递归采集数据和值类型、空子项、Owner/Group/DACL 的 SDDL；ExpandString 不展开环境变量。支持 String、ExpandString、DWord、QWord、Binary、None、MultiString。不能无损编码的 UTF-16 值或名称在修改前阻断。
4. 写入不可覆盖的 JSON 数据快照和 SHA256，Flush(true)，回读校验及反序列化验证；准备状态也写盘后才开始修改。
5. 新目标通过 RegCreateKeyEx 的 disposition 检查，若目标被并发创建则不覆盖。复制完再校验数据；移动还要重新核对源数据和权限，再删除源并检查存在状态。
6. 记录 Prepared / DestinationVerified / Completed / Failed 状态。失败保留快照、源和部分目标，不自动覆盖恢复或盲目删掉目标。异常携带备份路径；调用方不会把权限错误吞成成功。

这些是快照、校验与失败保留策略，不是 Windows 注册表事务，也不隔离其他进程的并发写入。创建目标及其父项可能留下失败现场；两个删除或三次交换排序仍是多个独立步骤。

## 恢复入口和备份文件

“程序设置”页面中，**右键备份目录图标 → 恢复注册表数据快照到新位置…**。

- 选择 `*.registry.json`，同目录必须保留其 `.sha256` 文件。
- 默认恢复位置为新的 `HKCU\Software\ContextMenuX\Recovered\<时间>`；必须确认目标，不覆盖已存在的项。
- 只重建值和子项，**不应用备份中的 Owner/DACL**。SDDL 是审计信息，不等于权限恢复已实现。
- 目标必须是明确的物理路径，不能用 HKCR 合并视图。备份和当前视图不一致时拒绝恢复。
- 该恢复入口不是直接“恢复原菜单”按钮：恢复到非 Shell 的默认新位置便于先核对数据；恢复原菜单需要进一步确认物理来源与目标状态。

快照默认保存在 `AppConfig.BackupDir/RegistryOperations/`：

```text
<UTC时间>-<GUID>.registry.json        数据、来源、视图与权限描述
<同名>.registry.json.sha256          内容校验值
<同名>.registry.json.state.json      操作状态和错误
```

SHA256 检查用于发现文件变化，不是身份签名或防篡改认证。备份不自动过期；完整恢复需要同时保留 JSON 与 SHA 文件。新增提示目前以中文提供，完整多语言补齐仍待后续。

安全数据快照对这些树操作始终启用；原“自动备份”开关只控制额外的 `.reg` 导出，工具提示已说明。原 `.reg` 导出改用系统 reg.exe、参数数组、临时文件、退出码与文件头校验，成功后才移动为最终文件。导出失败会阻止相应删除。

## 界面失败处理

- 删除前备份/导出错误被捕获，失败项目保留在列表，不再直接移除。
- 启禁、重命名、复制、交换排序显示失败原因与可用的备份路径。
- 树操作可能有部分结果时，复选框禁止直接重试，提示刷新核对实际状态。
- 父控件变化时使用不触发写事件的状态刷新；已用“外部改变禁用状态后重新挂载控件”验证无额外注册表写入。

## 执行证据

主执行者实际运行，无外部 Agent 报告：

```powershell
dotnet run --project tools/RegistrySafetySmoke/RegistrySafetySmoke.csproj -c Release -- C:/Users/IceLolly/Music/Rider/ContextMenuX/.sandbox-test/results/registry-safety
dotnet build ContextMenuX.sln -c Debug
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --navigation
```

HKCU 写入首次被执行沙盒拒绝，尚未进入数据移动/删除；经工具审批在沙盒外运行同一受限测试。仅修改并清理 `HKCU\Software\ContextMenuX.Tests\RegistrySafety-<随机GUID>`，未写实际 Shell 菜单或更改 ACL。

最终 **24 项断言通过**，包括全部受支持值类型、空子项、未展开环境变量、已有目标拒绝、根项/父子重叠拒绝、未知根别名拒绝、备份写入失败阻断、同路径不动、移动删除恢复、复制中断、部分删除、复制后源变化、损坏快照、正常 `.reg` 导出及缺失源导出、不可无损编码的 UTF-16，以及复选框只刷新不写入。

其中复制中断、部分删除、拒绝访问和源变化通过派生执行适配器在**真实专用测试树**中注入；拒绝访问断言不是完整的 OS DACL 权限拒绝矩阵。测试曾发现格式化 JSON 的数组比较失配，已改为按解码值内容比较，恢复案例复测通过。

结果：`.sandbox-test/results/registry-safety/result.json`；主日志：`ContextMenuX/obj/registry-safety-smoke.log`。最终测试根是否已删除另行只读核查，记录于 `cleanup.json`。这些测试数据和日志不提交；不修改共享忽略策略。

导航回归覆盖真实 MainForm 33 个页面、刷新、六处注册表 Owner/DACL/原始值快照一致；SendTo/WinX 的真实快捷方式夹具也保持内容、属性和修改时间不变。新恢复服务经过数据恢复断言；完整弹窗交互和真实用户菜单写入还没有在 VM 验收。

## 发布与剩余范围

本轮更新 `artifacts/ContextMenuX-net10-win-x64/` 和 SHA256SUMS。之前干净机人工启动通过的是不可变归档 `ContextMenuX-net10-win-x64-20261103-clean-test.zip`（SHA256 仍为 F9C8DB65…CFFD）；**不能将旧包的 Tiny10 结果当作本轮安全写入版本的 guest 验证**。没有关闭、更新或恢复当前 guest 现场。

最终 Debug 构建、Release 安全回归、Release 导航和 self-contained 发布均退出 0；当前发布仍为 285 个文件（不计校验清单）。已核对发布 DLL 与 RID Release 输出 SHA256 一致：`95E1C0D2D8E0C3A66892EA0802E66EA2BFB57598DFCD593F931A621F44709DA2`。旧干净机 ZIP SHA256 未改变。保留 UTF-7/WebClient 两条已有源码告警；还原/发布另有 NU1900，NuGet 漏洞数据检查未能完成，未关闭该检查。

最终测试 GUID 树已另行只读核实不存在；两个进程级测试 profile、旧尝试的快照和不再需要的损坏文件夹具已清理，仅保留最终测试结果、当前快照及必要日志。没有后台测试进程或外部 Agent，未修改暂存区、共享忽略规则或提交 Git。

仍未完成：所有单值 SetValue/DeleteValue 的统一计划/备份、权限恢复、SendTo 显式接管整改、多步骤整体补偿、真实 ACL 拒绝矩阵、HKCR 双来源与 32/64 位视图写入实机矩阵、注册表符号链接及非规范原始 hive 编码、标准 Windows 11 测试。当前基于受支持的托管值语义，不是二进制 hive 备份或对任意原始注册表字节的恢复保证。

参考：[GetValue 与 DoNotExpandEnvironmentNames](https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.registrykey.getvalue)、[注册表访问权限](https://learn.microsoft.com/en-us/windows/win32/sysinfo/registry-key-security-and-access-rights)。

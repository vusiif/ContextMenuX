# 单值修改、快照与恢复

2026-11-10，ContextMenuX 10.0.0 开发版。本批在原树操作服务内加入单值操作，复用序列化、校验、备份目录和进程内锁，不改旧树快照。

## 功能与入口

`RegistryTreeOperations.SetValue/DeleteValue/RestoreValue/RestoreValueToNewKey` 负责写入、删除和恢复。`RegistryEx.SetValue/DeleteValue` 接入此服务；Controls 下原静态 `Registry.SetValue` 调用已迁移，包括 Shell 项名称/命令/图标/显示标志、打开方式、注册表规则、部分新建菜单/子菜单/GUID/UWP 项等。不是全部底层 RegistryKey 写入均已接入。

1. 显式记录 32/64 位视图和物理路径。HKCR 项只有一个来源时写入该来源，新子项沿已有祖先的来源解析。用户和机器同时注册同一项时，已有值写到当前生效的一侧（用户值优先），两侧都没有的新值和新子项写到用户一侧。删除用户值后，机器一侧的同名值会重新生效。整棵树的移动、复制和删除仍拒绝双重注册。来源不明时拒绝修改，需明确 HKCU/HKLM；HKU/HKCC 沿用未验证写入拒绝策略。
2. 只备份这个值的原数据、类型与不存在状态，附带键是否已存在、Owner/Group/DACL 描述、计划写入结果和逻辑来源。不会为了单值编辑扫描或覆盖整棵树。
3. 支持 String、ExpandString、DWord、QWord、Binary、None、MultiString；读取 ExpandString 不展开。未知原始类型和不能无损编码的 UTF-16 在修改前拒绝。
4. 持久化 JSON、SHA256、Prepared 状态并回读校验后，重新核对当前值和键权限描述，再写入、Flush 和核对类型/数据。失败保存 Failed 状态、快照与现场，不盲目自动回滚。
5. 相同数据/类型不重复写入或生成快照；缺失值删除可按调用约定忽略。新建目标使用 RegCreateKeyEx disposition 检查，不覆盖并发创建的项。

默认类型推断保持 .NET API 语义：Int32 为 DWord、byte[] 为 Binary、string[] 为 MultiString，其余用 String；Int64 如需 QWord 必须显式指定。[微软 SetValue 说明](https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.registrykey.setvalue?view=net-10.0)。

## 恢复行为

设置页 **操作历史 / 恢复…** 中，单值快照提供：

- **恢复到原位置**：只还原该值，要求当前值仍匹配当次操作的计划结果；若已经是原状态则不写。如果被后续操作或其他软件改变则拒绝覆盖，保留现场。
- **恢复到新位置**：原先有值时，可把原类型和数据复制进一个不存在的物理键，不带上其他值/子项。原先无值时此按钮禁用。
- 还原新增值只删除该值，保留键、其他值和子项；不会递归清理新建父键。还原既有值但源键已被外部删除时拒绝自动重建。
- 实际恢复也先生成新的单值快照；可通过恢复该快照重新应用先前结果。

单值快照使用 `SchemaVersion=2, SnapshotKind=Value`，仍为 `*.registry.json`。原树快照保持版本 1，可继续读取；旧二进制会拒绝版本 2，避免误当整树恢复。当前整树恢复 API 也拒绝单值快照。

快照 SHA256 是文件完整性检查，不是身份认证。旁置状态不包含在此校验内，仅供诊断。预览历史不写注册表或快照。

## 已执行检查

```powershell
dotnet run --project tools/RegistrySafetySmoke/RegistrySafetySmoke.csproj -c Release -- .sandbox-test/results/registry-safety-10
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --commands --history
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --navigation
```

主执行者实际运行，无外部执行者：

- 合计 **61 项集成断言通过**，含原树服务案例和新增单值类型、默认值、新值移除、删除/恢复/重做、重复恢复、外部值冲突、无关值/子项保留、备份失败、中断故障、损坏/不匹配快照、类型推断与 UI 刷新检查。
- 实际 `ShellItem` 的名称、命令、图标和启禁 setter 在专用夹具上通过，并确认生成快照。故障通过受控适配器注入，不等同完整真实 ACL 拒绝测试。
- 测试仅写 `HKCU\Software\ContextMenuX.Tests\RegistrySafety-<GUID>`；执行结束清理该精确树，另行只读确认不存在。结果与清理证据在 `.sandbox-test/results/registry-safety-10/result.json`、`cleanup.json`，不提交产物。
- **31 项命令、15 项历史 UI 检查通过**，后者含单值快照和“原先无值”按钮状态；没有点击系统菜单恢复确认。
- **33 页只读导航和刷新通过**，六处注册表 Owner/DACL/数据及四个真实快捷方式不变。查看过 150% 的历史窗口控件渲染图。

## 尚未覆盖

不是 OS 注册表事务；检查和写入之间仍有外部进程竞态，不宣称并发隔离。多值动作和多个菜单项仍是多个独立操作，恢复应结合后续变化逐项核对。

直接 `RegistryKey.SetValue/DeleteValue` 的剩余路径、新建菜单的整体创建/撤销、INI 与文件/快捷方式恢复、显式权限接管、真实 HKCR 双源和 32/64 位矩阵、VM 实际 Shell 写入恢复仍需推进。不还原 Owner/DACL，不对所有操作宣称完整撤销。

# 干净机启动测试任务书

最终状态：用户已手动启动，主执行者独立查看 guest 截图，确认实际主界面显示。**Tiny10 19044 无全局 .NET 环境的人工启动通过**；自动化启动链、正常退出和功能写入未通过验收或未测试。详见 [CLEAN_MACHINE_RESULT.md 最终确认](CLEAN_MACHINE_RESULT.md)。应用保持现场，不自动关闭或恢复。以下为执行过程记录。

日期：2026-11-03。用户已明确授权恢复 Tiny10 clean-base 并断网执行测试。已实际执行 Check/Restore/传输/校验：无全局 .NET、285 项文件校验通过，但自动启动返回取消且 vmrun 超时，未通过启动验收。证据已导出并恢复清除 uncertain，详见 [CLEAN_MACHINE_RESULT.md](CLEAN_MACHINE_RESULT.md)；后续仅准备文件供人工启动诊断，不盲目再次 Launch。

当前交接：Stage 已通过，新回执 `0e6cf8a5-beb3-48ca-899b-18db2fa70972`；guest 保持 Offline、uncertain=false。可在 Tiny10 内人工打开 `C:\vm-test\ContextMenuX-net10-clean\app\ContextMenuX.exe` 核对实际权限提示。不要自动再次 Restore，因为会删掉已准备的现场；不要把 staged-only 的 success=true 误判为应用通过。

执行方式：本轮由主执行者通过现有 VMware helper 串行执行，不启动外部 Agent。cheap-agent-router 当前版本要求用户明确委派才能激活；本轮授权的是虚拟机测试，没有另外启动模型路由。沿用 vmware-clean-test 中主执行者可做已授权检查及无 worker 时回退的范围。

## 目标与边界

- TASK：验证当前 .NET 10 win-x64 便携目录在没有全局 .NET 的 Windows guest 中实际启动，并取得主窗口截图和可靠 guest receipt。
- BASELINE：现有 Tiny10 `clean-base`（system + VMware Tools，已登录桌面）；Tiny10 是裁剪版，不能代表标准 Windows 10 或 Windows 11。
- VMX：`C:/Users/IceLolly/Music/vmware/tiny10/tiny10 x64 beta2.vmx`。仅核实该文件和 vmrun.exe 存在，尚未执行 Tools/认证/会话检查。
- MODE：Offline；每次 Restore 后，按现有 helper 对全部非回环适配器禁用并验证。不得为测试联网或安装依赖。
- GUEST STAGING：`C:/vm-test`。
- EVIDENCE：现有 helper 的宿主报告根 `C:/Users/IceLolly/Desktop/Others/vm-test-results/contextmenux-net10-20261103/`；实际写入须沿用工具权限检查。
- CONSTRAINTS：只允许既有 helper 的 Check/Restore/Run/CopyTo/CopyFrom/Screenshot/Network Offline；不创建、删除或更改快照，不改 VMX/基线，不读取认证文件，不在宿主执行 guest 脚本或安装器。全程一个串行 worker。

## 已准备输入

- 归档：`artifacts/ContextMenuX-net10-win-x64-20261103-clean-test.zip`。
- 大小：51,922,198 bytes；286 个归档条目，包含应用 EXE、运行时、配置/语言、LICENSE 和 SHA256SUMS.txt。
- ZIP SHA256：`F9C8DB65F0697DDBAFDBE18FAE44EE218B96682708BBF246C472F84C2154CFFD`。
- Guest 测试脚本：`tools/CleanMachineTest/GuestSmoke.ps1`，已做 PowerShell 语法解析，**未在 guest 或宿主执行**。语法解析不等于 PowerShell 5.1/guest 运行验收。
- TestId：`873b0ba6-165a-45ed-b51f-9588dea6b7c8`。receipt 的 testId 必须精确匹配，禁止接受旧结果。

## 授权后的顺序

1. 根据 vmware-clean-test / cheap-agent-router 选择单个 worker；先 Check，若忙锁则等待，不抢锁。
2. **恢复快照会丢弃虚拟机当前变更，只有获得用户明确同意后才能 Restore**。Restore 后核实离线、Tools、认证和交互会话；失败立即停止依赖步骤。
3. CopyTo 上述 ZIP → `C:\vm-test\ContextMenuX-net10.zip`，脚本 → `C:\vm-test\GuestSmoke.ps1`。
4. Run guest PowerShell（已授权的测试脚本，可使用参考流程中验证过的进程级 ExecutionPolicy Bypass；不修改机器策略），参数数组：

```text
-NoProfile
-NonInteractive
-ExecutionPolicy
Bypass
-File
C:\vm-test\GuestSmoke.ps1
-Mode
Launch
-TestId
873b0ba6-165a-45ed-b51f-9588dea6b7c8
-ExpectedPackageHash
F9C8DB65F0697DDBAFDBE18FAE44EE218B96682708BBF246C472F84C2154CFFD
-ExpectedWindowTitle
Windows右键管理
```

5. CopyFrom `C:\vm-test\ContextMenuX-net10-receipt.json` → 宿主 `launch-receipt.json`，检查 testId、success、stage、PID、匹配的应用主窗口。vmrun 的启动器退出 0 不等于应用退出 0。
6. 通过 helper Screenshot 保存 guest 主窗口画面；失败也保存错误/截图证据。不可自动接受 UAC/安全提示。出现权限提示、运行时缺失或组件错误分别记录，不盲目重试或给 guest 安装依赖。
7. 若 receipt 有 processId，使用同一脚本 `-Mode Stop -TestId <同一 GUID>` 停止经过路径核对的测试应用，再导出最终 receipt；不得杀其他进程。记录实际 applicationExitCode、正常关闭或强制终止，不混淆运行成功和正常退出。
8. 所有证据先导出宿主；本轮不自动再次 Restore，以免销毁未导出的 guest 现场。

## 成功条件与局限

须同时证明：无全局 .NET、ZIP 和 285 项发布文件 hash 校验成功、主窗口实际出现、没有缺运行时提示、截图及新 receipt 对应本次 testId、应用可结束。自动更新在便携测试 Config.ini 中设为 -1；不点击菜单修改按钮、不执行启禁/删除/恢复。

Tiny10 裁剪组件导致的失败应标明环境缺失；不能因此直接断言应用在标准 Windows 10/11 失败。测试未完成前，现有“结构上 self-contained”结论不能升级为“干净机已通过”。

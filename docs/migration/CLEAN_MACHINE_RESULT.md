# Tiny10 干净机测试：人工启动主界面通过

## 最终确认（2026-11-03）

用户在 guest 内手动启动后报告“有主界面”。主执行者随后通过原 VMware helper 的 Screenshot 操作独立导出并实际查看 `manual-main-window.png`：标题为“Windows右键管理”，首页文件菜单列表、工具栏、侧栏和状态栏均已显示，未见缺运行时提示或启动错误对话框。没有再次启动、恢复快照、关闭应用或点击菜单修改按钮。

结合此前同一 guest 的无全局 .NET 检查、完整归档 hash 及 285 项发布文件校验，本次 **Tiny10 19044 的人工启动/主界面显示检查通过**。这是实际应用窗口截图，区别于之前 MigrationSmoke 的控件渲染图。结论仅覆盖该裁剪镜像的人工启动，不能扩展为标准 Windows 10/11、所有菜单功能、自动提权启动或正常退出通过。

新截图：`C:/Users/IceLolly/Desktop/Others/vm-test-results/contextmenux-net10-20261103/manual-main-window.png`。应用由用户人工启动，现有 staged-only JSON 不会因此变成自动启动成功回执；保留原回执，不伪造 PID、退出码或自动化成功状态。

当前 guest 保留现场，应用没有被主执行者关闭。后续可分别处理自动启动链诊断和受控功能回归。以下保留自动化尝试失败与准备阶段的历史证据。

日期：2026-11-03。用户已授权使用现有 `clean-base`。本轮由主执行者串行使用 vmware-clean-test helper，没有委派外部 Agent，没有改 VMX、快照基线或安全设置。

## 实际结果

- Check：Tools running，认证检查成功。
- Restore：恢复 clean-base，Tools/认证通过，全部非回环网卡 Disabled；未开网络窗口、未安装依赖。
- guest：Windows NT 10.0.19044.0（Tiny10 裁剪版，不能代表标准 Windows 10/11）。未发现全局 `dotnet.exe` 或 Program Files 下的 .NET shared 目录。
- 包 SHA256：`F9C8DB65F0697DDBAFDBE18FAE44EE218B96682708BBF246C472F84C2154CFFD`，与宿主归档一致。
- 首次回执在第 9 项文件校验后失败：PowerShell 5.1 的默认 ANSI 解码导致清单中的阿拉伯语文件名乱码。已将 Get-Content 显式设为 UTF8；这是测试脚本问题，应用当时尚未启动。
- 第二次回执（attemptId `b9e131e0-6b5f-489b-b45f-f0e266dbd124`）确认全部 **285 项发布文件**校验成功；stage=launch，success=false、processId=null，错误为 `The operation was canceled by the user`。
- 同次 vmrun 等待 90 秒超时，helper 将 guest 标成 uncertain。只读导出截图和新回执后才恢复快照，未重复启动、停止未知 guest 进程或绕过状态保护。
- 已查看 guest 画面：桌面和基线 PowerShell 窗口可见，没有取得应用主窗口画面。该图不是启动成功证据，也不能证明一定出现过 UAC。

当时尚无干净机启动通过结论。启动取消可能涉及保留的 requireAdministrator 启动链，但原因未证实；不能把它归类为缺 .NET、运行时崩溃或已经证明的应用缺陷。后续人工启动结果以本文“最终确认”为准，自动化尝试本身仍未通过。

## 证据位置

宿主目录：`C:/Users/IceLolly/Desktop/Others/vm-test-results/contextmenux-net10-20261103/`。

- `launch-receipt.json`：首次清单解码失败。
- `attempt2-timeout-receipt.json`：新 attemptId 对应的完整校验及启动取消结果。
- `attempt2-timeout.png`：超时后导出的 guest 画面。
- helper 原始操作日志和内部回执由固定报告根的 `logs/`、`receipts/` 保留；认证文件未被模型读取。

## 脚本修正与后续交接

`tools/CleanMachineTest/GuestSmoke.ps1` 增加独立 attemptId，显式 UTF8 读取清单，并仅在已核实“同一次测试、同一个包、校验阶段失败、无应用 PID”时允许复用解压目录。未知执行状态仍需 Restore，未放宽 helper 边界。

另外，源码中文主窗口名为 `Windows右键管理`，不是 ContextMenuX；Launch 检查现在要求传入实际本地化窗口标题，避免把标题差异当作启动失败。这一标题检查发生在 Start-Process 之后，不是本次启动取消的已证实原因。

已恢复快照清除 uncertain 状态，接下来只执行 Stage（无应用启动），保留已校验的应用供 guest 内人工启动诊断。Stage 的 success 只代表文件/环境准备完成，不能升级为应用启动成功。

最终 Stage 回执已独立核对：attemptId=`0e6cf8a5-beb3-48ca-899b-18db2fa70972`，success=true、stage=staged-only、verifiedFiles=285、processId=null、error=null、globalRuntimeDirectories=[]。`stage-receipt.json` 已导出到同一宿主证据目录；helper 当前 uncertain=false、networkMode=Offline。没有自动再次 Launch，guest 应用目录保留供人工诊断，不再恢复清除该目录。

人工诊断目标路径：`C:\vm-test\ContextMenuX-net10-clean\app\ContextMenuX.exe`。如系统弹出权限确认，应由用户在 guest 中处理；不关闭 UAC，不修改发布 EXE 的 manifest 来让测试通过。

本轮应用源码和发布包未改变，只修正测试脚本及记录。脚本当前 SHA256：`96EDEA8270512D3D4B87CA127762D0A8B7CA86D39E76EBDFD0D16693960B5951`。所有 helper 调用已结束，没有后台委派；后续需用户在 guest 内启动并反馈窗口/提示，再导出实际画面验证。

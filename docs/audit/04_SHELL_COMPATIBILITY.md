# Shell、COM、架构和现代菜单

基线及路径定义见 [00_REPOSITORY_MAP.md](00_REPOSITORY_MAP.md)。

## SHL-001 / P1：注册表视图和物理来源未建模

`RegistryEx.GetRootAndSubRegPath:101` 直接选择 Registry.ClassesRoot/CurrentUser/LocalMachine 等；源码未检索到 RegistryView 或 OpenBaseKey。现工程 AnyCPU 且 Prefer32Bit=false，实际视图随进程架构变化。HKCR 合并来源未被拆解为 HKCU/HKLM 物理位置。

影响：改成 x64 后不能假定覆盖 32 位注册；备份、稳定标识及写入作用域不完整。最小改动：Windows 适配层显式携带 hive/view/物理位置，先固定 win-x64 发布；副作用是扫描结果需要去重和来源标注。测试同名 HKCU/HKLM、两视图、权限拒绝和来源冲突，待执行。

## SHL-002 / P1：有限 UWP 识别不等于 Win11 全量支持

- `Methods/UwpHelper.cs:10/11` 使用 PackagedCom/Package 和 AppModel PackageRepository。
- `ShellList.LoadUwpModeItem:560` 按 XML 字典加载 UwpModeItem；`ShellItem.cs:348` 读取 ExplorerCommandHandler 作为 GUID 来源。
- `UwpModeItem.ItemVisible:28/41` 以通用 GUID Blocked 列表判断和修改；`DeleteMe:95` 删除类注册路径。
- 未见完整 IExplorerCommand/包扩展发现与能力策略实现；不能由注册表字段推断现代菜单修改可靠生效。
- 最小处理：现代/未知项先只读，保留来源、机制及不确定状态；需逐机制建立可修改证据后才解锁。兼容副作用：部分旧按钮将不可用，应清楚标明原因。VM 验证包卸载/更新、多用户、Explorer 新旧菜单及恢复，未执行。

## SHL-003 / P1：COM 与 P/Invoke 验证缺口

`Common.Methods/ShellLink.cs` 定义 COM 接口和快捷方式实例；`Methods/WinXHasher.cs:29/50/62` 定义 COM 接口及属性存储；ExternalProgram、ResourceIcon/String、ElevatedFileDroper、RegTrustedInstaller 使用原生 API。

Program.Main 的 STA 已确认，但句柄/COM 释放、结构布局、字符编码和全部签名的 x64 ABI 尚未逐项动态验证。不得把 Shell COM 全部扔入 Task.Run；迁移前保留 STA 调用，按接口建立成功、失败和对象释放测试。测试 x64、空格/Unicode 路径、无效 lnk、DLL 缺失、Shell API 失败和重复扫描资源占用。

## SHL-004 / P1：WinX 加载会写文件

`WinXList.LoadItems:16` → LoadWinXItems:25 → AppConfig.WinXSortable 条件下 GetSortedPaths:143；后者 DesktopIni.Delete/SetLocalizedFileNames:168/169、File.Move:170、ShellLink.Save:174-177。这是加载路径的实际写入，不仅是显式点击排序。

建议将重排变为明确用户动作；读取只计算显示顺序。旧行为改变需记录，防止“为兼容排序”恢复隐式写入。先注入临时 WinX 根目录测试，再在 VM 对比磁盘和 Explorer 行为；未执行。回滚需原 lnk、名称、desktop.ini 快照。

## 平台声明

当前宿主仅核实为 Windows 10.0.19045；没有 Windows 11 或 LTSC 测试结果。官方 Windows 10 .NET 支持限定 LTSC/Enterprise，不能用宿主已安装 SDK 证明属于官方支持矩阵。发布声明应在目标机分别验收后填写。

官方依据：[.NET Windows 支持矩阵](https://learn.microsoft.com/en-us/dotnet/core/install/windows)，查阅日期 2026-11-02。

## COM / 原生签名检索索引

签名存在已核实，ABI 和生命周期待逐项运行验证；注释或普通 ToInt32 也可能命中。

```text
ContextMenuX\Common.Methods\ControlExtension.cs:9:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ControlExtension.cs:12:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ControlExtension.cs:29:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ControlExtension.cs:32:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ExternalProgram.cs:228:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ExternalProgram.cs:231:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ExternalProgram.cs:234:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ExternalProgram.cs:237:        [DllImport("user32.dll", CharSet = CharSet.Auto)]
ContextMenuX\Common.Methods\ExternalProgram.cs:240:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ExternalProgram.cs:243:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ExternalProgram.cs:246:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ExternalProgram.cs:249:        [DllImport("shell32.dll", ExactSpelling = true)]
ContextMenuX\Common.Methods\ExternalProgram.cs:252:        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
ContextMenuX\Common.Methods\ExternalProgram.cs:255:        [DllImport("shell32.dll", ExactSpelling = true)]
ContextMenuX\Common.Methods\ExternalProgram.cs:258:        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
ContextMenuX\Common.Methods\ExternalProgram.cs:261:        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
ContextMenuX\Common.Methods\ExternalProgram.cs:267:            [MarshalAs(UnmanagedType.LPTStr)]
ContextMenuX\Common.Methods\ExternalProgram.cs:269:            [MarshalAs(UnmanagedType.LPTStr)]
ContextMenuX\Common.Methods\ExternalProgram.cs:271:            [MarshalAs(UnmanagedType.LPTStr)]
ContextMenuX\Common.Methods\ExternalProgram.cs:273:            [MarshalAs(UnmanagedType.LPTStr)]
ContextMenuX\Common.Methods\ExternalProgram.cs:278:            [MarshalAs(UnmanagedType.LPTStr)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:20:        [DllImport("user32.dll", SetLastError = true)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:21:        [return: MarshalAs(UnmanagedType.Bool)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:24:        [DllImport("user32.dll", SetLastError = true)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:25:        [return: MarshalAs(UnmanagedType.Bool)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:28:        [DllImport("shell32.dll", SetLastError = false)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:31:        [DllImport("shell32.dll", SetLastError = false, CharSet = CharSet.Unicode)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:34:        [DllImport("shell32.dll", SetLastError = false)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:37:        [DllImport("shell32.dll", SetLastError = false)]
ContextMenuX\Common.Methods\ElevatedFileDroper.cs:40:        [StructLayout(LayoutKind.Sequential)]
ContextMenuX\Methods\WinXHasher.cs:17:        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
ContextMenuX\Methods\WinXHasher.cs:19:            [In][MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U1, SizeParamIndex = 1)] byte[] pbData, int cbData,
ContextMenuX\Methods\WinXHasher.cs:20:            [Out][MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U1, SizeParamIndex = 3)] byte[] pbHash, int cbHash);
ContextMenuX\Methods\WinXHasher.cs:22:        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
ContextMenuX\Methods\WinXHasher.cs:23:        private static extern uint SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string pszPath,
ContextMenuX\Methods\WinXHasher.cs:24:        IBindCtx pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem ppv);
ContextMenuX\Methods\WinXHasher.cs:26:        [DllImport("propsys.dll", CharSet = CharSet.Unicode, SetLastError = true)]
ContextMenuX\Methods\WinXHasher.cs:27:        private static extern int PSGetPropertyKeyFromName([In][MarshalAs(UnmanagedType.LPWStr)] string pszCanonicalName, out PropertyKey propkey);
ContextMenuX\Methods\WinXHasher.cs:29:        [ComImport]
ContextMenuX\Methods\WinXHasher.cs:50:        [ComImport]
ContextMenuX\Methods\WinXHasher.cs:55:            void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
ContextMenuX\Methods\WinXHasher.cs:62:        [ComImport]
ContextMenuX\Methods\WinXHasher.cs:68:            [return: MarshalAs(UnmanagedType.Interface)]
ContextMenuX\Methods\WinXHasher.cs:73:            [return: MarshalAs(UnmanagedType.LPWStr)]
ContextMenuX\Methods\WinXHasher.cs:80:            [return: MarshalAs(UnmanagedType.Interface)]
ContextMenuX\Methods\WinXHasher.cs:83:            [return: MarshalAs(UnmanagedType.Interface)]
ContextMenuX\Methods\WinXHasher.cs:84:            object GetPropertyStoreWithCreateObject(GPS flags, [MarshalAs(UnmanagedType.IUnknown)] object punkCreateObject, [In] ref Guid riid);
ContextMenuX\Methods\WinXHasher.cs:86:            [return: MarshalAs(UnmanagedType.Interface)]
ContextMenuX\Methods\WinXHasher.cs:89:            [return: MarshalAs(UnmanagedType.Interface)]
ContextMenuX\Methods\WinXHasher.cs:103:            [return: MarshalAs(UnmanagedType.LPWStr)]
ContextMenuX\Methods\WinXHasher.cs:110:            [return: MarshalAs(UnmanagedType.Bool)]
ContextMenuX\Methods\WinXHasher.cs:114:        [StructLayout(LayoutKind.Sequential, Pack = 4)]
ContextMenuX\Methods\WinXHasher.cs:121:        [StructLayout(LayoutKind.Explicit, Pack = 1)]
ContextMenuX\Common.Methods\FileExtension.cs:40:        [DllImport("shlwapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
ContextMenuX\Common.Controls\MyMainForm.cs:58:                    switch(m.WParam.ToInt32())
ContextMenuX\Common.Controls\MyMainForm.cs:73:                    switch(m.WParam.ToInt32())
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:19:            [StructLayout(LayoutKind.Sequential)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:26:            [StructLayout(LayoutKind.Sequential)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:33:            [StructLayout(LayoutKind.Sequential)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:37:                [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:104:            [DllImport("advapi32.dll", SetLastError = true)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:105:            [return: MarshalAs(UnmanagedType.Bool)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:109:            [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:110:            [return: MarshalAs(UnmanagedType.Bool)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:113:            [DllImport("advapi32.dll", SetLastError = true)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:114:            [return: MarshalAs(UnmanagedType.Bool)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:117:            [DllImport("kernel32.dll", SetLastError = true)]
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:120:            [DllImport("kernel32.dll", SetLastError = true)]
ContextMenuX\Common.Controls\IconDialog.cs:10:        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "#62", SetLastError = true)]
ContextMenuX\Common.Methods\ResourceString.cs:13:        [DllImport("shlwapi.dll", BestFitMapping = false, CharSet = CharSet.Unicode,
ContextMenuX\Common.Methods\ResourceIcon.cs:12:        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
ContextMenuX\Common.Methods\ResourceIcon.cs:15:        [DllImport("user32.dll", SetLastError = true)]
ContextMenuX\Common.Methods\ResourceIcon.cs:18:        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
ContextMenuX\Common.Methods\ResourceIcon.cs:21:        [DllImport("kernel32.dll")]
ContextMenuX\Common.Methods\ResourceIcon.cs:24:        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
ContextMenuX\Common.Methods\ResourceIcon.cs:27:        [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Auto)]
ContextMenuX\Common.Methods\ResourceIcon.cs:30:        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
ContextMenuX\Common.Methods\ResourceIcon.cs:36:            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
ContextMenuX\Common.Methods\ResourceIcon.cs:38:            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
ContextMenuX\Common.Methods\SingleInstance.cs:13:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\SingleInstance.cs:16:        [DllImport("user32.dll")]
ContextMenuX\Common.Methods\ShellLink.cs:13:        [ComImport]
ContextMenuX\Common.Methods\ShellLink.cs:18:            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, ref WIN32_FIND_DATAW pfd, uint fFlags);
ContextMenuX\Common.Methods\ShellLink.cs:21:            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
ContextMenuX\Common.Methods\ShellLink.cs:22:            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
ContextMenuX\Common.Methods\ShellLink.cs:23:            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
ContextMenuX\Common.Methods\ShellLink.cs:24:            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
ContextMenuX\Common.Methods\ShellLink.cs:25:            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
ContextMenuX\Common.Methods\ShellLink.cs:26:            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
ContextMenuX\Common.Methods\ShellLink.cs:31:            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
ContextMenuX\Common.Methods\ShellLink.cs:32:            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
ContextMenuX\Common.Methods\ShellLink.cs:33:            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
ContextMenuX\Common.Methods\ShellLink.cs:35:            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
ContextMenuX\Common.Methods\ShellLink.cs:38:        [ComImport]
ContextMenuX\Common.Methods\ShellLink.cs:43:        [ComImport]
ContextMenuX\Common.Methods\ShellLink.cs:90:        [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
ContextMenuX\Common.Methods\ShellLink.cs:101:            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MAX_PATH)]
ContextMenuX\Common.Methods\ShellLink.cs:103:            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
ContextMenuX\Controls\DetailedEditList.cs:102:                                defaultValue = ruleXE.HasAttribute("Default") ? Convert.ToInt32(ruleXE.GetAttribute("Default")) : 0;
ContextMenuX\Controls\DetailedEditList.cs:103:                                maxValue = ruleXE.HasAttribute("Max") ? Convert.ToInt32(ruleXE.GetAttribute("Max")) : int.MaxValue;
ContextMenuX\Controls\DetailedEditList.cs:104:                                minValue = ruleXE.HasAttribute("Min") ? Convert.ToInt32(ruleXE.GetAttribute("Min")) : int.MinValue;
ContextMenuX\Controls\DetailedEditList.cs:199:                                                else rules[i].TurnOnValue = Convert.ToInt32(turnOn);
ContextMenuX\Controls\DetailedEditList.cs:201:                                                else rules[i].TurnOffValue = Convert.ToInt32(turnOff);
ContextMenuX\Controls\EnhanceMenusItem.cs:68:                                key.SetValue(xa.Name, Convert.ToInt32(xa.Value, num), RegistryValueKind.DWord);
ContextMenuX\Controls\EnhanceMenusItem.cs:125:                int windowStyle = seXE.HasAttribute("WindowStyle") ? Convert.ToInt32(seXE.GetAttribute("WindowStyle")) : 1;
ContextMenuX\Controls\RuleItem.cs:287:                int num = Convert.ToInt32(value);
ContextMenuX\Controls\RuleItem.cs:441:                int num = Convert.ToInt32(value);
ContextMenuX\Controls\ShellItem.cs:175:                    if(Convert.ToInt32(Registry.GetValue(RegPath, "HideBasedOnVelocityId", 0)) == 0x639bc8) return false;
ContextMenuX\Controls\ShellItem.cs:183:                    if(WinOsVersion.Current > WinOsVersion.Vista && Convert.ToInt32(Registry.GetValue(RegPath, "CommandFlags", 0)) % 16 >= 8) return false;
ContextMenuX\Controls\ShellItem.cs:195:                        if(WinOsVersion.Current > WinOsVersion.Vista && Convert.ToInt32(Registry.GetValue(RegPath, "CommandFlags", 0)) % 16 >= 8)
ContextMenuX\Controls\ShellSubMenuDialog.cs:295:                        int value = Convert.ToInt32(Microsoft.Win32.Registry.GetValue(regPath, "CommandFlags", 0));
```

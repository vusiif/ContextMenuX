# 注册表、权限和写入路径审计

基线及路径定义见 [00_REPOSITORY_MAP.md](00_REPOSITORY_MAP.md)。全部为静态确认/待动态复现；本轮未读取或改写实际菜单的 Owner、DACL 或值。全文检索索引见文末。

## SEC-001 / P0：扫描显式尝试接管所有权

- 证据链：`MainForm.SwitchItem:248` → `ShellList.LoadItems:174/282` → `RegTrustedInstaller.TakeRegKeyOwnerShip:160`（ShellList:285）；`LoadShellItems:290`、`LoadShellExItems:303` → TakeRegTreeOwnerShip（295、310）。刷新 `MainForm.RefreshApp:221` 再次加载。
- 其他查看入口：`ShellSubMenuDialog.cs:291` 子项 LoadItems；`ShellStoreDialog.cs:164` StoreShellItem 构造；都显式接管子树。
- 实现：`RegTrustedInstaller.cs:166` 先尝试 writable 打开；失败后启用 TakeOwnership/Restore 特权（176、180），设置当前用户 Owner（192、193），加入 FullControl（196-199）。恢复 Owner/DACL 的代码被注释；异常被吞（217）。实际是否成功取决于键权限和令牌，未动态验证。
- 用户影响：浏览/刷新可能持久改变系统权限；不能对外称扫描只读。
- 最小修复：从扫描和对象构造删除接管调用；不可读键返回受限结果，不重试写权限。显式写入另行处理权限。
- 副作用：过去依赖接管才能访问的项可能显示为受限或操作失败；不能用管理员重试/后台接管掩盖。
- 验证：VM 中有权限/拒绝读取夹具，对比 Owner、DACL、值和子项；同时验证刷新/详情/CommandStore/子菜单。
- 回滚：源码可用 Git 回退；已经发生的系统 ACL 变化不能靠回退程序修复，必须依赖变更前安全描述符。负责人：后续安全阶段执行者；验收未完成。

## SEC-002 / P0：通用读取层混入接管且参数不一致

- `RegistryEx.GetRegistryKey:147-160` 在 writable=false 时也调用 `TakeRegTreeOwnerShip(keyPath)`；此处 keyPath 已去掉 hive。
- 接管 API 注释要求完整路径；TakeRegTreeOwnerShip:228 → TakeRegKeyOwnerShip:166 → RegistryEx.GetRegistryKey 再入，失败后又尝试特权/访问路径；内部 catch 吞错。**不能直接推断每次普通读取都会成功改 ACL，也不能仅凭交叉调用宣称必然无限递归**。常规去 hive 路径会在根解析处失败并被吞。
- 最小修复：读取层仅解析和 OpenSubKey，彻底去掉隐式接管。不要将 keyPath 改成 regPath 来“修正”并扩大接管范围。
- 测试：有效/无效 hive、缺失键、访问拒绝、只读/可写请求，保证没有 SetAccessControl 或特权 API 调用；与 SEC-001 一同复核。Owner/DACL 动态结果待测。

## SEC-003 / P0：移动与删除缺少可验证恢复闭环

- `RegistryEx.CopyTo:21` 复制值和子键；未快照目标，不复制安全描述符，GetValue 未显式禁用 ExpandString 展开。
- `MoveTo:44/50` 直接 CopyTo → DeleteKeyTree，无目标冲突保护、完整性校验、日志和补偿。`DeleteKeyTree:86` 默认吞异常；`DeleteValue:78` 未显式释放返回键。
- 入口：ShellExItem:96、ShellNewItem:112、IEItem:51/62，以及 ShellSubMenuDialog:385-387 三次移动交换顺序。
- 删除 UI：`Interfaces/ITsiDeleteItem.cs:33` 在部分 AutoBackup 路径导出后即继续；`ExternalProgram.ExportRegistry:196` 只等 regedit 退出，未检查退出码、文件存在/内容；.reg 也不是 ACL 快照。
- 风险：部分复制、覆盖或删除失败可丢数据/误报成功。最小修复：先快照和值类型保真，验证备份成功才允许执行；目标冲突策略和分步日志；失败停止并补偿，不宣传数据库事务。
- 测试：HKCU 独立测试树，原始 ExpandString、各种值类型、目标已存在、复制中断、删除拒绝、回滚失败。回滚策略必须记录源/目标两侧；尚未执行。负责人：安全写入阶段；验收未完成。

## SEC-004 / P1：显式 ACL 和令牌操作另需边界

- `ShellNewList.ShellNewLockItem.Lock:280` 加 Everyone Deny（Delete/WriteKey）；UnLock:291 遍历删除匹配规则并 SetAccessControl:306。排序 SaveSorting:119 → UnLock → 写 Classes → Lock；存在中途失败状态。
- `SendToItem.cs:162` 在编辑时接管关联键，与扫描接管区别处理。
- `RegTrustedInstaller.NativeMethod.TrySetPrivilege:129` 使用 OpenProcessToken / AdjustTokenPrivileges；未见令牌 CloseHandle 和恢复原特权的闭环，成功时还需检验未分配特权情形。
- `App.manifest:7` 全程 requireAdministrator；`ElevatedFileDroper.cs` ChangeWindowMessageFilter/Ex 为提升窗口拖放适配。不可在本次只读审计中删除 UAC。
- 最小修复：ACL 操作独立显式授权、快照并恢复精确规则；令牌句柄用明确生命周期；拒绝访问应返回结构化失败。测试在 VM，不在宿主。

## 写入入口分类

| 触发 | 实现 / 写入对象 | 状态 |
|---|---|---|
| 启动、导航、刷新 | ShellList → SEC-001/002；AppConfig 初始化创建配置目录；Updater 后台更新文件 | 读取副作用已静态确认 |
| 查看公共菜单、子菜单、详情上下文 | StoreShellItem、SubShellList、ITsiRegExportItem.Opening → GetRegistryKey | 受接管路径影响 |
| 启禁和编辑 | ShellItem、ShellExItem、ShellNewItem、OpenWithItem、IEItem、UwpModeItem、GuidBlockedItem、ITsiGuidItem | 直接 SetValue/DeleteValue/移动；需要按机制审查 |
| 新建、复制和规则切换 | NewShellDialog、NewOpenWithDialog、NewIEDialog、EnhanceMenusItem、RuleItem、ShellList、ShellSubMenuDialog | CreateSubKey/SetValue/CopyTo/删除，部分 XML/INI 规则写文件 |
| 删除 | ITsiDeleteItem → 各 DeleteMe → RegistryEx.DeleteKeyTree 或 File/Directory 删除 | 自动备份覆盖不全且未校验 |
| 排序、锁定 | ShellNewList、ShellSubMenuDialog；WinXList/Item/GroupItem | ACL、注册表值、树移动或文件写入 |
| 外部工具 | ExternalProgram 导出/重启 Explorer/打开方式/定位；ShellLink、WinXHasher | 进程、临时文件、COM 属性修改 |

本索引检索常见写入及权限 API，并人工阅读上述重点链路；反射属性赋值、XML 驱动规则和 COM 内部副作用尚不能通过字符串匹配穷尽。动态系统级验收仍未完成。

## 全量关键词命中索引（可追溯检索结果）

命令：`rg -n 'SetValue\(|DeleteValue\(|CreateSubKey\(|DeleteSubKey|DeleteKeyTree\(|MoveTo\(|CopyTo\(|SetAccessControl\(|TakeReg|AdjustTokenPrivileges|OpenProcessToken|ChangeWindowMessageFilter' ContextMenuX -g '*.cs'`

包含注释、反射、数组 CopyTo 和 INI 同名方法等非注册表命中；此索引不是每条命中均属漏洞的声明。绝对路径及本地行号如下。

```text
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Controls\SelectDialog.cs:66:                    cmbItems.Items.CopyTo(value, 0);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Methods\WinXHasher.cs:44:            void SetValue([In] ref PropertyKey key, [In] ref PropVariant pv);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Methods\WinXHasher.cs:196:            store.SetValue(ref pk, ref pv);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Methods\DesktopIni.cs:23:            writer.SetValue(LocalizedFileNames, fileName, name);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Methods\AppString.cs:27:                    pi.SetValue(type, GetValue(type.Name, pi.Name), null);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\IEItem.cs:51:                    RegistryEx.MoveTo(RegPath, newPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\IEItem.cs:62:                RegistryEx.MoveTo(RegPath, BackupPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\IEItem.cs:72:                Registry.SetValue(RegPath, "", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\IEItem.cs:116:            RegistryEx.DeleteKeyTree(this.RegPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\IEItem.cs:117:            RegistryEx.DeleteKeyTree(this.BackupPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Methods\AppConfig.cs:88:            ConfigWriter.SetValue("General", key, value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Methods\AppConfig.cs:99:            ConfigWriter.SetValue("Window", key, value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\GuidBlockedList.cs:54:                        Array.ForEach(BlockedPaths, path => Registry.SetValue(path, value, ""));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:29:                else RegistryEx.DeleteKeyTree(RegPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:58:                                key.SetValue(xa.Name, Environment.ExpandEnvironmentVariables(xa.Value), RegistryValueKind.String);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:61:                                key.SetValue(xa.Name, xa.Value, RegistryValueKind.ExpandString);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:64:                                key.SetValue(xa.Name, XmlDicHelper.ConvertToBinary(xa.Value), RegistryValueKind.Binary);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:68:                                key.SetValue(xa.Name, Convert.ToInt32(xa.Value, num), RegistryValueKind.DWord);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:86:                Registry.SetValue(regPath, "", defaultValue);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:134:            Registry.SetValue(regPath, "", command);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:186:                    Registry.SetValue(regPath, "", this.Guid.ToString("B"));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\EnhanceMenusItem.cs:194:                            RegistryEx.DeleteKeyTree(regPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\ElevatedFileDroper.cs:22:        private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint message, ChangeFilterAction action, in ChangeFilterStruct pChangeFilterStruct);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\ElevatedFileDroper.cs:26:        private static extern bool ChangeWindowMessageFilter(uint msg, ChangeWindowMessageFilterFlags flags);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\ElevatedFileDroper.cs:47:        enum ChangeWindowMessageFilterFlags : uint
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\ElevatedFileDroper.cs:108:                        error = !ChangeWindowMessageFilterEx(ctr.Handle, msg, ChangeFilterAction.MSGFLT_ALLOW, in status);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\ElevatedFileDroper.cs:112:                        error = !ChangeWindowMessageFilter(msg, ChangeWindowMessageFilterFlags.MSGFLT_ADD);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\GuidBlockedItem.cs:95:            Array.ForEach(GuidBlockedList.BlockedPaths, path => RegistryEx.DeleteValue(path, this.Value));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:106:            private static extern bool AdjustTokenPrivileges([In] IntPtr accessTokenHandle, [In] bool disableAllPrivileges,
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:115:            private static extern bool OpenProcessToken([In] IntPtr processHandle, [In] TokenAccessRights desiredAccess, [In, Out] ref IntPtr tokenHandle);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:133:                blRc = OpenProcessToken(GetCurrentProcess(), TokenAccessRights.AllAccess, ref processToken);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:150:                blRc = AdjustTokenPrivileges(processToken, false, ref newTP, 16, ref oldTP, ref retrunLength);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:160:        public static void TakeRegKeyOwnerShip(string regPath)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:193:                    key.SetAccessControl(security);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:199:                    key.SetAccessControl(security);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:202:                    \\key.SetValue("temp", "");\\示例
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:206:                    \\key.SetAccessControl(security);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:210:                    \\key.SetAccessControl(security);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:225:        public static void TakeRegTreeOwnerShip(string regPath)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:228:            TakeRegKeyOwnerShip(regPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegTrustedInstaller.cs:236:                        TakeRegTreeOwnerShip($@"{key.Name}\{subKeyName}");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\DirectoryEx.cs:7:        public static void CopyTo(string srcDirPath, string dstDirPath)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\DirectoryEx.cs:15:                srcFi.CopyTo(dstFilePath, true);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\DirectoryEx.cs:20:                CopyTo(srcSubDi.FullName, dstSubDi.FullName);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\AppSettingBox.cs:193:                DirectoryEx.CopyTo(AppConfig.ConfigDir, newPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\NewOpenWithDialog.cs:89:                    key.SetValue("FriendlyAppName", ItemText);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\NewOpenWithDialog.cs:93:                    cmdKey.SetValue("", ItemCommand);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:82:                    Registry.SetValue(RegPath, "OnlyInBrowserWindow", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:84:                else RegistryEx.DeleteValue(RegPath, "OnlyInBrowserWindow");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:96:                    Registry.SetValue(RegPath, "Extended", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:98:                else RegistryEx.DeleteValue(RegPath, "Extended");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:108:                if(value) Registry.SetValue(RegPath, "NoWorkingDirectory", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:109:                else RegistryEx.DeleteValue(RegPath, "NoWorkingDirectory");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:119:                if(value) Registry.SetValue(RegPath, "NeverDefault", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:120:                else RegistryEx.DeleteValue(RegPath, "NeverDefault");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:130:                if(value) Registry.SetValue(RegPath, "ShowAsDisabledIfHidden", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:131:                else RegistryEx.DeleteValue(RegPath, "ShowAsDisabledIfHidden");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:156:                        Registry.SetValue(RegPath, "Position", "top");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:159:                        Registry.SetValue(RegPath, "Position", "bottom");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:162:                        RegistryEx.DeleteValue(RegPath, "Position");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:193:                        RegistryEx.DeleteValue(RegPath, "LegacyDisable");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:194:                        RegistryEx.DeleteValue(RegPath, "ProgrammaticAccessOnly");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:197:                            RegistryEx.DeleteValue(RegPath, "CommandFlags");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:203:                        RegistryEx.DeleteValue(RegPath, "HideBasedOnVelocityId");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:210:                            Registry.SetValue(RegPath, "HideBasedOnVelocityId", 0x639bc8);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:226:                                Registry.SetValue(RegPath, "LegacyDisable", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:228:                            Registry.SetValue(RegPath, "ProgrammaticAccessOnly", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:271:                    Registry.SetValue(RegPath, "MUIVerb", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:287:                Registry.SetValue(CommandPath, "", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:297:                if(value) Registry.SetValue(RegPath, "HasLUAShield", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:298:                else RegistryEx.DeleteValue(RegPath, "HasLUAShield");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:307:                if(value != null) Registry.SetValue(RegPath, "Icon", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:308:                else RegistryEx.DeleteValue(RegPath, "Icon");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellItem.cs:540:            RegistryEx.DeleteKeyTree(this.RegPath, true);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\NewShellDialog.cs:164:                    using(var key = shellKey.CreateSubKey(keyName, true))
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\NewShellDialog.cs:166:                        key.SetValue("MUIVerb", ItemText);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\NewShellDialog.cs:168:                            key.SetValue("SubCommands", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\NewShellDialog.cs:176:                                key.CreateSubKey("command", true).SetValue("", command);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\RuleItem.cs:122:                        Registry.SetValue(rule.RegPath, rule.ValueName, data, rule.ValueKind);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\RuleItem.cs:126:                        RegistryEx.DeleteValue(rule.RegPath, rule.ValueName);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\RuleItem.cs:294:                Registry.SetValue(Rule.RegPath, Rule.ValueName, value, Rule.ValueKind);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\RuleItem.cs:349:                Registry.SetValue(Rule.RegPath, Rule.ValueName, value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\RuleItem.cs:382:                IniWriter.SetValue(Rule.Section, Rule.KeyName, value ? Rule.TurnOnValue : Rule.TurnOffValue);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\RuleItem.cs:448:                IniWriter.SetValue(Rule.Section, Rule.KeyName, value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\RuleItem.cs:501:                IniWriter.SetValue(Rule.Secation, Rule.KeyName, value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\SendToItem.cs:162:                            RegTrustedInstaller.TakeRegTreeOwnerShip(regPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\SendToItem.cs:163:                            Registry.SetValue(regPath, "", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:112:                RegistryEx.MoveTo(RegPath, BackupPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:136:                RegistryEx.DeleteValue(RegPath, "MenuText");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:137:                Registry.SetValue(DefaultOpenModePath, "FriendlyTypeName", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:152:            set => Registry.SetValue(RegPath, "IconPath", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:177:            set => Registry.SetValue(RegPath, "Data", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:189:                        RegistryEx.DeleteValue(RegPath, "Command");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:194:                    Registry.SetValue(RegPath, "Command", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:210:                    Registry.SetValue($@"{RegPath}\Config", "BeforeSeparator", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:217:                        ckey.DeleteValue("BeforeSeparator");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:220:                            snkey.DeleteSubKey("Config");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:317:            RegistryEx.DeleteKeyTree(this.RegPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewItem.cs:318:            RegistryEx.DeleteKeyTree(this.BackupPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:21:        public static void CopyTo(this RegistryKey srcKey, RegistryKey dstKey)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:25:                dstKey.SetValue(name, srcKey.GetValue(name), srcKey.GetValueKind(name));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:30:                using(RegistryKey dstSubKey = dstKey.CreateSubKey(name, true))
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:31:                    srcSubKey.CopyTo(dstSubKey);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:35:        public static void CopyTo(string srcPath, string dstPath)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:40:                CopyTo(srcKey, dstKey);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:44:        public static void MoveTo(this RegistryKey srcKey, RegistryKey dstKey)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:46:            CopyTo(srcKey, dstKey);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:47:            DeleteKeyTree(srcKey.Name, true);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:50:        public static void MoveTo(string srcPath, string dstPath)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:52:            CopyTo(srcPath, dstPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:53:            DeleteKeyTree(srcPath, true);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:56:        public static RegistryKey CreateSubKey(this RegistryKey key, string subKeyName, bool writable)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:58:            using(key.CreateSubKey(subKeyName))
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:78:        public static void DeleteValue(string regPath, string valueName, bool throwOnMissingValue = false)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:80:            GetRegistryKey(regPath, true)?.DeleteValue(valueName, throwOnMissingValue);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:86:        public static void DeleteKeyTree(string regPath, bool throwOnMissingKey = false)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:92:                GetRegistryKey(dirPath, true)?.DeleteSubKeyTree(keyName);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:154:                if(create) return root.CreateSubKey(keyPath, writable);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\RegistryEx.cs:157:                    RegTrustedInstaller.TakeRegTreeOwnerShip(keyPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewList.cs:131:            Registry.SetValue(ShellNewPath, "Classes", extensions.ToArray());
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewList.cs:170:                    using(RegistryKey snKey = exKey.CreateSubKey("ShellNew", true))
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewList.cs:173:                        if(string.IsNullOrEmpty(defaultOpenMode)) exKey.SetValue("", openMode);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewList.cs:176:                        if(bytes != null) snKey.SetValue("Data", bytes, RegistryValueKind.Binary);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewList.cs:177:                        else snKey.SetValue("NullFile", "", RegistryValueKind.String);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewList.cs:287:                    key.SetAccessControl(rs);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellNewList.cs:306:                    key.SetAccessControl(rs);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellStoreDialog.cs:164:            RegTrustedInstaller.TakeRegTreeOwnerShip(regPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:128:                    Registry.SetValue(path, "DefaultDropEffect", data, RegistryValueKind.DWord);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:160:                if(value == null) RegistryEx.DeleteValue(path, "PerceivedType");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:161:                else Registry.SetValue(path, "PerceivedType", value, RegistryValueKind.String);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:285:            RegTrustedInstaller.TakeRegKeyOwnerShip(scenePath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:295:                RegTrustedInstaller.TakeRegTreeOwnerShip(shellKey.Name);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:310:                RegTrustedInstaller.TakeRegTreeOwnerShip(shellExKey.Name);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:421:                        RegistryEx.CopyTo(srcPath, dstPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellList.cs:511:                        Registry.SetValue(regPath, "", guid.ToString("B"));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\NewIEDialog.cs:61:                Microsoft.Win32.Registry.SetValue(RegPath, "", ItemCommand);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\UwpModeItem.cs:46:                        RegistryEx.DeleteValue(path, Guid.ToString("B"));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\UwpModeItem.cs:50:                        Registry.SetValue(path, Guid.ToString("B"), "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\UwpModeItem.cs:97:            RegistryEx.DeleteKeyTree(this.RegPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellExItem.cs:96:                    RegistryEx.MoveTo(RegPath, BackupPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellExItem.cs:151:            RegistryEx.DeleteKeyTree(this.RegPath, true);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellExItem.cs:152:            RegistryEx.DeleteKeyTree(this.BackupPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:36:        private void SetValue(string section, string key, ref string value, bool isGetValue)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:154:        public void SetValue(string section, string key, object value)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:156:            SetValue(section, key, value.ToString());
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:159:        public void SetValue(string section, string key, string value)
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:161:            SetValue(section, key, ref value, false);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:166:            SetValue(section, key, null);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:171:            SetValue(section, null, null);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Common.Methods\IniWriter.cs:178:            SetValue(section, key, ref value, true);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\OpenWithItem.cs:57:                Registry.SetValue(AppPath, "FriendlyAppName", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\OpenWithItem.cs:71:                else Registry.SetValue(RegPath, "", value);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\OpenWithItem.cs:80:                if(value) RegistryEx.DeleteValue(AppPath, "NoOpenWith");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\OpenWithItem.cs:81:                else Registry.SetValue(AppPath, "NoOpenWith", "");
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\OpenWithItem.cs:125:            RegistryEx.DeleteKeyTree(this.RegPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\OpenWithItem.cs:128:                if(key.GetSubKeyNames().Length == 0) RegistryEx.DeleteKeyTree(this.AppPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:152:                Microsoft.Win32.Registry.SetValue(ParentPath, "SubCommands", string.Join(";", SubKeyNames.ToArray()));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:291:                    RegTrustedInstaller.TakeRegTreeOwnerShip(shellKey.Name);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:335:                Microsoft.Win32.Registry.SetValue(regPath, "CommandFlags", 0x8);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:354:                        RegistryEx.CopyTo(srcPath, dstPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:385:                    RegistryEx.MoveTo(path1, tempPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:386:                    RegistryEx.MoveTo(path2, path1);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:387:                    RegistryEx.MoveTo(tempPath, path2);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:402:                pi.SetValue(item, regPath, null);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:429:                        if(!hasValue) key.SetValue("MUIVerb", this.ItemText);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\ShellSubMenuDialog.cs:450:                    RegistryEx.DeleteKeyTree(this.RegPath);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\Interfaces\ITsiGuidItem.cs:52:                    RegistryEx.DeleteValue(path, Item.Guid.ToString("B"));
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\Interfaces\ITsiGuidItem.cs:61:                    Microsoft.Win32.Registry.SetValue(path, Item.Guid.ToString("B"), string.Empty);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\Interfaces\ITsiGuidItem.cs:108:                    writer.SetValue(section, "Text", dlg.ItemText);
C:\Users\IceLolly\Music\Rider\ContextMenuX\ContextMenuX\Controls\Interfaces\ITsiGuidItem.cs:109:                    writer.SetValue(section, "Icon", dlg.ItemIconLocation);
```

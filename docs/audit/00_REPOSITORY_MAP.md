# 阶段 0：仓库与环境审计

审计日期：2026-11-02（Asia/Shanghai）。本轮只写审计文档，不迁移源码、不启动应用、不操作系统菜单。本文及同目录报告的源码路径均相对于 `C:/Users/IceLolly/Music/Rider/ContextMenuX/`；`文件:行号` 可据此前缀定位完整路径。状态“确认”指静态代码或命令输出已核实，不代表运行验收。

## 固定基线

- 当前分支：`master`；HEAD：`e101b63a0c9deacd64436bb69c36974c872167b8`。
- 开始时 `git status --short` 无修改；Git 提示无权访问用户级 ignore 文件。没有提交、切分支或修改忽略规则。
- 本地只有一次初始提交；不能由此推断对应的上游 SHA。上游归属由 README 和 LICENSE 保留，上游具体基线待补。
- `ContextMenuX.sln:6` 仅含 `ContextMenuX/ContextMenuX.csproj`。无项目引用、NuGet PackageReference、packages.config 或锁文件。
- 工程显式包含 111 个 C# 文件，与磁盘源文件集合一致；显式资源/Content/None 路径全部存在。

## 环境实际结果

| 检查 | 实际结果 | 意义 |
|---|---|---|
| OSDescription | Microsoft Windows 10.0.19045 | 当前宿主不是 Windows 11；版本名称/Edition 未进一步核实 |
| .NET SDK | 10.0.403，`C:/Program Files/dotnet/sdk` | 已具备目标 SDK，尚未证明现代 WinForms 工程可完整还原/发布 |
| Host | 10.0.14，x64，win-x64 | CLI 宿主为 x64 |
| WindowsDesktop Runtime / Ref pack | 10.0.14 / 10.0.14 | 桌面运行时和引用包存在 |
| 其他 runtime | NETCore 8.0.14、10.0.14；AspNetCore 10.0.14 | 不能替代 Framework 4.0 targeting pack |
| `dotnet --info` | 工作负载安装器类型初始化失败，内部 NullReferenceException | 未诊断根因，不应推断 SDK 完全损坏；后续 msbuild 实际可执行 |
| Framework v4.0 reference 目录 | 标准安装路径不存在 | 旧工程基线构建的环境缺口 |
| 旧 MSBuild | Windows Framework64/v4.0.30319/MSBuild.exe 存在；PATH 未发现 msbuild/csc | 存在运行时工具不等于存在开发引用程序集；未启动该旧工具 |
| VS Installer | vswhere.exe 存在 | 尚未核实 IDE 安装和版本 |

实际执行（禁用会写回语言文件的构建事件）：

```powershell
dotnet msbuild ContextMenuX/ContextMenuX.csproj /t:Build /p:Configuration=Debug /p:PostBuildEvent= /p:PreBuildEvent= /nologo /v:minimal
```

退出码 1：`MSB3644: 找不到 .NETFramework,Version=v4.0 的引用程序集`。失败发生在引用程序集解析阶段，**没有得到源码编译通过或失败的结论**。没有进行 Release、启动或发布测试。构建可能产生被忽略的 obj 中间文件。

## 工程结构与调用入口

| 范围 | 职责 / 依赖 |
|---|---|
| Program.cs:13 | STA Main → VisualStyles → SingleInstance → AppString → Updater.PeriodicUpdate → XmlDicHelper → MainForm |
| MainForm.cs:13、248 | 构造导航与工具栏，SwitchItem 按场景同步加载列表 |
| Controls/ | Shell、ShellEx、ShellNew、SendTo、OpenWith、WinX、IE、UWP、字典规则和各编辑窗口 |
| Controls/Interfaces/ | 通用启禁、重命名、删除、导出、定位、GUID 操作与 UI 事件 |
| Common.Controls/ | 手写 WinForms 控件、主窗体、下载和输入窗口 |
| Common.Methods/ | RegistryEx、RegTrustedInstaller、COM 快捷方式、P/Invoke、DPI、INI、外部进程 |
| Methods/ | 配置、资源/语言包装、GUID 信息、XML 字典、更新、包信息、WinX 哈希 |
| Properties/ | AssemblyInfo、manifest、图标、一个 Resources.resx、Settings.settings 与生成代码 |
| Properties/Resources/ | Images、Texts、ShellNew 模板；resx 关联资源 |
| languages/ | 9 个旁置语言文件；并非 .NET 卫星程序集方案 |
| 根目录 | README 中英、GPL-3.0 LICENSE、Update.ini、Logo、Screenshot、迁移规格 |

旧程序集引用含 PresentationFramework、System.Configuration 相关生成类型（通过框架依赖）、System.Management、System.Web、System.Deployment、System.ServiceModel.Web 等；精确引用见工程文件，不能全部照搬至现代 .NET。

## 验收边界

已完成静态检索、重点危险路径阅读和首次环境构建检查。未完成全功能运行、权限拒绝行为、ACL 前后对比、UI 截图、COM ABI 和干净机验证。九份报告是首轮审计成果，不能据此宣称所有风险已穷尽或阶段 1/2 已通过。

## 工程、源码、配置、字典与语言文件清单

以下为本轮枚举的实际文件（不含 bin/obj 构建产物）。

```text
languages\zh-TW.ini
languages\zh-CN.ini
languages\ru-RU.ini
languages\pt-BR.ini
languages\ko-KR.ini
languages\ja-JP.ini
languages\en-US.ini
languages\de-DE.ini
ContextMenuX\Properties\Settings.settings
ContextMenuX\Properties\Settings.Designer.cs
ContextMenuX\Properties\Resources.resx
ContextMenuX\Properties\Resources.Designer.cs
ContextMenuX\Properties\Resources\Texts\UwpModeItemsDic.xml
ContextMenuX\Properties\Resources\Texts\GuidInfosDic.ini
ContextMenuX\Properties\Resources\Texts\EnhanceMenusDic.xml
ContextMenuX\Properties\Resources\Texts\DetailedEditDic.xml
ContextMenuX\Properties\Resources\Texts\AppLanguageDic.ini
ContextMenuX\Properties\Resources\ShellNew\0.xml
ContextMenuX\Properties\AssemblyInfo.cs
ContextMenuX\Properties\App.manifest
ContextMenuX\Program.cs
ContextMenuX\Methods\XmlDicHelper.cs
ContextMenuX\Methods\WinXHasher.cs
ContextMenuX\Methods\UwpHelper.cs
ContextMenuX\Methods\Updater.cs
ContextMenuX\Methods\ObjectPath.cs
ContextMenuX\Methods\GuidInfo.cs
ContextMenuX\Methods\DesktopIni.cs
ContextMenuX\Methods\AppString.cs
ContextMenuX\Methods\AppMessageBox.cs
ContextMenuX\Methods\AppImage.cs
ContextMenuX\Methods\AppConfig.cs
ContextMenuX\MainForm.cs
ContextMenuX\App.config
ContextMenuX\ContextMenuX.csproj
ContextMenuX\Controls\WinXList.cs
ContextMenuX\Controls\WinXItem.cs
ContextMenuX\Controls\WinXGroupItem.cs
ContextMenuX\Controls\UwpModeItem.cs
ContextMenuX\Controls\SwitchDicList.cs
ContextMenuX\Controls\SubItemsForm.cs
ContextMenuX\Controls\ShellSubMenuDialog.cs
ContextMenuX\Controls\ShellStoreDialog.cs
ContextMenuX\Controls\ShellNewList.cs
ContextMenuX\Controls\ShellNewItem.cs
ContextMenuX\Controls\ShellList.cs
ContextMenuX\Controls\ShellItem.cs
ContextMenuX\Controls\ShellExItem.cs
ContextMenuX\Controls\ShellExecuteDialog.cs
ContextMenuX\Controls\SendToList.cs
ContextMenuX\Controls\SendToItem.cs
ContextMenuX\Controls\RuleItem.cs
ContextMenuX\Controls\OpenWithList.cs
ContextMenuX\Controls\OpenWithItem.cs
ContextMenuX\Controls\NewShellDialog.cs
ContextMenuX\Controls\NewOpenWithDialog.cs
ContextMenuX\Controls\NewLnkFileDialog.cs
ContextMenuX\Controls\NewItemForm.cs
ContextMenuX\Controls\NewItem.cs
ContextMenuX\Controls\NewIEDialog.cs
ContextMenuX\Controls\LanguagesBox.cs
ContextMenuX\Common.Methods\WinOsVersion.cs
ContextMenuX\Common.Methods\ToolTipBox.cs
ContextMenuX\Common.Methods\TextBoxExtension.cs
ContextMenuX\Common.Methods\StringExtension.cs
ContextMenuX\Common.Methods\SingleInstance.cs
ContextMenuX\Common.Methods\ShellLink.cs
ContextMenuX\Common.Methods\RichTextBoxExtension.cs
ContextMenuX\Common.Methods\ResourceString.cs
ContextMenuX\Common.Methods\ResourceIcon.cs
ContextMenuX\Common.Methods\RegTrustedInstaller.cs
ContextMenuX\Common.Methods\RegistryEx.cs
ContextMenuX\Common.Methods\MessageBoxEx.cs
ContextMenuX\Common.Methods\IniWriter.cs
ContextMenuX\Common.Methods\IniReader.cs
ContextMenuX\Common.Methods\ImageExtension.cs
ContextMenuX\Common.Methods\HighDpi.cs
ContextMenuX\Common.Methods\GuidEx.cs
ContextMenuX\Common.Methods\FormExtension.cs
ContextMenuX\Common.Methods\FileExtension.cs
ContextMenuX\Common.Methods\ExternalProgram.cs
ContextMenuX\Common.Methods\EncodingType.cs
ContextMenuX\Common.Methods\ElevatedFileDroper.cs
ContextMenuX\Common.Methods\DirectoryEx.cs
ContextMenuX\Common.Methods\ControlExtension.cs
ContextMenuX\Common.Methods\ComboBoxExtension.cs
ContextMenuX\Common.Controls\MyListBox.cs
ContextMenuX\Common.Controls\MyCheckBox.cs
ContextMenuX\Common.Controls\InputDialog.cs
ContextMenuX\Common.Controls\IconDialog.cs
ContextMenuX\Common.Controls\DownloadDialog.cs
ContextMenuX\Common.Controls\MyStatusBar.cs
ContextMenuX\Common.Controls\MySideBar.cs
ContextMenuX\Common.Controls\MyMainForm.cs
ContextMenuX\Common.Controls\PictureButton.cs
ContextMenuX\Common.Controls\MyToolBar.cs
ContextMenuX\Common.Controls\ReadOnlyTextBox.cs
ContextMenuX\Common.Controls\ResizeLimitedForm.cs
ContextMenuX\Controls\EnhanceMenusList.cs
ContextMenuX\Controls\EnhanceMenusItem.cs
ContextMenuX\Controls\EnhanceMenusDialog.cs
ContextMenuX\Controls\DictionariesBox.cs
ContextMenuX\Controls\DetailedEditList.cs
ContextMenuX\Controls\DetailedEditDialog.cs
ContextMenuX\Controls\AppSettingBox.cs
ContextMenuX\Common.Controls\SelectDialog.cs
ContextMenuX\Controls\GuidBlockedItem.cs
ContextMenuX\Controls\FoldSubItem.cs
ContextMenuX\Controls\FileExtensionDialog.cs
ContextMenuX\Controls\ExplorerRestarter.cs
ContextMenuX\Common.Controls\UAWebClient.cs
ContextMenuX\Controls\IEList.cs
ContextMenuX\Controls\IEItem.cs
ContextMenuX\Controls\GuidBlockedList.cs
ContextMenuX\Controls\Interfaces\ITsiWebSearchItem.cs
ContextMenuX\Controls\Interfaces\ITsiTextItem.cs
ContextMenuX\Controls\Interfaces\ITsiShortcutCommandItem.cs
ContextMenuX\Controls\Interfaces\ITsiRegPathItem.cs
ContextMenuX\Controls\Interfaces\ITsiRegExportItem.cs
ContextMenuX\Controls\Interfaces\ITsiIconItem.cs
ContextMenuX\Controls\Interfaces\ITsiGuidItem.cs
ContextMenuX\Controls\Interfaces\ITsiFilePathItem.cs
ContextMenuX\Controls\Interfaces\ITsiDeleteItem.cs
ContextMenuX\Controls\Interfaces\ITsiCommandItem.cs
ContextMenuX\Controls\Interfaces\ITsiAdministratorItem.cs
ContextMenuX\Controls\Interfaces\IProtectOpenItem.cs
ContextMenuX\Controls\Interfaces\IChkVisibleItem.cs
ContextMenuX\Controls\Interfaces\IBtnShowMenuItem.cs
ContextMenuX\Controls\Interfaces\IBtnMoveUpDownItem.cs
ContextMenuX\Controls\Interfaces\IBtnDeleteItem.cs
```

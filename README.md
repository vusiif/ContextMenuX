**简体中文** | **[English](README-en.md)**
# ContextMenuX
当前开发目标为 **10.0.0**。X 同时表示扩展与罗马数字 10，新版采用 **10.x** 版本号。
![](Logo/Logo.png)
------
> 🖱️ 一个纯粹的Windows右键菜单管理程序

## 主要功能
* 启用或禁用文件、文件夹、新建、发送到、打开方式、自定义文件格式、IE浏览器、WinX等右键菜单项目
* 对上述场景右键菜单项目进行修改名称、修改图标、导航注册表位置、导航文件位置、永久删除等操作
* 对上述场景右键菜单自定义添加项目，自定义菜单命令

## 兼容性能
* 当前开发版已迁移为 .NET 10 + Windows Forms，构建目标为 Windows x64。
* 10.0 的交付目标为 Windows 10 x64，当前已在 22H2 上完成部分功能验收。Windows 11 兼容性与新式右键菜单不在本版交付范围内。
* 适用于高分屏，最佳显示缩放比为150%
* 程序支持国际化多语言显示，欢迎为此程序制作语言字典

## 构建与迁移验证

安装 .NET 10 SDK，在仓库根目录执行：

```powershell
dotnet build ContextMenuX.sln -c Debug
dotnet build ContextMenuX.sln -c Release
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --commands --history
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --files
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --directories
dotnet run --project tools/MigrationSmoke/MigrationSmoke.csproj -c Release -- --navigation
dotnet publish ContextMenuX/ContextMenuX.csproj -c Release -p:PublishProfile=Portable-win-x64
```

发布配置生成 `artifacts/ContextMenuX-10.0.0-win-x64/` 自包含目录包，需整体分发。首次发布需要联网从 NuGet 还原运行时包。

制作干净机测试包时，请使用 PowerShell 7 运行 `./tools/Publish-Portable.ps1 -OutputDirectory <新的输出目录>`。脚本会生成带 `SHA256SUMS.txt` 的 ZIP、校验每个条目并输出包的 SHA-256。完整验证脚本也可加 `-Publish` 在 Release 检查通过后打包。

新增命令编辑器可校验程序路径、显示完整模板和样本预览，并编辑快捷方式工作目录；不会执行校验命令。设置页“操作历史 / 恢复…”可查看树级快照及状态，并恢复到新的或尚不存在的原位置。详见 [10.x 功能进度](docs/features/10_X_FEATURE_PROGRESS.md)；完整 10.0 尚未完成。

已接入保护的单值编辑也会保存快照；历史窗口可还原单个值，保留其他值，并拒绝覆盖外部变化。详见[单值备份与恢复](docs/security/REGISTRY_VALUE_OPERATIONS.md)。部分底层键写入、整体新建和文件操作仍待覆盖。

“操作历史 / 恢复…”菜单提供文件、目录与快捷方式历史，支持已接入的发送到/WinX 文件修改，以及 WinX 组、两处恢复默认的快照与恢复。目录失败时只提供副本提取，现场仍匹配的成功记录才可原位恢复。详见[文件恢复范围](docs/security/FILE_OPERATIONS.md)和[目录恢复范围](docs/security/DIRECTORY_OPERATIONS.md)。

树级复制/移动/删除现会强制保留带 SHA256 的数据快照并校验结果。“程序设置”中右键备份目录图标，可将快照数据恢复到新位置；不覆盖已有项，不自动还原权限。详见[写入保护与恢复说明](docs/security/REGISTRY_TREE_OPERATIONS.md)。本轮版本仍需虚拟机写入回归，之前 Tiny10 启动证据对应较早的迁移归档。

默认迁移检查覆盖资源解码、编码、基础窗体和旁置文件。`--navigation` 额外读取真实菜单，验证 MainForm 的 33 页导航、刷新和六处注册表快照；测试不执行菜单编辑或在线更新，文件页面使用独立测试目录。扫描路径的隐式权限接管及 WinX 加载自动改名已移除，详见[运行回归记录](docs/migration/READ_ONLY_NAVIGATION.md)。Tiny10 19044 无全局 .NET 环境下的人工启动已通过实际主界面截图确认，见[干净机记录](docs/migration/CLEAN_MACHINE_RESULT.md)；当前发布包的干净机启动和完整菜单操作仍待验证。在线更新仅刷新显示语言。菜单规则使用程序内置字典和 `Config/Dictionaries/User/` 中的本地规则。新建的 ShellExecute 命令依赖同目录下的 `ContextMenuX.ShellLauncher.exe`；移动安装目录后，在“更改命令”中选择“更新启动器路径”并保存。旧版生成的标准命令可在同一窗口选择“转换旧 ShellExecute 命令”，核对预览后保存。不会批量改写已有菜单。

本地规则能指定命令、脚本及配置修改。仅使用可信规则，并确保程序目录和配置目录不允许不受信任的用户写入。程序优先使用旁置的 Config，缺失时使用 %APPDATA%\ContextMenuX\Config。增强菜单生成的脚本位于配置目录的 Programs 子目录。

在 Windows x64 下运行 `./tools/Invoke-Validation.ps1` 可执行 Debug 和 Release 回归，包括独立语言进程、文件测试、界面导航和临时 HKCU 注册表读写。结果保存在 `.sandbox-test/` 下。详见[问题清单与验收状态](docs/audit/10_REMEDIATION_TRACKER.md)。

## 运行截图
![](Screenshot/Screenshot.png)

## 资源引用
* 程序主图标来自 [EasyIcon][EasyIcon]<br>
![][AppIcon]
* 程序按钮图标主要来自于 [阿里巴巴矢量图标资源库][IconFont]<br>
![](Screenshot/AppImage.png)

## 温馨提示
* 程序需要对大量的注册表项和文件进行读写删改操作，这些行为比较敏感，<br>
可能会被 Windows Defender 等误报为病毒，如发生此情况请自行添加进白名单。

* 一些特殊菜单项可能会受到其他因素影响导致不会直接显示在右键菜单中，<br>但是按照程序使用的通用规则在此程序中仍会显示为启用，这是正常的现象。

* 每个右键管理程序禁用菜单方法可能不同，建议不要同时使用多个右键菜单管理程序，<br>
大部分程序使用简单暴力的备份删除法，此程序尽可能使用了系统提供的键值进行隐藏，<br>
通过其他程序禁用的菜单项目。请先使用对应程序还原，不然可能无法在此程序中看到它。

* 此程序不用于清理未卸载干净的程序，但是可以帮助你快速定位菜单项相关注册表位置和文件位置，<br>你可以根据相关内容进行你的操作。如果你是一个电脑小白，建议只使用启用\禁用功能。

## 鸣谢与致谢 (Credits & Acknowledgments)
* 本项目基于原作者 **蓝点lilac** 开源的优秀项目 [ContextMenuManager](https://github.com/BluePointLilac/ContextMenuManager) 构建与重构。
* 特此向原作者的杰出贡献与开源精神致以诚挚的感谢！
* 感谢 [萌研社][PcMoe] 站长 @坑晨 等社区贡献者在原项目初期的答疑与支持。

## 开源协议 (License)
* 本项目遵循 [GNU General Public License v3.0 (GPL-3.0)](LICENSE) 协议开源。

  [.NET Framework]: https://dotnet.microsoft.com/download/dotnet-framework
  [EasyIcon]: https://www.easyicon.net/1208132-mouse_icon.html
  [AppIcon]: ContextMenuX/Properties/AppIcon.ico
  [IconFont]: https://www.iconfont.cn
  [PcMoe]: http://www.pcmoe.net

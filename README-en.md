**[简体中文](README.md)** | **English**
# ContextMenuX
The current development target is **10.0.0**. X means both extension and the Roman numeral 10, so the new series uses **10.x** version numbers.
![](Logo/Logo.png)
------
> 🖱️ A program to manage the Windows right-click context menu.

## Key features
* Enable and disable context menu options for files, folders, submenus (e.g. open, send to), Internet Explorer, and Win+X
* Modify menu names and icons
* Delete context menu entries
* Navigate menus in the registry or File Explorer
* Add custom menu items and commands

## Supported systems and features
* This development build targets .NET 10 + Windows Forms on Windows x64.
* Version 10.0 targets Windows 10 x64. Initial validation has run on 22H2. Windows 11 compatibility and its modern context menu are outside the scope of this release.
* Support for display scaling, optimal at 150% DPI
* Localization support

## Build and migration checks

Install the .NET 10 SDK and run from the repository root:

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

The publish profile creates a self-contained directory at `artifacts/ContextMenuX-10.0.0-win-x64/`. Distribute the entire directory. The first publish requires NuGet access to restore runtime packs.

The new command editor checks program paths, shows the full template and sample substitutions, and edits shortcut working directories without executing commands. The settings page now includes tree-operation history and data recovery into a new or absent original location. See the [10.x feature progress](docs/features/10_X_FEATURE_PROGRESS.md); the complete 10.0 scope is still in progress. New UI text currently uses Chinese.

Guarded single-value edits also keep snapshots. History can restore an individual value while preserving unrelated data and refusing external changes. See [single-value recovery](docs/security/REGISTRY_VALUE_OPERATIONS.md). Some direct key writes, whole-item creation and file operations still need coverage.

The history menu includes guarded SendTo/WinX files, WinX groups and restore-default directory operations. Matching successful directory records can be restored in place; failed directory operations only allow extraction of original copies. See [file recovery scope](docs/security/FILE_OPERATIONS.md) and [directory recovery scope](docs/security/DIRECTORY_OPERATIONS.md).

Tree copy/move/delete operations now keep checksummed data snapshots and verify results. Right-click the backup-directory icon in settings to restore data into a new location; existing keys are not overwritten and permissions are not restored automatically. See the [write-safety record](docs/security/REGISTRY_TREE_OPERATIONS.md). This build still needs VM write-operation testing; the earlier Tiny10 startup evidence applies to an older migration archive.

The default smoke check validates resources, encoding, base-window creation and output content. `--navigation` also reads real menu registrations and checks 33 MainForm pages, refresh and six registry snapshots. It invokes no menu edits or updates, and file pages use an independent test directory. Implicit ownership changes during scans and automatic WinX renaming during loading have been removed; see the [regression record](docs/migration/READ_ONLY_NAVIGATION.md). Manual startup on Tiny10 build 19044 without global .NET has been confirmed with an actual main-window screenshot; see the [clean-machine record](docs/migration/CLEAN_MACHINE_RESULT.md). Clean-machine startup of the current package and full menu actions remain unverified. Online updates refresh display languages only. Menu rules come from embedded dictionaries and local rules in `Config/Dictionaries/User/`. New ShellExecute entries use `ContextMenuX.ShellLauncher.exe` in the application directory. After moving the installation, use the command editor to update the launcher path, review the preview and save. The same editor offers explicit conversion of recognized legacy ShellExecute templates. Existing menus are never migrated in bulk.

Local rules can define commands, scripts and configuration edits. Only install trusted rules and restrict write access to the program and configuration directories. The app prefers the adjacent Config folder and otherwise uses %APPDATA%\ContextMenuX\Config. Generated scripts go in the Programs subfolder.

Run `./tools/Invoke-Validation.ps1` on Windows x64 for Debug and Release smoke checks. These include separate language processes, file operations, UI navigation and temporary HKCU registry fixtures. See the [issue tracker and validation record](docs/audit/10_REMEDIATION_TRACKER.md).

## Screenshots
![](Screenshot/Screenshot-en.png)

## Third-party resources
* Main program icon from [EasyIcon][EasyIcon]<br>![][AppIcon]
* [Button icons][AppImage] from [Alibaba Iconfont][IconFont]![](Screenshot/AppImage.png)

## Notices
* Some special menu items (Shell extensions, file encryption) may not be displayed in the context menu, but will still show as enabled within the program; this is normal.
* Different context menu manager programs may use different methods for disabling menu options. Using multiple managers at the same time is not recommended. While other programs may use destructive methods, this program utilizes the registry keys provided by the system to hide menu items when possible.
<br>If you have used other context menu managers in the past, use that program to restore the menu items before using this one in order to avoid any potential issues.
* This program is not designed to perform clean uninstalls; however, it can help you find the registry and file locations of menu items so that they can be modified. If you are not familiar with such operations, it is recommended you use the enable/disable functions only.

## Credits & Acknowledgments
* This project is refactored from and based on the excellent open-source project [ContextMenuManager](https://github.com/BluePointLilac/ContextMenuManager) created by **BluePointLilac**.
* Sincere thanks to the original author for the great contribution and open-source foundation!
* Thanks to [PcMoe][PcMoe] admin @坑晨 and community contributors.

## License
* Licensed under [GNU General Public License v3.0 (GPL-3.0)](LICENSE).

  [EasyIcon]: https://www.easyicon.net/1208132-mouse_icon.html
  [AppIcon]: ContextMenuX/Properties/AppIcon.ico
  [AppImage]: ContextMenuX/Properties/Resources/Images
  [IconFont]: https://www.iconfont.cn
  [PcMoe]: http://www.pcmoe.net
  [.NET Framework Runtime Library]: https://dotnet.microsoft.com/download/dotnet-framework

# 现有功能与回归清单

基线、路径前缀及确认状态见 [00_REPOSITORY_MAP.md](00_REPOSITORY_MAP.md)。以下为源码可见能力，不表示已运行验收。主导航证据：`MainForm.cs:43-200`、`SwitchItem:248`、各列表 LoadItems。

| 原有页面 / 场景 | 原有动作与实现 | 迁移预期 | 验证方法（均待执行） |
|---|---|---|---|
| 文件、文件夹、目录、目录背景、桌面、磁盘、所有对象 | ShellList / ShellItem / ShellExItem：枚举、启禁、改名、命令、图标、排序、删除、添加 | 保留场景及布局；扫描不写；写入能力按机制约束 | 对照导航、数量、名称及隔离菜单夹具 |
| 此电脑、回收站、库 | ShellList 特殊路径及规则项 | 保留特例；不混同一般 verb | 按场景验证显示和受保护项失败反馈 |
| 快捷方式、UWP 快捷方式、EXE、未知类型 | ShellList 类型场景 | 保留映射，不扩大承诺 | 分别准备类型夹具 |
| 自定义扩展名、PerceivedType、DirectoryType、自定义注册表路径 | 选择类型、关联菜单、修改感知类型 | 保留输入校验；读取无副作用 | 空值、无关联、非法路径和只读路径 |
| 拖放菜单、公共引用、菜单分析 | ShellEx 枚举、CommandStore、拖放解析 | 保留；STA 和权限边界明确 | 文件/目录拖放、无效输入、不同权限拖放 |
| 新建菜单 | ShellNewList / ShellNewItem：添加模板、启禁、改名图标、分隔、排序锁定 | 保留；锁定 ACL 变更必须显式、可恢复 | HKCU 专用夹具 + VM Shell 验证 |
| 发送到 | SendToList / SendToItem / NewLnkFileDialog | 保留文件与 lnk 管理 | 临时目录替身 + VM 实际目录回归 |
| 打开方式 | OpenWithList / OpenWithItem / NewOpenWithDialog | 保留友好名、命令、NoOpenWith 等语义 | 注册表夹具，不改宿主默认关联 |
| WinX | WinXList / WinXItem / WinXGroupItem / WinXHasher | 保留组、快捷方式、命令和排序；加载不得自动改文件 | 临时 WinX 目录、COM/哈希，再 VM |
| 增强菜单、详细规则 | EnhanceMenusList / DetailedEditList / RuleItem | XML 规则、INI/注册表编辑保留；写入先预览 | 测试字典及无效类型/数值边界 |
| GUID 屏蔽和 UWP 项 | GuidBlockedList / GuidBlockedItem / UwpModeItem | 不能将通用 Blocked 解释为所有现代菜单都可靠可禁用 | 有/无包、重复 CLSID、不同用户作用域 |
| IE 菜单 | IEList / IEItem / NewIEDialog | 保留旧管理入口，标明平台适用性 | 仅 VM 验证注册状态，不声称现代浏览器生效 |
| 子菜单 | ShellSubMenuDialog / ShellStoreDialog：添加、分隔、复制、移动、删除 | 保留 SubCommands 和 ExtendedSubCommandsKey，失败可恢复 | 两种子菜单结构、目标冲突和中断 |
| 通用详情与动作 | Interfaces：文件/注册表定位、属性、搜索、GUID、自定义文字、命令、图标、管理员标志、导出删除 | 保留显式动作；仅打开上下文菜单不得接管权限 | 每个接口动作、权限拒绝、非法路径 |
| 设置、语言、字典、关于 | AppSettingBox / LanguagesBox / DictionariesBox / AppConfig | 保留置顶、路径显示、隐藏禁用项、配置存储位置、自动备份和更新频率 | 9 个语言文件、中文内置回退、断网及配置只读 |
| 工具栏刷新与 Explorer 重启 | MainForm.RefreshApp:221、ExplorerRestarter、ExternalProgram.RestartExplorer:160 | 刷新只读；重启显式操作 | ACL/值/文件前后快照；VM 重启 |
| 更新与配置 | Updater、DownloadDialog、SingleInstance.Restart | 先阻止错误上游可执行更新，后重建安全发布更新链 | 假 HTTP 服务、取消、损坏下载和升级失败 |

所有动作仍需按实现逐项建立执行结果。现有 AutoBackup 主要覆盖部分删除事件，不能据此认定启禁、重命名、排序等动作已有恢复闭环。

# WinForms、资源与 DPI

基线及路径定义见 [00_REPOSITORY_MAP.md](00_REPOSITORY_MAP.md)。

## UI-001 / P1：DPI 与手写控件耦合

证据：`Common.Methods/HighDpi.cs:19` 用主屏物理宽度与 WPF SystemParameters 比值，静态缓存 DpiScale；大量自定义控件调用 DpiZoom。`Properties/App.manifest` 声明旧 dpiAware=true。

影响：现代 WinForms DPI 默认行为变化、跨屏缩放、手工尺寸和字体缩放可能叠加；静态代码不能证明当前 UI 正常。最小迁移先保留现有缩放策略并显式控制初始化，不同时启用全套 PerMonitorV2 改造。后续再验证多 DPI。测试 100/150/200%、中文长文本、键盘导航、跨屏、模态窗口和裁剪；未执行。回滚用 Git 恢复工程/DPI 改动。

## UI-002 / P1：资源发布规则必须保真

- `Properties/Resources.resx` 一份，Resources.Designer.cs 提供强类型图像、模板和文本；原工程文件引用的资源全部存在。
- `Methods/AppImage.cs`、`AppString.cs`、`XmlDicHelper.cs` 包装加载；语言另用 INI，而不是默认卫星程序集。
- languages/ 9 个文件；内置中文为 `Properties/Resources/Texts/AppLanguageDic.ini`。工程 PostBuildEvent 将其复制为 languages/zh-CN.ini，随后复制语言和 Web 字典到输出 Config。
- `Methods/AppConfig.cs:38` 起按 StartupPath/Config 是否存在选择旁置 Config 或 AppData/ContextMenuX，配置目录选择本身会影响可移植发布行为。

最小修复：SDK 转换保留 ResourceManager 基名、RootNamespace 和嵌入条目；用 MSBuild Copy 明确构建/发布的 Config/Languages 和 Dictionaries/Web 布局，禁止构建回写源码。副作用：若没有输出 Config，可能转入 AppData，必须验证配置选择及只读目录失败提示。逐项比对图标、文本、XML 和 ShellNew 模板，不以编译成功替代视觉验收。

## UI-003 / P2：同步扫描与错误吞噬

`MainForm.SwitchItem:248` 同步调用列表 LoadItems；ShellNewList 遍历扩展名、GuidInfo/UwpHelper 读取大量注册表；UAWebClient.DownloadString/DownloadData 为同步网络调用。RegTrustedInstaller 和网络帮助类含 catch 吞错。

影响：UI 卡顿、失败表现为空结果；实际耗时尚未计量。建议先记录耗时和失败，不批量将 COM 后台化；在完成安全边界和生命周期后再加取消与后台纯读取。测试大量项、断网、窗体关闭时任务结束和被释放控件；尚未执行。

## 本轮资源校验覆盖

只校验工程清单对应文件存在、111 源码集合一致、语言数量和加载规则；未做资源反序列化、图片渲染或语言内容完整性验证。未运行应用，也没有本轮 UI 截图。

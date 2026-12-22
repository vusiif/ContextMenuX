# ContextMenuX 审查复核与修复计划

**基线 `1a717b4`，目标 Windows 10 x64。实施进度见第 6 节。** 对应[第二轮 Swarm 报告](12_SWARM_CODE_REVIEW.md)及[原问题清单](10_REMEDIATION_TRACKER.md)。原报告基于 `afca129` 加当时的未提交改动，按已提交源码重新定位后制定以下顺序。

原报告的 13 组 High 中，**4 组核心问题成立，9 组部分成立**。这个统计表示证据是否支持原描述，不能直接换算成 13 个高危漏洞。建议先处理写入边界和失败保护，其次处理启动、页面容错和交互，最后用发布包验收。测试随对应修复一起提交。

## 1. 执行顺序

| 批次 | 优先级和范围 | 实施内容 | 完成条件 |
| --- | --- | --- | --- |
| A1 | P0 路径与备份，H06、M04 | 统一文件、目录、语言和历史路径规则。分别处理盘符根目录和普通目录尾分隔符。注册表备份创建、读取、状态及摘要文件都要检查目标和父链。 | 在调用写入回调前拒绝不安全目标。覆盖盘符根、尾分隔符、同名前缀、链接、备份目录与子目录交叉。合法旧快照仍可读取。 |
| A2 | P0 INI，H07、M13 | 在写入前验证节、键、值，保留删除语义。WinX 等多步操作在改快捷方式前完成验证。补齐空路径与失败回显。 | 单行输入往返不丢失，拒绝原始 CR、LF、NUL，转义文本仍可保存。拒绝时 INI、快捷方式及其属性保持原样。 |
| A3 | P0 下载，H05、M03 | 依赖 A1。目录项携带文件名、大小和摘要，手动下载、周期更新走同一校验。保留已有文件，明确报告失败。 | 使用离线响应覆盖两个来源、目录缺失或重复、错误长度和摘要、网络错误、编码、并发修改与链接目录。失败不替换原文件，不误记成功。 |
| A4 | P0 WinX，H08 | 校正互操作声明，检查每个必要属性和调用结果，失败在提交前停止。与 A2 共用快捷方式失败测试。 | 临时快捷方式可写回、重开和核对。模拟目标读取失败、属性键查找失败及计算失败，不能写入无效属性。 |
| B1 | P1 用户直接写入，H09、H10、M01–02、M12–14 | 先保护多位置写入和目标校验，再统一菜单事件的失败提示、回读和回滚。 | 取消、剪贴板占用、访问被拒、第二处失败及并发改动均有明确结果。保留第三方改动，界面与实际状态一致。 |
| B2 | P1 启动与进程，H01–03、M06–07 | 明确单实例归属、重启交接、外部启动错误及有界等待。处理文件关联 API 的两阶段返回值。 | 同路径同会话并发只有一个主实例。取消退出、长时间停留、迁移失败、助手缺失均可恢复。未知扩展名和外部程序失败不阻塞 UI。 |
| B3 | P1/P2 列表与控件，H04、H11、M08–11、M15、L01–06 | 先修文件消失、翻译串写、拖放初始化和资源释放，再补解析、窗口和高 DPI 边界。 | 单个坏项目不清空整页，反复切换无持续资源增长。翻译切换保留已有输入，拖动和缩放后焦点与列表完整。 |
| C | 发布前必须验证，H12–13、M16–19 | 分开做自动化回归与干净机验证。补清单、首启、助手和恢复流程。同步文档及语言。 | 见第 5 节。保留发布包摘要和逐项结果，不能用打包成功替代启动验收。 |

A1 首先执行。A2 和 A4 可分别开发，合并时一起验证 WinX。B1 中的数值编辑复用现有保护。每批先补能区分修复前后的用例，完成后记录文件、命令、结果、跳过项和剩余风险到交接文档。以下行号均相对基线，源文件未注明项目名时位于 `ContextMenuX/`。

## 2. 原 High 逐项判定

| 编号 | 结论 | 证据、限制与修复要点 |
| --- | --- | --- |
| H01 单实例、重启 | 部分成立 | `Common.Methods/SingleInstance.cs:21–54,70–93` 按路径和会话枚举进程，缺少原子仲裁，窗口句柄尚未创建也返回成功。`Program.cs:18–22` 在显示主窗前启动异步更新并加载字典。`MainForm.cs:28,592–604` 的关闭确认及配置迁移可能耗尽助手 `Program.cs:76–77` 的 120 秒。已有 PID、启动时间校验及取消退出处理。并发结果和超时尚未实测。采用按会话与安装路径区分的互斥和窗口就绪通知，避免单纯延长超时。 |
| H02 关联查询 | 成立 | `Common.Methods/FileExtension.cs:47–54` 两次调用均忽略结果。首次取长度期望 `S_FALSE`，校验长度有效且可分配，再要求取值返回 `S_OK`。未知类型沿用明确的空结果约定。未证明零容量构造会崩溃。参见 [AssocQueryStringW](https://learn.microsoft.com/en-us/windows/win32/api/shlwapi/nf-shlwapi-assocquerystringw)。 |
| H03 外部工具 | 部分成立 | `Common.Methods/ExternalProgram.cs:20–96` 有外层捕获，但逐字符同步等待、休眠，短根名未展开。137–146、235–245 的直接调用可抛启动异常，见 `AppSettingBox:78–81`、`LanguagesBox:155`。215–231 有无期限等待，按映像名强制结束 Explorer，需先确定本会话范围和失败处理。已有 Hidden 和 using，不能断言必然闪窗或泄漏。294–300 依赖 Edit 子窗口，缺少超时与句柄判定。Win11 记事本仅作兼容性备注。 |
| H04 XML 着色 | 部分成立 | `Common.Methods/RichTextBoxExtension.cs:48–76,105–231` 存在负索引切片和空串取首字符。带声明时先经 XDocument 解析，未覆盖其他输入。`Controls/DictionariesBox.cs:97–135` 当前着色源是内嵌资源，用户 XML 由 `Methods/XmlDicHelper.cs:24–48` 另行解析。未找到任意外部 XML 直达着色器的路径。补未闭合、纯空白、无内部子集的 DOCTYPE 测试，失败退回纯文本。 |
| H05 语言下载 | 成立 | `Common.Controls/UAWebClient.cs:22–107,111–126` 已有 2 MiB 缓冲上限、文件名筛选、解码、语言字段和同目录临时文件。未保留目录大小和摘要，替换未复核父链。`Methods/Updater.cs:56–70` 空目录会按本地文件名下载，`Controls/LanguagesBox.cs:222–246` 手动下载也共用保存函数。按来源约定校验原始字节后再转码。目录和内容来自同一上游，摘要比对只能验证一致性，不能证明发布者身份。 |
| H06 文件边界 | 部分成立 | `Methods/FileOperations.cs:17–32,150,248–267` 和 `DirectoryOperations.cs:59–61,119,231–232,260`。尾分隔符确实会让子目录判断失效，既会漏判重叠，也可能误拒合法路径。默认 `GuardedFiles.History:302` 通过 Path.Combine 构造目录，未证明常规入口总能触发。正斜杠 UNC 首次可规范化，已查捕获路径二次检查会拒绝。原报告盘符设备路径示例首次即被拒。详见第 3 节。 |
| H07 INI | 部分成立 | `Common.Methods/IniWriter.cs:18–56` 拼接节、键和值，`IniFileStorage.cs:61–78` 直接合行。可达输入包括 `RuleItem:522–543`、`AppSettingBox:287–291`、`WinXItem:46–55`。翻译窗口 `LanguagesBox:455,490–500` 已转义换行并单独写文件，数值型配置也不能一概而论。`Methods/DesktopIni.cs:10–37` 空路径得到 null，写方未守卫，读方 `IniWriter:64–66` 已守卫。 |
| H08 WinX 互操作 | 成立 | `Methods/WinXHasher.cs:17–27,163–205` 保留 out 参数并关闭 PreserveSig，却另有 uint 返回。可改为显式 HRESULT 和 out，或保留异常转换并返回 void。属性查询及计算结果未检查，目标读取异常也被吞掉。区分缺少可选参数与读失败。现有 `FileSmoke:37–38` 仅针对路径映射，未证明实际产生了损坏。参见 [PreserveSig](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.dllimportattribute.preservesig)、[SHCreateItemFromParsingName](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-shcreateitemfromparsingname)、[HashData](https://learn.microsoft.com/en-us/windows/win32/api/shlwapi/nf-shlwapi-hashdata)。 |
| H09 ShellList | 部分成立 | `Controls/ShellList.cs:112–129,154–162,388–405,468,502,819–830` 剪贴板、注册和拖放设置事件缺少保护。DefaultDropEffect 循环写多处，优先做全量预检和有条件补偿。721 的空串风险未找到正常入口。589–594 将空扩展转为点，800–806 经 `FileExtensionDialog:37–42` 补点，null 已由条件调用处理。 |
| H10 ShellItem | 成立 | `Controls/ShellItem.cs:82–168,379–393` 七个点击入口直接读写位置与标记。相邻禁用显示入口已有捕获。补失败回读、冲突提示和无权限用例，禁止无条件重试。未实测整个进程退出。 |
| H11 打开方式 | 部分成立 | `Controls/OpenWithItem.cs:33–59` 版本和图标提取无兜底。`OpenWithList.cs:53–55` 已跳过 null，`Methods/ObjectPath.cs:25–64` 首次解析检查文件存在，但缓存可能过期，新增后的第 71 行也会重新解析。`MainForm.cs:301–309` 批量页有捕获并清列表。重点测试文件消失与坏图标，区分单行失败、整页失败和进程崩溃。 |
| H12 自动化 | 部分成立 | 未找到定时更新调度、真实助手重启、跨实例仲裁、UIPI 拖放、设置和语言切换、真实恢复按钮、ShellNew 新建及 GUID 解禁确认的完整端到端用例。已存在 `IniWriteSmoke`、`CommandSmoke`、`HistorySmoke`、`FileSmoke`、`RegistrySafetySmoke` 等解析、状态、隔离写入和局部 UI 用例。按行为缺口补测，不能把局部覆盖记为零。 |
| H13 发布 | 部分成立 | `tools/Publish-Portable.ps1:18–20,35–49` 已按构建目录核验 ZIP 的文件集合和摘要，必需文件清单不完整。`Invoke-Validation.ps1:43–56` 与工作流只验证构建、测试和发布。旧包缺助手属实，当前 ZIP 已包含助手。时间戳差异不能单独证明二进制错配。见第 5 节。 |

## 3. 复核方法和实际观测

本轮对照工作区源码、实际资源、历史回执及包内清单。生产源码、脚本和测试相对 `1a717b4` 无差异。本轮没有重新编译、执行完整套件、写真实注册表、请求线上更新、启动 EXE 或切换权限。以下纯字符串探针复用了上轮 `registry-Debug/ContextMenuX.dll`，只调用 `Normalize` 和 `Within`，未访问网络路径。二进制结果用于佐证源码分支。

| 输入或检查 | 实际结果 | 对计划的影响 |
| --- | --- | --- |
| `//example.invalid/share/sample` | 首次变为 `\\example.invalid\share\sample`，再次 Normalize 抛 ArgumentException | 首次统一拒绝。仍需逐一检查快照、历史读取和提取路径，不能据此宣称发生网络写入。 |
| `//?/C:/sample` | 首次即抛 ArgumentException，额外冒号位于索引 5 | 删除“此示例已绕过”结论，保留拒绝回归。 |
| 子路径 `C:\sample\child`，根分别为 `C:\sample\` 和 `C:\sample` | Within 依次为 false、true | 比较规则应与末尾分隔符无关，同时准确区分 `sample` 与 `sample2`。 |
| 语言资源按节名和键名比较 | 内嵌与简中各 260 项，繁中 250 项，缺 11 项，额外 1 项 | 补缺与历史键迁移分别验收。 |
| 旧目录和最新本地 ZIP | `artifacts/` 中旧清洁测试包未含助手。最新测试包有主程序、助手、两套 runtimeconfig、助手 deps 和英文包。 | 对必需项做负向测试，不直接删除旧目录。 |

## 4. Medium、Low 与原误报复核

原报告部分低风险条目仅列位置。下表按文件说明能确认的行为，证据不足的项先写测试或明确产品约定，不直接改代码。

| 编号 | 证据与判定 | 处理 |
| --- | --- | --- |
| M01 | `Methods/CommandTemplate.cs:11–19` 去一层引号，空程序可返回参数，未拒绝内嵌引号和换行。部分调用方已有检查。 | 在最终保存与执行边界拒绝无效程序。允许编辑器保留未完成的输入，回归含空格、变量和参数。 |
| M02 | `EnhanceMenuPlan:147–174` 文件名可来自脚本，二者都没有时仍可为空。163 已过滤引号和换行。前后缀在展开后拼接，WindowStyle 仅转整数。 | 校验最终文件与显示模式，先区分前后缀中的环境变量、占位符和普通百分号。 |
| M03 | `ShellNewTemplates:30–37,63–76` 大小必填，摘要可省略，存在时才检查。 | 与 A3 统一缺摘要时的处理。模板校验失败仍允许用户明确选择新建空文件。 |
| M04 | `RegistryTreeOperations:46,287–322,355–377,415–443` 快照、旁文件缺统一路径与读取上限，采集有深度限制，缺总量预算。ValidateTree 已忽略大小写拒绝重名，SameData 与 `ShellNewDiagnostics:47–61` 的差异比较较严格。 | A1 同时覆盖主文件、摘要及状态文件。给深度、条目、字节和旧备份设兼容测试。显示比较与写入前严格复查分开，不能静默合并同名键。 |
| M05 | `ShellVisibilityOperations:43–51` 主动保留其他来源的隐藏标记。`ShellItem:183–184` 只识别自己的 ID，`ShellVisibilitySmoke:33–35` 已断言保留。 | 维持保护。若外部规则仍可能影响可见性就提示，实际 Explorer 表现待验。 |
| M06 | `Updater:19,34–40` 日期上界可溢出，部分成功会弹两次。`AppConfig:160–177,245–256` 已限定周期并兜底非法日期，合法极值仍可进入。 | 测日期上下界与停用更新，合并并本地化结果。 |
| M07 | 助手 `ShellCommand:31–50` 解码不接受 null 字段，但空文件名可通过，TryDecodeTemplate 传 null 会在 IndexOf 处失败。当前正常调用先拆分。`Program:38,82–86` 使用必需文件名，重启不走 Shell。主程序 requireAdministrator，助手 asInvoker。 | 显式拒绝空目标，无需把必填文件名改成 null。分别验证正常提权继承、低权限直接调用失败和取消。 |
| M08 | `MyMainForm:46–119` 有条件临时移除 MainBody 并在 finally 恢复，`ResizeLimitedForm:21` 和 WParam 的转换未证明标准消息下溢出。`MainForm:23,301–309,499–528` 刷新不限按键，异常提示先于恢复布局。四个菜单由右键事件显示，未见显式释放。 | 排查拖动时空白与焦点，测右键、异常重入及反复创建窗口后的句柄数。 |
| M09 | `MyCheckBox:27–56` 回调异常可能留下图像或值。部分业务开关已自行回读。`InputDialog:25`、`SelectDialog:23–27,72,85` 强转 owner，空列表默认索引 0 不适用。 | 失败后按实际值回读，区分已保存和未保存。支持无选项的可编辑对话框，校验索引。 |
| M10 | `MyListBox:118,203,506` 固定悬停色、按外层宽度排版、匿名 Resize 订阅属实，尚不能断言泄漏或必定遮挡。`MyToolBar:52,96,128–131` 透明度整数除法属实，程序化选择绕过 CanBeSelected，第 96 行只是禁用标签。 | 测 0.4 透明度、刷新项选择、滚动条、缩放和控件释放。 |
| M11 | `ElevatedFileDroper:58–61,85–86` 筛选注册失败抛异常，销毁时已移除过滤器。`RegistryEx:57–66` 无分隔符的父路径切片需守卫。`ResourceIcon:119–149,196` 逗号解析需测，但 imageres 已映射到系统目录。`IniReader:42,51–80` 已过滤部分畸形行，缺少严格格式反馈。`UAWebClient:35,123` 仅捕获指定异常，外层另有处理。 | 拖放初始化失败时只停用拖放。为根路径、带逗号的文件名、重复节、无效编码和非法目录响应补测试。 |
| M12 | `SendToItem:27,244`、`WinXItem:27,244` 换路径和删除时释放 ShellLink，普通行销毁未见对应释放。`ShellExecuteDialog:146` 的 ToolTip 和 `ShellList:715` 的对话框缺明确归属。 | 补确定性释放并验证反复导航、取消和异常路径，未量化实际泄漏。 |
| M13 | `DictionariesBox:88–92` 保存、`AppSettingBox:107–111,279–309` 部分设置、`RuleItem:522–543` 文本、`ITsiGuidItem:41` 和 `GuidBlockedList:49` 剪贴板、`NewLnkFileDialog:84–96` 读快捷方式存在局部异常缺口。数值编辑经 `RuleItem:55–71,463` 已回滚，配置迁移在 `AppSettingBox:259–275` 已捕获。 | 只补缺口，测试无权限、损坏链接、取消及并发。 |
| M14 | `LanguagesBox:379,444–455` 静态编辑字典和文本事件顺序有串写条件。`EnhanceMenusList:103,145` 分别读 Value 和 Text，内嵌 Tip 使用 Value。`NewShellDialog:137–144,187–209` 预检与 ShellExecute 实际命令不一致。主列表和子菜单均传入 ScenePath，未证实空路径可达。 | 切换期间禁止回写并隔离编辑会话。兼容两种提示属性，校验最终命令。 |
| M15 | `IEItem:43–53` 改名去反斜杠，预判仅看默认值，但 MoveTo 仍拒绝覆盖。`ITsiGuidItem:83–94,250–253` 删除和保存后标签来源不同，保存前已有文字解析。 | 明确拒绝非法名，删除、保存后统一回读，补同名空键与间接资源用例。 |
| M16 | 繁中缺 Menu.FoldAll、Menu.UnfoldAll、Dialog.SelectAll、Dialog.DetailedEdit、Message.DicUpdateSucceeded、Message.OpenWebUrl、Tip.ImmediatelyCheck、Other.OpenMoreExplorer、Other.SwitchDictionaries、Other.WebDictionaries、Other.TopMost，多 Other.ImmediatelyCheck。pt-BR、ru-RU 是 UTF-16 LE BOM，分别检出 289、290 个 CR CR LF 序列。阿语源无后缀，项目文件第 26 行已映射为 ar-DZ.ini。新增提示含硬编码中文。 | 建立资源差异清单，规范换行并验证文本不变。保留阿语映射，验证回退与双向布局。 |
| M17 | `Update.ini:3` 版本仍为 1.0.0.0，未找到运行时代码引用。`AppConfig:21–33` 确实引用旧上游，属于现有来源选择。 | 单独决定可信发布源和兼容策略。旧版本字段不能证明运行程序版本错误。 |
| M18 | 解决方案仅列主工程，助手经项目引用构建，验证脚本另编两套 Smoke。`MigrationSmoke/Program.cs:31–43` 语言仅验两种 Home。`NavigationSmoke:83–84,172,250–258` 有完整性与顺序断言，耗时仅记录。本地默认 sidebar，CI 设 1 轮，无法比较多轮稳定性。配置、INI 和注册表用例会输出 SKIP。 | 本地与 CI 至少两轮比较，单列耗时指标。按必测或环境可选分类汇总跳过，禁止必测跳过仍报全通过。 |
| M19 | `GuestSmoke.ps1:7,24–47,78–130` 默认包名不同，参数可覆盖。逐条核验清单，未反查额外文件。预写配置，超时需另调 Stop。`11_FULL_CODE_REVIEW.md` 是旧报告，功能进度和迁移方案保留阶段记录，干净机结果日期为 2026-11-03。 | 传入实际制品路径并做双向清单检查。分首次启动与预设配置场景。确认进程归属后清理。保留历史结果并标明对应版本。 |
| L01 | `ShellLink:234,303–314` 禁止 Keys.None，终结器调用 FinalReleaseComObject。 | 查明是否需要清除热键，优先修 M12，验证重复 Dispose 和构造失败。 |
| L02 | `FormExtension:18–21` 用坐标原点当哨兵，`MessageBoxEx:126` 关闭时触发点击，`ReadOnlyTextBox:29,67` 改写焦点消息。 | 测屏幕原点、关闭按钮与 Esc、只读复制、键盘导航。没有据此判定必然崩溃。 |
| L03 | `TextBoxExtension:33` 测量未体现折行，`IconDialog:22–24` 使用固定容量，`MySideBar:116` 位图高度按项数相乘，`HighDpi:41` 整数截断。 | 以长行、长路径、多项和 125% 至 200% 缩放复测，未证实普通配置会溢出。 |
| L04 | `GuidInfo:31–36` 普通字典未见同步，未证实目前有并发写。`XmlDicHelper:88,137–150` 版本解析可抛错，十六进制失败返回 null。`ObjectPath:89–93,154–167` 递归取参数，注册表存在检查可抛错。 | 确认缓存线程归属，限制递归并明确无效输入和读取被拒的区别。 |
| L05 | `DirectoryOperations:28–31` 以精确字符串查找已规范化的根，需回归大小写与尾斜杠。`ShellNewSorting:88–145` 直接操作 ACL 与标记，已有自有锁识别和失败恢复。 | 合入 A1 路径测试。保持其他程序的锁和权限，不为统一接口删除已有保护。 |
| L06 | `GuidBlockedItem:102–110` 已复核父控件，删除后焦点仍可能落在待销毁行。`FoldSubItem:123` 空父级可能导致枚举空集合。`SendToList:16`、`WinXList:132` 直接枚举目录。`ShellList:950` 强转主窗。`ITsiTextItem:44–49` 递归重开输入框。 | 测行移除、目录缺失、窗口关闭和连续非法输入。用循环替代递归，局部降级保留其他行。 |
| L07 | `ContextMenuX.csproj:22–24` 排除了旧 Settings 生成代码和 App.config，README 尾部仍有历史链接定义。 | 清理前查引用与兼容需求。仅凭链接存在不能判定已失效，本轮未逐条访问。 |

### 原报告剔除项

1. `ShellNewList:176–193` 调用的 `ExternalProgram.ShowOpenWithDialog:167–183` 内部已捕获异常。保留对调用前对话框和关联查询的检查。
2. `ExternalProgram.JumpExplorer:117–129` 已处理常见进程启动异常。H03 只针对其他直接调用和阻塞场景。
3. `LanguagesBox:224,246` 在等待后判定销毁，`MainForm:584–587` 也有保护。未发现报告所指的缺失。
4. `DesktopIni.GetLocalizedFileNames` 空路径读已有保护。通用注册表树操作未限定到某个产品子键，不单独判作缺陷。语言文件实际换行见 M16，不能简单标成普通 CRLF。

## 5. 验收清单和交接

- [ ] A1–A4 每项先保留失败用例，再验证正向、拒绝、取消与部分失败。只用专用临时目录、随机 HKCU 测试根、模拟响应和测试快捷方式。引用真实路径只做只读核查。
- [ ] B1–B3 将事件触发、业务返回、实际状态和用户提示一起断言。实测重启、UAC、UIPI 与 Explorer 行为放到可还原的 Windows 10 x64 环境，不中断日常桌面。
- [ ] 在修复后的同一提交上执行 `./tools/Invoke-Validation.ps1 -Publish`，显式设置 `CONTEXTMENUX_NAV_TIMINGS=sidebar`、`CONTEXTMENUX_NAV_CYCLES=2`。保留 Debug、Release 分项计数、跳过原因、临时根清理、构建警告和 ZIP SHA-256。上轮各 483 项仅作历史参照，新增用例应单列。
- [ ] 发布清单至少断言主程序及助手的 exe、dll、deps.json、runtimeconfig.json，运行时、许可证和预期语言包。核验 ZIP 与解压目录双向一致。旧目录先标注用途，未经授权不清理。
- [ ] 在无全局 .NET 的干净机分别测试空配置首启和预设配置启动。确认主窗可交互、助手对非法输入正常拒绝、合法受控调用有预期结果、重启后只有一个实例。保存每次进程归属、退出码、窗口和清理记录。
- [ ] 单独记录 DOpus 与 Explorer 对同一 Markdown 注册的显示结果。当前只能确认注册与名称状态，不能把补全名称记为已解决 DOpus 漏项。保留 Access 两项的权限差异，不自动合并。
- [ ] 发布前复查剩余 P0/P1 和延期理由，更新[执行交接](08_EXECUTION_BACKLOG.md)、[问题清单](10_REMEDIATION_TRACKER.md)与[干净机记录](../migration/CLEAN_MACHINE_RESULT.md)。验收结果必须对应同一个提交和包摘要。

## 6. 实施进度

### A1 文件路径与备份

- 在本地盘符检查之前统一分隔符。比较目录边界时忽略尾分隔符，同时保留驱动器根的语义。目录操作仍要求非驱动器根的范围。恢复时沿用旧快照记录的根路径做精确比对。
- 备份主文件、摘要、状态和创建回执均检查路径及父链。注册表快照上限为 64 MiB，采集限制为 32,768 个键和值总数，摘要和状态有独立限额。旧格式保持可读，超过限额的旧文件会拒绝读取。路径和句柄的检查仍分步执行。
- 新增本地目录重叠、同前缀兄弟、非本地路径、备份链接、过大快照和状态回执等用例。

### A2 INI 写入

- 写入前校验节、键和值。删除仍以空值表达，已有转义文本保持字面含义。`desktop.ini` 写入容忍空文件路径，清理无法表示为 INI 键的旧文件名时跳过对应条目。
- WinX 和发送到在创建、改名或移动快捷方式前完成所需名称校验。GUID 字典先校验两个字段，设置和文本规则在保存失败时提示并保持可核对的显示状态。
- 回归验证非法名称被拒绝时，快捷方式、INI、属性与操作历史均保持原样。

路径与备份修复已推送为 `b992d8e`，INI 修复已推送为 `630d334`。两批的 Debug 与 Release 验证回执见本机 `.sandbox-test/remediation-cb5908d2dc.log`。

### A3 语言包与模板校验

提交 `e2333e2` 已推送。手动和周期更新均使用目录元数据校验大小和 Git blob 标识。缺少大小时查文件详情。目录不可用、校验失败或下载期间出现本地修改时保留现有文件。在线新建模板也要求校验通过。处理流程与来源边界见[下载校验](../security/REPOSITORY_DOWNLOADS.md)。

Debug 与 Release 各 491 项计数检查通过，另通过 33 页导航和两轮切换。日志为本机 `.sandbox-test/languages-1a64134857.log`。离线测试覆盖手动下载、两种来源的目录失败处理、详情查询、数据和编码校验、文件并发修改及链接父目录。Gitee 实际服务响应待验。

### A4 WinX 原生属性

提交 `3548a45` 已推送。Shell 项创建与属性查询使用正确的参数和返回类型，获得有效目标、属性键与计算结果后才打开可写属性存储。原生接口报告可选参数不存在时按空参数处理。损坏的快捷方式在属性提交前报错。

Debug 与 Release 各 493 项计数检查通过，另通过 33 页导航和两轮切换。日志为本机 `.sandbox-test/winx-1b80b190f0.log`。使用临时快捷方式验证带参数和无参数的真实 COM 调用，损坏夹具的字节保持原样。实际 WinX 菜单刷新仍待实机验收。

P0 四批均已提交并推送。下一批 B1 先处理 ShellList 的多处注册表写入、ShellItem 属性写入和失败后的界面回读。

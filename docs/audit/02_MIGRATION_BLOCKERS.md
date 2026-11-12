# Framework → .NET 10 阻塞清单

基线及路径定义见 [00_REPOSITORY_MAP.md](00_REPOSITORY_MAP.md)。以下尚未通过修改后的编译器验证；区分源码确认、官方 API 行为与本项目运行结果。

| 编号 / 优先级 | 证据与确认结论 | 最小处理建议、兼容副作用与测试 |
|---|---|---|
| ENV-001 / P1 | 原项目构建 MSB3644；Framework 4.0 引用包缺失（命令见 00） | 补齐可审计旧基线工具链，或明确记录基线缺口后单独批准直接转换；不要归因源码损坏 |
| MIG-001 / P1 | ContextMenuX.csproj:2、11：旧格式 + v4.0 | 转 SDK-style，net10.0-windows + WinForms；保留资源、manifest、图标、Debug checked 和版本策略；验证 Debug/Release、111 源码不重不漏 |
| MIG-002 / P1 | Methods/Updater.cs:20、113：Action/Func.BeginInvoke、EndInvoke | 改 Task/async 并处理异常、取消、UI/STA；这是现代 .NET 运行阻塞，不是简单警告。不要替换 Controls/DictionariesBox.cs:131 的 Control.BeginInvoke |
| MIG-003 / P1 | Common.Methods/HighDpi.cs:19：System.Windows.SystemParameters；工程引用 PresentationFramework | 初期保留可解析 WPF 引用或以经验证 DPI API 替换；禁止直接删引用导致比例改变；测 100/150/200% 和跨屏 |
| MIG-004 / P1 | Properties/Settings.Designer.cs:16：ApplicationSettingsBase；Settings.settings 空 | 核对未使用后可取消空生成类编译，或加对应现代配置包；实际配置由 AppConfig 的 INI 管理；验证用户配置路径不变 |
| MIG-005 / P1 | 工程旧引用 System.Web / Deployment / ServiceModel.Web / Management；检索未见对应业务类型直接使用 | 按类型核实后去掉无用框架引用；不能由项目引用推断业务必须依赖这些包；最终以编译器缺失类型为准 |
| MIG-006 / P2 | Common.Controls/UAWebClient.cs:11、18：WebClient + 固定旧 TLS 枚举 | 官方标为过时、通常为警告，不应说类已移除；迁移为 HttpClient，默认系统 TLS；测超时、取消、编码和下载失败 |
| MIG-007 / P1 | Common.Methods/ExternalProgram.cs:110、180；SingleInstance.cs:92 后构造进程 | 现代 ProcessStartInfo.UseShellExecute 默认不同，目录/URL/脚本需要显式指定合适启动方式；验证 URL、空格路径、VBS、文件属性和注册表导出 |
| MIG-008 / P1 | Properties/AssemblyInfo.cs 保留手写元数据和 3.3.3.1；SDK 会生成同类属性 | 初期 GenerateAssemblyInfo=false 或逐项迁移；禁止重复属性；随后按独立任务统一 4.0 版本和更新版本解析 |
| MIG-009 / P1 | 工程末尾 PostBuildEvent：xcopy 回写 languages/zh-CN.ini，复制资源依赖 SolutionDir，路径无可靠引号 | 用 MSBuild Copy 和输出/发布资源规则替代；不再写源码目录；测含空格路径、直接构建 csproj、publish 与缺失资源 |
| MIG-010 / P1 | App.config 的 Framework startup、legacyCorruptedStateExceptionsPolicy、manifest requireAdministrator + dpiAware | 逐项审查现代语义；第一轮保留权限行为并记录风险，不独立删除 UAC；故障不能依赖旧损坏状态异常策略 |

编译前不启用全项目 nullable/implicit usings，不大改 UI，不移动全部目录。没有 NuGet 锁文件；若新增包，应固定版本并记录还原源。当前尚未确定所有必要的包版本。

依据：[委托异步迁移（Microsoft）](https://devblogs.microsoft.com/dotnet/migrating-delegate-begininvoke-calls-for-net-core/)、[Framework 移植说明](https://learn.microsoft.com/en-us/dotnet/core/porting/framework-overview)、[WebClient 过时说明](https://learn.microsoft.com/en-us/dotnet/core/compatibility/networking/6.0/webrequest-deprecated)。API 结论来自官方资料，本项目现代目标构建尚未执行。

## 异步、网络与错误处理检索索引

这是语法关键词索引，不将 WinForms Control.BeginInvoke 认定为不兼容；多行 catch 仍需人工检查。

```text
ContextMenuX\Methods\XmlDicHelper.cs:151:            catch { return null; }
ContextMenuX\Methods\Updater.cs:20:            if(time <= DateTime.Today) new Action<bool>(Update).BeginInvoke(false, null, null);
ContextMenuX\Methods\Updater.cs:36:            using(UAWebClient client = new UAWebClient())
ContextMenuX\Methods\Updater.cs:109:                    using(UAWebClient client = new UAWebClient())
ContextMenuX\Methods\Updater.cs:113:                        bool flag = func.EndInvoke(func.BeginInvoke(filePath, fileUrl, null, null));
ContextMenuX\Common.Controls\UAWebClient.cs:10:    public sealed class UAWebClient : WebClient
ContextMenuX\Common.Controls\UAWebClient.cs:12:        public UAWebClient()
ContextMenuX\Common.Controls\UAWebClient.cs:17:            ServicePointManager.SecurityProtocol = (SecurityProtocolType)(0xc00 | 0x300 | 0xc0 | 0x30);
ContextMenuX\Common.Controls\UAWebClient.cs:36:            catch { return null; }
ContextMenuX\Common.Controls\UAWebClient.cs:63:            catch { return null; }
ContextMenuX\Controls\DictionariesBox.cs:131:            this.BeginInvoke(action, new[] { GetInitialText() });
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:217:                catch { }
ContextMenuX\Common.Methods\RegTrustedInstaller.cs:240:            catch { }
ContextMenuX\Controls\LanguagesBox.cs:203:            using(UAWebClient client = new UAWebClient())
ContextMenuX\Common.Controls\DownloadDialog.cs:72:                    using(UAWebClient client = new UAWebClient())
ContextMenuX\Controls\ShellNewList.cs:195:            using(UAWebClient client = new UAWebClient())
ContextMenuX\Controls\ShellNewList.cs:211:                        catch { return null; }
```

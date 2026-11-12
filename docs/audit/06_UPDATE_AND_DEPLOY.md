# 更新与部署

基线及路径定义见 [00_REPOSITORY_MAP.md](00_REPOSITORY_MAP.md)。

## UPD-001 / P0：品牌已改，应用更新目标仍为上游

- `Methods/AppConfig.cs` 顶部 Github/Gitee Latest、Raw、语言/字典/模板 URL 仍指 BluePointLilac/ContextMenuManager。
- `Updater.PeriodicUpdate:13/20` 从 Program.Main 启动；UpdateApp:36 读取上游发布信息；下载资产选择以 `Environment.Version > 4.0 ? "4.0" : "3.5"` 匹配，现代运行时会选择旧资产规则。
- 用户确认后下载可执行文件并 `SingleInstance.Restart`；因此风险不是无条件启动即替换，但一旦接受更新可覆盖为错误产品/框架版本。
- 最小修复：迁移构建先关闭自动可执行更新及手动旧更新入口，并清晰提示尚未支持；重建自己的发布源与版本/架构协议后再启用。字典更新也须明确保留上游来源、schema 和可执行命令信任边界。
- 副作用：迁移预览版无法在线更新；应提供手动升级文档。测试假发布源、版本格式、错误架构、资产缺失、断网；未执行。

## UPD-002 / P1：下载和自替换不适配目录版

- `SingleInstance.Restart:49` 生成临时 VBS，删除当前 EXE、移动新 EXE、循环等待后启动（约 65-83 行）；未见目录版整体升级、失败超时及回退。
- `Updater.UpdateApp` 下载并启动之前未见强制签名/哈希来源验证；本轮未验证远程发布资产或实际网络响应。
- `Common.Controls/UAWebClient.cs:18` 强设 SSL/TLS 旧协议位；错误返回 null，使认证、网络和解析失败无法区分。
- 建议先保留手动便携升级；以后使用经验证的 staging、完整性校验、退出协调和恢复。不能用一个 .exe 替换整个 self-contained 目录。用临时发布目录与模拟失败验证，不修改实际安装程序。

## 部署计划与阻塞

1. SDK 转换后先 Debug/Release；固定 win-x64，不开启 trimming/AOT。
2. 保留 Config、语言、Web 字典、模板、LICENSE 和来源说明。
3. `dotnet publish ContextMenuX/ContextMenuX.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false` 为未来目标命令；**当前旧工程未执行该命令**。
4. 在未装 .NET 的干净 Windows 11 VM 验证启动、全部基础页面和读写边界，记录 runtime 补丁，生成 SHA256。
5. 目录版通过后再单独试单文件；不能因为生成单 EXE 就声称不依赖外部文件。

当前无现代发布包、CI 或干净机验证结果。旧 AssemblyVersion/FileVersion 为 3.3.3.1，4.0 产品版本需要另行统一；保留 GPL-3.0 和上游署名。

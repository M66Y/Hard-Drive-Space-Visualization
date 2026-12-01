# C120：下载目录中的便携软件入口边界

日期：2026-12-01。基线提交：`08bcb10`。本轮只补现有位置发现的正向生产夹具，不改变正式软件、扫描结果或文件选择界面。

## 问题与处理

C117 已证明自行命名的“下载”根目录会被拒绝，防止把混合文件夹当成单款软件；而“下载/专用软件目录”可用此前只有纯分类断言。此轮在自建临时根创建两枚空 EXE：直接位于“下载”的仍按原规则拒绝，位于其下独立便携目录的通过生产 `SoftwareLocationDiscovery.Discover`，得到可扫描的入口目录。测试不运行 EXE，也不读取用户下载目录。

## 文件与执行证据

- `tests/SoftwareLocationDiscoveryTests.cs`：增加专用子目录的生产发现断言；测试汇总文字明确区分合成和自建目录生产调用。
- `docs/testing.md`、`docs/project-status.md`、项目记忆检查点：记录边界、结果和未覆盖范围。
- `dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`：通过，零警告、零错误。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-tests`：29 项通过，包含生产目录发现，夹具逐项清理。

没有个人软件识别、系统文件对话框自动化或 Windows 10 新入口的结论。产品代码未改，未打包发布。原有未提交的规则、路线文档及备份不归入本轮。

`changes.patch` 仅保存本轮测试、现状、测试说明和记忆差异，不包含补丁自身及本页。恢复基线 `08bcb10`；SHA-256：`F5A5225575D3EF4C2F9A5226539D3052384F46F258209FA3786AFFB1E4E3A9E8`，反向应用检查通过。

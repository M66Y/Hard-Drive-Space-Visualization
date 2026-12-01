# C119：软件入口的生产发现与真实扫描联动

日期：2026-12-01。基线提交：`93ac616`。本轮仅补 APP-01 的可重复验收，不修改正式软件的发现、扫描、布局或动效。

## 范围与取舍

C115 的主窗测试预先构造软件概览，并以模拟扫描器返回结果；C117 只对生产发现的公共目录拒绝做了真实调用。这些证据没有覆盖“选择入口后先看未扫描概览，再主动点击位置使用正式扫描器”。本轮在一次性自建目录复制项目自身的测试 EXE，直接调用生产 `DiscoverSoftware`，随后触发真实位置图块点击与正式目录扫描；不读取个人软件目录，也不启动所选 EXE。系统文件选择对话框的人工点击仍是独立的体验验收项，不能被内部入口测试冒充。

## 改动与证据

- `tests/SoftwareEntryLiveFlowTests.cs`、`tests/Program.cs`：新增 `--software-entry-live-flow-tests`，核查发现后零结果、入口目录已纳入、未扫描提示、点击后真实两文件结果、文件大小与已知占用、现有工作空间可用、返回概览数字摘要。
- `docs/testing.md`、`docs/project-status.md`、项目记忆检查点：同步命令、结果和未覆盖范围。
- `dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`：通过，零警告、零错误。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-entry-live-flow-tests`：7 项通过，夹具清理。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-entry-live-flow-tests --dpi-96`：7 项通过，夹具清理。

首次执行的新断言把“未扫描”误当统计卡数值；实际 UI 的数值为破折号、说明为“未扫描”。测试断言修正后通过，正式产品无需调整。只核对了自建目录与自身 EXE，未宣称个人软件的安装位置归属、Windows 10 新入口或系统文件对话框操作通过。

## 健壮性与清理

测试窗体运行在 STA 线程；入口发现仍使用生产的 STA 工作线程，扫描仍使用正式扫描器。测试只输出固定错误码与聚合计数，不输出夹具路径或清单。自建夹具在工作线程退出后、核对临时根及无重解析点时删除，两档均报告清理成功。没有个人卷读取、VHD/VSS、管理员操作或发布包；原有未提交的规则与路线文档及备份未并入本轮。

`changes.patch` 仅保存本轮代码、正式现状、测试说明与项目记忆差异，不包含补丁自身及本页。补丁 SHA-256：`BC9CD5778B752995D64EF4F96EA8A92B117024CC226DB821F1C22EB2DF9E3062`；恢复基线为 `93ac616`，反向应用检查通过。

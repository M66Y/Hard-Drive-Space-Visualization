# C116：说明公共目录中的软件入口为何被拒绝

日期：2026-12-01。基线提交：`1fbde18`。本轮只修正 APP-01 入口失败提示和说明，不放开广域目录扫描，不访问个人目录，不打包发布。

## 问题与决定

用户从下载目录选择 EXE 后看到“无法识别该软件入口或位置”。位置发现实际已按安全范围规则拒绝下载根目录，主窗口却把具体原因替换为通用文案。下载根目录含多款软件和其他文件，不能整体归为一款软件；保留原拒绝规则，只在弹窗说明原因。安装包应选择安装后的主程序；便携版应放进独立文件夹后再选择。仍可用普通文件夹扫描检查下载目录。

## 改动与验证

- `MainForm.Software.cs`：对这一明确拒绝原因显示专用提示，其余异常保留不含原始路径的通用提示；原有广域或链接目录提示不变。
- `tests/SoftwareLocationDiscoveryTests.cs`：合成验证下载根目录边界、提示的原因和下一步操作，以及其他异常不泄露路径。
- `docs/software-occupancy.md`、`docs/project-status.md` 与项目记忆检查点：同步使用方式与本轮状态。
- `dotnet build DiskAtlas.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`：通过，零警告、零错误。
- `dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`：通过，零警告、零错误。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-tests`：24 项合成检查通过。

本轮没有拿用户的真实下载目录重新测试，也没有改变 EXE／快捷方式发现、位置归属或扫描逻辑。用户是否认为新提示足够清楚，仍待实际体验反馈；真实个人软件归属与 Windows 10 新入口属于 APP-01 后续验收。

## 归档与清理

`changes.patch` 从基线保存本轮关键改动，不包含补丁自身；SHA-256：`CD3C2F18D6F28F1E311A023D25D4E792B7A17F537E2753A98F260C22BC0B0CFD`。已确认本轮没有新建的扫描夹具或发布产物。工作区原有 `AGENTS.md`、两份路线文档及备份不是本轮改动，保留且未并入提交。源码提交与推送状态以 Git 历史为准。

# C121：损坏快捷方式的入口提示

日期：2026-12-01。基线提交：`d767771`。本轮只修软件入口的错误说明，不改位置归属、目录扫描、布局或动效。

## 问题与处理

损坏 `.lnk` 的 COM 读取失败会被解析器转成“无法读取快捷方式的程序目标”，但主窗没有识别该错误，最终只显示笼统的“无法识别”。现给出明确操作：选择软件主程序 EXE，或重新创建快捷方式。自建四字节损坏 `.lnk` 经生产 `Discover` 复现并核对文案，原有有效快捷方式解析继续通过。

## 文件与执行证据

- `MainForm.Software.cs`：为读取失败添加专门的用户提示。
- `tests/SoftwareLocationDiscoveryTests.cs`：生产入口的损坏快捷方式夹具与清理。
- `docs/testing.md`、`docs/project-status.md`、项目记忆检查点：同步结果和范围。
- `dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`：通过，零警告、零错误。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-tests`：30 项通过，夹具逐项清理。

只改固定错误文案，不展示异常里的本机路径。没有读取个人快捷方式或目录，也没有个人卷、VHD/VSS、提权或发布包。工作区原有规则、路线文档及备份未并入本轮。系统文件选择对话框的人工选取仍不由这组测试证明。

`changes.patch` 保存本轮代码、现状、测试说明和项目记忆差异，不包含补丁自身及本页；恢复基线 `d767771`。SHA-256：`5551A37752FD45C3688EC9C3E4089FF6E08EA0D82DEBF63DA5FD11BF5B750244`，反向应用检查通过。

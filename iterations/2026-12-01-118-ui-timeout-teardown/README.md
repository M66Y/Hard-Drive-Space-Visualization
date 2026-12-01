# C118：完整 UI 测试宿主的超时收尾

日期：2026-12-01。基线提交：`e37e0e3`。本轮仅修测试宿主在预算超时后的窗体关闭边界，不修改正式软件、扫描合同、布局或背景。

## 问题与处理

C115 的完整 UI 回归曾在原 45 秒总预算下进入长路径阶段后超时，随后出现一次窗口句柄异步收尾异常。总预算已扩大到有界 90 秒，但 `tests/UiRegression.cs` 的 `Shown` 异步事件仍在 `finally` 直接调用 `form.Close()`；若关闭过程抛错，该异常可越过事件主体的 `catch`，成为进程级未处理异常，掩盖原先的超时结果。

本轮让关闭异常进入测试失败记录，并结束当前 UI 测试线程。原 90 秒总预算、每条件 8 秒等待和实际业务断言不变。为验证边界，增加独立子进程入口：等测试窗体显示后触发短预算，首次关闭注入合成异常；父进程核对预算失败、异常已记录、线程结束、夹具清理及进程没有未处理异常。测试注入只存在于专用入口。

## 文件与执行证据

- `tests/UiRegression.cs`：受控关闭和测试专用短预算／一次关闭失败注入。
- `tests/UiTimeoutTeardownTests.cs`、`tests/Program.cs`：独立子进程包装器和明确的 CLI 入口。
- `docs/testing.md`、`docs/project-status.md`、项目记忆检查点：同步命令、结果和限制。
- `dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`：通过，零警告、零错误。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-timeout-teardown-tests`：通过；子进程按预期以预算失败码退出，关闭异常被记录，工作线程完成，夹具清理。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-regression`：当前 DPI 完整通过，约 20 秒。
- `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-regression --dpi-96`：96 DPI 完整通过，约 18 秒。

合成关闭异常证明测试宿主现在能受控失败，不等于原来那一次 Windows 句柄异常已按完全相同的时序复现。若以后真实超时后仍出现不同的未处理异常，需按该异常位置定位；不据本轮结果改产品性能结论。

## 归档与清理

`changes.patch` 从本轮基线保存关键文件差异，不包含补丁自身；SHA-256：`92EB7274BAFCF5850ED83C2E8FE0D9B0B0648986914B05449F4F48C357BF721E`。独立超时检查报告自建夹具已清理，正常两档检查也完成。没有个人目录、VHD/VSS、原始卷读取或发布包。工作区原有 `AGENTS.md`、两份路线文档及其备份未归入本轮，提交和推送以 Git 历史为准。

# C89 纯合成交付边界与主窗异常定位

日期：2026-11-30。基线：`f4780ae`。本轮只扩展测试与排查记录。正式 AsukaLens 的扫描协议、默认 writer、界面和背景均未改；未读取个人卷、原始页，也未创建 VHD/VSS、提权、打包或发布。

## 改动

- 测试 apphost 的十万合成文件结果发送中，接收端读到首帧前缀后断开。紧凑候选必须以预期写入失败退出，不能输出完整计时；父端等待退出并释放资源。现有 `--ntfs-synthetic-compact-boundary-tests` 覆盖此反例。
- 新增 `--ntfs-synthetic-delivery-contract-tests`：固定假时钟与内存 84 字节尾帧模型核对来源清理确认、写入和接收验证的状态门槛及 31 项负例。**没有**接入生产管道，也不测真实快照清理。
- 临时测试开关使 `--desktop-default-tests` 的隐藏异常直接抛出，确认扫描前 `SplitContainer.RepaintSplitterRect → Graphics.FillRectangle` GDI 异常与 C84 同栈。开关随后撤回，只保留定位文档；绘制问题仍未修复。

## 验证与限制

Release 测试构建零警告；合成断连入口、阶段合同 31 项、原 wire 277 项通过。阶段模型不证明跨进程真实尾帧有效，也不产生 VSS 清理、纯传输或主窗口发布耗时。C80 真实隔离盘中普通扫描领先的结论不变，紧凑候选仍非默认。主窗口完整计时仍被 GDI 异常阻塞。

关键文件：`tests/NtfsSyntheticStreamingTiming.cs`、`tests/NtfsSyntheticDeliveryContractTests.cs`、`tests/Program.cs`、`docs/ntfs-compact-boundary-checks.md`、`docs/ntfs-synthetic-delivery-contract.md`、`docs/winforms-splitcontainer-gdi.md`。

## 隐私与清理

合成节点只在内存，公开证据不包含个人路径、文件名、原始帧或进程身份。临时 GDI 测试代码已撤回，测试进程已退出；没有本轮镜像、快照或发布包。`changes.patch` 与 `patch-replay.json` 记录本轮可恢复差异。

# C84 主窗口初次布局 GDI 异常定位

2026-11-30，基线 `329f89d`。本轮只查测试 apphost 的窗口初始化问题，不修改 NTFS 扫描、统计、协议或发布包。受控测试使用自建小目录和隔离配置，没有读取个人卷、创建 VHD/VSS 或提权。

## 发现

原 `--ntfs-product-timing-tests` 在扫描开始前的 `MainForm.PrepareInitialLayout` 抛出 `ExternalException`，经 `SplitContainer.RepaintSplitterRect` 到 GDI `FillRectangle`。官方 WinForms 问题和主线修复记录了相同调用链，报告的触发场景为显示会话切换；本机复现时是否发生该切换未证实，不能写成已查明全部根因。开发机当前桌面运行时为 .NET 10.0.14。

尝试了仅测试开关启用的早期缩放原型。在主窗口 `HandleCreated` 时观察到分隔控件尚无句柄，但两次隔离运行仍在窗口显示前抛出相同异常。原型代码、入口和测试文件均已撤回；产品默认路径没有改变。外层捕获 `OnLayout` 也不适合，因为框架会跳过之后的分隔位置设置及面板恢复。

## 结果和后续

本轮没有给这个启动问题宣称修复；原主窗计时检查仍未通过。后续核对正式包所含 WinForms 版本，并单独设计能在失败后保证布局恢复的兼容方案。不要以合成扫描通过替代原主窗检查，也不要把它混作快扫性能结论。详见[定位及上游来源](../../docs/winforms-splitcontainer-gdi.md)。

自建测试进程和夹具已停止并清理。此轮只保存脱敏问题描述和可恢复文档补丁 `changes.patch`；基线、哈希和重放在 `patch-replay.json`。

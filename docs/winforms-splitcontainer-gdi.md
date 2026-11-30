# 主窗口初次布局中的 SplitContainer GDI 异常

2026-11-30，C82 附加运行 `--ntfs-product-timing-tests` 时，测试在开始扫描前的 `MainForm.PrepareInitialLayout` 中抛出 `System.Runtime.InteropServices.ExternalException`。调用链经 `SplitContainer.RepaintSplitterRect` 到 `Graphics.FillRectangle`。受控重现时自建的小目录及进程已清理；这项主窗检查没有通过，不能拿独立的合成 NTFS 检查代替它。

[WinForms 官方问题 #14562](https://github.com/dotnet/winforms/issues/14562)报告了 .NET 10 中相同的内部调用链，场景是窗口布局期间发生锁屏／显示会话切换。[上游修复 #14565](https://github.com/dotnet/winforms/pull/14565)针对 `SplitContainer` 在布局中立即绘制时的暂时 GDI 失败作了局部处理，合入主线并关联 11.0-preview7。我们本机的堆栈与之吻合，因此这是强线索；但尚未证明本机复现的瞬间确有显示会话切换，也不能把上游修复自动算作当前 .NET 10 应用的验收结果。

## 后续处理边界

当前界面只有一个 `WallpaperSplitContainer`，由 `MainForm.OnLoad` 中的显式 DPI `Scale` 触发布局。官方 [.NET 10 源码](https://github.com/dotnet/winforms/blob/release/10.0/src/System.Windows.Forms/System/Windows/Forms/Layout/Containers/SplitContainer.cs)在刷新分隔条后还要设置分隔位置、恢复两个面板布局；直接在应用子类的 `OnLayout` 外层捕获异常会跳过这些动作，因此不能作为修复。

曾做隔离的早期缩放原型：仅测试开关把首次 `PrepareInitialLayout` 移到主窗口句柄建立时，默认路径不变。受控测试见到分隔控件此刻尚未建立句柄，但仍在 `Shown` 前得到同一个 `ExternalException`；可能是父控件缩放期间建立了子句柄。原型已经完整撤回，未留在产品或测试入口。两次测试都使用自有窗口，没有访问卷或 VSS。这排除了“简单提前缩放”作为已验证修复，**仍未证明本机异常由锁屏触发**。

下一步先在正常显示会话中对照测试入口和普通启动，记录是否只出现在测试初始化时；不循环运行会创建临时目录的检查来猜概率。若需要应用侧兼容处理，应先做隔离原型验证布局、DPI 和下次重绘能恢复；不能用全局吞异常、把测试标绿或顺带改现有布局背景。评估 .NET 运行时修复时核对实际打包的 WinForms 版本与可用的正式支持版本，框架升级另按项目大版本规则制定兼容和回退方案。

本文件是独立问题记录，不改变 NTFS 快扫耗时结论，不授权新的磁盘操作，也不表示兼容修复已实施。

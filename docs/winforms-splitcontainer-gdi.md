# 主窗口初次布局中的 SplitContainer GDI 异常

2026-11-30，C82 附加运行 `--ntfs-product-timing-tests` 时，测试在开始扫描前的 `MainForm.PrepareInitialLayout` 中抛出 `System.Runtime.InteropServices.ExternalException`。调用链经 `SplitContainer.RepaintSplitterRect` 到 `Graphics.FillRectangle`。受控重现时自建的小目录及进程已清理；这项主窗检查没有通过，不能拿独立的合成 NTFS 检查代替它。

[WinForms 官方问题 #14562](https://github.com/dotnet/winforms/issues/14562)报告了 .NET 10 中相同的内部调用链，场景是窗口布局期间发生锁屏／显示会话切换。[上游修复 #14565](https://github.com/dotnet/winforms/pull/14565)针对 `SplitContainer` 在布局中立即绘制时的暂时 GDI 失败作了局部处理，合入主线并关联 11.0-preview7。我们本机的堆栈与之吻合，因此这是强线索；但尚未证明本机复现的瞬间确有显示会话切换，也不能把上游修复自动算作当前 .NET 10 应用的验收结果。

## 后续处理边界

当前界面只有一个 `WallpaperSplitContainer`，由 `MainForm.OnLoad` 中的显式 DPI `Scale` 触发布局。官方 [.NET 10 源码](https://github.com/dotnet/winforms/blob/release/10.0/src/System.Windows.Forms/System/Windows/Forms/Layout/Containers/SplitContainer.cs)在刷新分隔条后还要设置分隔位置、恢复两个面板布局；直接在应用子类的 `OnLayout` 外层捕获异常会跳过这些动作，因此不能作为修复。

曾做隔离的早期缩放原型：仅测试开关把首次 `PrepareInitialLayout` 移到主窗口句柄建立时，默认路径不变。受控测试见到分隔控件此刻尚未建立句柄，但仍在 `Shown` 前得到同一个 `ExternalException`；可能是父控件缩放期间建立了子句柄。原型已经完整撤回，未留在产品或测试入口。两次测试都使用自有窗口，没有访问卷或 VSS。这排除了“简单提前缩放”作为已验证修复，**仍未证明本机异常由锁屏触发**。

下一步先在正常显示会话中对照测试入口和普通启动，记录是否只出现在测试初始化时；不循环运行会创建临时目录的检查来猜概率。若需要应用侧兼容处理，应先做隔离原型验证布局、DPI 和下次重绘能恢复；不能用全局吞异常、把测试标绿或顺带改现有布局背景。评估 .NET 运行时修复时核对实际打包的 WinForms 版本与可用的正式支持版本，框架升级另按项目大版本规则制定兼容和回退方案。

本文件是独立问题记录，不改变 NTFS 快扫耗时结论，不授权新的磁盘操作，也不表示兼容修复已实施。

## 默认主窗测试入口的复现补证（2026-11-30）

本轮仅运行自有窗口与合成数据的 `--desktop-default-tests`。原入口在 90 秒内没有返回，只报 `CompositionMainFormTimeout`。随后**临时**让该测试进程的 WinForms 未处理异常直接抛出，再运行相同入口，立即得到 `ExternalException (0x80004005)`：`Graphics.FillRectangle` → `SplitContainer.RepaintSplitterRect` → `ResizeSplitContainer` → `Control.Scale` → `MainForm.PrepareInitialLayout`。这与此前完整主窗计时入口的失败栈一致，发生在 `Shown` 及扫描之前。因此 90 秒超时不能当成“性能慢”或 NTFS 故障；它至少掩盖了启动布局的同类异常。临时测试开关已撤回，未改变默认软件或测试入口。

这次只核到了默认 C57/DIB 路径，**没有完成**旧绘制路径的同会话对照，不能归因于合成背景或 DIB；也没有证明此刻是否发生锁屏或显示会话切换。上游修复仍未成为本机 .NET 10 的验收结果。后续先用能捕获错误并干净退出的测试专用入口，把默认与 `--legacy-rendering`、96 DPI 与当前 DPI、构造／首次缩放／显示三个阶段分别记录；只记录阶段和异常类别，不把失败隐藏成通过。确认表面和阶段后，再设计保持 DPI、背景、布局的兼容修复。不要反复等待 90 秒超时或在正式程序里吞掉布局异常。

## C90 应用侧兼容修复与验证（2026-11-30）

新增的空白窗口对照只包含原生 `SplitContainer`，在 96 DPI 也于 `OnVisibleChanged → RepaintSplitterRect → Graphics.FillRectangle` 触发相同 `ExternalException`，故障不依赖项目壁纸、DIB、C57 或 NTFS。把首次缩放提到控件构造末尾后，异常仍在显示时发生；该试验已撤回。当前 .NET 10.0.14 的 [WinForms 10.0 源码](https://github.com/dotnet/winforms/blob/release/10.0/src/System.Windows.Forms/System/Windows/Forms/Layout/Containers/SplitContainer.cs)仍在布局中即时绘制，不能在外层捕获异常后跳过剩余分隔布局；[上游局部修复](https://github.com/dotnet/winforms/pull/14565)尚未进入本机运行时。

主界面只有一处分隔控件，现改为项目拥有的两个透明 `Panel` 与可拖分隔带：按现有 650/1100 初始比例排布，保持最小宽度、窗口缩放比例、鼠标拖动、键盘调整、横竖方向及原背景绘制；分隔带仅走正常 `WM_PAINT`，不调用原生控件布局时的私有即时 GDI 绘制。背景面板的原像素对照 24 组通过。

本机 Release 构建零警告；新可见窗口的 96/当前 DPI 几何与输入各 10 项通过；`--ntfs-product-timing-tests` 对自建小目录两次真实主窗扫描共 34 项通过；`--workspace-layout-tests` 当前/96 DPI 分别 47/50 项，布局状态检查与完整 UI 回归两档均通过，背景映射 8 组零差异。独立 C57 合成层专项在当前 DPI 报 `ClosedCyclesNoHandleGrowth`，96 DPI 通过；当前 DPI 的默认主窗专项因此报 `ProductionBackdropActive`，而 96 DPI 通过。此专项使用独立窗口、没有项目分隔控件，故与本次布局异常分开记录；普通程序仍按已有设计回退 C55，尚需后续在正常显示会话中单独复核。`--resize-composition-tests` 当前 DPI 的 DIB 活跃断言也未通过，96 DPI 通过；完整 UI 144 DPI 回归仍通过。没有个人磁盘、快照、VHD、提权或发行操作。

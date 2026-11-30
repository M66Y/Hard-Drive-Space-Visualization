# C90 主窗口分隔条 GDI 兼容修复

日期：2026-11-30。基线：`c0a927f`。本轮处理主窗初次布局异常，使自有小目录的完整主窗口计时能继续运行。保持原布局、壁纸、动效、扫描逻辑、C57 默认选择与 C55 回退；未打包或发布。

## 定位与决定

旧版 `MainForm.OnLoad` 的 DPI 缩放经 .NET 10 `SplitContainer.RepaintSplitterRect` 在布局中直接调用 GDI，`Graphics.FillRectangle` 抛 `ExternalException`，扫描前即中止。空白原生分隔窗在 96 DPI 也复现，故障不依赖本软件的壁纸、DIB、C57 或 NTFS。把缩放移到构造末尾仍在首次显示时失败，试验已撤回。上游修复尚未进入本机 .NET 10.0.14；在应用的外层 `OnLayout` 捕获会跳过原生控件剩余的面板布局，不采用。

主窗唯一分隔处改为两个透明 `Panel` 和自有分隔带，仍按 650/1100 初始比例排布，保留两侧最小尺寸、窗口伸缩、鼠标拖动与键盘调整。分隔带只在正常绘制中画壁纸，不在布局中直接取得 GDI 绘制对象。面板背景实验与原像素对照继续保留。

## 验证

- 应用与测试项目 Release 构建均零警告；新可见分隔窗测试在当前/96 DPI 各 10 项通过。
- `--ntfs-product-timing-tests`：自建小目录两次真实主窗扫描，34 项通过；不访问个人卷、raw 或 VSS。原先被 GDI 异常阻断的入口现可完整结束。
- `--workspace-layout-tests`：当前 DPI 47 项、96 DPI 50 项通过；`--layout-transition-tests` 当前 DPI 35 项通过。
- `--split-panel-background-tests`：两档各 180 项、24 组背景像素一致；`--background-pixel-mapping-tests` 8 组共 252800 像素零差异；背景擦除检查通过。
- `--composition-tests --ui-regression`：当前 144 DPI 与 96 DPI 的完整功能检查均通过，包含自建目录扫描、刷新、取消、图表/列表、背景及布局。`--desktop-default-tests --dpi-96` 83 项通过。

未关闭的独立项：当前 DPI 的 `--desktop-default-tests` 在合成背景 `ProductionBackdropActive` 断言失败，独立 `--composition-backdrop-tests` 报资源周期失败，`--resize-composition-tests`/`--dib-integration-tests` 当前 DPI 也未通过；它们在 96 DPI 的对应专项通过。这些入口没有把异常重新归到分隔条，当前 DPI 的完整 UI 仍通过，但不能宣称当前显示会话的 C57/DIB 专项全绿。后续需单独复核显示会话和资源所有权，不把它当作本轮 NTFS 耗时结论。

关键文件：`Wallpaper.cs`、`src/UI/Rendering/ResizeWorkProbe.cs`、`tests/SplitterLayoutTests.cs`、`tests/SplitPanelBackgroundExperimentTests.cs`、`tests/EarlyClientProbe.cs`、`tests/CompositionMainFormTests.cs`、`tests/Program.cs`、`docs/winforms-splitcontainer-gdi.md`、`docs/testing.md`、现状/计划与项目记忆。`changes.patch`、`patch-replay.json` 保留本轮可恢复差异及逐文件哈希。

## 隐私与清理

测试仅用空白窗口和自建临时目录。未读取个人磁盘、创建 VHD/VSS、提权、保存原始文件清单或生成发行资产。失败的“提前缩放”试验和空白原生控件临时入口已撤回；测试目录由原检查清理。未清除旧归档或当前可用版本。

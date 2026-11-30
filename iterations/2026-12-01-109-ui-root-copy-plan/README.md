# C109 根背景复制修复的实施前只读核对

日期：2026-12-01。基线：`b053453`。本轮只把 C99 已定位的 144 DPI 主窗根 `BitBlt` 故障压缩成最小正式修复边界，不改产品或测试。[可审查方案](../../docs/ui-root-copy-production-plan.md)

## 关键判断

测试开关位于 `PixelSurface.TryCopy`：根窗口返回失败即走现有托管绘制，且不计入原生失败次数；子控件、DIB 根帧、C57 发布和 C55 回退仍可保持原路径。C99 的 83 项通过仅是测试路径证据，正式构建和实际画面尚未验收。改动需要用户确认后再实施。

## 文件、检查与收尾

- 只读核对 `src/UI/Rendering/RenderSession.cs`、`Wallpaper.cs`、`src/UI/Rendering/DibWindowCoverage.cs`、`tests/CompositionMainFormTests.cs`、C99 记录和界面专项规则；新增方案并同步现状、计划、检查点。
- 检查失败计数、根与子控件目标区分、DIB/C57/C55 生命周期、资源预算及两档 DPI 所需回归；不把测试开关写成已在正式版生效。
- 文档任务，不重复构建或打开窗口；未生成夹具、临时文件、个人数据或发行包。正式绘制尚未修改；用户确认及实际视觉验收仍待完成。

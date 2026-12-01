# C114：本机显示组合补验

日期：2026-12-01。基线 `352913b`。本轮检查现有计划中尚未交叉验收的本机小窗口显示场景；不改变正式程序、用户设置或发行包。

## 范围与实现

已有测试分别覆盖舒适／紧凑切换、最小窗口、超过 270 字符的合成长路径扫描，以及取消后恢复旧结果；原先没有将它们组合检查。`StageThreeUiTests` 现在在最小窗口交替四次切换密度，核全部可见行高度、滚动位置、选中对象和原壁纸缓存；在应用显示设置后以最小窗口取消换根，核旧筛选与已提交显示偏好恢复。`LargeFileRowPresentationTests` 在常用和最小窗口交替两种密度，用内存长相对路径核双行内容、绘制边界、选中对象与壁纸缓存。

初次测试在改变窗口尺寸后沿用了旧选中对象，导致测试自身空引用；改为在组合检查前主动选择当前结果的一行，并使用可判定失败的空安全断言。该次失败不能当作产品故障。

## 验证与限制

测试项目 Release 构建零警告。144/96 DPI 的 `--stage-three-ui-tests` 各 37 项、`--large-file-row-tests` 各 692 项通过。原有 `--stage-three-model-tests` 32 项、`--workspace-layout-tests` 47/50 项、`--scroll-frame-tests --display-variants` 各 92 项及 `--ui-regression` 两档均通过；后一入口真实创建并扫描自有混合语言长路径，且验证取消恢复。全部测试只使用内存树和自建临时目录，未访问个人卷。

目前没有可复现的产品缺陷，故未修改生产代码。这些检查不是连续人工观感、真实跨屏或 Windows 10 新路径的验收；用户此前选择不做新一轮 Windows 10 验证，本轮不重复要求。没有打包发布。

## 文件与收尾

关键文件：`tests/StageThreeUiTests.cs`、`tests/LargeFileRowPresentationTests.cs`。同步 `docs/testing.md`、`docs/project-status.md`、`docs/development-plan.md` 及项目记忆检查点。`changes.patch` 以 `352913b` 为基线，`changes.sha256` 保存哈希；补丁不包含本归档自身。自建临时目录由测试清理，无原始路径、截图或文件清单入库。

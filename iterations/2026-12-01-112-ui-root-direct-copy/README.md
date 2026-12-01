# C112：根背景 DIB 直拷候选

日期：2026-12-01。基线 `ca7a80c`，继承 C111 尚未提交且未通过真实手感的托管缓存候选。范围为加快已生成根背景帧的复制、评估同次尺寸变化的重复覆盖；不改变布局、背景、动效、扫描或用户数据。

## 实施与取舍

`PixelSurface.TryCopyToOwnedDc` 只接受 `DibWindowCoverage` 持有的 `GetDCEx` 根 DC，复用 `NativeResizeFrame` 的线程、大小、目标映射与原生复制检查。成功直接复制缓存 DIB；失败走 C111 托管缓存帧，缓存不可用再走 C110 壁纸回退。根复制失败不熔断子控件复制，成功也不重置子控件失败计数。未增加持久缓冲或保存画面。

同构建消息探针显示每次普通尺寸变化通常依次发生四次根覆盖。试验性跳过紧邻的嵌套 `WM_SIZE` 在固定序列里可少 11 次，但无法证明子窗口移动后的根裁切没有新增暴露区域；因此已从正式代码撤回。最大化序列也未满足安全跳过条件。**产品仍覆盖每次消息**，由直拷把重复成本降到较低水平。根据微软 [GetRandomRgn 文档](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/nf-wingdi-getrandomrgn)，窗口移动时 `SYSRGN` 可能过期，不能以它判定这里可以跳过。

## 自有窗口验证

同一构建、相同自建测试目录及每档 12 次最大化／还原，在测试入口只切换根 DC 直拷。144 DPI：同步总耗时约 12,455.6→5,534.4 ms，单步最大约 1,384.4→539.2 ms，根覆盖约 7,033.4→55.6 ms。96 DPI：约 8,341.1→4,209.0 ms，单步最大约 821.6→408.9 ms，根覆盖约 3,948.0→26.1 ms。各阶段有嵌套，不能相加；程序驱动不等于真实鼠标帧率。两档 C57 均激活，后续 `WM_NCPAINT` 与 `WM_ERASEBKGND` 探针黑点均为零，缓冲峰值分别维持 39,749,548／17,671,568 字节，均低于 128 MiB。根直拷早期启动有托管回退，未把它记作硬失败。普通 12 步尺寸序列中，144/96 DPI 的直接复制各有 48 次，说明真实主窗目标 DC 可用；未省略四次事件中的必要覆盖。

Release 测试／程序构建零警告。144/96 DPI 默认主窗各 83、根合成各 43、缩放合成各 123、布局各 98、DIB 集成（含强制直拷关闭后仍覆盖）各 28 项通过；完整 UI 两档退出 0，图块和列表像素零差异，四档背景映射 252,800 像素零差异。独立背景层 `Form` 资源专项本轮一次运行仍失败于既有 `ClosedCyclesNoHandleGrowth`；它不经过本次 MainForm 直拷，**未宣称资源专项通过**。用户确认实际体验的是本 C112 候选，认为当前效果可以接受。最大化单次仍约 0.4–0.54 秒，同步布局和子控件重绘尚未优化，不能写成完全无停顿。

## 文件与收尾

关键实现：`src/UI/Rendering/DibWindowCoverage.cs`、`src/UI/Rendering/RenderSession.cs`；自有窗口测量与回归：`src/UI/Rendering/ResizeWorkProbe.cs`、`tests/ResizePipelineProbe.cs`、`tests/DibMainFormTests.cs`、`tests/Program.cs`。计划与入口：`docs/ui-root-direct-copy-plan.md`、`docs/project-status.md`、`docs/development-plan.md`、`docs/testing.md`、项目记忆检查点。原始本机探针 JSON 在忽略的 `artifacts/resize-pipeline-C57/`，不含个人路径或文件清单；公开归档只保留汇总。真实手感已确认，C111、C112 随此候选一并归档提交，不把 C111 单独误记为已验收；不打包发布。未读个人盘、未提权、未操作 VHD/VSS 或系统设置。

可恢复补丁 `changes.patch` 以 `ca7a80c` 为基线，包含 C111 与 C112 的全部本轮源码、测试和说明，不包含补丁本身。`changes.sha256` 保存补丁的 SHA-256；在该基线的干净工作树中可用 `git apply --check changes.patch` 预检后应用。已在当前修改树上通过反向应用检查。

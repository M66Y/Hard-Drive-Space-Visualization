# C146：空用途分类清空旧的可访问描述

日期：2026-12-02，基线`a8e763a`。本轮属于连续一小时开发窗口中的独立修复；用途分析保持专用候选，不默认启用，不改布局、背景、动效或打包发布。

## 完成标准

1. 从有依据的分类切到空分类时，读屏属性不能保留上一行用途说明。
2. 切回有内容的分类后，属性与当前可见依据一致；原禁用动作保持。
3. 通过针对性运行检查并记录，不把属性测试当成读屏实际播报结果。

## 成因与修正

`SoftwareDataReviewDialog.ShowRow(null)`清空`detail.Text`后提前返回，遗漏清空此前同步设置的`AccessibleDescription`。原先画面已空，辅助技术仍可能取得上一行依据。空分支补一行清空描述；有内容分支仍使用当前`detail.Text`赋值。

只读键盘审查确认`CancelButton=close`、标准Button键盘处理及ShowDialog资源释放已有完整实现，未因C133对owner投递Escape未关窗就添加键盘拦截或额外关闭分支。

## 可执行证据

- 在原产品代码中新增最小断言，`--software-data-review-dialog-tests`第12项`EmptyCategoryClearsVisibleAndAccessibleEvidence`失败，宿主线程正常退出。
- 修正后上述入口及`--dpi-96`各28项通过，输出`control_state_only=True; pure_memory=True`；新增两项分别核对空分类及切回有内容分类，既有动作禁用断言保留。
- 应用、测试Release均0警告0错误，耗时3.43/3.96秒。改动仅限可访问描述，未重跑已通过且未受影响的完整UI、模型或扫描专项。

最新构建的专用用途候选已正常启动。尝试进入自建EXE进行实际键盘检查时，桌面工具报告用户输入冲突，已停止输入；因此不宣称本轮真实Esc/Tab或读屏播报通过。C144/C145普通版实际操作证据仍有效。

## 保存与边界

关键文件为`src/UI/SoftwareDataReviewDialog.cs`、`tests/SoftwareDataReviewDialogTests.cs`。同目录补丁包含两文件，SHA-256随附；在临时索引按上述基线重放核对。共享状态与测试说明随Git保存，用户三份文档及三个备份不动。

纯内存测试没有新增个人数据或目录夹具；复用既有bin构建及自建演示，没有复制新的应用运行目录。C145正常程序仍可使用，专用候选本次未默认采纳。真实UU规则继续为空，不将无障碍修复称为缓存识别完成。

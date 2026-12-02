# C136：位置识别期间的操作反馈

日期：2026-12-02。基线`1cea913`，隔离分支`codex/software-discovery-busy-c136`。保留布局、背景及动效，不扩大扫描范围、不新增用途规则、不打包发布。

## 完成标准与结果

1. **证明可点却无动作的实际缺口**：主窗发现逻辑只禁用自己的选择软件按钮，概览命令仍Enabled；点击后被`discoveringSoftware` guard忽略。仅补新反例时，测试Release零警告，第3项`DiscoveryDisablesOverviewActionsWhileKeepingBackAvailable`失败，线程退出且夹具清理。
2. **同步忙状态，保留可用操作**：识别中禁用重复选择/添加/扫描及位置图块，现有文字显示识别中。返回文件夹、列表选择/滚动、旧结果搜索和浏览保留；列表选择或重建不会误启用命令。完成、迟到成功或迟到失败均恢复原状态，无扫描时刷新仍禁用。
3. **验收、归档和清理**：新旧相关专项及完整UI两档通过，应用与测试Release均零警告。可运行构建、记录和补丁保留，只提交本轮文件，用户已有修改与备份不覆盖。

## 实现与取舍

`SoftwareOverviewPanel`以`discoveryBusy`参与按钮和review的每次状态重算；已有与重建的图块均使用该状态。列表保持可用，忙时CellClick只改变选择，不发出扫描命令。

`SetDiscoveryBusy`只调用轻量的命令状态更新，不重建行/图块、不清选中、不滚动；原`UpdateContent`使用同一状态计算。主窗开始识别时保存选择文件夹/刷新Enabled及软件按钮原文字，统一禁用；`finally`归还并重算可分析入口，关闭后不回写。

本轮没有修改STA读取、C135代际隔离、单任务限制或catch范围；没有新取消源、队列、降级或用户开关。按钮沿用现有禁用绘制，未改Theme或背景绘制。

## 可执行证据

| 检查 | 结果 |
| --- | --- |
| 应用Release，独立输出`artifacts/c136-normal` | 0警告、0错误。 |
| 测试Release | 0警告、0错误。 |
| `--software-discovery-navigation-tests`，另加`--dpi-96` | 各29项通过，原16项未放宽；全部可控来源完成、夹具清理。 |
| `--software-overview-ui-tests`两档 | 各32项通过。 |
| `--software-entry-mainform-tests`两档 | 各15项通过，夹具清理。 |
| `--ui-regression`两档 | 退出码0，最后阶段累计约16.0/14.0秒。 |

识别使用可控完成点，扫描使用自建真实目录；这不是个人软件、COM读取取消、热插拔或Windows10的实测。独立正常版复制apphost为`AsukaLens.exe`后已通过桌面接口启动，实际主窗标题为“AsukaLens”，布局和背景保持；未自动选择个人目录。控件忙态的证据来自已显示窗体上的受控专项，不将普通启动截图当作忙态视觉验收。

关键文件为`MainForm.Software.cs`、`src/UI/SoftwareOverviewPanel.cs`、扩展的`tests/SoftwareDiscoveryNavigationTests.cs`及受影响说明/检查点。恢复基线`1cea913`，SHA-256见`changes.patch.sha256`；本记录与补丁自身不递归收入补丁。保留当前可用构建与旧候选，不清理仍在使用的程序。

测试自建目录均已清理；完整UI输出提取汇总后移除临时日志，不归档含其他桌面工具的截图。用户原有三份文档与备份不覆盖、不暂存。

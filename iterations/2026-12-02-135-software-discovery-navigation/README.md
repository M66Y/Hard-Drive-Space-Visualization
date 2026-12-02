# C135：识别位置期间返回文件夹后的迟到发布

日期：2026-12-02。基线 `f6bf8b8`，隔离分支 `codex/software-discovery-navigation-c135`。本轮修复已确认的异步导航问题，不修改布局、背景、动效，不启用用途规则，不打包发布。

## 完成标准

1. 先用可执行反例证明：已有扫描结果、软件概览开启，识别新位置尚未完成时点击“返回文件夹”，迟到结果会覆盖用户选择。
2. 修正后保留目录、视图、查询、旧软件及补充位置；过期成功/已知失败不发布，正常识别与重试不退化，关闭不回写。
3. 构建和相关回归通过，保留可运行修正版、恢复补丁、文档及清理记录；只提交本轮文件。

## 根因及修复

“返回文件夹”原本可在识别期间使用，但`DiscoverSoftware`等待STA任务后只检查窗体是否释放，没有检查用户是否已返回。随后会更新软件/位置并调用`ShowSoftwareOverview`；相同缺口也存在于已知错误的提示分支。

本轮只增加请求代际：识别开始记住代际，返回现有扫描工作区时使在途代际过期；成功发布和原有已知错误提示使用同一门禁，且成功检查位于修改软件/位置之前。`finally`仍释放忙状态和恢复按钮，保持最多一个识别任务。关闭沿用现有Disposed/Disposing门禁。

原STA读取并未被强制中断，丢弃结果只表示不再发布到界面。没有新增CTS、缓存、重试降级、用户开关或扩大catch。`SoftwareDiscoveryRunner`沿用原STA方法作默认值，只为确定性完成点测试提供与既有ScanRunner一致的内部替换入口。

## 可执行证据

- 只有测试完成点接线、尚未修生产逻辑时：测试Release零警告；新专项第4项`LateDiscoveryDoesNotOverrideReturnedWorkspaceOrSoftware`失败，`worker_finished=True`、`fixture_clean=True`。
- 修正后测试Release零警告；`--software-discovery-navigation-tests`在144/96 DPI各16项通过。实际扫描自建目录，识别由TCS控制，覆盖迟到成功/IOException、忙状态恢复、重试、单任务、候选分析入口状态及关闭后完成；全部请求结束，夹具清理。
- `--software-entry-mainform-tests`两档各15项通过。
- 应用Release独立输出`artifacts/c135-normal`，零警告、零错误。原候选仍在运行且窗口最小化，窗口状态获取未可靠恢复，未强制结束用户进程或反复接管。
- 完整`--ui-regression`及`--dpi-96`两档退出码0，最终阶段累计约20.9/17.7秒；覆盖自建扫描、结果信息、交互、缓存、长路径、DPI菜单及背景流程。输出曾定向ignored本机文件，提取汇总后清理，只归档汇总结果。
- 复制同目录apphost为`AsukaLens.exe`后，经桌面接口直接启动并实际查看标题为“AsukaLens”的正常功能窗口；选择软件与选择文件夹入口可见，背景和布局保持。没有自动选择或扫描个人目录，正常版留给用户继续使用。

本轮只读审查未发现修复门禁的新阻塞；不以本专项声称能取消COM/文件读取，不外推个人软件归属或Windows10已验收。UU证据不足的决定不变。

## 关键文件与归档

`MainForm.Software.cs`，`tests/SoftwareDiscoveryNavigationTests.cs`、`tests/Program.cs`，`docs/software-occupancy.md`、`docs/testing.md`、项目现状及检查点。本记录与`changes.patch`自身不递归收入补丁；恢复基线`f6bf8b8`，SHA-256见`changes.patch.sha256`。

保留既有小演示、旧候选与当前独立修正版；没有新增镜像、安装器或个人目录留样。用户原有三份文档修改及三份备份不覆盖、不暂存；测试自建夹具均按本轮归属清理。

# C96 NTFS Native 大小补查的测试专用来源适配器

日期：2026-12-01。基线：`b3724b1`。用户确认本轮只开发测试入口及必要的来源绑定、合成失败恢复、构建和资源检查；不创建 VHD/VSS，不读取个人卷或原始页，不更改正式快扫、界面或发行包。

## 实现与取舍

- `NtfsPersonalScan.Run` 仅在 `ASUKALENS_TEST_HOST` 编译下增加默认关闭的显式候选开关。目录清单由当前私有来源读取并过滤链接边界后，原对象实例立即交给 `BeginNativeSupplementAncestorLease`；未启用时仍调用原 `LookupSize`。
- 私有来源适配器固定同一清单引用、来源代际、所选快照数据根和根身份。只有完整的祖先属性证明可复用；叶属性每次查询。叶路径保留清单拼写，单次 lookup 用一个元信息句柄完成身份、逻辑大小、实际占用、链接、删除及压缩／稀疏核验，并释放句柄。
- 清理先将来源标为关闭，阻断新 lookup，再于来源锁外使租约和祖先证明失效，随后按原规则关闭读者、游标及快照会话。证明锁内不调用来源状态、文件属性或句柄 I/O。完整快扫和用户界面没有改用候选。
- 清单最初来自该来源的可信性由测试入口紧邻的“读取→过滤→建租约”调用链保证；适配器方法只固定其收到的清单和来源状态，并不独立认证任意传入清单。

关键文件：`src/Scanning/Ntfs/NtfsPersonalScan.cs`、`src/Scanning/Ntfs/NtfsPersonalSnapshotSource.cs`、`src/Scanning/Ntfs/NtfsNativeSupplementSourceBinding.cs`、`tests/NtfsNativeSupplementAncestorCandidate.cs`、`tests/NtfsNativeSupplementAncestorCandidateTests.cs`、`docs/ntfs-native-supplement-ancestor-plan.md`、现状／计划／测试说明及项目记忆。本目录的 `changes.patch` 和 `patch-replay.json` 保留可恢复变更及哈希。

## 验证与限制

- 纯合成 Native 补查专项 10,096 项通过：继承 C95 一万叶／一百父目录对照，新增清单替换、来源代际、根路径和根身份错配，路径逃逸、关闭先失效、关闭后不能继续打开叶对象。合成回调计数仍为完整核验 30,000、候选 10,200；两边叶模拟打开均 10,000。这不是实际系统调用或扫盘速度。
- 相关合成回归：来源 52、大小 46、目录 84、目录祖先 94、链接排除 36、个人计时 71 项通过；测试项目与正式程序 Release 构建零警告、零错误。代码审查核对测试编译隔离、原 `LookupSize` 未变、每次叶独立句柄与锁顺序。
- 本轮**没有**建立真实快照、运行 Windows 元信息句柄路径、测 ACL、VSS 清理或真实耗时；不能声称候选已在真实卷正确或已提速。下一轮若做隔离盘，须重新确定容量、数据形态、快照次数、原始读取预算、同快照逐项对照和清理边界，取得当轮确认后再执行。

## 收尾

本轮未产生 VHD、快照、原始页、私人清单、发行包或待清理的测试目录。构建中间物按项目忽略规则留作可再生成缓存，不归档；没有创建标签或 Release。提交和推送状态以 Git 实查为准。

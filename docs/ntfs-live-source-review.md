# NTFS 无快照来源只读审查

2026-12-01，基线 `f8b3905`。本轮只核对现有代码和微软 API 合同；未提权、创建快照或测试盘，未读任何个人卷、目录或原始页，也未改正式快扫。

## 先回答能否省掉每次 VSS

**目前不能在保持现有正确性合同的前提下直接移除 VSS。** 当前快扫在同一份短时快照上核验所选目录、目录清单、MFT／分配位图、必要的 Native 大小和两种大小；清理确认后才发布。若改读 live 卷，这些步骤会在不同时间看到不同状态，结果可能混合，单靠扫描前后两个 USN 水位无法证明它们一致。

| 候选来源 | 能提供什么 | 本项目还缺什么 |
| --- | --- | --- |
| `FSCTL_ENUM_USN_DATA`＋live MFT | 批量枚举记录的身份、父身份、名称及属性；可考虑减少逐目录遍历 | `USN_RECORD_V2` 没有逻辑／分配大小；还需 MFT 或句柄补查，重解析边界、ACL、硬链接名称和跨阶段一致性仍需证明。不能把它当成快照。 |
| live 目录枚举／元信息句柄 | 可以沿用普通扫描的权限和失败处理，部分目录信息包含大小 | 多个目录没有共同的时点；微软说明 NTFS 枚举返回的属性偶尔可能不是最新。现有普通扫描仍是可用的可靠回退。 |
| 长期复用一份 VSS | 减少重复创建快照的次数 | 只能代表创建时刻，不能作为用户下一次刷新时的当前数据；快照存续期间另有差异空间和失效风险。 |

微软说明，[USN 记录](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-usn_record_v2)包含身份、父身份、名称等字段，但无两种大小；[同一打开周期里的同类重复写入](https://learn.microsoft.com/en-us/windows/win32/fileio/change-journal-records)可能不再新增日志记录。因此“扫描期间读到的 USN 区间为空”**不等于**“期间没有文件大小变化”。日志裁剪和重建还会使游标失效，必须核对[日志标识](https://learn.microsoft.com/en-us/windows/win32/fileio/using-the-change-journal-identifier)与有效范围。[目录枚举属性时效](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findfirstfileexw)及[VSS 的固定时点](https://learn.microsoft.com/en-us/windows/win32/vss/shadow-copies-and-shadow-copy-sets)也不能相互替代。

## 与当前实现的边界

- `ChangeJournal.cs` 的 `Capture/Read` 已核日志 ID、卷序列、游标和有效范围，`ScanCoordinator.cs` 用它判定**上次完整结果到本次扫描之间**哪些目录需刷新。它没有给一次 live MFT 扫描提供同源视图。
- `src/Scanning/Ntfs/NtfsPersonalSnapshotSource.cs` 和 `NtfsPersonalScan.cs` 把 live 所选根与短时快照绑定，然后在同一来源完成目录、MFT／位图和 Native 补查。`NtfsSnapshotSizeIndex.cs` 以已核验清单为成员集合，按对象身份去重并逐项核两种大小、类型和链接数。
- 若在 live 枚举后才发生移入／移出、删除后槽位复用、新硬链接别名、压缩／稀疏大小变化或祖先成为重解析点，后续原始页与叶句柄可能对应另一时点。仅将日志里的 `Id/Parent/Reason` 对应到现有树，不足以证明跨边界移动或全部名称都被覆盖。
- 现有发布规则只允许**明确声明的重解析点排除**成为部分结果。来源不一致、未知大小、日志缺口或取消不能转成“部分快扫成功”；清理不明仍保留旧结果并停止。

## 下一步及门槛

建议先做**测试专用、纯合成的一致性门禁原型**，不接真实扫描：输入起止日志检查点、卷和根身份、目录／位图／MFT／Native 阶段的来源代际、日志读取结果、正在写入状态、取消与超限；输出只区分 `AcceptCandidate`、有限重试、普通回退和停止。固定反例至少包括重复写入但无新 USN、日志裁剪／重建、跨边界移动、槽位复用、新硬链接、权限变化、祖先重解析、压缩／稀疏大小变化和取消。任何证明缺口都拒绝候选，不伪造同一时点。

该模型最多验证失败处理；它**不能证明** live 原始读取在真实卷上原子、一致或更快。若合成边界仍无法给出可验证的接受条件，应终止无快照快扫替代路线，保留 VSS 快扫和普通扫描。只有门禁、隔离盘正确性及完整产品耗时均有证据，再单独评审个人卷和产品入口。新 VHD、VSS、raw 或权限范围另需当轮明确确认。

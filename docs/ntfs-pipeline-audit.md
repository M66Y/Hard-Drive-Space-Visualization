# NTFS 快扫重复工作只读审查（C81）

2026-11-30，以 `372565f` 为基线审查当前源码和 [C80 四轮隔离盘诊断](../iterations/2026-11-30-80-ntfs-detailed-fixture/README.md)。本轮没有执行扫描、读取卷、创建快照或修改产品代码。精确耗时和资源仍只在本机被忽略的 C80 摘要中，不进入仓库。

## 结论

快扫确有重复的目录祖先属性查询，也有结果交付前后的多次整树遍历。MFT 主读取已按唯一槽位和 64 KiB 页分组，未发现逐文件重复读取同一原始页。已发现的重复工作不等于对应阶段的全部耗时；本批十万文件中，即使数学上省去整个目录发现、MFT 读取和建树阶段，快扫仍慢于配对普通扫描。单独改这些小环节不能兑现此夹具的端到端提速。

## 调用链与边界

| 位置 | 观察到的工作 | 判断 |
| --- | --- | --- |
| [目录枚举](../src/Scanning/Ntfs/NtfsPersonalScan.cs#L84) → [后端](../src/Scanning/Ntfs/NtfsPersonalSnapshotSource.cs#L177) → [路径解析](../src/Scanning/Ntfs/NtfsPersonalSnapshotSource.cs#L244) | 每打开一个目录前，`Resolve` 重新查所选根和每级祖先的属性；末级随后还要打开原生目录句柄并核验。 | 共有祖先的属性查询重复。实际打开、ACL、身份及重解析点核验必须保留，不能把完整发现阶段都算作可节省。C71 有受限祖先复用候选，但[默认仍关闭](../src/Scanning/Ntfs/NtfsPersonalSnapshotSource.cs#L153)；C73 换序对照没有稳定提速证据。 |
| [快照目录绑定](../src/Scanning/Ntfs/NtfsPersonalSnapshotSource.cs#L101) | 逐级核对到所选根后，又用 `ReadNativeSize` 获取根元信息。 | 根有一次常数级重复查询。绑定证明与根大小/时间仍需同时成立；C80 中该阶段很短，不应优先改它。 |
| [位图与 MFT](../src/Scanning/Ntfs/NtfsPersonalScan.cs#L92) → [唯一槽位与分页](../src/Scanning/Ntfs/NtfsSnapshotSizeIndex.cs#L96) | 位图按页读取，MFT 按唯一槽位排序、以 64 KiB 页分组后每页读取一次。 | 未见按每个文件重复读 MFT 页。bootstrap 的首条记录可能与后续首个 MFT 页有少量覆盖，最大仅一条记录；改动收益上限很小。内存中的覆盖/一致性核验不能当作重复磁盘 I/O。 |
| [唯一对象汇总](../src/Scanning/Ntfs/NtfsSnapshotSizeIndex.cs#L245) → [显示树](../src/Scanning/Ntfs/NtfsSnapshotSizeIndex.cs#L285) | 补查完成后汇总唯一对象，再构建界面树。 | 汇总已单独计时且很短。构树也只占整个快扫的一小段；不可从补查阶段的时长反推每次查询成本。 |
| [助手预验和写帧](../src/Scanning/Ntfs/FastScanWire.cs#L176) → [主进程读帧](../src/Scanning/Ntfs/FastScanWire.cs#L407) → [发布复核](../src/Scanning/Ntfs/FastScanCoordinator.cs#L40) | 助手从结果树生成节点列表并用 `TreeBuilder` 重建校验，主进程再用 `TreeBuilder` 校验不可信帧，发布前另遍历树和排除项。 | 确有重复遍历/聚合。助手预验要在发送 `TreeBegin` 前拒绝不完整结果；主进程必须核验跨权限边界的数据；发布复核还约束注入的快扫委托。可研究合并同一端的遍历，但不能直接删掉跨进程校验。 |
| [来源清理](../src/Scanning/Ntfs/NtfsPersonalSnapshotSource.cs#L273) | `Cleanup` 后 `Dispose` 再调用同一函数。 | 已关闭时返回既有清理结果，未重复删除 VSS。C80 的“清理至解码”区间还包含预验、序列化、传输和解码，不能把它全归因于 VSS 删除。 |

## 下一步建议，尚未获实施授权

先用纯合成数据把“快照清理、助手预验与写入、管道传输、主进程读帧和发布复核”分段计时，并验证失败/取消时清理状态仍可信。根据拆出的成本，再决定是否合并助手端节点枚举与预验、或主进程的重叠检查。优化目标应是明确的目标目录与端到端收益，同时保留同快照完整范围、两种大小、权限边界、部分结果和可靠回退。新一轮 VHD/VSS、个人卷或原始页读取另定范围；本轮审查不授权这些操作。

本结论只来自源码和 C80 单组隔离盘记录，不代表所有个人卷都慢，也不把数学删除整个阶段视为可实现优化。

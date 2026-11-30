# C82 NTFS 交付链纯合成分段计时

2026-11-30，基线 `5c830c0`。用户批准先用纯合成数据拆分观察清理、写入、传输和读取。仅新增测试入口与说明，正常 AsukaLens、快扫协议和默认选择不变；没有创建 VHD/VSS、读取个人卷、提权或打包发布。

## 实现和观察

- [测试入口](../../tests/NtfsSyntheticPipelineTiming.cs)在计时前构建一万及十万文件、各一百目录的固定内存树，预热后每组运行三次，输出固定类别 JSON，不输出文件名、路径或机器标识。
- 用实际 `FastScanWire.WriteResult` 写 `MemoryStream` 并复制字节；预编码帧经同进程私有本机命名管道按原帧边界逐帧 Flush；用实际 `FastScanWireReader` 从完整缓存读取和建树。每段分别计时，校验字节、节点和两种大小总数。传输段包含任务调度与并发读写，不可与缓冲写/读相加当生产总时间。
- 假清理复用受限关闭函数，分别核对成功和未确认；另核对失败帧、预取消与截断传输不产生完整结果。没有测真实 VSS 删除，报告明确 `vss_cleanup_measured=false`。
- 本机两档的缓冲写入和读取中位时间均高于同进程管道搬运，但重复样本有波动。精确样本只在忽略的 `artifacts/ntfs-synthetic-pipeline-C82.jsonl`，不公开为机器性能结论。

## 验证与未通过项

测试项目 Release 构建零警告。新入口成功；wire 277、bridge 45、source 52、coordinator 68、personal timing 58 项通过。没有为纯合成入口运行真实磁盘验收。

按计时工具检查另运行原 `--ntfs-product-timing-tests`：在主窗初次 `SplitContainer` 布局时复现 GDI `ExternalException`，一次等待约 100 秒、一次在 45 秒后停止，均未得到测试完成结果。历史上已有类似受限进程启动异常；本轮不认定成新入口引起，也不将该项记为通过。第二次复现日志留在 ignored artifacts 中。新入口只用内存和本机管道，与该主窗流程分开。

## 收尾

主窗测试被停止后留下的两处自建八文件临时目录已核对归属并删除；未留下本轮夹具目录、镜像或发布资产。后续若要实测快照删除和跨权限流式交付，先设计测试专用分段标记，再为新的隔离卷/快照另行确定范围；本轮许可不延续。[测量口径](../../docs/ntfs-synthetic-pipeline-timing.md) · [公开验证摘要](verification-summary.json) · 可恢复变更 `changes.patch`。

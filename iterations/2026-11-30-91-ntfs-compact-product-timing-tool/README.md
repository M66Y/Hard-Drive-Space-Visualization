# C91 紧凑快扫完整计时工具

日期：2026-11-30。基线：`22b7567`。用户确认先开发测试工具，范围限纯合成与自建小目录；未授权本轮新建测试盘、VSS、raw、个人卷或提权。正常软件、默认快扫、界面与正式发行均不变。

## 决定与实现

已有 C85 候选只在合成协议中可选，旧隔离盘包装器只跑 F/O，无法比较候选的真实主窗口耗时。因此测试程序集显式定义 `ASUKALENS_TEST_HOST`，新增独立 C worker 与 `--ntfs-compact-product-timing-ui`；旧 F writer 和产品 `DiskAtlas.dll` 不含新 worker verb。F/C 共用 `NtfsPersonalScan`、原权限/私有管道、来源清理、接收验证和主窗发布，仅在写入前校验处选不同实现。普通完整 O 保持自动模式强制完整扫描。

新包装器只允许自有隔离盘的固定六轮 `FCOOCF`／`CFOOFC`，旧 FO/FOOF 不变。严格报告检查绑定模式、阶段、相邻范围/身份/文件大小/实际占用/排除项比较和清理状态；报告最多 786432 字节，单行最多 64 KiB。差异、回退、超时或清理未知不出性能结论；清理未知时保留夹具，不强制卸载。

## 验证与限制

- 应用和测试项目 Release 构建零警告；正式程序二进制未发现 C worker 字面入口。测试入口 F/C 对自建小目录的主窗结果指纹一致，候选清理未知错误直接传播、不转普通扫描；`--ntfs-product-timing-tests` 42 项。
- `--ntfs-personal-timing-tests` 70 项；紧凑 writer 合成边界 58 项；bridge 45、coordinator 68、wire 277 项通过。
- 新六轮报告合成校验 43 项、新进度读取 10 项、旧 FO/FOOF 报告校验 174 项通过；PowerShell 解析和差异空白检查通过。
- 真实 C worker 未在 NTFS/VSS 来源上执行；自建目录主窗使用注入的合成快扫结果。上述通过证明工具路由、报告与合成结果，不证明真实提速、系统快照清理或产品可默认采纳。真实完整对照需新一轮确认测试盘与读取预算。

## 文件与清理

关键文件：`src/Scanning/Ntfs/FastScanBridge.cs`、`tests/NtfsPersonalTimingDriver.cs`、`tests/NtfsProductTiming.cs`、`tests/Program.cs`、`scripts/ntfs-prototype/Invoke-NtfsScale.ps1`、新增紧凑包装器/校验器/测试，以及 `docs/ntfs-compact-live-timing-tool-plan.md`。`changes.patch` 与 `patch-replay.json` 保存本轮可恢复差异和文件哈希。

测试自建目录由检查自身清理，未保留原始页、文件清单、日志或 VHD；没有打包、创建标签或 Release。编译输出保留供继续开发使用。

# C122：软件入口实际流程、同名安装记录与刷新状态

日期：2026-12-02。基线 `22a37d2`。范围为 APP-01 的剩余实际入口验收和验收发现的两处错误，不增加清理功能或修改界面布局。

## 实际入口流程

在项目 artifacts 下新建两文件目录，放入自身 EXE 副本及 4 KiB 测试数据。正常 AsukaLens 经“选择软件”的 Windows 文件框选入此 EXE，概览先显示未扫描；点击位置后显示两文件、316 KB 结果，返回概览后文件大小与实际占用均为 316 KB。该观察使用修改前正常构建，证明现有系统对话框流程可操作，不代替下述反例测试。没有运行所选 EXE，没有读取个人软件目录。窗口正常关闭，确认本轮目录无重解析点后删除。

## 反例与修正

1. 两条安装记录有相同显示名和父目录，但图标分别指向不同 EXE，旧逻辑只比显示名与位置而误认成同一拥有者。旧位置专项实际失败。现将明确不同本地 EXE 的图标作为冲突，退回入口所在目录，将父位置保留为共享候选；缺图标、DLL/无效图标及等价重复保留旧行为。
2. 识别软件期间 Ctrl+F5 先设 `forceFullNext`，`ScanFolder` 又因识别进行中提前返回，下一次扫描会意外变成强制完整扫描。旧主窗反例在第三项失败；现在 `ForceRefresh` 在同一入口检查发现状态，不残留标记。

关键文件：`src/SoftwareAnalysis/SoftwareLocationDiscovery.cs`、`MainForm.cs`、两组软件入口测试、测试说明、现状与项目记忆。

## 执行证据

- 测试项目 Release `-t:Rebuild`：零警告、零错误；位置发现专项最终 35 项通过。
- `--software-entry-mainform-tests` 与 `--dpi-96`：各 15 项通过。
- `--ui-regression` 与 `--ui-regression --dpi-96`：完整通过，约 36.5/32.5 秒。后续只收窄安装图标冲突判断，未改已验刷新及 UI 分支，不重复完整 UI。
- 正式 `dotnet build DiskAtlas.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`：零警告、零错误。
- 早期增量测试构建曾仍执行旧 14 项，强制重建后旧反例真实失败。并行修改收尾中一次 Rebuild 与正在运行的 UI DLL 发生复制占用，停止竞争，UI 退出后统一重建成功；这些不记作业务通过。

没有个人软件归属、Windows 10 新入口或整盘扫描结论。没有卷、快照、提权、打包、标签或 Release 操作。已有未提交的 AGENTS、两份路线文档及备份未并入本轮。

## 归档

补丁只包含本轮代码与必要说明，不含本页、补丁自身或其他工作区修改。基线 `22a37d2`；SHA-256：`417D8BEA5A10FE8DF36FBB216135FFBEE0CC3FEDC6674A1692B6BDD39F2C754B`，反向应用检查通过。隐私检索命中的 `@` 均为合成路径的 C# 原样字符串。自建 UI 夹具已清理，自动检查均完成退出。

# C145：公共桌面和公共文档不能整层归给一款软件

日期：2026-12-02。基线`2e31c39`；与[C144](../2026-12-02-144-software-recovery-association/README.md)同批验收，不改普通文件夹扫描能力。

## 完成标准

1. 复现公共桌面/公共文档根遗漏，专用子目录仍可纳入。
2. 只补已知目录枚举，不按名称扩大猜测范围，不读取公共目录内容。
3. 通过发现与受影响界面流程检查，保存范围、证据和补丁。

## 修正

`SoftwarePathSafety.IsBroadRoot`原已有当前用户桌面、文档等根，但漏掉`CommonDesktopDirectory`和`CommonDocuments`。两枚举加入原数组；入口与补充目录继续共用同一范围判断，实际存在、权限、重解析点及原错误提示不变。专用子目录不属于被排除的整层根。

关键文件：`src/SoftwareAnalysis/SoftwareLocationDiscovery.cs`和`tests/SoftwareLocationDiscoveryTests.cs`。使用说明同步明确个人与公共桌面/文档根的区别。

## 证据与边界

旧生产`--software-location-tests`退出1，失败为`CommonDesktopDirectory is excluded as a broad software root`。补枚举后46项通过（原38项加8项），含配置路径存在性、两种根拒绝、合成专用子目录接受及补充位置分类。路径只从Windows已知目录配置获取，不打印路径、不创建或枚举公共目录；缺失配置为显式失败。

双Release、软件移除/用途/导航/多位置以及完整UI两档与C144合并运行，均通过，具体命令见[测试入口](../../docs/testing.md#c144c145-恢复关联与公共目录边界)。真实正常程序只使用自建EXE目录，首次不扫描、主动扫描与返回摘要均已观察；不把它说成真实公共目录或个人安装归属验收。

## 交付

C144/C145保存在同一已验证代码树中，正常程序位于`artifacts/c145-normal/AsukaLens.exe`。软件用途规则仍为空、独立候选未默认启用；本轮不进行UU个人目录核对、NTFS实测或打包发布。

补丁只含上述两关键文件，基线`2e31c39`，SHA-256随附；与C144同批在临时索引核对重放。测试夹具已清理，既有回退、发行快照及用户未提交文件保留。

# C149：快捷方式环境变量目标

日期：2026-12-02。基线：`2f705b0`。本小时继续核对既有软件入口，发现有效的环境变量快捷方式会被当前路径规范化拒绝；本轮修复入口兼容，不改界面、关联规则或扫描算法。

## 完成标准

1. 用真实自建快捷方式取得旧代码失败证据，而不是仅凭接口文档猜测。
2. 只展开快捷方式目标中的变量，保留实际路径、EXE、存在性、重解析点及公共根核验。
3. 通过最终构建与入口专项，恢复临时环境变量、清理夹具，记录实际结果并提交。

## 反例与最小修复

`SoftwareLinkResolver`使用`IShellLinkW.GetPath`的`SLGP_RAWPATH`。[微软接口文档](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishelllinkw-getpath)说明该返回值可能包含待展开的环境变量。原`Discover`直接交给`NormalizeLocalPath`，因此将以变量开头的有效本地目标当作非绝对路径。

测试在自有临时目录中创建空EXE和真实WScript快捷方式，以本进程独有随机变量作为目标前缀。先断言GetRawExecutablePath确实保留变量占位，再运行实际Discover；旧代码失败于`production discovery rejected a local environment-variable shortcut target`。没有运行目标程序；finally确认临时变量恢复、四个自有文件和目录清理。

产品仅改`SoftwareLocationDiscovery.Discover`中`.lnk`分支一行，在既有规范化前调用`Environment.ExpandEnvironmentVariables`。直接选择EXE不变，不调用Shell Resolve、不保存变量值，不增加扫描或权限。

独立审查确认后续核验链及补充位置owner比较仍使用规范化后的路径。测试另将变量清空后运行Discover，确认未展开目标继续被拒绝；没有为失败增加降级、缓存或吞异常。

## 实际验证

```powershell
dotnet build DiskAtlas.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false --output artifacts/c149-normal
dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-tests
```

- 旧代码：测试构建零警告零错误，专项退出1，原始目标前置断言已通过，失败后夹具与变量清理通过。
- 修后应用Release：零警告零错误，2.78秒。
- 修后测试Release：零警告零错误，3.59秒。
- 最终位置专项：50项通过，退出0，约0.61秒；包括原46项和真实变量目标、实际解析、未定义变量拒绝及清理检查。
- 没有绘制改动，不重复两档UI及本小时已通过的其他专项。未接管用户桌面，不把构建和自建入口专项写成人工观感验收。

## 同时完成的只读审查

补充位置路径的归一化、去重、16个名额及移除释放路径一致；模型可以人工构造“去重前截断”输入，但正常界面逐次去重不能触发，不把它新增为产品缺陷。扫描结果按result.Root.Path写入摘要，两种大小一次写进同一记录，选择切换只改变读取键；没有找到A结果写到B位置的调用路径。快捷方式COM对象在finally释放，注册表键均以using释放。以上只是源码审查，没有重复执行已有检查或访问个人目录。

## 保存与清理

本轮正常开发输出位于`artifacts/c149-normal/AsukaLens.exe`，保留C145及用户正在运行的旧窗口；没有安装器、发布包或Release。该构建DLL SHA-256为`6DCB8DD949655E25A8F93CC8B88378F66890C457234DB3FAF2CD4AE79888CA56`。只保留自建构建输出，不保存快捷方式、环境值、个人路径或原始日志。

关键变更见同目录`changes.patch`及SHA-256；补丁从基线重放核对。用户原有AGENTS、计划旧段、界面路线与三个备份不包含在本轮提交。C147/C148的样式和无解释文案要求继续是后续任务，本轮没有提前实施。

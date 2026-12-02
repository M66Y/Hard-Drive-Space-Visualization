# C152：补齐软件概览列表样式

日期：2026-12-03（本地跨日收尾）。基线：`35302ac`。用户要求继续后续任务，并在Codex额度剩余1%时停止并记录进度。本轮先补概览辅助入口的实际操作，再补齐C151列表未对齐的样式；没有启动新功能或发布。

## 完成标准

1. 核对概览背景设置/诊断入口的实际打开、取消或关闭返回。
2. 概览列表复用既有双行布局，统一表头与分隔线；长路径不越界覆盖元数据。
3. 构建与对应检查通过，保存可运行输出、记录和清理结果；不以自动检查替代用户观感。

## 实际发现与修正

C151只改了目录名＋路径的单元格值，仍沿用原生整圈格线、34高表头、66高自动换行和同字号内容，与主扫描页列表不一致。

本轮仅改`SoftwareOverviewPanel`的列表呈现：横向分隔线、无边表头、38高表头、名称/路径双行58高，与既有`FileListPresentation`共用行高和文字带。目录名与路径分别绘制，路径使用较小浅色字体与路径省略；大小及表头右对齐。新增路径字体由面板持有并释放，不改墙纸缓存、滚动发布、位置身份或扫描入口。

绘制限定于单元格与当前裁切交集，底图/选中态仍交给`WallpaperGrid.PaintCellSurface`，保留原生焦点和完整单元格值。只有显示裁切，不截断模型或可访问路径；用户选择、右键移除、主动扫描、未扫描/部分/旧结果继续按原逻辑。

## 执行证据

```powershell
dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-ui-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-ui-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-keyboard-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-keyboard-tests --dpi-96
dotnet build DiskAtlas.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false --output artifacts/c152-normal
```

- 测试Release零警告零错误，最终6.38秒；应用Release零警告零错误，2.56秒。
- 概览两档各46项通过，保留原44项状态/操作检查；新增加长中文及`&`路径的真实控件像素比较，名称区域确有变化，大小/归属列变化为0；完整路径值和相同位置对象仍保留。
- 键盘两档各14项通过，自建夹具清理。
- 两档概览原有880×680、1100×780布局检查在本次运行中通过，不重复C151全套回归。
- 普通C151最终程序实际通过背景设置打开→点击取消→概览未扫描状态不变，以及诊断打开→点击关闭→返回概览。没有改背景、导出或删除记录。
- 新C152正常输出实际经系统文件框选择项目自有EXE，看到未扫描概览和新的双行列表、表头、右对齐大小；没有自动扫描。选择操作仅使用自有构建，不读取个人目录。
- 人工最小窗口拖动一次被另一应用覆盖，工具拒绝；另一次未改变尺寸，均不算实际最小窗口通过，不反复尝试或修改系统设置。最小布局证据仅来自上述自动控件检查，用户观感仍待反馈。

源码审查确认没有更改发现、关联、统计和扫描逻辑，没有新缓存、开关、持久化、I/O、权限、catch或后台任务；字体只有一份，随面板释放。没有将本轮代码复核写成独立人工审查或全进程资源验收。

## 额度与范围

使用账户只读额度工具在安全边界核对，停止规则为当前Codex计费窗口剩余额度≤1%；缺失值不当成0，不估算消耗。没有触发该停止条件，未使用额度重置或购买功能。公开记录只保留规则，不保存账户字段、原始额度响应、机器标识或屏幕截图。

## 输出与留存

普通开发输出：`artifacts/c152-normal/AsukaLens.exe`。DLL SHA-256：`5BC37782FC7E680C48F515AD32EDD2DF14D27FCEF966B53BBDF2C583CB04CCE4`。新窗口留在未扫描概览；旧C151及C149、C55和发行快照保留。自动夹具与补丁临时索引清理；未保存UI截图、个人文件清单或原始诊断。没有生成安装器、Release、版本号或标签。

关键代码/测试及状态文档由同目录补丁、SHA-256与基线重放保存。用户原有AGENTS、开发计划旧段、界面路线及三个备份不包含本轮提交。下一步是维护者对新概览及列表的视觉反馈；不要把测试通过或继续任务等同于用户已经认可外观。

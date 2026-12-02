# 开发验证与可选基准

## C153 带数据的概览尺寸检查

`--software-overview-ui-tests`及`--dpi-96`当前各55项：六个合成位置、四张卡、返回/用途等完整按钮组合，在880×680→1100×780→880×680检查边界，显式滚到第六项后核完整行、选中身份与没有扫描请求。不是在ClearOverview后的空界面测布局。首次对相同CurrentCell的自动滚动假设失败已纠正，产品不变；纯测试构建零警告。详情见[C153](../iterations/2026-12-03-153-populated-overview-layout/README.md)。

## C152 软件概览双行列表

`--software-overview-ui-tests`及`--dpi-96`当前各46项，保留原44项状态/操作并新增实际像素边界：短路径改成长中文与`&`路径，名称格发生变化，大小/归属列变化为0，完整可访问值和位置对象未截断。`--software-overview-keyboard-tests`两档各14；双Release零警告。复用FileListPresentation的双行尺寸，不改滚动链，未重复C151完整UI。实际程序、辅助入口返回及人工缩放未验限制见[C152](../iterations/2026-12-03-152-software-list-style/README.md)。

## C151 界面与文案

先按下列命令构建，再运行受影响项；每条可追加`--dpi-96`执行另一档（位置发现不依赖DPI）。构建产物与发布包分开。

```powershell
dotnet build DiskAtlas.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false --output artifacts/c151-final
dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-ui-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-keyboard-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-entry-mainform-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --selection-linkage-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-dialog-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-mainform-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --diagnostics-ui
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --background-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --scroll-frame-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-regression
```

本轮概览44、键盘14、主入口15、联动44、用途窗口28/主窗34各两档通过；诊断两档各5组、背景7组、整块滚动各92、完整UI两档通过。诊断失败夹具先等worker进入再关闭，避免误测成启动前取消；只改测试同步，失败信息仅固定事件分类/数量。实际执行次序、旧文案断言更新、首次失败及桌面观察范围见[C151](../iterations/2026-12-02-151-ui-style-and-copy/README.md)，不把自动回归当用户观感接受。

## C149 快捷方式环境变量目标

`--software-location-tests`当前50项。新例在自有夹具里创建真实WScript快捷方式，确认原始目标包含独有进程变量；旧生产实际Discover拒绝，修后解析到同一EXE/根，随后清空变量仍拒绝无效目标。finally恢复变量并逐项删除四个文件及目录，不运行目标EXE。双Release零警告，最终专项退出0；入口解析不依赖DPI，不重复UI两档。准确命令与旧失败证据见[C149](../iterations/2026-12-02-149-shortcut-environment-target/README.md)。

## C146 空分类的可访问描述

`--software-data-review-dialog-tests`及`--dpi-96`当前各28项：切到无命中分类时，可见依据和`AccessibleDescription`同时为空；切回有命中分类时，两者均为当前行依据。旧生产新增第12项失败，修后一行同步清空即可通过。仅内存树与Shown控件，不启动读屏软件，不把属性断言当作读屏播报验收。应用与测试Release零警告，未改绘制/主窗，不重复完整UI或模型测试。

## C144–C145 恢复关联与公共目录边界

`--software-recovery-association-tests`及追加`--dpi-96`在同一主窗顺序执行真实自建入口发现与受控扫描结果发布。完整结果→部分结果由生产`ScanFolder`自然创建恢复记录，再通过恢复按钮验证：移除重添、异EXE同根仍未扫描；持续有效关联正常恢复两种大小；显式新扫描才重新取得摘要和用途资格；旧查询/口径与夹具文件保留。每档12项，旧生产在第4项失败，修后通过。不模拟磁盘故障，也不反射构造恢复记录。

`--software-location-tests`当前46项，新增公共桌面、公共文档的已知根拒绝和专用子目录接受。只查询Windows配置的路径字符串，分类使用合成资格函数，不创建或枚举公共目录；缺失配置路径明确失败，不能静默跳过。旧生产在公共桌面根断言失败。

C144/C145合并构建和回归：应用、测试Release均零警告零错误；移除20、用途主窗34、导航34、多位置22项各两档通过；完整UI144/96 DPI退出0，总耗时17.395/15.027秒（不是帧率或响应时延）。各组只运行一次修正后的最终代码。详见[C144](../iterations/2026-12-02-144-software-recovery-association/README.md)和[C145](../iterations/2026-12-02-145-common-location-roots/README.md)。

## C143 软件解除关联与窗口关闭

仅测试变更，构建测试项目后执行以下两档；不重复构建未修改的产品或完整UI：

```powershell
dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-discovery-navigation-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-discovery-navigation-tests --dpi-96
```

当前专项每档34项。原29项含关闭后成功晚到，新增5项覆盖补充位置移除发现仍在等待时关闭、IOException晚到：原软件/补充关联不变，不重建销毁面板子控件，不弹迟到错误，异步任务正常结束并释放忙态。独立宿主保持STA消息泵，受控来源在finally释放；不等同于中断真实COM/I/O。构建零警告零错误、两档通过、夹具清理。产品门禁已有正确实现，因此未改生产。见[C143证据](../iterations/2026-12-02-143-software-removal-close/README.md)。

## C140 扫描关闭后的界面发布

构建应用与测试项目 Release 后执行：

```powershell
dotnet build DiskAtlas.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --scan-closing-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --scan-closing-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-mainform-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-mainform-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-regression
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-regression --dpi-96
```

关闭专项两档各33项，使用自建夹具及受控 `ScanRunner`，主窗关闭后由独立宿主继续泵消息。覆盖关闭后的取消、I/O失败及成功结果到达；在工作完成前后分别投递真实 `Progress.Report`，等待宿主消息哨兵后检查状态，不能只检查报告调用已经返回。核对已释放软件面板不再写完成状态或重建图块、不发布扫描树与数字摘要、原任务正常结束、取消源释放、会话引用清空及预览计时器停止；保留未关闭主窗正常取消的正例。

旧代码实际在第4项 `closed-cancel_ClosedPanelDoesNotReceiveCompletionState` 失败，工作线程退出且夹具已清理。修复只将取消与已知I/O错误的面板记录移入各自现有存活UI块，并将这两块及 `finally` 的UI条件统一为 `!IsDisposed && !Disposing`；未新增吞异常、计时器回退或扫描算法变化。用途主窗两档各34项、完整UI两档退出码0，耗时21.014/18.812秒；耗时不代表帧率或交互延迟。正常开发版另有自建小目录实际成功扫描观察，关闭竞争时序的证据来自受控专项，见[C140记录](../iterations/2026-12-02-140-scan-close-publication/README.md)。

## C139 软件补充位置解除关联

构建应用与测试项目 Release 后执行：

```powershell
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-removal-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-removal-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-ui-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-ui-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-discovery-navigation-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-discovery-navigation-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-mainform-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-mainform-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-regression
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-regression --dpi-96
```

移除专项两档各20项，使用自建EXE/目录、生产发现与实际单根扫描，受控完成点覆盖识别期间返回后的迟到结果；检查解除已扫描、失效及重叠补充位置、16项名额恢复、重新添加、原入口拒绝、原文件及扫描树/查询保留，以及自动来源可能重新出现。解除关系不删除文件、不重新扫描目录树。重添位置显示“未扫描”时，不能仅凭主窗保留的同路径旧树启用用途分析；主动重新扫描后才恢复资格。

概览专项两档各44项，补允许名单规范化、右键只选择、左键仍扫描、失效补充项可解除、忙态禁用、清空权限与菜单释放。列表鼠标事件改用`CellMouseClick`区分左右键；反射调用需明确`DataGridViewCellMouseEventArgs`参数类型，不能使用存在重载歧义的名称查找。控件事件测试不冒充外部键盘菜单操作。

导航专项两档各29项、用途主窗各34项通过。导航中的“成功切到另一EXE后再切回”须核对概览恢复、旧树/查询保留，但摘要为“—／未扫描”、用途入口禁用且上下文为空；仅丢弃迟到发现、从未切走原软件时，原有效摘要仍可分析。完整UI两档退出码0，总耗时18.958/17.170秒，不是帧率或交互延迟测量。自建数据的真实系统选择框、右键菜单与文件保留另有实际窗口观察，见[C139证据](../iterations/2026-12-02-139-software-location-removal/README.md)。

## C138 同软件重选与补充位置归属

构建测试项目 Release 后运行：

```powershell
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-reselection-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-reselection-tests --dpi-96
```

使用自建 EXE、真实快捷方式和实际单根扫描，直接调用系统选择框接受路径后的同一入口。检查重选同 EXE／快捷方式保留手动目录及有效摘要、选择本身不扫描、不同 EXE 不继承目录，以及失效位置重新分类。旧版用与原选择框相同的空补充参数取得失败证据，最终测试不保留旧入口兼容分支。

涉及发现参数或异步发布时，同时运行 `--software-location-tests`、`--software-discovery-navigation-tests` 两档（该项包含已关闭与晚到结果）、`--software-multilocation-live-tests` 两档和完整 `--ui-regression` 两档。自建目录验证不等于个人软件归属或 Windows 10 验收；不执行所选 EXE、写剪贴板或扫描个人数据。[C138证据](../iterations/2026-12-02-138-software-reselection/README.md)

## C137 目录拖入验证

构建测试项目后运行：

```powershell
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --folder-drop-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --folder-drop-tests --dpi-96
```

每档34项，使用自建目录和主窗的实际DragEnter/DragDrop事件处理器。覆盖扫描/位置识别忙、来源允许效果、Effect清理、多项/文件/缺失/无数据、Enter后目录删除或替换，以及拒绝时软件/补充位置/旧树/视图/查询/口径不变。合法Unicode目录调用真实DiskScanner核统计；取消使用受控扫描等待，不靠延时碰运气。所有来源结束后清理夹具，不触剪贴板，也不访问个人目录。

改拖入接受条件时加跑`--software-entry-mainform-tests`及完整`--ui-regression`两档。受控事件断言不替代Windows OLE拖动的人工手感；不能将来源Copy反馈写成执行了文件复制。既有`--desktop-compatibility`还测系统剪贴板，本轮没有为目录事件改动执行其无关写入。[C137证据](../iterations/2026-12-02-137-folder-drop-validation/README.md)

## C136 软件位置识别忙状态

沿用测试DLL入口`--software-discovery-navigation-tests`及`--software-discovery-navigation-tests --dpi-96`，当前每档29项。C135的16项继续保留，新增忙态命令矩阵、列表切换与重建后不误启用、只切忙态不重建行/图块、列表仍可选中而不发扫描、返回后原视图可浏览、控件和文字恢复，以及首次无扫描结果时刷新保持禁用。

先用旧代码取得第3项失败，再修正控件状态；识别由受控TCS完成，目录扫描仍用自建真实目录。修改概览命令状态时加跑`--software-overview-ui-tests`、`--software-entry-mainform-tests`和`--ui-regression`两档；C136各为32、15项及完整UI通过。源码未改背景或绘制路径，不据这些结果宣称取消了STA读取或已验个人软件归属。[C136证据](../iterations/2026-12-02-136-software-discovery-busy/README.md)

## C135 软件位置识别的导航隔离

构建应用与测试项目 Release 后执行：

```powershell
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-discovery-navigation-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-discovery-navigation-tests --dpi-96
```

C135当轮每档16项，当前入口已扩展为上方C136的29项。测试使用自建EXE和目录，扫描走原扫描器；只有位置识别任务由可控完成点替换，避免依赖真实I/O延时。旧代码在第4项复现“返回文件夹后迟到结果重新打开概览”；修正后核成功/已知错误丢弃、原软件与补充位置不被改写、目录/视图/搜索保留、忙状态释放、重试成功、最多一个识别在途及Disposed后无回写。所有可控来源结束后清理夹具，不读取个人安装目录。

修改识别发布或返回路径时，加跑`--software-entry-mainform-tests`两档与完整`--ui-regression`两档；不把受控完成点当作真实磁盘或COM取消证据。原STA查询、错误种类及正常错误提示不变，返回仅让在途结果失效。[C135证据](../iterations/2026-12-02-135-software-discovery-navigation/README.md)

## C131 单位置用途分析候选

先构建应用与测试项目 Release，再运行以下专项。均只使用内存数据或自建目录，不扫描个人软件目录。

```powershell
dotnet build DiskAtlas.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-session-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-dialog-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-dialog-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-mainform-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-mainform-tests --dpi-96
```

模型41项、会话26项；对话框两档各26项、主窗两档各34项。检查真实单根扫描与浏览/详情接线、取消和旧结果发布、恢复摘要、聚合剩余范围、模态借图生命周期、裁切及纯黑背景可读性。自动窗体检查不能替代用户观感。改背景公共适配时另运行 `--background-pixel-mapping-tests` 和完整 UI 两档；C131最终8例252800像素零差异、完整 UI 两档退出码0。默认路径/背景存储两档分别83项/7组通过，未修改 DIB 合成策略。[本轮证据](../iterations/2026-12-02-131-software-review-integration/README.md)

使用[候选入口](software-data-review.md)体验。没有真实规则时保留未知；不能把预览的合成分类当成已经识别 UU 缓存。

## C127 软件用途规则的纯合成候选

测试项目 Release 构建后运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-tests`。C127时模型仅在 `tests/` 编译；C131已迁入唯一共享实现，测试仍输入内存树与合成身份，不做目录发现、文件 I/O 或缓存清理。41项检查覆盖身份/位置/扫描根绑定、精确路径、同类父子合并、异类冲突换序、规则ID矛盾、硬链接原口径、未知与部分数字守恒、取消、引用/代际/规则集版本失效，以及64/65输入预算和一万节点宽树。未知剩余不重复包含显式未知Finding；规则处理完成不代表用途全部已知。[C127证据](../iterations/2026-12-02-127-software-data-review-model/README.md)

同一测试项目构建后，`--software-data-review-preview` 打开独立合成预览，`--software-data-review-preview-tests` 执行已显示窗体的12项控件检查：分类筛选、数字、来源/未知、无悬停及最小窗口。后者仅 `control_state_only=True`，不能替代真实视觉验收。C127最终新入口通过的是独立临时输出构建，已清理；C128的常规构建已更新默认 `tests/bin`，并在底部文字布局变化后通过12项检查。

桌面启动接口不能传参时，在测试项目构建后执行 `Copy-Item -LiteralPath tests/bin/Release/net10.0-windows/DiskAtlas.Tests.exe -Destination tests/bin/Release/net10.0-windows/AsukaLens.SoftwareDataPreview.exe`，直接打开复制的程序即可。它仍依赖同目录的测试DLL/运行时文件，仅是开发预览入口，不是便携发行包。[C128实际启动与文字检查](../iterations/2026-12-02-128-software-review-launcher/README.md)

## C118 完整 UI 宿主超时收尾

修改 `tests/UiRegression.cs` 的超时、取消或窗体生命周期时，先构建测试项目 Release，再运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ui-timeout-teardown-tests`。该入口在独立子进程中等待窗体显示后触发短预算，并让第一次关闭抛出合成异常；父进程只接受预算失败、关闭异常被记录、工作线程退出、自建夹具清理且没有未处理异常的结果。随后各运行一次 `--ui-regression` 和 `--ui-regression --dpi-96`，确认正常 90 秒预算与业务检查不变。合成关闭异常只验证测试宿主边界，不证明产品在所有 Windows 句柄竞态下都不会失败。[C118 记录](../iterations/2026-12-01-118-ui-timeout-teardown/README.md)

## C115 软件入口与逐位置分析

C126 的概览专项两档各32项，增加目录名与角色/路径读屏信息的检查。修改图块名称呈现时同时观察正常窗口，保持原两行结构与无悬停气泡。

C125 新入口 `--software-overview-keyboard-tests [--dpi-96]` 使用生产发现的自建六位置与真实最小主窗，验证 WinForms 的 Tab 次序、列表方向键选择及已聚焦进入按钮的空格处理，再运行正式扫描器核对只扫描第六根。它验证控件内键处理和实际结果，不冒充外部键盘输入实测；自建夹具结束清理。

C124 新入口：`dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-multilocation-live-tests`，另以 `--software-multilocation-live-tests --dpi-96` 独立运行。只在自建目录复制自身 EXE、创建有效快捷方式和硬链接；生产发现和正式扫描器实际读取两根目录，核对重新发现后的刷新摘要、同根去重、跨根独立计数及未重扫位置的“上次扫描”说明。两档各 22 项，夹具清理；不代表个人软件归属、跨卷或 Windows 10 已验。

C123 的 `--software-location-tests` 补重复入口、重复用户目录的规范化去重，并保留真正父子重叠候选；共 38 项。重复路径不得占据概览行或补充名额。

C122 的 `--software-location-tests` 增加同根同显示名但明确不同 EXE 的冲突，以及等价安装记录、缺图标、DLL/无效图标的保持行为；共 35 项。`--software-entry-mainform-tests` 增加发现软件期间 Ctrl+F5 不得排入下一次完整扫描的状态断言，两档各 15 项。修改发现或刷新 guard 时执行相应入口；正式系统文件框实际操作已在自建两文件目录走通，不能外推为个人已装软件归属正确。

C121 在 `--software-location-tests` 中增加自建损坏 `.lnk` 的生产 `Discover` 检查：文件不能解析为程序目标时，主窗错误文案应明确提示改选主程序 EXE 或重建快捷方式；既有可用快捷方式仍应解析。该入口共 30 项，夹具逐项清理，不启动目标程序。

C120 在 `--software-location-tests` 中同时调用生产 `Discover` 检查自定义下载根目录的拒绝与其下独立便携软件子目录的接受；测试只用自建空 EXE，结束逐项删除。输出总数包含纯合成断言和自建目录的生产入口调用，不代表个人下载目录已扫描。

C119 增加生产链验收入口：`dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-entry-live-flow-tests`，以及独立进程的 `--software-entry-live-flow-tests --dpi-96`。它只复制项目自己的测试 EXE 到一次性目录，依次调用正式 `DiscoverSoftware`、点击已纳入图块、用正式扫描器扫描该目录并返回概览；核对首次未扫描、实际文件数和两种大小、三视图可用及概览摘要。该入口不代替 Windows 文件选择对话框的人工操作，也不验证个人软件的安装归属。

位置发现和主窗接入先分别构建应用、测试项目，再运行：

```powershell
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-location-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-ui-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-overview-ui-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-entry-mainform-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-entry-mainform-tests --dpi-96
```

位置发现检查使用合成安装记录、自建空 EXE 与快捷方式，不启动目标程序或读取个人软件目录；核精确路径、安装线索、共享/重叠、广域根、重解析和拒绝纳入。概览检查“归属依据”与“未扫描／部分／失败”独立显示，不用固定图块面积暗示占用比例，不跨根相加实际占用。主窗检查从旧文件夹结果进入概览、F5 不误扫旧根、主动进入位置、取消后恢复旧结果，以及单位置两种大小。再按受影响范围跑 `--ui-regression`、`--stage-three-ui-tests`、`--workspace-layout-tests`、`--selection-linkage-tests` 两档，并观察真实常用/最小窗口；合成通过不等于个人已装软件或跨屏已验收。

完整 UI 回归包含多次实际自建目录扫描和窗口切换，总限时为 90 秒，单个条件等待仍限 8 秒。C115 首次运行撞到原 45 秒总限时，在长路径阶段超时且没有业务断言失败；当时超时后测试窗口异步收尾可能触发句柄异常，现由 C118 的独立检查覆盖。不能把超时或异常写成产品通过，也不据此提高产品性能结论。

## C107 自有目录普通扫描逐文件读取计量

测试项目 Release 构建后运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ordinary-native-timing`。入口只创建自身归属的一万文件平坦／100 目录夹具，用四次交替暖缓存样本量预枚举 `TryReadSnapshot`、相同打开参数的句柄打开/关闭代理、`DiskScanner(1)` 完整扫描。读取结果写入预分配数组，停表后核身份、两种大小、链接、修改时间、写入中状态；完整扫描也核相同指纹、跳过／未知及预取消。三段**范围重叠，不可相减**，也不能当作冷盘／个人目录结果。程序只输出聚合字段并安全删除本轮目录；失败时先检查唯一归属目录是否残留。修改该入口或原生读取时运行；不自动运行较重的主窗响应基准。[C105 初版记录](../iterations/2026-12-01-105-ordinary-native-timing/README.md) · [C107 修正记录](../iterations/2026-12-01-107-ordinary-native-stage-timing/README.md)

## C104 普通扫描收尾阶段的纯合成计量

测试项目 Release 构建后运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --ordinary-synthetic-finalization-timing`。入口在内存中预建一万／十万文件的平坦与 100 目录树，预热、换序各测四次，单列 `StorageMetrics.Calculate` 与同逻辑排序的墙钟和当前线程分配；检查硬链接、未知占用、两种大小、排序及预取消。它不读真实目录，不测枚举、句柄、VSS 或 UI。修改这段计量或生产汇总／排序时运行；测试镜像须跟随生产排序核对。[C104 记录](../iterations/2026-12-01-104-ordinary-finalization-synthetic/README.md)

## C101 接收后发布复核的纯合成计量

`DiskAtlas.Tests.exe --ntfs-synthetic-publication-timing` 在计时外建立一万／十万文件树，预热后换序各测四次 `NtfsPersonalTimingDriver.MeasureFast` 的发布复核；同时检查预取消、坏树拒绝与声明排除项的部分成功。改动该入口或协调器时运行此命令及 `--ntfs-personal-timing-tests`。输出的分配量属于**整次调用**，并非发布函数独占；不含 VSS、读盘、管道或 UI，不得拿它替代端到端快慢结论。结果与边界见 [C101 记录](../iterations/2026-12-01-101-ntfs-publication-synthetic/README.md)。

## C97 Native 补查同快照测试入口

修改 Native 补查祖先复用或本轮测试入口时，先运行测试项目的 `--ntfs-native-supplement-live-tests`、`--ntfs-native-supplement-ancestor-tests`、`--ntfs-personal-source-tests`、`--ntfs-snapshot-size-tests`、`--ntfs-namespace-ancestor-tests`、`--ntfs-reparse-policy-tests`，再运行 `pwsh -NoProfile -File tests/NtfsNativePairFixtureEvidence.Tests.ps1` 及既有 VHD 归属守卫 `pwsh -NoProfile -File tests/NtfsFixtureGuards.Tests.ps1 -Scale`，并构建测试与正式项目 Release。新合成专项覆盖同一请求的两路错配、别名去重、20,000／20,001 上限、取消、失败不可重试及提权 worker 的夹具拒绝；脚本白名单和清理守卫用纯合成输入检查，不创建卷。C97 本机结果为新合成 40,254 项、脚本证据 42 项、既有归属守卫 36 项，双项目构建零警告。[方案与实测边界](ntfs-native-supplement-live-plan.md)

真实入口 `--ntfs-native-supplement-live <manifest> <original-first|candidate-first> <report>` **只能在获当轮授权的自有隔离盘脚本中使用**。worker 在提权后重新核验夹具归属、卷 GUID、标记及根身份；每份快照只做一次 raw/index，最多 20,000 个唯一 Native 对象两路逐项比对，并严格核叶句柄打开＝释放＝唯一请求数。脚本 `Invoke-NtfsScale.ps1 -NativePair` 固定生成约十万合成文件、两份先后顺序相反的临时 VSS；任一报告不可信或快照清理不明就停止且保留镜像。每份沿用 1,048,576 入口、1 GiB＋2 MiB 原始页和 65,536 raw 请求上限。公开结果只留固定字段、计数与脱敏耗时；不得提交原始页、路径、文件清单或本机完整报告。**一轮隔离盘的正确性与 Native 分段时间不代表主窗口完整扫描收益。**

## C96 Native 补查测试专用来源适配器

`--ntfs-native-supplement-ancestor-tests` 继续用纯合成清单和回调，新增对测试入口实际使用的绑定辅助件检查：清单对象、来源代际、所选根和根身份逐项错配，路径拼写与遍历拒绝，以及来源关闭前失效和关闭后不再打开叶元信息。随后运行 `--ntfs-personal-source-tests`、`--ntfs-snapshot-size-tests`、`--ntfs-snapshot-namespace-tests`、`--ntfs-namespace-ancestor-tests`、`--ntfs-reparse-policy-tests`、`--ntfs-personal-timing-tests`，并构建正式程序和测试程序集。C96 本机结果分别为 10,096、52、46、84、94、36、71 项，两个 Release 构建零警告。

适配器只编入 `ASUKALENS_TEST_HOST`；正常版仍调用原 `LookupSize`。合成断言验证绑定与失效逻辑，**没有**调用真实 VSS、Windows ACL 或原生句柄。后续隔离盘的同快照结果及耗时必须另按当轮授权实测，不能由这些项代替。[范围](ntfs-native-supplement-ancestor-plan.md) · [C96 归档](../iterations/2026-12-01-96-ntfs-native-source-adapter/README.md)

## C95 Native 大小补查祖先复用纯合成候选

`--ntfs-native-supplement-ancestor-tests` 只使用合成目录、模拟属性回调及模拟叶元信息查询，不创建快照、打开真实文件或读取卷。检查原完整核验与候选的结果、两种大小、链接数和失败分类一致；共同祖先属性查询可下降，但每个唯一待补查对象的叶属性、模拟打开与权威元信息校验次数不得下降。覆盖八路并发首次未命中、0／1／8,192 容量、4 Mi UTF-16 字符预算、同名不同父目录、硬链接别名、来源代际和租约隔离、取消、关闭、ACL 拒绝、链接/类型变化、句柄身份或大小矛盾，以及失效与并发读取交错时证明锁不包围回调。合成检查不证明真实 Windows 权限、VSS 一致性、原生句柄释放或产品提速；真实隔离盘另定当轮范围。[候选边界](ntfs-native-supplement-ancestor-plan.md)

C95 本机结果为 10,084 项合成断言通过；一万叶、100 父目录下属性回调 30,000→10,200，叶模拟打开各 10,000。此输出故意不报告扫描耗时。[C95 归档](../iterations/2026-12-01-95-ntfs-native-ancestor-synthetic/README.md)

## C93 测试专用交付分段计时

改动分段计时、测试尾帧或六轮安全摘要时，构建应用和测试项目，运行 `--fast-scan-delivery-timing-tests`、`--ntfs-personal-timing-tests`、`--ntfs-product-timing-tests`、`--fast-scan-compact-preflight-tests`、bridge/coordinator/wire 检查，以及新旧六轮 PowerShell 报告测试。合成测试需拒绝缺失、重复、损坏或越界尾帧，并验证部分尾帧与未关闭管道可及时取消；代码检查内部超时不误报用户取消。真实夹具解析须拒绝任何已完成 F/C 样本的五段数据缺失，同时保留历史/合成报告读取；不得把无助手的注入样本写成真实清理耗时。正式软件与旧 FO/FOOF 入口不启用新尾帧；任何 VHD/VSS/raw 实测另定当轮范围。[计时口径](ntfs-product-timing.md#c93-测试专用交付阶段分段计时)

## C91 紧凑候选完整计时工具

更改测试专用 F/C 路由或六轮包装器时，构建应用及测试项目，运行 `--ntfs-personal-timing-tests`、`--ntfs-product-timing-tests`、`--fast-scan-compact-preflight-tests`、bridge/coordinator/wire 检查，以及 `tests/NtfsCompactProductTimingFixtureEvidence.Tests.ps1`、`tests/NtfsCompactProductTimingProgress.Tests.ps1` 和旧 `tests/NtfsProductTimingFixtureEvidence.Tests.ps1`。合成和自建小目录不创建 VHD/VSS；真实测试盘、快照、raw 与提权须另按当轮批准范围运行。验证正式程序不含紧凑候选入口，结果指纹一致且错误/清理未知不追加轮次。详见[计时工具](ntfs-product-timing.md)。

## C89 合成接收端断开

`DiskAtlas.Tests.exe --ntfs-synthetic-compact-boundary-tests` 现在还核对十万文件发送途中接收端读到前缀后断开：子进程须以预期写入失败退出，不能输出完成样本，父进程须释放私有管道和子进程。仍属于纯合成协议边界，不测真实 VSS、权限助手或磁盘。

## C88 紧凑候选中途边界与资源

`DiskAtlas.Tests.exe --ntfs-synthetic-compact-boundary-tests` 在第一条 Node 帧正文写入 32 字节后，分别注入 I/O 错误和取消，父端必须拒绝完整结果；另核对截断、预取消、错误参数、容量和子进程清理。旧 C83/C87 入口应仍能运行。两档各四样本的独立 worker 峰值工作集和写入期间进程 GC 计数只供合成资源趋势参考，包含启动及夹具；系统无法提供峰值时 C88 资源门不通过，不伪造零或影响旧入口。[边界与结果](ntfs-compact-boundary-checks.md)

## C87 紧凑预验跨进程合成对照

`DiskAtlas.Tests.exe --ntfs-synthetic-compact-streaming-timing` 在同程序子进程里显式选择旧 writer 与测试专用紧凑预验，按 ABBA／BAAB 一万／十万文件各四样本；父端共用原私有管道接收器。运行测试 `.exe`，另跑旧 `--ntfs-synthetic-streaming-timing` 核对入口不退化。成功样本核两种大小与完整树，负例覆盖清理未确认、取消终态、预取消、两种 writer 的截断、参数错误及输出容量；**没有**模拟写入中途取消。全部通过后才输出时间，首次成功 `Read` 返回不等于内核字节抵达。[范围与结果](ntfs-compact-streaming-comparison.md)

## C86 写入候选合成对照

`DiskAtlas.Tests.exe --ntfs-synthetic-batched-pipe-timing` 对旧直接写和测试专用 64 KiB 合并写做一万／十万文件各四样本换序比较，核对协议逐字节等价、跨进程完成、首字节、底层写次数、取消和断写截断。使用测试 `.exe`，不能用 DLL 代替同程序身份核验。该候选已因完整交付收益不稳定及小样本退化而不采纳。[设计和结果](ntfs-bounded-pipe-candidate-plan.md)

`DiskAtlas.Tests.exe --fast-scan-compact-preflight-timing` 在内存流上分开记录旧/候选发送前到首写、整体写入及当前线程分配量；每档四个样本，另用 `--fast-scan-compact-preflight-tests` 核对字节与负例。两者不是同一口径的产品端到端时间，任何实盘结论另验。[计时边界](ntfs-compact-preflight-plan.md#c86-补充的内存写入计时)

## C85 NTFS 写入前紧凑预验候选

`DiskAtlas.Tests.exe --fast-scan-compact-preflight-tests` 只用内存构造合成树，比较默认写入前校验与测试专用平面候选：一万／十万文件协议字节及解码，两种大小、硬链接、重解析边界、拒绝时零字节和预取消。修改 `FastScanWire` 时另跑 `--fast-scan-wire-tests`、`--fast-scan-bridge-tests`、`--fast-scan-coordinator-tests` 与 `--fast-scan-source-tests`；C83 流式入口用于核对默认写入仍正常。候选不进入正式程序，分配量下降不等于扫描提速。[范围及未完成的性能门槛](ntfs-compact-preflight-plan.md)

## C82/C83 NTFS 纯合成交付链计时

`DiskAtlas.Tests.exe --ntfs-synthetic-pipeline-timing`使用预编码的固定内存树，分开模拟清理、缓冲写入、同进程管道搬运和缓冲读取；`DiskAtlas.Tests.exe --ntfs-synthetic-streaming-timing`启动同一测试 apphost 的普通权限子进程，以现有私有管道并行写入/读取真实协议帧。两档均为一万、十万文件，每档三次。第二个入口必须运行测试 `.exe`，不可用 `dotnet <测试 DLL>` 代替其同程序身份核验。

两者都不访问卷、VHD、VSS 或个人文件。`--fast-scan-wire-tests`、`--fast-scan-bridge-tests` 是相关协议回归；涉及 C82/C83 代码时再运行这两项与对应入口。合成清理不等于真实快照删除；C82 的预编码搬运与 C83 的并发流式等待不是可直接比较的同一段；C83 写入/读取互相重叠且流调用时间含阻塞，均不可相加推算产品总耗时。细节见[顺序分段口径](ntfs-synthetic-pipeline-timing.md)及[跨进程流式口径](ntfs-synthetic-streaming-plan.md)。

## C79 助手分段与补查诊断

`--ntfs-scan-diagnostics-tests` 检查固定时钟、阶段缺失/重入、容量、组合计数、二进制往返及 JSON 字段；`--ntfs-scan-diagnostic-wire-tests` 检查显式 opt-in、完整结果前唯一报告、损坏/重复/截断/缺失及清理后失败；`--ntfs-supplement-diagnostics-tests` 使用内存 MFT 页核对驻留、已知零、硬链接、多原因、严格不支持、失败取消和并行结束后的计时边界。均不操作真实卷。

另保留 product/personal timing、source/index/size/namespace、wire/bridge/coordinator、VSS 合成和核心/advanced 回归。脚本的 `-Detailed` 运行前以 `tests/NtfsProductTimingFixtureEvidence.Tests.ps1` 核对信封、报告白名单和旧默认兼容，并保留管道/阶段提醒/夹具守卫检查。新入口的实际 VSS 与分段数据尚待实测，不能用合成通过替代。[口径与限制](ntfs-product-timing.md#c79-可选的助手内部诊断)

## C72 目录祖先复用同快照对照

`--ntfs-namespace-ancestor-comparison-tests` 校验目录结果比对与资源状态。`--ntfs-namespace-ancestor-driver-tests` 校验测试驱动的输入、协议和清理报告。实测入口 `DiskAtlas.Tests.exe --ntfs-namespace-ancestor-live` 通过标准输入接收本轮已获授权的目录，在一个临时快照上依次记录原核验和复用候选的枚举耗时。建立快照、比对和清理另计。结果摘要与具体耗时留在本机。 [实测计划](ntfs-namespace-ancestor-live-plan.md) · [验收记录](../iterations/2026-11-26-72-namespace-ancestor-live/README.md)

C73 的四轮入口为 `DiskAtlas.Tests.exe --ntfs-namespace-ancestor-balanced-live`，使用独立的 v2 报告。合成检查覆盖顺序、提前停止、租约、清理失败和两个协议版本的边界。每轮真实测试仍需确认当轮范围。[四轮实测记录](../iterations/2026-11-27-73-namespace-ancestor-order/README.md)

## C71 目录祖先验证复用候选

`--ntfs-namespace-ancestor-tests`纯内存94项，核对原路径/候选的完整目录遍历、祖先属性回调计数及不变的打开/身份/标签/分页；覆盖容量、父级/路径/身份反例、取消/失效、跨来源、错误和释放。实际私有Source工厂需显式`reuseValidatedAncestors: true`，默认仍原核验，不从合成backend推断VSS真实性。修改时另跑namespace/source/index/reparse/large-profile/size及受影响协调回退检查、核心和advanced；真实卷另确认当轮范围。见[候选说明](ntfs-namespace-ancestor-candidate.md)。

专项入口见本页的[通用回归](#构建与通用回归)、[界面专项](#界面与磁盘活动专项入口)以及[项目任务索引](../AGENTS.md#按任务读取的规则)。

## C90 主窗分隔条兼容检查

`--splitter-layout-tests` 与 `--splitter-layout-tests --dpi-96` 在独立可见测试窗中核对两面板初始尺寸、按比例缩放、鼠标拖动、键盘调整、横向布局、最小尺寸与关闭释放；不会读取目录或创建快照。修改主窗分隔控件时，还需跑两档 `--workspace-layout-tests`、`--split-panel-background-tests`、`--composition-tests --ui-regression` 和 `--ntfs-product-timing-tests`，并按受影响范围核对背景像素、缩放与 C57/C55 回退。完整 UI 通过不等于当前桌面会话的独立合成层专项通过；失败要分开记录。[原因与边界](winforms-splitcontainer-gdi.md)

## C68 完整主窗NTFS计时

`--ntfs-product-timing-tests`运行固定时间/白名单/容量/资源所有权与两次自有小目录真实MainForm检查，不访问raw/VSS。保留`--ntfs-personal-timing-tests`及bridge/coordinator/wire回归。实际`DiskAtlas.Tests.exe --ntfs-personal-timing-ui`必须使用测试apphost、stdin顺序/目录和当轮真实权限；旧无UI入口不混入同组。仅一对为诊断，不可比立即终止结论，无DWM、物理IO或独立人工UAC时间保证。使用与公开证据边界见[工具说明](ntfs-product-timing.md)。

## C67 大文件筛选与显示偏好

C114 补充交叉覆盖：`--stage-three-ui-tests [--dpi-96]` 现在还在最小窗口交替四次切换舒适／紧凑，核每行高度、滚动位置、选中项及壁纸缓存；显示设置应用后在最小窗口验证取消换根仍恢复旧筛选和显示偏好。`--large-file-row-tests [--dpi-96]` 在常用／最小窗口用内存长路径交替两种密度，核名称与路径双行、选中、底图及 compact 绘制。两项均不读个人目录；真实合成长路径扫描仍由 `--ui-regression` 覆盖。自动断言不等于跨屏或连续人工观感验收。[C114 记录](../iterations/2026-12-01-114-local-display-combinations/README.md)

`--stage-three-model-tests`检查全范围先筛选后top500、边界/取消/未知占用，以及有界配置、普通保存失败回退和图片不重写。`--stage-three-ui-tests [--dpi-96]`使用真实MainForm和隔离配置，核联动、过期查询、同根刷新/换根/取消、两行与字号、默认像素还原、显示预览取消/应用/失败及独立重启。仅使用合成树和自建临时文件，不访问个人卷。

`--scroll-frame-tests --display-variants [--dpi-96]`在C65合同上启用强度65%、类别分明及紧凑组合。默认组仍保留，变体测试因更多可见行和像素检查采用75秒工作线程上限；这不是帧时间或产品性能保证。两档完整UI、背景、根合成、像素映射、列表缓存、布局、联动、无悬停和指针/表面检查按受影响范围运行，真实连续观感另验。使用说明见[大文件与显示偏好](display-and-large-file-filters.md)。

## C65 整块滚动背景与提交顺序

`--scroll-frame-tests [--dpi-96]`在真实MainForm、自有纹理背景和合成列表中测试快速小幅/整屏往返拖动、延迟松手及缓慢正反滚轮；两档各92项。Scroll事件入口在事后Invalidate/Update之前读未受保护的可视区背景；旧版因此失败。修正版核对每次滚动都有真实原生重绘保护，输入返回前跨列背景及轨道稳定、父列表先画再发布子条，并核实际列表行位置而非只核bar.Value。即时与延迟偏好只注入测试对象，不改Windows设置。

这是离散原生像素和消息边界检查，受保护阶段以实际重绘保护及最终像素检查证明合同，不把中间采样0次说成连续DWM零差异。真实快速拖动/缓慢滚动仍需用户复审。改动共享入口时保留指针/表面、滚动/缓存、联动、布局及完整UI两档回归。详见[C65](../iterations/2026-11-22-65-scroll-frame-consistency/README.md)。

## C63 滚动条指针与几何检查

`--scrollbar-pointer-tests`及`--dpi-96`每档42项：原条捕获、横竖方向、RTL/有效范围/超16位、事件调整、箭头重复、取消/失捕获/释放，以及注入全拖动偏好的延迟松手边界；注入只影响测试对象，不改系统设置。`--scrollbar-surface-tests`两档各34项，独立核对程序改变位置、筛选改变长度、主题轨道、缓冲容量及隐藏/关闭释放。修改此链路还需受影响的C57滚动、列表缓存、联动、布局和完整UI检查。

`--scrollbar-tracking-preview [--dpi-96]`仅打开自有合成列表，后台在其原滚动条捕获期间做有界GDI取点（最多30,000轮、间隔5ms），只输出固定计数。用保持stdin的会话输入`close`正常关闭；它不是录屏，样本不足不能作帧率、发生概率或DWM无闪动证明。实际正常版体验和用户反馈仍单独记录。详见[本轮证据](../iterations/2026-11-22-63-scrollbar-tracking/README.md)。

## 第二阶段选择联动

构建测试项目后运行 `--selection-linkage-tests`，另用独立进程追加 `--dpi-96`；专项自行构造C57主窗，勿在前面添加 `--composition-tests`。只用合成结果树和自有窗口，覆盖同名/硬链接路径身份、内部图块/父归属、就近/跨页定位、查询交接与过期导航、未知/共享/聚合详情、长名称与两种大小保留位置、详情DPI和定时器释放。

另运行普通/C57的两档 `--ui-regression`，按改动核对 `--treemap-state-tests`、`--wallpaper-scroll-tests`、`--wallpaper-grid-cache-tests`、布局及双行列表/无悬停策略。真实窗口观察常用/最小尺寸及“选中→定位→核对详情”闭环；合成检查不代表个人卷统计、连续帧或跨屏验收。边界见[联动说明](selection-linkage.md)。

从项目根目录运行。普通迭代按 [AGENTS.md](../AGENTS.md) 选择相关检查；不要把全部性能基准作为每次提交的前置条件。PERF-001 已按用户要求延期到初版后，本页保留方法，不代表应立即追测。

```powershell
dotnet build tests/DiskAtlas.Tests.csproj --configuration Release -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll
```

主窗检查用 `--ui-regression`，另在独立进程追加 `--dpi-96`；结果范围、三类不完整快照与基本键盘操作见[界面验收](../iterations/2026-11-07-12-result-information/README.md)。诊断专项使用 `--diagnostics-tests`、`--diagnostics-ui` 和后者的 `--dpi-96`；背景专项使用 `--background-tests` 及 `--dpi-96`，异常白名单使用 `--error-report-tests`。需要正常的可交互 Windows 桌面。

## 当前默认绘制检查

`--background-pixel-mapping-tests`独立核对已裁切背景缓存到96/120/144/192 DPI目标的像素映射，8例252800像素零容差；同时记录API的物理尺寸对照，防止高DPI重复放大。该检查不读取用户图片或配置。

`--desktop-rendering-tests`核对普通启动和显式开发入口；`--desktop-default-tests`及`--dpi-96`用与Program相同的选择规则验证普通标题、真实合成目录扫描、背景切换和故障退回C55。C110 起正式 `MainForm` 的常规根目标使用托管绘制，子控件仍可原生复制。C111 的 `CoverRoot` 复用已合成根帧；C112 在该方法自有的 `GetDCEx` 目标上先直接复制 DIB，失败则托管绘制缓存帧，帧缺失再重画壁纸。两档 `--dib-integration-tests` 检查实际直接复制与强制回退。改动根覆盖时，用同构建的 `--resize-pipeline-probe before|after --c57 --maximize --pixels` 分别在 144/96 DPI 对照完整最大化／还原的同步时间、初次补画后黑点、C57 发布与峰值；`before` 仅关闭根 DC 直拷，不能拿 C55/C57 模式对照冒充前后。当前没有跳过同尺寸消息的覆盖。`--composition-backdrop-tests`检查合成源、句柄代际和关闭资源；完整 UI 用`--composition-tests --ui-regression`及`--dpi-96`。主窗测试构造保留旧参照，不把全部像素比较的两侧偷偷切为同一路径。独立 `Form` 的资源断言已有波动，应保留失败事实，不直接归因于 `MainForm` 根回退。

## 文档预览

`--stage-one-preview b --readme`打开当前真实MainForm，以隔离配置扫描自建文件并显示公开路径别名。使用当前默认绘制，标题为AsukaLens。通过桌面窗口截图导出`docs/images/overview.jpg`，核对无外部覆盖、个人路径或私人数据后用于README；不录屏。交互式预览保留stdin时输入`close`安全关闭并清理自有夹具，也可正常关闭窗口。

旧`--readme-preview`是96DPI的内存合成绘图工具，仍可用于参考，不能冒充当前系统标题栏或真实桌面截图。`--result-info-preview`是手动状态入口。仅改文档不重复完整功能回归。

## NTFS 特殊流原型

留样检查使用 `--ntfs-record-evidence-tests`；固定矩阵合成检查使用 `--ntfs-kernel-matrix-tests`，JSON与摘要白名单使用 `pwsh -NoProfile -File tests/NtfsKernelMatrixEvidence.Tests.ps1`。`--ntfs-record-replay <session-directory>` 严格校验自有会话结构、大小和哈希后重放，不打开原始卷；CLI只输出计数。匹配原失败码意味着重现失败，不能视为解码成功。schema2绑定IOCTL外层返回引用/长度和当时已核对的Native上下文，严格兼容schema1；离线只能核对保存内容自洽，不能重证过去的活跃卷稳定性。

真实矩阵使用已授权隔离脚本的 `-KernelDiagnostics`，固定21对象×Initial/Reopened/Flushed三个时点。`status=collected` 只表示正常完成收集，`all_decoded=false`仍表示存在严格失败。摘要与重复JSON字段检查在转换前执行；运行/停止/卸载/清理失败不保留成功矩阵。首次矩阵和最终矩阵、实际失败重放见[本轮记录](../iterations/2026-11-12-13-kernel-matrix/README.md)。不测试个人磁盘，原始记录不进入仓库。

原型只编入测试程序，不进入软件扫描后端。`--ntfs-special-lease-tests` 使用自有临时 NTFS 文件和合成观察，检查压缩/稀疏默认流、身份/属性/格式、已有写者/删除者拒绝及释放；`--ntfs-special-lookup-tests` 检查批次边界、未知与合法零、来源和取消。摘要白名单运行 `pwsh -NoProfile -File tests/NtfsSpecialEvidence.Tests.ps1` 与 `pwsh -NoProfile -File tests/NtfsSpecialCostEvidence.Tests.ps1`，均无磁盘操作。

仍需运行共享路径的 `--ntfs-prototype-tests`、`--ntfs-resident-lease-tests` 及夹具守卫。VHD 操作另需本轮范围授权，入口及失败清理见[隔离盘说明](../scripts/ntfs-prototype/README.md)。本轮严格解码拒绝的复杂记录不能因短名子集通过而视为已修复；实际摘要、覆盖与成本边界见[迭代证据](../iterations/2026-11-12-09-special-lookup/README.md)。成本只观察四个预热对象，参考的单快照与补查的双快照保证不同；不包含整卷读取、建树、UI 或资源峰值。

## 既有检查与边界


测试入口会输出实际 .NET、WinForms 和进程架构；背景重启检查同时核对子进程版本。框架迁移另运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --desktop-compatibility`，使用合成目录检查生产拖放处理和复制路径；它会把测试路径写入系统剪贴板并在检查后清除，不读取原剪贴板内容。

`tests` 为无需测试框架依赖的断言程序，38 项检查覆盖扫描、隐藏文件、根目录消失、取消、140 层目录、联接循环及扫描期间链接替换、查询与排序、精确类型筛选、分页和极端图块边界；检查并行 / 串行结果逐项一致、修改时间、并发取消、错误传播及跳过统计；还检查文件存储、无分配路径比较、完成前预览、快照隔离、并发预览查询和目录浏览。80 组随机矩形图检查面积比例、完整覆盖、边界和不重叠。10 万文件固定种子基准同时与参考算法核对结果，并输出内存分配和耗时。

另外 25 项功能检查覆盖硬链接去重、压缩 / 稀疏占用、未知占用、三种策略、日志解析与断档回退、保留时间戳的深层修改、目录移动 / 新增 / 替换、根目录外硬链接写入、持续打开的写句柄、刷新期间变更重放及取消隔离，以及跨目录让步计数、取消边界、无节拍模式、任务峰值、阶段估算和真实目录任务计数。构建测试项目后运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --advanced-tests`；两组共 63 项检查。`--ui-regression` 当前包含 14 组界面集成检查，其中一组直接使用正式扫描协调器，另覆盖进度终态与迟到回调、阶段切换、动效关闭、图块面积和命中稳定性以及尺寸变化。另检查头像透明度与缩放复用、局部重绘、静态缓存复用/失效/容量上限/释放及降级绘制一致性。

可选的合成图表绘制基准：`dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --treemap-benchmark after`。使用正常桌面环境，测量 12 个带嵌套内容的文件夹和 241 个平坦文件的悬停处理、离屏绘制耗时、托管分配和刷新范围。结果保存在 `artifacts/treemap-after.json`，已有报告需先归档再运行。它关闭动效，只测已预热的绘制成本，不等于实际鼠标到屏幕延迟或完整扫描性能。历史基线与方法见本次修正记录。

三种真实策略的可选诊断基准：构建测试项目后运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --policy-benchmark`。它创建并自动删除 15,200 个合成小文件，分别测量完整扫描和无日志的无变化刷新，预热后按平衡顺序每模式运行 6 次并逐项比对结果。汇总墙钟、进程 CPU、总托管分配与任务峰值；不测量实际前台应用响应或物理磁盘 I/O。结果保存在 `artifacts/policy-benchmark-results.json`；再次运行前应先归档并移除上一份同名结果，避免覆盖证据。

可选的真实主窗响应基准：在正常 Windows 桌面运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --response-benchmark`。使用 64,000 个合成小文件和隔离诊断配置，按平衡顺序测量扫描、首个预览观察、列表可用、搜索、取消、CPU、分配及采样工作集，并逐项比对完整结果。报告 `artifacts/scan-response-results.json` 已存在时拒绝覆盖；应先归档旧报告。定时器调度间隔不是帧率，采样工作集不是精确峰值，预热样本不代表整盘冷扫描。方法、基线和已确认的优化范围见[扫描性能方案](scan-performance-plan.md)。

高速文件并行边界检查：`dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --parallel-file-tests`。检查共享读取额度、取消回收、缓冲上限、原策略隔离、硬链接、读取失败和枚举后的文件替换，使用合成文件与受控故障。

大型混合目录基准：先运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --mixed-benchmark before`，修改后运行相同命令并把末尾改为 `after`。它创建并保留约 29.5 万个合成文件，在同一夹具上对自动/高速交替各测 6 次；两份报告位于 `artifacts/mixed-scan-*.json`，已有报告拒绝覆盖。完成对比并归档后，核对 `artifacts/mixed-scan-owned.txt` 所标识的本轮夹具再清理。计时不含 UI，结果一致性逐项核对。

用户明确指定目录时可运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --folder-benchmark "D:\ScanDemo"`。真实主窗按自动/高速/高速/自动做四次只读完整扫描，报告留在系统临时目录的独立 `AsukaLens-scan-comparison-*` 文件夹中，不写入项目。没有额外预热或清空缓存；目录内容变化会标记为不同快照，不宣称等工作量。报告和运行诊断包含实际统计，仅供本机核查，不提交或发布。 若逐项指纹不一致，可在路径前加 `--pair` 做一次自动/高速的针对性诊断，仅输出差异计数；它额外保留逐项快照，计时不作性能结论。比较工具自检使用 `--folder-comparison-tests`。

另有 16 项日志边界检查：构建后运行 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --journal-tests`，覆盖只读请求 V1/V0 协商、V2/V3 记录、128 位身份、截断/重建/回退游标、卷不一致、未知格式、读取上限、取消及保守回退；三组共 79 项检查。界面集成另验证最近完成扫描的详情窗口与实际刷新方式。真实卷日志不可读时，模拟协议检查不能证明真实卷日志读取成功。

增量刷新只在本次运行保留的完整快照上进行，关闭后不保存缓存，重启后的第一次扫描为完整扫描。界面区分“日志增量”“元信息核验”“完整扫描”。元信息核验模式仍走访所有目录和文件元信息，主要复用树节点内容及已核实的存储信息，不能保证像日志模式一样显著减少磁盘访问。日志丢失连续性、格式无效、记录超限、旧快照不完整或身份异常时采用保守回退。详情提供核验目录/文件、重扫目录、复用文件、处理日志记录、原因和系统错误码，以及准备/读取整理耗时。Ctrl+F5 或重新扫描按钮的右键菜单可强制完整扫描。

可选刷新对比：`dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --refresh-benchmark`。同一组 2,400 文件、61 目录，预热后按轮换和反向顺序各运行 8 次，逐项比对完整扫描、无日志核验、模拟连续日志与本机实际路径。结果保存在 `artifacts/refresh-benchmark.json`，再次运行前先归档原报告。它测量墙钟、进程 CPU 和总托管分配，不测物理 I/O 或整盘冷启动；模拟日志仅验证复用工作量，不能当作本机实测加速。没有更改系统权限、日志设置或创建驻留服务。

可选的真实文件系统扫描基准（会创建并自动删除 72,000 个小文件，耗时较长）：

```powershell
dotnet run --project tests/DiskAtlas.Tests.csproj --configuration Release -p:TargetPlatformDisplayName=Windows -- --scan-benchmark
```

分别测量多目录和单层目录，预热后交替运行 9 次并报告中位数，包含扫描、汇总及排序；核对每次的文件数、目录数、字节总数与跳过数。如果项目根目录保留 `空间透镜-1.2.0-Windows.zip`，会直接从中加载旧版扫描器作为参考；否则比较新版串行和 8 路并行。注意 1.4 版额外逐文件读取实际分配大小、身份和硬链接数，旧版没有这部分工作，不能据此作同功能的速度比较。1.3 版历史基准见审查记录。

另外提供两个可选检查：

```powershell
# 20 万文件的历史模型内存对比；未提供 1.2 基准包时明确跳过
dotnet run --project tests/DiskAtlas.Tests.csproj --configuration Release -p:TargetPlatformDisplayName=Windows -- --memory-benchmark

# 在软件自身的 WinForms 窗口中测试预览、导航、取消恢复和最终切换
dotnet run --project tests/DiskAtlas.Tests.csproj --configuration Release -p:TargetPlatformDisplayName=Windows -- --ui-regression
```

旧版压缩包不随当前项目保留；历史内存对比在缺少可选的 1.2 基准包时明确跳过，扫描基准仍可比较当前版本的串行与并行。内存基准的目录前缀包含 90 个填充字符，以观察重复路径的成本；不包含 1.4 新增的存储信息记录，不等同于实际进程峰值内存。1.3 版减少约 72% 的数字是历史结果。界面集成测试使用真实小文件和可控等待点，不把人为等待计入性能结果。

三轮审查的发现、修改、实测证据与验证范围见 [优化审查记录.md](../优化审查记录.md)。

## 存储属性提示对照

`--storage-attribute-observe` 在自己的随机临时 NTFS 目录创建普通、压缩、稀疏和带稀疏命名流的 7 类文件，比较真实属性与四种外部属性提示。仅输出受控类别、大小、身份是否相同等信息，不打印路径或文件身份。观察模式退出 0 只表示观察完成；`--storage-attribute-tests` 才将差异视为失败，能力覆盖不足返回明确跳过。夹具逻辑长度约 28 MiB，关闭所有句柄并核验归属后清理。

该检查没有在当前主机复现大小差异；句柄属性作为分支依据的改动是防御性处理。它不验证其他文件系统、驱动、真实并发属性切换或全卷快照。

## 磁盘活动面板

先构建测试项目，再运行下列入口。合成检查不读取真实计数器或个人目录；主窗检查使用内存扫描树和假的采样源，背景与诊断不读个人配置。

```powershell
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --disk-activity-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --disk-activity-panel-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --disk-activity-panel-tests --dpi-96
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --disk-activity-mainform-tests
dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --disk-activity-mainform-tests --dpi-96
```

覆盖 PDH 字段/单位/缓冲边界、映射拒绝、单后台循环、过期回调、等待/断档/延迟、时钟回退、最小布局、磁盘选择、折叠/最小化、模拟设备与电源通知，以及关闭后的回调与释放。模拟通知不等于真实热插拔或休眠通过。改动主窗还需原有 `--ui-regression` 两种 DPI 及实际观察。

`--disk-activity-live` 只读检查当前工作目录的卷映射和间隔至少一秒的三个真实样本，不扫描文件、不输出路径/实例/设备名称。当前映射不支持会明确跳过，跳过不作通过。

可选 `--disk-activity-resource-probe` 以 off/on/on/off 四个独立进程观察后台监测器，预热 1.5 秒后测 5 秒 CPU 和结束工作集。CPU 为未除以逻辑核心数的单核百分比；OS 峰值工作集覆盖子进程整个生命周期，包含运行时与初始化。没有 UI 或扫描，不据此声称完整软件开销。

可选 `--disk-activity-scan-probe` 创建并清理自己的随机临时目录（30,000 个合成小文件、60 个目录及所有权标记），四个独立主窗进程比较同一夹具的 off/on/on/off 完整扫描与最终查询/绘制，核对两种大小及未知/失败计数。输出单份安全 JSON；`MonitoringDuringEveryOnScanObserved` 单独说明是否真的在每次开启扫描期间观察到采样。生命周期峰值仍不是扫描阶段专属峰值，预核验已访问目录，缓存/外部负载未控制，不能推导整盘性能或稳定差异。结果需由调用者先保留，不默认写报告或覆盖历史。

`--disk-activity-layout-preview artifacts/monitor-layout.png` 生成真实生产控件的合成布局图，拒绝覆盖、不会调用真实 PDH 或保存个人设置；该截图不作真实磁盘性能证据。功能及边界见[磁盘活动说明](disk-activity.md)。

需要目视最小窗口时，用 `--disk-activity-layout-preview --minimum artifacts/monitor-minimum.png`；同样拒绝覆盖，用后只保留必要证据，避免重复大图。

## 发布脚本与本机临时包

脚本边界：`pwsh -File tests/ReleaseScripts.Tests.ps1`。用户明确允许临时包后，按[发布说明](releasing.md)生成 `-LocalTest` 资产，再执行 `Test-Release.ps1` 和 `PackageAcceptance.ps1`。后者需要先构建测试项目，使用包内生产 DLL、包内运行时和隔离配置，不读取个人扫描数据；会验证专属测试安装身份并清理注册项与快捷方式。

`--package-smoke` 仅供上述脚本在可丢弃载荷副本中运行，不能直接在普通测试 DLL 目录下冒充包内运行验证。包级工具的本机日志含路径，不进入公开归档。干净系统验收和真实远程草稿验证单独记录，不因本机通过而勾选。

真正发行入口的本机人工流程另见[启动与数据隔离方法](releasing.md#直接发行-exe-的本机使用流程)及[验收记录](../iterations/2026-11-07-16-executable-workflow/README.md)。入口目录解析与隔离存储检查使用 `dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --app-data-location-tests`，共 12 项；覆盖默认兼容、中文目录、非法路径拒绝以及诊断/异常写入位置。该检查不启动发行 EXE，不能替代实际窗口验收。

上传控制流程可独立执行 `pwsh -File tests/DraftUpload.Tests.ps1`：实际生产脚本搭配本地 CLI 与包校验替身，检查目标、版本、草稿内容、断点续传、资产冲突、下载复核、错误传播和清理。无须构建应用、生成发行包或登录 GitHub；不把离线测试通过当成真实远程验收。

发布说明模板与必需内容检查使用 `pwsh -File tests/ReleaseNotes.Tests.ps1`，可传 `-Summary <新报告.json>` 保存汇总。检查中英文栏目、占位符、精确版本/运行时、六类下载校验链接和源码提交；不访问这些示例 URL，不创建资产。上传回归同时确认说明不完整时尚未调用 GitHub。

CLI 探针检查使用 `pwsh -File tests/GitHubAccess.Tests.ps1`，构造本地合成可执行工具验证状态区分、分页、原始输出隔离与备用工具哈希。`pwsh -File scripts/release/Test-GitHubAccess.ps1` 则会使用真实 CLI 只读检查实际登录和目标仓库，返回固定字段诊断对象，不创建资产；两者不要混淆。上传回归同时要求每次 CLI 调用关闭遥测且结束后恢复调用者环境。

离线验收工具检查使用 **64 位 Windows PowerShell 5.1**：`powershell.exe -NoProfile -File tests/OfflineAcceptance.Tests.ps1`，可用 `-Summary <新报告.json>` 保存白名单汇总。它在已有现代 .NET 的开发机验证真实环境探测，生成小型合成资产与 .NET Framework 子进程，检查校验、隔离、CLI、状态与清理；无需重新构建应用或生成发行包。目标机只需复制两个验收脚本，按[操作手册](offline-acceptance.md)执行。合成子进程不是 AsukaLens，不能据此填写真实发行入口或干净系统通过。

## 构建与通用回归

- 开发 SDK 由 `global.json` 固定到已验证的 .NET 10 feature band，允许补丁升级，不使用预览 SDK。运行需要 .NET 10 Windows Desktop Runtime；SDK 已包含它。
- 当前普通构建入口：`dotnet build DiskAtlas.csproj --configuration Release -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`。

- 先构建测试项目：`dotnet build tests/DiskAtlas.Tests.csproj --configuration Release -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`。测试 DLL 为 `tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll`，用 `dotnet` 运行，按下表选范围。

| 改动范围 | 必要检查 |
| --- | --- |
| 扫描、统计、缓存 | 测试 DLL 无参数核心检查、`--advanced-tests`，补本轮边界 |
| 日志增量、刷新策略 | 上述检查加 `--journal-tests`，真实路径与模拟场景分别记录 |
| 界面、背景、绘制 | 应用与测试构建、`--ui-regression`、`--ui-regression --dpi-96`，实际受影响流程与状态观察 |
| 背景存储、弹窗、启动恢复 | 另运行 `--background-tests` 与 `--background-tests --dpi-96`，使用隔离配置的独立进程恢复检查 |
| 异常报告与隐私 | `--error-report-tests`，检查字段白名单、失败提示、旧报告保留和临时文件清理 |
| 框架大版本 | 上述全部回归，加 `--desktop-compatibility` 的目录拖放/复制路径检查与实际窗口观察 |
| 性能 | 正确性回归加对应同条件基准，不无条件跑所有基准 |

- 合成目录与软件配置隔离测试，不默认扫描用户整盘或覆盖真实背景设置。缺权限/文件系统特性的跳过、程序断言、人工观察和性能实测分别记录。

- 当前开发启动入口为 `run.cmd` / `run.ps1`，先普通构建再启动；`run.ps1 -BuildOnly` 只构建。程序集构建标识用于辨认二进制，不是 Git 提交号或正式发布证明。
- 开发预览优先使用普通构建入口 `bin/Release/net10.0-windows/DiskAtlas.exe`；被运行中程序占用时使用明确标识的临时输出，记录路径与构建来源。收尾核查重复产物，不持续新增不明版本的 Preview 目录。

- 调整目录或构建方式时同步更新上述命令、项目引用、测试链接文件、资源路径及文档。不得写入本机绝对路径作为公共运行要求。

## 界面与磁盘活动专项入口

- 大文件筛选/显示偏好修改运行`--stage-three-model-tests`及`--stage-three-ui-tests`两档，保持先过滤全范围再top500、逻辑大小门槛、同根保留/换根重置/取消恢复、独立有界配置及显示取消/失败恢复。显示缓存/密度修改另用`--scroll-frame-tests --display-variants`两档核C65发布合同，并运行受影响UI/背景/根合成/缓存检查；实际观感不由离散像素断言代替。行为与保存限制见[使用说明](display-and-large-file-filters.md)。

- 表面、字体或尺寸修改可运行 `--visual-surface-tests` 及 `--dpi-96`：自有小目录真实扫描后用合成背景检查底板、合成对比和最小窗口排版；程序位图断言不替代实际桌面观察。`--stage-one-preview a|b [--minimum] [--dpi-96] [--expanded]` 为测试 apphost 的真实合成目录预览，隔离配置、显示路径使用公开别名，关闭后核归属清理；A/B 的磁盘活动使用明确标记的纯合成源，收起不采样。`baseline` 需预先保留的旧开发程序集，不支持展开，不以其名称当 Git 冻结证明。交互预览使用保持 stdin 的终端会话，精确 `close` 会先退自有弹窗再关主窗；EOF 不会自动关闭。工具细节见 [C29 记录](../iterations/2026-11-13-29-visual-polish/README.md)与[C30 比例修正](../iterations/2026-11-13-30-visual-proportions/README.md)。
- 图表/列表/详情联动修改运行 `--selection-linkage-tests` 及 `--dpi-96`（专项自行构造C57，不加composition前缀），核对象身份、内部文件/父归属、就近/跨页、查询交接、未知/共享及详情资源；另查受影响UI/滚动/柔光并实际观察。内嵌文件单击保留视角，主动“在列表中查看”才进入父目录；不靠同名或硬链接身份猜测路径，不增加悬停文字或动态说明行。见[联动说明](selection-linkage.md)。
- 布局/圆角裁切/原生移动重绘改动另运行 `--layout-transition-tests`、`--layout-presentation-tests`，分别加 `--dpi-96`。前者观测范围行、扫描切换/取消、partial/分页及祖先移动的自然消息顺序，后者验证合并、重入、暂停恢复与句柄生命周期；它们不代表真实屏幕像素无残影。`--layout-transition-preview [--dpi-96]` 使用自建合成目录与真实扫描器，第二次扫描起受控暂停；stdin命令 `scan`、`release`、`cancel`、`scope`、`clear-scope`、`minimum`、`common`、`close` 仅作用于自有窗口，暂停不作为性能证据。关闭后等待任务退出再核归属清理，不在观测前强制刷新以掩盖瞬态，实际动态效果仍需桌面观察与用户反馈。
- 原生列表滚动条指针、皮肤或几何修改运行`--scrollbar-pointer-tests`、`--scrollbar-surface-tests`及`--scroll-frame-tests`两档DPI，独立核对位置/长度更新及延迟松手、取消/失捕获/释放；补受影响UI、列表滚动与联动检查。静态或松手后画面不能代替拖动期间验收；`--scrollbar-tracking-preview`仅采样自有合成条，不把少量GDI样本当连续呈现证明。
- DIB根背景缓存修改另运行 `--root-composite-tests` 及 `--dpi-96`，核对完整像素、局部/带孔裁切、尺寸/图片/聚焦失效、预算和关闭后释放。`--resize-pipeline-probe off1|on1|on2|off2 [--dpi-96] [--slow] [--pixels]` 只扫描自建临时目录，输出至ignored artifacts并拒绝覆盖；固定12步、最多256条尺寸事件，阶段耗时可嵌套不可相加。性能与离散GDI取点分开测，均不能代表真实帧率或连续屏幕无闪黑；默认程序不启用该内存探针。方案见 [C53缩放排查](ui-resize-pipeline-plan.md)。
- 已按窗口像素准备的背景缓存必须显式按像素源/目标矩形发布，不能用按物理尺寸随DPI缩放的`DrawImageUnscaled`再次放大。修改此链路运行`--background-pixel-mapping-tests`：用独立像素参照覆盖96/120/144/192 DPI，不能只对比两条共享同一错误缩放的绘制路径。保留原焦点、Zoom及用户配置，不以改参数掩盖映射错误。
- 原生透明控件/布局后局部补画修改另运行 `--transparent-restore-tests`，分别加 `--dpi-96`、`--custom`（四组）；它在自然最大化/还原后先核真实控件及父空白区像素，再做明确标记的局部/父失效对照，不在取证前强刷。`--native-window-clip-tests` 两档验证普通HWND的简单/带孔裁切。两者需可交互桌面，只用自有窗口/合成背景、拒绝覆盖报告，不代替连续闪黑的人工验收。C54性能复验可在原管线探针增加 `--c54`，隔离输出至本轮目录。见[还原残留方案](ui-restore-background-plan.md)。
- 缩放中的缓存发布或分隔面板擦背景修改另运行 `--resize-composition-tests` 及 `--dpi-96`，在自然尺寸事务后核父面板可见像素、最终补画、重绘所有权及资源释放。C55管线探针使用 `--c55` 隔离输出，默认关闭的诊断仅记录固定表面类别、透明度及计数；两档根合成回归覆盖整数位移/带孔裁切，并保持非整数、比例和旋转变换回退。中间擦背景跳过次数、同步尺寸耗时及离散GDI取点均不能直接宣布连续闪黑消失。
- C56整窗重定向仅由显式`--opaque-redirect-candidate`或`AsukaLens.OpaqueDibCandidate.exe`启用；普通与旧DIB入口不启用。修改该模式运行`--opaque-redirect-tests`两档，核实际LWA_ALPHA=255、无色键/点击穿透、句柄代际/失败回退、原生交互及关闭资源；完整UI使用`--opaque-tests --dib-tests --ui-regression`两档，显式DIB专项可只加`--opaque-tests`保留其普通参考路径。管线`--c56`的off/on只比较重定向，双方均保留C55根缓存。系统额外窗口图像不算入应用128MiB预算，GDI存储像素、句柄稳定或后台检查通过均不等于真实屏幕无闪黑；Win10/跨屏等未验范围单列，不沿用旧发行包结论。

- 用户已批准普通启动默认采用C57背景合成及DIB，失败撤下合成对象并回退C55；C55独立版本保留。`DesktopRendering`统一启动选择，显式旧DIB/C56/C57入口保持对照语义，普通标题仅AsukaLens；`--legacy-rendering`为旧绘制诊断入口。修改默认选择运行`--desktop-rendering-tests`、`--desktop-default-tests`两档，修改合成路径另运行`--composition-backdrop-tests`、`--composition-mainform-tests`两档，并以`--composition-tests`前缀运行受影响UI/布局/背景检查。`--resize-pipeline-probe off1|on1|on2|off2 --c57`比较同构建C55与C57，输出独立ignored目录；GDI取点不包含合成层，Commit完成及后台断言不替代真实屏幕反馈。新默认已获本机用户通过，不因此外推Windows 10或真实跨屏均已验收，范围见[收尾方案](ui-stage-one-closeout-plan.md)。

- 磁盘活动修改运行 `--disk-activity-tests`（纯合成采样/映射和后台编排），面板运行 `--disk-activity-panel-tests`、`--disk-activity-mainform-tests` 并分别加 `--dpi-96`。真实只读采样用 `--disk-activity-live`，不打印实例、路径或设备名称。可选 `--disk-activity-resource-probe` 比较独立进程后台监测开启/关闭，不含 UI 和扫描；生命周期峰值工作集不代表单个测量窗口峰值。功能和未验收边界见 [磁盘活动说明](disk-activity.md)。
- 可选 `--disk-activity-scan-probe` 仅创建并清理自有 30,000 文件夹具，四个独立主窗进程按 off/on/on/off 比较扫描与最终 UI 查询；单独核对扫描期间的采样重叠，不把预热期间有样本当作扫描期间有样本。缓存与外部负载未控制，少量观测不作为普遍性能保证。

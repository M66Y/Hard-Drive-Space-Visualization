# C128：合成用途预览的桌面启动与依据显示

日期：2026-12-02。基线 `94507ef`。本轮是连续开发一小时的最后收尾任务，目标是让C127独立合成预览真正可看，不接正式软件，不改现有主窗。

## 完成标准与结果

1. 桌面接口能直接启动独立预览，不意外进入整个测试集：专用复制程序名 `AsukaLens.SoftwareDataPreview.exe` 的无参数分派已实际启动，窗口标题明确标注“合成预览”。
2. 真实画面中分类及依据可核对：桌面工具已读取截图和控件树，实际切换未知/缓存分类；未知保留“已知96 MB＋未知”，不伪造规则来源。实景发现第三行裁切后增加预览底部行高144→176并顶对齐文字，改后三行完整可见。
3. 构建与收尾可复现：测试项目常规Release零警告零错误，布局变化后12项已显示窗体检查通过；文档与记忆更新，未增加生产入口或发行物。

## 选定实现与证据

`sky.launch_app`只接受app标识/路径，不能传命令行参数。C127从后台启动的预览虽有窗口句柄，却未进入桌面清单；不继续重复启动，而是复用项目已有的“指定复制apphost名称→无参原型分派”。由桌面接口启动后，窗口已进入清单并可实际操作。这证明此入口解决本机自动化可访问性，不据此宣称其他启动方式本身一定有错。

精确构建：`dotnet build tests/DiskAtlas.Tests.csproj --configuration Release --no-restore --nologo -p:TargetPlatformDisplayName=Windows -p:NuGetAudit=false`。

改后检查：`dotnet tests/bin/Release/net10.0-windows/DiskAtlas.Tests.dll --software-data-review-preview-tests` → `PASS ... checks=12; control_state_only=True; pure_memory=True`。模型41项无逻辑变化，未重跑。普通软件未改源，不重复构建或扩大回归。

启动：在同目录复制 `DiskAtlas.Tests.exe` 为 `AsukaLens.SoftwareDataPreview.exe` 并打开；测试DLL/依赖必须仍在原目录。新增分派只接受该精确文件名及零参数，普通测试宿主默认行为保持。预览只读内存数据，没有扫描、删除、定位真实文件或联网动作。

关键文件为 `tests/Program.cs`、`tests/SoftwareDataReviewPreview.cs`，以及现状/测试/方案/记忆。当前预览和C126正常版有意保留供用户体验，复制apphost约159 KiB；前一批重复预览及临时独立测试输出已清理。原有用户规则、路线和日期备份不并入。

真实画面已由智能体观察，用户审美/产品接入尚未批准；产品身份、真实缓存位置映射、正式位置分析接线仍未实现。下一步先按现有预览收集体验，再接主动扫描单位置与分析结果；不把合成规则当真实软件识别。

补丁基线 `94507ef`，SHA-256 `4AB240D0DA640BD10A05151A37A2F679B090C8B3292E7E59EEB78025342EE50E`，只含本轮改动，不含本页及补丁本身。反向应用、暂存空白、隐私路径检查通过；独立只读审查未发现入口范围或说明冲突。不打包、创建标签或Release。

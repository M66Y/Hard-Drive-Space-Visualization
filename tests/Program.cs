using DiskAtlas;
using System.Drawing;

if (args.Length is 1 or 2 && args[0] == "--scan-closing-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return ScanClosingTests.Run(args.Contains("--dpi-96"));

if (args.Length == 1 && args[0] == "--software-location-tests")
    return SoftwareLocationDiscoveryTests.Run();
if (args.Length == 1 && args[0] == "--software-data-review-tests")
    return SoftwareDataReviewCandidateTests.Run();
if (args.Length == 1 && args[0] == "--software-data-review-session-tests")
    return SoftwareDataReviewSessionTests.Run();
if (args.Length is 1 or 2 && args[0] == "--software-data-review-dialog-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareDataReviewDialogTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-data-review-mainform-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareDataReviewMainFormTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-discovery-navigation-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareDiscoveryNavigationTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--folder-drop-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return FolderDropMainFormTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-reselection-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareReselectionTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-location-removal-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareLocationRemovalTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-recovery-association-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareRecoveryAssociationTests.Run(args.Contains("--dpi-96"));
if (args.Length == 1 && args[0] == "--software-data-review-preview")
    return SoftwareDataReviewPreview.Run();
if (args.Length == 1 && args[0] == "--software-data-review-preview-tests")
    return SoftwareDataReviewPreview.RunTests();
if (args.Length is 1 or 2 && args[0] == "--software-entry-mainform-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareEntryMainFormTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-entry-live-flow-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareEntryLiveFlowTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-multilocation-live-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareMultiLocationLiveTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-overview-ui-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareOverviewPanelTests.Run(args.Contains("--dpi-96"));
if (args.Length is 1 or 2 && args[0] == "--software-overview-keyboard-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SoftwareOverviewKeyboardTests.Run(args.Contains("--dpi-96"));

if(args.Length is 1 or 2 && args[0]=="--splitter-layout-tests")
    return SplitterLayoutTests.Run(args.Contains("--dpi-96"));

if(args.Contains("--stage-three-model-tests")) return StageThreeModelTests.Run();
if(args.Contains("--stage-three-ui-tests")) return StageThreeUiTests.Run(args.Contains("--dpi-96"));
if(args.Contains("--scroll-frame-tests")) return ScrollFrameConsistencyTests.Run(args.Contains("--dpi-96"), args.Contains("--display-variants"));
if(args.Contains("--scrollbar-tracking-preview")) return ScrollbarTrackingPreview.Run(args.Contains("--dpi-96"));
if(args.Contains("--scrollbar-pointer-tests")) return ScrollbarPointerTests.Run(args.Contains("--dpi-96"));

if(args.Contains("--selection-linkage-tests")) return SelectionLinkageTests.Run(args.Contains("--dpi-96"));

if(args.Length==1 && args[0]=="--background-pixel-mapping-tests")return BackgroundPixelMappingTests.Run();

if(args.Length==1 && args[0]=="--desktop-rendering-tests")return DesktopRenderingTests.Run();
if(args.Length is 1 or 2 && args[0]=="--desktop-default-tests")
{
    if(args.Length==2 && args[1] is not ("--dpi-96" or "--panel-disabled"))
    { Console.Error.WriteLine("Unknown desktop default test option."); return 2; }
    return CompositionMainFormTests.Run(args.Contains("--dpi-96"),true,args.Contains("--panel-disabled"));
}

if(args.Length is 1 or 2 && args[0]=="--composition-mainform-tests")
    return CompositionMainFormTests.Run(args.Contains("--dpi-96"));

if(args.Length is 1 or 2 && args[0] is "--composition-backdrop-tests" or "--composition-backdrop-preview")
    return CompositionBackdropTests.Run(args.Contains("--dpi-96"),args[0]=="--composition-backdrop-preview");

while(args.Length>1 && args[0] is "--opaque-tests" or "--dib-tests" or "--composition-tests")
{
    AppContext.SetSwitch(args[0] switch { "--opaque-tests" => "AsukaLens.TestOpaqueRedirect", "--composition-tests" => "AsukaLens.TestComposition", _ => "AsukaLens.TestDib" },true);
    args=args.Skip(1).ToArray();
}

if(args.Length is 1 or 2 && args[0]=="--opaque-redirect-tests")
    return OpaqueRedirectTests.Run(args.Contains("--dpi-96"));

if(args.Length is 2 or 3 && args[0]=="--early-client-probe")
    return EarlyClientProbe.Run(args[1],args.Contains("--dpi-96"));

if(args.Length is 1 or 2 && args[0]=="--resize-composition-tests")
    return ResizeCompositionTests.Run(args.Contains("--dpi-96"));

if(args.Length is >=1 and <=3 && args[0]=="--transparent-restore-tests")
    return TransparentRestoreProbe.Run(args.Contains("--dpi-96"),true,true,args.Contains("--custom"));
if(args.Length is 1 or 2 && args[0]=="--native-window-clip-tests")
    return NativeWindowClipProbe.Run(args.Contains("--dpi-96"),true);

if(args.Length is 1 or 2 && args[0]=="--native-window-clip-probe")
    return NativeWindowClipProbe.Run(args.Contains("--dpi-96"));

if(args.Length is 1 or 2 && args[0]=="--transparent-restore-probe")
    return TransparentRestoreProbe.Run(args.Contains("--dpi-96"),true);
if(args.Length is 1 or 2 && args[0]=="--transparent-restore-probe-off")
    return TransparentRestoreProbe.Run(args.Contains("--dpi-96"),false);

if(args.Length is 1 or 2 && args[0]=="--root-composite-tests")
    return RootCompositeTests.Run(args.Contains("--dpi-96"));

if(args.Length is >=2 and <=7 && args[0]=="--resize-pipeline-probe")
    return ResizePipelineProbe.Run(args[1],args.Contains("--dpi-96"),args.Contains("--slow"),args.Contains("--pixels"),args.Contains("--c54"),args.Contains("--c55"),args.Contains("--c56"),args.Contains("--c57"),args.Contains("--maximize"));

if(args.Contains("--dib-integration-tests")) return DibMainFormTests.Run(args.Contains("--dpi-96"),args.Contains("--cache-only"));

// A clearly named, copied test apphost can be opened directly on the desktop.
// The ordinary test apphost keeps its existing no-argument core-test behavior.
if (args.Length == 0 && string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),
    "AsukaLens.SoftwareDataPreview", StringComparison.OrdinalIgnoreCase))
    return SoftwareDataReviewPreview.Run();

if (args.Length == 0 && string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),
    "AsukaLens.NativeFramePrototype", StringComparison.OrdinalIgnoreCase))
    return DiskAtlas.ResizePrototype.LiveResizePreview.Run(["--live-resize-preview", "canvas", "--coverage-candidate", "--dib-frame"]);

if (args.Length == 0 && string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),
    "AsukaLens.ResizeCandidate", StringComparison.OrdinalIgnoreCase))
    return StageOnePreview.Run(["--stage-one-preview", "b", "--reading-fixture", "--resize-candidate"]);

if (args.Length == 0 && string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),
    "AsukaLens.ResizeCoverage", StringComparison.OrdinalIgnoreCase))
    return DiskAtlas.ResizePrototype.LiveResizePreview.Run(["--live-resize-preview", "canvas", "--coverage-candidate"]);

if (args.Length == 0 && string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),
    "AsukaLens.ResizePrototype", StringComparison.OrdinalIgnoreCase))
    return DiskAtlas.ResizePrototype.LiveResizePreview.Run(["--live-resize-preview", "canvas"]);

if (args.Length > 0 && args[0] == "--live-resize-preview")
    return DiskAtlas.ResizePrototype.LiveResizePreview.Run(args);
if (args.Length is 1 or 2 && args[0] == "--live-resize-prototype-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return DiskAtlas.ResizePrototype.ResizePrototypeTests.Run(args.Length == 2);

if (args.Length is 1 or 2 && args[0] == "--split-panel-background-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return SplitPanelBackgroundExperimentTests.Run(args.Length == 2);

if (args.Length is >= 1 and <= 3 && args[0] == "--resize-coverage-tests" &&
    args.Skip(1).All(value => value is "--dpi-96" or "--dib-frame") &&
    args.Skip(1).Distinct(StringComparer.Ordinal).Count() == args.Length - 1)
    return DiskAtlas.ResizePrototype.ResizeCoverageTests.Run(args.Contains("--dpi-96"), args.Contains("--dib-frame"));

if (args.Length is 1 or 2 && args[0] == "--resize-scene-cache-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return DiskAtlas.ResizePrototype.ResizeSceneCacheTests.Run(args.Length == 2);

if (args.Length == 1 && args[0] == "--native-resize-frame-tests")
    return DiskAtlas.ResizePrototype.NativeResizeFrameTests.Run();

if (args.Length is 1 or 2 && args[0] == "--native-resize-host-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return DiskAtlas.ResizePrototype.NativeResizeHostLifecycleTests.Run(args.Length == 2);


if (args.Length is 1 or 2 && args[0] == "--wallpaper-background-erase-tests" &&
    (args.Length == 1 || args[1] == "--dpi-96"))
    return WallpaperBackgroundEraseTests.Run(args.Length == 2);

if (args.Length == 1 && args[0] == "--resize-pixel-policy-tests")
{
    try { int n = ResizePixelPolicyTests.Run(); Console.WriteLine($"PASS resize pixel policy: {n}; synthetic buffers only; visual acceptance separate"); return 0; }
    catch { Console.Error.WriteLine("FAIL resize pixel policy; no private details emitted"); return 1; }
}

if (args.Length == 1 && args[0] == "--ntfs-reparse-policy-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsReparsePolicyTests.Run(); Console.WriteLine($"PASS reparse policy: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL reparse policy; no private details emitted"); return 1; }
}

if (args.Length == 1 && args[0] == "--ntfs-mft-metadata-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsMftMetadataResolverTests.Run(); Console.WriteLine($"PASS MFT metadata resolver: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL MFT metadata resolver; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-continuation-record-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsContinuationRecordTests.Run(); Console.WriteLine($"PASS continuation records: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL continuation records; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-bitmap-bundle-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsMftBitmapBundleTests.Run(); Console.WriteLine($"PASS bitmap bundle: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL bitmap bundle; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-large-profile-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsLargeProfileTests.Run(); Console.WriteLine($"PASS large profile: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL large profile; no private details emitted"); return 1; }
}

if (NtfsNamespaceAncestorDriver.Requested(args))
    return NtfsNamespaceAncestorDriver.Run(args);
if (args.Length == 1 && args[0] == "--ntfs-namespace-ancestor-comparison-tests")
{
    try { int n = NtfsNamespaceAncestorComparisonTests.Run(); Console.WriteLine($"PASS namespace ancestor comparison: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL namespace ancestor comparison; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-namespace-ancestor-driver-tests")
{
    try { int n = NtfsNamespaceAncestorDriverTests.Run(); Console.WriteLine($"PASS namespace ancestor driver: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL namespace ancestor driver; no private details emitted"); return 1; }
}
if (NtfsSameSnapshotDriver.IsWorkerRequest(args))
    return NtfsSameSnapshotDriver.RunWorker(args);
if (NtfsSameSnapshotDriver.IsParentRequest(args))
    return NtfsSameSnapshotDriver.RunParent(args);
if (args.Length == 1 && args[0] == "--ntfs-same-snapshot-driver-tests")
{
    try { int n = NtfsSameSnapshotDriverTests.Run(); Console.WriteLine($"PASS same snapshot driver: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL same snapshot driver; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-same-snapshot-comparison-tests")
{
    try { int n = NtfsSameSnapshotComparisonTests.Run(); Console.WriteLine($"PASS same snapshot comparison: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL same snapshot comparison; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--scan-traversal-budget-tests")
{
    try { int n = ScanTraversalBudgetTests.Run(); Console.WriteLine($"PASS scan traversal budget: {n}; owned temporary fixture only"); return 0; }
    catch { Console.Error.WriteLine("FAIL scan traversal budget; no private details emitted"); return 1; }
}
if (FastScanBridge.IsWorkerRequest(args))
    return FastScanBridge.RunWorker(args, DiskAtlas.NtfsPrototype.NtfsPersonalAcceptanceDriver.Validate);
if (FastScanBridge.IsTimingWorkerRequest(args))
    return FastScanBridge.RunTimingWorker(args);
if (FastScanBridge.IsDetailedTimingWorkerRequest(args))
    return FastScanBridge.RunDetailedTimingWorker(args);
if (FastScanBridge.IsCompactTimingWorkerRequest(args))
    return FastScanBridge.RunCompactTimingWorker(args);
if (FastScanBridge.IsSplitTimingWorkerRequest(args))
    return FastScanBridge.RunSplitTimingWorker(args, compactCandidate: false);
if (FastScanBridge.IsCompactSplitTimingWorkerRequest(args))
    return FastScanBridge.RunSplitTimingWorker(args, compactCandidate: true);
if (args.Length > 0 && args[0] == NtfsPersonalTimingDriver.CompactUiArgument)
{
    if (!NtfsPersonalTimingDriver.ValidCompactUiInvocation(args)) { Console.Error.WriteLine("FAIL compact timing arguments"); return 1; }
    return NtfsPersonalTimingDriver.Run(includeUi: true, compactComparison: true);
}
if (args.Length > 0 && args[0] == NtfsPersonalTimingDriver.DetailedUiArgument)
{
    if (!NtfsPersonalTimingDriver.ValidDetailedUiInvocation(args)) { Console.Error.WriteLine("FAIL detailed timing arguments"); return 1; }
    return NtfsPersonalTimingDriver.Run(includeUi: true, includeDetails: true);
}
if (args.Length == 1 && args[0] == "--ntfs-scan-diagnostics-tests") return NtfsScanDiagnosticsTests.Run();
if (args.Length == 1 && args[0] == "--ntfs-scan-diagnostic-wire-tests") return NtfsScanDiagnosticWireTests.Run();
if (args.Length == 1 && args[0] == "--ntfs-supplement-diagnostics-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsSupplementDiagnosticsTests.Run(); Console.WriteLine($"PASS supplement diagnostics checks={n}; synthetic_only=True"); return 0; }
    catch { Console.Error.WriteLine("FAIL supplement diagnostics; synthetic_only=True"); return 1; }
}
if (args.Length > 0 && args[0] == NtfsPersonalTimingDriver.UiArgument)
{
    if (!NtfsPersonalTimingDriver.ValidUiInvocation(args)) { Console.Error.WriteLine("FAIL product timing arguments"); return 1; }
    return NtfsPersonalTimingDriver.Run(includeUi: true);
}
if (args.Length == 1 && args[0] == "--ntfs-product-timing-tests") return NtfsProductTimingTests.Run();
if (args.Length > 0 && args[0] == NtfsPersonalTimingDriver.Argument)
{
    if (!NtfsPersonalTimingDriver.ValidInvocation(args)) { Console.Error.WriteLine("FAIL personal timing arguments"); return 1; }
    return NtfsPersonalTimingDriver.Run();
}
if (args.Length == 1 && args[0] == "--ntfs-personal-timing-tests")
{
    try { int n = NtfsPersonalTimingDriverTests.Run(); Console.WriteLine($"PASS personal timing: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL personal timing; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-native-supplement-ancestor-tests")
{
    try
    {
        int n = NtfsNativeSupplementAncestorCandidateTests.Run();
        Console.WriteLine($"PASS native supplement ancestors: {n}; synthetic only; product unchanged");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL native supplement ancestors; synthetic only; no private details emitted"); return 1; }
}
if (NtfsNativeSupplementLiveDriver.Requested(args))
    return NtfsNativeSupplementLiveDriver.Run(args);
if (args.Length == 1 && args[0] == "--ntfs-native-supplement-live-tests")
{
    try { int n = NtfsNativeSupplementLiveTests.Run(); Console.WriteLine($"PASS native supplement live contract: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL native supplement live contract; synthetic only; no private details emitted"); return 1; }
}
if (args.Length is 1 or 2 && args[0] == "--ntfs-personal-acceptance" &&
    (args.Length == 1 || args[1] == "--cancel-on-discovery"))
    return DiskAtlas.NtfsPrototype.NtfsPersonalAcceptanceDriver.Run(args.Length == 2);
if (args.Length == 1 && args[0] == "--ntfs-personal-acceptance-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsPersonalAcceptance.RunTests(); int input = DiskAtlas.NtfsPrototype.NtfsPersonalAcceptanceDriverTests.Run(); Console.WriteLine($"PASS personal acceptance: {n}; input {input}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL personal acceptance; no private details emitted"); return 1; }
}

if (args.Length == 1 && args[0] == "--ntfs-snapshot-metadata-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsSnapshotMetadataTests.Run(); Console.WriteLine($"PASS snapshot metadata: {n}; owned temporary files only"); return 0; }
    catch { Console.Error.WriteLine("FAIL snapshot metadata; no private details emitted"); return 1; }
}

if (args.Length == 1 && args[0] == "--fast-scan-bridge-tests")
{
    try { int n = FastScanBridgeContractTests.Run(); Console.WriteLine($"PASS fast scan bridge: {n}; local pipes only"); return 0; }
    catch { Console.Error.WriteLine("FAIL fast scan bridge; no private details emitted"); return 1; }
}

if (args.Contains("--fast-scan-mainform-tests"))
{
    return FastScanMainFormTests.Run(args.Contains("--dpi-96"),
        args.Contains("--capture") ? Path.Combine(Environment.CurrentDirectory, "artifacts", "ntfs-mainform-c25.png") : null,
        args.Contains("--capture-partial") ? Path.Combine(Environment.CurrentDirectory, "artifacts", "ntfs-mainform-partial-c26.png") : null);
}

if (args.Length == 1 && args[0] == "--fast-scan-coordinator-tests")
{
    try { int n = FastScanCoordinatorTests.Run(); Console.WriteLine($"PASS fast scan coordinator: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL fast scan coordinator; no private details emitted"); return 1; }
}

if (args.Length == 1 && args[0] == "--fast-scan-wire-tests")
{
    try { int n = FastScanWireTests.Run(); Console.WriteLine($"PASS fast scan wire: {n}; memory only"); return 0; }
    catch { Console.Error.WriteLine("FAIL fast scan wire; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--fast-scan-delivery-timing-tests")
{
    try { int n = FastScanDeliveryTimingTests.Run(); Console.WriteLine($"PASS fast scan delivery timing: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL fast scan delivery timing; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--fast-scan-compact-preflight-tests")
{
    try { _ = FastScanCompactPreflightTests.Run(); return 0; }
    catch { Console.Error.WriteLine("FAIL compact preflight; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--fast-scan-compact-preflight-timing")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL compact preflight timing arguments"); return 1; }
    try { return FastScanCompactPreflightTiming.Run(); }
    catch { Console.Error.WriteLine("FAIL compact preflight timing; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-synthetic-publication-timing")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic publication arguments"); return 1; }
    try { return NtfsSyntheticPublicationTiming.Run(); }
    catch { Console.Error.WriteLine("FAIL synthetic publication; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ordinary-synthetic-finalization-timing")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic finalization arguments"); return 1; }
    try { return OrdinarySyntheticFinalizationTiming.Run(); }
    catch { Console.Error.WriteLine("FAIL synthetic finalization; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ordinary-native-timing")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL ordinary native timing arguments"); return 1; }
    try { return OrdinaryNativeTiming.Run(); }
    catch { Console.Error.WriteLine("FAIL ordinary native timing; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-synthetic-pipeline-timing")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic pipeline arguments"); return 1; }
    try { return NtfsSyntheticPipelineTiming.Run(); }
    catch { Console.Error.WriteLine("FAIL synthetic pipeline; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-synthetic-delivery-contract-tests")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic delivery arguments"); return 1; }
    try { int n = NtfsSyntheticDeliveryContractTests.Run(); Console.WriteLine($"PASS synthetic delivery contract checks={n}; synthetic_only=True"); return 0; }
    catch { Console.Error.WriteLine("FAIL synthetic delivery contract; no private details emitted"); return 1; }
}
if (NtfsSyntheticStreamingTiming.IsWorkerRequest(args))
    return NtfsSyntheticStreamingTiming.RunWorker(args);
if (args.Length > 0 && args[0] == NtfsSyntheticStreamingTiming.ParentArgument)
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic streaming arguments"); return 1; }
    try { return NtfsSyntheticStreamingTiming.Run(); }
    catch { Console.Error.WriteLine("FAIL synthetic streaming; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == NtfsSyntheticStreamingTiming.CompactParentArgument)
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic compact streaming arguments"); return 1; }
    try { return NtfsSyntheticStreamingTiming.RunCompactComparison(); }
    catch { Console.Error.WriteLine("FAIL synthetic compact streaming; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == NtfsSyntheticStreamingTiming.CompactBoundaryArgument)
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic compact boundary arguments"); return 1; }
    try { return NtfsSyntheticStreamingTiming.RunCompactBoundaries(); }
    catch { Console.Error.WriteLine("FAIL synthetic compact boundaries; no private details emitted"); return 1; }
}
if (NtfsSyntheticBatchedPipeTiming.IsWorkerRequest(args))
    return NtfsSyntheticBatchedPipeTiming.RunWorker(args);
if (args.Length > 0 && args[0] == NtfsSyntheticBatchedPipeTiming.ParentArgument)
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL synthetic batched pipe arguments"); return 1; }
    try { return NtfsSyntheticBatchedPipeTiming.Run(); }
    catch { Console.Error.WriteLine("FAIL synthetic batched pipe; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-personal-index-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsPersonalIndexTests.Run(); Console.WriteLine($"PASS personal index: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL personal index; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-personal-source-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsPersonalSnapshotSourceTests.Run(); Console.WriteLine($"PASS personal source: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL personal source; no private details emitted"); return 1; }
}

if (args.Length > 0 && args[0] is DiskAtlas.NtfsPrototype.NativeVssScaleExperiment.ProductTimingPreparationArgument
    or DiskAtlas.NtfsPrototype.NativeVssScaleExperiment.ProductTimingLargePreparationArgument)
    return DiskAtlas.NtfsPrototype.NativeVssScaleExperiment.RunProductTimingPreparation(args.Length == 2 ? args[1] : null,
        args[0] == DiskAtlas.NtfsPrototype.NativeVssScaleExperiment.ProductTimingLargePreparationArgument);
if (args.Length > 0 && args[0] == "--ntfs-vss-scale-live")
{
    if (args.Length != 3 || !int.TryParse(args[2], out int count) || count is not (10000 or 100000))
    { Console.Error.WriteLine("FAIL NTFS snapshot scale arguments"); return 1; }
    return DiskAtlas.NtfsPrototype.NativeVssScaleExperiment.Run(args[1], count);
}
if (args.Length > 0 && args[0] == "--ntfs-vss-scale-tests")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL NTFS snapshot scale arguments"); return 1; }
    try { int n = DiskAtlas.NtfsPrototype.NativeVssScaleExperimentTests.Run(); Console.WriteLine($"PASS NTFS snapshot scale: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS snapshot scale; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-volume-preflight")
{
    if (args.Length != 2 && !(args.Length == 3 && args[2] == "--read-metadata-handle"))
    { Console.Error.WriteLine("FAIL NTFS metadata arguments"); return 1; }
    return DiskAtlas.NtfsPrototype.NtfsVolumePreflight.Run(args[1], readMetadataHandle: args.Length == 3);
}
if (args.Length > 0 && args[0] == "--ntfs-volume-preflight-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsVolumePreflightTests.Run(); Console.WriteLine($"PASS NTFS metadata checks: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS metadata checks; no private details emitted"); return 1; }
}
if (args.Length == 1 && args[0] == "--ntfs-namespace-ancestor-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsNamespaceAncestorValidationTests.Run(); Console.WriteLine($"PASS NTFS namespace ancestors: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS namespace ancestors; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-snapshot-namespace-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsSnapshotNamespaceTests.Run(); Console.WriteLine($"PASS NTFS snapshot namespace: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS snapshot namespace; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-snapshot-size-tests")
{
    try { int n = DiskAtlas.NtfsPrototype.NtfsSnapshotSizeIndexTests.Run(); Console.WriteLine($"PASS NTFS snapshot sizes: {n}; synthetic only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS snapshot sizes; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-vss-live")
{
    if (args.Length != 2) { Console.Error.WriteLine("FAIL NTFS snapshot arguments"); return 1; }
    return DiskAtlas.NtfsPrototype.NtfsVssFixtureProbe.Run(args[1]);
}
if (args.Length > 0 && args[0] == "--ntfs-vss-tests")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL NTFS snapshot arguments"); return 1; }
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsVssFixtureProbeTests.Run();
        int guards = DiskAtlas.NtfsPrototype.NtfsVerifiedFixtureContextTests.RunVss();
        int readers = DiskAtlas.NtfsPrototype.NtfsSnapshotVolumeReaderTests.Run();
        int scaleGuards = DiskAtlas.NtfsPrototype.NtfsVerifiedFixtureContextTests.RunVssScale();
        Console.WriteLine($"PASS NTFS snapshot checks: {checks} probe; {guards} guards; {readers} reader; {scaleGuards} scale guards; synthetic calls only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS snapshot checks; no private details emitted"); return 1; }
}
if (args.Length > 0 && args[0] == "--ntfs-scale-live")
{
    if (args.Length != 3 || !int.TryParse(args[2], out int count) || count is not (10000 or 100000))
    { Console.Error.WriteLine("FAIL NTFS scale arguments"); return 1; }
    return DiskAtlas.NtfsPrototype.NtfsScaleExperiment.Run(args[1], count);
}
if (args.Length > 0 && args[0] == "--ntfs-scale-tests")
{
    if (args.Length != 1) { Console.Error.WriteLine("FAIL NTFS scale arguments"); return 1; }
    try
    {
        int prefix = DiskAtlas.NtfsPrototype.NtfsMftBitmapPrefixTests.RunScale();
        int lease = DiskAtlas.NtfsPrototype.NtfsRawVolumeLeaseTests.RunScale();
        int collector = DiskAtlas.NtfsPrototype.NtfsMftIndexCollectorTests.RunScale();
        int index = DiskAtlas.NtfsPrototype.NtfsScaleDirectoryIndexTests.Run();
        int experiment = DiskAtlas.NtfsPrototype.NtfsScaleExperimentTests.Run();
        Console.WriteLine($"PASS NTFS scale checks: {prefix} prefix; {lease} lease; {collector} collector; {index} index; {experiment} orchestration; synthetic inputs only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS scale checks; no private details emitted"); return 1; }
}
if (args.Contains("--disk-activity-resource-child")) return DiskActivityResourceProbe.Child(args.Last());
if (args.Contains("--disk-activity-scan-child")) return DiskActivityScanProbe.Child(args.Last());
if (args.Length > 0 && args[0] == "--ntfs-record-replay")
{
    if (args.Length != 2) { Console.Error.WriteLine("FAIL NTFS record replay arguments"); return 1; }
    try
    {
        var result = DiskAtlas.NtfsPrototype.NtfsRecordEvidence.Replay(args[1]);
        Console.WriteLine($"NTFS record replay: records={result.Records}; matching={result.Matching}; mismatching={result.Mismatching}");
        return result.Mismatching == 0 ? 0 : 1;
    }
    catch { Console.Error.WriteLine("FAIL NTFS record replay; no private details emitted"); return 1; }
}
Console.WriteLine($"RUNTIME {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}; WinForms {typeof(System.Windows.Forms.Form).Assembly.GetName().Version}; {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
if (args.Contains("--storage-attribute-observe")) return StorageAttributeHintTests.Run();
if (args.Contains("--storage-attribute-tests")) return StorageAttributeHintTests.Run(requireConsistent: true);
if (args.Contains("--ntfs-bitmap-prefix-tests"))
{
    try { int checks = DiskAtlas.NtfsPrototype.NtfsMftBitmapPrefixTests.Run(); Console.WriteLine($"PASS NTFS bitmap prefix checks: {checks}; synthetic mappings only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS bitmap prefix; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-fixture-index-tests"))
{
    try { int checks = DiskAtlas.NtfsPrototype.NtfsFixtureDirectoryIndexTests.Run(); Console.WriteLine($"PASS NTFS fixture index checks: {checks}; synthetic records only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS fixture index; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-fixture-fast-scan-tests"))
{
    try
    {
        int collector = DiskAtlas.NtfsPrototype.NtfsMftIndexCollectorTests.Run();
        int source = DiskAtlas.NtfsPrototype.NtfsBoundedMftSourceTests.RunFastScanTests();
        Console.WriteLine($"PASS NTFS fixture fast scan checks: {collector} collector; {source} source; simulated inputs only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS fixture fast scan; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-bitmap-source-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsBoundedMftSourceTests.RunBitmapObservationTests();
        Console.WriteLine($"PASS NTFS bitmap source checks: {checks}; simulated source only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS bitmap source; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-bitmap-attribute-tests"))
{
    try
    {
        int core = DiskAtlas.NtfsPrototype.NtfsMftBitmapAttributeTests.Run();
        int adversarial = DiskAtlas.NtfsPrototype.NtfsMftBitmapAttributeAdversarialTests.Run();
        Console.WriteLine($"PASS NTFS bitmap attribute checks: {core} core; {adversarial} adversarial; synthetic records only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS bitmap attribute; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-bitmap-model-tests"))
{
    try
    {
        int core = DiskAtlas.NtfsPrototype.NtfsSyntheticBitmapModelTests.Run();
        int adversarial = DiskAtlas.NtfsPrototype.NtfsSyntheticBitmapAdversarialTests.Run();
        Console.WriteLine($"PASS NTFS bitmap model checks: {core} core; {adversarial} adversarial; synthetic inputs only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS bitmap model; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-mft-enumerator-tests"))
{
    try { int checks = DiskAtlas.NtfsPrototype.NtfsMftEnumeratorTests.Run(); Console.WriteLine($"PASS NTFS MFT enumeration checks: {checks}; synthetic pages only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS MFT enumeration; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-bounded-mft-tests"))
{
    try { int checks = DiskAtlas.NtfsPrototype.NtfsBoundedMftSourceTests.Run(); Console.WriteLine($"PASS NTFS bounded MFT source checks: {checks}; simulated source only"); return 0; }
    catch { Console.Error.WriteLine("FAIL NTFS bounded MFT source; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-fixture-source-tests"))
{
    try
    {
        int guards = DiskAtlas.NtfsPrototype.NtfsVerifiedFixtureContextTests.Run();
        int source = DiskAtlas.NtfsPrototype.NtfsFixtureSourceTests.Run();
        Console.WriteLine($"PASS NTFS fixture source checks: {guards} guard; {source} source; test-owned synthetic inputs only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS fixture source checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-read-session-tests"))
{
    try
    {
        int core = DiskAtlas.NtfsPrototype.NtfsReadSessionTests.Run();
        int adversarial = DiskAtlas.NtfsPrototype.NtfsReadSessionAdversarialTests.Run();
        Console.WriteLine($"PASS NTFS read session checks: {core} core; {adversarial} adversarial; synthetic model only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS read session checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-raw-comparison-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsRawComparisonTests.Run();
        Console.WriteLine($"PASS NTFS raw comparison checks: {checks}; synthetic metadata only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS raw comparison checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-mft-map-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsMftMapTests.Run();
        Console.WriteLine($"PASS NTFS MFT map checks: {checks}; synthetic bytes only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS MFT map checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-raw-volume-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsRawVolumeLeaseTests.Run();
        Console.WriteLine($"PASS NTFS raw volume lease checks: {checks}; native operations are simulated");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS raw volume lease checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-kernel-matrix-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsKernelMatrixTests.Run();
        Console.WriteLine($"PASS NTFS kernel matrix checks: {checks}; synthetic observations only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS kernel matrix checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-record-evidence-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsRecordEvidenceTests.Run();
        Console.WriteLine($"PASS NTFS record evidence checks: {checks}; owned synthetic files only");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS record evidence checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-special-lease-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsSpecialLeaseTests.Run();
        Console.WriteLine($"PASS NTFS special lease checks: {checks}; only owned temporary files opened");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS special lease checks; no private details emitted"); return 1; }
}
if (args.Contains("--ntfs-special-lookup-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsSpecialLookupTests.Run();
        Console.WriteLine($"PASS NTFS special lookup checks: {checks}; callbacks are synthetic");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL NTFS special lookup checks; no private details emitted"); return 1; }
}

if (args.Contains("--package-smoke")) return PackageSmoke.Run();
if (args.Contains("--disk-activity-tests"))
{
    try
    {
        int checks = DiskActivitySourceTests.Run() + DiskActivityResolverTests.Run() + DiskActivityMonitorTests.Run();
        Console.WriteLine($"PASS disk activity checks: {checks}");
        return 0;
    }
    catch { Console.Error.WriteLine("FAIL disk activity checks; no private details emitted"); return 1; }
}
if (args.Contains("--disk-activity-panel-tests")) return DiskActivityPanelTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--disk-activity-mainform-tests")) return DiskActivityMainFormTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--navigation-activity-layout-tests")) return NavigationActivityLayoutTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--action-button-state-tests")) return ActionButtonStateTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--treemap-state-tests")) return TreemapStateTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--wallpaper-scroll-tests")) return WallpaperScrollRegression.Run(args.Contains("--dpi-96"));
if (args.Contains("--wallpaper-cell-clip-tests")) return WallpaperCellClipTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--wallpaper-scroll-probe")) return WallpaperScrollPresentationProbe.Run(args.Contains("--dpi-96"));
if (args.Contains("--wallpaper-grid-cache-tests")) return WallpaperGridCacheTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--workspace-layout-tests")) return WorkspaceLayoutTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--large-file-row-tests")) return LargeFileRowPresentationTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--hover-popup-policy-tests")) return HoverPopupPolicyTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--treemap-density-tests"))
{
    try { int checks = TreemapDensityLayoutTests.Run(); Console.WriteLine($"PASS treemap density checks={checks}; synthetic inputs only"); return 0; }
    catch { Console.Error.WriteLine("FAIL treemap density; no private details emitted"); return 1; }
}
if (args.Contains("--input-frame-surface-tests")) return InputFrameSurfaceTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--progress-marker-tests")) return ProgressMarkerRenderingTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--scrollbar-surface-tests")) return ScrollbarSurfaceTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--backdrop-stability-tests")) return BackdropStabilityTests.Run(args.Contains("--dpi-96"));
if (args.Contains("--layout-transition-tests")) return LayoutTransitionRegression.Run(args.Contains("--dpi-96"));
if (args.Contains("--layout-transition-preview")) return LayoutTransitionPreview.Run(args.Contains("--dpi-96"));
#if !LAYOUT_BASELINE
if (args.Contains("--layout-presentation-tests")) return LayoutPresentationPolicyTests.Run(args.Contains("--dpi-96"));
#endif
if (args.Contains("--wallpaper-drawing-probe")) return WallpaperDrawingProbe.Run();
if (args.Contains("--disk-activity-live")) return DiskActivityLiveChecks.Run();
if (args.Contains("--disk-activity-resource-probe")) return DiskActivityResourceProbe.Run();
if (args.Contains("--disk-activity-scan-probe")) return DiskActivityScanProbe.Run();
if (args.Contains("--disk-activity-layout-preview"))
{
    Console.Error.WriteLine("布局预览旧入口已退役；请使用 --stage-one-preview a|b [--expanded] [--details]。");
    return 2;
}
if (args.Contains("--ntfs-prototype-tests")) return DiskAtlas.NtfsPrototype.NtfsPrototypeTests.Run();
if (args.Contains("--ntfs-resident-lease-tests"))
{
    try
    {
        int checks = DiskAtlas.NtfsPrototype.NtfsResidentLeaseTests.Run();
        Console.WriteLine($"PASS NTFS resident lease checks: {checks}; only owned temporary files opened");
        return 0;
    }
    catch
    {
        Console.Error.WriteLine("FAIL NTFS resident lease checks; no private details emitted");
        return 1;
    }
}
if (args.Contains("--ntfs-live-prototype"))
{
    if (args.Length == 2 && args[0] == "--ntfs-live-prototype") return DiskAtlas.NtfsPrototype.NtfsLivePrototype.Run(args[1]);
    Console.Error.WriteLine("NTFS live prototype requires a fixture manifest from the isolated VHD harness.");
    return 2;
}
if (args.Contains("--app-data-location-tests")) return AppDataLocationTests.Run();

if (args.Contains("--desktop-compatibility")) return DesktopCompatibility.Run();
if (args.Contains("--diagnostics-tests")) return DiagnosticsRegression.Run();
if (args.Contains("--diagnostics-child")) return DiagnosticsRegression.Child(args[1]);
if (args.Contains("--diagnostics-ui")) return DiagnosticsUiRegression.Run(args.Contains("--dpi-96"));
if (args.Contains("--diagnostics-preview")) return DiagnosticsUiRegression.Preview(args[1]);

if (args.Contains("--error-report-tests")) return ErrorReportRegression.Run();

if (args.Contains("--background-preview")) return BackgroundRegression.Preview(args[1]);
if (args.Contains("--background-child")) return BackgroundRegression.RunChild(args[1], args[2]);
if (args.Contains("--background-tests")) return BackgroundRegression.Run(args.Contains("--dpi-96"));

if (args.Contains("--treemap-benchmark")) return TreemapBenchmark.Run(args.Last());

if (args.Contains("--scan-benchmark")) return ScanBenchmark.Run();
if (args.Contains("--policy-benchmark")) return ScanPolicyBenchmark.Run();
if (args.Contains("--response-benchmark")) return ScanResponseBenchmark.Run();
if (args.Contains("--parallel-file-tests")) return ParallelFileReadRegression.Run();
if (args.Contains("--mixed-benchmark")) return MixedScanBenchmark.Run(args.Last());
if (args.Contains("--folder-comparison-tests")) return FolderComparison.RunChecks();
if (args.Contains("--folder-benchmark")) return FolderComparison.Run(args.Last(), args.Contains("--pair"));
if (args.Contains("--memory-benchmark")) return MemoryBenchmark.Run();
if (args.Contains("--readme-preview")) return ReadmePreview.Run(args.Last());
if (args.Length > 0 && args[0] == "--stage-one-preview") return StageOnePreview.Run(args);
if (args.Contains("--result-info-preview")) return ResultInformationRegression.Preview();
if (args.Length == 1 && args[0] == "--ui-timeout-teardown-child")
    return UiRegression.Run(timeoutTeardownProbe: true);
if (args.Length == 1 && args[0] == "--ui-timeout-teardown-tests")
    return UiTimeoutTeardownTests.Run();
if (args.Contains("--ui-regression")) return UiRegression.Run(args.Contains("--dpi-96"));
if (args.Contains("--ui-functional-tests")) return UiRegression.Run(args.Contains("--dpi-96"), includeRenderCache: false);
if (args.Contains("--visual-surface-tests")) return VisualSurfaceRegression.Run(args.Contains("--dpi-96"));
if (args.Contains("--advanced-tests")) return AdvancedFeatures.Run();
if (args.Contains("--journal-tests")) return JournalRegression.Run();
if (args.Contains("--refresh-benchmark")) return RefreshBenchmark.Run();

int passed = 0;
var temp = Path.Combine(Path.GetTempPath(), "DiskAtlas-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
void Test(string name, Action action)
{
    action(); passed++; Console.WriteLine("PASS " + name);
}
try
{
    var root = Path.Combine(temp, "中文 空格目录");
    Directory.CreateDirectory(Path.Combine(root, "图片", "空目录"));
    Directory.CreateDirectory(Path.Combine(root, "代码"));
    File.WriteAllBytes(Path.Combine(root, "图片", "photo.JPG"), new byte[3072]);
    File.WriteAllBytes(Path.Combine(root, "代码", "main.cs"), new byte[1024]);
    File.WriteAllBytes(Path.Combine(root, "零字节.txt"), []);
    File.WriteAllBytes(Path.Combine(root, "无扩展名"), new byte[17]);
    ScanResult? result = null;
    Test("recursive totals, Unicode paths, empty folders, zero-byte files, sort order", () =>
    {
        result = new DiskScanner().Scan(root, null, CancellationToken.None);
        Check(result.Root.Size == 4113, "Byte total mismatch");
        Check(result.Root.FileCount == 4, "File count mismatch");
        Check(result.Root.FolderCount == 3, "Folder count mismatch");
        Check(result.Root.Children[0].Name == "图片", "Descending order mismatch");
        Check(result.Root.Descendants().Count() == 7, "Traversal mismatch");
        Check(result.Skipped == 0 && !result.Root.Incomplete, "Unexpected skipped items");
        Check(result.Root.Descendants().First(e => e.Name == "photo.JPG").Extension == ".jpg", "Extension normalization mismatch");
        Check(result.Root.Descendants().First(e => e.Name == "无扩展名").Extension == "无扩展名", "Extensionless mismatch");
    });
    Test("directory totals and parent references", () =>
    {
        var pictures = result!.Root.Children[0];
        Check(pictures.Parent == result.Root && pictures.Size == 3072 && pictures.FileCount == 1 && pictures.FolderCount == 1, "Directory aggregation mismatch");
        Check(result.Root.Children.Sum(e => e.Size) == result.Root.Size, "Partition mismatch");
    });
    Test("empty root", () =>
    {
        var empty = new DiskScanner().Scan(Path.Combine(root, "图片", "空目录"), null, CancellationToken.None).Root;
        Check(empty.Size == 0 && empty.FileCount == 0 && empty.FolderCount == 0, "Empty totals mismatch");
    });
    Test("missing root has explicit error", () =>
    {
        try { new DiskScanner().Scan(Path.Combine(temp, "missing"), null, CancellationToken.None); throw new Exception("Expected missing error"); }
        catch (DirectoryNotFoundException) { }
    });
    Test("pre-cancelled and mid-scan cancellation", () =>
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try { new DiskScanner().Scan(root, null, cts.Token); throw new Exception("Cancellation ignored"); } catch (OperationCanceledException) { }
        using var during = new CancellationTokenSource();
        try { new DiskScanner().Scan(root, new InlineProgress(_ => during.Cancel()), during.Token); throw new Exception("Mid-scan cancellation ignored"); } catch (OperationCanceledException) { }
    });
    Test("final progress matches completed scan", () =>
    {
        ScanProgress? latest = null;
        var scan = new DiskScanner().Scan(root, new InlineProgress(p => latest = p), CancellationToken.None);
        Check(latest != null && latest.Bytes == scan.Root.Size && latest.Files == scan.Root.FileCount && latest.Folders == scan.Root.FolderCount, "Progress mismatch");
    });
    Test("deep directory traversal", () =>
    {
        var deepRoot = Path.Combine(temp, "deep");
        string last = deepRoot;
        for (int i = 0; i < 140; i++) last = Path.Combine(last, "sub");
        Directory.CreateDirectory(last); File.WriteAllBytes(Path.Combine(last, "leaf.bin"), new byte[127]);
        var deep = new DiskScanner().Scan(deepRoot, null, CancellationToken.None).Root;
        Check(deep.Size == 127 && deep.FolderCount == 140 && deep.FileCount == 1, "Deep totals mismatch");
    });
    Test("size formatting supports zero and sizes above 32-bit", () =>
    {
        Check(SizeFormat.Bytes(0) == "0 B", "Zero mismatch");
        Check(SizeFormat.Bytes(1024) == "1 KB", "KB mismatch");
        Check(SizeFormat.Bytes(5L * 1024 * 1024 * 1024) == "5 GB", "64-bit mismatch");
        Check(SizeFormat.Percent(0, 0) == "0%", "Zero percentage mismatch");
    });
    Test("treemap empty/zero/degenerate inputs", () =>
    {
        Check(TreemapLayout.Build([], new RectangleF(0, 0, 100, 100)).Count == 0, "Empty layout");
        Check(TreemapLayout.Build([new("empty", 0, null, "")], new RectangleF(0, 0, 100, 100)).Count == 0, "Zero layout");
        Check(TreemapLayout.Build([new("file", 10, null, "")], new RectangleF(0, 0, 0, 100)).Count == 0, "Degenerate layout");
    });
    Test("random treemaps preserve area, proportion, bounds, and do not overlap", () =>
    {
        var random = new Random(2381);
        for (int iteration = 0; iteration < 80; iteration++)
        {
            var items = Enumerable.Range(0, random.Next(1, 180)).Select(i => new MapItem(i.ToString(), random.NextInt64(1, 10000000000), null, "")).ToList();
            var bounds = new RectangleF(10, 20, random.Next(40, 1400), random.Next(40, 900));
            var tiles = TreemapLayout.Build(items, bounds);
            double area = bounds.Width * bounds.Height, total = items.Sum(i => (double)i.Size);
            Check(tiles.Count == items.Count, "Lost items");
            double sumArea = 0;
            for (int i = 0; i < tiles.Count; i++)
            {
                var rect = tiles[i].Bounds;
                Check(float.IsFinite(rect.Width) && float.IsFinite(rect.Height) && rect.Width >= 0 && rect.Height >= 0, "Invalid rectangle");
                Check(rect.Left >= bounds.Left - .02 && rect.Top >= bounds.Top - .02 && rect.Right <= bounds.Right + .02 && rect.Bottom <= bounds.Bottom + .02, "Out of bounds");
                double actual = (double)rect.Width * rect.Height;
                double expected = items.First(it => it == tiles[i].Item).Size / total * area;
                Check(Math.Abs(actual - expected) < Math.Max(.5, expected * .003), "Area ratio mismatch");
                sumArea += actual;
                for (int j = 0; j < i; j++)
                {
                    var intersection = RectangleF.Intersect(rect, tiles[j].Bounds);
                    Check(intersection.Width * intersection.Height < .1, "Overlapping tiles");
                }
            }
            Check(Math.Abs(sumArea - area) < Math.Max(1, area * .0001), "Area not preserved");
        }
    });
    // Creating a directory junction needs no symlink privilege on Windows.
    Test("junctions are skipped to avoid cycles and duplicate counting", () =>
    {
        var link = Path.Combine(root, "循环链接");
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("/c"); psi.ArgumentList.Add("mklink"); psi.ArgumentList.Add("/J"); psi.ArgumentList.Add(link); psi.ArgumentList.Add(root);
        using var process = System.Diagnostics.Process.Start(psi)!;
        process.WaitForExit();
        Check(process.ExitCode == 0, "Could not create test junction: " + process.StandardError.ReadToEnd());
        try
        {
            var linked = new DiskScanner().Scan(root, null, CancellationToken.None);
            Check(linked.Root.Size == 4113 && linked.Root.FileCount == 4, "Junction was followed");
            Check(linked.Skipped == 1 && linked.Root.Incomplete && linked.Issues.Count == 1, "Skip report mismatch");
        }
        finally { Directory.Delete(link); }
    });
    Test("hidden and system entries remain included", () =>
    {
        string hiddenRoot = Path.Combine(temp, "hidden");
        Directory.CreateDirectory(hiddenRoot);
        string hiddenFile = Path.Combine(hiddenRoot, ".hidden.bin");
        File.WriteAllBytes(hiddenFile, new byte[79]);
        File.SetAttributes(hiddenFile, FileAttributes.Hidden | FileAttributes.System);
        var hidden = new DiskScanner().Scan(hiddenRoot, null, CancellationToken.None);
        Check(hidden.Root.Size == 79 && hidden.Root.FileCount == 1, "Hidden/system file omitted");
    });
    Test("root removed during scan fails rather than reporting an empty success", () =>
    {
        string disappearing = Path.Combine(temp, "disappearing");
        Directory.CreateDirectory(disappearing);
        try
        {
            new DiskScanner().Scan(disappearing, new InlineProgress(_ => Directory.Delete(disappearing)), CancellationToken.None);
            throw new Exception("Expected root read failure");
        }
        catch (IOException) { }
    });
    Test("cancellation on final progress is honored", () =>
    {
        string emptyRoot = Path.Combine(temp, "cancel-final");
        Directory.CreateDirectory(emptyRoot);
        using var finalCancellation = new CancellationTokenSource();
        int reports = 0;
        try
        {
            new DiskScanner().Scan(emptyRoot, new InlineProgress(_ => { if (++reports == 2) finalCancellation.Cancel(); }), finalCancellation.Token);
            throw new Exception("Final cancellation ignored");
        }
        catch (OperationCanceledException) { Check(reports == 2, "Did not reach final report"); }
    });
    Test("treemap extreme skew and non-finite bounds", () =>
    {
        var skew = new List<MapItem> { new("huge", long.MaxValue / 2, null, "") };
        skew.AddRange(Enumerable.Range(0, 240).Select(i => new MapItem(i.ToString(), 1, null, "")));
        var tiles = TreemapLayout.Build(skew, new RectangleF(0, 0, 900, 500));
        Check(tiles.Count == skew.Count && tiles.All(t => float.IsFinite(t.Bounds.X) && float.IsFinite(t.Bounds.Y) && float.IsFinite(t.Bounds.Width) && float.IsFinite(t.Bounds.Height)), "Non-finite skew layout");
        Check(TreemapLayout.Build(skew, new RectangleF(0, 0, float.NaN, 50)).Count == 0, "NaN bounds accepted");
        Check(TreemapLayout.Build(skew, new RectangleF(0, 0, float.PositiveInfinity, 50)).Count == 0, "Infinite bounds accepted");
    });
    Test("folder query sorting, case-insensitive search and zero-size rows", () =>
    {
        var folder = ViewQuery.Build(new(result!.Root, ViewMode.Folder), CancellationToken.None);
        Check(folder.Rows.Count == 4 && folder.VisibleBytes == 4113 && folder.MapItems.Sum(i => i.Size) == 4113, "Folder query mismatch");
        Check(folder.Rows.Any(i => i.Size == 0) && folder.MapItems.All(i => i.Size > 0), "Zero-size row handling");
        var byName = ViewQuery.Build(new(result.Root, ViewMode.Folder, Sort: ViewSort.Name, Ascending: true), CancellationToken.None);
        Check(byName.Rows.Select(i => i.Name).SequenceEqual(byName.Rows.Select(i => i.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)), "Name sort mismatch");
        var searched = ViewQuery.Build(new(result.Root, ViewMode.LargestFiles, "JPG"), CancellationToken.None);
        Check(searched.Rows.Count == 1 && searched.Rows[0].Name == "photo.JPG", "Case-insensitive nested search");
    });
    Test("type aggregation matches file totals and supports category search", () =>
    {
        var types = ViewQuery.Build(new(result!.Root, ViewMode.FileTypes), CancellationToken.None);
        Check(types.Rows.Sum(i => i.Count) == 4 && types.VisibleBytes == 4113, "Type aggregation mismatch");
        var pictures = ViewQuery.Build(new(result.Root, ViewMode.FileTypes, "图片"), CancellationToken.None);
        Check(pictures.Rows.Count == 1 && pictures.Rows[0].Name == ".jpg", "Category search mismatch");
        Check(FileKinds.Category(".ico") == "图片" && FileKinds.Category(".tiff") == "图片", "Image category mismatch");
    });
    Test("top-500 cutoff, exact type filter and aggregate area", () =>
    {
        var large = new DiskEntry(Path.Combine(temp, "synthetic"), true);
        for (int i = 0; i < 900; i++) large.MutableChildren.Add(new DiskEntry(Path.Combine(large.Path, $"file-{i:0000}.{(i % 2 == 0 ? "bin" : "txt")}"), false, large) { Size = i, FileCount = 1 });
        var top = ViewQuery.Build(new(large, ViewMode.LargestFiles), CancellationToken.None);
        Check(top.Rows.Count == 500 && top.MatchedCount == 900 && top.Rows[0].Size == 899 && top.Rows[^1].Size == 400, "Top cutoff mismatch");
        Check(top.MapItems.Count == 241 && top.MapItems[^1].IsAggregate && top.MapItems[^1].Count == 260, "Aggregate identity/count mismatch");
        Check(top.MapItems.Sum(i => i.Size) == top.VisibleBytes, "Aggregate lost area");
        var exact = ViewQuery.Build(new(large, ViewMode.LargestFiles, ExtensionFilter: ".TXT"), CancellationToken.None);
        Check(exact.Rows.Count == 450 && exact.Rows.All(i => i.Entry!.Extension == ".txt"), "Exact type filter mismatch");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        try { ViewQuery.Build(new(large, ViewMode.FileTypes), cancellation.Token); throw new Exception("Query cancellation ignored"); } catch (OperationCanceledException) { }
    });
    Test("100k-file query benchmark and deterministic top-file results", () =>
    {
        var large = new DiskEntry(Path.Combine(temp, "benchmark"), true);
        var random = new Random(4721);
        string[] extensions = [".jpg", ".bin", ".txt", ".cs", ".mp4"];
        for (int i = 0; i < 100000; i++) large.MutableChildren.Add(new DiskEntry(Path.Combine(large.Path, $"file-{i:000000}" + extensions[i % 5]), false, large) { Size = random.Next(0, 1000000), FileCount = 1 });
        var timer = System.Diagnostics.Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var baseline = large.Descendants().Where(e => !e.IsDirectory).OrderByDescending(e => e.Size).ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Take(500).ToList();
        long baselineBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double baselineMs = timer.Elapsed.TotalMilliseconds;
        timer.Restart(); before = GC.GetAllocatedBytesForCurrentThread();
        var optimized = ViewQuery.Build(new(large, ViewMode.LargestFiles), CancellationToken.None);
        long queryBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"BENCH 100k top files: baseline {baselineMs:F1} ms / {baselineBytes:N0} B; optimized {timer.Elapsed.TotalMilliseconds:F1} ms / {queryBytes:N0} B");
        Check(optimized.Rows.Select(i => i.Entry).SequenceEqual(baseline), "Top results differ from full-sort reference");
        before = GC.GetAllocatedBytesForCurrentThread();
        var grouped = large.Descendants().Where(e => !e.IsDirectory).GroupBy(e => e.Extension).Select(g => (g.Key, Bytes: g.Sum(e => e.Size), Count: g.LongCount())).ToList();
        long groupBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread(); timer.Restart();
        var optimizedTypes = ViewQuery.Build(new(large, ViewMode.FileTypes), CancellationToken.None);
        long typeBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"BENCH 100k types: baseline {groupBytes:N0} B; optimized {timer.Elapsed.TotalMilliseconds:F1} ms / {typeBytes:N0} B");
        Check(optimizedTypes.Rows.All(i => grouped.Any(g => g.Key == i.Name && g.Bytes == i.Size && g.Count == i.Count)), "Type totals differ from reference");
        Check(optimizedTypes.Rows.Sum(i => i.Count) == 100000, "Lost type entries");
    });
    Test("refresh restores a surviving directory and rejects deleted/outside/file paths", () =>
    {
        Check(result!.Root.FindDirectory(root) == result.Root, "Root resolution mismatch");
        Check(result.Root.FindDirectory(Path.Combine(root, "代码"))?.Name == "代码", "Nested refresh location lost");
        Check(result.Root.FindDirectory(Path.Combine(root, "removed")) == null, "Missing directory accepted");
        Check(result.Root.FindDirectory(temp) == null, "Outside directory accepted");
        Check(result.Root.FindDirectory(Path.Combine(root, "零字节.txt")) == null, "File accepted as directory");
    });
    Test("type drilldown supports extensionless/zero-byte files and combined search", () =>
    {
        var emptyFile = ViewQuery.Build(new(result!.Root, ViewMode.LargestFiles, ExtensionFilter: ".txt"), CancellationToken.None);
        Check(emptyFile.Rows.Count == 1 && emptyFile.Rows[0].Size == 0 && emptyFile.MapItems.Count == 0, "Zero-byte type drilldown mismatch");
        var extensionless = ViewQuery.Build(new(result.Root, ViewMode.LargestFiles, ExtensionFilter: "无扩展名"), CancellationToken.None);
        Check(extensionless.Rows.Count == 1 && extensionless.Rows[0].Name == "无扩展名", "Extensionless drilldown mismatch");
        var combined = ViewQuery.Build(new(result.Root, ViewMode.LargestFiles, "photo", ExtensionFilter: ".cs"), CancellationToken.None);
        Check(combined.Rows.Count == 0 && combined.MatchedCount == 0, "Combined exact type/name query mismatch");
    });
    Test("type count and file location sorting", () =>
    {
        var scope = new DiskEntry(Path.Combine(temp, "sort"), true);
        foreach (string folderName in new[] { "B", "A" })
        {
            var directory = new DiskEntry(Path.Combine(scope.Path, folderName), true, scope); scope.MutableChildren.Add(directory);
            for (int i = 0; i < 3; i++) directory.MutableChildren.Add(new DiskEntry(Path.Combine(directory.Path, $"file{i}" + (i == 0 ? ".cs" : ".txt")), false, directory) { Size = 50, FileCount = 1 });
        }
        var count = ViewQuery.Build(new(scope, ViewMode.FileTypes, Sort: ViewSort.Count), CancellationToken.None);
        Check(count.Rows[0].Name == ".txt" && count.Rows[0].Count == 4 && count.Rows[1].Count == 2, "Count sort mismatch");
        var location = ViewQuery.Build(new(scope, ViewMode.LargestFiles, Sort: ViewSort.Location, Ascending: true), CancellationToken.None);
        Check(location.Rows.Take(3).All(i => i.Entry!.Parent!.Name == "A"), "Location sort mismatch");
    });
    Test("equal-size top-file boundary is stable across enumeration order", () =>
    {
        var scope = new DiskEntry(Path.Combine(temp, "ties"), true);
        for (int i = 0; i < 600; i++) scope.MutableChildren.Add(new DiskEntry(Path.Combine(scope.Path, $"{i:000}.bin"), false, scope) { Size = 100, FileCount = 1 });
        var first = ViewQuery.Build(new(scope, ViewMode.LargestFiles), CancellationToken.None);
        scope.MutableChildren.Reverse();
        var second = ViewQuery.Build(new(scope, ViewMode.LargestFiles), CancellationToken.None);
        Check(first.Rows.Select(i => i.Entry).SequenceEqual(second.Rows.Select(i => i.Entry)) && first.Rows[^1].Name == "499.bin", "Unstable equal-size boundary");
    });
    Test("type-map aggregation preserves totals and is explicitly marked", () =>
    {
        var scope = new DiskEntry(Path.Combine(temp, "many-types"), true);
        for (int i = 0; i < 270; i++) scope.MutableChildren.Add(new DiskEntry(Path.Combine(scope.Path, "file.type" + i), false, scope) { Size = i + 1, FileCount = 1 });
        var groups = ViewQuery.Build(new(scope, ViewMode.FileTypes), CancellationToken.None);
        Check(groups.Rows.Count == 270 && groups.MapItems.Count == 241 && groups.MapItems[^1].IsAggregate && groups.MapItems[^1].Count == 30, "Type aggregation marker mismatch");
        Check(groups.MapItems.Sum(i => i.Size) == groups.VisibleBytes, "Type aggregation area lost");
    });
    Test("queued directory replaced by a junction is rechecked before traversal", () =>
    {
        string scope = Path.Combine(temp, "replacement"), child = Path.Combine(scope, "child");
        Directory.CreateDirectory(child); File.WriteAllBytes(Path.Combine(scope, "root.bin"), new byte[99]);
        bool replaced = false;
        try
        {
            // Force queue order so replacement occurs before this directory's validation.
            var changed = new DiskScanner(1).Scan(scope, new InlineProgress(p =>
            {
                if (p.CurrentPath == scope && !replaced) Thread.Sleep(120);
                else if (p.CurrentPath == child && !replaced)
                {
                    Directory.Delete(child);
                    var start = new System.Diagnostics.ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    foreach (string arg in new[] { "/c", "mklink", "/J", child, scope }) start.ArgumentList.Add(arg);
                    using var process = System.Diagnostics.Process.Start(start)!; process.WaitForExit();
                    Check(process.ExitCode == 0, "Replacement junction failed"); replaced = true;
                }
            }), CancellationToken.None);
            Check(replaced && changed.Root.Size == 99 && changed.Root.FileCount == 1 && changed.Skipped == 1, "Replaced directory was followed");
        }
        finally { if (replaced) Directory.Delete(child); }
    });
    Test("pagination covers every row and clamps boundary requests", () =>
    {
        var first = PageSlice.Create(1005, -10);
        var last = PageSlice.Create(1005, 99);
        Check(first.Index == 0 && first.Offset == 0 && first.Length == 1000 && first.Pages == 2, "First-page boundary mismatch");
        Check(last.Index == 1 && last.Offset == 1000 && last.Length == 5, "Last-page boundary mismatch");
        Check(PageSlice.Create(0, 9).Length == 0 && PageSlice.Create(1000, 1).Pages == 1, "Empty/exact page boundary mismatch");
        Check(PageSlice.Create(int.MaxValue, int.MaxValue).Length > 0, "Large page arithmetic overflow");
        for (int total = 0; total < 10000; total += 199)
        {
            int pages = PageSlice.Create(total, 0).Pages;
            var indices = Enumerable.Range(0, pages).SelectMany(p => { var slice = PageSlice.Create(total, p); return Enumerable.Range(slice.Offset, slice.Length); });
            Check(indices.SequenceEqual(Enumerable.Range(0, total)), "Pagination loses or repeats rows");
        }
    });
    Test("parallel and serial scans match every entry and file timestamp", () =>
    {
        string scope = Path.Combine(temp, "parallel");
        for (int d = 0; d < 72; d++)
        {
            string folder = Path.Combine(scope, "目录-" + d, "nested");
            Directory.CreateDirectory(folder);
            for (int f = 0; f < 24; f++)
            {
                string file = Path.Combine(folder, $"文件-{f}.bin");
                File.WriteAllBytes(file, new byte[(d * 7 + f * 11) % 701]);
                File.SetLastWriteTimeUtc(file, new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc).AddMinutes(f));
            }
        }
        // Fix directory timestamps too; filesystem creation updates may otherwise settle between scans.
        foreach (string directory in Directory.EnumerateDirectories(scope, "*", SearchOption.AllDirectories).Append(scope))
            Directory.SetLastWriteTimeUtc(directory, new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        var serial = new DiskScanner(1).Scan(scope, null, CancellationToken.None);
        var reference = serial.Root.Descendants().Prepend(serial.Root).OrderBy(e => e.Path, StringComparer.Ordinal)
            .Select(e => (e.Path, e.Name, e.IsDirectory, e.Size, e.FileCount, e.FolderCount, e.Modified, e.Incomplete, e.Extension)).ToArray();
        for (int repeat = 0; repeat < 4; repeat++)
        {
            ScanProgress? latest = null;
            var parallel = new DiskScanner(repeat % 2 == 0 ? 8 : 16).Scan(scope, new InlineProgress(p =>
            {
                if (latest != null) Check(p.Files >= latest.Files && p.Folders >= latest.Folders && p.Bytes >= latest.Bytes, "Progress went backwards");
                latest = p;
            }), CancellationToken.None);
            var actual = parallel.Root.Descendants().Prepend(parallel.Root).OrderBy(e => e.Path, StringComparer.Ordinal)
                .Select(e => (e.Path, e.Name, e.IsDirectory, e.Size, e.FileCount, e.FolderCount, e.Modified, e.Incomplete, e.Extension)).ToArray();
            Check(reference.SequenceEqual(actual), "Parallel metadata/totals differ from serial: " +
                string.Join("; ", reference.Zip(actual).Where(pair => pair.First != pair.Second).Take(3).Select(pair => $"expected {pair.First}; actual {pair.Second}; timestamp ticks {pair.First.Modified.Ticks}/{pair.Second.Modified.Ticks}")));
            Check(parallel.Root.FileCount == 1728 && parallel.Root.FolderCount == 144, "Lost or duplicated entries");
            Check(latest != null && latest.Bytes == parallel.Root.Size && latest.Files == 1728 && latest.Folders == 144, "Final parallel progress mismatch");
            foreach (var directory in parallel.Root.Descendants().Prepend(parallel.Root).Where(e => e.IsDirectory))
                Check(directory.Children.Select(e => e.Size).SequenceEqual(directory.Children.Select(e => e.Size).OrderDescending()), "Parallel children unsorted");
        }
        foreach (var file in serial.Root.Descendants().Where(e => !e.IsDirectory))
            Check(file.Modified == File.GetLastWriteTime(file.Path), "Enumeration timestamp differs from FileInfo");
    });
    Test("cancelling active parallel workers stops without leaving a blocked queue", () =>
    {
        string scope = Path.Combine(temp, "parallel");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var reachedWorker = new ManualResetEventSlim();
        var task = Task.Run(() =>
        {
            try
            {
                new DiskScanner().Scan(scope, new InlineProgress(p =>
                {
                    // Root is also a pool worker. Wait for published work, rather than assuming
                    // a child-specific progress report survives the 100 ms throttle.
                    if (p.CurrentPath == scope && p.Folders == 0) Thread.Sleep(120);
                    else
                    {
                        reachedWorker.Set();
                        cancellation.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(5));
                    }
                }), cancellation.Token);
                throw new Exception("Active worker cancellation ignored");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        });
        Check(reachedWorker.Wait(TimeSpan.FromSeconds(5)), "No worker reached cancellation checkpoint");
        cancellation.Cancel();
        Check(task.Wait(TimeSpan.FromSeconds(3)), "Parallel cancellation left workers blocked");
        // A new scan after cancellation must be independent of abandoned state.
        Check(new DiskScanner().Scan(scope, null, CancellationToken.None).Root.FileCount == 1728, "Subsequent scan corrupted");
    });
    Test("queued directory disappearance records an issue and preserves siblings", () =>
    {
        string scope = Path.Combine(temp, "parallel-missing");
        for (int d = 0; d < 32; d++)
        {
            string child = Path.Combine(scope, "child-" + d);
            Directory.CreateDirectory(child); File.WriteAllBytes(Path.Combine(child, "data.bin"), new byte[19]);
        }
        string? removed = null;
        // Other tests exercise concurrency; this fault injection needs deterministic start timing.
        var changed = new DiskScanner(1).Scan(scope, new InlineProgress(p =>
        {
            if (p.CurrentPath == scope && removed == null) Thread.Sleep(120);
            else if (p.CurrentPath != scope && removed == null)
            {
                removed = p.CurrentPath;
                File.Delete(Path.Combine(removed, "data.bin")); Directory.Delete(removed);
            }
        }), CancellationToken.None);
        Check(removed != null && changed.Skipped == 1 && changed.Issues.Count == 1 && changed.Issues[0].Path == removed, "Missing-directory issue lost");
        Check(changed.Root.FileCount == 31 && changed.Root.Size == 31 * 19 && changed.Root.Incomplete, "Sibling totals or incomplete flag lost");
    });
    Test("parallel workers count all skipped junctions exactly once", () =>
    {
        string scope = Path.Combine(temp, "parallel-links");
        var links = new List<string>();
        try
        {
            for (int d = 0; d < 16; d++)
            {
                string child = Path.Combine(scope, "child-" + d); Directory.CreateDirectory(child);
                File.WriteAllBytes(Path.Combine(child, "data.bin"), new byte[23]);
                string link = Path.Combine(child, "loop");
                var start = new System.Diagnostics.ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (string arg in new[] { "/c", "mklink", "/J", link, scope }) start.ArgumentList.Add(arg);
                using var process = System.Diagnostics.Process.Start(start)!; process.WaitForExit();
                Check(process.ExitCode == 0, "Parallel test junction creation failed"); links.Add(link);
            }
            for (int repeat = 0; repeat < 3; repeat++)
            {
                var live = new LiveScanSession();
                var linked = new DiskScanner().Scan(scope, null, CancellationToken.None, live);
                Check(linked.Root.FileCount == 16 && linked.Root.Size == 368 && linked.Root.FolderCount == 16, "Parallel link traversal or missing file");
                Check(linked.Skipped == 16 && linked.Issues.Count == 16 && linked.Issues.Select(i => i.Path).Distinct().Count() == 16 && linked.Root.Incomplete, "Concurrent issue recording mismatch");
                var preview = live.Capture(null, CancellationToken.None)!;
                Check(preview.Skipped == 16 && preview.Root.Incomplete && preview.Root.Size == 368, "Live skip/incomplete statistics lost");
            }
            try { new DiskScanner().Scan(links[0], null, CancellationToken.None); throw new Exception("Root junction accepted"); }
            catch (IOException) { }
        }
        finally { foreach (string link in links) Directory.Delete(link); }
    });
    Test("worker exceptions propagate without deadlocking other readers", () =>
    {
        string scope = Path.Combine(temp, "parallel");
        int failed = 0;
        var task = Task.Run(() =>
        {
            try
            {
                new DiskScanner().Scan(scope, new InlineProgress(p =>
                {
                    if (p.CurrentPath == scope && p.Folders == 0) Thread.Sleep(120);
                    else if (Interlocked.Exchange(ref failed, 1) == 0) throw new InvalidOperationException("test-worker-failure");
                }), CancellationToken.None);
                throw new Exception("Expected worker failure");
            }
            catch (InvalidOperationException ex) when (ex.Message == "test-worker-failure") { }
        });
        Check(task.Wait(TimeSpan.FromSeconds(5)) && failed == 1, "Worker fault left the queue blocked");
    });
    Test("scan concurrency bounds are explicit", () =>
    {
        foreach (int count in new[] { -1, 0, 17 })
        {
            try { _ = new DiskScanner(count); throw new Exception("Invalid worker count accepted"); }
            catch (ArgumentOutOfRangeException) { }
        }
    });
    Test("file nodes share an empty collection and scanner paths/extension storage", () =>
    {
        var source = new DiskScanner().Scan(root, null, CancellationToken.None).Root;
        var files = source.Descendants().Where(e => !e.IsDirectory).ToList();
        var listField = typeof(DiskEntry).GetField("children", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var pathField = typeof(DiskEntry).GetField("storedPath", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        foreach (var file in files)
        {
            Check(file.Children.Count == 0 && listField.GetValue(file) == null, "File allocated an empty child list");
            Check(pathField.GetValue(file) == null && file.Path == Path.Combine(file.Parent!.Path, file.Name), "File retains a full path or lost its path");
        }
        Check(ReferenceEquals(files[0].Children, files[1].Children), "Empty child collections are not shared");
        var many = new DiskScanner().Scan(Path.Combine(temp, "parallel"), null, CancellationToken.None).Root.Descendants().Where(e => !e.IsDirectory).ToList();
        Check(many.All(e => ReferenceEquals(e.Extension, many[0].Extension)), "Repeated extensions were not shared");
        var sameParent = many.Where(e => e.Parent == many[0].Parent).Take(2).ToArray();
        _ = DiskEntry.ComparePath(sameParent[0], sameParent[1]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) _ = DiskEntry.ComparePath(sameParent[0], sameParent[1]);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "Same-directory comparison allocated paths");
        for (int i = 1; i < many.Count; i += 101)
            Check(Math.Sign(DiskEntry.ComparePath(many[0], many[i])) == Math.Sign(StringComparer.OrdinalIgnoreCase.Compare(many[0].Path, many[i].Path)), "Path comparison changed order");
        _ = DiskEntry.ComparePath(many[0], many[^1]);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) _ = DiskEntry.ComparePath(many[0], many[^1]);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "Cross-directory comparison allocated paths");
    });
    Test("preview appears before completion and held snapshots never mutate", () =>
    {
        string scope = Path.Combine(temp, "live-flat"); Directory.CreateDirectory(scope);
        for (int i = 0; i < 1105; i++) File.WriteAllBytes(Path.Combine(scope, $"item-{i:0000}.txt"), new byte[i % 23]);
        var live = new LiveScanSession(); ScanPreview? first = null;
        var final = new DiskScanner(1).Scan(scope, new InlineProgress(p =>
        {
            if (p.Files == 0) Thread.Sleep(120);
            else if (first == null && p.Files < 1105) first = live.Capture(null, CancellationToken.None);
        }), CancellationToken.None, live);
        Check(first != null && first.Directory.FileCount > 0 && first.Directory.FileCount < final.Root.FileCount, "No partial result before completion");
        int heldCount = first!.Directory.Children.Count; long heldBytes = first.Directory.Size;
        var completed = live.Capture(null, CancellationToken.None)!;
        Check(completed.Truncated && completed.DiscoveredChildren == 1105 && completed.Directory.Children.Count == 1000, "Preview limit/truncation mismatch");
        Check(completed.Directory.Size == final.Root.Size && completed.Directory.FileCount == 1105, "Completed preview totals mismatch");
        Check(first.Directory.Children.Count == heldCount && first.Directory.Size == heldBytes, "Published snapshot was mutated");
        Check(!ReferenceEquals(completed.Directory, final.Root) && !ReferenceEquals(completed.Directory.Children[0], final.Root.Children[0]), "Preview exposes mutable scan entries");
    });
    Test("preview supports nested browsing, parent paths and rejects outside paths", () =>
    {
        string scope = Path.Combine(temp, "parallel"); var live = new LiveScanSession();
        var final = new DiskScanner().Scan(scope, null, CancellationToken.None, live);
        string nested = Path.Combine(scope, "目录-5", "nested");
        var preview = live.Capture(nested, CancellationToken.None)!;
        Check(preview.Directory.Path == nested && preview.Directory.Parent!.Name == "目录-5" && preview.Root.Path == scope, "Preview ancestry mismatch");
        Check(preview.Directory.Children.Count == 24 && preview.Directory.FileCount == 24 && !preview.Truncated, "Nested preview lost files");
        Check(preview.Directory.Children.All(c => c.Parent == preview.Directory && File.Exists(c.Path)), "Preview file paths broken");
        Check(preview.Root.Size == final.Root.Size && preview.Directory.Size == final.Root.FindDirectory(nested)!.Size, "Nested snapshot totals differ");
        Check(live.Capture(temp, CancellationToken.None) == null && live.Capture(Path.Combine(scope, "missing"), CancellationToken.None) == null, "Invalid preview path accepted");
        Check(live.Capture(preview.Directory.Children[0].Path, CancellationToken.None) == null, "File accepted as preview directory");
    });
    Test("parallel scanning and preview queries safely run together", () =>
    {
        string scope = Path.Combine(temp, "parallel"); var live = new LiveScanSession();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var attached = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var scanTask = Task.Run(() => new DiskScanner().Scan(scope, new InlineProgress(p =>
        {
            if (p.Files == 0 && p.Folders == 0) { attached.Set(); Check(release.Wait(TimeSpan.FromSeconds(5)), "Preview test gate timed out"); }
        }), stop.Token, live));
        Check(attached.Wait(TimeSpan.FromSeconds(5)), "Scanner did not attach preview root");
        int snapshots = 0;
        try
        {
            release.Set();
            do
            {
                var snapshot = live.Capture(null, stop.Token)!;
                var query = ViewQuery.Build(new(snapshot.Directory, ViewMode.Folder), stop.Token);
                Check(query.Rows.Count <= 1000 && snapshot.Directory.Children.All(c => c.Parent == snapshot.Directory), "Unsafe/big preview");
                Check(query.VisibleBytes <= snapshot.Directory.Size, "Preview area exceeds displayed total");
                snapshots++;
            } while (!scanTask.IsCompleted && snapshots < 200);
            var result = scanTask.GetAwaiter().GetResult();
            Check(snapshots > 0 && result.Root.FileCount == 1728 && result.Root.FolderCount == 144, "Concurrent snapshots corrupted scan");
        }
        finally { release.Set(); stop.Cancel(); }
    });
    Test("preview cancellation and empty sessions have explicit behavior", () =>
    {
        var live = new LiveScanSession(); Check(live.Capture(null, CancellationToken.None) == null, "Unattached session produced a snapshot");
        using var stop = new CancellationTokenSource(); stop.Cancel();
        try { live.Capture(null, stop.Token); throw new Exception("Preview cancellation ignored"); } catch (OperationCanceledException) { }
        string scope = Path.Combine(root, "图片", "空目录");
        new DiskScanner().Scan(scope, null, CancellationToken.None, live);
        var empty = live.Capture(null, CancellationToken.None)!;
        Check(empty.Directory.Size == 0 && empty.DiscoveredChildren == 0 && !empty.Truncated, "Empty preview mismatch");
        try { new DiskScanner().Scan(scope, null, CancellationToken.None, live); throw new Exception("Live session reused silently"); } catch (InvalidOperationException) { }
    });
    Test("allocation-free path ordering matches full paths across prefixes and Unicode", () =>
    {
        var scope = new DiskEntry(Path.Combine(temp, "path-order"), true);
        var entries = new List<DiskEntry>();
        foreach (string directoryName in new[] { "A", "A-child", "A0", "aZ", "中文", "𐐀", "𐐨", "目录" })
        {
            var directory = DiskEntry.FromName(directoryName, true, scope, "文件夹");
            entries.Add(directory);
            foreach (string name in new[] { "a.txt", "A.txt", "中文.txt", "𐐀.txt", "𐐨.txt", "z" })
                entries.Add(DiskEntry.FromName(name, false, directory, DiskEntry.ExtensionOf(name)));
        }
        foreach (var a in entries)
        foreach (var b in entries)
            Check(Math.Sign(DiskEntry.ComparePath(a, b)) == Math.Sign(StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path)), "Prefix/Unicode path ordering differs from the full path");
    });
    Console.WriteLine($"\nAll {passed} tests passed.");
    return 0;
}
catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
finally
{
    string tempBase = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!Path.GetFullPath(temp).StartsWith(tempBase + "DiskAtlas-tests-", StringComparison.OrdinalIgnoreCase)) throw new Exception("Unsafe cleanup target");
    Directory.Delete(temp, true);
}

sealed class InlineProgress(Action<ScanProgress> action) : IProgress<ScanProgress>
{
    public void Report(ScanProgress value) => action(value);
}


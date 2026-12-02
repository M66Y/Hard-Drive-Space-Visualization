using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using DiskAtlas.SoftwareAnalysis;

namespace DiskAtlas;

internal sealed partial class MainForm
{
    private readonly ActionButton chooseSoftware = new("＋  选择软件", true) { Dock = DockStyle.Fill };
    private readonly ActionButton softwareBack = new("软件概览") { Dock = DockStyle.Fill, Visible = false };
    private readonly SoftwareOverviewPanel softwarePanel = new();
    private readonly List<string> softwareUserLocations = [];
    private SoftwareWorkspaceHost? workspaceHost;
    private WallpaperTable? scanWorkspace;
    private ColumnStyle? softwareBackColumn;
    private SoftwareOverview? selectedSoftware;
    private bool softwareOverviewActive, discoveringSoftware;
    private long softwareDiscoveryGeneration;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, IReadOnlyList<string>, string?, Task<SoftwareOverview>> SoftwareDiscoveryRunner { get; init; } = DiscoverSoftwareOnSta;
    private readonly bool softwareReviewEnabled;
    private readonly SoftwareDataReviewSession softwareReviewSession;
    private SoftwareDataReviewDialog? softwareReviewDialog;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsSoftwareOverviewVisible => softwareOverviewActive;

    private void ConfigureSoftwareEntry()
    {
        chooseSoftware.Click += async (_, _) => await ChooseSoftware();
        softwareBack.Click += (_, _) => ShowSoftwareOverview();
        softwarePanel.BackgroundSettings.Enabled = backgroundSettings.Enabled;
        softwarePanel.Diagnostics.Enabled = diagnosticsButton.Enabled;
        backgroundSettings.EnabledChanged += (_, _) => softwarePanel.BackgroundSettings.Enabled = backgroundSettings.Enabled;
        diagnosticsButton.EnabledChanged += (_, _) => softwarePanel.Diagnostics.Enabled = diagnosticsButton.Enabled;
        softwarePanel.BackgroundSettings.Click += (_, _) => EditBackground();
        softwarePanel.Diagnostics.Click += (_, _) => OpenDiagnostics();
        softwarePanel.LocationRequested += async location => await AnalyzeSoftwareLocation(location);
        softwarePanel.AddLocationRequested += async () => await AddSoftwareLocation();
        softwarePanel.RemoveLocationRequested += async location => await RemoveSoftwareLocation(location);
        softwarePanel.ChooseSoftwareRequested += async () => await ChooseSoftware();
        softwarePanel.ChooseFolderRequested += async () => await ChooseFolder();
        softwarePanel.BackToFolderRequested += () => ShowScanWorkspace();
        softwarePanel.EnableReviewEntry(softwareReviewEnabled);
        softwarePanel.ReviewLocationRequested += async cancelRequested =>
        {
            if (cancelRequested) InvalidateSoftwareReview();
            else await AnalyzeSoftwareData();
        };
        softwarePanel.SelectedLocationChanged += InvalidateSoftwareReview;
    }

    private async Task ChooseSoftware()
    {
        if (scanCancellation != null || discoveringSoftware) return;
        InvalidateSoftwareReview();
        using var dialog = new OpenFileDialog
        {
            Title = "选择要分析的软件入口",
            Filter = "程序或快捷方式 (*.exe;*.lnk)|*.exe;*.lnk|程序 (*.exe)|*.exe|快捷方式 (*.lnk)|*.lnk",
            CheckFileExists = true,
            Multiselect = false,
            DereferenceLinks = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await SelectSoftwareEntry(dialog.FileName);
    }

    private Task SelectSoftwareEntry(string selection) =>
        DiscoverSoftwareCore(selection, softwareUserLocations.ToArray(), selectedSoftware?.ExecutablePath);

    private async Task AddSoftwareLocation()
    {
        if (scanCancellation != null || discoveringSoftware || selectedSoftware == null) return;
        InvalidateSoftwareReview();
        if (softwareUserLocations.Count >= 16)
        {
            MessageBox.Show(this, "补充位置上限：16", "软件占用", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dialog = new FolderBrowserDialog { Description = "补充与这款软件有关的位置", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (selectedSoftware.Locations.Any(location => SameLocation(location.Path, dialog.SelectedPath))) return;
        var updated = softwareUserLocations.Append(dialog.SelectedPath).ToArray();
        await DiscoverSoftware(selectedSoftware.ExecutablePath, updated);
    }

    private Task DiscoverSoftware(string selection, IReadOnlyList<string> userLocations) =>
        DiscoverSoftwareCore(selection, userLocations, null);

    private bool CanRemoveSoftwareLocation(SoftwareLocation location) =>
        selectedSoftware?.Locations.Any(item => ReferenceEquals(item, location)) == true &&
        location.Kind is not (SoftwareLocationKind.EntryDirectory or SoftwareLocationKind.InstallDirectory) &&
        softwareUserLocations.Any(path => SameLocation(path, location.Path));

    private async Task RemoveSoftwareLocation(SoftwareLocation location)
    {
        if (scanCancellation != null || discoveringSoftware || !CanRemoveSoftwareLocation(location)) return;
        string executable = selectedSoftware!.ExecutablePath;
        var remaining = softwareUserLocations.Where(path => !SameLocation(path, location.Path)).ToArray();
        // Reclassify the remaining user and installation sources before publishing.
        // The existing scan remains available independently of this association.
        await DiscoverSoftware(executable, remaining);
    }

    private async Task DiscoverSoftwareCore(string selection, IReadOnlyList<string> userLocations, string? locationsOwner)
    {
        if (discoveringSoftware || scanCancellation != null) return;
        InvalidateSoftwareReview();
        discoveringSoftware = true;
        long generation = ++softwareDiscoveryGeneration;
        bool chooseWasEnabled = choose.Enabled, refreshWasEnabled = refresh.Enabled;
        string chooseSoftwareText = chooseSoftware.Text;
        UpdateSoftwareReviewAvailability();
        choose.Enabled = refresh.Enabled = chooseSoftware.Enabled = false;
        chooseSoftware.Text = "识别中…";
        softwarePanel.SetDiscoveryBusy(true);
        try
        {
            // Shell shortcut COM objects need an STA apartment. Registry and file
            // queries also stay off the UI thread while the prior result remains usable.
            SoftwareOverview overview = await SoftwareDiscoveryRunner(selection, userLocations, locationsOwner);
            if (IsDisposed || Disposing || generation != softwareDiscoveryGeneration) return;
            softwareUserLocations.Clear();
            if (locationsOwner == null || SameLocation(locationsOwner, overview.ExecutablePath))
                softwareUserLocations.AddRange(userLocations);
            selectedSoftware = overview;
            softwarePanel.SetRemovableLocations(overview.Locations.Where(CanRemoveSoftwareLocation).Select(location => location.Path));
            softwarePanel.SetOverview(overview);
            ShowSoftwareOverview();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or InvalidOperationException or COMException or SecurityException or Win32Exception)
        {
            if (!IsDisposed && !Disposing && generation == softwareDiscoveryGeneration)
                MessageBox.Show(this, SoftwareDiscoveryErrorText(error),
                    "软件占用", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally
        {
            discoveringSoftware = false;
            if (!IsDisposed && !Disposing)
            {
                choose.Enabled = chooseWasEnabled;
                refresh.Enabled = refreshWasEnabled;
                chooseSoftware.Enabled = scanCancellation == null;
                chooseSoftware.Text = chooseSoftwareText;
                softwarePanel.SetDiscoveryBusy(false);
                UpdateSoftwareReviewAvailability();
            }
        }
    }

    internal static string SoftwareDiscoveryErrorText(Exception error)
    {
        if (error is ArgumentException && error.Message.StartsWith("选择的程序或快捷方式不可访问。", StringComparison.Ordinal))
            return "程序或快捷方式不可访问";
        if (error is ArgumentException && (error.Message.StartsWith("快捷方式的本地 EXE 目标不可访问。", StringComparison.Ordinal) ||
            error.Message.StartsWith("快捷方式没有可用的本地程序目标。", StringComparison.Ordinal)))
            return "快捷方式目标不可访问";
        if (error is ArgumentException && error.Message.StartsWith("无法读取快捷方式的程序目标。", StringComparison.Ordinal))
            return "无法读取快捷方式";
        if (error is ArgumentException && error.Message.StartsWith("请选择 EXE 程序或指向 EXE 的快捷方式。", StringComparison.Ordinal))
            return "入口格式无效 · 支持本地 EXE / 快捷方式";
        if (error is ArgumentException && error.Message.StartsWith("所选 EXE 位于下载、桌面等公共目录。", StringComparison.Ordinal))
            return "目录范围过大 · 需要软件专用目录";
        if (error is ArgumentException && error.Message.StartsWith("选择的程序目录不可安全扫描", StringComparison.Ordinal))
            return "目录范围过大或包含链接";
        return "无法识别软件入口或位置";
    }

    private static Task<SoftwareOverview> DiscoverSoftwareOnSta(string selection, IReadOnlyList<string> userLocations, string? locationsOwner)
    {
        var completion = new TaskCompletionSource<SoftwareOverview>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try { completion.SetResult(SoftwareLocationDiscovery.Discover(selection, userLocations, locationsOwner)); }
            catch (Exception error) { completion.SetException(error); }
        }) { IsBackground = true, Name = "AsukaLens software location discovery" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task;
    }

    private async Task AnalyzeSoftwareLocation(SoftwareLocation location)
    {
        if (scanCancellation != null || discoveringSoftware || selectedSoftware == null || !location.CanScan ||
            !selectedSoftware.Locations.Contains(location)) return;
        if (!SoftwarePathSafety.IsSafeExistingDirectory(location.Path))
        {
            softwarePanel.SetLocationScanState(location.Path, "失败");
            MessageBox.Show(this, "位置不可访问或不可扫描", "软件占用",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        softwarePanel.SetLocationScanState(location.Path, "扫描中");
        ShowScanWorkspace();
        ScanResult? before = scan;
        await ScanFolder(location.Path);
        if (IsDisposed || Disposing) return;
        if (ReferenceEquals(scan, before) || scan == null || !SameLocation(scan.Root.Path, location.Path))
            ShowSoftwareOverview();
    }

    private static bool SameLocation(string left, string right) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), StringComparison.OrdinalIgnoreCase);

    private void RecordSoftwareLocationResult(ScanResult result)
    {
        InvalidateSoftwareReview();
        // Rediscovering the same executable (for example when adding a location)
        // clears the last clicked tile. The overview owns eligibility by root,
        // so a subsequent refresh still updates that root's numeric summary.
        softwarePanel.SetLocationResult(result.Root.Path, result);
        UpdateSoftwareReviewAvailability();
    }

    private void RecordSoftwareLocationInterrupted(string path, string state)
    {
        softwarePanel.SetLocationScanState(path, state);
    }

    private void ShowSoftwareOverview()
    {
        if (selectedSoftware == null || scanCancellation != null || workspaceHost == null || scanWorkspace == null) return;
        softwareOverviewActive = true;
        UpdateSoftwareReviewAvailability();
        softwarePanel.HasFolderResult = scan != null;
        scanWorkspace.Visible = false;
        softwarePanel.Visible = true;
        softwarePanel.BringToFront();
        navigation.SelectedIndex = -1;
        navigation.WorkspaceEnabled = false;
        navigation.RootName = selectedSoftware.DisplayName;
        navigation.RootPath = "软件占用概览";
        navigation.Invalidate();
        workspaceHost.Invalidate(true);
    }

    private void ShowScanWorkspace()
    {
        if (workspaceHost == null || scanWorkspace == null) return;
        // Returning to the existing folder abandons a pending discovery. Its
        // STA read still finishes, but cannot reopen the overview or show a late error.
        if (discoveringSoftware) softwareDiscoveryGeneration++;
        if (softwareOverviewActive || softwareReviewSession.IsBusy) InvalidateSoftwareReview();
        softwareOverviewActive = false;
        softwarePanel.Visible = false;
        scanWorkspace.Visible = true;
        scanWorkspace.BringToFront();
        navigation.WorkspaceEnabled = true;
        navigation.SelectedIndex = mode;
        navigation.RootName = scan?.Root.Name ?? "尚未选择文件夹";
        navigation.RootPath = scan?.Root.Path ?? "未扫描";
        navigation.Invalidate();
        softwareBack.Visible = selectedSoftware != null;
        if (softwareBackColumn != null) softwareBackColumn.Width = selectedSoftware == null ? 0 : 116 * DeviceDpi / 96f;
        workspaceHost.Invalidate(true);
    }

    private void ExitSoftwareAnalysis()
    {
        if (selectedSoftware == null && !softwareOverviewActive) return;
        InvalidateSoftwareReview();
        selectedSoftware = null;
        softwareUserLocations.Clear();
        softwarePanel.ClearOverview();
        ShowScanWorkspace();
    }

    private SoftwareDataReviewContext? CurrentSoftwareReviewContext()
    {
        if (!softwareReviewEnabled || !softwareOverviewActive || selectedSoftware == null || scan == null || scanCancellation != null ||
            discoveringSoftware || showingPreview || softwarePanel.SelectedLocation is not { CanScan: true } location ||
            !selectedSoftware.Locations.Any(item => ReferenceEquals(item, location)) ||
            !softwarePanel.HasScanSummary(location.Path) ||
            !SameLocation(location.Path, scan.Root.Path)) return null;
        // No real product mapping has been validated yet. Empty identity/rules
        // deliberately leave uses unknown instead of guessing from names.
        return new(selectedSoftware, location, scan, softwareReviewSession.Generation, "", 1);
    }

    private void UpdateSoftwareReviewAvailability()
    {
        if (IsDisposed || Disposing) return;
        softwarePanel.SetReviewState(CurrentSoftwareReviewContext()?.Location.Path, softwareReviewSession.IsBusy);
    }

    private void InvalidateSoftwareReview()
    {
        softwareReviewSession.Invalidate();
        if (softwareReviewDialog is { IsDisposed: false } dialog) dialog.InvalidateAndClose();
        UpdateSoftwareReviewAvailability();
    }

    private bool IsCurrentSoftwareReview(SoftwareDataReviewResult review) =>
        !IsDisposed && !Disposing && CurrentSoftwareReviewContext() is { } currentContext && review.IsCurrent(currentContext);

    private async Task AnalyzeSoftwareData()
    {
        if (CurrentSoftwareReviewContext() is not { } context) return;
        Task<SoftwareDataReviewResult?> request = softwareReviewSession.ReviewAsync(context, []);
        UpdateSoftwareReviewAvailability();
        try
        {
            var review = await request;
            if (review == null || !IsCurrentSoftwareReview(review)) return;
            UpdateSoftwareReviewAvailability();
            using var dialog = new SoftwareDataReviewDialog(review, BackgroundImage, BackgroundCrop,
                HasCustomBackground, DisplayOptions.BackgroundStrength);
            softwareReviewDialog = dialog;
            try
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedEntry is not { } entry ||
                    !IsCurrentSoftwareReview(review)) return;
                ApplySoftwareReviewAction(review, entry, dialog.RequestedAction);
            }
            finally { if (ReferenceEquals(softwareReviewDialog, dialog)) softwareReviewDialog = null; }
        }
        finally { UpdateSoftwareReviewAvailability(); }
    }

    private void ApplySoftwareReviewAction(SoftwareDataReviewResult review, DiskEntry entry, SoftwareDataReviewAction action)
    {
        if (!IsCurrentSoftwareReview(review)) return;
        if (action == SoftwareDataReviewAction.Browse && entry.IsDirectory)
        {
            ShowScanWorkspace();
            OpenDirectory(entry);
        }
        else if (action == SoftwareDataReviewAction.Details)
        {
            var item = new MapItem(entry.Name, entry.Bytes(metric), entry, FileKinds.Category(entry.Extension),
                UnknownFiles: metric == SizeMetric.Allocated ? entry.UnknownAllocationFiles : 0);
            using var details = new SelectionDetailsDialog(SelectionDetails.Create(item, metric, 0, "当前已扫描软件位置 · 用途尚未核定"));
            if (details.ShowDialog(this) != DialogResult.OK || !IsCurrentSoftwareReview(review)) return;
            ShowScanWorkspace();
            if (entry.IsDirectory) OpenDirectory(entry);
            else { SelectItem(item, false); RevealSelection(); }
        }
        else if (action == SoftwareDataReviewAction.Reveal)
        {
            ShowScanWorkspace();
            SelectItem(new(entry.Name, entry.Bytes(metric), entry, FileKinds.Category(entry.Extension)), false);
            RevealSelection();
        }
    }

    // A new host paints the same whole-window wallpaper coordinates while only
    // one of the ordinary scan view and the software overview is visible.
    private sealed class SoftwareWorkspaceHost : Panel
    {
        public SoftwareWorkspaceHost()
        {
            BackColor = Color.Transparent;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) =>
            Wallpaper.Paint(this, e.Graphics, 42, WallpaperSurface.Ambient);
    }
}

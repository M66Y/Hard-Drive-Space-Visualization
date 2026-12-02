using System.Diagnostics;
using System.Runtime.InteropServices;
using DiskAtlas.SoftwareAnalysis;

namespace DiskAtlas;

internal sealed partial class MainForm : Form, IWallpaperView
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, IProgress<ScanProgress>, CancellationToken, LiveScanSession, ScanResult>? ScanRunner { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, IProgress<ScanProgress>?, CancellationToken, ScanResult>? FastScanRunner { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool NtfsFastEnabled { get => ntfsFast.Checked; set => ntfsFast.Checked = value; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<bool>? FastScanConfirmation { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool NativeLayoutHoldEnabled
    {
        get => layoutPresentation?.NativeLayoutHoldEnabled ?? true;
        set { if (layoutPresentation != null) layoutPresentation.NativeLayoutHoldEnabled = value; }
    }
    private bool changingFastChoice;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Action<DiskActivityUpdate>, DiskActivityMonitor>? ActivityMonitorFactory { get; set; }
    internal readonly WallpaperRaster WallpaperRaster = new();
    internal RenderSession? Rendering { get; private set; }
    private DibWindowCoverage? dibCoverage;
    private OpaqueWindowRedirect? opaqueRedirect;
    private CompositionBackdrop? compositionBackdrop;
    private bool compositionReady, compositionShown;
    internal CompositionBackdrop? CompositionBackdrop => compositionBackdrop;
    internal OpaqueWindowRedirect? OpaqueRedirect => opaqueRedirect;
    internal MainSurfaceStyle SurfaceStyle { get; private set; } = MainSurfaceStyle.Airy;
    internal void ApplyStageOnePreview(string variant)
    {
        if (IsHandleCreated || Visible) throw new InvalidOperationException("Choose the preview surface before creating the window handle.");
        SurfaceStyle = variant switch { "a" => MainSurfaceStyle.Clear, "b" => MainSurfaceStyle.Airy, _ => throw new ArgumentException("Unknown surface preview.", nameof(variant)) };
    }
    internal BackgroundView BackgroundCrop { get; private set; } = BackgroundView.Default;
    BackgroundView IWallpaperView.BackgroundCrop => BackgroundCrop;
    bool IWallpaperView.HasCustomBackground => HasCustomBackground;
    int IWallpaperView.BackgroundStrength => DisplayOptions.BackgroundStrength;
    internal bool HasCustomBackground { get; private set; }
    private readonly string backgroundSettingsPath;
    private readonly DiagnosticService? diagnostics;
    private DiagnosticsDialog? diagnosticsWindow;
    private readonly ActionButton diagnosticsButton = new("诊断") { Dock = DockStyle.Fill, Subtle = true };
    private Color automaticBackgroundAccent = Theme.DefaultAccent;
    private readonly ActionButton backgroundSettings = new("背景设置") { Dock = DockStyle.Fill, Subtle = true };
    private readonly ScanCoordinator coordinator = new();
    private readonly ComboBox strategyCombo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Surface, ForeColor = Theme.Text };
    private readonly ComboBox metricCombo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Surface, ForeColor = Theme.Text };
    private readonly RoundedToggle ntfsFast = new() { Text = "NTFS 快扫", AccessibleName = "NTFS 快扫（实验）", AutoSize = false, Dock = DockStyle.Fill, Font = Theme.Font(Theme.BodyFontSize), Margin = Padding.Empty };
    private readonly Label refreshInfo = LabelOf("首次完整扫描，刷新时自动检查变化", Theme.CaptionFontSize, false, true);
    private readonly ToolTip scanTip = AppToolTips.Create();
    private readonly Font filePathFont = Theme.Font(Theme.CaptionFontSize);
    private SizeMetric metric;
    private bool changingMetric, forceFullNext;
    private readonly NavigationPanel navigation = new() { Dock = DockStyle.Fill };
    private readonly TreemapControl map = new() { Dock = DockStyle.Fill };
    private readonly ActionButton choose = new("＋  选择文件夹", true) { Width = 146, Dock = DockStyle.Fill };
    private readonly ActionButton refresh = new("重新扫描") { Width = 96, Dock = DockStyle.Fill, Enabled = false };
    private readonly ActionButton cancel = new("取消扫描") { Width = 96, Dock = DockStyle.Fill, Visible = false };
    private readonly ActionButton up = new("↑  上一级") { Width = 92, Dock = DockStyle.Fill, Enabled = false };
    private readonly ActionButton home = new("扫描根目录") { Width = 108, Dock = DockStyle.Fill, Enabled = false };
    private readonly ActionButton reveal = new("在资源管理器中定位") { Width = 170, Dock = DockStyle.Fill, Enabled = false };
    private readonly ActionButton selectionDetails = new("详情") { Dock = DockStyle.Fill, Enabled = false, Subtle = true };
    private readonly ActionButton showInList = new("在列表中查看") { Dock = DockStyle.Fill, Visible = false };
    private ColumnStyle? detailActionsColumn, inListActionColumn;
    private readonly ActionButton issues = new("查看未读取项") { Width = 115, Dock = DockStyle.Fill, Visible = false };
    private readonly ActionButton restoreComplete = new("恢复上次完整结果") { Dock = DockStyle.Fill, Visible = false };
    private ColumnStyle? restoreCompleteColumn;
    private RowStyle? footerActionRow, footerShellRow;
    private bool updatingFooterLayout;
    private WallpaperTable? contentLayoutRoot, footerLayoutRoot;
    private LayoutPresentation? layoutPresentation;
    private readonly ActionButton clearType = new("清除类型筛选") { Dock = DockStyle.Fill, Visible = false, Margin = new Padding(0, 14, 12, 12) };
    private ColumnStyle? filterColumn;
    private readonly ActionButton previousPage = new("上一页") { Dock = DockStyle.Fill, Enabled = false };
    private readonly ActionButton nextPage = new("下一页") { Dock = DockStyle.Fill, Enabled = false };
    private readonly Label pageInfo = LabelOf("", Theme.CaptionFontSize, false, true);
    private RowStyle? pagingRow;
    private int pageIndex;
    private string listBaseCaption = "";
    private long viewVersion, selectionRevision;
    private object? selectionOwner;
    private MapItem? pendingViewSelection;
    private object? pendingSelectionOwner;
    private object? SelectionOwner => showingPreview ? liveSession : scan;
    private string scopeDetails = "";
    private bool displayingPreviousResult;
    private bool wasMinimized;
    private bool restoreRepaintQueued;
    private readonly Label mapTitle = LabelOf("空间分布", 12, true);
    private readonly Label mapCaption = LabelOf("", Theme.CaptionFontSize, false, true);
    private readonly Label listTitle = LabelOf("文件与文件夹", 12, true);
    private readonly Label listCaption = LabelOf("", Theme.CaptionFontSize, false, true);
    private readonly SelectionSummaryLabel detailTitle = new() { Font = Theme.Font(Theme.BodyFontSize, FontStyle.Bold) };
    private readonly Label detailPath = LabelOf("", Theme.CaptionFontSize, false, true);
    private readonly Label status = LabelOf("就绪", Theme.CaptionFontSize, false, true);
    private readonly TextBox pathBox = new() { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text, Dock = DockStyle.Fill };
    private readonly TextBox search = new() { PlaceholderText = "搜索名称或扩展名…", BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text, Dock = DockStyle.Fill };
    private readonly ScanProgressControl progressBar = new() { Dock = DockStyle.Fill };
    private readonly DiskActivityPanel activityPanel = new() { Margin = Padding.Empty, SidebarMode = true };
    private DiskActivityDetailsDialog? activityDetails;
    private DiskActivityMonitor? activityMonitor;
    private string? activityPath;
    private bool activitySuspended;
    private readonly System.Windows.Forms.Timer activityClock = new() { Interval = 1000 };
    private readonly CheckBox reduceMotion = new() { Text = "减弱动效", AutoSize = true, Anchor = AnchorStyles.Right, BackColor = Color.Transparent };
    private readonly DataGridView grid = new WallpaperGrid();
    private readonly StatCard totalCard = new() { Title = "当前目录大小", Caption = "文件逻辑大小 · 1024 进制", Highlight = true, Dock = DockStyle.Fill, ShowCaption = false };
    private readonly StatCard filesCard = new() { Title = "文件数量", Caption = "包含所有子文件夹", Dock = DockStyle.Fill, ShowCaption = false };
    private readonly StatCard foldersCard = new() { Title = "子文件夹", Dock = DockStyle.Fill, ShowCaption = false };
    private readonly StatCard timeCard = new() { Title = "扫描用时", Dock = DockStyle.Fill, ShowCaption = false };
    private readonly System.Windows.Forms.Timer searchTimer = new() { Interval = 220 };
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 500 };
    private LiveScanSession? liveSession;
    private bool showingPreview;
    private string? previewDisplayedPath;
    private ScanResult? scan;
    // At most one older complete tree is retained while a partial result is
    // displayed. A new complete result, restoration, or closing releases it.
    private CompleteRecovery? completeRecovery;
    private sealed record CompleteRecovery(ScanResult Result, string? Directory, int Mode, string? Type,
        string Search, string Sort, bool Ascending, SizeMetric Metric, long Minimum = 0, string? LargestType = null);
    private DiskEntry? current;
    private CancellationTokenSource? scanCancellation;
    private CancellationTokenSource? viewCancellation;
    private bool clearingSearch;
    private string? typeFilter;
    private MapItem? selection;
    private int mode;
    private string sortColumn = "size";
    private bool sortAscending;
    private bool updating;

    public MainForm(string? initialPath, bool loadSavedBackground = false, string? backgroundSettingsPath = null, DiagnosticService? diagnostics = null, bool dibCandidate = false, bool opaqueRedirectCandidate = false, bool compositionCandidate = false, bool showCandidateLabel = true,
        bool softwareReviewCandidate = false, SoftwareDataReviewSession? reviewSession = null)
    {
        softwareReviewEnabled = softwareReviewCandidate;
        softwareReviewSession = reviewSession ?? new SoftwareDataReviewSession();
        bool useComposition = compositionCandidate || AppContext.TryGetSwitch("AsukaLens.TestComposition", out bool testComposition) && testComposition;
        if (dibCandidate || opaqueRedirectCandidate || useComposition || AppContext.TryGetSwitch("AsukaLens.TestDib", out bool testDib) && testDib)
        {
            Rendering = new RenderSession(true);
            WallpaperRaster.Session = Rendering;
            dibCoverage = new DibWindowCoverage(this);
            if (useComposition) compositionBackdrop = new CompositionBackdrop(this);
            if(!useComposition && (opaqueRedirectCandidate || AppContext.TryGetSwitch("AsukaLens.TestOpaqueRedirect",out bool testRedirect) && testRedirect))
                opaqueRedirect = new OpaqueWindowRedirect(this,postCreateHost:true);
        }
        this.diagnostics = diagnostics;
        this.backgroundSettingsPath = backgroundSettingsPath ?? BackgroundSettings.PathForUser;
        displaySettingsPath = backgroundSettingsPath == null ? DisplayPreferencesStore.PathForUser : backgroundSettingsPath + ".display.json";
        Text = AppInfo.WindowTitle;
        if (showCandidateLabel)
        {
            if (Rendering != null) Text += " · DIB 候选";
            if (opaqueRedirect != null) Text += " · C56";
            if (compositionBackdrop != null) Text += " · C57";
        }
        if (softwareReviewCandidate) Text += " · 数据用途候选";
        if (Environment.ProcessPath is { } executable) Icon = Icon.ExtractAssociatedIcon(executable);
        Size = new Size(1440, 940);
        MinimumSize = new Size(1120, 780);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        BackgroundImage = Wallpaper.Load();
        ForeColor = Theme.Text;
        AutoScaleMode = AutoScaleMode.None;
        Font = Theme.Font(Theme.BodyFontSize);
        KeyPreview = true;
        DoubleBuffered = true;
        AllowDrop = true;
        BuildInterface();
        ConfigureSoftwareEntry();
        activityPanel.ExpansionChanged += (_, _) =>
        {
            navigation.PerformLayout();
            activityPanel.ResetHistory();
            RefreshDiskActivity();
        };
        activityPanel.DetailsRequested += (_, _) => OpenActivityDetails();
        activityPanel.VisibleChanged += (_, _) => RefreshDiskActivity();
        activityPanel.TargetChanged += (_, _) => RefreshDiskActivity();
        activityPanel.SetMessage("已暂停 · 启用磁盘活动后采样");
        activityClock.Tick += (_, _) => activityPanel.AdvanceClock(DateTimeOffset.UtcNow);
        reduceMotion.Checked = false;
        reduceMotion.CheckedChanged += (_, _) => ApplyMotionPreference();
        ApplyMotionPreference();
        scanTip.SetToolTip(reduceMotion, "减弱按钮、沿边柔光和进度图标动画，保留静态选中状态。本次运行有效。");
        ConfigureGrid();
        metricCombo.AccessibleName = "统计口径";
        metricCombo.AccessibleDescription = "文件大小按路径计数；实际占用按扫描范围内硬链接去重，不等于删除后释放空间。未知占用不按零计算。";
        scanTip.SetToolTip(metricCombo, metricCombo.AccessibleDescription + "\n实际占用只统计文件数据分配，不含目录记录、备用数据流等开销。");
        search.AccessibleName = "搜索当前视图";
        pathBox.AccessibleName = "当前目录路径";
        grid.AccessibleName = "当前视图结果列表";
        foreach (var label in new[] { mapCaption, listCaption, status })
            label.TextChanged += (_, _) => scanTip.SetToolTip(label, label.Text);
        status.TextChanged += (_, _) => UpdateProgressDetails();
        UpdateProgressDetails();
        scanTip.SetToolTip(totalCard, "统计卡始终包含当前目录及全部子目录，不随搜索、类型筛选或列表分页改变。\n实际占用按整个扫描范围去重；共享路径不重复计入，不等于删除后释放空间。");
        scanTip.SetToolTip(filesCard, "包含当前目录及所有子目录中的文件。");
        scanTip.SetToolTip(foldersCard, "包含所有子文件夹；可在空间图或列表中双击进入。");
        scanTip.SetToolTip(timeCard, "扫描总用时。快扫包含授权等待和本次快照清理；详细阶段见扫描详情。");
        strategyCombo.Items.AddRange(["自动", "低占用", "高速"]); strategyCombo.SelectedIndex = 0;
        strategyCombo.SelectedIndexChanged += (_, _) => { if (scanCancellation == null) UpdateStrategyHint(); };
        ntfsFast.CheckedChanged += (_, _) =>
        {
            if (changingFastChoice) return;
            if (ntfsFast.Checked)
            {
                bool accepted = false;
                try { accepted = FastScanConfirmation?.Invoke() ?? FastScanOptIn.Request(this); }
                finally
                {
                    if (!accepted)
                    {
                        changingFastChoice = true;
                        try { ntfsFast.Checked = false; } finally { changingFastChoice = false; }
                    }
                }
            }
            if (scanCancellation == null) UpdateStrategyHint();
        };
        ntfsFast.AccessibleDescription = FastScanOptIn.Explanation;
        scanTip.SetToolTip(ntfsFast, FastScanOptIn.Explanation);
        UpdateStrategyHint();
        metricCombo.Items.AddRange(["文件大小", "实际占用"]); metricCombo.SelectedIndex = 0;
        metricCombo.SelectedIndexChanged += (_, _) => { if (!changingMetric) { metric = (SizeMetric)metricCombo.SelectedIndex; UpdateView(true); } };
        var refreshMenu = Theme.CreateContextMenu();
        refreshMenu.Items.Add("强制完整重新扫描（Ctrl+F5）", null, async (_, _) => await ForceRefresh());
        refreshMenu.Items.Add("最近完成的扫描详情", null, (_, _) => ShowRefreshDetails());
        refresh.ContextMenuStrip = refreshMenu;
        refreshInfo.Click += (_, _) => { if (scanCancellation == null) ShowRefreshDetails(); };
        choose.Click += async (_, _) => await ChooseFolder();
        refresh.Click += async (_, _) => { if (scan != null) await ScanFolder(scan.Root.Path); };
        cancel.Click += (_, _) =>
        {
            scanCancellation?.Cancel(); cancel.Enabled = false;
            status.Text = ntfsFast.Checked ? "正在取消 · 等待本次快照清理后恢复旧结果…" : "正在取消扫描…";
            refreshInfo.Text = ntfsFast.Checked ? "正在取消 · 等待快照清理" : "正在取消扫描…";
        };
        up.Click += (_, _) => { if (current?.Parent != null) OpenDirectory(current.Parent); };
        home.Click += (_, _) =>
        {
            if (showingPreview && current != null)
            {
                var root = current; while (root.Parent != null) root = root.Parent; OpenDirectory(root);
            }
            else if (scan != null) OpenDirectory(scan.Root);
        };
        reveal.Click += (_, _) => ActivateSelection();
        selectionDetails.Click += (_, _) => ShowSelectionDetails();
        showInList.Click += async (_, _) =>
        {
            if (selection?.Entry is { } entry) await NavigateToEntryAsync(entry);
        };
        issues.Click += (_, _) => ShowIssues();
        restoreComplete.Click += (_, _) => RestoreCompleteResult();
        clearType.Click += (_, _) => { typeFilter = largestExtension = null; largestMinimum = 0; UpdateView(true); };
        largestFilter.Click += async (_, _) => await EditLargestFilter();
        previousPage.Click += (_, _) => { PopulatePage(pageIndex - 1); SelectItem(null, false); };
        nextPage.Click += (_, _) => { PopulatePage(pageIndex + 1); SelectItem(null, false); };
        navigation.Navigate += SetMode;
        map.ItemSelected += item => SelectItem(item, true);
        map.ItemActivated += ActivateItem;
        search.TextChanged += (_, _) => { if (!clearingSearch) { searchTimer.Stop(); searchTimer.Start(); } };
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); UpdateView(true); };
        previewTimer.Tick += async (_, _) => { if (liveSession != null && viewCancellation == null) await UpdatePreviewAsync(); };
        KeyDown += HandleKeys;
        DragEnter += (sender, e) => { TryGetDroppedFolder(e, out _); };
        DragDrop += async (_, e) =>
        {
            if (!TryGetDroppedFolder(e, out string path)) return;
            ExitSoftwareAnalysis();
            await ScanFolder(path);
        };
        FormClosing += (_, _) => { InvalidateSoftwareReview(); scanCancellation?.Cancel(); viewCancellation?.Cancel(); filterChoicesCancellation?.Cancel(); activityMonitor?.Dispose(); activityDetails?.Close(); };
        backgroundSettings.Click += (_, _) => EditBackground();
        diagnosticsButton.Enabled = diagnostics != null;
        diagnosticsButton.Click += (_, _) => OpenDiagnostics();
        backgroundSettings.Enabled = !loadSavedBackground;
        Shown += async (_, _) =>
        {
            if (diagnostics != null) await diagnostics.Ready;
            if (IsDisposed || Disposing) return;
            if (loadSavedBackground) { await RestoreSavedDisplay(); if (!IsDisposed && !Disposing) await RestoreSavedBackground(); }
            if (!IsDisposed && !Disposing && scanCancellation == null && scan == null &&
                !string.IsNullOrWhiteSpace(initialPath)) await ScanFolder(initialPath);
        };
    }

    private void PrepareInitialLayout()
    {
        // The handle has its monitor DPI by Load. Finish scaling before the window paints.
        float scale = DeviceDpi / 96f;
        if (Math.Abs(scale - 1) > .01f) Scale(new SizeF(scale, scale));
        // DataGridView rows and header heights are not Control bounds and do
        // not follow the form's explicit Scale call.
        grid.RowTemplate.Height = FileListPresentation.RowHeight(DeviceDpi, mode == 1, DisplayOptions.Density == ReadingDensity.Compact);
        grid.ColumnHeadersHeight = (int)Math.Round(38 * scale);
        foreach (var (column, width) in new[] { ("name", 100), ("size", 105), ("percent", 78), ("count", 80), ("location", 140) })
            grid.Columns[column]!.MinimumWidth = (int)Math.Round(width * scale);
        var area = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min((int)(1120 * scale), area.Width), Math.Min((int)(780 * scale), area.Height));
        Size = new Size(Math.Min((int)(1440 * scale), area.Width), Math.Min((int)(940 * scale), area.Height));
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        WallpaperRaster.Get(BackgroundImage, ClientSize, BackgroundCrop);
    }

    private void SetScopeDetails(string value)
    {
        if (scopeDetails == value) return;
        scopeDetails = value;
        // Keep facts available without adding a visible label, popup or row.
        map.AccessibleDescription = grid.AccessibleDescription = value;
        UpdateProgressDetails();
    }

    private void UpdateProgressDetails() => progressBar.SetDetailText(
        scopeDetails.Length == 0 ? status.Text : scopeDetails + "\n" + status.Text);

    private static Label LabelOf(string text, float size, bool bold = false, bool muted = false) => new NoHoverLabel()
    {
        Text = text, Font = Theme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = muted ? Theme.Muted : Theme.Text,
        Dock = DockStyle.Fill, AutoEllipsis = false, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, BackColor = Color.Transparent
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        opaqueRedirect?.HandleReady();
        if (compositionShown) ScheduleCompositionBackdrop();
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        compositionReady = false;
        base.OnHandleDestroyed(e);
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        compositionShown = true;
        ScheduleCompositionBackdrop();
    }
    private void ScheduleCompositionBackdrop()
    {
        if (compositionBackdrop == null || !IsHandleCreated) return;
        IntPtr generation = Handle;
        // Source creation must not re-enter the root's first SHOW/WINDOWPOS
        // transaction. Start after that native transaction has returned.
        BeginInvoke((Action)(() =>
        {
            if (IsDisposed || Disposing || !IsHandleCreated || Handle != generation) return;
            compositionReady = true;
            PublishCompositionBackdrop(dibCoverage?.RootFrame(ClientSize));
        }));
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (compositionBackdrop != null) PublishCompositionBackdrop(dibCoverage?.RootFrame(ClientSize));
        Wallpaper.Paint(this, e.Graphics);
    }
    internal void PublishCompositionBackdrop(PixelSurface? frame)
    {
        if (compositionReady) compositionBackdrop?.Publish(frame);
    }
    internal bool TryPaintCachedRoot(Control control, Graphics graphics, Size size, Point offset, int wash) =>
        dibCoverage?.TryPaintCachedRoot(control,graphics,size,offset,wash) == true;

    private string StrategyName => strategyCombo.SelectedIndex switch { 1 => "低占用", 2 => "高速", _ => "自动" };
    private void UpdateStrategyHint()
    {
        if (ntfsFast.Checked)
        {
            refreshInfo.Text = scan == null ? "需要授权" : scan.Source == null ? "普通扫描" : "NTFS 快扫";
            scanTip.SetToolTip(refreshInfo, "NTFS 快扫使用同一只读快照核对目录、大小与硬链接。取消时恢复旧结果；未支持且确认清理后转普通扫描。");
            return;
        }
        var mode = (ScanMode)Math.Max(0, strategyCombo.SelectedIndex);
        string explanation = ScanPolicy.Explain(mode);
        refreshInfo.Text = scan?.Statistics is { } latest ? RefreshPresentation.MethodName(latest.Method) : scan == null ? "" : "扫描完成";
        scanTip.SetToolTip(strategyCombo, explanation);
        scanTip.SetToolTip(refreshInfo, explanation);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized)
        {
            wasMinimized = true;
            RefreshDiskActivity();
            return;
        }
        RefreshDiskActivity();
        if (wasMinimized)
        {
            // Keep restore asynchronous; the deferred black-flash issue is
            // not handled by the ordinary geometry presentation boundary.
            Invalidate(true);
            wasMinimized = false;
            QueueRestoreRepaint();
        }
        else if (!restoreRepaintQueued)
        {
            Invalidate();
            layoutPresentation?.WindowResized();
        }
    }

    private void QueueRestoreRepaint()
    {
        if (restoreRepaintQueued || !IsHandleCreated || IsDisposed || Disposing) return;
        restoreRepaintQueued = true;
        BeginInvoke((Action)(() =>
        {
            try
            {
                if (IsDisposed || Disposing || !Visible || WindowState == FormWindowState.Minimized) return;
                // Restore completes child positioning after WM_SIZE. Re-measure
                // and invalidate from the final geometry, including unchanged children.
                PerformLayout();
                WallpaperRaster.Get(BackgroundImage, ClientSize, BackgroundCrop);
                Invalidate(true);
            }
            finally { restoreRepaintQueued = false; }
        }));
    }

    private void RefreshDiskActivity()
    {
        if (activityPanel == null || !IsHandleCreated || IsDisposed || Disposing) return;
        bool enabled = activityPanel.Expanded && activityPanel.Visible && WindowState != FormWindowState.Minimized && Visible && !activitySuspended;
        if (enabled) activityClock.Start(); else activityClock.Stop();
        if (activityMonitor == null && !enabled) return;
        activityMonitor ??= (ActivityMonitorFactory ?? (callback => new DiskActivityMonitor(callback)))(update =>
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed || Disposing || activityMonitor?.IsCurrent(update.Revision) != true) return;
                    if (update.Targets != null) activityPanel.SetTargets(update.Targets);
                    if (update.Sample != null) activityPanel.SetSample(update.Sample);
                    else if (update.Message.Length > 0) activityPanel.SetMessage(update.Message);
                }));
            }
            catch (InvalidOperationException) { /* Window closed before the post. */ }
        });
        activityMonitor.Update(activityPath ?? scan?.Root.Path, activityPanel.SelectedDiskNumber, enabled);
    }

    private void OpenActivityDetails()
    {
        if (IsDisposed || Disposing) return;
        if (activityDetails is { IsDisposed: false }) { activityDetails.Activate(); return; }
        var window = new DiskActivityDetailsDialog(activityPanel);
        activityDetails = window;
        window.FormClosed += (_, _) => { if (ReferenceEquals(activityDetails, window)) activityDetails = null; };
        window.Show(this);
    }

    protected override void WndProc(ref Message message)
    {
        using var resizeWork = ResizeWorkProbe.Measure(message.Msg switch
        {
            0x0046 => ResizeWorkProbe.Work.PositionChanging, 0x0047 => ResizeWorkProbe.Work.PositionChanged,
            0x0005 => ResizeWorkProbe.Work.Size, 0x0085 => ResizeWorkProbe.Work.NonClient,
            0x0014 => ResizeWorkProbe.Work.Erase, _ => ResizeWorkProbe.Work.None
        });
        dibCoverage?.Before(ref message);
        ResizePixelPolicy.Prepare(this, ref message);
        // WinForms updates managed bounds after DefWindowProc has sent its
        // nested WM_SIZE, so the outer WM_WINDOWPOSCHANGED owns the boundary.
        // Keep direct WM_SIZE compatible; nested scopes share the same batch.
        try
        {
        using (message.Msg == 0x0047 || message.Msg == 0x0005 && message.WParam.ToInt64() != 1
            ? layoutPresentation?.BeginGeometry(logicalOnly: ShouldHoldGeometryRedraw(ref message)) : null)
            base.WndProc(ref message);
        HandleMonitoringSystemEvent(message.Msg, message.WParam.ToInt64());
        }
        finally { dibCoverage?.After(ref message); }
    }

    private bool ShouldHoldGeometryRedraw(ref Message message)
    {
        if (!IsHandleCreated || WindowState == FormWindowState.Minimized || wasMinimized || IsIconic(Handle)) return false;
        if (message.Msg == 0x0047 && message.LParam != IntPtr.Zero)
        {
            var position = Marshal.PtrToStructure<GeometryWindowPosition>(message.LParam);
            return (position.Flags & 0x0001) == 0 && (position.Width != Width || position.Height != Height);
        }
        if (message.Msg == 0x0005 && message.WParam.ToInt64() != 1)
        {
            long packed = message.LParam.ToInt64();
            var size = new Size((int)(packed & 0xffff), (int)((packed >> 16) & 0xffff));
            return size.Width > 0 && size.Height > 0 && size != ClientSize;
        }
        return false;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool IsGeometryPresentationPaused => layoutPresentation?.IsLogicalGeometryActive == true;

    [StructLayout(LayoutKind.Sequential)]
    private struct GeometryWindowPosition
    {
        public IntPtr Handle, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr handle);

    private void HandleMonitoringSystemEvent(int message, long value)
    {
        if (message == 0x0219 && value is 0x8000 or 0x8004 or 0x0007) // Device arrival/removal/tree change.
            activityMonitor?.InvalidateTarget();
        if (message == 0x0218 && value is 4 or 7 or 18) // Power suspend/resume.
        {
            activitySuspended = value == 4;
            if (!activitySuspended) activityMonitor?.InvalidateTarget();
            RefreshDiskActivity();
        }
    }

    private static WallpaperTable Table(int columns, int rows)
    {
        var panel = new WallpaperTable { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Color.Transparent };
        if (columns == 1) panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (rows == 1) panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return panel;
    }

    private void BuildInterface()
    {
        var shell = Table(2, 1);
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 232));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.Controls.Add(navigation, 0, 0);
        navigation.AttachActivity(activityPanel, () => activityPanel.Expanded);
        var main = Table(1, 8);
        scanWorkspace = main;
        contentLayoutRoot = main;
        main.Padding = new Padding(28, 18, 28, 12);
        foreach (float height in new float[] { 50, 52, 80, 52 }) main.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        footerShellRow = new RowStyle(SizeType.Absolute, 0);
        main.RowStyles.Add(footerShellRow);
        workspaceHost = new SoftwareWorkspaceHost { Dock = DockStyle.Fill, Margin = Padding.Empty };
        workspaceHost.Controls.Add(main);
        softwarePanel.Dock = DockStyle.Fill;
        softwarePanel.Visible = false;
        workspaceHost.Controls.Add(softwarePanel);
        shell.Controls.Add(workspaceHost, 1, 0);
        Controls.Add(shell);

        var header = Table(6, 1);
        header.Padding = new Padding(0, 4, 0, 10);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        choose.Margin = chooseSoftware.Margin = new Padding(0, 0, 8, 0); refresh.Margin = cancel.Margin = Padding.Empty;
        var refreshSlot = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), BackColor = Color.Transparent };
        refreshSlot.Controls.Add(refresh); refreshSlot.Controls.Add(cancel);
        cancel.VisibleChanged += (_, _) =>
        {
            if (IsDisposed || Disposing) return;
            refresh.Visible = !cancel.Visible;
            if (cancel.Visible) cancel.BringToFront();
        };
        header.Controls.Add(refreshSlot, 0, 0); header.Controls.Add(choose, 1, 0);
        header.Controls.Add(chooseSoftware, 2, 0);
        backgroundSettings.Margin = new Padding(0, 0, 8, 0); diagnosticsButton.Margin = Padding.Empty;
        header.Controls.Add(backgroundSettings, 3, 0); header.Controls.Add(diagnosticsButton, 4, 0);
        main.Controls.Add(header, 0, 0);

        var settings = Table(4, 1); settings.Padding = new Padding(0, 0, 0, 14);
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        settings.Controls.Add(new InputFrame(strategyCombo, "扫描策略") { Margin = new Padding(0, 0, 16, 0) }, 0, 0);
        settings.Controls.Add(new InputFrame(metricCombo, "统计口径") { Margin = new Padding(0, 0, 16, 0) }, 1, 0);
        ntfsFast.Margin = new Padding(0, 0, 10, 0);
        refreshInfo.TextAlign = ContentAlignment.MiddleRight;
        settings.Controls.Add(ntfsFast, 2, 0); settings.Controls.Add(refreshInfo, 3, 0);
        main.Controls.Add(settings, 0, 1);

        var cards = Table(4, 1);
        for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        StatCard[] stats = [totalCard, filesCard, foldersCard, timeCard];
        for (int i = 0; i < stats.Length; i++) { stats[i].Margin = new Padding(0, 0, i == 3 ? 0 : 8, 8); cards.Controls.Add(stats[i], i, 0); }
        main.Controls.Add(cards, 0, 2);

        var toolbar = Table(5, 1);
        toolbar.Padding = new Padding(0, 6, 0, 6);
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        softwareBackColumn = new ColumnStyle(SizeType.Absolute, 0);
        toolbar.ColumnStyles.Add(softwareBackColumn);
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        toolbar.Controls.Add(up, 0, 0); toolbar.Controls.Add(home, 1, 0);
        toolbar.Controls.Add(softwareBack, 2, 0);
        toolbar.Controls.Add(new InputFrame(pathBox) { Margin = new Padding(6, 2, 10, 3) }, 3, 0);
        toolbar.Controls.Add(new InputFrame(search) { Margin = new Padding(0, 2, 0, 3) }, 4, 0);
        pathBox.Text = "未选择文件夹（支持拖入文件夹）";
        main.Controls.Add(toolbar, 0, 3);

        var split = new WallpaperSplitContainer { Size = new Size(1100, 480), Dock = DockStyle.Fill, BackColor = Theme.Background, SplitterWidth = 14, Panel1MinSize = 300, Panel2MinSize = 290, Margin = Padding.Empty };
        if (Rendering != null) split.ConfigurePanelBackgroundExperiment(WallpaperSplitContainer.PanelBackgroundMode.DirectWallpaper);
        // Set a valid size before setting the splitter distance and minimums at runtime.
        split.Size = new Size(1100, 480);
        split.SplitterDistance = 650;
        var mapPanel = Table(1, 2); mapPanel.Padding = new Padding(1); mapPanel.Framed = true;
        mapPanel.Surface = WallpaperSurface.Canvas;
        mapPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        mapPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var mapHeading = Table(3, 1); mapHeading.Surface = WallpaperSurface.Canvas;
        mapHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterColumn = new ColumnStyle(SizeType.Absolute, 0);
        mapHeading.ColumnStyles.Add(filterColumn);
        mapHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        mapHeading.Controls.Add(PanelHeader(mapTitle, mapCaption, WallpaperSurface.Canvas), 0, 0);
        mapHeading.Controls.Add(clearType, 1, 0);
        mapHeading.Controls.Add(reduceMotion, 2, 0);
        mapPanel.Controls.Add(mapHeading, 0, 0);
        mapPanel.Controls.Add(map, 0, 1);
        split.Panel1.Controls.Add(mapPanel);
        var listPanel = Table(1, 3); listPanel.Padding = new Padding(1); listPanel.Framed = true;
        listPanel.Surface = WallpaperSurface.Data;
        listPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        listPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        pagingRow = new RowStyle(SizeType.Absolute, 0);
        listPanel.RowStyles.Add(pagingRow);
        var listHeading = (WallpaperTable)PanelHeader(listTitle, listCaption, WallpaperSurface.Data);
        listHeading.ColumnCount = 3;
        largestFilterColumn = new ColumnStyle(SizeType.Absolute, 0); listHeading.ColumnStyles.Add(largestFilterColumn);
        largestFilter.Margin = new Padding(8, 0, 0, 0); listHeading.Controls.Add(largestFilter, 2, 0);
        listPanel.Controls.Add(listHeading, 0, 0);
        listPanel.Controls.Add(grid, 0, 1);
        var pages = Table(3, 1); pages.Surface = WallpaperSurface.Data;
        pages.Padding = new Padding(8, 3, 8, 3);
        pages.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 75));
        pages.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pages.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 75));
        pageInfo.TextAlign = ContentAlignment.MiddleCenter;
        pages.Controls.Add(previousPage, 0, 0); pages.Controls.Add(pageInfo, 1, 0); pages.Controls.Add(nextPage, 2, 0);
        listPanel.Controls.Add(pages, 0, 2);
        split.Panel2.Controls.Add(listPanel);
        main.Controls.Add(split, 0, 4);

        var bottom = Table(1, 3); bottom.Surface = WallpaperSurface.Chrome; bottom.Framed = true;
        footerLayoutRoot = bottom;
        bottom.Padding = new Padding(1); bottom.Margin = new Padding(0, 8, 0, 0);
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        footerActionRow = new RowStyle(SizeType.Absolute, 0);
        bottom.RowStyles.Add(footerActionRow);
        var detail = Table(2, 1);
        detail.Padding = new Padding(14, 8, 10, 8);
        detail.Margin = Padding.Empty;
        detail.Surface = WallpaperSurface.Chrome;
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        detailActionsColumn = new ColumnStyle(SizeType.Absolute, 180);
        detail.ColumnStyles.Add(detailActionsColumn);
        var detailText = Table(1, 2); detailText.Surface = WallpaperSurface.Chrome;
        detailText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        detailText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        detailText.Controls.Add(detailTitle, 0, 0); detailText.Controls.Add(detailPath, 0, 1);
        var detailActions = Table(3, 1); detailActions.Surface = WallpaperSurface.Chrome;
        inListActionColumn = new ColumnStyle(SizeType.Absolute, 0);
        detailActions.ColumnStyles.Add(inListActionColumn);
        detailActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        detailActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        detailActions.Controls.Add(showInList, 0, 0); detailActions.Controls.Add(selectionDetails, 1, 0); detailActions.Controls.Add(reveal, 2, 0);
        detail.Controls.Add(detailText, 0, 0); detail.Controls.Add(detailActions, 1, 0);
        bottom.Controls.Add(detail, 0, 0);
        bottom.Controls.Add(progressBar, 0, 1);
        var footer = Table(3, 1); footer.Surface = WallpaperSurface.Chrome;
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        restoreCompleteColumn = new ColumnStyle(SizeType.Absolute, 0);
        footer.ColumnStyles.Add(restoreCompleteColumn);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122));
        status.Visible = false;
        footer.Controls.Add(status, 0, 0); footer.Controls.Add(restoreComplete, 1, 0); footer.Controls.Add(issues, 2, 0);
        footer.Padding = new Padding(14, 0, 10, 0);
        bottom.Controls.Add(footer, 0, 2);
        main.Controls.Add(bottom, 0, 5); main.SetRowSpan(bottom, 3);
        issues.VisibleChanged += (_, _) => UpdateFooterLayout();
        restoreComplete.VisibleChanged += (_, _) => UpdateFooterLayout();
        footer.SizeChanged += (_, _) => UpdateFooterLayout();
        Shown += (_, _) => UpdateFooterLayout();
        layoutPresentation = new LayoutPresentation(this, () => wasMinimized || restoreRepaintQueued,
            ReconcileSurfaceClips, main, listPanel, navigation);
    }

    private static void ReconcileSurfaceClips(Control root)
    {
        if (root.IsDisposed || root.Disposing) return;
        if (root is WallpaperTable table) table.ReconcileContentClips();
        foreach (Control child in root.Controls.Cast<Control>().ToArray()) ReconcileSurfaceClips(child);
    }
    internal IDisposable? BeginLayoutPresentation(Control root) => layoutPresentation?.BeginLayout(root);

    private void UpdateFooterLayout()
    {
        if (updatingFooterLayout || footerActionRow == null || footerShellRow == null || IsDisposed || Disposing) return;
        updatingFooterLayout = true;
        try
        {
            bool hasActions = issues.Visible || restoreComplete.Visible;
            float scale = DeviceDpi / 96f;
            float height = hasActions ? 30 * scale : 0;
            if (Math.Abs(footerActionRow.Height - height) <= .5f && Math.Abs(footerShellRow.Height - height) <= .5f) return;
            using var presentation = contentLayoutRoot == null ? null : layoutPresentation?.BeginLayout(contentLayoutRoot);
            contentLayoutRoot?.SuspendLayout();
            footerLayoutRoot?.SuspendLayout();
            try { footerActionRow.Height = height; footerShellRow.Height = height; }
            finally { footerLayoutRoot?.ResumeLayout(true); contentLayoutRoot?.ResumeLayout(true); }
        }
        finally { updatingFooterLayout = false; }
    }

    private static Control PanelHeader(Label heading, Label caption, WallpaperSurface surface = WallpaperSurface.Chrome)
    {
        var panel = Table(2, 1); panel.Surface = surface; panel.Padding = new Padding(16, 6, 12, 6);
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
        caption.TextAlign = ContentAlignment.MiddleRight;
        panel.Controls.Add(heading, 0, 0); panel.Controls.Add(caption, 1, 0);
        return panel;
    }

    private void ConfigureGrid()
    {
        grid.Dock = DockStyle.Fill;
        grid.BackgroundColor = Theme.Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.EnableHeadersVisualStyles = false;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.GridColor = Color.FromArgb(239, 224, 217);
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersHeight = 38;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Sidebar, ForeColor = Theme.Text, Font = Theme.Font(Theme.CaptionFontSize, FontStyle.Bold), SelectionBackColor = Theme.Sidebar, Padding = new Padding(12, 0, 0, 0) };
        grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Surface, ForeColor = Theme.Text, SelectionBackColor = Theme.Selection, SelectionForeColor = Theme.Text, Font = Theme.Font(Theme.BodyFontSize), Padding = new Padding(12, 0, 6, 0) };
        grid.RowTemplate.Height = 44;
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = "名称", FillWeight = 50, MinimumWidth = 100, SortMode = DataGridViewColumnSortMode.Programmatic });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "size", HeaderText = "大小 ↓", FillWeight = 28, MinimumWidth = 105, SortMode = DataGridViewColumnSortMode.Programmatic });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "percent", HeaderText = "占比", FillWeight = 22, MinimumWidth = 78, SortMode = DataGridViewColumnSortMode.Programmatic });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "count", HeaderText = "文件数", FillWeight = 22, MinimumWidth = 70, Visible = false, SortMode = DataGridViewColumnSortMode.Programmatic });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "location", HeaderText = "所在位置", FillWeight = 38, MinimumWidth = 140, Visible = false, SortMode = DataGridViewColumnSortMode.Programmatic });
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(252, 245, 240);
        foreach (string columnName in new[] { "size", "percent", "count" })
        {
            var column = grid.Columns[columnName]!;
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            column.DefaultCellStyle.Padding = new Padding(2, 0, 10, 0);
            column.HeaderCell.Style.Padding = column.DefaultCellStyle.Padding;
        }
        grid.SelectionChanged += (_, _) => { if (!updating) SelectItem(grid.SelectedRows.Count > 0 ? RowItem(grid.SelectedRows[0].Index) : null, false); };
        grid.CellDoubleClick += (_, e) => { if (RowItem(e.RowIndex) is { } item) ActivateItem(item); };
        grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && selection != null) { ActivateItem(selection); e.Handled = e.SuppressKeyPress = true; } };
        grid.ColumnHeaderMouseClick += (_, e) =>
        {
            string next = grid.Columns[e.ColumnIndex].Name;
            if (next == "percent") next = "size";
            sortAscending = sortColumn == next ? !sortAscending : next is "name" or "location";
            sortColumn = next;
            UpdateView(true);
        };
        var nameSortMenu = Theme.CreateContextMenu();
        var byName = nameSortMenu.Items.Add("按名称排序", null, (_, _) => SortNames("name"));
        var byLocation = nameSortMenu.Items.Add("按所在位置排序", null, (_, _) => SortNames("location"));
        nameSortMenu.Opening += (_, _) => byLocation.Enabled = mode == 1;
        grid.Columns["name"]!.HeaderCell.ContextMenuStrip = nameSortMenu;
        grid.Columns["name"]!.ToolTipText = "右键名称表头可按名称或所在位置排序；选中文件查看详情，右键可复制完整路径。";
        grid.Disposed += (_, _) => nameSortMenu.Dispose();
        void SortNames(string column)
        {
            if (column == "location" && mode != 1) return;
            sortAscending = sortColumn == column ? !sortAscending : true;
            sortColumn = column;
            UpdateView(true);
        }
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 0 || RowItem(e.RowIndex) is not { } item) return;
            if (e.Graphics is not { } graphics) return;
            var saved = graphics.Save();
            try
            {
                graphics.SetClip(Rectangle.Intersect(e.CellBounds, e.ClipBounds), System.Drawing.Drawing2D.CombineMode.Intersect);
                ((WallpaperGrid)grid).PaintCellSurface(e);
                bool detailed = mode == 1 && item.Entry != null;
                var bands = FileListPresentation.Bands(e.CellBounds, grid.DeviceDpi, detailed);
                using var brush = new SolidBrush(DisplayOptions.CategoryColor(item.Category));
                graphics.FillRectangle(brush, bands.Dot);
                Color foreground = SystemInformation.HighContrast
                    ? (e.State & DataGridViewElementStates.Selected) != 0 ? SystemColors.HighlightText : SystemColors.WindowText
                    : Theme.Text;
                const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping;
                var nameBounds = bands.Name;
                if (((WallpaperGrid)grid).ContainingRow == e.RowIndex && nameBounds.Width > 150 * grid.DeviceDpi / 96)
                {
                    int width = 66 * grid.DeviceDpi / 96;
                    var badge = new Rectangle(nameBounds.Right - width, nameBounds.Top, width, nameBounds.Height);
                    nameBounds.Width -= width;
                    Theme.TextAt(graphics, "所在目录", filePathFont, SystemInformation.HighContrast ? foreground : Theme.Accent, badge, flags);
                }
                if (nameBounds.Width > 0 && nameBounds.Height > 0)
                    Theme.TextAt(graphics, item.Name, e.CellStyle!.Font ?? grid.Font, foreground, nameBounds, flags);
                if (detailed && bands.Path.Width > 0 && bands.Path.Height > 0)
                    TextRenderer.DrawText(graphics, FileListPresentation.RelativeLocation(item, current), filePathFont,
                        bands.Path, SystemInformation.HighContrast ? foreground : Theme.Muted,
                        flags | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
                if ((e.State & DataGridViewElementStates.Selected) != 0 && grid.Focused &&
                    grid.CurrentCellAddress == new Point(e.ColumnIndex, e.RowIndex))
                    e.Paint(e.ClipBounds, DataGridViewPaintParts.Focus);
                e.Handled = true;
            }
            finally { graphics.Restore(saved); }
        };
        var menu = Theme.CreateContextMenu();
        menu.Items.Add("进入文件夹 / 定位文件", null, (_, _) => { if (selection != null) ActivateItem(selection); });
        menu.Items.Add("在资源管理器中定位", null, (_, _) => RevealSelection());
        menu.Items.Add("复制完整路径", null, (_, _) => { if (selection?.Entry is { } entry) TryAction(() => Clipboard.SetText(entry.Path)); });
        menu.Opening += (_, e) => e.Cancel = selection?.Entry == null;
        grid.ContextMenuStrip = menu;
        grid.CellMouseDown += (_, e) => { if (e.Button == MouseButtons.Right && e.RowIndex >= 0) { grid.ClearSelection(); grid.Rows[e.RowIndex].Selected = true; } };
    }

    private void ApplyGridPresentation(int requestedMode)
    {
        UpdateLargestFilterEntry();
        grid.Columns["count"]!.Visible = requestedMode == 2;
        // The parent path is now the second line of the name cell. Retain the
        // hidden value column and location sort for existing query/context state.
        grid.Columns["location"]!.Visible = false;
        grid.RowTemplate.Height = FileListPresentation.RowHeight(grid.DeviceDpi, requestedMode == 1, DisplayOptions.Density == ReadingDensity.Compact);
        grid.Columns["name"]!.FillWeight = requestedMode == 1 ? 70 : 50;
        grid.Columns["size"]!.FillWeight = requestedMode == 1 ? 18 : 28;
        grid.Columns["percent"]!.FillWeight = requestedMode == 1 ? 12 : 22;
        if (requestedMode != 1)
        {
            grid.Columns["size"]!.MinimumWidth = (int)Math.Round(105 * grid.DeviceDpi / 96d);
            grid.Columns["percent"]!.MinimumWidth = (int)Math.Round(78 * grid.DeviceDpi / 96d);
        }
    }

    private string SizeText(MapItem item) => item.UnknownFiles > 0
        ? item.Size == 0 ? "未知" : SizeFormat.Bytes(item.Size) + " + 未知"
        : metric == SizeMetric.Allocated && item.Entry?.SharedAllocation == true ? "共享" : SizeFormat.Bytes(item.Size);

    private void FitDetailedNumericColumns(List<MapItem> rows)
    {
        // Largest-files rows are bounded to 500 by ViewQuery. Measure their
        // distinct display strings once per query, never from a paint callback.
        if (mode != 1 || !grid.IsHandleCreated) return;
        using var graphics = grid.CreateGraphics();
        float scale = grid.DeviceDpi / 96f;
        foreach (string key in new[] { "size", "percent" })
        {
            var column = grid.Columns[key]!;
            var font = column.InheritedStyle?.Font ?? grid.DefaultCellStyle.Font ?? grid.Font;
            var values = rows.Select(item => key == "size" ? SizeText(item) : SizeFormat.Percent(item.Size, current?.Bytes(metric) ?? 0))
                .Append(key == "size" ? metric == SizeMetric.Allocated ? "占用 ↓" : "大小 ↓" : "占比").Distinct(StringComparer.Ordinal);
            int width = (int)Math.Ceiling((key == "size" ? 58 : 52) * scale);
            foreach (string value in values)
                width = Math.Max(width, TextRenderer.MeasureText(graphics, value, font,
                    new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width +
                    (int)Math.Ceiling(16 * scale));
            column.MinimumWidth = width;
        }
    }

    private bool TryGetDroppedFolder(DragEventArgs args, out string path)
    {
        path = "";
        args.Effect = DragDropEffects.None;
        if (scanCancellation != null || discoveringSoftware ||
            (args.AllowedEffect & DragDropEffects.Copy) == DragDropEffects.None ||
            args.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length != 1 ||
            !Directory.Exists(paths[0])) return false;
        path = paths[0];
        args.Effect = DragDropEffects.Copy;
        return true;
    }

    private async Task ChooseFolder()
    {
        if (scanCancellation != null || discoveringSoftware) return;
        InvalidateSoftwareReview();
        using var dialog = new FolderBrowserDialog { Description = "选择要分析的文件夹", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (current != null) dialog.InitialDirectory = current.Path;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            ExitSoftwareAnalysis();
            await ScanFolder(dialog.SelectedPath);
        }
    }

    private async Task ScanFolder(string path)
    {
        if (scanCancellation != null || discoveringSoftware) return;
        InvalidateSoftwareReview();
        activityPath = path;
        RefreshDiskActivity();
        var previousDirectory = current;
        int previousMode = mode;
        string? previousType = typeFilter;
        long previousMinimum = largestMinimum;
        string? previousLargestExtension = largestExtension;
        string previousSearch = search.Text, previousSort = sortColumn;
        bool previousAscending = sortAscending;
        var previousMetric = metric;
        var options = new ScanOptions((ScanMode)strategyCombo.SelectedIndex);
        bool useFast = ntfsFast.Checked;
        long? diagnosticScan = diagnostics?.NextScan();
        diagnostics?.Record(new() { Kind = DiagnosticKind.ScanStarted, Scan = diagnosticScan, Mode = options.Mode });
        var diagnosticWatch = Stopwatch.StartNew();
        (ScanPhase Phase, RefreshMethod? Method)? lastDiagnosticPhase = null;
        bool forceFull = forceFullNext; forceFullNext = false;
        var previousScan = scan;
        using var cancellation = new CancellationTokenSource();
        scanCancellation = cancellation;
        UpdateSoftwareReviewAvailability();
        UpdateRecoveryAvailability();
        var session = new LiveScanSession();
        liveSession = session;
        searchTimer.Stop();
        viewCancellation?.Cancel(); viewCancellation = null;
        previewTimer.Start();
        choose.Enabled = chooseSoftware.Enabled = refresh.Enabled = false;
        strategyCombo.Enabled = metricCombo.Enabled = ntfsFast.Enabled = false;
        cancel.Visible = cancel.Enabled = true;
        progressBar.BeginScan();
        map.Scanning = scan == null;
        map.Invalidate();
        status.Text = $"开始扫描：{path}";
        displayingPreviousResult = scan != null;
        if (scan != null)
        {
            SetScopeDetails("正在准备新结果 · 以下暂为上一次扫描结果");
            mapTitle.Text = (mode == 0 ? "空间分布" : mode == 1 ? "大文件分布" : "文件类型分布") + " · 旧结果";
        }
        refreshInfo.Text = $"{StrategyName} · 准备扫描";
        refreshInfo.Cursor = Cursors.Default;
        scanTip.SetToolTip(refreshInfo, ScanPolicy.Explain(options.Mode));
        FastScanWireError? activeFastFallback = null;
        FastScanFailureContext? activeFastFallbackContext = null;
        var progress = new Progress<ScanProgress>(p =>
        {
            if (IsDisposed || Disposing || !ReferenceEquals(scanCancellation, cancellation) || cancellation.IsCancellationRequested) return;
            var phaseKey = (p.Phase, p.Method);
            if (lastDiagnosticPhase != phaseKey)
            {
                lastDiagnosticPhase = phaseKey;
                diagnostics?.Record(new() { Kind = DiagnosticKind.PhaseChanged, Scan = diagnosticScan, Mode = options.Mode,
                    Phase = p.Phase, Method = p.Method, Workers = p.WorkerLimit > 0 ? p.WorkerLimit : null });
            }
            progressBar.Report(p);
            string stage = ScanProgressControl.PhaseName(p.Phase);
            if (p.FastScanFallback is { } fallbackCode) activeFastFallback = fallbackCode;
            if (p.FastScanFallbackContext is { } fallbackContext) activeFastFallbackContext = fallbackContext;
            if (p.Message != null || activeFastFallback.HasValue)
                scanTip.SetToolTip(refreshInfo, (activeFastFallback is { } reason ? "NTFS 快扫已转普通扫描：" + FastScanCoordinator.Reason(reason, activeFastFallbackContext) + "\n" : "") + p.Message);
            status.Text = $"{stage} · {SizeFormat.Number(p.Files)} 个文件 · {(p.Phase == ScanPhase.Verifying ? p.CurrentPath : SizeFormat.Bytes(p.Bytes) + " · " + p.CurrentPath)}";
            refreshInfo.Text = stage;
            if (activeFastFallback.HasValue)
            {
                refreshInfo.Text = "快扫已回退 · " + stage;
                status.Text += " · 快扫回退：" + FastScanCoordinator.Reason(activeFastFallback.Value, activeFastFallbackContext);
            }
            if (scan == null && !showingPreview)
            {
                totalCard.Value = SizeFormat.Bytes(p.Bytes); filesCard.Value = SizeFormat.Number(p.Files); foldersCard.Value = SizeFormat.Number(p.Folders);
                totalCard.Invalidate(); filesCard.Invalidate(); foldersCard.Invalidate();
            }
        });
        try
        {
            var result = await Task.Run(() => ScanRunner != null ? ScanRunner(path, progress, cancellation.Token, session) :
                useFast ? FastScanCoordinator.Scan(path, previousScan, options, progress, cancellation.Token, session, forceFull, FastScanRunner) :
                coordinator.Scan(path, previousScan?.Source == null ? previousScan : null, options, progress, cancellation.Token, session, forceFull), cancellation.Token);
            if (IsDisposed || Disposing) return;
            cancellation.Token.ThrowIfCancellationRequested();
            diagnostics?.Record(new()
            {
                Kind = IsIncomplete(result) ? DiagnosticKind.ScanIncomplete : DiagnosticKind.ScanCompleted,
                Scan = diagnosticScan, Mode = options.Mode, Files = result.Root.FileCount, Directories = result.Root.FolderCount,
                Skipped = result.Skipped, UnknownAllocation = result.Root.UnknownAllocationFiles, Milliseconds = result.Elapsed.TotalMilliseconds,
                Method = result.Statistics?.Method, Reason = result.Statistics?.ReasonCode, Journal = result.Statistics?.Journal?.State,
                NativeError = result.Statistics?.Journal?.NativeError, Workers = result.Statistics?.Workers,
                PeakWorkers = result.Statistics is { } measured ? Math.Max(measured.PeakDirectoryWorkers, measured.PeakVerificationWorkers) : null,
                ReadDirectories = result.Statistics?.ReadDirectories, ReusedFiles = result.Statistics?.ReusedFiles,
                VerifiedFiles = result.Statistics?.VerifiedFiles, VerifiedDirectories = result.Statistics?.VerifiedDirectories
            });
            bool isRefresh = scan != null && result.Root.Path.TrimEnd('\\', '/').Equals(scan.Root.Path.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            string? desiredPath = showingPreview ? current?.Path : isRefresh ? previousDirectory?.Path : null;
            var restored = desiredPath != null ? result.Root.FindDirectory(desiredPath) : null;
            EndPreview();
            SetMetric(previousMetric);
            if (IsIncomplete(result))
            {
                if (previousScan != null && !IsIncomplete(previousScan))
                    completeRecovery = new(previousScan, previousDirectory?.Path, previousMode, previousType,
                        previousSearch, previousSort, previousAscending, previousMetric, previousMinimum, previousLargestExtension);
            }
            else completeRecovery = null;
            scan = result;
            RecordSoftwareLocationResult(result);
            if (!isRefresh) { largestMinimum = 0; largestExtension = null; }
            displayingPreviousResult = false;
            current = restored ?? result.Root;
            navigation.RootName = scan.Root.Name; navigation.RootPath = scan.Root.Path; navigation.Invalidate();
            if (isRefresh)
            {
                RestoreQuery(); UpdateView();
            }
            else SetMode(0);
            issues.Visible = IsIncomplete(scan);
            if (scan.Statistics is { } stats)
            {
                refreshInfo.Text = RefreshPresentation.MethodName(stats.Method);
                scanTip.SetToolTip(refreshInfo, "点击查看最近完成的扫描详情\n" + RefreshPresentation.Details(stats));
            }
            else refreshInfo.Text = scan.Source is { } source ? $"{(source.ExcludedReparseEntries > 0 ? "部分快扫完成" : "NTFS 快扫")} · 快照 {source.CapturedAt.LocalDateTime:HH:mm:ss}" : IsIncomplete(scan) ? "扫描结束 · 结果不完整" : "扫描完成";
            status.Text = $"{(scan.Source is { ExcludedReparseEntries: > 0 } ? "部分快扫完成" : IsIncomplete(scan) ? "扫描结束 · 结果不完整" : "扫描完成")} · {SizeFormat.Number(scan.Root.FileCount)} 个文件" + (scan.Statistics is { } finished ? " · " + finished.Reason : "") +
                (scan.Skipped > 0 ? $" · {scan.Skipped:N0} 项已跳过" : "") + (scan.Root.UnknownAllocationFiles > 0 ? $" · {scan.Root.UnknownAllocationFiles:N0} 项占用未知" : "");
            if (scan.Source is { } snapshot) status.Text += $" · 只读快照 {snapshot.CapturedAt.LocalDateTime:HH:mm:ss}";
            if (scan.Source is { ExcludedReparseEntries: > 0 })
            {
                status.Text += " · 链接及目标未纳入统计";
                scanTip.SetToolTip(refreshInfo, $"已跳过 {scan.Skipped:N0} 个链接/重解析点；不跟随或遍历链接目标，统计范围不完整。\n查看未读取项了解详情；有旧完整结果时可恢复。\n本次快照已清理，结果为快照时点的元信息。");
            }
            if (scan.FastScanFallback is { } fallback)
            {
                status.Text += " · 已转普通扫描：" + FastScanCoordinator.Reason(fallback, scan.FastScanFallbackContext);
                scanTip.SetToolTip(refreshInfo, "NTFS 快扫已转普通扫描：" + FastScanCoordinator.Reason(fallback, scan.FastScanFallbackContext));
            }
            progressBar.Finish(IsIncomplete(scan) ? ScanDisplayState.Incomplete : ScanDisplayState.Completed);
        }
        catch (OperationCanceledException)
        {
            diagnostics?.Record(new() { Kind = DiagnosticKind.ScanCancelled, Scan = diagnosticScan, Mode = options.Mode, Milliseconds = diagnosticWatch.Elapsed.TotalMilliseconds });
            if (!IsDisposed && !Disposing)
            {
                RecordSoftwareLocationInterrupted(path, "已取消");
                RestorePrevious();
                progressBar.Finish(ScanDisplayState.Cancelled);
                status.Text = scan == null ? "扫描已取消。选择文件夹可重新开始。" : "扫描已取消，仍显示上一次扫描结果；完整性见统计卡与未读取项。";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            diagnostics?.Failure(DiagnosticKind.ScanFailed, ex, diagnosticScan);
            if (!IsDisposed && !Disposing)
            {
                RecordSoftwareLocationInterrupted(path, "失败");
                RestorePrevious();
                progressBar.Finish(ScanDisplayState.Failed);
                status.Text = (scan == null ? "扫描失败，暂无结果：" : "扫描失败，仍显示上一次扫描结果：") + ex.Message;
                MessageBox.Show(this, ex.Message, "无法扫描该文件夹", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        finally
        {
            previewTimer.Stop();
            liveSession = null;
            scanCancellation = null;
            activityPath = scan?.Root.Path;
            RefreshDiskActivity();
            if (!IsDisposed && !Disposing)
            {
                choose.Enabled = chooseSoftware.Enabled = true; refresh.Enabled = scan != null; cancel.Visible = false;
                strategyCombo.Enabled = metricCombo.Enabled = ntfsFast.Enabled = true;
                refreshInfo.Cursor = scan != null ? Cursors.Hand : Cursors.Default;
                map.Scanning = false; map.Invalidate();
                if (cancellation.IsCancellationRequested || scan == previousScan) UpdateStrategyHint();
                UpdateRecoveryAvailability();
                UpdateLargestFilterEntry();
                UpdateSoftwareReviewAvailability();
            }
        }

        void RestoreQuery()
        {
            mode = previousMode; typeFilter = previousType; sortColumn = previousSort; sortAscending = previousAscending;
            largestMinimum = previousMinimum; largestExtension = previousLargestExtension;
            clearingSearch = true;
            try { search.Text = previousSearch; } finally { clearingSearch = false; }
            navigation.SelectedIndex = mode;
            SetMetric(previousMetric);
        }

        void RestorePrevious()
        {
            EndPreview(); current = previousDirectory; RestoreQuery();
            displayingPreviousResult = scan != null;
            if (scan != null)
            {
                navigation.RootName = scan.Root.Name; navigation.RootPath = scan.Root.Path; navigation.Invalidate(); UpdateView();
            }
            else
            {
                ResetCards(); PopulateGrid([]); map.SetItems([]); map.LoadingView = false;
                map.Enabled = grid.Enabled = true; mapTitle.Text = "空间分布"; listTitle.Text = "文件与文件夹";
                totalCard.Caption = "文件逻辑大小 · 1024 进制"; timeCard.Caption = "后台扫描，不阻塞操作";
                map.EmptyTitle = "扫描尚未完成"; map.EmptyCaption = "选择文件夹可重新开始";
                pathBox.Text = "未选择文件夹（支持拖入文件夹）";
                SetScopeDetails("");
                mapCaption.Text = ""; listCaption.Text = "";
                navigation.RootName = "尚未选择文件夹"; navigation.RootPath = "从一个文件夹，开始探索"; navigation.Invalidate();
                up.Enabled = home.Enabled = false;
            }
            issues.Visible = scan != null && IsIncomplete(scan);
        }
    }

    private static bool IsIncomplete(ScanResult result) =>
        result.Skipped > 0 || result.Root.Incomplete || result.Root.UnknownAllocationFiles > 0;

    private void UpdateRecoveryAvailability()
    {
        restoreComplete.Visible = completeRecovery != null;
        restoreComplete.Enabled = completeRecovery != null && scanCancellation == null;
        if (restoreCompleteColumn != null) restoreCompleteColumn.Width = completeRecovery == null ? 0 : 176 * DeviceDpi / 96f;
    }

    private void RestoreCompleteResult()
    {
        if (scanCancellation != null || completeRecovery is not { } saved) return;
        InvalidateSoftwareReview();
        EndPreview(); searchTimer.Stop(); viewCancellation?.Cancel();
        scan = saved.Result; completeRecovery = null; displayingPreviousResult = true;
        // Restoring a folder view must not recreate an invalidated software
        // association. A removed/readded location still needs an explicit scan.
        if (softwarePanel.HasScanSummary(scan.Root.Path)) RecordSoftwareLocationResult(scan);
        current = saved.Directory == null ? scan.Root : scan.Root.FindDirectory(saved.Directory) ?? scan.Root;
        mode = saved.Mode; typeFilter = saved.Type; sortColumn = saved.Sort; sortAscending = saved.Ascending;
        largestMinimum = saved.Minimum; largestExtension = saved.LargestType;
        clearingSearch = true;
        try { search.Text = saved.Search; } finally { clearingSearch = false; }
        SetMetric(saved.Metric); navigation.SelectedIndex = mode;
        navigation.RootName = scan.Root.Name; navigation.RootPath = scan.Root.Path; navigation.Invalidate();
        activityPath = scan.Root.Path; RefreshDiskActivity();
        issues.Visible = false; refresh.Enabled = true; UpdateRecoveryAvailability(); UpdateView();
        refreshInfo.Text = scan.Source is { } source ? $"已恢复完整快照 · {source.CapturedAt.LocalDateTime:HH:mm:ss}" : "已恢复上次完整结果";
        scanTip.SetToolTip(refreshInfo, "当前显示保留的上一次完整结果；未重新扫描，内容可能已变化。");
        status.Text = "已恢复上次完整结果 · 未重新扫描 · " + SizeFormat.Number(scan.Root.FileCount) + " 个文件";
        progressBar.Finish(ScanDisplayState.Completed);
    }

    private void SetMetric(SizeMetric value)
    {
        metric = value; changingMetric = true;
        try { metricCombo.SelectedIndex = (int)value; } finally { changingMetric = false; }
    }

    private void ApplyMotionPreference()
    {
        map.AnimationsEnabled = progressBar.AnimationsEnabled = !reduceMotion.Checked;
        ((WallpaperGrid)grid).LocateAnimationEnabled = !reduceMotion.Checked;
        if (reduceMotion.Checked) ((WallpaperGrid)grid).StopLocateFlash();
        Apply(this);
        void Apply(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is ActionButton button) button.MotionEnabled = !reduceMotion.Checked;
                if (child.HasChildren) Apply(child);
            }
        }
    }

    private void OpenDiagnostics()
    {
        if (diagnostics == null) return;
        if (diagnosticsWindow is { IsDisposed: false }) { diagnosticsWindow.Activate(); return; }
        diagnosticsWindow = new DiagnosticsDialog(diagnostics);
        diagnosticsWindow.Show(this);
    }

    private async Task ForceRefresh()
    {
        if (scanCancellation != null || discoveringSoftware || scan == null) return;
        forceFullNext = true; await ScanFolder(scan.Root.Path);
    }

    private void EndPreview()
    {
        previewTimer.Stop(); liveSession = null; showingPreview = false;
        previewDisplayedPath = null;
        viewCancellation?.Cancel(); viewCancellation = null;
        navigation.Enabled = search.Enabled = true;
    }

    private async Task UpdatePreviewAsync()
    {
        var session = liveSession;
        var scanSource = scanCancellation;
        if (session == null || scanSource == null || scanSource.IsCancellationRequested) return;
        string? requestedPath = showingPreview ? current?.Path : null;
        var previewSelection = showingPreview && ReferenceEquals(selectionOwner, session) ? selection?.Entry : null;
        string? selectedPath = previewSelection?.Path;
        int firstVisibleRow = requestedPath == previewDisplayedPath ? grid.FirstDisplayedScrollingRowIndex : -1;
        viewCancellation?.Cancel();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scanSource.Token);
        viewCancellation = cancellation;
        var token = cancellation.Token;
        var sort = sortColumn == "name" ? ViewSort.Name : ViewSort.Size;
        bool ascending = sortAscending;
        try
        {
            var result = await Task.Run(() =>
            {
                var snapshot = session.Capture(requestedPath, token) ?? session.Capture(null, token);
                if (snapshot == null) return ((ScanPreview Snapshot, ViewResult View)?)null;
                var view = ViewQuery.Build(new(snapshot.Directory, ViewMode.Folder, Sort: sort, Ascending: ascending), token);
                long remaining = snapshot.Directory.Size - view.VisibleBytes;
                if (remaining > 0) view.MapItems.Add(new MapItem(snapshot.Truncated ? "其余已扫描内容" : "正在汇总的内容", remaining, null, "其他", Math.Max(1, snapshot.DiscoveredChildren - view.Rows.Count), true));
                return (snapshot, view);
            }, token);
            if (result == null || IsDisposed || Disposing || token.IsCancellationRequested ||
                !ReferenceEquals(liveSession, session) || !ReferenceEquals(viewCancellation, cancellation)) return;
            var (preview, view) = result.Value;
            if (!showingPreview)
            {
                SetMetric(SizeMetric.Logical);
                ResetSearch();
                if (sortColumn is "count" or "location") { sortColumn = "size"; sortAscending = false; }
            }
            showingPreview = true; current = preview.Directory; mode = 0; typeFilter = null;
            navigation.SelectedIndex = 0; navigation.Enabled = search.Enabled = false;
            navigation.RootName = preview.Root.Name; navigation.RootPath = preview.Root.Path; navigation.Invalidate();
            clearType.Visible = false; if (filterColumn != null) filterColumn.Width = 0;
            // Publish one complete scope string: two assignments would briefly
            // shrink then grow this row on every truncated preview refresh.
            displayingPreviousResult = false;
            SetScopeDetails("实时预览 · 非最终统计 · 大小持续更新" + (scan != null ? " · 已保留上次扫描结果" : "") +
                (preview.Truncated ? $" · 暂显前 {LiveScanSession.PreviewLimit:N0} 项" : ""));
            pathBox.Text = current.Path;
            totalCard.Value = SizeFormat.Bytes(current.Size); filesCard.Value = SizeFormat.Number(current.FileCount); foldersCard.Value = SizeFormat.Number(current.FolderCount);
            timeCard.Value = $"{preview.Elapsed.TotalSeconds:0.0} s";
            totalCard.Caption = "文件大小 · 已读取部分，非最终";
            totalCard.Title = "当前目录大小";
            timeCard.Caption = preview.Skipped > 0 ? $"仍在扫描 · {preview.Skipped:N0} 项已跳过" : "仍在扫描 · 约每 0.5 秒更新预览";
            foreach (var card in new[] { totalCard, filesCard, foldersCard, timeCard }) card.Invalidate();
            up.Enabled = current.Parent != null; home.Enabled = current != preview.Root;
            mapTitle.Text = "空间分布 · 扫描中"; listTitle.Text = "已发现的文件与文件夹";
            mapCaption.Text = "文件大小预览";
            listBaseCaption = listCaption.Text = $"{preview.DiscoveredChildren:N0} 项已发现";
            ApplyGridPresentation(0);
            map.LoadingView = map.Scanning = false; map.ShowNested = false; map.TotalSize = current.Size;
            map.EmptyTitle = view.Rows.Count == 0 ? "这个目录还在读取中" : "已发现项目的大小暂为 0 B";
            map.EmptyCaption = "预览会自动更新；扫描完成后恢复搜索、大文件与文件类型视图";
            map.SetItems(view.MapItems); PopulateGrid(view.Rows);
            var selected = selectedPath == null ? null : view.Rows.FirstOrDefault(i => i.Entry is { } entry &&
                entry.Path.Equals(selectedPath, StringComparison.Ordinal) && entry.IsDirectory == previewSelection!.IsDirectory &&
                (entry.Storage == null || previewSelection.Storage == null || entry.Storage.Identity == previewSelection.Storage.Identity));
            if (selected != null) ApplySelection(selected, true, false);
            if (firstVisibleRow >= 0 && grid.RowCount > 0)
                ((WallpaperGrid)grid).PerformBufferedScroll(() => grid.FirstDisplayedScrollingRowIndex = Math.Min(firstVisibleRow, grid.RowCount - 1));
            previewDisplayedPath = current.Path;
            issues.Visible = false;
            map.Enabled = grid.Enabled = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing && ReferenceEquals(liveSession, session))
                status.Text = "实时预览暂未更新，扫描仍在继续：" + ex.Message;
        }
        finally { if (ReferenceEquals(viewCancellation, cancellation)) viewCancellation = null; }
    }

    private void ResetCards()
    {
        foreach (var card in new[] { totalCard, filesCard, foldersCard, timeCard }) { card.Value = "—"; card.Invalidate(); }
    }

    private void SetMode(int index)
    {
        if (showingPreview) return;
        typeFilter = index == 1 ? largestExtension : null;
        mode = index; navigation.SelectedIndex = index; navigation.Invalidate();
        ResetSearch();
        sortColumn = "size"; sortAscending = false;
        UpdateView(true);
    }

    private void OpenDirectory(DiskEntry directory)
    {
        selection = null;
        current = directory; ResetSearch(); mode = 0; typeFilter = null;
        if (sortColumn is "count" or "location") { sortColumn = "size"; sortAscending = false; }
        navigation.SelectedIndex = 0; navigation.Invalidate(); UpdateView();
    }

    private void ResetSearch()
    {
        searchTimer.Stop(); clearingSearch = true;
        try { search.Clear(); } finally { clearingSearch = false; }
    }

    private void UpdateView(bool preserveSelection = false) => _ = UpdateViewAsync(preserveSelection);

    private async Task UpdateViewAsync(bool preserveSelection)
    {
        viewVersion++;
        if (liveSession != null) { await UpdatePreviewAsync(); return; }
        if (current == null || scan == null) return;
        viewCancellation?.Cancel();
        using var cancellation = new CancellationTokenSource();
        viewCancellation = cancellation;
        var token = cancellation.Token;
        var directory = current;
        int requestedMode = mode;
        var previous = !preserveSelection ? null : selection != null && ReferenceEquals(selectionOwner, SelectionOwner)
            ? selection : ReferenceEquals(pendingSelectionOwner, SelectionOwner) ? pendingViewSelection : null;
        pendingViewSelection = previous; pendingSelectionOwner = SelectionOwner;
        var sort = sortColumn switch { "name" => ViewSort.Name, "count" => ViewSort.Count, "location" => ViewSort.Location, _ => ViewSort.Size };
        var request = new ViewRequest(directory, (ViewMode)requestedMode, search.Text, sort, sortAscending, typeFilter, metric,
            requestedMode == 1 ? largestMinimum : 0);
        UpdateLargestFilterEntry();
        pathBox.Text = current.Path;
        var scopeFacts = new List<string>();
        if (displayingPreviousResult) scopeFacts.Add("当前显示上一次扫描结果");
        if (directory.Incomplete) scopeFacts.Add("部分结果 · 当前目录未读全");
        if (directory.UnknownAllocationFiles > 0) scopeFacts.Add($"{directory.UnknownAllocationFiles:N0} 项占用未知");
        if (request.ExtensionFilter != null) scopeFacts.Add($"筛选 {request.ExtensionFilter}");
        if (request.Search.Trim().Length > 0) scopeFacts.Add("已搜索 · 统计卡仍为目录总量");
        if (scan.FastScanFallback != null) scopeFacts.Add("快扫已回退普通扫描");
        if (scan.Source is { } source)
        {
            scopeFacts.Add($"快照 {source.CapturedAt.LocalDateTime:HH:mm:ss}（非实时）");
            if (source.ExcludedReparseEntries > 0) scopeFacts.Add($"跳过 {source.ExcludedReparseEntries:N0} 个链接，目标未纳入");
        }
        SetScopeDetails(string.Join(" · ", scopeFacts));
        bool hasFilter = typeFilter != null || requestedMode == 1 && largestMinimum > 0;
        clearType.Visible = hasFilter;
        clearType.Text = requestedMode == 1 ? "清除筛选" : "清除类型筛选";
        if (filterColumn != null) filterColumn.Width = hasFilter ? 142 * DeviceDpi / 96f : 0;
        totalCard.Value = SizeFormat.Bytes(directory.Bytes(metric)) + (metric == SizeMetric.Allocated && directory.UnknownAllocationFiles > 0 ? " + 未知" : "");
        totalCard.Title = metric == SizeMetric.Allocated ? "实际占用空间" : "当前目录大小";
        totalCard.Caption = (metric == SizeMetric.Allocated ? "已知分配量 · 硬链接去重" : "文件逻辑大小 · 1024 进制") +
            (current.Incomplete ? " · 未读全" : "");
        filesCard.Value = SizeFormat.Number(current.FileCount);
        foldersCard.Value = SizeFormat.Number(current.FolderCount);
        timeCard.Value = scan.Elapsed.TotalSeconds < .01 ? "< 0.01 s" : scan.Elapsed.TotalSeconds < 1 ? $"{scan.Elapsed.TotalSeconds:0.00} s" : $"{scan.Elapsed.TotalSeconds:0.0} s";
        timeCard.Caption = IsIncomplete(scan) ? "结果不完整 · 查看未读取项" : scan.Source != null ? "含授权等待、扫描与快照清理" :
            scan.FastScanFallback != null ? "含快扫尝试和普通扫描" : "扫描完成 · 可随时重新扫描";
        foreach (var card in new[] { totalCard, filesCard, foldersCard, timeCard }) card.Invalidate();
        up.Enabled = current.Parent != null; home.Enabled = current != scan.Root;
        updating = true;
        try
        {
            grid.RowCount = 0; sortedRows = []; grid.Enabled = false;
            previousPage.Enabled = nextPage.Enabled = false;
            if (pagingRow != null) pagingRow.Height = 0;
            ApplyGridPresentation(requestedMode);
        }
        finally { updating = false; }
        ApplySelection(null, false, false);
        map.Enabled = false; map.LoadingView = true; map.SetItems([]);
        mapCaption.Text = "正在整理视图…";
        try
        {
            var built = await Task.Run(() =>
            {
                var result = ViewQuery.Build(request, token);
                var rebound = SelectionLinkage.Rebind(result.Rows, previous, directory, request.Metric, requestedMode);
                token.ThrowIfCancellationRequested();
                return (Result: result, Selected: rebound);
            }, token);
            if (IsDisposed || Disposing || !ReferenceEquals(viewCancellation, cancellation) || token.IsCancellationRequested) return;
            var result = built.Result;
            if (requestedMode == 2)
            {
                mapTitle.Text = "类型分布"; listTitle.Text = "文件类型";
                mapCaption.Text = "含子目录";
            }
            else
            {
                mapTitle.Text = requestedMode == 1 ? "大文件分布" : "空间分布";
                listTitle.Text = requestedMode == 1 ? request.ExtensionFilter != null ? $"{request.ExtensionFilter} 文件" : "最大的 500 个文件" : "文件与文件夹";
                mapCaption.Text = requestedMode == 1 ? "含子目录" : "";
            }
            if (displayingPreviousResult) mapTitle.Text += " · 旧结果";
            search.PlaceholderText = requestedMode switch { 1 => "搜索所有子目录的文件名…", 2 => "搜索扩展名或类型…", _ => "搜索当前层级名称…" };
            search.AccessibleDescription = search.PlaceholderText;
            SetScopeDetails(string.Join(" · ", scopeFacts));
            listBaseCaption = listCaption.Text = requestedMode == 1 ? $"{result.Rows.Count:N0} / {result.MatchedCount:N0}" : $"{result.Rows.Count:N0} 项";
            listCaption.AccessibleDescription = (requestedMode == 1 ? $"含子目录 · 匹配 {result.MatchedCount:N0} 个，显示最大 {result.Rows.Count:N0} 个。" : "") +
                "当前视图所列项目的数量与大小占比（大文件最多 500 个），分页只改变列表显示；分母为当前目录未筛选的大小。" +
                (request.Metric == SizeMetric.Allocated ? "占比仅按已知分配量计算，未知不计为零。" : "");
            scanTip.SetToolTip(listCaption, listCaption.Text + "\n" + listCaption.AccessibleDescription);
            grid.Columns["percent"]!.ToolTipText = listCaption.AccessibleDescription;
            map.TotalSize = directory.Bytes(request.Metric); map.Metric = request.Metric; map.ShowNested = requestedMode == 0;
            bool searched = request.Search.Trim().Length > 0;
            map.EmptyTitle = result.Rows.Count == 0 ? (searched ? "没有找到匹配项" : directory.Incomplete ? "当前目录的内容未能读取" : "这里还是空的") : "这些文件的大小为 0 B";
            if (request.Metric == SizeMetric.Allocated && result.Rows.Count > 0) map.EmptyTitle = "这些项目没有单独计入的数据占用";
            if (request.Metric == SizeMetric.Allocated && result.Rows.Any(i => i.UnknownFiles > 0)) map.EmptyTitle = "部分项目的占用空间未知";
            map.EmptyCaption = searched ? "试试其他名称或扩展名，按 Esc 清空搜索" : directory.Incomplete ? "查看底部的跳过项，确认访问权限后重新扫描" : "零字节文件和空文件夹仍会出现在右侧列表中";
            if (request.Metric == SizeMetric.Allocated && directory.UnknownAllocationFiles > 0) map.EmptyCaption = "右侧保留文件名和文件大小；底部可查看占用未知的原因";
            map.SetItems(result.MapItems);
            PopulateGrid(result.Rows);
            if (built.Selected != null) ApplySelection(built.Selected, true, false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing && ReferenceEquals(viewCancellation, cancellation))
            {
                status.Text = "整理视图失败：" + ex.Message;
                map.EmptyTitle = "无法整理当前视图"; map.EmptyCaption = "请重新扫描后再试";
            }
        }
        finally
        {
            if (ReferenceEquals(viewCancellation, cancellation))
            {
                viewCancellation = null;
                pendingViewSelection = null; pendingSelectionOwner = null;
                if (!IsDisposed && !Disposing) { map.LoadingView = false; map.Enabled = true; grid.Enabled = true; UpdateSelectionActions(); map.Invalidate(); }
            }
        }
    }

    private void PopulateGrid(List<MapItem> rows)
    {
        updating = true;
        grid.SuspendLayout();
        try
        {
            // Virtual mode avoids creating one WinForms row for every entry in huge folders.
            sortedRows = rows;
            ApplyGridPresentation(mode);
            FitDetailedNumericColumns(rows);
            grid.VirtualMode = true;
            PopulatePage(0);
            foreach (DataGridViewColumn col in grid.Columns)
                col.HeaderText = (col.Name switch { "name" => mode == 2 ? "类型" : mode == 1 && sortColumn == "location" ? "名称 · 按位置" : "名称", "size" => metric == SizeMetric.Allocated ? "占用" : "大小", "count" => "文件数", "location" => "所在位置", _ => "占比" }) +
                    (col.Name == sortColumn || col.Name == "name" && mode == 1 && sortColumn == "location" ? sortAscending ? " ↑" : " ↓" : "");
        }
        finally { grid.ResumeLayout(); updating = false; }
        ApplySelection(null, false, false);
    }

    private void PopulatePage(int requestedPage)
    {
        ((WallpaperGrid)grid).StopLocateFlash();
        ((WallpaperGrid)grid).ContainingRow = -1;
        var page = PageSlice.Create(sortedRows.Count, requestedPage);
        pageIndex = page.Index;
        bool wasUpdating = updating;
        updating = true;
        grid.SuspendLayout();
        try
        {
            grid.RowCount = 0;
            grid.RowCount = page.Length;
            grid.ClearSelection();
            previousPage.Enabled = page.Index > 0;
            nextPage.Enabled = page.Index + 1 < page.Pages;
            pageInfo.Text = $"第 {page.Index + 1:N0} / {page.Pages:N0} 页";
            if (pagingRow != null) pagingRow.Height = page.Pages > 1 ? 42 * DeviceDpi / 96f : 0;
        }
        finally { grid.ResumeLayout(); updating = wasUpdating; }
    }

    private List<MapItem> sortedRows = [];
    private MapItem? RowItem(int index)
    {
        int globalIndex = pageIndex * PageSlice.Size + index;
        return index >= 0 && globalIndex < sortedRows.Count ? sortedRows[globalIndex] : null;
    }

    protected override void OnLoad(EventArgs e)
    {
        PrepareInitialLayout();
        base.OnLoad(e);
        grid.CellValueNeeded += (_, args) =>
        {
            if (RowItem(args.RowIndex) is not { } item) return;
            args.Value = grid.Columns[args.ColumnIndex].Name switch
            {
                "name" => mode == 1 && item.Entry != null ? item.Name + "\n" + FileListPresentation.RelativeLocation(item, current) : item.Name, "size" => SizeText(item),
                "count" => SizeFormat.Number(item.Count),
                "location" => FileListPresentation.RelativeLocation(item, current),
                _ => SizeFormat.Percent(item.Size, current?.Bytes(metric) ?? 0)
            };
        };
        grid.CellToolTipTextNeeded += (_, args) =>
        {
            if (RowItem(args.RowIndex) is not { } item) return;
            args.ToolTipText = item.Entry?.Path ?? $"{item.Name} · {item.Count:N0} 个文件 · {SizeFormat.Bytes(item.Size)}";
        };
    }

    private void SelectItem(MapItem? item, bool syncGrid)
    {
        pendingViewSelection = null; pendingSelectionOwner = null;
        ApplySelection(item, syncGrid, syncGrid);
    }

    private void ApplySelection(MapItem? item, bool syncGrid, bool feedback)
    {
        selectionRevision++;
        selection = item; selectionOwner = item == null ? null : SelectionOwner;
        map.SelectItem(item);
        var surface = (WallpaperGrid)grid;
        surface.StopLocateFlash(); surface.ContainingRow = -1;
        string? hint = null;
        if (syncGrid)
        {
            bool previousUpdating = updating;
            updating = true;
            try
            {
                grid.ClearSelection();
                int exact = SelectionLinkage.FindRow(sortedRows, item);
                int index = exact >= 0 ? exact : SelectionLinkage.ContainingRow(sortedRows, item, current);
                if (index >= 0)
                {
                    bool acrossPages = index / PageSlice.Size != pageIndex;
                    if (acrossPages) PopulatePage(index / PageSlice.Size);
                    int row = index % PageSlice.Size;
                    surface.PerformBufferedScroll(() =>
                    {
                        int before = grid.FirstDisplayedScrollingRowIndex;
                        int target = SelectionLinkage.ScrollTarget(before, grid.DisplayedRowCount(false), row);
                        if (before != target) grid.FirstDisplayedScrollingRowIndex = target;
                        if (exact >= 0)
                        {
                            grid.CurrentCell = grid.Rows[row].Cells[grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible)!.Index];
                            grid.Rows[row].Selected = true;
                        }
                        else { grid.CurrentCell = null; surface.ContainingRow = row; }
                    });
                    hint = exact < 0 ? "所在目录" : acrossPages ? "已跨页定位" : feedback ? "已定位" : null;
                    if (feedback && exact >= 0) surface.FlashLocatedRow(row);
                }
            }
            finally { updating = previousUpdating; }
        }
        SetLocationFeedback(hint);
        UpdateSelectionActions();
        if (item == null)
        {
            detailTitle.SetDetails(null, filePathFont);
            detailPath.Text = "";
            return;
        }
        var details = SelectionDetails.Create(item, metric, mode, scopeDetails);
        detailTitle.SetDetails(details, filePathFont);
        detailPath.Text = details.Path.Length > 0 ? details.Path : details.Note;
        detailTitle.AccessibleDescription = details.Note;
    }

    private void SetLocationFeedback(string? hint)
    {
        string count = listBaseCaption.Length > 0 ? listBaseCaption : $"{sortedRows.Count:N0} 项";
        listCaption.Text = count + (hint == null ? "" : " · " + hint);
        var page = PageSlice.Create(sortedRows.Count, pageIndex);
        pageInfo.Text = (hint == null ? "" : hint + " · ") + $"第 {page.Index + 1:N0} / {page.Pages:N0} 页";
    }

    private void UpdateSelectionActions()
    {
        var details = selection == null ? null : SelectionDetails.Create(selection, metric, mode, scopeDetails);
        reveal.Text = details?.ActionText ?? "定位文件";
        reveal.Enabled = selection != null && grid.Enabled && map.Enabled;
        selectionDetails.Enabled = selection != null;
        bool internalEntry = selection?.Entry?.Parent != null && mode == 0 &&
            SelectionLinkage.FindRow(sortedRows, selection) < 0 && SelectionLinkage.ContainingRow(sortedRows, selection, current) >= 0;
        showInList.Visible = internalEntry;
        showInList.Enabled = internalEntry && liveSession == null && grid.Enabled;
        if (detailActionsColumn != null && inListActionColumn != null)
        {
            float scale = DeviceDpi / 96f;
            inListActionColumn.Width = internalEntry ? 112 * scale : 0;
            detailActionsColumn.Width = (internalEntry ? 292 : 180) * scale;
        }
    }

    private void ActivateSelection()
    {
        if (selection == null || !ReferenceEquals(selectionOwner, SelectionOwner)) return;
        if (selection.IsAggregate) { grid.Focus(); return; }
        ActivateItem(selection);
    }

    private async Task NavigateToEntryAsync(DiskEntry entry)
    {
        if (entry.Parent == null || liveSession != null || scan == null || !ReferenceEquals(selectionOwner, scan)) return;
        var owner = scan;
        current = entry.Parent; selection = null; typeFilter = null; mode = 0; ResetSearch();
        if (sortColumn is "count" or "location") { sortColumn = "size"; sortAscending = false; }
        navigation.SelectedIndex = 0; navigation.Invalidate();
        var update = UpdateViewAsync(false); long version = viewVersion;
        await update;
        if (IsDisposed || Disposing || viewVersion != version || !ReferenceEquals(scan, owner) || !ReferenceEquals(current, entry.Parent)) return;
        var row = sortedRows.FirstOrDefault(i => ReferenceEquals(i.Entry, entry));
        if (row != null) ApplySelection(row, true, true);
    }

    private void ShowSelectionDetails()
    {
        if (selection == null) return;
        long revision = selectionRevision;
        object? owner = SelectionOwner;
        using var dialog = new SelectionDetailsDialog(SelectionDetails.Create(selection, metric, mode, scopeDetails));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (IsDisposed || Disposing || selectionRevision != revision || !ReferenceEquals(owner, SelectionOwner)) return;
        ActivateSelection();
    }

    private void ActivateItem(MapItem item)
    {
        if (mode == 2 && item.Entry == null && !item.IsAggregate)
        {
            typeFilter = largestExtension = item.Name; mode = 1; navigation.SelectedIndex = 1;
            ResetSearch(); sortColumn = "size"; sortAscending = false; UpdateView();
        }
        else if (item.Entry is { IsDirectory: true } directory) OpenDirectory(directory);
        else if (item.Entry != null) { SelectItem(item, true); RevealSelection(); }
    }

    private async void RevealSelection()
    {
        if (selection?.Entry is not { } entry || !ReferenceEquals(selectionOwner, SelectionOwner)) return;
        var observedOwner = SelectionOwner;
        var observedScan = showingPreview ? null : scan;
        long revision = selectionRevision;
        reveal.Enabled = false;
        try
        {
            var result = await Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(entry.Path) && !Directory.Exists(entry.Path)) return 1;
                    if (observedScan?.Source != null && !(entry.Storage != null && NativeStorage.TryRead(entry.Path, entry.IsDirectory,
                        File.GetAttributes(entry.Path), out var live, out _) && live?.Identity == entry.Storage.Identity)) return 2;
                    return 0;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
                { return 2; }
            });
            if (IsDisposed || Disposing || selectionRevision != revision || !ReferenceEquals(SelectionOwner, observedOwner) ||
                !ReferenceEquals(selection?.Entry, entry)) return;
            if (result != 0)
            {
                MessageBox.Show(this, result == 1 ? "该项目已移动或删除，请重新扫描。" : "该路径已变化或无法核对身份，请重新扫描后再定位。",
                    "无法定位当前项目", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            TryAction(() => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{entry.Path}\"") { UseShellExecute = true }));
        }
        finally
        {
            if (!IsDisposed && !Disposing) UpdateSelectionActions();
        }
    }

    private void TryAction(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException)
        { MessageBox.Show(this, ex.Message, "操作未完成", MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    private void ShowRefreshDetails()
    {
        if (scan == null) return;
        using var dialog = new Form { Text = "最近完成的扫描 · 刷新详情", Size = new Size(780, 520), StartPosition = FormStartPosition.CenterParent,
            BackColor = Theme.Surface, ForeColor = Theme.Text, MinimizeBox = false, Font = Theme.Font(9), Padding = new Padding(18) };
        var text = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, WordWrap = true,
            BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = Theme.Font(10) };
        var sections = new List<string>();
        if (scan.Statistics is { } stats) sections.Add(RefreshPresentation.Details(stats) + "\n\n" + ScanPolicy.Explain(stats.Mode));
        if (scan.Source is { } source)
            sections.Add($"只读快照：{source.CapturedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}（非实时）\n" +
                $"链接及目标未纳入：{source.ExcludedReparseEntries:N0} 项");
        if (scopeDetails.Length > 0) sections.Add(scopeDetails);
        sections.Add($"跳过：{scan.Skipped:N0} 项；占用未知：{scan.Root.UnknownAllocationFiles:N0} 项");
        text.Text = string.Join("\n\n", sections).Replace("\n", "\r\n");
        dialog.Controls.Add(text); dialog.ShowDialog(this);
    }

    private void ShowIssues()
    {
        if (scan == null) return;
        using var dialog = new Form { Text = $"未读取项 · 跳过 {scan.Skipped:N0}，占用未知 {scan.Root.UnknownAllocationFiles:N0}", Size = new Size(850, 520), StartPosition = FormStartPosition.CenterParent, BackColor = Theme.Surface, ForeColor = Theme.Text, MinimizeBox = false, Font = Theme.Font(9) };
        var text = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, WordWrap = false, BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = Theme.Font(9) };
        text.Text = "范围：本次扫描根目录及其全部子目录，不受当前视图筛选影响。\r\n跳过项未纳入文件大小统计；占用未知的文件仍计入文件大小，但不假定其占用为 0。\r\n两类各最多保留 2,000 条详情；条数可能少于实际未读取项。\r\n" +
            (scan.Source is { ExcludedReparseEntries: > 0 } ? "本次快扫跳过链接/重解析点，链接及其目标均未纳入统计；没有跟随链接或遍历目标。详情截断时，各子目录的完整性保守标为未读全。\r\n" : "") +
            (scan.Root.Incomplete && scan.Issues.Count == 0 ? "目录标记为未读全，但没有保留逐项原因；请重新扫描核验。\r\n" : "") + "\r\n" + string.Join("\r\n\r\n", scan.Issues.Concat(scan.AllocationIssues).Select(i => $"{i.Path}\r\n{i.Reason}"));
        dialog.Padding = new Padding(18); dialog.Controls.Add(text); dialog.ShowDialog(this);
    }

    private async Task RestoreSavedBackground()
    {
        try
        {
            var saved = await Task.Run(() => BackgroundSettings.Load(backgroundSettingsPath));
            if (saved == null) return;
            if (IsDisposed || Disposing) saved.Dispose();
            else ApplyBackground(saved.Image, saved.View, saved.AutomaticAccent);
        }
        catch (Exception error) when (BackgroundSettings.IsFileError(error))
        {
            diagnostics?.Failure(DiagnosticKind.BackgroundReadFailed, error);
            if (!IsDisposed && !Disposing && scanCancellation == null)
            {
                status.Text = "自定义背景无法读取，已使用默认背景。";
                refreshInfo.Text = "已使用默认背景";
                scanTip.SetToolTip(refreshInfo, status.Text);
            }
        }
        finally { if (!IsDisposed && !Disposing) backgroundSettings.Enabled = true; }
    }

    private void EditBackground()
    {
        if (BackgroundImage is not { } current) return;
        var originalDisplay = DisplayOptions;
        using var dialog = new BackgroundDialog(current, BackgroundCrop, automaticBackgroundAccent, ClientSize,
            backgroundSettingsPath, isDefault: !HasCustomBackground,
            reportFailure: (kind, error) => diagnostics?.Failure(kind, error), display: DisplayOptions,
            displayPath: displaySettingsPath, previewDisplay: ApplyDisplayOptions);
        if (dialog.ShowDialog(this) != DialogResult.OK) { ApplyDisplayOptions(originalDisplay); return; }
        if (dialog.RestoredDefault) ApplyBackground(Wallpaper.Load(), BackgroundView.Default, Theme.DefaultAccent, useDefault: true);
        else if (dialog.Result is { } result) ApplyBackground(result.Image, result.View, result.AutomaticAccent);
        ApplyDisplayOptions(dialog.DisplayResult ?? originalDisplay);
    }

    private void ApplyBackground(Bitmap image, BackgroundView view, Color automatic, bool useDefault = false)
    {
        InvalidateSoftwareReview();
        var previous = BackgroundImage;
        BackgroundCrop = view;
        HasCustomBackground = !useDefault;
        automaticBackgroundAccent = automatic;
        Theme.SetAccent(useDefault ? null : view.AccentArgb is int argb ? Color.FromArgb(argb) : automatic);
        if (diagnosticsWindow is { IsDisposed: false }) diagnosticsWindow.ApplyTheme();
        if (activityDetails is { IsDisposed: false }) activityDetails.ApplyTheme();
        WallpaperRaster.Dispose();
        BackgroundImage = image;
        grid.DefaultCellStyle.SelectionBackColor = Theme.Selection;
        grid.GridColor = useDefault ? Color.FromArgb(239, 224, 217) : Theme.Mix(Theme.Border, Theme.Surface, .55f);
        previous?.Dispose();
        UpdateTextSurfaces(this);
        // A fully covered root may receive no GDI paint after invalidation.
        // Retire the old compositor image at the background commit itself.
        if (compositionReady) PublishCompositionBackdrop(dibCoverage?.RootFrame(ClientSize));
        Invalidate(true);

        void UpdateTextSurfaces(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is Label or CheckBox)
                    child.BackColor = Color.Transparent;
                UpdateTextSurfaces(child);
            }
        }
    }

    private async void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.O) { e.Handled = e.SuppressKeyPress = true; await ChooseFolder(); }
        else if (e.KeyCode == Keys.F5) { e.Handled = true; if (!softwareOverviewActive) { if (e.Control) await ForceRefresh(); else if (scan != null) await ScanFolder(scan.Root.Path); } }
        else if (e.Alt && e.KeyCode == Keys.Up) { e.Handled = true; if (!softwareOverviewActive && current?.Parent != null) OpenDirectory(current.Parent); }
        else if (e.KeyCode == Keys.Escape) { if (!softwareOverviewActive) search.Text = ""; }
        else if (e.Control && e.KeyCode == Keys.F) { e.Handled = e.SuppressKeyPress = true; if (!softwareOverviewActive) { search.Focus(); search.SelectAll(); } }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            softwareReviewSession.Dispose();
            softwareReviewDialog?.Dispose(); softwareReviewDialog = null;
            compositionBackdrop?.Dispose(); compositionBackdrop = null;
            opaqueRedirect?.Dispose();opaqueRedirect=null;
            dibCoverage?.Dispose(); dibCoverage = null;
            layoutPresentation?.Dispose();
            completeRecovery = null;
            searchTimer.Dispose(); previewTimer.Dispose(); scanTip.Dispose(); filePathFont.Dispose(); scanCancellation?.Cancel(); viewCancellation?.Cancel();
            activityMonitor?.Dispose();
            activityDetails?.Dispose();
            activityClock.Dispose();
            WallpaperRaster.Dispose();
            var image = BackgroundImage; BackgroundImage = null; image?.Dispose();
        }
        base.Dispose(disposing);
    }
}

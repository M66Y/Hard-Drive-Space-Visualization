using System.ComponentModel;
using System.Drawing.Drawing2D;
using DiskAtlas.SoftwareAnalysis;

namespace DiskAtlas;

// The overview deliberately retains only per-location numbers. A ScanResult
// belongs to the existing single-root workspace and must not become a second
// cached tree or a misleading cross-root allocation total here.
internal sealed class SoftwareOverviewPanel : UserControl
{
    private sealed record LocationNumbers(long Logical, long Allocated, long Files, long Folders,
        long UnknownAllocation, long Skipped, bool Incomplete);

    private readonly Dictionary<string, LocationNumbers> numbers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> scanStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> removableLocations = new(StringComparer.OrdinalIgnoreCase);
    private readonly ContextMenuStrip locationMenu = Theme.CreateContextMenu();
    private readonly ToolStripMenuItem removeLocation = new("移除关联") { Enabled = false };
    private SoftwareOverview? overview;
    private string? selectedPath;
    private bool updatingRows;
    private bool hasFolderResult;
    private string? reviewablePath;
    private bool reviewBusy;
    private bool discoveryBusy;

    private readonly WallpaperTable layout = Table(1, 5, WallpaperSurface.Ambient);
    private readonly WallpaperTable tiles = Table(1, 5, WallpaperSurface.Canvas);
    private readonly WallpaperGrid locations = new();
    private readonly Font locationPathFont = Theme.Font(Theme.CaptionFontSize);
    private readonly List<SoftwareLocationTile> tileControls = [];
    private readonly NoHoverLabel scope = Label("", Theme.BodyFontSize);
    private readonly NoHoverLabel mapHeading = Label("已纳入位置", 12, true);
    private readonly NoHoverLabel listHeading = Label("关联位置", 12, true);
    private readonly NoHoverLabel evidenceTitle = Label("尚未选择软件", Theme.BodyFontSize, true);
    private readonly NoHoverLabel evidence = Label("", Theme.CaptionFontSize);
    private readonly StatCard includedCard = Card("已纳入位置", "仅分析有依据的位置", true);
    private readonly StatCard logicalCard = Card("选中位置 · 文件大小", "选择位置开始扫描");
    private readonly StatCard allocatedCard = Card("选中位置 · 实际占用", "选择位置开始扫描");
    private readonly StatCard pendingCard = Card("未纳入位置", "待确认或共享，不扫描");
    private readonly ActionButton chooseFolder = new("选择文件夹") { Dock = DockStyle.Fill, Subtle = true };
    private readonly ActionButton chooseSoftware = new("＋  选择软件", true) { Dock = DockStyle.Fill };
    internal readonly ActionButton BackgroundSettings = new("背景设置") { Dock = DockStyle.Fill, Subtle = true };
    internal readonly ActionButton Diagnostics = new("诊断") { Dock = DockStyle.Fill, Subtle = true };
    private readonly ActionButton addLocation = new("添加位置") { Dock = DockStyle.Fill, Subtle = true };
    private readonly ActionButton backToFolder = new("返回文件夹") { Dock = DockStyle.Fill, Subtle = true };
    private readonly ActionButton enterLocation = new("进入此位置分析", true) { Dock = DockStyle.Fill, Enabled = false };
    private readonly ActionButton reviewLocation = new("分析数据用途") { Dock = DockStyle.Fill, Enabled = false, Visible = false, Subtle = true };
    private readonly ColumnStyle backColumn = new(SizeType.Absolute, 0);
    private readonly ColumnStyle reviewColumn = new(SizeType.Absolute, 0);

    internal event Action<SoftwareLocation>? LocationRequested;
    internal event Action<SoftwareLocation>? RemoveLocationRequested;
    internal event Action? AddLocationRequested;
    internal event Action? BackToFolderRequested;
    internal event Action? ChooseSoftwareRequested;
    internal event Action? ChooseFolderRequested;
    internal event Action<bool>? ReviewLocationRequested;
    internal event Action? SelectedLocationChanged;

    internal void EnableReviewEntry(bool enabled)
    {
        reviewColumn.Width = enabled ? 164 * DeviceDpi / 96f : 0;
        reviewLocation.Visible = enabled;
    }

    internal void SetReviewState(string? currentRoot, bool busy)
    {
        reviewablePath = currentRoot == null ? null : Key(currentRoot);
        reviewBusy = busy;
        UpdateReviewAction();
    }

    internal void SetDiscoveryBusy(bool busy)
    {
        if (discoveryBusy == busy) return;
        discoveryBusy = busy;
        UpdateActionState();
    }

    internal void SetRemovableLocations(IEnumerable<string> paths)
    {
        removableLocations.Clear();
        foreach (string path in paths) removableLocations.Add(Key(path));
        UpdateRemoveAction();
    }

    internal bool HasScanSummary(string path) => numbers.ContainsKey(Key(path));

    private SoftwareLocation? RemovableSelection() => !discoveryBusy && SelectedLocation is { } selected &&
        removableLocations.Contains(Key(selected.Path)) ? selected : null;

    private void UpdateRemoveAction() => removeLocation.Enabled = RemovableSelection() != null;

    private void UpdateReviewAction()
    {
        reviewLocation.Text = reviewBusy ? "取消分析" : "分析数据用途";
        reviewLocation.Enabled = !discoveryBusy && (reviewBusy || SelectedLocation is { CanScan: true } selected &&
            string.Equals(Key(selected.Path), reviewablePath, StringComparison.OrdinalIgnoreCase));
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool HasFolderResult
    {
        get => hasFolderResult;
        set
        {
            if (hasFolderResult == value) return;
            hasFolderResult = value;
            backColumn.Width = value ? 112 * DeviceDpi / 96f : 0;
            backToFolder.Visible = value;
        }
    }

    internal SoftwareLocation? SelectedLocation => overview?.Locations.FirstOrDefault(
        location => string.Equals(Key(location.Path), selectedPath, StringComparison.OrdinalIgnoreCase));

    internal SoftwareOverviewPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.Transparent;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        layout.Dock = DockStyle.Fill;
        layout.Padding = new Padding(28, 18, 28, 12);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        Controls.Add(layout);

        var header = Table(7, 1, WallpaperSurface.Ambient);
        foreach (float width in new[] { 136f, 142f, 112f })
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
        header.ColumnStyles.Add(backColumn);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int buttonColumn = 0;
        foreach (var button in new[] { chooseFolder, chooseSoftware, addLocation, backToFolder, BackgroundSettings, Diagnostics })
        {
            button.Margin = new Padding(0, 0, 10, 12);
            header.Controls.Add(button, buttonColumn++, 0);
        }
        backToFolder.Visible = false;
        layout.Controls.Add(header, 0, 0);

        var cards = Table(4, 1, WallpaperSurface.Ambient);
        for (int column = 0; column < 4; column++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        StatCard[] cardControls = [includedCard, logicalCard, allocatedCard, pendingCard];
        for (int column = 0; column < cardControls.Length; column++)
        {
            cardControls[column].Margin = new Padding(0, 5, column == 3 ? 0 : 8, 9);
            cards.Controls.Add(cardControls[column], column, 0);
        }
        layout.Controls.Add(cards, 0, 1);

        var breadcrumb = Table(1, 1, WallpaperSurface.Chrome);
        breadcrumb.Framed = true;
        breadcrumb.Padding = new Padding(16, 2, 16, 2);
        breadcrumb.Margin = new Padding(0, 0, 0, 10);
        breadcrumb.Controls.Add(scope, 0, 0);
        layout.Controls.Add(breadcrumb, 0, 2);

        var analysis = Table(2, 1, WallpaperSurface.Ambient);
        analysis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 59));
        analysis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 41));
        var mapPanel = Table(1, 2, WallpaperSurface.Canvas);
        mapPanel.Framed = true;
        mapPanel.Padding = new Padding(1);
        mapPanel.Margin = new Padding(0, 0, 8, 0);
        mapPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        mapPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mapHeading.Margin = new Padding(15, 0, 0, 0);
        mapPanel.Controls.Add(mapHeading, 0, 0);
        tiles.Padding = new Padding(8);
        tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 4; row++) tiles.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        tiles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mapPanel.Controls.Add(tiles, 0, 1);
        analysis.Controls.Add(mapPanel, 0, 0);

        var listPanel = Table(1, 2, WallpaperSurface.Data);
        listPanel.Framed = true;
        listPanel.Padding = new Padding(1);
        listPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        listPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        listHeading.Margin = new Padding(15, 0, 0, 0);
        listPanel.Controls.Add(listHeading, 0, 0);
        ConfigureGrid();
        listPanel.Controls.Add(locations, 0, 1);
        analysis.Controls.Add(listPanel, 1, 0);
        layout.Controls.Add(analysis, 0, 3);

        var footer = Table(3, 1, WallpaperSurface.Chrome);
        footer.Framed = true;
        footer.Margin = new Padding(0, 10, 0, 0);
        footer.Padding = new Padding(14, 8, 12, 8);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(reviewColumn);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184));
        var footerLabels = Table(1, 2, WallpaperSurface.Chrome);
        footerLabels.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        footerLabels.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        footerLabels.Controls.Add(evidenceTitle, 0, 0);
        footerLabels.Controls.Add(evidence, 0, 1);
        evidence.WrapText = false;
        evidence.Margin = new Padding(0, 0, 10, 0);
        footer.Controls.Add(footerLabels, 0, 0);
        reviewLocation.Margin = new Padding(0, 0, 8, 0);
        footer.Controls.Add(reviewLocation, 1, 0);
        enterLocation.Margin = new Padding(0, 0, 0, 0);
        footer.Controls.Add(enterLocation, 2, 0);
        layout.Controls.Add(footer, 0, 4);

        chooseFolder.Click += (_, _) => ChooseFolderRequested?.Invoke();
        chooseSoftware.Click += (_, _) => ChooseSoftwareRequested?.Invoke();
        addLocation.Click += (_, _) => AddLocationRequested?.Invoke();
        backToFolder.Click += (_, _) => BackToFolderRequested?.Invoke();
        reviewLocation.Click += (_, _) => ReviewLocationRequested?.Invoke(reviewBusy);
        enterLocation.Click += (_, _) =>
        {
            if (SelectedLocation is { CanScan: true } selected) LocationRequested?.Invoke(selected);
        };
        UpdateContent();
    }

    internal void SetOverview(SoftwareOverview value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (overview == null || !string.Equals(Key(overview.ExecutablePath), Key(value.ExecutablePath), StringComparison.OrdinalIgnoreCase))
        {
            numbers.Clear();
            scanStates.Clear();
            selectedPath = null;
        }
        overview = value;
        var knownPaths = value.Locations.Select(location => Key(location.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var eligiblePaths = value.Locations.Where(location => location.CanScan).Select(location => Key(location.Path))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string path in numbers.Keys.Where(path => !eligiblePaths.Contains(path)).ToArray()) numbers.Remove(path);
        foreach (string path in scanStates.Keys.Where(path => !knownPaths.Contains(path)).ToArray()) scanStates.Remove(path);
        if (selectedPath == null || !knownPaths.Contains(selectedPath))
            selectedPath = value.Locations.FirstOrDefault(location => location.CanScan) is { } first
                ? Key(first.Path) : value.Locations.Count > 0 ? Key(value.Locations[0].Path) : null;
        UpdateContent();
    }

    internal void ClearOverview()
    {
        overview = null;
        selectedPath = null;
        removableLocations.Clear();
        numbers.Clear();
        scanStates.Clear();
        HasFolderResult = false;
        UpdateContent();
    }

    internal void SetLocationResult(string path, ScanResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        string key = Key(path);
        if (!string.Equals(Key(result.Root.Path), key, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("扫描结果与关联位置不一致。", nameof(result));
        if (overview?.Locations.Any(location => location.CanScan &&
            string.Equals(Key(location.Path), key, StringComparison.OrdinalIgnoreCase)) != true) return;
        bool incomplete = result.Skipped > 0 || result.Root.Incomplete || result.Root.UnknownAllocationFiles > 0;
        numbers[key] = new(result.Root.Size, result.Root.AllocatedSize, result.Root.FileCount,
            result.Root.FolderCount, result.Root.UnknownAllocationFiles, result.Skipped, incomplete);
        scanStates.Remove(key);
        selectedPath = key;
        UpdateContent();
    }

    internal void SetLocationScanState(string path, string state)
    {
        string key = Key(path);
        if (overview?.Locations.Any(location => location.CanScan &&
            string.Equals(Key(location.Path), key, StringComparison.OrdinalIgnoreCase)) != true) return;
        if (string.IsNullOrWhiteSpace(state)) scanStates.Remove(key);
        else if (state is "扫描中" or "已取消" or "失败") scanStates[key] = state;
        else throw new ArgumentOutOfRangeException(nameof(state));
        selectedPath = key;
        UpdateContent();
    }

    private static string Key(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static WallpaperTable Table(int columns, int rows, WallpaperSurface surface)
    {
        var panel = new WallpaperTable
        {
            ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty,
            Padding = Padding.Empty, BackColor = Color.Transparent, Surface = surface
        };
        if (columns == 1) panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (rows == 1) panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return panel;
    }

    private static NoHoverLabel Label(string text, float size, bool bold = false) => new()
    {
        Text = text, Font = Theme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = bold ? Theme.Text : Theme.Muted, BackColor = Color.Transparent,
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
    };

    private static StatCard Card(string title, string caption, bool highlight = false) => new()
    {
        Title = title, Caption = caption, Highlight = highlight, Value = "—", Dock = DockStyle.Fill, ShowCaption = false
    };

    private void ConfigureGrid()
    {
        locations.Dock = DockStyle.Fill;
        locations.Margin = Padding.Empty;
        locations.BorderStyle = BorderStyle.None;
        locations.BackgroundColor = Theme.Surface;
        locations.GridColor = Theme.Border;
        locations.EnableHeadersVisualStyles = false;
        locations.ShowCellToolTips = false;
        locations.ReadOnly = true;
        locations.AllowUserToAddRows = false;
        locations.AllowUserToDeleteRows = false;
        locations.AllowUserToResizeRows = false;
        locations.AllowUserToResizeColumns = false;
        locations.RowHeadersVisible = false;
        locations.MultiSelect = false;
        locations.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        locations.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        locations.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        locations.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        locations.ColumnHeadersHeight = 38;
        locations.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        locations.RowTemplate.Height = FileListPresentation.RowHeight(96, detailed: true);
        locations.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        locations.DefaultCellStyle.Padding = new Padding(12, 0, 6, 0);
        locations.DefaultCellStyle.Font = Theme.Font(Theme.BodyFontSize);
        locations.DefaultCellStyle.ForeColor = Theme.Text;
        locations.DefaultCellStyle.SelectionForeColor = Theme.Text;
        locations.DefaultCellStyle.SelectionBackColor = Theme.Selection;
        locations.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface;
        locations.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
        locations.ColumnHeadersDefaultCellStyle.Font = Theme.Font(Theme.CaptionFontSize, FontStyle.Bold);
        locations.ColumnHeadersDefaultCellStyle.Padding = new Padding(12, 0, 0, 0);
        locations.Columns.Add(new DataGridViewTextBoxColumn { Name = "location", HeaderText = "位置", FillWeight = 62, SortMode = DataGridViewColumnSortMode.NotSortable });
        locations.Columns.Add(new DataGridViewTextBoxColumn { Name = "size", HeaderText = "大小", FillWeight = 19, SortMode = DataGridViewColumnSortMode.NotSortable });
        locations.Columns.Add(new DataGridViewTextBoxColumn { Name = "status", HeaderText = "归属", FillWeight = 19, SortMode = DataGridViewColumnSortMode.NotSortable });
        locations.Columns["size"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        locations.Columns["size"]!.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        locations.Columns["size"]!.DefaultCellStyle.Padding = new Padding(2, 0, 10, 0);
        locations.Columns["size"]!.HeaderCell.Style.Padding = locations.Columns["size"]!.DefaultCellStyle.Padding;
        locations.CellPainting += PaintLocationCell;
        locations.AccessibleName = "软件关联位置列表";
        locationMenu.Items.Add(removeLocation);
        locationMenu.Opening += (_, _) => UpdateRemoveAction();
        removeLocation.Click += (_, _) =>
        {
            if (RemovableSelection() is { } selected) RemoveLocationRequested?.Invoke(selected);
        };
        locations.ContextMenuStrip = locationMenu;
        // SelectionChanged runs before CurrentRow is updated on some native
        // DataGridView paths. CurrentCellChanged sees the row the user actually
        // moved to, including keyboard navigation.
        locations.CurrentCellChanged += (_, _) =>
        {
            if (updatingRows || locations.CurrentRow?.Tag is not SoftwareLocation selected) return;
            SelectLocation(selected);
        };
        locations.CellMouseDown += (_, eventArgs) =>
        {
            if (eventArgs.Button != MouseButtons.Right || eventArgs.RowIndex < 0) return;
            locations.CurrentCell = locations.Rows[eventArgs.RowIndex].Cells[0];
            if (locations.Rows[eventArgs.RowIndex].Tag is SoftwareLocation selected) SelectLocation(selected);
        };
        locations.CellMouseClick += (_, eventArgs) =>
        {
            if (eventArgs.Button == MouseButtons.Left && eventArgs.RowIndex >= 0 &&
                locations.Rows[eventArgs.RowIndex].Tag is SoftwareLocation { CanScan: true } selected)
            {
                SelectLocation(selected);
                if (!discoveryBusy) LocationRequested?.Invoke(selected);
            }
        };
    }

    private void PaintLocationCell(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 0 || e.Graphics is not { } graphics ||
            locations.Rows[e.RowIndex].Tag is not SoftwareLocation location) return;
        var saved = graphics.Save();
        try
        {
            graphics.SetClip(Rectangle.Intersect(e.CellBounds, e.ClipBounds), CombineMode.Intersect);
            locations.PaintCellSurface(e);
            var bands = FileListPresentation.Bands(e.CellBounds, locations.DeviceDpi, detailed: true);
            bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
            Color foreground = SystemInformation.HighContrast
                ? selected ? SystemColors.HighlightText : SystemColors.WindowText : Theme.Text;
            using var dot = new SolidBrush(DisplayPreferences.For(this).CategoryColor("文件夹"));
            graphics.FillRectangle(dot, bands.Dot);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping;
            Theme.TextAt(graphics, Path.GetFileName(Path.TrimEndingDirectorySeparator(location.Path)),
                e.CellStyle!.Font ?? locations.Font, foreground, bands.Name, flags);
            TextRenderer.DrawText(graphics, location.Path, locationPathFont, bands.Path,
                SystemInformation.HighContrast ? foreground : Theme.Muted,
                flags | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
            e.Paint(e.ClipBounds, DataGridViewPaintParts.Border);
            if (selected && locations.Focused && locations.CurrentCellAddress == new Point(e.ColumnIndex, e.RowIndex))
                e.Paint(e.ClipBounds, DataGridViewPaintParts.Focus);
            e.Handled = true;
        }
        finally { graphics.Restore(saved); }
    }

    private void UpdateActionState()
    {
        chooseFolder.Enabled = chooseSoftware.Enabled = !discoveryBusy;
        chooseSoftware.Text = discoveryBusy ? "识别中…" : "＋  选择软件";
        addLocation.Enabled = overview != null && !discoveryBusy;
        enterLocation.Enabled = SelectedLocation?.CanScan == true && !discoveryBusy;
        enterLocation.Text = SelectedLocation?.CanScan == true ? "进入此位置分析" : "此位置不可扫描";
        foreach (var tile in tileControls) tile.Enabled = !discoveryBusy;
        UpdateReviewAction();
        UpdateRemoveAction();
    }

    private void UpdateContent(bool rebuildRows = true)
    {
        var selected = SelectedLocation;
        scope.Text = overview == null ? "未选择软件" : overview.DisplayName + "  ·  " + (selected?.Path ?? "未选择位置");
        UpdateActionState();

        int included = overview?.Locations.Count(location => location.CanScan) ?? 0;
        int pending = overview?.Locations.Count(location => !location.CanScan) ?? 0;
        includedCard.Value = included.ToString();
        includedCard.Caption = $"其中 {numbers.Count} 处有上次扫描结果";
        pendingCard.Value = pending.ToString();
        if (selected != null && numbers.TryGetValue(Key(selected.Path), out var result))
        {
            logicalCard.Value = SizeFormat.Bytes(result.Logical);
            logicalCard.Caption = result.Incomplete ? "上次扫描 · 部分结果" : $"上次扫描 · {SizeFormat.Number(result.Files)} 个文件";
            allocatedCard.Value = result.UnknownAllocation > 0
                ? $"已知 {SizeFormat.Bytes(result.Allocated)}＋未知" : SizeFormat.Bytes(result.Allocated);
            allocatedCard.Caption = result.UnknownAllocation > 0 ? $"{SizeFormat.Number(result.UnknownAllocation)} 项占用未知" :
                result.Incomplete ? "上次扫描 · 部分结果" : "上次扫描 · 扫描范围内去重";
        }
        else
        {
            logicalCard.Value = allocatedCard.Value = "—";
            logicalCard.Caption = allocatedCard.Caption = selected?.CanScan == true ? "未扫描" : "未纳入扫描";
        }
        foreach (StatCard card in new[] { includedCard, logicalCard, allocatedCard, pendingCard }) card.Invalidate();

        evidenceTitle.Text = selected == null ? "尚未发现可分析的位置" : $"{selected.Label} · {StatusLabel(selected.Status)}";
        string state = selected == null ? "" : scanStates.TryGetValue(Key(selected.Path), out string? activeState)
            ? activeState : numbers.TryGetValue(Key(selected.Path), out var selectedResult)
                ? selectedResult.Incomplete ? "上次结果 · 部分完成" : "上次结果"
                : selected.CanScan ? "未扫描" : "未纳入";
        evidence.Text = selected == null ? "" : state +
            (numbers.ContainsKey(Key(selected.Path)) && scanStates.ContainsKey(Key(selected.Path)) ? " · 上次结果" : "") + "  ·  " + selected.Path;
        evidence.AccessibleDescription = evidence.Text;
        if (rebuildRows)
        {
            RebuildTiles();
            RebuildRows();
        }
        else
        {
            foreach (var tile in tileControls)
                tile.Selected = string.Equals(Key(tile.LocationPath), selectedPath, StringComparison.OrdinalIgnoreCase);
            SelectGridRow();
        }
    }

    private void RebuildTiles()
    {
        foreach (var tile in tileControls) { tiles.Controls.Remove(tile); tile.Dispose(); }
        tileControls.Clear();
        if (overview == null) return;
        var included = overview.Locations.Where(location => location.CanScan).Take(4).ToArray();
        for (int index = 0; index < included.Length; index++)
        {
            var location = included[index];
            var tile = new SoftwareLocationTile(location, numbers.TryGetValue(Key(location.Path), out var result)
                    ? SizeFormat.Bytes(result.Logical) : "未扫描")
            {
                Dock = DockStyle.Fill, Margin = new Padding(4), Enabled = !discoveryBusy,
                Selected = string.Equals(Key(location.Path), selectedPath, StringComparison.OrdinalIgnoreCase)
            };
            tile.Activated += () =>
            {
                SelectLocation(location);
                LocationRequested?.Invoke(location);
            };
            tiles.Controls.Add(tile, 0, index);
            tileControls.Add(tile);
        }
        mapHeading.Text = included.Length == 0 ? "没有已纳入的位置" :
            overview.Locations.Count(location => location.CanScan) > 4 ? "已纳入位置（前4项）" : "已纳入位置";
    }

    private void RebuildRows()
    {
        updatingRows = true;
        try
        {
            int priorTop = locations.RowCount > 0 && locations.IsHandleCreated && locations.Visible
                ? Math.Max(0, locations.FirstDisplayedScrollingRowIndex) : 0;
            locations.Rows.Clear();
            if (overview != null)
            {
                foreach (var location in overview.Locations)
                {
                    string key = Key(location.Path);
                    string size = numbers.TryGetValue(key, out var result) ? SizeFormat.Bytes(result.Logical) : "未扫描";
                    if (scanStates.TryGetValue(key, out string? state)) size = state;
                    int index = locations.Rows.Add(Path.GetFileName(Path.TrimEndingDirectorySeparator(location.Path)) + Environment.NewLine + location.Path,
                        location.CanScan ? size : "—", StatusLabel(location.Status));
                    locations.Rows[index].Tag = location;
                    locations.Rows[index].Height = FileListPresentation.RowHeight(DeviceDpi, detailed: true);
                }
            }
            SelectGridRowCore();
            if (locations.RowCount > 0 && priorTop > 0)
                locations.FirstDisplayedScrollingRowIndex = Math.Min(priorTop, locations.RowCount - 1);
        }
        catch (InvalidOperationException) when (!IsHandleCreated)
        {
            // A hidden overview can be populated before the first layout.
        }
        finally { updatingRows = false; }
    }

    private void SelectLocation(SoftwareLocation location)
    {
        string key = Key(location.Path);
        if (string.Equals(selectedPath, key, StringComparison.OrdinalIgnoreCase)) return;
        selectedPath = key;
        UpdateContent(rebuildRows: false);
        SelectedLocationChanged?.Invoke();
    }

    private void SelectGridRow()
    {
        updatingRows = true;
        try { SelectGridRowCore(); }
        finally { updatingRows = false; }
    }

    private void SelectGridRowCore()
    {
        locations.ClearSelection();
        if (SelectedLocation == null) return;
        for (int index = 0; index < locations.Rows.Count; index++)
            if (locations.Rows[index].Tag is SoftwareLocation row &&
                string.Equals(Key(row.Path), selectedPath, StringComparison.OrdinalIgnoreCase))
            {
                locations.Rows[index].Selected = true;
                locations.CurrentCell = locations.Rows[index].Cells[0];
                break;
            }
    }

    private static string StatusLabel(SoftwareLocationStatus status) => status switch
    {
        SoftwareLocationStatus.Verified => "已核验",
        SoftwareLocationStatus.UserProvided => "用户补充",
        SoftwareLocationStatus.NeedsConfirmation => "待确认",
        SoftwareLocationStatus.Shared => "共享",
        _ => "未确认"
    };

    protected override void OnPaintBackground(PaintEventArgs eventArgs) => Wallpaper.Paint(this, eventArgs.Graphics);

    protected override void Dispose(bool disposing)
    {
        if (disposing) { locationMenu.Dispose(); locationPathFont.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class SoftwareLocationTile : Control
{
    private readonly SoftwareLocation location;
    private readonly string size;
    private readonly string directoryName;
    private bool selected, hovered;
    internal event Action? Activated;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Selected { get => selected; set { selected = value; Invalidate(); } }
    internal string LocationPath => location.Path;

    internal SoftwareLocationTile(SoftwareLocation location, string size)
    {
        this.location = location;
        this.size = size;
        directoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(location.Path));
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = $"{directoryName}，{location.Label}，{size}";
        AccessibleDescription = location.Evidence + Environment.NewLine + location.Path;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 3 || Height < 3) return;
        using var shape = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.CardRadius * DeviceDpi / 96f);
        Region? previous = Region;
        Region = new Region(shape);
        previous?.Dispose();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); OnSizeChanged(EventArgs.Empty); }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { Focus(); base.OnClick(e); Activated?.Invoke(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space) { e.Handled = e.SuppressKeyPress = true; Activated?.Invoke(); }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e)
    {
        Wallpaper.Paint(this, e.Graphics, 44, WallpaperSurface.Canvas);
        if (Width < 4 || Height < 4) return;
        float scale = DeviceDpi / 96f;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(scale, scale, Width - 2 * scale, Height - 2 * scale);
        using var shape = Theme.Round(bounds, Theme.ControlRadius * scale);
        Color fill = SystemInformation.HighContrast ? SystemColors.Window :
            Color.FromArgb(selected ? 215 : hovered ? 203 : 187, Theme.Categories[0].Color);
        using (var brush = new SolidBrush(fill)) e.Graphics.FillPath(brush, shape);
        if (selected && !SystemInformation.HighContrast)
        {
            using var glow = new Pen(Color.FromArgb(46, Theme.Accent), 5 * scale);
            e.Graphics.DrawPath(glow, shape);
        }
        using (var border = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText :
            selected ? Theme.Mix(Theme.Accent, Theme.Surface, .56f) : Color.FromArgb(110, Theme.Border), scale))
            e.Graphics.DrawPath(border, shape);
        int inset = (int)(16 * scale), width = Math.Max(0, Width - inset * 2);
        using var headingFont = Theme.Font(11.5f, FontStyle.Bold);
        using var sizeFont = Theme.Font(Theme.BodyFontSize);
        Theme.TextAt(e.Graphics, directoryName, headingFont, Theme.Text,
            new Rectangle(inset, (int)(6 * scale), width, (int)(28 * scale)));
        Theme.TextAt(e.Graphics, size, sizeFont, Theme.Text,
            new Rectangle(inset, (int)(34 * scale), width, (int)(26 * scale)));
        if (Focused && ShowFocusCues)
        {
            using var focus = Theme.Round(RectangleF.Inflate(bounds, -4 * scale, -4 * scale), Theme.SmallRadius * scale);
            using var pen = new Pen(SystemInformation.HighContrast ? SystemColors.Highlight : Theme.Accent, scale);
            e.Graphics.DrawPath(pen, focus);
        }
    }
}

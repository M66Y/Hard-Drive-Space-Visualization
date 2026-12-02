using DiskAtlas.SoftwareAnalysis;

namespace DiskAtlas;

internal enum SoftwareDataReviewAction { None, Browse, Details, Reveal }

// Displays one completed scan. Navigation is returned to MainForm so that the
// caller can recheck the context before acting on a selected tree entry.
internal sealed class SoftwareDataReviewDialog : Form, IWallpaperView
{
    private sealed record ReviewRow(SoftwareDataFinding Finding, DiskEntry? Entry, bool Remainder);
    private readonly Image? ownedBackground;
    private readonly bool customBackground;
    private readonly int backgroundStrength;
    private readonly Dictionary<(float Size, bool Bold), Font> ownedFonts = [];
    private readonly List<ReviewRow> rows = [];
    internal readonly WallpaperGrid grid = new();
    internal readonly TextBox detail = new()
    {
        ReadOnly = true, Multiline = true, WordWrap = true, ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Surface,
        ForeColor = Theme.Muted, AccessibleName = "用途判断依据"
    };
    private readonly NoHoverLabel detailTitle;
    internal readonly List<(ActionButton Button, SoftwareDataCategory? Category)> filters = [];
    internal readonly ActionButton browse = new("进入目录", true) { Dock = DockStyle.Fill, Enabled = false };
    internal readonly ActionButton details = new("查看详情") { Dock = DockStyle.Fill, Enabled = false };
    internal readonly ActionButton reveal = new("定位文件") { Dock = DockStyle.Fill, Enabled = false };
    private readonly ActionButton close = new("关闭") { Dock = DockStyle.Fill, DialogResult = DialogResult.Cancel };

    internal DiskEntry? SelectedEntry { get; private set; }
    internal SoftwareDataReviewAction RequestedAction { get; private set; }
    internal BackgroundView BackgroundCrop { get; }
    BackgroundView IWallpaperView.BackgroundCrop => BackgroundCrop;
    bool IWallpaperView.HasCustomBackground => customBackground;
    int IWallpaperView.BackgroundStrength => backgroundStrength;

    internal SoftwareDataReviewDialog(SoftwareDataReviewResult review, Image? sharedBackground = null, BackgroundView? backgroundCrop = null,
        bool hasCustomBackground = false, int backgroundStrength = 100)
    {
        ArgumentNullException.ThrowIfNull(review);
        customBackground = hasCustomBackground;
        this.backgroundStrength = backgroundStrength;
        BackgroundCrop = backgroundCrop ?? BackgroundView.Default;
        DiskEntry root = review.Context.Scan.Root;
        foreach (SoftwareDataFinding finding in review.Findings)
            rows.Add(new(finding, FindEntry(root, finding.RelativePath), false));
        bool fullUnknown = review.Findings.Count == 0 && review.UnknownLogicalBytes == root.Size &&
            review.UnknownAllocatedBytes == root.AllocatedSize && review.UnknownAllocationFiles == root.UnknownAllocationFiles;
        if (fullUnknown || review.UnknownLogicalBytes > 0 || review.UnknownAllocatedBytes > 0 || review.UnknownAllocationFiles > 0)
            rows.Add(new(new(".", SoftwareDataCategory.Unknown, [], review.UnknownLogicalBytes,
                review.UnknownAllocatedBytes, review.UnknownAllocationFiles, review.Incomplete, false, false),
                fullUnknown ? root : null, true));

        Text = "AsukaLens · 数据用途分析";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(1180, 800);
        MinimumSize = new Size(1000, 700);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = OwnedFont(Theme.BodyFontSize);
        detail.Font = OwnedFont(Theme.BodyFontSize);
        detailTitle = TextLabel("选择一项，核对判断依据", 12, true);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        ownedBackground = sharedBackground == null ? Wallpaper.Load() : null;
        BackgroundImage = sharedBackground ?? ownedBackground;
        DoubleBuffered = true;

        var layout = Table(1, 6, WallpaperSurface.Ambient);
        layout.Padding = new Padding(26, 18, 26, 20);
        foreach (float height in new[] { 84f, 64f, 60f }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 176));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        Controls.Add(layout);

        var header = Table(1, 2, WallpaperSurface.Chrome);
        header.Framed = true;
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        header.Controls.Add(TextLabel("数据用途分析", 23, true), 0, 0);
        header.Controls.Add(TextLabel(review.Context.Software.DisplayName + " · " + review.Context.Location.Path, 11), 0, 1);
        layout.Controls.Add(header, 0, 0);

        var scope = Table(1, 1, WallpaperSurface.Chrome);
        scope.Framed = true;
        scope.Padding = new Padding(16, 0, 16, 0);
        scope.Margin = new Padding(0, 0, 0, 10);
        string scanTime = review.Context.Scan.Source is { } source
            ? $"只读快照 {source.CapturedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}，非实时"
            : "本次已完成扫描，非实时";
        string coverage = !review.CoverageComplete ? "用途分析未完成，当前范围保持未知" :
            review.Findings.Count == 0 ? "尚无可核对的用途规则" : "按用途参考匹配";
        string completeness = review.Incomplete ? " · 扫描范围不完整" : "";
        scope.Controls.Add(TextLabel(scanTime + " · " + coverage + completeness, 11), 0, 0);
        layout.Controls.Add(scope, 0, 1);

        var tabs = Table(5, 1, WallpaperSurface.Ambient);
        SoftwareDataCategory?[] categories = [null, SoftwareDataCategory.CacheClue, SoftwareDataCategory.UserData,
            SoftwareDataCategory.SharedLocation, SoftwareDataCategory.Unknown];
        for (int index = 0; index < categories.Length; index++)
        {
            tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            var category = categories[index];
            var button = new ActionButton(category.HasValue ? CategoryName(category.Value) : "全部", category == null)
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 6, index == 4 ? 0 : 8, 10),
                Selected = category == null, AccessibleName = category.HasValue ? CategoryName(category.Value) : "全部用途"
            };
            button.Click += (_, _) => ApplyFilter(category);
            filters.Add((button, category));
            tabs.Controls.Add(button, index, 0);
        }
        layout.Controls.Add(tabs, 0, 2);

        var results = Table(1, 1, WallpaperSurface.Data);
        results.Framed = true;
        results.Padding = new Padding(1);
        ConfigureGrid();
        results.Controls.Add(grid, 0, 0);
        layout.Controls.Add(results, 0, 3);

        var footer = Table(1, 2, WallpaperSurface.Chrome);
        footer.Framed = true;
        footer.Margin = new Padding(0, 12, 0, 0);
        footer.Padding = new Padding(17, 10, 17, 10);
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        footer.Controls.Add(detailTitle, 0, 0);
        footer.Controls.Add(detail, 0, 1);
        layout.Controls.Add(footer, 0, 4);

        var actions = Table(5, 1, WallpaperSurface.Ambient);
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (float width in new[] { 128f, 128f, 128f, 88f })
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
        int column = 1;
        foreach (ActionButton button in new[] { browse, details, reveal, close })
        {
            button.Margin = new Padding(8, 10, 0, 0);
            actions.Controls.Add(button, column++, 0);
        }
        browse.Click += (_, _) => RequestAction(SoftwareDataReviewAction.Browse);
        details.Click += (_, _) => RequestAction(SoftwareDataReviewAction.Details);
        reveal.Click += (_, _) => RequestAction(SoftwareDataReviewAction.Reveal);
        layout.Controls.Add(actions, 0, 5);
        CancelButton = close;
        ApplyFilter(null);
    }

    private void ConfigureGrid()
    {
        grid.Dock = DockStyle.Fill;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.BorderStyle = BorderStyle.None;
        grid.BackgroundColor = Theme.Surface;
        grid.EnableHeadersVisualStyles = false;
        grid.ShowCellToolTips = false;
        grid.RowTemplate.Height = 64;
        grid.ColumnHeadersHeight = 44;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.DefaultCellStyle.Font = OwnedFont(Theme.BodyFontSize);
        grid.DefaultCellStyle.ForeColor = Theme.Text;
        grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
        grid.DefaultCellStyle.SelectionBackColor = Theme.Selection;
        grid.DefaultCellStyle.Padding = new Padding(12, 4, 12, 4);
        grid.ColumnHeadersDefaultCellStyle.Font = OwnedFont(Theme.BodyFontSize, true);
        grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
        grid.AccessibleName = "软件数据用途列表";
        foreach (var (name, title, weight) in new[] { ("name", "名称 / 用途", 28), ("path", "相对路径", 32),
            ("logical", "文件大小", 18), ("allocated", "实际占用", 22) })
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = title, FillWeight = weight,
                SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.CurrentCellChanged += (_, _) => ShowRow(grid.CurrentRow?.Tag as ReviewRow);
    }

    private void ApplyFilter(SoftwareDataCategory? category)
    {
        foreach (var filter in filters) filter.Button.Selected = filter.Button.Primary = filter.Category == category;
        grid.Rows.Clear();
        foreach (ReviewRow row in rows.Where(item => !category.HasValue || item.Finding.Category == category))
        {
            SoftwareDataFinding finding = row.Finding;
            string name = row.Remainder ? row.Entry?.Name ?? "未分类范围（汇总）" : row.Entry?.Name ?? finding.RelativePath;
            string path = row.Remainder && row.Entry == null ? "未分类范围（汇总）" :
                finding.RelativePath == "." ? "当前扫描位置" : finding.RelativePath;
            int index = grid.Rows.Add(name + " · " + CategoryName(finding.Category), path,
                SizeFormat.Bytes(finding.LogicalBytes), finding.UnknownAllocationFiles > 0
                    ? "已知 " + SizeFormat.Bytes(finding.AllocatedBytes) + "＋未知" : SizeFormat.Bytes(finding.AllocatedBytes));
            grid.Rows[index].Tag = row;
        }
        if (grid.Rows.Count > 0) grid.CurrentCell = grid.Rows[0].Cells[0];
        ShowRow(grid.CurrentRow?.Tag as ReviewRow);
    }

    private void ShowRow(ReviewRow? row)
    {
        SelectedEntry = row?.Entry;
        browse.Enabled = SelectedEntry?.IsDirectory == true;
        details.Enabled = reveal.Enabled = SelectedEntry != null;
        if (row == null)
        {
            detailTitle.Text = "此分类没有命中项";
            detail.Text = "";
            detail.AccessibleDescription = "";
            return;
        }
        SoftwareDataFinding finding = row.Finding;
        detailTitle.Text = CategoryName(finding.Category) + " · " + (row.Remainder ? "未分类范围" : finding.RelativePath);
        var lines = new List<string>();
        if (finding.Rules.Count == 0)
            lines.Add("没有经过核对的用途规则；当前只展示已扫描结果，不推断缓存位置或可删除性。");
        else
        {
            if (finding.Conflict) lines.Add("用途规则相互冲突，此范围保持未知。");
            lines.AddRange(finding.Rules.Select(rule => $"来源：{rule.SourceTitle} · {rule.Id} v{rule.Version}\n{rule.SourceUrl}"));
        }
        if (finding.UnknownAllocationFiles > 0) lines.Add($"{SizeFormat.Number(finding.UnknownAllocationFiles)} 项实际占用未知，不能按零计算。");
        if (finding.Incomplete) lines.Add("当前范围保留扫描未完整读取的状态。");
        if (finding.SharedAllocation) lines.Add("此范围含硬链接共用占用；这不证明其他软件也使用此目录。");
        if (row.Remainder && row.Entry == null) lines.Add("这一行是未分类范围的数字汇总，没有单一目录可进入或定位。");
        detail.Text = string.Join(Environment.NewLine, lines);
        detail.AccessibleDescription = detail.Text;
    }

    private void RequestAction(SoftwareDataReviewAction action)
    {
        if (SelectedEntry == null || action == SoftwareDataReviewAction.Browse && !SelectedEntry.IsDirectory) return;
        RequestedAction = action;
        DialogResult = DialogResult.OK;
        Close();
    }

    internal void InvalidateAndClose()
    {
        // Close ends a modal loop after the current UI callback returns. Stop
        // using the borrowed image now, before MainForm can dispose that image.
        BackgroundImage = null;
        Hide();
        DialogResult = DialogResult.Cancel;
        Close();
    }

    private static DiskEntry? FindEntry(DiskEntry root, string relative)
    {
        if (relative == ".") return root;
        if (Path.IsPathRooted(relative)) return null;
        string[] parts = relative.Replace('/', '\\').Split('\\');
        if (parts.Any(part => part.Length == 0 || part is "." or "..")) return null;
        DiskEntry current = root;
        foreach (string part in parts)
        {
            DiskEntry? found = current.Children.FirstOrDefault(child => string.Equals(child.Name, part, StringComparison.OrdinalIgnoreCase));
            if (found == null || !ReferenceEquals(found.Parent, current) || !found.HasExpectedParentPath()) return null;
            current = found;
        }
        return current;
    }

    protected override void OnPaintBackground(PaintEventArgs e) => Wallpaper.Paint(this, e.Graphics, 38);
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromControl(Owner ?? this).WorkingArea;
        MinimumSize = new(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
        Size = new(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { BackgroundImage = null; ownedBackground?.Dispose(); }
        base.Dispose(disposing);
        if (disposing)
        {
            foreach (Font font in ownedFonts.Values) font.Dispose();
            ownedFonts.Clear();
        }
    }

    private static WallpaperTable Table(int columns, int rows, WallpaperSurface surface)
    {
        var table = new WallpaperTable { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill,
            Margin = Padding.Empty, BackColor = Color.Transparent, Surface = surface };
        if (columns == 1) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (rows == 1) table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return table;
    }
    private Font OwnedFont(float size, bool bold = false)
    {
        var key = (size, bold);
        if (!ownedFonts.TryGetValue(key, out Font? font))
            ownedFonts.Add(key, font = Theme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular));
        return font;
    }
    private NoHoverLabel TextLabel(string text, float size, bool bold = false) => new()
    { Text = text, Dock = DockStyle.Fill, Font = OwnedFont(size, bold),
        ForeColor = bold ? Theme.Text : Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
    private static string CategoryName(SoftwareDataCategory category) => category switch
    { SoftwareDataCategory.CacheClue => "缓存线索", SoftwareDataCategory.UserData => "用户数据",
        SoftwareDataCategory.SharedLocation => "共享位置", _ => "未知" };
}

using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareDataReviewPreview
{
    internal static int RunTests()
    {
        int checks = 0;
        string? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var result = CreateReview();
                using var form = new ReviewForm(result);
                form.Shown += (_, _) =>
                {
                    try
                    {
                        Check(form.Text == "AsukaLens · 数据用途分析 · 合成预览" && form.grid.RowCount == 4,
                            "ShownPreviewHasFourSyntheticRanges");
                        Check(form.grid.ReadOnly && !form.grid.ShowCellToolTips && !form.grid.AllowUserToAddRows &&
                            form.filters.Count == 5, "PreviewContainsOnlyReadOnlyListAndExplicitFilters");
                        foreach (var (category, expectedLogical) in new[]
                        {
                            (SoftwareDataCategory.CacheClue, 680L * 1024 * 1024),
                            (SoftwareDataCategory.UserData, 1240L * 1024 * 1024),
                            (SoftwareDataCategory.SharedLocation, 340L * 1024 * 1024)
                        })
                        {
                            form.filters.Single(filter => filter.Category == category).Button.PerformClick();
                            Check(form.grid.RowCount == 1 && form.grid.CurrentRow?.Tag is SoftwareDataFinding finding &&
                                finding.Category == category && finding.LogicalBytes == expectedLogical,
                                "CategoryFilterKeepsMatchingRange_" + category);
                            Check(form.detail.Text.Contains("合成演示规则") && form.detail.Text.Contains("example.invalid") &&
                                form.detail.Text.Contains("精确相对目录"), "SelectedKnownRangeHasExplicitSyntheticEvidence_" + category);
                        }
                        form.filters.Single(filter => filter.Category == SoftwareDataCategory.Unknown).Button.PerformClick();
                        Check(form.grid.RowCount == 1 && form.grid.CurrentRow?.Tag is SoftwareDataFinding unknown &&
                            unknown.Category == SoftwareDataCategory.Unknown && unknown.Rules.Count == 0 &&
                            unknown.UnknownAllocationFiles == 3 && unknown.LogicalBytes == result.UnknownLogicalBytes &&
                            unknown.AllocatedBytes == result.UnknownAllocatedBytes,
                            "UnknownFilterPreservesRemainderAndUnknownAllocation");
                        Check(form.detail.Text.Contains("没有经过核对的用途规则") && !form.detail.Text.Contains("example.invalid") &&
                            !form.detail.Text.Contains("来源："), "UnknownRangeDoesNotInventSourceEvidence");
                        form.filters.Single(filter => filter.Category == null).Button.PerformClick();
                        Check(form.grid.RowCount == 4 && ReferenceEquals(result.Context.Scan, form.boundScan),
                            "ReturningToAllKeepsOriginalScanReference");
                        form.Size = form.MinimumSize;
                        form.PerformLayout();
                        var detailOrigin = form.PointToClient(form.detail.PointToScreen(Point.Empty));
                        Check(form.grid.Width > 300 && form.grid.Height > 100 && detailOrigin.Y >= 0 &&
                            detailOrigin.Y + form.detail.Height <= form.ClientSize.Height,
                            "MinimumWindowKeepsListAndEvidenceInsideClientArea");
                    }
                    catch (Exception error) { failure = error is PreviewFailure known ? known.Code : "Unexpected_" + error.GetType().Name; }
                    finally { form.Close(); }
                };
                Application.Run(form);
            }
            catch (Exception error) { failure = "Worker_" + error.GetType().Name; }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(30));
        if (!finished) failure = "WorkerDeadline";
        if (failure != null)
        {
            Console.Error.WriteLine($"FAIL software review preview code={failure}; checks={checks}; worker_finished={finished}");
            return 1;
        }
        Console.WriteLine($"PASS software review preview checks={checks}; control_state_only=True; pure_memory=True");
        return 0;

        void Check(bool condition, string code)
        {
            checks++;
            if (!condition) throw new PreviewFailure(code);
        }
    }

    internal static int Run()
    {
        var worker = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var form = new ReviewForm(CreateReview());
            Application.Run(form);
        });
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        worker.Join();
        return 0;
    }

    private static SoftwareDataReviewResult CreateReview()
    {
        const string rootPath = @"X:\AsukaLens-Demo\EditorData";
        const long mib = 1024 * 1024;
        var root = new DiskEntry(rootPath, true);
        foreach (var (name, logical, allocated, unknown) in new[]
        {
            ("Cache", 680 * mib, 684 * mib, 0L),
            ("UserData", 1240 * mib, 1244 * mib, 0L),
            ("SharedAssets", 340 * mib, 344 * mib, 0L),
            ("Unmapped", 112 * mib, 96 * mib, 3L)
        })
            root.MutableChildren.Add(new DiskEntry(Path.Combine(rootPath, name), true, root)
            {
                Size = logical, AllocatedSize = allocated, UnknownAllocationFiles = unknown,
                FileCount = 24, Incomplete = unknown > 0
            });
        root.Size = root.Children.Sum(item => item.Size);
        root.AllocatedSize = root.Children.Sum(item => item.AllocatedSize);
        root.UnknownAllocationFiles = 3;
        root.FileCount = 96;
        root.FolderCount = 4;
        var location = new SoftwareLocation(rootPath, "演示数据位置", SoftwareLocationKind.UserAdded,
            SoftwareLocationStatus.UserProvided, "合成位置映射，不代表真实软件归属。", true);
        var software = new SoftwareOverview("Demo Editor", @"X:\AsukaLens-Demo\Editor.exe", [location]);
        var context = new SoftwareDataReviewContext(software, location,
            new ScanResult(root, TimeSpan.FromMilliseconds(40), 0, []), 1, "fixture.editor", 1);
        return SoftwareDataReviewCandidate.Review(context,
        [
            Rule("cache", "Cache", SoftwareDataCategory.CacheClue),
            Rule("user-data", "UserData", SoftwareDataCategory.UserData),
            Rule("shared-assets", "SharedAssets", SoftwareDataCategory.SharedLocation)
        ]);

        static SoftwareDataRule Rule(string id, string path, SoftwareDataCategory category) => new(id, 1,
            "fixture.editor", SoftwareLocationKind.UserAdded, path, category,
            "合成演示规则（非真实产品文档）", "https://example.invalid/asukalens/fixture");
    }

    private sealed class ReviewForm : Form
    {
        internal readonly ScanResult boundScan;
        internal readonly WallpaperGrid grid = new();
        private readonly NoHoverLabel detailTitle = TextLabel("选择一项，核对判断依据", 12, true);
        internal readonly NoHoverLabel detail = TextLabel("", 10.5f);
        internal readonly List<(ActionButton Button, SoftwareDataCategory? Category)> filters = [];
        private readonly List<SoftwareDataFinding> rows;

        internal ReviewForm(SoftwareDataReviewResult review)
        {
            boundScan = review.Context.Scan;
            rows = review.Findings.ToList();
            rows.Add(new("未分类范围（汇总）", SoftwareDataCategory.Unknown, [], review.UnknownLogicalBytes,
                review.UnknownAllocatedBytes, review.UnknownAllocationFiles, true, false, false));
            Text = "AsukaLens · 数据用途分析 · 合成预览";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1280, 820);
            MinimumSize = new Size(1000, 700);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(11);
            BackColor = Theme.Background;
            BackgroundImage = Wallpaper.Load();
            DoubleBuffered = true;
            var layout = Table(1, 5, WallpaperSurface.Ambient);
            layout.Padding = new Padding(26, 18, 26, 22);
            foreach (float height in new[] { 88f, 56f, 60f }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 176));
            Controls.Add(layout);
            var header = Table(1, 2, WallpaperSurface.Ambient);
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            header.Controls.Add(TextLabel("数据用途分析", 23, true), 0, 0);
            header.Controls.Add(TextLabel("合成预览 · Demo Editor · 仅使用内存演示数据", 11), 0, 1);
            layout.Controls.Add(header, 0, 0);

            var scope = Table(1, 1, WallpaperSurface.Chrome);
            scope.Framed = true;
            scope.Padding = new Padding(16, 0, 16, 0);
            scope.Margin = new Padding(0, 0, 0, 10);
            scope.Controls.Add(TextLabel("演示数据位置 / EditorData     ·     已扫描摘要     ·     3 项占用未知", 11), 0, 0);
            layout.Controls.Add(scope, 0, 1);

            var tabs = Table(5, 1, WallpaperSurface.Ambient);
            SoftwareDataCategory?[] categories = [null, SoftwareDataCategory.CacheClue, SoftwareDataCategory.UserData,
                SoftwareDataCategory.SharedLocation, SoftwareDataCategory.Unknown];
            for (int index = 0; index < categories.Length; index++)
            {
                tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
                var category = categories[index];
                var button = new ActionButton(category.HasValue ? CategoryName(category.Value) : "全部", category == null)
                { Dock = DockStyle.Fill, Margin = new Padding(0, 6, index == 4 ? 0 : 8, 10), Selected = category == null };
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
            detail.WrapText = true;
            detail.TextAlign = ContentAlignment.TopLeft;
            footer.Controls.Add(detailTitle, 0, 0);
            footer.Controls.Add(detail, 0, 1);
            layout.Controls.Add(footer, 0, 4);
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
            grid.RowTemplate.Height = 68;
            grid.ColumnHeadersHeight = 46;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.DefaultCellStyle.Font = Theme.Font(11);
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Theme.Selection;
            grid.DefaultCellStyle.Padding = new Padding(12, 4, 12, 4);
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.Font(11, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
            foreach (var (name, title, weight) in new[] { ("name", "名称 / 用途", 28), ("path", "相对路径", 32),
                ("logical", "文件大小", 18), ("allocated", "实际占用", 22) })
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = title, FillWeight = weight,
                    SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.CurrentCellChanged += (_, _) => ShowFinding(grid.CurrentRow?.Tag as SoftwareDataFinding);
        }

        private void ApplyFilter(SoftwareDataCategory? category)
        {
            foreach (var filter in filters) filter.Button.Selected = filter.Button.Primary = filter.Category == category;
            grid.Rows.Clear();
            foreach (var row in rows.Where(item => !category.HasValue || item.Category == category))
            {
                string name = row.Rules.Count == 0 ? row.RelativePath : Path.GetFileName(row.RelativePath);
                int index = grid.Rows.Add(name + " · " + CategoryName(row.Category), row.Rules.Count == 0 ? "—" : row.RelativePath,
                    SizeFormat.Bytes(row.LogicalBytes), row.UnknownAllocationFiles > 0
                        ? "已知 " + SizeFormat.Bytes(row.AllocatedBytes) + "＋未知" : SizeFormat.Bytes(row.AllocatedBytes));
                grid.Rows[index].Tag = row;
            }
            if (grid.Rows.Count > 0) grid.CurrentCell = grid.Rows[0].Cells[0];
            ShowFinding(grid.CurrentRow?.Tag as SoftwareDataFinding);
        }

        private void ShowFinding(SoftwareDataFinding? finding)
        {
            detailTitle.Text = finding == null ? "此分类没有命中项" : CategoryName(finding.Category) + " · " + finding.RelativePath;
            detail.Text = finding == null ? "" : finding.Rules.Count == 0
                ? "没有经过核对的用途规则。这里仅汇总已扫描但未分类的范围；3 项实际占用未知，不能按零计算。"
                : string.Join("\n", finding.Rules.Select(rule => $"来源：{rule.SourceTitle} · {rule.Id} v{rule.Version}\n{rule.SourceUrl}")) +
                    "\n判断范围：当前演示位置内的精确相对目录；用途线索不代表可删除性。";
        }

        protected override void OnPaintBackground(PaintEventArgs e) => Wallpaper.Paint(this, e.Graphics, 38);
        protected override void Dispose(bool disposing)
        {
            if (disposing) { var image = BackgroundImage; BackgroundImage = null; image?.Dispose(); }
            base.Dispose(disposing);
        }
        private static WallpaperTable Table(int columns, int rows, WallpaperSurface surface)
        {
            var table = new WallpaperTable { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill,
                Margin = Padding.Empty, BackColor = Color.Transparent, Surface = surface };
            if (columns == 1) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            if (rows == 1) table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return table;
        }
        private static NoHoverLabel TextLabel(string text, float size, bool bold = false) => new()
        { Text = text, Dock = DockStyle.Fill, Font = Theme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = bold ? Theme.Text : Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
    }

    private static string CategoryName(SoftwareDataCategory category) => category switch
    { SoftwareDataCategory.CacheClue => "缓存线索", SoftwareDataCategory.UserData => "用户数据",
        SoftwareDataCategory.SharedLocation => "共享位置", _ => "未知" };

    private sealed class PreviewFailure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

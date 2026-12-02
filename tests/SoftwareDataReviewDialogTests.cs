using System.Runtime.InteropServices;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

// Actual Shown windows with in-memory scan trees; no directory or file I/O.
internal static class SoftwareDataReviewDialogTests
{
    private const string RootPath = @"X:\FixtureApps\EditorData";
    private const string Product = "fixture.editor";

    internal static int Run(bool dpi96)
    {
        int checks = 0;
        string? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(dpi96 ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using var shared = new Bitmap(32, 32);
                shared.SetPixel(0, 0, Color.Coral);
                using var host = new Form { ShowInTaskbar = false, ClientSize = new Size(200, 100) };
                host.Shown += async (_, _) =>
                {
                    try
                    {
                        var context = Fixture();
                        var unknown = SoftwareDataReview.Review(context, []);
                        using (var dialog = new SoftwareDataReviewDialog(unknown, shared))
                        {
                            await Show(dialog);
                            Check(dialog.grid.RowCount == 1 && dialog.grid.ReadOnly && !dialog.grid.ShowCellToolTips,
                                "ShownUnknownHasOneReadOnlyRowWithoutHover");
                            Check(dialog.grid.Rows[0].Cells["logical"].Value?.ToString() == SizeFormat.Bytes(context.Scan.Root.Size) &&
                                dialog.grid.Rows[0].Cells["allocated"].Value?.ToString() == "已知 " + SizeFormat.Bytes(context.Scan.Root.AllocatedSize) + "＋未知",
                                "UnknownRowUsesExactRootNumbers");
                            Check(dialog.detail.Text.Contains("1 项实际占用未知") && !dialog.detail.Text.Contains("来源：") &&
                                !dialog.detail.Text.Contains("http"), "UnknownPreservesUnknownCountWithoutInventingSources");
                            Check(ReferenceEquals(dialog.SelectedEntry, context.Scan.Root) &&
                                dialog.browse.Enabled && dialog.details.Enabled && dialog.reveal.Enabled,
                                "EntireUnknownRootCanUseExistingNavigation");
                            Check(Texts(dialog).Any(text => text.Contains("本次已完成扫描，非实时")),
                                "OrdinaryScanDoesNotInventAnOpeningTimestamp");
                            Check(ReferenceEquals(dialog.BackgroundImage, shared), "DialogBorrowsCurrentBackground");
                            MinimumLayout(dialog);
                            dialog.browse.PerformClick();
                            Check(dialog.DialogResult == DialogResult.OK &&
                                dialog.RequestedAction == SoftwareDataReviewAction.Browse &&
                                ReferenceEquals(dialog.SelectedEntry, context.Scan.Root), "BrowseReturnsBoundRootAndCloses");
                        }
                        Check(shared.GetPixel(0, 0).ToArgb() == Color.Coral.ToArgb(), "ClosedDialogDoesNotDisposeBorrowedImage");

                        var coveredRoot = SoftwareDataReview.Review(context,
                            [Rule("whole-root", ".", SoftwareDataCategory.UserData)]);
                        using (var dialog = new SoftwareDataReviewDialog(coveredRoot, shared))
                        {
                            await Show(dialog);
                            Check(dialog.grid.RowCount == 1 && dialog.SelectedEntry == context.Scan.Root,
                                "FullyCoveredRootDoesNotInventZeroByteUnknownRange");
                            dialog.filters.Single(filter => filter.Category == SoftwareDataCategory.Unknown).Button.PerformClick();
                            Check(dialog.grid.RowCount == 0 && dialog.SelectedEntry == null && !dialog.browse.Enabled &&
                                !dialog.details.Enabled && !dialog.reveal.Enabled,
                                "FullyCoveredRootHasNoUnknownFilterRowsOrActions");
                            Check(dialog.detail.Text.Length == 0 && string.IsNullOrEmpty(dialog.detail.AccessibleDescription),
                                "EmptyCategoryClearsVisibleAndAccessibleEvidence");
                            dialog.filters.Single(filter => filter.Category == SoftwareDataCategory.UserData).Button.PerformClick();
                            Check(dialog.detail.Text.Contains("whole-root v1") &&
                                dialog.detail.AccessibleDescription == dialog.detail.Text,
                                "ReturningToPopulatedCategoryRestoresCurrentAccessibleEvidence");
                            dialog.Close();
                        }

                        var emptyRoot = new DiskEntry(RootPath, true);
                        var emptyUnknown = SoftwareDataReview.Review(context with
                            { Scan = new ScanResult(emptyRoot, TimeSpan.Zero, 0, []) }, []);
                        using (var dialog = new SoftwareDataReviewDialog(emptyUnknown, shared))
                        {
                            await Show(dialog);
                            Check(dialog.grid.RowCount == 1 && ReferenceEquals(dialog.SelectedEntry, emptyRoot) && dialog.browse.Enabled,
                                "EmptyUnclassifiedRootRetainsItsSingleRealRootRow");
                            dialog.Close();
                        }

                        using (var stripes = new Bitmap(160, 80))
                        {
                            using (var graphics = Graphics.FromImage(stripes))
                            {
                                graphics.Clear(Color.Crimson);
                                using var green = new SolidBrush(Color.ForestGreen);
                                using var blue = new SolidBrush(Color.RoyalBlue);
                                using var yellow = new SolidBrush(Color.Gold);
                                graphics.FillRectangle(green, 40, 0, 40, 80);
                                graphics.FillRectangle(blue, 80, 0, 40, 80);
                                graphics.FillRectangle(yellow, 120, 0, 40, 80);
                            }
                            var crop = new BackgroundView(.95f, .15f, 2f, null);
                            using var dialog = new SoftwareDataReviewDialog(unknown, stripes, crop);
                            await Show(dialog);
                            Check(dialog.BackgroundCrop == crop && ((IWallpaperView)dialog).BackgroundCrop == crop,
                                "DialogRetainsCurrentNonDefaultCrop");
                            var size = new Size(220, 140);
                            using var actual = new Bitmap(size.Width, size.Height);
                            using var expected = new Bitmap(size.Width, size.Height);
                            using var centered = new Bitmap(size.Width, size.Height);
                            using (var graphics = Graphics.FromImage(actual))
                                Wallpaper.Paint(dialog, graphics, 38, nativeSize: size, nativeCopy: false);
                            PaintReference(expected, crop);
                            PaintReference(centered, BackgroundView.Default);
                            int differences = 0, differsFromDefault = 0;
                            for (int y = 0; y < size.Height; y++)
                                for (int x = 0; x < size.Width; x++)
                                {
                                    int pixel = actual.GetPixel(x, y).ToArgb();
                                    if (pixel != expected.GetPixel(x, y).ToArgb()) differences++;
                                    if (pixel != centered.GetPixel(x, y).ToArgb()) differsFromDefault++;
                                }
                            Check(differences == 0 && differsFromDefault > 0,
                                "WallpaperPaintUsesPassedCropInsteadOfDefaultCentering");
                            dialog.Close();

                            void PaintReference(Bitmap target, BackgroundView view)
                            {
                                using var graphics = Graphics.FromImage(target);
                                graphics.Clear(Theme.Background);
                                graphics.DrawImage(stripes, Wallpaper.CoverBounds(stripes, size, Point.Empty, view));
                                using var veil = new SolidBrush(Color.FromArgb(Wallpaper.SurfaceAlpha(dialog, WallpaperSurface.Ambient, 38), Theme.Surface));
                                graphics.FillRectangle(veil, new Rectangle(Point.Empty, size));
                            }
                        }

                        var findingReview = SoftwareDataReview.Review(context,
                            [Rule("cache", "Cache", SoftwareDataCategory.CacheClue),
                             Rule("profile", @"Profile\settings.bin", SoftwareDataCategory.UserData)]);
                        using (var dialog = new SoftwareDataReviewDialog(findingReview, shared))
                        {
                            await Show(dialog);
                            Check(dialog.grid.RowCount == 3 && dialog.filters.Count == 5,
                                "ShownResultKeepsDisjointFindingsAndUnknownRemainder");
                            dialog.filters.Single(filter => filter.Category == SoftwareDataCategory.Unknown).Button.PerformClick();
                            Check(dialog.grid.RowCount == 1 && dialog.SelectedEntry == null &&
                                !dialog.browse.Enabled && !dialog.details.Enabled && !dialog.reveal.Enabled,
                                "UnknownRemainderCannotActOnAnInventedSingleDirectory");
                            dialog.filters.Single(filter => filter.Category == SoftwareDataCategory.CacheClue).Button.PerformClick();
                            Check(dialog.SelectedEntry?.Name == "Cache" && dialog.SelectedEntry.IsDirectory &&
                                dialog.browse.Enabled && dialog.details.Enabled && dialog.reveal.Enabled,
                                "DirectoryFindingBindsExistingTreeDirectory");
                            Check(dialog.detail.Text.Contains("Fixture source") && dialog.detail.Text.Contains("cache v1") &&
                                dialog.detail.Text.Contains("https://example.invalid/fixture-rule"),
                                "FindingDisplaysItsSuppliedRuleEvidence");
                            dialog.filters.Single(filter => filter.Category == SoftwareDataCategory.UserData).Button.PerformClick();
                            Check(dialog.SelectedEntry?.Name == "settings.bin" && !dialog.SelectedEntry.IsDirectory &&
                                !dialog.browse.Enabled && dialog.details.Enabled && dialog.reveal.Enabled,
                                "FileFindingCanShowDetailsOrRevealButCannotBrowse");
                            var selectedFile = dialog.SelectedEntry;
                            dialog.details.PerformClick();
                            Check(dialog.DialogResult == DialogResult.OK &&
                                dialog.RequestedAction == SoftwareDataReviewAction.Details && ReferenceEquals(dialog.SelectedEntry, selectedFile),
                                "DetailsReturnsOriginalFileReference");
                        }

                        using (var dialog = new SoftwareDataReviewDialog(findingReview, shared))
                        {
                            await Show(dialog);
                            dialog.filters.Single(filter => filter.Category == SoftwareDataCategory.UserData).Button.PerformClick();
                            dialog.reveal.PerformClick();
                            Check(dialog.RequestedAction == SoftwareDataReviewAction.Reveal && dialog.DialogResult == DialogResult.OK,
                                "RevealReturnsIntentWithoutStartingAnExternalProcess");
                        }

                        DateTimeOffset captured = new(2026, 11, 7, 12, 34, 56, TimeSpan.FromHours(8));
                        var snapshotContext = context with { Scan = context.Scan with
                            { Source = new SnapshotScanSource(captured, 1), Skipped = 1 } };
                        var snapshotReview = SoftwareDataReview.Review(snapshotContext, []);
                        using (var dialog = new SoftwareDataReviewDialog(snapshotReview, shared))
                        {
                            await Show(dialog);
                            Check(Texts(dialog).Any(text => text.Contains(captured.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss")) &&
                                text.Contains("只读快照") && text.Contains("扫描范围不完整")),
                                "SnapshotUsesCapturedAtAndRetainsPartialScope");
                            dialog.Close();
                        }

                        SoftwareDataRule[] longRules = Enumerable.Range(0, 24)
                            .Select(index => Rule("cache-" + index, "Cache", SoftwareDataCategory.CacheClue) with
                                { SourceTitle = "Fixture source with a complete explanation " + index }).ToArray();
                        var longReview = SoftwareDataReview.Review(context, longRules);
                        using (var dialog = new SoftwareDataReviewDialog(longReview, shared))
                        {
                            await Show(dialog);
                            dialog.filters.Single(filter => filter.Category == SoftwareDataCategory.CacheClue).Button.PerformClick();
                            Check(dialog.detail.ReadOnly && dialog.detail.Multiline && dialog.detail.ScrollBars == ScrollBars.Vertical &&
                                dialog.detail.Text.Contains("cache-23 v1") && dialog.detail.Lines.Length >= 48,
                                "LongEvidenceIsRetainedInReadOnlyScrollableText");
                            dialog.detail.Focus();
                            dialog.detail.SelectionStart = dialog.detail.TextLength;
                            dialog.detail.ScrollToCaret();
                            Check(SendMessage(dialog.detail.Handle, 0x00CE, IntPtr.Zero, IntPtr.Zero).ToInt64() > 0,
                                "LongEvidenceActuallyScrollsBeyondFirstVisibleLine");
                            MinimumLayout(dialog);
                            dialog.Close();
                        }
                        Check(shared.GetPixel(0, 0).ToArgb() == Color.Coral.ToArgb(), "RepeatedDialogsPreserveBorrowedBackground");

                        async Task Show(SoftwareDataReviewDialog dialog)
                        {
                            var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                            dialog.Shown += (_, _) => shown.SetResult();
                            dialog.Show(host);
                            await shown.Task;
                            await Task.Delay(20);
                        }
                        void MinimumLayout(SoftwareDataReviewDialog dialog)
                        {
                            dialog.Size = dialog.MinimumSize;
                            dialog.PerformLayout();
                            Point detailOrigin = dialog.PointToClient(dialog.detail.PointToScreen(Point.Empty));
                            Point actionOrigin = dialog.PointToClient(FindCloseButton(dialog).PointToScreen(Point.Empty));
                            Check(dialog.grid.Width > 300 && dialog.grid.Height > 80 && detailOrigin.Y >= 0 &&
                                detailOrigin.Y + dialog.detail.Height <= dialog.ClientSize.Height &&
                                actionOrigin.Y >= 0 && actionOrigin.Y + FindCloseButton(dialog).Height <= dialog.ClientSize.Height,
                                "MinimumWindowKeepsListEvidenceAndActionsInsideClient");
                        }
                    }
                    catch (Exception error) { failure = error is Failure known ? known.Code : "Unexpected_" + error.GetType().Name; }
                    finally { host.Close(); }
                };
                Application.Run(host);
            }
            catch (Exception error) { failure = "Worker_" + error.GetType().Name; }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(35));
        if (!finished) failure = "WorkerDeadline";
        if (failure != null)
        {
            Console.Error.WriteLine($"FAIL software review dialog code={failure}; checks={checks}; dpi96={dpi96}; worker_finished={finished}");
            return 1;
        }
        Console.WriteLine($"PASS software review dialog checks={checks}; dpi96={dpi96}; control_state_only=True; pure_memory=True");
        return 0;

        void Check(bool condition, string code)
        {
            checks++;
            if (!condition) throw new Failure(code);
        }
    }

    private static SoftwareDataReviewContext Fixture()
    {
        var root = new DiskEntry(RootPath, true) { Size = 150, AllocatedSize = 256, UnknownAllocationFiles = 1, FileCount = 3 };
        var cache = new DiskEntry(Path.Combine(RootPath, "Cache"), true, root) { Size = 100, AllocatedSize = 192, FileCount = 1 };
        cache.MutableChildren.Add(new DiskEntry(Path.Combine(cache.Path, "cache.bin"), false, cache) { Size = 100, AllocatedSize = 192 });
        var profile = new DiskEntry(Path.Combine(RootPath, "Profile"), true, root) { Size = 40, AllocatedSize = 64, FileCount = 1 };
        profile.MutableChildren.Add(new DiskEntry(Path.Combine(profile.Path, "settings.bin"), false, profile) { Size = 40, AllocatedSize = 64 });
        root.MutableChildren.AddRange([cache, profile, new DiskEntry(Path.Combine(RootPath, "unknown.bin"), false, root)
            { Size = 10, AllocatedSize = 0, UnknownAllocationFiles = 1 }]);
        var location = new SoftwareLocation(RootPath, "Fixture data", SoftwareLocationKind.UserAdded,
            SoftwareLocationStatus.UserProvided, "Explicit synthetic location", true);
        var software = new SoftwareOverview("Fixture editor", @"X:\FixtureApps\Editor\editor.exe", [location]);
        return new(software, location, new ScanResult(root, TimeSpan.FromMilliseconds(1), 0, []), 1, Product, 1);
    }
    private static SoftwareDataRule Rule(string id, string relative, SoftwareDataCategory category) => new(id, 1, Product,
        SoftwareLocationKind.UserAdded, relative, category, "Fixture source", "https://example.invalid/fixture-rule");
    private static IEnumerable<string> Texts(Control parent)
    {
        yield return parent.Text;
        foreach (Control child in parent.Controls)
            foreach (string text in Texts(child)) yield return text;
    }
    private static ActionButton FindCloseButton(SoftwareDataReviewDialog dialog) =>
        Descendants(dialog).OfType<ActionButton>().Single(button => button.DialogResult == DialogResult.Cancel);
    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    private sealed class Failure(string code) : Exception(code) { internal string Code { get; } = code; }
}

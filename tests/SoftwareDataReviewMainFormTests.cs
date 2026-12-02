using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareDataReviewMainFormTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-review-mainform-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(fixture, "app"), data = Path.Combine(fixture, "data");
        string executable = Path.Combine(app, "AsukaLensReviewFixture.exe");
        Directory.CreateDirectory(Path.Combine(app, "Cache"));
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
        File.WriteAllBytes(Path.Combine(app, "Cache", "sample.bin"), new byte[4096]);
        File.WriteAllBytes(Path.Combine(data, "sample.bin"), new byte[8192]);
        int checks = 0;
        string? failure = null;
        var worker = new Thread(() =>
        {
            MainForm? form = null;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(dpi96 ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // This host keeps the message pump alive after MainForm closes,
                // so a deliberately late worker completion is actually observed.
                using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1) };
                host.Shown += async (_, _) =>
                {
                    try
                    {
                        using (var ordinary = new MainForm(null, showCandidateLabel: false) { ShowInTaskbar = false })
                        {
                            ordinary.Show(host);
                            await Call(ordinary, "DiscoverSoftware", executable, new[] { data });
                            var ordinaryPanel = Field<SoftwareOverviewPanel>(ordinary, "softwarePanel");
                            Check(!PanelField<ActionButton>(ordinaryPanel, "reviewLocation").Visible &&
                                PanelField<ColumnStyle>(ordinaryPanel, "reviewColumn").Width == 0,
                                "DefaultNormalEntryRemainsHidden");
                            ordinary.Close();
                        }

                        var pending = new List<Pending>();
                        using var session = new SoftwareDataReviewSession((context, rules, token) =>
                        {
                            var request = new Pending(context, rules, token);
                            pending.Add(request);
                            return request.Completion.Task;
                        });
                        form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false,
                            softwareReviewCandidate: true, reviewSession: session) { ShowInTaskbar = false };
                        form.Show(host);
                        await Call(form, "DiscoverSoftware", executable, new[] { data });
                        var panel = Field<SoftwareOverviewPanel>(form, "softwarePanel");
                        var button = PanelField<ActionButton>(panel, "reviewLocation");
                        Check(button.Visible && !button.Enabled && Field<ScanResult?>(form, "scan") == null,
                            "CandidateUnscannedLocationCannotReview");
                        await Call(form, "AnalyzeSoftwareData");
                        Check(pending.Count == 0, "UnscannedReviewDoesNotCreateWorker");
                        await Call(form, "ScanFolder", app);
                        Invoke(form, "ShowSoftwareOverview");
                        var first = Field<ScanResult>(form, "scan");
                        Check(button.Enabled && first.Root.FileCount == 2, "CurrentScannedRootEnablesExplicitReview");

                        // Accept one valid request and exercise the actual modal
                        // review dialog, using its Browse action to return.
                        var accepted = Begin();
                        Complete(accepted.Work);
                        await Wait(() => Dialog() != null, "ValidReviewDialogDeadline");
                        var dialog = Dialog()!;
                        Check(dialog.grid.RowCount == 1 && accepted.Work.Context.ProductId == "" &&
                            dialog.grid.Rows[0].Cells["logical"].Value?.ToString() == SizeFormat.Bytes(first.Root.Size) &&
                            dialog.grid.Rows[0].Cells["allocated"].Value?.ToString() == SizeFormat.Bytes(first.Root.AllocatedSize) &&
                            dialog.detail.Text.Contains("用途：未知"),
                            "RealCacheNamedDirectoryStillHasUnknownUse");
                        Check(ReferenceEquals(dialog.SelectedEntry, first.Root) && dialog.browse.Enabled &&
                            dialog.details.Enabled, "FullUnknownReviewBindsActualRootActions");
                        dialog.browse.PerformClick();
                        await Finish(accepted.Task);
                        await Call(form, "UpdateViewAsync", false);
                        Check(!form.IsSoftwareOverviewVisible && ReferenceEquals(Field<DiskEntry>(form, "current"), first.Root),
                            "BrowseReusesExistingRootWorkspace");

                        Invoke(form, "ShowSoftwareOverview");
                        var detailsRequest = Begin();
                        Complete(detailsRequest.Work);
                        await Wait(() => Dialog() != null, "DetailsReviewDialogDeadline");
                        Dialog()!.details.PerformClick();
                        await Wait(() => Application.OpenForms.OfType<SelectionDetailsDialog>().Any(), "SelectionDetailsDialogDeadline");
                        var details = Application.OpenForms.OfType<SelectionDetailsDialog>().Single();
                        Check(details.FullPath.Text == app && details.Primary.Text.Contains("进入"),
                            "ReviewDetailsReuseExistingSelectionDetailsDialog");
                        details.DialogResult = DialogResult.Cancel;
                        details.Close();
                        await Finish(detailsRequest.Task);
                        Check(Dialog() == null && ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "ClosingDetailsDoesNotRescanOrLocate");

                        var backgroundDialogRequest = Begin();
                        Complete(backgroundDialogRequest.Work);
                        await Wait(() => Dialog() != null, "BackgroundReviewDialogDeadline");
                        var backgroundDialog = Dialog()!;
                        Image borrowedBackground = form.BackgroundImage!;
                        bool detachedBeforeBackgroundReleased = false;
                        EventHandler backgroundHandoff = (_, _) =>
                        {
                            detachedBeforeBackgroundReleased = !backgroundDialog.Visible && backgroundDialog.BackgroundImage == null &&
                                borrowedBackground.Width > 0;
                        };
                        form.BackgroundImageChanged += backgroundHandoff;
                        var replacement = new Bitmap(32, 24);
                        Invoke(form, "ApplyBackground", replacement, new BackgroundView(.7f, .3f, 1.2f, null), Color.Coral, false);
                        form.BackgroundImageChanged -= backgroundHandoff;
                        Check(!backgroundDialog.Visible && detachedBeforeBackgroundReleased && backgroundDialog.BackgroundImage == null &&
                            ReferenceEquals(form.BackgroundImage, replacement) && ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "BackgroundReplacementClosesReviewBeforeBorrowedImageRelease");
                        bool oldBackgroundReleased = false;
                        try { _ = borrowedBackground.Width; }
                        catch (ArgumentException) { oldBackgroundReleased = true; }
                        Check(oldBackgroundReleased, "BackgroundReplacementDoesNotKeepOldImageAliveToPassHandoff");
                        await Finish(backgroundDialogRequest.Task);
                        Check(Dialog() == null && backgroundDialog.IsDisposed,
                            "BackgroundReplacementReleasesClosedReviewAfterModalReturn");

                        var backgroundWorker = Begin();
                        var secondReplacement = new Bitmap(24, 32);
                        using (var black = Graphics.FromImage(secondReplacement)) black.Clear(Color.Black);
                        Invoke(form, "ApplyBackground", secondReplacement, new BackgroundView(.3f, .7f, 1.1f, null), Color.Coral, false);
                        Check(backgroundWorker.Work.Token.IsCancellationRequested,
                            "BackgroundReplacementCancelsPendingReview");
                        Complete(backgroundWorker.Work);
                        await Finish(backgroundWorker.Task);
                        Check(Dialog() == null && ReferenceEquals(form.BackgroundImage, secondReplacement) &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "BackgroundReplacementRejectsLateWorkerWithoutChangingScan");

                        var readableBackground = Begin();
                        Complete(readableBackground.Work);
                        await Wait(() => Dialog() != null, "ReadableBackgroundReviewDialogDeadline");
                        var readableDialog = Dialog()!;
                        Color dataBackdrop = PaintSample(readableDialog.grid, WallpaperSurface.Data);
                        Check(Contrast(Theme.Text, dataBackdrop) >= 4.5 && Contrast(Theme.Muted, dataBackdrop) >= 4.5,
                            "ReviewDataTextReadableOverCustomBlackBackground");
                        var heading = Descendants(readableDialog).OfType<NoHoverLabel>()
                            .Single(label => label.Text.EndsWith(" · " + app, StringComparison.Ordinal));
                        var headingSurface = (WallpaperTable)heading.Parent!;
                        Color titleBackdrop = PaintSample(headingSurface, headingSurface.Surface);
                        Check(Contrast(heading.ForeColor, titleBackdrop) >= 4.5,
                            "ReviewTitleReadableOverActualHeaderSurface");
                        readableDialog.DialogResult = DialogResult.Cancel;
                        readableDialog.Close();
                        await Finish(readableBackground.Task);

                        var completedBeforeUi = Begin();
                        Complete(completedBeforeUi.Work);
                        // Keep the UI thread here: the session can finish on the
                        // pool, but MainForm's awaited continuation cannot publish.
                        Check(SpinWait.SpinUntil(() => !session.IsBusy, TimeSpan.FromSeconds(5)) &&
                            !completedBeforeUi.Task.IsCompleted && Dialog() == null,
                            "CompletedWorkerStillWaitsForUiPublication");
                        Invoke(form, "ShowScanWorkspace");
                        bool publishedAfterLeaving = false;
                        using (var publicationObserver = new System.Windows.Forms.Timer { Interval = 10 })
                        {
                            publicationObserver.Tick += (_, _) =>
                            {
                                if (Dialog() is not { IsDisposed: false, Visible: true } lateDialog) return;
                                publishedAfterLeaving = true;
                                // Close a regression's modal so its actual publish
                                // is reported rather than hidden by a task timeout.
                                lateDialog.Close();
                            };
                            publicationObserver.Start();
                            await Finish(completedBeforeUi.Task);
                            publicationObserver.Stop();
                        }
                        Check(!publishedAfterLeaving && Dialog() == null && !form.IsSoftwareOverviewVisible &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "LeavingOverviewRejectsCompletedButUnpublishedReview");
                        Invoke(form, "ShowSoftwareOverview");

                        var completedCancel = Begin();
                        Complete(completedCancel.Work);
                        Require(SpinWait.SpinUntil(() => !session.IsBusy, TimeSpan.FromSeconds(5)),
                            "CompletedCancelWorkerDeadline");
                        Check(!completedCancel.Task.IsCompleted && button.Text == "取消分析",
                            "CompletedWorkerKeepsVisibleCancelIntentUntilUiResumes");
                        int workerCountBeforeCancel = pending.Count;
                        long generationBeforeCancel = session.Generation;
                        button.PerformClick();
                        Check(pending.Count == workerCountBeforeCancel && session.Generation > generationBeforeCancel,
                            "CompletedButUnpublishedCancelDoesNotStartAnotherWorker");
                        await Finish(completedCancel.Task);
                        Check(Dialog() == null && ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "VisibleCancelRejectsCompletedResultWithoutChangingScan");

                        var cancelled = Begin();
                        Check(button.Enabled && button.Text == "取消分析", "PendingReviewExposesCancelAction");
                        button.PerformClick();
                        Check(cancelled.Work.Token.IsCancellationRequested && !session.IsBusy,
                            "CancelButtonInvalidatesPendingReview");
                        Complete(cancelled.Work);
                        await Finish(cancelled.Task);
                        Check(Dialog() == null && ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "CancelledLateResultKeepsPriorScanAndDoesNotOpenDialog");

                        var leavingOverview = Begin();
                        Invoke(form, "ShowScanWorkspace");
                        Complete(leavingOverview.Work);
                        await Finish(leavingOverview.Task);
                        Check(leavingOverview.Work.Token.IsCancellationRequested && Dialog() == null &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "LeavingOverviewCancelsLateReviewAndPreservesScan");
                        Invoke(form, "ShowSoftwareOverview");

                        var rediscovered = Begin();
                        await Call(form, "DiscoverSoftware", executable, new[] { data });
                        Complete(rediscovered.Work);
                        await Finish(rediscovered.Task);
                        Check(rediscovered.Work.Token.IsCancellationRequested && Dialog() == null &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), first), "RediscoveryRejectsLateReviewWithoutReplacingScan");

                        var selectionChanged = Begin();
                        Select(data);
                        Complete(selectionChanged.Work);
                        await Finish(selectionChanged.Task);
                        Check(!button.Enabled && Dialog() == null && ReferenceEquals(Field<ScanResult>(form, "scan"), first),
                            "HistoricalOtherRootCannotReviewOrPublishPreviousSelection");
                        Select(app);
                        var rootChanged = Begin();
                        await Call(form, "ScanFolder", data);
                        Invoke(form, "ShowSoftwareOverview");
                        Complete(rootChanged.Work);
                        await Finish(rootChanged.Task);
                        var dataScan = Field<ScanResult>(form, "scan");
                        Check(rootChanged.Work.Token.IsCancellationRequested && Dialog() == null && dataScan.Root.Path == data && button.Enabled,
                            "ChangingScanRootRejectsOldAnalysis");
                        Select(app);
                        Check(!button.Enabled, "OldAppSummaryDoesNotProvideRetainedTreeForReview");
                        Select(data);

                        var refreshed = Begin();
                        File.WriteAllBytes(Path.Combine(data, "added.bin"), new byte[2048]);
                        await Call(form, "ScanFolder", data);
                        Invoke(form, "ShowSoftwareOverview");
                        Complete(refreshed.Work);
                        await Finish(refreshed.Task);
                        Check(refreshed.Work.Token.IsCancellationRequested && Dialog() == null &&
                            Field<ScanResult>(form, "scan").Root.Size == 10240,
                            "SameRootRefreshRejectsPriorAnalysisAndKeepsNewNumbers");

                        // A controlled recovery record wraps a real earlier scan.
                        // No artificial filesystem failure is claimed here.
                        var recovering = Begin();
                        Type recoveryType = typeof(MainForm).GetNestedType("CompleteRecovery", BindingFlags.NonPublic)!;
                        object recovery = Activator.CreateInstance(recoveryType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                            null, [dataScan, data, 0, null, "", "size", false, SizeMetric.Logical, 0L, null], null)!;
                        typeof(MainForm).GetField("completeRecovery", Hidden)!.SetValue(form, recovery);
                        Invoke(form, "RestoreCompleteResult");
                        Complete(recovering.Work);
                        await Finish(recovering.Task);
                        Check(recovering.Work.Token.IsCancellationRequested && Dialog() == null &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), dataScan),
                            "RestoringCompleteResultInvalidatesAnalysisForReplacedReference");
                        Invoke(form, "ShowSoftwareOverview");
                        Check(PanelField<StatCard>(panel, "logicalCard").Value == SizeFormat.Bytes(dataScan.Root.Size),
                            "RestoredCompleteResultUpdatesOverviewSummary");

                        var closing = Begin();
                        form.Close();
                        Check(form.IsDisposed && closing.Work.Token.IsCancellationRequested && !session.IsBusy,
                            "MainFormCloseCancelsAndReleasesCurrentReview");
                        Complete(closing.Work);
                        await Finish(closing.Task);
                        Check(Field<SoftwareDataReviewDialog?>(form, "softwareReviewDialog") == null &&
                            !Application.OpenForms.OfType<SoftwareDataReviewDialog>().Any(),
                            "LateCompletionAfterCloseCannotRecreateDialog");

                        (Task Task, Pending Work) Begin()
                        {
                            int before = pending.Count;
                            Task task = Call(form, "AnalyzeSoftwareData");
                            Require(pending.Count == before + 1, "ReviewWorkerNotStarted");
                            return (task, pending[^1]);
                        }
                        SoftwareDataReviewDialog? Dialog() => Field<SoftwareDataReviewDialog?>(form, "softwareReviewDialog");
                        void Select(string path)
                        {
                            var software = Field<SoftwareOverview>(form, "selectedSoftware");
                            typeof(SoftwareOverviewPanel).GetMethod("SelectLocation", Hidden)!.Invoke(panel,
                                [software.Locations.Single(location => location.Path == path && location.CanScan)]);
                        }
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally { form?.Close(); host.Close(); }
                };
                Application.Run(host);
            }
            catch (Exception error) { failure = "Worker_" + error.GetType().Name; }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(90));
        if (!finished) failure = "WorkerDeadline";
        if (finished)
        {
            string absolute = Path.GetFullPath(fixture);
            if (absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(absolute).StartsWith("AsukaLens-review-mainform-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL software review mainform code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS software review mainform checks={checks}; dpi96={dpi96}; fixture_clean=True; late_completion=True");
        return 0;

        void Check(bool condition, string code)
        {
            checks++;
            Require(condition, code);
        }
    }

    private sealed class Pending(SoftwareDataReviewContext context, IReadOnlyList<SoftwareDataRule> rules, CancellationToken token)
    {
        internal readonly SoftwareDataReviewContext Context = context;
        internal readonly IReadOnlyList<SoftwareDataRule> Rules = rules;
        internal readonly CancellationToken Token = token;
        internal readonly TaskCompletionSource<SoftwareDataReviewResult> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private static void Complete(Pending pending) => pending.Completion.SetResult(SoftwareDataReview.Review(pending.Context, pending.Rules));
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Hidden)!.GetValue(owner)!;
    private static T PanelField<T>(SoftwareOverviewPanel panel, string name) => Field<T>(panel, name);
    private static object? Invoke(MainForm form, string name, params object?[] arguments) =>
        typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
    private static Task Call(MainForm form, string name, params object?[] arguments) => (Task)Invoke(form, name, arguments)!;
    private static async Task Finish(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8))) != task) throw new Failure("ReviewTaskDeadline");
        await task;
    }
    private static async Task Wait(Func<bool> ready, string code)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(8);
        while (!ready())
        {
            Require(DateTime.UtcNow < deadline, code);
            await Task.Delay(20);
        }
    }
    private static void Require(bool condition, string code)
    {
        if (!condition) throw new Failure(code);
    }
    private static Color PaintSample(Control control, WallpaperSurface surface)
    {
        using var sample = new Bitmap(8, 8);
        using (var graphics = Graphics.FromImage(sample))
            Wallpaper.Paint(control, graphics, surface: surface, nativeCopy: false);
        return sample.GetPixel(4, 4);
    }
    private static double Contrast(Color first, Color second)
    {
        static double Luminance(Color color)
        {
            static double Linear(byte component)
            {
                double value = component / 255d;
                return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
            }
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }
    private static string Code(Exception error) => error is Failure failed ? failed.Code :
        "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner } ? inner.GetType().Name : error.GetType().Name);
    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

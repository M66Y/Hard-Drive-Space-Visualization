using System.Reflection;
using System.Runtime.ExceptionServices;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

// The hidden host keeps pumping after each independent MainForm closes.
// Worker completion is controlled; none of these cases reads personal data.
internal static class ScanClosingTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private enum Completion { Cancelled, IoFailure, Success }

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-scan-closing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        string[] caseNames = ["closed-cancel", "closed-io", "closed-success", "open-cancel"];
        foreach (string name in caseNames)
        {
            string directory = Path.Combine(fixture, name);
            Directory.CreateDirectory(directory);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), Path.Combine(directory, "ScanClosingFixture.exe"));
            File.WriteAllBytes(Path.Combine(directory, "sample.bin"), new byte[64]);
        }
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
                using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1) };
                host.Shown += async (_, _) =>
                {
                    try
                    {
                        await Scenario(caseNames[0], Completion.Cancelled, closeOwner: true);
                        await Scenario(caseNames[1], Completion.IoFailure, closeOwner: true);
                        await Scenario(caseNames[2], Completion.Success, closeOwner: true);
                        await Scenario(caseNames[3], Completion.Cancelled, closeOwner: false);
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally { host.Close(); }
                };
                Application.Run(host);

                async Task Scenario(string name, Completion completion, bool closeOwner)
                {
                    string directory = Path.Combine(fixture, name);
                    string executable = Path.Combine(directory, "ScanClosingFixture.exe");
                    var location = new SoftwareLocation(directory, "入口所在目录", SoftwareLocationKind.EntryDirectory,
                        SoftwareLocationStatus.Verified, "自建测试入口", true);
                    var overview = new SoftwareOverview("Scan closing fixture", executable, [location]);
                    using var release = new ManualResetEventSlim();
                    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var sourceFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    IProgress<ScanProgress>? lateProgress = null;
                    CancellationToken scanToken = default;
                    int scans = 0;
                    using var form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false)
                    {
                        ShowInTaskbar = false,
                        SoftwareDiscoveryRunner = (_, _, _) => Task.FromResult(overview),
                        ScanRunner = (_, progress, token, _) =>
                        {
                            Interlocked.Increment(ref scans);
                            lateProgress = progress;
                            scanToken = token;
                            started.TrySetResult();
                            try
                            {
                                if (!release.Wait(TimeSpan.FromSeconds(12))) throw new Failure(name + "_ScanReleaseDeadline");
                                if (completion == Completion.IoFailure) throw new IOException("Synthetic late scan failure");
                                if (completion == Completion.Success) return Result(directory);
                                token.ThrowIfCancellationRequested();
                                throw new Failure(name + "_CancellationNotRequested");
                            }
                            finally { sourceFinished.TrySetResult(); }
                        }
                    };
                    Task? activeScan = null;
                    try
                    {
                        form.Show(host);
                        await Finish(Call(form, "DiscoverSoftware", executable, Array.Empty<string>()));
                        var panel = Field<SoftwareOverviewPanel>(form, "softwarePanel");
                        var tiles = Field<WallpaperTable>(panel, "tiles");
                        var states = Field<Dictionary<string, string>>(panel, "scanStates");
                        var status = Field<Label>(form, "status");
                        int postCloseAdds = 0;
                        bool ownerClosed = false;
                        tiles.ControlAdded += (_, _) => { if (ownerClosed) postCloseAdds++; };
                        activeScan = Call(form, "AnalyzeSoftwareLocation", location);
                        await Finish(started.Task);
                        var source = Field<CancellationTokenSource>(form, "scanCancellation");
                        Check(scans == 1 && !activeScan.IsCompleted && states.GetValueOrDefault(directory) == "扫描中",
                            "ActualSoftwareScanIsHeldBeforeCompletion");

                        if (closeOwner)
                        {
                            form.Close();
                            ownerClosed = true;
                            Check(form.IsDisposed && panel.IsDisposed && scanToken.IsCancellationRequested,
                                "CloseDisposesOwnerAndCancelsPendingScan");
                            var closedStates = states.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
                            int closedChildren = tiles.Controls.Count;
                            string closedStatus = status.Text;
                            await ReportAndDrain();
                            Check(status.Text == closedStatus && tiles.Controls.Count == closedChildren && postCloseAdds == 0,
                                "LateProgressBeforeCompletionDoesNotWriteClosedControls");

                            release.Set();
                            ExceptionDispatchInfo? completionFailure = null;
                            try { await Finish(activeScan); }
                            catch (Exception error) { completionFailure = ExceptionDispatchInfo.Capture(error); }
                            Check(states.Count == closedStates.Count && closedStates.All(pair =>
                                states.TryGetValue(pair.Key, out string? value) && value == pair.Value),
                                "ClosedPanelDoesNotReceiveCompletionState");
                            Check(tiles.Controls.Count == closedChildren && postCloseAdds == 0,
                                "ClosedPanelDoesNotRecreateChildren");
                            completionFailure?.Throw();
                            Check(activeScan.IsCompletedSuccessfully && sourceFinished.Task.IsCompletedSuccessfully,
                                "LateWorkerCompletionDoesNotFaultOnDisposedControls");
                            Check(Field<ScanResult?>(form, "scan") == null && Numbers(panel) == 0,
                                "LateCompletionCannotPublishScanOrNumericSummary");
                            Check(SessionReleased(form, source), "ClosedScanReleasesSessionTimerAndCancellationSource");
                            await ReportAndDrain();
                            Check(status.Text == closedStatus && tiles.Controls.Count == closedChildren && postCloseAdds == 0 &&
                                states.Count == closedStates.Count && closedStates.All(pair =>
                                    states.TryGetValue(pair.Key, out string? value) && value == pair.Value),
                                "LateProgressAfterCompletionStillCannotWriteClosedSurfaces");
                        }
                        else
                        {
                            Field<ActionButton>(form, "cancel").PerformClick();
                            Check(!form.IsDisposed && scanToken.IsCancellationRequested, "OpenOwnerCancelRequestsWorkerCancellation");
                            release.Set();
                            await Finish(activeScan);
                            await Finish(sourceFinished.Task);
                            Check(!form.IsDisposed && !panel.IsDisposed && form.IsSoftwareOverviewVisible &&
                                states.GetValueOrDefault(directory) == "已取消" && status.Text.Contains("取消", StringComparison.Ordinal),
                                "OpenOwnerCancellationStillRecordsItsNormalStateAndReturnsToOverview");
                            Check(Field<ScanResult?>(form, "scan") == null && Numbers(panel) == 0,
                                "OpenOwnerCancellationDoesNotInventScanNumbers");
                            Check(SessionReleased(form, source), "OpenOwnerCancellationReleasesItsSessionAndSource");
                            string cancelledStatus = status.Text;
                            int cancelledChildren = tiles.Controls.Count;
                            await ReportAndDrain();
                            Check(status.Text == cancelledStatus && tiles.Controls.Count == cancelledChildren &&
                                states.GetValueOrDefault(directory) == "已取消",
                                "FinishedOpenScanRejectsItsLateProgress");
                        }

                        async Task ReportAndDrain()
                        {
                            lateProgress!.Report(new ScanProgress(999, 999, 999, "迟到合成进度", ScanPhase.Scanning));
                            var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                            host.BeginInvoke((Action)(() => drained.TrySetResult()));
                            await Finish(drained.Task);
                        }
                        void Check(bool condition, string code)
                        {
                            checks++;
                            if (!condition) throw new Failure(name + "_" + code);
                        }
                    }
                    finally
                    {
                        form.Close();
                        release.Set();
                        if (activeScan is { IsCompleted: false }) await Finish(activeScan);
                        if (started.Task.IsCompleted) await Finish(sourceFinished.Task);
                    }
                }
            }
            catch (Exception error) { failure = "Worker_" + Code(error); }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(60));
        if (!finished) failure = "WorkerDeadline";
        if (finished)
        {
            string absolute = Path.GetFullPath(fixture);
            string temporaryRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
            if (!absolute.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(absolute).StartsWith("AsukaLens-scan-closing-", StringComparison.Ordinal) ||
                (File.GetAttributes(absolute) & FileAttributes.ReparsePoint) != 0 ||
                Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                failure ??= "FixtureCleanupBoundary";
            else Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL SCAN_CLOSING_TESTS code={failure ?? "FixtureCleanup"} checks={checks} dpi96={dpi96} worker_finished={finished} fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS scan closing checks={checks} dpi96={dpi96} controlled_completion=True fixture_clean=True");
        return 0;
    }

    private static bool SessionReleased(MainForm form, CancellationTokenSource source)
    {
        bool disposed = false;
        try { _ = source.Token; }
        catch (ObjectDisposedException) { disposed = true; }
        return disposed && Field<CancellationTokenSource?>(form, "scanCancellation") == null &&
            Field<LiveScanSession?>(form, "liveSession") == null && !Field<System.Windows.Forms.Timer>(form, "previewTimer").Enabled;
    }
    private static int Numbers(SoftwareOverviewPanel panel) =>
        ((System.Collections.IDictionary)typeof(SoftwareOverviewPanel).GetField("numbers", Hidden)!.GetValue(panel)!).Count;
    private static ScanResult Result(string path)
    {
        var root = new DiskEntry(path, true) { Size = 64, AllocatedSize = 64, FileCount = 1 };
        root.MutableChildren.Add(new DiskEntry(Path.Combine(path, "sample.bin"), false, root) { Size = 64, AllocatedSize = 64 });
        return new ScanResult(root, TimeSpan.Zero, 0, []);
    }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Hidden)!.GetValue(owner)!;
    private static Task Call(MainForm form, string name, params object[] arguments) =>
        (Task)typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments)!;
    private static async Task Finish(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8))) != task) throw new Failure("CompletionDeadline");
        await task;
    }
    private static string Code(Exception error) => error is TargetInvocationException { InnerException: { } inner } ? Code(inner) :
        error is Failure failure ? failure.Code : "Unexpected_" + error.GetType().Name;
    private sealed class Failure(string code) : Exception { internal string Code { get; } = code; }
}
using System.Collections.Specialized;
using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class FolderDropMainFormTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-folder-drop-" + Guid.NewGuid().ToString("N"));
        string oldApp = Path.Combine(fixture, "old-app"), oldData = Path.Combine(fixture, "old-data");
        string target = Path.Combine(fixture, "Unicode 目标");
        foreach (string directory in new[] { oldApp, oldData, target }) Directory.CreateDirectory(directory);
        string executable = Path.Combine(oldApp, "OldFixture.exe");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
        File.WriteAllBytes(Path.Combine(oldApp, "sample.bin"), new byte[4096]);
        File.WriteAllBytes(Path.Combine(target, "sample.bin"), new byte[8192]);
        var location = Location(oldApp, SoftwareLocationKind.EntryDirectory);
        var overview = new SoftwareOverview("Old fixture", executable, [location, Location(oldData, SoftwareLocationKind.UserAdded)]);
        int checks = 0, scans = 0;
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
                using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1) };
                host.Shown += async (_, _) =>
                {
                    var discovery = new TaskCompletionSource<SoftwareOverview>(TaskCreationOptions.RunContinuationsAsynchronously);
                    Task? activeDiscovery = null;
                    Task? activeScan = null;
                    ScanGate? heldScan = null;
                    try
                    {
                        int discoveries = 0;
                        form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false, softwareReviewCandidate: true)
                        {
                            ShowInTaskbar = false,
                            SoftwareDiscoveryRunner = (_, _, _) => ++discoveries == 1 ? Task.FromResult(overview) : discovery.Task,
                            ScanRunner = (path, progress, token, live) =>
                            {
                                Interlocked.Increment(ref scans);
                                if (Volatile.Read(ref heldScan) is { } gate)
                                {
                                    gate.Started.TrySetResult();
                                    try
                                    {
                                        if (!token.WaitHandle.WaitOne(TimeSpan.FromSeconds(8)))
                                            throw new Failure("HeldScanCancellationDeadline");
                                        token.ThrowIfCancellationRequested();
                                    }
                                    finally { gate.Finished.TrySetResult(); }
                                }
                                // A regression must fail on forbidden dispatch/context changes,
                                // rather than block this harness in an unrelated error dialog.
                                if (!Directory.Exists(path)) return SyntheticResult(path);
                                return new DiskScanner(1).Scan(path, progress, token, live);
                            }
                        };
                        form.Show(host);
                        await Call(form, "DiscoverSoftware", executable, new[] { oldData });
                        await Call(form, "AnalyzeSoftwareLocation", location);
                        var oldScan = Field<ScanResult>(form, "scan");
                        Invoke(form, "SetMode", 1);
                        Invoke(form, "SetMetric", SizeMetric.Allocated);
                        Field<TextBox>(form, "search").Text = "sample";
                        await Call(form, "UpdateViewAsync", false);
                        var oldDirectory = Field<DiskEntry>(form, "current");
                        string oldPathText = Field<TextBox>(form, "pathBox").Text;
                        Invoke(form, "ShowSoftwareOverview");
                        Check(scans == 1 && oldScan.Root.FileCount == 2 && form.IsSoftwareOverviewVisible &&
                            ReferenceEquals(Field<SoftwareOverview>(form, "selectedSoftware"), overview),
                            "ScannedSoftwareContextPrepared");
                        activeDiscovery = Call(form, "DiscoverSoftware", executable, new[] { oldData });
                        Check(Field<bool>(form, "discoveringSoftware") && !activeDiscovery.IsCompleted,
                            "DiscoveryRemainsAtControlledCompletion");
                        var busyEnter = DropData(DragDropEffects.Copy, DragDropEffects.None, target);
                        Raise(form, "OnDragEnter", busyEnter);
                        Check(busyEnter.Effect == DragDropEffects.None,
                            "BusyDiscoveryDoesNotAdvertiseAcceptedFolderDrop");
                        Reject(DropData(DragDropEffects.Copy, DragDropEffects.Copy, target), "DiscoveryBusy");
                        discovery.SetResult(overview);
                        await Finish(activeDiscovery);
                        Check(!Field<bool>(form, "discoveringSoftware") && PreviousContext(true),
                            "DiscoveryCompletionPreservesPreparedContext");

                        Reject(DropData(DragDropEffects.None, DragDropEffects.Copy, target), "AllowedNone");
                        Reject(DropData(DragDropEffects.Move, DragDropEffects.Copy, target), "AllowedMoveOnly");
                        Reject(DropData(DragDropEffects.Copy, DragDropEffects.Copy, target, oldData), "MultipleDirectories");
                        Reject(DropData(DragDropEffects.Copy, DragDropEffects.Copy, executable), "FileInsteadOfDirectory");
                        Reject(DropData(DragDropEffects.Copy, DragDropEffects.Copy, Path.Combine(fixture, "missing")), "MissingDirectory");
                        Reject(new DragEventArgs(new DataObject("Plain fixture text"), 0, 0, 0,
                            DragDropEffects.Copy, DragDropEffects.Copy), "NoFileDropData");
                        Reject(new DragEventArgs(null, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy), "NullData");

                        foreach (bool replaceWithFile in new[] { false, true })
                        {
                            string changing = Path.Combine(fixture, replaceWithFile ? "replaced-directory" : "deleted-directory");
                            Directory.CreateDirectory(changing);
                            var change = DropData(DragDropEffects.Copy, DragDropEffects.None, changing);
                            Raise(form, "OnDragEnter", change);
                            Check(change.Effect == DragDropEffects.Copy && PreviousContext(true),
                                replaceWithFile ? "ReplaceCaseInitiallyAcceptsExistingDirectory" : "DeleteCaseInitiallyAcceptsExistingDirectory");
                            // These exact, empty directories belong only to this fixture.
                            Directory.Delete(changing);
                            if (replaceWithFile) File.WriteAllBytes(changing, [0]);
                            int beforeChange = Volatile.Read(ref scans);
                            Raise(form, "OnDragDrop", change);
                            Check(change.Effect == DragDropEffects.None && Volatile.Read(ref scans) == beforeChange &&
                                Field<CancellationTokenSource?>(form, "scanCancellation") == null && PreviousContext(true),
                                replaceWithFile ? "ReplacedDirectoryIsRecheckedBeforeExitingSoftware" : "DeletedDirectoryIsRecheckedBeforeExitingSoftware");
                        }

                        Invoke(form, "ShowScanWorkspace");
                        heldScan = new ScanGate();
                        activeScan = Call(form, "ScanFolder", target);
                        await Finish(heldScan.Started.Task);
                        Check(Field<CancellationTokenSource?>(form, "scanCancellation") != null && PreviousContext(false),
                            "ScanBusyCaseHasAnActualControlledWorker");
                        Reject(DropData(DragDropEffects.Copy, DragDropEffects.Copy, target), "ScanBusy");
                        Field<ActionButton>(form, "cancel").PerformClick();
                        await Finish(activeScan);
                        await Finish(heldScan.Finished.Task);
                        heldScan = null;
                        Check(Field<CancellationTokenSource?>(form, "scanCancellation") == null && PreviousContext(false),
                            "BusyScanCancellationRestoresPreviousFolderQueryAndMetric");

                        Invoke(form, "ShowSoftwareOverview");
                        heldScan = new ScanGate();
                        var cancelledDrop = DropData(DragDropEffects.Copy, DragDropEffects.Move, target);
                        Raise(form, "OnDragEnter", cancelledDrop);
                        Check(cancelledDrop.Effect == DragDropEffects.Copy && PreviousContext(true),
                            "ValidCopyEnterChoosesCopyWithoutChangingContext");
                        int beforeCancelledDrop = Volatile.Read(ref scans);
                        Raise(form, "OnDragDrop", cancelledDrop);
                        await Finish(heldScan.Started.Task);
                        Check(cancelledDrop.Effect == DragDropEffects.Copy && Volatile.Read(ref scans) == beforeCancelledDrop + 1 &&
                            !form.IsSoftwareOverviewVisible && Field<SoftwareOverview?>(form, "selectedSoftware") == null &&
                            Field<List<string>>(form, "softwareUserLocations").Count == 0,
                            "AcceptedOrdinaryFolderDropIntentionallyExitsSoftwareAnalysis");
                        Field<ActionButton>(form, "cancel").PerformClick();
                        await Finish(heldScan.Finished.Task);
                        await Wait(() => Field<CancellationTokenSource?>(form, "scanCancellation") == null, "DroppedScanCancellationDeadline");
                        heldScan = null;
                        Check(PreviousFolder() && !form.IsSoftwareOverviewVisible &&
                            Field<SoftwareOverview?>(form, "selectedSoftware") == null &&
                            Field<List<string>>(form, "softwareUserLocations").Count == 0,
                            "AcceptedDropCancellationRestoresFolderStateWithoutReenteringSoftware");

                        var accepted = DropData(DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.Move, target);
                        Raise(form, "OnDragEnter", accepted);
                        Check(accepted.Effect == DragDropEffects.Copy, "AllowedCopyAndMoveAdvertisesSupportedCopy");
                        int beforeSuccess = Volatile.Read(ref scans);
                        Raise(form, "OnDragDrop", accepted);
                        await Wait(() => Field<CancellationTokenSource?>(form, "scanCancellation") == null &&
                            !ReferenceEquals(Field<ScanResult?>(form, "scan"), oldScan), "ValidDropCompletionDeadline");
                        await Call(form, "UpdateViewAsync", false);
                        var dropped = Field<ScanResult>(form, "scan");
                        Check(accepted.Effect == DragDropEffects.Copy && Volatile.Read(ref scans) == beforeSuccess + 1 &&
                            dropped.Root.Path == target && dropped.Root.FileCount == 1 && dropped.Root.Size == 8192 &&
                            dropped.Skipped == 0 && !dropped.Root.Incomplete && dropped.Root.UnknownAllocationFiles == 0,
                            "UnicodeFolderDropUsesActualScannerAndPublishesCorrectStatistics");
                        Check(!form.IsSoftwareOverviewVisible && Field<SoftwareOverview?>(form, "selectedSoftware") == null &&
                            Field<int>(form, "mode") == 0 && Field<TextBox>(form, "search").Text.Length == 0 &&
                            Field<SizeMetric>(form, "metric") == SizeMetric.Allocated &&
                            Field<TextBox>(form, "pathBox").Text == target &&
                            Field<NavigationPanel>(form, "navigation").WorkspaceEnabled &&
                            Field<ActionButton>(form, "refresh").Enabled,
                            "SuccessfulDropHasNormalFolderWorkspaceAndPreservesSizeMetric");

                        bool PreviousFolder() => ReferenceEquals(Field<ScanResult?>(form, "scan"), oldScan) &&
                            ReferenceEquals(Field<DiskEntry?>(form, "current"), oldDirectory) && Field<int>(form, "mode") == 1 &&
                            Field<TextBox>(form, "search").Text == "sample" && Field<SizeMetric>(form, "metric") == SizeMetric.Allocated &&
                            Field<TextBox>(form, "pathBox").Text == oldPathText;
                        bool PreviousContext(bool inOverview) => PreviousFolder() && form.IsSoftwareOverviewVisible == inOverview &&
                            Field<NavigationPanel>(form, "navigation").WorkspaceEnabled != inOverview &&
                            ReferenceEquals(Field<SoftwareOverview?>(form, "selectedSoftware"), overview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { oldData });
                        void Reject(DragEventArgs args, string scenario)
                        {
                            int before = Volatile.Read(ref scans);
                            bool wasOverview = form.IsSoftwareOverviewVisible;
                            var cancellation = Field<CancellationTokenSource?>(form, "scanCancellation");
                            Raise(form, "OnDragEnter", args);
                            Check(args.Effect == DragDropEffects.None && PreviousContext(wasOverview), scenario + "EnterResetsCopyAndPreservesContext");
                            args.Effect = DragDropEffects.Copy;
                            Raise(form, "OnDragDrop", args);
                            Check(args.Effect == DragDropEffects.None && Volatile.Read(ref scans) == before &&
                                ReferenceEquals(Field<CancellationTokenSource?>(form, "scanCancellation"), cancellation) &&
                                PreviousContext(wasOverview), scenario + "DirectDropResetsCopyWithoutDispatchOrContextLoss");
                        }
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally
                    {
                        form?.Close();
                        discovery.TrySetResult(overview);
                        if (activeDiscovery is { IsCompleted: false })
                        {
                            try { await Finish(activeDiscovery); }
                            catch (Exception error) { failure ??= "Cleanup_" + Code(error); }
                        }
                        try
                        {
                            if (activeScan is { IsCompleted: false }) await Finish(activeScan);
                            if (heldScan != null && heldScan.Started.Task.IsCompleted) await Finish(heldScan.Finished.Task);
                            if (form != null) await Wait(() => Field<CancellationTokenSource?>(form, "scanCancellation") == null,
                                "CleanupScanDeadline");
                        }
                        catch (Exception error) { failure ??= "Cleanup_" + Code(error); }
                        host.Close();
                    }
                };
                Application.Run(host);
            }
            catch (Exception error) { failure = "Worker_" + error.GetType().Name; }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(60));
        if (!finished) failure = "WorkerDeadline";
        if (finished)
        {
            string absolute = Path.GetFullPath(fixture);
            if (absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(absolute).StartsWith("AsukaLens-folder-drop-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL folder drop code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS folder drop checks={checks}; dpi96={dpi96}; controlled_completion=True; fixture_clean=True");
        return 0;

        void Check(bool condition, string code)
        {
            checks++;
            if (!condition) throw new Failure(code);
        }
    }

    private static SoftwareLocation Location(string path, SoftwareLocationKind kind) => new(path, "Fixture location", kind,
        kind == SoftwareLocationKind.UserAdded ? SoftwareLocationStatus.UserProvided : SoftwareLocationStatus.Verified,
        "Synthetic fixture location", true);
    private sealed class ScanGate
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private static ScanResult SyntheticResult(string path)
    {
        var root = new DiskEntry(path, true) { Size = 1, AllocatedSize = 1, FileCount = 1 };
        root.MutableChildren.Add(new DiskEntry(Path.Combine(path, "unexpected-dispatch.bin"), false, root) { Size = 1, AllocatedSize = 1 });
        return new ScanResult(root, TimeSpan.Zero, 0, []);
    }
    private static DragEventArgs DropData(DragDropEffects allowed, DragDropEffects effect, params string[] paths)
    {
        var data = new DataObject();
        var collection = new StringCollection();
        collection.AddRange(paths);
        data.SetFileDropList(collection);
        return new DragEventArgs(data, 0, 0, 0, allowed, effect);
    }
    private static void Raise(MainForm form, string name, DragEventArgs args) =>
        typeof(Control).GetMethod(name, Hidden)!.Invoke(form, [args]);
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Hidden)!.GetValue(owner)!;
    private static object? Invoke(MainForm form, string name, params object?[] arguments) =>
        typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
    private static Task Call(MainForm form, string name, params object?[] arguments) => (Task)Invoke(form, name, arguments)!;
    private static async Task Finish(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8))) != task) throw new Failure("OperationDeadline");
        await task;
    }
    private static async Task Wait(Func<bool> ready, string code)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(8);
        while (!ready())
        {
            if (DateTime.UtcNow >= deadline) throw new Failure(code);
            await Task.Delay(20);
        }
    }
    private static string Code(Exception error) => error is Failure failed ? failed.Code :
        "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner } ? inner.GetType().Name : error.GetType().Name);
    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

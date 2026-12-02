using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareEntryMainFormTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        int checks = 0, scans = 0, scanBehavior = 0;
        string? failure = null;
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-software-mainform-" + Guid.NewGuid().ToString("N"));
        string oldDirectory = Path.Combine(fixture, "previous-folder");
        string installDirectory = Path.Combine(fixture, "DemoEditor");
        string pendingDirectory = Path.Combine(fixture, "unconfirmed-cache");
        Directory.CreateDirectory(oldDirectory);
        Directory.CreateDirectory(installDirectory);
        Directory.CreateDirectory(pendingDirectory);
        string executable = Path.Combine(installDirectory, "DemoEditor.exe");
        File.WriteAllBytes(executable, [0]);
        using var scanStarted = new ManualResetEventSlim();
        var worker = new Thread(() =>
        {
            MainForm? form = null;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(dpi96 ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var accepted = new SoftwareLocation(installDirectory, "入口所在目录", SoftwareLocationKind.EntryDirectory,
                    SoftwareLocationStatus.Verified, "所选 EXE 在这个目录中。", true);
                var unconfirmed = new SoftwareLocation(pendingDirectory, "缓存候选", SoftwareLocationKind.Candidate,
                    SoftwareLocationStatus.NeedsConfirmation, "名称相似不足以确认归属。", false);
                var overview = new SoftwareOverview("DemoEditor", executable, [accepted, unconfirmed]);
                form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false)
                {
                    ShowInTaskbar = false,
                    ScanRunner = (path, _, token, _) =>
                    {
                        Interlocked.Increment(ref scans);
                        if (Volatile.Read(ref scanBehavior) == 1)
                        {
                            scanStarted.Set();
                            if (!token.WaitHandle.WaitOne(TimeSpan.FromSeconds(8)))
                                throw new IOException("Synthetic cancellation was not requested.");
                            token.ThrowIfCancellationRequested();
                        }
                        long bytes = string.Equals(path, installDirectory, StringComparison.OrdinalIgnoreCase) ? 8192 : 1024;
                        var root = new DiskEntry(path, true)
                        {
                            Size = bytes, AllocatedSize = bytes, FileCount = 1, FolderCount = 0
                        };
                        root.MutableChildren.Add(new DiskEntry(Path.Combine(path, "sample.txt"), false, root)
                        {
                            Size = bytes, AllocatedSize = bytes
                        });
                        return new ScanResult(root, TimeSpan.FromMilliseconds(5), 0, []);
                    }
                };
                form.Shown += async (_, _) =>
                {
                    try
                    {
                        await Scan(oldDirectory);
                        await Query();
                        var oldScan = Field<ScanResult>("scan");
                        Check(string.Equals(oldScan.Root.Path, oldDirectory, StringComparison.OrdinalIgnoreCase),
                            "InitialFolderResultAvailable");
                        Invoke("SetMode", 1);
                        await Query();
                        Field<TextBox>("search").Text = "sample";
                        await Query();
                        Check(Field<int>("mode") == 1 && Field<TextBox>("search").Text == "sample",
                            "PreviousQueryPrepared");

                        Set("discoveringSoftware", true);
                        try
                        {
                            int beforeDiscoveryRefresh = Volatile.Read(ref scans);
                            await (Task)Invoke("ForceRefresh")!;
                            Check(Volatile.Read(ref scans) == beforeDiscoveryRefresh && !Field<bool>("forceFullNext"),
                                "DiscoveryCannotQueueForcedRefreshForNextScan");
                        }
                        finally { Set("discoveringSoftware", false); }

                        Set("selectedSoftware", overview);
                        Field<SoftwareOverviewPanel>("softwarePanel").SetOverview(overview);
                        Invoke("ShowSoftwareOverview");
                        Check(form.IsSoftwareOverviewVisible && Field<ScanResult>("scan") == oldScan,
                            "OverviewKeepsPreviousFolderResult");
                        Check(!Field<NavigationPanel>("navigation").WorkspaceEnabled,
                            "OverviewDoesNotPresentThreeModesAsVirtualRoot");
                        int before = Volatile.Read(ref scans);
                        Invoke("HandleKeys", form, new KeyEventArgs(Keys.F5));
                        Invoke("HandleKeys", form, new KeyEventArgs(Keys.Control | Keys.F5));
                        Check(Volatile.Read(ref scans) == before && ReferenceEquals(Field<ScanResult>("scan"), oldScan),
                            "OverviewF5CannotRescanPreviousFolder");
                        await Analyze(unconfirmed);
                        Check(Volatile.Read(ref scans) == before && form.IsSoftwareOverviewVisible &&
                            Field<SoftwareLocation?>("activeSoftwareLocation") == null,
                            "UnconfirmedLocationCannotStartScan");

                        Volatile.Write(ref scanBehavior, 1);
                        Task cancelled = Analyze(accepted);
                        await Wait(() => scanStarted.IsSet && Field<CancellationTokenSource?>("scanCancellation") != null,
                            "SoftwareLocationScanDidNotStart");
                        Check(!form.IsSoftwareOverviewVisible && !Field<ActionButton>("chooseSoftware").Enabled,
                            "ScanningLocationUsesExistingWorkspaceAndLocksEntry");
                        Field<ActionButton>("cancel").PerformClick();
                        await cancelled;
                        await Query();
                        Check(form.IsSoftwareOverviewVisible && ReferenceEquals(Field<ScanResult>("scan"), oldScan),
                            "CancelledLocationRestoresPreviousResultAndOverview");
                        Check(Field<int>("mode") == 1 && Field<TextBox>("search").Text == "sample",
                            "CancelledLocationRestoresPreviousQuery");
                        Volatile.Write(ref scanBehavior, 0);

                        await Analyze(accepted);
                        await Query();
                        var current = Field<ScanResult>("scan");
                        Check(!form.IsSoftwareOverviewVisible &&
                            string.Equals(current.Root.Path, installDirectory, StringComparison.OrdinalIgnoreCase),
                            "AcceptedLocationScansItsOwnRoot");
                        Check(Field<int>("mode") == 0 && Field<TextBox>("search").Text.Length == 0 &&
                            Field<NavigationPanel>("navigation").WorkspaceEnabled,
                            "NewRootUsesExistingThreeViewWorkspace");
                        Invoke("ShowSoftwareOverview");
                        var panel = Field<SoftwareOverviewPanel>("softwarePanel");
                        var logical = (StatCard)typeof(SoftwareOverviewPanel).GetField("logicalCard", Hidden)!.GetValue(panel)!;
                        var allocated = (StatCard)typeof(SoftwareOverviewPanel).GetField("allocatedCard", Hidden)!.GetValue(panel)!;
                        Check(form.IsSoftwareOverviewVisible && logical.Value == SizeFormat.Bytes(8192) &&
                            allocated.Value == SizeFormat.Bytes(8192),
                            "OverviewShowsOnlyScannedLocationSizeInBothMetrics");
                        int completed = Volatile.Read(ref scans);
                        await Analyze(unconfirmed);
                        Check(Volatile.Read(ref scans) == completed,
                            "UnconfirmedLocationStillCannotStartScanAfterResult");
                        var tile = ((List<SoftwareLocationTile>)typeof(SoftwareOverviewPanel)
                            .GetField("tileControls", Hidden)!.GetValue(panel)!)[0];
                        typeof(SoftwareLocationTile).GetMethod("OnClick", Hidden)!.Invoke(tile, [EventArgs.Empty]);
                        await Wait(() => Volatile.Read(ref scans) == completed + 1 &&
                            Field<CancellationTokenSource?>("scanCancellation") == null,
                            "SoftwareTileClickDidNotCompleteScan");
                        Check(!form.IsSoftwareOverviewVisible &&
                            string.Equals(Field<ScanResult>("scan").Root.Path, installDirectory, StringComparison.OrdinalIgnoreCase),
                            "ClickingIncludedTileRunsExistingSingleRootScan");
                    }
                    catch (Failure error) { failure = error.Code; }
                    catch (Exception error)
                    {
                        failure = "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner }
                            ? inner.GetType().Name : error.GetType().Name);
                    }
                    finally { form.Close(); }
                };
                Application.Run(form);

                T Field<T>(string name) => (T)typeof(MainForm).GetField(name, Hidden)!.GetValue(form)!;
                void Set(string name, object value) => typeof(MainForm).GetField(name, Hidden)!.SetValue(form, value);
                object? Invoke(string name, params object?[] args) =>
                    typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, args);
                Task Scan(string path) => (Task)Invoke("ScanFolder", path)!;
                Task Analyze(SoftwareLocation location) => (Task)Invoke("AnalyzeSoftwareLocation", location)!;
                Task Query() => (Task)Invoke("UpdateViewAsync", false)!;
                async Task Wait(Func<bool> ready, string code)
                {
                    DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                    while (!ready())
                    {
                        if (DateTime.UtcNow >= deadline) throw new Failure(code);
                        await Task.Delay(15);
                    }
                }
            }
            catch (Failure error) { failure = error.Code; }
            catch (Exception error) { failure = "Worker_" + error.GetType().Name; }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(35));
        if (!finished) failure = "WorkerDeadline";
        if (finished)
        {
            string absolute = Path.GetFullPath(fixture);
            if (absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(absolute).StartsWith("AsukaLens-software-mainform-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        if (failure != null)
        {
            Console.Error.WriteLine($"FAIL software entry UI code={failure}; checks={checks}; dpi96={dpi96}; worker_finished={finished}");
            return 1;
        }
        Console.WriteLine($"PASS software entry UI checks={checks}; dpi96={dpi96}; fixture_clean=True");
        return 0;

        void Check(bool condition, string code)
        {
            checks++;
            if (!condition) throw new Failure(code);
        }
    }

    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

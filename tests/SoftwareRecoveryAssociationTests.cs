using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

// Exercise normal ScanFolder publication/recovery and association changes in one
// STA window. Scan results are scripted; no filesystem failure is simulated.
internal static class SoftwareRecoveryAssociationTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-recovery-association-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(fixture, "app"), data = Path.Combine(fixture, "data");
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(data);
        string executable = Path.Combine(app, "RecoveryFixture.exe");
        string otherExecutable = Path.Combine(app, "OtherRecoveryFixture.exe");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), otherExecutable);
        File.WriteAllBytes(Path.Combine(data, "sample.bin"), new byte[64]);
        var completeData = Result(data, 8192, 12288);
        var partialData = Result(data, 1024, 4096, incomplete: true);
        var freshData = Result(data, 16384, 16384);
        var nextPartialData = Result(data, 2048, 4096, incomplete: true);
        var completeApp = Result(app, 32768, 32768);
        var partialApp = Result(app, 4096, 4096, incomplete: true);
        var freshApp = Result(app, 65536, 65536);
        var scripted = new Queue<ScanResult>([completeData, partialData, freshData, nextPartialData, completeApp, partialApp, freshApp]);
        int checks = 0, scans = 0;
        string? failure = null;
        var worker = new Thread(() =>
        {
            MainForm? form = null;
            Task? active = null;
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
                        form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false, softwareReviewCandidate: true)
                        {
                            ShowInTaskbar = false,
                            ScanRunner = (path, _, token, _) =>
                            {
                                token.ThrowIfCancellationRequested();
                                if (scripted.Count == 0) throw new Failure("UnexpectedAdditionalScan");
                                ScanResult result = scripted.Dequeue();
                                if (!string.Equals(result.Root.Path, path, StringComparison.OrdinalIgnoreCase))
                                    throw new Failure("UnexpectedScanRoot");
                                Interlocked.Increment(ref scans);
                                return result;
                            }
                        };
                        form.Show(host);
                        await Run("DiscoverSoftware", executable, new[] { data });
                        await Run("AnalyzeSoftwareLocation", Location(data));
                        Invoke(form, "SetMode", 1);
                        Invoke(form, "SetMetric", SizeMetric.Allocated);
                        Field<TextBox>(form, "search").Text = "sample";
                        await Run("UpdateViewAsync", false);
                        await Run("ScanFolder", data);
                        await Run("UpdateViewAsync", false);
                        Check(ReferenceEquals(Scan(), partialData) && Recovery() != null && scans == 2 &&
                            Field<ActionButton>(form, "restoreComplete").Visible && Field<ActionButton>(form, "restoreComplete").Enabled,
                            "PartialScanNaturallyOffersRecoveryOfEarlierCompleteResult");

                        Invoke(form, "ShowSoftwareOverview");
                        await Run("RemoveSoftwareLocation", Location(data));
                        await Run("DiscoverSoftware", executable, new[] { data });
                        Select(data);
                        Check(!Panel().HasScanSummary(data) && Stat("logicalCard").Caption == "未扫描" && !Review().Enabled &&
                            Invoke(form, "CurrentSoftwareReviewContext") == null && scans == 2,
                            "ReaddedLocationStartsUnscannedWithOldFolderAndRecoveryRetained");
                        await Restore();
                        Check(ReferenceEquals(Scan(), completeData) && Recovery() == null && scans == 2 && QueryPreserved(data),
                            "RecoveryStillRestoresFolderQueryAndMetricWithoutScanning");
                        Invoke(form, "ShowSoftwareOverview");
                        Select(data);
                        Check(!Panel().HasScanSummary(data) && Stat("logicalCard").Value == "—" &&
                            Stat("allocatedCard").Value == "—" && Stat("logicalCard").Caption == "未扫描" &&
                            !Review().Enabled && Invoke(form, "CurrentSoftwareReviewContext") == null,
                            "RecoveryCannotResurrectSummaryOrReviewForReaddedAssociation");

                        await Run("AnalyzeSoftwareLocation", Location(data));
                        Invoke(form, "ShowSoftwareOverview");
                        Select(data);
                        Check(scans == 3 && ReferenceEquals(Scan(), freshData) && CardsMatch(freshData) && Review().Enabled &&
                            Invoke(form, "CurrentSoftwareReviewContext") is SoftwareDataReviewContext fresh &&
                            ReferenceEquals(fresh.Scan, freshData),
                            "ExplicitNewScanRestoresSummaryAndReviewForReaddedLocation");

                        Invoke(form, "ShowScanWorkspace");
                        await Run("ScanFolder", data);
                        Check(ReferenceEquals(Scan(), nextPartialData) && Recovery() != null && scans == 4,
                            "ContinuouslyAssociatedLocationHasNewPartialResultAndNaturalRecovery");
                        await Restore();
                        Invoke(form, "ShowSoftwareOverview");
                        Select(data);
                        Check(ReferenceEquals(Scan(), freshData) && scans == 4 && CardsMatch(freshData) &&
                            Stat("logicalCard").Caption != "上次扫描 · 部分结果" && Review().Enabled &&
                            Invoke(form, "CurrentSoftwareReviewContext") is SoftwareDataReviewContext preserved &&
                            ReferenceEquals(preserved.Scan, freshData),
                            "RecoveryUpdatesBothSizesAndReviewWhenAssociationRemainsValid");

                        await Run("AnalyzeSoftwareLocation", Location(app));
                        await Run("ScanFolder", app);
                        Check(ReferenceEquals(Scan(), partialApp) && Recovery() != null && scans == 6,
                            "SharedEntryDirectoryAlsoHasNaturalCompleteRecovery");
                        await Run("SelectSoftwareEntry", otherExecutable);
                        Select(app);
                        Check(Overview().ExecutablePath == otherExecutable && !Panel().HasScanSummary(app) &&
                            Stat("logicalCard").Caption == "未扫描" && !Review().Enabled && scans == 6,
                            "DifferentExecutableAtSameRootDoesNotInheritFirstSoftwareSummary");
                        await Restore();
                        Invoke(form, "ShowSoftwareOverview");
                        Select(app);
                        Check(ReferenceEquals(Scan(), completeApp) && scans == 6 && !Panel().HasScanSummary(app) &&
                            Stat("logicalCard").Value == "—" && Stat("allocatedCard").Value == "—" &&
                            !Review().Enabled && Invoke(form, "CurrentSoftwareReviewContext") == null,
                            "RecoveryCannotAttachFirstSoftwareResultToDifferentExecutableAtSameRoot");
                        await Run("AnalyzeSoftwareLocation", Location(app));
                        Invoke(form, "ShowSoftwareOverview");
                        Select(app);
                        Check(scans == 7 && ReferenceEquals(Scan(), freshApp) && CardsMatch(freshApp) && Review().Enabled &&
                            Invoke(form, "CurrentSoftwareReviewContext") is SoftwareDataReviewContext second &&
                            ReferenceEquals(second.Scan, freshApp) && second.Software.ExecutablePath == otherExecutable,
                            "SecondSoftwareGetsItsOwnSummaryOnlyAfterExplicitScan");
                        Check(scripted.Count == 0 && Field<CancellationTokenSource?>(form, "scanCancellation") == null &&
                            File.Exists(executable) && File.Exists(otherExecutable) && new FileInfo(Path.Combine(data, "sample.bin")).Length == 64,
                            "AllScriptedScansFinishAndAssociationOperationsLeaveFixtureFilesUntouched");
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally
                    {
                        form?.Close();
                        if (active is { IsCompleted: false })
                        {
                            try { await Finish(active); }
                            catch (Exception error) { failure ??= "Cleanup_" + Code(error); }
                        }
                        host.Close();
                    }

                    async Task Run(string name, params object?[] arguments)
                    {
                        active = Call(form!, name, arguments);
                        await Finish(active);
                    }
                    async Task Restore()
                    {
                        Invoke(form!, "ShowScanWorkspace");
                        Field<ActionButton>(form!, "restoreComplete").PerformClick();
                        await Run("UpdateViewAsync", false);
                    }
                    ScanResult Scan() => Field<ScanResult>(form!, "scan");
                    object? Recovery() => Field<object?>(form!, "completeRecovery");
                    SoftwareOverview Overview() => Field<SoftwareOverview>(form!, "selectedSoftware");
                    SoftwareOverviewPanel Panel() => Field<SoftwareOverviewPanel>(form!, "softwarePanel");
                    SoftwareLocation Location(string path) => Overview().Locations.Single(location => location.Path == path);
                    StatCard Stat(string name) => Field<StatCard>(Panel(), name);
                    ActionButton Review() => Field<ActionButton>(Panel(), "reviewLocation");
                    void Select(string path) => typeof(SoftwareOverviewPanel).GetMethod("SelectLocation", Hidden)!.Invoke(Panel(), [Location(path)]);
                    bool CardsMatch(ScanResult result) => Panel().HasScanSummary(result.Root.Path) &&
                        Stat("logicalCard").Value == SizeFormat.Bytes(result.Root.Size) && Stat("allocatedCard").Value == SizeFormat.Bytes(result.Root.AllocatedSize);
                    bool QueryPreserved(string path) => Field<int>(form!, "mode") == 1 && Field<TextBox>(form!, "search").Text == "sample" &&
                        Field<SizeMetric>(form!, "metric") == SizeMetric.Allocated && Field<DiskEntry>(form!, "current").Path == path;
                    void Check(bool condition, string code)
                    {
                        checks++;
                        if (!condition) throw new Failure(code);
                    }
                };
                Application.Run(host);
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
                !Path.GetFileName(absolute).StartsWith("AsukaLens-recovery-association-", StringComparison.Ordinal) ||
                (File.GetAttributes(absolute) & FileAttributes.ReparsePoint) != 0 ||
                Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)) failure ??= "FixtureCleanupBoundary";
            else Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL software recovery association code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS software recovery association checks={checks}; dpi96={dpi96}; controlled_scan=True; fixture_clean=True");
        return 0;
    }

    private static ScanResult Result(string path, long logical, long allocated, bool incomplete = false)
    {
        var root = new DiskEntry(path, true) { Size = logical, AllocatedSize = allocated, FileCount = 1, Incomplete = incomplete };
        root.MutableChildren.Add(new DiskEntry(Path.Combine(path, "sample.bin"), false, root) { Size = logical, AllocatedSize = allocated });
        return new ScanResult(root, TimeSpan.FromMilliseconds(10), incomplete ? 1 : 0, []);
    }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Hidden)!.GetValue(owner)!;
    private static object? Invoke(MainForm form, string name, params object?[] arguments) => typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
    private static Task Call(MainForm form, string name, params object?[] arguments) => (Task)Invoke(form, name, arguments)!;
    private static async Task Finish(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8))) != task) throw new Failure("OperationDeadline");
        await task;
    }
    private static string Code(Exception error) => error is Failure failed ? failed.Code :
        "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner } ? inner.GetType().Name : error.GetType().Name);
    private sealed class Failure(string code) : Exception(code) { internal string Code { get; } = code; }
}

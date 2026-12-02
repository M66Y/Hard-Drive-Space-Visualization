using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareLocationRemovalTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-location-removal-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(fixture, "app"), data = Path.Combine(fixture, "data");
        string overlap = Path.Combine(app, "nested"), missing = Path.Combine(fixture, "missing");
        string executable = Path.Combine(app, "AsukaLensRemovalFixture.exe");
        foreach (string directory in new[] { app, data, overlap }) Directory.CreateDirectory(directory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
        string payload = Path.Combine(data, "settings.bin");
        File.WriteAllBytes(payload, new byte[8192]);
        string[] capacityLocations = Enumerable.Range(0, 16).Select(index => Path.Combine(fixture, "supplement-" + index)).ToArray();
        string replacement = Path.Combine(fixture, "replacement");
        foreach (string directory in capacityLocations.Append(replacement)) Directory.CreateDirectory(directory);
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
                    TaskCompletionSource<SoftwareOverview>? pending = null;
                    Task? activeRemoval = null;
                    SoftwareOverview? pendingResult = null;
                    try
                    {
                        var actualDiscovery = (Func<string, IReadOnlyList<string>, string?, Task<SoftwareOverview>>)typeof(MainForm)
                            .GetMethod("DiscoverSoftwareOnSta", BindingFlags.Static | BindingFlags.NonPublic)!
                            .CreateDelegate(typeof(Func<string, IReadOnlyList<string>, string?, Task<SoftwareOverview>>));
                        form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false, softwareReviewCandidate: true)
                        {
                            ShowInTaskbar = false,
                            SoftwareDiscoveryRunner = (selection, extras, owner) => pending?.Task ?? actualDiscovery(selection, extras, owner),
                            ScanRunner = (path, progress, token, live) =>
                            {
                                Interlocked.Increment(ref scans);
                                return new DiskScanner(1).Scan(path, progress, token, live);
                            }
                        };
                        form.Show(host);
                        await Finish(Call(form, "DiscoverSoftware", executable, new[] { data, missing, overlap }));
                        Check(Overview().Locations.Single(location => location.Path == missing) is
                            { CanScan: false, Kind: SoftwareLocationKind.Candidate } &&
                            Overview().Locations.Single(location => location.Path == overlap) is
                            { CanScan: false, Kind: SoftwareLocationKind.Candidate } && scans == 0,
                            "RealDiscoveryPreparesEligibleMissingAndOverlappingSupplementLocations");
                        await Finish(Call(form, "AnalyzeSoftwareLocation", Location(app)));
                        var appScan = Field<ScanResult>(form, "scan");
                        Invoke(form, "ShowSoftwareOverview");
                        Select(data);
                        await Finish(Call(form, "AnalyzeSoftwareLocation", Location(data)));
                        var oldScan = Field<ScanResult>(form, "scan");
                        Invoke(form, "SetMode", 1);
                        Invoke(form, "SetMetric", SizeMetric.Allocated);
                        Field<TextBox>(form, "search").Text = "settings";
                        await Finish(Call(form, "UpdateViewAsync", false));
                        var oldDirectory = Field<DiskEntry>(form, "current");
                        int expectedScans = 2;
                        Invoke(form, "ShowSoftwareOverview");
                        Check(oldScan.Root.Path == data && oldScan.Root.Size == 8192 && oldScan.Root.FileCount == 1 &&
                            oldScan.Root.UnknownAllocationFiles == 0 && NumberCount() == 2 && scans == 2,
                            "SupplementAndAppHaveSeparateActualSingleRootSummaries");
                        long reviewGeneration = Field<SoftwareDataReviewSession>(form, "softwareReviewSession").Generation;
                        await Finish(Remove(Location(data)));
                        Check(!Overview().Locations.Any(location => location.Path == data) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { missing, overlap }) &&
                            File.Exists(payload) && new FileInfo(payload).Length == 8192 && PreviousWorkspace(),
                            "RemovingScannedSupplementOnlyDetachesAssociationAndPreservesActualFilesAndWorkspace");
                        Check(NumberCount() == 1 && Field<SoftwareDataReviewSession>(form, "softwareReviewSession").Generation > reviewGeneration &&
                            !Field<ActionButton>(Panel(), "reviewLocation").Enabled,
                            "RemovedCurrentRootNoLongerOwnsOverviewNumbersOrReviewContext");
                        Select(app);
                        Check(Stat("logicalCard").Value == SizeFormat.Bytes(appScan.Root.Size) &&
                            Stat("allocatedCard").Value == SizeFormat.Bytes(appScan.Root.AllocatedSize),
                            "UnremovedAutomaticRootKeepsItsOwnActualSummary");

                        await Finish(Call(form, "DiscoverSoftware", executable, new[] { data, missing, overlap }));
                        Select(data);
                        Check(Location(data).CanScan && NumberCount() == 1 && Stat("logicalCard").Value == "—" &&
                            Stat("logicalCard").Caption == "未扫描" && PreviousWorkspace(),
                            "ExplicitlyAddingRemovedLocationBackDoesNotResurrectOldSummaryOrScan");
                        Check(!Field<ActionButton>(Panel(), "reviewLocation").Enabled &&
                            Invoke(form, "CurrentSoftwareReviewContext") == null && PreviousWorkspace(),
                            "ReaddedUnscannedLocationCannotReviewRetainedOldFolderScan");
                        await Finish(Call(form, "AnalyzeSoftwareLocation", Location(data)));
                        var freshScan = Field<ScanResult>(form, "scan");
                        Check(!ReferenceEquals(freshScan, oldScan) && scans == 3 && freshScan.Root.Path == data &&
                            freshScan.Root.Size == 8192 && freshScan.Root.FileCount == 1,
                            "ReaddedLocationReceivesActualFreshScanOnlyOnExplicitRequest");
                        oldScan = freshScan;
                        oldDirectory = Field<DiskEntry>(form, "current");
                        expectedScans = 3;
                        Invoke(form, "ShowSoftwareOverview");
                        Select(data);
                        Check(Field<ActionButton>(Panel(), "reviewLocation").Enabled &&
                            Invoke(form, "CurrentSoftwareReviewContext") is SoftwareDataReviewContext context &&
                            ReferenceEquals(context.Scan, freshScan) && NumberCount() == 2 && PreviousWorkspace(),
                            "FreshlyScannedReaddedLocationCanReviewItsCurrentSummary");
                        pendingResult = Overview() with
                        {
                            Locations = Overview().Locations.Select(location => location.Path == data
                                ? location with { Kind = SoftwareLocationKind.Candidate, Status = SoftwareLocationStatus.NeedsConfirmation,
                                    Evidence = "Synthetic independent source remains a candidate", CanScan = false }
                                : location).ToArray()
                        };
                        pending = new TaskCompletionSource<SoftwareOverview>(TaskCreationOptions.RunContinuationsAsynchronously);
                        activeRemoval = Remove(Location(data));
                        pending.SetResult(pendingResult);
                        await Finish(activeRemoval);
                        pending = null;
                        Select(data);
                        Check(Location(data) is { CanScan: false, Kind: SoftwareLocationKind.Candidate } &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { missing, overlap }) &&
                            NumberCount() == 1 && Stat("logicalCard").Value == "—" &&
                            !Field<ActionButton>(Panel(), "reviewLocation").Enabled && Invoke(form, "CurrentSoftwareReviewContext") == null &&
                            Invoke(form, "CanRemoveSoftwareLocation", Location(data)) is false && PreviousWorkspace(),
                            "IndependentCandidateAtRemovedPathRemainsVisibleWithoutUserMembershipNumbersOrRemovalRights");
                        await Finish(Call(form, "DiscoverSoftware", executable, new[] { data, missing, overlap }));
                        Select(data);
                        Check(Location(data).CanScan && Field<List<string>>(form, "softwareUserLocations").Contains(data) &&
                            Stat("logicalCard").Caption == "未扫描" && PreviousWorkspace(),
                            "ExplicitReadditionAfterAutomaticCandidateDoesNotCreatePermanentExclusion");
                        await Finish(Remove(Location(missing)));
                        Check(!Overview().Locations.Any(location => location.Path == missing) && !Directory.Exists(missing) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { data, overlap }) && PreviousWorkspace(),
                            "UnavailableSupplementCandidateCanBeRemovedWithoutScanning");
                        await Finish(Remove(Location(overlap)));
                        Check(!Overview().Locations.Any(location => location.Path == overlap) && Directory.Exists(overlap) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { data }) && PreviousWorkspace(),
                            "OverlappingSupplementCandidateCanBeRemovedWithoutDeletingDirectory");
                        await Finish(Call(form, "DiscoverSoftware", executable, new[] { data, app }));
                        SoftwareOverview beforeRootRemoval = Overview();
                        await Finish(Remove(Location(app)));
                        Check(ReferenceEquals(Overview(), beforeRootRemoval) && Location(app).Kind == SoftwareLocationKind.EntryDirectory &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { data, app }) &&
                            File.Exists(executable) && PreviousWorkspace(),
                            "AutomaticRootCannotBeRemovedEvenWhenAlsoPresentInExplicitPathList");

                        await Finish(Call(form, "DiscoverSoftware", executable, capacityLocations));
                        Check(Field<List<string>>(form, "softwareUserLocations").Count == 16 &&
                            Overview().Locations.Count(location => location.Kind == SoftwareLocationKind.UserAdded) == 16 && PreviousWorkspace(),
                            "SixteenExplicitSupplementLocationsArePresentWithoutAutomaticScanning");
                        string removed = capacityLocations[7];
                        await Finish(Remove(Location(removed)));
                        Check(Field<List<string>>(form, "softwareUserLocations").Count == 15 &&
                            !Overview().Locations.Any(location => location.Path == removed) && Directory.Exists(removed) && PreviousWorkspace(),
                            "RemovingOneSupplementReleasesOneAssociationSlot");
                        string[] replenished = Field<List<string>>(form, "softwareUserLocations").Append(replacement).ToArray();
                        await Finish(Call(form, "DiscoverSoftware", executable, replenished));
                        Check(Field<List<string>>(form, "softwareUserLocations").Count == 16 && Location(replacement).CanScan &&
                            !Overview().Locations.Any(location => location.Path == removed) && PreviousWorkspace(),
                            "NewExplicitLocationCanUseReleasedSixteenthSlot");

                        string[] beforePending = Field<List<string>>(form, "softwareUserLocations").ToArray();
                        SoftwareOverview beforePendingOverview = Overview();
                        Task<SoftwareOverview> preparedResult = actualDiscovery(executable,
                            beforePending.Where(path => path != replacement).ToArray(), null);
                        await Finish(preparedResult);
                        pendingResult = await preparedResult;
                        pending = new TaskCompletionSource<SoftwareOverview>(TaskCreationOptions.RunContinuationsAsynchronously);
                        activeRemoval = Remove(Location(replacement));
                        Check(Field<bool>(form, "discoveringSoftware") && !activeRemoval.IsCompleted &&
                            ReferenceEquals(Overview(), beforePendingOverview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(beforePending) && PreviousWorkspace(),
                            "PendingRemovalDoesNotCommitAssociationBeforeRediscoveryCompletes");
                        Invoke(form, "ShowScanWorkspace");
                        pending.SetResult(pendingResult);
                        await Finish(activeRemoval);
                        pending = null;
                        Check(!form.IsSoftwareOverviewVisible && ReferenceEquals(Overview(), beforePendingOverview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(beforePending) && PreviousWorkspace(false),
                            "ReturningToFolderDiscardsLateRemovalWithoutCommittingFilteredList");
                        Invoke(form, "ShowSoftwareOverview");
                        await Finish(Remove(Location(replacement)));
                        Check(Field<List<string>>(form, "softwareUserLocations").Count == 15 &&
                            !Overview().Locations.Any(location => location.Path == replacement) && Directory.Exists(replacement) &&
                            !Field<bool>(form, "discoveringSoftware") && PreviousWorkspace(),
                            "RemovalCanRetryAfterDiscardedCompletionAndAllSourcesFinish");

                        bool PreviousWorkspace(bool inOverview = true) => scans == expectedScans && form.IsSoftwareOverviewVisible == inOverview &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), oldScan) &&
                            ReferenceEquals(Field<DiskEntry>(form, "current"), oldDirectory) && Field<int>(form, "mode") == 1 &&
                            Field<TextBox>(form, "search").Text == "settings" && Field<SizeMetric>(form, "metric") == SizeMetric.Allocated &&
                            Field<TextBox>(form, "pathBox").Text == data &&
                            Field<NavigationPanel>(form, "navigation").WorkspaceEnabled != inOverview &&
                            Field<CancellationTokenSource?>(form, "scanCancellation") == null;
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally
                    {
                        form?.Close();
                        if (pending != null && pendingResult != null) pending.TrySetResult(pendingResult);
                        if (activeRemoval is { IsCompleted: false })
                        {
                            try { await Finish(activeRemoval); }
                            catch (Exception error) { failure ??= "Cleanup_" + Code(error); }
                        }
                        host.Close();
                    }

                    SoftwareOverview Overview() => Field<SoftwareOverview>(form!, "selectedSoftware");
                    SoftwareOverviewPanel Panel() => Field<SoftwareOverviewPanel>(form!, "softwarePanel");
                    SoftwareLocation Location(string path) => Overview().Locations.Single(location => location.Path == path);
                    Task Remove(SoftwareLocation location) => Call(form!, "RemoveSoftwareLocation", location);
                    void Select(string path) => typeof(SoftwareOverviewPanel).GetMethod("SelectLocation", Hidden)!.Invoke(Panel(), [Location(path)]);
                    StatCard Stat(string name) => Field<StatCard>(Panel(), name);
                    int NumberCount() => ((System.Collections.IDictionary)typeof(SoftwareOverviewPanel).GetField("numbers", Hidden)!.GetValue(Panel())!).Count;
                    void Check(bool condition, string code)
                    {
                        checks++;
                        if (!condition) throw new Failure(code);
                    }
                };
                Application.Run(host);
            }
            catch (Exception error) { failure = Code(error); }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(60));
        if (!finished) failure = "WorkerDeadline";
        if (finished)
        {
            string absolute = Path.GetFullPath(fixture);
            if (absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(absolute).StartsWith("AsukaLens-location-removal-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL software location removal code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS software location removal checks={checks}; dpi96={dpi96}; real_discovery=True; controlled_completion=True; fixture_clean=True");
        return 0;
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
    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

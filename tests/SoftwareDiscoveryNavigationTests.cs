using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareDiscoveryNavigationTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-discovery-navigation-" + Guid.NewGuid().ToString("N"));
        string oldApp = Path.Combine(fixture, "old-app"), oldData = Path.Combine(fixture, "old-data");
        string newApp = Path.Combine(fixture, "new-app"), newData = Path.Combine(fixture, "new-data");
        foreach (string directory in new[] { oldApp, oldData, newApp, newData }) Directory.CreateDirectory(directory);
        string oldExe = Path.Combine(oldApp, "AsukaLensOldFixture.exe");
        string newExe = Path.Combine(newApp, "AsukaLensNewFixture.exe");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), oldExe);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), newExe);
        File.WriteAllBytes(Path.Combine(oldApp, "sample.bin"), new byte[4096]);
        File.WriteAllBytes(Path.Combine(oldData, "sample.bin"), new byte[8192]);
        var oldLocation = Location(oldApp, SoftwareLocationKind.EntryDirectory);
        var oldOverview = new SoftwareOverview("Old fixture", oldExe, [oldLocation, Location(oldData, SoftwareLocationKind.UserAdded)]);
        var newOverview = new SoftwareOverview("New fixture", newExe,
            [Location(newApp, SoftwareLocationKind.EntryDirectory), Location(newData, SoftwareLocationKind.UserAdded)]);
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
                using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1) };
                host.Shown += async (_, _) =>
                {
                    var pending = new List<Pending>();
                    Task? activeDiscovery = null;
                    try
                    {
                        int calls = 0;
                        form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false,
                            softwareReviewCandidate: true)
                        {
                            ShowInTaskbar = false,
                            SoftwareDiscoveryRunner = (selection, locations) =>
                            {
                                calls++;
                                if (calls == 1) return Task.FromResult(oldOverview);
                                var request = new Pending(selection, locations.ToArray());
                                pending.Add(request);
                                return request.Completion.Task;
                            }
                        };
                        form.Show(host);
                        await Call(form, "DiscoverSoftware", oldExe, new[] { oldData });
                        await Call(form, "AnalyzeSoftwareLocation", oldLocation);
                        var scan = Field<ScanResult>(form, "scan");
                        Invoke(form, "SetMode", 1);
                        Field<TextBox>(form, "search").Text = "sample";
                        await Call(form, "UpdateViewAsync", false);
                        var directory = Field<DiskEntry>(form, "current");
                        Invoke(form, "ShowSoftwareOverview");
                        var panel = Field<SoftwareOverviewPanel>(form, "softwarePanel");
                        var back = Field<ActionButton>(panel, "backToFolder");
                        var review = Field<ActionButton>(panel, "reviewLocation");
                        Check(scan.Root.Path == oldApp && scan.Root.FileCount == 2 && form.IsSoftwareOverviewVisible &&
                            back.Visible && back.Enabled && review.Enabled,
                            "ExistingScannedOverviewAllowsReturnAndReview");

                        Task delayed = Call(form, "DiscoverSoftware", newExe, new[] { newData });
                        activeDiscovery = delayed;
                        Check(pending.Count == 1 && Field<bool>(form, "discoveringSoftware") && !review.Enabled,
                            "DiscoveryWaitsForControlledCompletionWithoutReview");
                        back.PerformClick();
                        Check(!form.IsSoftwareOverviewVisible && ReferenceEquals(Field<ScanResult>(form, "scan"), scan),
                            "BackButtonReturnsToExistingWorkspaceDuringDiscovery");
                        pending[0].Completion.SetResult(newOverview);
                        await Finish(delayed);
                        Check(!form.IsSoftwareOverviewVisible && ReferenceEquals(Field<ScanResult>(form, "scan"), scan) &&
                            ReferenceEquals(Field<DiskEntry>(form, "current"), directory) && Field<int>(form, "mode") == 1 &&
                            Field<TextBox>(form, "search").Text == "sample" &&
                            ReferenceEquals(Field<SoftwareOverview>(form, "selectedSoftware"), oldOverview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { oldData }),
                            "LateDiscoveryDoesNotOverrideReturnedWorkspaceOrSoftware");
                        Check(!Field<bool>(form, "discoveringSoftware") &&
                            Field<ActionButton>(form, "chooseSoftware").Enabled && !review.Enabled,
                            "DiscardedDiscoveryReleasesBusyStateAndKeepsReviewUnavailableOffOverview");
                        Invoke(form, "ShowSoftwareOverview");
                        Check(review.Enabled && ReferenceEquals(Field<SoftwareOverview>(form, "selectedSoftware"), oldOverview),
                            "ReturningToOldOverviewStillReviewsCurrentScannedRoot");

                        Task publish = Call(form, "DiscoverSoftware", newExe, new[] { newData });
                        activeDiscovery = publish;
                        Check(pending.Count == 2 && !review.Enabled && Field<bool>(form, "discoveringSoftware"),
                            "NextDiscoveryCanStartAfterDiscardedCompletion");
                        await Call(form, "DiscoverSoftware", oldExe, new[] { oldData });
                        Check(pending.Count == 2 && pending[1].Selection == newExe &&
                            pending[1].Locations.SequenceEqual(new[] { newData }),
                            "ConcurrentRequestDoesNotStartAnotherSourceOrReplaceInputs");
                        pending[1].Completion.SetResult(newOverview);
                        await Finish(publish);
                        Check(form.IsSoftwareOverviewVisible &&
                            ReferenceEquals(Field<SoftwareOverview>(form, "selectedSoftware"), newOverview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { newData }) &&
                            !Field<bool>(form, "discoveringSoftware") && !review.Enabled &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), scan),
                            "UninterruptedDiscoveryPublishesNewOverviewWithoutInventingScannedTree");

                        Task staleFailure = Call(form, "DiscoverSoftware", oldExe, new[] { oldData });
                        activeDiscovery = staleFailure;
                        Check(pending.Count == 3 && back.Enabled, "ExpectedFailureSourceCanRemainPendingWhileBackIsAvailable");
                        back.PerformClick();
                        pending[2].Completion.SetException(new IOException("Synthetic delayed discovery failure"));
                        await Finish(staleFailure);
                        Check(!form.IsSoftwareOverviewVisible &&
                            ReferenceEquals(Field<SoftwareOverview>(form, "selectedSoftware"), newOverview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { newData }) &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), scan) &&
                            ReferenceEquals(Field<DiskEntry>(form, "current"), directory) && Field<int>(form, "mode") == 1 &&
                            Field<TextBox>(form, "search").Text == "sample" && !Field<bool>(form, "discoveringSoftware"),
                            "LateExpectedFailureFinishesWithoutModalOrOverridingReturnedState");

                        Task retry = Call(form, "DiscoverSoftware", oldExe, new[] { oldData });
                        activeDiscovery = retry;
                        Check(pending.Count == 4, "NewRequestCanRetryAfterDiscardedExpectedFailure");
                        pending[3].Completion.SetResult(oldOverview);
                        await Finish(retry);
                        Check(form.IsSoftwareOverviewVisible &&
                            ReferenceEquals(Field<SoftwareOverview>(form, "selectedSoftware"), oldOverview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { oldData }) && review.Enabled,
                            "SuccessfulRetryRestoresOverviewAndCurrentRootReviewEligibility");

                        Task closing = Call(form, "DiscoverSoftware", newExe, new[] { newData });
                        activeDiscovery = closing;
                        Check(pending.Count == 5 && Field<bool>(form, "discoveringSoftware"),
                            "CloseCaseHasAnActualPendingSource");
                        form.Close();
                        Check(form.IsDisposed, "MainFormClosesBeforePendingSourceCompletes");
                        pending[4].Completion.SetResult(newOverview);
                        await Finish(closing);
                        Check(ReferenceEquals(Field<SoftwareOverview>(form, "selectedSoftware"), oldOverview) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { oldData }) &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), scan) &&
                            !Field<bool>(form, "discoveringSoftware") && pending.All(request => request.Completion.Task.IsCompleted),
                            "CompletionAfterCloseCannotPublishAndAllSourcesFinish");
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally
                    {
                        form?.Close();
                        foreach (Pending request in pending) request.Completion.TrySetResult(oldOverview);
                        if (activeDiscovery is { IsCompleted: false })
                        {
                            try { await Finish(activeDiscovery); }
                            catch (Exception error) { failure ??= "Cleanup_" + Code(error); }
                        }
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
                Path.GetFileName(absolute).StartsWith("AsukaLens-discovery-navigation-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL software discovery navigation code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS software discovery navigation checks={checks}; dpi96={dpi96}; controlled_completion=True; fixture_clean=True");
        return 0;

        void Check(bool condition, string code)
        {
            checks++;
            if (!condition) throw new Failure(code);
        }
    }

    private sealed class Pending(string selection, string[] locations)
    {
        internal readonly string Selection = selection;
        internal readonly string[] Locations = locations;
        internal readonly TaskCompletionSource<SoftwareOverview> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private static SoftwareLocation Location(string path, SoftwareLocationKind kind) => new(path, "Fixture location", kind,
        kind == SoftwareLocationKind.UserAdded ? SoftwareLocationStatus.UserProvided : SoftwareLocationStatus.Verified,
        "Synthetic fixture location", true);
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Hidden)!.GetValue(owner)!;
    private static object? Invoke(MainForm form, string name, params object?[] arguments) =>
        typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
    private static Task Call(MainForm form, string name, params object?[] arguments) => (Task)Invoke(form, name, arguments)!;
    private static async Task Finish(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8))) != task) throw new Failure("DiscoveryTaskDeadline");
        await task;
    }
    private static string Code(Exception error) => error is Failure failed ? failed.Code :
        "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner } ? inner.GetType().Name : error.GetType().Name);
    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

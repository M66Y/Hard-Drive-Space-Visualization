using System.Reflection;
using System.Runtime.InteropServices;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareReselectionTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-software-reselection-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(fixture, "app"), data = Path.Combine(fixture, "data"), links = Path.Combine(fixture, "links");
        string otherData = Path.Combine(fixture, "other-data");
        foreach (string directory in new[] { app, data, links, otherData }) Directory.CreateDirectory(directory);
        string executable = Path.Combine(app, "AsukaLensReselectionFixture.exe");
        string otherExecutable = Path.Combine(app, "AsukaLensOtherFixture.exe");
        string shortcut = Path.Combine(links, "AsukaLensReselectionFixture.lnk");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), otherExecutable);
        File.WriteAllBytes(Path.Combine(data, "settings.bin"), new byte[12288]);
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
                CreateShortcut(shortcut, executable);
                form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false, softwareReviewCandidate: true)
                {
                    ShowInTaskbar = false,
                    ScanRunner = (path, progress, token, live) =>
                    {
                        Interlocked.Increment(ref scans);
                        return new DiskScanner(1).Scan(path, progress, token, live);
                    }
                };
                form.Shown += async (_, _) =>
                {
                    try
                    {
                        await Finish(Call(form, "DiscoverSoftware", executable, new[] { data }));
                        Check(Overview().ExecutablePath == executable &&
                            Overview().Locations.Count(location => location.CanScan) == 2 &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { data }) && scans == 0,
                            "RealDiscoveryPreparesExplicitSupplementWithoutScanning");
                        string productName = Overview().DisplayName;
                        await Finish(Call(form, "AnalyzeSoftwareLocation", Overview().Locations.Single(location => location.Path == app)));
                        var appScan = Field<ScanResult>(form, "scan");
                        Invoke(form, "ShowSoftwareOverview");
                        Select(data);
                        await Finish(Call(form, "AnalyzeSoftwareLocation", Overview().Locations.Single(location => location.Path == data)));
                        var oldScan = Field<ScanResult>(form, "scan");
                        Invoke(form, "SetMode", 1);
                        Invoke(form, "SetMetric", SizeMetric.Allocated);
                        Field<TextBox>(form, "search").Text = "settings";
                        await Finish(Call(form, "UpdateViewAsync", false));
                        var oldDirectory = Field<DiskEntry>(form, "current");
                        Invoke(form, "ShowSoftwareOverview");
                        Check(oldScan.Root.Path == data && oldScan.Root.Size == 12288 && oldScan.Root.FileCount == 1 && scans == 2,
                            "SupplementHasActualSingleRootScan");
                        await Finish(Reselect(executable));
                        Check(Overview().Locations.Any(location => location.Path == data && location.CanScan) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { data }) &&
                            PreviousWorkspace(),
                            "SelectingSameExecutableRetainsExplicitSupplementAndExistingScan");
                        Check(NumberCount() == 2 && CardsMatch(oldScan), "SameExecutableKeepsSupplementSummaryAndSelection");
                        Select(app);
                        Check(CardsMatch(appScan) && appScan.Root.FileCount == 2 &&
                            appScan.Root.Size == new FileInfo(executable).Length + new FileInfo(otherExecutable).Length,
                            "SameExecutableKeepsSeparateRealAppSummary");
                        Select(data);
                        await Finish(Reselect(shortcut));
                        Check(Overview().ExecutablePath == executable &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { data }) &&
                            Overview().Locations.Any(location => location.Path == data && location.CanScan) &&
                            NumberCount() == 2 && CardsMatch(oldScan) && PreviousWorkspace(),
                            "ActualShortcutResolvesSameExecutableAndRetainsSupplementNumbers");

                        File.Delete(Path.Combine(data, "settings.bin"));
                        Directory.Delete(data);
                        await Finish(Reselect(executable));
                        Select(data);
                        Check(Panel().SelectedLocation is { CanScan: false, Kind: SoftwareLocationKind.Candidate } &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { data }),
                            "ReselectionRechecksRemovedSupplementEligibility");
                        Check(Stat("logicalCard").Value == "—" && Stat("allocatedCard").Value == "—" &&
                            Stat("logicalCard").Caption == "未纳入扫描" && NumberCount() == 1 && PreviousWorkspace(),
                            "IneligibleSupplementDoesNotExposeOldNumericSummary");
                        Directory.CreateDirectory(data);
                        File.WriteAllBytes(Path.Combine(data, "settings.bin"), new byte[16384]);
                        await Finish(Reselect(shortcut));
                        Select(data);
                        Check(Panel().SelectedLocation?.CanScan == true && Stat("logicalCard").Value == "—" &&
                            Stat("logicalCard").Caption == "未扫描" && NumberCount() == 1 && PreviousWorkspace(),
                            "RecreatedSupplementNeedsFreshScanInsteadOfResurrectingNumbers");

                        await Finish(Reselect(otherExecutable));
                        Check(Overview().ExecutablePath == otherExecutable && Overview().DisplayName == productName &&
                            Overview().Locations.Count(location => location.CanScan) == 1 &&
                            !Overview().Locations.Any(location => location.Path == data) &&
                            Field<List<string>>(form, "softwareUserLocations").Count == 0 && NumberCount() == 0 &&
                            Stat("logicalCard").Caption == "未扫描" && PreviousWorkspace(),
                            "DifferentExecutableInSameDirectoryAndProductDoesNotInheritSupplementOrNumbers");
                        await Finish(Call(form, "DiscoverSoftware", otherExecutable, new[] { otherData }));
                        Check(Overview().Locations.Any(location => location.Path == otherData && location.CanScan) &&
                            Field<List<string>>(form, "softwareUserLocations").SequenceEqual(new[] { otherData }) && PreviousWorkspace(),
                            "SecondExecutableCanHaveItsOwnExplicitSupplement");
                        await Finish(Reselect(executable));
                        Check(Overview().ExecutablePath == executable && Field<List<string>>(form, "softwareUserLocations").Count == 0 &&
                            !Overview().Locations.Any(location => location.Path == data || location.Path == otherData) &&
                            NumberCount() == 0 && PreviousWorkspace(),
                            "SwitchingBackDoesNotResurrectEitherExecutablePreviousExtras");

                        await Finish(Call(form, "DiscoverSoftware", executable, new[] { data }));
                        Check(Overview().Locations.Any(location => location.Path == data && location.CanScan) &&
                            NumberCount() == 0 && PreviousWorkspace(), "ExplicitSupplementCanBeAddedAgainWithoutAutomaticScan");
                        CreateShortcut(shortcut, otherExecutable);
                        await Finish(Reselect(shortcut));
                        Check(Overview().ExecutablePath == otherExecutable &&
                            Field<List<string>>(form, "softwareUserLocations").Count == 0 &&
                            !Overview().Locations.Any(location => location.Path == data) && NumberCount() == 0 && PreviousWorkspace(),
                            "RetargetedSameShortcutUsesResolvedExecutableIdentityWithoutOldSupplement");

                        bool PreviousWorkspace() => scans == 2 && form.IsSoftwareOverviewVisible &&
                            ReferenceEquals(Field<ScanResult>(form, "scan"), oldScan) &&
                            ReferenceEquals(Field<DiskEntry>(form, "current"), oldDirectory) && Field<int>(form, "mode") == 1 &&
                            Field<TextBox>(form, "search").Text == "settings" && Field<SizeMetric>(form, "metric") == SizeMetric.Allocated &&
                            Field<TextBox>(form, "pathBox").Text == data &&
                            !Field<NavigationPanel>(form, "navigation").WorkspaceEnabled &&
                            Field<CancellationTokenSource?>(form, "scanCancellation") == null;
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally { form.Close(); }

                    SoftwareOverview Overview() => Field<SoftwareOverview>(form, "selectedSoftware");
                    SoftwareOverviewPanel Panel() => Field<SoftwareOverviewPanel>(form, "softwarePanel");
                    StatCard Stat(string name) => Field<StatCard>(Panel(), name);
                    int NumberCount() => ((System.Collections.IDictionary)typeof(SoftwareOverviewPanel)
                        .GetField("numbers", Hidden)!.GetValue(Panel())!).Count;
                    bool CardsMatch(ScanResult result) => Stat("logicalCard").Value == SizeFormat.Bytes(result.Root.Size) &&
                        Stat("allocatedCard").Value == SizeFormat.Bytes(result.Root.AllocatedSize);
                    void Select(string path) => typeof(SoftwareOverviewPanel).GetMethod("SelectLocation", Hidden)!.Invoke(Panel(),
                        [Overview().Locations.Single(location => location.Path == path)]);
                    Task Reselect(string path) => Call(form, "SelectSoftwareEntry", path);
                    void Check(bool condition, string code)
                    {
                        checks++;
                        if (!condition) throw new Failure(code);
                    }
                };
                Application.Run(form);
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
                Path.GetFileName(absolute).StartsWith("AsukaLens-software-reselection-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL software reselection code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS software reselection checks={checks}; dpi96={dpi96}; real_discovery=True; fixture_clean=True");
        return 0;
    }

    private static void CreateShortcut(string path, string executable)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new Failure("ShortcutShellUnavailable");
        object shell = Activator.CreateInstance(type)!;
        object? shortcut = null;
        try
        {
            shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [path])!;
            shortcut.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [executable]);
            shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, []);
        }
        finally
        {
            if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
            if (Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Hidden)!.GetValue(owner)!;
    private static object? Invoke(MainForm form, string name, params object?[] arguments) =>
        typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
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

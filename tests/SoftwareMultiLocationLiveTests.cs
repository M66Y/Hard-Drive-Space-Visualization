using System.Reflection;
using System.Runtime.InteropServices;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

// Real discovery, shortcut resolution and single-root scans of self-owned data.
internal static class SoftwareMultiLocationLiveTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr reserved);

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-software-multi-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(fixture, "app"), data = Path.Combine(fixture, "data"), links = Path.Combine(fixture, "links");
        string executable = Path.Combine(app, "AsukaLensMultiFixture.exe");
        string payload = Path.Combine(app, "shared.bin"), alias = Path.Combine(app, "shared-alias.bin");
        string crossRootAlias = Path.Combine(data, "shared.bin"), userData = Path.Combine(data, "settings.bin");
        string shortcutPath = Path.Combine(links, "AsukaLensMultiFixture.lnk");
        string addedFile = Path.Combine(app, "new.bin");
        int checks = 0;
        string? failure = null;
        bool finished = true;
        try
        {
            foreach (string directory in new[] { app, data, links }) Directory.CreateDirectory(directory);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
            File.WriteAllBytes(payload, new byte[8192]);
            File.WriteAllBytes(userData, new byte[12288]);
            Require(CreateHardLinkW(alias, payload, IntPtr.Zero) && CreateHardLinkW(crossRootAlias, payload, IntPtr.Zero),
                "HardLinkFixtureCreation");
            long exeBytes = new FileInfo(executable).Length;
            long exeAllocation = Allocation(executable), sharedAllocation = Allocation(payload), dataAllocation = Allocation(userData);
            var worker = new Thread(() =>
            {
                MainForm? form = null;
                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    Application.SetHighDpiMode(dpi96 ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    CreateShortcut(shortcutPath, executable);
                    form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false) { ShowInTaskbar = false };
                    form.Shown += async (_, _) =>
                    {
                        try
                        {
                            await Discover(executable, []);
                            Check(form.IsSoftwareOverviewVisible && Field<ScanResult?>("scan") == null,
                                "ExecutableDiscoveryDoesNotScan");
                            Check(Overview().Locations.Count(location => location.CanScan) == 1 &&
                                Overview().Locations.Single(location => location.CanScan).Path == app,
                                "ExecutableDiscoveryUsesDedicatedAppRoot");
                            await Click(app);
                            var firstApp = Result(app);
                            Check(firstApp.Root.FileCount == 3 && firstApp.Root.Size == exeBytes + 16384,
                                "AppLogicalSizeCountsBothHardLinkPaths");
                            Check(firstApp.Root.AllocatedSize == exeAllocation + sharedAllocation &&
                                firstApp.Root.UnknownAllocationFiles == 0, "AppAllocationDeduplicatesWithinRoot");
                            Check(Entry(firstApp, payload).Storage!.Identity == Entry(firstApp, alias).Storage!.Identity &&
                                Entry(firstApp, payload).Storage!.LinkCount == 3, "RealHardLinkIdentityAndCount");
                            Invoke("ShowSoftwareOverview");
                            Check(CardsMatch(firstApp), "FirstAppSummaryMatchesRealResult");

                            await Discover(shortcutPath, [data]);
                            Check(Overview().ExecutablePath == executable && Overview().Locations.Count(location => location.CanScan) == 2 &&
                                ReferenceEquals(Field<ScanResult>("scan"), firstApp), "ShortcutAddsLocationWithoutScanning");
                            Select(app);
                            Check(CardsMatch(firstApp), "SameExecutableShortcutPreservesPriorSummary");
                            Select(data);
                            Check(Stat("logicalCard").Caption == "未扫描" && Stat("allocatedCard").Caption == "未扫描",
                                "NewDataLocationRemainsUnscanned");

                            Invoke("ShowScanWorkspace");
                            File.WriteAllBytes(addedFile, new byte[20480]);
                            await Scan(app);
                            var refreshedApp = Result(app);
                            Check(refreshedApp.Root.FileCount == 4 && refreshedApp.Root.Size == firstApp.Root.Size + 20480,
                                "OrdinaryRefreshAfterRediscoveryReadsNewFile");
                            Invoke("ShowSoftwareOverview");
                            Select(app);
                            Check(CardsMatch(refreshedApp), "RediscoveredAppRefreshUpdatesOverviewSummary");

                            await Click(data);
                            var firstData = Result(data);
                            Check(firstData.Root.FileCount == 2 && firstData.Root.Size == 20480 &&
                                firstData.Root.AllocatedSize == sharedAllocation + dataAllocation &&
                                firstData.Root.UnknownAllocationFiles == 0, "DataAllocationCountsCrossRootObjectIndependently");
                            Check(Entry(firstData, crossRootAlias).Storage!.Identity == Entry(firstApp, payload).Storage!.Identity,
                                "BothRootsReferToSameRealObject");
                            Invoke("ShowSoftwareOverview");
                            Select(data);
                            Check(CardsMatch(firstData), "DataSummaryMatchesOnlyDataRoot");
                            Select(app);
                            Check(CardsMatch(refreshedApp), "DataScanDoesNotReplaceAppSummary");
                            Check(((System.Collections.IDictionary)typeof(SoftwareOverviewPanel)
                                .GetField("numbers", Hidden)!.GetValue(Panel())!).Count == 2,
                                "OverviewRetainsTwoSeparateNumericSummaries");

                            File.WriteAllBytes(crossRootAlias, new byte[16384]);
                            Invoke("ShowScanWorkspace");
                            await Scan(data);
                            var refreshedData = Result(data);
                            Check(refreshedData.Root.Size == 28672, "RefreshingDataSeesWriteThroughSharedObject");
                            Invoke("ShowSoftwareOverview");
                            Select(data);
                            Check(CardsMatch(refreshedData), "DataRefreshUpdatesOnlyDataSummary");
                            Select(app);
                            Check(CardsMatch(refreshedApp) && Stat("logicalCard").Caption.StartsWith("上次扫描", StringComparison.Ordinal),
                                "UnrescannedAppRemainsExplicitPriorSummary");
                            await Click(app);
                            var finalApp = Result(app);
                            Check(finalApp.Root.Size == exeBytes + 32768 + 20480 && finalApp.Root.FileCount == 4,
                                "AppRescanUpdatesBothLogicalAliases");
                            Check(finalApp.Root.AllocatedSize == exeAllocation + Allocation(payload) + Allocation(addedFile),
                                "AppRescanStillDeduplicatesActualAllocation");
                            Invoke("ShowSoftwareOverview");
                            Check(CardsMatch(finalApp), "FinalAppSummaryMatchesLatestSingleRootResult");
                        }
                        catch (Exception error) { failure = Code(error); }
                        finally { form.Close(); }
                    };
                    Application.Run(form);

                    T Field<T>(string name) => (T)typeof(MainForm).GetField(name, Hidden)!.GetValue(form)!;
                    object? Invoke(string name, params object?[] arguments) => typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
                    SoftwareOverview Overview() => Field<SoftwareOverview>("selectedSoftware");
                    SoftwareOverviewPanel Panel() => Field<SoftwareOverviewPanel>("softwarePanel");
                    StatCard Stat(string name) => (StatCard)typeof(SoftwareOverviewPanel).GetField(name, Hidden)!.GetValue(Panel())!;
                    Task Discover(string path, string[] extra) => (Task)Invoke("DiscoverSoftware", path, extra)!;
                    Task Scan(string path) => (Task)Invoke("ScanFolder", path)!;
                    void Select(string path) => typeof(SoftwareOverviewPanel).GetMethod("SelectLocation", Hidden)!.Invoke(Panel(),
                        [Overview().Locations.Single(location => location.Path == path && location.CanScan)]);
                    ScanResult Result(string path)
                    {
                        var result = Field<ScanResult>("scan");
                        Require(result.Root.Path == path && result.Skipped == 0 && !result.Root.Incomplete, "UnexpectedScanRootOrPartialResult");
                        return result;
                    }
                    bool CardsMatch(ScanResult result) => Stat("logicalCard").Value == SizeFormat.Bytes(result.Root.Size) &&
                        Stat("allocatedCard").Value == SizeFormat.Bytes(result.Root.AllocatedSize);
                    async Task Click(string path)
                    {
                        ScanResult? previous = Field<ScanResult?>("scan");
                        var tile = ((List<SoftwareLocationTile>)typeof(SoftwareOverviewPanel).GetField("tileControls", Hidden)!
                            .GetValue(Panel())!).Single(item => item.LocationPath == path);
                        typeof(SoftwareLocationTile).GetMethod("OnClick", Hidden)!.Invoke(tile, [EventArgs.Empty]);
                        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                        while (Field<CancellationTokenSource?>("scanCancellation") != null ||
                            ReferenceEquals(previous, Field<ScanResult?>("scan")))
                        {
                            Require(DateTime.UtcNow < deadline, "LocationClickDeadline");
                            await Task.Delay(20);
                        }
                    }
                    void Check(bool condition, string code)
                    {
                        checks++;
                        Require(condition, code);
                    }
                }
                catch (Exception error) { failure = Code(error); }
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            finished = worker.Join(TimeSpan.FromSeconds(60));
            if (!finished) failure = "WorkerDeadline";
        }
        catch (Exception error) { failure = Code(error); }
        finally
        {
            if (finished && Directory.Exists(fixture))
            {
                string absolute = Path.GetFullPath(fixture);
                if (absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(absolute).StartsWith("AsukaLens-software-multi-", StringComparison.Ordinal) &&
                    !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                        .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                    Directory.Delete(absolute, true);
            }
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL software multi-location code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS software multi-location checks={checks}; dpi96={dpi96}; fixture_clean=True");
        return 0;
    }

    private static DiskEntry Entry(ScanResult result, string path) => result.Root.Descendants().Single(entry => entry.Path == path);

    private static long Allocation(string path)
    {
        Require(NativeStorage.TryRead(path, false, File.GetAttributes(path), out var info, out _), "FixtureAllocationRead");
        return info!.AllocatedBytes;
    }

    private static void CreateShortcut(string path, string executable)
    {
        Type type = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!;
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

    private static string Code(Exception error) => error is Failure failed ? failed.Code :
        "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner } ? inner.GetType().Name : error.GetType().Name);

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new Failure(code);
    }

    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

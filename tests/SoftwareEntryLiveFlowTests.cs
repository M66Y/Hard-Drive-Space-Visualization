using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

// Exercises the production discovery and scanner together using only a copy
// of this project's own executable in a disposable, self-created directory.
internal static class SoftwareEntryLiveFlowTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-software-live-" + Guid.NewGuid().ToString("N"));
        string executable = Path.Combine(fixture, "AsukaLensFlowFixture.exe");
        string data = Path.Combine(fixture, "sample.bin");
        Directory.CreateDirectory(fixture);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
        File.WriteAllBytes(data, new byte[4096]);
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
                form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false)
                {
                    ShowInTaskbar = false
                };
                form.Shown += async (_, _) =>
                {
                    try
                    {
                        await (Task)Invoke("DiscoverSoftware", executable, Array.Empty<string>())!;
                        var overview = Field<SoftwareOverview>("selectedSoftware");
                        var panel = Field<SoftwareOverviewPanel>("softwarePanel");
                        Check(form.IsSoftwareOverviewVisible && Field<ScanResult?>("scan") == null,
                            "DiscoveryShowsOverviewWithoutScanning");
                        Check(overview.ExecutablePath == executable && overview.Locations.Any(location =>
                            location.Path == fixture && location.CanScan), "ProductionDiscoveryIncludesSelectedEntryDirectory");
                        Check(Stat("logicalCard").Value == "—" && Stat("allocatedCard").Value == "—" &&
                            Stat("logicalCard").Caption == "未扫描" && Stat("allocatedCard").Caption == "未扫描",
                            "OverviewSizesRemainUnscannedBeforeClick");

                        var tile = ((List<SoftwareLocationTile>)typeof(SoftwareOverviewPanel)
                            .GetField("tileControls", Hidden)!.GetValue(panel)!)[0];
                        typeof(SoftwareLocationTile).GetMethod("OnClick", Hidden)!.Invoke(tile, [EventArgs.Empty]);
                        await Wait(() => Field<ScanResult?>("scan") != null &&
                            Field<CancellationTokenSource?>("scanCancellation") == null,
                            "ClickedLocationDidNotFinishRealScan");
                        var result = Field<ScanResult>("scan");
                        Check(!form.IsSoftwareOverviewVisible && result.Root.Path == fixture &&
                            result.Root.FileCount == 2 && result.Skipped == 0,
                            "ClickRunsRealSingleRootScanner");
                        Check(result.Root.Size == new FileInfo(executable).Length + 4096 &&
                            result.Root.UnknownAllocationFiles == 0, "RealScanReportsBothFilesAndKnownAllocation");
                        Check(Field<NavigationPanel>("navigation").WorkspaceEnabled,
                            "RealResultEnablesExistingWorkspace");

                        Invoke("ShowSoftwareOverview");
                        Check(form.IsSoftwareOverviewVisible && Stat("logicalCard").Value == SizeFormat.Bytes(result.Root.Size) &&
                            Stat("allocatedCard").Value == SizeFormat.Bytes(result.Root.AllocatedSize),
                            "ReturningToOverviewShowsOnlyScannedLocationNumbers");
                        StatCard Stat(string name) => (StatCard)typeof(SoftwareOverviewPanel).GetField(name, Hidden)!.GetValue(panel)!;
                    }
                    catch (Exception error)
                    {
                        failure = error is Failure failed ? failed.Code :
                            "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner }
                                ? inner.GetType().Name : error.GetType().Name);
                    }
                    finally { form.Close(); }
                };
                Application.Run(form);

                T Field<T>(string name) => (T)typeof(MainForm).GetField(name, Hidden)!.GetValue(form)!;
                object? Invoke(string name, params object?[] arguments) =>
                    typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
                void Check(bool condition, string code)
                {
                    checks++;
                    if (!condition) throw new Failure(code);
                }
                async Task Wait(Func<bool> ready, string code)
                {
                    DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                    while (!ready())
                    {
                        if (DateTime.UtcNow >= deadline) throw new Failure(code);
                        await Task.Delay(20);
                    }
                }
            }
            catch (Exception error) { failure = "Worker_" + error.GetType().Name; }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(45));
        if (!finished) failure = "WorkerDeadline";
        if (finished)
        {
            string absolute = Path.GetFullPath(fixture);
            if (absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(absolute).StartsWith("AsukaLens-software-live-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        if (failure != null)
        {
            Console.Error.WriteLine($"FAIL software live flow code={failure}; checks={checks}; dpi96={dpi96}; worker_finished={finished}");
            return 1;
        }
        Console.WriteLine($"PASS software live flow checks={checks}; dpi96={dpi96}; fixture_clean=True");
        return 0;
    }

    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

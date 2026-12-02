using System.Reflection;
using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareOverviewKeyboardTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run(bool dpi96)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-software-keyboard-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(fixture, "app");
        string[] extra = Enumerable.Range(1, 5).Select(index => Path.Combine(fixture, "data-" + index)).ToArray();
        string executable = Path.Combine(app, "AsukaLensKeyboardFixture.exe");
        Directory.CreateDirectory(app);
        foreach (string directory in extra)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, "sample.bin"), new byte[4096]);
        }
        File.Copy(Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe"), executable);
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
                form = new MainForm(null, compositionCandidate: true, showCandidateLabel: false) { ShowInTaskbar = false };
                form.Shown += async (_, _) =>
                {
                    try
                    {
                        await (Task)Invoke("DiscoverSoftware", executable, extra)!;
                        form.Size = form.MinimumSize;
                        form.PerformLayout();
                        var panel = Field<SoftwareOverviewPanel>("softwarePanel");
                        panel.PerformLayout();
                        var grid = PanelField<WallpaperGrid>("locations");
                        var enter = PanelField<ActionButton>("enterLocation");
                        var overview = Field<SoftwareOverview>("selectedSoftware");
                        Check(overview.Locations.Count(location => location.CanScan) == 6 && grid.RowCount == 6 &&
                            PanelField<List<SoftwareLocationTile>>("tileControls").Count == 4,
                            "SixRealLocationsExceedFourTileOverview");
                        Check(form.Size == form.MinimumSize && form.IsSoftwareOverviewVisible && Field<ScanResult?>("scan") == null,
                            "MinimumWindowOverviewStartsWithoutScan");

                        Check(TabTo(grid), "TabNavigationReachesLocationsList");
                        Check(grid.Focused && grid.CurrentCell?.RowIndex == 0, "ListReceivesKeyboardFocusAtFirstLocation");
                        for (int index = 1; index < 6; index++)
                        {
                            bool handled = (bool)typeof(DataGridView).GetMethod("ProcessDataGridViewKey", Hidden)!
                                .Invoke(grid, [new KeyEventArgs(Keys.Down)])!;
                            Check(handled && grid.CurrentCell?.RowIndex == index && panel.SelectedLocation?.Path == extra[index - 1],
                                "DownKeySelectsExpectedLocation_" + index);
                        }
                        Check(Field<ScanResult?>("scan") == null && Field<CancellationTokenSource?>("scanCancellation") == null &&
                            PanelField<StatCard>("logicalCard").Caption == "未扫描" &&
                            PanelField<StatCard>("allocatedCard").Caption == "未扫描",
                            "KeyboardSelectionOnlyUpdatesUnscannedDetails");
                        Check(grid.FirstDisplayedScrollingRowIndex <= 5 && grid.Rows[5].Displayed,
                            "SixthLocationScrollsIntoViewAtMinimumSize");
                        Check(TabTo(enter) && enter.Focused && enter.Enabled,
                            "TabNavigationReachesEnterActionForSixthLocation");
                        typeof(Button).GetMethod("OnKeyDown", Hidden)!.Invoke(enter, [new KeyEventArgs(Keys.Space)]);
                        typeof(Button).GetMethod("OnKeyUp", Hidden)!.Invoke(enter, [new KeyEventArgs(Keys.Space)]);
                        await Wait(() => Field<ScanResult?>("scan") != null &&
                            Field<CancellationTokenSource?>("scanCancellation") == null, "KeyboardEntryScanDeadline");
                        var result = Field<ScanResult>("scan");
                        Check(result.Root.Path == extra[4] && result.Root.FileCount == 1 && result.Root.Size == 4096 &&
                            result.Skipped == 0 && !form.IsSoftwareOverviewVisible,
                            "FocusedEnterActionScansOnlySixthRealRoot");
                        Invoke("ShowSoftwareOverview");
                        Check(panel.SelectedLocation?.Path == extra[4] &&
                            PanelField<StatCard>("logicalCard").Value == SizeFormat.Bytes(4096) &&
                            ((System.Collections.IDictionary)typeof(SoftwareOverviewPanel).GetField("numbers", Hidden)!.GetValue(panel)!).Count == 1,
                            "ReturnPreservesSixthSelectionAndOnlyItsSummary");

                        T PanelField<T>(string name) => (T)typeof(SoftwareOverviewPanel).GetField(name, Hidden)!.GetValue(panel)!;
                        bool TabTo(Control target)
                        {
                            for (int step = 0; step < 40; step++)
                            {
                                if (target.Focused) return true;
                                if (!form.SelectNextControl(DeepActive(form), true, true, true, true)) return false;
                            }
                            return target.Focused;
                        }
                    }
                    catch (Exception error) { failure = Code(error); }
                    finally { form.Close(); }
                };
                Application.Run(form);
                T Field<T>(string name) => (T)typeof(MainForm).GetField(name, Hidden)!.GetValue(form)!;
                object? Invoke(string name, params object?[] arguments) => typeof(MainForm).GetMethod(name, Hidden)!.Invoke(form, arguments);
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
            catch (Exception error) { failure = Code(error); }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        bool finished = worker.Join(TimeSpan.FromSeconds(45));
        if (!finished) failure = "WorkerDeadline";
        if (finished)
        {
            string absolute = Path.GetFullPath(fixture);
            if (absolute.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(absolute).StartsWith("AsukaLens-software-keyboard-", StringComparison.Ordinal) &&
                !Directory.EnumerateFileSystemEntries(absolute, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                Directory.Delete(absolute, true);
        }
        bool cleaned = !Directory.Exists(fixture);
        if (failure != null || !cleaned)
        {
            Console.Error.WriteLine($"FAIL software keyboard code={failure ?? "FixtureCleanup"}; checks={checks}; dpi96={dpi96}; worker_finished={finished}; fixture_clean={cleaned}");
            return 1;
        }
        Console.WriteLine($"PASS software keyboard checks={checks}; dpi96={dpi96}; fixture_clean=True");
        return 0;
    }

    private static Control? DeepActive(ContainerControl container)
    {
        Control? selected = container.ActiveControl;
        while (selected is ContainerControl nested && nested.ActiveControl != null) selected = nested.ActiveControl;
        return selected;
    }

    private static string Code(Exception error) => error is Failure failed ? failed.Code :
        "Unexpected_" + (error is TargetInvocationException { InnerException: { } inner } ? inner.GetType().Name : error.GetType().Name);

    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

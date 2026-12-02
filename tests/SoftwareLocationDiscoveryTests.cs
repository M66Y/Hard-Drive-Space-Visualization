using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;

internal static class SoftwareLocationDiscoveryTests
{
    public static int Run()
    {
        int passed = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            passed++;
        }

        try
        {
            const string exe = @"X:\DemoApps\DemoEditor\DemoEditor.exe";
            const string install = @"X:\DemoApps\DemoEditor";
            static bool Eligible(string path) =>
                !string.Equals(path, @"X:\", StringComparison.OrdinalIgnoreCase) &&
                !path.Contains("Blocked", StringComparison.OrdinalIgnoreCase);

            var overview = SoftwareLocationDiscovery.Build(exe,
                [new("Demo Editor", install, '"' + exe + "\",0"),
                 new("Unrelated", @"X:\Other", @"X:\Other\Other.exe")],
                [@"X:\DemoData\Editor", @"X:\DemoApps\DemoEditor\Cache", @"X:\Blocked", @"X:\"], Eligible);
            Check(overview.DisplayName == "Demo Editor" && overview.ExecutablePath == exe, "exact EXE icon identifies display name");
            Check(overview.Locations[0].Kind == SoftwareLocationKind.InstallDirectory && overview.Locations[0].CanScan &&
                overview.Locations[0].Status == SoftwareLocationStatus.Verified, "only exact icon and contained EXE verify install root");
            Check(overview.Locations.Any(item => item.Kind == SoftwareLocationKind.UserAdded && item.CanScan &&
                item.Path == @"X:\DemoData\Editor"), "explicit disjoint user directory is separately scannable");
            Check(overview.Locations.Any(item => item.Path == @"X:\DemoApps\DemoEditor\Cache" && !item.CanScan),
                "nested user directory is never counted twice");
            Check(overview.Locations.Any(item => item.Path == @"X:\Blocked" && !item.CanScan),
                "ineligible user directory is not scannable");
            Check(overview.Locations.Any(item => item.Path == @"X:\" && !item.CanScan),
                "broad user root remains unscannable");
            Check(overview.Locations.All(item => !item.Path.StartsWith(@"X:\Other", StringComparison.OrdinalIgnoreCase)),
                "unrelated registry entry is not associated by name");

            var portable = SoftwareLocationDiscovery.Build(exe, [], null, Eligible);
            Check(portable.Locations.Count == 1 && portable.Locations[0].Kind == SoftwareLocationKind.EntryDirectory &&
                portable.Locations[0].CanScan, "portable EXE scans selected entry directory without claiming install ownership");
            Check(portable.DisplayName == "DemoEditor", "portable display name comes from selected EXE");

            var duplicateLocations = SoftwareLocationDiscovery.Build(exe, [],
                [install, install + "\\", install.ToLowerInvariant(), @"X:\DemoData\Editor",
                 @"X:\DemoData\Editor\", @"x:\demodata\editor", @"X:\DemoApps", install + "\\Cache"], Eligible);
            Check(duplicateLocations.Locations.Count(item =>
                string.Equals(item.Path, install, StringComparison.OrdinalIgnoreCase)) == 1,
                "supplying the entry directory again does not add a duplicate row");
            Check(duplicateLocations.Locations.Count(item =>
                string.Equals(item.Path, @"X:\DemoData\Editor", StringComparison.OrdinalIgnoreCase)) == 1,
                "repeated user directory spellings share one location row");
            Check(duplicateLocations.Locations.Any(item => item.Path == @"X:\DemoApps" && !item.CanScan) &&
                duplicateLocations.Locations.Any(item => item.Path == install + "\\Cache" && !item.CanScan),
                "distinct parent and child overlap locations remain visible unscannable candidates");

            var weak = SoftwareLocationDiscovery.Build(exe,
                [new("Editor", @"X:\DemoApps", null), new("Editor", @"X:\Other", exe)], null, Eligible);
            Check(weak.Locations[0].Kind == SoftwareLocationKind.EntryDirectory, "parent-only install record cannot verify ownership");
            Check(weak.Locations.Any(item => item.Path == @"X:\DemoApps" &&
                item.Status == SoftwareLocationStatus.NeedsConfirmation && !item.CanScan),
                "weak registry location stays candidate only");

            var shared = SoftwareLocationDiscovery.Build(exe,
                [new("Editor A", @"X:\DemoApps", exe), new("Editor B", @"X:\DemoApps", @"X:\Elsewhere\Other.exe")], null, Eligible);
            Check(shared.Locations[0].Kind == SoftwareLocationKind.EntryDirectory, "shared install root does not become verified root");
            Check(shared.Locations[0].Evidence.Contains("多个安装记录", StringComparison.Ordinal),
                "entry directory describes shared installation evidence");
            Check(shared.Locations.Any(item => item.Kind == SoftwareLocationKind.Shared && !item.CanScan),
                "multiple product records mark shared root unscannable");

            var sameNameShared = SoftwareLocationDiscovery.Build(exe,
                [new("Editor", @"X:\DemoApps", exe), new("Editor", @"X:\DemoApps", @"X:\DemoApps\OtherEditor\Other.exe")], null, Eligible);
            Check(sameNameShared.Locations[0].Kind == SoftwareLocationKind.EntryDirectory &&
                sameNameShared.Locations.Any(item => item.Kind == SoftwareLocationKind.Shared && !item.CanScan),
                "same display name cannot hide a different executable sharing an install root");

            var repeatedExact = SoftwareLocationDiscovery.Build(exe,
                [new("Editor", install, exe), new("Editor", install, '\"' + exe + "\",0")], null, Eligible);
            Check(repeatedExact.Locations.Count == 1 && repeatedExact.Locations[0].Kind == SoftwareLocationKind.InstallDirectory &&
                repeatedExact.Locations[0].CanScan,
                "equivalent exact installation records in registry views retain one verified root");

            foreach (string? weakIcon in new[] { null, @"X:\DemoApps\DemoEditor\resources.dll,0", "invalid icon" })
            {
                var repeatedWeak = SoftwareLocationDiscovery.Build(exe,
                    [new("Editor", install, exe), new("Editor", install, weakIcon)], null, Eligible);
                Check(repeatedWeak.Locations.Count == 1 && repeatedWeak.Locations[0].Kind == SoftwareLocationKind.InstallDirectory &&
                    repeatedWeak.Locations[0].CanScan,
                    "missing or non-executable duplicate icon does not invent a conflicting owner");
            }

            var nestedOtherProduct = SoftwareLocationDiscovery.Build(exe,
                [new("Editor A", @"X:\DemoApps", exe),
                 new("Other Product", @"X:\DemoApps\OtherProduct", @"X:\DemoApps\OtherProduct\Other.exe")], null, Eligible);
            Check(nestedOtherProduct.Locations[0].Kind == SoftwareLocationKind.EntryDirectory &&
                nestedOtherProduct.Locations.Any(item => item.Kind == SoftwareLocationKind.Shared && !item.CanScan),
                "parent install root containing another product is not assigned to selected EXE");

            var ambiguous = SoftwareLocationDiscovery.Build(exe,
                [new("Editor A", @"X:\DemoApps", exe), new("Editor B", install, exe)], null, Eligible);
            Check(ambiguous.Locations[0].Kind == SoftwareLocationKind.EntryDirectory,
                "multiple exact but different roots cannot determine install ownership");
            Check(ambiguous.Locations.Count(item => item.Kind is SoftwareLocationKind.Candidate or SoftwareLocationKind.Shared) == 1 &&
                ambiguous.Locations.Where(item => item.Kind is SoftwareLocationKind.Candidate or SoftwareLocationKind.Shared).All(item => !item.CanScan),
                "overlapping entry root is not duplicated as candidate");

            bool rejected = false;
            try { SoftwareLocationDiscovery.Build(@"X:\DemoApps\DemoEditor\data.dll", [], null, Eligible); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "non-EXE selection is rejected");
            Check(SoftwarePathSafety.Contains(@"X:\A", @"X:\A\Child\x.exe") &&
                !SoftwarePathSafety.Contains(@"X:\A", @"X:\Another\x.exe"), "path containment respects separator boundary");
            Check(SoftwarePathSafety.Overlaps(@"X:\A", @"X:\A\Child") &&
                !SoftwarePathSafety.Overlaps(@"X:\A", @"X:\B"), "overlap handles nesting without false siblings");
            Check(SoftwarePathSafety.IsBroadRoot(@"X:\Downloads", @"X:\Downloads") &&
                !SoftwarePathSafety.IsBroadRoot(@"X:\Downloads\PortableApp", @"X:\Downloads"),
                "redirected Downloads root is excluded without rejecting its dedicated child directory");
            Check(SoftwarePathSafety.IsBroadRoot(@"X:\下载") &&
                SoftwarePathSafety.IsBroadRoot(@"X:\Downloads") &&
                !SoftwarePathSafety.IsBroadRoot(@"X:\下载\PortableApp") &&
                !SoftwarePathSafety.IsBroadRoot(@"X:\Downloads\PortableApp"),
                "custom downloads roots are excluded without rejecting dedicated child directories");

            foreach (Environment.SpecialFolder folder in new[]
            {
                Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.CommonDocuments
            })
            {
                // Query only the configured known-folder string. No public folder
                // contents are opened, and a missing path is a reported failure.
                string commonRoot = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
                Check(!string.IsNullOrWhiteSpace(commonRoot), $"configured {folder} path is available without probing contents");
                commonRoot = SoftwarePathSafety.NormalizeLocalPath(commonRoot);
                string dedicatedChild = Path.Combine(commonRoot, "AsukaLensSyntheticPortableApp");
                Check(SoftwarePathSafety.IsBroadRoot(commonRoot), $"{folder} is excluded as a broad software root");
                Check(!SoftwarePathSafety.IsBroadRoot(dedicatedChild), $"dedicated child of {folder} is not a broad root");
                var supplemented = SoftwareLocationDiscovery.Build(exe, [], [commonRoot, dedicatedChild],
                    path => !SoftwarePathSafety.IsBroadRoot(path));
                Check(supplemented.Locations.Single(item => item.Path == commonRoot) is
                        { CanScan: false, Kind: SoftwareLocationKind.Candidate, Status: SoftwareLocationStatus.NeedsConfirmation } &&
                    supplemented.Locations.Single(item => item.Path == dedicatedChild) is
                        { CanScan: true, Kind: SoftwareLocationKind.UserAdded, Status: SoftwareLocationStatus.UserProvided },
                    $"{folder} supplement is refused while its dedicated synthetic child remains eligible");
            }
            string broadRootText = MainForm.SoftwareDiscoveryErrorText(new ArgumentException(
                "所选 EXE 位于下载、桌面等公共目录。请先选择该软件的专用文件夹中的 EXE。"));
            Check(broadRootText.Contains("不能把整个目录算成这款软件的占用", StringComparison.Ordinal) &&
                broadRootText.Contains("安装后的主程序", StringComparison.Ordinal) &&
                broadRootText.Contains("独立文件夹", StringComparison.Ordinal),
                "download-root rejection explains the scope and next action");
            string inaccessibleSelectionText = MainForm.SoftwareDiscoveryErrorText(new ArgumentException(
                "选择的程序或快捷方式不可访问。"));
            Check(inaccessibleSelectionText.Contains("程序或快捷方式", StringComparison.Ordinal) &&
                inaccessibleSelectionText.Contains("不可访问", StringComparison.Ordinal) &&
                !inaccessibleSelectionText.Contains("无法识别", StringComparison.Ordinal),
                "inaccessible selected file has a specific message");
            string inaccessibleTargetText = MainForm.SoftwareDiscoveryErrorText(new ArgumentException(
                "快捷方式的本地 EXE 目标不可访问。"));
            Check(inaccessibleTargetText.Contains("快捷方式", StringComparison.Ordinal) &&
                inaccessibleTargetText.Contains("目标", StringComparison.Ordinal) &&
                inaccessibleTargetText.Contains("不可访问", StringComparison.Ordinal) &&
                !inaccessibleTargetText.Contains("无法识别", StringComparison.Ordinal),
                "inaccessible shortcut target has a specific message");
            Check(MainForm.SoftwareDiscoveryErrorText(new IOException(@"Synthetic C:\Private\program.exe")) is { } fallback &&
                fallback.Contains("无法识别", StringComparison.Ordinal) &&
                !fallback.Contains("Private", StringComparison.Ordinal),
                "other errors do not display an unreviewed path");

            string broadFixture = Path.Combine(Path.GetTempPath(),
                "AsukaLens-software-broad-" + Guid.NewGuid().ToString("N"));
            string customDownload = Path.Combine(broadFixture, "下载");
            string downloadExe = Path.Combine(customDownload, "DemoEditor.exe");
            string dedicatedDirectory = Path.Combine(customDownload, "PortableApp");
            string dedicatedExe = Path.Combine(dedicatedDirectory, "PortableApp.exe");
            Directory.CreateDirectory(customDownload);
            Directory.CreateDirectory(dedicatedDirectory);
            try
            {
                File.WriteAllBytes(downloadExe, []);
                File.WriteAllBytes(dedicatedExe, []);
                bool rejectedCustomRoot = false;
                try { _ = SoftwareLocationDiscovery.Discover(downloadExe); }
                catch (ArgumentException error)
                {
                    rejectedCustomRoot = error.Message.StartsWith("所选 EXE 位于下载、桌面等公共目录。", StringComparison.Ordinal);
                }
                Check(rejectedCustomRoot, "production discovery rejects an EXE directly in a custom downloads root");
                SoftwareOverview dedicatedOverview = SoftwareLocationDiscovery.Discover(dedicatedExe);
                Check(dedicatedOverview.Locations[0].Path == dedicatedDirectory &&
                    dedicatedOverview.Locations[0].Kind == SoftwareLocationKind.EntryDirectory &&
                    dedicatedOverview.Locations[0].CanScan,
                    "production discovery accepts a dedicated portable directory below a custom downloads root");
            }
            finally
            {
                if (File.Exists(dedicatedExe)) File.Delete(dedicatedExe);
                Directory.Delete(dedicatedDirectory);
                if (File.Exists(downloadExe)) File.Delete(downloadExe);
                Directory.Delete(customDownload);
                Directory.Delete(broadFixture);
            }

            string fixture = Path.Combine(Path.GetTempPath(), "AsukaLens-software-link-" + Guid.NewGuid().ToString("N"));
            string environmentName = "AsukaLensShortcutFixture_" + Guid.NewGuid().ToString("N");
            string? previousEnvironmentValue = Environment.GetEnvironmentVariable(environmentName);
            Directory.CreateDirectory(fixture);
            try
            {
                string target = Path.Combine(fixture, "DemoEditor.exe");
                string link = Path.Combine(fixture, "DemoEditor.lnk");
                string environmentLink = Path.Combine(fixture, "EnvironmentTarget.lnk");
                string malformed = Path.Combine(fixture, "Malformed.lnk");
                File.WriteAllBytes(malformed, [0, 1, 2, 3]);
                bool malformedReported = false;
                try { _ = SoftwareLocationDiscovery.Discover(malformed); }
                catch (ArgumentException error)
                {
                    string message = MainForm.SoftwareDiscoveryErrorText(error);
                    malformedReported = error.Message.StartsWith("无法读取快捷方式的程序目标。", StringComparison.Ordinal) &&
                        message.Contains("无法读取这个快捷方式", StringComparison.Ordinal) &&
                        message.Contains("主程序 EXE", StringComparison.Ordinal);
                }
                Check(malformedReported, "production discovery explains an unreadable shortcut");
                File.WriteAllBytes(target, []);
                Type shellType = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!;
                object shell = Activator.CreateInstance(shellType)!;
                object? shortcut = null;
                try
                {
                    shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [link])!;
                    Type shortcutType = shortcut.GetType();
                    shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [target]);
                    shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, []);
                }
                finally
                {
                    if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
                    if (Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
                }
                Check(File.Exists(link) && SoftwareLinkResolver.GetRawExecutablePath(link) == target,
                    "shortcut target is read without launching synthetic EXE");

                Environment.SetEnvironmentVariable(environmentName, fixture);
                string rawTarget = "%" + environmentName + "%\\DemoEditor.exe";
                object environmentShell = Activator.CreateInstance(shellType)!;
                object? environmentShortcut = null;
                try
                {
                    environmentShortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null,
                        environmentShell, [environmentLink])!;
                    Type environmentShortcutType = environmentShortcut.GetType();
                    environmentShortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null,
                        environmentShortcut, [rawTarget]);
                    environmentShortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, environmentShortcut, []);
                }
                finally
                {
                    if (environmentShortcut is not null && Marshal.IsComObject(environmentShortcut))
                        Marshal.FinalReleaseComObject(environmentShortcut);
                    if (Marshal.IsComObject(environmentShell)) Marshal.FinalReleaseComObject(environmentShell);
                }
                Check(SoftwareLinkResolver.GetRawExecutablePath(environmentLink) == rawTarget,
                    "real shortcut preserves the synthetic environment-variable target in its raw path");
                SoftwareOverview environmentOverview;
                try { environmentOverview = SoftwareLocationDiscovery.Discover(environmentLink); }
                catch (ArgumentException error)
                {
                    throw new InvalidOperationException("production discovery rejected a local environment-variable shortcut target", error);
                }
                Check(environmentOverview.ExecutablePath == target && environmentOverview.Locations[0].Path == fixture &&
                    environmentOverview.Locations[0].CanScan,
                    "production discovery expands the shortcut environment variable to the same executable and root");
                Environment.SetEnvironmentVariable(environmentName, null);
                bool undefinedEnvironmentRejected = false;
                try { _ = SoftwareLocationDiscovery.Discover(environmentLink); }
                catch (ArgumentException) { undefinedEnvironmentRejected = true; }
                Check(undefinedEnvironmentRejected,
                    "production discovery rejects a shortcut whose environment variable is undefined");
                File.Delete(link);
                File.Delete(target);
                File.Delete(malformed);
            }
            finally
            {
                Environment.SetEnvironmentVariable(environmentName, previousEnvironmentValue);
                // The fixture owns a single directory and four named files; never recurse.
                foreach (string file in new[] { "DemoEditor.lnk", "DemoEditor.exe", "Malformed.lnk", "EnvironmentTarget.lnk" })
                {
                    string owned = Path.Combine(fixture, file);
                    if (File.Exists(owned)) File.Delete(owned);
                }
                Directory.Delete(fixture);
                Check(!Directory.Exists(fixture) && Environment.GetEnvironmentVariable(environmentName) == previousEnvironmentValue,
                    "shortcut fixture and temporary process environment are restored");
                Console.WriteLine("PASS shortcut fixture cleanup and temporary process environment restoration");
            }

            Console.WriteLine($"PASS software location discovery: {passed} checks (synthetic and self-owned production fixtures)");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAIL software location discovery: " +
                (error is InvalidOperationException ? error.Message : error.GetType().Name));
            return 1;
        }
    }
}

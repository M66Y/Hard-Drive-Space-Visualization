using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DiskAtlas.SoftwareAnalysis;

internal enum SoftwareLocationKind
{
    EntryDirectory,
    InstallDirectory,
    UserAdded,
    Candidate,
    Shared
}

internal enum SoftwareLocationStatus
{
    Verified,
    UserProvided,
    NeedsConfirmation,
    Shared
}

internal sealed record SoftwareLocation(
    string Path,
    string Label,
    SoftwareLocationKind Kind,
    SoftwareLocationStatus Status,
    string Evidence,
    bool CanScan);

internal sealed record SoftwareOverview(
    string DisplayName,
    string ExecutablePath,
    IReadOnlyList<SoftwareLocation> Locations);

internal sealed record SoftwareInstallRecord(string DisplayName, string? InstallLocation, string? DisplayIcon);

// A selected executable proves where that executable lives. Uninstall data can
// strengthen this to an installation root only when its icon names the exact EXE.
// Other locations remain separate candidates; names alone never imply ownership.
internal static class SoftwareLocationDiscovery
{
    private const int MaxRegistryRecords = 4096;
    private const int MaxUserLocations = 16;
    private const int MaxCandidates = 8;
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static SoftwareOverview Discover(
        string selectedExeOrShortcutPath,
        IEnumerable<string>? userAddedDirectories = null,
        string? userLocationsOwnerExecutablePath = null)
    {
        string selection = SoftwarePathSafety.NormalizeLocalPath(selectedExeOrShortcutPath);
        if (!SoftwarePathSafety.IsSafeExistingFile(selection))
            throw new ArgumentException("选择的程序或快捷方式不可访问。");

        string executable = Path.GetExtension(selection).ToLowerInvariant() switch
        {
            ".exe" => selection,
            ".lnk" => Environment.ExpandEnvironmentVariables(SoftwareLinkResolver.GetRawExecutablePath(selection)),
            _ => throw new ArgumentException("请选择 EXE 程序或指向 EXE 的快捷方式。")
        };
        executable = SoftwarePathSafety.NormalizeLocalPath(executable);
        if (!string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase) ||
            !SoftwarePathSafety.IsSafeExistingFile(executable))
            throw new ArgumentException("快捷方式的本地 EXE 目标不可访问。");
        if (SoftwarePathSafety.IsBroadRoot(Path.GetDirectoryName(executable)!))
            throw new ArgumentException("所选 EXE 位于下载、桌面等公共目录。请先选择该软件的专用文件夹中的 EXE。");

        // Resolve a shortcut only once on the discovery thread. Previously
        // supplied locations belong to that exact executable, not its display name.
        var effectiveLocations = userLocationsOwnerExecutablePath == null ||
            string.Equals(executable, SoftwarePathSafety.NormalizeLocalPath(userLocationsOwnerExecutablePath), StringComparison.OrdinalIgnoreCase)
            ? userAddedDirectories : null;
        var overview = Build(executable, ReadInstallRecords(), effectiveLocations, SoftwarePathSafety.IsSafeExistingDirectory);
        if (!string.Equals(overview.DisplayName, Path.GetFileNameWithoutExtension(executable), StringComparison.OrdinalIgnoreCase))
            return overview;
        try
        {
            string productName = CleanName(FileVersionInfo.GetVersionInfo(executable).ProductName);
            if (productName.Length > 0) return overview with { DisplayName = productName };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            System.Security.SecurityException or System.ComponentModel.Win32Exception or BadImageFormatException)
        {
            // A portable executable may have no readable version resource.
        }
        return overview;
    }

    // Pure classification seam: tests supply synthetic paths and a controlled
    // eligibility predicate. The production entry point alone reads local OS data.
    internal static SoftwareOverview Build(
        string executablePath,
        IEnumerable<SoftwareInstallRecord> installRecords,
        IEnumerable<string>? userAddedDirectories = null,
        Func<string, bool>? directoryEligible = null)
    {
        ArgumentNullException.ThrowIfNull(installRecords);
        string exe = SoftwarePathSafety.NormalizeLocalPath(executablePath);
        if (!string.Equals(Path.GetExtension(exe), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("EXE is required.");
        string entry = Path.GetDirectoryName(exe) ?? throw new ArgumentException("EXE must have a parent directory.");
        directoryEligible ??= SoftwarePathSafety.IsSafeExistingDirectory;
        if (!directoryEligible(entry))
            throw new ArgumentException("选择的程序目录不可安全扫描。");

        var knownInstallLocations = installRecords.Take(MaxRegistryRecords)
            .Select(record => (record, path: TryNormalizeCandidate(record.InstallLocation)))
            .Where(item => item.path is not null)
            .Select(item => (item.record, path: item.path!))
            .ToArray();
        var matching = knownInstallLocations.Where(item => SoftwarePathSafety.Contains(item.path, exe)).ToArray();
        var exact = matching.Where(item => IconNamesExecutable(item.record.DisplayIcon, exe)).ToArray();
        var exactRoots = exact.Select(item => item.path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string? verifiedRoot = exactRoots.Length == 1 && directoryEligible(exactRoots[0]) ? exactRoots[0] : null;
        bool shared = verifiedRoot is not null && knownInstallLocations.Any(item =>
            (string.Equals(item.path, verifiedRoot, StringComparison.OrdinalIgnoreCase) ||
             SoftwarePathSafety.Contains(verifiedRoot, item.path)) &&
            (!exact.Any(owner => string.Equals(owner.path, item.path, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(CleanName(owner.record.DisplayName), CleanName(item.record.DisplayName), StringComparison.OrdinalIgnoreCase)) ||
             IconExecutablePath(item.record.DisplayIcon) is { } otherExe &&
                !string.Equals(otherExe, exe, StringComparison.OrdinalIgnoreCase)));
        if (shared) verifiedRoot = null;

        string[] exactNames = exact.Select(item => CleanName(item.record.DisplayName))
            .Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        string name = exactNames.Length == 1 ? exactNames[0] : Path.GetFileNameWithoutExtension(exe);
        if (string.IsNullOrWhiteSpace(name)) name = "所选软件";
        var locations = new List<SoftwareLocation>();
        if (verifiedRoot is not null)
        {
            locations.Add(new(verifiedRoot, "安装位置", SoftwareLocationKind.InstallDirectory,
                SoftwareLocationStatus.Verified, "安装记录的图标与所选 EXE 完全一致，且此位置包含该 EXE。", true));
        }
        else
        {
            locations.Add(new(entry, "入口所在目录", SoftwareLocationKind.EntryDirectory,
                SoftwareLocationStatus.Verified,
                shared ? "此目录包含你选择的 EXE；多个安装记录指向其上级位置，不代表独占安装或全部占用。"
                    : "此目录包含你选择的 EXE；不代表软件的全部文件。", true));
        }

        foreach (string? supplied in userAddedDirectories?.Take(MaxUserLocations) ?? Enumerable.Empty<string>())
        {
            string? path = TryNormalizeCandidate(supplied);
            if (path is null) continue;
            if (locations.Any(location => string.Equals(location.Path, path, StringComparison.OrdinalIgnoreCase)))
                continue;
            bool eligible = directoryEligible(path);
            bool overlaps = locations.Any(location => location.CanScan && SoftwarePathSafety.Overlaps(location.Path, path));
            locations.Add(new(path, "用户补充", eligible && !overlaps ? SoftwareLocationKind.UserAdded : SoftwareLocationKind.Candidate,
                eligible && !overlaps ? SoftwareLocationStatus.UserProvided : SoftwareLocationStatus.NeedsConfirmation,
                !eligible ? "此位置不可安全扫描；未纳入结果。" : overlaps ? "与已纳入位置重叠；未重复计入。" : "由你明确补充，系统未证明其软件归属。",
                eligible && !overlaps));
        }

        foreach (var item in matching.OrderBy(item => item.path, StringComparer.OrdinalIgnoreCase))
        {
            if (locations.Count(location => location.Kind is SoftwareLocationKind.Candidate or SoftwareLocationKind.Shared) >= MaxCandidates)
                break;
            if (locations.Any(location => string.Equals(location.Path, item.path, StringComparison.OrdinalIgnoreCase)))
                continue;
            bool sharedRoot = (shared && string.Equals(item.path, exactRoots[0], StringComparison.OrdinalIgnoreCase)) ||
                knownInstallLocations.Any(other =>
                (string.Equals(other.path, item.path, StringComparison.OrdinalIgnoreCase) ||
                 SoftwarePathSafety.Contains(item.path, other.path)) &&
                !string.Equals(CleanName(other.record.DisplayName), CleanName(item.record.DisplayName), StringComparison.OrdinalIgnoreCase));
            locations.Add(new(item.path, sharedRoot ? "共享位置候选" : "安装位置候选",
                sharedRoot ? SoftwareLocationKind.Shared : SoftwareLocationKind.Candidate,
                sharedRoot ? SoftwareLocationStatus.Shared : SoftwareLocationStatus.NeedsConfirmation,
                sharedRoot ? "多个安装记录指向此位置；不自动归入所选软件。" : "安装记录包含所选 EXE，但缺少足以确认归属的独立依据。",
                false));
        }
        return new(name, exe, locations.AsReadOnly());
    }

    private static string? TryNormalizeCandidate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return SoftwarePathSafety.NormalizeLocalPath(value); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (PathTooLongException) { return null; }
    }

    private static bool IconNamesExecutable(string? displayIcon, string exe) =>
        string.Equals(IconExecutablePath(displayIcon), exe, StringComparison.OrdinalIgnoreCase);

    private static string? IconExecutablePath(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon)) return null;
        string icon = displayIcon.Trim();
        if (icon.StartsWith('"'))
        {
            int end = icon.IndexOf('"', 1);
            if (end < 2) return null;
            string suffix = icon[(end + 1)..].Trim();
            if (suffix.Length > 0 && !(suffix.StartsWith(',') && int.TryParse(suffix[1..], out _))) return null;
            icon = icon[1..end];
        }
        else
        {
            int comma = icon.LastIndexOf(',');
            if (comma >= 0 && int.TryParse(icon[(comma + 1)..].Trim(), out _)) icon = icon[..comma];
        }
        string? path = TryNormalizeCandidate(icon);
        return path is not null && string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)
            ? path : null;
    }

    private static string CleanName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return new string(value.Where(character => !char.IsControl(character)).Take(128).ToArray()).Trim();
    }

    private static IReadOnlyList<SoftwareInstallRecord> ReadInstallRecords()
    {
        var records = new List<SoftwareInstallRecord>();
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? uninstall = baseKey.OpenSubKey(UninstallKey, false);
                if (uninstall is null) continue;
                foreach (string subkeyName in uninstall.GetSubKeyNames())
                {
                    if (records.Count >= MaxRegistryRecords) return records;
                    try
                    {
                        using RegistryKey? key = uninstall.OpenSubKey(subkeyName, false);
                        string? location = key?.GetValue("InstallLocation") as string;
                        if (string.IsNullOrWhiteSpace(location) || location.Length > 2048) continue;
                        string? name = key?.GetValue("DisplayName") as string;
                        string? icon = key?.GetValue("DisplayIcon") as string;
                        records.Add(new(name ?? string.Empty, location, icon?.Length <= 2048 ? icon : null));
                    }
                    catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException)
                    {
                        // A protected or concurrently removed entry is simply unavailable.
                    }
                }
            }
            catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException)
            {
                // Registry visibility differs by account and Windows edition.
            }
        }
        return records;
    }
}

internal static class SoftwarePathSafety
{
    private static readonly Guid DownloadsFolderId = new("374DE290-123F-4565-9164-39C4925E467B");
    private static readonly Lazy<string?> DownloadsRoot = new(ReadDownloadsRoot);

    internal static string NormalizeLocalPath(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 32760 || !Path.IsPathFullyQualified(value))
            throw new ArgumentException("A local absolute path is required.");
        try
        {
            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value.Trim()));
            if (path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' || path[2] != '\\')
                throw new ArgumentException("A local drive path is required.");
            return path;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException("A local absolute path is required.");
        }
    }

    internal static bool Contains(string root, string child)
    {
        string relative = Path.GetRelativePath(root, child);
        return relative != "." && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !Path.IsPathRooted(relative);
    }

    internal static bool Overlaps(string first, string second) =>
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase) || Contains(first, second) || Contains(second, first);

    internal static bool IsSafeExistingFile(string path)
    {
        try
        {
            if (!File.Exists(path) || IsReparsePath(path)) return false;
            return (File.GetAttributes(path) & FileAttributes.Directory) == 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return false; }
    }

    internal static bool IsSafeExistingDirectory(string path)
    {
        try
        {
            if (IsBroadRoot(path) || !Directory.Exists(path) || IsReparsePath(path)) return false;
            return (File.GetAttributes(path) & FileAttributes.Directory) != 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return false; }
    }

    internal static bool IsBroadRoot(string path, string? downloadsRootOverride = null)
    {
        if (string.Equals(path, Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase)) return true;
        string directoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (string.Equals(directoryName, "Downloads", StringComparison.OrdinalIgnoreCase) || directoryName == "下载")
            return true;
        string? downloads = downloadsRootOverride ?? DownloadsRoot.Value;
        if (!string.IsNullOrWhiteSpace(downloads) &&
            string.Equals(path, Path.TrimEndingDirectorySeparator(downloads), StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (Environment.SpecialFolder folder in new[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.CommonDocuments,
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.System
        })
        {
            string broad = Environment.GetFolderPath(folder);
            if (broad.Length > 0 && string.Equals(path, Path.TrimEndingDirectorySeparator(broad), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        return string.Equals(path, temp, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadDownloadsRoot()
    {
        Guid id = DownloadsFolderId;
        IntPtr value = IntPtr.Zero;
        try
        {
            // KF_FLAG_DONT_VERIFY: obtain the redirected path without probing its contents.
            return SHGetKnownFolderPath(ref id, 0x4000, IntPtr.Zero, out value) >= 0
                ? Marshal.PtrToStringUni(value) : null;
        }
        catch (DllNotFoundException) { return null; }
        catch (EntryPointNotFoundException) { return null; }
        finally { if (value != IntPtr.Zero) Marshal.FreeCoTaskMem(value); }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid folderId, uint flags, IntPtr token, out IntPtr path);

    private static bool IsReparsePath(string path)
    {
        string root = Path.GetPathRoot(path)!;
        string current = Path.TrimEndingDirectorySeparator(root);
        foreach (string part in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
        }
        return false;
    }
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DiskAtlas;

// Test-apphost-only read-only measurement over files this invocation creates.
// Read-and-verify time excludes enumeration; full-scan time includes the whole scanner.
internal static class OrdinaryNativeTiming
{
    private const int FilesPerShape = 10_000;
    private const string OwnerMarker = "AsukaLensOrdinaryNativeTiming-v1";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr reserved);

    internal static int Run()
    {
        string workspace = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        Require(File.Exists(Path.Combine(workspace, "DiskAtlas.csproj")));
        string artifacts = Path.GetFullPath(Path.Combine(workspace, "artifacts"));
        Directory.CreateDirectory(artifacts);
        Require((File.GetAttributes(workspace) & FileAttributes.ReparsePoint) == 0 &&
            (File.GetAttributes(artifacts) & FileAttributes.ReparsePoint) == 0);
        string fixture = Path.GetFullPath(Path.Combine(artifacts, "ordinary-native-" + Guid.NewGuid().ToString("N")));
        Require(Path.GetDirectoryName(fixture)!.Equals(artifacts, StringComparison.OrdinalIgnoreCase));
        Require(!Directory.Exists(fixture) && !File.Exists(fixture));
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        bool created = false, owned = false;
        try
        {
            Directory.CreateDirectory(fixture);
            created = true;
            File.WriteAllText(Path.Combine(fixture, ".owner"), OwnerMarker);
            owned = true;
            foreach (string shape in new[] { "flat", "distributed" })
            {
                var dataset = CreateDataset(Path.Combine(fixture, shape), shape == "distributed", deadline.Token);
                VerifyCancellation(dataset);
                // Baseline and both warmups are outside timed samples.
                var baseline = Scan(dataset, deadline.Token);
                VerifyScan(baseline);
                var expected = Facts(baseline);
                var files = Preenumerate(baseline);
                ReadAll(files, deadline.Token);
                var warmScan = Scan(dataset, deadline.Token);
                VerifyScan(warmScan);
                Verify(Facts(warmScan), expected);

                var native = new List<double>(4);
                var complete = new List<double>(4);
                bool[] order = shape == "flat"
                    ? [true, false, false, true, true, false, false, true]
                    : [false, true, true, false, false, true, true, false];
                foreach (bool nativeFirst in order)
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    long start = Stopwatch.GetTimestamp();
                    ScanResult? scanned = null;
                    if (nativeFirst) ReadAll(files, deadline.Token);
                    else scanned = Scan(dataset, deadline.Token);
                    double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    // Full-scan result checks are outside the timed call.
                    if (nativeFirst) native.Add(elapsed);
                    else { VerifyScan(scanned!); Verify(Facts(scanned!), expected); complete.Add(elapsed); }
                }
                Require(native.Count == 4 && complete.Count == 4);
                native.Sort(); complete.Sort();
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    shape, files = FilesPerShape, samples = 4,
                    read_verify_ms_min = native[0], read_verify_ms_median = Median(native), read_verify_ms_max = native[^1],
                    full_ms_min = complete[0], full_ms_median = Median(complete), full_ms_max = complete[^1],
                    passed = true
                }));
            }
            return 0;
        }
        finally
        {
            if (owned) CleanupOwned(artifacts, fixture);
            else if (created && Directory.Exists(fixture) &&
                Path.GetDirectoryName(Path.GetFullPath(fixture))!.Equals(artifacts, StringComparison.OrdinalIgnoreCase) &&
                (File.GetAttributes(fixture) & FileAttributes.ReparsePoint) == 0 &&
                !Directory.EnumerateFileSystemEntries(fixture).Any())
                Directory.Delete(fixture);
        }
    }

    private static string CreateDataset(string root, bool distributed, CancellationToken token)
    {
        Directory.CreateDirectory(root);
        string[] directories;
        if (distributed)
        {
            directories = Enumerable.Range(0, 100).Select(i => Path.Combine(root, $"folder-{i:D3}")).ToArray();
            foreach (string directory in directories) Directory.CreateDirectory(directory);
        }
        else directories = [root];
        for (int index = 0; index < FilesPerShape - 1; index++)
        {
            if ((index & 255) == 0) token.ThrowIfCancellationRequested();
            string path = Path.Combine(directories[index % directories.Length], $"file-{index:D5}.bin");
            File.WriteAllBytes(path, new byte[(index * 31) % 512 + 1]);
        }
        string original = Path.Combine(directories[0], "file-00000.bin");
        string alias = Path.Combine(directories[^1], "alias.bin");
        Require(CreateHardLinkW(alias, original, IntPtr.Zero));
        return root;
    }

    private static ScanResult Scan(string path, CancellationToken token) =>
        new DiskScanner(1).Scan(path, null, token);

    private static void VerifyScan(ScanResult result)
    {
        Require(result.Skipped == 0 && result.AllocationIssues.Count == 0 &&
            result.Root.FileCount == FilesPerShape && result.Root.UnknownAllocationFiles == 0 &&
            !result.Root.Incomplete);
        var entries = result.Root.Descendants().Where(e => !e.IsDirectory).ToArray();
        Require(entries.Length == FilesPerShape && entries.All(e => e.Storage != null));
        var aliases = entries.Where(e => e.Name is "file-00000.bin" or "alias.bin").ToArray();
        Require(aliases.Length == 2 && aliases[0].Storage!.Identity == aliases[1].Storage!.Identity &&
            aliases.All(e => e.Storage!.LinkCount == 2) &&
            aliases.Sum(e => e.AllocatedSize) == aliases[0].Storage!.AllocatedBytes &&
            aliases.Count(e => e.SharedAllocation) == 1);
        long uniqueAllocation = 0;
        var identities = new HashSet<FileIdentity>();
        foreach (var entry in entries)
            if (identities.Add(entry.Storage!.Identity)) uniqueAllocation += entry.Storage.AllocatedBytes;
        Require(result.Root.AllocatedSize == uniqueAllocation &&
            result.Root.Size == entries.Sum(e => e.Size));
    }

    private static (string Path, FileAttributes Attributes, FileStorageInfo Storage)[] Preenumerate(ScanResult baseline) =>
        baseline.Root.Descendants().Where(e => !e.IsDirectory)
            .Select(e => (e.Path, File.GetAttributes(e.Path), e.Storage!)).ToArray();

    private static void ReadAll((string Path, FileAttributes Attributes, FileStorageInfo Storage)[] files,
        CancellationToken token)
    {
        int count = 0;
        foreach (var file in files)
        {
            if ((count++ & 255) == 0) token.ThrowIfCancellationRequested();
            Require(NativeStorage.TryReadSnapshot(file.Path, false, file.Attributes, out var snapshot, out _) &&
                snapshot.Matches(file.Storage));
        }
        Require(count == FilesPerShape);
    }

    private readonly record struct EntryFact(string Relative, bool Directory, FileIdentity Identity,
        long Logical, long Allocated, uint Links, bool Shared, long Files, long Folders,
        long Unknown, bool Incomplete);

    private static EntryFact[] Facts(ScanResult result) =>
        result.Root.Descendants().Prepend(result.Root)
            .Select(e => new EntryFact(Path.GetRelativePath(result.Root.Path, e.Path), e.IsDirectory,
                e.Storage?.Identity ?? default, e.Size, e.AllocatedSize, e.Storage?.LinkCount ?? 0,
                e.SharedAllocation, e.FileCount, e.FolderCount, e.UnknownAllocationFiles, e.Incomplete))
            .OrderBy(e => e.Relative, StringComparer.OrdinalIgnoreCase).ToArray();

    private static void Verify(EntryFact[] observed, EntryFact[] expected)
    {
        Require(observed.Length == expected.Length);
        for (int i = 0; i < observed.Length; i++) Require(observed[i] == expected[i]);
    }

    private static void VerifyCancellation(string root)
    {
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { _ = new DiskScanner(1).Scan(root, null, cancelled.Token); }
        catch (OperationCanceledException) { return; }
        throw new InvalidOperationException("SyntheticNativeCancellation");
    }

    private static void CleanupOwned(string artifacts, string fixture)
    {
        string fullArtifacts = Path.GetFullPath(artifacts);
        string fullFixture = Path.GetFullPath(fixture);
        Require(Path.GetDirectoryName(fullFixture)!.Equals(fullArtifacts, StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(fullFixture).StartsWith("ordinary-native-", StringComparison.Ordinal) &&
            File.ReadAllText(Path.Combine(fullFixture, ".owner")) == OwnerMarker);
        Require((File.GetAttributes(fullArtifacts) & FileAttributes.ReparsePoint) == 0);
        Require((File.GetAttributes(fullFixture) & FileAttributes.ReparsePoint) == 0);
        var directories = new Stack<string>();
        directories.Push(fullFixture);
        while (directories.TryPop(out string? directory))
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                Require((attributes & FileAttributes.ReparsePoint) == 0);
                if ((attributes & FileAttributes.Directory) != 0) directories.Push(entry);
            }
        Directory.Delete(fullFixture, recursive: true);
    }

    private static double Median(List<double> sorted) => (sorted[1] + sorted[2]) / 2;
    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidOperationException("SyntheticNativeTiming");
    }
}

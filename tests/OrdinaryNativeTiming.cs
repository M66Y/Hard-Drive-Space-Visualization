using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DiskAtlas;

// Test-apphost-only read-only measurement over files this invocation creates.
// Read time excludes enumeration and per-file verification; full-scan time includes the whole scanner.
// Open/close is an overlapping cost proxy, not a separately subtractable stage.
internal static class OrdinaryNativeTiming
{
    private const int FilesPerShape = 10_000;
    private const string OwnerMarker = "AsukaLensOrdinaryNativeTiming-v1";
    private const uint ReadAttributes = 0x80;
    private const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;

    private enum Measurement { Read, OpenClose, Full }
    private readonly record struct OpenResult(int Fallbacks, int Failures);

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
                Require(files.Length == FilesPerShape);
                var snapshots = new StorageSnapshot[files.Length];
                var successes = new bool[files.Length];
                ReadAll(files, snapshots, successes, deadline.Token);
                VerifyReads(files, snapshots, successes);
                Require(OpenAll(files, deadline.Token).Failures == 0);
                var warmScan = Scan(dataset, deadline.Token);
                VerifyScan(warmScan);
                Verify(Facts(warmScan), expected);

                var native = new List<double>(4);
                var openClose = new List<double>(4);
                var complete = new List<double>(4);
                int fallbackCount = 0;
                Measurement[] order = shape == "flat"
                    ? [Measurement.Read, Measurement.OpenClose, Measurement.Full,
                        Measurement.OpenClose, Measurement.Full, Measurement.Read,
                        Measurement.Full, Measurement.Read, Measurement.OpenClose,
                        Measurement.Read, Measurement.Full, Measurement.OpenClose]
                    : [Measurement.Full, Measurement.OpenClose, Measurement.Read,
                        Measurement.Read, Measurement.Full, Measurement.OpenClose,
                        Measurement.OpenClose, Measurement.Read, Measurement.Full,
                        Measurement.Full, Measurement.Read, Measurement.OpenClose];
                foreach (Measurement measurement in order)
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    long start = Stopwatch.GetTimestamp();
                    ScanResult? scanned = null;
                    OpenResult opened = default;
                    switch (measurement)
                    {
                        case Measurement.Read: ReadAll(files, snapshots, successes, deadline.Token); break;
                        case Measurement.OpenClose: opened = OpenAll(files, deadline.Token); break;
                        case Measurement.Full: scanned = Scan(dataset, deadline.Token); break;
                    }
                    double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    // The two result checks are outside their respective timed calls.
                    switch (measurement)
                    {
                        case Measurement.Read:
                            VerifyReads(files, snapshots, successes);
                            native.Add(elapsed);
                            break;
                        case Measurement.OpenClose:
                            Require(opened.Failures == 0);
                            fallbackCount += opened.Fallbacks;
                            openClose.Add(elapsed);
                            break;
                        case Measurement.Full:
                            VerifyScan(scanned!);
                            Verify(Facts(scanned!), expected);
                            complete.Add(elapsed);
                            break;
                    }
                }
                Require(native.Count == 4 && openClose.Count == 4 && complete.Count == 4);
                native.Sort(); openClose.Sort(); complete.Sort();
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    shape, files = FilesPerShape, samples = 4,
                    read_ms_min = native[0], read_ms_median = Median(native), read_ms_max = native[^1],
                    open_close_ms_min = openClose[0], open_close_ms_median = Median(openClose), open_close_ms_max = openClose[^1],
                    open_fallbacks = fallbackCount,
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
        StorageSnapshot[] snapshots, bool[] successes, CancellationToken token)
    {
        for (int index = 0; index < files.Length; index++)
        {
            if ((index & 255) == 0) token.ThrowIfCancellationRequested();
            var file = files[index];
            successes[index] = NativeStorage.TryReadSnapshot(file.Path, false, file.Attributes, out snapshots[index], out _);
        }
    }

    private static void VerifyReads((string Path, FileAttributes Attributes, FileStorageInfo Storage)[] files,
        StorageSnapshot[] snapshots, bool[] successes)
    {
        Require(files.Length == FilesPerShape && snapshots.Length == files.Length && successes.Length == files.Length);
        for (int index = 0; index < files.Length; index++)
            Require(successes[index] && snapshots[index].Matches(files[index].Storage));
    }

    private static OpenResult OpenAll((string Path, FileAttributes Attributes, FileStorageInfo Storage)[] files,
        CancellationToken token)
    {
        int fallbacks = 0, failures = 0, index = 0;
        foreach (var file in files)
        {
            if ((index++ & 255) == 0) token.ThrowIfCancellationRequested();
            var handle = NativeStorage.CreateFileW(NativeStorage.LongPath(file.Path), ReadAttributes | 1u, 5,
                IntPtr.Zero, 3, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid && Marshal.GetLastWin32Error() is 32 or 5)
            {
                handle.Dispose();
                fallbacks++;
                handle = NativeStorage.CreateFileW(NativeStorage.LongPath(file.Path), ReadAttributes, NativeStorage.ShareAll,
                    IntPtr.Zero, 3, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
            }
            using (handle)
                if (handle.IsInvalid) failures++;
        }
        return new OpenResult(fallbacks, failures);
    }

    private readonly record struct EntryFact(string Relative, bool Directory, FileIdentity Identity,
        long Logical, long Allocated, uint Links, DateTime? Modified, bool WritableHandleOpen,
        bool Shared, long Files, long Folders,
        long Unknown, bool Incomplete);

    private static EntryFact[] Facts(ScanResult result) =>
        result.Root.Descendants().Prepend(result.Root)
            .Select(e => new EntryFact(Path.GetRelativePath(result.Root.Path, e.Path), e.IsDirectory,
                e.Storage?.Identity ?? default, e.Size, e.AllocatedSize, e.Storage?.LinkCount ?? 0,
                e.Storage?.Modified, e.Storage?.WritableHandleOpen ?? false,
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

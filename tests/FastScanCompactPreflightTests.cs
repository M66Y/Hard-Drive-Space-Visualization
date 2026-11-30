using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

// Synthetic-only differential checks for the non-default sender preflight.
internal static class FastScanCompactPreflightTests
{
    private const string RootPath = @"B:\AsukaLens-Synthetic";
    private static readonly DateTime Modified = new(2020, 2, 3, 4, 5, 6, DateTimeKind.Utc);
    private static readonly DateTimeOffset Captured = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    internal static int Run()
    {
        int checks = 0;
        void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException("Compact preflight check failed: " + reason);
            checks++;
        }
        byte[] Write(bool compact, DiskEntry root, long excluded = 0,
            IReadOnlyList<NtfsReparseBoundary>? boundaries = null)
        {
            using var stream = new MemoryStream();
            if (compact) FastScanWire.WriteResultCompactCandidate(stream, root, TimeSpan.Zero, Captured,
                excludedCount: excluded, boundaries: boundaries);
            else FastScanWire.WriteResult(stream, root, TimeSpan.Zero, Captured,
                excludedCount: excluded, boundaries: boundaries);
            return stream.ToArray();
        }
        void Equal(DiskEntry root, string reason, long excluded = 0,
            IReadOnlyList<NtfsReparseBoundary>? boundaries = null)
        {
            byte[] legacy = Write(false, root, excluded, boundaries);
            byte[] compact = Write(true, root, excluded, boundaries);
            Check(legacy.AsSpan().SequenceEqual(compact), reason + " bytes");
            using var input = new MemoryStream(compact, writable: false);
            var result = new FastScanWireReader(input, RootPath).Read();
            Check(result is { Kind: FastScanWireEventKind.Completed, CleanupConfirmed: true } &&
                result.Result?.Root is { } decoded && decoded.FileCount == root.FileCount &&
                decoded.FolderCount == root.FolderCount && decoded.Size == root.Size &&
                decoded.AllocatedSize == root.AllocatedSize, reason + " decoded totals");
        }
        void Reject(DiskEntry root, string reason, long excluded = 0,
            IReadOnlyList<NtfsReparseBoundary>? boundaries = null)
        {
            foreach (bool compact in new[] { false, true })
            {
                using var output = new MemoryStream();
                bool rejected = false;
                try
                {
                    if (compact) FastScanWire.WriteResultCompactCandidate(output, root, TimeSpan.Zero, Captured,
                        excludedCount: excluded, boundaries: boundaries);
                    else FastScanWire.WriteResult(output, root, TimeSpan.Zero, Captured,
                        excludedCount: excluded, boundaries: boundaries);
                }
                catch (FastScanWireException) { rejected = true; }
                Check(rejected && output.Length == 0, reason + (compact ? " compact" : " legacy"));
            }
        }

        Equal(Tree(), "hardlink and nested directory");
        foreach (int files in new[] { 10_000, 100_000 })
            Equal(NtfsSyntheticPipelineTiming.BuildTree(files + 101, default), files + " files");
        {
            var root = Tree(); root.Size++;
            Reject(root, "root logical mismatch");
        }
        {
            var root = Tree(); root.FileCount++;
            Reject(root, "declared node mismatch");
        }
        {
            var root = Tree(); root.Storage = null;
            Reject(root, "missing storage");
        }
        {
            var root = Tree(); root.MutableChildren.Add(root);
            Reject(root, "cycle");
        }
        {
            var root = Tree(); root.MutableChildren[1].Size++;
            Reject(root, "file logical mismatch");
        }
        {
            var root = Tree(); root.MutableChildren[1].Storage = root.MutableChildren[1].Storage! with { LinkCount = 1 };
            Reject(root, "hardlink contradiction");
        }
        {
            var root = Tree(); root.MutableChildren[1].Storage = root.MutableChildren[1].Storage! with { LinkCount = 0 };
            Reject(root, "zero link count");
        }
        {
            var root = Tree(); root.MutableChildren[1].Storage = root.MutableChildren[1].Storage! with
            { Identity = new FileIdentity(41, (4UL << 48) | 7, 0) };
            Reject(root, "same slot with different sequence");
        }
        {
            var root = Tree(); root.MutableChildren[1].Storage = root.MutableChildren[1].Storage! with
            { Identity = new FileIdentity(42, (3UL << 48) | 7, 0) };
            Reject(root, "different volume identity");
        }
        {
            var root = Tree(); root.MutableChildren[0].Storage = root.MutableChildren[0].Storage! with { AllocatedBytes = 1 };
            Reject(root, "directory cannot carry allocated bytes");
        }
        {
            var root = Tree(); root.MutableChildren[1].Storage = root.MutableChildren[1].Storage! with { WritableHandleOpen = true };
            Reject(root, "writable handle metadata");
        }
        {
            var root = Tree(); root.MutableChildren[0].Modified = DateTime.MinValue;
            Reject(root, "invalid modification time");
        }
        {
            var root = Tree(); root.UnknownAllocationFiles = 1;
            Reject(root, "unknown allocation");
        }
        foreach (string name in new[] { "A.BIN", "bad.", "CON" })
        {
            var root = Tree(); var file = DiskEntry.FromName(name, false, root, ".bin");
            file.Storage = Storage(8, 0, 0, 1); file.Modified = Modified; file.FileCount = 1;
            root.MutableChildren.Add(file); root.FileCount++;
            Reject(root, "invalid or duplicate sibling " + (name == "A.BIN" ? "duplicate" : "name"));
        }
        {
            var root = Tree(); root.MutableChildren[1].Incomplete = true;
            Reject(root, "unexplained file incomplete");
        }
        {
            var root = Tree(); root.Incomplete = root.MutableChildren[0].Incomplete = true;
            var boundary = new NtfsReparseBoundary(root.Children[0].Storage!.Identity, "cache-link", true);
            Equal(root, "bounded partial reparse", 1, [boundary]);
            root.MutableChildren[0].Incomplete = false;
            Reject(root, "missing incomplete ancestor", 1, [boundary]);
            root.MutableChildren[0].Incomplete = true;
            Reject(root, "reparse sibling collision", 1,
                [new NtfsReparseBoundary(root.Storage!.Identity, "a.bin", false)]);
            Reject(root, "reparse parent missing", 1,
                [new NtfsReparseBoundary(new FileIdentity(41, (3UL << 48) | 99, 0), "link", true)]);
        }
        {
            var root = Tree(); root.Incomplete = root.MutableChildren[0].Incomplete = true;
            var details = Enumerable.Range(0, 2000)
                .Select(i => new NtfsReparseBoundary(root.Storage!.Identity, "link-" + i, i % 2 == 0)).ToArray();
            Equal(root, "truncated reparse details", 2001, details);
            root.MutableChildren[0].Incomplete = false;
            Reject(root, "truncated details require every directory incomplete", 2001, details);
        }
        {
            var root = DeepTree();
            Reject(root, "depth over limit");
        }
        {
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            foreach (bool compact in new[] { false, true })
            {
                using var output = new MemoryStream(); bool stopped = false;
                try
                {
                    if (compact) FastScanWire.WriteResultCompactCandidate(output, Tree(), TimeSpan.Zero, Captured, cancelled.Token);
                    else FastScanWire.WriteResult(output, Tree(), TimeSpan.Zero, Captured, cancelled.Token);
                }
                catch (OperationCanceledException) { stopped = true; }
                Check(stopped && output.Length == 0, "pre-cancel " + (compact ? "compact" : "legacy"));
            }
        }
        foreach (int files in new[] { 10_000, 100_000 })
        {
            var root = NtfsSyntheticPipelineTiming.BuildTree(files + 101, default);
            _ = Write(false, root); _ = Write(true, root);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = Write(false, root); long legacy = GC.GetAllocatedBytesForCurrentThread() - before;
            before = GC.GetAllocatedBytesForCurrentThread();
            _ = Write(true, root); long compact = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(compact < legacy, "candidate reduces writer thread allocation on " + files + " files");
            Console.WriteLine($"Compact preflight {files} synthetic allocation bytes: legacy={legacy}, candidate={compact}; not product timing");
        }
        Console.WriteLine($"PASS compact preflight checks={checks}; synthetic_only=True; product_default_unchanged=True");
        return checks;
    }

    private static FileStorageInfo Storage(ulong slot, long logical, long allocated, uint links) =>
        new(new FileIdentity(41, (3UL << 48) | slot, 0), allocated, links, false, logical, Modified);

    private static DiskEntry Tree()
    {
        var root = new DiskEntry(RootPath, true)
        { Storage = Storage(5, -1, 0, 1), Modified = Modified, Size = 34, FileCount = 2, FolderCount = 1 };
        var directory = DiskEntry.FromName("folder", true, root, "文件夹");
        directory.Storage = Storage(6, -1, 0, 1); directory.Modified = Modified;
        directory.Size = 17; directory.FileCount = 1; root.MutableChildren.Add(directory);
        foreach (var (name, parent) in new[] { ("a.bin", root), ("b.bin", directory) })
        {
            var file = DiskEntry.FromName(name, false, parent, ".bin");
            file.Storage = Storage(7, 17, 2048, 2); file.Modified = Modified;
            file.Size = 17; file.FileCount = 1; parent.MutableChildren.Add(file);
        }
        StorageMetrics.Calculate(root, default);
        return root;
    }

    private static DiskEntry DeepTree()
    {
        var root = new DiskEntry(RootPath, true)
        { Storage = Storage(5, -1, 0, 1), Modified = Modified, FolderCount = 513 };
        var parent = root;
        for (int i = 0; i < 513; i++)
        {
            var next = DiskEntry.FromName("d", true, parent, "文件夹");
            next.Storage = Storage((ulong)(6 + i), -1, 0, 1); next.Modified = Modified;
            parent.MutableChildren.Add(next); parent = next;
        }
        StorageMetrics.Calculate(root, default);
        return root;
    }
}

// This selector is compiled only into DiskAtlas.Tests. The product assembly
// contains the legacy writer call but no entry point that selects the candidate.
internal static partial class FastScanWire
{
    internal static void WriteResultCompactCandidate(Stream stream, DiskEntry root, TimeSpan elapsed,
        DateTimeOffset capturedAt, CancellationToken token = default, long excludedCount = 0,
        IReadOnlyList<NtfsReparseBoundary>? boundaries = null, Action? beforeFirstFrame = null)
    {
        try { WriteResultCore(stream, root, elapsed, capturedAt, token, excludedCount, boundaries, true, beforeFirstFrame); }
        catch (FastScanWireException) { token.ThrowIfCancellationRequested(); throw; }
        catch { token.ThrowIfCancellationRequested(); throw new FastScanWireException(); }
    }
}

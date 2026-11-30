using System.Diagnostics;
using System.Text.Json;

namespace DiskAtlas;

// Test-apphost-only measurement. The tree is built in memory before timing;
// no directory is opened and the production scanner is not modified.
internal static class OrdinarySyntheticFinalizationTiming
{
    private const string RootPath = @"B:\AsukaLens-Synthetic";
    private const int DistributedFolders = 100;
    private static readonly DateTime Modified = new(2026, 11, 1);

    internal static int Run()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        CheckCancellation();
        var shapes = new[] { (Files: 10_000, Folders: DistributedFolders),
                             (Files: 100_000, Folders: DistributedFolders),
                             (Files: 10_000, Folders: 0),
                             (Files: 100_000, Folders: 0) };
        var fixtures = shapes.Select(shape => Create(shape.Files, shape.Folders, deadline.Token)).ToArray();
        var samples = shapes.Select(_ => new List<Sample>(4)).ToArray();

        for (int index = 0; index < shapes.Length; index++)
            for (int warmup = 0; warmup < 2; warmup++)
                Measure(fixtures[index], warmup, deadline.Token);

        int sequence = 0;
        int[][] orders = [[0, 2, 1, 3], [3, 1, 2, 0], [1, 3, 0, 2], [2, 0, 3, 1]];
        foreach (var order in orders)
            foreach (int index in order)
                samples[index].Add(Measure(fixtures[index], ++sequence, deadline.Token));

        for (int index = 0; index < shapes.Length; index++)
        {
            var storageTimes = samples[index].Select(s => s.StorageMilliseconds).Order().ToArray();
            var sortTimes = samples[index].Select(s => s.SortMilliseconds).Order().ToArray();
            var storageAllocation = samples[index].Select(s => s.StorageAllocatedBytes).Order().ToArray();
            var sortAllocation = samples[index].Select(s => s.SortAllocatedBytes).Order().ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                files = shapes[index].Files,
                folders = shapes[index].Folders,
                shape = shapes[index].Folders == 0 ? "flat" : "distributed",
                samples = storageTimes.Length,
                storage_ms_min = storageTimes[0],
                storage_ms_median = Median(storageTimes),
                storage_ms_max = storageTimes[^1],
                sort_ms_min = sortTimes[0],
                sort_ms_median = Median(sortTimes),
                sort_ms_max = sortTimes[^1],
                storage_allocated_bytes_median = Median(storageAllocation),
                sort_allocated_bytes_median = Median(sortAllocation),
                passed = true
            }));
        }
        return 0;
    }

    private static Fixture Create(int files, int folders, CancellationToken token)
    {
        var root = new DiskEntry(RootPath, true) { Modified = Modified };
        var dirs = new DiskEntry[folders];
        for (int index = 0; index < dirs.Length; index++)
        {
            dirs[index] = DiskEntry.FromName($"folder-{index:D3}", true, root, "文件夹");
            root.MutableChildren.Add(dirs[index]);
        }

        DiskEntry? firstAlias = null, secondAlias = null;
        long expectedLogical = 0, expectedAllocated = 0, expectedUnknown = 0;
        for (int index = 0; index < files; index++)
        {
            if ((index & 255) == 0) token.ThrowIfCancellationRequested();
            var parent = dirs.Length == 0 ? root : dirs[index % dirs.Length];
            var file = DiskEntry.FromName($"file-{index:D6}.dat", false, parent, ".dat");
            bool alias = index == 5 || index == files - 5;
            long logical = alias ? 4_096 : (index * 37L % 257 + 1) * 128;
            long allocated = alias ? 8_192 : (logical + 4_095) / 4_096 * 4_096;
            file.Size = logical;
            file.Modified = Modified;
            if (alias)
            {
                file.Storage = new(new FileIdentity(1, ulong.MaxValue - 1, 0), allocated, 2, false, logical, Modified);
                if (firstAlias == null) firstAlias = file;
                else secondAlias = file;
                if (firstAlias == file) expectedAllocated += allocated;
            }
            else if (index % 97 == 0) expectedUnknown++;
            else
            {
                file.Storage = new(new FileIdentity(1, (ulong)index + 100, 0), allocated, 1, false, logical, Modified);
                expectedAllocated += allocated;
            }
            parent.MutableChildren.Add(file);
            parent.Size += logical;
            if (parent != root) parent.FileCount++;
            expectedLogical += logical;
        }
        foreach (var dir in dirs) root.Size += dir.Size;
        root.FileCount = files;
        root.FolderCount = folders;
        Require(root.Size == expectedLogical);
        if (firstAlias == null || secondAlias == null)
            throw new InvalidOperationException("SyntheticFinalizationTiming");
        return new(root, dirs, firstAlias, secondAlias, files, folders,
            expectedLogical, expectedAllocated, expectedUnknown);
    }

    private static Sample Measure(Fixture fixture, int sequence, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        StorageMetrics.Calculate(fixture.Root, token);
        double storageMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long storageAllocation = GC.GetAllocatedBytesForCurrentThread() - before;
        VerifyStorage(fixture);

        // Reset each directory's ordering outside the timed section. A fresh,
        // deterministic shuffle keeps four sort samples from measuring a tree
        // that was already sorted by the previous sample.
        Shuffle(fixture, sequence);
        before = GC.GetAllocatedBytesForCurrentThread();
        start = Stopwatch.GetTimestamp();
        SortLikeScanner(fixture.Root, token);
        double sortMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long sortAllocation = GC.GetAllocatedBytesForCurrentThread() - before;
        VerifySorted(fixture);
        return new(storageMilliseconds, sortMilliseconds, storageAllocation, sortAllocation);
    }

    private static void VerifyStorage(Fixture fixture)
    {
        Require(fixture.Root.Size == fixture.ExpectedLogical && fixture.Root.FileCount == fixture.Files &&
                fixture.Root.FolderCount == fixture.Folders && fixture.Root.AllocatedSize == fixture.ExpectedAllocated &&
                fixture.Root.UnknownAllocationFiles == fixture.ExpectedUnknown);
        Require(fixture.FirstAlias.AllocatedSize + fixture.SecondAlias.AllocatedSize == 8_192 &&
                fixture.FirstAlias.SharedAllocation != fixture.SecondAlias.SharedAllocation);
        foreach (var dir in fixture.Directories)
        {
            long sum = 0, unknown = 0;
            foreach (var file in dir.Children) { sum += file.AllocatedSize; unknown += file.UnknownAllocationFiles; }
            Require(dir.AllocatedSize == sum && dir.UnknownAllocationFiles == unknown);
        }
    }

    private static void Shuffle(Fixture fixture, int seed)
    {
        ShuffleList(fixture.Root.MutableChildren, 17 + seed);
        for (int index = 0; index < fixture.Directories.Length; index++)
            ShuffleList(fixture.Directories[index].MutableChildren, 31 * (index + 1) + seed);
    }

    private static void ShuffleList(List<DiskEntry> entries, int seed)
    {
        var random = new Random(seed);
        for (int index = entries.Count - 1; index > 0; index--)
        {
            int other = random.Next(index + 1);
            (entries[index], entries[other]) = (entries[other], entries[index]);
        }
    }

    // Mirrors the final sorting loop in DiskScanner.Scan; this is a timing
    // comparison, not a second source of production sorting behavior.
    private static void SortLikeScanner(DiskEntry root, CancellationToken token)
    {
        var toSort = new Stack<DiskEntry>();
        toSort.Push(root);
        while (toSort.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            lock (dir)
                if (dir.Children.Count > 1) dir.MutableChildren.Sort((a, b) => b.Size.CompareTo(a.Size));
            int checkedChildren = 0;
            foreach (var child in dir.Children)
            {
                if ((++checkedChildren & 255) == 0) token.ThrowIfCancellationRequested();
                if (child.IsDirectory) toSort.Push(child);
            }
        }
    }

    private static void VerifySorted(Fixture fixture)
    {
        CheckOrder(fixture.Root);
        foreach (var dir in fixture.Directories) CheckOrder(dir);
    }

    private static void CheckOrder(DiskEntry directory)
    {
        long previous = long.MaxValue;
        foreach (var item in directory.Children)
        {
            Require(item.Size <= previous);
            previous = item.Size;
        }
    }

    private static void CheckCancellation()
    {
        var fixture = Create(100, DistributedFolders, default);
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        bool storageStopped = false, sortStopped = false;
        try { StorageMetrics.Calculate(fixture.Root, stopped.Token); }
        catch (OperationCanceledException) { storageStopped = true; }
        try { SortLikeScanner(fixture.Root, stopped.Token); }
        catch (OperationCanceledException) { sortStopped = true; }
        Require(storageStopped && sortStopped && fixture.Root.AllocatedSize == 0 &&
                fixture.Root.UnknownAllocationFiles == 0);
    }

    private static double Median(double[] ordered) => (ordered[1] + ordered[2]) / 2;
    private static long Median(long[] ordered) => (ordered[1] + ordered[2]) / 2;
    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidOperationException("SyntheticFinalizationTiming");
    }

    private sealed record Fixture(DiskEntry Root, DiskEntry[] Directories, DiskEntry FirstAlias,
        DiskEntry SecondAlias, int Files, int Folders, long ExpectedLogical, long ExpectedAllocated,
        long ExpectedUnknown);
    private readonly record struct Sample(double StorageMilliseconds, double SortMilliseconds,
        long StorageAllocatedBytes, long SortAllocatedBytes);
}

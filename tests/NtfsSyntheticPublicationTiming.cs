using System.Text.Json;
using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

// Test-apphost-only measurement of receiver-side publication validation.
// All metadata is built in memory before the timed calls.
internal static class NtfsSyntheticPublicationTiming
{
    private const string RootPath = @"B:\AsukaLens-Synthetic";
    private static readonly DateTimeOffset Captured = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    internal static int Run()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        CheckBoundaries();
        int[] sizes = [10_000, 100_000];
        var fixtures = sizes.ToDictionary(files => files, files => Create(files, deadline.Token));
        var times = sizes.ToDictionary(files => files, _ => new List<double>(4));
        var allocations = sizes.ToDictionary(files => files, _ => new List<long>(4));

        // Warm both sizes, then reverse order to reduce one-way warmup bias.
        foreach (int files in sizes)
            for (int i = 0; i < 2; i++) Measure(files, fixtures[files], deadline.Token);
        foreach (int files in new[] { 10_000, 100_000, 100_000, 10_000,
                                      100_000, 10_000, 10_000, 100_000 })
        {
            var sample = Measure(files, fixtures[files], deadline.Token);
            times[files].Add(sample.Milliseconds);
            allocations[files].Add(sample.AllocatedBytes);
        }

        foreach (int files in sizes)
        {
            var orderedTimes = times[files].Order().ToArray();
            var orderedAllocations = allocations[files].Order().ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                files,
                samples = orderedTimes.Length,
                publication_validation_ms_min = orderedTimes[0],
                publication_validation_ms_median = (orderedTimes[1] + orderedTimes[2]) / 2,
                publication_validation_ms_max = orderedTimes[^1],
                whole_call_allocated_bytes_median = (orderedAllocations[1] + orderedAllocations[2]) / 2,
                passed = true
            }));
        }
        return 0;
    }

    private static ScanResult Create(int files, CancellationToken token)
    {
        var root = NtfsSyntheticPipelineTiming.BuildTree(files + 101, token);
        Require(root.FileCount == files && root.FolderCount == 100 && root.Path == RootPath);
        return new ScanResult(root, TimeSpan.Zero, 0, []) { Source = new(Captured) };
    }

    private static (double Milliseconds, long AllocatedBytes) Measure(int files, ScanResult fixture, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var measured = NtfsPersonalTimingDriver.MeasureFast(RootPath, token, (_, _, _) => fixture);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Require(ReferenceEquals(measured.Result.Root, fixture.Root) &&
                measured.Result.Root.FileCount == files &&
                measured.Result.Root.Size == fixture.Root.Size &&
                measured.Result.Root.AllocatedSize == fixture.Root.AllocatedSize &&
                measured.Result.Source == fixture.Source &&
                measured.Result.FastScanFallback == null && measured.Result.Checkpoint == null &&
                measured.PublicationValidation >= TimeSpan.Zero && allocated >= 0);
        return (measured.PublicationValidation.TotalMilliseconds, allocated);
    }

    private static void CheckBoundaries()
    {
        var good = Create(10, default);
        int calls = 0;
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        bool stopped = false;
        try { NtfsPersonalTimingDriver.MeasureFast(RootPath, cancelled.Token, (_, _, _) => { calls++; return good; }); }
        catch (OperationCanceledException) { stopped = true; }
        Require(stopped && calls == 0);

        var bad = Create(10, default);
        bad.Root.Incomplete = true;
        bool rejected = false;
        try { NtfsPersonalTimingDriver.MeasureFast(RootPath, default, (_, _, _) => bad); }
        catch (FastScanUnavailableException error) { rejected = error.Code == FastScanWireError.ProtocolError; }
        Require(rejected);

        var excluded = Create(10, default);
        excluded.Root.Incomplete = true;
        excluded = excluded with
        {
            Skipped = 1,
            Issues = [new(Path.Join(RootPath, "test-link"), NtfsReparsePolicy.Reason)],
            Source = new(Captured, 1)
        };
        var accepted = NtfsPersonalTimingDriver.MeasureFast(RootPath, default, (_, _, _) => excluded);
        Require(ReferenceEquals(accepted.Result.Root, excluded.Root) && accepted.Result.Skipped == 1);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("SyntheticPublicationTiming");
    }
}

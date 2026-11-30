using System.Diagnostics;
using System.Text.Json;

namespace DiskAtlas;

// Synthetic-only, non-default sender comparison. The same immutable tree and
// byte sink are used for both branches; this is not a product scan benchmark.
internal static class FastScanCompactPreflightTiming
{
    private static readonly DateTimeOffset Captured = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);
    private readonly record struct Sample(double FirstWriteMs, double TotalMs, long AllocatedBytes, int Gen0, int Gen1, int Gen2, long WireBytes);

    internal static int Run()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        foreach (int files in new[] { 10_000, 100_000 })
        {
            deadline.Token.ThrowIfCancellationRequested();
            var root = NtfsSyntheticPipelineTiming.BuildTree(files + 101, deadline.Token);
            _ = Measure(root, false, deadline.Token);
            _ = Measure(root, true, deadline.Token);
            var legacy = new List<Sample>(4);
            var candidate = new List<Sample>(4);
            // ABBA/BAAB balances warm-cache and allocation order without
            // pretending that the samples are independent machines or disks.
            foreach (bool compact in new[] { false, true, true, false, true, false, false, true })
            {
                var sample = Measure(root, compact, deadline.Token);
                (compact ? candidate : legacy).Add(sample);
            }
            Require(legacy.Count == 4 && candidate.Count == 4 &&
                legacy.All(s => s.WireBytes == legacy[0].WireBytes) &&
                candidate.All(s => s.WireBytes == legacy[0].WireBytes));
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                kind = "ntfs_compact_preflight_timing_v1",
                files, samples_per_mode = 4, order = "ABBA_BAAB", wire_bytes = legacy[0].WireBytes,
                legacy_first_write_ms = Stats(legacy.Select(s => s.FirstWriteMs)),
                candidate_first_write_ms = Stats(candidate.Select(s => s.FirstWriteMs)),
                legacy_total_write_ms = Stats(legacy.Select(s => s.TotalMs)),
                candidate_total_write_ms = Stats(candidate.Select(s => s.TotalMs)),
                legacy_thread_allocated_bytes = Stats(legacy.Select(s => (double)s.AllocatedBytes)),
                candidate_thread_allocated_bytes = Stats(candidate.Select(s => (double)s.AllocatedBytes)),
                legacy_gc_collections = new { gen0 = legacy.Sum(s => s.Gen0), gen1 = legacy.Sum(s => s.Gen1), gen2 = legacy.Sum(s => s.Gen2) },
                candidate_gc_collections = new { gen0 = candidate.Sum(s => s.Gen0), gen1 = candidate.Sum(s => s.Gen1), gen2 = candidate.Sum(s => s.Gen2) },
                memory_stream_only = true, synthetic_only = true, product_default_changed = false,
                peak_memory_measured = false, vss_cleanup_measured = false, personal_volume_accessed = false
            }));
        }
        Console.WriteLine("PASS compact preflight timing: balanced synthetic-only samples; no product speed claim");
        return 0;
    }

    private static Sample Measure(DiskEntry root, bool compact, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var sink = new FirstWriteSink();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
        long start = Stopwatch.GetTimestamp();
        if (compact) FastScanWire.WriteResultCompactCandidate(sink, root, TimeSpan.Zero, Captured, token);
        else FastScanWire.WriteResult(sink, root, TimeSpan.Zero, Captured, token);
        long end = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Require(sink.FirstWriteTimestamp >= start && sink.FirstWriteTimestamp <= end && sink.Length > 0);
        return new(Ms(sink.FirstWriteTimestamp - start), Ms(end - start), bytes,
            GC.CollectionCount(0) - gen0, GC.CollectionCount(1) - gen1, GC.CollectionCount(2) - gen2, sink.Length);
    }

    private static double Ms(long ticks) => Math.Round(ticks * 1000.0 / Stopwatch.Frequency, 4);
    private static object Stats(IEnumerable<double> source)
    {
        double[] values = source.Order().ToArray(); Require(values.Length == 4);
        return new { median = Math.Round((values[1] + values[2]) / 2, 4), min = values[0], max = values[3] };
    }
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Synthetic timing invariant failed");
    }

    private sealed class FirstWriteSink : Stream
    {
        private readonly MemoryStream inner = new();
        internal long FirstWriteTimestamp { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (count > 0 && FirstWriteTimestamp == 0) FirstWriteTimestamp = Stopwatch.GetTimestamp();
            inner.Write(buffer, offset, count);
        }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (!buffer.IsEmpty && FirstWriteTimestamp == 0) FirstWriteTimestamp = Stopwatch.GetTimestamp();
            inner.Write(buffer);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}

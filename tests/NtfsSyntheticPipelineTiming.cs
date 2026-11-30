using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

// Test-only, in-memory metadata and a same-process local pipe. It never opens a
// volume, creates a snapshot, launches a helper, or reads a selected directory.
internal static class NtfsSyntheticPipelineTiming
{
    private const string RootPath = @"B:\AsukaLens-Synthetic";
    private const int DirectoryCount = 100;
    private const int Samples = 3;
    private const int MaximumSyntheticWireBytes = 16 * 1024 * 1024;
    private static readonly DateTime Modified = new(2020, 2, 3, 4, 5, 6, DateTimeKind.Utc);
    private static readonly DateTimeOffset Captured = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    internal static int Run()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        CheckFailureAndCancellation();
        Warmup(token);
        foreach (int files in new[] { 10_000, 100_000 })
        {
            int nodes = files + DirectoryCount + 1;
            DiskEntry tree = BuildTree(nodes, token);
            var cleanup = new double[Samples];
            var writer = new double[Samples];
            var transfer = new double[Samples];
            var reader = new double[Samples];
            int wireBytes = -1;
            int wireFrames = -1;
            byte[]? truncationSource = null;
            for (int sample = 0; sample < Samples; sample++)
            {
                token.ThrowIfCancellationRequested();
                var cleanupFixture = new SyntheticCleanupFixture();
                long before = Stopwatch.GetTimestamp();
                bool cleaned = cleanupFixture.Close();
                cleanup[sample] = Milliseconds(before);
                Require(cleaned && cleanupFixture.CursorsClosed == 2 && cleanupFixture.SessionsClosed == 1,
                    "synthetic cleanup");

                before = Stopwatch.GetTimestamp();
                using var encoded = new MemoryStream();
                FastScanWire.WriteResult(encoded, tree, TimeSpan.Zero, Captured, token);
                byte[] bytes = encoded.ToArray(); // The writer timing includes this copy.
                writer[sample] = Milliseconds(before);
                // The benchmark keeps encoded, received and decoded trees at once.
                Require(bytes.Length > 0 && bytes.Length <= MaximumSyntheticWireBytes, "synthetic wire byte budget");
                if (wireBytes < 0) wireBytes = bytes.Length;
                Require(wireBytes == bytes.Length, "stable wire length");
                int frames = CountFrames(bytes);
                if (wireFrames < 0) wireFrames = frames;
                Require(wireFrames == frames, "stable frame count");

                byte[] arrived = new byte[bytes.Length];
                using (var pair = ConnectedPipe.Open(token))
                {
                    before = Stopwatch.GetTimestamp();
                    int received = CopyFrames(pair.Server, pair.Client, bytes, bytes.Length, arrived, token);
                    transfer[sample] = Milliseconds(before);
                    Require(received == bytes.Length && arrived.AsSpan().SequenceEqual(bytes), "complete pipe transfer");
                }

                before = Stopwatch.GetTimestamp();
                using var input = new MemoryStream(arrived, writable: false);
                var result = new FastScanWireReader(input, RootPath).Read(token);
                reader[sample] = Milliseconds(before);
                Require(result is { Kind: FastScanWireEventKind.Completed, CleanupConfirmed: true } &&
                    result.Result?.Root is { } root && root.FileCount == files &&
                    root.FolderCount == DirectoryCount && root.Size == tree.Size &&
                    root.AllocatedSize == tree.AllocatedSize, "decoded totals");

                if (sample == Samples - 1)
                    truncationSource = bytes;
            }

            // Keep failure-path traffic outside all timed samples so it cannot
            // perturb subsequent samples through GC or warmed pipe buffers.
            byte[] completeBytes = truncationSource ?? throw new InvalidOperationException("Synthetic pipeline check failed: truncation source");
            Require(completeBytes.Length > 0, "truncation source");
            CheckTruncation(completeBytes, token);

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                kind = "ntfs_synthetic_pipeline_v1",
                nodes,
                files,
                directories = DirectoryCount,
                wire_bytes = wireBytes,
                wire_frames = wireFrames,
                samples = Samples,
                simulated_cleanup_ms = Stats(cleanup),
                writer_prevalidate_encode_copy_ms = Stats(writer),
                same_process_pipe_copy_ms = Stats(transfer),
                reader_decode_validate_ms = Stats(reader),
                writer_includes_memory_stream_to_array = true,
                synthetic_cleanup_cases_verified = true,
                pre_cancel_rejected = true,
                truncated_transfer_rejected = true,
                vss_cleanup_measured = false,
                production_streaming_measured = false,
                stages_additive = false
            }));
        }
        Console.WriteLine("PASS NTFS synthetic pipeline: cleanup/failure/cancel/truncation; no volume or VSS");
        return 0;
    }

    internal static DiskEntry BuildTree(int nodes, CancellationToken token)
    {
        int files = nodes - DirectoryCount - 1, next = 0;
        var root = new DiskEntry(RootPath, true)
        {
            Storage = Storage(5, -1, 0), Modified = Modified, FolderCount = DirectoryCount, FileCount = files
        };
        for (int group = 0; group < DirectoryCount; group++)
        {
            token.ThrowIfCancellationRequested();
            var directory = DiskEntry.FromName($"group-{group:D3}", true, root, "文件夹");
            directory.Storage = Storage((ulong)(6 + group), -1, 0);
            directory.Modified = Modified;
            root.MutableChildren.Add(directory);
            int count = files / DirectoryCount + (group < files % DirectoryCount ? 1 : 0);
            for (int local = 0; local < count; local++)
            {
                token.ThrowIfCancellationRequested();
                int ordinal = next++, logical = ordinal % 10 == 0 ? 32 : ordinal % 10 == 1 ? 0 : 1024;
                long allocated = logical == 1024 ? 4096 : 0;
                var file = DiskEntry.FromName($"f{ordinal:D6}.dat", false, directory, ".dat");
                file.Storage = Storage((ulong)(106 + ordinal), logical, allocated);
                file.Modified = Modified;
                file.Size = logical;
                file.FileCount = 1;
                directory.MutableChildren.Add(file);
                directory.Size += logical;
                root.Size += logical;
            }
            directory.FileCount = count;
        }
        Require(next == files, "synthetic node count");
        StorageMetrics.Calculate(root, token);
        return root;
    }

    private static void Warmup(CancellationToken token)
    {
        DiskEntry tree = BuildTree(DirectoryCount + 11, token);
        var cleanupFixture = new SyntheticCleanupFixture();
        Require(cleanupFixture.Close() && cleanupFixture.CursorsClosed == 2 &&
            cleanupFixture.SessionsClosed == 1, "warmup cleanup");
        using var encoded = new MemoryStream();
        FastScanWire.WriteResult(encoded, tree, TimeSpan.Zero, Captured, token);
        byte[] bytes = encoded.ToArray(), arrived = new byte[bytes.Length];
        using (var pair = ConnectedPipe.Open(token))
            Require(CopyFrames(pair.Server, pair.Client, bytes, bytes.Length, arrived, token) == bytes.Length &&
                arrived.AsSpan().SequenceEqual(bytes), "warmup transfer");
        using var input = new MemoryStream(arrived, writable: false);
        Require(new FastScanWireReader(input, RootPath).Read(token) is
            { Kind: FastScanWireEventKind.Completed, CleanupConfirmed: true }, "warmup reader");
    }

    private static FileStorageInfo Storage(ulong slot, long logical, long allocated) =>
        new(new FileIdentity(41, (3UL << 48) | slot, 0), allocated, 1, false, logical, Modified);

    private sealed class SyntheticCleanupFixture
    {
        private readonly HashSet<IDisposable> tracked;
        private readonly Func<bool> closeSession;
        internal int CursorsClosed { get; private set; }
        internal int SessionsClosed { get; private set; }

        internal SyntheticCleanupFixture()
        {
            tracked = new HashSet<IDisposable>
            {
                new ActionDisposable(() => CursorsClosed++),
                new ActionDisposable(() => CursorsClosed++)
            };
            closeSession = () => { SessionsClosed++; return true; };
        }

        internal bool Close()
        {
            bool confirmed = NtfsPersonalSnapshotSource.CloseTrackedCursorsAndSession(tracked, closeSession);
            return confirmed && tracked.Count == 0;
        }
    }

    private static void CheckFailureAndCancellation()
    {
        int closed = 0;
        var tracked = new HashSet<IDisposable> { new ActionDisposable(() => closed++) };
        bool confirmed = NtfsPersonalSnapshotSource.CloseTrackedCursorsAndSession(tracked, () => false);
        Require(!confirmed && closed == 1 && tracked.Count == 0, "uncertain cleanup");
        using var failed = new MemoryStream();
        FastScanWire.WriteFailure(failed, FastScanWireError.CleanupUnconfirmed, false);
        failed.Position = 0;
        Require(new FastScanWireReader(failed, RootPath).Read() is
            { Kind: FastScanWireEventKind.Failure, CleanupConfirmed: false }, "uncertain cleanup never completes");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var empty = new MemoryStream();
        bool rejected = false;
        try { FastScanWire.WriteResult(empty, BuildTree(DirectoryCount + 2, default), TimeSpan.Zero, Captured, cancelled.Token); }
        catch (OperationCanceledException) { rejected = true; }
        Require(rejected && empty.Length == 0, "pre-cancel never publishes");
    }

    private static void CheckTruncation(byte[] encoded, CancellationToken token)
    {
        byte[] arrived = new byte[encoded.Length];
        using (var pair = ConnectedPipe.Open(token))
        {
            int received = CopyFrames(pair.Server, pair.Client, encoded, encoded.Length / 2, arrived, token);
            Require(received == encoded.Length / 2, "truncated byte count");
        }
        using var input = new MemoryStream(arrived, 0, encoded.Length / 2, writable: false);
        bool rejected = false;
        try { _ = new FastScanWireReader(input, RootPath).Read(token); }
        catch (FastScanWireException) { rejected = true; }
        Require(rejected, "truncated transfer cannot complete");
    }

    private static int CopyFrames(Stream destinationPipe, Stream sourcePipe, byte[] source,
        int limit, byte[] destination, CancellationToken token)
    {
        var reading = ReadUntilClosed(destinationPipe, destination, token);
        var writing = WriteFrames(sourcePipe, source, limit, token);
        Task.WhenAll(reading, writing).GetAwaiter().GetResult();
        return reading.GetAwaiter().GetResult();
    }

    private static async Task<int> ReadUntilClosed(Stream pipe, byte[] destination, CancellationToken token)
    {
        int received = 0;
        while (received < destination.Length)
        {
            int count = await pipe.ReadAsync(destination.AsMemory(received), token).ConfigureAwait(false);
            if (count == 0) break;
            received += count;
        }
        return received;
    }

    private static async Task WriteFrames(Stream pipe, byte[] source, int limit, CancellationToken token)
    {
        try
        {
            int at = 0;
            while (at < limit)
            {
                token.ThrowIfCancellationRequested();
                Require(at <= source.Length - 12, "frame header");
                int payload = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(at + 8, 4));
                Require(payload is >= 0 and <= FastScanWire.MaximumFrameBytes &&
                    at <= source.Length - 12 - payload, "frame size");
                int count = Math.Min(12 + payload, limit - at);
                await pipe.WriteAsync(source.AsMemory(at, count), token).ConfigureAwait(false);
                await pipe.FlushAsync(token).ConfigureAwait(false);
                at += count;
            }
        }
        finally { pipe.Dispose(); }
    }

    private static int CountFrames(byte[] source)
    {
        int at = 0, frames = 0;
        while (at < source.Length)
        {
            Require(at <= source.Length - 12, "count frame header");
            int payload = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(at + 8, 4));
            Require(payload is >= 0 and <= FastScanWire.MaximumFrameBytes &&
                at <= source.Length - 12 - payload, "count frame size");
            at += 12 + payload;
            frames++;
        }
        Require(at == source.Length, "count complete frames");
        return frames;
    }

    private static double Milliseconds(long start) =>
        Stopwatch.GetElapsedTime(start).TotalMilliseconds;

    private static object Stats(double[] values)
    {
        var sorted = values.Order().ToArray();
        return new { median = sorted[1], min = sorted[0], max = sorted[2] };
    }

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException("Synthetic pipeline check failed: " + reason);
    }

    private sealed class ActionDisposable(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private sealed class ConnectedPipe : IDisposable
    {
        internal NamedPipeServerStream Server { get; }
        internal NamedPipeClientStream Client { get; }
        private readonly CancellationTokenRegistration closeOnCancel;

        private ConnectedPipe(NamedPipeServerStream server, NamedPipeClientStream client,
            CancellationToken token)
        {
            Server = server; Client = client;
            closeOnCancel = token.Register(() => { try { client.Dispose(); } catch { } try { server.Dispose(); } catch { } });
        }

        internal static ConnectedPipe Open(CancellationToken token)
        {
            string name = "AsukaLens.Ntfs." + Guid.NewGuid().ToString("N");
            var server = FastScanBridge.CreatePipe(name);
            NamedPipeClientStream? client = null;
            ConnectedPipe? pair = null;
            try
            {
                client = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                    PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
                pair = new ConnectedPipe(server, client, token);
                var accepting = server.WaitForConnectionAsync(token);
                client.ConnectAsync(token).GetAwaiter().GetResult();
                accepting.GetAwaiter().GetResult();
                return pair;
            }
            catch
            {
                if (pair != null) pair.Dispose();
                else { client?.Dispose(); server.Dispose(); }
                throw;
            }
        }

        public void Dispose()
        {
            closeOnCancel.Dispose();
            Client.Dispose();
            Server.Dispose();
        }
    }
}

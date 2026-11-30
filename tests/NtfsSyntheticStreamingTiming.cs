using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace DiskAtlas;

// Test-apphost-only, same-user child. The fixture is wholly in memory: no
// selected directory, volume, snapshot, elevated helper or product wire change.
internal static class NtfsSyntheticStreamingTiming
{
    internal const string ParentArgument = "--ntfs-synthetic-streaming-timing";
    internal const string WorkerArgument = "--ntfs-synthetic-streaming-worker";
    private const string RootPath = @"B:\AsukaLens-Synthetic";
    private const int Directories = 100;
    private const int Samples = 3;
    private const int MaximumWireBytes = 16 * 1024 * 1024;
    private const string Success = "success";
    private const string Truncated = "truncated";
    private const string FailedCleanup = "failed-cleanup";
    private const string Cancelled = "cancelled";
    private static readonly DateTimeOffset Captured = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    internal static bool IsWorkerRequest(string[] args) => args.Length > 0 && args[0] == WorkerArgument;

    internal static int Run()
    {
        Require(FastScanBridge.IsTimingHost(Environment.ProcessPath, Assembly.GetEntryAssembly()?.GetName().Name), "test apphost");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var rows = new List<object>();
        foreach (int files in new[] { 10_000, 100_000 })
        {
            var writer = new double[Samples];
            var pipeCalls = new double[Samples];
            var reader = new double[Samples];
            var readCalls = new double[Samples];
            var overlap = new double[Samples];
            long bytes = -1;
            for (int sample = 0; sample < Samples; sample++)
            {
                var result = RunOne(files, Success, deadline.Token);
                Require(result.Writer != null, "worker summary");
                var worker = result.Writer;
                if (bytes < 0) bytes = worker.Bytes;
                Require(bytes == worker.Bytes, "stable wire length");
                writer[sample] = Ms(worker.WriterEnd - worker.WriterStart);
                pipeCalls[sample] = Ms(worker.WriteTicks + worker.FlushTicks);
                reader[sample] = Ms(result.ReaderEnd - result.ReaderStart);
                readCalls[sample] = Ms(result.ReadTicks);
                overlap[sample] = Ms(Math.Max(0, Math.Min(worker.WriterEnd, result.ReaderEnd) -
                    Math.Max(worker.WriterStart, result.ReaderStart)));
            }
            rows.Add(new
            {
                kind = "ntfs_synthetic_streaming_v1",
                files, directories = Directories, samples = Samples, wire_bytes = bytes,
                writer_total_ms = Stats(writer), writer_pipe_write_flush_calls_ms = Stats(pipeCalls),
                reader_total_ms = Stats(reader), reader_pipe_read_calls_ms = Stats(readCalls),
                writer_reader_overlap_ms = Stats(overlap),
                same_user_child = true, actual_wire_codec = true, concurrent_streaming = true,
                pipe_calls_include_blocking = true, pipe_calls_are_not_pure_transfer = true,
                writer_reader_times_overlap = true, stages_additive = false,
                production_streaming_measured = false, vss_cleanup_measured = false,
                elevation_measured = false, personal_volume_accessed = false
            });
        }

        // Invalid terminal paths run after timing so they cannot warm or perturb
        // one of the three samples. None may publish a completed result.
        RunOne(10_000, FailedCleanup, deadline.Token);
        RunOne(10_000, Cancelled, deadline.Token);
        RunOne(10_000, Truncated, deadline.Token);
        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();
        bool rejected = false;
        try { RunOne(10_000, Success, preCancelled.Token); }
        catch (OperationCanceledException) { rejected = true; }
        Require(rejected, "pre-cancel before pipe or child");
        CheckWorkerArguments();
        CheckOutputLimit();

        foreach (var row in rows) Console.WriteLine(JsonSerializer.Serialize(row));
        Console.WriteLine("PASS NTFS synthetic cross-process streaming: completion/failure/cancel/truncation; no volume or VSS");
        return 0;
    }

    internal static int RunWorker(string[] args)
    {
        if (args.Length != 6 || args[0] != WorkerArgument || !FastScanBridge.IsTimingHost(Environment.ProcessPath,
                Assembly.GetEntryAssembly()?.GetName().Name) || !FastScanBridge.ValidPipeName(args[1]) ||
            !int.TryParse(args[2], out int parentId) || parentId <= 0 ||
            !long.TryParse(args[3], out long parentTicks) || parentTicks <= 0 ||
            !int.TryParse(args[4], out int files) || files is not (10_000 or 100_000) ||
            args[5] is not (Success or FailedCleanup or Cancelled or Truncated)) return 2;
        try
        {
            using var parent = Process.GetProcessById(parentId);
            string own = Environment.ProcessPath ?? "";
            if (parent.StartTime.ToUniversalTime().Ticks != parentTicks ||
                !string.Equals(parent.MainModule?.FileName, own, StringComparison.OrdinalIgnoreCase)) return 2;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            // Build the fixture before connecting. Otherwise the parent's
            // measured reader interval includes this unrelated setup time.
            DiskEntry? tree = args[5] is Success or Truncated
                ? NtfsSyntheticPipelineTiming.BuildTree(files + Directories + 1, timeout.Token)
                : null;
            timeout.Token.ThrowIfCancellationRequested();
            using var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            pipe.Connect(10_000);
            if (!FastScanBridge.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint serverPid) || serverPid != parentId)
                return 2;
            using var close = timeout.Token.Register(() => { try { pipe.Dispose(); } catch { } });
            switch (args[5])
            {
                case FailedCleanup:
                    FastScanWire.WriteFailure(pipe, FastScanWireError.CleanupUnconfirmed, false, timeout.Token);
                    return 0;
                case Cancelled:
                    FastScanWire.WriteFailure(pipe, FastScanWireError.Cancelled, true, timeout.Token);
                    return 0;
            }
            Require(tree != null, "synthetic tree prepared");
            if (args[5] == Truncated)
            {
                using var encoded = new MemoryStream();
                FastScanWire.WriteResult(encoded, tree, TimeSpan.Zero, Captured, timeout.Token);
                byte[] bytes = encoded.ToArray();
                Require(bytes.Length is > 1 and <= MaximumWireBytes, "truncated fixture budget");
                pipe.Write(bytes.AsSpan(0, bytes.Length - 1));
                pipe.Flush();
                return 0;
            }
            using var meter = new WriteMeter(pipe);
            long start = Stopwatch.GetTimestamp();
            FastScanWire.WriteResult(meter, tree, TimeSpan.Zero, Captured, timeout.Token);
            long end = Stopwatch.GetTimestamp();
            Require(meter.Bytes is > 0 and <= MaximumWireBytes && meter.WriteCalls > 0 &&
                meter.FlushCalls > 0 && meter.FirstWrite >= start && meter.LastWrite <= end &&
                meter.WriteTicks + meter.FlushTicks <= end - start, "writer measurement");
            Console.WriteLine(JsonSerializer.Serialize(new WorkerReport("ntfs_synthetic_stream_worker_v1", files,
                Stopwatch.Frequency, start, end, meter.FirstWrite, meter.LastWrite,
                meter.WriteTicks, meter.FlushTicks, meter.Bytes, meter.WriteCalls, meter.FlushCalls)));
            return 0;
        }
        catch
        {
            // This worker has no private source; still avoid exception text or paths.
            Console.Error.WriteLine("FAIL synthetic stream worker");
            return 2;
        }
    }

    private static Probe RunOne(int files, string mode, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        string pipeName = "AsukaLens.Ntfs." + Guid.NewGuid().ToString("N");
        using var server = FastScanBridge.CreatePipe(pipeName);
        using var close = token.Register(() => { try { server.Dispose(); } catch { } });
        using var parent = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        start.ArgumentList.Add(WorkerArgument);
        start.ArgumentList.Add(pipeName);
        start.ArgumentList.Add(parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(files.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(mode);
        Process? child = null;
        Task<string>? output = null;
        try
        {
            child = Process.Start(start) ?? throw new InvalidOperationException("synthetic child start");
            output = ReadBoundedOutput(child.StandardOutput.BaseStream, token);
            var connected = server.WaitForConnectionAsync(token);
            Require(connected.Wait(TimeSpan.FromSeconds(25), token), "synthetic child connect timeout");
            connected.GetAwaiter().GetResult();
            Require(FastScanBridge.GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) && pid == child.Id,
                "synthetic child identity");

            using var meter = new ReadMeter(server);
            long readerStart = Stopwatch.GetTimestamp();
            FastScanWireEvent? message = null;
            bool malformed = false;
            try { message = new FastScanWireReader(meter, RootPath).Read(token); }
            catch (FastScanWireException) when (mode == Truncated) { malformed = true; }
            long readerEnd = Stopwatch.GetTimestamp();
            token.ThrowIfCancellationRequested();
            if (mode == Success)
            {
                Require(message is { Kind: FastScanWireEventKind.Completed, CleanupConfirmed: true } &&
                    message.Result?.Root is { } root && root.FileCount == files && root.FolderCount == Directories &&
                    root.Size == (long)(files / 10) * (32 + 8 * 1024) &&
                    root.AllocatedSize == (long)(files / 10) * 8 * 4096 && root.UnknownAllocationFiles == 0,
                    "streamed totals");
            }
            else if (mode == FailedCleanup)
                Require(message is { Kind: FastScanWireEventKind.Failure, Error: FastScanWireError.CleanupUnconfirmed,
                    CleanupConfirmed: false }, "cleanup failure terminal");
            else if (mode == Cancelled)
                Require(message is { Kind: FastScanWireEventKind.Failure, Error: FastScanWireError.Cancelled,
                    CleanupConfirmed: true }, "cancel terminal");
            else Require(malformed && message == null, "truncated transfer rejected");

            child.WaitForExitAsync(token).GetAwaiter().GetResult();
            string stdout = output.GetAwaiter().GetResult();
            Require(child.ExitCode == 0, "synthetic child exited");
            if (mode != Success)
            {
                Require(stdout.Length == 0, "failure emitted no timing");
                return new(null, readerStart, readerEnd, meter.ReadTicks);
            }
            Require(Encoding.UTF8.GetByteCount(stdout) is > 0 and <= 2048, "bounded worker report");
            var worker = JsonSerializer.Deserialize<WorkerReport>(stdout.Trim());
            Require(worker is { Kind: "ntfs_synthetic_stream_worker_v1" } && worker.Files == files &&
                worker.Frequency == Stopwatch.Frequency && worker.WriterStart > 0 &&
                worker.FirstWrite >= worker.WriterStart && worker.LastWrite <= worker.WriterEnd &&
                worker.WriterEnd >= worker.WriterStart && worker.Bytes == meter.Bytes &&
                worker.Bytes is > 0 and <= MaximumWireBytes && worker.WriteCalls > 0 &&
                worker.FlushCalls > 0 && worker.WriteTicks >= 0 && worker.FlushTicks >= 0 &&
                worker.WriteTicks + worker.FlushTicks <= worker.WriterEnd - worker.WriterStart &&
                meter.ReadTicks >= 0 && meter.ReadTicks <= readerEnd - readerStart,
                "cross-process report contract");
            return new(worker, readerStart, readerEnd, meter.ReadTicks);
        }
        finally
        {
            server.Dispose();
            if (child != null)
            {
                try { if (!child.HasExited) child.Kill(entireProcessTree: true); } catch { }
                try { child.WaitForExit(5000); } catch { }
                child.Dispose();
            }
            if (output is { IsFaulted: true }) _ = output.Exception;
        }
    }

    private static async Task<string> ReadBoundedOutput(Stream stream, CancellationToken token)
    {
        byte[] buffer = new byte[2049];
        int received = 0;
        while (true)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(received), token).ConfigureAwait(false);
            if (count == 0) break;
            received += count;
            if (received == buffer.Length) throw new InvalidDataException("synthetic stdout budget");
        }
        return Encoding.UTF8.GetString(buffer, 0, received);
    }

    private static void CheckWorkerArguments()
    {
        string validName = "AsukaLens.Ntfs." + new string('a', 32);
        Require(RunWorker([WorkerArgument]) == 2 &&
            RunWorker([WorkerArgument, "wrong", "1", "1", "10000", Success]) == 2 &&
            RunWorker([WorkerArgument, validName, "1", "1", "10001", Success]) == 2 &&
            RunWorker([WorkerArgument, validName, "1", "1", "10000", "unknown"]) == 2 &&
            RunWorker([WorkerArgument, validName, "0", "1", "10000", Success]) == 2,
            "strict synthetic worker arguments");
    }

    private static void CheckOutputLimit()
    {
        using var exact = new MemoryStream(new byte[2048], writable: false);
        Require(ReadBoundedOutput(exact, default).GetAwaiter().GetResult().Length == 2048,
            "exact worker output budget");
        using var oversized = new MemoryStream(new byte[2049], writable: false);
        bool rejected = false;
        try { _ = ReadBoundedOutput(oversized, default).GetAwaiter().GetResult(); }
        catch (InvalidDataException) { rejected = true; }
        Require(rejected, "excess worker output rejected");
    }

    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    private static object Stats(double[] values)
    {
        var sorted = values.Order().ToArray();
        return new { median = sorted[1], min = sorted[0], max = sorted[2] };
    }
    private static void Require([DoesNotReturnIf(false)] bool condition, string reason)
    { if (!condition) throw new InvalidOperationException("Synthetic stream check failed: " + reason); }

    private sealed record WorkerReport(string Kind, int Files, long Frequency, long WriterStart, long WriterEnd,
        long FirstWrite, long LastWrite, long WriteTicks, long FlushTicks, long Bytes, int WriteCalls, int FlushCalls);
    private sealed record Probe(WorkerReport? Writer, long ReaderStart, long ReaderEnd, long ReadTicks);

    private sealed class ReadMeter(Stream inner) : Stream
    {
        internal long Bytes { get; private set; }
        internal long ReadTicks { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            long start = Stopwatch.GetTimestamp();
            int read;
            try { read = inner.Read(buffer); }
            finally { ReadTicks += Stopwatch.GetTimestamp() - start; }
            Require(read >= 0 && Bytes <= MaximumWireBytes - read, "pipe read byte budget");
            Bytes += read;
            return read;
        }
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class WriteMeter(Stream inner) : Stream
    {
        internal long Bytes { get; private set; }
        internal long WriteTicks { get; private set; }
        internal long FlushTicks { get; private set; }
        internal long FirstWrite { get; private set; }
        internal long LastWrite { get; private set; }
        internal int WriteCalls { get; private set; }
        internal int FlushCalls { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Require(Bytes <= MaximumWireBytes - buffer.Length, "pipe write byte budget");
            long start = Stopwatch.GetTimestamp();
            if (FirstWrite == 0) FirstWrite = start;
            try { inner.Write(buffer); }
            finally { long end = Stopwatch.GetTimestamp(); WriteTicks += end - start; LastWrite = end; }
            Bytes += buffer.Length;
            WriteCalls++;
        }
        public override void Flush()
        {
            long start = Stopwatch.GetTimestamp();
            try { inner.Flush(); }
            finally { FlushTicks += Stopwatch.GetTimestamp() - start; }
            FlushCalls++;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

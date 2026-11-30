using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace DiskAtlas;

// Test-apphost-only comparison. The 64 KiB wrapper changes only how identical
// protocol bytes are handed to a same-user pipe; product wire calls stay direct.
internal static class NtfsSyntheticBatchedPipeTiming
{
    internal const string ParentArgument = "--ntfs-synthetic-batched-pipe-timing";
    internal const string WorkerArgument = "--ntfs-synthetic-batched-pipe-worker";
    private const string RootPath = @"B:\AsukaLens-Synthetic";
    private const int BufferCapacity = 64 * 1024;
    private const int MaximumWireBytes = 16 * 1024 * 1024;
    private const int Directories = 100;
    private const string Legacy = "legacy";
    private const string Batched = "batched";
    private static readonly DateTimeOffset Captured = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    internal static bool IsWorkerRequest(string[] args) => args.Length > 0 && args[0] == WorkerArgument;

    internal static int Run()
    {
        Require(FastScanBridge.IsTimingHost(Environment.ProcessPath, Assembly.GetEntryAssembly()?.GetName().Name), "test apphost");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        CheckExactBytesAndFaults(deadline.Token);
        CheckWorkerArguments();
        foreach (int files in new[] { 10_000, 100_000 })
        {
            // ABBA then BAAB leaves four observations for each arm and makes
            // simple cache/order bias visible rather than hiding it in one run.
            string[] order = [Legacy, Batched, Batched, Legacy, Batched, Legacy, Legacy, Batched];
            var samples = new Dictionary<string, List<Observation>>(StringComparer.Ordinal)
            {
                [Legacy] = [], [Batched] = []
            };
            long wireBytes = -1;
            foreach (string mode in order)
            {
                Observation result = RunOne(files, mode, deadline.Token);
                Require(wireBytes == -1 || wireBytes == result.Worker.WireBytes, "same wire length");
                wireBytes = result.Worker.WireBytes;
                samples[mode].Add(result);
            }
            Require(samples[Legacy].Count == 4 && samples[Batched].Count == 4, "balanced samples");
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                kind = "ntfs_synthetic_batched_pipe_v1", files, directories = Directories,
                samples_each = 4, order = "ABBA-BAAB", wire_bytes = wireBytes,
                legacy = Summarize(samples[Legacy]), batched = Summarize(samples[Batched]),
                buffer_limit_bytes = BufferCapacity, same_user_private_pipe = true,
                exact_wire_bytes = true, concurrent_decode = true,
                product_default_changed = false, vss_cleanup_measured = false,
                elevation_measured = false, personal_volume_accessed = false,
                timing_is_exploratory = true
            }));
        }
        Console.WriteLine("PASS NTFS synthetic bounded pipe: byte parity, 4+4 samples, cancellation, fault and truncation; no volume or VSS");
        return 0;
    }

    internal static int RunWorker(string[] args)
    {
        if (args.Length != 6 || args[0] != WorkerArgument ||
            !FastScanBridge.IsTimingHost(Environment.ProcessPath, Assembly.GetEntryAssembly()?.GetName().Name) ||
            !FastScanBridge.ValidPipeName(args[1]) ||
            !int.TryParse(args[2], out int parentId) || parentId <= 0 ||
            !long.TryParse(args[3], out long parentTicks) || parentTicks <= 0 ||
            !int.TryParse(args[4], out int files) || files is not (10_000 or 100_000) ||
            args[5] is not (Legacy or Batched)) return 2;
        try
        {
            using var parent = Process.GetProcessById(parentId);
            string own = Environment.ProcessPath ?? "";
            if (parent.StartTime.ToUniversalTime().Ticks != parentTicks ||
                !string.Equals(parent.MainModule?.FileName, own, StringComparison.OrdinalIgnoreCase)) return 2;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            DiskEntry tree = NtfsSyntheticPipelineTiming.BuildTree(files + Directories + 1, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            using var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            pipe.Connect(10_000);
            if (!FastScanBridge.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint serverPid) || serverPid != parentId)
                return 2;
            using var close = timeout.Token.Register(() => { try { pipe.Dispose(); } catch { } });
            using var meter = new WriteMeter(pipe);
            using var batch = args[5] == Batched ? new BoundedWriter(meter) : null;
            long writerStart = Stopwatch.GetTimestamp();
            if (batch != null)
            {
                FastScanWire.WriteResult(batch, tree, TimeSpan.Zero, Captured, timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                batch.Complete();
            }
            else FastScanWire.WriteResult(meter, tree, TimeSpan.Zero, Captured, timeout.Token);
            long writerEnd = Stopwatch.GetTimestamp();
            Require(meter.WireBytes is > 0 and <= MaximumWireBytes && meter.WriteCalls > 0 &&
                meter.FirstWrite >= writerStart && meter.LastWrite <= writerEnd &&
                meter.WriteTicks <= writerEnd - writerStart &&
                (batch == null || batch.MaxBuffered <= BufferCapacity), "writer report");
            Console.WriteLine(JsonSerializer.Serialize(new WorkerReport("ntfs_synthetic_batched_worker_v1", files,
                args[5], Stopwatch.Frequency, writerStart, writerEnd, meter.FirstWrite, meter.LastWrite,
                meter.WireBytes, meter.WriteCalls, meter.WriteTicks, meter.FlushCalls,
                batch?.MaxBuffered ?? 0)));
            return 0;
        }
        catch
        {
            Console.Error.WriteLine("FAIL synthetic batch worker");
            return 2;
        }
    }

    private static Observation RunOne(int files, string mode, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        CancellationToken token = timeout.Token;
        string pipeName = "AsukaLens.Ntfs." + Guid.NewGuid().ToString("N");
        using var server = FastScanBridge.CreatePipe(pipeName);
        using var close = token.Register(() => { try { server.Dispose(); } catch { } });
        using var parent = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        foreach (string argument in new[]
        {
            WorkerArgument, pipeName,
            parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            files.ToString(System.Globalization.CultureInfo.InvariantCulture), mode
        }) start.ArgumentList.Add(argument);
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
            var message = new FastScanWireReader(meter, RootPath).Read(token);
            long readerEnd = Stopwatch.GetTimestamp();
            token.ThrowIfCancellationRequested();
            Require(message is { Kind: FastScanWireEventKind.Completed, CleanupConfirmed: true } &&
                message.Result?.Root is { } root && root.FileCount == files && root.FolderCount == Directories &&
                root.Size == (long)(files / 10) * (32 + 8 * 1024) &&
                root.AllocatedSize == (long)(files / 10) * 8 * 4096 && root.UnknownAllocationFiles == 0,
                "streamed totals");
            child.WaitForExitAsync(token).GetAwaiter().GetResult();
            string stdout = output.GetAwaiter().GetResult();
            Require(child.ExitCode == 0 && Encoding.UTF8.GetByteCount(stdout) is > 0 and <= 2048,
                "bounded worker report");
            var worker = JsonSerializer.Deserialize<WorkerReport>(stdout.Trim());
            Require(worker is { Kind: "ntfs_synthetic_batched_worker_v1" } && worker.Files == files &&
                worker.Mode == mode && worker.Frequency == Stopwatch.Frequency &&
                worker.WriterStart > 0 && worker.WriterEnd >= worker.WriterStart &&
                worker.FirstWrite >= worker.WriterStart && worker.LastWrite <= worker.WriterEnd &&
                worker.WireBytes == meter.Bytes && worker.WireBytes is > 0 and <= MaximumWireBytes &&
                worker.WriteCalls > 0 && worker.WriteTicks >= 0 &&
                worker.WriteTicks <= worker.WriterEnd - worker.WriterStart &&
                worker.MaxBuffered is >= 0 and <= BufferCapacity && meter.FirstRead >= readerStart &&
                meter.FirstRead <= readerEnd && readerEnd >= worker.WriterStart,
                "cross-process report contract");
            return new(worker, readerStart, readerEnd, meter.FirstRead);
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

    private static object Summarize(List<Observation> values) => new
    {
        delivery_ms = Stats(values.Select(v => Ms(v.ReaderEnd - v.Worker.WriterStart))),
        writer_ms = Stats(values.Select(v => Ms(v.Worker.WriterEnd - v.Worker.WriterStart))),
        reader_ms = Stats(values.Select(v => Ms(v.ReaderEnd - v.ReaderStart))),
        first_byte_from_writer_ms = Stats(values.Select(v => Ms(v.FirstRead - v.Worker.WriterStart))),
        underlying_write_calls = Stats(values.Select(v => (double)v.Worker.WriteCalls)),
        underlying_write_calls_ms = Stats(values.Select(v => Ms(v.Worker.WriteTicks))),
        max_buffered_bytes = values.Max(v => v.Worker.MaxBuffered)
    };
    private static object Stats(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        Require(sorted.Length == 4, "four ordered samples");
        return new { median = (sorted[1] + sorted[2]) / 2, min = sorted[0], max = sorted[3] };
    }
    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    private static void CheckExactBytesAndFaults(CancellationToken token)
    {
        foreach (int files in new[] { 10_000, 100_000 })
        {
            DiskEntry tree = NtfsSyntheticPipelineTiming.BuildTree(files + Directories + 1, token);
            using var direct = new MemoryStream();
            FastScanWire.WriteResult(direct, tree, TimeSpan.Zero, Captured, token);
            using var buffered = new MemoryStream();
            using (var batch = new BoundedWriter(buffered))
            {
                FastScanWire.WriteResult(batch, tree, TimeSpan.Zero, Captured, token);
                batch.Complete();
                Require(batch.MaxBuffered <= BufferCapacity, "bounded memory buffer");
            }
            Require(direct.Length is > 0 and <= MaximumWireBytes && direct.ToArray().AsSpan().SequenceEqual(buffered.ToArray()),
                "exact wire byte parity");
        }
        var smallTree = NtfsSyntheticPipelineTiming.BuildTree(Directories + 11, token);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        using var preCancelled = new MemoryStream();
        bool stopped = false;
        using (var batch = new BoundedWriter(preCancelled))
        {
            try { FastScanWire.WriteResult(batch, smallTree, TimeSpan.Zero, Captured, cancelled.Token); }
            catch (OperationCanceledException) { stopped = true; }
        }
        Require(stopped && preCancelled.Length == 0, "pre-cancel emits no wire bytes");
        using var faulty = new RejectingStream(128 * 1024);
        bool failed = false;
        using (var batch = new BoundedWriter(faulty))
        {
            try { FastScanWire.WriteResult(batch, NtfsSyntheticPipelineTiming.BuildTree(10_000 + Directories + 1, token),
                TimeSpan.Zero, Captured, token); batch.Complete(); }
            catch (FastScanWireException) { failed = true; }
            catch (IOException) { failed = true; }
        }
        Require(failed && faulty.Length > 0, "write fault observed");
        using var truncated = new MemoryStream(faulty.ToArray(), writable: false);
        bool rejected = false;
        try { _ = new FastScanWireReader(truncated, RootPath).Read(token); }
        catch (FastScanWireException) { rejected = true; }
        Require(rejected, "faulted write cannot decode as completion");
    }

    private static void CheckWorkerArguments()
    {
        string validName = "AsukaLens.Ntfs." + new string('a', 32);
        Require(RunWorker([WorkerArgument]) == 2 &&
            RunWorker([WorkerArgument, "wrong", "1", "1", "10000", Legacy]) == 2 &&
            RunWorker([WorkerArgument, validName, "1", "1", "10001", Batched]) == 2 &&
            RunWorker([WorkerArgument, validName, "1", "1", "10000", "unknown"]) == 2,
            "strict worker arguments");
    }

    private static async Task<string> ReadBoundedOutput(Stream stream, CancellationToken token)
    {
        byte[] buffer = new byte[2049]; int received = 0;
        while (true)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(received), token).ConfigureAwait(false);
            if (count == 0) break;
            received += count;
            if (received == buffer.Length) throw new InvalidDataException("synthetic stdout budget");
        }
        return Encoding.UTF8.GetString(buffer, 0, received);
    }
    private static void Require([DoesNotReturnIf(false)] bool condition, string reason)
    { if (!condition) throw new InvalidOperationException("Synthetic batch check failed: " + reason); }

    private sealed record WorkerReport(string Kind, int Files, string Mode, long Frequency,
        long WriterStart, long WriterEnd, long FirstWrite, long LastWrite, long WireBytes,
        int WriteCalls, long WriteTicks, int FlushCalls, int MaxBuffered);
    private sealed record Observation(WorkerReport Worker, long ReaderStart, long ReaderEnd, long FirstRead);

    private sealed class BoundedWriter(Stream inner) : Stream
    {
        private readonly byte[] buffer = new byte[BufferCapacity];
        private int count;
        private bool completed;
        internal int MaxBuffered { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !completed;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] value, int offset, int length) => throw new NotSupportedException();
        public override void Write(byte[] value, int offset, int length) => Write(value.AsSpan(offset, length));
        public override void Write(ReadOnlySpan<byte> value)
        {
            if (completed) throw new InvalidOperationException("completed batch");
            while (!value.IsEmpty)
            {
                int taken = Math.Min(value.Length, BufferCapacity - count);
                value[..taken].CopyTo(buffer.AsSpan(count));
                count += taken; MaxBuffered = Math.Max(MaxBuffered, count);
                value = value[taken..];
                if (count == BufferCapacity) Emit();
            }
        }
        public override void Flush() { /* Test-only: PipeStream.Flush has no effect in .NET 10. */ }
        internal void Complete()
        {
            if (completed) throw new InvalidOperationException("completed batch");
            Emit(); inner.Flush(); completed = true;
        }
        private void Emit()
        {
            if (count == 0) return;
            inner.Write(buffer.AsSpan(0, count));
            count = 0;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Array.Clear(buffer); count = 0; completed = true; }
            base.Dispose(disposing);
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private sealed class ReadMeter(Stream inner) : Stream
    {
        internal long Bytes { get; private set; }
        internal long FirstRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] value, int offset, int length) => Read(value.AsSpan(offset, length));
        public override int Read(Span<byte> value)
        {
            int read = inner.Read(value);
            Require(read >= 0 && Bytes <= MaximumWireBytes - read, "reader byte budget");
            if (read > 0 && FirstRead == 0) FirstRead = Stopwatch.GetTimestamp();
            Bytes += read; return read;
        }
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] value, int offset, int length) => throw new NotSupportedException();
    }

    private sealed class WriteMeter(Stream inner) : Stream
    {
        internal long WireBytes { get; private set; }
        internal long WriteTicks { get; private set; }
        internal long FirstWrite { get; private set; }
        internal long LastWrite { get; private set; }
        internal int WriteCalls { get; private set; }
        internal int FlushCalls { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] value, int offset, int length) => throw new NotSupportedException();
        public override void Write(byte[] value, int offset, int length) => Write(value.AsSpan(offset, length));
        public override void Write(ReadOnlySpan<byte> value)
        {
            Require(WireBytes <= MaximumWireBytes - value.Length, "writer byte budget");
            long began = Stopwatch.GetTimestamp();
            if (FirstWrite == 0) FirstWrite = began;
            try { inner.Write(value); }
            finally { WriteTicks += Stopwatch.GetTimestamp() - began; LastWrite = Stopwatch.GetTimestamp(); }
            WireBytes += value.Length; WriteCalls++;
        }
        public override void Flush() { FlushCalls++; inner.Flush(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private sealed class RejectingStream(long maximumBytes) : Stream
    {
        private readonly MemoryStream inner = new();
        internal byte[] ToArray() => inner.ToArray();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] value, int offset, int length) => throw new NotSupportedException();
        public override void Write(byte[] value, int offset, int length) => Write(value.AsSpan(offset, length));
        public override void Write(ReadOnlySpan<byte> value)
        {
            if (Length > maximumBytes - value.Length) throw new IOException("synthetic write rejection");
            inner.Write(value);
        }
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}

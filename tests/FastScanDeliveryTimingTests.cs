using System.Buffers.Binary;
using System.IO.Pipes;

namespace DiskAtlas;

// Test-host protocol checks use synthetic metadata and memory streams only.
// No volume, VSS snapshot, elevation, or selected directory is touched.
internal static class FastScanDeliveryTimingTests
{
    private const string RootPath = @"B:\AsukaLens-Synthetic";
    private static readonly DateTimeOffset Captured = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    internal static int Run()
    {
        int checks = 0;
        void Check(bool condition, string reason)
        {
            if (!condition)
            {
                Console.Error.WriteLine("Delivery timing check failed: " + reason);
                throw new InvalidOperationException("Delivery timing check failed: " + reason);
            }
            checks++;
        }
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (FastScanWireException) { checks++; return; }
            throw new InvalidOperationException("Delivery timing accepted invalid case: " + reason);
        }
        static byte[] Result(bool compact)
        {
            using var output = new MemoryStream();
            var root = NtfsSyntheticPipelineTiming.BuildTree(102, CancellationToken.None);
            if (compact) FastScanWire.WriteResultCompactCandidate(output, root, TimeSpan.Zero, Captured);
            else FastScanWire.WriteResult(output, root, TimeSpan.Zero, Captured);
            return output.ToArray();
        }
        static byte[] Timing(double cleanup = 2.5, double preflight = 3.25, double write = 4.75)
        {
            using var output = new MemoryStream();
            FastScanWire.WriteDeliveryTiming(output, cleanup, preflight, write, CancellationToken.None);
            return output.ToArray();
        }
        static byte[] Join(params byte[][] parts)
        {
            using var output = new MemoryStream();
            foreach (byte[] part in parts) output.Write(part);
            return output.ToArray();
        }
        FastScanWireReader Reader(byte[] data, bool measured = true) =>
            new(new MemoryStream(data, writable: false), RootPath, measureDelivery: measured);

        var legacy = Result(false);
        var compact = Result(true);
        Check(legacy.AsSpan().SequenceEqual(compact), "both writers keep the same result bytes");
        var timing = Timing();
        Check(timing.Length == 36 && BinaryPrimitives.ReadUInt16LittleEndian(timing.AsSpan(6)) ==
            (ushort)FastScanWire.Frame.DeliveryTiming, "fixed 24-byte metadata frame");
        foreach (byte[] result in new[] { legacy, compact })
        {
            var reader = Reader(Join(result, timing));
            var completed = reader.Read();
            Check(completed.Kind == FastScanWireEventKind.Completed && completed.CleanupConfirmed &&
                completed.Result?.Root.FileCount == 1 && completed.Result.Root.FolderCount == 100,
                "result validates before timing can be read");
            var measured = reader.ReadDeliveryTiming(CancellationToken.None);
            Check(measured is { SnapshotCleanupMs: 2.5, WriterPreflightMs: 3.25, WriterWriteMs: 4.75 } &&
                double.IsFinite(measured.ReceiverFrameReadMs) && measured.ReceiverFrameReadMs >= 0 &&
                double.IsFinite(measured.ReceiverDecodeMs) && measured.ReceiverDecodeMs >= 0,
                "five bounded numbers after complete result");
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "timing cannot be read twice");
            Reject(() => reader.Read(), "terminal result cannot be replayed");
        }

        {
            var reader = Reader(legacy);
            Check(reader.Read().Kind == FastScanWireEventKind.Completed, "missing timing still has a decodable result frame");
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "missing timing blocks test completion");
        }
        {
            var reader = Reader(Join(legacy, timing, timing));
            Check(reader.Read().Kind == FastScanWireEventKind.Completed, "duplicate fixture has result");
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "duplicate trailing frame is rejected before test completion");
        }
        {
            var reader = Reader(Join(legacy, timing), measured: false);
            Check(reader.Read().Kind == FastScanWireEventKind.Completed, "ordinary reader preserves result format");
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "ordinary reader rejects timing access");
            Reject(() => reader.Read(), "ordinary reader rejects read after terminal result");
        }
        {
            var reader = Reader(timing);
            Reject(() => reader.Read(), "timing cannot precede any result");
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "failed parse cannot expose timing");
        }
        {
            using var output = new MemoryStream();
            FastScanWire.WriteFailure(output, FastScanWireError.ReadFailed, true);
            var reader = Reader(Join(output.ToArray(), timing));
            Check(reader.Read().Kind == FastScanWireEventKind.Failure, "failure stays a failure");
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "failure cannot expose timing");
        }
        {
            var reader = Reader(Join(legacy[..^1], timing));
            Reject(() => reader.Read(), "truncated result cannot publish");
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "truncated result cannot expose timing");
        }
        foreach (double bad in new[] { -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 720_000.001 })
            for (int field = 0; field < 3; field++)
            {
                using var output = new MemoryStream();
                double[] values = [2.5, 3.25, 4.75]; values[field] = bad;
                Reject(() => FastScanWire.WriteDeliveryTiming(output, values[0], values[1], values[2], CancellationToken.None),
                    "writer rejects invalid duration");
                Check(output.Length == 0, "invalid timing writes no partial frame");
                byte[] changed = timing.ToArray();
                BinaryPrimitives.WriteInt64LittleEndian(changed.AsSpan(12 + field * 8), BitConverter.DoubleToInt64Bits(bad));
                var reader = Reader(Join(legacy, changed));
                Check(reader.Read().Kind == FastScanWireEventKind.Completed, "corrupt timing cannot change result payload");
                Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "reader rejects invalid duration");
            }
        {
            byte[] changed = timing.ToArray(); changed[0] ^= 1;
            var reader = Reader(Join(legacy, changed));
            _ = reader.Read();
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "corrupt frame magic");
        }
        foreach (int length in new[] { 0, 1, 11, 12, 35 })
        {
            var reader = Reader(Join(legacy, timing[..length]));
            _ = reader.Read();
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "truncated timing frame");
        }
        {
            byte[] changed = timing.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(8), 25);
            var reader = Reader(Join(legacy, changed, [0]));
            _ = reader.Read();
            Reject(() => reader.ReadDeliveryTiming(CancellationToken.None), "timing payload has no extra fields");
        }
        using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        {
            string pipeName = "AsukaLens.DeliverySynthetic." + Guid.NewGuid().ToString("N");
            using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var sender = Task.Run(() =>
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                client.Connect(5000);
                client.Write(legacy);
                client.Write(timing);
            }, deadline.Token);
            server.WaitForConnectionAsync(deadline.Token).GetAwaiter().GetResult();
            var reader = new FastScanWireReader(server, RootPath, measureDelivery: true);
            Check(reader.Read(deadline.Token).Kind == FastScanWireEventKind.Completed,
                "local pipe result decodes before timing trailer");
            var measured = reader.ReadDeliveryTiming(deadline.Token);
            Check(measured.SnapshotCleanupMs == 2.5 && measured.WriterWriteMs == 4.75,
                "local pipe trailer and sender close finish without blocking");
            sender.GetAwaiter().GetResult();
        }
        foreach (int trailerBytes in new[] { 6, 20, timing.Length })
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var cancel = new CancellationTokenSource();
            using var written = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            string pipeName = "AsukaLens.DeliveryCancelSynthetic." + Guid.NewGuid().ToString("N");
            using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var sender = Task.Run(() =>
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                client.Connect(5000);
                client.Write(legacy);
                client.Write(timing.AsSpan(0, trailerBytes));
                client.Flush();
                written.Set();
                release.Wait(TimeSpan.FromSeconds(5));
            }, deadline.Token);
            try
            {
                server.WaitForConnectionAsync(deadline.Token).GetAwaiter().GetResult();
                var reader = new FastScanWireReader(server, RootPath, measureDelivery: true);
                Check(reader.Read(deadline.Token).Kind == FastScanWireEventKind.Completed,
                    "held-open pipe still validates its result first");
                var receive = Task.Run(() =>
                {
                    try { _ = reader.ReadDeliveryTiming(cancel.Token); return (Exception?)null; }
                    catch (Exception error) { return error; }
                });
                Check(written.Wait(TimeSpan.FromSeconds(2)), "partial or complete trailer was sent before cancellation");
                cancel.CancelAfter(TimeSpan.FromMilliseconds(100));
                bool stopped = receive.Wait(TimeSpan.FromSeconds(2));
                if (!stopped) server.Dispose();
                Check(stopped && receive.Result is OperationCanceledException,
                    "held-open trailer read or EOF wait honors prompt cancellation");
            }
            finally
            {
                release.Set();
                server.Dispose();
                sender.GetAwaiter().GetResult();
            }
        }
        return checks;
    }
}

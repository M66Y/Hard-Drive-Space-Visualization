using System.Buffers.Binary;

namespace DiskAtlas;

// This is a test-only model. It does not alter the production wire reader or
// claim to time a real VSS cleanup, worker process, or disk request.
internal sealed class NtfsSyntheticDeliveryContract
{
    internal enum WorkerMark
    {
        SourceReady = 1, CleanupStarted, CleanupConfirmed, PreflightStarted,
        PreflightCompleted, FirstFrameWriteStarted, FirstFrameWriteReturned, DoneFrameWriteReturned
    }

    internal enum ReaderMark { ReadStarted = 1, FirstFrameReadReturned, DoneValidated }

    private const uint Magic = 0x3143544E; // NTC1, synthetic trailer only
    private const ushort Version = 1;
    private const long MaximumMicroseconds = 780_000_000; // 13 minutes
    private const int MaximumFrames = 2_000_000;
    private const long MaximumBytes = 256L * 1024 * 1024;
    internal const int TailLength = 84;

    private readonly long[] workerTimes = new long[8];
    private int workerStep, readerStep;
    private long lastReaderTime;
    private int observedFrames;
    private long observedBytes;
    private bool terminal;

    internal void Worker(WorkerMark mark, long elapsedMicroseconds)
    {
        Require(!terminal && (int)mark == workerStep + 1 && ValidTime(elapsedMicroseconds));
        Require(workerStep == 0 || elapsedMicroseconds >= workerTimes[workerStep - 1]);
        workerTimes[workerStep++] = elapsedMicroseconds;
    }

    internal void Reader(ReaderMark mark, long elapsedMicroseconds, int frames = 0, long bytes = 0)
    {
        Require(!terminal && (int)mark == readerStep + 1 && ValidTime(elapsedMicroseconds));
        Require(readerStep == 0 || elapsedMicroseconds >= lastReaderTime);
        if (mark == ReaderMark.DoneValidated)
        {
            Require(frames is > 0 and <= MaximumFrames && bytes is > 0 and <= MaximumBytes);
            observedFrames = frames; observedBytes = bytes;
        }
        else Require(frames == 0 && bytes == 0);
        lastReaderTime = elapsedMicroseconds; readerStep++;
    }

    internal void Abort() { Require(!terminal); terminal = true; }

    internal byte[] EncodeTail(int frames, long bytes)
    {
        Require(!terminal && workerStep == workerTimes.Length && frames is > 0 and <= MaximumFrames && bytes is > 0 and <= MaximumBytes);
        byte[] tail = new byte[TailLength]; Span<byte> value = tail;
        BinaryPrimitives.WriteUInt32LittleEndian(value, Magic);
        BinaryPrimitives.WriteUInt16LittleEndian(value[4..], Version);
        value[6] = 1; // The source returned only after confirmed cleanup.
        value[7] = 0;
        for (int i = 0; i < workerTimes.Length; i++) BinaryPrimitives.WriteInt64LittleEndian(value.Slice(8 + i * 8, 8), workerTimes[i]);
        BinaryPrimitives.WriteInt32LittleEndian(value[72..], frames);
        BinaryPrimitives.WriteInt64LittleEndian(value[76..], bytes);
        return tail;
    }

    internal void AcceptTail(ReadOnlySpan<byte> value)
    {
        Require(!terminal && readerStep == 3 && workerStep == workerTimes.Length && value.Length == TailLength);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(value) == Magic &&
            BinaryPrimitives.ReadUInt16LittleEndian(value[4..]) == Version && value[6] == 1 && value[7] == 0);
        long previous = -1;
        for (int i = 0; i < workerTimes.Length; i++)
        {
            long current = BinaryPrimitives.ReadInt64LittleEndian(value.Slice(8 + i * 8, 8));
            Require(ValidTime(current) && current >= previous && current == workerTimes[i]);
            previous = current;
        }
        Require(BinaryPrimitives.ReadInt32LittleEndian(value[72..]) == observedFrames &&
            BinaryPrimitives.ReadInt64LittleEndian(value[76..]) == observedBytes);
        readerStep = 4;
    }

    internal void Publish()
    {
        Require(!terminal && workerStep == workerTimes.Length && readerStep == 4);
        readerStep = 5; terminal = true;
    }

    private static bool ValidTime(long value) => value is >= 0 and <= MaximumMicroseconds;
    private static void Require(bool condition)
    { if (!condition) throw new InvalidDataException("SyntheticDeliveryContract"); }
}

internal static class NtfsSyntheticDeliveryContractTests
{
    private const int Frames = 9;
    private const long Bytes = 2048;
    private static int checks;

    internal static int Run()
    {
        checks = 0;
        var success = Ready();
        byte[] tail = success.EncodeTail(Frames, Bytes);
        Check(tail.Length == NtfsSyntheticDeliveryContract.TailLength);
        success.AcceptTail(tail); success.Publish();
        Reject(() => success.Publish());

        Reject(() => Ready().Publish()); // Done without trailer is not complete.
        Reject(() => Ready().AcceptTail(tail[..^1]));
        Reject(() => Ready().AcceptTail([]));
        Reject(() => Ready().AcceptTail([.. tail, 0]));
        Corrupt(tail, 0, 0); // Wrong magic.
        Corrupt(tail, 4, 2); // Wrong version.
        Corrupt(tail, 6, 0); // Cleanup not confirmed.
        Corrupt(tail, 7, 1); // Unknown reserved flag.
        Corrupt(tail, 16, 0); // Inverted worker timestamps.
        Corrupt(tail, 72, 0); // Wrong frame count.
        Corrupt(tail, 76, 1); // Wrong byte count.

        var duplicate = Ready(); duplicate.AcceptTail(tail);
        Reject(() => duplicate.AcceptTail(tail));
        duplicate.Publish();

        var missingCleanup = new NtfsSyntheticDeliveryContract();
        Reject(() => missingCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.PreflightStarted, 1));
        missingCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.SourceReady, 1);
        missingCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.CleanupStarted, 2);
        missingCleanup.Abort();
        Reject(() => missingCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.CleanupConfirmed, 3));
        Reject(() => missingCleanup.EncodeTail(Frames, Bytes));

        var duplicateCleanup = new NtfsSyntheticDeliveryContract();
        duplicateCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.SourceReady, 1);
        duplicateCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.CleanupStarted, 2);
        Reject(() => duplicateCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.CleanupStarted, 3));
        Reject(() => duplicateCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.CleanupConfirmed, 1));
        Reject(() => duplicateCleanup.Worker(NtfsSyntheticDeliveryContract.WorkerMark.CleanupConfirmed, 780_000_001));

        var earlyDone = new NtfsSyntheticDeliveryContract();
        Reject(() => earlyDone.Reader(NtfsSyntheticDeliveryContract.ReaderMark.DoneValidated, 10, Frames, Bytes));
        earlyDone.Reader(NtfsSyntheticDeliveryContract.ReaderMark.ReadStarted, 1);
        Reject(() => earlyDone.Reader(NtfsSyntheticDeliveryContract.ReaderMark.DoneValidated, 10, Frames, Bytes));
        Reject(() => earlyDone.AcceptTail(tail));

        var invalidCounts = Ready();
        Reject(() => invalidCounts.EncodeTail(0, Bytes));
        Reject(() => invalidCounts.EncodeTail(Frames, 0));
        Reject(() => invalidCounts.EncodeTail(Frames, 256L * 1024 * 1024 + 1));
        var wrongCount = Ready(); wrongCount.AcceptTail(tail);
        wrongCount.Publish();
        var wrongFrames = Ready(Frames + 1, Bytes);
        Reject(() => wrongFrames.AcceptTail(tail));
        var wrongBytes = Ready(Frames, Bytes + 1);
        Reject(() => wrongBytes.AcceptTail(tail));

        var midWriteFailure = new NtfsSyntheticDeliveryContract();
        var clock = new ManualClock();
        for (int i = 1; i <= (int)NtfsSyntheticDeliveryContract.WorkerMark.FirstFrameWriteStarted; i++)
            midWriteFailure.Worker((NtfsSyntheticDeliveryContract.WorkerMark)i, clock.Advance(10));
        midWriteFailure.Abort();
        Reject(() => midWriteFailure.EncodeTail(Frames, Bytes));

        var cancelledBeforeDone = Ready(); cancelledBeforeDone.Abort();
        Reject(() => cancelledBeforeDone.AcceptTail(tail));
        var cancelledAfterTail = Ready(); cancelledAfterTail.AcceptTail(tail); cancelledAfterTail.Abort();
        Reject(() => cancelledAfterTail.Publish());

        return checks;
    }

    private static NtfsSyntheticDeliveryContract Ready(int frames = Frames, long bytes = Bytes)
    {
        var value = new NtfsSyntheticDeliveryContract();
        var workerClock = new ManualClock();
        for (int i = 1; i <= (int)NtfsSyntheticDeliveryContract.WorkerMark.DoneFrameWriteReturned; i++)
            value.Worker((NtfsSyntheticDeliveryContract.WorkerMark)i, workerClock.Advance(10));
        var readerClock = new ManualClock();
        value.Reader(NtfsSyntheticDeliveryContract.ReaderMark.ReadStarted, readerClock.Advance(5));
        value.Reader(NtfsSyntheticDeliveryContract.ReaderMark.FirstFrameReadReturned, readerClock.Advance(55));
        value.Reader(NtfsSyntheticDeliveryContract.ReaderMark.DoneValidated, readerClock.Advance(15), frames, bytes);
        return value;
    }

    private static void Corrupt(byte[] original, int offset, byte replacement)
    {
        byte[] bytes = (byte[])original.Clone(); bytes[offset] = replacement;
        Reject(() => Ready().AcceptTail(bytes));
    }

    private static void Check(bool condition)
    { checks++; if (!condition) throw new InvalidDataException("SyntheticDeliveryTest"); }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { checks++; return; }
        throw new InvalidDataException("SyntheticDeliveryTest");
    }

    private sealed class ManualClock
    {
        private long now;
        internal long Advance(long elapsedMicroseconds) => now += elapsedMicroseconds;
    }
}

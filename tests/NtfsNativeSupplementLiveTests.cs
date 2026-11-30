using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

internal static class NtfsNativeSupplementLiveTests
{
    private static int checks;
    private static readonly DateTime Stamp = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Local);
    private static void Check(bool value) { if (!value) throw new IOException("SyntheticPairAssertion"); checks++; }
    private static void Reject(Action action, string code)
    {
        try { action(); }
        catch (NtfsNativePairException error) when (error.Code == code) { checks++; return; }
        throw new IOException("SyntheticPairRejection");
    }
    private static NtfsSnapshotSizeRequest Request(int slot) => new(slot,
        new FileIdentity(7, (1UL << 48) | (uint)(slot + 1), 0), false, 32);
    private static NtfsSnapshotNativeSize Size(NtfsSnapshotSizeRequest request) =>
        new(new FileStorageInfo(request.Identity, 4096, 1, false, 32, Stamp), false);
    private static NtfsNativeSupplementPairAudit Filled(int count, bool candidateFirst = false)
    {
        var audit = new NtfsNativeSupplementPairAudit(candidateFirst);
        for (int i = 0; i < count; i++)
        {
            var request = Request(i);
            var result = audit.First(request, (item, _) => Size(item), CancellationToken.None);
            Check(result.Storage.Identity == request.Identity);
        }
        audit.SetFirstMilliseconds(1.25);
        return audit;
    }
    internal static int Run()
    {
        checks = 0;
        foreach (bool candidateFirst in new[] { false, true })
        {
            var audit = Filled(100, candidateFirst);
            audit.Replay((item, _) => Size(item), CancellationToken.None);
            Check(audit.CandidateFirst == candidateFirst && audit.UniqueRequests == 100);
            Check(audit.FirstMilliseconds == 1.25 && audit.SecondMilliseconds >= 0);
            Check(audit.PeakWorkers is >= 1 and <= 8 && audit.PeakQueue is >= 0 and <= 128);
            Reject(() => audit.Replay((item, _) => Size(item), CancellationToken.None), "LookupFailed");
        }
        var firstFailure = new NtfsNativeSupplementPairAudit(false);
        try { firstFailure.First(Request(0), (_, _) => throw new IOException("synthetic"), CancellationToken.None); }
        catch (IOException) { checks++; }
        Reject(() => firstFailure.Replay((item, _) => Size(item), CancellationToken.None), "LookupFailed");
        var firstCancelled = new NtfsNativeSupplementPairAudit(false);
        using (var cancelledFirst = new CancellationTokenSource())
        {
            cancelledFirst.Cancel();
            try { firstCancelled.First(Request(0), (item, _) => Size(item), cancelledFirst.Token); }
            catch (OperationCanceledException) { checks++; }
        }
        Reject(() => firstCancelled.Replay((item, _) => Size(item), CancellationToken.None), "LookupFailed");
        var baseline = Filled(1);
        var request0 = Request(0);
        Reject(() => baseline.First(request0 with { EntryIndex = 99 }, (item, _) => Size(item), CancellationToken.None), "DuplicateRequest");
        Check(baseline.UniqueRequests == 1);
        Reject(() => baseline.Replay((item, _) => Size(item), CancellationToken.None), "LookupFailed");
        var original = Size(request0);
        NtfsSnapshotNativeSize[] changed =
        [
            original with { Directory = true },
            original with { DeletePending = true },
            original with { Storage = original.Storage with { Identity = Request(2).Identity } },
            original with { Storage = original.Storage with { LogicalBytes = 33 } },
            original with { Storage = original.Storage with { AllocatedBytes = 8192 } },
            original with { Storage = original.Storage with { LinkCount = 2 } },
            original with { Storage = original.Storage with { Modified = Stamp.AddSeconds(1) } },
            original with { Storage = original.Storage with { WritableHandleOpen = true } }
        ];
        foreach (var value in changed)
        {
            var different = Filled(1);
            Reject(() => different.Replay((_, _) => value, CancellationToken.None), "Mismatch");
            Reject(() => different.Replay((item, _) => Size(item), CancellationToken.None), "LookupFailed");
        }
        var faulted = Filled(1);
        Reject(() => faulted.Replay((_, _) => throw new IOException("synthetic private detail"), CancellationToken.None), "LookupFailed");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try { Filled(1).Replay((item, _) => Size(item), cancelled.Token); }
            catch (OperationCanceledException) { checks++; }
        }
        var maximum = Filled(NtfsNativeSupplementPairAudit.MaximumRequests);
        Check(maximum.UniqueRequests == NtfsNativeSupplementPairAudit.MaximumRequests);
        maximum.Replay((item, _) => Size(item), CancellationToken.None);
        Check(maximum.PeakWorkers <= 8 && maximum.PeakQueue <= 128);
        Reject(() => maximum.First(Request(20_001), (item, _) => Size(item), CancellationToken.None), "LookupFailed");
        var overflow = Filled(NtfsNativeSupplementPairAudit.MaximumRequests);
        int invoked = 0;
        Reject(() => overflow.First(Request(NtfsNativeSupplementPairAudit.MaximumRequests),
            (item, _) => { invoked++; return Size(item); }, CancellationToken.None), "LimitExceeded");
        Check(invoked == 0);
        Reject(() => overflow.Replay((item, _) => Size(item), CancellationToken.None), "LookupFailed");
        Check(NtfsNativeSupplementLiveDriver.Requested([NtfsNativeSupplementLiveDriver.Argument]));
        Check(!NtfsNativeSupplementLiveDriver.Requested(["--ntfs-personal-acceptance"]));
        var originalError = Console.Error;
        using (var capturedError = new StringWriter())
        {
            try
            {
                Console.SetError(capturedError);
                Check(NtfsNativeSupplementLiveDriver.Run([NtfsNativeSupplementLiveDriver.Argument]) == 3);
                Check(!capturedError.ToString().Contains("\\", StringComparison.Ordinal));
            }
            finally { Console.SetError(originalError); }
        }
        return checks;
    }
}

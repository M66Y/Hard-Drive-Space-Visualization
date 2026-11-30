using System.Diagnostics;
using System.Threading.Channels;
using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

// Test-host-only comparison. Both lookups run while the same private snapshot
// is alive; the ordinary product never constructs this observer.
internal sealed class NtfsNativeSupplementPairAudit(bool candidateFirst)
{
    internal const int MaximumRequests = 20_000;
    private readonly object gate = new();
    private readonly Dictionary<FileIdentity, (NtfsSnapshotSizeRequest Request, NtfsSnapshotNativeSize First)> first = [];
    // 0 collecting, 1 replaying, 2 matched, 3 permanently failed.
    private int state;
    internal NtfsNativePairCounters Counters { get; } = new();
    internal bool CandidateFirst => candidateFirst;
    internal int UniqueRequests { get { lock (gate) return first.Count; } }
    internal double FirstMilliseconds { get; private set; }
    internal double SecondMilliseconds { get; private set; }
    internal int PeakWorkers { get; private set; }
    internal int PeakQueue { get; private set; }

    internal NtfsSnapshotNativeSize First(NtfsSnapshotSizeRequest request,
        Func<NtfsSnapshotSizeRequest, CancellationToken, NtfsSnapshotNativeSize> lookup, CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            Interlocked.Exchange(ref state, 3);
            token.ThrowIfCancellationRequested();
        }
        lock (gate)
        {
            if (state != 0) throw new NtfsNativePairException("LookupFailed");
            if (first.ContainsKey(request.Identity))
            { Interlocked.Exchange(ref state, 3); throw new NtfsNativePairException("DuplicateRequest"); }
            if (first.Count >= MaximumRequests)
            { Interlocked.Exchange(ref state, 3); throw new NtfsNativePairException("LimitExceeded"); }
            // Reserve before any native I/O. A failure stops the scan and the
            // private snapshot owner still performs its normal cleanup.
            first.Add(request.Identity, (request, null!));
        }
        try
        {
            var value = lookup(request, token);
            token.ThrowIfCancellationRequested();
            lock (gate)
            {
                if (state != 0) throw new NtfsNativePairException("LookupFailed");
                first[request.Identity] = (request, value);
            }
            return value;
        }
        catch { Interlocked.Exchange(ref state, 3); throw; }
    }

    internal void SetFirstMilliseconds(double value)
    {
        if (Volatile.Read(ref state) != 0) throw new NtfsNativePairException("LookupFailed");
        if (!double.IsFinite(value) || value < 0)
        { Interlocked.Exchange(ref state, 3); throw new NtfsNativePairException("LookupFailed"); }
        FirstMilliseconds = value;
    }

    internal void Replay(Func<NtfsSnapshotSizeRequest, CancellationToken, NtfsSnapshotNativeSize> secondLookup,
        CancellationToken token)
    {
        if (Interlocked.CompareExchange(ref state, 1, 0) != 0)
            throw new NtfsNativePairException("LookupFailed");
        try { ReplayCore(secondLookup, token); Interlocked.Exchange(ref state, 2); }
        catch { Interlocked.Exchange(ref state, 3); throw; }
    }

    private void ReplayCore(Func<NtfsSnapshotSizeRequest, CancellationToken, NtfsSnapshotNativeSize> secondLookup,
        CancellationToken token)
    {
        (NtfsSnapshotSizeRequest Request, NtfsSnapshotNativeSize First)[] requests;
        lock (gate) requests = first.Values.ToArray();
        if (requests.Length == 0 || requests.Length > MaximumRequests || requests.Any(item => item.First == null))
            throw new NtfsNativePairException("LookupFailed");
        var watch = Stopwatch.StartNew();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        var channel = Channel.CreateBounded<(NtfsSnapshotSizeRequest Request, NtfsSnapshotNativeSize First)>(
            new BoundedChannelOptions(128)
            {
                SingleWriter = true, SingleReader = false, FullMode = BoundedChannelFullMode.Wait,
                AllowSynchronousContinuations = false
            });
        Exception? failure = null;
        int active = 0, peakWorkers = 0, peakQueue = 0, completed = 0;
        void Fail(Exception error)
        {
            Interlocked.CompareExchange(ref failure, error, null);
            try { linked.Cancel(); } catch { }
        }
        static void Peak(ref int target, int value)
        {
            int old;
            while ((old = Volatile.Read(ref target)) < value &&
                Interlocked.CompareExchange(ref target, value, old) != old) { }
        }
        var workers = Enumerable.Range(0, Math.Min(8, requests.Length)).Select(_ => Task.Run(async () =>
        {
            try
            {
                await foreach (var item in channel.Reader.ReadAllAsync(linked.Token).ConfigureAwait(false))
                {
                    linked.Token.ThrowIfCancellationRequested();
                    Peak(ref peakWorkers, Interlocked.Increment(ref active));
                    try
                    {
                        var second = secondLookup(item.Request, linked.Token);
                        linked.Token.ThrowIfCancellationRequested();
                        if (!Same(item.First, second)) throw new NtfsNativePairException("Mismatch");
                        Interlocked.Increment(ref completed);
                    }
                    finally { Interlocked.Decrement(ref active); }
                }
            }
            catch (OperationCanceledException) { if (token.IsCancellationRequested) Fail(new OperationCanceledException(token)); }
            catch (Exception error) { Fail(error is NtfsNativePairException ? error : new NtfsNativePairException("LookupFailed")); }
        })).ToArray();
        try
        {
            foreach (var item in requests)
            {
                channel.Writer.WriteAsync(item, linked.Token).AsTask().GetAwaiter().GetResult();
                Peak(ref peakQueue, channel.Reader.Count);
            }
        }
        catch (OperationCanceledException) { if (token.IsCancellationRequested) Fail(new OperationCanceledException(token)); }
        catch { Fail(new NtfsNativePairException("LookupFailed")); }
        finally { channel.Writer.TryComplete(); }
        Task.WhenAll(workers).GetAwaiter().GetResult();
        token.ThrowIfCancellationRequested();
        if (failure != null) throw failure;
        if (completed != requests.Length) throw new NtfsNativePairException("LookupFailed");
        watch.Stop();
        SecondMilliseconds = watch.Elapsed.TotalMilliseconds;
        PeakWorkers = peakWorkers;
        PeakQueue = peakQueue;
    }

    internal static bool Same(NtfsSnapshotNativeSize? left, NtfsSnapshotNativeSize? right)
    {
        if (left?.Storage == null || right?.Storage == null) return false;
        var a = left.Storage; var b = right.Storage;
        return left.Directory == right.Directory && left.DeletePending == right.DeletePending &&
            a.Identity == b.Identity && a.LogicalBytes == b.LogicalBytes &&
            a.AllocatedBytes == b.AllocatedBytes && a.LinkCount == b.LinkCount &&
            a.Modified == b.Modified && a.WritableHandleOpen == b.WritableHandleOpen;
    }
}

internal sealed class NtfsNativePairCounters
{
    private long originalAttributes, candidateAttributes;
    private long originalOpens, originalReleases, candidateOpens, candidateReleases;
    internal long OriginalAttributes => Interlocked.Read(ref originalAttributes);
    internal long CandidateAttributes => Interlocked.Read(ref candidateAttributes);
    internal long OriginalOpens => Interlocked.Read(ref originalOpens);
    internal long OriginalReleases => Interlocked.Read(ref originalReleases);
    internal long CandidateOpens => Interlocked.Read(ref candidateOpens);
    internal long CandidateReleases => Interlocked.Read(ref candidateReleases);
    internal void OriginalAttribute() => Interlocked.Increment(ref originalAttributes);
    internal void CandidateAttribute() => Interlocked.Increment(ref candidateAttributes);
    internal void OriginalOpen() => Interlocked.Increment(ref originalOpens);
    internal void OriginalRelease() => Interlocked.Increment(ref originalReleases);
    internal void CandidateOpen() => Interlocked.Increment(ref candidateOpens);
    internal void CandidateRelease() => Interlocked.Increment(ref candidateReleases);
    internal bool HandlesBalanced => OriginalOpens == OriginalReleases && CandidateOpens == CandidateReleases;
}

internal sealed class NtfsNativePairException(string code) : IOException(code)
{
    internal string Code { get; } = code;
}

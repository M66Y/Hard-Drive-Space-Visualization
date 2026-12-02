namespace DiskAtlas.SoftwareAnalysis;

// Owns only analysis requests. The UI must additionally compare the current
// software, location and scan references before presenting an accepted result.
internal sealed class SoftwareDataReviewSession : IDisposable
{
    private sealed class Request
    {
        internal readonly CancellationTokenSource Cancellation = new();
        internal int CancellationLeases;
        internal bool Finished, Released;
    }

    private readonly object gate = new();
    private readonly Func<SoftwareDataReviewContext, IReadOnlyList<SoftwareDataRule>, CancellationToken,
        Task<SoftwareDataReviewResult>> run;
    private Request? current;
    private long generation;
    private bool disposed;

    internal SoftwareDataReviewSession() : this((context, rules, token) =>
        Task.Run(() => SoftwareDataReview.Review(context, rules, token), token)) { }

    internal SoftwareDataReviewSession(Func<SoftwareDataReviewContext, IReadOnlyList<SoftwareDataRule>,
        CancellationToken, Task<SoftwareDataReviewResult>> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        this.run = run;
    }

    internal long Generation { get { lock (gate) return generation; } }
    // Superseded workers may still be exiting; only the latest request is busy.
    internal bool IsBusy { get { lock (gate) return current != null; } }

    internal async Task<SoftwareDataReviewResult?> ReviewAsync(
        SoftwareDataReviewContext context, IReadOnlyList<SoftwareDataRule> rules)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rules);
        Request request;
        Request? previous;
        SoftwareDataReviewContext bound;
        lock (gate)
        {
            if (disposed) throw new ObjectDisposedException(nameof(SoftwareDataReviewSession));
            bound = context with { Generation = ++generation };
            request = new Request();
            previous = current;
            if (previous != null) previous.CancellationLeases++;
            current = request;
        }
        try
        {
            Cancel(previous);
            SoftwareDataReviewResult result = await run(bound, rules, request.Cancellation.Token).ConfigureAwait(false);
            lock (gate)
                return !disposed && ReferenceEquals(current, request) && !request.Cancellation.IsCancellationRequested &&
                    result.IsCurrent(bound) ? result : null;
        }
        catch (OperationCanceledException) when (request.Cancellation.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            bool release;
            lock (gate)
            {
                if (ReferenceEquals(current, request)) current = null;
                request.Finished = true;
                release = MarkReleased(request);
            }
            if (release) request.Cancellation.Dispose();
        }
    }

    internal void Invalidate()
    {
        Request? previous;
        lock (gate)
        {
            if (disposed) return;
            generation++;
            previous = current;
            current = null;
            if (previous != null) previous.CancellationLeases++;
        }
        Cancel(previous);
    }

    public void Dispose()
    {
        Request? previous;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            generation++;
            previous = current;
            current = null;
            if (previous != null) previous.CancellationLeases++;
        }
        Cancel(previous);
    }

    private void Cancel(Request? request)
    {
        if (request == null) return;
        try { request.Cancellation.Cancel(); }
        finally
        {
            bool release;
            lock (gate)
            {
                request.CancellationLeases--;
                release = MarkReleased(request);
            }
            if (release) request.Cancellation.Dispose();
        }
    }

    // A worker can finish after invalidation detaches it but before Cancel runs.
    // The cancellation lease keeps its source alive across that unlocked call.
    private static bool MarkReleased(Request request)
    {
        if (!request.Finished || request.CancellationLeases != 0 || request.Released) return false;
        return request.Released = true;
    }
}

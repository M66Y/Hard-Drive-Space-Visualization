using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

internal static class SoftwareDataReviewSessionTests
{
    internal static int Run() => RunAsync().GetAwaiter().GetResult();

    private static async Task<int> RunAsync()
    {
        int checks = 0;
        try
        {
            SoftwareDataReviewContext context = Context();
            SoftwareDataRule[] rules = [];
            using (var session = new SoftwareDataReviewSession())
            {
                var result = await session.ReviewAsync(context, rules);
                Check(result != null && result.Context.Generation == session.Generation &&
                    ReferenceEquals(result.Context.Scan, context.Scan) && result.UnknownLogicalBytes == 64 &&
                    !session.IsBusy, "DefaultRunnerUsesBoundScanAndFinishes");
            }

            var runner = new ControlledRunner();
            using (var session = new SoftwareDataReviewSession(runner.Run))
            {
                Task<SoftwareDataReviewResult?> first = session.ReviewAsync(context, rules);
                Pending old = runner.Requests[0];
                Check(session.IsBusy && old.Context.Generation == 1 && context.Generation == 700,
                    "RequestGetsSessionGenerationWithoutChangingInputContext");
                Task<SoftwareDataReviewResult?> second = session.ReviewAsync(context, rules);
                Pending latest = runner.Requests[1];
                Check(old.Token.IsCancellationRequested && !latest.Token.IsCancellationRequested &&
                    latest.Context.Generation == 2, "SecondRequestCancelsAndSupersedesFirst");
                latest.Complete();
                var accepted = await second;
                Check(accepted != null && accepted.Context.Generation == 2 && !session.IsBusy,
                    "LatestResultAcceptedBeforeOldWorkerFinishes");
                Check(old.Token.WaitHandle.WaitOne(0), "SupersededSourceLivesUntilItsWorkerFinishes");
                old.Complete();
                Check(await first == null && session.Generation == 2,
                    "LateOldResultCannotReplaceAcceptedLatestResult");
                Check(IsDisposed(old.Token) && IsDisposed(latest.Token), "CompletedWorkersReleaseTheirSources");

                var invalidated = session.ReviewAsync(context, rules);
                Pending invalid = runner.Requests[2];
                long before = session.Generation;
                session.Invalidate();
                Check(session.Generation == before + 1 && !session.IsBusy && invalid.Token.IsCancellationRequested,
                    "InvalidateCancelsRequestAndAdvancesGeneration");
                invalid.Complete();
                Check(await invalidated == null && IsDisposed(invalid.Token), "InvalidatedWorkerCannotPublishAndReleasesSource");

                var cancelled = session.ReviewAsync(context, rules);
                Pending cancel = runner.Requests[3];
                session.Invalidate();
                cancel.Completion.SetCanceled(cancel.Token);
                Check(await cancelled == null && !session.IsBusy, "ExpectedCancellationReturnsNoResult");

                var mismatch = session.ReviewAsync(context, rules);
                Pending wrong = runner.Requests[4];
                wrong.Completion.SetResult(Result(wrong.Context with { RuleSetVersion = 2 }));
                Check(await mismatch == null && !session.IsBusy, "MismatchedWorkerContextCannotPublish");

                var failure = session.ReviewAsync(context, rules);
                var expected = new InvalidOperationException("Synthetic failure");
                runner.Requests[5].Completion.SetException(expected);
                Check(await ThrowsSame(failure, expected) && !session.IsBusy,
                    "NonCancellationFailureIsNotSwallowed");

                var unexpectedCancellation = session.ReviewAsync(context, rules);
                var unexpected = new OperationCanceledException("Synthetic foreign cancellation");
                runner.Requests[6].Completion.SetException(unexpected);
                Check(await ThrowsSame(unexpectedCancellation, unexpected),
                    "UnrequestedCancellationIsNotReportedAsExpectedCancellation");
            }

            runner = new ControlledRunner();
            var disposedSession = new SoftwareDataReviewSession(runner.Run);
            var disposedTask = disposedSession.ReviewAsync(context, rules);
            Pending disposedPending = runner.Requests[0];
            long liveGeneration = disposedSession.Generation;
            disposedSession.Dispose();
            Check(disposedPending.Token.IsCancellationRequested && !disposedSession.IsBusy &&
                disposedSession.Generation == liveGeneration + 1, "DisposeCancelsLatestRequest");
            disposedPending.Complete();
            Check(await disposedTask == null && IsDisposed(disposedPending.Token),
                "DisposedSessionCannotPublishAndWorkerReleasesSource");
            bool rejected = false;
            try { await disposedSession.ReviewAsync(context, rules); }
            catch (ObjectDisposedException) { rejected = true; }
            Check(rejected, "DisposedSessionRejectsNewRequests");
            long terminalGeneration = disposedSession.Generation;
            disposedSession.Dispose();
            disposedSession.Invalidate();
            Check(disposedSession.Generation == terminalGeneration, "RepeatedDisposeAndInvalidateAreIdempotent");

            var synchronous = new InvalidOperationException("Synthetic synchronous failure");
            using (var session = new SoftwareDataReviewSession((_, _, _) => throw synchronous))
                Check(await ThrowsSame(session.ReviewAsync(context, rules), synchronous) && !session.IsBusy,
                    "SynchronousRunnerFailureReleasesCurrentRequest");

            runner = new ControlledRunner();
            using (var session = new SoftwareDataReviewSession(runner.Run))
            {
                var first = session.ReviewAsync(context, rules);
                Pending reentrant = runner.Requests[0];
                using var registration = reentrant.Token.Register(session.Invalidate);
                var second = session.ReviewAsync(context, rules);
                Check(runner.Requests.Count == 2 && runner.Requests[1].Token.IsCancellationRequested &&
                    !session.IsBusy && session.Generation == 3, "CancellationCallbackCanInvalidateNewRequest");
                runner.Requests[1].Complete();
                reentrant.Complete();
                Check(await first == null && await second == null,
                    "ReentrantInvalidationDoesNotRestoreSupersededCurrentRequest");
            }

            runner = new ControlledRunner();
            using (var session = new SoftwareDataReviewSession(runner.Run))
            {
                var completingDuringCancel = session.ReviewAsync(context, rules);
                Pending request = runner.Requests[0];
                bool workerFinished = false, sourceHeld = false;
                using var registration = request.Token.Register(() =>
                {
                    request.Complete();
                    // Completion is released by this callback, not by a delay.
                    // The deadline only prevents a locking regression hanging the test.
                    workerFinished = completingDuringCancel.Wait(TimeSpan.FromSeconds(5));
                    sourceHeld = !IsDisposed(request.Token);
                });
                session.Invalidate();
                Check(workerFinished && sourceHeld, "CancellationDoesNotHoldStateLockOrDisposeInFlightSource");
                Check(await completingDuringCancel == null && IsDisposed(request.Token),
                    "SourceIsReleasedWhenBothWorkerAndCancellationFinish");
            }

            runner = new ControlledRunner();
            using (var session = new SoftwareDataReviewSession(runner.Run))
            {
                var pending = Enumerable.Range(0, 64).Select(_ => session.ReviewAsync(context, rules)).ToArray();
                Check(runner.Requests.Take(63).All(request => request.Token.IsCancellationRequested) &&
                    !runner.Requests[63].Token.IsCancellationRequested, "RapidRequestsLeaveOnlyLatestEligible");
                runner.Requests[63].Complete();
                Check(await pending[63] != null, "LastRapidRequestPublishes");
                for (int index = 62; index >= 0; index--) runner.Requests[index].Complete();
                var results = await Task.WhenAll(pending);
                Check(results.Count(result => result != null) == 1 && session.Generation == 64 && !session.IsBusy,
                    "ReverseCompletionStillPublishesExactlyOneResult");
                Check(runner.Requests.All(request => IsDisposed(request.Token)),
                    "AllRapidWorkersReleaseCancellationSources");
            }

            Console.WriteLine($"PASS software review session checks={checks}; controlled_completion=True; pure_memory=True");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"FAIL software review session code={(error is Failure failed ? failed.Code : "Unexpected_" + error.GetType().Name)}; checks={checks}; pure_memory=True");
            return 1;
        }

        void Check(bool condition, string code)
        {
            checks++;
            if (!condition) throw new Failure(code);
        }
    }

    private static async Task<bool> ThrowsSame(Task<SoftwareDataReviewResult?> task, Exception expected)
    {
        try { await task; return false; }
        catch (Exception actual) { return ReferenceEquals(actual, expected); }
    }

    private static bool IsDisposed(CancellationToken token)
    {
        try { _ = token.WaitHandle; return false; }
        catch (ObjectDisposedException) { return true; }
    }

    private static SoftwareDataReviewContext Context()
    {
        const string path = @"X:\AsukaLens-Session\Fixture";
        var root = new DiskEntry(path, true) { Size = 64, AllocatedSize = 64, FileCount = 1 };
        var location = new SoftwareLocation(path, "Fixture", SoftwareLocationKind.EntryDirectory,
            SoftwareLocationStatus.Verified, "Synthetic fixture", true);
        var software = new SoftwareOverview("Fixture", Path.Combine(path, "fixture.exe"), [location]);
        return new(software, location, new ScanResult(root, TimeSpan.Zero, 0, []), 700, "fixture.session", 1);
    }

    private static SoftwareDataReviewResult Result(SoftwareDataReviewContext context) => SoftwareDataReview.Review(context, []);

    private sealed class ControlledRunner
    {
        internal readonly List<Pending> Requests = [];
        internal Task<SoftwareDataReviewResult> Run(SoftwareDataReviewContext context,
            IReadOnlyList<SoftwareDataRule> rules, CancellationToken token)
        {
            var request = new Pending(context, token);
            Requests.Add(request);
            return request.Completion.Task;
        }
    }

    private sealed class Pending(SoftwareDataReviewContext context, CancellationToken token)
    {
        internal readonly SoftwareDataReviewContext Context = context;
        internal readonly CancellationToken Token = token;
        internal readonly TaskCompletionSource<SoftwareDataReviewResult> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal void Complete() => Completion.SetResult(Result(Context));
    }

    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

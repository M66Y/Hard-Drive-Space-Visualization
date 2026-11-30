using System.Text.Json;
using System.Text.Json.Serialization;
using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

// Elevated test worker for one owned, already prepared fixture and one VSS.
// The fixture guard is repeated here; the outer PowerShell script is not an
// authority that can make an arbitrary path safe for this process.
internal static class NtfsNativeSupplementLiveDriver
{
    internal const string Argument = "--ntfs-native-supplement-live";
    internal const string Revision = "native-supplement-pair-v1";
    internal static bool Requested(string[] args) => args.Length > 0 && args[0] == Argument;

    internal static int Run(string[] args)
    {
        if (args.Length != 4 || args[0] != Argument ||
            args[2] is not ("original-first" or "candidate-first"))
        {
            Console.Error.WriteLine("FAIL native pair input; no private details emitted");
            return 3;
        }
        bool candidateFirst = args[2] == "candidate-first";
        try
        {
            int result = 3;
            Exception? threadFailure = null;
            var worker = new Thread(() =>
            {
                try { result = RunOwned(args[1], args[2], args[3], candidateFirst); }
                catch { threadFailure = new IOException("WorkerFailed"); }
            });
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start(); worker.Join();
            if (threadFailure != null) throw threadFailure;
            return result;
        }
        catch
        {
            Console.Error.WriteLine("FAIL native pair worker; no private details emitted");
            return 3;
        }
    }

    private static int RunOwned(string manifest, string order, string reportPath, bool candidateFirst)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        using var fixture = NtfsVerifiedFixtureContext.CreateForVssScale(manifest, token: timeout.Token);
        var scope = fixture.CaptureSnapshotScope(scale: true, timeout.Token);
        string selected = fixture.CaptureVssScaleSelectedPath(scope.RootStorage.Identity, timeout.Token);
        string expectedName = candidateFirst ? "native-pair-candidate.json" : "native-pair-original.json";
        string expectedReport = Path.Combine(scope.Workspace, expectedName);
        if (!string.Equals(Path.GetFullPath(reportPath), expectedReport, StringComparison.OrdinalIgnoreCase) ||
            File.Exists(expectedReport) || Directory.Exists(expectedReport))
            throw new NtfsNativePairException("InputRejected");
        var audit = new NtfsNativeSupplementPairAudit(candidateFirst);
        bool cleanupConfirmed = false;
        string failureCode = "None";
        NtfsPersonalScanResult? scan = null;
        try
        {
            scan = NtfsPersonalScan.Run(selected, _ => { }, timeout.Token,
                beforeCleanupValidation: (source, tree, token) =>
                {
                    if (source.RootStorage.Identity != scope.RootStorage.Identity ||
                        tree.Storage?.Identity != scope.RootStorage.Identity ||
                        fixture.CaptureVssScaleRoot(token).Identity != scope.RootStorage.Identity)
                        throw new NtfsNativePairException("FixtureRejected");
                }, nativeSupplementPairAudit: audit,
                observeSnapshotCleanupConfirmed: value => cleanupConfirmed = value);
            if (!cleanupConfirmed || scan == null || audit.UniqueRequests is < 1 or > NtfsNativeSupplementPairAudit.MaximumRequests ||
                !audit.Counters.HandlesBalanced ||
                audit.Counters.OriginalOpens != audit.UniqueRequests ||
                audit.Counters.CandidateOpens != audit.UniqueRequests)
                throw new NtfsNativePairException("LookupFailed");
            if (fixture.CaptureVssScaleRoot(timeout.Token).Identity != scope.RootStorage.Identity)
                throw new NtfsNativePairException("FixtureRejected");
        }
        catch (Exception error)
        {
            if (error is FastScanUnavailableException observed)
                cleanupConfirmed |= observed.CleanupConfirmed;
            failureCode = error switch
            {
                NtfsNativePairException pair when pair.Code is "Mismatch" or "LimitExceeded" or "FixtureRejected" or "InputRejected" => pair.Code,
                OperationCanceledException => "Cancelled",
                FastScanUnavailableException fast when fast.Code == FastScanWireError.CleanupUnconfirmed => "CleanupUnconfirmed",
                FastScanUnavailableException fast when fast.Code == FastScanWireError.LimitExceeded => "LimitExceeded",
                _ => "LookupFailed"
            };
        }
        if (!cleanupConfirmed) failureCode = "CleanupUnconfirmed";
        bool matched = failureCode == "None";
        var report = new NativePairReport
        {
            Schema = 1, Revision = Revision, Status = matched ? "matched" : "failed", Order = order,
            Matched = matched, SnapshotCleanupConfirmed = cleanupConfirmed, FailureCode = failureCode,
            UniqueNativeRequests = matched ? audit.UniqueRequests : 0,
            OriginalNativeMs = matched ? (candidateFirst ? audit.SecondMilliseconds : audit.FirstMilliseconds) : 0,
            CandidateNativeMs = matched ? (candidateFirst ? audit.FirstMilliseconds : audit.SecondMilliseconds) : 0,
            OriginalAncestorAttributes = matched ? audit.Counters.OriginalAttributes : 0,
            CandidateAncestorAttributes = matched ? audit.Counters.CandidateAttributes : 0,
            OriginalLeafOpens = matched ? audit.Counters.OriginalOpens : 0,
            OriginalLeafReleases = matched ? audit.Counters.OriginalReleases : 0,
            CandidateLeafOpens = matched ? audit.Counters.CandidateOpens : 0,
            CandidateLeafReleases = matched ? audit.Counters.CandidateReleases : 0,
            ExcludedReparseEntries = matched ? scan!.ExcludedReparseEntries : 0
        };
        // The path is a fixed new file in the verified fixture workspace. No
        // exception text, file name, object ID, or scan tree is serialized.
        try
        {
            if (File.Exists(expectedReport) || Directory.Exists(expectedReport) ||
                (File.GetAttributes(scope.Workspace) & FileAttributes.ReparsePoint) != 0)
                throw new NtfsNativePairException("ReportWriteFailed");
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(report);
            if (bytes.Length > 4096) throw new NtfsNativePairException("ReportWriteFailed");
            using var output = new FileStream(expectedReport, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough);
            output.Write(bytes); output.Flush(flushToDisk: true);
        }
        catch
        {
            Console.Error.WriteLine("FAIL native pair report; no private details emitted");
            return 3;
        }
        Console.WriteLine(matched ? "RESULT: MATCHED" : "RESULT: FAILED");
        return matched ? 0 : cleanupConfirmed ? 1 : 3;
    }

    private sealed class NativePairReport
    {
        [JsonPropertyName("schema")] public int Schema { get; init; }
        [JsonPropertyName("revision")] public string Revision { get; init; } = "";
        [JsonPropertyName("status")] public string Status { get; init; } = "";
        [JsonPropertyName("order")] public string Order { get; init; } = "";
        [JsonPropertyName("matched")] public bool Matched { get; init; }
        [JsonPropertyName("snapshot_cleanup_confirmed")] public bool SnapshotCleanupConfirmed { get; init; }
        [JsonPropertyName("failure_code")] public string FailureCode { get; init; } = "";
        [JsonPropertyName("unique_native_requests")] public int UniqueNativeRequests { get; init; }
        [JsonPropertyName("original_native_ms")] public double OriginalNativeMs { get; init; }
        [JsonPropertyName("candidate_native_ms")] public double CandidateNativeMs { get; init; }
        [JsonPropertyName("original_ancestor_attributes")] public long OriginalAncestorAttributes { get; init; }
        [JsonPropertyName("candidate_ancestor_attributes")] public long CandidateAncestorAttributes { get; init; }
        [JsonPropertyName("original_leaf_opens")] public long OriginalLeafOpens { get; init; }
        [JsonPropertyName("original_leaf_releases")] public long OriginalLeafReleases { get; init; }
        [JsonPropertyName("candidate_leaf_opens")] public long CandidateLeafOpens { get; init; }
        [JsonPropertyName("candidate_leaf_releases")] public long CandidateLeafReleases { get; init; }
        [JsonPropertyName("excluded_reparse_entries")] public long ExcludedReparseEntries { get; init; }
    }
}

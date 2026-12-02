using DiskAtlas;
using DiskAtlas.SoftwareAnalysis;

// Pure in-memory product rules and scan trees. No file-system discovery or I/O.
internal static class SoftwareDataReviewCandidateTests
{
    private const string Product = "fixture.editor";
    private const string RootPath = @"X:\FixtureApps\Editor";

    internal static int Run()
    {
        int checks = 0;
        try
        {
            var context = Context(Tree());
            SoftwareDataRule cache = Rule("cache", "Cache", SoftwareDataCategory.CacheClue);
            SoftwareDataRule profile = Rule("profile", "Profile", SoftwareDataCategory.UserData);
            var review = SoftwareDataReviewCandidate.Review(context, [cache, profile]);
            var cacheFinding = review.Findings.Single(item => item.Category == SoftwareDataCategory.CacheClue);
            var profileFinding = review.Findings.Single(item => item.Category == SoftwareDataCategory.UserData);
            Check(cacheFinding.RelativePath.Equals("Cache", StringComparison.OrdinalIgnoreCase) &&
                cacheFinding.LogicalBytes == 100 && cacheFinding.AllocatedBytes == 192,
                "ExactProductRolePathUsesScanNumbers");
            Check(cacheFinding.Rules.Single() == cache && cacheFinding.Rules[0].Version == 1 &&
                cacheFinding.Rules[0].SourceTitle == "Synthetic fixture reference",
                "FindingRetainsVersionAndSourceEvidence");
            Check(profileFinding.LogicalBytes == 40 && profileFinding.AllocatedBytes == 64 &&
                review.UnknownLogicalBytes == 10 && review.UnknownAllocatedBytes == 0 && review.UnknownAllocationFiles == 1,
                "KnownCategoriesAndUnknownRemainderPreserveIndependentNumbers");
            Check(review.Incomplete && review.CoverageComplete && TotalsMatch(review, context.Scan.Root),
                "UnknownAllocationDoesNotBecomeKnownZeroOrCompleteRead");

            var unknownIdentity = SoftwareDataReviewCandidate.Review(context with { ProductId = "" }, [cache]);
            Check(unknownIdentity.Findings.Count == 0 && unknownIdentity.UnknownLogicalBytes == context.Scan.Root.Size,
                "CacheNameWithoutProductIdentityIsUnknown");
            var wrongRole = SoftwareDataReviewCandidate.Review(context,
                [cache with { LocationKind = SoftwareLocationKind.InstallDirectory }]);
            Check(wrongRole.Findings.Count == 0 && TotalsMatch(wrongRole, context.Scan.Root),
                "UnverifiedLocationRoleCannotApplyRule");
            var noMapping = SoftwareDataReviewCandidate.Review(context,
                [Rule("session-data", "sessionData", SoftwareDataCategory.CacheClue)]);
            Check(noMapping.Findings.Count == 0 && noMapping.UnknownLogicalBytes == context.Scan.Root.Size,
                "MissingMappedPathDoesNotGuessUserDataLocation");

            var sameCategory = SoftwareDataReviewCandidate.Review(context,
                [cache, Rule("nested-cache", @"Cache\Nested", SoftwareDataCategory.CacheClue)]);
            Check(sameCategory.Findings.Count == 1 && sameCategory.Findings[0].LogicalBytes == 100 &&
                TotalsMatch(sameCategory, context.Scan.Root), "NestedSameCategoryDoesNotDoubleCount");
            SoftwareDataRule conflicting = Rule("nested-profile", @"Cache\Nested", SoftwareDataCategory.UserData);
            var conflictForward = SoftwareDataReviewCandidate.Review(context, [cache, conflicting]);
            var conflictReverse = SoftwareDataReviewCandidate.Review(context, [conflicting, cache]);
            Check(conflictForward.Findings.Any(item => item.Conflict && item.Category == SoftwareDataCategory.Unknown) &&
                TotalsMatch(conflictForward, context.Scan.Root), "OverlappingDifferentCategoriesRemainExplicitUnknown");
            Check(Signature(conflictForward) == Signature(conflictReverse), "ConflictResultDoesNotDependOnRuleOrder");
            var duplicates = SoftwareDataReviewCandidate.Review(context, [cache, cache]);
            Check(duplicates.Findings.Count == 1 && duplicates.Findings[0].Rules.Count == 1 &&
                TotalsMatch(duplicates, context.Scan.Root), "DuplicateRuleCannotMultiplyEvidenceOrBytes");
            Reject(() => SoftwareDataReviewCandidate.Review(context, [cache, cache with { Version = 2 }]),
                "SameRuleIdentityWithConflictingVersionRejected");
            Reject(() => SoftwareDataReviewCandidate.Review(context,
                [cache, cache with { Category = SoftwareDataCategory.UserData }]),
                "SameRuleIdentityWithConflictingDefinitionRejected");

            var normalized = SoftwareDataReviewCandidate.Review(context,
                [cache with { RelativePath = "cAcHe/" }]);
            Check(normalized.Findings.Count == 1 && normalized.Findings[0].LogicalBytes == 100,
                "PathCaseAndSeparatorNormalizeWithoutBroadeningScope");
            var prefix = SoftwareDataReviewCandidate.Review(context,
                [cache with { RelativePath = "CacheX" }]);
            Check(prefix.Findings.Count == 0 && prefix.UnknownLogicalBytes == context.Scan.Root.Size,
                "DirectoryPrefixDoesNotMatchSiblingName");
            foreach (string invalid in new[] { @"X:\Other\Cache", @"\Cache", @"..\Cache", @"Cache\..\Profile", @"Cache\\Nested" })
                Reject(() => SoftwareDataReviewCandidate.Review(context, [cache with { RelativePath = invalid }]),
                    "InvalidRelativeRulePathRejected");

            var unscannable = context.Location with { CanScan = false };
            var unscannableOverview = context.Software with { Locations = new[] { unscannable } };
            Reject(() => SoftwareDataReviewCandidate.Review(context with
                { Location = unscannable, Software = unscannableOverview }, [cache]), "UnscannableLocationRejected");
            Reject(() => SoftwareDataReviewCandidate.Review(context with
                { Location = context.Location with { Path = @"X:\OtherRoot" } }, [cache]), "LocationNotBoundToOverviewRejected");
            Reject(() => SoftwareDataReviewCandidate.Review(context with
                { Scan = new ScanResult(new DiskEntry(@"X:\WrongRoot", true), TimeSpan.Zero, 0, []) }, [cache]),
                "ScanRootMismatchRejected");

            var partialContext = Context(Tree(incomplete: true), skipped: 2);
            var partial = SoftwareDataReviewCandidate.Review(partialContext, [cache]);
            Check(partial.Incomplete && TotalsMatch(partial, partialContext.Scan.Root),
                "SkippedAndPartialReadStateSurvivesAnalysis");
            var hardLinkContext = Context(HardLinkTree());
            var shared = SoftwareDataReviewCandidate.Review(hardLinkContext, [cache, profile]);
            Check(shared.Findings.Sum(item => item.LogicalBytes) == 16384 &&
                shared.Findings.Sum(item => item.AllocatedBytes) == 8192 && TotalsMatch(shared, hardLinkContext.Scan.Root),
                "AnalysisPreservesPriorRootHardLinkDeduplication");
            Check(shared.Findings.Any(item => item.Category == SoftwareDataCategory.UserData && item.SharedAllocation) &&
                shared.Findings.All(item => item.Category != SoftwareDataCategory.SharedLocation),
                "SharedAllocationDoesNotInventSharedSoftwareOwnership");

            Check(review.IsCurrent(context), "ExactBoundContextIsCurrent");
            Check(!review.IsCurrent(context with { Generation = context.Generation + 1 }), "ChangedGenerationRejectsPublication");
            Check(!review.IsCurrent(context with { Scan = new ScanResult(context.Scan.Root, TimeSpan.Zero, 0, []) }),
                "DifferentScanReferenceRejectsPublication");
            Check(!review.IsCurrent(context with { Software = context.Software with { DisplayName = "Other fixture" } }),
                "DifferentSoftwareReferenceRejectsPublication");
            Check(!review.IsCurrent(context with { Location = context.Location with { Label = "Replacement location" } }),
                "DifferentLocationReferenceRejectsPublication");
            Check(!review.IsCurrent(context with { ProductId = "other.fixture" }), "DifferentIdentityRejectsPublication");
            Check(!review.IsCurrent(context with { RuleSetVersion = 2 }), "DifferentRuleSetVersionRejectsPublication");
            Reject(() => SoftwareDataReviewCandidate.Review(context with { RuleSetVersion = 0 }, [cache]),
                "MissingRuleSetVersionRejected");

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Cancel(() => SoftwareDataReviewCandidate.Review(context, [cache], cancelled.Token), "PreCancelledReviewDoesNotPublish");
            using var inLoop = new CancellationTokenSource();
            Cancel(() => SoftwareDataReviewCandidate.Review(context, CancellingRules(), inLoop.Token),
                "CancellationDuringRuleLoopDoesNotPublish");
            IEnumerable<SoftwareDataRule> CancellingRules()
            {
                yield return cache;
                inLoop.Cancel();
                yield return profile;
            }

            var rules64 = Enumerable.Range(0, 64).Select(index => cache with { Id = "cache-" + index }).ToArray();
            var atLimit = SoftwareDataReviewCandidate.Review(context, rules64);
            Check(atLimit.CoverageComplete && TotalsMatch(atLimit, context.Scan.Root), "SixtyFourRulesFitCoverageBudget");
            var overLimit = SoftwareDataReviewCandidate.Review(context, rules64.Append(cache with { Id = "cache-64" }));
            Check(!overLimit.CoverageComplete && overLimit.Findings.Count == 0 &&
                overLimit.UnknownLogicalBytes == context.Scan.Root.Size && TotalsMatch(overLimit, context.Scan.Root),
                "RuleBudgetOverflowCannotClaimCompleteCoverage");
            var overflowConflict = rules64.Append(profile with { Id = "overflow-conflict", RelativePath = "Cache" }).ToArray();
            var overflowForward = SoftwareDataReviewCandidate.Review(context, overflowConflict);
            var overflowReverse = SoftwareDataReviewCandidate.Review(context, overflowConflict.Reverse());
            Check(Signature(overflowForward) == Signature(overflowReverse) && !overflowForward.CoverageComplete &&
                overflowForward.Findings.Count == 0, "OverflowCannotHideConflictBehindRuleOrder");

            var wideRoot = new DiskEntry(RootPath, true);
            for (int directoryIndex = 0; directoryIndex < 100; directoryIndex++)
            {
                var directory = Directory(wideRoot, "bucket-" + directoryIndex);
                for (int fileIndex = 0; fileIndex < 100; fileIndex++)
                    File(directory, "item-" + fileIndex + ".bin", 1, 1, (ulong)(directoryIndex * 100 + fileIndex + 100));
            }
            Complete(wideRoot);
            var wideContext = Context(wideRoot);
            var wide = SoftwareDataReviewCandidate.Review(wideContext,
                [Rule("wide-bucket", "bucket-0", SoftwareDataCategory.CacheClue)]);
            Check(wide.Findings.Count == 1 && wide.Findings[0].LogicalBytes == 100 &&
                wide.UnknownLogicalBytes == 9900 && wide.UnknownAllocatedBytes == 9900 && TotalsMatch(wide, wideRoot),
                "TenThousandNodesKeepFiniteFindingsAndConserveUnknownRemainder");
            Check(ReferenceEquals(wide.Context.Scan, wideContext.Scan) && ReferenceEquals(wide.Context.Scan.Root, wideRoot),
                "ReviewRetainsBoundScanReferenceWithoutCopyingTree");
            Console.WriteLine($"PASS software data review checks={checks}; pure_memory=True");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"FAIL software data review code={(error is Failure failed ? failed.Code : "Unexpected_" + error.GetType().Name)}; checks={checks}; pure_memory=True");
            return 1;
        }

        void Check(bool condition, string code)
        {
            checks++;
            if (!condition) throw new Failure(code);
        }
        void Reject(Action action, string code)
        {
            bool rejected = false;
            try { action(); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, code);
        }
        void Cancel(Action action, string code)
        {
            bool cancelled = false;
            try { action(); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, code);
        }
    }

    private static SoftwareDataRule Rule(string id, string path, SoftwareDataCategory category) => new(id, 1, Product,
        SoftwareLocationKind.EntryDirectory, path, category, "Synthetic fixture reference", "https://example.invalid/fixture-rule");

    private static SoftwareDataReviewContext Context(DiskEntry root, int skipped = 0)
    {
        var location = new SoftwareLocation(RootPath, "Fixture entry", SoftwareLocationKind.EntryDirectory,
            SoftwareLocationStatus.Verified, "Synthetic selected executable", true);
        var software = new SoftwareOverview("Fixture editor", Path.Combine(RootPath, "fixture.exe"), [location]);
        return new(software, location, new ScanResult(root, TimeSpan.FromMilliseconds(1), skipped, []), 7, Product, 1);
    }

    private static DiskEntry Tree(bool incomplete = false)
    {
        var root = new DiskEntry(RootPath, true) { Incomplete = incomplete };
        var cache = Directory(root, "Cache");
        File(cache, "cache.bin", 80, 128, 1);
        File(Directory(cache, "Nested"), "nested.bin", 20, 64, 2);
        File(Directory(root, "Profile"), "settings.bin", 40, 64, 3);
        File(Directory(root, "Other"), "mystery.bin", 10, null, 4);
        Complete(root);
        return root;
    }

    private static DiskEntry HardLinkTree()
    {
        var root = new DiskEntry(RootPath, true);
        File(Directory(root, "Cache"), "shared.bin", 8192, 8192, 5, 2);
        File(Directory(root, "Profile"), "shared.bin", 8192, 8192, 5, 2);
        Complete(root);
        return root;
    }

    private static DiskEntry Directory(DiskEntry parent, string name)
    {
        var child = new DiskEntry(Path.Combine(parent.Path, name), true, parent);
        parent.MutableChildren.Add(child);
        return child;
    }

    private static void File(DiskEntry parent, string name, long logical, long? allocated, ulong id, uint links = 1)
    {
        parent.MutableChildren.Add(new DiskEntry(Path.Combine(parent.Path, name), false, parent)
        {
            Size = logical, FileCount = 1,
            Storage = allocated.HasValue ? new FileStorageInfo(new FileIdentity(1, id, 0), allocated.Value, links, false, logical) : null
        });
    }

    private static void Complete(DiskEntry root)
    {
        void Sum(DiskEntry directory)
        {
            foreach (var child in directory.Children.Where(item => item.IsDirectory)) Sum(child);
            directory.Size = directory.Children.Sum(item => item.Size);
            directory.FileCount = directory.Children.Sum(item => item.FileCount);
            directory.FolderCount = directory.Children.Sum(item => item.IsDirectory ? item.FolderCount + 1 : 0);
        }
        Sum(root);
        StorageMetrics.Calculate(root, CancellationToken.None);
    }

    private static bool TotalsMatch(SoftwareDataReviewResult review, DiskEntry root) =>
        review.Findings.Sum(item => item.LogicalBytes) + review.UnknownLogicalBytes == root.Size &&
        review.Findings.Sum(item => item.AllocatedBytes) + review.UnknownAllocatedBytes == root.AllocatedSize &&
        review.Findings.Sum(item => item.UnknownAllocationFiles) + review.UnknownAllocationFiles == root.UnknownAllocationFiles;

    private static string Signature(SoftwareDataReviewResult result) => string.Join(";", result.Findings
        .OrderBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
        .Select(item => $"{item.RelativePath.ToUpperInvariant()}:{item.Category}:{item.LogicalBytes}:{item.AllocatedBytes}:{item.UnknownAllocationFiles}:{item.Conflict}")) +
        $"|{result.UnknownLogicalBytes}:{result.UnknownAllocatedBytes}:{result.UnknownAllocationFiles}:{result.Incomplete}:{result.CoverageComplete}";

    private sealed class Failure(string code) : Exception(code)
    {
        internal string Code { get; } = code;
    }
}

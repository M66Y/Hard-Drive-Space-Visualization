using DiskAtlas;

namespace DiskAtlas.SoftwareAnalysis;

// Test-only model. ProductId is supplied by a synthetic fixture; this class
// neither discovers real product identities nor reads directories or files.
internal enum SoftwareDataCategory { CacheClue, UserData, SharedLocation, Unknown }

internal sealed record SoftwareDataReviewContext(
    SoftwareOverview Software, SoftwareLocation Location, ScanResult Scan, long Generation, string ProductId, int RuleSetVersion);

internal sealed record SoftwareDataRule(
    string Id, int Version, string ProductId, SoftwareLocationKind LocationKind,
    string RelativePath, SoftwareDataCategory Category, string SourceTitle, string SourceUrl);

internal sealed record SoftwareDataFinding(
    string RelativePath, SoftwareDataCategory Category, IReadOnlyList<SoftwareDataRule> Rules,
    long LogicalBytes, long AllocatedBytes, long UnknownAllocationFiles,
    bool Incomplete, bool SharedAllocation, bool Conflict);

// Unknown* are only the unmatched remainder; an explicit Unknown finding still
// owns its range. CoverageComplete describes rule processing, not known uses.
internal sealed record SoftwareDataReviewResult(
    SoftwareDataReviewContext Context, IReadOnlyList<SoftwareDataFinding> Findings,
    long UnknownLogicalBytes, long UnknownAllocatedBytes, long UnknownAllocationFiles,
    bool Incomplete, bool CoverageComplete)
{
    internal bool IsCurrent(SoftwareDataReviewContext context) =>
        ReferenceEquals(Context.Software, context.Software) &&
        ReferenceEquals(Context.Location, context.Location) &&
        ReferenceEquals(Context.Scan, context.Scan) && Context.Generation == context.Generation &&
        string.Equals(Context.ProductId, context.ProductId, StringComparison.Ordinal) && Context.RuleSetVersion == context.RuleSetVersion;
}

internal static class SoftwareDataReviewCandidate
{
    private const int MaxRules = 64;
    private sealed record Match(DiskEntry Node, string RelativePath, SoftwareDataRule Rule);

    internal static SoftwareDataReviewResult Review(
        SoftwareDataReviewContext context, IEnumerable<SoftwareDataRule> rules, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rules);
        token.ThrowIfCancellationRequested();
        if (context.RuleSetVersion < 1 || !context.Location.CanScan || !context.Software.Locations.Any(location => ReferenceEquals(location, context.Location)) ||
            !string.Equals(Key(context.Scan.Root.Path), Key(context.Location.Path), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Review requires one included location and its own scan result.", nameof(context));

        var matches = new List<Match>();
        var ruleIds = new Dictionary<string, SoftwareDataRule>(StringComparer.Ordinal);
        int count = 0;
        bool coverageComplete = true;
        foreach (SoftwareDataRule rule in rules)
        {
            token.ThrowIfCancellationRequested();
            if (++count > MaxRules) { matches.Clear(); coverageComplete = false; break; }
            string relative = ValidateRule(rule);
            if (ruleIds.TryGetValue(rule.Id, out SoftwareDataRule? prior))
            {
                if (prior != rule) throw new ArgumentException("One rule ID cannot select conflicting versions or definitions.", nameof(rules));
                continue;
            }
            ruleIds.Add(rule.Id, rule);
            if (!string.Equals(rule.ProductId, context.ProductId, StringComparison.Ordinal) ||
                rule.LocationKind != context.Location.Kind) continue;
            if (Find(context.Scan.Root, relative, token) is { } node)
                matches.Add(new(node, Relative(context.Scan.Root, node), rule));
        }

        var findings = new List<SoftwareDataFinding>();
        var ordered = matches.OrderBy(match => Depth(match.RelativePath))
            .ThenBy(match => match.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray();
        var consumed = new HashSet<DiskEntry>();
        foreach (Match outer in ordered)
        {
            token.ThrowIfCancellationRequested();
            if (consumed.Contains(outer.Node)) continue;
            Match[] covered = ordered.Where(match => Contains(outer.RelativePath, match.RelativePath)).ToArray();
            foreach (Match match in covered) consumed.Add(match.Node);
            SoftwareDataRule[] evidence = covered.Select(match => match.Rule).Distinct()
                .OrderBy(rule => rule.Id, StringComparer.Ordinal).ThenBy(rule => rule.Version)
                .ThenBy(rule => rule.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray();
            bool conflict = evidence.Select(rule => rule.Category).Distinct().Skip(1).Any();
            if (outer.Node.Size < 0 || outer.Node.AllocatedSize < 0 || outer.Node.UnknownAllocationFiles < 0)
                throw new ArgumentException("Review requires nonnegative scan aggregates.", nameof(context));
            findings.Add(new(outer.RelativePath, conflict ? SoftwareDataCategory.Unknown : outer.Rule.Category,
                Array.AsReadOnly(evidence), outer.Node.Size, outer.Node.AllocatedSize, outer.Node.UnknownAllocationFiles,
                outer.Node.Incomplete || outer.Node.UnknownAllocationFiles > 0,
                HasHardLinks(outer.Node, token), conflict));
        }

        long logical = 0, allocated = 0, unknown = 0;
        foreach (SoftwareDataFinding finding in findings)
        {
            token.ThrowIfCancellationRequested();
            logical = checked(logical + finding.LogicalBytes);
            allocated = checked(allocated + finding.AllocatedBytes);
            unknown = checked(unknown + finding.UnknownAllocationFiles);
        }
        DiskEntry root = context.Scan.Root;
        if (logical > root.Size || allocated > root.AllocatedSize || unknown > root.UnknownAllocationFiles)
            throw new ArgumentException("Scan aggregates do not cover the disjoint review ranges.", nameof(context));
        token.ThrowIfCancellationRequested();
        return new(context, findings.AsReadOnly(), root.Size - logical, root.AllocatedSize - allocated,
            root.UnknownAllocationFiles - unknown,
            root.Incomplete || root.UnknownAllocationFiles > 0 || context.Scan.Skipped > 0 ||
                context.Scan.Source is { ExcludedReparseEntries: > 0 }, coverageComplete);
    }

    private static string ValidateRule(SoftwareDataRule rule)
    {
        if (rule == null || string.IsNullOrWhiteSpace(rule.Id) || rule.Version < 1 ||
            string.IsNullOrWhiteSpace(rule.ProductId) || string.IsNullOrWhiteSpace(rule.RelativePath) ||
            string.IsNullOrWhiteSpace(rule.SourceTitle) ||
            !Uri.TryCreate(rule.SourceUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !Enum.IsDefined(rule.Category) || !Enum.IsDefined(rule.LocationKind))
            throw new ArgumentException("Review rule requires identity, version, category and a source URL.", nameof(rule));
        string value = rule.RelativePath.Replace('/', '\\');
        if (value == ".") return value;
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith('\\') || Path.IsPathRooted(value) ||
            value.IndexOfAny([':', '\0', '*', '?', '"', '<', '>', '|']) >= 0)
            throw new ArgumentException("Review rule requires a relative path inside the selected root.", nameof(rule));
        value = value.TrimEnd('\\');
        string[] parts = value.Split('\\');
        if (parts.Any(part => part.Length == 0 || part is "." or ".."))
            throw new ArgumentException("Review rule cannot escape or alias its selected root.", nameof(rule));
        return string.Join('\\', parts);
    }

    private static DiskEntry? Find(DiskEntry root, string relative, CancellationToken token)
    {
        if (relative == ".") return root;
        DiskEntry current = root;
        foreach (string part in relative.Split('\\'))
        {
            token.ThrowIfCancellationRequested();
            DiskEntry? found = null;
            foreach (DiskEntry child in current.Children)
            {
                token.ThrowIfCancellationRequested();
                if (!string.Equals(child.Name, part, StringComparison.OrdinalIgnoreCase)) continue;
                if (found != null || !ReferenceEquals(child.Parent, current) || !child.HasExpectedParentPath())
                    throw new ArgumentException("Review requires an unambiguous scan tree.", nameof(root));
                found = child;
            }
            if (found == null) return null;
            current = found;
        }
        return current;
    }

    private static bool HasHardLinks(DiskEntry node, CancellationToken token)
    {
        if (node.SharedAllocation || node.Storage is { LinkCount: > 1 }) return true;
        foreach (DiskEntry child in node.Descendants())
        {
            token.ThrowIfCancellationRequested();
            if (child.SharedAllocation || child.Storage is { LinkCount: > 1 }) return true;
        }
        return false;
    }

    private static string Key(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static string Relative(DiskEntry root, DiskEntry node) =>
        ReferenceEquals(root, node) ? "." : Path.GetRelativePath(root.Path, node.Path).Replace('/', '\\');
    private static int Depth(string relative) => relative == "." ? 0 : relative.Count(character => character == '\\') + 1;
    private static bool Contains(string outer, string inner) => outer == "." ||
        string.Equals(outer, inner, StringComparison.OrdinalIgnoreCase) ||
        inner.StartsWith(outer + "\\", StringComparison.OrdinalIgnoreCase);
}

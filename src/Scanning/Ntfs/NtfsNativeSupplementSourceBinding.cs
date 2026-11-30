#if ASUKALENS_TEST_HOST
namespace DiskAtlas.NtfsPrototype;

// Test-host contract shared by the real private VSS owner and synthetic tests.
// A matching root identity alone is insufficient: the inventory instance,
// owner generation, and selected snapshot root must all remain the same.
internal sealed class NtfsNativeSupplementSourceBinding
{
    internal readonly record struct OwnerState(bool Active, object Generation, string Root,
        FileIdentity RootIdentity);

    private readonly NtfsSnapshotNamespaceResult inventory;
    private readonly object generation;
    private readonly string root;
    private readonly FileIdentity rootIdentity;
    private readonly Func<OwnerState> state;
    private int retired;

    internal NtfsNativeSupplementSourceBinding(NtfsSnapshotNamespaceResult inventory,
        object generation, string root, FileIdentity rootIdentity, Func<OwnerState> state)
    {
        this.inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        this.generation = generation ?? throw new ArgumentNullException(nameof(generation));
        this.root = root ?? throw new ArgumentNullException(nameof(root));
        this.rootIdentity = rootIdentity;
        this.state = state ?? throw new ArgumentNullException(nameof(state));
        if (root.Length == 0 || inventory.RootIdentity != rootIdentity || !Current(inventory))
            throw Failure();
    }

    internal bool Current(NtfsSnapshotNamespaceResult candidate)
    {
        if (Volatile.Read(ref retired) != 0 || !ReferenceEquals(candidate, inventory)) return false;
        var observed = state();
        return observed.Active && ReferenceEquals(observed.Generation, generation) &&
            string.Equals(observed.Root, root, StringComparison.Ordinal) &&
            observed.RootIdentity == rootIdentity;
    }

    internal void EnsureCurrent()
    {
        if (!Current(inventory)) throw Failure();
    }

    // No path from an external caller is accepted. The exact inventory-relative
    // spelling is validated by the candidate before it reaches this method.
    internal string SnapshotPath(string relative)
    {
        EnsureCurrent();
        var parts = NtfsPersonalSnapshotSource.RelativeSegments(relative, relative.Length == 0);
        string path = parts.Length == 0 ? root : root.TrimEnd('\\');
        foreach (string part in parts) path += "\\" + part;
        EnsureCurrent();
        return path;
    }

    internal void Invalidate() => Volatile.Write(ref retired, 1);

    internal static void RetireBeforeNativeCleanup(NtfsNativeSupplementSourceBinding? binding,
        DiskAtlas.NtfsNativeSupplementAncestorCandidate.CallbackSource? source)
    {
        binding?.Invalidate();
        source?.Close();
    }

    private static NtfsVssProbeException Failure() => new("VssSnapshotNative");
}
#endif

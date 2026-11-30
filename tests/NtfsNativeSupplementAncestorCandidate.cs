using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

// Test-host-only policy. Synthetic tests provide callbacks; the private VSS
// owner may provide native callbacks after binding its own immutable snapshot.
// This type never creates a snapshot or grants a caller snapshot authority.
internal sealed class NtfsNativeSupplementAncestorCandidate : IDisposable
{
    internal const int MaximumProofs = 8192;
    internal const int MaximumPathCharacters = 4 * 1024 * 1024;
    private const int MaximumRelativePath = 32767;
    private const int MaximumDepth = 512;

    internal interface IMetadataLease : IDisposable
    {
        NtfsSnapshotNativeSize Read(CancellationToken token);
    }

    internal sealed class CallbackSource
    {
        private readonly object gate = new();
        private readonly object generation = new();
        private readonly HashSet<NtfsNativeSupplementAncestorCandidate> leases = [];
        private readonly Func<string, FileAttributes> attributes;
        private readonly Func<string, NtfsSnapshotSizeRequest, CancellationToken, IMetadataLease> open;
        private readonly Func<bool>? ownerCurrent;
        private readonly Action? ancestorAttributeRead;
        private bool closed;

        internal CallbackSource(NtfsSnapshotNamespaceResult inventory,
            Func<string, FileAttributes> attributes,
            Func<string, NtfsSnapshotSizeRequest, CancellationToken, IMetadataLease> open,
            Func<bool>? ownerCurrent = null, Action? ancestorAttributeRead = null)
        {
            Inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            this.attributes = attributes ?? throw new ArgumentNullException(nameof(attributes));
            this.open = open ?? throw new ArgumentNullException(nameof(open));
            this.ownerCurrent = ownerCurrent;
            this.ancestorAttributeRead = ancestorAttributeRead;
        }

        internal NtfsSnapshotNamespaceResult Inventory { get; }
        internal NtfsNativeSupplementAncestorCandidate BeginLease(CancellationToken lifetime = default,
            int maximumProofs = MaximumProofs, int maximumPathCharacters = MaximumPathCharacters)
        {
            if (maximumProofs is < 0 or > MaximumProofs ||
                maximumPathCharacters is < 0 or > MaximumPathCharacters)
                throw Failure();
            // Check the owner outside this gate: its callback may enter the VSS
            // source gate. Cleanup closes this source after releasing that gate.
            if (ownerCurrent != null && !ownerCurrent()) throw Failure();
            lock (gate)
            {
                if (closed) throw Failure();
                var lease = new NtfsNativeSupplementAncestorCandidate(this, generation, lifetime,
                    maximumProofs, maximumPathCharacters);
                leases.Add(lease);
                return lease;
            }
        }

        internal void Close()
        {
            NtfsNativeSupplementAncestorCandidate[] pending;
            lock (gate)
            {
                closed = true;
                pending = leases.ToArray();
            }
            // Do not enter a lease gate while holding the source gate. The
            // production owner has the same teardown lock-order constraint.
            foreach (var lease in pending) lease.Invalidate();
        }

        internal bool Current(object token)
        {
            lock (gate)
                if (closed || !ReferenceEquals(generation, token)) return false;
            return ownerCurrent == null || ownerCurrent();
        }
        internal void Release(NtfsNativeSupplementAncestorCandidate lease)
        {
            lock (gate) leases.Remove(lease);
        }
        internal FileAttributes Attributes(string relative) => attributes(relative);
        internal void ObserveAncestorAttribute() => ancestorAttributeRead?.Invoke();
        internal IMetadataLease Open(string relative, NtfsSnapshotSizeRequest request, CancellationToken token) =>
            open(relative, request, token);
    }

    private sealed record PathNode(NtfsSnapshotNamespaceEntry Entry, string Relative);
    private sealed record Proof(NtfsSnapshotNamespaceEntry Entry, string Relative, Proof? Parent);
    private readonly CallbackSource source;
    private readonly object sourceGeneration;
    private readonly CancellationToken lifetime;
    private readonly CancellationTokenRegistration cancellation;
    private readonly object gate = new();
    private readonly Dictionary<int, Proof> proofs = [];
    private readonly int maximumProofs, maximumPathCharacters;
    private int proofCharacters, retired, fullPathFallbacks;
    private bool exhausted;

    private NtfsNativeSupplementAncestorCandidate(CallbackSource source, object sourceGeneration,
        CancellationToken lifetime, int maximumProofs, int maximumPathCharacters)
    {
        this.source = source;
        this.sourceGeneration = sourceGeneration;
        this.lifetime = lifetime;
        this.maximumProofs = maximumProofs;
        this.maximumPathCharacters = maximumPathCharacters;
        cancellation = lifetime.Register(Invalidate);
    }

    internal int ProofCount { get { lock (gate) return proofs.Count; } }
    internal int ProofCharacters { get { lock (gate) return proofCharacters; } }
    internal bool Retired => Volatile.Read(ref retired) != 0;
    internal int FullPathFallbacks => Volatile.Read(ref fullPathFallbacks);

    internal NtfsSnapshotNativeSize Lookup(NtfsSnapshotNamespaceResult inventory,
        NtfsSnapshotSizeRequest request, CancellationToken token = default,
        long? expectedAllocatedBytes = null, uint? expectedLinkCount = null, int minimumLinks = 1)
    {
        try
        {
            Active(token);
            if (!ReferenceEquals(inventory, source.Inventory) || request == null || minimumLinks < 1 ||
                expectedAllocatedBytes < 0) throw Failure();
            var chain = BuildPath(inventory, request);
            var ancestors = chain.Count == 1 ? [] : chain.GetRange(0, chain.Count - 1);
            int reused = PrefixLength(ancestors);
            if (reused == 0) Interlocked.Increment(ref fullPathFallbacks);

            // Every source callback runs outside the proof gate. Only the
            // already verified ancestor prefix may skip attribute queries.
            for (int i = reused; i < ancestors.Count; i++)
            {
                Active(token);
                source.ObserveAncestorAttribute();
                var observed = source.Attributes(ancestors[i].Relative);
                if ((observed & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw Failure();
            }
            var leaf = chain[^1];
            Active(token);
            var leafAttributes = source.Attributes(leaf.Relative);
            if ((leafAttributes & FileAttributes.ReparsePoint) != 0 ||
                ((leafAttributes & FileAttributes.Directory) != 0) != request.Directory)
                throw Failure();
            Active(token);
            NtfsSnapshotNativeSize native;
            using (var handle = source.Open(leaf.Relative, request, token))
            {
                if (handle == null) throw Failure();
                native = handle.Read(token);
                Active(token);
                ValidateNative(native, request, inventory.RootIdentity.Volume,
                    expectedAllocatedBytes, expectedLinkCount, minimumLinks);
            }
            Active(token);
            // The real snapshot inventory is immutable. Synthetic callers can
            // mutate a backing collection, so reject a changed chain before a
            // proof is published or a result is returned.
            var after = BuildPath(inventory, request);
            if (after.Count != chain.Count) throw Failure();
            for (int i = 0; i < chain.Count; i++)
                if (after[i] != chain[i]) throw Failure();
            Publish(ancestors, token);
            Active(token);
            return native;
        }
        catch
        {
            Invalidate();
            token.ThrowIfCancellationRequested();
            lifetime.ThrowIfCancellationRequested();
            throw Failure();
        }
    }

    private static List<PathNode> BuildPath(NtfsSnapshotNamespaceResult inventory, NtfsSnapshotSizeRequest request)
    {
        var entries = inventory.Entries;
        if (entries.Count is < 1 or > 1048576 || request.EntryIndex < 0 || request.EntryIndex >= entries.Count ||
            inventory.RootIdentity != entries[0].Identity)
            throw Failure();
        var reversed = new List<NtfsSnapshotNamespaceEntry>();
        int current = request.EntryIndex;
        while (true)
        {
            if (current < 0 || current >= entries.Count || reversed.Count > MaximumDepth)
                throw Failure();
            var entry = entries[current];
            if (entry == null || entry.Index != current || entry.Reparse ||
                (entry.Attributes & FileAttributes.ReparsePoint) != 0 ||
                entry.Identity.Volume != inventory.RootIdentity.Volume || entry.Identity.High != 0 ||
                entry.Identity.Low >> 48 == 0)
                throw Failure();
            if (current == 0)
            {
                if (entry.ParentIndex != -1 || entry.Name != "" || !entry.Directory)
                    throw Failure();
                reversed.Add(entry);
                break;
            }
            if (entry.ParentIndex < 0 || entry.ParentIndex >= current || !ValidName(entry.Name) ||
                (current != request.EntryIndex && !entry.Directory))
                throw Failure();
            reversed.Add(entry);
            current = entry.ParentIndex;
        }
        reversed.Reverse();
        var chain = new List<PathNode>(reversed.Count);
        string relative = "";
        foreach (var entry in reversed)
        {
            if (entry.Index != 0)
                relative = relative.Length == 0 ? entry.Name : relative + "/" + entry.Name;
            if (relative.Length > MaximumRelativePath ||
                !string.Equals(inventory.RelativePath(entry.Index), relative, StringComparison.Ordinal))
                throw Failure();
            chain.Add(new(entry, relative));
        }
        var leaf = chain[^1].Entry;
        if (leaf.Identity != request.Identity || leaf.Directory != request.Directory ||
            (request.Directory && request.ExpectedLogicalBytes.HasValue))
            throw Failure();
        return chain;
    }

    private int PrefixLength(List<PathNode> ancestors)
    {
        lock (gate)
        {
            if (retired != 0) throw Failure();
            // The approved bound is conservative: once either budget is full,
            // even an already proven path uses the original full resolver.
            if (exhausted || proofs.Count >= maximumProofs ||
                proofCharacters >= maximumPathCharacters) return 0;
            Proof? previous = null;
            int matched = 0;
            foreach (var ancestor in ancestors)
            {
                if (!proofs.TryGetValue(ancestor.Entry.Index, out var found)) break;
                if (found.Entry != ancestor.Entry ||
                    !string.Equals(found.Relative, ancestor.Relative, StringComparison.Ordinal) ||
                    !ReferenceEquals(found.Parent, previous))
                    throw Failure();
                previous = found;
                matched++;
            }
            // A partially proven path takes the original full resolver. Only
            // a complete root-to-parent proof may omit ancestor attributes.
            return matched == ancestors.Count ? matched : 0;
        }
    }

    private void Publish(List<PathNode> ancestors, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (retired != 0) throw Failure();
            if (exhausted || maximumProofs == 0) return;
            Proof? previous = null;
            int existing = 0;
            foreach (var ancestor in ancestors)
            {
                if (!proofs.TryGetValue(ancestor.Entry.Index, out var found)) break;
                if (found.Entry != ancestor.Entry ||
                    !string.Equals(found.Relative, ancestor.Relative, StringComparison.Ordinal) ||
                    !ReferenceEquals(found.Parent, previous))
                    throw Failure();
                previous = found;
                existing++;
            }
            int needed = ancestors.Count - existing;
            long additionalCharacters = 0;
            for (int i = existing; i < ancestors.Count; i++)
                additionalCharacters += ancestors[i].Relative.Length;
            if (needed > maximumProofs - proofs.Count ||
                additionalCharacters > maximumPathCharacters - proofCharacters)
            {
                exhausted = true;
                return;
            }
            for (int i = existing; i < ancestors.Count; i++)
            {
                var node = ancestors[i];
                var proof = new Proof(node.Entry, node.Relative, previous);
                proofs.Add(node.Entry.Index, proof);
                proofCharacters += node.Relative.Length;
                previous = proof;
            }
            if (proofs.Count >= maximumProofs || proofCharacters >= maximumPathCharacters)
                exhausted = true;
        }
    }

    private void Active(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lifetime.ThrowIfCancellationRequested();
        if (Volatile.Read(ref retired) != 0 || !source.Current(sourceGeneration)) throw Failure();
    }
    internal void Invalidate()
    {
        lock (gate)
        {
            Volatile.Write(ref retired, 1);
            proofs.Clear();
            proofCharacters = 0;
        }
    }
    public void Dispose()
    {
        Invalidate();
        cancellation.Dispose();
        source.Release(this);
    }
    private static bool ValidName(string value) =>
        value.Length is >= 1 and <= 255 && value is not ("." or "..") &&
        !value.Any(c => char.IsControl(c) || c is '/' or '\\' or ':');
    private static void ValidateNative(NtfsSnapshotNativeSize observed, NtfsSnapshotSizeRequest request,
        ulong rootVolume, long? expectedAllocatedBytes, uint? expectedLinkCount, int minimumLinks)
    {
        var storage = observed?.Storage;
        if (storage == null || observed!.Directory != request.Directory || observed.DeletePending ||
            storage.Identity != request.Identity || storage.Identity.Volume != rootVolume ||
            storage.WritableHandleOpen || !storage.Modified.HasValue ||
            storage.AllocatedBytes < 0 || storage.LinkCount < minimumLinks ||
            (expectedLinkCount.HasValue && storage.LinkCount != expectedLinkCount.Value) ||
            (expectedAllocatedBytes.HasValue && storage.AllocatedBytes != expectedAllocatedBytes.Value) ||
            (request.ExpectedLogicalBytes.HasValue && storage.LogicalBytes != request.ExpectedLogicalBytes.Value) ||
            (request.Directory ? storage.LogicalBytes != -1 || storage.AllocatedBytes != 0 : storage.LogicalBytes < 0))
            throw Failure();
    }
    private static NtfsVssProbeException Failure() => new("VssSnapshotNative");
}

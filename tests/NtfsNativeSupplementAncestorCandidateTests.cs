using System.Collections.Concurrent;
using DiskAtlas.NtfsPrototype;

namespace DiskAtlas;

// Every callback below is synthetic. It never creates a snapshot or opens a file.
internal static class NtfsNativeSupplementAncestorCandidateTests
{
    private static readonly DateTime Stamp = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Local);
    private static FileIdentity Id(int slot) => new(7, (1UL << 48) | (uint)(slot + 1), 0);

    private sealed class Fixture
    {
        private readonly ConcurrentDictionary<string, int> attributeCalls = new(StringComparer.Ordinal);
        private readonly Dictionary<string, FileAttributes> attributes = new(StringComparer.Ordinal);
        private readonly Dictionary<int, NtfsSnapshotNativeSize> facts = [];
        private readonly List<string?> cachedPaths;
        internal readonly NtfsSnapshotNamespaceResult Inventory;
        internal readonly NtfsSnapshotSizeRequest[] Requests;
        internal readonly int AliasIndex;
        internal Action<string>? OnAttribute;
        internal Action<string, NtfsSnapshotSizeRequest>? OnOpen;
        internal Action<NtfsSnapshotSizeRequest>? OnRead;
        internal Action<NtfsSnapshotSizeRequest>? OnDispose;
        internal int Opened, Read, Disposed;

        internal Fixture(int parents, int filesPerParent, bool alias = false, int nestedDepth = 1, bool flat = false)
        {
            if (parents < 1 || filesPerParent < 1 || nestedDepth < 1 || flat && parents != 1)
                throw new ArgumentOutOfRangeException(nameof(parents));
            var entries = new List<NtfsSnapshotNamespaceEntry>();
            var paths = new List<string?>();
            var requests = new List<NtfsSnapshotSizeRequest>();
            void Add(int parent, string name, FileIdentity id, bool directory, string path, uint links = 1)
            {
                int index = entries.Count;
                entries.Add(new(index, parent, name, id, directory ? FileAttributes.Directory : FileAttributes.Archive, false)
                { Modified = Stamp });
                paths.Add(path);
                attributes.Add(path, directory ? FileAttributes.Directory : FileAttributes.Archive);
                if (!directory)
                {
                    requests.Add(new(index, id, false, 32));
                    facts.Add(index, new(new(id, 4096, links, false, 32, Stamp), false));
                }
            }
            Add(-1, "", Id(0), true, "");
            int nextIdentity = 1;
            for (int parent = 0; parent < parents; parent++)
            {
                int parentIndex = 0;
                string folderPath = "";
                if (!flat)
                {
                    for (int level = 0; level < nestedDepth; level++)
                    {
                        string folder = level == 0 ? "d" + parent.ToString("D5") : "n" + level.ToString("D5");
                        folderPath = folderPath.Length == 0 ? folder : folderPath + "/" + folder;
                        int index = entries.Count;
                        Add(parentIndex, folder, Id(nextIdentity++), true, folderPath);
                        parentIndex = index;
                    }
                }
                for (int file = 0; file < filesPerParent; file++)
                {
                    string name = "f" + file.ToString("D5") + ".bin";
                    Add(parentIndex, name, Id(nextIdentity++), false,
                        folderPath.Length == 0 ? name : folderPath + "/" + name,
                        alias && parent == 0 && file == 0 ? 2u : 1u);
                }
            }
            if (alias)
            {
                int original = requests[0].EntryIndex;
                int parent = entries[original].ParentIndex;
                string aliasName = "alias.bin";
                string prefix = paths[parent] ?? "";
                Add(parent, aliasName, entries[original].Identity, false,
                    prefix.Length == 0 ? aliasName : prefix + "/" + aliasName, 2);
                AliasIndex = entries.Count - 1;
            }
            else AliasIndex = -1;
            int dirs = flat ? 0 : parents * nestedDepth, files = requests.Count;
            var report = new NtfsSnapshotNamespaceReport("snapshot-namespace-v1", entries.Count, files, dirs,
                files - (alias ? 1 : 0), 0, dirs + 1, 0, 0, entries.Sum(e => e.Name.Length), dirs + 1, true);
            Inventory = new(report, entries, paths, entries[0].Identity, NtfsScanLimits.Large);
            cachedPaths = paths;
            Requests = requests.ToArray();
        }

        internal NtfsNativeSupplementAncestorCandidate.CallbackSource Source(Func<bool>? ownerCurrent = null) =>
            new(Inventory, Attributes, Open, ownerCurrent);
        internal int AttributeCalls => attributeCalls.Values.Sum();
        internal int LeafAttributeCalls => Requests.Sum(r => Count(Inventory.RelativePath(r.EntryIndex)));
        internal int Count(string relative) => attributeCalls.TryGetValue(relative, out int count) ? count : 0;
        internal void SetAttributes(string relative, FileAttributes value) => attributes[relative] = value;
        internal void SetFact(int index, NtfsSnapshotNativeSize value) => facts[index] = value;
        internal void ChangeEntry(int index, Func<NtfsSnapshotNamespaceEntry, NtfsSnapshotNamespaceEntry> change)
        {
            var values = (List<NtfsSnapshotNamespaceEntry>)Inventory.Entries;
            values[index] = change(values[index]);
        }
        internal void ChangeCachedPath(int index, string path)
        {
            // Deliberately mutate the original path collection captured by the inventory.
            cachedPaths[index] = path;
        }

        private FileAttributes Attributes(string relative)
        {
            attributeCalls.AddOrUpdate(relative, 1, (_, old) => old + 1);
            OnAttribute?.Invoke(relative);
            if (!attributes.TryGetValue(relative, out var value)) throw new IOException("SyntheticAttributeMissing");
            return value;
        }
        private NtfsNativeSupplementAncestorCandidate.IMetadataLease Open(string relative,
            NtfsSnapshotSizeRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!string.Equals(relative, Inventory.RelativePath(request.EntryIndex), StringComparison.Ordinal))
                throw new IOException("SyntheticLeafPathMismatch");
            OnOpen?.Invoke(relative, request);
            Interlocked.Increment(ref Opened);
            return new MetadataLease(this, request);
        }
        private sealed class MetadataLease(Fixture owner, NtfsSnapshotSizeRequest request) :
            NtfsNativeSupplementAncestorCandidate.IMetadataLease
        {
            private int disposed;
            public NtfsSnapshotNativeSize Read(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Interlocked.Increment(ref owner.Read);
                owner.OnRead?.Invoke(request);
                return owner.facts[request.EntryIndex];
            }
            public void Dispose()
            {
                if (Interlocked.Exchange(ref disposed, 1) != 0) return;
                Interlocked.Increment(ref owner.Disposed);
                owner.OnDispose?.Invoke(request);
            }
        }

        // Same root-to-leaf attribute sequence as the current full resolver,
        // followed by the same modeled leaf open and authoritative facts.
        internal NtfsSnapshotNativeSize Original(NtfsSnapshotSizeRequest request)
        {
            string relative = Inventory.RelativePath(request.EntryIndex);
            var names = relative.Split('/');
            if ((Attributes("") & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("SyntheticRootChanged");
            string path = "";
            for (int i = 0; i < names.Length; i++)
            {
                path = path.Length == 0 ? names[i] : path + "/" + names[i];
                var found = Attributes(path);
                if ((found & FileAttributes.ReparsePoint) != 0 ||
                    ((found & FileAttributes.Directory) != 0) != (i < names.Length - 1))
                    throw new IOException("SyntheticPathChanged");
            }
            using var handle = Open(relative, request, CancellationToken.None);
            var native = handle.Read(CancellationToken.None);
            if (native.Storage.Identity != request.Identity || native.Directory || native.DeletePending ||
                native.Storage.LogicalBytes != request.ExpectedLogicalBytes || native.Storage.AllocatedBytes != 4096 ||
                native.Storage.LinkCount < 1)
                throw new IOException("SyntheticMetadataChanged");
            return native;
        }
    }

    internal static int Run()
    {
        int checks = 0;
        void Check(bool condition, string label)
        {
            if (!condition)
            {
                Console.Error.WriteLine("Native ancestor synthetic check failed: " + label);
                throw new InvalidOperationException(label);
            }
            checks++;
        }
        void Reject(Action action, string label)
        {
            try { action(); }
            catch { checks++; return; }
            Check(false, label);
        }

        // Compare every result with the modeled original resolver at the
        // same 10,000-leaf shape. Attribute counts are the only permitted gain.
        var original = new Fixture(100, 100);
        var candidate = new Fixture(100, 100);
        var expected = original.Requests.Select(original.Original).ToArray();
        using (var source = candidate.Source().BeginLease())
        {
            for (int i = 0; i < candidate.Requests.Length; i++)
            {
                var actual = source.Lookup(candidate.Inventory, candidate.Requests[i],
                    expectedAllocatedBytes: 4096, expectedLinkCount: 1);
                Check(actual == expected[i], "candidate and original authoritative facts agree");
            }
            Check(source.ProofCount is >= 101 and <= NtfsNativeSupplementAncestorCandidate.MaximumProofs,
                "bounded proofs cover shared ancestors");
            Check(source.ProofCharacters <= NtfsNativeSupplementAncestorCandidate.MaximumPathCharacters,
                "retained relative path character budget");
            Check(candidate.AttributeCalls < original.AttributeCalls / 2 &&
                candidate.LeafAttributeCalls == candidate.Requests.Length,
                "shared ancestor calls fall while every leaf attribute remains checked");
            Check(candidate.Opened == original.Opened && candidate.Read == original.Read &&
                candidate.Disposed == original.Disposed && candidate.Opened == 10000,
                "every unique leaf still opens, reads, and releases a metadata lease");
        }
        Console.WriteLine($"Synthetic 10000 leaves: original_attribute_calls={original.AttributeCalls}; " +
            $"candidate_attribute_calls={candidate.AttributeCalls}; " +
            $"original_leaf_opens={original.Opened}; candidate_leaf_opens={candidate.Opened}; " +
            $"candidate_leaf_reads={candidate.Read}; no real disk timing");

        foreach (int capacity in new[] { 0, 1, 8192 })
        {
            var fixture = new Fixture(3, 2);
            using var lease = fixture.Source().BeginLease(maximumProofs: capacity);
            foreach (var request in fixture.Requests) _ = lease.Lookup(fixture.Inventory, request);
            Check(lease.ProofCount <= capacity, "proof count obeys capacity");
            Check(fixture.LeafAttributeCalls == fixture.Requests.Length &&
                fixture.Opened == fixture.Read && fixture.Read == fixture.Disposed && fixture.Read == fixture.Requests.Length,
                "capacity fallback retains all leaf verification");
            if (capacity < 2) Check(lease.FullPathFallbacks == fixture.Requests.Length,
                "insufficient capacity uses original full ancestor walk");
        }
        {
            var fixture = new Fixture(3, 2);
            using var lease = fixture.Source().BeginLease(maximumPathCharacters: 0);
            foreach (var request in fixture.Requests) _ = lease.Lookup(fixture.Inventory, request);
            Check(lease.ProofCount == 0 && lease.FullPathFallbacks == fixture.Requests.Length,
                "zero character budget falls back without losing a leaf");
        }
        foreach (bool limitCharacters in new[] { false, true })
        {
            var fixture = new Fixture(1, 2);
            using var lease = limitCharacters ? fixture.Source().BeginLease(maximumPathCharacters: "d00000".Length) :
                fixture.Source().BeginLease(maximumProofs: 2);
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[0]);
            Check(lease.ProofCount == 2 && lease.ProofCharacters == "d00000".Length,
                "first result reaches proof or character limit exactly");
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[1]);
            Check(lease.FullPathFallbacks == 2 && fixture.Count("") == 2 && fixture.Count("d00000") == 2 &&
                fixture.LeafAttributeCalls == 2 && fixture.Opened == 2 && fixture.Read == 2,
                "exactly full budget requires original full walk for next sibling");
        }
        {
            var fixture = new Fixture(8192, 1);
            using var lease = fixture.Source().BeginLease();
            foreach (var request in fixture.Requests) _ = lease.Lookup(fixture.Inventory, request);
            Check(lease.ProofCount <= NtfsNativeSupplementAncestorCandidate.MaximumProofs &&
                fixture.Opened == 8192 && fixture.Read == 8192 && fixture.Disposed == 8192,
                "proof capacity boundary preserves 8192 leaf opens");
        }
        {
            var fixture = new Fixture(8191, 2);
            using var lease = fixture.Source().BeginLease();
            for (int i = 0; i < fixture.Requests.Length; i += 2)
                _ = lease.Lookup(fixture.Inventory, fixture.Requests[i]);
            int before = fixture.Count("");
            Check(lease.ProofCount == NtfsNativeSupplementAncestorCandidate.MaximumProofs,
                "maximum proof count is reachable without overflow");
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[1]);
            Check(fixture.Count("") == before + 1 && lease.ProofCount == NtfsNativeSupplementAncestorCandidate.MaximumProofs &&
                fixture.Opened == 8192 && fixture.Disposed == 8192,
                "8192-proof exact cap falls back even for a previously proven parent");
        }
        {
            var fixture = new Fixture(1, 1);
            var source = fixture.Source();
            Reject(() => source.BeginLease(maximumProofs: -1), "negative proof limit rejected");
            Reject(() => source.BeginLease(maximumProofs: NtfsNativeSupplementAncestorCandidate.MaximumProofs + 1),
                "excessive proof limit rejected");
            Reject(() => source.BeginLease(maximumPathCharacters: -1), "negative character limit rejected");
            Reject(() => source.BeginLease(maximumPathCharacters: NtfsNativeSupplementAncestorCandidate.MaximumPathCharacters + 1),
                "excessive character limit rejected");
        }
        {
            var fixture = new Fixture(2, 2);
            using var lease = fixture.Source().BeginLease();
            foreach (var request in fixture.Requests) _ = lease.Lookup(fixture.Inventory, request);
            Check(fixture.Count("d00000/f00000.bin") == 1 && fixture.Count("d00001/f00000.bin") == 1 &&
                lease.ProofCount == 3, "same leaf name under different parents keeps separate proofs");
        }
        {
            var fixture = new Fixture(1, 1000, flat: true);
            using var lease = fixture.Source().BeginLease();
            foreach (var request in fixture.Requests) _ = lease.Lookup(fixture.Inventory, request);
            Check(lease.ProofCount == 1 && fixture.Count("") == 1 &&
                fixture.LeafAttributeCalls == 1000 && fixture.Opened == 1000,
                "flat directory reuses only the root attribute proof, not leaves");
        }
        {
            var fixture = new Fixture(1, 2, nestedDepth: 256);
            using var lease = fixture.Source().BeginLease();
            foreach (var request in fixture.Requests) _ = lease.Lookup(fixture.Inventory, request);
            Check(lease.ProofCount == 257 && fixture.LeafAttributeCalls == 2 &&
                fixture.Opened == 2 && fixture.Read == 2 && fixture.Count("") == 1,
                "deep but bounded chain retains root-to-parent proof");
        }
        {
            var fixture = new Fixture(1, 1, nestedDepth: 514);
            using var lease = fixture.Source().BeginLease();
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0]),
                "overdeep chain rejected before callbacks");
            Check(lease.Retired && fixture.AttributeCalls == 0 && fixture.Opened == 0,
                "overdeep failure cannot publish proof or open leaf");
        }
        {
            var fixture = new Fixture(1, 1, alias: true);
            using var lease = fixture.Source().BeginLease();
            var first = fixture.Requests[0];
            var actual = lease.Lookup(fixture.Inventory, first, expectedLinkCount: 2, minimumLinks: 2);
            Check(fixture.AliasIndex >= 0 && fixture.Inventory.Entries[fixture.AliasIndex].Identity == first.Identity &&
                actual.Storage.LinkCount == 2 && fixture.Opened == 1 && fixture.Read == 1,
                "upstream unique-object lookup keeps hard-link alias from multiplying opens");
        }
        {
            var fixture = new Fixture(100, 100);
            using var lease = fixture.Source().BeginLease();
            Parallel.ForEach(fixture.Requests, new ParallelOptions { MaxDegreeOfParallelism = 8 },
                request => _ = lease.Lookup(fixture.Inventory, request));
            Check(fixture.Opened == 10000 && fixture.Read == 10000 && fixture.Disposed == 10000 &&
                fixture.LeafAttributeCalls == 10000 && lease.ProofCount <= 8192,
                "eight concurrent workers preserve per-leaf verification and bounds");
        }

        // A proof is source/lease-local. Closing or cancelling retires it;
        // an equal-looking inventory object cannot borrow its provenance.
        {
            var fixture = new Fixture(1, 1);
            var source = fixture.Source();
            var lease = source.BeginLease();
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[0]);
            source.Close();
            Check(lease.Retired && lease.ProofCount == 0, "source close clears proofs");
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0]), "closed source cannot reuse proof");
            Reject(() => source.BeginLease(), "closed source cannot create another lease");
            lease.Dispose();
        }
        {
            var fixture = new Fixture(1, 1);
            var source = fixture.Source();
            var first = source.BeginLease();
            _ = first.Lookup(fixture.Inventory, fixture.Requests[0]);
            first.Dispose();
            using var second = source.BeginLease();
            Check(second.ProofCount == 0, "new lease cannot inherit old proof");
            _ = second.Lookup(fixture.Inventory, fixture.Requests[0]);
            Check(fixture.Count("") == 2, "new lease revalidates the root attributes");
        }
        {
            var fixture = new Fixture(1, 1);
            using var lease = fixture.Source().BeginLease();
            var replacement = new Fixture(1, 1);
            Reject(() => lease.Lookup(replacement.Inventory, fixture.Requests[0]),
                "equal-looking foreign inventory cannot borrow source proof");
            Check(lease.Retired && fixture.Opened == 0, "scope mismatch invalidates before leaf open");
        }
        foreach (bool wrongParent in new[] { true, false })
        {
            var fixture = new Fixture(2, 2);
            using var lease = fixture.Source().BeginLease();
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[0]);
            var target = fixture.Requests[3];
            if (wrongParent) fixture.ChangeEntry(target.EntryIndex, entry => entry with { ParentIndex = 1 });
            else fixture.ChangeCachedPath(target.EntryIndex, "d00001/F00001.bin");
            Reject(() => lease.Lookup(fixture.Inventory, target),
                "wrong parent or altered original spelling cannot borrow an existing proof");
            Check(lease.Retired && lease.ProofCount == 0 && fixture.Opened == 1,
                "namespace binding failure stops before second leaf open");
        }
        {
            using var cancel = new CancellationTokenSource();
            var fixture = new Fixture(1, 1);
            using var lease = fixture.Source().BeginLease(cancel.Token);
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[0]);
            cancel.Cancel();
            Check(lease.Retired && lease.ProofCount == 0, "lifetime cancellation clears proof");
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0]), "cancelled lifetime cannot return result");
        }
        {
            using var cancel = new CancellationTokenSource();
            var fixture = new Fixture(1, 1);
            string leaf = fixture.Inventory.RelativePath(fixture.Requests[0].EntryIndex);
            fixture.OnAttribute = path => { if (path == leaf) cancel.Cancel(); };
            using var lease = fixture.Source().BeginLease();
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0], cancel.Token),
                "cancellation directly after leaf attribute cannot enter metadata open");
            Check(lease.Retired && lease.ProofCount == 0 && fixture.Opened == 0,
                "attribute-stage cancellation invalidates without publishing proof");
        }
        {
            using var cancel = new CancellationTokenSource();
            var fixture = new Fixture(1, 1);
            fixture.OnRead = _ => cancel.Cancel();
            using var lease = fixture.Source().BeginLease();
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0], cancel.Token),
                "cancellation after metadata read cannot publish a proof or result");
            Check(lease.Retired && lease.ProofCount == 0 && fixture.Disposed == 1,
                "cancelled leaf handle releases and invalidates");
        }
        {
            var fixture = new Fixture(1, 1);
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            fixture.OnAttribute = path =>
            {
                if (path == "") { entered.Set(); release.Wait(TimeSpan.FromSeconds(5)); }
            };
            var source = fixture.Source();
            using var lease = source.BeginLease();
            var lookup = Task.Run(() =>
            {
                try { _ = lease.Lookup(fixture.Inventory, fixture.Requests[0]); return false; }
                catch { return true; }
            });
            bool closed = false;
            try
            {
                Check(entered.Wait(TimeSpan.FromSeconds(2)), "lookup reaches synthetic attribute callback");
                var close = Task.Run(source.Close);
                closed = close.Wait(TimeSpan.FromSeconds(2));
                Check(closed, "proof lock never encloses attribute callback or source teardown");
            }
            finally { release.Set(); source.Close(); }
            Check(lookup.Wait(TimeSpan.FromSeconds(2)) && lookup.Result && lease.Retired &&
                lease.ProofCount == 0 && fixture.Opened == 0,
                "source close during ancestor callback cannot publish success");
        }
        {
            var fixture = new Fixture(1, 8);
            using var entered = new CountdownEvent(8);
            using var release = new ManualResetEventSlim();
            fixture.OnRead = _ => { entered.Signal(); release.Wait(TimeSpan.FromSeconds(5)); };
            var source = fixture.Source();
            using var lease = source.BeginLease();
            var lookups = Enumerable.Range(0, 8).Select(index => Task.Factory.StartNew(() =>
            {
                try { _ = lease.Lookup(fixture.Inventory, fixture.Requests[index]); return false; }
                catch { return true; }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            try
            {
                Check(entered.Wait(TimeSpan.FromSeconds(3)), "eight workers reach synthetic metadata read");
                var close = Task.Run(source.Close);
                Check(close.Wait(TimeSpan.FromSeconds(2)), "source close does not wait on in-flight metadata callbacks");
            }
            finally { release.Set(); source.Close(); }
            Check(Task.WaitAll(lookups, TimeSpan.FromSeconds(3)) && lookups.All(t => t.Result) &&
                lease.Retired && lease.ProofCount == 0 && fixture.Opened == 8 &&
                fixture.Read == 8 && fixture.Disposed == 8,
                "eight in-flight reads fail closed and release every synthetic handle");
        }
        {
            var fixture = new Fixture(1, 8);
            using var barrier = new Barrier(8);
            fixture.OnAttribute = path =>
            {
                if (path == "" && !barrier.SignalAndWait(TimeSpan.FromSeconds(5)))
                    throw new IOException("SyntheticFirstMissBarrier");
            };
            using var lease = fixture.Source().BeginLease();
            var firstMisses = Enumerable.Range(0, 8).Select(index => Task.Factory.StartNew(() =>
                lease.Lookup(fixture.Inventory, fixture.Requests[index]), CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            Check(Task.WaitAll(firstMisses, TimeSpan.FromSeconds(8)) &&
                firstMisses.All(t => t.Result.Storage.Identity.Volume == 7) &&
                fixture.Count("") == 8 && fixture.LeafAttributeCalls == 8 &&
                fixture.Opened == 8 && fixture.Disposed == 8 && lease.ProofCount == 2,
                "eight simultaneous first misses may duplicate full checks but publish one proof chain");
        }

        // Fail closed on every leaf-specific boundary, even after the parent
        // proof was populated by a successful sibling.
        foreach (string fault in new[] { "attribute-acl", "reparse", "directory", "open-acl", "read-error",
            "identity", "logical", "allocation", "links", "delete", "writable" })
        {
            var fixture = new Fixture(1, 2);
            var source = fixture.Source();
            using var lease = source.BeginLease();
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[0]);
            var target = fixture.Requests[1];
            string path = fixture.Inventory.RelativePath(target.EntryIndex);
            switch (fault)
            {
                case "attribute-acl": fixture.OnAttribute = p => { if (p == path) throw new UnauthorizedAccessException(); }; break;
                case "reparse": fixture.SetAttributes(path, FileAttributes.ReparsePoint); break;
                case "directory": fixture.SetAttributes(path, FileAttributes.Directory); break;
                case "open-acl": fixture.OnOpen = (p, _) => { if (p == path) throw new UnauthorizedAccessException(); }; break;
                case "read-error": fixture.OnRead = r => { if (r.EntryIndex == target.EntryIndex) throw new IOException(); }; break;
                case "identity": fixture.SetFact(target.EntryIndex, new(new(Id(99999), 4096, 1, false, 32, Stamp), false)); break;
                case "logical": fixture.SetFact(target.EntryIndex, new(new(target.Identity, 4096, 1, false, 33, Stamp), false)); break;
                case "allocation": fixture.SetFact(target.EntryIndex, new(new(target.Identity, 4097, 1, false, 32, Stamp), false)); break;
                case "links": fixture.SetFact(target.EntryIndex, new(new(target.Identity, 4096, 0, false, 32, Stamp), false)); break;
                case "delete": fixture.SetFact(target.EntryIndex, new(new(target.Identity, 4096, 1, false, 32, Stamp), false, true)); break;
                case "writable": fixture.SetFact(target.EntryIndex, new(new(target.Identity, 4096, 1, true, 32, Stamp), false)); break;
            }
            Reject(() => lease.Lookup(fixture.Inventory, target, expectedAllocatedBytes: 4096, expectedLinkCount: 1),
                "leaf fault must reject: " + fault);
            Check(lease.Retired && lease.ProofCount == 0, "leaf fault invalidates proof: " + fault);
        }
        {
            var fixture = new Fixture(1, 1);
            var source = fixture.Source();
            using var lease = source.BeginLease();
            fixture.SetAttributes("d00000", FileAttributes.ReparsePoint);
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0]),
                "unproven ancestor reparse cannot be skipped");
            Check(lease.Retired && fixture.Opened == 0, "ancestor failure stops before leaf open");
        }
        {
            var fixture = new Fixture(1, 1);
            using var lease = fixture.Source().BeginLease();
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0], expectedAllocatedBytes: 4097),
                "known allocation conflict cannot be hidden by a proof");
            Check(lease.Retired, "size conflict invalidates lease");
        }
        {
            var fixture = new Fixture(1, 1);
            fixture.OnDispose = _ => throw new IOException("SyntheticDisposeFailure");
            using var lease = fixture.Source().BeginLease();
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[0]),
                "metadata lease disposal failure cannot return success");
            Check(lease.Retired && lease.ProofCount == 0 && fixture.Opened == 1 && fixture.Disposed == 1,
                "disposal failure invalidates without leaking a synthetic lease");
        }
        {
            var first = new Fixture(1, 1);
            var oldSource = first.Source();
            using var oldLease = oldSource.BeginLease();
            _ = oldLease.Lookup(first.Inventory, first.Requests[0]);
            oldSource.Close();
            var next = new Fixture(1, 1);
            using var newLease = next.Source().BeginLease();
            _ = newLease.Lookup(next.Inventory, next.Requests[0]);
            Check(oldLease.Retired && newLease.ProofCount == 2 && next.Count("") == 1 &&
                next.Opened == 1 && next.Read == 1,
                "new synthetic source after rescan has its own proof and leaf read");
        }
        {
            var fixture = new Fixture(1, 2);
            var replacement = new Fixture(1, 2);
            var generation = new object();
            object currentGeneration = generation;
            string root = @"\\?\GLOBALROOT\Device\SyntheticSnapshot\chosen";
            string currentRoot = root;
            FileIdentity identity = fixture.Inventory.RootIdentity;
            FileIdentity currentIdentity = identity;
            bool active = true;
            var binding = new NtfsNativeSupplementSourceBinding(fixture.Inventory,
                generation, root, identity,
                () => new(active, currentGeneration, currentRoot, currentIdentity));
            var observed = new List<string>();
            fixture.OnAttribute = relative => observed.Add(binding.SnapshotPath(relative));
            fixture.OnOpen = (relative, _) => observed.Add(binding.SnapshotPath(relative));
            var source = fixture.Source(() => binding.Current(fixture.Inventory));
            using var lease = source.BeginLease();
            _ = lease.Lookup(fixture.Inventory, fixture.Requests[0]);
            string expectedLeaf = root + @"\d00000\f00000.bin";
            Check(observed.Contains(root) && observed.Count(p => p == expectedLeaf) == 2,
                "bound source uses the exact selected snapshot root and leaf spelling for attributes and open");
            Check(!binding.Current(replacement.Inventory),
                "equal-looking inventory from another scan cannot borrow owner binding");
            currentGeneration = new object();
            Check(!binding.Current(fixture.Inventory), "new source generation cannot borrow old proof");
            currentGeneration = generation;
            currentRoot = root + "-other";
            Check(!binding.Current(fixture.Inventory), "different selected root cannot borrow proof");
            currentRoot = root;
            currentIdentity = Id(9876);
            Check(!binding.Current(fixture.Inventory), "different root identity cannot borrow proof");
            currentIdentity = identity;
            active = false; // Mirrors the private owner's first Cleanup transition.
            NtfsNativeSupplementSourceBinding.RetireBeforeNativeCleanup(binding, source);
            Check(lease.Retired && lease.ProofCount == 0 && !binding.Current(fixture.Inventory),
                "owner closes before native teardown and clears every ancestor proof");
            int opened = fixture.Opened;
            Reject(() => lease.Lookup(fixture.Inventory, fixture.Requests[1]),
                "closed snapshot owner cannot open a second metadata leaf");
            Check(fixture.Opened == opened, "retired binding blocks I/O before native teardown");
            Reject(() => binding.SnapshotPath("../escape"),
                "retired binding rejects even a path request");
        }
        {
            var fixture = new Fixture(1, 1);
            var generation = new object();
            const string root = @"\\?\GLOBALROOT\Device\SyntheticSnapshot\chosen";
            var binding = new NtfsNativeSupplementSourceBinding(fixture.Inventory,
                generation, root, fixture.Inventory.RootIdentity,
                () => new(true, generation, root, fixture.Inventory.RootIdentity));
            Reject(() => binding.SnapshotPath("../escape"), "binding rejects parent traversal");
            Reject(() => binding.SnapshotPath(@"d00000\other.bin"),
                "binding rejects backslash path injection");
            Check(binding.SnapshotPath("") == root &&
                binding.SnapshotPath("d00000/f00000.bin") == root + @"\d00000\f00000.bin",
                "binding handles selected root and inventory-relative leaf without normalization drift");
        }
        return checks;
    }
}

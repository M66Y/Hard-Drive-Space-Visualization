using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

namespace DiskAtlas.NtfsPrototype;

internal sealed record NtfsSnapshotSizeRequest(int EntryIndex,FileIdentity Identity,bool Directory,long? ExpectedLogicalBytes);
internal sealed record NtfsSnapshotNativeSize(FileStorageInfo Storage,bool Directory,bool DeletePending=false);
internal readonly record struct NtfsSnapshotObjectSize(FileIdentity Identity,bool Directory,long LogicalBytes,long AllocatedBytes,uint Links,bool Native)
{ internal DateTime? Modified { get; init; } }
internal sealed record NtfsSnapshotSizeIndexReport(string Revision,int ScopeObjects,int FileObjects,int DirectoryObjects,int FileEntries,
    int RawResolvedObjects,int NativeResolvedObjects,int NativeCalls,int PeakNativeWorkers,int PeakQueuedNative,int DecodedScopeRecords,
    int RawPagesRead,int UnknownObjects,long LogicalBytes,long AllocatedBytes,double RawReadMilliseconds,double ParseMilliseconds,
    double IndexMilliseconds,double NativeMilliseconds,bool Complete);
internal sealed class NtfsSnapshotSizeIndexResult(NtfsSnapshotNamespaceResult scope,
    IReadOnlyDictionary<FileIdentity,NtfsSnapshotObjectSize> objects,NtfsSnapshotSizeIndexReport report)
{
    internal NtfsSnapshotNamespaceResult Namespace{get;}=scope;
    internal IReadOnlyDictionary<FileIdentity,NtfsSnapshotObjectSize> Objects{get;}=objects;
    internal NtfsSnapshotSizeIndexReport Report{get;}=report;
}
internal sealed class NtfsSnapshotSizeException(string code):IOException(code){internal string Code{get;}=code;}

// Pure selected-scope reconciliation. Real snapshot provenance belongs to the
// private owner supplying these callbacks, not to this model or its report.
// No full-volume names or parsed NtfsRecord instances survive decoding.
internal static class NtfsSnapshotSizeIndex
{
    internal const int MaximumEntries=262144,MaximumNativeObjects=32768,NativeWorkers=8,NativeQueueCapacity=128,MaximumRawPages=4096;
    private sealed class Item(FileIdentity identity,bool directory,int entry)
    {
        internal readonly FileIdentity Identity=identity;
        internal readonly bool Directory=directory;
        internal readonly int EntryIndex=entry;
        internal int Aliases=1;
        internal bool RawSeen,NeedsNative,ModifiedConflict;
        internal NtfsSupplementReason SupplementReasons;
        internal DateTime? Modified;
        internal long? Logical,Allocated;
        internal uint? Links;
        internal NtfsSnapshotObjectSize Final;
    }
    private static void Require([DoesNotReturnIf(false)]bool condition,string code){if(!condition)throw new NtfsSnapshotSizeException(code);}
    private static T External<T>(Func<T> action,CancellationToken token,string code)
    {
        T value;try{value=action();}catch(Exception){token.ThrowIfCancellationRequested();throw new NtfsSnapshotSizeException(code);}
        token.ThrowIfCancellationRequested();return value;
    }
    private static long Add(long total,long value){Require(value>=0&&value<=long.MaxValue-total,"SnapshotSizeOverflow");return total+value;}
    private static double Milliseconds(long ticks)=>ticks*1000.0/Stopwatch.Frequency;
    private static void Peak(ref int peak,int value){int current=Volatile.Read(ref peak);while(value>current){int actual=Interlocked.CompareExchange(ref peak,value,current);if(actual==current)break;current=actual;}}

    internal static async Task<NtfsSnapshotSizeIndexResult> BuildAsync(NtfsSnapshotNamespaceResult scope,NtfsMftMap map,NtfsMftReadInto read,
        Func<ulong,bool> allocated,Func<NtfsSnapshotSizeRequest,CancellationToken,NtfsSnapshotNativeSize> lookup,CancellationToken token=default,
        NtfsScanDiagnostics? diagnostics=null
#if ASUKALENS_TEST_HOST
        , int? testMaximumNativeObjects=null
#endif
        )
    {
        token.ThrowIfCancellationRequested();long totalStart=Stopwatch.GetTimestamp();
        Require(scope!=null&&map!=null&&read!=null&&allocated!=null&&lookup!=null,"SnapshotSizeInput");
        var limits=scope.Limits;
        int entryCount=External(()=>scope.Entries.Count,token,"SnapshotSizeInput");
        Require(entryCount>=1&&entryCount<=limits.MaximumEntries&&scope.Report is {Revision:"snapshot-namespace-v1",CompleteWithinBoundary:true}&&scope.Report.Entries==entryCount,"SnapshotSizeNamespaceIncomplete");
        var geometry=map.Geometry;long valid=geometry.MftValidDataLength;
        Require(geometry is {SectorBytes:512,ClusterBytes:4096,RecordBytes:1024}&&valid>=1024&&valid%1024==0&&
            valid<=map.DataBytes&&valid<=map.InitializedBytes&&valid<=map.AllocatedBytes,"SnapshotSizeMap");
        var root=scope.RootIdentity;
        Require(root.High==0&&root.Low>>48!=0,"SnapshotSizeIdentity");
        var items=new Dictionary<FileIdentity,Item>();var bySlot=new Dictionary<ulong,Item>();
        int files=0,directories=0;long characters=0,pathCharacters=0;var directoryFlags=new bool[entryCount];
        var ownedEntries=new NtfsSnapshotNamespaceEntry[entryCount];var ownedPaths=new string?[entryCount];
        var depths=limits.CompactPaths?new int[entryCount]:null;
        for(int i=0;i<entryCount;i++)
        {
            token.ThrowIfCancellationRequested();var entry=External(()=>scope.Entries[i],token,"SnapshotSizeInput");
            Require(entry!=null&&entry.Name!=null&&entry.Index==i&&entry.Identity.Volume==root.Volume&&entry.Identity.High==0&&entry.Identity.Low>>48!=0,"SnapshotSizeIdentity");
            Require(i==0?entry.ParentIndex==-1&&entry.Identity==root&&entry.Directory&&entry.Name.Length==0:
                entry.ParentIndex>=0&&entry.ParentIndex<i&&directoryFlags[entry.ParentIndex],"SnapshotSizeNamespaceIncomplete");
            Require(i==0||entry.Name.Length is >=1 and <=255&&entry.Name is not ("." or "..")&&
                !entry.Name.Any(character=>char.IsControl(character)||character is '/' or '\\' or ':'),"SnapshotSizeNamespaceIncomplete");
            directoryFlags[i]=entry.Directory;
            ownedEntries[i]=entry;
            string prefix=i==0?"":ownedPaths[entry.ParentIndex]??throw new NtfsSnapshotSizeException("SnapshotSizeNamespaceIncomplete");
            int pathLength=prefix.Length+(prefix.Length==0?0:1)+entry.Name.Length;
            bool retainPath=!limits.CompactPaths||entry.Directory;
            if(depths!=null)
            {
                depths[i]=i==0?0:depths[entry.ParentIndex]+1;
                Require(pathLength<=32767&&depths[i]<=512,"SnapshotSizeNamespaceBudget");
            }
            Require(!retainPath||pathCharacters<=limits.MaximumCharacters-pathLength,"SnapshotSizeNamespaceBudget");
            ownedPaths[i]=retainPath?(prefix.Length==0?entry.Name:prefix+"/"+entry.Name):null;
            if(retainPath)pathCharacters+=pathLength;
            Require(!entry.Reparse&&(entry.Attributes&FileAttributes.ReparsePoint)==0,"SnapshotSizeBoundary");
            characters=Add(characters,entry.Name.Length);Require(characters<=limits.MaximumCharacters,"SnapshotSizeNamespaceBudget");
            ulong slot=entry.Identity.Low&NtfsRecordDecoder.MaximumRecordNumber;
            Require(slot<(ulong)(valid/1024),"SnapshotSizeSlotOutsideMap");
            if(items.TryGetValue(entry.Identity,out var existing))
            {
                Require(!entry.Directory&&!existing.Directory,"SnapshotSizeDirectoryAlias");existing.Aliases++;
                existing.ModifiedConflict|=existing.Modified.HasValue&&entry.Modified.HasValue&&existing.Modified.Value!=entry.Modified.Value;
                existing.Modified??=entry.Modified;
            }
            else
            {
                var item=new Item(entry.Identity,entry.Directory,i){Modified=entry.Modified};Require(bySlot.TryAdd(slot,item),"SnapshotSizeSlotReused");
                Require(External(()=>allocated(slot),token,"SnapshotSizeAllocationRead"),"SourceConsistencyFailed");items.Add(entry.Identity,item);
            }
            if(i!=0){if(entry.Directory)directories++;else files++;}
        }
        Require(scope.Report.FileEntries==files&&scope.Report.Directories==directories&&scope.Report.ReparseEntries==0&&
            scope.Report.UniqueFileObjects==items.Values.Count(item=>!item.Directory)&&scope.Report.NameCharacters==characters&&
            scope.Report.OpenedDirectories==directories+1&&scope.Report.CompletedDirectories==directories+1,"SnapshotSizeNamespaceIncomplete");
        long readTicks=0,parseTicks=0;int pages=0,decoded=0;
        byte[] page=new byte[65536];
        // Membership comes from complete same-snapshot namespace enumeration.
        // Unselected slots are neither decoded nor reported as free/valid.
        var selectedPages=bySlot.OrderBy(pair=>pair.Key).GroupBy(pair=>pair.Key/64).ToArray();
        Require(selectedPages.Length<=limits.MaximumMftPages,"SnapshotSizeRawBudget");
        foreach(var batch in selectedPages)
        {
            token.ThrowIfCancellationRequested();long offset=checked((long)batch.Key*65536);int length=checked((int)Math.Min(65536,valid-offset));
            long before=Stopwatch.GetTimestamp();int received=External(()=>read(offset,page.AsMemory(0,length),token),token,"SnapshotSizeRead");
            readTicks+=Stopwatch.GetTimestamp()-before;Require(received==length,"SnapshotSizeShortRead");pages++;before=Stopwatch.GetTimestamp();
            foreach(var pair in batch)
            {
                token.ThrowIfCancellationRequested();var item=pair.Value;int local=checked((int)(pair.Key%64)*1024);
                var result=NtfsRecordDecoder.Decode(page.AsSpan(local,1024),512,token:token,recordNumber:pair.Key,clusterSize:4096);
                item.RawSeen=true;
                Require(result.Status is not (NtfsDecodeStatus.Free or NtfsDecodeStatus.Invalid),"SourceConsistencyFailed");
                // With this fixed raw geometry, every Unsupported result has
                // already passed the strict header and USA checks. Header
                // identity and object type contradictions must not be hidden
                // by its earlier format-unsupported return.
                var header=page.AsSpan(local,1024);ushort flags=BinaryPrimitives.ReadUInt16LittleEndian(header[22..]);
                Require(BinaryPrimitives.ReadUInt16LittleEndian(header[16..])==item.Identity.Low>>48&&(flags&1)!=0&&
                    ((flags&2)!=0)==item.Directory&&BinaryPrimitives.ReadUInt64LittleEndian(header[32..])==0&&
                    BinaryPrimitives.ReadUInt16LittleEndian(header[18..])>=item.Aliases,"SourceConsistencyFailed");
                if(result.Status==NtfsDecodeStatus.Decoded)
                {
                    var record=result.Record;Require(record!=null&&record.Reference==item.Identity.Low&&record.IsDirectory==item.Directory,"SourceConsistencyFailed");
                    Require(record.LinkCount>0&&record.LinkCount>=item.Aliases,"SourceConsistencyFailed");
                    decoded++;item.Logical=record.LogicalBytes;item.Allocated=record.AllocatedBytes;
                    // The record header counts separate DOS FILE_NAME records;
                    // Native links count visible hard-link names. Compute this
                    // bounded scalar while the parsed names are still local.
                    int visible=0;bool unique=true;(ulong Parent,string Name) first=default;HashSet<(ulong,string)>? visibleNames=null;
                    foreach(var name in record.Names)
                    {
                        if(name.Namespace==2)continue;var pairName=(name.ParentReference,name.Name);
                        if(visible==0)first=pairName;
                        else{visibleNames??=new(){first};unique&=visibleNames.Add(pairName);}visible++;
                    }
                    bool completeNames=record.LinkCount==record.Names.Count&&visible>0&&unique&&
                        !record.LookupReasons.HasFlag(NtfsLookupReason.LinkNamesIncomplete);
                    item.Links=item.Directory?1u:completeNames?(uint)visible:null;
                    if(item.Links.HasValue)Require(item.Links.Value>=item.Aliases,"SourceConsistencyFailed");
                    item.NeedsNative=record.BaseReference!=0||!item.Logical.HasValue||!item.Allocated.HasValue||!item.Links.HasValue||
                        record.Modified==null&&item.ModifiedConflict;
                    if(!item.NeedsNative)
                    {
                        Require(item.Logical>=0&&item.Allocated>=0,"SnapshotSizeNegative");
                        item.Final=new(item.Identity,item.Directory,item.Directory?0:item.Logical.GetValueOrDefault(),item.Directory?0:item.Allocated.GetValueOrDefault(),item.Links.GetValueOrDefault(),false)
                            {Modified=record.Modified??item.Modified};
                    }
                    else if (diagnostics != null)
                    {
                        item.SupplementReasons = SupplementReasons(record, item);
                    }
                }
                else if(result.Status==NtfsDecodeStatus.Unsupported)
                {
                    item.NeedsNative=true;
                    if (diagnostics != null) item.SupplementReasons=NtfsSupplementReason.UnsupportedRecord;
                }
                else throw new NtfsSnapshotSizeException("SnapshotSizeDecode");
            }
            parseTicks+=Stopwatch.GetTimestamp()-before;
        }
        Require(items.Values.All(item=>item.RawSeen),"SnapshotSizeCoverage");
        var pending=items.Values.Where(item=>item.NeedsNative).ToArray();Require(pending.Length<=limits.MaximumNativeObjects,"SnapshotSizeNativeBudget");
#if ASUKALENS_TEST_HOST
        if (testMaximumNativeObjects.HasValue)
        {
            Require(testMaximumNativeObjects.Value is >= 0 and <= NtfsNativeSupplementPairAudit.MaximumRequests,
                "SnapshotSizeNativeBudget");
            Require(pending.Length<=testMaximumNativeObjects.Value,"SnapshotSizeNativeBudget");
        }
#endif
        if (diagnostics != null)
        {
            foreach (var item in pending)
            {
                token.ThrowIfCancellationRequested();
                diagnostics.RecordSupplement(item.SupplementReasons);
            }
        }
        int calls=0,active=0,peakWorkers=0,peakQueue=0;long nativeStart=Stopwatch.GetTimestamp();
        if(pending.Length>0)
        {
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(token);
            var channel=Channel.CreateBounded<Item>(new BoundedChannelOptions(NativeQueueCapacity){SingleWriter=true,SingleReader=false,FullMode=BoundedChannelFullMode.Wait,AllowSynchronousContinuations=false});
            Exception? failure=null;
            void Fail(Exception error)
            {
                Interlocked.CompareExchange(ref failure,error,null);
                // A callback can register a throwing cancellation handler.
                // Preserve the fixed primary error and still join all workers.
                try{linked.Cancel();}catch(Exception){}
            }
            var workers=Enumerable.Range(0,Math.Min(NativeWorkers,pending.Length)).Select(_=>Task.Run(async()=>
            {
                try
                {
                    await foreach(var item in channel.Reader.ReadAllAsync(linked.Token).ConfigureAwait(false))
                    {
                        linked.Token.ThrowIfCancellationRequested();int count=Interlocked.Increment(ref active);Peak(ref peakWorkers,count);
                        try
                        {
                            Interlocked.Increment(ref calls);
                            var request=new NtfsSnapshotSizeRequest(item.EntryIndex,item.Identity,item.Directory,item.Directory?null:item.Logical);
                            var observed=External(()=>lookup(request,linked.Token),linked.Token,"SnapshotSizeNativeRead");
                            Require(observed!=null&&observed.Storage!=null&&!observed.DeletePending&&observed.Directory==item.Directory,"SnapshotSizeNativeBinding");
                            var storage=observed.Storage;
                            Require(storage.Identity==item.Identity&&!storage.WritableHandleOpen&&storage.Modified.HasValue&&storage.AllocatedBytes>=0&&
                                storage.LinkCount>0&&storage.LinkCount>=item.Aliases&&(!item.Links.HasValue||storage.LinkCount==item.Links.Value),"SnapshotSizeNativeBinding");
                            long logical=item.Directory?0:storage.LogicalBytes;
                            Require(item.Directory?storage.LogicalBytes==-1&&storage.AllocatedBytes==0:storage.LogicalBytes>=0,"SnapshotSizeNativeSize");
                            Require(!item.Logical.HasValue||logical==item.Logical.Value,"SnapshotSizeNativeLogical");
                            Require(!item.Allocated.HasValue||storage.AllocatedBytes==item.Allocated.Value,"SnapshotSizeNativeAllocation");
                            linked.Token.ThrowIfCancellationRequested();item.Final=new(item.Identity,item.Directory,logical,storage.AllocatedBytes,storage.LinkCount,true)
                                { Modified = storage.Modified };
                        }
                        finally{Interlocked.Decrement(ref active);}
                    }
                }
                catch(OperationCanceledException){if(token.IsCancellationRequested)Fail(new OperationCanceledException(token));}
                catch(Exception error){Fail(error is NtfsSnapshotSizeException?error:new NtfsSnapshotSizeException("SnapshotSizeNativeRead"));}
            })).ToArray();
            try
            {
                foreach(var item in pending){await channel.Writer.WriteAsync(item,linked.Token).ConfigureAwait(false);Peak(ref peakQueue,channel.Reader.Count);}
            }
            catch(OperationCanceledException){if(token.IsCancellationRequested)Fail(new OperationCanceledException(token));}
            catch(Exception){Fail(new NtfsSnapshotSizeException("SnapshotSizeNativeQueue"));}
            finally{channel.Writer.TryComplete();}
            await Task.WhenAll(workers).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(failure!=null)throw failure;
            Require(calls==pending.Length,"SnapshotSizeNativeCoverage");
        }
        long nativeTicks=Stopwatch.GetTimestamp()-nativeStart;
        using var finalization = diagnostics?.Measure(NtfsDiagnosticPhase.IndexFinalization);
        long logicalBytes=0,allocatedBytes=0;int fileObjects=0,dirObjects=0;
        var values=new Dictionary<FileIdentity,NtfsSnapshotObjectSize>(items.Count);
        foreach(var item in items.Values)
        {
            token.ThrowIfCancellationRequested();Require(item.Final.Identity==item.Identity&&item.Final.Links>0,"SnapshotSizeUnknown");
            values.Add(item.Identity,item.Final);
            if(item.Directory)dirObjects++;
            else
            {
                fileObjects++;allocatedBytes=Add(allocatedBytes,item.Final.AllocatedBytes);
                Require(item.Final.LogicalBytes==0||item.Aliases<=long.MaxValue/item.Final.LogicalBytes,"SnapshotSizeOverflow");
                logicalBytes=Add(logicalBytes,item.Final.LogicalBytes*item.Aliases);
            }
        }
        token.ThrowIfCancellationRequested();long indexTicks=Math.Max(0,Stopwatch.GetTimestamp()-totalStart-readTicks-parseTicks-nativeTicks);
        var report=new NtfsSnapshotSizeIndexReport("snapshot-size-index-v1",items.Count,fileObjects,dirObjects-1,files,items.Count-pending.Length,pending.Length,
            calls,peakWorkers,peakQueue,decoded,pages,0,logicalBytes,allocatedBytes,Milliseconds(readTicks),Milliseconds(parseTicks),Milliseconds(indexTicks),Milliseconds(nativeTicks),true);
        var ownedScope=new NtfsSnapshotNamespaceResult(scope.Report,Array.AsReadOnly(ownedEntries),Array.AsReadOnly(ownedPaths),root,limits);
        return new(ownedScope,new ReadOnlyDictionary<FileIdentity,NtfsSnapshotObjectSize>(values),report);
    }

    private static NtfsSupplementReason SupplementReasons(NtfsRecord record, Item item)
    {
        NtfsSupplementReason reasons = 0;
        if (!item.Allocated.HasValue)
        {
            if (record.LookupReasons.HasFlag(NtfsLookupReason.ResidentAllocation)) reasons |= NtfsSupplementReason.ResidentAllocation;
            if (record.LookupReasons.HasFlag(NtfsLookupReason.Compressed)) reasons |= NtfsSupplementReason.Compressed;
            if (record.LookupReasons.HasFlag(NtfsLookupReason.Sparse)) reasons |= NtfsSupplementReason.Sparse;
            if (reasons == 0) reasons |= NtfsSupplementReason.IncompleteMetadata;
        }
        if (record.BaseReference != 0 || !item.Logical.HasValue) reasons |= NtfsSupplementReason.IncompleteMetadata;
        if (!item.Links.HasValue) reasons |= NtfsSupplementReason.IncompleteLinks;
        if (record.Modified == null && item.ModifiedConflict) reasons |= NtfsSupplementReason.ModifiedConflict;
        return reasons;
    }

    // Pure UI-tree projection. The display root is never opened, and a scalar
    // size table never creates a native snapshot or product source proof.
    internal static DiskEntry Materialize(NtfsSnapshotSizeIndexResult index,string rootPath,CancellationToken token=default,bool requireModified=false)
    {
        token.ThrowIfCancellationRequested();Require(index!=null&&rootPath!=null&&index.Report.Complete&&index.Report.UnknownObjects==0,"SnapshotSizeProjectionInput");
        var entries=index.Namespace.Entries;int count=External(()=>entries.Count,token,"SnapshotSizeProjectionInput");
        var limits=index.Namespace.Limits;
        Require(count>=1&&count<=limits.MaximumEntries&&index.Report.ScopeObjects==External(()=>index.Objects.Count,token,"SnapshotSizeProjectionInput"),"SnapshotSizeProjectionInput");
        // DiskEntry caches full paths for directories. Include the selected
        // absolute root in that retained budget before allocating any tree.
        var directoryLengths=new int[count];var projectionDirectories=new bool[count];
        long retainedDirectoryCharacters=0;
        for(int i=0;i<count;i++)
        {
            token.ThrowIfCancellationRequested();var entry=External(()=>entries[i],token,"SnapshotSizeProjectionInput");
            Require(entry!=null&&entry.Index==i&&entry.Name!=null,"SnapshotSizeProjectionBinding");
            Require(i==0?entry.ParentIndex==-1&&entry.Directory:
                entry.ParentIndex>=0&&entry.ParentIndex<i&&projectionDirectories[entry.ParentIndex],"SnapshotSizeProjectionBinding");
            Require(i==0?entry.Name.Length==0:entry.Name.Length is >=1 and <=255&&entry.Name is not ("." or "..")&&
                !entry.Name.Any(character=>char.IsControl(character)||character is '/' or '\\' or ':'),"SnapshotSizeProjectionBinding");
            projectionDirectories[i]=entry.Directory;
            if(!entry.Directory)continue;
            long length=i==0?rootPath.Length:(long)directoryLengths[entry.ParentIndex]+entry.Name.Length+
                (entry.ParentIndex==0&&Path.EndsInDirectorySeparator(rootPath)?0:1);
            Require(length<=int.MaxValue&&retainedDirectoryCharacters<=limits.MaximumCharacters-length,"SnapshotSizeProjectionBudget");
            if(limits.CompactPaths)Require(length<=32767,"SnapshotSizeProjectionBudget");
            directoryLengths[i]=(int)length;retainedDirectoryCharacters+=length;
        }
        var nodes=new DiskEntry[count];
        for(int i=0;i<count;i++)
        {
            token.ThrowIfCancellationRequested();var item=External(()=>entries[i],token,"SnapshotSizeProjectionInput");
            Require(item!=null&&item.Index==i,"SnapshotSizeProjectionBinding");
            var size=External(()=>index.Objects.TryGetValue(item.Identity,out var value)?value:default,token,"SnapshotSizeProjectionInput");
            Require(size.Identity==item.Identity&&
                size.Directory==item.Directory&&size.LogicalBytes>=0&&size.AllocatedBytes>=0&&size.Links>0,"SnapshotSizeProjectionBinding");
            DiskEntry node;
            if(i==0){Require(item.ParentIndex==-1&&item.Identity==index.Namespace.RootIdentity&&item.Directory,"SnapshotSizeProjectionBinding");node=new(rootPath,true);}
            else
            {
                Require(item.ParentIndex>=0&&item.ParentIndex<i&&nodes[item.ParentIndex].IsDirectory,"SnapshotSizeProjectionBinding");
                var parent=nodes[item.ParentIndex];node=DiskEntry.FromName(item.Name,item.Directory,parent,item.Directory?"文件夹":DiskEntry.ExtensionOf(item.Name));parent.MutableChildren.Add(node);
            }
            var modified=size.Modified??item.Modified;
            Require(!requireModified||modified.HasValue&&modified.Value> DateTime.MinValue,"SnapshotSizeModifiedUnknown");
            node.Modified=modified.GetValueOrDefault();
            node.Storage=new(size.Identity,size.AllocatedBytes,size.Links,false,item.Directory?-1:size.LogicalBytes,modified);
            if(!item.Directory){node.Size=size.LogicalBytes;node.FileCount=1;}nodes[i]=node;
        }
        for(int i=nodes.Length-1;i>0;i--)
        {
            token.ThrowIfCancellationRequested();var node=nodes[i];var parent=node.Parent!;
            parent.Size=Add(parent.Size,node.Size);parent.FileCount=Add(parent.FileCount,node.FileCount);
            parent.FolderCount=Add(parent.FolderCount,Add(node.FolderCount,node.IsDirectory?1:0));
        }
        StorageMetrics.Calculate(nodes[0],token);token.ThrowIfCancellationRequested();
        Require(nodes[0].Size==index.Report.LogicalBytes&&nodes[0].AllocatedSize==index.Report.AllocatedBytes&&nodes[0].UnknownAllocationFiles==0&&
            nodes[0].FileCount==index.Report.FileEntries&&nodes[0].FolderCount==index.Report.DirectoryObjects,"SnapshotSizeProjectionTotals");
        return nodes[0];
    }
}

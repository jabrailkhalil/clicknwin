using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Clicknwin {
    internal sealed partial class FindIndex:IDisposable {
        // Watch before the walk starts. Notifications are hints, not a series
        // of edits: replace only the immediate entries of affected directories.
        sealed class Feed:IDisposable {
            readonly FileSystemWatcher watch;
            readonly HashSet<string> paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool overflow;
            internal Feed(string path){
                watch=new FileSystemWatcher(path);
                try{
                    watch.IncludeSubdirectories=true;
                    watch.InternalBufferSize=65536;
                    watch.NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Size|NotifyFilters.LastWrite|NotifyFilters.Attributes;
                    watch.Created+=Changed;watch.Changed+=Changed;watch.Deleted+=Changed;
                    watch.Renamed+=(s,e)=>{Queue(e.OldFullPath);Queue(e.FullPath);};
                    watch.Error+=(s,e)=>{lock(paths)overflow=true;};
                    watch.EnableRaisingEvents=true;
                }catch{Dispose();throw;}
            }
            void Changed(object sender,FileSystemEventArgs e){Queue(e.FullPath);}
            void Queue(string file){
                int end=file.LastIndexOf('\\');
                lock(paths){
                    if(end<2)overflow=true;
                    else Add(file.Substring(0,Math.Max(3,end)));
                }
            }
            void Add(string directory){
                if(!overflow&&paths.Add(directory)&&paths.Count>4096)overflow=true;
            }
            internal void Restore(string[] batch){
                lock(paths)foreach(string path in batch)Add(path);
            }
            internal string[] Take(){
                lock(paths){
                    if(overflow)throw new InternalBufferOverflowException();
                    var result=new string[paths.Count];paths.CopyTo(result);paths.Clear();return result;
                }
            }
            public void Dispose(){watch.Dispose();}
        }

        Feed feed;
        bool unreported;
        volatile bool disposed;
        internal bool JournalActive {get{return foldersById!=null;}}
        internal bool Live {get{return JournalActive||feed!=null;}}
        public void Dispose(){disposed=true;if(feed!=null)feed.Dispose();}

        internal static FindIndex Open(string path,SpaceScan previous,CancellationToken cancel,bool notifications,bool manual=false){
            return OpenProgress(path,previous,cancel,notifications,manual,null,null);
        }
        // MFT pages stay private until the full table is verified. For the first
        // few seconds show a bounded, ordinary traversal of the user's folders.
        static void PreviewNames(string path,CancellationTokenSource stop,Action<FindIndex> publish){
            try{
                var token=stop.Token;
                var preview=new FindIndex(path);
                var watch=System.Diagnostics.Stopwatch.StartNew();
                bool sent=false;
                SpaceScan.PreviewNames(path,token,dir=>{
                    preview.AddDirectory(dir,token);
                    lock(watch){
                        bool full=preview.Count>=120000;
                        if(full||watch.ElapsedMilliseconds>=(sent?500:100)){
                            watch.Restart();sent=true;
                            publish(preview);
                        }
                        if(full)stop.Cancel();
                    }
                });
            }catch(OperationCanceledException){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static FindIndex OpenProgress(string path,SpaceScan previous,CancellationToken cancel,bool notifications,bool manual,Action<FindIndex> publish,Action<SpaceProgress> progress){
            cancel.ThrowIfCancellationRequested();
            Feed listener=null;
            try{
                if(previous==null||!previous.Journal.Valid||notifications){
                    // An old directory snapshot has no cursor. Rebuild under
                    // the watcher so that changes since that snapshot are seen.
                    previous=null;
                    try{if(!manual)listener=new Feed(SpaceScan.Validate(path));}
                    catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                }
                FindIndex index;
                if(previous==null&&publish!=null){
                    var partial=new FindIndex(SpaceScan.Validate(path));
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    bool sent=false;
                    SpaceScan scan;
                    using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
                        Task early=null;
                        if(path.Length==3&&Platform.Admin&&new DriveInfo(path).DriveType==DriveType.Fixed){
                            // Don't queue the preview behind the disk and app inventory
                            // jobs on a busy pool. Its time budget starts with the reader.
                            early=Task.Factory.StartNew(()=>{
                                if(stop.IsCancellationRequested)return;
                                stop.CancelAfter(8000);
                                PreviewNames(path,stop,preview=>{
                                    lock(clock)if(!stop.IsCancellationRequested)publish(preview);
                                });
                            },cancel,TaskCreationOptions.LongRunning,TaskScheduler.Default);
                        }
                        try{
                            scan=SpaceScan.ReadNames(path,cancel,dir=>{
                                if(early!=null&&!stop.IsCancellationRequested)stop.Cancel();
                                partial.AddDirectory(dir,cancel);
                                lock(clock){
                                    if(clock.ElapsedMilliseconds<(sent?480:100))return;
                                    clock.Restart();sent=true;
                                    publish(partial);
                                }
                            },progress,notifications);
                        }finally{
                            stop.Cancel();
                            if(early!=null)try{early.Wait();}catch(AggregateException){/* Optional preview. */}
                        }
                    }
                    // A successful NTFS table scan is already complete and verified.
                    if(scan.FromMft)index=scan.NameIndex;
                    else{
                        if(partial.Count!=scan.Files+scan.Folders)throw new IOException(L.S("Повторите сканирование.","Rescan the folder.","请重新扫描文件夹。"));
                        partial.Skipped=scan.Skipped;index=partial;
                    }
                }else index=new FindIndex(previous??SpaceScan.Read(path,cancel,null),cancel,notifications);
                if(!index.JournalActive){index.feed=listener;listener=null;}
                return index;
            }finally{if(listener!=null)listener.Dispose();}
        }

        int Closest(string path){
            if(path.Equals(Root,StringComparison.OrdinalIgnoreCase))return 0;
            string prefix=Root.TrimEnd('\\')+"\\";
            if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return -1;
            int id=0;
            foreach(string part in path.Substring(prefix.Length).Split('\\')){
                int next=items[id].First;
                while(next!=0&&(!items[next].Folder||!String.Equals(items[next].Name,part,StringComparison.OrdinalIgnoreCase)))
                    next=items[next].Next;
                if(next==0)break;
                id=next;
            }
            return id;
        }
        // Only one polling worker per window. Search may read in parallel with
        // filesystem I/O. It takes the same lock only for in-memory changes.
        internal bool Poll(CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            if(disposed||!Live)return false;
            var target=cursor;
            // Preserve a partial merge if a cancelled batch is replayed.
            // On replay, the already-merged folders can compare equal.
            if(JournalActive){
                var ids=new HashSet<long>();
                using(var disk=new NtfsVolume(Root))target=disk.Changes(cursor,ids,cancel);
                foreach(long identity in ids){
                    int id;
                    cancel.ThrowIfCancellationRequested();
                    if(disposed)break;
                    if(foldersById.TryGetValue(identity,out id))unreported|=Refresh(id,Location(id),cancel);
                }
            }else{
                var batch=feed.Take();
                try{
                    var paths=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var path in batch){
                        cancel.ThrowIfCancellationRequested();
                        int id=Closest(path);
                        if(id>=0)paths.Add(Location(id));
                    }
                    foreach(string path in paths){
                        cancel.ThrowIfCancellationRequested();
                        if(disposed)break;
                        int parent=Closest(path);
                        if(parent>=0&&Location(parent)==path)unreported|=Refresh(parent,path,cancel);
                    }
                }catch(OperationCanceledException){
                    // Refresh is idempotent. Replay this snapshot alongside any
                    // newer notifications, including changes already merged.
                    feed.Restore(batch);
                    throw;
                }
            }
            cursor=target;
            bool changed=unreported;
            unreported=false;
            return changed;
        }
        bool Refresh(int parent,string path,CancellationToken cancel){
            SpaceFolder current;
            try{current=SpaceScan.Level(path,cancel);}
            catch(IOException){if(parent==0)throw;return false;}
            catch(UnauthorizedAccessException){if(parent==0)throw;return false;}
            return !current.Unreadable&&Merge(parent,current,cancel);
        }

        void Adjust(int id,long delta){
            while(id>=0){items[id].Size-=delta;id=items[id].Parent;}
        }
        void Drop(int id){
            Adjust(items[id].Parent,-(items[id].Folder?~items[id].Size:items[id].Size));
            var pending=new Stack<int>();pending.Push(id);
            while(pending.Count>0){
                int i=pending.Pop(),old;
                for(int c=items[i].First;c!=0;c=items[c].Next)pending.Push(c);
                long key=items[i].Identity;
                if(foldersById!=null&&key!=0&&foldersById.TryGetValue(key,out old)&&old==i)foldersById.Remove(key);
                items[i]=new Item{Next=free};free=i;count--;
            }
        }
        bool Merge(int parent,SpaceFolder current,CancellationToken cancel){
            var old=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=items[parent].First;i!=0;i=items[i].Next)old.Add(items[i].Name,i);
            var retained=new List<int>();
            var additions=new List<SpaceFolder>();
            var files=new List<SpaceFile>();
            var resized=new Dictionary<int,long>();
            if(current.Children!=null)foreach(var dir in current.Children){
                int i;
                if(old.TryGetValue(dir.Name,out i)&&items[i].Folder&&
                    (dir.Identity==0||dir.Identity==items[i].Identity)){
                    old.Remove(dir.Name);retained.Add(i);continue;
                }
                // A move into scope may bring an entire subtree.
                try{
                    var fresh=SpaceScan.Read(dir.Location,cancel,null).Root;
                    additions.Add(new SpaceFolder(dir.Name,null){Identity=dir.Identity,Bytes=fresh.Bytes,
                        Children=fresh.Children,Leaves=fresh.Leaves});
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            if(current.Leaves!=null)foreach(var file in current.Leaves){
                int i;
                if(old.TryGetValue(file.Name,out i)&&!items[i].Folder){
                    old.Remove(file.Name);retained.Add(i);
                    if(items[i].Size!=file.Bytes)resized.Add(i,file.Bytes);
                }else files.Add(file);
            }
            if(old.Count==0&&additions.Count==0&&files.Count==0&&resized.Count==0)return false;
            cancel.ThrowIfCancellationRequested();
            lock(this){
                foreach(var pair in resized){
                    Adjust(parent,pair.Value-items[pair.Key].Size);
                    items[pair.Key].Size=pair.Value;
                }
                if(old.Count==0&&additions.Count==0&&files.Count==0)return true;
                foreach(int i in old.Values)Drop(i);
                items[parent].First=0;
                foreach(int i in retained){items[i].Next=items[parent].First;items[parent].First=i;}
                foreach(var node in additions){
                    AppendTree(node,parent,CancellationToken.None);Adjust(parent,node.Bytes);
                }
                foreach(var file in files){
                    Append(new Item(file.Name,parent,file.Bytes));Adjust(parent,file.Bytes);
                }
            }
            return true;
        }
    }
}

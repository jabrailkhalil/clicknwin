using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Clicknwin {
    internal sealed class SpaceFolder {
        internal readonly string Name;
        internal readonly SpaceFolder Parent;
        internal List<SpaceFolder> Children;
        internal List<SpaceFile> Leaves;
        internal long Bytes,Allocated,Files,Folders,Skipped;
        internal long Measure(bool disk){return disk?Allocated:Bytes;}
        internal bool Unreadable;
        internal int SearchId;
        internal long Identity;
        internal SpaceFolder(string name,SpaceFolder parent){Name=name;Parent=parent;}
        internal string Location {
            get {
                var parts=new Stack<string>();
                for(var folder=this;folder!=null;folder=folder.Parent)parts.Push(folder.Name);
                string root=parts.Pop();
                return parts.Count==0?root:root.TrimEnd('\\')+"\\"+String.Join("\\",parts);
            }
        }
        internal IEnumerable<SpaceEntry> Items(){
            if(Children!=null)foreach(var c in Children)yield return new SpaceEntry(this,c.Name,c.Bytes,c,c.Allocated);
            if(Leaves!=null)foreach(var f in Leaves)yield return new SpaceEntry(this,f);
        }
    }
    // Keep the leaf name and metadata, not one full path per file.
    internal struct SpaceFile {
        internal readonly string Name;
        internal readonly long Bytes,Written,FileId;
        // A negative allocation is reserved for an additional hard link. A real
        // zero allocation (including a sparse file) is still a distinct file.
        readonly long storage;
        internal bool Linked {get{return storage<0;}}
        internal long Allocated {get{return Linked?0:storage;}}
        internal SpaceFile(string name,long bytes,long allocated,long written,long id){
            Name=name;Bytes=bytes;storage=allocated;Written=written;FileId=id;
        }
        internal string Extension {
            get {
                int i=Name.LastIndexOf('.');
                return i<=0||i==Name.Length-1?"":Name.Substring(i).ToLowerInvariant();
            }
        }
    }
    internal sealed class SpaceEntry {
        internal readonly SpaceFolder Parent,Folder;
        internal readonly string Name;
        internal readonly long Bytes,Allocated,Written;
        internal readonly bool Linked;
        internal string Group=null,Note=null,Digest=null;
        internal SpaceEntry Original=null;
        internal long Count=0;
        internal long Measure(bool disk){return disk?Allocated:Bytes;}
        internal string Location {get{return Parent.Location.TrimEnd('\\')+"\\"+Name;}}
        internal SpaceEntry(SpaceFolder parent,SpaceFile file):this(parent,file.Name,file.Bytes,null,file.Allocated){
            Written=file.Written;Linked=file.Linked;
        }
        internal SpaceEntry(SpaceFolder parent,string name,long bytes,SpaceFolder folder,long allocated=0){
            Parent=parent;Name=name;Bytes=bytes;Folder=folder;Allocated=allocated;
        }
    }
    internal sealed class SpaceProgress {
        internal readonly long Files,Bytes,Folders,Skipped;
        internal readonly string Location;
        internal SpaceProgress(SpaceScan scan,string location){
            Files=scan.Files;Bytes=scan.Bytes;Folders=scan.Folders;Skipped=scan.Skipped;Location=location;
        }
    }
    internal sealed partial class SpaceScan {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FindData {
            public uint Attributes,CreatedLow,CreatedHigh,AccessLow,AccessHigh,WriteLow,WriteHigh,SizeHigh,SizeLow,Tag,Reserved;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=14)] public string Alternate;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr FindFirstFileExW(string pattern,int info,out FindData data,int search,IntPtr filter,int flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool FindNextFileW(IntPtr handle,out FindData data);
        [DllImport("kernel32.dll")]static extern bool FindClose(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern uint GetFileAttributesW(string path);
        const uint Exclude=0x400|0x1000|0x40000|0x400000; // reparse, offline or recall on access
        const uint DirectoryBit=0x10;
        static readonly IntPtr Invalid=new IntPtr(-1);
        internal readonly SpaceFolder Root;
        internal readonly List<string> Omitted=new List<string>();
        internal long Files,Bytes,Allocated,Folders,Skipped,HardLinks;
        internal long Reparse,Offline,Inaccessible,Denied,Missing;
        int errorSamples;
        internal bool AllocationKnown=true;
        internal readonly DateTime Started=DateTime.Now;
        ManualResetEventSlim running;
        internal IEnumerable<SpaceFolder> FoldersFrom(SpaceFolder root){
            var stack=new Stack<SpaceFolder>();stack.Push(root);
            while(stack.Count>0){
                var folder=stack.Pop();yield return folder;
                if(folder.Children!=null)foreach(var c in folder.Children)stack.Push(c);
            }
        }
        readonly Stopwatch clock=Stopwatch.StartNew();
        Action<SpaceProgress> progress;
        Action<SpaceFolder> publishDirectory;
        readonly CancellationToken cancel;
        SpaceScan(string path,CancellationToken ct,Action<SpaceProgress> report){
            Root=new SpaceFolder(path,null);cancel=ct;progress=report;
        }
        static string Native(string path){return @"\\?\"+path;}
        static bool NormalDirectory(string path){
            uint attr=GetFileAttributesW(Native(path));
            return attr!=UInt32.MaxValue&&(attr&(DirectoryBit|Exclude))==DirectoryBit;
        }
        internal static string Validate(string path){
            if(String.IsNullOrWhiteSpace(path)||path.Length<3||path[1]!=':'||path[2]!='\\'||!Char.IsLetter(path[0])||
               path.IndexOf(':',2)>=0||path.IndexOfAny(new[]{'*','?'})>=0)throw InvalidFolder();
            string root=Path.GetFullPath(path);
            if(root.Length>3)root=root.TrimEnd('\\');
            var drive=new DriveInfo(Path.GetPathRoot(root));
            if(drive.DriveType!=DriveType.Fixed&&drive.DriveType!=DriveType.Removable)throw InvalidFolder();
            var chain=new Stack<string>();
            for(string p=root;p!=null;p=Path.GetDirectoryName(p))chain.Push(p);
            foreach(string parent in chain)if(!NormalDirectory(parent))throw InvalidFolder();
            return root;
        }
        static IOException InvalidFolder(){return new IOException(L.S("Выберите доступную локальную папку или диск без ссылок.",
            "Choose an accessible local folder or drive without links.","请选择可访问且不经过链接的本地文件夹或驱动器。"));}
        internal static SpaceScan Read(string path,CancellationToken ct,Action<SpaceProgress> report){
            return Run(path,ct,report,null);
        }
        internal static SpaceScan Run(string path,CancellationToken ct,Action<SpaceProgress> report,ManualResetEventSlim gate){
            return ReadCore(path,ct,report,gate,null);
        }
        internal static SpaceScan ReadNames(string path,CancellationToken ct,Action<SpaceFolder> publish,Action<SpaceProgress> progress,bool notifications){
            return ReadCore(path,ct,progress,null,publish,notifications);
        }
        internal static void PreviewNames(string path,CancellationToken ct,Action<SpaceFolder> publish){
            var scan=new SpaceScan(Validate(path),ct,null){publishDirectory=publish};
            new Readers(scan,String.Equals(new DriveInfo(Path.GetPathRoot(path)).DriveFormat,"NTFS",StringComparison.OrdinalIgnoreCase)).Run(2);
        }
        static SpaceScan ReadCore(string path,CancellationToken ct,Action<SpaceProgress> report,ManualResetEventSlim gate,Action<SpaceFolder> publish,bool notifications=false){
            ct.ThrowIfCancellationRequested();
            string root=Validate(path),fallback=null;
            if(CanReadTable(root)){
                try{return Table(root,ct,report,gate,publish!=null,notifications);}
                catch(IOException e){fallback=e.Message;}
                catch(InvalidDataException e){fallback=e.Message;}
                catch(UnauthorizedAccessException e){fallback=e.Message;}
                catch(OverflowException e){fallback=e.Message;}
                ct.ThrowIfCancellationRequested();
            }
            var scan=new SpaceScan(root,ct,publish==null?report:null){Fallback=fallback,publishDirectory=publish};
            scan.running=gate;
            try{scan.Traverse();return scan;}
            finally{scan.running=null;scan.progress=null;scan.publishDirectory=null;}
        }
        void Skip(SpaceFolder parent,string path,string name=null,uint attributes=0,int error=0){
            parent.Skipped++;
            lock(Omitted){
                if((attributes&(0x1000|0x40000|0x400000))!=0)Offline++;
                else if((attributes&0x400)!=0)Reparse++;
                else{
                    Inaccessible++;
                    if(error==5)Denied++;
                    if(error==2||error==3)Missing++;
                    // Keep unreadable system folders visible even on drives with thousands of links.
                    if(errorSamples<60){
                        if(Omitted.Count==60)Omitted.RemoveAt(59);
                        Omitted.Insert(errorSamples++,path);
                    }
                    return;
                }
                if(Omitted.Count<60)Omitted.Add(name==null?path:path.TrimEnd('\\')+"\\"+name);
            }
        }
        void Incomplete(SpaceFolder folder,string path,int error){
            folder.Unreadable=true;
            Skip(folder,path,error:error);
        }
        void Check(){
            cancel.ThrowIfCancellationRequested();
            if(running!=null&&!running.IsSet)running.Wait(cancel);
        }
        void Record(SpaceFolder dir,string path,string name,uint attributes,long length,long allocation,long stamp,long id){
            if(name=="."||name=="..")return;
            if((attributes&Exclude)!=0){
                Skip(dir,path,name,attributes);return;
            }
            if((attributes&DirectoryBit)!=0){
                if(dir.Children==null)dir.Children=new List<SpaceFolder>();
                dir.Children.Add(new SpaceFolder(name,dir){Identity=id});dir.Folders++;
            }else{
                if(dir.Leaves==null)dir.Leaves=new List<SpaceFile>();
                dir.Leaves.Add(new SpaceFile(name,length,allocation,stamp,id));
                dir.Bytes+=length;dir.Allocated+=allocation;dir.Files++;
            }
        }
        // An update only enumerates the immediate children of a changed folder.
        internal static SpaceFolder Level(string path,CancellationToken cancel){
            var scan=new SpaceScan(Validate(path),cancel,null);
            using(var buffer=new DirectoryBuffer()){
                scan.ReadDirectory(buffer,scan.Root,path,true);
            }
            return scan.Root;
        }
        void ReadDirectory(DirectoryBuffer buffer,SpaceFolder dir,string path,bool native){
            if(native&&Collect(buffer,dir,path))return;
            // The path-based fallback does not retain a handle. Revalidate it first.
            uint attributes=GetFileAttributesW(Native(path));
            if(attributes==UInt32.MaxValue){Incomplete(dir,path,Marshal.GetLastWin32Error());return;}
            if((attributes&(DirectoryBit|Exclude))!=DirectoryBit){dir.Unreadable=true;Skip(dir,path,null,attributes);return;}
            var wildcard=Native(path.TrimEnd('\\')+@"\*");
            FindData f;
            IntPtr handle=FindFirstFileExW(wildcard,1,out f,0,IntPtr.Zero,2);
            if(handle==Invalid&&Marshal.GetLastWin32Error()==87)handle=FindFirstFileExW(wildcard,1,out f,0,IntPtr.Zero,0);
            if(handle==Invalid){
                int error=Marshal.GetLastWin32Error();
                if(error!=2)Incomplete(dir,path,error);
                return;
            }
            try{
                do{
                    Check();
                    if((f.Attributes&(DirectoryBit|Exclude))==0)AllocationKnown=false;
                    Record(dir,path,f.Name,f.Attributes,((long)f.SizeHigh<<32)|f.SizeLow,0,((long)f.WriteHigh<<32)|f.WriteLow,0);
                }while(FindNextFileW(handle,out f));
                int error=Marshal.GetLastWin32Error();
                if(error!=18)Incomplete(dir,path,error);
            }finally{FindClose(handle);}
        }
        // One reader owns a folder until its children are published. Never hold
        // the queue lock during I/O or a pause, and never create a task per path.
        sealed class Readers {
            readonly SpaceScan scan;
            // Siblings share the path of their parent. Do not retain absolute paths
            // on every result node or rebuild the ancestor stack for each read.
            struct Visit {
                internal SpaceFolder Folder;
                internal string Parent;
            }
            readonly Stack<Visit> pending=new Stack<Visit>();
            readonly string profile;
            readonly bool native;
            int active,waiting;
            Exception failure;
            internal Readers(SpaceScan scan,bool native){
                this.scan=scan;this.native=native;pending.Push(new Visit{Folder=scan.Root});
                if(scan.publishDirectory!=null)profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            void Loop(){
                try{
                    using(var buffer=new DirectoryBuffer()){
                        for(;;){
                            Visit visit;
                            lock(pending){
                                while(pending.Count==0&&active>0&&failure==null){
                                    waiting++;Monitor.Wait(pending);waiting--;
                                }
                                if(failure!=null||pending.Count==0)return;
                                active++;visit=pending.Pop();
                            }
                            scan.Check();
                            var dir=visit.Folder;
                            string path=visit.Parent==null?dir.Name:visit.Parent+"\\"+dir.Name;
                            scan.ReadDirectory(buffer,dir,path,native);
                            // Assign search IDs before other readers can take the children.
                            // The index owns the names now, so discard the extra file list.
                            if(scan.publishDirectory!=null){
                                scan.publishDirectory(dir);
                                dir.Leaves=null;
                            }
                            SpaceProgress update=null;
                            lock(pending){
                                active--;
                                scan.Bytes+=dir.Bytes;scan.Files+=dir.Files;scan.Folders+=dir.Folders;scan.Skipped+=dir.Skipped;
                                if(dir.Children!=null){
                                    string prefix=dir.Parent==null?path.TrimEnd('\\'):path;
                                    // The stack visits the last child first. Prioritize the
                                    // user's own tree over system and package directories.
                                    SpaceFolder first=null;
                                    bool ancestor=profile!=null&&profile.StartsWith(prefix+"\\",StringComparison.OrdinalIgnoreCase);
                                    foreach(var child in dir.Children){
                                        if(ancestor&&(profile.Equals(prefix+"\\"+child.Name,StringComparison.OrdinalIgnoreCase)||
                                            profile.StartsWith(prefix+"\\"+child.Name+"\\",StringComparison.OrdinalIgnoreCase))||
                                            String.Equals(prefix,profile,StringComparison.OrdinalIgnoreCase)&&child.Name=="Desktop")first=child;
                                        else pending.Push(new Visit{Folder=child,Parent=prefix});
                                    }
                                    if(first!=null)pending.Push(new Visit{Folder=first,Parent=prefix});
                                    if(scan.publishDirectory!=null)dir.Children=null;
                                }
                                if(waiting!=0&&(pending.Count>0||active==0))Monitor.PulseAll(pending);
                                if(scan.progress!=null&&scan.clock.ElapsedMilliseconds>=180){
                                    update=new SpaceProgress(scan,path);scan.clock.Restart();
                                }
                            }
                            if(update!=null)scan.progress(update);
                        }
                    }
                }catch(Exception e){
                    lock(pending){if(failure==null)failure=e;Monitor.PulseAll(pending);}
                }
            }
            internal void Run(int count){
                var threads=new List<Thread>();
                try{
                    for(int i=1;i<count;i++){
                        var thread=new Thread(Loop){IsBackground=true,Priority=ThreadPriority.BelowNormal,Name="FreeSpace"};
                        thread.Start();threads.Add(thread);
                    }
                    Loop();
                }finally{foreach(var thread in threads)thread.Join();}
                if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
        // NTFS usually issues dense record numbers. Keep the high 16 bits for
        // each occupied slot. Sparse IDs, zero tags and reused slots always
        // fall back to full-width equality. The table is private to one scan.
        sealed class FileIds {
            readonly ushort[][] pages;
            readonly HashSet<long> overflow=new HashSet<long>();
            int budget;
            internal FileIds(long files){
                // Bound page allocation to eight bytes per input file, even
                // for tiny selections scattered over a very large volume.
                budget=(int)Math.Min(4096,files/1024);
                if(budget>0)pages=new ushort[4096][];
            }
            internal bool Add(long id){
                ulong slot=(ulong)id&0xffffffffffffUL;
                ushort tag=(ushort)((ulong)id>>48);
                if(pages!=null&&slot<16777216&&tag!=0){
                    int page=(int)(slot>>12),index=(int)(slot&4095);
                    var block=pages[page];
                    if(block==null){
                        if(budget==0)return overflow.Add(id);
                        budget--;pages[page]=block=new ushort[4096];
                    }
                    if(block[index]==0){block[index]=tag;return true;}
                    if(block[index]==tag)return false;
                }
                return overflow.Add(id);
            }
        }
        void Traverse(){
            var drive=new DriveInfo(Path.GetPathRoot(Root.Name));
            bool native=String.Equals(drive.DriveFormat,"NTFS",StringComparison.OrdinalIgnoreCase);
            AllocationKnown=native;
            int count=native?ReaderCount(drive):1;
            new Readers(this,native).Run(count);
            Check();
            if(Root.Unreadable&&Root.Files+Root.Folders==0)throw InvalidFolder();

            if(publishDirectory==null)Sum(native);
        }
        void Sum(bool native){
            // Resolve links in the same depth-first order regardless of I/O completion order.
            var seen=native?new FileIds(Files):null;
            var ordered=new List<SpaceFolder>((int)Math.Min(Folders+1,2000000));
            foreach(var dir in FoldersFrom(Root)){
                Check();ordered.Add(dir);
                if(!native||dir.Leaves==null)continue;
                for(int i=0;i<dir.Leaves.Count;i++){
                    if((i&1023)==0)Check();
                    var f=dir.Leaves[i];
                    if(f.FileId==0||seen.Add(f.FileId))continue;
                    dir.Allocated-=f.Allocated;HardLinks++;
                    dir.Leaves[i]=new SpaceFile(f.Name,f.Bytes,-1,f.Written,f.FileId);
                }
            }
            for(int i=ordered.Count-1;i>0;i--){
                Check();
                var child=ordered[i];var parent=child.Parent;
                parent.Bytes+=child.Bytes;parent.Allocated+=child.Allocated;parent.Files+=child.Files;parent.Folders+=child.Folders;parent.Skipped+=child.Skipped;
            }
            Allocated=Root.Allocated;
        }
    }
}

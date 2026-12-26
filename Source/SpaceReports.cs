using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using System.Globalization;

namespace Clicknwin {
    internal sealed class SpaceReport {
        internal readonly List<SpaceEntry> Items=new List<SpaceEntry>();
        internal long Matches,Bytes,Errors;
        sealed class TypeInfo {internal long Bytes,Allocated,Count;}
        internal static SpaceReport Types(SpaceScan scan,SpaceFolder root,bool disk,CancellationToken ct){
            var stats=new Dictionary<string,TypeInfo>(StringComparer.Ordinal);
            foreach(var dir in scan.FoldersFrom(root)){
                ct.ThrowIfCancellationRequested();
                if(dir.Leaves==null)continue;
                foreach(var f in dir.Leaves){
                    ct.ThrowIfCancellationRequested();
                    string key=f.Extension;
                    TypeInfo info;
                    if(!stats.TryGetValue(key,out info))stats[key]=info=new TypeInfo();
                    info.Bytes+=f.Bytes;info.Allocated+=f.Allocated;info.Count++;
                }
            }
            var report=new SpaceReport();
            foreach(var pair in stats){
                var info=pair.Value;
                report.Items.Add(new SpaceEntry(root,pair.Key,info.Bytes,null,info.Allocated){Group=pair.Key,Count=info.Count});
            }
            report.Items.Sort((a,b)=>b.Measure(disk).CompareTo(a.Measure(disk)));
            report.Matches=report.Items.Count;report.Bytes=root.Measure(disk);
            return report;
        }
        // Keep only the largest matching entries. The counts and sum cover every match.
        internal static SpaceReport Files(SpaceScan scan,SpaceFolder root,bool disk,string query,string extension,long min,long before,CancellationToken ct){
            var report=new SpaceReport();
            string term=query.Trim().Replace('/','\\');
            bool path=term.IndexOf('\\')>=0;
            const int limit=1000;
            foreach(var dir in scan.FoldersFrom(root)){
                ct.ThrowIfCancellationRequested();
                if(dir.Leaves==null)continue;
                string prefix=term.Length>0?dir.Location.TrimEnd('\\')+"\\":"";
                bool folderMatches=term.Length==0||prefix.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
                foreach(var f in dir.Leaves){
                    ct.ThrowIfCancellationRequested();
                    long bytes=disk?f.Allocated:f.Bytes;
                    if(bytes<min||before>0&&f.Written>before||extension!=null&&f.Extension!=extension)continue;
                    if(!folderMatches&&(path?prefix+f.Name:f.Name).IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
                    report.Matches++;report.Bytes+=bytes;
                    var items=report.Items;
                    if(items.Count==limit&&items[limit-1].Measure(disk)>=bytes)continue;
                    int lo=0,hi=items.Count;
                    while(lo<hi){
                        int mid=(lo+hi)/2;
                        if(items[mid].Measure(disk)>=bytes)lo=mid+1;else hi=mid;
                    }
                    items.Insert(lo,new SpaceEntry(dir,f));
                    if(items.Count>limit)items.RemoveAt(limit);
                }
            }
            return report;
        }
        internal static SpaceReport EmptyFolders(SpaceScan scan,SpaceFolder root,string query,CancellationToken ct){
            var report=new SpaceReport();
            string term=query.Trim().Replace('/','\\');
            foreach(var dir in scan.FoldersFrom(root)){
                ct.ThrowIfCancellationRequested();
                if(dir==root||dir.Skipped>0||dir.Files>0||dir.Folders>0||dir.Unreadable)continue;
                if(term.Length>0&&dir.Location.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
                report.Matches++;
                if(report.Items.Count<1000)report.Items.Add(new SpaceEntry(dir.Parent,dir.Name,0,dir));
            }
            return report;
        }
        internal static void Verify(SpaceEntry file){
            string path=file.Location;
            FileMaintenance.Local(path);
            var info=new FileInfo(path);
            const uint unavailable=0x400000|0x40000|0x1000|0x400; // recall, offline or reparse
            const FileAttributes protectedItem=FileAttributes.Directory|FileAttributes.System|FileAttributes.ReadOnly|FileAttributes.Hidden;
            if(!info.Exists||info.Length!=file.Bytes||info.LastWriteTimeUtc.ToFileTimeUtc()!=file.Written||
                ((uint)info.Attributes&unavailable)!=0||(info.Attributes&protectedItem)!=0)
                throw new IOException(L.S("Файл изменился или защищён. Повторите анализ.","File changed or protected. Scan again.","文件已更改或受保护。请重新扫描。"));
        }
        internal static SpaceReport Copies(SpaceScan scan,SpaceFolder root,CancellationToken ct,Action<string> progress){
            var sizes=new Dictionary<long,int>();
            var result=new SpaceReport();
            foreach(var dir in scan.FoldersFrom(root)){
                ct.ThrowIfCancellationRequested();
                if(dir.Leaves!=null)foreach(var f in dir.Leaves){
                    ct.ThrowIfCancellationRequested();
                    if(f.Bytes==0||f.Linked)continue;
                    int count;sizes.TryGetValue(f.Bytes,out count);sizes[f.Bytes]=count+1;
                }
            }
            var seen=new Dictionary<string,SpaceEntry>();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            foreach(var dir in scan.FoldersFrom(root)){
                ct.ThrowIfCancellationRequested();
                if(dir.Leaves==null)continue;
                foreach(var f in dir.Leaves){
                    ct.ThrowIfCancellationRequested();
                    if(f.Bytes==0||f.Linked||sizes[f.Bytes]<2)continue;
                    var file=new SpaceEntry(dir,f);
                    try{
                        Verify(file);
                        if(progress!=null&&clock.ElapsedMilliseconds>180){progress(file.Location);clock.Restart();}
                        string digest=FileMaintenance.Hash(file.Location,ct);
                        Verify(file);
                        SpaceEntry first;
                        if(!seen.TryGetValue(digest,out first)){seen.Add(digest,file);continue;}
                        file.Note=first.Location;file.Original=first;file.Digest=digest;
                        result.Items.Add(file);result.Bytes+=file.Bytes;
                    }catch(IOException){result.Errors++;}catch(UnauthorizedAccessException){result.Errors++;}
                }
            }
            result.Items.Sort((a,b)=>b.Bytes.CompareTo(a.Bytes));
            result.Matches=result.Items.Count;
            return result;
        }
        static string Quote(string text){
            // Treat user-controlled spreadsheet cells as text even when the name starts with '='.
            if(text.Length>0&&"=+-@\t\r\n ".IndexOf(text[0])>=0)text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }
        internal static string Stamp(long filetime){
            return filetime<=0||filetime>2650467743999999999L?"":DateTime.FromFileTime(filetime).ToString("g");
        }
        internal static void Export(SpaceScan scan,SpaceFolder root,string path,CancellationToken ct){
            Platform.EnsureNormal(path);
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var writer=new StreamWriter(new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(true))){
                    writer.WriteLine("Path,Kind,SizeBytes,AllocatedBytes,Files,Subfolders,Skipped,ModifiedUTC,AdditionalHardLink");
                    foreach(var dir in scan.FoldersFrom(root)){
                        ct.ThrowIfCancellationRequested();
                        string folder=dir.Location;
                        writer.WriteLine(Quote(folder)+",Directory,"+dir.Bytes+","+(scan.AllocationKnown?dir.Allocated.ToString():"")+","+dir.Files+","+dir.Folders+","+dir.Skipped+",,");
                        if(dir.Leaves==null)continue;
                        string prefix=folder.TrimEnd('\\')+"\\";
                        foreach(var f in dir.Leaves){
                            ct.ThrowIfCancellationRequested();
                            string date=Stamp(f.Written)==""?"":DateTime.FromFileTimeUtc(f.Written).ToString("o",CultureInfo.InvariantCulture);
                            writer.WriteLine(Quote(prefix+f.Name)+",File,"+f.Bytes+","+(scan.AllocationKnown?f.Allocated.ToString():"")+",,,,"+date+","+(f.Linked?"1":"0"));
                        }
                    }
                }
                ct.ThrowIfCancellationRequested();
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }

    // Folder-only baselines never authorize filesystem operations. Paths are for comparison and display.
    internal sealed class SpaceSnapshot {
        internal string Root;
        internal DateTime Date;
        // A refresh retains just one name and size per folder. Do not retain the old
        // scan (incl. all its files), or build hundreds of thousands of absolute
        // paths and a hash table before starting the next scan.
        struct FolderSize {
            internal string Name;
            internal long Bytes;
            internal int Depth;
        }
        List<FolderSize> folders;
        Dictionary<string,long> loaded;
        internal static SpaceSnapshot Capture(SpaceScan scan,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            var snapshot=new SpaceSnapshot{Root=scan.Root.Name,Date=scan.Started};
            snapshot.folders=new List<FolderSize>((int)Math.Min(scan.Folders+1,2000000));
            var parents=new Stack<SpaceFolder>();
            foreach(var folder in scan.FoldersFrom(scan.Root)){
                ct.ThrowIfCancellationRequested();
                while(parents.Count>0&&parents.Peek()!=folder.Parent)parents.Pop();
                snapshot.folders.Add(new FolderSize{Name=folder.Name,Bytes=folder.Bytes,Depth=parents.Count});
                if(folder.Children!=null)parents.Push(folder);
            }
            return snapshot;
        }
        int Count {get{return loaded==null?folders.Count:loaded.Count;}}
        IEnumerable<KeyValuePair<string,long>> Entries(){
            if(loaded!=null){
                foreach(var pair in loaded)yield return pair;
                yield break;
            }
            var paths=new List<string>();
            foreach(var f in folders){
                string path=f.Depth==0?f.Name:paths[f.Depth-1]+"\\"+f.Name;
                if(paths.Count==f.Depth)paths.Add(path);else paths[f.Depth]=path;
                if(f.Depth==0)paths[0]=path.TrimEnd('\\');
                yield return new KeyValuePair<string,long>(path,f.Bytes);
            }
        }
        internal void Save(string path,CancellationToken ct){
            using(var data=new MemoryStream()){
                using(var writer=new BinaryWriter(data,Encoding.UTF8,true)){
                    writer.Write("FreeSpace/1");writer.Write(Root);writer.Write(Date.ToBinary());writer.Write(Count);
                    foreach(var pair in Entries()){ct.ThrowIfCancellationRequested();writer.Write(pair.Key);writer.Write(pair.Value);}
                }
                ct.ThrowIfCancellationRequested();
                Platform.AtomicWrite(path,data.ToArray());
            }
        }
        internal static SpaceSnapshot Load(string path,string root,CancellationToken ct){
            using(var stream=File.OpenRead(path))
            using(var reader=new BinaryReader(stream,Encoding.UTF8)){
                if(stream.Length>256L*1024*1024||reader.ReadString()!="FreeSpace/1")throw new InvalidDataException();
                var report=new SpaceSnapshot{Root=reader.ReadString(),Date=DateTime.FromBinary(reader.ReadInt64()),loaded=new Dictionary<string,long>(StringComparer.Ordinal)};
                if(report.Root!=root)throw new IOException(L.S("Выберите снимок той же папки или диска.","Choose a snapshot of the same folder or drive.","请选择同一文件夹或驱动器的快照。"));
                int count=reader.ReadInt32();
                for(int i=0;i<count;i++){
                    ct.ThrowIfCancellationRequested();
                    string name=reader.ReadString();long length=reader.ReadInt64();
                    if(name.Length>32767||length<0||name!=root&&!name.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.Ordinal))throw new InvalidDataException();
                    report.loaded.Add(name,length);
                }
                if(stream.Position!=stream.Length||!report.loaded.ContainsKey(root))throw new InvalidDataException();
                return report;
            }
        }
        internal string Difference(SpaceScan scan,CancellationToken ct){
            var old=new Dictionary<string,long>(Count,StringComparer.Ordinal);
            foreach(var pair in Entries()){
                ct.ThrowIfCancellationRequested();
                old.Add(pair.Key,pair.Value);
            }
            long start=old[Root];
            var now=Capture(scan,ct);
            var changes=new List<KeyValuePair<string,long>>();
            foreach(var pair in now.Entries()){
                ct.ThrowIfCancellationRequested();
                long bytes;
                if(old.TryGetValue(pair.Key,out bytes))old.Remove(pair.Key);
                if(pair.Value!=bytes&&pair.Key!=Root)changes.Add(new KeyValuePair<string,long>(pair.Key,pair.Value-bytes));
            }
            foreach(var pair in old){
                ct.ThrowIfCancellationRequested();
                if(pair.Value>0)changes.Add(new KeyValuePair<string,long>(pair.Key,-pair.Value));
            }
            Func<long,string> delta=v=>(v>0?"+":v<0?"−":"")+Platform.Size(Math.Abs(v));
            var report=new StringBuilder();
            report.AppendLine(Date.ToString("g")+"  →  "+now.Date.ToString("g"));
            report.AppendLine(Root+"   ·   "+delta(scan.Root.Bytes-start));
            report.AppendLine(L.S("Изменения размера папок с вложениями. Первые 500 по величине. Пропущенные пути могут влиять на результат.",
                "Folder size changes include subfolders. Top 500 by magnitude. Skipped paths may affect totals.",
                "包含子文件夹的大小变化，按变化量显示前 500 项。已跳过的路径可能影响结果。"));
            report.AppendLine();
            foreach(var item in changes.OrderByDescending(c=>Math.Abs(c.Value)).Take(500)){
                ct.ThrowIfCancellationRequested();report.AppendLine(delta(item.Value)+"     "+item.Key);
            }
            return report.ToString();
        }
    }
}

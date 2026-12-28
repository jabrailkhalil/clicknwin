using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;

namespace Clicknwin {
    internal sealed partial class CacheSweep {
        internal readonly string Id,Name,Hint,Glyph;
        internal readonly List<TempFile> Files=new List<TempFile>();
        internal readonly List<TempFile> Locked=new List<TempFile>();
        internal long LockedSize {get{return Locked.Sum(x=>x.Length);}}
        internal string LockText {get{return L.T("Занято файлов · ")+Locked.Count+" ("+Platform.Size(LockedSize)+L.T("). Закройте приложения и нажмите F5.");}}
        string sourceLocal,sourceRoaming;
        bool topOnly;
        readonly List<string> roots=new List<string>();
        readonly string[] processNames;
        internal bool Busy;
        internal string ProcessHint;
        internal int Skipped;
        internal long Size,TooRecent;
        static readonly string[] WebPaths={"Cache","Code Cache","GPUCache","Media Cache","GrShaderCache","ShaderCache","DawnCache","GraphiteDawnCache","DawnGraphiteCache","DawnWebGPUCache","GPUPersistentCache"};
        const FileAttributes Unsafe=TempFile.Unsafe;
        CacheSweep(string id,string name,string hint,string icon,string processes=""){
            Id=id;Name=L.T(name);Hint=hint;Glyph=icon;
            processNames=processes.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
        }
        static bool SameOrChild(string path,string parent){
            return String.Equals(path,parent,StringComparison.OrdinalIgnoreCase)||
                path.StartsWith(parent+"\\",StringComparison.OrdinalIgnoreCase);
        }
        static HashSet<string> Processes(){
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in Process.GetProcesses())using(p){
                try{names.Add(p.ProcessName);}
                catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
            return names;
        }
        // A running editor built on node or a Python notebook does not own every
        // package manager cache. Query only matching process IDs, never store arguments.
        static bool PackageInUse(string name,string id){
            string filter;
            if(name=="node"&&(id=="packages-npm"||id=="packages-pnpm"))
                filter=id=="packages-npm"?"CommandLine LIKE '%npm%' OR CommandLine LIKE '%npx%' OR CommandLine LIKE '%pacote%'":"CommandLine LIKE '%pnpm%' OR CommandLine LIKE '%corepack%'";
            else if((name=="python"||name=="pythonw")&&id=="packages-pip")filter="CommandLine LIKE '%pip%'";
            else return true;
            try{
                var options=new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(2),Rewindable=false};
                string query="SELECT ProcessId FROM Win32_Process WHERE Name='"+name+".exe' AND (CommandLine IS NULL OR CommandLine='' OR "+filter+")";
                using(var search=new System.Management.ManagementObjectSearcher("root\\cimv2",query,options))
                using(var hits=search.Get()){
                    foreach(var hit in hits){hit.Dispose();return true;}
                }
                return false;
            }catch(System.Management.ManagementException){}catch(System.Runtime.InteropServices.COMException){}
            catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}catch(InvalidOperationException){}
            return true;
        }
        bool BlockedBy(HashSet<string> names){
            foreach(var name in processNames){
                if(names.Contains(name)&&PackageInUse(name,Id)){ProcessHint=name+".exe";return true;}
            }
            return false;
        }
        bool Running(){return processNames.Length>0&&BlockedBy(Processes());}
        void Add(string path){
            if(!Directory.Exists(path))return;
            try{
                path=Path.GetFullPath(path).TrimEnd('\\');
                Platform.EnsureNormal(path);
                if(path.StartsWith(@"\\") || path.Length<4 || new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed){Skipped++;return;}
                if(roots.Any(d=>topOnly?String.Equals(path,d,StringComparison.OrdinalIgnoreCase):SameOrChild(path,d)))return;
                if(!topOnly)roots.RemoveAll(d=>SameOrChild(d,path));
                roots.Add(path);
            }catch(IOException){Skipped++;}catch(UnauthorizedAccessException){Skipped++;}
        }
        void Web(string root){
            if(Directory.Exists(root))foreach(var folder in WebPaths)Add(Path.Combine(root,folder));
        }
        static bool MozillaEntry(FileInfo file){
            var dir=file.Directory;
            if(dir==null)return false;
            if(dir.Name.Equals("startupCache",StringComparison.OrdinalIgnoreCase))
                return file.Name.StartsWith("startupCache.",StringComparison.OrdinalIgnoreCase)||
                    file.Name.Equals("webext.sc.lz4",StringComparison.OrdinalIgnoreCase)||
                    (Extension(file,".bin")&&(file.Name.StartsWith("scriptCache",StringComparison.OrdinalIgnoreCase)||
                                             file.Name.StartsWith("urlCache",StringComparison.OrdinalIgnoreCase)));
            if(dir.Name.Equals("cache2",StringComparison.OrdinalIgnoreCase))
                return new[]{"index","index.log","index.tmp"}.Contains(file.Name,StringComparer.OrdinalIgnoreCase);
            return dir.Parent!=null&&dir.Parent.Name.Equals("cache2",StringComparison.OrdinalIgnoreCase)&&
                (dir.Name.Equals("entries",StringComparison.OrdinalIgnoreCase)||dir.Name.Equals("doomed",StringComparison.OrdinalIgnoreCase)||
                (dir.Name.StartsWith("trash",StringComparison.OrdinalIgnoreCase)&&dir.Name.Length>5&&dir.Name.Skip(5).All(Char.IsDigit)));
        }
        void Profiles(string root,bool moz=false){
            if(!Directory.Exists(root))return;
            try{
                Platform.EnsureNormal(root);
                if(!moz)Web(root);
                foreach(var folder in new DirectoryInfo(root).EnumerateDirectories()){
                    if((folder.Attributes&TempFile.Protected)!=0)continue;
                    if(moz){
                        Filter=MozillaEntry;
                        Add(Path.Combine(folder.FullName,"cache2"));
                        Add(Path.Combine(folder.FullName,"startupCache"));
                    }
                    else if(folder.Name.Equals("Default",StringComparison.OrdinalIgnoreCase)||folder.Name.Equals("Guest Profile",StringComparison.OrdinalIgnoreCase)||
                        System.Text.RegularExpressions.Regex.IsMatch(folder.Name,@"^Profile [0-9]+$",System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant))Web(folder.FullName);
                }
            }catch(IOException){Skipped++;}catch(UnauthorizedAccessException){Skipped++;}
        }
        internal static CacheSweep[] Scan(CancellationToken ct){
            return ScanProgress(ct,null);
        }
        static void Publish(CacheSweep item,CancellationToken ct,Action<CacheSweep> ready){
            ct.ThrowIfCancellationRequested();
            if(ready==null)return;
            ready(item);
            ct.ThrowIfCancellationRequested();
        }
        // Publish only finished categories. The dispatcher can safely display
        // their file lists while the worker is still measuring other roots.
        internal static CacheSweep[] ScanProgress(CancellationToken ct,Action<CacheSweep> ready,Action<string> starting=null){
            var list=Collect(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),ct,null,ready,starting).ToList();
            foreach(string id in new[]{"windows-cache","edge-cache"}){
                ct.ThrowIfCancellationRequested();
                var f=Catalog.All.Single(x=>x.Id==id);
                if(starting!=null)starting(f.Title);
                var item=new CacheSweep(id,f.Title,L.T("Загрузки старше 7 дней. Нужны права администратора."),"\uE895",
                    id=="edge-cache"?"MicrosoftEdgeUpdate,MicrosoftEdgeUpdateCore":"MoUsoCoreWorker,TiWorker,SetupHost,wuauclt"){Manual=true};
                try{
                    item.LoadAdmin(ct);
                }catch(IOException){item.Skipped++;}catch(UnauthorizedAccessException){item.Skipped++;}
                list.Add(item);
                Publish(item,ct,ready);
            }
            if(starting!=null)starting("NVIDIA");
            var copies=NvidiaCleanup.ScanCurrent(ct,true);
            if(copies!=null){list.Add(copies);Publish(copies,ct,ready);}
            foreach(string id in new[]{"downloads","recycle"}){
                if(starting!=null)starting(id=="downloads"?L.S("Загрузки","Downloads","下载"):L.S("Корзина","Recycle Bin","回收站"));
                var item=PersonalScan(id,ct);list.Add(item);
                Publish(item,ct,ready);
            }
            return list.OrderByDescending(c=>c.Size).ToArray();
        }
        internal static CacheSweep[] Refresh(CacheSweep[] previous){
            // Enumerate the catalog again in one pass, including roots which appeared
            // after the initial scan. Keep injected profiles isolated in tests.
            if(previous==null||previous.Length==0)return new CacheSweep[0];
            var profile=previous.FirstOrDefault(c=>c.sourceLocal!=null);
            if(profile!=null&&!previous.Any(c=>c.Personal||c.AdminScan!=null))
                return Inspect(profile.sourceLocal,profile.sourceRoaming,CancellationToken.None);
            return Scan(CancellationToken.None);
        }
        internal static CacheSweep[] Inspect(string local,string roaming,CancellationToken ct){
            return Collect(local,roaming,ct,null);
        }
        void LoadAdmin(CancellationToken ct){
            AdminScan=TempScan.Collect(TempScan.CacheRoot(Id),true,ct);
            Busy=Running();Files.AddRange(AdminScan.Files);Skipped=AdminScan.Skipped;
            Locked.AddRange(AdminScan.Locked);TooRecent=AdminScan.Recent;Size=AdminScan.Bytes;
        }
        static CacheSweep[] Collect(string local,string roaming,CancellationToken ct,string only,Action<CacheSweep> ready=null,Action<string> starting=null){
            ct.ThrowIfCancellationRequested();
            DateTime now=DateTime.UtcNow;
            if(String.IsNullOrEmpty(local)||String.IsNullOrEmpty(roaming))throw new IOException(L.T("Недоступен профиль пользователя."));
            var list=new List<CacheSweep>();
            var temp=new CacheSweep("temp",L.T("Временные файлы"),L.T("Только .tmp и .temp старше семи дней."),"\uE8B7");
            temp.Add(Path.Combine(local,"Temp"));list.Add(temp);
            var shader=new CacheSweep("shader",L.T("Кэш графики"),L.T("Шейдеры DirectX, NVIDIA и AMD старше суток. Игры могут повторно собрать их при запуске."),"\uE7F4");
            foreach(string path in new[]{"D3DSCache",@"NVIDIA\DXCache",@"NVIDIA\GLCache",@"AMD\DxCache",@"AMD\DxcCache",@"AMD\GLCache",@"AMD\VkCache"})shader.Add(Path.Combine(local,path));
            list.Add(shader);
            foreach(string spec in new[]{@"edge|Microsoft Edge|msedge|Microsoft\Edge\User Data",@"chrome|Google Chrome|chrome|Google\Chrome\User Data",
                @"brave|Brave|brave|BraveSoftware\Brave-Browser\User Data",@"yandex|Яндекс Браузер|browser|Yandex\YandexBrowser\User Data",
                @"vivaldi|Vivaldi|vivaldi|Vivaldi\User Data",@"firefox|Mozilla Firefox|firefox|Mozilla\Firefox\Profiles",
                @"opera|Opera|opera|Opera Software\Opera Stable",@"operagx|Opera GX|opera|Opera Software\Opera GX Stable"}){
                string[] s=spec.Split('|');
                var web=new CacheSweep(s[0],s[1],L.T("Кэш страниц и медиа. Закладки и данные сайтов сохраняются."),"\uE774",s[2]);
                web.Profiles(Path.Combine(local,s[3]),s[0]=="firefox");
                if(s[2]=="opera")web.Profiles(Path.Combine(roaming,s[3]));
                list.Add(web);
            }
            foreach(string spec in new[]{@"discord|Discord|Discord|discord",@"slack|Slack|slack|Slack",@"code|Visual Studio Code|Code|Code",
                @"teams|Microsoft Teams|Teams,ms-teams|Microsoft\Teams",@"spotify|Spotify|Spotify|Spotify"}){
                string[] s=spec.Split('|');
                var app=new CacheSweep(s[0],s[1],L.T("Кэш интерфейса и графики. Личные файлы и сеансы сохраняются."),"\uE71D",s[2]);
                if(s[0]=="spotify"){
                    var folder=Path.Combine(local,s[3]);
                    app.Profiles(folder);
                    app.Web(Path.Combine(folder,"Browser"));
                    app.Profiles(Path.Combine(folder,"User Data"));
                }
                else app.Web(Path.Combine(roaming,s[3]));
                if(s[0]=="teams")app.Profiles(Path.Combine(local,@"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView"));
                list.Add(app);
            }
            foreach(var spec in new[]{@"pip|pip|pip,pip3,python,pythonw|pip\Cache\http-v2|pip\Cache\http",@"npm|npm|npm,node|npm-cache\_cacache",@"nuget|NuGet|nuget,dotnet,devenv|NuGet\v3-cache"}){
                string[] s=spec.Split('|');
                var packages=new CacheSweep("packages-"+s[0],L.T("Кэш ")+s[1],L.T(s[0]=="npm"?"npm сохраняет загруженные библиотеки JavaScript для повторной установки. Удалятся копии старше 7 дней. Если работаете без интернета, оставьте их.":
                    s[0]=="pip"?"pip хранит копии загрузок для Python. Очистка удалит копии старше 7 дней. Для повторной установки может понадобиться интернет.":
                    "NuGet хранит ответы серверов с данными о пакетах .NET. Записи старше 7 дней можно удалить, если при следующей сборке будет интернет."),"\uE943",s[2]){Manual=true};
                foreach(string path in s.Skip(3))packages.Add(Path.Combine(local,path));
                list.Add(packages);
            }
            MoreCategories(list,local,roaming,ct);
            if(only!=null)list.RemoveAll(x=>x.Id!=only);
            else list.RemoveAll(x=>x.roots.Count==0&&x.Skipped==0);
            var active=Processes();
            var excluded=CacheExclusions.Current();
            var extra=list.FirstOrDefault(e=>e.Id=="temp-extra");
            bool shared=extra!=null&&list.Contains(temp)&&temp.roots.Count==1&&temp.roots.SequenceEqual(extra.roots);
            foreach(var entry in list){
                entry.sourceLocal=local;entry.sourceRoaming=roaming;
            }
            // Put large trees last. Temp and installer leftovers use disjoint
            // filters and the same cutoff, so walk the identical root once.
            foreach(var entry in list.OrderBy(e=>e==temp?3:e.Id.StartsWith("packages-",StringComparison.Ordinal)?2:e.processNames.Length>0?1:0)){
                ct.ThrowIfCancellationRequested();
                if(shared&&entry==extra)continue;
                if(starting!=null)starting(entry.Name);
                entry.Busy=entry.BlockedBy(active);
                var paired=shared&&entry==temp?extra:null;
                foreach(var root in entry.roots)entry.MeasureTree(root,ct,now,excluded,paired,true);
                Publish(entry,ct,ready);
                if(paired!=null)Publish(paired,ct,ready);
            }
            return list.OrderByDescending(x=>x.Size).ToArray();
        }
        void Measure(string root,CancellationToken ct,DateTime now,CacheExclusions excluded){
            MeasureTree(root,ct,now,excluded,null,false);
        }
        void SkipDirectory(CacheSweep paired){
            Interlocked.Increment(ref Skipped);
            if(paired!=null)Interlocked.Increment(ref paired.Skipped);
        }
        void MeasureTree(string root,CancellationToken ct,DateTime now,CacheExclusions excluded,CacheSweep paired,bool split){
            int days=Id=="temp"||Id.StartsWith("packages-",StringComparison.Ordinal)?7:Id=="shader"?1:Days;
            DateTime cutoff=now.AddDays(-days);
            var level=new List<string>{root};
            var readers=split?new Lazy<ParallelOptions>(()=>new ParallelOptions{
                MaxDegreeOfParallelism=Math.Min(4,SpaceScan.ReaderCount(new DriveInfo(Path.GetPathRoot(root)))),CancellationToken=ct
            }):null;
            while(level.Count>0){
                // Split each wide level instead of assigning an entire large
                // subtree to one worker. Stay sequential on disks with seek cost.
                ct.ThrowIfCancellationRequested();
                var next=new List<string>();
                if(level.Count>=16&&readers!=null&&readers.Value.MaxDegreeOfParallelism>1)
                    Parallel.ForEach(level,readers.Value,path=>MeasureDirectory(path,ct,cutoff,excluded,paired,next,null));
                else foreach(var path in level)MeasureDirectory(path,ct,cutoff,excluded,paired,next,readers);
                level=next;
            }
        }
        void CaptureFile(FileInfo file){
            try{
                var sample=new TempFile{SimpleCache=Discovered};
                var status=sample.Capture(file,Busy);
                if(status==TempFile.Probe.Locked){if(!Discovered)lock(Locked)Locked.Add(sample);return;}
                if(status!=TempFile.Probe.Ready){if(status!=TempFile.Probe.Protected)Interlocked.Increment(ref Skipped);return;}
                lock(Files){Files.Add(sample);Size+=sample.Length;}
            }catch(IOException){Interlocked.Increment(ref Skipped);}catch(UnauthorizedAccessException){Interlocked.Increment(ref Skipped);}
        }
        void MeasureDirectory(string path,CancellationToken ct,DateTime cutoff,CacheExclusions excluded,CacheSweep paired,List<string> next,Lazy<ParallelOptions> readers){
            ct.ThrowIfCancellationRequested();
            int candidates=0;
            List<FileInfo> batch=null;
            try{
                if(excluded.Contains(path)||!TempFile.DirectoryMatches(path)){SkipDirectory(paired);return;}
                foreach(var item in new DirectoryInfo(path).EnumerateFileSystemInfos()){
                    ct.ThrowIfCancellationRequested();
                    var owner=this;
                    try{
                        if((item.Attributes&TempFile.Protected)!=0){SkipDirectory(paired);continue;}
                        if(item is DirectoryInfo){if(!topOnly)lock(next)next.Add(item.FullName);continue;}
                        if((item.Attributes&Unsafe)!=0)continue;
                        var file=(FileInfo)item;
                        if(Id=="temp"&&!Extension(file,".tmp",".temp")){
                            if(paired==null)continue;
                            owner=paired;
                        }
                        if(owner.Filter!=null&&!owner.Filter(file))continue;
                        if(file.LastWriteTimeUtc>=cutoff||file.CreationTimeUtc>=cutoff){Interlocked.Add(ref owner.TooRecent,file.Length);continue;}
                        // Browser caches often have thousands of entries in one
                        // directory. Never nest file and directory parallelism.
                        if(owner!=this||readers==null||++candidates<=32||readers.Value.MaxDegreeOfParallelism==1){
                            owner.CaptureFile(file);
                            continue;
                        }
                        if(batch==null)batch=new List<FileInfo>(256);
                        batch.Add(file);
                        if(batch.Count==256){Parallel.ForEach(batch,readers.Value,CaptureFile);batch.Clear();}
                    }catch(IOException){Interlocked.Increment(ref owner.Skipped);}catch(UnauthorizedAccessException){Interlocked.Increment(ref owner.Skipped);}
                }
            }catch(IOException){SkipDirectory(paired);}catch(UnauthorizedAccessException){SkipDirectory(paired);}
            if(batch!=null&&batch.Count>0)Parallel.ForEach(batch,readers.Value,CaptureFile);
        }
        // Only files in the exact snapshot can be removed. Do not follow links or stop processes.
        internal string Clean(CancellationToken ct){return Execute(ct,null).Message;}
        internal SweepResult Execute(CancellationToken ct,Action<int> onProgress){
            if(Personal)throw new InvalidOperationException("Personal files require a separate review.");
            if(DriverWaiting)return new SweepResult{Name=Name,Reason=Hint};
            if(Busy||Running())return new SweepResult{Name=Name,Left=Files.Count,Reason=L.T("Закройте ")+ProcessHint+L.T(" и обновите список.")};
            ct.ThrowIfCancellationRequested();
            if(Nvidia!=null)return Nvidia.Execute(Name,ct,onProgress);
            if(AdminScan!=null){
                Worker.Elevated(Id+"-"+AdminScan.Digest());
                var remaining=TempScan.Inspect(TempScan.CacheRoot(Id),true);
                var existing=new HashSet<string>(remaining.Files.Select(x=>x.Path),StringComparer.OrdinalIgnoreCase);
                var gone=Files.Where(x=>!existing.Contains(x.Path)&&!File.Exists(x.Path)).ToList();
                return new SweepResult{Name=Name,Left=Files.Count-gone.Count,Removed=gone.Count,Bytes=gone.Sum(x=>x.Length),Unseen=remaining.Skipped,Excluded=Locked.Count};
            }
            long bytes=0;int removed=0,visited=0,busyFiles=0,denied=0;
            var excluded=CacheExclusions.Current();
            var tick=Stopwatch.StartNew();
            foreach(var item in Files){
                if(ct.IsCancellationRequested)break;
                visited++;
                if(tick.ElapsedMilliseconds>180){
                    if(onProgress!=null)onProgress(visited);
                    if(ct.IsCancellationRequested||Running())break;
                    excluded=CacheExclusions.Current();tick.Restart();
                }
                try{
                    string path=Path.GetFullPath(item.Path);
                    if(excluded.Contains(path)||!roots.Any(d=>path.StartsWith(d+"\\",StringComparison.OrdinalIgnoreCase)))continue;
                    if(Discovered&&(!item.SimpleCache||!roots.Contains(Path.GetDirectoryName(path))||
                        !ValidIndex(Path.GetDirectoryName(path))||!CacheName(new FileInfo(path))))continue;
                    if(ct.IsCancellationRequested)break;
                    var state=item.Remove();
                    if(state==TempFile.Probe.Ready){removed++;bytes+=item.Length;}
                    else if(state==TempFile.Probe.Locked)busyFiles++;
                    else if(state==TempFile.Probe.Denied)denied++;
                }catch(UnauthorizedAccessException){denied++;}catch(IOException){denied++;}
            }
            return new SweepResult{Name=Name,Bytes=bytes,Removed=removed,Left=Files.Count-removed,Unseen=Skipped,Locked=busyFiles,Denied=denied,Excluded=Locked.Count,Cancelled=ct.IsCancellationRequested};
        }
    }
}

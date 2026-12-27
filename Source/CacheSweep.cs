using System;
using System.IO;
using System.Linq;
using System.Threading;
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
            var list=Inspect(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),ct).ToList();
            foreach(string id in new[]{"windows-cache","edge-cache"}){
                ct.ThrowIfCancellationRequested();
                var f=Catalog.All.Single(x=>x.Id==id);
                var item=new CacheSweep(id,f.Title,L.T("Загрузки старше 7 дней. Нужны права администратора."),"\uE895",
                    id=="edge-cache"?"MicrosoftEdgeUpdate,MicrosoftEdgeUpdateCore":"MoUsoCoreWorker,TiWorker,SetupHost,wuauclt"){Manual=true};
                try{
                    item.LoadAdmin(ct);
                }catch(IOException){item.Skipped++;}catch(UnauthorizedAccessException){item.Skipped++;}
                list.Add(item);
            }
            var copies=NvidiaCleanup.ScanCurrent(ct,true);
            if(copies!=null)list.Add(copies);
            list.Add(PersonalScan("downloads",ct));
            list.Add(PersonalScan("recycle",ct));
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
        static CacheSweep[] Collect(string local,string roaming,CancellationToken ct,string only){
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
            foreach(var entry in list){
                ct.ThrowIfCancellationRequested();
                entry.sourceLocal=local;entry.sourceRoaming=roaming;
                entry.Busy=entry.BlockedBy(active);
                foreach(var root in entry.roots)entry.Measure(root,ct,now,excluded);
            }
            return list.OrderByDescending(x=>x.Size).ToArray();
        }
        void Measure(string root,CancellationToken ct,DateTime now,CacheExclusions excluded){
            var queued=new Stack<string>();queued.Push(root);
            int days=Id=="temp"||Id.StartsWith("packages-",StringComparison.Ordinal)?7:Id=="shader"?1:Days;
            DateTime cutoff=now.AddDays(-days);
            while(queued.Count>0){
                ct.ThrowIfCancellationRequested();string path=queued.Pop();
                try{
                    if(excluded.Contains(path)||!TempFile.DirectoryMatches(path)){Skipped++;continue;}
                    foreach(var item in new DirectoryInfo(path).EnumerateFileSystemInfos()){
                        ct.ThrowIfCancellationRequested();
                        try{
                            if((item.Attributes&TempFile.Protected)!=0){Skipped++;continue;}
                            if(item is DirectoryInfo){if(!topOnly)queued.Push(item.FullName);continue;}
                            if((item.Attributes&Unsafe)!=0)continue;
                            var file=(FileInfo)item;
                            if(Id=="temp"&&!Extension(file,".tmp",".temp"))continue;
                            if(Filter!=null&&!Filter(file))continue;
                            if(file.LastWriteTimeUtc>=cutoff||file.CreationTimeUtc>=cutoff){TooRecent+=file.Length;continue;}
                            var sample=new TempFile{SimpleCache=Discovered};
                            var status=sample.Capture(file,Busy);
                            if(status==TempFile.Probe.Locked){if(!Discovered)Locked.Add(sample);continue;}
                            if(status!=TempFile.Probe.Ready){if(status!=TempFile.Probe.Protected)Skipped++;continue;}
                            Files.Add(sample);Size+=sample.Length;
                        }catch(IOException){Skipped++;}catch(UnauthorizedAccessException){Skipped++;}
                    }
                }catch(IOException){Skipped++;}catch(UnauthorizedAccessException){Skipped++;}
            }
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

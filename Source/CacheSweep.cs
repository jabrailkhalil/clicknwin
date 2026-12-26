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
        static bool SharingViolation(IOException error){
            int code=error.HResult&65535;return code==32||code==33;
        }
        readonly List<string> roots=new List<string>();
        readonly string[] processNames;
        internal bool Busy;
        internal string ProcessHint;
        internal int Skipped;
        internal long Size;
        static readonly string[] WebPaths={"Cache","Code Cache","GPUCache","Media Cache","GrShaderCache","ShaderCache","DawnCache","GraphiteDawnCache","DawnGraphiteCache","DawnWebGPUCache"};
        const FileAttributes Unsafe=FileAttributes.ReadOnly|FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Offline;
        CacheSweep(string id,string name,string hint,string icon,string processes=""){
            Id=id;Name=L.T(name);Hint=hint;Glyph=icon;
            processNames=processes.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
        }
        bool Running(){
            foreach(var name in processNames){
                var procs=Process.GetProcessesByName(name);
                foreach(var p in procs)p.Dispose();
                if(procs.Length!=0){ProcessHint=name+".exe";return true;}
            }
            return false;
        }
        void Add(string path){
            if(!Directory.Exists(path))return;
            try{
                path=Path.GetFullPath(path).TrimEnd('\\');
                Platform.EnsureNormal(path);
                if(path.StartsWith(@"\\") || path.Length<4 || new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed){Skipped++;return;}
                if(!roots.Contains(path,StringComparer.OrdinalIgnoreCase))roots.Add(path);
            }catch(IOException){Skipped++;}catch(UnauthorizedAccessException){Skipped++;}
        }
        void Web(string root){
            if(Directory.Exists(root))foreach(var folder in WebPaths)Add(Path.Combine(root,folder));
        }
        void Profiles(string root,bool moz=false){
            if(!Directory.Exists(root))return;
            try{
                Platform.EnsureNormal(root);
                if(!moz)Web(root);
                foreach(var folder in new DirectoryInfo(root).EnumerateDirectories()){
                    if((folder.Attributes & (FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)continue;
                    if(moz)Add(Path.Combine(folder.FullName,"cache2","entries"));
                    else if(folder.Name=="Default" || folder.Name=="Guest Profile" ||
                        System.Text.RegularExpressions.Regex.IsMatch(folder.Name,@"^Profile [0-9]+$"))Web(folder.FullName);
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
                    item.AdminScan=TempScan.Inspect(TempScan.CacheRoot(id),true);
                    item.Busy=item.Running();item.Files.AddRange(item.AdminScan.Files);item.Skipped=item.AdminScan.Skipped;
                    item.Size=item.AdminScan.Bytes;
                }catch(IOException){item.Skipped++;}catch(UnauthorizedAccessException){item.Skipped++;}
                list.Add(item);
            }
            list.Add(PersonalScan("downloads",ct));
            list.Add(PersonalScan("recycle",ct));
            return list.OrderByDescending(c=>c.Size).ToArray();
        }
        internal static CacheSweep[] Inspect(string local,string roaming,CancellationToken ct){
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
                if(s[0]=="spotify")app.Profiles(Path.Combine(local,s[3]));
                else app.Web(Path.Combine(roaming,s[3]));
                if(s[0]=="teams")app.Profiles(Path.Combine(local,@"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView"));
                list.Add(app);
            }
            foreach(var spec in new[]{@"pip|pip|pip,pip3,python,pythonw|pip\Cache\http-v2|pip\Cache\http",@"npm|npm|npm,node|npm-cache\_cacache",@"nuget|NuGet|nuget,dotnet,devenv|NuGet\v3-cache"}){
                string[] s=spec.Split('|');
                var packages=new CacheSweep("packages-"+s[0],L.T("Кэш ")+s[1],L.T("Кэш пакетов старше семи дней. Для повторной установки может понадобиться интернет."),"\uE943",s[2]);
                foreach(string path in s.Skip(3))packages.Add(Path.Combine(local,path));
                list.Add(packages);
            }
            MoreCategories(list,local,roaming,ct);
            foreach(var entry in list){
                ct.ThrowIfCancellationRequested();
                if(entry.roots.Count==0)continue;
                entry.Busy=entry.Running();
                foreach(var root in entry.roots)entry.Measure(root,ct);
            }
            return list.Where(x=>x.roots.Count!=0 || x.Skipped>0).OrderByDescending(x=>x.Size).ToArray();
        }
        void Measure(string root,CancellationToken ct){
            var queued=new Stack<string>();queued.Push(root);
            DateTime cutoff=DateTime.UtcNow.AddDays(Id=="temp"||Id.StartsWith("packages-",StringComparison.Ordinal)?-7:Id=="shader"?-1:-Days);
            while(queued.Count>0){
                ct.ThrowIfCancellationRequested();string path=queued.Pop();
                try{
                    Platform.EnsureNormal(path);
                    foreach(var item in new DirectoryInfo(path).EnumerateFileSystemInfos()){
                        ct.ThrowIfCancellationRequested();
                        if((item.Attributes&(FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Offline))!=0){Skipped++;continue;}
                        if(item is DirectoryInfo){queued.Push(item.FullName);continue;}
                        if((item.Attributes&Unsafe)!=0||item.LastWriteTimeUtc>=cutoff)continue;
                        if(Id=="temp"&&!item.Extension.Equals(".tmp",StringComparison.OrdinalIgnoreCase)&&!item.Extension.Equals(".temp",StringComparison.OrdinalIgnoreCase))continue;
                        if(Filter!=null&&!Filter((FileInfo)item))continue;
                        var file=(FileInfo)item;
                        var sample=new TempFile{Path=file.FullName,Length=file.Length,Modified=file.LastWriteTimeUtc};
                        // Graphics drivers can keep the same cache open for the entire session.
                        // Probe with the same sharing mode used at removal, without reading data.
                        if(Id=="shader"||Id=="gpu"){
                            try{using(File.Open(sample.Path,FileMode.Open,FileAccess.Read,FileShare.None)){}}
                            catch(IOException ex){if(SharingViolation(ex))Locked.Add(sample);else Skipped++;continue;}
                            catch(UnauthorizedAccessException){Skipped++;continue;}
                        }
                        Files.Add(sample);
                        Size+=file.Length;
                    }
                }catch(IOException){Skipped++;}catch(UnauthorizedAccessException){Skipped++;}
            }
        }
        // Only files in the exact snapshot can be removed. Do not follow links or stop processes.
        internal string Clean(CancellationToken ct){return Execute(ct,null).Message;}
        internal SweepResult Execute(CancellationToken ct,Action<int> onProgress){
            if(Personal)throw new InvalidOperationException("Personal files require a separate review.");
            if(Busy||Running())return new SweepResult{Name=Name,Left=Files.Count,Reason=L.T("Закройте ")+ProcessHint+L.T(" и обновите список.")};
            ct.ThrowIfCancellationRequested();
            if(AdminScan!=null){
                Worker.Elevated(Id+"-"+AdminScan.Digest());
                var remaining=TempScan.Inspect(TempScan.CacheRoot(Id),true);
                var existing=new HashSet<string>(remaining.Files.Select(x=>x.Path),StringComparer.OrdinalIgnoreCase);
                var gone=Files.Where(x=>!existing.Contains(x.Path)&&!File.Exists(x.Path)).ToList();
                return new SweepResult{Name=Name,Left=Files.Count-gone.Count,Removed=gone.Count,Bytes=gone.Sum(x=>x.Length),Unseen=remaining.Skipped};
            }
            long bytes=0;int removed=0,visited=0,busyFiles=0,denied=0;
            var tick=Stopwatch.StartNew();
            foreach(var item in Files){
                if(ct.IsCancellationRequested)break;
                visited++;
                if(tick.ElapsedMilliseconds>180){if(onProgress!=null)onProgress(visited);if(Running())break;tick.Restart();}
                try{
                    string path=Path.GetFullPath(item.Path);
                    if(!roots.Any(d=>path.StartsWith(d+"\\",StringComparison.OrdinalIgnoreCase)))continue;
                    Platform.EnsureNormal(path);
                    var f=new FileInfo(path);
                    if(!f.Exists||(f.Attributes&Unsafe)!=0||f.Length!=item.Length||f.LastWriteTimeUtc!=item.Modified)continue;
                    using(var check=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){
                        if(check.Length!=item.Length)continue;
                    }
                    f.Delete();if(!File.Exists(path)){removed++;bytes+=item.Length;}
                }catch(UnauthorizedAccessException){denied++;}catch(IOException ex){if(SharingViolation(ex))busyFiles++;else denied++;}
            }
            return new SweepResult{Name=Name,Bytes=bytes,Removed=removed,Left=Files.Count-removed,Unseen=Skipped,Locked=busyFiles,Denied=denied,Excluded=Locked.Count,Cancelled=ct.IsCancellationRequested};
        }
    }
}

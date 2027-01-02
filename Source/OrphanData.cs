using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace Clicknwin {
    // Deletion requires independent evidence. Free-text searches are never inputs to Delete or Move.
    internal static class OrphanData {
        static readonly string[] Roots={Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)};
        static bool Running(string exe,bool portableAllowed){
            foreach(var p in Process.GetProcessesByName(exe))using(p){
                if(!portableAllowed||!EverythingDark.Managed(p.MainModule.FileName))return true;
            }
            return false;
        }
        static bool NormalFolder(string path){
            if(!Directory.Exists(path)||!UninstallCatalog.ValidLocal(path))return false;
            Platform.EnsureNormal(path);
            int count=0;
            var pending=new Stack<string>();pending.Push(path);
            while(pending.Count>0){
                string current=pending.Pop();
                if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return false;
                foreach(string s in Directory.EnumerateFileSystemEntries(current)){
                    if(++count>50000)return false;
                    var attrs=File.GetAttributes(s);
                    if((attrs&FileAttributes.ReparsePoint)!=0)return false;
                    if((attrs&FileAttributes.Directory)!=0)pending.Push(s);
                }
            }
            return true;
        }
        internal static bool IsXynapse(string name){
            return new[]{"Xynapse","Xynapse IDE","Xynapse IDE (User)","Xynapse IDE (System)"}.Contains(name,StringComparer.OrdinalIgnoreCase);
        }
        // Exact profile aliases for this editor. Do not infer profile ownership by
        // substring or enumerate projects. A shared profile always needs review.
        internal static string[] EditorProfiles(){
            return new[]{Path.Combine(Roots[0],"Xynapse"),Path.Combine(Roots[1],"Xynapse"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".xynapse")};
        }
        static readonly string[] Caches={"Cache","CachedData","Code Cache","GPUCache","DawnGraphiteCache","DawnWebGPUCache","GrShaderCache","ShaderCache","GPUPersistentCache"};
        // A before/after record is evidence for reporting only. Never pass it
        // to the recycler or to registry cleanup as permission to delete.
        internal static string[] Observe(InstalledApp app){
            var paths=new List<string>();
            try{
                string product=RemovalTraces.Product(app.Name);
                if(String.IsNullOrWhiteSpace(product)||product.Length<4||product!=Path.GetFileName(product)||
                    product.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return paths.ToArray();
                var profiles=IsXynapse(app.Name)?EditorProfiles():Roots.Take(2).Select(x=>Path.Combine(x,product)).ToArray();
                foreach(string root in profiles){
                    if(!Directory.Exists(root))continue;
                    Platform.EnsureNormal(root);
                    foreach(string cache in Caches){
                        string path=Path.Combine(root,cache);
                        if(Directory.Exists(path))paths.Add(path);
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            return paths.ToArray();
        }
        internal static string CacheChanges(InstalledApp app){
            if(app.CacheBefore==null)return "";
            var lines=new List<string>();
            foreach(var path in app.CacheBefore){
                try{File.GetAttributes(path);}
                catch(DirectoryNotFoundException){lines.Add(path);}
                catch(FileNotFoundException){lines.Add(path);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return lines.Count==0?"":L.S("После удаления исчезли папки кэша","Cache folders gone after uninstall","卸载后消失的缓存文件夹")+
                "\r\n"+String.Join("\r\n",lines)+"\r\n";
        }
        internal static string ProfileDetail(string path){
            try{
                var found=Caches.Where(c=>Directory.Exists(Path.Combine(path,c))).ToArray();
                return path+(found.Length==0?"":"\r\n    "+L.S("Кэш","Cache","缓存")+" · "+String.Join(", ",found));
            }catch(Exception){return path;}
        }
        internal static List<string> Candidates(InstalledApp app){
            var list=new List<string>();
            if(app.Store||app.History&&!RemovalReview.Recent().Any(e=>RemovalReview.Label(e)==app.Name))return list;
            string name=RemovalTraces.Product(app.Name);
            bool editor=IsXynapse(app.Name);
            bool known=editor||name=="PowerToys"||name=="Insta360 Studio"||name=="Everything";
            if(!known&&(app.History||String.IsNullOrWhiteSpace(app.Folder)||!UninstallCatalog.ValidLocal(app.Folder)))return list;
            try{
                var inventory=UninstallCatalog.Desktop(CancellationToken.None);
                if(inventory.Partial||inventory.Apps.Any(p=>p.Name.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0))return list;
                if(new Windows.Management.Deployment.PackageManager().FindPackagesForUser("").Any(p=>p.Id.Name.Replace(" ","").IndexOf(name.Replace(" ",""),StringComparison.OrdinalIgnoreCase)>=0))return list;
                if(known&&(Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),name))||
                   Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),name))))return list;
                if(editor){
                    if(Running("Xynapse",false)||inventory.Apps.Any(p=>IsXynapse(p.Name)))return list;
                    foreach(var path in EditorProfiles()){
                        if(!NormalFolder(path)||File.Exists(Path.Combine(path,"Xynapse.exe")))continue;
                        list.Add(path);
                    }
                    return list;
                }
                if(!known){
                    // Generic orphan: an exact, previously registered install root in a standard program directory.
                    if(UninstallCatalog.Present(app)||name.Length<5||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.Contains("..")||String.IsNullOrEmpty(app.Vendor))return list;
                    if(!String.Equals(Path.GetFileName(app.Folder),name,StringComparison.OrdinalIgnoreCase))return list;
                    if(Path.GetFileName(app.Vendor)==app.Vendor&&app.Vendor.Length>=3&&app.Vendor!="."&&app.Vendor!=".."&&
                        app.Vendor.IndexOfAny(Path.GetInvalidFileNameChars())==-1&&app.Vendor.IndexOf("Microsoft",StringComparison.OrdinalIgnoreCase)<0&&
                        !String.Equals(app.Vendor,name,StringComparison.OrdinalIgnoreCase)){
                        foreach(string root in Roots){
                            string profile=Path.Combine(root,app.Vendor,name);
                            if(NormalFolder(profile)&&!Directory.EnumerateFiles(profile,"*.exe",SearchOption.AllDirectories).Any())list.Add(profile);
                        }
                    }
                    // An exact registered product folder plus recognisable app
                    // cache and settings. No fuzzy matching, no other editions.
                    if(name.Length>=6&&!new[]{"Windows","Microsoft","Programs","Packages","Common Files","Documents","Downloads","Desktop","Application Data","Google","Temp","Cache","Mozilla","Adobe","NVIDIA","Microsoft Shared"}.Contains(name,StringComparer.OrdinalIgnoreCase)){
                        foreach(string root in Roots.Take(2)){
                            string profile=Path.Combine(root,name);
                            if(!Directory.Exists(profile)||list.Contains(profile)||
                               !Caches.Any(c=>Directory.Exists(Path.Combine(profile,c)))||
                               !(File.Exists(Path.Combine(profile,"Preferences"))||File.Exists(Path.Combine(profile,"settings.json")))||
                               !NormalFolder(profile)||Directory.EnumerateFiles(profile,"*.exe",SearchOption.AllDirectories).Any())continue;
                            if(!inventory.Apps.Any(p=>!String.IsNullOrEmpty(p.Folder)&&(p.Folder+"\\").StartsWith(profile+"\\",StringComparison.OrdinalIgnoreCase)))list.Add(profile);
                        }
                    }
                    string parent=Path.GetDirectoryName(app.Folder);
                    if(!new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                       Path.Combine(Roots[1],"Programs")}.Any(dir=>String.Equals(dir,parent,StringComparison.OrdinalIgnoreCase)))return list;
                    if(inventory.Apps.Any(p=>!String.IsNullOrEmpty(p.Folder)&&(p.Folder+"\\" ).StartsWith(app.Folder+"\\",StringComparison.OrdinalIgnoreCase)))return list;
                    if(!NormalFolder(app.Folder)||Directory.EnumerateFiles(app.Folder,"*.exe",SearchOption.AllDirectories).Any())return list;
                    list.Add(app.Folder);
                }
                if(name=="Insta360 Studio"&&!Running("Insta360 Studio",false)&&!Running("Insta360Studio",false)){
                    string companion=Path.Combine(Roots[0],"Meishe","Insta360 Studio");
                    if(NormalFolder(companion))list.Add(companion);
                    foreach(string root in Roots){
                        string path=Path.Combine(root,"Insta360","Insta360 Studio");
                        if(NormalFolder(path))list.Add(path);
                    }
                }
                if(name=="PowerToys"&&!Running("PowerToys",false)&&!Directory.Exists(Path.Combine(Roots[1],"PowerToys"))){
                    var path=Path.Combine(Roots[1],"Microsoft","PowerToys");
                    if(NormalFolder(path)&&File.Exists(Path.Combine(path,"settings.json")))list.Add(path);
                }
                if(name=="Everything"&&!Running("Everything",true)){
                    string path=Path.Combine(Roots[0],"Everything");
                    if(NormalFolder(path)&&Directory.GetFileSystemEntries(path).Length==1&&File.Exists(Path.Combine(path,"Everything.ico"))
                        &&File.Exists(EverythingDark.Icon)&&File.Exists(EverythingDark.Target))list.Add(path);
                }
            }catch(Exception){list.Clear();}
            return list;
        }
        internal static string Clean(InstalledApp app, string[] paths, IntPtr owner){
            if(paths==null||paths.Length==0)throw new OperationCanceledException();
            var allowed=Candidates(app);
            if(paths.Any(p=>!allowed.Contains(p))||paths.Distinct().Count()!=paths.Length)throw UninstallCatalog.Changed();
            var report=new List<string>();
            foreach(var path in paths){
                string detail=ProfileDetail(path);
                bool ok=false;
                try{
                    if(Candidates(app).Contains(path)&&NormalFolder(path))ok=RecycleFile.Folder(owner,path);
                }catch(Exception e){report.Add(e.GetBaseException().Message);}
                report.Add((ok?L.S("В корзине","Recycled","已移到回收站"):L.S("Не перемещено","Not moved","未移动"))+"   "+detail);
            }
            return String.Join("\r\n",report);
        }
    }
}

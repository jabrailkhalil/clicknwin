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
        internal static List<string> Candidates(InstalledApp app){
            var list=new List<string>();
            if(app.Store||app.History&&!RemovalReview.Recent().Any(e=>RemovalReview.Label(e)==app.Name))return list;
            string name=RemovalTraces.Product(app.Name);
            bool known=name=="PowerToys"||name=="Insta360 Studio"||name=="Everything";
            if(!known&&(app.History||String.IsNullOrWhiteSpace(app.Folder)||!UninstallCatalog.ValidLocal(app.Folder)))return list;
            try{
                var inventory=UninstallCatalog.Desktop(CancellationToken.None);
                if(inventory.Partial||inventory.Apps.Any(p=>p.Name.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0))return list;
                if(new Windows.Management.Deployment.PackageManager().FindPackagesForUser("").Any(p=>p.Id.Name.Replace(" ","").IndexOf(name.Replace(" ",""),StringComparison.OrdinalIgnoreCase)>=0))return list;
                if(known&&(Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),name))||
                   Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),name))))return list;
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
                bool ok=false;
                try{
                    if(Candidates(app).Contains(path)&&NormalFolder(path))ok=RecycleFile.Folder(owner,path);
                }catch(Exception e){report.Add(e.GetBaseException().Message);}
                report.Add((ok?L.S("В корзине","Recycled","已移到回收站"):L.S("Не перемещено","Not moved","未移动"))+"   "+path);
            }
            return String.Join("\r\n",report);
        }
    }
}

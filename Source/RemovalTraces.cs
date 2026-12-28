using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Clicknwin {
    // Cleanup is tied to a confirmed removal. No substring
    // searches, whole publisher branches, Classes/Installer or system hives.
    internal sealed class RemovalTrace {
        internal readonly bool Machine;
        internal readonly string Path;
        internal readonly StartupRow Startup;
        string Display {get{return Path+(Startup==null?"":@"\["+Startup.Entry+"]");}}
        internal string Location {get{return (Machine?"HKEY_LOCAL_MACHINE":"HKEY_CURRENT_USER")+"\\"+Display;}}
        internal string ShortPath {get{return (Machine?"HKLM":"HKCU")+"\\"+Display;}}
        internal RemovalTrace(bool machine,string path,StartupRow startup=null){Machine=machine;Path=path;Startup=startup;}
    }
    internal static partial class RemovalTraces {
        internal static string BackupRoot{get{return Path.Combine(Platform.UserStore,"Registry backups");}}
        static string Fold(string name){return Regex.Replace(name??"",@"[^\p{L}\d]","").ToLowerInvariant();}
        internal static string Product(string name){
            // Strip installer suffixes in separate passes. Keep editions, years and product numbers.
            string raw=(name??"").Trim();
            if(raw.Length>250)return "";
            for(int i=0;i<3;i++){
                string next=Regex.Replace(raw,@"(?i)(?:\s+\((?:(?:x64|x86)(?: [a-z]{2}(?:-[a-z]{2})?)?|32-bit|64-bit)\)|,?\s+(?:(?:версия|version|release|版本)\s*)?v?\d+(?:\.\d+){1,5})$","").Trim();
                if(next==raw)break;
                raw=next;
            }
            if(Regex.IsMatch(raw,@"^(?:Microsoft )?PowerToys(?: \(Preview\))?(?: (?:x64|x86|arm64))?$",RegexOptions.IgnoreCase))return "PowerToys";
            return raw;
        }
        static readonly string[] SystemRoots={"software","microsoft","windows","windowsnt","microsoftwindows","windowsupdate","windowsntcurrentversion","currentversion",
            "system","policies","classes","users","drivers","programs","common","install","installer","uninstall","wow6432node","clients","startup","services",
            "packages","registeredapplications","appdata","controlpanel","settings"};
        static readonly string[] Reserved=SystemRoots.Concat(new[]{"mozilla","google","apple","adobe","intel","amd","nvidia","valve","logitech","oracle"}).ToArray();
        static bool Segment(string v){
            return !String.IsNullOrWhiteSpace(v)&&v.Length<=120&&v.Trim()==v&&v!="."&&v!=".."&&v.IndexOfAny(new[]{'\\','/','"',']','[',':','*','?'})<0&&!v.Any(Char.IsControl);
        }
        static bool Same(string x,string y){return String.Equals(x,y,StringComparison.OrdinalIgnoreCase);}
        static bool Within(string file,string directory){
            return Same(file,directory)||file.StartsWith(directory+"\\",StringComparison.OrdinalIgnoreCase);
        }
        static readonly HashSet<string> OwnerPaths=new HashSet<string>(new[]{
            "Path","Directory","InstallDir","InstallLocation","InstallPath","ApplicationPath","ExePath","AppPath","Executable","ExecutablePath"
        },StringComparer.OrdinalIgnoreCase);
        // A recursive delete must not take another copy's settings with it.
        // Children can veto a candidate, but cannot establish ownership of
        // their parent without a verified before/after installation record.
        static bool CheckOwner(RegistryKey key,string folder,string product,bool captured,int depth,ref int count,ref bool linked){
            if(key==null||depth>32||++count>1500||key.ValueCount>2000)return false;
            foreach(string name in key.GetValueNames()){
                if(Same(name,"ProductName")||Same(name,"DisplayName")){
                    if(Fold(Product(key.GetValue(name) as string))!=product)return false;
                    continue;
                }
                if(name.Length!=0&&!OwnerPaths.Contains(name))continue;
                string raw=key.GetValue(name) as string;
                if(String.IsNullOrWhiteSpace(raw)){if(name.Length==0)continue;return false;}
                string file=raw.Trim().Trim('"').TrimEnd('\\');
                if(name.Length==0&&!Path.IsPathRooted(file))continue;
                if(!UninstallCatalog.ValidLocal(file)||!Within(file,folder))return false;
                Platform.EnsureNormal(file);
                if(depth==0||captured)linked=true;
            }
            foreach(string child in key.GetSubKeyNames()){
                if(!Segment(child))return false;
                using(var part=key.OpenSubKey(child))
                    if(!CheckOwner(part,folder,product,captured,depth+1,ref count,ref linked))return false;
            }
            return true;
        }
        static bool OwnedSettings(RegistryKey key,InstalledApp app,bool captured){
            try{
                int count=0;bool linked=false;
                return CheckOwner(key,app.Folder,Fold(Product(app.Name)),captured,0,ref count,ref linked)&&linked;
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            catch(ArgumentException){}catch(NotSupportedException){}
            return false;
        }
        static bool OwnFolder(InstalledApp app,IEnumerable<InstalledApp> others){
            try{
                if(!UninstallCatalog.ValidLocal(app.Folder)||app.Folder.Split('\\').Length<3)return false;
                string dir=Fold(Path.GetFileName(app.Folder)),product=Fold(Product(app.Name));
                if(dir.Length<4||Fold(Product(Path.GetFileName(app.Folder)))!=product||Reserved.Contains(dir)||Within(app.Folder,Platform.Win))return false;
                return !others.Any(a=>a.Key!=app.Key&&!String.IsNullOrEmpty(a.Folder)&&
                    (Within(app.Folder,a.Folder)||Within(a.Folder,app.Folder)));
            }catch(Exception){return false;}
        }
        static bool Eligible(InstalledApp app,IEnumerable<InstalledApp> others){
            string product=Product(app.Name),slug=Fold(product);
            if(!Segment(product)||slug.Length<4||Reserved.Contains(slug))return false;
            // Do not remove settings of another edition, per-machine installation, or sibling version.
            foreach(var other in others){
                if(other.Key==app.Key)continue;
                string sibling=Fold(Product(other.Name));
                if(sibling==slug||Fold(other.Vendor)==slug)return false;
                if(!sibling.StartsWith(slug,StringComparison.Ordinal)&&
                   !(sibling.Length>=4&&slug.StartsWith(sibling,StringComparison.Ordinal)))continue;
                // A shared prefix is common ("Antigravity" and "Antigravity Manager").
                // Require independent folders before considering these distinct.
                try{
                    if(!UninstallCatalog.ValidLocal(app.Folder)||!UninstallCatalog.ValidLocal(other.Folder)||
                        Within(app.Folder,other.Folder)||Within(other.Folder,app.Folder))return false;
                }catch(Exception){return false;}
            }
            return true;
        }
        // A past display name alone cannot authorize arbitrary registry paths.
        // Match a known per-user settings leaf, only while empty and with no other install.
        internal static InstalledApp Historical(string name){
            return new InstalledApp{Name=name,History=true,Id="history",Vendor="",Folder="",Icon="",Command=""};
        }
        internal static void InferInstallFolder(InstalledApp app){
            if(app.Store||app.WebApp||!String.IsNullOrEmpty(app.Folder))return;
            try{
                int resource;string exe=UninstallIcons.Parse(app.Icon,out resource);
                if(String.IsNullOrWhiteSpace(exe)||!exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(exe)){
                    var plan=UninstallCatalog.Plan(app);
                    if(app.Msi||plan==null)return;
                    exe=plan.FileName;
                }
                string dir=Path.GetDirectoryName(exe);
                if(Fold(Path.GetFileName(dir))!=Fold(Product(app.Name))||dir.Split('\\').Length<3||Within(dir,Platform.Win))return;
                Platform.EnsureNormal(exe);
                app.Folder=dir;
            }catch(Exception){}
        }
        static void ProfileKeys(InstalledApp app,List<RemovalTrace> list){
            if(Product(app.Name)!="PowerToys")return;
            if(app.History&&!RemovalReview.Recent().Any(e=>RemovalReview.Label(e)==app.Name))return;
            if(!app.History&&!Fold(app.Vendor).StartsWith("microsoft"))return;
            if(Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerToys"))||
                Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PowerToys")))return;
            foreach(var p in System.Diagnostics.Process.GetProcessesByName("PowerToys")){p.Dispose();return;}
            try{
                if(new Windows.Management.Deployment.PackageManager().FindPackagesForUser("").Any(p=>p.Id.Name.IndexOf("PowerToys",StringComparison.OrdinalIgnoreCase)>=0))return;
                const string path=@"SOFTWARE\Microsoft\PowerToys";
                foreach(bool machine in new[]{true,false})foreach(bool wow in new[]{true,false}){
                    using(var root=UninstallCatalog.Hive(machine,wow))
                    using(var group=root.OpenSubKey(UninstallCatalog.Branch)){
                        if(group!=null)foreach(string n in group.GetSubKeyNames())using(var key=group.OpenSubKey(n))
                            if(key!=null&&Convert.ToString(key.GetValue("DisplayName")).IndexOf("PowerToys",StringComparison.OrdinalIgnoreCase)>=0)return;
                    }
                }
                using(var root=UninstallCatalog.Hive(false,false))using(var key=root.OpenSubKey(path)){
                    if(key!=null&&key.ValueCount==0&&key.SubKeyCount==0)list.Add(new RemovalTrace(false,path));
                }
            }catch(Exception){return;}
        }
        static string[] Owners(RegistryKey root,string branch){
            using(var parent=root.OpenSubKey(branch.TrimEnd('\\')))return parent==null?new string[0]:parent.GetSubKeyNames();
        }
        static bool VerifiedApplication(RegistryKey key,string folder,string file){
            if(key==null||key.GetSubKeyNames().Any(n=>!Same(n,"shell")))return false;
            using(var shell=key.OpenSubKey("shell")){
                if(shell==null||shell.SubKeyCount!=1)return false;
                using(var open=shell.OpenSubKey("open")){
                    if(open==null||open.SubKeyCount!=1)return false;
                    using(var command=open.OpenSubKey("command")){
                        if(command==null||command.SubKeyCount!=0||command.ValueCount!=1)return false;
                        string target=Path.Combine(folder,file);
                        var raw=(command.GetValue("") as string??"").Trim();
                        return !File.Exists(target)&&(Same(raw,Platform.Quote(target))||raw.StartsWith(Platform.Quote(target)+" ",StringComparison.OrdinalIgnoreCase));
                    }
                }
            }
        }
        internal static List<RemovalTrace> Scan(InstalledApp app){
            var list=new List<RemovalTrace>();
            if(app.Store||app.WebApp||(!app.History&&UninstallCatalog.Present(app)))return list;
            if(app.History&&Product(app.Name)!="PowerToys")return list;
            var inventory=UninstallCatalog.Desktop(CancellationToken.None);
            if(inventory.Partial||!Eligible(app,inventory.Apps))return list;
            ProfileKeys(app,list);
            if(app.History)return list;
            bool folder=OwnFolder(app,inventory.Apps);
            var product=Product(app.Name);
            string vendor=app.Vendor;
            bool vendorValid=Segment(vendor)&&Fold(vendor).Length>=3&&!SystemRoots.Contains(Fold(vendor));
            foreach(bool machine in new[]{false,true}){
                if(machine&&!app.Machine)continue;
                using(var root=UninstallCatalog.Hive(machine,false)){
                    foreach(string branch in machine?new[]{@"SOFTWARE\",@"SOFTWARE\WOW6432Node\"}:new[]{@"SOFTWARE\"}){
                        var paths=new List<string>();
                        if(vendorValid)paths.Add(branch+vendor+"\\"+product);
                        if(folder&&Fold(app.Vendor)!=Fold(product))paths.Add(branch+product);
                        // Some installers give the legal company name but use a brand in Software.
                        // Inspect exact product children only; require an explicit product/path match.
                        if(folder||vendorValid)foreach(string owner in Owners(root,branch).Where(n=>branch=="SOFTWARE\\"&&!SystemRoots.Contains(Fold(n))&&Segment(n)&&
                            (Fold(n).Length>=4&&(Fold(vendor).StartsWith(Fold(n),StringComparison.Ordinal)||Fold(product).StartsWith(Fold(n),StringComparison.Ordinal))))){
                            if(!Same(owner,vendor)&&!Same(owner,product))paths.Add(branch+owner+"\\"+product);
                        }
                        foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
                            try{using(var key=root.OpenSubKey(path)){
                                if(key==null)continue;
                                if(key.SubKeyCount>150||key.ValueCount>1000)continue;
                                bool named=vendorValid&&Same(path,branch+vendor+"\\"+product);
                                bool empty=named&&key.SubKeyCount==0&&key.ValueCount==0;
                                if(!empty&&(!folder||!OwnedSettings(key,app,false)))continue;
                                list.Add(new RemovalTrace(machine,path));
                            }}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
                        }
                        if(!folder||app.Bindings!=null)continue;
                        if(branch==@"SOFTWARE\"){
                            string path=branch+@"Classes\Applications\"+product+".exe";
                            try{using(var key=root.OpenSubKey(path)){
                                if(VerifiedApplication(key,app.Folder,product+".exe"))list.Add(new RemovalTrace(machine,path));
                            }}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
                        }
                        string apps=branch+@"Microsoft\Windows\CurrentVersion\App Paths";
                        using(var parent=root.OpenSubKey(apps)){
                            if(parent==null)continue;
                            foreach(var leaf in parent.GetSubKeyNames()){
                                if(!Segment(leaf)||!leaf.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||
                                   Fold(Path.GetFileNameWithoutExtension(leaf))!=Fold(product))continue;
                                try{using(var key=parent.OpenSubKey(leaf)){
                                    if(key==null||key.SubKeyCount!=0)continue;
                                    string target=(key.GetValue("") as string??"").Trim('"');
                                    if(Same(target,app.Folder+"\\"+leaf)&&!File.Exists(target))list.Add(new RemovalTrace(machine,apps+"\\"+leaf));
                                }}catch(UnauthorizedAccessException){}
                            }
                        }
                    }
                }
            }
            if(folder){
                ResidualBindings(app,list);ResidualRun(app,list);ResidualProfiles(app,list);
                if(app.Profiles!=null&&app.Profiles.Count>0){
                    // Preserve exact journal-backed profiles (including a nested
                    // executable path) only after the same conflict checks.
                    var captured=new HashSet<string>(app.Profiles.Select(p=>p.Trace.Location),StringComparer.OrdinalIgnoreCase);
                    list.RemoveAll(trace=>{
                        if(!captured.Contains(trace.Location))return false;
                        try{
                            using(var root=UninstallCatalog.Hive(trace.Machine,false))
                            using(var key=root.OpenSubKey(trace.Path))return !OwnedSettings(key,app,true);
                        }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
                        return true;
                    });
                }
            }
            return list;
        }
        // Scan rechecks the registration, path, executable disappearance and
        // pre-uninstall evidence. Uncaptured matches remain manual only.
        internal static RemovalTrace[] Automatic(InstalledApp app,List<RemovalTrace> matches){
            var before=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(app.Bindings!=null)foreach(var b in app.Bindings)before.Add(b.Trace.Location);
            if(app.Profiles!=null)foreach(var profile in app.Profiles)before.Add(profile.Trace.Location);
            if(app.RunBefore!=null)foreach(var row in app.RunBefore)
                before.Add(new RemovalTrace(false,PersonalRunPath,row).Location);
            return matches.Where(t=>(!t.Machine||Platform.Admin)&&before.Contains(t.Location)).ToArray();
        }
        static void ValidateTree(RegistryKey key,int depth,ref int count){
            if(key==null||depth>32||++count>1500||key.ValueCount>2000)throw UninstallCatalog.Changed();
            foreach(string child in key.GetSubKeyNames()){
                if(!Segment(child))throw UninstallCatalog.Changed();
                using(var nested=key.OpenSubKey(child))ValidateTree(nested,depth+1,ref count);
            }
        }
        static byte[] Export(RemovalTrace trace,string file){
            Platform.EnsureNormal(file);
            if(trace.Startup!=null)return SaveRun(trace,file);
            using(var h=UninstallCatalog.Hive(trace.Machine,false))
            using(var k=h.OpenSubKey(trace.Path)){int count=0;ValidateTree(k,0,ref count);}
            Platform.Command("reg.exe","export "+Platform.Quote(trace.ShortPath)+" "+Platform.Quote(file)).Checked();
            var info=new FileInfo(file);
            if(!info.Exists||info.Length>16777216)throw UninstallCatalog.Changed();
            byte[] data=File.ReadAllBytes(file);
            string contents=Encoding.Unicode.GetString(data);
            if(data.Length<100||data[0]!=255||data[1]!=254||contents.IndexOf("["+trace.Location+"]",StringComparison.OrdinalIgnoreCase)<0)
                throw UninstallCatalog.Changed();
            return data;
        }
        internal static string Clean(InstalledApp app,RemovalTrace[] selected){
            if(selected==null||selected.Length==0)throw new OperationCanceledException();
            var allowed=Scan(app);
            if(selected.Any(s=>!allowed.Any(t=>t.Location==s.Location))||
               selected.Select(s=>s.Location).Distinct().Count()!=selected.Length)throw UninstallCatalog.Changed();
            // Work only with canonical paths reconstructed from a fresh scan.
            selected=selected.Select(s=>allowed.Single(t=>t.Location==s.Location)).ToArray();
            string folder=Path.Combine(BackupRoot,DateTime.Now.ToString("yyyy-MM-dd_HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Platform.EnsureNormal(folder);Directory.CreateDirectory(folder);
            var backups=new List<byte[]>();
            for(int i=0;i<selected.Length;i++){
                var trace=selected[i];
                if(trace.Startup==null){
                    using(var h=UninstallCatalog.Hive(trace.Machine,false))
                    using(var k=h.OpenSubKey(trace.Path,true))if(k==null)throw UninstallCatalog.Changed();
                }
                backups.Add(Export(trace,Path.Combine(folder,(i+1).ToString("00")+".reg")));
            }
            string confirm=Path.Combine(folder,"check.tmp");
            try{
                for(int i=0;i<selected.Length;i++){
                    var t=selected[i];
                    if(!Scan(app).Any(r=>r.Location==t.Location)||!Export(t,confirm).SequenceEqual(backups[i]))throw UninstallCatalog.Changed();
                    File.Delete(confirm);
                    if(t.Startup!=null){DeleteRun(t,backups[i]);continue;}
                    using(var h=UninstallCatalog.Hive(t.Machine,false)){
                        // Only the exact validated child. Never trim empty parent keys.
                        if(app.History||Same(t.Path,@"SOFTWARE\Microsoft\PowerToys")){
                            using(var k=h.OpenSubKey(t.Path))if(k==null||k.ValueCount>0||k.SubKeyCount>0)throw UninstallCatalog.Changed();
                            h.DeleteSubKey(t.Path,true);
                        }else h.DeleteSubKeyTree(t.Path,true);
                        using(var check=h.OpenSubKey(t.Path))if(check!=null)throw UninstallCatalog.Changed();
                    }
                }
            }finally{if(File.Exists(confirm))File.Delete(confirm);}
            return folder;
        }
    }
}

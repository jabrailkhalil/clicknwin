using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace Clicknwin {
    // Portable settings are symbolic IDs. There is deliberately no command, URL, path or registry input.
    [DataContract]internal sealed class Transfer {
        [DataMember(Name="clicknwin",Order=0)]public int Version=3;
        [DataMember(Name="choices",Order=1)]public string[] Choices;
        internal static readonly string[] Tweaks=SetupSet.Allowed.Concat(new[]{
            "classic-menu","menu-sizes","endtask","taskbar-small","taskbar-separate","taskbar-left","hide-widgets","hide-search",
            "start-suggestions","hide-recommended","web-search","ad-id","diagnostics-basic","hide-onedrive",
            "copilot-legacy","audio-ducking","sticky-hotkey","finish-setup","recent-folders","hide-gallery","hide-network",
            "shadow","resume-off","hide-home","icons-only","menu-locked","menu-dupes"
        }).Distinct().ToArray();
        internal static readonly string[] Modules={"index","wheel","music","login","glass"};
        internal static string Title{get{return L.S("Перенос на другой ПК","Transfer to another PC","迁移到另一台电脑");}}
        internal static string Rollback{get{return Path.Combine(Platform.UserStore,"Profiles","before.json");}}
        internal static string[] Check(string[] values){
            if(values==null||values.Length==0||values.Length>1000)throw Invalid();
            var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string item in values){
                if(String.IsNullOrEmpty(item)||item.Length>190)throw Invalid();
                var tokens=item.Split(':');
                if(tokens.Length!=2||String.IsNullOrEmpty(tokens[1]))throw Invalid();
                string id=tokens[1],kind=tokens[0],slot=id;
                switch(kind){
                    case "on":case "off":
                        if(!Tweaks.Contains(id)&&!Modules.Contains(id)&&!TrayApp.All.Any(a=>a.Id==id))throw Invalid();
                        slot="value:"+id;break;
                    case "key":if(!new[]{"0","1","2","3","4"}.Contains(id))throw Invalid();slot=kind;break;
                    case "color":if(!new[]{"0","1","2","3","4","5","6","7","8","9","10","11","12","13"}.Contains(id))throw Invalid();slot=kind;break;
                    case "app":if(!ProgramProfiles.CatalogApps().Any(a=>a.Id==id&&a.Id!="find")&&id!=PackageShelf.Ide&&id!=PackageShelf.Light)throw Invalid();slot=item;break;
                    case "msstore":
                        if(!Packages.ValidPackageId(item)||!PackageShelf.All.Any(p=>p.Id==item))throw Invalid();
                        slot=item;break;
                    case "package":if(!Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9_+\-]*(?:\.[A-Za-z0-9_+\-]+)+\z"))throw Invalid();slot=item;break;
                    case "remove":if(!WindowsTools.Builtins.Keys.Contains(id,StringComparer.Ordinal))throw Invalid();slot=item;break;
                    default:throw Invalid();
                }
                if(!unique.Add(slot))throw Invalid();
            }
            return values;
        }
        static Exception Invalid(){return new InvalidDataException(L.S("Профиль содержит неизвестные, пустые или повторяющиеся пункты.","Profile has unknown, missing or duplicate choices.","配置文件包含未知、缺失或重复项。"));}
        internal static string[] Load(string path){
            using(var f=File.OpenRead(path)){
                if(f.Length>262144)throw Invalid();
                var values=(Transfer)new DataContractJsonSerializer(typeof(Transfer)).ReadObject(f);
                if(values==null||values.Version!=3)throw Invalid();
                return Check(values.Choices);
            }
        }
        internal static void Save(string path,string[] entries){
            if(!String.Equals(Path.GetExtension(path),".json",StringComparison.OrdinalIgnoreCase))throw Invalid();
            var result=new Transfer{Choices=Check(entries)};
            using(var stream=new MemoryStream()){
                new DataContractJsonSerializer(typeof(Transfer)).WriteObject(stream,result);
                Platform.EnsureNormal(path);Platform.AtomicWrite(path,stream.ToArray());
            }
            if(!Load(path).SequenceEqual(entries))throw Invalid();
        }
        internal static bool Compatible(string token){
            if(!token.StartsWith("on:")&&!token.StartsWith("off:"))return true;
            string id=token.Substring(token.IndexOf(':')+1);
            return !Tweaks.Contains(id)||Catalog.All.Any(f=>f.Id==id&&f.Available);
        }
        internal static string State(string id,bool enabled){return (enabled?"on:":"off:")+id;}
        internal sealed class Snapshot {
            internal readonly Dictionary<string,string> Values=new Dictionary<string,string>();
            internal readonly List<string> Notes=new List<string>();
            internal readonly List<string> Options=new List<string>();
            internal readonly HashSet<string> Installed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal string[] Removable=new string[0];
            internal TrayInfo[] Programs=new TrayInfo[0];
            internal void ReadSettings(){
                foreach(string id in Tweaks){
                    var f=Catalog.All.Single(a=>a.Id==id);
                    if(!f.Available)continue;
                    try{Values[id]=State(id,f.Read());}catch(Exception){Notes.Add(f.Title);}
                }
                try{
                    int color=SelectionColors.Current();if(color>=0)Values["color"]="color:"+color;
                    Values["key"]="key:"+Shell.SavedShortcut();
                    var ids=ServiceLogin.Read();
                    // Profiles describe the effect. Each computer chooses its own taskbar renderer.
                    foreach(var id in Modules)Values[id]=State(id,id=="login"?ServiceLogin.Enabled:
                        id=="glass"?ids.Contains("glass")||ids.Contains("soft"):ids.Contains(id));
                }catch(Exception e){Notes.Add(e.Message);}
            }
            internal void Read(){ReadProfile(null);}
            internal void ReadProfile(string[] requested){
                ReadSettings();
                bool export=requested==null;
                if(!export&&requested.Any(x=>x.StartsWith("msstore:",StringComparison.Ordinal)))try{
                    var inventoryApps=PackageShelf.Installed(System.Threading.CancellationToken.None);
                    foreach(var item in requested.Where(x=>x.StartsWith("msstore:",StringComparison.Ordinal)))
                        if(inventoryApps.ContainsKey(item))Installed.Add(item);
                }catch(Exception){Notes.Add("Microsoft Store");}
                bool packages=export||requested.Any(x=>x.StartsWith("package:",StringComparison.Ordinal));
                var inventory=packages?System.Threading.Tasks.Task.Run(()=>Packages.ManagedApps()):null;
                if(packages||requested.Any(x=>x.StartsWith("app:",StringComparison.Ordinal)||TrayApp.All.Any(a=>a.Id==x.Split(':')[1])))try{
                    Programs=DirectInstall.ReadPrograms();
                    foreach(var p in Programs){
                        if(p.Installed&&p.App.Id!="find"&&!p.Builtin)Installed.Add("app:"+p.App.Id);
                        if(TrayApp.All.Contains(p.App)&&p.Installed&&!TrayStartup.External(p))Values[p.App.Id]=State(p.App.Id,p.Automatic);
                    }
                    if(PackageShelf.FindIde()!=null)Installed.Add("app:"+PackageShelf.Ide);
                    if(PackageShelf.FindLight()!=null)Installed.Add("app:"+PackageShelf.Light);
                }catch(Exception e){Notes.Add(e.Message);}
                try{
                    if(inventory!=null)foreach(var id in inventory.GetAwaiter().GetResult()){
                        try{Check(new[]{"package:"+id});}catch(InvalidDataException){Notes.Add(id);continue;}
                        if(Programs.Any(p=>p.Installed&&String.Equals(new InstallPlan(p.App,true).Package,id,StringComparison.OrdinalIgnoreCase)))continue;
                        Installed.Add("package:"+id);
                    }
                }catch(Exception){Notes.Add("WinGet");}
                if(!export&&requested.Any(x=>x.StartsWith("remove:",StringComparison.Ordinal)))try{Removable=WindowsTools.PackagesForUser();}catch(Exception){Notes.Add("AppX");}
                Options.AddRange(Values.Values);
                Options.AddRange(Installed.OrderBy(x=>x));
                Options.AddRange(WindowsTools.Builtins.Keys.Select(id=>"remove:"+id));
            }
        }
    }
}

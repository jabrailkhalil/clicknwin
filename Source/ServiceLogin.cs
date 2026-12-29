using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Clicknwin {
    // One visible link. Only fixed component IDs are persisted, never commands or arbitrary paths.
    internal static class ServiceLogin {
        internal static string Folder{get{return TrayStartup.Folder;}}
        internal static string Link{get{return Brand.StartupLink(Folder,".lnk");}}
        static string Settings{get{return Path.Combine(Platform.UserStore,"background-services.txt");}}
        static LoginComponent Main{get{return new LoginComponent(Link,Shell.TrayCommand,Brand.DisplayName);}}
        internal static bool Approved(string path){
            using(var key=StartupList.User.OpenSubKey(Platform.Explorer+@"\StartupApproved\StartupFolder")){
                var value=key==null?null:key.GetValue(Path.GetFileName(path)) as byte[];
                return value==null||value.Length==0||(value[0]&1)==0;
            }
        }
        internal static bool Enabled {get{return Main.Login();}}
        internal static bool OptedOut {get{return File.Exists(Settings)&&!Enabled;}}
        internal static void RemoveOwnLogin(){
            // A portable copy can own the same display name. Require exact target and arguments.
            string link=Link;
            if(Main.Linked(link,true))File.Delete(link);
        }
        internal static void UpgradeLogin(){
            // StartupApproved is keyed by filename. Keep that key for a disabled link.
            // Never enable a missing entry or adopt another installation's shortcut.
            lock(gate){
                Legacy(true);
                string path=Link;
                var previous=new LoginComponent(path,Shell.TrayCommand,Brand.DisplayName);
                if(!previous.CanReplace(path))return;
                if(!previous.Linked(path,true))previous.SetLink(path,true);
                string next=Path.Combine(Folder,Brand.DisplayName+".lnk");
                if(!String.Equals(path,next,StringComparison.OrdinalIgnoreCase)&&!File.Exists(next)&&
                   Approved(path)&&Approved(next)&&previous.Linked(path,true))File.Move(path,next);
            }
        }
        internal static bool InitializeDefaults(){
            // Fresh MSI install or first foreground launch. Don't restore deleted links, take over another install,
            // or override a decision in Windows Startup or a previous version.
            if(File.Exists(Settings)||File.Exists(Link)||Brand.Names.Any(name=>!Approved(Path.Combine(Folder,name+".lnk")))||Pending().Length!=0||
               File.Exists(Path.Combine(Platform.UserStore,"keep-in-tray.txt")))return false;
            Configure(true);return true;
        }
        internal static string Consequences(bool closing){
            var selected=Read().Concat(Pending()).Distinct().ToList();
            var effects=new List<string>();
            if(closing?TaskbarEngine.Active:selected.Contains("glass")||selected.Contains("soft"))
                effects.Add(L.S("Оформление панели задач","Taskbar appearance","任务栏外观"));
            if(closing?MusicHost.Active:selected.Contains("music"))
                effects.Add(L.S("Плеер на панели","Playback controls","播放控件"));
            if(selected.Contains("wheel"))effects.Add(L.S("Громкость колёсиком","Scroll for volume","滚轮音量"));
            if(Shell.SavedShortcut()!=0)effects.Add(L.S("Сочетание для поиска","Search shortcut","搜索快捷键"));
            if(selected.Contains("index"))effects.Add(IndexTitle);
            if(StartSearch.Enabled)effects.Add(StartSearch.Title);
            if(!closing)foreach(var app in TrayApp.All)if(selected.Contains(app.Id))effects.Add(app.Name);
            effects.Add(L.S("Меню cliknwin в трее","cliknwin tray menu","cliknwin 托盘菜单"));
            string detail=closing?L.S("При закрытии окна остановятся","Closing the window will stop","关闭窗口将停止以下功能"):
                L.S("При следующем входе в Windows не запустятся","The following will not start at the next sign-in","下次登录时以下项目将不会自动启动");
            return detail+"\r\n\r\n• "+String.Join("\r\n• ",effects)+"\r\n\r\n"+L.S("Остальные настройки Windows сохранятся.","Other Windows settings will be kept.","其他 Windows 设置不会更改。");
        }
        internal static string IndexTitle{get{return L.S("Обновлять поиск в фоне","Keep search up to date in the background","在后台更新搜索索引");}}
        static bool Valid(string id){
            return id=="wheel"||id=="index"||id=="music"||id=="glass"||id=="soft"||TrayApp.All.Any(a=>a.Id==id);
        }
        internal static HashSet<string> Read(){
            var ids=new HashSet<string>();
            if(!File.Exists(Settings))return ids;
            Platform.EnsureNormal(Settings);
            if(new FileInfo(Settings).Length>2048)throw new InvalidDataException(Settings);
            foreach(string id in File.ReadAllLines(Settings)){
                if(!Valid(id))throw new InvalidDataException(Settings);
                ids.Add(id);
            }
            if(ids.Contains("glass")&&ids.Contains("soft"))throw new InvalidDataException(Settings);
            return ids;
        }
        internal static bool Has(string id){return Read().Contains(id);}
        static Dictionary<string,string> Legacy(bool repair=false){
            var links=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            Action<string,string,string> read=(name,command,id)=>{
                var path=Path.Combine(Folder,name+".lnk");
                if(!File.Exists(path))return;
                var existing=new LoginComponent(path,command,Brand.DisplayName);
                if(!existing.CanReplace(path))return;
                if(repair&&!existing.Linked(path,true))existing.SetLink(path,true);
                if(Approved(path))links[path]=id;
            };
            foreach(string prefix in Brand.Names){
                read(prefix+" Music","--music-bar","music");
                read(prefix+" Taskbar",TaskbarEngine.Command,"soft");
                read(prefix+" Taskbar",TaskbarEngine.GlassCommand,"glass");
                read(prefix+" Tray",Shell.TrayCommand,"tray");
            }
            foreach(var app in TrayApp.All)read("clicknwin-"+app.Id,"--tray-open "+app.Id,app.Id);
            return links;
        }
        internal static string[] Pending(){return Legacy().Values.Distinct().OrderBy(x=>x).ToArray();}
        internal static string Describe(IEnumerable<string> services){
            return String.Join(" · ",services.Select(id=>id=="wheel"?L.S("Громкость","Volume","音量"):id=="index"?L.T("Поиск файлов"):id=="music"?L.S("Плеер","Player","播放器"):
                id=="soft"||id=="glass"?L.S("Панель задач","Taskbar","任务栏"):id=="tray"?Brand.DisplayName:TrayApp.ById(id).Name));
        }
        static readonly object gate=new object();
        internal static void Change(string id,bool on){
            if(!Valid(id))throw new ArgumentException();
            Save(id,on,null);
        }
        internal static void Configure(bool login){Save(null,false,login);}
        static void Save(string id,bool on,bool? login){
            lock(gate)using(var mutex=new Mutex(false,@"Local\ClicknWin.Login."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value)){
                try{if(!mutex.WaitOne(5000))throw new IOException(Brand.DisplayName);}
                catch(AbandonedMutexException){}
                try{
                    var old=Legacy();
                    var ids=Read();
                    foreach(var item in old.Values)if(item!="tray")ids.Add(item);
                    if(ids.Contains("glass"))ids.Remove("soft");
                    if(id!=null){
                        if(id=="glass"||id=="soft"){ids.Remove("glass");ids.Remove("soft");}
                        if(on)ids.Add(id);else ids.Remove(id);
                    }
                    string link=Link;
                    var main=new LoginComponent(link,Shell.TrayCommand,Brand.DisplayName);
                    bool wanted=login??(main.Login()||old.Count>0||on&&!File.Exists(Settings));
                    if(File.Exists(link)&&!main.CanReplace(link))throw new IOException(L.T("Ярлык с таким именем уже занят. Измените его имя в автозагрузке."));
                    if(wanted&&!Approved(link))throw new IOException(L.S("Разрешите cliknwin в автозагрузке Windows.","Enable cliknwin in Windows Startup.","请在 Windows 启动项中允许 cliknwin。"));
                    var paths=old.Keys.Concat(new[]{Settings,link}).ToList();
                    var snapshots=new Dictionary<string,byte[]>();
                    foreach(string path in paths){
                        Platform.EnsureNormal(path);
                        if(File.Exists(path)&&new FileInfo(path).Length>1048576)throw new InvalidDataException(path);
                        snapshots[path]=File.Exists(path)?File.ReadAllBytes(path):null;
                    }
                    var touched=new List<string>();
                    try{
                        touched.Add(Settings);
                        Platform.AtomicWrite(Settings,Encoding.UTF8.GetBytes(String.Join("\r\n",ids.OrderBy(x=>x))));
                        if(!Read().SetEquals(ids))throw new IOException(Settings);
                        touched.Add(link);main.SetLink(link,wanted);
                        if(main.Login()!=wanted)throw new IOException(link);
                        foreach(var p in old.Keys){
                            if(!File.ReadAllBytes(p).SequenceEqual(snapshots[p])||!Approved(p))throw new IOException(p);
                            File.Delete(p);touched.Add(p);
                        }
                    }catch{
                        foreach(string p in touched.AsEnumerable().Reverse()){
                            if(snapshots[p]!=null)Platform.AtomicWrite(p,snapshots[p]);
                            else if(p==link)main.SetLink(link,false);
                            else if(p==Settings&&File.Exists(p))File.Delete(p);
                        }
                        throw;
                    }
                }finally{mutex.ReleaseMutex();}
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class StartupRow {
        internal string Name,Source,Path,Group,Entry,Identity,TrayId,Family,Reason,IconPath,DisplayPath,TaskProfile,ShortcutArguments;
        internal System.Windows.Media.Imaging.BitmapSource PackageImage;
        internal bool On,Locked,Personal,Missing,NeedsAdmin;
        internal bool Editable {get{return !Locked && (TrayId!=null||Group!=null);}}
    }
    internal static partial class StartupList {
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Flags=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        const string AppData=@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
        internal static RegistryKey User=Registry.CurrentUser,Machine=Registry.LocalMachine;
        internal static string SharedFolder=Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
        internal static string Folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        static void Release(object obj){if(obj!=null && Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
        static string LocalExe(string command){
            if(String.IsNullOrWhiteSpace(command))return null;
            string text=Environment.ExpandEnvironmentVariables(command.Trim());
            if(text.StartsWith("\"")){int end=text.IndexOf('"',1);if(end<2)return null;text=text.Substring(1,end-1);}
            else{int end=text.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);if(end<1)return null;text=text.Substring(0,end+4);}
            if(text.Length<7||!Char.IsLetter(text[0])||text[1]!=':'||text[2]!='\\'||!text.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return null;
            try{
                if(text.IndexOfAny(Path.GetInvalidPathChars())>=0)return null;
                string path=Path.GetFullPath(text);
                return new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed?path:null;
            }catch(ArgumentException){return null;}catch(IOException){return null;}catch(NotSupportedException){return null;}
        }
        static object Flag(RegistryKey root,string group,string name){
            using(var k=root.OpenSubKey(Flags+group))return k==null?null:k.GetValue(name);
        }
        static StartupRow Entry(RegistryKey root,string group,string name,string path,string source,string identity){
            object raw=Flag(root,group,name);
            var b=raw as byte[];
            bool canEdit=raw==null || b!=null && b.Length==12 && (b[0]==2||b[0]==3||b[0]==6||b[0]==7) && (BitConverter.ToInt32(b,0)==b[0]);
            bool active=b==null||b.Length==0||(b[0]&1)==0;
            string reason=canEdit?null:L.T("Формат состояния Windows не поддерживается.");
            if(path==null)reason=L.T("Не удалось определить путь к программе.");
            else if(path.StartsWith(Platform.Win+"\\",StringComparison.OrdinalIgnoreCase)||name.Equals("SecurityHealth",StringComparison.OrdinalIgnoreCase))reason=L.T("Системная запись Windows.");
            else if(!File.Exists(path))reason=L.T("Файл не найден.");
            canEdit=reason==null;
            string title=group=="StartupFolder"?Path.GetFileNameWithoutExtension(name):name;
            if(title.StartsWith("MicrosoftEdgeAutoLaunch_",StringComparison.OrdinalIgnoreCase))title="Microsoft Edge";
            else if(title.StartsWith("GoogleChromeAutoLaunch_",StringComparison.OrdinalIgnoreCase))title="Google Chrome";
            else if(title.StartsWith("Mozilla-Firefox-",StringComparison.OrdinalIgnoreCase))title="Mozilla Firefox";
            return new StartupRow{Name=title,Entry=name,Reason=reason,NeedsAdmin=root!=User,Personal=root==User,Missing=path!=null&&!File.Exists(path),Source=source,Path=path,Group=group,Identity=identity,On=active,Locked=!canEdit};
        }
        static StartupRow OneDriveEntry(){
            var rows=new List<StartupRow>();RegistryItems(rows,User,false);
            return rows.SingleOrDefault(r=>r.Editable&&r.Entry.Equals("OneDrive",StringComparison.OrdinalIgnoreCase)&&
                String.Equals(Path.GetFileName(r.Path),"OneDrive.exe",StringComparison.OrdinalIgnoreCase));
        }
        internal static bool OneDriveOff(){var row=OneDriveEntry();return row!=null&&!row.On;}
        internal static void SetOneDriveOff(bool on){
            var row=OneDriveEntry();
            if(row==null)throw new IOException(L.S("Личная запись OneDrive не найдена.","No personal OneDrive startup entry found.","未找到个人 OneDrive 启动项。"));
            if(row.On==on)Change(row,!on);
        }
        static void RegistryItems(List<StartupRow> list,RegistryKey root,bool wow){
            string key=wow?Run.Replace(@"Software\",@"Software\WOW6432Node\"):Run;
            using(var k=root.OpenSubKey(key)){
                if(k==null)return;
                foreach(string name in k.GetValueNames()){
                    string line=k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    if(String.IsNullOrWhiteSpace(line)||String.IsNullOrWhiteSpace(name))continue;
                    list.Add(Entry(root,wow?"Run32":"Run",name,LocalExe(line),root==User?L.T("Реестр · мой профиль"):wow?L.T("Реестр · все, 32 бита"):L.T("Реестр · все пользователи"),line));
                }
            }
        }
        static void Shortcuts(List<StartupRow> list,string dir,RegistryKey root){
            if(!Directory.Exists(dir))return;
            foreach(var f in new DirectoryInfo(dir).EnumerateFiles()){
                if((f.Attributes&(FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Hidden))!=0 || f.Name.Equals("desktop.ini",StringComparison.OrdinalIgnoreCase))continue;
                string path=null,args=null;
                if(f.Extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase)){
                    try{ReadLink(f.FullName,out path,out args);}
                    catch(COMException){}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                }else if(f.Extension.Equals(".exe",StringComparison.OrdinalIgnoreCase))path=f.FullName;
                var row=Entry(root,"StartupFolder",f.Name,path,root==User?L.T("Папка · мой профиль"):L.T("Папка · все пользователи"),f.FullName+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks);
                if(row!=null&&root==User&&path!=null&&String.Equals(Path.GetFileName(path),"clicknwin.exe",StringComparison.OrdinalIgnoreCase)){
                    var known=TrayApp.All.FirstOrDefault(x=>String.Equals(f.Name,"clicknwin-"+x.Id+".lnk",StringComparison.OrdinalIgnoreCase)&&args=="--tray-open "+x.Id);
                    if(known!=null){row.Name=known.Name;row.Source=L.T("Ярлык Click’n’Win");row.TrayId=known.Id;}
                    else if(args==Shell.TrayCommand){row.Name=Brand.DisplayName;row.Source=L.S("Единый запуск в трее","Shared tray startup","统一托盘启动");}
                    else if(args==TaskbarEngine.Command||args==TaskbarEngine.GlassCommand){row.Name=Brand.DisplayName+" · "+TaskbarEngine.Title;row.Source=L.T("Ярлык Click’n’Win");}
                    else if(args=="--music-bar"){row.Name=L.T("Click’n’Win · Музыка на панели задач");row.Source=L.T("Ярлык Click’n’Win Music");}
                }
                if(row!=null){row.ShortcutArguments=args??"";list.Add(row);}
            }
        }
        static void Packaged(List<StartupRow> list){
            using(var all=User.OpenSubKey(AppData)){
                if(all==null)return;
                foreach(string family in all.GetSubKeyNames()){
                    if(!TrayApp.Registered(family))continue;
                    using(var app=all.OpenSubKey(family)){
                        if(app==null)continue;
                        foreach(var id in app.GetSubKeyNames())using(var task=app.OpenSubKey(id)){
                            if(task==null || !(task.GetValue("State") is int))continue;
                            int state=(int)task.GetValue("State",-1);if(state<0||state>4)continue;
                            var known=TrayApp.All.FirstOrDefault(x=>x.Family==family && x.Task==id);
                            string title=known!=null?known.Name:family.Split('_')[0];
                            if(known==null)title=StoreName(title);
                            list.Add(new StartupRow{Name=title,Entry=id,Family=family,Group="Package",Identity=family+"!"+id,
                                Source=L.T("Приложение Windows · ")+id,Locked=state>=3,Reason=state>=3?L.T("Управляется политикой Windows."):null,On=state==2||state==4});
                        }
                    }
                }
            }
        }
        static void ScanTaskFolder(dynamic folder,List<StartupRow> list,bool nested,int depth){
            dynamic tasks=null,sub=null;
            try{
                tasks=folder.GetTasks(nested?1:0);

                for(int i=1;i<=tasks.Count;i++){
                    dynamic task=null,definition=null,triggers=null;
                    try{
                        task=tasks[i];definition=task.Definition;triggers=definition.Triggers;
                        for(int j=1;j<=triggers.Count;j++){
                            dynamic trigger=triggers[j];
                            try{
                                if((int)trigger.Type!=9&&(int)trigger.Type!=8)continue;
                                string kind=(int)trigger.Type==9?L.T("при входе"):L.T("при включении");
                                list.Add(TaskEntry(task,definition,kind,(bool)trigger.Enabled,(int)trigger.Type==9 && triggers.Count==1));
                                break;
                            }finally{Release(trigger);}
                        }
                    }catch(COMException){}finally{Release(triggers);Release(definition);Release(task);}
                }
                if(nested&&depth<12){
                    sub=folder.GetFolders(0);
                    for(int i=1;i<=sub.Count;i++){
                        dynamic child=null;
                        try{child=sub[i];ScanTaskFolder(child,list,true,depth+1);}
                        catch(COMException){}catch(UnauthorizedAccessException){}finally{Release(child);}
                    }
                }
            }finally{Release(sub);Release(tasks);}
        }
        static void LogonTasks(List<StartupRow> list,bool nested=false){
            dynamic scheduler=null,folder=null;
            try{
                scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));scheduler.Connect();
                folder=scheduler.GetFolder("\\");ScanTaskFolder(folder,list,nested,0);
            }finally{Release(folder);Release(scheduler);}
        }
        internal static string SystemList(){
            var tasks=new List<StartupRow>();LogonTasks(tasks,true);
            var lines=new List<string>{L.T("Планировщик · при входе и включении компьютера")};
            foreach(var t in tasks.OrderBy(x=>x.Entry))lines.Add((t.On?L.T("Вкл."):L.T("Выкл."))+"   "+t.Entry+"   ·   "+t.Source);
            lines.Add("");lines.Add(L.T("Службы с автоматическим запуском"));
            using(var query=new System.Management.ManagementObjectSearcher("SELECT Name,DisplayName,State FROM Win32_Service WHERE StartMode='Auto'"))
            using(var rows=query.Get()){
                var services=new List<string>();
                foreach(System.Management.ManagementObject row in rows)using(row){
                    string state=Convert.ToString(row["State"]);
                    services.Add(row["DisplayName"]+"  ·  "+row["Name"]+"  ·  "+(state=="Running"?L.T("Работает"):state=="Stopped"?L.T("Остановлена"):state));
                }
                lines.AddRange(services.OrderBy(x=>x));
            }
            return String.Join("\r\n",lines);
        }
        static void ReadSource(Action scan){
            try{scan();}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}catch(IOException){}catch(COMException){}
        }
        // Task Scheduler can share wrappers across STA scans. Serialize snapshots, including cancelled page loads.
        static readonly object InventoryLock=new object();
        internal static StartupRow[] Read(){lock(InventoryLock)return ReadInventory();}
        static StartupRow[] ReadInventory(){
            var list=new List<StartupRow>();
            ReadSource(()=>RegistryItems(list,User,false));
            ReadSource(()=>RegistryItems(list,Machine,false));ReadSource(()=>RegistryItems(list,Machine,true));
            ReadSource(()=>Shortcuts(list,Folder,User));
            ReadSource(()=>Shortcuts(list,SharedFolder,Machine));
            ReadSource(()=>Packaged(list));ReadSource(()=>LogonTasks(list));
            foreach(var app in TrayApp.All){
                if(list.Any(x=>x.TrayId==app.Id))continue;
                var ordinary=list.FirstOrDefault(x=>x.Path!=null && app.Accepts(x.Path));
                if(ordinary!=null){ordinary.Name=app.Name;ordinary.TrayId=app.Id;}
            }
            return list.OrderByDescending(x=>x.Editable).ThenByDescending(x=>x.On).ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
    }
}

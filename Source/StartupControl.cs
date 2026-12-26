using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Clicknwin {
    internal static partial class StartupList {
        static string StoreName(string name){
            switch(name){
                case "5319275A.WhatsAppDesktop":return "WhatsApp";
                case "MicrosoftWindows.CrossDevice":return L.T("Мобильные устройства");
                case "Microsoft.WindowsTerminal":return L.T("Терминал Windows");
                case "Microsoft.YourPhone":return L.T("Связь с телефоном");
                case "Microsoft.GamingApp":return "Xbox";
                case "Microsoft.CommandPalette":return L.T("Палитра команд");
                case "OpenAI.Codex":return "Codex";
                default:return name.StartsWith("Microsoft.",StringComparison.Ordinal)?name.Substring(10):name;
            }
        }
        internal static bool ProfileCandidate(StartupRow row){return row.Editable&&!row.NeedsAdmin&&row.Group!="Known";}
        static bool Mine(string user){
            if(String.IsNullOrWhiteSpace(user))return false;
            using(var here=WindowsIdentity.GetCurrent())
                return user.Equals(here.Name,StringComparison.OrdinalIgnoreCase)||user.Equals(here.User.Value,StringComparison.OrdinalIgnoreCase)||
                    user.Equals(Environment.UserName,StringComparison.OrdinalIgnoreCase);
        }
        static StartupRow TaskEntry(dynamic task,dynamic definition,string kind,bool active,bool login){
            dynamic actions=null,command=null,principal=null;
            string name=(string)task.Name,entry=(string)task.Path;
            string path=null,why=L.T("Задание Windows или несколько условий запуска.");bool admin=false;
            try{
                actions=definition.Actions;principal=definition.Principal;
                if(actions.Count==1){
                    command=actions[1];
                    if((int)command.Type==0)path=LocalExe(((string)command.Path??"").Trim().Trim('"'));
                }
                admin=(int)principal.RunLevel==1;
                if(entry=="\\"+name && login && active && path!=null && Mine((string)principal.UserId) && (int)principal.LogonType==3 &&
                    !path.StartsWith(Platform.Win+"\\",StringComparison.OrdinalIgnoreCase)){
                    why=File.Exists(path)?null:L.T("Файл не найден.");
                }
                string title=name.StartsWith("MicrosoftEdgeUpdateTaskMachineCore",StringComparison.Ordinal)?L.T("Обновление Microsoft Edge"):name;
                return new StartupRow{Name=title,Entry=entry,Group="Scheduler",Path=path,Source=L.T("Планировщик · ")+kind,
                    Locked=why!=null,Reason=why,Missing=path!=null&&!File.Exists(path),On=(bool)task.Enabled && active,
                    NeedsAdmin=admin,Identity=Fingerprint((string)task.Xml),
                    TaskProfile=path==null?null:Fingerprint(path+"\n"+(string)command.Arguments+"\n"+(string)principal.UserId)};
            }finally{Release(principal);Release(command);Release(actions);}
        }
        static string Fingerprint(string value){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","");
        }
        static string Ticket(StartupRow row,bool on){
            return "startup-switch-"+(on?"1-":"0-")+Fingerprint(String.Join("\n",row.Group,row.Entry,row.Identity,row.Path,row.On.ToString(),row.Personal.ToString()));
        }
        // The helper receives a snapshot identifier. It resolves only an existing registration.
        internal static string ApplyRequested(string ticket){
            if(ticket.Length!=81||ticket[16]!='-'||(ticket[15]!='1'&&ticket[15]!='0'))throw new ArgumentException(L.T("Неверное действие."));
            bool on=ticket[15]=='1';
            var current=Read().SingleOrDefault(x=>x.Editable&&x.NeedsAdmin&&Ticket(x,on)==ticket);
            if(current==null||current.On==on)throw new IOException(L.T("Запись изменилась. Обновите список."));
            return ApplyChange(current,on);
        }
        static void SetTask(StartupRow original,bool enable){
            dynamic scheduler=null,folder=null,task=null,def=null,triggers=null,trigger=null;
            try{
                scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));scheduler.Connect();
                folder=scheduler.GetFolder("\\");task=folder.GetTask(original.Entry.TrimStart('\\'));
                def=task.Definition;triggers=def.Triggers;
                if(triggers.Count!=1)throw new IOException(L.T("У задания изменились условия запуска."));
                trigger=triggers[1];
                StartupRow current=TaskEntry(task,def,L.T("при входе"),(bool)trigger.Enabled,(int)trigger.Type==9);
                if(!current.Editable||current.Entry!=original.Entry||current.Identity!=original.Identity||current.On!=original.On)
                    throw new IOException(L.T("Задание изменилось. Нажмите F5."));
                task.Enabled=enable;
                Release(task);task=null;task=folder.GetTask(original.Entry.TrimStart('\\'));
                if((bool)task.Enabled!=enable)throw new IOException(L.T("Планировщик не подтвердил изменение."));
            }finally{Release(trigger);Release(triggers);Release(def);Release(task);Release(folder);Release(scheduler);}
        }
        internal static void SetPackageState(RegistryKey key,bool expected,bool on){
            object state=key.GetValue("State");
            if(!(state is int)||(int)state<0||(int)state>2||((int)state==2)!=expected)
                throw new IOException(L.T("Статус изменился или задан администратором. Нажмите F5."));
            string helper=on?"UserEnabledStartupOnce":"LastDisabledTime";
            object before=key.GetValue(helper);
            RegistryValueKind format=on?RegistryValueKind.DWord:RegistryValueKind.QWord;
            if(before!=null && key.GetValueKind(helper)!=format)throw new IOException(L.T("Неизвестный формат записи Windows."));
            try{
                if(on)key.SetValue(helper,1,format);
                else key.SetValue(helper,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),format);
                key.SetValue("State",on?2:1,RegistryValueKind.DWord);
                if(!Object.Equals(key.GetValue("State"),on?2:1))throw new IOException(L.T("Windows не подтвердила запуск приложения."));
            }catch{
                if(Object.Equals(key.GetValue("State"),on?2:1))key.SetValue("State",state,RegistryValueKind.DWord);
                if(before==null)key.DeleteValue(helper,false);else key.SetValue(helper,before,format);
                throw;
            }
        }
        static void SetPackage(StartupRow row,bool on){
            if(!TrayApp.Registered(row.Family) || row.Entry.Contains("\\") || row.Family.Contains("\\"))throw new IOException(L.T("Регистрация приложения изменилась."));
            string location=AppData+"\\"+row.Family+"\\"+row.Entry;
            using(var key=User.OpenSubKey(location,true)){
                if(key==null)throw new IOException(L.T("У приложения больше нет такой задачи запуска."));
                SetPackageState(key,row.On,on);
            }
            using(var key=User.OpenSubKey(location)){
                if(key==null||!Object.Equals(key.GetValue("State"),on?2:1))throw new IOException(L.T("Windows не сохранила состояние. Откройте параметры автозагрузки."));
            }
        }
        static void SetApproved(StartupRow original,bool enable){
            var match=Current(original);
            if(match==null||!match.Editable)throw new IOException(L.T("Запись изменилась. Нажмите F5."));
            var root=match.Personal?User:Machine;
            using(var k=root.CreateSubKey(Flags+match.Group)){
                var old=k.GetValue(match.Entry) as byte[];
                if(old!=null && (old.Length!=12||((old[0]&1)==0)!=match.On))throw new IOException(L.T("Состояние уже изменено."));
                var data=new byte[12];int pair=old!=null && (old[0]==6||old[0]==7)?6:2;
                data[0]=(byte)(enable?pair:pair+1);
                if(!enable)BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data,4);
                k.SetValue(match.Entry,data,RegistryValueKind.Binary);
                var actual=k.GetValue(match.Entry) as byte[];
                if(actual==null||!actual.SequenceEqual(data))throw new IOException(L.T("Windows не подтвердила состояние."));
            }
        }
        static string ApplyChange(StartupRow row,bool enable){
            switch(row.Group){
                case "Package": SetPackage(row,enable);break;
                case "Scheduler": SetTask(row,enable);break;
                case "StartupFolder":case "Run":case "Run32":SetApproved(row,enable);break;
                case "Known":return TrayStartup.Change(TrayApp.ById(row.TrayId),enable);
                default:throw new IOException(L.T("Этой записью управляет Windows."));
            }
            return row.Name+L.T(" · автозапуск ")+(enable?L.T("включён."):L.T("выключен."));
        }
        internal static string Change(StartupRow original,bool enable){
            if(!original.Editable || original.On==enable)throw new IOException(L.T("Сначала обновите список."));
            if(original.NeedsAdmin&&!Platform.Admin)return Worker.Elevated(Ticket(original,enable));
            return ApplyChange(original,enable);
        }
        internal static StartupRow[] ForDisplay(){
            var list=Read().ToList();
            TrayInfo[] programs=new TrayInfo[0];ReadSource(()=>programs=TrayStartup.Read());
            foreach(var info in programs){
                var app=info.App;
                foreach(var row in list.Where(x=>x.TrayId==app.Id||x.Family!=null&&x.Family==app.Family)){
                    row.IconPath=info.RunningPath??info.Path;
                    if(row.TrayId!=null||row.IconPath!=null)row.DisplayPath=row.IconPath??row.Path;
                }
                bool unified=TrayStartup.Unified(info);
                if(!info.Installed || info.Builtin || (info.Automatic&&!unified) || list.Any(x=>x.TrayId==app.Id ||
                    (x.Family!=null&&x.Family==app.Family)||app.Accepts(x.Path)))continue;
                list.Add(new StartupRow{Name=app.Name,Group="Known",TrayId=app.Id,Entry=app.Id,
                    Source=unified?L.S("Через Click’n’Win","Via Click’n’Win","通过 Click’n’Win"):L.T("Из раздела «Программы»"),Path=info.Path,On=unified});
            }
            ReadSource(()=>PackageImages(list));
            return list.ToArray();
        }
    }
}

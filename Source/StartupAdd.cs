using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Microsoft.Win32;

namespace Clicknwin {
    internal static partial class StartupList {
        internal static string AddApp(StartupCandidate item,string group){
            if(group=="StartupFolder")return AddShortcut(item);
            var app=Candidate(item.Source);
            if(item.Target!=app.Target||item.Arguments!=app.Arguments||item.Fingerprint!=app.Fingerprint||item.FileName!=app.FileName)
                throw new IOException(L.T("Файл изменился. Выберите его заново."));
            string name=Path.GetFileNameWithoutExtension(app.FileName);
            if(String.IsNullOrWhiteSpace(name)||name.Length>140 || app.Arguments.IndexOfAny(new[]{'\0','\n','\r'})>=0)
                throw new IOException(L.T("Недопустимое имя или аргументы."));
            if(group=="Scheduler")return AddLogonTask(name,app);
            if(group!="Run")throw new ArgumentException();
            string command=Platform.Quote(app.Target)+(app.Arguments.Length>0?" "+app.Arguments:"");
            if(command.Length>260)throw new IOException(L.T("Команда длиннее 260 символов. Выберите папку автозагрузки."));
            using(var key=User.CreateSubKey(Run)){
                if(key.GetValueNames().Contains(name,StringComparer.OrdinalIgnoreCase))throw new IOException(L.T("Запись с таким именем уже есть в реестре."));
                key.SetValue(name,command,RegistryValueKind.String);
                if(!Object.Equals(key.GetValue(name),command))throw new IOException(L.T("Не удалось проверить запись в реестре."));
            }
            var flag=Flag(User,"Run",name) as byte[];
            return name+(flag!=null&&flag.Length>0&&(flag[0]&1)!=0?L.T(" добавлено. Включите запись в списке."):L.T(" добавлено в автозагрузку."));
        }
        // A visible task for this user's interactive session. Never request elevation or store a password.
        static void ConfigureTask(dynamic definition,string user,StartupCandidate app){
            dynamic triggers=null,trigger=null,actions=null,action=null,settings=null,principal=null,meta=null;
            try{
                meta=definition.RegistrationInfo;meta.Description=L.T("cliknwin · запуск программы при входе пользователя");
                principal=definition.Principal;principal.UserId=user;principal.LogonType=3;principal.RunLevel=0;
                triggers=definition.Triggers;trigger=triggers.Create(9);trigger.UserId=user;trigger.Enabled=true;
                settings=definition.Settings;settings.Enabled=true;settings.Hidden=false;
                settings.DisallowStartIfOnBatteries=false;settings.StopIfGoingOnBatteries=false;settings.ExecutionTimeLimit="PT0S";
                actions=definition.Actions;action=actions.Create(0);
                action.Path=app.Target;action.WorkingDirectory=Path.GetDirectoryName(app.Target);action.Arguments=app.Arguments;
            }finally{Release(meta);Release(action);Release(actions);Release(trigger);Release(triggers);Release(principal);Release(settings);}
        }
        static string AddLogonTask(string name,StartupCandidate app){
            dynamic scheduler=null,folder=null,definition=null,created=null,current=null,actions=null,cmd=null,read=null;
            string user;using(var identity=WindowsIdentity.GetCurrent())user=identity.User.Value;
            string title=Brand.DisplayName+" - "+name;
            try{
                scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));scheduler.Connect();
                folder=scheduler.GetFolder("\\");definition=scheduler.NewTask(0);
                ConfigureTask(definition,user,app);
                created=folder.RegisterTaskDefinition(title,definition,2,user,null,3,null);
                current=folder.GetTask(title);read=current.Definition;actions=read.Actions;cmd=actions[1];
                if(!(bool)current.Enabled || !String.Equals((string)cmd.Path,app.Target,StringComparison.OrdinalIgnoreCase)
                    || ((string)cmd.Arguments??"")!=app.Arguments)throw new IOException(L.T("Не удалось проверить задание."));
                return name+L.T(" добавлено в планировщик.");
            }finally{Release(cmd);Release(actions);Release(read);Release(current);Release(created);Release(definition);Release(folder);Release(scheduler);}
        }
    }
}

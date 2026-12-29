using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class TrayStartup {
        const string Managed=Brand.DisplayName,Scheduled="Планировщик",Windows="Windows";
        internal static string Folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        static string Link(TrayApp app){return Path.Combine(Folder,"clicknwin-"+app.Id+".lnk");}
        static string Args(TrayApp app){return "--tray-open "+app.Id;}
        static bool Approved(string type,string name){
            var value=Registry.GetValue(@"HKEY_CURRENT_USER\"+Platform.Explorer+@"\StartupApproved\"+type,name,null) as byte[];
            return value==null || value.Length==0 || (value[0]&1)==0;
        }
        // Invoke IDispatch directly. The dynamic binder can reuse Task Scheduler
        // type information from a worker STA that has already gone away.
        static object TaskMember(object target,string name,BindingFlags action,params object[] args){
            try{
                return target.GetType().InvokeMember(name,action|BindingFlags.Public|BindingFlags.Instance,null,target,args);
            }catch(TargetInvocationException ex){
                // GetTask on a missing optional task can map its HRESULT to
                // FileNotFoundException or DirectoryNotFoundException. Let
                // ScanPrograms handle those during discovery. Writes still fail.
                if(ex.InnerException!=null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
        static object TaskProperty(object target,string name,params object[] args){
            return TaskMember(target,name,BindingFlags.GetProperty,args);
        }
        static bool RegisteredTask(TrayInfo info,bool? change=null){
            object scheduler=null,folder=null,task=null;
            try{
                scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                TaskMember(scheduler,"Connect",BindingFlags.InvokeMethod);
                folder=TaskMember(scheduler,"GetFolder",BindingFlags.InvokeMethod,"\\");
                task=TaskMember(folder,"GetTask",BindingFlags.InvokeMethod,"MiniBin");
                var definition=TaskProperty(task,"Definition");
                var actions=TaskProperty(definition,"Actions");
                var triggers=TaskProperty(definition,"Triggers");
                if((int)TaskProperty(actions,"Count")!=1||(int)TaskProperty(triggers,"Count")!=1)return false;
                var trigger=TaskProperty(triggers,"Item",1);
                var action=TaskProperty(actions,"Item",1);
                if((int)TaskProperty(trigger,"Type")!=9||!(bool)TaskProperty(trigger,"Enabled")||
                    (int)TaskProperty(action,"Type")!=0)return false;
                string path=Environment.ExpandEnvironmentVariables(((string)TaskProperty(action,"Path")).Trim('"'));
                if(!info.App.Accepts(path))return false;
                if(info.Path!=null && !String.Equals(info.Path,path,StringComparison.OrdinalIgnoreCase))return false;
                info.Path=path;info.TaskPresent=true;
                if(change.HasValue)TaskMember(task,"Enabled",BindingFlags.SetProperty,change.Value);
                info.TaskEnabled=(bool)TaskProperty(task,"Enabled");
                if(info.TaskEnabled)info.Startup=Scheduled;
                return true;
            }catch(COMException){if(change.HasValue)throw;return false;}
            finally{
                if(task!=null)Marshal.ReleaseComObject(task);
                if(folder!=null)Marshal.ReleaseComObject(folder);
                if(scheduler!=null)Marshal.ReleaseComObject(scheduler);
            }
        }
        static void ScanPrograms(Action action){
            try{action();}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}catch(IOException){}catch(COMException){}
        }
        internal static TrayInfo[] Read(){
            var results=TrayApp.All.Select(app=>{
                var item=new TrayInfo{App=app,IsStore=app.Store,RunningPath=app.RunningFile()};
                ScanPrograms(()=>item.Path=app.Locate(item.RunningPath));
                if(item.Path==null && app.Accepts(item.RunningPath))item.Path=item.RunningPath;
                if(app.Id=="everything"&&item.Path!=null)item.RunningPath=EverythingDark.Running(item.Path);
                if(item.IsStore && item.Path!=null && !item.Path.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+"\\",StringComparison.OrdinalIgnoreCase))
                    item.IsStore=false;
                if(item.IsStore){
                    object state=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\"+app.Family+"\\"+app.Task,"State",null);
                    if(Object.Equals(state,2)||Object.Equals(state,4))item.Startup=Windows;
                }
                if(app.Id=="bin")ScanPrograms(()=>RegisteredTask(item));
                return item;
            }).ToArray();
            ScanPrograms(()=>ReadLinks(results));
            foreach(var root in new[]{Registry.CurrentUser,Registry.LocalMachine})ScanPrograms(()=>{
                using(var run=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
                    if(run==null)return;
                    foreach(string name in run.GetValueNames()){
                        string cmd=run.GetValue(name) as string;if(String.IsNullOrEmpty(cmd))continue;
                        int end=cmd.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);if(end<0)continue;
                        string exe=cmd.Substring(0,end+4).Trim().TrimStart('"');
                        var item=results.FirstOrDefault(x=>x.App.Accepts(exe));if(item==null)continue;
                        if(item.Path==null)item.Path=item.App.NormalPath(exe);
                        if(item.App.Id=="everything"&&!String.Equals(item.Path,exe,StringComparison.OrdinalIgnoreCase))continue;
                        if(Approved("Run",name))item.Startup=Windows;
                    }
                }
            });
            ScanPrograms(()=>{
                var ids=ServiceLogin.Read();
                if(ids.Count>0&&ServiceLogin.Enabled)foreach(var item in results)
                    if(ids.Contains(item.App.Id)&&item.Startup==null)item.Startup=Managed;
            });
            var bin=results.First(x=>x.App.Id=="bin");bin.Builtin=bin.Path==null;
            return results;
        }
        static void ReadLinks(TrayInfo[] data){
            foreach(string dir in new[]{Folder,Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)}){
                if(!Directory.Exists(dir))continue;
                foreach(string file in Directory.GetFiles(dir,"*.lnk")){
                    try{
                        string target,command;
                        StartupList.ReadLink(file,out target,out command,false);
                        bool approved=Approved("StartupFolder",Path.GetFileName(file));
                        foreach(var item in data){
                            if(String.Equals(file,Link(item.App),StringComparison.OrdinalIgnoreCase) && command==Args(item.App)
                                && Brand.IsExecutable(Path.GetFileName(target))){
                                item.ExistingLink=file;
                                if(approved && File.Exists(target) && item.Startup==null)item.Startup=Managed;
                            }else if(item.App.Accepts(target)){
                                if(item.Path==null)item.Path=item.App.NormalPath(target);
                                if(approved&&(item.App.Id!="everything"||String.Equals(item.Path,target,StringComparison.OrdinalIgnoreCase)))item.Startup=Windows;
                            }
                        }
                    }catch(COMException){}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                }
            }
        }
        internal static bool Unified(TrayInfo item){return item.Startup==Managed && item.ExistingLink==null;}
        internal static bool External(TrayInfo item){return item.Startup==Windows;}
        internal static string Change(TrayApp app,bool on){
            var info=Read().First(t=>t.App==app);
            if(on==info.Automatic)return L.T("Автозапуск уже настроен.");
            if(External(info))throw new IOException(L.T("Этим запуском управляет Windows. Измените его в параметрах автозагрузки."));
            if(info.TaskPresent && info.Startup!=Managed){
                if(!RegisteredTask(info,on))throw new IOException(L.T("Задача MiniBin изменилась."));
            }else{
                if(on){
                    if(ServiceLogin.OptedOut)throw new IOException(L.S("Включите «Запускать вместе с Windows» для cliknwin в начале страницы.","Enable cliknwin at sign-in at the top of the page.","请在页面顶部启用 cliknwin 随 Windows 启动。"));
                    if(!info.Installed)throw new IOException(L.T("Сначала установите ")+app.Name+".");
                    if(!info.IsStore&&!info.Builtin)app.Remember(info.Path);
                }
                ServiceLogin.Change(app.Id,on);
            }
            if(Read().First(t=>t.App==app).Automatic!=on)throw new IOException(L.T("Не удалось проверить автозапуск ")+app.Name+".");
            return (on?L.T("Автозапуск включён. "):L.T("Автозапуск выключен. "))+app.Name;
        }
        internal static int Open(string id){
            var info=Read().First(t=>t.App.Id==id);
            if(info.Startup!=Managed||info.Running)return 0;
            if(info.Builtin)return TrayBin.Run();
            info.App.Start(info,true);return 0;
        }
    }
}

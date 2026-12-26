using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class TrayStartup {
        const string Managed="clicknwin",Scheduled="Планировщик",Windows="Windows";
        static string Folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        static string Link(TrayApp app){return Path.Combine(Folder,"clicknwin-"+app.Id+".lnk");}
        static string Args(TrayApp app){return "--tray-open "+app.Id;}
        static bool Approved(string type,string name){
            var value=Registry.GetValue(@"HKEY_CURRENT_USER\"+Platform.Explorer+@"\StartupApproved\"+type,name,null) as byte[];
            return value==null || value.Length==0 || (value[0]&1)==0;
        }
        static bool RegisteredTask(TrayInfo info,bool? change=null){
            dynamic scheduler=null,folder=null,task=null;
            try{
                scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                scheduler.Connect();folder=scheduler.GetFolder("\\");task=folder.GetTask("MiniBin");
                dynamic definition=task.Definition;
                if(definition.Actions.Count!=1 || definition.Triggers.Count!=1 || definition.Triggers[1].Type!=9 ||
                    !definition.Triggers[1].Enabled || definition.Actions[1].Type!=0)return false;
                string path=Environment.ExpandEnvironmentVariables(((string)definition.Actions[1].Path).Trim('"'));
                if(!info.App.Accepts(path))return false;
                if(info.Path!=null && !String.Equals(info.Path,path,StringComparison.OrdinalIgnoreCase))return false;
                info.Path=path;info.TaskPresent=true;
                if(change.HasValue)task.Enabled=change.Value;
                info.TaskEnabled=(bool)task.Enabled;
                if(info.TaskEnabled)info.Startup=Scheduled;
                return true;
            }catch(COMException){if(change.HasValue)throw;return false;}
            finally{
                if(task!=null)Marshal.FinalReleaseComObject(task);
                if(folder!=null)Marshal.FinalReleaseComObject(folder);
                if(scheduler!=null)Marshal.FinalReleaseComObject(scheduler);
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
            var bin=results.First(x=>x.App.Id=="bin");bin.Builtin=bin.Path==null;
            return results;
        }
        static void ReadLinks(TrayInfo[] data){
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                foreach(string dir in new[]{Folder,Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)}){
                    if(!Directory.Exists(dir))continue;
                    foreach(string file in Directory.GetFiles(dir,"*.lnk")){
                        dynamic link=null;
                        try{
                            link=shell.CreateShortcut(file);string target=link.TargetPath;
                            string command=link.Arguments;
                            bool approved=Approved("StartupFolder",Path.GetFileName(file));
                            foreach(var item in data){
                                if(String.Equals(file,Link(item.App),StringComparison.OrdinalIgnoreCase) && command==Args(item.App)
                                    && String.Equals(Path.GetFileName(target),"clicknwin.exe",StringComparison.OrdinalIgnoreCase)){
                                    item.ExistingLink=file;
                                    if(approved && File.Exists(target) && item.Startup==null)item.Startup=Managed;
                                }else if(item.App.Accepts(target)){
                                    if(item.Path==null)item.Path=item.App.NormalPath(target);
                                    if(approved&&(item.App.Id!="everything"||String.Equals(item.Path,target,StringComparison.OrdinalIgnoreCase)))item.Startup=Windows;
                                }
                            }
                        }catch(COMException){}finally{if(link!=null)Marshal.FinalReleaseComObject(link);}
                    }
                }
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        internal static bool External(TrayInfo item){return item.Startup==Windows;}
        internal static string Change(TrayApp app,bool on){
            var info=Read().First(t=>t.App==app);
            if(on==info.Automatic)return L.T("Автозапуск уже настроен.");
            if(External(info))throw new IOException(L.T("Этим запуском управляет Windows. Измените его в параметрах автозагрузки."));
            if(info.TaskPresent && info.Startup!=Managed){
                if(!RegisteredTask(info,on))throw new IOException(L.T("Задача MiniBin изменилась."));
            }else{
                var path=Link(app);Platform.EnsureNormal(path);
                if(on){
                    if(!info.Installed)throw new IOException(L.T("Сначала установите ")+app.Name+".");
                    if(File.Exists(path) && info.ExistingLink==null)throw new IOException(L.T("Имя ярлыка уже занято."));
                    if(!Approved("StartupFolder",Path.GetFileName(path)))throw new IOException(L.T("Ярлык отключён в параметрах автозагрузки Windows."));
                    if(!info.IsStore && !info.Builtin)app.Remember(info.Path);
                    Directory.CreateDirectory(Folder);
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    try{
                        dynamic link=shell.CreateShortcut(path);
                        try{
                            link.TargetPath=Platform.Exe;link.Arguments=Args(app);
                            link.Description="Click'n'Win · "+app.Name;link.WorkingDirectory=Path.GetDirectoryName(Platform.Exe);
                            link.Save();
                        }finally{Marshal.FinalReleaseComObject(link);}
                    }finally{Marshal.FinalReleaseComObject(shell);}
                }else if(info.ExistingLink!=null)File.Delete(info.ExistingLink);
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

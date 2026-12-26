using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class MusicHost {
        const string Prefix=@"Local\ClickNWin.Music.";
        const string Arguments="--music-bar";
        static readonly string Link=Brand.StartupLink(Environment.GetFolderPath(Environment.SpecialFolder.Startup)," Music.lnk");
        static bool Signal(string name,bool set){
            EventWaitHandle h;
            if(!EventWaitHandle.TryOpenExisting(Prefix+name,out h))return false;
            using(h)return set?h.Set():h.WaitOne(0);
        }
        internal static bool Active{get{return Signal("Ready",false);}}
        internal static bool InTray{get{return Signal("Fallback",false);}}
        internal static bool Linked(string file,bool current){
            if(!File.Exists(file))return false;
            Platform.EnsureNormal(file);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{
                    string target=link.TargetPath;
                    return (string)link.Arguments==Arguments&&(String.Equals(target,Platform.Exe,StringComparison.OrdinalIgnoreCase)
                        ||!current&&String.Equals(Path.GetFileName(target),"clicknwin.exe",StringComparison.OrdinalIgnoreCase));
                }finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        internal static bool Login(){
            if(!Linked(Link,true))return false;
            var state=Registry.GetValue(@"HKEY_CURRENT_USER\"+Platform.Explorer+@"\StartupApproved\StartupFolder",Path.GetFileName(Link),null) as byte[];
            return state==null||state.Length==0||(state[0]&1)==0;
        }
        internal static void SetLink(string file,bool on){
            bool mine=Linked(file,false);
            if(!on){if(mine)File.Delete(file);return;}
            if(mine&&Linked(file,true))return;
            if(!mine&&File.Exists(file))throw new IOException(L.T("Ярлык с таким именем уже занят. Измените его имя в автозагрузке."));
            Platform.EnsureNormal(file);Directory.CreateDirectory(Path.GetDirectoryName(file));
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{
                    link.TargetPath=Platform.Exe;link.Arguments=Arguments;link.WorkingDirectory=Path.GetDirectoryName(Platform.Exe);
                    link.Description=L.T("Музыка на панели задач · Click'n'Win");link.Save();
                }finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
            if(!Linked(file,true))throw new IOException(L.T("Не удалось проверить ярлык музыкальной панели."));
        }
        internal static string Change(bool on){
            if(!on){
                SetLink(Link,false);Signal("Stop",true);
                for(int i=0;i<60&&Active;i++)Thread.Sleep(60);
                if(Active)throw new IOException(L.T("Музыкальная панель не ответила. Автозапуск выключен."));
                return L.T("Музыкальная панель и её автозапуск выключены.");
            }
            bool existed=Linked(Link,false),started=false;
            try{
                if(!Active){
                    using(var child=Process.Start(new ProcessStartInfo(Platform.Exe,Arguments){UseShellExecute=false})){
                        for(int i=0;i<120&&!Active&&!child.HasExited;i++)Thread.Sleep(75);
                        if(!Active)throw new IOException(L.T("Музыкальная панель не запустилась. Проверьте журнал действий."));
                        started=true;
                    }
                }
                SetLink(Link,true);
                if(!Login())throw new IOException(L.T("Windows отключила этот ярлык. Включите Click'n'Win Music в разделе «Автозагрузка»."));
                return InTray?L.T("Нет места на панели задач. Управление доступно в трее через значок Click'n'Win."):L.T("Плеер включён. Нажмите на обложку для выбора источника.");
            }catch{
                if(!existed)SetLink(Link,false);
                if(started)Signal("Stop",true);
                throw;
            }
        }
        internal static void Disable(){SetLink(Link,false);Signal("Stop",true);}
        internal static int Run(Application app){
            bool owner;
            using(var mutex=new Mutex(true,Prefix+"Instance",out owner)){
                if(!owner)return 0;
                using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Stop"))
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Ready"))
                using(var fallback=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Fallback")){
                    stop.Reset();ready.Reset();fallback.Reset();
                    app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                    var bar=new MusicWindow();app.MainWindow=bar;
                    try{
                        // WinRT refresh and UIA resume on the dispatcher only after its loop has started.
                        app.Dispatcher.BeginInvoke(new Action(()=>bar.Start(stop,ready,fallback)));
                        return app.Run();
                    }finally{ready.Reset();bar.Dispose();mutex.ReleaseMutex();}
                }
            }
        }
    }
}

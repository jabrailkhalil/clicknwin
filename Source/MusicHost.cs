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
        static readonly LoginComponent Startup=new LoginComponent(Link,Arguments,L.T("Музыка на панели задач · Click’n’Win"));
        internal static bool Linked(string file,bool current){return Startup.Linked(file,current);}
        internal static bool Login(){return Startup.Login()||ServiceLogin.Has("music")&&ServiceLogin.Enabled;}
        internal static bool OlderCopy {get{return Active&&Linked(Link,false)&&!Linked(Link,true);}}
        internal static string Upgrade(){
            if(!OlderCopy)return Change(true);
            Signal("Stop",true);
            for(int i=0;i<60&&Active;i++)Thread.Sleep(60);
            if(Active)throw new IOException(L.S("Плеер не ответил. Ярлык оставлен.","The widget did not respond. Startup shortcut retained.","播放器无响应。已保留启动快捷方式。"));
            Thread.Sleep(180);
            return Change(true);
        }
        internal static void SetLink(string file,bool on){Startup.SetLink(file,on);}
        static MusicWindow widget;
        static Mutex ownerLock;
        static EventWaitHandle exit,readyFlag,altFlag;
        internal static bool Hosted{get{return widget!=null;}}
        internal static void OpenMenu(){if(widget!=null)widget.ControlsMenu();}
        internal static void EndHosted(){
            if(ownerLock==null)return;
            var old=widget;widget=null;
            if(old!=null)old.Dispose();
            if(readyFlag!=null){readyFlag.Reset();readyFlag.Dispose();readyFlag=null;}
            if(altFlag!=null){altFlag.Reset();altFlag.Dispose();altFlag=null;}
            if(exit!=null){exit.Dispose();exit=null;}
            ownerLock.ReleaseMutex();ownerLock.Dispose();ownerLock=null;
        }
        static void Attach(){
            if(widget!=null||Active)return;
            bool first;
            ownerLock=new Mutex(true,Prefix+"Instance",out first);
            if(!first){ownerLock.Dispose();ownerLock=null;return;}
            try{
                exit=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Stop");
                readyFlag=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Ready");
                altFlag=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Fallback");
                exit.Reset();readyFlag.Reset();altFlag.Reset();
                widget=new MusicWindow();
                widget.HostStop=EndHosted;
                widget.Start(exit,readyFlag,altFlag);
            }catch{EndHosted();throw;}
        }
        internal static void Resume(){
            if(Active)return;
            var shell=Shell.Resident;
            if(shell!=null){
                shell.Dispatcher.Invoke(new Action(Attach));
                for(int i=0;i<120&&!Active;i++)Thread.Sleep(75);
            }else{
                using(var child=Process.Start(new ProcessStartInfo(Platform.Exe,Arguments){UseShellExecute=false}))
                    for(int i=0;i<120&&!Active&&!child.HasExited;i++)Thread.Sleep(75);
            }
            if(!Active){Signal("Stop",true);throw new IOException(L.T("Музыкальная панель не запустилась. Проверьте журнал действий."));}
        }
        internal static string Change(bool on){
            if(!on){
                Disable();
                for(int i=0;i<60&&Active;i++)Thread.Sleep(60);
                if(Active)throw new IOException(L.T("Музыкальная панель не ответила. Автозапуск выключен."));
                return L.T("Музыкальная панель и её автозапуск выключены.");
            }
            bool started=!Active;
            try{
                Resume();ServiceLogin.Change("music",true);
                return L.S("Плеер включён. Обложка открывает выбранное приложение.","Player enabled. Click the cover to open your player.","播放器已启用。点击封面可打开所选播放器。");
            }catch{
                if(started)Signal("Stop",true);
                throw;
            }
        }
        internal static void Disable(){ServiceLogin.Change("music",false);Signal("Stop",true);}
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

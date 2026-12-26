using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Clicknwin {
    internal static class ExplorerRefresh {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr w,uint msg,IntPtr wp,IntPtr lp,uint flags,uint deadline,out UIntPtr result);
        delegate bool EnumProc(IntPtr w,IntPtr p);
        [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc e,IntPtr p);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder text,int n);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int n);
        static IntPtr Tray {get{return FindWindow("Shell_TrayWnd",null);}}
        static bool HasFileDialog(){
            var ids=new HashSet<int>();
            int session=Process.GetCurrentProcess().SessionId;
            foreach(var p in Process.GetProcessesByName("explorer"))using(p){
                try{if(p.SessionId==session)ids.Add(p.Id);}catch(InvalidOperationException){}
            }
            bool busy=false;
            EnumWindows(delegate(IntPtr w,IntPtr ignored){
                uint id; GetWindowThreadProcessId(w,out id);
                if(ids.Contains((int)id)){
                    var s=new StringBuilder(160);GetClassName(w,s,s.Capacity);
                    string cls=s.ToString();
                    if(cls=="OperationStatusWindow" || cls=="#32770")busy=IsWindowVisible(w);
                    // Explorer can keep an empty progress host after the operation is over.
                    if(!busy && cls=="OperationStatusWindow"){
                        s.Clear();GetWindowText(w,s,s.Capacity);busy=s.ToString().Contains("%");
                    }
                }
                return !busy;
            },IntPtr.Zero);
            return busy;
        }
        static void Release(object value){
            if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);
        }
        static int Windows(List<string> paths){
            dynamic shell=null,windows=null;int refreshed=0;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                windows=shell.Windows();
                int count=windows.Count;
                for(int i=0;i<count;i++){
                    dynamic w=null,document=null,folder=null,self=null;
                    try{
                        w=windows.Item(i);
                        if(w==null || !String.Equals(Path.GetFileName((string)w.FullName),"explorer.exe",StringComparison.OrdinalIgnoreCase))continue;
                        if(paths==null){w.Refresh();refreshed++;continue;}
                        document=w.Document;folder=document.Folder;self=folder.Self;
                        string p=(string)self.Path;
                        if(!String.IsNullOrEmpty(p) && (p.StartsWith("::{") || Path.IsPathRooted(p)))paths.Add(p);
                    }catch(COMException){}catch(Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
                    finally{Release(self);Release(folder);Release(document);Release(w);}
                }
            }finally{Release(windows);Release(shell);}
            return refreshed;
        }
        internal static List<string> Locations(){
            var paths=new List<string>();Windows(paths);return paths;
        }
        internal static string RefreshOpenWindows(){
            Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
            return L.T("Проводник получил уведомление об изменении значков. Обновлено открытых окон: ")+Windows(null)+".";
        }
        static bool Ping(IntPtr w){
            UIntPtr ignored;
            return w!=IntPtr.Zero && SendMessageTimeout(w,0,IntPtr.Zero,IntPtr.Zero,0x23,400,out ignored)!=IntPtr.Zero;
        }
        internal static int ReadyShell(){
            IntPtr tray=Tray,desktop=GetShellWindow(),second=FindWindow("Shell_SecondaryTrayWnd",null);
            if(tray==IntPtr.Zero || desktop==IntPtr.Zero)return 0;
            uint task,host;GetWindowThreadProcessId(tray,out task);GetWindowThreadProcessId(desktop,out host);
            if(task==0 || task!=host || !Ping(tray) || !Ping(desktop) || (second!=IntPtr.Zero && !Ping(second)))return 0;
            return (int)task;
        }
        static bool WaitReady(int limit){
            var timer=Stopwatch.StartNew();
            do{
                int id=ReadyShell();
                Thread.Sleep(220);
                if(id!=0 && ReadyShell()==id)return true;
            }while(timer.ElapsedMilliseconds<limit);
            return false;
        }
        internal static bool MayLaunch(bool previousExited,bool trayPresent,bool desktopPresent){
            return previousExited && !trayPresent && !desktopPresent;
        }
        static bool Vacant(Process old){
            return MayLaunch(old.HasExited,Tray!=IntPtr.Zero,GetShellWindow()!=IntPtr.Zero);
        }
        static bool NewExplorerInSession(int session,DateTime since){
            bool starting=false;
            foreach(var p in Process.GetProcessesByName("explorer"))using(p){
                try{if(p.SessionId==session && p.StartTime.ToUniversalTime()>=since)starting=true;}
                catch(InvalidOperationException){}catch(Win32Exception){starting=true;}
            }
            return starting;
        }
        static void Recover(Process old,ExplorerRestart restart,int session,DateTime since){
            // A missing taskbar alone is not proof of process exit. Never race
            // Winlogon, a delayed shutdown or another shell currently starting up.
            if(!old.HasExited && !old.WaitForExit(3000)){
                if(WaitReady(2500))return;
                if(!old.HasExited)throw new IOException(L.T("Предыдущий Проводник ещё не завершился. Откройте Диспетчер задач (Ctrl + Shift + Esc) и выберите «Проводник → Перезапустить»."));
            }
            if(Vacant(old) && !NewExplorerInSession(session,since)){
                int code=restart.Restart();
                if(WaitReady(code==0?18000:3000))return;
                // A successful Restart Manager call can skip an elevated process.
                // Only attempt one manual launch when no replacement has appeared.
                if(Vacant(old) && !NewExplorerInSession(session,since) && Vacant(old)){
                    using(var shell=Process.Start(new ProcessStartInfo(Path.Combine(Platform.Win,"explorer.exe")){
                        UseShellExecute=false,WorkingDirectory=Platform.Win})){}
                }
            }
            if(!WaitReady(14000))
                throw new IOException(L.T("Windows не подтвердила запуск рабочего стола и панели задач. Проверьте Проводник в Диспетчере задач (Ctrl + Shift + Esc)."));
        }
        static void Reopen(List<string> paths){
            if(paths.Count==0)return;
            var active=new HashSet<string>(Locations(),StringComparer.OrdinalIgnoreCase);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            try{
                foreach(string path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
                    if(active.Contains(path))continue;
                    if(path.StartsWith("::{") || Directory.Exists(path))shell.ShellExecute(path,"","","open",4);
                }
            }finally{Release(shell);}
        }
        internal static string Rebuild(){return RebuildCore(false);}
        internal static string RefreshArrows(){return RebuildCore(true);}
        static string RebuildCore(bool iconsOnly){
            using(var gate=new Mutex(false,@"Local\clicknwin.ExplorerRefresh")){
                bool entered;
                try{entered=gate.WaitOne(0);}catch(AbandonedMutexException){entered=true;}
                if(!entered)throw new IOException(L.T("Проводник уже обновляется."));
                try{return RebuildLocked(iconsOnly);}finally{gate.ReleaseMutex();}
            }
        }
        static string RebuildLocked(bool iconsOnly){
            int oldId=ReadyShell();
            if(oldId==0)throw new IOException(L.T("Панель задач или рабочий стол не отвечают. Перезапуск отменён."));
            if(HasFileDialog())throw new IOException(L.T("В Проводнике открыт диалог или выполняется операция с файлами. Завершите её и повторите обновление."));
            var paths=Locations();
            var translucent=TrayApp.ById("ttb");
            string activeTTB=translucent.RunningFile();
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\Windows\Explorer");
            Platform.EnsureNormal(dir);
            var files=Directory.GetFiles(dir,"iconcache*.db").Concat(iconsOnly?new string[0]:Directory.GetFiles(dir,"thumbcache*.db"))
                .Concat(new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IconCache.db")}).ToArray();
            var moved=new List<string>();var locked=new List<string>();
            string suffix=".clicknwin-"+Guid.NewGuid().ToString("N");
            int error;
            using(var old=Process.GetProcessById(oldId))
            using(var manager=new ExplorerRestart(old)){
                if(HasFileDialog() || old.HasExited || ReadyShell()!=oldId)throw new IOException(L.T("Состояние Проводника изменилось. Повторите после завершения операций с файлами."));
                int session=old.SessionId;DateTime since=DateTime.UtcNow;
                try{
                    error=manager.Shutdown();
                    if(error==0 && old.WaitForExit(15000)){
                        foreach(string file in files){
                            if(!Vacant(old)){locked.Add(L.T("Проводник уже запустился"));break;}
                            try{
                                Platform.EnsureNormal(file);
                                if(!File.Exists(file))continue;
                                File.Move(file,file+suffix);moved.Add(file+suffix);
                            }catch(IOException){locked.Add(Path.GetFileName(file));}catch(UnauthorizedAccessException){locked.Add(Path.GetFileName(file));}
                        }
                    }else if(error==0)error=1460;
                }finally{Recover(old,manager,session,since);}
            }
            foreach(string path in moved){try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
            if(error!=0)throw new IOException(L.T("Сброс кэша пропущен. ")+new Win32Exception(error).Message);
            Thread.Sleep(1100);Reopen(paths);
            if(activeTTB!=null && translucent.RunningFile()==null)
                translucent.Start(new TrayInfo{App=translucent,Path=activeTTB,IsStore=translucent.Store},true);
            if(locked.Count!=0)throw new IOException(L.T("Проводник отвечает. Не удалось обновить весь кэш. ")+String.Join(", ",locked)+".");
            return L.T("Рабочий стол и панель задач отвечают. Обновлено файлов кэша: ")+moved.Count+L.T(". Папок до обновления: ")+paths.Count+".";
        }
    }
}

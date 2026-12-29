using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Clicknwin {
    // Two explicit login commands keep existing opacity users out of the opt-in XAML mode.
    internal static class TaskbarEngine {
        internal const string Command="--clear-taskbar",GlassCommand="--glass-taskbar";
        static readonly string Prefix=@"Local\ClicknWin.ClearTaskbar."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value+".";
        internal static readonly string LoginFile=Brand.StartupLink(Environment.GetFolderPath(Environment.SpecialFolder.Startup)," Taskbar.lnk");
        static LoginComponent Startup {get{return new LoginComponent(LoginFile,Command,Brand.DisplayName+" · "+Title);}}
        internal static string Title{get{return L.S("Прозрачность панели задач","Taskbar transparency","任务栏透明度");}}
        static bool Signal(string name,bool set){
            EventWaitHandle ev;
            if(!EventWaitHandle.TryOpenExisting(Prefix+name,out ev))return false;
            using(ev)return set?ev.Set():ev.WaitOne(0);
        }
        internal static void RefreshStyle(){try{Signal("Update",true);}catch(UnauthorizedAccessException){}}
        internal static bool Active {get{return Signal("Ready",false);}}
        static LoginComponent GlassLogin {get{return new LoginComponent(LoginFile,GlassCommand,Brand.DisplayName+" · "+Title);}}
        internal static bool GlassActive {get{return Signal("Glass",false);}}
        internal static bool Enabled {get{return Active||Startup.Login()||GlassLogin.Login()||ServiceLogin.Enabled&&(ServiceLogin.Has("glass")||ServiceLogin.Has("soft"));}}
        static void StopCurrent(){
            Signal("Stop",true);
            var own=session;
            for(int i=0;i<80&&(Active||own!=null&&!own.Done);i++)Thread.Sleep(60);
            if(Active)throw new IOException(L.S("Панель не ответила.","Taskbar did not respond.","任务栏未响应。"));
        }
        // Explorer's COM appearance service binds its proxy to the first STA.
        // Keep this apartment alive when the user turns the effect off and on.
        sealed class Session {
            internal volatile bool Done;
            internal Exception Error;
        }
        static readonly object hostGate=new object();
        static Session session;
        static System.Windows.Threading.Dispatcher apartment;
        static System.Windows.Threading.Dispatcher GetApartment(){
            lock(hostGate){
                if(apartment==null){
                    using(var prepared=new ManualResetEvent(false)){
                        var worker=new Thread(new ThreadStart(()=>{
                            apartment=System.Windows.Threading.Dispatcher.CurrentDispatcher;
                            prepared.Set();
                            System.Windows.Threading.Dispatcher.Run();
                        })){IsBackground=true,Name=Brand.DisplayName+" Taskbar"};
                        worker.SetApartmentState(ApartmentState.STA);worker.Start();prepared.WaitOne();
                    }
                }
                return apartment;
            }
        }
        static void StartMode(bool glass){
            glass=Platform.Windows.UseGlass(glass);
            if(Shell.Resident!=null){
                var current=new Session();
                var worker=GetApartment();
                session=current;
                worker.BeginInvoke(new Action(()=>{
                    try{Run(glass);}catch(Exception e){current.Error=e;Shell.HostError(Title,e);}
                    finally{current.Done=true;}
                }));
                for(int i=0;i<(glass?550:75)&&!Active&&!current.Done;i++)Thread.Sleep(80);
                if(!Active||GlassActive!=glass){
                    if(!current.Done)Signal("Stop",true);
                    if(current.Error!=null)throw new IOException(Explain(current.Error));
                    throw new IOException(L.S("Панель недоступна. Повторите после загрузки рабочего стола.","Wait for the desktop to load, then retry.","请在桌面加载后重试。"));
                }
                return;
            }
            using(var child=Process.Start(new ProcessStartInfo(Platform.Exe,glass?GlassCommand:Command){UseShellExecute=false,CreateNoWindow=true})){
                for(int i=0;i<(glass?550:75)&&!Active&&!child.HasExited;i++)Thread.Sleep(80);
                if(!Active||GlassActive!=glass){
                    if(!child.HasExited)Signal("Stop",true);
                    throw new IOException(L.S("Windows не подтвердила настройку панели. Проверьте журнал и версию Проводника.",
                        "Windows did not confirm the taskbar change. Check the log and the Explorer version.","Windows 未确认任务栏更改，请查看日志及资源管理器版本。"));
                }
            }
        }
        static string Explain(Exception e){
            var issue=e.GetBaseException();
            if(issue.HResult==unchecked((int)0x8000000E))
                return L.S("Фоном управляет другая запущенная копия. Закройте её из трея и повторите.","Another copy controls the background. Exit it from the tray and retry.","请先从托盘退出正在控制背景的其他实例。");
            return L.S("Не удалось изменить фон. ","Unable to change the background. ","无法更改背景。")+issue.Message;
        }
        static readonly object transitions=new object();
        internal static void Resume(bool glass){lock(transitions)if(!Active&&(session==null||session.Done))StartMode(glass);}
        internal static void EndHosted(){
            var current=session;
            if(current!=null&&!current.Done){
                Signal("Stop",true);
                for(int i=0;i<60&&!current.Done;i++)Thread.Sleep(30);
            }
            if(apartment!=null)apartment.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Background);
        }
        internal static string Change(bool on){return SwitchMode(on,false);}
        internal static string SwitchMode(bool on,bool glass){lock(transitions)return Switch(on,Platform.Windows.UseGlass(glass));}
        static string Switch(bool on,bool glass){
            if(!on){
                StopCurrent();
                ServiceLogin.Change("soft",false);
                return L.S("Обычный фон панели восстановлен.","Restored the original taskbar.","已恢复原始任务栏。");
            }
            if(glass){
                if(!TaskbarWindows.Modern)throw new PlatformNotSupportedException();
                using(TaskbarGlass.VerifiedLibrary()){}
            }
            bool switching=(Active||session!=null&&!session.Done)&&GlassActive!=glass,started=false;
            try{
                if(switching)StopCurrent();
                if(!Active){
                    if(session!=null&&!session.Done)StopCurrent();
                    if(switching)Thread.Sleep(170);StartMode(glass);started=true;
                }
                ServiceLogin.Change(glass?"glass":"soft",true);
                if(!ServiceLogin.Enabled)return L.S("Прозрачность включена до выхода. Автозагрузка выключена.","Effect enabled for this session. Startup is off.","本次会话已启用效果，自动启动已关闭。");
                return L.S("Прозрачность включена. Запуск при входе настроен.","Taskbar transparency enabled at login.","已启用任务栏透明度并设置为登录时启动。");
            }catch{
                if(started)StopCurrent();
                if(switching&&!Active){Thread.Sleep(170);StartMode(!glass);}
                throw;
            }
        }
        internal static int Run(bool glass){
            glass=Platform.Windows.UseGlass(glass);
            bool created;
            using(var owner=new Mutex(true,Prefix+"Owner",out created)){
                if(!created)return 0;
                using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Stop"))
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Ready"))
                using(var mode=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"Glass"))
                using(var update=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+"Update"))
                using(var desktop=new TaskbarWindows(glass)){
                    stop.Reset();ready.Reset();if(glass)mode.Set();else mode.Reset();
                    try{
                        int absent=0;bool running=false;
                        while(!stop.WaitOne(0)){
                            bool applied;
                            try{applied=desktop.Sync();}
                            catch(Exception ex){
                                // Retain a working session across Explorer restart, log prolonged disconnects once.
                                // Library integrity and access errors are not recoverable by reconnecting.
                                bool stale=ex is COMException||ex is IOException&&!(ex is FileNotFoundException)&&!(ex is DirectoryNotFoundException)
                                    ||ex is ArgumentException||ex is System.ComponentModel.Win32Exception;
                                if(!stale||!running&&absent>=10)throw;
                                if(absent==6)Shell.HostError(Title,ex);
                                desktop.Dispose();applied=false;
                            }
                            if(applied){running=true;absent=0;ready.Set();}
                            else {ready.Reset();if(++absent>=40&&!running)return 1;}
                            if(WaitHandle.WaitAny(new WaitHandle[]{stop,update},applied?1900:absent<10?450:3000)==0)break;
                        }
                        return 0;
                    }finally{desktop.Dispose();mode.Reset();ready.Reset();}
                }
            }
        }
    }

    internal sealed class TaskbarWindows : IDisposable {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int Style(IntPtr handle,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW",SetLastError=true)] static extern int SetStyle(IntPtr handle,int index,int value);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr handle,uint key,byte opacity,uint flags);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr handle,out uint key,out byte opacity,out uint flags);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr handle,uint message,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr handle,ref AccentData data);
        [StructLayout(LayoutKind.Sequential)] struct AccentData {public int Key;public IntPtr Contents;public int Size;}
        const int Extended=-20,Layered=0x80000;
        internal const byte Opacity=194;
        readonly Dictionary<IntPtr,uint> windows=new Dictionary<IntPtr,uint>();
        static uint ProcessId(IntPtr h){
            uint id;return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out id)!=0?id:0;
        }
        internal static bool Modern {get{return Platform.Windows.XamlTaskbar;}}
        static bool Ours(IntPtr handle){
            byte opacity;uint flags,key;
            return (Style(handle,Extended)&Layered)!=0&&GetLayeredWindowAttributes(handle,out key,out opacity,out flags)&&flags==2&&opacity==Opacity;
        }
        internal static bool ApplyOpacity(IntPtr handle){
            int old=Style(handle,Extended);
            if((old&Layered)!=0)return false; // Do not take over another tool's layered window.
            if(SetStyle(handle,Extended,old|Layered)==0&&Marshal.GetLastWin32Error()!=0)return false;
            if(SetLayeredWindowAttributes(handle,0,Opacity,2)&&Ours(handle))return true;
            SetStyle(handle,Extended,Style(handle,Extended)&~Layered);
            return false;
        }
        internal static void ResetOpacity(IntPtr handle){
            if(!Ours(handle))return;
            SetLayeredWindowAttributes(handle,0,255,2);
            SetStyle(handle,Extended,Style(handle,Extended)&~Layered);
        }
        static bool ClearClassic(IntPtr handle){
            var data=new AccentData{Key=19,Contents=Marshal.AllocHGlobal(16),Size=16};
            try{Marshal.Copy(new[]{2,2,0,0},0,data.Contents,4);return SetWindowCompositionAttribute(handle,ref data);}
            finally{Marshal.FreeHGlobal(data.Contents);}
        }
        readonly TaskbarGlass glass;
        internal TaskbarWindows(bool useGlass=false){if(Platform.Windows.UseGlass(useGlass))glass=new TaskbarGlass();}
        internal bool Sync(){
            uint shell=ProcessId(GetShellWindow());
            if(glass!=null&&shell!=0&&FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Shell_TrayWnd",null)!=IntPtr.Zero)glass.Ensure();
            var alive=new HashSet<IntPtr>();
            bool primary=false;
            if(shell!=0)foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
                IntPtr handle=IntPtr.Zero;
                while((handle=FindWindowEx(IntPtr.Zero,handle,cls,null))!=IntPtr.Zero){
                    if(ProcessId(handle)!=shell||!alive.Add(handle))break;
                    uint current;
                    bool known=windows.TryGetValue(handle,out current)&&current==shell;
                    // Reapply opacity only if Explorer rebuilt the window or reset its style.
                    bool ok;
                    if(glass!=null){glass.Paint(handle);ok=true;}
                    else ok=Modern?((known&&Ours(handle))||ApplyOpacity(handle)):ClearClassic(handle);
                    if(!ok)continue;
                    windows[handle]=shell;
                    if(cls=="Shell_TrayWnd")primary=true;
                }
            }
            foreach(var handle in windows.Keys.Where(h=>!alive.Contains(h)).ToArray())Release(handle);
            return primary;
        }
        void Release(IntPtr h){
            if(glass==null&&ProcessId(h)==windows[h]){
                if(Modern)ResetOpacity(h);
                else PostMessage(h,0x031E,IntPtr.Zero,IntPtr.Zero);
            }
            windows.Remove(h);
        }
        public void Dispose(){foreach(var handle in windows.Keys.ToArray())Release(handle);if(glass!=null)glass.Dispose();}
    }
}

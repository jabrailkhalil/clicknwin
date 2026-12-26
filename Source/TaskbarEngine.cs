using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Clicknwin {
    // The independently signed upstream application runs as an ordinary user process.
    // The only owned login entry is a visible shortcut to the portable binary.
    internal static class TaskbarEngine {
        const string Sha="7C0007CC1A1A1F6A3124FEE3551FC3653A301D3162AEBA78ED9ECF4CDD16AEA3";
        internal static string Root {get{return Path.Combine(Platform.UserStore,@"Programs\TranslucentTB-2026.4");}}
        internal static string Target {get{return Path.Combine(Root,"TranslucentTB.exe");}}
        internal static string Config {get{return Path.Combine(Root,"settings.json");}}
        static string Startup=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        internal static string Link {get{
            string legacy=Path.Combine(Startup,"Click and Win · Панель задач.lnk");
            return File.Exists(legacy)?legacy:Brand.StartupLink(Startup," · Панель задач.lnk");
        }}
        internal static bool Supported {get{return Platform.Build>=22000&&
            !String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),"ARM64",StringComparison.OrdinalIgnoreCase);}}
        internal static bool Owned(string path){return String.Equals(path,Target,StringComparison.OrdinalIgnoreCase);}
        internal static bool Local(TrayInfo item){return Owned(item.RunningPath)||!item.Running&&!item.IsStore&&(item.Path==null||Owned(item.Path));}
        static string Settings(){
            string[] modes={"desktop","visible_window","maximized_window","start_opened","search_opened","task_view_opened","battery_saver"};
            return "{\"hide_tray\":true,\"disable_saving\":true,"+String.Join(",",modes.Select(m=>"\""+m+"_appearance\":{"+
                (m=="desktop"?"":"\"enabled\":true,")+"\"accent\":\"clear\",\"color\":\"#00000000\",\"show_line\":false,\"show_peek\":false}"))+"}";
        }
        internal static void Prepare(){
            Platform.EnsureNormal(Root);
            var zip=Platform.Resource("TranslucentTB.zip");
            if(PortableApps.Digest(zip)!=Sha)throw new IOException(L.T("Повреждён комплект TranslucentTB 2026.4."));
            Directory.CreateDirectory(Root);
            using(var files=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read)){
                foreach(var entry in files.Entries){
                    if(entry.Name.Length==0)continue;
                    string path=Path.GetFullPath(Path.Combine(Root,entry.FullName));
                    if(!path.StartsWith(Root+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(L.T("Путь за пределами каталога."));
                    Platform.EnsureNormal(path);
                    using(var input=entry.Open())using(var bytes=new MemoryStream()){
                        input.CopyTo(bytes);var content=bytes.ToArray();
                        if(!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(content))Platform.AtomicWrite(path,content);
                        if(!File.ReadAllBytes(path).SequenceEqual(content))throw new IOException(L.T("Не удалось проверить ")+entry.Name);
                    }
                }
            }
            Platform.AtomicWrite(Path.Combine(Root,"LICENSE.md"),Platform.Resource("TranslucentTB-LICENSE.md"));
            Platform.AtomicWrite(Config,Encoding.UTF8.GetBytes(Settings()));
            if(!Transparency.IsClear(Config))throw new IOException(L.T("Не подтверждена прозрачность панели."));
        }
        internal static bool HasLink(){
            if(!File.Exists(Link))return false;
            Platform.EnsureNormal(Link);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(Link);
                try{return Owned((string)link.TargetPath)&&String.IsNullOrEmpty((string)link.Arguments);}
                finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        internal static bool AtLogin(){
            if(!HasLink()||!File.Exists(Target))return false;
            byte[] state=Registry.GetValue(@"HKEY_CURRENT_USER\"+Platform.Explorer+@"\StartupApproved\StartupFolder",Path.GetFileName(Link),null) as byte[];
            return state==null||state.Length==0||(state[0]&1)==0;
        }
        internal static void Login(bool on){
            bool mine=HasLink();
            if(!on){if(mine)File.Delete(Link);return;}
            if(mine&&AtLogin())return;
            if(File.Exists(Link)&&!mine)throw new IOException(L.T("В автозагрузке уже есть другой ярлык с этим именем."));
            if(!mine){
                Platform.EnsureNormal(Link);Directory.CreateDirectory(Startup);
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                try{
                    dynamic link=shell.CreateShortcut(Link);
                    try{
                        link.TargetPath=Target;link.WorkingDirectory=Root;
                        link.Description=L.T("Прозрачная панель задач · TranslucentTB для Click'n'Win");link.Save();
                    }finally{Marshal.FinalReleaseComObject(link);}
                }finally{Marshal.FinalReleaseComObject(shell);}
            }
            if(!AtLogin()){
                if(!mine&&HasLink())File.Delete(Link);
                throw new IOException(L.T("Windows отключила запуск панели. Откройте «Автозагрузка» и включите его."));
            }
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr handle,out int process);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr handle,uint message,IntPtr wp,IntPtr lp);
        static IntPtr Window(int pid){
            int actual=0;var h=FindWindow("TrayWindow","TranslucentTB");
            if(h!=IntPtr.Zero)GetWindowThreadProcessId(h,out actual);
            return actual==pid?h:IntPtr.Zero;
        }
        static void CloseLocal(){
            int session=Process.GetCurrentProcess().SessionId;
            foreach(var p in Process.GetProcessesByName("TranslucentTB"))using(p){
                if(p.SessionId!=session||!Owned(p.MainModule.FileName))continue;
                var h=Window(p.Id);
                if(h==IntPtr.Zero||!PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero)||!p.WaitForExit(6000))
                    throw new IOException(L.T("TranslucentTB не подтвердил завершение. Повторите после выхода из приложения."));
            }
        }
        internal static string Change(TrayInfo info,bool on){
            if(!Local(info)){
                bool added=false;
                try{
                    if(on&&!info.Automatic){TrayStartup.Change(info.App,true);added=true;}
                    string result=Transparency.Change(info,on);
                    if(!on&&info.ExistingLink!=null&&!TrayStartup.External(info))TrayStartup.Change(info.App,false);
                    return result+(on?L.T(" Запуск при входе включён."):"");
                }catch{if(added)try{TrayStartup.Change(info.App,false);}catch{}throw;}
            }
            if(!on){
                CloseLocal();Login(false);
                return L.T("Панель Windows восстановлена. Ярлык автозапуска убран.");
            }
            if(!Supported)throw new IOException(L.T("Переносимая панель доступна в Windows 11 x64."));
            if(!Owned(info.RunningPath)&&info.App.RunningFile()!=null)throw new IOException(L.T("Уже работает другая копия TranslucentTB. Обновите состояние клавишей F5."));
            bool existed=HasLink();
            Prepare();Login(true);
            try{
                if(!info.Running)using(var p=Process.Start(new ProcessStartInfo(Target){UseShellExecute=true,WorkingDirectory=Root})){
                    for(int i=0;i<60&&!p.HasExited&&Window(p.Id)==IntPtr.Zero;i++)Thread.Sleep(150);
                    Thread.Sleep(500);
                    if(p.HasExited||Window(p.Id)==IntPtr.Zero||!Owned(p.MainModule.FileName))throw new IOException(L.T("Не удалось запустить компонент панели. Проверьте совместимость Windows и сообщения TranslucentTB."));
                }
            }catch{if(!existed)Login(false);throw;}
            return L.T("Панель прозрачная. При входе будет запускаться только компонент TranslucentTB.");
        }
    }
}

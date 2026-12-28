using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Clicknwin {
    // Per process, never persisted. A portable copy can move between Windows releases.
    internal sealed class WindowsProfile {
        internal readonly int Build,Revision;
        internal WindowsProfile(int build,int revision){Build=build;Revision=Math.Max(0,revision);}
        internal bool IsWindows10 {get{return Build>=10240&&Build<22000;}}
        internal bool IsWindows11 {get{return Build>=22000;}}
        internal bool XamlTaskbar {get{return Build>=22621;}}
        internal bool UseGlass(bool requested){return requested&&XamlTaskbar;}
        bool AtLeast(int build,int revision){return Build>build||Build==build&&Revision>=revision;}

        internal bool Supports(string id,int minimum=0){
            // Explorer's classic and XAML taskbars acquired these settings separately.
            switch(id){
                case "taskbar-small":return IsWindows10||AtLeast(26100,4484);
                case "endtask":case "hide-gallery":return AtLeast(22621,2361);
                case "taskbar-separate":return IsWindows10||AtLeast(22621,2361);
                case "seconds":return IsWindows10&&Build>=14393||AtLeast(22621,1778);
                default:return Build>=minimum;
            }
        }
        internal static WindowsProfile Detect(){
            // ProductName can still say Windows 10 after an upgrade to Windows 11.
            int build=Environment.OSVersion.Version.Build,revision=0,value;
            try{
                using(var info=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")){
                    if(info!=null){
                        if(Int32.TryParse(Convert.ToString(info.GetValue("CurrentBuildNumber")),out value)&&value>=10240)build=value;
                        Int32.TryParse(Convert.ToString(info.GetValue("UBR")),out revision);
                    }
                }
            }catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
            return new WindowsProfile(build,revision);
        }
    }

    internal static class Platform {
        internal const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
        internal const string Advanced = Explorer + @"\Advanced";
        internal const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        internal static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        internal static readonly string SystemDir = Environment.SystemDirectory;
        internal static readonly string AppDir=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        internal static readonly bool Portable=File.Exists(Path.Combine(AppDir,"portable.txt"));
        internal static readonly string UserStore=Portable?Path.Combine(AppDir,"Data"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"clicknwin");
        internal static readonly string MachineStore = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"clicknwin");
        internal static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        internal static readonly Encoding Oem = Encoding.GetEncoding((int)GetOEMCP());
        internal static bool Admin { get { using(var id=WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); } }
        internal static readonly WindowsProfile Windows=WindowsProfile.Detect();
        internal static int Build {get{return Windows.Build;}}
        internal static string WindowsName {
            get {
                const string key=@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
                string n=Convert.ToString(Registry.GetValue(key,"ProductName","Windows"));
                if(Windows.IsWindows11) n=n.Replace("Windows 10","Windows 11");
                return n+"  "+Convert.ToString(Registry.GetValue(key,"DisplayVersion",""));
            }
        }
        internal static string SystemExe(string name) { return Path.Combine(SystemDir,name); }
        internal static string Quote(string value) {
            if(value.IndexOf('"')>=0) throw new ArgumentException(L.T("Недопустимый символ в пути."));
            int trailing=value.Length-value.TrimEnd('\\').Length;
            return "\""+value+new string('\\',trailing)+"\"";
        }
        internal static void Open(string target,string args=null) {
            Process.Start(new ProcessStartInfo(target,args ?? "") {UseShellExecute=true});
        }
        internal static void EnsureNormal(string path) {
            for(string current=Path.GetFullPath(path); current!=null; current=Path.GetDirectoryName(current)){
                if((File.Exists(current)||Directory.Exists(current)) && (File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException(L.T("Путь проходит через ссылку или точку подключения: ")+current);
            }
        }
        internal static void AtomicWrite(string path, byte[] bytes) {
            EnsureNormal(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        internal static byte[] Resource(string name) {
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){
                if(src==null)throw new FileNotFoundException(L.T("Ресурс сборки не найден: ")+name);
                using(var dest=new MemoryStream()){src.CopyTo(dest);return dest.ToArray();}
            }
        }
        internal static string Known(string guid) {
            Guid id=new Guid(guid); IntPtr value;
            int hr=SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out value);
            if(hr<0)return null;
            try{return Marshal.PtrToStringUni(value);}finally{Marshal.FreeCoTaskMem(value);}
        }
        internal static string Size(long bytes) {
            string[] units={L.T("Б"),L.T("КБ"),L.T("МБ"),L.T("ГБ"),L.T("ТБ")};
            double n=bytes; int i=0;
            while(n>=1024 && i<units.Length-1){n/=1024;i++;}
            return n.ToString(i==0?"0":"0.#")+" "+units[i];
        }
        internal static void Notify(string topic) {
            UIntPtr result; SendMessageTimeout(new IntPtr(0xffff),0x1a,UIntPtr.Zero,topic,2,160,out result);
            SHChangeNotify(0x08000000,0, null,IntPtr.Zero);
        }
        internal static void Updated(string dir) {
            SHChangeNotify(0x2000,5,dir,IntPtr.Zero);
            string parent=Path.GetDirectoryName(dir);
            if(parent!=null)SHChangeNotify(0x1000,5,parent,IntPtr.Zero);
        }
        internal static int Dword(string path,string name,int fallback) {
            object obj=Registry.GetValue(@"HKEY_CURRENT_USER\"+path,name,null);
            return obj==null?fallback:Convert.ToInt32(obj);
        }
        internal static void SetDword(string path,string name,int value) {
            using(var k=Registry.CurrentUser.CreateSubKey(path)) k.SetValue(name,value,RegistryValueKind.DWord);
            if(Dword(path,name,~value)!=value)throw new IOException(L.T("Windows не подтвердила запись ")+name+".");
        }
        [StructLayout(LayoutKind.Sequential,Size=32)] private struct ShellState {public uint Bits;}
        internal static bool ShellFlag(uint mask) {
            var s=new ShellState(); SHGetSetSettings(ref s,mask,false);return (s.Bits&mask)!=0;
        }
        internal static void SetShellFlag(uint mask,bool value) {
            var s=new ShellState {Bits=value?mask:0};SHGetSetSettings(ref s,mask,true);
            if(ShellFlag(mask)!=value)throw new IOException(L.T("Проводник не подтвердил изменение."));
            Notify("ShellState");
        }
        static readonly Dictionary<string,BitmapSource> icons=new Dictionary<string,BitmapSource>();
        internal static BitmapSource AssetIcon(string key,int pixels=96) {
            string id=key+"|"+pixels;
            BitmapSource cached;
            lock(icons)if(icons.TryGetValue(id,out cached))return cached;
            using(var s=new MemoryStream(Resource(key+".ico"))){
                var decoder=new IconBitmapDecoder(s,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var frame=decoder.Frames.OrderBy(f=>Math.Abs(f.PixelWidth-pixels)).ThenByDescending(f=>f.Format.BitsPerPixel).First();
                frame.Freeze();
                lock(icons){
                    if(icons.Count>=32)icons.Clear();
                    icons[id]=frame;
                }
                return frame;
            }
        }
        internal static string IniGet(string file,string key) {
            const string missing="\x01";var b=new StringBuilder(512);
            if(GetPrivateProfileString(".ShellClassInfo",key,missing,b,b.Capacity,file)==b.Capacity-1){
                b=new StringBuilder(32768);
                GetPrivateProfileString(".ShellClassInfo",key,missing,b,b.Capacity,file);
            }
            string value=b.ToString();return value==missing?null:value;
        }
        internal static void IniWrite(string file,string name,string value) {
            if(!WritePrivateProfileString(".ShellClassInfo",name,value,file))throw new Win32Exception();
        }
        internal static CommandResult Command(string name,string args,bool utf16=false) {
            string exe=SystemExe(name);
            if(!File.Exists(exe))throw new FileNotFoundException(L.T("В этой Windows нет ")+name);
            // PnPUtil writes redirected text in the Windows ANSI code page. PowerCfg and DISM use OEM.
            var encoding=utf16?Encoding.Unicode:name.Equals("pnputil.exe",StringComparison.OrdinalIgnoreCase)?Encoding.Default:Oem;
            var psi=new ProcessStartInfo(exe,args) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=encoding,StandardErrorEncoding=encoding,WorkingDirectory=SystemDir};
            using(var p=Process.Start(psi)){
                var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
                p.WaitForExit();Task.WaitAll(stdout,stderr);
                string msg=(stdout.Result+"\r\n"+stderr.Result).Trim().Replace("\0","");
                return new CommandResult{Code=p.ExitCode,Text=msg};
            }
        }
        [DllImport("kernel32.dll")]private static extern uint GetOEMCP();
        [DllImport("shell32.dll")]private static extern int SHGetKnownFolderPath(ref Guid r,uint flags,IntPtr token,out IntPtr path);
        [DllImport("shell32.dll")]private static extern void SHGetSetSettings(ref ShellState state,uint mask,bool set);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] internal static extern void SHChangeNotify(int change,uint flags,string path,IntPtr other);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern IntPtr SendMessageTimeout(IntPtr w,int msg,UIntPtr wp,string lp,int flags,uint ms,out UIntPtr result);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]private static extern uint GetPrivateProfileString(string s,string k,string d,StringBuilder b,int n,string file);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]private static extern bool WritePrivateProfileString(string s,string k,string value,string file);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]internal static extern bool SystemParametersInfo(uint action,uint param,string value,uint flags);
    }
    internal class CommandResult {
        public int Code; public string Text;
        public string Checked() {
            if(Code!=0 && Code!=3010) throw new InvalidOperationException(L.T("Код ")+Code+". "+Text);
            return (Code==3010?L.T("Для завершения требуется перезагрузка.\r\n"):"")+Text;
        }
    }
}


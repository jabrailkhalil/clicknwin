using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Clicknwin {
    internal class TempFile {
        public string Path;public long Length;public DateTime Modified;
    }
    internal class TempScan {
        public readonly List<TempFile> Files=new List<TempFile>(); public int Skipped;
        public long Bytes {get{return Files.Sum(f=>f.Length);}}
        internal static string Root {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp");}}
        internal static TempScan Scan(string root){return Inspect(root,false);}
        internal static string CacheRoot(string id){
            if(id=="edge-cache")return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"Microsoft\EdgeUpdate\Download");
            if(id=="windows-cache")return Path.Combine(Platform.Win,@"SoftwareDistribution\Download");
            throw new ArgumentException(L.T("Неизвестный каталог кэша."));
        }
        internal static TempScan Inspect(string root,bool updateCache){
            var scan=new TempScan();var queue=new Stack<string>(); Platform.EnsureNormal(root);
            if(!Directory.Exists(root))return scan;
            queue.Push(root);DateTime limit=DateTime.UtcNow.AddDays(-7);
            while(queue.Count>0){
                string dir=queue.Pop();
                try{
                    Platform.EnsureNormal(dir);
                    foreach(var item in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
                        if((item.Attributes&(FileAttributes.System|FileAttributes.ReparsePoint))!=0)continue;
                        if((item.Attributes&FileAttributes.Directory)!=0){queue.Push(item.FullName);continue;}
                        var info=(FileInfo)item;
                        if((info.Attributes&FileAttributes.ReadOnly)!=0||info.LastWriteTimeUtc>=limit||
                            (!updateCache && !(info.Extension.Equals(".tmp",StringComparison.OrdinalIgnoreCase)||info.Extension.Equals(".temp",StringComparison.OrdinalIgnoreCase))))continue;
                        scan.Files.Add(new TempFile {Path=info.FullName,Length=info.Length,Modified=info.LastWriteTimeUtc});
                    }
                }catch(UnauthorizedAccessException){scan.Skipped++;}catch(IOException){scan.Skipped++;}
            }
            return scan;
        }
        internal string Digest(){
            var list=Files.OrderBy(f=>f.Path,StringComparer.Ordinal).Select(f=>f.Path+"\0"+f.Length+"\0"+f.Modified.Ticks);
            using(var sha=System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.Unicode.GetBytes(String.Join("\r\n",list)))).Replace("-","");
        }
        internal static string CleanCache(string target,string digest){
            string root=CacheRoot(target);
            string[] busy=target=="edge-cache"?new[]{"MicrosoftEdgeUpdate","MicrosoftEdgeUpdateCore"}:new[]{"MoUsoCoreWorker","TiWorker","SetupHost","wuauclt"};
            if(busy.Any(n=>Process.GetProcessesByName(n).Length>0))throw new IOException(L.T("Сейчас работает средство обновления. Повторите после завершения."));
            var scan=Inspect(root,true);
            if(scan.Digest()!=digest)throw new IOException(L.T("Список файлов изменился. Повторите сканирование."));
            return scan.Clean(root);
        }
        internal string Clean(string root){
            string prefix=Path.GetFullPath(root).TrimEnd('\\')+"\\";
            int removed=0,skip=0;long bytes=0;
            foreach(var entry in Files){
                try{
                    string path=Path.GetFullPath(entry.Path);
                    if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException(L.T("Путь вне временной папки."));
                    Platform.EnsureNormal(path);var f=new FileInfo(path);
                    if(!f.Exists||f.Length!=entry.Length||f.LastWriteTimeUtc!=entry.Modified||
                        (f.Attributes&(FileAttributes.ReadOnly|FileAttributes.System|FileAttributes.ReparsePoint))!=0){skip++;continue;}
                    f.Delete();removed++;bytes+=entry.Length;
                }catch(UnauthorizedAccessException){skip++;}catch(IOException){skip++;}
            }
            return L.T("Удалено файлов: ")+removed+" ("+Platform.Size(bytes)+L.T("). Пропущено: ")+skip+".";
        }
    }
    internal class PowerPlan {
        public Guid Id;public string Name; public bool Active;
        [DllImport("powrprof.dll")]static extern uint PowerEnumerate(IntPtr root,IntPtr scheme,IntPtr sub,uint access,uint i,out Guid buffer,ref uint size);
        [DllImport("powrprof.dll")]static extern uint PowerReadFriendlyName(IntPtr root,ref Guid scheme,IntPtr sub,IntPtr setting,byte[] buffer,ref uint size);
        [DllImport("powrprof.dll")]static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr guid);
        [DllImport("powrprof.dll")]static extern uint PowerSetActiveScheme(IntPtr root,ref Guid scheme);
        [DllImport("kernel32.dll")]static extern IntPtr LocalFree(IntPtr p);
        public override string ToString(){return Name+(Active?L.T("  ·  активна"):"");}
        internal static List<PowerPlan> All(){
            IntPtr p;uint err=PowerGetActiveScheme(IntPtr.Zero,out p);if(err!=0)throw new Win32Exception((int)err);
            Guid active;try{active=(Guid)Marshal.PtrToStructure(p,typeof(Guid));}finally{LocalFree(p);}
            var plans=new List<PowerPlan>();
            for(uint i=0;;i++){
                uint size=16;Guid guid;err=PowerEnumerate(IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,16,i,out guid,ref size);
                if(err==259)break;if(err!=0)throw new Win32Exception((int)err);
                size=0;PowerReadFriendlyName(IntPtr.Zero,ref guid,IntPtr.Zero,IntPtr.Zero,null,ref size);
                byte[] bytes=new byte[size];err=PowerReadFriendlyName(IntPtr.Zero,ref guid,IntPtr.Zero,IntPtr.Zero,bytes,ref size);
                plans.Add(new PowerPlan{Id=guid,Name=err==0?Encoding.Unicode.GetString(bytes).TrimEnd('\0'):guid.ToString(),Active=guid==active});
            }
            return plans;
        }
        internal void Activate(){
            uint err=PowerSetActiveScheme(IntPtr.Zero,ref Id);if(err!=0)throw new Win32Exception((int)err);
            if(!All().Any(p=>p.Id==Id&&p.Active))throw new IOException(L.T("Активная схема не изменилась."));
        }
    }
    internal static class PinWindows {
        const int Id=0x4914;
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int cx,int cy,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder name,int n);
        internal static bool Enabled;
        internal static void Enable(IntPtr window,bool value){
            if(value==Enabled)return;
            if(value && !RegisterHotKey(window,Id,0x4002,0x20))throw new Win32Exception(Marshal.GetLastWin32Error(),L.T("Ctrl + Пробел уже занято. Освободите сочетание и повторите."));
            if(!value)UnregisterHotKey(window,Id);Enabled=value;
        }
        internal static string Toggle(){
            IntPtr target=GetForegroundWindow();var cls=new StringBuilder(160);GetClassName(target,cls,160);
            if(target==IntPtr.Zero||target==GetShellWindow()||new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd"}.Contains(cls.ToString()))
                throw new InvalidOperationException(L.T("Сначала выберите окно приложения."));
            bool pinned=(GetWindowLong(target,-20)&8)!=0;
            if(!SetWindowPos(target,new IntPtr(pinned?-2:-1),0,0,0,0,0x13))throw new Win32Exception();
            if(((GetWindowLong(target,-20)&8)!=0)==pinned)throw new IOException(L.T("Windows не изменила положение окна. Проверьте права приложения."));
            return pinned?L.T("Закрепление снято."):L.T("Окно закреплено.");
        }
    }
    internal static class LockOwners {
        [StructLayout(LayoutKind.Sequential)]internal struct Unique {public uint Id;public System.Runtime.InteropServices.ComTypes.FILETIME Start;}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]internal struct Info {
            public Unique Proc;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string Service;
            public uint Type,Status,Session;
            [MarshalAs(UnmanagedType.Bool)]public bool Restartable;
        }
        [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]internal static extern int RmStartSession(out uint handle,int flags,StringBuilder key);
        [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]static extern int RmRegisterResources(uint handle,uint count,string[] names,uint n2,IntPtr apps,uint n3,IntPtr services);
        [DllImport("rstrtmgr.dll")]internal static extern int RmGetList(uint handle,out uint needed,ref uint count,[In,Out] Info[] list,out uint reasons);
        [DllImport("rstrtmgr.dll")]internal static extern int RmEndSession(uint handle);
        internal static string Find(string path){
            var all=Owners(path);
            return all.Length==0?L.T("Restart Manager не обнаружил приложений, удерживающих этот файл."):
                String.Join("\r\n",all.Select(v=>v.Name+"  ·  PID "+v.Proc.Id));
        }
        internal static List<Tuple<string,int,long>> Windows(string path){
            var result=new List<Tuple<string,int,long>>();
            foreach(var owner in Owners(path)){
                if(owner.Type!=1 || owner.Proc.Id==Process.GetCurrentProcess().Id)continue;
                try{using(var p=Process.GetProcessById((int)owner.Proc.Id)){
                    long start=((long)owner.Proc.Start.dwHighDateTime<<32)|(uint)owner.Proc.Start.dwLowDateTime;
                    if(p.SessionId==Process.GetCurrentProcess().SessionId && p.MainWindowHandle!=IntPtr.Zero && p.StartTime.ToFileTimeUtc()==start)
                        result.Add(Tuple.Create(owner.Name,p.Id,start));
                }}catch(Win32Exception){}catch(InvalidOperationException){}catch(ArgumentException){}
            }
            return result;
        }
        static Info[] Owners(string path){
            uint session;int e=RmStartSession(out session,0,new StringBuilder(33));if(e!=0)throw new Win32Exception(e);
            try{
                e=RmRegisterResources(session,1,new[]{path},0,IntPtr.Zero,0,IntPtr.Zero);if(e!=0)throw new Win32Exception(e);
                uint needed,count=0,flags;Info[] items=null;
                for(int attempt=0;attempt<5;attempt++){
                    e=RmGetList(session,out needed,ref count,items,out flags);
                    if(e==0)break;if(e!=234)throw new Win32Exception(e);
                    count=needed;items=new Info[count];
                }
                if(e!=0)throw new Win32Exception(e);
                return count==0?new Info[0]:items.Take((int)count).ToArray();
            }finally{RmEndSession(session);}
        }
    }
    internal static class ContextMenu {
        internal static string PathFor(bool copy){return (copy?@"Software\Classes\AllFilesystemObjects\shell\clicknwin.copy":@"Software\Classes\Directory\shell\clicknwin.folder");}
        internal static bool Active(bool copy){
            using(var key=ShellCommands.User.OpenSubKey(PathFor(copy)+@"\command")){
                return key!=null && String.Equals(key.GetValue("") as string,Command(copy),StringComparison.OrdinalIgnoreCase);
            }
        }
        static string Command(bool copy){return Platform.Quote(Platform.Exe)+(copy?" --copy-path \"%1\"":" --folder \"%1\"");}
        internal static void Set(bool copy,bool value){
            string path=PathFor(copy);
            if(value){
                using(var root=ShellCommands.User.CreateSubKey(path)){
                    ShellCommands.Style(root);
                    root.SetValue("",copy?"Скопировать полный путь":"Синий значок папки");
                    root.SetValue("Icon",Platform.Quote(Platform.Exe)+",0");
                    using(var k=root.CreateSubKey("command"))k.SetValue("",Command(copy));
                }
            }else if(Active(copy)){
                using(var root=ShellCommands.User.OpenSubKey(path)){
                    if(root.GetSubKeyNames().Any(n=>n!="command"))throw new IOException(L.T("Другие команды в разделе ")+path+".");
                }
                ShellCommands.User.DeleteSubKey(path+@"\command",false);
                ShellCommands.User.DeleteSubKey(path,false);
            }
            if(Active(copy)!=value)throw new IOException(L.T("Команда меню не изменилась."));
            if(ShellCommands.User==Registry.CurrentUser)Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
        }
    }
    internal static class InstalledApps {
        internal static string List(){
            var rows=new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            using(var root=RegistryKey.OpenBaseKey(hive,view))
            using(var apps=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")){
                if(apps==null)continue;
                foreach(string id in apps.GetSubKeyNames())using(var app=apps.OpenSubKey(id)){
                    if(app==null)continue;string title=app.GetValue("DisplayName") as string;
                    if(String.IsNullOrWhiteSpace(title)||Convert.ToString(app.GetValue("SystemComponent"))=="1")continue;
                    rows.Add(title+"    "+Convert.ToString(app.GetValue("DisplayVersion")));
                }
            }
            return L.T("Зарегистрировано программ: ")+rows.Count+"\r\n\r\n"+String.Join("\r\n",rows);
        }
    }
}


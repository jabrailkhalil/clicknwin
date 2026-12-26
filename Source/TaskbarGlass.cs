using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Clicknwin {
    // Opt-in client of the signed TranslucentTB 2026.4 ExplorerTAP taskbar
    // renderer. The original component, license and source accompany this build.
    // Only the Windows shell's own taskbar can be used, never a caller-supplied target.
    internal sealed class TaskbarGlass : IDisposable {
        const string Digest="EE4051D9E1805DC9B940CAA77816423F9CBA31A9F9B5EA51DB840405D365D19C";
        [ComImport,Guid("5bcf9150-c28a-4ef2-913c-4c3ea2f5ead0"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarAppearanceService {
            void SetTaskbarAppearance(IntPtr taskbar,int brush,uint color);
            void SetTaskbarBlur(IntPtr taskbar,uint color,float blur);
            void ReturnTaskbarToDefaultAppearance(IntPtr taskbar);
            void SetTaskbarBorderVisibility(IntPtr taskbar,[MarshalAs(UnmanagedType.Bool)]bool visible);
            void RestoreAllTaskbarsToDefault();
            void RestoreAllTaskbarsToDefaultWhenProcessDies(uint pid);
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
        [DllImport("ExplorerTAP.dll",EntryPoint="InjectExplorerTAP",ExactSpelling=true,PreserveSig=false)]
        static extern void ConnectTaskbar(IntPtr taskbar,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out ITaskbarAppearanceService service);
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
        internal static FileStream VerifiedLibrary(){
            var path=Path.Combine(Path.GetDirectoryName(Platform.Exe),"ExplorerTAP.dll");
            Platform.EnsureNormal(path);
            var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            try{
                using(var hash=SHA256.Create()){
                    if(file.Length!=575920||BitConverter.ToString(hash.ComputeHash(file)).Replace("-","")!=Digest)
                        throw new InvalidDataException(L.S("Проверка ExplorerTAP.dll не пройдена.","ExplorerTAP.dll integrity check failed.","ExplorerTAP.dll 完整性检查失败。"));
                }
                return file;
            }catch{file.Dispose();throw;}
        }
        static uint Owner(IntPtr handle){
            uint id;return handle!=IntPtr.Zero&&GetWindowThreadProcessId(handle,out id)!=0?id:0;
        }
        ITaskbarAppearanceService service;
        FileStream library;
        uint shell;
        internal void Ensure(){
            var primary=FindWindow("Shell_TrayWnd",null);
            uint id=Owner(GetShellWindow());
            if(id==0||Owner(primary)!=id)throw new IOException(L.S("Панель задач недоступна.","The taskbar is unavailable.","任务栏不可用。"));
            if(service!=null&&shell==id)return;
            Dispose();
            using(var explorer=Process.GetProcessById((int)id))
            using(var current=Process.GetCurrentProcess()){
                if(explorer.SessionId!=current.SessionId||
                    !String.Equals(explorer.MainModule.FileName,Path.Combine(Platform.Win,"explorer.exe"),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Windows Explorer");
                library=VerifiedLibrary();
                Guid iid=typeof(ITaskbarAppearanceService).GUID;
                ITaskbarAppearanceService appearance;
                ConnectTaskbar(primary,ref iid,out appearance);
                try{appearance.RestoreAllTaskbarsToDefaultWhenProcessDies((uint)current.Id);}
                catch{Marshal.ReleaseComObject(appearance);throw;}
                service=appearance;shell=id;
            }
        }
        internal void Paint(IntPtr taskbar){
            if(service==null||Owner(taskbar)!=shell||Owner(GetShellWindow())!=shell)return;
            var style=PanelStyle.Read();
            if(style.Effect==2)service.SetTaskbarBlur(taskbar,style.Color,style.Radius/3f);
            else service.SetTaskbarAppearance(taskbar,style.Effect==3?0:1,style.Color);
            service.SetTaskbarBorderVisibility(taskbar,style.Line);
        }
        public void Dispose(){
            if(service!=null){
                try{if(Owner(GetShellWindow())==shell)service.RestoreAllTaskbarsToDefault();}
                catch(COMException){}finally{Marshal.ReleaseComObject(service);service=null;shell=0;}
            }
            if(library!=null){library.Dispose();library=null;}
        }
    }
}
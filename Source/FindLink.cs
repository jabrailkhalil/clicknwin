using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Clicknwin {
    internal static class FindLink {
        const string Switch="--find";
        // A separate shell identity keeps pinned search shortcuts and the
        // main window in different taskbar groups, despite sharing an EXE.
        const string Identity="ClicknWin.Tools.FileSearch";
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string id);
        [StructLayout(LayoutKind.Sequential,Pack=4)]
        struct PropertyKey {internal Guid Format;internal uint Id;}
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct Value {
            [FieldOffset(0)]internal ushort Type;
            [FieldOffset(8)]internal IntPtr Text;
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore {
            void GetCount(out uint count);
            void GetAt(uint index,out PropertyKey key);
            void GetValue(ref PropertyKey key,out Value value);
            void SetValue(ref PropertyKey key,ref Value value);
            void Commit();
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value value);
        static bool OurShortcut(string path,string command,string identity){
            var current=(StartupList.IShellLinkW)new StartupList.ShellLink();
            try{
                ((IPersistFile)current).Load(path,0);
                var args=new StringBuilder(32768);
                current.GetArguments(args,args.Capacity);
                if(args.ToString()!=command)return false;
                var key=new PropertyKey{Format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=5};
                Value value;
                ((IPropertyStore)current).GetValue(ref key,out value);
                try{return value.Type==31&&Marshal.PtrToStringUni(value.Text)==identity;}
                finally{PropVariantClear(ref value);}
            }finally{Marshal.FinalReleaseComObject(current);}
        }
        static void SetIdentity(object link,string identity){
            var properties=(IPropertyStore)link;
            var key=new PropertyKey{Format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=5};
            var value=new Value{Type=31,Text=Marshal.StringToCoTaskMemUni(identity)};
            try{properties.SetValue(ref key,ref value);properties.Commit();}
            finally{Marshal.FreeCoTaskMem(value.Text);}
        }
        internal static void IdentifyUninstaller(){
            Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID("ClicknWin.Tools.Uninstaller"));
        }
        internal static int Run(Application app){
            Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(Identity));
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ClickNWin.Find."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value,out first)){
                if(!first){signal.Set();return 0;}
                var win=new FindWindow(null);
                var listener=ThreadPool.RegisterWaitForSingleObject(signal,(state,timeout)=>{
                    if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(win.BringForward));
                },null,Timeout.Infinite,false);
                try{return app.Run(win);}
                finally{listener.Unregister(null);}
            }
        }
        internal static string Create(string folder,string exe,string store){
            return CreateTool(folder,exe,store,false);
        }
        internal static string CreateTool(string folder,string exe,string store,bool uninstall){
            string command=uninstall?"--uninstall":Switch;
            string identity=uninstall?"ClicknWin.Tools.Uninstaller":Identity;
            string label=uninstall?Brand.DisplayName+" Uninstaller":Brand.SearchName;
            string link=Path.Combine(folder,label+".lnk");
            string previous=Path.Combine(folder,Brand.LegacyName+" Search.lnk");
            // Explorer caches each overlay size by icon path, even after a shortcut update.
            string ico=Path.Combine(store,"Icons",uninstall?"Uninstaller.ico":"FileSearch-v3.ico");
            Platform.EnsureNormal(link);Platform.EnsureNormal(ico);
            if(!File.Exists(exe)||!Directory.Exists(folder))throw new FileNotFoundException();
            string stage=Path.Combine(folder,Guid.NewGuid().ToString("N")+".lnk");
            try{
                // Migrate only shortcuts bearing our AppUserModelID and --find.
                // Keep third-party links and all pinned copies untouched.
                if(!uninstall&&!File.Exists(link)&&File.Exists(previous)){
                    Platform.EnsureNormal(previous);
                    if(OurShortcut(previous,command,identity))File.Move(previous,link);
                }
                bool update=File.Exists(link)&&!IsLink(link,exe,ico,command);
                if(update&&!OurShortcut(link,command,identity))
                    throw new IOException(L.S("Уже есть другой ярлык с этим именем.","Another shortcut already uses this name.","已有同名快捷方式。"));
                Platform.AtomicWrite(ico,SpaceArt.IconBytes(uninstall?"uninstall":"search"));
                if(update||!File.Exists(link)){
                    var file=(StartupList.IShellLinkW)new StartupList.ShellLink();
                    try{
                        file.SetPath(exe);file.SetArguments(command);file.SetWorkingDirectory(Path.GetDirectoryName(exe));
                        file.SetIconLocation(ico,0);file.SetDescription(uninstall?label:SpaceView.FindTitle);
                        SetIdentity(file,identity);
                        ((IPersistFile)file).Save(stage,true);
                    }finally{Marshal.FinalReleaseComObject(file);}
                    if(!IsLink(stage,exe,ico,command))throw new IOException(L.S("Не удалось проверить ярлык.","Could not verify the shortcut.","无法验证快捷方式。"));
                    if(update){
                        Platform.EnsureNormal(link);
                        if(!OurShortcut(link,command,identity))throw new IOException(L.S("Ярлык изменился.","The shortcut has changed.","快捷方式已更改。"));
                        File.Replace(stage,link,null);
                    }else File.Move(stage,link);
                }
                Platform.SHChangeNotify(0x2000,0x0005,link,IntPtr.Zero);
                return link;
            }finally{
                if(File.Exists(stage))File.Delete(stage);
            }
        }
        static bool IsLink(string file,string exe,string ico,string command){
            var current=(StartupList.IShellLinkW)new StartupList.ShellLink();
            try{
                ((IPersistFile)current).Load(file,0);
                var value=new StringBuilder(32768);
                current.GetPath(value,value.Capacity,IntPtr.Zero,4);
                if(!String.Equals(value.ToString(),exe,StringComparison.OrdinalIgnoreCase))return false;
                value.Clear();current.GetArguments(value,value.Capacity);
                if(value.ToString()!=command)return false;
                int index;
                value.Clear();current.GetIconLocation(value,value.Capacity,out index);
                return index==0&&String.Equals(value.ToString(),ico,StringComparison.OrdinalIgnoreCase);
            }finally{Marshal.FinalReleaseComObject(current);}
        }
    }
}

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
        // Keep a stable ID for the dedicated Search launcher. Explorer may
        // still resolve the old ID to the original cliknwin.exe Start entry.
        const string Identity="ClicknWin.Search.Desktop";
        const string LegacyIdentity="ClicknWin.Tools.FileSearch";
        // Prefer the matching standalone binary from this bundle. A single-file
        // copy can still open exactly the same search UI through --find.
        internal static string Target {
            get{
                string self=typeof(Program).Assembly.Location;
                string tool=Path.Combine(Platform.AppDir,Brand.SearchExe);
                if(!File.Exists(tool))tool=Path.Combine(Platform.AppDir,Brand.PreviousSearchExe);
                if(String.Equals(self,tool,StringComparison.OrdinalIgnoreCase)||!File.Exists(tool))return self;
                try{
                    Platform.EnsureNormal(tool);
                    var assembly=System.Reflection.AssemblyName.GetAssemblyName(tool);
                    if(assembly.Name=="cliknwin.Search"&&assembly.Version==typeof(Program).Assembly.GetName().Version)return tool;
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(BadImageFormatException){}
                return self;
            }
        }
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
        static bool OwnedLink(string path,string command,string identity){
            return OurShortcut(path,command,identity)||
                (identity==Identity&&command==Switch&&OurShortcut(path,command,LegacyIdentity));
        }
        static void SetIdentity(object link,string identity){
            var properties=(IPropertyStore)link;
            SetProperty(properties,5,identity);properties.Commit();
        }
        static void SetProperty(IPropertyStore properties,uint id,string text){
            var key=new PropertyKey{Format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=id};
            var value=new Value{Type=31,Text=Marshal.StringToCoTaskMemUni(text)};
            try{properties.SetValue(ref key,ref value);}
            finally{Marshal.FreeCoTaskMem(value.Text);}
        }
        [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
        static extern void SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IPropertyStore store);
        // WPF's HWND icon is independent of the pinned group's icon. For the
        // latter the shell expects a resource ID in an EXE, not its icon index.
        const int SearchResource=32512; // RT_GROUP_ICON emitted by both C# search launchers
        static bool Dedicated(string exe){
            string name=Path.GetFileName(exe);
            return name.Equals(Brand.PreviousSearchExe,StringComparison.OrdinalIgnoreCase)||
                   name.Equals(Brand.SearchExe,StringComparison.OrdinalIgnoreCase)||
                   name.Equals("ClickNSearch.exe",StringComparison.OrdinalIgnoreCase);
        }
        static string SearchResourcePath(string exe){
            if(Dedicated(exe))return exe+",-"+SearchResource;
            // A standalone copy of the main utility has its own W icon.
            // Keep the search group distinct even without the search launcher.
            string ico=Path.Combine(Platform.UserStore,"Icons","FileSearch-v3.ico");
            Platform.EnsureNormal(ico);
            if(!File.Exists(ico)||new FileInfo(ico).Length==0)
                Platform.AtomicWrite(ico,SpaceArt.ShortcutIcon());
            return ico+",0";
        }
        internal static void IdentifyWindow(Window window){
            // A warm index can be hosted by the tray process. Give this HWND
            // its own taskbar group and relaunch verb before the first Show.
            IPropertyStore store=null;
            try{
                var iid=typeof(IPropertyStore).GUID;
                SHGetPropertyStoreForWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle,ref iid,out store);
                string exe=Target;
                SetProperty(store,2,Platform.Quote(exe)+" "+Switch);
                SetProperty(store,4,Brand.SearchName);
                try{SetProperty(store,3,SearchResourcePath(exe));}
                catch(IOException){}catch(UnauthorizedAccessException){}catch(COMException){}
                SetProperty(store,5,Identity);
            }catch(COMException){}finally{if(store!=null)Marshal.FinalReleaseComObject(store);}
        }
        internal static void IdentifyUninstaller(){
            Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID("ClicknWin.Tools.Uninstaller"));
        }
        internal static async System.Threading.Tasks.Task<bool?> TryPin(){
            try{
                var taskbar=Windows.UI.Shell.TaskbarManager.GetDefault();
                if(taskbar==null||!taskbar.IsPinningAllowed)return null;
                if(await WinOperation.Wait(taskbar.IsCurrentAppPinnedAsync(),3000))return true;
                var window=Application.Current.MainWindow;
                if(window==null||!window.IsActive)return null;
                return await WinOperation.Wait(taskbar.RequestPinCurrentAppAsync(),120000);
            }catch(Exception){return null;} // Unavailable on some unpackaged or older Windows builds.
        }
        internal sealed class Session:IDisposable {
            // Both executables in one bundle share an index. Another bundle
            // (including an installed release in the tray) must not intercept it.
            static string ChannelFor(string directory){
                string path=Path.GetFullPath(directory).TrimEnd('\\').ToUpperInvariant();
                using(var hash=System.Security.Cryptography.SHA256.Create()){
                    string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path)),0,16).Replace("-","");
                    return @"Local\ClickNWin.Find."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value+"."+key;
                }
            }
            static readonly string Channel=ChannelFor(Platform.AppDir);
            readonly EventWaitHandle signal,request;
            readonly RegisteredWaitHandle listener;
            bool disposed;
            internal readonly bool First;
            // A second hotkey or catalog click should not have to boot the
            // CLR and WPF in another process just to activate the first one.
            internal static bool Wake(bool pin){
                EventWaitHandle active,request;
                try{
                    if(!EventWaitHandle.TryOpenExisting(Channel,out active))return false;
                    using(active){
                        if(pin){
                            if(!EventWaitHandle.TryOpenExisting(Channel+".Pin",out request))return false;
                            using(request)request.Set();
                        }
                        return active.Set();
                    }
                }catch(UnauthorizedAccessException){return false;}
            }
            internal Session(Application app,bool pin,Action<bool> activate,bool notify=true){
                signal=new EventWaitHandle(false,EventResetMode.AutoReset,Channel,out First);
                request=new EventWaitHandle(false,EventResetMode.AutoReset,Channel+".Pin");
                if(!First){
                    // A secondary invocation has no listener. Never keep its
                    // signal handle alive after the real owner exits.
                    try{if(notify){if(pin)request.Set();signal.Set();}}
                    finally{Dispose();}
                    return;
                }
                listener=ThreadPool.RegisterWaitForSingleObject(signal,(state,timeout)=>{
                    if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(()=>{
                        if(!disposed&&!app.Dispatcher.HasShutdownStarted)activate(request.WaitOne(0));
                    }));
                },null,Timeout.Infinite,false);
            }
            public void Dispose(){
                if(disposed)return;
                disposed=true;if(listener!=null)listener.Unregister(null);
                request.Dispose();signal.Dispose();
            }
        }
        internal static int Run(Application app,bool pin=false){
            Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(Identity));
            FindWindow win=null;
            using(var session=new Session(app,pin,activatePin=>{if(activatePin)win.PinSearch();else win.BringForward();})){
                if(!session.First)return 0;
                win=new FindWindow(null);
                if(pin){
                    EventHandler loaded=null;
                    loaded=(s,e)=>{win.ContentRendered-=loaded;win.PinSearch();};
                    win.ContentRendered+=loaded;
                }
                return app.Run(win);
            }
        }
        // Only rename links created by our own pin/desktop action. A foreign
        // Search.lnk, installer links and Windows' private pin store are never replaced.
        static System.Collections.Generic.IEnumerable<string> PreviousLabels(bool uninstall){
            foreach(string brand in Brand.Names){
                if(uninstall){if(brand!=Brand.DisplayName)yield return brand+" Uninstaller";}
                else{yield return "Search ("+brand+")";yield return brand+" Search";}
            }
            if(!uninstall){yield return "Click’n’Search";yield return "Search (Click’n’Search)";}
        }
        static string ShortcutTarget(string path){
            var current=(StartupList.IShellLinkW)new StartupList.ShellLink();
            try{
                ((IPersistFile)current).Load(path,0);
                var target=new StringBuilder(32768);
                current.GetPath(target,target.Capacity,IntPtr.Zero,4);
                return Environment.ExpandEnvironmentVariables(target.ToString());
            }finally{Marshal.FinalReleaseComObject(current);}
        }
        static bool PreviousTool(string target,bool uninstall){
            if(Brand.ReplacedExecutable(target))return true;
            if(!uninstall)foreach(string old in new[]{Brand.PreviousSearchExe,"ClickNSearch.exe"}){
                var path=Path.Combine(Platform.AppDir,old);
                if(String.Equals(path,target,StringComparison.OrdinalIgnoreCase)&&!File.Exists(path))return true;
            }
            return false;
        }
        static void UpgradeToolLink(string folder,string link,string exe,string command,string identity,bool uninstall){
            if(File.Exists(link))return;
            foreach(string name in PreviousLabels(uninstall)){
                string old=Path.Combine(folder,name+".lnk");
                if(!File.Exists(old))continue;
                Platform.EnsureNormal(old);
                try{
                    if(!OwnedLink(old,command,identity))continue;
                    string target=ShortcutTarget(old);
                    if(!String.Equals(target,exe,StringComparison.OrdinalIgnoreCase)&&!PreviousTool(target,uninstall))continue;
                    File.Move(old,link);return;
                }catch(COMException){}catch(InvalidCastException){}
            }
        }
        internal static void UpgradePersonalTools(string folder){
            if(String.IsNullOrEmpty(folder)||!Directory.Exists(folder))return;
            foreach(bool uninstall in new[]{true,false}){
                string command=uninstall?"--uninstall":Switch;
                string identity=uninstall?"ClicknWin.Tools.Uninstaller":Identity;
                string label=uninstall?Brand.DisplayName+" Uninstaller":Brand.SearchName;
                string link=Path.Combine(folder,label+".lnk");
                string exe=uninstall?Platform.Exe:Target;
                UpgradeToolLink(folder,link,exe,command,identity,uninstall);
                Platform.EnsureNormal(link);
                if(!uninstall&&File.Exists(link)&&!OwnedLink(link,command,identity))
                    link=Path.Combine(folder,"Search 2.lnk");
                if(!File.Exists(link))continue;
                Platform.EnsureNormal(link);
                if(OwnedLink(link,command,identity)&&PreviousTool(ShortcutTarget(link),uninstall))
                    CreateTool(folder,exe,Platform.UserStore,uninstall);
            }
        }
        static bool SearchDescription(string path){
            var current=(StartupList.IShellLinkW)new StartupList.ShellLink();
            try{
                ((IPersistFile)current).Load(path,0);
                var value=new StringBuilder(512);
                current.GetDescription(value,value.Capacity);
                return value.ToString()==Brand.SearchName;
            }finally{Marshal.FinalReleaseComObject(current);}
        }
        internal static string Create(string folder,string exe,string store){
            return CreateTool(folder,exe,store,false);
        }
        internal static string CreateTool(string folder,string exe,string store,bool uninstall){
            string command=uninstall?"--uninstall":Switch;
            string identity=uninstall?"ClicknWin.Tools.Uninstaller":Identity;
            string label=uninstall?Brand.DisplayName+" Uninstaller":Brand.SearchName;
            string link=Path.Combine(folder,label+".lnk");
            // Explorer caches each overlay size by icon path, even after a shortcut update.
            string ico=Path.Combine(store,"Icons",uninstall?"Uninstaller.ico":"FileSearch-v3.ico");
            bool custom=false;
            if(!uninstall){
                string styles=Path.Combine(store,"ShortcutIcons","find");
                string pref=Path.Combine(styles,"selected.txt");
                if(File.Exists(pref)&&new FileInfo(pref).Length<=12){
                    Platform.EnsureNormal(pref);
                    string tone=File.ReadAllText(pref);
                    string candidate=Path.Combine(styles,tone+".ico");
                    if(Array.IndexOf(new[]{"blue","mint","violet","rose","amber","gray","white","mono"},tone)>=0&&File.Exists(candidate)){
                        Platform.EnsureNormal(candidate);ico=candidate;custom=true;
                    }
                }
            }
            bool embedded=!uninstall&&!custom&&Dedicated(exe);
            if(embedded)ico=exe;
            Platform.EnsureNormal(link);Platform.EnsureNormal(ico);
            if(!File.Exists(exe)||!Directory.Exists(folder))throw new FileNotFoundException();
            string stage=Path.Combine(folder,Guid.NewGuid().ToString("N")+".lnk");
            try{
                UpgradeToolLink(folder,link,exe,command,identity,uninstall);
                // Keep a foreign or installer-owned shortcut intact. A legacy link
                // without the search AppUserModelID would pin the wrong window.
                if(!uninstall&&File.Exists(link)&&!OwnedLink(link,command,identity)){
                    link=Path.Combine(folder,"Search 2.lnk");
                    Platform.EnsureNormal(link);
                }
                bool existed=File.Exists(link);
                bool update=existed&&(!IsLink(link,exe,ico,command)||!OurShortcut(link,command,identity));
                if(!uninstall&&File.Exists(link)&&!update)update=!SearchDescription(link);
                if(update&&!OwnedLink(link,command,identity))
                    throw new IOException(L.S("Уже есть другой ярлык с этим именем.","Another shortcut already uses this name.","已有同名快捷方式。"));
                if(!custom&&!embedded)Platform.AtomicWrite(ico,SpaceArt.IconBytes(uninstall?"uninstall":"search"));
                if(update||!File.Exists(link)){
                    var file=(StartupList.IShellLinkW)new StartupList.ShellLink();
                    try{
                        file.SetPath(exe);file.SetArguments(command);file.SetWorkingDirectory(Path.GetDirectoryName(exe));
                        file.SetIconLocation(ico,0);file.SetDescription(label);
                        SetIdentity(file,identity);
                        ((IPersistFile)file).Save(stage,true);
                    }finally{Marshal.FinalReleaseComObject(file);}
                    if(!IsLink(stage,exe,ico,command)||!OurShortcut(stage,command,identity))throw new IOException(L.S("Не удалось проверить ярлык.","Could not verify the shortcut.","无法验证快捷方式。"));
                    if(update){
                        Platform.EnsureNormal(link);
                        if(!OwnedLink(link,command,identity))throw new IOException(L.S("Ярлык изменился.","The shortcut has changed.","快捷方式已更改。"));
                        File.Replace(stage,link,null);
                    }else File.Move(stage,link);
                }
                Platform.SHChangeNotify(existed?0x2000:0x0002,0x0005,link,IntPtr.Zero);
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

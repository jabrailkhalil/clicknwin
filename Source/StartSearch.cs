using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Clicknwin {
    // Observe activation of the Windows search surface. Never hook the keyboard
    // or inspect an arbitrary focused edit box. UIA calls run off the UI thread.
    internal sealed class StartSearch:IDisposable {
        delegate void WindowEvent(IntPtr hook,uint type,IntPtr window,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll",SetLastError=true)]
        static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WindowEvent handler,uint process,uint thread,uint flags);
        [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
        [StructLayout(LayoutKind.Explicit,Size=40)]struct Input {
            [FieldOffset(0)]internal uint type;
            [FieldOffset(8)]internal ushort key;
            [FieldOffset(12)]internal uint flags;
        }
        [DllImport("user32.dll")]static extern uint SendInput(uint count,Input[] input,int size);
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out int process);
        [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint access,bool inherit,int id);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder name,ref int length);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
        const uint Foreground=3;
        const string Setting="start-search.txt";
        readonly WindowEvent handler;
        readonly Dispatcher dispatcher;
        readonly Action<IntPtr,int,int> open;
        readonly EventWaitHandle owner;
        IntPtr hook;
        volatile int generation;
        internal static bool Enabled{get{return Choices.Load(Setting).Contains("on");}}
        internal static void Save(bool on){
            var settings=new System.Collections.Generic.HashSet<string>();
            if(on)settings.Add("on");
            Choices.Save(Setting,settings);
        }
        internal static string Title{get{return L.S("Открывать поиск Click’n’Win при вводе в «Пуске»","Open Click’n’Win Search when I type in Start","在开始菜单中输入时打开 Click’n’Win 搜索");}}
        internal StartSearch(Dispatcher dispatcher,Action<IntPtr,int,int> open){
            this.dispatcher=dispatcher;this.open=open;handler=Changed;
            bool first;
            owner=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ClicknWin.StartSearch."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value,out first);
            try{
                if(!first)throw new IOException(L.S("Поиск в «Пуске» уже включён в другой копии Click’n’Win.","Start search is active in another copy of Click’n’Win.","另一个 Click’n’Win 实例已启用开始菜单搜索。"));
                hook=SetWinEventHook(Foreground,Foreground,IntPtr.Zero,handler,0,0,0);
                if(hook==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            }catch{owner.Dispose();throw;}
        }
        public void Dispose(){
            if(hook==IntPtr.Zero)return;
            ++generation;
            UnhookWinEvent(hook);hook=IntPtr.Zero;owner.Dispose();
        }
        internal static bool SystemHost(string path){
            string root=Path.Combine(Platform.Win,"SystemApps")+"\\";
            if(path==null||!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))return false;
            switch(path.Substring(root.Length).ToLowerInvariant()){
                case @"microsoft.windows.search_cw5n1h2txyewy\searchapp.exe":
                case @"microsoft.windows.cortana_cw5n1h2txyewy\searchui.exe":
                case @"microsoftwindows.client.cbs_cw5n1h2txyewy\searchhost.exe":
                case @"microsoft.windows.startmenuexperiencehost_cw5n1h2txyewy\startmenuexperiencehost.exe":
                    return true;
                default:return false;
            }
        }
        static bool Trusted(int pid){
            var process=OpenProcess(0x1000,false,pid);
            if(process==IntPtr.Zero)return false;
            try{
                int length=512;var name=new StringBuilder(length);
                return QueryFullProcessImageName(process,0,name,ref length)&&SystemHost(name.ToString());
            }finally{CloseHandle(process);}
        }
        internal static bool SearchField(string id,string type){
            if(type!="RichEditBox"&&type!="TextBox"&&type!="AutoSuggestBox"&&type!="Edit"&&
               type!="CortanaRichSearchBox"&&type!="Cortana.UI.Views.CortanaRichSearchBox")return false;
            return String.Equals(id,"SearchTextBox",StringComparison.OrdinalIgnoreCase)||
                String.Equals(id,"SearchBox",StringComparison.OrdinalIgnoreCase)||
                String.Equals(id,"SearchBoxTextBox",StringComparison.OrdinalIgnoreCase);
        }
        static bool Interaction(){
            foreach(int key in new[]{1,2,13,16,17,18,27,91,92})if(GetAsyncKeyState(key)<0)return true;
            return false;
        }
        // A shell flyout may keep foreground even after WPF reports IsActive.
        // Only dismiss that verified, still-focused search with a single Escape.
        // Never send the query via simulated typing or the clipboard.
        internal static bool Dismiss(IntPtr source,int pid){
            int active;
            if(IntPtr.Size!=8||Interaction()||GetWindowThreadProcessId(source,out active)==0||active!=pid)return false;
            var pair=new[]{new Input{type=1,key=27},new Input{type=1,key=27,flags=2}};
            return GetForegroundWindow()==source&&SendInput(2,pair,Marshal.SizeOf(typeof(Input)))==2;
        }
        internal static bool Focus(IntPtr target){return GetForegroundWindow()==target||SetForegroundWindow(target);}
        internal static string Read(int pid){
            var edit=AutomationElement.FocusedElement;
            if(edit==null||edit.Current.ProcessId!=pid||edit.Current.ControlType!=ControlType.Edit||
                !SearchField(edit.Current.AutomationId,edit.Current.ClassName)||edit.Current.IsPassword||
                !edit.Current.HasKeyboardFocus||edit.Current.IsOffscreen)return null;
            object pattern;
            if(!edit.TryGetCurrentPattern(ValuePattern.Pattern,out pattern))return null;
            var value=((ValuePattern)pattern).Current;
            string text=value.Value;
            if(value.IsReadOnly||String.IsNullOrWhiteSpace(text)||text.Length>2048||text.IndexOfAny(new[]{'\0','\r','\n'})>=0)return null;
            return text;
        }
        void Changed(IntPtr sender,uint type,IntPtr window,int obj,int child,uint thread,uint time){
            if(hook==IntPtr.Zero||sender!=hook)return;
            // WinEvent is queued. A transient WPF activation may already be
            // stale when delivered. It must not cancel the active handoff.
            int pid;
            if(window==IntPtr.Zero||GetForegroundWindow()!=window||GetWindowThreadProcessId(window,out pid)==0)return;
            int version=++generation;
            Task.Run(()=>Observe(window,pid,version));
        }
        internal bool Active(IntPtr window,int pid,int version){
            int active;
            return generation==version&&GetForegroundWindow()==window&&GetWindowThreadProcessId(window,out active)!=0&&active==pid;
        }
        async Task Observe(IntPtr window,int pid,int version){
            try{
                if(!Active(window,pid,version)||!Trusted(pid))return;
                string previous=null;
                while(Active(window,pid,version)){
                    string text=null;
                    try{text=Read(pid);}
                    catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
                    if(text!=null&&previous==text&&!Interaction()){
                        await dispatcher.InvokeAsync(new Action(()=>{
                            if(Active(window,pid,version))open(window,pid,version);
                        }),DispatcherPriority.Input);
                        return;
                    }
                    previous=text;
                    await Task.Delay(text==null?70:100).ConfigureAwait(false);
                }
            }catch(Exception){/* Windows keeps the query if the host becomes inaccessible. */}
        }
    }

    internal partial class Shell {
        StartSearch startSearch;
        void StartSearchMode(bool on,bool save){
            if(on){
                if(startSearch==null)startSearch=new StartSearch(Dispatcher,FromStart);
                try{
                    // Reserve the shared Search launcher without indexing disks.
                    // If Search is already open separately, leave its session intact.
                    ClaimSearch(false,false);
                    if(save)StartSearch.Save(true);
                }catch{StartSearchMode(false,false);throw;}
            }else{
                if(save)StartSearch.Save(false);
                if(startSearch!=null)startSearch.Dispose();
                startSearch=null;
                if(!searchResident&&quickWindow==null)ReleaseSearch();
            }
        }
        async void FromStart(IntPtr source,int pid,int version){
            var bridge=startSearch;
            if(bridge==null||busy||!IsEnabled||Dispatcher.HasShutdownStarted||StartSearch.GetForegroundWindow()!=source)return;
            bool created=quickWindow==null;
            Window win=null;
            bool sent=false;
            try{
                if(created){
                    if(!ClaimSearch(false,false))return;
                    EnsureFindView();
                    if(StartSearch.GetForegroundWindow()!=source)return;
                    OpenHostedSearch(false);
                }
                win=quickWindow;
                var handle=new WindowInteropHelper(win).Handle;
                // Rendering the first window can take longer than a keystroke.
                // Re-read the field, including fast typing during layout.
                var read=Task.Run(()=>bridge.Active(source,pid,version)?StartSearch.Read(pid):null);
                if(await Task.WhenAny(read,Task.Delay(900))!=read)return;
                string latest=await read;
                if(latest==null||quickWindow!=win||bridge!=startSearch||!bridge.Active(source,pid,version))return;
                if(win.WindowState==WindowState.Minimized)win.WindowState=WindowState.Normal;
                if(!StartSearch.Focus(handle)){
                    if(!bridge.Active(source,pid,version)||!StartSearch.Dismiss(source,pid))return;
                    for(int i=0;i<12&&StartSearch.GetForegroundWindow()==source;i++)await Task.Delay(10);
                    if(bridge!=startSearch||quickWindow!=win||StartSearch.GetForegroundWindow()==source)return;
                    if(!StartSearch.Focus(handle)&&win.IsVisible)win.Activate();
                }
                if(quickWindow!=win||bridge!=startSearch)return;
                fileSearch.StartQuery(latest);
                sent=true;
            }catch(Exception){/* A closing shell surface is not an application error. */}
            finally{
                if(created&&!sent){
                    if(win!=null&&quickWindow==win)win.Close();
                    if(quickWindow==null&&!searchResident)ReleaseSearch();
                }
            }
        }
        FrameworkElement StartSearchOption(){
            string title=StartSearch.Title;
            string hint=L.S("Сначала появится поиск Windows. После короткой паузы Click’n’Win откроет запрос в отдельном окне. Работает, пока приложение открыто или свёрнуто в трей.",
                "Windows Search appears first. After a short pause, Click’n’Win opens your query in a separate window. Works while the app is open or in the tray.",
                "Windows 搜索会先出现。短暂停顿后，Click’n’Win 会在单独的窗口中打开查询。应用打开或在托盘中运行时生效。");
            var box=Choice(title,StartSearch.Enabled);
            box.Content=V.Stack(V.Text(title,14,"Ink",true),V.Text(hint,12,"Muted"));
            box.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            box.Margin=V.M(10,6);
            V.Name(box,"start-search",title);
            AutomationProperties.SetHelpText(box,hint);
            V.OnCheck(box,()=>{
                try{StartSearchMode(Marked(box),true);}
                catch(Exception e){Error(title,e);Render(true);}
            });
            return box;
        }
    }
}

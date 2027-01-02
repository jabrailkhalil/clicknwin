using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Clicknwin {
    internal partial class Shell {
        // Only mouse wheel messages are considered. No keyboard hook and no simulated key presses.
        [StructLayout(LayoutKind.Sequential)]struct MouseDevice{public ushort Page,Usage;public uint Flags;public IntPtr Target;}
        [StructLayout(LayoutKind.Sequential)]struct CursorPoint{public int X,Y;}
        [StructLayout(LayoutKind.Sequential)]struct MouseInput{
            public uint Type,Length;public IntPtr Device,Param;public ushort Flags,Padding,Buttons;public short Delta;
            public uint Raw;public int X,Y;public uint Extra;
        }
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterRawInputDevices(MouseDevice[] devices,uint count,int size);
        [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr h,uint command,out MouseInput data,ref uint size,uint header);
        [DllImport("user32.dll")]static extern bool GetCursorPos(out CursorPoint p);
        [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(CursorPoint point);
        [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,int flag);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder name,int n);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint id,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
        const int QuickId=0x4917;
        int wheelRemainder,quickKey;
        bool wheel;
        bool appVolume=Platform.Windows.IsWindows11&&Choices.Load("wheel-mode.txt").Contains("app");
        static readonly string[] Shortcuts={"","Ctrl + Alt + F","Ctrl + Alt + S","Ctrl + Alt + Space","Ctrl + Shift + F"};
        static readonly uint[] VirtualKeys={0,70,83,32,70};
        static string KeyFile{get{return Path.Combine(Platform.UserStore,"search-key.txt");}}
        internal static int SavedShortcut(){
            int i;if(!File.Exists(KeyFile))return 0;
            Platform.EnsureNormal(KeyFile);
            if(new FileInfo(KeyFile).Length>4||!Int32.TryParse(File.ReadAllText(KeyFile),out i)||i<0||i>=Shortcuts.Length)throw new InvalidDataException(KeyFile);
            return i;
        }
        void BindSearch(int choice,bool save){
            if(choice<0||choice>=Shortcuts.Length)throw new ArgumentException();
            IntPtr h=new WindowInteropHelper(this).EnsureHandle();
            int old=quickKey;
            if(old!=choice){
                if(old!=0)UnregisterHotKey(h,QuickId);
                quickKey=0;
                if(choice!=0&&!RegisterHotKey(h,QuickId,choice==4?0x4006u:0x4003u,VirtualKeys[choice])){
                    int code=Marshal.GetLastWin32Error();
                    if(old!=0)BindSearch(old,false);
                    throw new Win32Exception(code,L.S("Сочетание уже занято.","Shortcut is already in use.","快捷键已被占用。"));
                }
                quickKey=choice;
            }
            if(save)try{Platform.AtomicWrite(KeyFile,Encoding.ASCII.GetBytes(choice.ToString()));}
            catch{BindSearch(old,false);throw;}
        }
        void EnableWheel(bool on,bool save){
            if(on==wheel&&(!save||ServiceLogin.Has("wheel")==on))return;
            var request=new MouseDevice{Page=1,Usage=2,Flags=on?0x100u:1u,Target=on?new WindowInteropHelper(this).EnsureHandle():IntPtr.Zero};
            if(!RegisterRawInputDevices(new[]{request},1,Marshal.SizeOf(typeof(MouseDevice))))throw new Win32Exception();
            bool was=wheel;wheel=on;wheelRemainder=0;
            if(save)try{ServiceLogin.Change("wheel",on);}catch{EnableWheel(was,false);throw;}
        }
        void ScrollVolume(IntPtr data){
            uint size=48;MouseInput mouse;
            if(GetRawInputData(data,0x10000003,out mouse,ref size,24)!=48||size>48||mouse.Type!=0||(mouse.Buttons&0x400)==0)return;
            CursorPoint point;if(!GetCursorPos(out point))return;
            IntPtr h=GetAncestor(WindowFromPoint(point),2);
            if(h==IntPtr.Zero)return;
            var cls=new StringBuilder(128);GetClassName(h,cls,cls.Capacity);
            if(cls.ToString()!="Shell_TrayWnd"&&cls.ToString()!="Shell_SecondaryTrayWnd"){wheelRemainder=0;return;}
            wheelRemainder+=mouse.Delta;
            int steps=Math.Min(Math.Abs(wheelRemainder)/120,5);
            if(appVolume&&steps>0)TaskbarAudio.Queue(h,point.X,point.Y,wheelRemainder>0?steps:-steps);
            else for(int i=0;i<steps;i++)PostMessage(h,0x319,h,new IntPtr((wheelRemainder>0?10:9)<<16));
            wheelRemainder%=120;
        }
        Window volumeTip;
        TextBlock volumeText;
        readonly System.Windows.Threading.DispatcherTimer volumeTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1150)};
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        void CloseVolumeTip(){
            volumeTimer.Stop();
            if(volumeTip==null)return;
            volumeTip.Close();volumeTip=null;volumeText=null;
        }
        internal void VolumeFeedback(int x,int y,string level){
            if(!wheel||!appVolume||Resident!=this)return;
            if(volumeTip==null){
                volumeText=V.Text("",13,"Ink",true);
                volumeText.TextTrimming=TextTrimming.CharacterEllipsis;volumeText.TextWrapping=TextWrapping.NoWrap;
                volumeText.MaxWidth=260;volumeText.Margin=new Thickness(14,9,14,9);
                volumeTip=new Window{ShowActivated=false,ShowInTaskbar=false,Topmost=true,Focusable=false,
                    WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
                    Background=System.Windows.Media.Brushes.Transparent,IsHitTestVisible=false,Opacity=0,
                    SizeToContent=SizeToContent.WidthAndHeight,Content=V.Box(volumeText,"Card",9)};
                volumeTip.Show();
            }
            volumeText.Text=level??L.S("Звук приложения не найден","No matching audio session","未找到应用音频");
            volumeTip.UpdateLayout();
            var area=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(x,y)).WorkingArea;
            var hwnd=new WindowInteropHelper(volumeTip).Handle;
            // Position using physical pixels. Recheck the actual DPI after the
            // first move, in case the destination monitor uses another scale.
            for(int i=0;i<2;i++){
                var scale=PresentationSource.FromVisual(volumeTip).CompositionTarget.TransformToDevice;
                int w=(int)Math.Ceiling(volumeTip.ActualWidth*scale.M11),h=(int)Math.Ceiling(volumeTip.ActualHeight*scale.M22);
                int left=Math.Max(area.Left+6,Math.Min(x-w/2,area.Right-w-6));
                int top=y<=area.Top?area.Top+10:area.Bottom-h-10;
                SetWindowPos(hwnd,IntPtr.Zero,left,top,0,0,0x15);
            }
            volumeTip.Opacity=1;volumeTimer.Stop();volumeTimer.Start();
        }
        void DesktopBindings(){
            PrimeLauncher();
            volumeTimer.Tick+=(s,e)=>CloseVolumeTip();
            Closed+=(s,e)=>CloseVolumeTip();
            try{if(StartSearch.Enabled)StartSearchMode(true,false);}catch(Exception e){HostError(StartSearch.Title,e);SetStatus(e.Message);}
            try{BindSearch(SavedShortcut(),false);}catch(Exception e){HostError(Brand.DisplayName,e);SetStatus(e.Message);}
            try{if(ServiceLogin.Has("wheel"))EnableWheel(true,false);}catch(Exception e){HostError(Brand.DisplayName,e);}
            Closed+=(s,e)=>{if(wheel)try{EnableWheel(false,false);}catch{}};
        }
        static string KeyHeading{get{return L.S("Сочетание для поиска файлов","File search shortcut","文件搜索快捷键");}}
        static string WheelLabel{get{return L.S("Громкость колёсиком над панелью задач","Scroll on taskbar to change volume","在任务栏滚动以调整音量");}}
        string KeyLabel(int i){return i==0?L.S("Выключено","Off","关闭"):Shortcuts[i];}
        Button SearchKeyButton(){
            Button dropdown=null;
            string label=L.S("Задать клавиши","Set shortcut","设置快捷键");
            dropdown=V.Btn(quickKey==0?label:KeyLabel(quickKey),()=>{
                var m=SpaceView.Menu(dropdown);
                for(int i=0;i<Shortcuts.Length;i++){
                    int k=i;SpaceView.Command(m,"key-"+i,KeyLabel(i),()=>{
                        try{BindSearch(k,true);dropdown.Content=k==0?label:KeyLabel(k);}
                        catch(Exception e){Error(label,e);}
                    },i!=quickKey);
                }
                m.IsOpen=true;
            });
            dropdown.ToolTip=L.S("Выберите сочетание для отдельной строки поиска.","Choose a shortcut for the floating search bar.","设置独立搜索栏快捷键。");
            V.Name(dropdown,"file-hotkey",label);return dropdown;
        }
        void ShortcutSettings(){
            var panel=new StackPanel();
            var volume=V.Grid(-1,0);volume.Margin=V.M(0,10);
            string hint=appVolume?L.S("Windows 11 · Наведите на значок играющего приложения. Если источник не найден, громкость не изменится.","Windows 11 · Scroll on a playing app. If no session matches, volume stays unchanged.","Windows 11 · 在播放应用的图标上滚动，未找到时不调整音量。"):
                L.S("Прокрутите на панели задач, чтобы изменить общую громкость Windows.","Scroll anywhere on the taskbar to adjust Windows volume.","在任务栏滚动以调整系统音量。");
            V.At(volume,V.Stack(V.Text(WheelLabel,14,"Ink",true),V.Text(hint,12,"Muted")));
            V.At(volume,Toggle("wheel-volume",WheelLabel,hint,wheel,on=>{try{EnableWheel(on,true);}catch(Exception e){Error(WheelLabel,e);}Render(true);}),1);
            panel.Children.Add(volume);
            if(wheel&&Platform.Windows.IsWindows11){
                var apps=Choice(L.S("Только приложение под указателем","Only the app under the pointer","仅调整指针下的应用"),appVolume);
                apps.Margin=V.M(0,12);V.Name(apps,"wheel-app",WheelLabel);
                V.OnCheck(apps,()=>{
                    bool on=Marked(apps);
                    try{
                        var mode=new System.Collections.Generic.HashSet<string>();if(on)mode.Add("app");
                        Choices.Save("wheel-mode.txt",mode);appVolume=on;wheelRemainder=0;
                    }catch(Exception e){Error(WheelLabel,e);}
                    Render(true);
                });
                panel.Children.Add(apps);
            }
            var audioPanel=V.Box(panel,"Card",10,14);audioPanel.Margin=V.M(0,9);body.Children.Add(audioPanel);
            var head=V.Grid(-1,0);
            V.At(head,V.Text(L.S("Настройки Search","Search settings","搜索设置"),16,"Ink",true));
            var open=V.Btn(L.S("Открыть Search","Open Search","打开搜索"),OpenQuickSearch);
            V.Name(open,"search-settings-open",open.Content.ToString());
            V.At(head,open,1);head.Margin=V.M(6,8);body.Children.Add(head);
            panel=new StackPanel();
            var keys=V.Grid(-1,0);keys.Margin=V.M(10,0);V.At(keys,V.Text(KeyHeading,14,"Ink",true));
            V.At(keys,SearchKeyButton(),1);panel.Children.Add(keys);
            panel.Children.Add(V.Rule());panel.Children.Add(IndexToggle());
            panel.Children.Add(V.Rule());panel.Children.Add(StartSearchOption());
            var card=V.Box(panel,"Card",10,14);card.Margin=V.M(0,9);body.Children.Add(card);
        }
    }
}

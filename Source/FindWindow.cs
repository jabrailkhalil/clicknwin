using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clicknwin {
    // Explorer's command line and File.Exists can both reject a valid long
    // name. Resolve an absolute Shell item on a worker and verify its path
    // before asking the desktop to reveal it. Some volumes return 8.3 aliases.
    internal static class FindShell {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint GetFileAttributesW(string path);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint GetLongPathNameW(string path,StringBuilder result,uint capacity);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint GetShortPathNameW(string path,StringBuilder result,uint capacity);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHParseDisplayName(string name,IntPtr context,out IntPtr item,uint attributes,IntPtr result);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool SHGetPathFromIDListEx(IntPtr item,StringBuilder result,uint capacity,uint flags);
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHOpenFolderAndSelectItems(IntPtr item,uint count,IntPtr children,uint flags);
        internal static bool Exists(string path){
            return !String.IsNullOrEmpty(path)&&path.Length>=3&&path[1]==':'&&path[2]=='\\'&&
                GetFileAttributesW(@"\\?\"+path)!=UInt32.MaxValue;
        }
        static IntPtr Parse(string name,string path,StringBuilder buffer){
            IntPtr item;
            int hr=SHParseDisplayName(name,IntPtr.Zero,out item,0,IntPtr.Zero);
            try{
                if(hr<0||item==IntPtr.Zero||!SHGetPathFromIDListEx(item,buffer,(uint)buffer.Capacity,0))return IntPtr.Zero;
                string actual=buffer.ToString();
                if(!String.Equals(actual,path,StringComparison.OrdinalIgnoreCase)){
                    if(!actual.StartsWith(@"\\?\",StringComparison.Ordinal))actual=@"\\?\"+actual;
                    uint n=GetLongPathNameW(actual,buffer,(uint)buffer.Capacity);
                    if(n==0||n>=buffer.Capacity||!String.Equals(buffer.ToString(),@"\\?\"+path,StringComparison.OrdinalIgnoreCase))return IntPtr.Zero;
                }
                IntPtr result=item;item=IntPtr.Zero;return result;
            }finally{if(item!=IntPtr.Zero)Marshal.FreeCoTaskMem(item);}
        }
        internal static IntPtr Resolve(string path){
            if(!Exists(path))return IntPtr.Zero;
            var buffer=new StringBuilder(32768);
            var item=Parse(path,path,buffer);
            if(item!=IntPtr.Zero)return item;
            uint size=GetShortPathNameW(@"\\?\"+path,buffer,(uint)buffer.Capacity);
            if(size<=4||size>=buffer.Capacity)return IntPtr.Zero;
            string alias=buffer.ToString(4,(int)size-4);
            return alias==path?IntPtr.Zero:Parse(alias,path,buffer);
        }
        internal static bool Reveal(IntPtr item){
            // A zero child count selects the item itself in its parent.
            return item!=IntPtr.Zero&&SHOpenFolderAndSelectItems(item,0,IntPtr.Zero,0)>=0;
        }
    }

    internal sealed class FindWindow:Window {
        internal static string DesktopLabel {get{return FindView.DesktopLabel;}}
        internal static string Created {get{return FindView.Created;}}
        internal static void DesktopShortcut(){FindView.DesktopShortcut();}
        // Draw the rounded shell in the alpha channel. No binary region or
        // captured desktop image: the edge stays smooth at fractional scales.
        const double BarHeight=98;
        readonly FindView view;
        static string LocationFile{get{return Path.Combine(Platform.UserStore,"search-position.txt");}}
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        static string SavedPosition(){
            try{
                var f=new FileInfo(LocationFile);
                if(f.Exists&&f.Length<250){Platform.EnsureNormal(f.FullName);return File.ReadAllText(f.FullName).Trim();}
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return "";
        }
        internal static bool Remember{get{return SavedPosition()!="off";}}
        internal void SavePosition(){
            if(!Remember||WindowState!=WindowState.Normal)return;
            var h=new WindowInteropHelper(this).Handle;Bounds b;
            if(h==IntPtr.Zero||!GetWindowRect(h,out b))return;
            var monitor=System.Windows.Forms.Screen.FromHandle(h);
            var area=monitor.WorkingArea;
            // Only a user move writes this. Fitting results near an edge must not
            // replace the chosen anchor. Store physical offsets and source DPI.
            int dpi=(int)Math.Round(VisualTreeHelper.GetDpi(this).PixelsPerInchX);
            Platform.AtomicWrite(LocationFile,Encoding.UTF8.GetBytes(String.Join("|",monitor.DeviceName,b.X-area.Left,b.Y-area.Top,dpi)));
        }
        internal void Position(bool reset){
            var h=new WindowInteropHelper(this).Handle;
            var screen=System.Windows.Forms.Screen.FromHandle(h);
            int x=0,y=0,dpi=96;
            if(!reset){
                var parts=SavedPosition().Split('|');
                if(parts.Length!=4||!Int32.TryParse(parts[1],out x)||!Int32.TryParse(parts[2],out y)||
                    !Int32.TryParse(parts[3],out dpi)||dpi<48||dpi>960)return;
                var target=System.Windows.Forms.Screen.AllScreens.FirstOrDefault(m=>m.DeviceName==parts[0]);
                if(target==null)return;
                screen=target;
            }
            var a=screen.WorkingArea;
            if(System.Windows.Forms.Screen.FromHandle(h).DeviceName!=screen.DeviceName)
                SetWindowPos(h,IntPtr.Zero,a.Left,a.Top,0,0,0x15);
            var scale=VisualTreeHelper.GetDpi(this);
            int w=(int)Math.Ceiling(Width*scale.DpiScaleX),ht=(int)Math.Ceiling(Height*scale.DpiScaleY);
            double factor=scale.PixelsPerInchX/dpi;
            int dx=(int)Math.Max(0,Math.Min(a.Width-w,reset?(a.Width-w)/2:Math.Round(x*factor)));
            int dy=(int)Math.Max(0,Math.Min(a.Height-ht,reset?a.Height*.23:Math.Round(y*factor)));
            SetWindowPos(h,IntPtr.Zero,a.Left+dx,a.Top+dy,0,0,0x15);
        }
        internal void PositionOption(bool reset){
            bool enable=Remember;
            if(reset)Position(true);
            else Platform.AtomicWrite(LocationFile,Encoding.ASCII.GetBytes(enable?"off":""));
            if(Remember)SavePosition();
        }
        internal FindWindow(SpaceScan scan):this(scan,null){}
        internal FindWindow(SpaceScan scan,FindView resident){
            Title=Brand.SearchName;Icon=SpaceArt.SearchIcon;Language=L.Tag;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.CanMinimize;
            WindowStartupLocation=WindowStartupLocation.Manual;UseLayoutRounding=true;
            ShowInTaskbar=true;SnapsToDevicePixels=true;
            var area=SystemParameters.WorkArea;
            Width=Math.Min(772,Math.Max(280,area.Width-12));Height=BarHeight;
            Left=area.Left+(area.Width-Width)/2;
            Top=area.Top+Math.Max(0,Math.Min(area.Height*.23,area.Height-510));
            FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
            Background=Brushes.Transparent;SetResourceReference(ForegroundProperty,"Ink");
            Content=view=resident??new FindView(scan);
            view.VerticalAlignment=VerticalAlignment.Top;
            view.Height=Height=BarHeight+view.PanelHeight;
            V.Name(this,"find-window",Title);
            SourceInitialized+=(s,e)=>FindLink.IdentifyWindow(this);
            Loaded+=(s,e)=>{Position(false);Fit(view.PanelHeight);};
            DpiChanged+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(IsVisible)Fit(view.PanelHeight);}));
            StateChanged+=(s,e)=>{if(WindowState==WindowState.Normal)Fit(view.PanelHeight);};
            Closed+=(s,e)=>{Content=null;if(resident==null)view.Stop();else view.ResetBar();};
        }
        [StructLayout(LayoutKind.Sequential)]struct Bounds {internal int X,Y,Right,Bottom;}
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Bounds rect);
        internal void Fit(double extra){
            double next=BarHeight+extra;
            var handle=new WindowInteropHelper(this).Handle;
            var source=PresentationSource.FromVisual(this);
            if(source==null||source.CompositionTarget==null||handle==IntPtr.Zero||WindowState==WindowState.Minimized)return;
            Bounds box;
            if(GetWindowRect(handle,out box)){
                var dpi=source.CompositionTarget.TransformToDevice;
                var area=System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                next=Math.Min(next,area.Height/dpi.M22);
                if(Width>area.Width/dpi.M11)Width=area.Width/dpi.M11;
                // Use a pixel delta, not the global screen origin in DIPs.
                double right=area.Right-Math.Ceiling(Width*dpi.M11);
                double bottom=area.Bottom-Math.Ceiling(next*dpi.M22);
                if(box.X<area.Left||box.X>right)Left+=(Math.Max(area.Left,Math.Min(box.X,right))-box.X)/dpi.M11;
                if(box.Y<area.Top||box.Y>bottom)Top+=(Math.Max(area.Top,Math.Min(box.Y,bottom))-box.Y)/dpi.M22;
            }
            // Lay out the final viewport once. Animate the contents in Expand;
            // scrolling a virtualized list through fractional heights can hide
            // the last hit and introduce a transient scrollbar.
            if(Height!=next)Height=next;
            if(view.Height!=next)view.Height=next;
        }
        internal void PinSearch(){BringForward();view.Shortcut(true);}
        internal void BringForward(){if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();view.FocusSearch();}
    }

    internal sealed class FindView:UserControl {
        readonly TextBox query;
        readonly TextBlock intro,notice,scopeText,info,empty;
        readonly Button scope,refresh;
        readonly Button[] kinds=new Button[4];
        readonly TextBlock[] kindIcons=new TextBlock[4],kindNames=new TextBlock[4];
        const int ResultHeight=60;
        readonly ListBox results;
        readonly Grid suggestions;
        readonly FrameworkElement welcome;
        List<FindIndex.Hit> programs=new List<FindIndex.Hit>();
        bool loadingApps;
        static string AppsLabel{get{return L.S("Программы","Apps","应用");}}
        static string LaunchText{get{return L.S("Открыть","Open","打开");}}
        internal static string DesktopLabel {get{return L.S("Создать ярлык на рабочем столе","Create desktop shortcut","创建桌面快捷方式");}}
        internal static string Created {get{return L.S("Ярлык поиска на рабочем столе","Search shortcut on desktop","已创建搜索桌面快捷方式");}}
        internal static void DesktopShortcut(){
            string dir=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if(String.IsNullOrEmpty(dir))throw new DirectoryNotFoundException();
            FindLink.Create(dir,FindLink.Target,Platform.UserStore);
        }
        readonly Dictionary<string,FindIndex> volumes=new Dictionary<string,FindIndex>(StringComparer.OrdinalIgnoreCase);
        readonly List<FindIndex> sources=new List<FindIndex>();
        CancellationTokenSource building,searching;
        string folder,warning;
        int kind;
        bool closed,syncing,pendingUpdate;
        int generation;
        readonly System.Windows.Threading.DispatcherTimer timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly HashSet<string> fallback=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> manual=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string Reveal {get{return L.S("Показать в Проводнике","Show in File Explorer","在文件资源管理器中显示");}}
        static string Copy {get{return L.S("Копировать путь","Copy path","复制路径");}}
        static string All {get{return L.S("Все локальные диски","All fixed drives","所有固定驱动器");}}
        static string Reload {get{return L.S("Обновить список","Refresh index","刷新索引")+" · F5";}}
        internal static TextBlock One(string text,int size,string color="Ink",bool bold=false){
            var t=V.Text(text,size,color,bold);t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;return t;
        }
        bool started;
        internal static string PinLabel {get{return L.S("Закрепить на панели задач","Pin to taskbar","固定到任务栏");}}
        internal static string ActionsLabel {get{return L.S("Действия поиска","Search actions","搜索操作");}}
        internal static void MenuItem(System.Windows.Controls.ContextMenu menu,string id,string glyph,string label,Action handler){
            var row=V.Grid(23,-1);
            V.At(row,V.Icon(glyph,16,"Muted"));
            var title=V.Text(label,13);title.Margin=new Thickness(7,0,6,0);V.At(row,title,1);
            var item=new MenuItem{Header=row,Style=(Style)Application.Current.FindResource("TrayCommand")};
            V.Name(item,id,label);
            item.Click+=(s,e)=>{menu.IsOpen=false;menu.Dispatcher.BeginInvoke(handler);};
            menu.Items.Add(item);
        }
        internal static void ShortcutMenu(System.Windows.Controls.ContextMenu menu,Action desktop,Action pin){
            MenuItem(menu,"find-desktop-action","\uE7F4",DesktopLabel,desktop);
            MenuItem(menu,"find-pin-action","\uE718",PinLabel,pin);
        }
        readonly Border glass;
        readonly Grid details,toolbar;
        readonly Button toggle,pin;
        // Topmost belongs to this window, not the resident view or a shell shortcut.
        void ShowPinState(bool active){
            var label=active?L.S("Снять закрепление окна","Stop keeping on top","取消窗口置顶"):
                L.S("Поверх всех окон","Keep above other windows","窗口置顶");
            var glyph=V.Icon("\uE718",16,active?"Accent":"Muted");
            if(active)glyph.LayoutTransform=new RotateTransform(FlowDirection==FlowDirection.RightToLeft?45:-45);
            var mark=new Border{Child=glyph,CornerRadius=new CornerRadius(7),Width=30,Height=30,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            if(active)mark.SetResourceReference(Border.BackgroundProperty,"Selected");
            pin.Content=mark;
            V.Name(pin,"find-pin",label);
            pin.ToolTip=label+" · Ctrl+T";
        }
        void ToggleOnTop(){
            var host=Window.GetWindow(this);
            if(host==null)return;
            host.Topmost=!host.Topmost;
            ShowPinState(host.Topmost);
            query.Focus();
        }
        readonly TextBlock modeText,modeGlyph;
        bool examples,compact;
        double toolbarHeight=47,exampleHeight=188;
        internal double PanelHeight{get;private set;}
        static string ModeFile{get{return Path.Combine(Platform.UserStore,"search-layout.txt");}}
        static bool ReadCompact(){
            try{
                var file=new FileInfo(ModeFile);
                if(file.Exists&&file.Length<=16){
                    Platform.EnsureNormal(file.FullName);
                    return File.ReadAllText(file.FullName).Trim()=="compact";
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return true;
        }
        void ToggleMode(){
            compact=!compact;
            SetMode();
            if(String.IsNullOrWhiteSpace(query.Text)){
                if(compact)examples=false;
                Search(false);
            }
            query.Focus();
            // The one-line preference belongs to this user or portable copy.
            // A read-only folder must not disable the switch for this session.
            try{Platform.AtomicWrite(ModeFile,Encoding.ASCII.GetBytes(compact?"compact":"full"));}
            catch(Exception e){Feedback(e.GetBaseException().Message);}
        }
        void ShowFilterGlyph(){

            modeGlyph.FontSize=16;
            modeGlyph.Text="\uE71C";
        }
        void SetMode(){
            toolbar.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
            SyncToggle();
            Expand(paneHeight);
        }
        void SyncToggle(){
            string label=compact?L.S("Показать фильтры","Show filters","显示筛选条件"):
                L.S("Скрыть фильтры","Hide filters","隐藏筛选条件");
            string context=compact&&kind>0?kindNames[kind].Text:"";
            modeText.Text=context!=""?context:L.S("Фильтры","Filters","筛选");
            if(compact&&kind!=3&&folder!=null)context+=(context==""?"":" · ")+folder;
            V.Name(toggle,"find-filters",label+(context==""?"":" · "+context));
            toggle.ToolTip=label+" · Ctrl+Shift+F"+(context==""?"":"\n"+context);
            modeText.Visibility=compact&&context.Length>0&&ActualWidth>=520?Visibility.Visible:Visibility.Collapsed;
            if(compact&&kind==0&&folder!=null)modeText.Text=scopeText.Text;
            ShowFilterGlyph();
            modeText.SetResourceReference(TextBlock.ForegroundProperty,compact?"Ink":"Accent");
            modeGlyph.SetResourceReference(TextBlock.ForegroundProperty,compact?"Ink":"Accent");
        }
        static Color Tone(string hex){return ((SolidColorBrush)Skin.Brush(hex)).Color;}
        void PaintGlass(){
            // A single, opaque surface keeps the query and the results legible
            // over another window, including on remote desktops.
            glass.SetResourceReference(Border.BackgroundProperty,"Card");
            glass.SetResourceReference(Border.BorderBrushProperty,SystemParameters.HighContrast?"Ink":"Line");
            intro.SetResourceReference(TextBlock.ForegroundProperty,SystemParameters.HighContrast?"Ink":"Muted");
        }
        double Extra(double height){
            return height+(compact?0:toolbarHeight)+(feedback.Visibility==Visibility.Visible?Math.Ceiling(feedback.DesiredSize.Height):0);
        }
        void Expand(double height){
            bool opening=height>0&&paneHeight==0;
            paneHeight=height;
            PanelHeight=Extra(height);
            details.Visibility=height>0?Visibility.Visible:Visibility.Collapsed;
            var host=Window.GetWindow(this) as FindWindow;
            if(host==null)return;
            host.Fit(PanelHeight);
            if(opening&&IsVisible&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast){
                var ease=new QuadraticEase{EasingMode=EasingMode.EaseOut};
                var duration=TimeSpan.FromMilliseconds(115);
                var rise=new TranslateTransform();
                details.RenderTransform=rise;
                rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(4,0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
                details.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            }
        }
        internal void ResetBar(){
            Dismiss();examples=false;kind=0;
            if(query.Text.Length>0)query.Clear();
            else {Highlight();Search(false);}
            Expand(0);
        }
        void ShowExamples(){
            examples=true;kind=0;Highlight();
            query.Clear();Search(false);query.Focus();
        }
        internal FindView(SpaceScan scan){
            Language=L.Tag;UseLayoutRounding=true;
            HorizontalContentAlignment=HorizontalAlignment.Stretch;VerticalContentAlignment=VerticalAlignment.Stretch;
            compact=ReadCompact();
            var card=V.Grid(-1);card.Margin=new Thickness(13);
            var shadow=new Border{Background=Skin.Brush("#090A0C"),Margin=new Thickness(1),CornerRadius=new CornerRadius(13),IsHitTestVisible=false};
            if(!SystemParameters.HighContrast)shadow.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=12,ShadowDepth=2,Opacity=.32,Color=Tone("#090A0C")};
            V.At(card,shadow);
            var layout=V.Grid(-1);V.Rows(layout,70,0,0,-1);layout.ClipToBounds=true;
            glass=new Border{CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),Child=layout};
            V.At(card,glass);Content=card;
            details=V.Grid(-1);V.Rows(details,-1,0);details.Margin=new Thickness(8,0,8,6);details.ClipToBounds=true;
            details.Visibility=Visibility.Collapsed;V.At(layout,details,0,3);
            feedback=V.Text("",13,"Ink");feedback.Visibility=Visibility.Collapsed;
            feedback.Margin=new Thickness(21,0,21,13);
            V.At(layout,feedback,0,1);
            dismiss.Tick+=(s,e)=>Dismiss();
            Unloaded+=(s,e)=>Dismiss();
            string prompt=L.S("Файл, папка или программа","File, folder or app","搜索文件、文件夹或应用");
            var line=V.Grid(58,-1,0,0,0,36);line.Margin=new Thickness(5,0,13,0);
            line.Background=Brushes.Transparent;
            line.MouseLeftButtonDown+=(s,e)=>{
                var host=Window.GetWindow(this);
                if(host==null||e.ButtonState!=MouseButtonState.Pressed||query.IsMouseOver)return;
                host.DragMove();e.Handled=true;
                var launcher=host as FindWindow;
                if(launcher!=null)try{launcher.SavePosition();}catch(Exception ex){Feedback(ex.GetBaseException().Message);}
            };
            V.At(layout,line);
            query=new TextBox{FontSize=25,Padding=new Thickness(4,0,4,0),VerticalContentAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(0),Background=Brushes.Transparent,
                MaxLength=32767,FlowDirection=FlowDirection.LeftToRight,VerticalAlignment=VerticalAlignment.Center,Height=46};
            // The query is the launcher surface itself, not a second input frame.
            var textHost=new FrameworkElementFactory(typeof(ScrollViewer),"PART_ContentHost");
            textHost.SetValue(FocusableProperty,false);
            query.Template=new ControlTemplate(typeof(TextBox)){VisualTree=textHost};
            V.Name(query,"find-query",prompt);V.At(line,query,1);
            var loupe=V.Icon("\uE721",24,"Muted");loupe.IsHitTestVisible=false;V.At(line,loupe);
            intro=One(prompt,23,"Muted");PaintGlass();intro.FlowDirection=query.FlowDirection;intro.Padding=new Thickness(10,0,0,0);intro.IsHitTestVisible=false;V.At(line,intro,1);
            var clear=V.IconButton("\uE894",L.S("Очистить запрос","Clear query","清除搜索内容"),()=>{query.Clear();query.Focus();});
            var clearMark=new Border{Width=17,Height=17,CornerRadius=new CornerRadius(8.5),Child=V.Icon("\uE711",9,"Canvas")};
            clearMark.SetResourceReference(Border.BackgroundProperty,"Muted");
            clear.Content=clearMark;
            clear.Width=32;clear.Visibility=Visibility.Collapsed;V.At(line,clear,2);V.Name(clear,"find-clear",clear.ToolTip.ToString());
            query.TextChanged+=(s,e)=>{
                Dismiss();
                if(query.Text.Length>0)examples=false;
                else if(!examples){kind=0;Highlight();}
                clear.Visibility=query.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
                intro.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                Search(true);
            };
            var switcher=V.Grid(0,20);switcher.Margin=new Thickness(8,0,8,0);
            modeText=One(L.S("Фильтры","Filters","筛选"),13,"Ink",true);
            modeText.Margin=new Thickness(0,0,6,0);modeText.MaxWidth=110;
            modeGlyph=V.Icon("\uE70D",11);
            V.At(switcher,modeText);V.At(switcher,modeGlyph,1);
            toggle=V.Flat(switcher,ToggleMode,modeText.Text);
            toggle.Height=36;toggle.Margin=new Thickness(2,0,1,0);
            ToolTipService.SetShowsToolTipOnKeyboardFocus(toggle,true);V.At(line,toggle,3);
            pin=V.Flat(null,ToggleOnTop,"Search");pin.Width=36;pin.Height=36;
            ShowPinState(false);
            ToolTipService.SetShowsToolTipOnKeyboardFocus(pin,true);V.At(line,pin,4);
            toolbar=V.Grid(-1);V.Rows(toolbar,1,0);V.At(layout,toolbar,0,2);
            var separator=V.Rule();separator.Margin=new Thickness(14,0,14,0);V.At(toolbar,separator);
            var options=V.Grid(0,-1);V.Rows(options,0,0);
            options.Margin=new Thickness(12,8,12,8);V.At(toolbar,options,0,1);
            var tabs=V.Grid(0,0,0,0);V.Rows(tabs,0,0);
            string[] filters={L.S("Всё","All","全部"),L.S("Файлы","Files","文件"),L.S("Папки","Folders","文件夹"),AppsLabel};
            string[] filterIcons={"\uECA5","\uE8A5","\uE8B7","\uE71D"};
            for(int i=0;i<filters.Length;i++){
                int k=i;
                var chip=V.Grid(0,0);chip.HorizontalAlignment=HorizontalAlignment.Center;
                var glyph=kindIcons[i]=V.Icon(filterIcons[i],14);
                glyph.Margin=new Thickness(0,0,7,0);V.At(chip,glyph);
                var name=kindNames[i]=One(filters[i],13,"Ink",true);V.At(chip,name,1);
                var b=V.Flat(chip,()=>{kind=k;examples=query.Text.Trim().Length==0&&k==1;Highlight();Search(false);query.Focus();},filters[i]);
                b.Margin=new Thickness(0,0,4,0);b.Padding=new Thickness(10,5,10,5);b.MinHeight=30;b.ToolTip=filters[i]+" · Ctrl+"+(i+1);
                V.Name(b,"find-kind-"+i,filters[i]);kinds[i]=b;V.At(tabs,b,i);
            }
            V.At(options,tabs);
            scopeText=One("",13,"Ink",true);
            var source=V.Grid(28,-1,22);V.At(source,V.Icon("\uEDA2",16,"Muted"));V.At(source,scopeText,1);V.At(source,V.Icon("\uE70D",11),2);
            scope=V.Flat(source,LocationMenu,All);scope.Padding=new Thickness(4,3,4,3);
            scope.MaxWidth=210;scope.HorizontalAlignment=HorizontalAlignment.Right;
            scope.Margin=new Thickness(4,0,0,0);V.At(options,scope,1);
            refresh=V.IconButton("\uE72C",Reload,()=>{if(building!=null)building.Cancel();else RefreshIndex();});
            refresh.Width=refresh.Height=32;V.Name(refresh,"find-refresh",Reload);
            Button more=null;
            Action showMore=()=>{
                var menu=SpaceView.Menu(more);
                if(query.Text.Length==0){
                    MenuItem(menu,"find-menu-examples","\uE8A5",L.S("Тип файла","File type","文件类型"),ShowExamples);
                    if(folder!=null)MenuItem(menu,"find-menu-all","\uEEDA",All,()=>ChangeScope(null));
                }
                MenuItem(menu,"find-menu-folder","\uE8B7",L.T("Выбрать папку"),PickFolder);
                var hit=results.SelectedItem as FindIndex.Hit;
                if(hit!=null){
                    MenuItem(menu,"find-menu-open","\uE8A7",hit.App?LaunchText:Reveal,()=>Action(hit,false));
                    MenuItem(menu,"find-menu-copy","\uE8C8",Copy,()=>Action(hit,true));
                }
                menu.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});
                if(query.Text.Length==0)MenuItem(menu,"find-menu-reload",building==null?"\uE72C":"\uE71A",building==null?Reload:L.T("Остановить"),()=>{if(building!=null)building.Cancel();else RefreshIndex();});
                ShortcutMenu(menu,()=>Shortcut(false),()=>Shortcut(true));
                var launcher=Window.GetWindow(this) as FindWindow;
                if(launcher!=null){
                    Action<bool> placeWindow=reset=>{try{launcher.PositionOption(reset);}catch(Exception ex){Feedback(ex.GetBaseException().Message);}};
                    MenuItem(menu,"find-remember",FindWindow.Remember?"\uE73E":"\uE7C3",L.S("Запоминать положение окна","Remember window position","记住窗口位置"),()=>placeWindow(false));
                    MenuItem(menu,"find-center","\uE81D",L.S("Вернуть в центр","Center window","窗口居中"),()=>placeWindow(true));
                }
                menu.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});
                MenuItem(menu,"find-close","\uE711",L.T("Закрыть")+"   Esc",()=>Window.GetWindow(this).Close());
                more.ContextMenu=menu;menu.IsOpen=true;
            };
            more=V.IconButton("\uE712",ActionsLabel,showMore);
            more.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;showMore();};
            V.Name(more,"find-more",ActionsLabel);more.Width=36;more.Height=36;
            V.At(line,more,5);
            results=new ListBox{BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(1,2,1,2),
                HorizontalContentAlignment=HorizontalAlignment.Stretch};
            ScrollViewer.SetHorizontalScrollBarVisibility(results,ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetIsVirtualizing(results,true);VirtualizingPanel.SetVirtualizationMode(results,VirtualizationMode.Recycling);
            V.Name(results,"find-results",SpaceView.FindTitle);
            results.ItemTemplate=new DataTemplate(typeof(FindIndex.Hit)){VisualTree=new FrameworkElementFactory(typeof(ResultRow))};
            var rowStyle=SpaceView.RowStyle();
            var hover=new MultiTrigger();
            hover.Conditions.Add(new Condition(ListBoxItem.IsMouseOverProperty,true));
            hover.Conditions.Add(new Condition(ListBoxItem.IsSelectedProperty,false));
            hover.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Canvas")));
            rowStyle.Triggers.Add(hover);results.ItemContainerStyle=rowStyle;
            var center=V.Grid(-1);
            V.At(center,results);
            empty=V.Text("",14,"Muted",true);empty.TextAlignment=TextAlignment.Center;
            suggestions=V.Grid(-1,8,-1,8,-1,8,-1);suggestions.Margin=V.M(6,14);
            int position=0;
            foreach(string ext in new[]{"pdf","docx","jpg","zip"}){
                string pattern="*."+ext;
                var tile=V.Grid(0,-1);tile.Margin=new Thickness(9,8,6,8);
                var art=SpaceArt.Item(pattern,false,21);art.Margin=new Thickness(0,0,9,0);V.At(tile,art);
                var format=One(ext.ToUpperInvariant(),13,"Ink",true);
                V.At(tile,format,1);
                var choice=V.Flat(tile,()=>{kind=1;Highlight();query.Text=pattern;query.Focus();query.CaretIndex=pattern.Length;},pattern);
                choice.SizeChanged+=(s0,e0)=>{
                    if(!e0.WidthChanged)return;
                    bool tight=e0.NewSize.Width<100;
                    art.Visibility=tight?Visibility.Collapsed:Visibility.Visible;
                    format.HorizontalAlignment=tight?HorizontalAlignment.Center:HorizontalAlignment.Left;
                    format.FontSize=e0.NewSize.Width<50?11:13;
                    tile.Margin=tight?new Thickness(2,8,2,8):new Thickness(9,8,6,8);
                };
                choice.ToolTip=L.S("Найти файлы ","Find files ","搜索文件 ")+pattern;
                V.Name(choice,"find-example-"+ext,choice.ToolTip.ToString());V.At(suggestions,V.Box(choice,"Card",10),position++*2);
            }
            var dirs=V.Grid(-1,8,-1,8,-1);V.Rows(dirs,0,0,0);dirs.Margin=V.M(6,6);
            Action<int,string,string,string> jump=(i,name,path,glyph)=>{
                if(!Directory.Exists(path))return;
                var tile=V.Grid(21,-1);tile.Margin=new Thickness(3,6,3,6);
                V.At(tile,V.Icon(glyph,17,"Accent"));
                var label=One(name,13,"Ink",true);label.Margin=new Thickness(4,0,0,0);V.At(tile,label,1);
                var btn=V.Flat(tile,()=>{kind=0;Highlight();ChangeScope(path);query.Focus();},name);
                V.Name(btn,"find-place-"+i,name);btn.Tag=i;btn.ToolTip=path;
                V.At(dirs,btn,i*2);
            };
            jump(0,L.S("Рабочий стол","Desktop","桌面"),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"\uE7F4");
            jump(1,L.S("Документы","Documents","文档"),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"\uE8A5");
            jump(2,L.S("Изображения","Pictures","图片"),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"\uEB9F");
            var help=V.Stack(V.Text(L.S("Тип файла","File type","文件类型"),14,"Ink",true),suggestions,
                V.Text(L.S("Искать в папке","Search in a folder","在文件夹中搜索"),14,"Ink",true),dirs);
            help.Margin=new Thickness(3,10,3,0);
            welcome=V.Scroll(help);
            welcome.SizeChanged+=(s,e)=>{
                bool small=e.NewSize.Height<138;
                help.Margin=new Thickness(3,small?0:8,3,0);
                suggestions.Margin=small?V.M(3,5):V.M(4,8);
                dirs.Margin=small?V.M(1,0):V.M(3,5);
            };
            V.At(center,empty);
            var resultsPane=new Border{Child=center,CornerRadius=new CornerRadius(10)};
            resultsPane.SetResourceReference(Border.BackgroundProperty,"Card");
            V.At(details,resultsPane);
            var shortcuts=new Border{Child=welcome,CornerRadius=new CornerRadius(10),Padding=new Thickness(9,0,9,3)};
            shortcuts.SetResourceReference(Border.BackgroundProperty,"Card");
            shortcuts.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=welcome});
            V.At(details,shortcuts);
            var bottom=V.Grid(-1,-1.4,32);bottom.Margin=new Thickness(8,4,0,0);
            var rule=V.Rule();rule.VerticalAlignment=VerticalAlignment.Top;rule.Margin=new Thickness(5,0,5,0);
            V.At(details,rule,0,1);
            notice=One("",12,"Muted");info=One("",12,"Muted");info.TextAlignment=TextAlignment.Right;info.Margin=new Thickness(6,0,9,0);
            V.At(bottom,notice);V.At(bottom,info,1);
            V.At(bottom,refresh,2);V.At(details,bottom,0,1);
            // On narrow screens the drive moves underneath the type tabs.
            // Keep names visible instead of hiding choices behind icon menus.
            SizeChanged+=(s,e)=>{
                if(!e.WidthChanged)return;
                double available=e.NewSize.Width;
                bool narrow=available<530;
                double tabsWidth=0;
                for(int i=0;i<kinds.Length;i++){
                    double x=available<420?5:narrow?7:11;
                    kinds[i].Padding=new Thickness(x,5,x,5);
                    kindNames[i].FontSize=available<410?12:13;
                    kindIcons[i].Visibility=narrow?Visibility.Collapsed:Visibility.Visible;
                    Grid.SetRow(kinds[i],0);Grid.SetColumn(kinds[i],i);
                    kinds[i].Margin=new Thickness(0,0,4,0);
                    // Measure the labels individually. During SizeChanged the
                    // parent grid still reports its previous one/two-row size.
                    kindNames[i].Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
                    tabsWidth+=Math.Ceiling(kindNames[i].DesiredSize.Width)+2*x+4+(narrow?0:21);
                }
                line.ColumnDefinitions[0].Width=new GridLength(available<390?33:58);
                query.FontSize=available<315?14:available<450?18:25;
                intro.FontSize=available<450?15:available<600?18:23;
                SyncToggle();
                if(available<345)line.ColumnDefinitions[0].Width=new GridLength(9);
                loupe.Visibility=available<345?Visibility.Collapsed:Visibility.Visible;
                bool stacked=available<tabsWidth+194;
                if(available<tabsWidth+56){
                    for(int i=2;i<kinds.Length;i++){
                        Grid.SetRow(kinds[i],1);Grid.SetColumn(kinds[i],i-2);
                        kinds[i].Margin=new Thickness(0,3,4,0);
                    }
                }
                Grid.SetColumn(scope,stacked?0:1);Grid.SetColumnSpan(scope,stacked?2:1);
                Grid.SetRow(scope,stacked?1:0);
                scope.HorizontalAlignment=stacked?HorizontalAlignment.Left:HorizontalAlignment.Right;
                scope.Margin=stacked?new Thickness(0,4,0,0):new Thickness(4,0,0,0);
                scope.MaxWidth=stacked?Math.Max(100,available-64):210;
                bool vertical=available<490;
                foreach(Button btn in dirs.Children){
                    int pos=(int)btn.Tag;
                    Grid.SetRow(btn,vertical?pos:0);
                    Grid.SetColumn(btn,vertical?0:pos*2);
                    Grid.SetColumnSpan(btn,vertical?5:1);
                }
                exampleHeight=vertical?254:188;
                if(examples&&welcome.IsVisible)Expand(exampleHeight);
                bool hideInfo=available<425;
                info.Visibility=hideInfo?Visibility.Collapsed:Visibility.Visible;
                bottom.ColumnDefinitions[1].Width=hideInfo?new GridLength(0):new GridLength(1.4,GridUnitType.Star);
                if(feedback.Visibility==Visibility.Visible)FitFeedback();
            };
            toolbar.SizeChanged+=(s,e)=>{
                if(!e.HeightChanged||e.NewSize.Height<1)return;
                double h=Math.Ceiling(e.NewSize.Height);
                if(h!=toolbarHeight){toolbarHeight=h;Expand(paneHeight);}
            };
            SetMode();
            Skin.PaletteChanged+=Palette;
            PreviewKeyDown+=OnFindKey;
            folder=scan==null?null:scan.Root.Name;Highlight();
            timer.Tick+=Tick;
            Loaded+=(s,e)=>{
                if(closed)return;
                ShowPinState(Window.GetWindow(this)!=null&&Window.GetWindow(this).Topmost);
                if(!started){BeginIndex(scan);scan=null;}
                else if(pendingUpdate&&searching==null)RefreshMatches();
                if(IsVisible)query.Focus();
            };
            IsVisibleChanged+=(s,e)=>AdjustPolling();
        }
        bool resident;
        void AdjustPolling(){
            timer.Interval=TimeSpan.FromMilliseconds(IsVisible?450:2500);
            if(started&&!closed&&(IsVisible||resident))timer.Start();else timer.Stop();
        }
        internal void KeepIndex(bool on){
            resident=on;
            if(on&&!started&&!closed)BeginIndex(null);
            AdjustPolling();
        }
        void BeginIndex(SpaceScan scan){
            started=true;ReadApps();Load(scan);AdjustPolling();
        }
        internal void Stop(){
            if(closed)return;
            closed=true;dismiss.Stop();timer.Stop();timer.Tick-=Tick;lifetime.Cancel();lifetime.Dispose();Release(true);
            Skin.PaletteChanged-=Palette;if(building!=null)building.Cancel();if(searching!=null)searching.Cancel();
        }
        void Palette(){PaintGlass();Highlight();}
        async void ReadApps(){
            if(loadingApps||closed)return;
            loadingApps=true;
            var ct=lifetime.Token;
            try{
                var catalog=await Task.Run(()=>FindApps.Catalog(ct),ct);
                if(!closed)programs=catalog;
            }catch(OperationCanceledException){}catch(Exception e){if(!closed)Message(e.GetBaseException().Message);}
            finally{loadingApps=false;if(!closed&&(kind==3||kind==0&&IncludesApps(query.Text.Trim())))Search(false,results.Items.Count>0);}
        }
        void Highlight(){
            scope.Visibility=kind==3?Visibility.Collapsed:Visibility.Visible;
            scopeText.Text=folder==null?L.S("Все диски","All drives","全部磁盘"):folder.Length<=26?folder:folder.Substring(0,3)+"…\\"+Path.GetFileName(folder);
            scopeText.FlowDirection=folder==null?FlowDirection:FlowDirection.LeftToRight;
            scope.ToolTip=folder??All;SyncToggle();
            V.Name(scope,"find-scope",scopeText.Text);
            for(int i=0;i<kinds.Length;i++){
                var b=kinds[i];
                if(i==kind)b.SetResourceReference(BackgroundProperty,"Selected");
                else b.Background=Brushes.Transparent;
                kindNames[i].SetResourceReference(TextBlock.ForegroundProperty,i==kind?"Accent":"Ink");
                kindIcons[i].SetResourceReference(TextBlock.ForegroundProperty,i==kind?"Accent":"Muted");
            }
        }
        void OnFindKey(object sender,KeyEventArgs e){
            if(e.Key>=Key.D1&&e.Key<=Key.D4&&Keyboard.Modifiers==ModifierKeys.Control){
                kind=(int)e.Key-(int)Key.D1;examples=false;Highlight();Search(false);query.Focus();
            }
            else if(e.Key==System.Windows.Input.Key.F&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){ToggleMode();}
            else if(e.Key==System.Windows.Input.Key.T&&Keyboard.Modifiers==ModifierKeys.Control){
                if(!e.IsRepeat)ToggleOnTop();
            }
            else if(e.Key==System.Windows.Input.Key.F&&Keyboard.Modifiers==ModifierKeys.Control){FocusSearch();}
            else if(e.Key==System.Windows.Input.Key.Escape&&query.Text.Length>0){query.Clear();query.Focus();}
            else if(e.Key==System.Windows.Input.Key.F5){RefreshIndex();}
            else if(e.Key==System.Windows.Input.Key.Escape&&feedback.Visibility==Visibility.Visible)Dismiss();
            else if(e.Key==System.Windows.Input.Key.Escape&&(examples||kind!=0)){ResetBar();query.Focus();}
            else if(e.Key==System.Windows.Input.Key.Escape)Window.GetWindow(this).Close();
            else if(e.Key==System.Windows.Input.Key.Down||e.Key==System.Windows.Input.Key.Up){
                if(results.Items.Count>0){
                    results.SelectedIndex=Math.Min(results.Items.Count-1,Math.Max(0,results.SelectedIndex+(e.Key==System.Windows.Input.Key.Down?1:-1)));
                    results.ScrollIntoView(results.SelectedItem);
                    // A previously focused row action must never consume the
                    // next Enter after keyboard selection has moved elsewhere.
                    if(results.IsKeyboardFocusWithin)query.Focus();
                }
            }else if(e.Key==System.Windows.Input.Key.Enter&&results.SelectedItem!=null&&(!(e.OriginalSource is Button)||results.IsKeyboardFocusWithin&&((Button)e.OriginalSource).Content is StackPanel))Action((FindIndex.Hit)results.SelectedItem,false);
            else if(e.Key==System.Windows.Input.Key.C&&Keyboard.Modifiers==ModifierKeys.Control&&results.SelectedItem!=null&&(!query.IsKeyboardFocusWithin||query.SelectionLength==0))Action((FindIndex.Hit)results.SelectedItem,true);
            else return;
            e.Handled=true;
        }
        internal void FocusSearch(){query.Focus();query.SelectAll();}
        internal void StartQuery(string text){
            if(kind!=0||folder!=null)ResetBar();
            if(folder!=null)ChangeScope(null);
            query.Focus();query.Text=text;query.Select(query.Text.Length,0);
        }
        internal void RefreshIndex(){ReadApps();if(building==null&&kind!=3)Load(null);}
        static string[] Fixed(){
            return DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady).Select(d=>d.Name).ToArray();
        }
        void LocationMenu(){
            var menu=SpaceView.Menu(scope);
            SpaceView.Command(menu,"find-all",All,()=>ChangeScope(null));
            string[] drives;
            try{drives=Fixed();}catch(Exception e){Message(e.Message);return;}
            foreach(var path in drives){
                string drive=path;
                SpaceView.Command(menu,"find-"+drive[0],drive,()=>ChangeScope(drive),path:true);
            }
            SpaceView.Command(menu,"find-pick",L.T("Выбрать папку"),PickFolder);
            menu.IsOpen=true;
        }
        void PickFolder(){
            try{
                var selected=Pick.Folder(SpaceView.FindTitle,new WindowInteropHelper(Window.GetWindow(this)).Handle);
                if(selected!=null)ChangeScope(selected);
            }catch(Exception e){Message(e.Message);}
        }
        readonly TextBlock feedback;
        double paneHeight;
        readonly System.Windows.Threading.DispatcherTimer dismiss=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(9)};
        static string PinHelp{
            get{
                switch(L.Code){
                    case "de":return "Klicke in der Taskleiste mit der rechten Maustaste auf Search und wähle „An Taskleiste anheften“.";
                    case "es":return "Haz clic derecho en el icono de Search en la barra de tareas y elige «Anclar a la barra de tareas».";
                    case "fr":return "Faites un clic droit sur l’icône Search dans la barre des tâches et choisissez « Épingler à la barre des tâches ».";
                    default:return L.S("Нажмите правой кнопкой на значок Search на панели задач и выберите «Закрепить на панели задач».",
                        "Right-click the Search icon on the taskbar and choose Pin to taskbar.",
                        "右键单击任务栏上的 Search 图标，选择“固定到任务栏”。");
                }
            }
        }
        void FitFeedback(){
            feedback.Measure(new Size(Math.Max(180,ActualWidth-28),Double.PositiveInfinity));
            PanelHeight=Extra(paneHeight);
            var host=Window.GetWindow(this) as FindWindow;
            if(host!=null)host.Fit(PanelHeight);
        }
        void Dismiss(){
            dismiss.Stop();
            if(feedback.Visibility==Visibility.Visible){
                feedback.Visibility=Visibility.Collapsed;FitFeedback();
            }
        }
        void Feedback(string text){
            if(closed||!IsVisible)return;
            feedback.Text=text;V.Name(feedback,"find-feedback",text);feedback.Visibility=Visibility.Visible;
            FitFeedback();dismiss.Stop();dismiss.Start();
        }
        bool pinning;
        internal async void Shortcut(bool pin){
            if(pinning)return;
            pinning=pin;
            try{
                if(!pin){DesktopShortcut();Feedback(Created);return;}
                // TaskbarManager acts on the current process. The background
                // owner is cliknwin, not the standalone Search executable.
                var owner=Window.GetWindow(this);
                if(owner!=null&&Application.Current.MainWindow==owner){
                    string directory=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                    if(!String.IsNullOrEmpty(directory)){
                        FindLink.Create(directory,FindLink.Target,Platform.UserStore);
                        bool? result=await FindLink.TryPin();
                        if(result.HasValue){
                            Feedback(result.Value?L.S("Поиск закреплён","Search is pinned","搜索已固定"):L.S("Закрепление отменено","Pinning canceled","已取消固定"));
                            return;
                        }
                    }
                }
                Feedback(PinHelp);
            }catch(Exception e){Feedback(pin?PinHelp:e.GetBaseException().Message);}
            finally{pinning=false;}
        }
        void Message(string text){notice.Text=text;notice.ToolTip=text;}
        void Detail(string text){
            if(kind==3)text=AppsLabel+" · "+programs.Count;
            info.Text=text;info.ToolTip=text;
        }
        void Release(bool all){
            generation++;
            foreach(var index in sources)if(!volumes.ContainsKey(index.Root))index.Dispose();
            if(all){
                foreach(var index in volumes.Values)index.Dispose();
                volumes.Clear();
            }
            sources.Clear();pendingUpdate=false;
        }
        void Summary(){
            string summary=L.S("В индексе","Indexed","已索引")+" · "+sources.Sum(x=>(long)x.Count).ToString("N0");
            if(sources.Count!=0){
                string live=L.S("Автообновление","Live updates","实时更新");
                if(sources.All(x=>x.JournalActive))live+=" · USN";
                if(sources.Any(x=>!x.Live))live=L.S("Обновить вручную","Manual refresh","手动更新");
                summary+="   ·   "+live;
            }
            string shortText=summary;
            long missed=sources.Sum(x=>x.Skipped);
            if(missed>0)summary+=L.S("   ·   Пропущено ","   ·   Skipped ","   ·   已跳过 ")+missed.ToString("N0");
            Detail(warning??shortText);
            if(kind!=3&&warning==null)info.ToolTip=summary+"\n"+Reload;
        }
        async void Tick(object sender,EventArgs e){
            if(closed||(!resident&&!IsVisible)||syncing||sources.Count==0)return;
            if(building!=null){
                // A final preview batch can arrive during an earlier query.
                if(pendingUpdate&&searching==null&&IsVisible)RefreshMatches();
                return;
            }
            int version=generation;
            syncing=true;
            var current=sources.ToArray();var token=lifetime.Token;
            try{
                var failed=new List<FindIndex>();
                bool changed=await Task.Run(()=>{
                    bool edit=false;
                    foreach(var index in current){
                        token.ThrowIfCancellationRequested();
                        try{edit|=index.Poll(token);}
                        catch(OperationCanceledException){throw;}
                        catch(Exception){failed.Add(index);}
                    }
                    return edit;
                });
                if(closed||generation!=version)return;
                if(failed.Count>0){
                    // A wrapped or reset journal invalidates its cursor. Keep
                    // other drives searchable and rebaseline the affected one.
                    foreach(var index in failed){
                        volumes.Remove(index.Root);
                        if(!fallback.Add(index.Root))manual.Add(index.Root);
                    }
                    Load(null,true);return;
                }
                if(changed){Summary();pendingUpdate=true;}
                if(pendingUpdate&&searching==null&&IsVisible)RefreshMatches();
            }catch(OperationCanceledException){}
            catch(Exception ex){if(!closed&&generation==version)Detail(ex.GetBaseException().Message);}
            finally{syncing=false;}
        }
        void RefreshMatches(){
            pendingUpdate=false;
            if(kind!=3&&!String.IsNullOrWhiteSpace(query.Text))Search(false,true);
        }
        bool SameRows(List<FindIndex.Hit> hits){
            if(results.Items.Count!=hits.Count)return false;
            for(int i=0;i<hits.Count;i++){
                var hit=(FindIndex.Hit)results.Items[i];
                if(hit.Size!=hits[i].Size||hit.Path!=hits[i].Path||hit.Folder!=hits[i].Folder)return false;
            }
            return true;
        }
        void ChangeScope(string path){
            if(building!=null)building.Cancel();
            folder=path;if(kind==3)kind=0;
            examples=false;Highlight();Load(null,true);
        }
        async void Load(SpaceScan scan,bool reuse=false){
            if(closed)return;
            Release(!reuse);
            if(!reuse){fallback.Clear();manual.Clear();}
            var source=new CancellationTokenSource();building=source;var ct=source.Token;
            Highlight();
            refresh.Content=V.Icon("\uE71A",14,"Accent");refresh.ToolTip=L.T("Остановить");V.Name(refresh,"find-refresh",refresh.ToolTip.ToString());
            warning=null;
            Search(false);
            try{
                var paths=folder==null?await Task.Run(()=>Fixed()):new[]{folder};
                ct.ThrowIfCancellationRequested();
                foreach(string path in paths){
                    FindIndex cached;
                    if(volumes.TryGetValue(path,out cached))sources.Add(cached);
                }
                if(sources.Count!=0)Search(false);
                foreach(string path in paths){
                    ct.ThrowIfCancellationRequested();
                    if(volumes.ContainsKey(path))continue;
                    string reading=L.S("Читаем имена","Reading names","正在读取名称")+"  ·  "+path;
                    Detail(reading);
                    FindIndex preview=null;
                    bool finished=false;
                    try{
                        bool notify=fallback.Contains(path),paused=manual.Contains(path);
                        bool cache=path.Length==3&&new DriveInfo(path).DriveType==DriveType.Fixed;
                        Action<FindIndex> publish=partial=>Dispatcher.BeginInvoke(new Action(()=>{
                            if(closed||finished||building!=source||ct.IsCancellationRequested)return;
                            if(preview!=partial){
                                if(preview!=null)sources.Remove(preview);
                                preview=partial;sources.Add(partial);
                            }
                            Detail(reading+"  ·  "+partial.Count.ToString("N0"));
                            if(IsVisible&&kind!=3&&!String.IsNullOrWhiteSpace(query.Text)){
                                pendingUpdate=true;
                                if(searching==null)RefreshMatches();
                            }
                        }),System.Windows.Threading.DispatcherPriority.Background);
                        Action<SpaceProgress> progress=state=>Dispatcher.BeginInvoke(new Action(()=>{
                            if(!closed&&!finished&&building==source&&!ct.IsCancellationRequested)
                                Detail(state.Location+"  ·  "+(state.Files+state.Folders).ToString("N0"));
                        }),System.Windows.Threading.DispatcherPriority.Background);
                        var index=await Task.Run(()=>FindIndex.OpenProgress(path,scan,ct,notify,paused,publish,progress));
                        if(ct.IsCancellationRequested){index.Dispose();ct.ThrowIfCancellationRequested();}
                        if(cache)volumes[path]=index;
                        if(preview!=null)sources.Remove(preview);
                        sources.Add(index);
                        preview=null;
                        Search(false,results.Items.Count>0);
                    }catch(OperationCanceledException){throw;}
                    catch(Exception ex){ct.ThrowIfCancellationRequested();warning=path+"  ·  "+ex.GetBaseException().Message;}
                    finally{
                        finished=true;
                        if(preview!=null&&building==source){sources.Remove(preview);preview.Dispose();}
                    }
                }
            }catch(OperationCanceledException){if(building==source)warning=L.S("Поиск остановлен. F5 — обновить.","Scan stopped. Press F5 to refresh.","扫描已停止。按 F5 刷新。");}
            catch(Exception e){if(building==source)warning=e.GetBaseException().Message;}
            finally{
                source.Dispose();
                if(!closed&&building==source){
                    building=null;refresh.Padding=new Thickness(0);refresh.Content=V.Icon("\uE72C");refresh.ToolTip=Reload;V.Name(refresh,"find-refresh",Reload);
                    Summary();Search(false,results.Items.Count>0);
                }
            }
        }
        bool IncludesApps(string term){
            return folder==null&&term.Length>0&&term.IndexOfAny(new[]{'*','?','\\',':','/'})<0;
        }
        async void Search(bool delay,bool live=false){
            pendingUpdate=false;
            if(searching!=null){searching.Cancel();searching=null;}
            if(!live){results.ItemsSource=null;empty.Visibility=Visibility.Visible;}
            string term=query.Text.Trim();
            bool blank=term.Length==0&&kind!=3;
            welcome.Visibility=blank&&examples?Visibility.Visible:Visibility.Collapsed;
            if(blank)Expand(examples?exampleHeight:0);
            else if(paneHeight==0)Expand(129);
            bool appsOnly=kind==3;
            if(appsOnly)Detail(AppsLabel);
            else if(building==null&&info.Text.StartsWith(AppsLabel+" · "))Summary();
            bool useApps=appsOnly||kind==0&&IncludesApps(term);
            var words=useApps?FindIndex.Terms(term):null;
            var appMatches=useApps?programs.Where(p=>words.All(t=>
                    (p.Name.IndexOf(t.Text,StringComparison.CurrentCultureIgnoreCase)>=0)!=t.Exclude))
                .OrderByDescending(p=>p.Name.Equals(term,StringComparison.CurrentCultureIgnoreCase)).ThenByDescending(p=>p.Name.StartsWith(term,StringComparison.CurrentCultureIgnoreCase)).ToList():new List<FindIndex.Hit>();
            if(sources.Count==0&&!appsOnly&&appMatches.Count==0){
                empty.Text=building==null?warning??L.S("Нет доступных дисков","No drives available","没有可用驱动器"):
                    L.S("Ищем файлы…","Looking for files…","正在查找文件…");
                if(!blank)Expand(129);
                Message(building!=null?L.S("Идёт индексация","Indexing","正在编制索引"):empty.Text);return;
            }
            if(blank){
                empty.Text=L.S("Быстрый поиск по формату","Find by file type","按类型快速查找");
                Message(L.S("Пример  ext:pdf;docx  !черновик","Example  ext:pdf;docx  !draft","示例  ext:pdf;docx  !草稿"));return;
            }
            var task=new CancellationTokenSource();searching=task;
            var token=task.Token;var data=sources.ToArray();int mode=kind;
            if(!live){empty.Text="";Message(L.S("Поиск…","Searching…","搜索中…"));}
            try{
                if(delay)await Task.Delay(58,token);
                var found=appsOnly?new FindIndex.Matches():await Task.Run(()=>FindIndex.Search(data,term,mode,token));
                if(appMatches.Count>0){
                    found.Total+=appMatches.Count;
                    if(appsOnly)found.Results.AddRange(appMatches);
                    else{
                        // Reserve the first five slots for apps. Fill otherwise
                        // empty slots too, so no matches vanish from short lists.
                        int first=Math.Min(5,appMatches.Count);
                        found.Results.InsertRange(0,appMatches.Take(first));
                        int spare=FindIndex.Matches.Limit-found.Results.Count;
                        if(spare<0)found.Results.RemoveRange(FindIndex.Matches.Limit,-spare);
                        else if(spare>0)found.Results.AddRange(appMatches.Skip(first).Take(spare));
                    }
                }
                if(closed||searching!=task)return;
                if(!live||!SameRows(found.Results)||found.Total==0){
                    var selected=results.SelectedItem as FindIndex.Hit;
                    results.ItemsSource=found.Results;
                    if(found.Total>0){
                        empty.Visibility=Visibility.Collapsed;
                        int keep=selected==null?-1:found.Results.FindIndex(x=>x.Path==selected.Path);
                        results.SelectedIndex=Math.Max(0,keep);
                        if(keep<0||results.IsKeyboardFocusWithin)results.ScrollIntoView(results.SelectedItem);
                    }else{
                        empty.Text=!appsOnly&&building!=null?L.S("Поиск…","Searching…","搜索中…"):
                            appsOnly&&loadingApps?L.S("Ищем программы…","Finding apps…","正在查找应用…"):L.S("Ничего не найдено","No matches","没有找到匹配项");
                        empty.Visibility=Visibility.Visible;
                    }
                }
                Expand(found.Results.Count==0?109:57+Math.Min(6,found.Results.Count)*ResultHeight);
                if(!appsOnly&&building!=null&&found.Total==0){
                    Message(L.S("Идёт индексация","Indexing","正在编制索引"));return;
                }
                string text=(!appsOnly&&building!=null?L.S("Уже найдено ","Found so far ","目前找到 "):L.S("Найдено ","Matches ","匹配 "))+found.Total.ToString("N0");
                if(found.Total>found.Results.Count)text+=L.S("   ·   Показано ","   ·   Showing ","   ·   显示 ")+found.Results.Count;
                Message(text);if(found.Total>0)notice.ToolTip="Enter — "+(found.Results[0].App?LaunchText:Reveal)+"\nCtrl+C — "+Copy;
            }catch(OperationCanceledException){}
            catch(Exception e){if(searching==task&&!closed)Message(e.GetBaseException().Message);}
            finally{if(searching==task)searching=null;task.Dispose();}
        }
        async void Action(FindIndex.Hit hit,bool copy){
            try{
                if(copy){Clipboard.SetText(hit.Path);Message(L.S("Путь скопирован","Path copied","已复制路径"));return;}
                if(hit.App){FindApps.Launch(hit);return;}
                if(!FindShell.Exists(hit.Path))throw new IOException(L.S("Объект недоступен. Обновите список клавишей F5.","Item unavailable. Press F5 to refresh.","项目不可用。按 F5 刷新。"));
                if(hit.Path.Length>=260){
                    var item=await Task.Run(()=>FindShell.Resolve(hit.Path));
                    try{
                        if(!closed&&!FindShell.Reveal(item))
                            Message(L.S("Проводник не может показать этот длинный путь. Нажмите Ctrl+C, чтобы скопировать его.","File Explorer cannot show this long path. Press Ctrl+C to copy it.","文件资源管理器无法显示此长路径。按 Ctrl+C 复制路径。"));
                    }finally{if(item!=IntPtr.Zero)Marshal.FreeCoTaskMem(item);}
                    return;
                }
                Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(hit.Path));
            }catch(Exception e){Message(e.GetBaseException().Message);}
        }
        public sealed class ResultRow:Decorator {
            // The ListBox recycles rows. Bind the marker and key hints to the
            // current container instead of caching selection on a search hit.
            static readonly Style SelectionOnly=SelectionStyle();
            static readonly Style RowActions=RowActionStyle();
            static System.Windows.Data.Binding RowState(string property){
                return new System.Windows.Data.Binding(property){
                    RelativeSource=new System.Windows.Data.RelativeSource(
                        System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(ListBoxItem),1)};
            }
            static Style SelectionStyle(){
                var style=new Style(typeof(Border));
                style.Setters.Add(new Setter(VisibilityProperty,Visibility.Collapsed));
                var selected=new DataTrigger{Binding=RowState("IsSelected"),Value=true};
                selected.Setters.Add(new Setter(VisibilityProperty,Visibility.Visible));
                style.Triggers.Add(selected);return style;
            }
            static Style RowActionStyle(){
                // Reserve the action area even when quiet. Tab and automation
                // can still reach both commands without a pointer.
                var style=new Style(typeof(Button),(Style)Application.Current.FindResource(typeof(Button)));
                style.Setters.Add(new Setter(OpacityProperty,0d));
                foreach(string state in new[]{"IsSelected","IsMouseOver","IsKeyboardFocusWithin"}){
                    var visible=new DataTrigger{Binding=RowState(state),Value=true};
                    visible.Setters.Add(new Setter(OpacityProperty,1d));
                    style.Triggers.Add(visible);
                }
                return style;
            }
            static string ParentLabel(FindIndex.Hit hit,int limit){
                if(hit.App)return L.S("Приложение Windows","Windows app","Windows 应用");
                int end=hit.Path.LastIndexOf('\\');
                string dir=hit.Path.Substring(0,Math.Min(hit.Path.Length,Math.Max(3,end)));
                if(hit.Root.Length>3&&dir.StartsWith(hit.Root,StringComparison.OrdinalIgnoreCase))
                    dir=dir.Substring(hit.Root.LastIndexOf('\\')+1);
                if(dir.Length<=limit)return dir;
                int cut=dir.IndexOf('\\',dir.Length-limit+5);
                bool whole=cut>=0&&cut<dir.Length-5;
                int tail=whole?cut+1:dir.Length-limit+6;
                if(Char.IsSurrogatePair(dir,tail-1))tail--;
                return dir.Substring(0,Char.IsSurrogatePair(dir,2)?4:3)+(whole?"…\\":"…")+dir.Substring(tail);
            }
            Button Command(FindIndex.Hit hit,bool copy,string verb,string key,string glyph,Grid shortcuts){
                var panel=V.Grid(30,0);
                V.At(panel,V.Icon(glyph,16,"Muted"));
                var label=One(key,11,"Muted",true);
                var hint=V.Box(label,"Card",4);hint.ClipToBounds=true;if(copy)hint.Visibility=Visibility.Collapsed;
                hint.Style=SelectionOnly;hint.VerticalAlignment=VerticalAlignment.Center;
                hint.Padding=new Thickness(5,1,5,2);hint.Margin=new Thickness(0,0,6,0);
                V.At(panel,hint,1);
                var button=V.Flat(panel,()=>Act(hit,copy),verb);
                button.Style=RowActions;
                button.ToolTip=verb+" · "+key;
                button.Height=32;button.VerticalAlignment=VerticalAlignment.Center;
                V.Name(button,copy?"find-row-copy":"find-row-open",verb+" · "+hit.Name);
                shortcuts.SizeChanged+=(s,e)=>{
                    if(e.WidthChanged)panel.ColumnDefinitions[1].Width=copy||e.NewSize.Width<410?new GridLength(0):GridLength.Auto;
                };
                return button;
            }
            void Act(FindIndex.Hit hit,bool copy){
                var view=OwnerView();if(view!=null)view.Action(hit,copy);
            }
            FindView OwnerView(){
                DependencyObject elem=this;
                while(elem!=null&&!(elem is FindView))elem=VisualTreeHelper.GetParent(elem);
                return (FindView)elem;
            }
            public ResultRow(){
                DataContextChanged+=(s,e)=>{
                    var hit=e.NewValue as FindIndex.Hit;
                    if(hit==null){Child=null;return;}
                    var row=V.Grid(60,-1,0,0);row.Height=ResultHeight;row.Margin=new Thickness(0,0,6,0);
                    var mark=new Border{Style=SelectionOnly,Width=3,Height=30,CornerRadius=new CornerRadius(1.5),
                        VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left};
                    mark.SetResourceReference(Border.BackgroundProperty,"Accent");V.At(row,mark);
                    var art=hit.App?FindApps.Icon(hit):null;
                    if(art!=null){
                        var icon=new Image{Source=art,Width=31,Height=31};
                        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
                        V.At(row,icon);
                    }else if(hit.App)V.At(row,V.IconTile("\uE71D","#48A7FF",31));
                    else V.At(row,SpaceArt.Item(hit.Name,hit.Folder,31));
                    string verb=hit.App?LaunchText:Reveal;
                    var pathLabel=One(ParentLabel(hit,46),12,"Muted");
                    var meta=V.Grid(0,-1);meta.Margin=V.M(2,0);V.At(meta,pathLabel,1);
                    var size=One(hit.App||hit.Folder?"":Platform.Size(hit.Size)+"   ·   ",12,"Muted");
                    V.At(meta,size);
                    var body=V.Stack(One(hit.Name,16,"Ink",true),meta);
                    body.Margin=new Thickness(0,0,6,0);body.VerticalAlignment=VerticalAlignment.Center;
                    body.SizeChanged+=(s0,e0)=>{
                        if(!e0.WidthChanged)return;
                        double width=e0.NewSize.Width;
                        size.Visibility=width<225?Visibility.Collapsed:Visibility.Visible;
                        pathLabel.Text=ParentLabel(hit,Math.Max(14,Math.Min(68,(int)(width/7)-(width<225?0:12))));
                    };
                    Action select=()=>{
                        var view=OwnerView();if(view==null)return;
                        var list=ItemsControl.ContainerFromElement(view.results,this) as ListBoxItem;
                        if(list!=null)list.IsSelected=true;
                    };
                    var open=V.Flat(body,select,hit.Name);
                    row.GotKeyboardFocus+=(sender,a)=>select();
                    open.MouseDoubleClick+=(sender,a)=>{if(a.ChangedButton==MouseButton.Left){a.Handled=true;Act(hit,false);}};
                    open.ToolTip=hit.Path+"\n"+(hit.App?
                        L.S("Дважды щёлкните, чтобы запустить приложение.","Double-click to launch the app.","双击启动应用。"):
                        L.S("Дважды щёлкните, чтобы показать в Проводнике.","Double-click to show in File Explorer.","双击在文件资源管理器中显示。"));
                    V.At(row,open,1);
                    V.At(row,Command(hit,true,Copy,"Ctrl+C","\uE8C8",row),2);
                    V.At(row,Command(hit,false,verb,"Enter",hit.App?"\uE8A7":"\uE838",row),3);
                    var menu=new System.Windows.Controls.ContextMenu{Style=(Style)Application.Current.FindResource("TrayPopup")};
                    SpaceView.Command(menu,"find-show",verb,()=>Act(hit,false));
                    SpaceView.Command(menu,"find-copy",Copy,()=>Act(hit,true));
                    row.ContextMenu=menu;
                    Child=row;
                };
            }
        }
    }
}

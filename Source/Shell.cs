using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Clicknwin {
    internal partial class Shell : Window {
        string page="home",lastStatus=L.T("Готово"),lastUiError="";
        readonly string initialFolder;
        bool busy,updating,renderPending;
        Grid layout,main,searchArea;ColumnDefinition sideCol;
        Border searchBox;
        Button guideButton;
        void SettingsFocus(){search.Focus();search.SelectAll();}
        StackPanel navigation,body,shelf;ScrollViewer scroll;
        Border removalHost;
        TextBox search;TextBlock searchHint,crumb,status;Button themeButton,refreshButton,languageButton;
        Ellipse statusDot;ProgressBar progress;
        readonly Dictionary<string,Button> navButtons=new Dictionary<string,Button>();
        readonly CommandSearch commands=new CommandSearch();
        int renderRevision;
        DispatcherOperation pendingQuery;
        // A paste, IME composition or a burst of keystrokes may raise several
        // TextChanged events before WPF can draw one frame. Build only the last.
        void QueryChanged(){
            if(body==null)return;
            if(String.IsNullOrWhiteSpace(search.Text)){Render();return;}
            ++renderRevision;
            if(pendingQuery!=null)return;
            pendingQuery=Dispatcher.BeginInvoke(new Action(()=>{
                pendingQuery=null;
                if(!busy&&!updating)Render();
            }),DispatcherPriority.Background);
        }
        internal Shell(string file){
            initialFolder=file;Title=Brand.DisplayName;FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;UseLayoutRounding=true;SnapsToDevicePixels=true;
            var wa=SystemParameters.WorkArea;Width=Math.Min(980,Math.Max(735,wa.Width-48));Height=Math.Min(690,Math.Max(480,wa.Height-56));
            MinWidth=Math.Min(735,wa.Width);MinHeight=Math.Min(480,wa.Height);
            SetResourceReference(BackgroundProperty,"Canvas");SetResourceReference(ForegroundProperty,"Ink");
            Icon=Platform.AssetIcon("brand",256);
            Brand.Attach(this);
            SourceInitialized+=(s,e)=>{Skin.Chrome(this);HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(WindowsMessage);};
            Closing+=(s,e)=>{if(busy){e.Cancel=true;SetStatus(L.T("Дождитесь завершения текущего действия."));}
                else if(!exitTray&&!standaloneTool&&IsVisible&&initialFolder==null&&StayInTray()&&!Dispatcher.HasShutdownStarted){
                    e.Cancel=true;MinimizeToTray();ExplainTrayOnce();
                }
            };
            Closed+=(s,e)=>{quickLauncher=false;StartSearchMode(false,false);if(quickWindow!=null)quickWindow.Close();if(spaceView!=null)spaceView.Stop();ReleaseSearch();noticeTimer.Stop();SystemEvents.UserPreferenceChanged-=Preferences;StopTimer();StopAwake();DesktopWatch.Change(false);ReleaseTray();CancelInspection();};
            SystemEvents.UserPreferenceChanged+=Preferences;
            Build();Render();SizeChanged+=(s,e)=>{
                sideCol.Width=new GridLength(ActualWidth<850?181:211);
                FitSidebar();
                // Grids on Home and the folder palette reflow on their own.
                if(e.WidthChanged && (page=="tray"&&programSection==0&&(e.PreviousSize.Width<950)!=(e.NewSize.Width<950)||page=="appearance"&&appearanceFilter!="Значки"&&(e.PreviousSize.Width<858)!=(e.NewSize.Width<858)) && !busy && IsLoaded)ScheduleRender();
            };
            Activated+=(s,e)=>{
                if(!IsLoaded||busy||updating||quickWindow!=null)return;
                // Returning focus from the player's popup must not dispose its
                // live preview or reconstruct the controls under the pointer.
                if(page=="appearance"&&appearanceFilter=="Панель задач"&&search.Text.Length==0)return;
                // Keep a fresh snapshot through help dialogs and short focus
                // changes. Mutating actions and F5 invalidate it explicitly.
                if(programReadError!=null)InvalidatePrograms();
                if(search.Text.Length>0||!(page=="tray"&&programSection!=0)&&page!="uninstall"&&page!="startup"&&page!="clean"&&page!="space"&&page!="device"&&page!="packages")ScheduleRender();
            };
            PreviewMouseDown+=(s,e)=>{if(guideOpen&&guideHost!=null&&!guideHost.IsMouseOver&&!guideButton.IsMouseOver)DismissTip();};
            PreviewMouseWheel+=(s,e)=>{if(guideOpen)DismissTip();};
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.F1&&Keyboard.Modifiers==ModifierKeys.None&&guideButton.IsVisible&&!busy){
                    e.Handled=true;if(!e.IsRepeat&&(!guideOpen||guidePage=="home"))ToggleGuide();return;
                }
                if(guideOpen&&guideHost!=null&&e.Key!=Key.Tab&&(e.Key==Key.Escape||!guideHost.IsKeyboardFocusWithin)){
                    DismissTip();if(e.Key==Key.Escape)e.Handled=true;
                }
            };
            PreviewKeyDown+=KeyDownHandler;
            if(initialFolder!=null){
                EventHandler once=null;
                once=(s,e)=>{ContentRendered-=once;Dispatcher.BeginInvoke(new Action(()=>SelectedFolder(initialFolder)));};
                ContentRendered+=once;
            }
        }
        void Preferences(object sender,UserPreferenceChangedEventArgs e){
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(()=>{if(!IsVisible)return;if(!busy && L.Mode=="system" && L.Refresh())RefreshLanguage();if(Skin.Mode=="system"){
                bool d=Platform.Dword(Platform.Personalize,"AppsUseLightTheme",1)==0;
                if(d!=Skin.Dark){Skin.Apply();Skin.Chrome(this);UpdateNav();}
            }}));
        }
        IntPtr WindowsMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){
            if(msg==0xFF&&wheel)ScrollVolume(lp);
            if(msg==0x312&&wp.ToInt32()==QuickId&&!busy){OpenQuickSearch();handled=true;}
            if(msg==0x312 && wp.ToInt32()==0x4914){
                try{string result=PinWindows.Toggle();Record(L.T("Поверх окон"),L.T("Готово"),result);SetStatus(result);}
                catch(Exception e){SetStatus(e.Message);Record(L.T("Поверх окон"),L.T("Ошибка"),e.Message);}
                handled=true;
            }
            return IntPtr.Zero;
        }
        void ScheduleRender(){
            if(renderPending)return;renderPending=true;
            Dispatcher.BeginInvoke(new Action(()=>{
                // Activation and scan results can arrive between mouse-down and click.
                // Replacing a captured control here would swallow the first click.
                if(IsMouseCaptureWithin){
                    AddHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler(RenderAfterCapture),true);
                    return;
                }
                renderPending=false;
                if(IsLoaded&&!busy&&!updating)Render(true);
            }),System.Windows.Threading.DispatcherPriority.Background);
        }
        void RenderAfterCapture(object sender,MouseEventArgs e){
            RemoveHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler(RenderAfterCapture));
            renderPending=false;
            ScheduleRender();
        }
        void KeyDownHandler(object sender,KeyEventArgs e){
            // Cleanup keeps the window busy. Escape requests the same cooperative
            // stop as its button without interrupting an in-progress file operation.
            if(e.Key==Key.Escape&&cleanup!=null){
                if(!cleanup.IsCancellationRequested){
                    cleanup.Cancel();
                    SetStatus(L.T("Завершаем текущую операцию…"));
                }
                e.Handled=true;
                return;
            }
            if(busy)return;
            if(e.Key==Key.F&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){OpenQuickSearch();e.Handled=true;}
            else if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control){SettingsFocus();e.Handled=true;}
            else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&page=="tray"&&search.Text.Length==0){
                if(programSection!=1){
                    CancelInspection();inspectionError=null;programSection=1;Render();
                }
                if(storeSearch!=null){storeSearch.Focus();storeSearch.SelectAll();e.Handled=true;}
            }
            else if(e.Key==Key.L&&Keyboard.Modifiers==ModifierKeys.Control&&SpaceVisible&&spaceView!=null){
                spaceView.EditPath();e.Handled=true;
            }
            else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&SpaceVisible&&spaceView!=null&&spaceView.FindFiles())e.Handled=true;
            else if(e.Key==Key.F5&&!busy){Reload();e.Handled=true;}
            else if(e.Key==Key.Escape&&search.Text.Length!=0){search.Clear();e.Handled=true;}
        }
        Grid sidebar,navViewport;
        ScrollViewer navScroll;
        Border navDivider,footDivider;
        void FitNavRows(){
            if(navViewport==null||navViewport.ActualHeight<=0)return;
            int count=navigation.Children.OfType<Button>().Count();
            if(count==0)return;
            // Work in device pixels. Leave space for the divider when it fits,
            // then compress all rows before falling back to whole-item scrolling.
            var source=PresentationSource.FromVisual(this);
            double dpi=source==null?1:source.CompositionTarget.TransformToDevice.M22;
            double pixels=Math.Floor((navViewport.ActualHeight-4)*dpi+.001);
            double min=Math.Ceiling(24*dpi);
            bool divided=pixels>=count*Math.Ceiling(29*dpi)+Math.Ceiling(15*dpi);
            bool paged=pixels<count*min;
            int rows=paged?Math.Max(1,(int)Math.Floor(pixels/min)):count;
            double row=Math.Min(Math.Floor(41*dpi),Math.Floor((pixels-(divided?Math.Ceiling(15*dpi):0))/rows))/dpi;
            navDivider.Visibility=divided?Visibility.Visible:Visibility.Collapsed;
            navScroll.CanContentScroll=paged;
            navScroll.VerticalScrollBarVisibility=paged?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
            foreach(var button in navigation.Children.OfType<Button>()){
                button.MinHeight=0;button.Height=Math.Max(24,row);
            }
            navScroll.Height=paged?rows*Math.Max(24,row):Double.NaN;
        }
        void FitSidebar(){
            double h=layout.ActualHeight>0?layout.ActualHeight:ActualHeight-40;
            bool compact=h<484,small=h<690||ActualWidth<890;
            sidebar.RowDefinitions[0].Height=new GridLength(compact?5:10);
            footDivider.Margin=compact?new Thickness(10,3,10,4):new Thickness(10,6,10,8);
            double available=Math.Max(compact?24:29,Math.Min(41,Math.Floor((h-(compact?42:50))/Math.Max(1,navButtons.Count))));
            foreach(var n in navButtons.Values){
                if(n.Parent!=navigation)n.MinHeight=available;n.Margin=V.M(0,0);n.Padding=new Thickness(0,1,0,1);
                var content=(Grid)n.Content;
                content.ColumnDefinitions[1].Width=new GridLength(small?35:38);
                var icon=(System.Windows.Shapes.Path)content.Children[1];icon.Width=icon.Height=compact?15:17;
                var label=(TextBlock)content.Children[2];
                label.FontSize=small?13:13.5;
                if(n==navButtons["uninstall"])label.Text=ActualWidth<850?L.S("Удаление","Uninstaller","卸载应用"):RemovalTitle;
            }
            FitNavRows();
        }
        WindowFrame frame;
        void Build(){
            Language=L.Tag;
            layout=V.Grid(ActualWidth>0&&ActualWidth<850?181:211,-1);layout.SetResourceReference(Panel.BackgroundProperty,"Surface");sideCol=layout.ColumnDefinitions[0];
            var side=sidebar=new Grid();side.SetResourceReference(Panel.BackgroundProperty,"Side");V.Rows(side,10,-1,0);V.At(layout,side);
            languageButton=LanguageButton();
            navigation=new StackPanel{Margin=new Thickness(9,0,9,0)};
            AddNav("home",L.T("Главная"));AddNav("tray",StoreTitle);
            AddNav("uninstall",RemovalTitle);
            AddNav("clean",L.T("Очистка"));AddNav("space","FreeSpace");
            EnableSpaceDrop(navButtons["space"]);
            navDivider=V.Rule();navDivider.Margin=new Thickness(12,6,12,6);navigation.Children.Add(navDivider);
            foreach(string id in new[]{"appearance","menu","system","drivers","apps","tools"}){
                var section=Catalog.Sections.Single(x=>x.Id==id);AddNav(id,section.Name);
            }
            navViewport=V.Grid(-1);navScroll=V.Scroll(navigation);navScroll.VerticalAlignment=VerticalAlignment.Top;navScroll.Margin=V.M(2,2);
            V.At(navViewport,navScroll);V.At(side,navViewport,0,1);
            navViewport.SizeChanged+=(s,e)=>FitNavRows();
            var foot=new StackPanel{Margin=new Thickness(9,0,9,6)};
            footDivider=V.Rule();footDivider.Margin=new Thickness(10,6,10,8);foot.Children.Add(footDivider);
            var startupTab=MakeNav("startup",L.T("Автозагрузка"));
            startupTab.ToolTip=L.T("Перетащите сюда ярлыки или EXE");
            EnableStartupDrop(startupTab,true);foot.Children.Add(startupTab);
            foot.Children.Add(MakeNav("journal",L.T("Журнал действий")));
            foot.Children.Add(MakeNav("device",L.T("Об устройстве")));
            V.At(side,foot,0,2);side.SizeChanged+=(s,e)=>FitSidebar();
            main=new Grid();main.MaxWidth=1050;V.Rows(main,0,-1,0);V.At(layout,main,1);
            main.Background=Brushes.Transparent;EnableStartupDrop(main,false);
            var header=V.Grid(-1,37,37,37,37,37);V.At(header,languageButton,5);header.Margin=new Thickness(19,1,15,0);
            crumb=V.Text(L.T("Главная"),22,"Ink",true);crumb.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");crumb.Margin=new Thickness(0,0,8,0);
            var titleBox=new Viewbox{Child=crumb,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,MaxHeight=42};V.At(header,titleBox);
            var searchName=L.S("Поиск настроек","Find a setting","搜索设置");
            searchArea=V.Grid(36,-1,0);
            var glass=V.Icon("\uE721",14,"Muted");glass.IsHitTestVisible=false;V.At(searchArea,glass);
            search=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0,1,0,1),FontSize=13,MaxLength=160};
            var contentHost=new FrameworkElementFactory(typeof(ScrollViewer),"PART_ContentHost");
            contentHost.SetValue(FocusableProperty,false);
            search.Template=new ControlTemplate(typeof(TextBox)){VisualTree=contentHost};
            V.Name(search,"Search",searchName);search.ToolTip=searchName+" · Ctrl+K";V.At(searchArea,search,1);
            searchHint=V.Text(searchName,13,"Muted");searchHint.Margin=new Thickness(5,0,3,0);searchHint.IsHitTestVisible=false;searchHint.TextWrapping=TextWrapping.NoWrap;searchHint.TextTrimming=TextTrimming.CharacterEllipsis;V.At(searchArea,searchHint,1);
            var shortcut=V.Text("Ctrl K",10,"Muted",true);shortcut.TextAlignment=TextAlignment.Center;
            var keys=V.Box(shortcut,"Canvas",4);keys.Width=46;keys.Height=18;keys.Margin=new Thickness(0,0,6,0);keys.VerticalAlignment=VerticalAlignment.Center;
            keys.IsHitTestVisible=false;V.At(searchArea,keys,2);
            var clear=V.IconButton("\uE711",L.T("Очистить поиск"),()=>{search.Clear();search.Focus();});
            clear.MinHeight=0;clear.Height=24;clear.Width=26;clear.Visibility=Visibility.Collapsed;V.At(searchArea,clear,2);
            searchBox=V.Box(searchArea,"Card",7);searchBox.Height=28;
            searchBox.MouseLeftButtonDown+=(s,e)=>{if(!e.Handled)search.Focus();};
            search.GotKeyboardFocus+=(s,e)=>searchBox.SetResourceReference(Border.BorderBrushProperty,"Accent");
            search.LostKeyboardFocus+=(s,e)=>searchBox.SetResourceReference(Border.BorderBrushProperty,"Line");
            searchHint.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            double promptWidth=searchHint.DesiredSize.Width;
            Action showShortcut=()=>keys.Visibility=search.Text.Length==0&&searchArea.ActualWidth>=36+promptWidth+keys.Width+keys.Margin.Right+2?
                Visibility.Visible:Visibility.Collapsed;
            searchArea.SizeChanged+=(s,e)=>showShortcut();
            search.TextChanged+=(s,e)=>{
                bool blank=search.Text.Length==0;
                showShortcut();searchHint.Visibility=blank?Visibility.Visible:Visibility.Collapsed;
                clear.Visibility=blank?Visibility.Collapsed:Visibility.Visible;
                QueryChanged();
            };
            var help=L.S("Подсказки по разделу","Page tips","页面提示");
            guideButton=V.IconButton("\uE897",help,ToggleGuide);
            V.Name(guideButton,"page-help",help);V.At(header,guideButton,2);
            themeButton=V.IconButton("\uE793",L.T("Сменить тему интерфейса"),()=>{Skin.Cycle();Skin.Chrome(this);UpdateNav();});
            themeButton.ContextMenu=SpaceView.Menu(themeButton);
            SpaceView.Command(themeButton.ContextMenu,"system-theme",L.T("Тема интерфейса: ")+L.T("как в Windows"),()=>{Skin.SetMode("system");Skin.Chrome(this);UpdateNav();});
            V.Name(themeButton,"Theme",L.T("Тема интерфейса"));V.At(header,themeButton,3);
            refreshButton=V.IconButton("\uE72C",L.T("Перечитать состояние Windows (F5)"),()=>{Reload();});
            V.Name(refreshButton,"RefreshState",L.T("Перечитать состояние Windows (F5)"));V.At(header,refreshButton,4);
            var appUpdates=V.IconButton("\uE896",UpdateTitle,OpenUpdates);
            V.Name(appUpdates,"app-update",UpdateTitle);V.At(header,appUpdates,1);
            header.Height=56;
            releaseBar=new Border{Margin=new Thickness(19,0,19,12),Visibility=Visibility.Collapsed};
            V.At(main,V.Stack(header,releaseBar));
            body=new StackPanel{Margin=new Thickness(19,0,19,24)};
            var center=V.Grid(-1);V.Rows(center,0,-1,0);V.At(main,center,0,1);
            purchaseBar=new Border{Margin=new Thickness(19,5,19,12),Visibility=Visibility.Collapsed};V.At(center,purchaseBar,0,2);
            shelf=new StackPanel{Margin=new Thickness(19,0,19,0)};V.At(center,shelf);
            scroll=V.Scroll(body);V.At(center,scroll,0,1);
            scroll.ScrollChanged+=(sender,ev)=>{
                if(!busy&&loadMoreStore!=null&&ev.VerticalChange>0&&scroll.ScrollableHeight-scroll.VerticalOffset<140)
                    loadMoreStore();
            };
            removalHost=new Border{Margin=new Thickness(19,0,19,18),Visibility=Visibility.Collapsed};V.At(center,removalHost,0,1);
            spaceHost=new Border{Margin=new Thickness(19,0,19,18),Visibility=Visibility.Collapsed};V.At(center,spaceHost,0,1);
            AddGuideLayer(center);
            var bottom=V.Grid(18,-1,0);bottom.Margin=new Thickness(9,3,9,3);bottom.MinHeight=32;
            statusDot=new Ellipse{Width=7,Height=7};statusDot.SetResourceReference(Shape.FillProperty,"Good");V.At(bottom,statusDot);
            status=V.Text(lastStatus,13);status.Margin=new Thickness(4,2,9,2);status.TextTrimming=TextTrimming.CharacterEllipsis;
            status.MaxHeight=40;V.At(bottom,status,1);
            var more=V.Flat(V.Text(L.T("Журнал действий"),12,"Accent"),()=>Go("journal"),L.T("Журнал действий"));
            more.Padding=new Thickness(6,0,6,0);V.At(bottom,more,2);
            messageBar=V.Box(bottom,"Card",8);messageBar.Visibility=Visibility.Collapsed;messageBar.Margin=new Thickness(19,4,19,9);
            // Separate layout slots keep the track clear of text, even when the
            // action starts before its first status update.
            progress=V.Meter(3);progress.Visibility=Visibility.Collapsed;
            progress.Margin=new Thickness(19,5,19,3);
            progress.IsVisibleChanged+=(s,e)=>more.Visibility=progress.IsVisible?Visibility.Collapsed:Visibility.Visible;
            V.At(main,V.Stack(progress,messageBar),0,2);
            if(frame==null)frame=new WindowFrame(this);
            frame.Show(layout,searchBox);UpdateNav();
        }
        Border messageBar;
        Button MakeNav(string id,string label){
            var grid=V.Grid(5,38,-1);
            var rail=V.Box(null,"Accent",2,0,false);rail.Width=3;rail.Height=15;rail.VerticalAlignment=VerticalAlignment.Center;V.At(grid,rail);
            V.At(grid,NavigationArt.Icon(id),1);
            var t=V.Text(label,14,"Ink");t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;t.Margin=new Thickness(1,0,3,0);V.At(grid,t,2);
            var b=V.Flat(grid,()=>Go(id),label);b.Margin=V.M(0,3);b.Padding=new Thickness(0,7,0,7);b.MinHeight=38;
            b.ToolTip=id=="tray"?StoreTitle+" · "+L.T("Программы"):label;V.Name(b,"nav-"+id,label);navButtons[id]=b;return b;
        }
        void AddNav(string id,string name){navigation.Children.Add(MakeNav(id,name));}
        void UpdateNav(){
            string active=page=="icons"?"appearance":page=="packages"?"apps":page;
            foreach(var kv in navButtons){
                bool selected=kv.Key==active && String.IsNullOrWhiteSpace(search==null?null:search.Text);
                if(selected)kv.Value.SetResourceReference(Control.BackgroundProperty,"Selected");else kv.Value.Background=Brushes.Transparent;
                Grid g=(Grid)kv.Value.Content;g.Children[0].Visibility=selected?Visibility.Visible:Visibility.Hidden;
                ((System.Windows.Shapes.Path)g.Children[1]).SetResourceReference(Shape.StrokeProperty,selected?"Accent":"Muted");
                ((TextBlock)g.Children[2]).SetResourceReference(TextBlock.ForegroundProperty,selected?"Accent":"Ink");
                ((TextBlock)g.Children[2]).FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            }
            if(themeButton!=null){
                ((TextBlock)themeButton.Content).Text=Skin.Dark?"\uE706":"\uE708";
                themeButton.ToolTip=L.T("Тема интерфейса: ")+(Skin.Mode=="system"?L.T("как в Windows"):Skin.Mode=="dark"?L.T("тёмная"):L.T("светлая"))+L.S(". Щелчок меняет тему, правый щелчок возвращает тему Windows.",". Click to switch. Right-click for Windows theme.", "。单击切换，右键可跟随系统。");
            }
        }
        void Reload(){if(SpaceVisible){spaceView.RefreshScan();return;}storeStars=null;storeStarsError=null;ResetStoreProof();InvalidatePrograms();ResetPage();Render(true);if(inspection==null&&!waitingForPrograms&&storeSearch==null)SetStatus(L.T("Состояние перечитано из Windows."));else messageBar.Visibility=Visibility.Collapsed;}
        void Go(string id){
            if(busy)return;
            if(id=="icons"){appearanceFilter="Значки";id="appearance";}
            bool toUpdates=id=="app-updates";
            if(toUpdates){id="tray";showIgnored=false;}
            if(page!=id)ResetPage();
            if(id=="tray"){programSection=toUpdates?2:0;CancelInspection();inspectionError=null;}
            page=id;
            messageBar.Visibility=Visibility.Collapsed;
            // Clearing the search field already invokes Render via TextChanged.
            if(search.Text.Length>0)search.Clear();else Render();
            Button current;
            string section=id=="packages"?"apps":id;
            if(navButtons.TryGetValue(section,out current)&&current.Parent==navigation)current.BringIntoView();
        }
        void Render(bool keep=false){
            if(updating||body==null)return;
            if(pendingQuery!=null){pendingQuery.Abort();pendingQuery=null;}
            updating=true;
            ++renderRevision;
            double offset=keep?storeRestoreOffset??scroll.VerticalOffset:0;
            int restoredRows=keep&&storeSearch!=null?visibleStoreRows:0;
            string catalogTarget=keep?CatalogFocusId():null;
            int catalogStart=catalogTarget=="catalog-query"?storeSearch.SelectionStart:0;
            int catalogLength=catalogTarget=="catalog-query"?storeSearch.SelectionLength:0;
            var focused=page=="tray"&&KeyboardInteraction?Keyboard.FocusedElement as Button:null;
            string focusId=focused!=null&&shelf.IsKeyboardFocusWithin?AutomationProperties.GetAutomationId(focused):null;
            visibleStoreRows=0;storeRestoreOffset=null;
            try{
                waitingForPrograms=false;
                storeSearch=null;refreshStore=null;refreshLaunchButtons=null;loadMoreStore=null;
                purchaseBar.Visibility=Visibility.Collapsed;purchaseBar.Child=null;
                body.Children.Clear();shelf.Children.Clear();UpdateNav();string query=search.Text.Trim();
                RefreshReleaseBar();
                main.AllowDrop=page=="startup" && query.Length==0;
                bool disk=SpaceVisible;
                ShowGuide(query);
                removalHost.Child=null;removalHost.Visibility=Visibility.Collapsed;
                scroll.Visibility=disk?Visibility.Collapsed:Visibility.Visible;
                spaceHost.Visibility=disk?Visibility.Visible:Visibility.Collapsed;
                if(disk){
                    Heading("FreeSpace",null);
                    if(spaceView==null)spaceView=new SpaceView(this);
                    spaceView.Attach(spaceHost);
                }else if(query!=""){
                    var matches=commands.Find(query);
                    string corrected=matches.Correction==null?"":"  ·  "+L.S("Поиск по запросу «","Showing results for “","搜索「")+
                        matches.Correction+L.S("»","”","」");
                    bool browseStore=IsStoreQuery(query);
                    var fromShelf=browseStore?PackageShelf.All.Length:PackageShelf.Filter(query,null).Count();
                    Heading(L.T("Результаты поиска"),L.T("Найдено: ")+(matches.Count+fromShelf)+corrected);
                    if(fromShelf>0){
                        var link=V.Btn(StoreTitle+"   ·   "+PackageShelf.Title+"   ·   "+fromShelf,()=>{
                            programSection=1;shelfQuery=browseStore?"":query;shelfGroup=null;
                            storeFilter=StoreFilter.All;ResetPage();page="tray";search.Clear();
                        });
                        V.Name(link,"store-results",link.Content.ToString());
                        link.Margin=V.M(0,8);body.Children.Add(link);
                    }
                    if(matches.Cursor)body.Children.Add(V.Btn(CursorTheme.Title,()=>{appearanceFilter="Курсор";Go("appearance");}));
                    if(matches.Selection)SelectionColorsSetting();
                    if(matches.Background){BackgroundSettings();ShortcutSettings();}
                    if(matches.ClearBar)TaskbarSetting();
                    if(matches.Removal)body.Children.Add(V.Btn(RemovalTitle,()=>Go("uninstall")));
                    if(matches.Apps.Count>0)TrayPage(matches.Apps);
                    if(matches.Count==0&&fromShelf==0)body.Children.Add(V.Text(L.T("Попробуйте «значки», «кэш» или «драйверы»."),14,"Muted"));
                    else SearchDetails(matches.Features,matches.Music,matches.Apps.Count>0,renderRevision);
                }else if(page=="home"){Home();}
                else if(page=="tray"){ProgramTabs(focusId);if(programSection==1)PackageBrowser(restoredRows,offset);else if(programSection==2)DrawUpdates();else TrayPage();}
                else if(page=="uninstall"){DrawUninstaller();}
                else if(page=="clean"){DrawClean();}
                else if(page=="startup"){DrawStartup();}
                else if(page=="device"){DrawDevice();}
                else if(page=="packages"){DrawPackages();}
                else if(page=="icons"){page="appearance";appearanceFilter="Значки";SectionPage(Catalog.Sections.First(s=>s.Id==page));}
                else if(page=="journal"){crumb.Text=L.T("Журнал действий");History();}
                else{
                    SectionPage(Catalog.Sections.First(s=>s.Id==page));
                }
            }finally{updating=false;}
            scroll.ScrollToVerticalOffset(offset);
            if(storeSearch!=null&&!String.IsNullOrEmpty(catalogTarget)){
                if(catalogTarget=="catalog-query")storeSearch.Select(catalogStart,catalogLength);
                RestoreCatalogControl(catalogTarget);
            }
        }
        // Let WPF paint application matches and process input before building
        // large groups. A newer query or any navigation retires the old work.
        async void SearchDetails(List<Feature> result,bool music,bool hasApps,int revision){
            if(hasApps&&result.Count>18){
                await Dispatcher.Yield(DispatcherPriority.Background);
                if(revision!=renderRevision||!IsLoaded||busy)return;
            }
            // Amortize layout across small sections. A typical short list fits
            // into a single frame, so yielding per section just repeats layout.
            var batch=System.Diagnostics.Stopwatch.StartNew();
            if(music)MusicSetting();
            var settings=result.Where(StagedSetting).ToArray();
            if(settings.Length!=0){
                SelectionPage(settings,false,true);
                result.RemoveAll(StagedSetting);
            }
            foreach(var section in result.GroupBy(f=>f.Section)){
                if(batch.ElapsedMilliseconds>=16){
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    if(revision!=renderRevision||!IsLoaded||busy)return;
                    batch.Restart();
                }
                FeatureGroup(Catalog.Sections.First(s=>s.Id==section.Key).Name,section);
            }
        }
        void Heading(string title,string subtitle){
            crumb.Text=title;
            if(!String.IsNullOrEmpty(subtitle)){
                var t=V.Text(subtitle,14,"Muted");t.Margin=V.M(0,14);body.Children.Add(t);
            }
        }
        void Subhead(string text){var t=V.Text(text,16,"Ink",true);t.Margin=V.M(6,10);body.Children.Add(t);}
        static readonly Dictionary<string,string> Glyphs=new Dictionary<string,string>{
            {"extensions","\uE8B7"},{"hidden","\uE7B3"},{"seconds","\uE917"},{"endtask","\uE7E8"},{"blue","\uE8B7"},
            {"hide-arrows","\uE8A7"},{"folder","\uE8D5"},{"blue-view","\uE890"},{"pc","\uE7F4"},{"icons-only","\uE91B"},{"folder-options","\uE713"},
            {"wallpaper","\uE91B"},{"app-theme","\uE771"},{"shell-theme","\uE706"},{"icons","\uE8A9"},{"timer","\uE916"},{"awake","\uE706"},{"batch-rename","\uE8AC"},{"clipboard-text","\uE8C8"},{"mouse","\uE962"},
            {"menu-ico","\uE790"},{"menu-jpg","\uEB9F"},{"menu-cmd","\uE756"},{"menu-restart","\uE72C"},{"menu-clear","\uE77F"},
            {"context-path","\uE8C8"},{"context-folder","\uE8B7"},{"power","\uE945"},{"temp","\uE74D"},{"refresh","\uE72C"},
            {"day","\uE787"},{"taskview","\uE7C4"},{"pin","\uE718"},{"classic-menu","\uE8FD"},{"locks","\uE72E"}
        };
        static string RowGlyph(Feature f){
            string glyph;
            if(Glyphs.TryGetValue(f.Id,out glyph))return glyph;
            if(f.IsLink)return "\uE8A7";
            if(Packages.Online.ContainsKey(f.Id)||Packages.IsManaged(f.Id))return "\uE896";
            return Catalog.Sections.First(s=>s.Id==f.Section).Glyph;
        }
        void FeatureGroup(string title,IEnumerable<Feature> items){
            var shown=items.Where(f=>f.Available).ToArray();
            if(shown.Length==0)return;
            Subhead(title);var stack=new StackPanel();
            foreach(var f in shown){if(stack.Children.Count>0)stack.Children.Add(V.Rule());stack.Children.Add(FeatureRow(f));}
            var container=V.Box(stack,"Card",9,0);container.Margin=V.M(0,16);body.Children.Add(container);
        }
        UIElement FeatureRow(Feature f){
            if(f.Id=="context-manager"){
                string path=PortableApps.Manager();
                var area=V.Grid(32,-1,0);area.Margin=new Thickness(15,10,15,10);
                V.At(area,V.Icon("\uE8FD",18,"Ink"));
                var labels=V.Stack(V.Text(f.Title,14,"Ink",true),V.Text(path!=null?L.T("Версия 3.3.3.1  ·  Windows запросит права администратора"):f.Detail,12,"Muted"));
                labels.ToolTip=path??f.Detail;labels.Margin=new Thickness(8,0,12,0);V.At(area,labels,1);
                var action=V.Btn(path==null?L.T("Установить"):L.T("Открыть"),()=>Operate(f,null),path==null);
                V.Name(action,"act-"+f.Id,(path==null?L.T("Установить "):L.T("Открыть "))+f.Title);
                V.At(area,action,2);return area;
            }
            if(DirectInstall.Browser(f.Id)){
                var info=DirectInstall.BrowserInfo(DirectInstall.Browsers.First(x=>x.Id==f.Id));
                var line=V.Grid(42,-1,0);line.Margin=new Thickness(15,9,15,9);
                var art=AppIcon(info,26);art.HorizontalAlignment=HorizontalAlignment.Left;V.At(line,art);
                V.At(line,V.Text(f.Title,14,"Ink",true),1);
                string verb=info.Installed?L.T("Открыть"):L.T("Установить");
                var open=V.Btn(verb,()=>{if(info.Installed)OpenProgram(info);else InstallProgram(info);},!info.Installed);
                V.Name(open,"act-"+f.Id,verb+" · "+f.Title);V.At(line,open,2);
                return line;
            }
            var row=V.Grid(27,-1,0);row.Margin=new Thickness(15,11,15,11);row.MinHeight=42;V.At(row,V.Icon(RowGlyph(f),18,"Ink"));
            var detail=f.Id=="endtask"?L.S("Завершает приложение без сохранения. Нажмите правой кнопкой на его значок.","Right-click an app icon to end it without saving.","右键单击应用图标即可强制结束，未保存的内容会丢失。"):f.Detail;
            var title=V.Text(f.Title,14,"Ink");var hint=V.Text(detail,12,"Muted");hint.Margin=V.M(4,0);
            var text=V.Stack(title,hint);text.Margin=new Thickness(12,0,14,0);V.At(row,text,1);
            if(!f.Available){V.At(row,V.Text(L.T("Недоступно в этой версии Windows"),12,"Muted"),2);return row;}
            if(f.Read!=null||f.Id=="pin"){
                bool value=false;string err=null;try{value=f.Id=="pin"?PinWindows.Enabled:f.Read();}catch(Exception e){err=e.Message;}
                var sw=new CheckBox{IsChecked=value,Style=(Style)FindResource(f.Id=="endtask"?typeof(CheckBox):(object)"Switch"),IsEnabled=err==null,VerticalAlignment=VerticalAlignment.Center};
                V.Name(sw,"act-"+f.Id,f.Title);sw.ToolTip=err??detail;
                RoutedEventHandler changed=(s,e)=>Operate(f,sw.IsChecked==true);
                sw.Checked+=changed;sw.Unchecked+=changed;V.At(row,sw,2);
            }else{
                if(f.Id=="awake" && awakeTimer!=null)hint.Text=AwakeStatus();
                if(f.Id=="power-timer" && planned!=null)hint.Text=L.T("Остановить таймер · ")+planned.Description;
                var verb=V.Grid(0,19);
                if(!f.IsLink&&!String.IsNullOrEmpty(f.Button)&&f.Button.Length<=17)V.At(verb,V.Text(f.Button,12,"Accent"));
                V.At(verb,V.Icon(f.IsLink?"\uE8A7":"\uE76C",12),1);V.At(row,verb,2);
                var btn=V.Flat(row,()=>Operate(f,null),f.Title);
                V.Name(btn,"act-"+f.Id,f.Title+" — "+f.Button);
                if(f.IsLink && PathLike(f.Target) && !File.Exists(f.Target)){btn.IsEnabled=false;btn.ToolTip=L.T("Средство отсутствует в этой редакции Windows.");ToolTipService.SetShowOnDisabled(btn,true);}
                else btn.ToolTip=f.IsLink?(f.Target.StartsWith("https:")?L.T("Открыть в браузере"):L.T("Открыть штатное окно Windows")):f.Admin?L.T("Windows может запросить права администратора"):f.Detail;
                return btn;
            }
            return row;
        }
        static bool PathLike(string path){return path!=null && System.IO.Path.IsPathRooted(path);}
        void History(){
            Heading(L.T("Журнал действий"),null);
            var list=Journal.Read();
            if(list.Count==0){body.Children.Add(V.Box(V.Text(L.T("Здесь появится результат первого действия."),14,"Muted"),"Card",9,16));return;}
            foreach(var e in list.Take(120)){
                var g=V.Grid(-1,0);var t=V.Stack(V.Text(e.Name,15,"Ink",true),V.Text(e.Time.ToString("g")+"   ·   "+e.State,12,(e.State=="Ошибка"||e.State=="Error"||e.State=="错误")?"Alert":"Muted"));
                V.At(g,t);var b=V.Btn(L.T("Подробнее"),()=>Sheet.Report(this,e.Name,e.Text,true));b.VerticalAlignment=VerticalAlignment.Center;V.At(g,b,1);
                var c=V.Box(g,"Card",8,12);c.Margin=V.M(0,7);body.Children.Add(c);
            }
        }
        readonly System.Windows.Threading.DispatcherTimer noticeTimer=new System.Windows.Threading.DispatcherTimer();
        void ClearNotice(object sender,EventArgs args){
            noticeTimer.Stop();if(!busy)messageBar.Visibility=Visibility.Collapsed;
        }
        void SetStatus(string msg,string tone="Good"){
            noticeTimer.Stop();noticeTimer.Tick-=ClearNotice;
            if(tone=="Good"){noticeTimer.Interval=TimeSpan.FromSeconds(5);noticeTimer.Tick+=ClearNotice;noticeTimer.Start();}
            lastStatus=msg??"";
            status.Text=lastStatus.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()??"";
            messageBar.Visibility=String.IsNullOrWhiteSpace(status.Text)?Visibility.Collapsed:Visibility.Visible;
            status.ToolTip=lastStatus.Length>520?lastStatus.Substring(0,519)+"…":lastStatus;
            statusDot.SetResourceReference(Shape.FillProperty,tone);
        }
        void Record(string title,string state,string result){
            try{Journal.Add(title,state,result);}catch(IOException ex){SetStatus(L.T("Журнал недоступен: ")+ex.Message);}catch(UnauthorizedAccessException ex){SetStatus(L.T("Журнал недоступен: ")+ex.Message);}
        }
        internal void InterfaceError(Exception ex){
            string msg=ex.GetBaseException().Message;
            if(msg!=lastUiError){lastUiError=msg;Record(L.T("Ошибка интерфейса"),L.T("Ошибка"),msg);}
            SetStatus(L.T("Ошибка интерфейса · ")+msg,"Alert");
        }
        internal void Error(string title,Exception ex){
            string msg=ex.GetBaseException().Message;Record(title,L.T("Ошибка"),msg);SetStatus(title+" · "+msg,"Alert");Sheet.Report(this,title,msg);
        }
    }
}


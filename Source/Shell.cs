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
        TextBox search;TextBlock searchHint,crumb,status;Button themeButton,refreshButton,languageButton;
        Ellipse statusDot;ProgressBar progress;
        readonly Dictionary<string,Button> navButtons=new Dictionary<string,Button>();
        readonly CommandSearch commands=new CommandSearch();
        int renderRevision;
        internal Shell(string file){
            initialFolder=file;Title=Brand.DisplayName;FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;UseLayoutRounding=true;SnapsToDevicePixels=true;
            var wa=SystemParameters.WorkArea;Width=Math.Min(962,Math.Max(735,wa.Width-48));Height=Math.Min(664,Math.Max(480,wa.Height-56));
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
            Closed+=(s,e)=>{if(spaceView!=null)spaceView.Stop();if(fileSearch!=null)fileSearch.Stop();noticeTimer.Stop();SystemEvents.UserPreferenceChanged-=Preferences;StopTimer();StopAwake();DesktopWatch.Change(false);ReleaseTray();CancelInspection();};
            SystemEvents.UserPreferenceChanged+=Preferences;
            Build();Render();SizeChanged+=(s,e)=>{
                sideCol.Width=new GridLength(ActualWidth<850?181:211);
                FitSidebar();
                if(e.WidthChanged && (page=="home"||page=="icons"||page=="tray"&&programSection==0&&(e.PreviousSize.Width<950)!=(e.NewSize.Width<950)||page=="appearance"&&(e.PreviousSize.Width<858)!=(e.NewSize.Width<858)) && !busy && IsLoaded)ScheduleRender();
            };
            Loaded+=(s,e)=>ReadProgramsAsync();
            Activated+=(s,e)=>{
                if(!IsLoaded||busy||updating)return;
                InvalidatePrograms();
                if(search.Text.Length>0||!(page=="tray"&&programSection!=0)&&page!="uninstall"&&page!="startup"&&page!="clean"&&page!="space"&&page!="device"&&page!="packages")ScheduleRender();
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
                if(d!=Skin.Dark){Skin.Apply();Skin.Chrome(this);UpdateNav();ScheduleRender();}
            }}));
        }
        IntPtr WindowsMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){
            if(msg==0xFF&&wheel)ScrollVolume(lp);
            if(msg==0x312&&wp.ToInt32()==QuickId&&!busy){RestoreTray();OpenSearch();handled=true;}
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
            if(busy)return;
            if(e.Key==Key.F&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){OpenSearch();e.Handled=true;}
            else if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control){SettingsFocus();e.Handled=true;}
            else if(e.Key==Key.L&&Keyboard.Modifiers==ModifierKeys.Control&&SpaceVisible&&spaceView!=null){
                spaceView.EditPath();e.Handled=true;
            }
            else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&SpaceVisible&&spaceView!=null&&spaceView.FindFiles())e.Handled=true;
            else if(e.Key==Key.F5&&!busy){Reload();e.Handled=true;}
            else if(e.Key==Key.Escape&&search.Text.Length!=0){search.Clear();e.Handled=true;}
        }
        Grid sidebar,navViewport;
        ScrollViewer navScroll;
        Border navDivider;
        void FitNavRows(){
            if(navViewport==null||navViewport.ActualHeight<=0)return;
            bool paged=navViewport.ActualHeight<12*29+19;
            navDivider.Visibility=paged?Visibility.Collapsed:Visibility.Visible;
            navScroll.CanContentScroll=paged;
            if(!paged){navScroll.Height=Double.NaN;return;}
            // Keep the footer fixed and scroll the short sidebar by complete items.
            double available=Math.Max(0,navViewport.ActualHeight-4);
            var matrix=PresentationSource.FromVisual(this);
            double dpi=matrix==null?1:matrix.CompositionTarget.TransformToDevice.M22;
            int rows=Math.Max(1,Math.Min(12,(int)Math.Floor(available/29)));
            double row=Math.Floor(available*dpi/rows)/dpi;
            foreach(var button in navigation.Children.OfType<Button>())button.MinHeight=row;
            navScroll.Height=Math.Min(navViewport.ActualHeight,rows*row+4);
        }
        void FitSidebar(){
            double h=layout.ActualHeight>0?layout.ActualHeight:ActualHeight-40;
            bool small=h<690||ActualWidth<890;
            sidebar.RowDefinitions[0].Height=new GridLength(small?56:64);
            double available=Math.Max(29,Math.Min(41,Math.Floor((h-(small?149:164))/Math.Max(1,navButtons.Count))));
            foreach(var n in navButtons.Values){
                n.MinHeight=available;n.Margin=V.M(0,0);n.Padding=new Thickness(0,1,0,1);
                var content=(Grid)n.Content;
                content.ColumnDefinitions[1].Width=new GridLength(small?33:35);
                var label=(TextBlock)content.Children[2];
                label.FontSize=small?12.5:13.5;
                if(n==navButtons["uninstall"])label.Text=ActualWidth<850?L.S("Удаление","Uninstaller","卸载应用"):RemovalTitle;
            }
            FitNavRows();
        }
        void Build(){
            Language=L.Tag;
            layout=V.Grid(211,-1);layout.SetResourceReference(Panel.BackgroundProperty,"Surface");sideCol=layout.ColumnDefinitions[0];Content=layout;
            var side=sidebar=new Grid();side.SetResourceReference(Panel.BackgroundProperty,"Side");V.Rows(side,64,43,-1,0);V.At(layout,side);
            var brand=V.Grid(36,-1,36);brand.Margin=new Thickness(12,4,6,0);
            languageButton=LanguageButton();V.At(brand,languageButton,2);
            V.At(brand,Brand.Mark(34));
            var user=V.Text(Brand.DisplayName,16,"Ink",true);
            var device=V.Text(L.T("Версия ")+typeof(Shell).Assembly.GetName().Version.ToString(3),11,"Muted");device.Margin=V.M(2,0);
            var name=V.Stack(user,device);user.TextWrapping=TextWrapping.NoWrap;device.TextWrapping=TextWrapping.NoWrap;
            var brandText=new Viewbox{Child=name,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0)};
            V.At(brand,brandText,1);V.At(side,brand);
            navigation=new StackPanel{Margin=new Thickness(7,2,6,2)};
            AddNav("home",L.T("Главная"),"\uE80F");AddNav("tray",L.T("Программы"),"\uE7F4");
            AddNav("uninstall",RemovalTitle,"\uE74D");
            AddNav("clean",L.T("Очистка"),"\uE74D");AddNav("space","FreeSpace","\uE9D2");
            EnableSpaceDrop(navButtons["space"]);
            AddNav("find",SpaceView.FindTitle,"\uE721");
            navButtons["find"].ToolTip=SpaceView.FindTitle+"   ·   Ctrl+Shift+F";
            navDivider=V.Rule();navDivider.Margin=new Thickness(12,6,12,6);navigation.Children.Add(navDivider);
            foreach(string id in new[]{"appearance","menu","system","drivers","apps","tools"}){
                var section=Catalog.Sections.Single(x=>x.Id==id);AddNav(id,section.Name,section.Glyph);
            }
            navViewport=V.Grid(-1);navScroll=V.Scroll(navigation);navScroll.VerticalAlignment=VerticalAlignment.Top;
            V.At(navViewport,navScroll);V.At(side,navViewport,0,2);
            navViewport.SizeChanged+=(s,e)=>FitNavRows();
            var foot=new StackPanel{Margin=new Thickness(7,0,6,6)};
            var line=V.Rule();line.Margin=new Thickness(10,6,10,8);foot.Children.Add(line);
            var startupTab=MakeNav("startup",L.T("Автозагрузка"),"\uE7AD");
            startupTab.ToolTip=L.T("Перетащите сюда ярлыки или EXE");
            EnableStartupDrop(startupTab,true);foot.Children.Add(startupTab);
            foot.Children.Add(MakeNav("journal",L.T("Журнал действий"),"\uE81C"));
            foot.Children.Add(MakeNav("device",L.T("Об устройстве"),"\uE950"));
            V.At(side,foot,0,3);side.SizeChanged+=(s,e)=>FitSidebar();
            main=new Grid();main.MaxWidth=1050;V.Rows(main,59,-1,0);V.At(layout,main,1);
            main.Background=Brushes.Transparent;EnableStartupDrop(main,false);
            var header=V.Grid(-1,37,37,37,37);header.Margin=new Thickness(19,1,15,0);
            crumb=V.Text(L.T("Главная"),22,"Ink",true);crumb.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");crumb.Margin=new Thickness(0,0,8,0);
            var titleBox=new Viewbox{Child=crumb,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,MaxHeight=42};V.At(header,titleBox);
            var searchName=L.S("Поиск настроек","Find a setting","搜索设置");
            searchArea=V.Grid(29,-1,35);
            var glass=V.Icon("\uE721",14);glass.IsHitTestVisible=false;V.At(searchArea,glass);
            search=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0,1,0,1),FontSize=13,MaxLength=160};
            V.Name(search,"Search",searchName);search.ToolTip=searchName+" · Ctrl+K";V.At(searchArea,search,1);
            searchHint=V.Text(searchName,12,"Muted");searchHint.IsHitTestVisible=false;searchHint.TextWrapping=TextWrapping.NoWrap;searchHint.TextTrimming=TextTrimming.CharacterEllipsis;V.At(searchArea,searchHint,1);
            var keys=V.Text("Ctrl K",10,"Muted");keys.HorizontalAlignment=HorizontalAlignment.Center;keys.IsHitTestVisible=false;V.At(searchArea,keys,2);
            var clear=V.IconButton("\uE711",L.T("Очистить поиск"),()=>{search.Clear();search.Focus();});
            clear.Height=30;clear.Width=30;clear.Visibility=Visibility.Collapsed;V.At(searchArea,clear,2);
            searchBox=V.Box(searchArea,"Card",8);searchBox.Height=33;searchBox.Margin=new Thickness(10,0,10,9);V.At(side,searchBox,0,1);
            searchBox.MouseLeftButtonDown+=(s,e)=>{if(!e.Handled)search.Focus();};
            search.GotKeyboardFocus+=(s,e)=>searchBox.SetResourceReference(Border.BorderBrushProperty,"Accent");
            search.LostKeyboardFocus+=(s,e)=>searchBox.SetResourceReference(Border.BorderBrushProperty,"Line");
            search.TextChanged+=(s,e)=>{
                bool blank=search.Text.Length==0;
                keys.Visibility=searchHint.Visibility=blank?Visibility.Visible:Visibility.Collapsed;
                clear.Visibility=blank?Visibility.Collapsed:Visibility.Visible;
                if(body!=null)Render();
            };
            var help=L.S("Подсказки по разделу","Page tips","页面提示");
            guideButton=V.IconButton("\uE897",help,ToggleGuide);
            V.Name(guideButton,"page-help",help);V.At(header,guideButton,2);
            themeButton=V.IconButton("\uE793",L.T("Сменить тему интерфейса"),()=>{Skin.Cycle();Skin.Chrome(this);UpdateNav();Render(true);});
            V.Name(themeButton,"Theme",L.T("Тема интерфейса"));V.At(header,themeButton,3);
            refreshButton=V.IconButton("\uE72C",L.T("Перечитать состояние Windows (F5)"),()=>{Reload();});
            V.Name(refreshButton,"RefreshState",L.T("Перечитать состояние Windows (F5)"));V.At(header,refreshButton,4);
            var appUpdates=V.IconButton("\uE896",UpdateTitle,OpenUpdates);
            V.Name(appUpdates,"app-update",UpdateTitle);V.At(header,appUpdates,1);
            V.At(main,header);
            body=new StackPanel{Margin=new Thickness(19,0,19,24)};
            var center=V.Grid(-1);V.Rows(center,0,-1,0);V.At(main,center,0,1);
            purchaseBar=new Border{Margin=new Thickness(19,5,19,12),Visibility=Visibility.Collapsed};V.At(center,purchaseBar,0,2);
            shelf=new StackPanel{Margin=new Thickness(19,0,19,0)};V.At(center,shelf);
            scroll=V.Scroll(body);V.At(center,scroll,0,1);
            fileHost=new Border{Margin=new Thickness(19,0,19,18),Visibility=Visibility.Collapsed};V.At(center,fileHost,0,1);
            spaceHost=new Border{Margin=new Thickness(19,0,19,18),Visibility=Visibility.Collapsed};V.At(center,spaceHost,0,1);
            var bottom=V.Grid(22,-1,0);bottom.Margin=new Thickness(9,1,14,1);
            statusDot=new Ellipse{Width=7,Height=7};statusDot.SetResourceReference(Shape.FillProperty,"Good");V.At(bottom,statusDot);
            status=V.Text(lastStatus,12,"Muted");status.TextTrimming=TextTrimming.CharacterEllipsis;status.TextWrapping=TextWrapping.NoWrap;V.At(bottom,status,1);
            var more=V.Flat(V.Text(L.T("Журнал  \u203A"),12,"Muted"),()=>Go("journal"),L.T("Журнал действий"));more.Padding=new Thickness(10,0,0,0);V.At(bottom,more,2);
            messageBar=V.Box(bottom,"Card",7);messageBar.Visibility=Visibility.Collapsed;messageBar.Margin=new Thickness(19,3,19,9);V.At(main,messageBar,0,2);
            progress=new ProgressBar{Height=2,IsIndeterminate=true,Visibility=Visibility.Collapsed,VerticalAlignment=VerticalAlignment.Top,BorderThickness=new Thickness(0)};
            progress.SetResourceReference(Control.ForegroundProperty,"Accent");V.At(main,progress,0,2);UpdateNav();
        }
        Border messageBar;
        Button MakeNav(string id,string label,string glyph){
            var grid=V.Grid(5,38,-1);
            var rail=V.Box(null,"Accent",2,0,false);rail.Width=3;rail.Height=15;rail.VerticalAlignment=VerticalAlignment.Center;V.At(grid,rail);
            string vector=id=="find"?"search":id=="space"?"chart":id=="clean"?"cleanup":id=="drivers"||id=="uninstall"||id=="menu"?id:null;
            V.At(grid,vector!=null?SpaceArt.Icon(vector,22):V.Fluent(id=="device"?"board":id=="startup"?"timer":id,21),1);
            var t=V.Text(label,14,"Ink");t.TextTrimming=TextTrimming.CharacterEllipsis;t.Margin=new Thickness(1,0,5,0);V.At(grid,t,2);
            var b=V.Flat(grid,()=>{if(id=="find")OpenSearch();else Go(id);},label);b.Margin=V.M(0,3);b.Padding=new Thickness(0,7,0,7);b.MinHeight=38;
            b.ToolTip=label;V.Name(b,"nav-"+id,label);navButtons[id]=b;return b;
        }
        void AddNav(string id,string name,string glyph){navigation.Children.Add(MakeNav(id,name,glyph));}
        void UpdateNav(){
            string active=page=="icons"?"appearance":page=="packages"?"apps":page;
            foreach(var kv in navButtons){
                bool selected=kv.Key==active && String.IsNullOrWhiteSpace(search==null?null:search.Text);
                if(selected)kv.Value.SetResourceReference(Control.BackgroundProperty,"Selected");else kv.Value.Background=Brushes.Transparent;
                Grid g=(Grid)kv.Value.Content;g.Children[0].Visibility=selected?Visibility.Visible:Visibility.Hidden;
                ((TextBlock)g.Children[2]).SetResourceReference(TextBlock.ForegroundProperty,selected?"Accent":"Ink");
                ((TextBlock)g.Children[2]).FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            }
            if(themeButton!=null){
                ((TextBlock)themeButton.Content).Text=Skin.Dark?"\uE706":"\uE708";
                themeButton.ToolTip=L.T("Тема интерфейса: ")+(Skin.Mode=="system"?L.T("как в Windows"):Skin.Mode=="dark"?L.T("тёмная"):L.T("светлая"))+L.T(". Нажмите для переключения.");
            }
        }
        void Reload(){if(SearchingFiles&&fileSearch!=null){fileSearch.RefreshIndex();return;}if(SpaceVisible){spaceView.RefreshScan();return;}InvalidatePrograms();ResetPage();Render(true);if(inspection==null&&!waitingForPrograms)SetStatus(L.T("Состояние перечитано из Windows."));else messageBar.Visibility=Visibility.Collapsed;}
        void Go(string id){
            if(busy)return;
            if(id=="icons"){appearanceFilter="Значки";id="appearance";}
            if(page!=id)ResetPage();
            if(id=="tray"){programSection=0;CancelInspection();inspectionError=null;}
            page=id;
            messageBar.Visibility=Visibility.Collapsed;
            // Clearing the search field already invokes Render via TextChanged.
            if(search.Text.Length>0)search.Clear();else Render();
        }
        void Render(bool keep=false){
            if(updating||body==null)return;updating=true;
            ++renderRevision;
            double offset=keep?scroll.VerticalOffset:0;
            try{
                waitingForPrograms=false;
                purchaseBar.Visibility=Visibility.Collapsed;purchaseBar.Child=null;
                body.Children.Clear();shelf.Children.Clear();UpdateNav();string query=search.Text.Trim();
                main.AllowDrop=page=="startup" && query.Length==0;
                bool disk=SpaceVisible;
                ShowGuide(query);
                fileHost.Visibility=SearchingFiles?Visibility.Visible:Visibility.Collapsed;
                scroll.Visibility=disk||SearchingFiles?Visibility.Collapsed:Visibility.Visible;
                spaceHost.Visibility=disk?Visibility.Visible:Visibility.Collapsed;
                if(SearchingFiles){
                    Heading(SpaceView.FindTitle,null);
                    if(fileSearch==null)fileHost.Child=fileSearch=new FindView(null,true);
                }else if(disk){
                    Heading("FreeSpace",null);
                    if(spaceView==null)spaceView=new SpaceView(this);
                    spaceView.Attach(spaceHost);
                }else if(query!=""){
                    var matches=commands.Find(query);
                    string corrected=matches.Correction==null?"":"  ·  "+L.S("Поиск по запросу «","Showing results for “","搜索「")+
                        matches.Correction+L.S("»","”","」");
                    var fromShelf=PackageShelf.Filter(query,null).Count();
                    Heading(L.T("Результаты поиска"),L.T("Найдено: ")+(matches.Count+fromShelf)+corrected);
                    if(fromShelf>0){
                        var link=V.Btn(PackageShelf.Title+"   ·   "+fromShelf+"   ›",()=>{programSection=1;shelfQuery=query;shelfGroup=null;ResetPage();page="tray";search.Clear();});
                        link.Margin=V.M(0,8);body.Children.Add(link);
                    }
                    if(matches.Cursor)body.Children.Add(V.Btn(CursorTheme.Title+" · W11, Bibata",()=>{appearanceFilter="Курсор";Go("appearance");}));
                    if(matches.Selection)SelectionColorsSetting();
                    if(matches.Background){BackgroundSettings();ShortcutSettings();}
                    if(matches.ClearBar)TaskbarSetting();
                    if(matches.Removal)body.Children.Add(V.Btn(RemovalTitle,()=>Go("uninstall")));
                    if(matches.Apps.Count>0)TrayPage(matches.Apps);
                    if(matches.Count==0&&fromShelf==0)body.Children.Add(V.Text(L.T("Попробуйте «значки», «кэш» или «драйверы»."),14,"Muted"));
                    else SearchDetails(matches.Features,matches.Music,matches.Apps.Count>0,renderRevision);
                }else if(page=="home"){Home();}
                else if(page=="tray"){ProgramTabs();if(programSection==1)PackageBrowser();else if(programSection==2)DrawUpdates();else TrayPage();}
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
            Subhead(title);var stack=new StackPanel();
            foreach(var f in items){if(stack.Children.Count>0)stack.Children.Add(V.Rule());stack.Children.Add(FeatureRow(f));}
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
            var title=V.Text(f.Title,14,"Ink");var hint=V.Text(f.Detail,12,"Muted");hint.Margin=V.M(4,0);
            var text=V.Stack(title,hint);text.Margin=new Thickness(12,0,14,0);V.At(row,text,1);
            if(f.MinBuild>Platform.Build){V.At(row,V.Text(L.T("От сборки ")+f.MinBuild,12,"Muted"),2);return row;}
            if(f.Read!=null||f.Id=="pin"){
                bool value=false;string err=null;try{value=f.Id=="pin"?PinWindows.Enabled:f.Read();}catch(Exception e){err=e.Message;}
                var sw=new CheckBox{IsChecked=value,Style=(Style)FindResource("Switch"),IsEnabled=err==null,VerticalAlignment=VerticalAlignment.Center};
                V.Name(sw,"act-"+f.Id,f.Title);sw.ToolTip=err??f.Detail;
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
            messageBar.Visibility=Visibility.Visible;lastStatus=msg;status.Text=msg.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()??"";status.ToolTip=status.Text;statusDot.SetResourceReference(Shape.FillProperty,tone);}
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


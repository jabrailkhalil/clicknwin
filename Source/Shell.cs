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
        StackPanel navigation,body,shelf;ScrollViewer scroll;
        TextBox search;TextBlock searchHint,crumb,status;Button themeButton,refreshButton,languageButton;
        Ellipse statusDot;ProgressBar progress;
        readonly Dictionary<string,Button> navButtons=new Dictionary<string,Button>();
        readonly CommandSearch commands=new CommandSearch();
        int renderRevision;
        internal Shell(string file){
            initialFolder=file;Title=Brand.DisplayName;FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;UseLayoutRounding=true;SnapsToDevicePixels=true;
            var wa=SystemParameters.WorkArea;Width=Math.Min(1170,wa.Width);Height=Math.Min(827,wa.Height);
            MinWidth=Math.Min(735,wa.Width);MinHeight=Math.Min(480,wa.Height);
            SetResourceReference(BackgroundProperty,"Canvas");SetResourceReference(ForegroundProperty,"Ink");
            Icon=Platform.AssetIcon("brand",256);
            Brand.Attach(this);
            SourceInitialized+=(s,e)=>{Skin.Chrome(this);HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(WindowsMessage);};
            Closing+=(s,e)=>{if(busy){e.Cancel=true;SetStatus(L.T("Дождитесь завершения текущего действия."));}};
            Closed+=(s,e)=>{if(spaceView!=null)spaceView.Stop();noticeTimer.Stop();SystemEvents.UserPreferenceChanged-=Preferences;StopTimer();StopAwake();DesktopWatch.Change(false);ReleaseTray();CancelInspection();};
            SystemEvents.UserPreferenceChanged+=Preferences;
            Build();Render();SizeChanged+=(s,e)=>{
                sideCol.Width=new GridLength(ActualWidth<940?201:224);
                FitSidebar();
                if(e.WidthChanged && (page=="home"||page=="icons"||page=="tray") && !busy && IsLoaded)ScheduleRender();
            };
            Loaded+=(s,e)=>ReadProgramsAsync();
            Activated+=(s,e)=>{
                if(!IsLoaded||busy||updating)return;
                InvalidatePrograms();
                if(search.Text.Length>0||page!="startup"&&page!="clean"&&page!="space"&&page!="device"&&page!="packages")ScheduleRender();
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
            if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}
            else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&SpaceVisible&&spaceView!=null&&spaceView.FindFiles())e.Handled=true;
            else if(e.Key==Key.F5&&!busy){Reload();e.Handled=true;}
            else if(e.Key==Key.Escape&&search.Text.Length!=0){search.Clear();e.Handled=true;}
        }
        Grid sidebar;
        void FitSidebar(){
            double h=layout.ActualHeight>0?layout.ActualHeight:ActualHeight-40;
            bool small=h<637;
            sidebar.RowDefinitions[0].Height=new GridLength(small?61:84);
            double available=Math.Max(27,Math.Min(40,Math.Floor((h-(small?116:139))/Math.Max(1,navButtons.Count))));
            foreach(var n in navButtons.Values){
                n.MinHeight=available;n.Margin=V.M(0,small?0:2);n.Padding=new Thickness(0,2,0,2);
                var content=(Grid)n.Content;
                content.ColumnDefinitions[1].Width=new GridLength(small?34:38);
                ((TextBlock)content.Children[2]).FontSize=small?13:14;
            }
        }
        void Build(){
            Language=L.Tag;
            layout=V.Grid(237,-1);layout.SetResourceReference(Panel.BackgroundProperty,"Surface");sideCol=layout.ColumnDefinitions[0];Content=layout;
            var side=sidebar=new Grid();V.Rows(side,84,-1,0);V.At(layout,side);
            var brand=V.Grid(44,-1,36);brand.Margin=new Thickness(12,4,6,0);
            languageButton=LanguageButton();V.At(brand,languageButton,2);
            V.At(brand,Brand.Mark(43));
            var user=V.Text(Brand.DisplayName,17,"Ink",true);
            var device=V.Text(L.T("Версия ")+typeof(Shell).Assembly.GetName().Version.ToString(3),12,"Muted");device.Margin=V.M(2,0);
            var name=V.Stack(user,device);name.VerticalAlignment=VerticalAlignment.Center;name.Margin=new Thickness(6,0,0,0);V.At(brand,name,1);V.At(side,brand);
            navigation=new StackPanel{Margin=new Thickness(12,2,8,2)};
            AddNav("home",L.T("Главная"),"\uE80F");AddNav("tray",L.T("Программы"),"\uE7F4");
            AddNav("clean",L.T("Очистка"),"\uE74D");AddNav("space","FreeSpace","\uE9D2");
            EnableSpaceDrop(navButtons["space"]);
            var separator=V.Rule();separator.Margin=new Thickness(10,8,10,10);navigation.Children.Add(separator);
            foreach(string id in new[]{"appearance","menu","system","drivers","apps","tools"}){
                var section=Catalog.Sections.Single(x=>x.Id==id);AddNav(id,section.Name,section.Glyph);
            }
            V.At(side,V.Scroll(navigation),0,1);
            var foot=new StackPanel{Margin=new Thickness(12,0,8,10)};
            var line=V.Rule();line.Margin=new Thickness(10,6,10,8);foot.Children.Add(line);
            var startupTab=MakeNav("startup",L.T("Автозагрузка"),"\uE7AD");
            startupTab.ToolTip=L.T("Перетащите сюда ярлыки или EXE");
            EnableStartupDrop(startupTab,true);foot.Children.Add(startupTab);
            foot.Children.Add(MakeNav("journal",L.T("Журнал действий"),"\uE81C"));
            foot.Children.Add(MakeNav("device",L.T("Об устройстве"),"\uE950"));
            V.At(side,foot,0,2);side.SizeChanged+=(s,e)=>FitSidebar();
            main=new Grid();main.MaxWidth=1240;V.Rows(main,84,-1,0);V.At(layout,main,1);
            main.Background=Brushes.Transparent;EnableStartupDrop(main,false);
            var header=V.Grid(-1,-.82,37,37);header.Margin=new Thickness(28,4,26,0);
            crumb=V.Text(L.T("Главная"),28,"Ink",true);crumb.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");crumb.Margin=new Thickness(0,0,8,0);
            var titleBox=new Viewbox{Child=crumb,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,MaxHeight=42};V.At(header,titleBox);
            searchArea=V.Grid(30,-1,44);searchArea.Margin=new Thickness(4,0,4,0);V.At(searchArea,V.Icon("\uE721",14));
            search=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(1,1,1,1),FontSize=14};
            V.Name(search,"Search",L.T("Найти настройку"));V.At(searchArea,search,1);
            searchHint=V.Text(L.T("Найти настройку"),13,"Muted");searchHint.IsHitTestVisible=false;searchHint.TextWrapping=TextWrapping.NoWrap;searchHint.TextTrimming=TextTrimming.CharacterEllipsis;V.At(searchArea,searchHint,1);
            var keys=V.Text("Ctrl K",11,"Muted");keys.HorizontalAlignment=HorizontalAlignment.Center;V.At(searchArea,keys,2);
            searchArea.SizeChanged+=(s,e)=>{searchArea.ColumnDefinitions[2].Width=new GridLength(search.Text.Length==0 && e.NewSize.Width<225?0:44);};
            keys.SetResourceReference(TextBlock.ForegroundProperty,"Muted");keys.ClipToBounds=true;
            var clear=V.IconButton("\uE711",L.T("Очистить поиск"),()=>{search.Clear();search.Focus();});clear.Visibility=Visibility.Collapsed;V.At(searchArea,clear,2);
            var searchBox=V.Box(searchArea,"Card",6,0);searchBox.Height=36;searchBox.Margin=new Thickness(0,0,14,0);V.At(header,searchBox,1);
            search.GotKeyboardFocus+=(s,e)=>{searchBox.SetResourceReference(Border.BorderBrushProperty,"Accent");};
            search.LostKeyboardFocus+=(s,e)=>searchBox.SetResourceReference(Border.BorderBrushProperty,"Line");
            search.TextChanged+=(s,e)=>{bool empty=search.Text.Length==0;searchArea.ColumnDefinitions[2].Width=new GridLength(empty && searchArea.ActualWidth<225?0:44);keys.Visibility=searchHint.Visibility=empty?Visibility.Visible:Visibility.Collapsed;clear.Visibility=empty?Visibility.Collapsed:Visibility.Visible;if(body!=null)Render();};
            themeButton=V.IconButton("\uE793",L.T("Сменить тему интерфейса"),()=>{Skin.Cycle();Skin.Chrome(this);UpdateNav();Render(true);});
            V.Name(themeButton,"Theme",L.T("Тема интерфейса"));V.At(header,themeButton,2);
            refreshButton=V.IconButton("\uE72C",L.T("Перечитать состояние Windows (F5)"),()=>{Reload();});
            V.Name(refreshButton,"RefreshState",L.T("Перечитать состояние Windows (F5)"));V.At(header,refreshButton,3);
            V.At(main,header);
            body=new StackPanel{Margin=new Thickness(28,0,28,24)};
            var center=V.Grid(-1);V.Rows(center,0,-1);V.At(main,center,0,1);
            shelf=new StackPanel{Margin=new Thickness(28,0,28,0)};V.At(center,shelf);
            scroll=V.Scroll(body);V.At(center,scroll,0,1);
            spaceHost=new Border{Margin=new Thickness(28,0,28,18),Visibility=Visibility.Collapsed};V.At(center,spaceHost,0,1);
            var bottom=V.Grid(22,-1,0);bottom.Margin=new Thickness(9,1,14,1);
            statusDot=new Ellipse{Width=7,Height=7};statusDot.SetResourceReference(Shape.FillProperty,"Good");V.At(bottom,statusDot);
            status=V.Text(lastStatus,12,"Muted");status.TextTrimming=TextTrimming.CharacterEllipsis;status.TextWrapping=TextWrapping.NoWrap;V.At(bottom,status,1);
            var more=V.Flat(V.Text(L.T("Журнал  \u203A"),12,"Muted"),()=>Go("journal"),L.T("Журнал действий"));more.Padding=new Thickness(10,0,0,0);V.At(bottom,more,2);
            messageBar=V.Box(bottom,"Card",7);messageBar.Visibility=Visibility.Collapsed;messageBar.Margin=new Thickness(28,3,28,9);V.At(main,messageBar,0,2);
            progress=new ProgressBar{Height=2,IsIndeterminate=true,Visibility=Visibility.Collapsed,VerticalAlignment=VerticalAlignment.Top,BorderThickness=new Thickness(0)};
            progress.SetResourceReference(Control.ForegroundProperty,"Accent");V.At(main,progress,0,2);UpdateNav();
        }
        Border messageBar;
        Button MakeNav(string id,string label,string glyph){
            var grid=V.Grid(4,38,-1);
            var rail=V.Box(null,"Accent",2,0,false);rail.Width=3;rail.Height=18;rail.VerticalAlignment=VerticalAlignment.Center;V.At(grid,rail);
            V.At(grid,V.Fluent(id=="device"?"board":id=="space"?"file":id=="startup"?"timer":id,21),1);
            var t=V.Text(label,14,"Ink");t.Margin=new Thickness(1,0,5,0);V.At(grid,t,2);
            var b=V.Flat(grid,()=>Go(id),label);b.Margin=V.M(0,3);b.Padding=new Thickness(0,7,0,7);b.MinHeight=38;
            V.Name(b,"nav-"+id,label);navButtons[id]=b;return b;
        }
        void AddNav(string id,string name,string glyph){navigation.Children.Add(MakeNav(id,name,glyph));}
        void UpdateNav(){
            string active=page=="icons"?"appearance":page=="packages"?"apps":page;
            foreach(var kv in navButtons){
                bool selected=kv.Key==active && String.IsNullOrWhiteSpace(search==null?null:search.Text);
                kv.Value.Background=selected?V.B("Selected"):Brushes.Transparent;
                Grid g=(Grid)kv.Value.Content;g.Children[0].Visibility=selected?Visibility.Visible:Visibility.Hidden;
                ((TextBlock)g.Children[2]).FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            }
            if(themeButton!=null){
                ((TextBlock)themeButton.Content).Text=Skin.Dark?"\uE706":"\uE708";
                themeButton.ToolTip=L.T("Тема интерфейса: ")+(Skin.Mode=="system"?L.T("как в Windows"):Skin.Mode=="dark"?L.T("тёмная"):L.T("светлая"))+L.T(". Нажмите для переключения.");
            }
        }
        void Reload(){if(SpaceVisible){spaceView.RefreshScan();return;}InvalidatePrograms();ResetPage();Render(true);if(inspection==null&&!waitingForPrograms)SetStatus(L.T("Состояние перечитано из Windows."));else messageBar.Visibility=Visibility.Collapsed;}
        void Go(string id){
            if(busy)return;
            if(id=="icons"){appearanceFilter="Значки";id="appearance";}
            if(page!=id)ResetPage();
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
                body.Children.Clear();shelf.Children.Clear();UpdateNav();string query=search.Text.Trim();
                main.AllowDrop=page=="startup" && query.Length==0;
                bool disk=SpaceVisible;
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
                    Heading(L.T("Результаты поиска"),L.T("Найдено: ")+matches.Count+corrected);
                    if(matches.Apps.Count>0)TrayPage(matches.Apps);
                    if(matches.Count==0)body.Children.Add(V.Text(L.T("Попробуйте «значки», «кэш» или «драйверы»."),14,"Muted"));
                    else SearchDetails(matches.Features,matches.Music,matches.Apps.Count>0,renderRevision);
                }else if(page=="home"){Home();}
                else if(page=="tray"){TrayPage();}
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
            Heading(L.T("Журнал действий"),L.T("Локальные результаты, сообщения Windows и ошибки применения."));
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


using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Clicknwin {
    internal sealed class FindWindow:Window {
        internal static string DesktopLabel {get{return FindView.DesktopLabel;}}
        internal static string Created {get{return FindView.Created;}}
        internal static void DesktopShortcut(){FindView.DesktopShortcut();}
        readonly FindView view;
        internal FindWindow(SpaceScan scan){
            Title=Brand.SearchName;Icon=SpaceArt.SearchIcon;Language=L.Tag;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;UseLayoutRounding=true;
            Width=Math.Min(700,SystemParameters.WorkArea.Width-36);Height=Math.Min(492,SystemParameters.WorkArea.Height-48);
            MinWidth=Math.Min(560,Width);MinHeight=Math.Min(390,Height);
            FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
            SetResourceReference(BackgroundProperty,"Canvas");SetResourceReference(ForegroundProperty,"Ink");
            Content=view=new FindView(scan,false);
            SourceInitialized+=(s,e)=>Skin.Chrome(this);Closed+=(s,e)=>view.Stop();
        }
        internal void BringForward(){if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();view.FocusSearch();}
    }

    internal sealed class FindView:UserControl {
        readonly TextBox query;
        readonly TextBlock intro,notice,scopeText,info,empty;
        readonly Button scope,refresh;
        readonly Button[] kinds=new Button[4];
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
            FindLink.Create(dir,typeof(Program).Assembly.Location,Platform.UserStore);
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
        readonly bool inline;
        internal FindView(SpaceScan scan,bool embedded){
            inline=embedded;
            Language=L.Tag;UseLayoutRounding=true;
            HorizontalContentAlignment=HorizontalAlignment.Stretch;VerticalContentAlignment=VerticalAlignment.Stretch;
            var root=V.Grid(-1);V.Rows(root,0,0,0,-1,0);root.Margin=inline?new Thickness(0):new Thickness(14,14,14,10);
            var surface=new Border{Child=root};surface.SetResourceReference(Border.BackgroundProperty,"Surface");Content=surface;
            string optionsLabel=L.S("Ярлыки и закрепление","Shortcuts and pinning","快捷方式与固定");
            var more=V.IconButton("\uE712",optionsLabel,()=>{});
            more.Click+=(s,e)=>ShortcutMenu(more);V.Name(more,"find-more",optionsLabel);
            string prompt=L.S("Файл, папка или программа","File, folder or app","搜索文件、文件夹或应用");
            var line=V.Grid(46,-1,38,38,38);line.Height=50;
            query=new TextBox{FontSize=16,Padding=new Thickness(1,5,0,5),BorderThickness=new Thickness(0),Background=Brushes.Transparent,ToolTip=prompt,MaxLength=512};
            V.Name(query,"find-query",prompt);V.At(line,query,1);
            var loupe=SpaceArt.Icon("search",23);loupe.IsHitTestVisible=false;V.At(line,loupe);
            intro=One(prompt,15,"Muted");intro.IsHitTestVisible=false;V.At(line,intro,1);
            var clear=V.IconButton("\uE711",L.S("Очистить запрос","Clear query","清除搜索内容"),()=>{query.Clear();query.Focus();});
            clear.Visibility=Visibility.Hidden;V.At(line,clear,2);
            query.TextChanged+=(s,e)=>{
                clear.Visibility=query.Text.Length==0?Visibility.Hidden:Visibility.Visible;
                intro.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                Search(true);
            };
            var box=V.Box(line,"Card",11);box.Margin=V.M(0,6);
            query.GotKeyboardFocus+=(s,e)=>box.SetResourceReference(Border.BorderBrushProperty,"Accent");
            query.LostKeyboardFocus+=(s,e)=>box.SetResourceReference(Border.BorderBrushProperty,"Line");
            V.At(root,box,0,1);
            V.At(line,more,4);
            var options=V.Grid(0,-1);options.Margin=V.M(1,9);
            var tabs=new StackPanel{Orientation=Orientation.Horizontal};
            string[] filters={L.S("Всё","All","全部"),L.S("Файлы","Files","文件"),L.S("Папки","Folders","文件夹"),AppsLabel};
            for(int i=0;i<filters.Length;i++){
                int k=i;
                var b=V.Btn(filters[i],()=>{kind=k;Highlight();Search(false);query.Focus();});
                b.Margin=new Thickness(0,0,4,0);b.Padding=new Thickness(10,6,10,6);b.MinHeight=31;b.FontSize=13;
                b.BorderThickness=new Thickness(0);b.ToolTip=filters[i];
                V.Name(b,"find-kind-"+i,filters[i]);kinds[i]=b;tabs.Children.Add(b);
            }
            V.At(options,tabs);
            scopeText=One("",12,"Ink",true);
            var source=V.Grid(28,-1,22);V.At(source,SpaceArt.Icon("disk",20));V.At(source,scopeText,1);V.At(source,V.Icon("\uE70D",11),2);
            scope=V.Flat(source,LocationMenu,All);scope.Padding=new Thickness(4,3,4,3);
            scope.MaxWidth=240;scope.HorizontalAlignment=HorizontalAlignment.Right;
            scope.Margin=new Thickness(4,0,0,0);V.At(options,scope,1);
            refresh=V.IconButton("\uE72C",Reload,()=>{if(building!=null)building.Cancel();else RefreshIndex();});
            V.Name(refresh,"find-refresh",Reload);V.At(line,refresh,3);
            if(inline)line.ColumnDefinitions[3].Width=new GridLength(0);
            refresh.Visibility=inline?Visibility.Collapsed:Visibility.Visible;
            Highlight();V.At(root,options,0,2);
            results=new ListBox{BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(4),
                HorizontalContentAlignment=HorizontalAlignment.Stretch};
            ScrollViewer.SetHorizontalScrollBarVisibility(results,ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetIsVirtualizing(results,true);VirtualizingPanel.SetVirtualizationMode(results,VirtualizationMode.Recycling);
            V.Name(results,"find-results",SpaceView.FindTitle);
            results.ItemTemplate=new DataTemplate(typeof(FindIndex.Hit)){VisualTree=new FrameworkElementFactory(typeof(ResultRow))};
            results.ItemContainerStyle=SpaceView.RowStyle();
            var center=V.Grid(-1);
            V.At(center,results);
            empty=V.Text("",14,"Muted",true);empty.TextAlignment=TextAlignment.Center;
            suggestions=V.Grid(-1,8,-1,8,-1,8,-1);suggestions.Margin=V.M(9,16);
            int position=0;
            foreach(string ext in new[]{"pdf","docx","jpg","zip"}){
                string pattern="*."+ext;
                var tile=V.Grid(0,-1);tile.Margin=new Thickness(10,12,7,12);
                var art=SpaceArt.Item(pattern,false,27);art.Margin=new Thickness(0,0,9,0);V.At(tile,art);
                V.At(tile,One(ext.ToUpperInvariant(),13,"Ink",true),1);
                var choice=V.Flat(tile,()=>{kind=1;Highlight();query.Text=pattern;query.Focus();query.CaretIndex=pattern.Length;},pattern);
                choice.ToolTip=L.S("Найти файлы ","Find files ","搜索文件 ")+pattern;
                V.Name(choice,"find-example-"+ext,choice.ToolTip.ToString());V.At(suggestions,V.Box(choice,"Card",10),position++*2);
            }
            var dirs=V.Grid(-1,8,-1,8,-1);dirs.Margin=V.M(9,10);
            Action<int,string,string,string> jump=(i,name,path,glyph)=>{
                if(!Directory.Exists(path))return;
                var tile=V.Grid(28,-1);tile.Margin=new Thickness(8,11,6,11);
                V.At(tile,V.Icon(glyph,17,"Accent"));
                var label=One(name,13,"Ink",true);label.Margin=new Thickness(4,0,0,0);V.At(tile,label,1);
                var btn=V.Flat(tile,()=>{kind=0;Highlight();ChangeScope(path);query.Focus();},name);
                V.Name(btn,"find-place-"+i,name);btn.ToolTip=path;
                V.At(dirs,V.Box(btn,"Card",10),i*2);
            };
            jump(0,L.S("Рабочий стол","Desktop","桌面"),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"\uE7F4");
            jump(1,L.S("Документы","Documents","文档"),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"\uE8A5");
            jump(2,L.S("Изображения","Pictures","图片"),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"\uEB9F");
            var help=V.Stack(V.Text(L.S("Тип файла","File type","文件类型"),14,"Ink",true),suggestions,
                V.Text(L.S("Искать в папке","Search in a folder","在文件夹中搜索"),14,"Ink",true),dirs);
            help.Margin=V.M(12,0);
            welcome=V.Scroll(help);
            V.At(center,empty);
            V.At(root,V.Box(center,"Card",11),0,3);
            var shortcuts=new Border{Child=welcome};shortcuts.SetResourceReference(Border.BackgroundProperty,"Surface");
            shortcuts.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=welcome});
            V.At(root,shortcuts,0,3);
            var bottom=V.Grid(-.48,-.52);bottom.Margin=V.M(8,0);
            notice=One("",12,"Muted",false);info=One("",12,"Muted");info.HorizontalAlignment=HorizontalAlignment.Right;
            V.At(bottom,notice);V.At(bottom,info,1);V.At(root,bottom,0,4);
            Skin.PaletteChanged+=Palette;
            PreviewKeyDown+=OnFindKey;
            folder=scan==null?null:scan.Root.Name;
            timer.Tick+=Tick;
            Loaded+=(s,e)=>{
                if(closed)return;
                if(!started){BeginIndex(scan);scan=null;}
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
            closed=true;timer.Stop();timer.Tick-=Tick;lifetime.Cancel();lifetime.Dispose();Release(true);
            Skin.PaletteChanged-=Palette;if(building!=null)building.Cancel();if(searching!=null)searching.Cancel();
        }
        void Palette(){if(!inline&&Window.GetWindow(this)!=null)Skin.Chrome(Window.GetWindow(this));Highlight();results.Items.Refresh();}
        async void ReadApps(){
            if(loadingApps||closed)return;
            loadingApps=true;
            var ct=lifetime.Token;
            try{
                var catalog=await Task.Run(()=>FindApps.Catalog(ct),ct);
                if(!closed)programs=catalog;
            }catch(OperationCanceledException){}catch(Exception e){if(!closed)Message(e.GetBaseException().Message);}
            finally{loadingApps=false;if(!closed&&(kind==3||kind==0&&query.Text.Length>0))Search(false);}
        }
        void Highlight(){
            scope.Visibility=kind==3?Visibility.Collapsed:Visibility.Visible;
            if(kind==3)scopeText.Text=AppsLabel;
            else scopeText.Text=folder==null?L.S("Все диски","All drives","全部磁盘"):folder.Length<=26?folder:folder.Substring(0,3)+"…\\"+Path.GetFileName(folder);
            for(int i=0;i<kinds.Length;i++){
                var b=kinds[i];
                b.FontWeight=i==kind?FontWeights.SemiBold:FontWeights.Normal;
                if(i==kind){b.SetResourceReference(BackgroundProperty,"Selected");b.SetResourceReference(ForegroundProperty,"Accent");}
                else{b.Background=Brushes.Transparent;b.ClearValue(ForegroundProperty);}
            }
        }
        void OnFindKey(object sender,KeyEventArgs e){
            if(e.Key==System.Windows.Input.Key.F&&Keyboard.Modifiers==ModifierKeys.Control){FocusSearch();}
            else if(e.Key==System.Windows.Input.Key.Escape&&query.Text.Length>0){query.Clear();query.Focus();}
            else if(e.Key==System.Windows.Input.Key.F5){RefreshIndex();}
            else if(e.Key==System.Windows.Input.Key.Escape){if(query.Text.Length>0)query.Clear();else if(!inline)Window.GetWindow(this).Close();}
            else if(e.Key==System.Windows.Input.Key.Down||e.Key==System.Windows.Input.Key.Up){
                if(results.Items.Count>0){
                    results.SelectedIndex=Math.Min(results.Items.Count-1,Math.Max(0,results.SelectedIndex+(e.Key==System.Windows.Input.Key.Down?1:-1)));
                    results.ScrollIntoView(results.SelectedItem);
                }
            }else if(e.Key==System.Windows.Input.Key.Enter&&results.SelectedItem!=null&&(!(e.OriginalSource is Button)||results.IsKeyboardFocusWithin&&((Button)e.OriginalSource).Content is StackPanel))Action((FindIndex.Hit)results.SelectedItem,false);
            else if(e.Key==System.Windows.Input.Key.C&&Keyboard.Modifiers==ModifierKeys.Control&&results.SelectedItem!=null&&(!query.IsKeyboardFocusWithin||query.SelectionLength==0))Action((FindIndex.Hit)results.SelectedItem,true);
            else return;
            e.Handled=true;
        }
        internal void FocusSearch(){query.Focus();query.SelectAll();}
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
                SpaceView.Command(menu,"find-"+drive[0],drive,()=>ChangeScope(drive));
            }
            SpaceView.Command(menu,"find-pick",L.T("Выбрать папку"),()=>{
                try{
                    var selected=Pick.Folder(SpaceView.FindTitle,new WindowInteropHelper(Window.GetWindow(this)).Handle);
                    if(selected!=null)ChangeScope(selected);
                }catch(Exception e){Message(e.Message);}
            });
            menu.IsOpen=true;
        }
        void ShortcutMenu(Button button){
            var menu=SpaceView.Menu(button);
            SpaceView.Command(menu,"find-shortcut",L.S("На рабочем столе","Desktop","桌面"),()=>Shortcut(false));
            SpaceView.Command(menu,"find-pin",L.S("В «Пуск» и закрепить на панели…","Start menu and pin to taskbar…","开始菜单和固定到任务栏…"),()=>Shortcut(true));
            menu.IsOpen=true;
        }
        void Shortcut(bool pin){
            try{
                if(!pin){DesktopShortcut();Message(Created);return;}
                string directory=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                if(String.IsNullOrEmpty(directory))throw new DirectoryNotFoundException();
                string path=FindLink.Create(directory,typeof(Program).Assembly.Location,Platform.UserStore);
                Message(L.S("Нажмите правой кнопкой на ярлык → Закрепить на панели задач.","Right-click the shortcut and choose Pin to taskbar.","右键单击快捷方式并选择固定到任务栏。"));
                Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(path));
            }catch(Exception e){Message(e.GetBaseException().Message);}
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
            string summary=sources.Sum(x=>(long)x.Count).ToString("N0")+L.S(" объектов"," items"," 项");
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
            if(closed||(!resident&&!IsVisible)||syncing||building!=null||sources.Count==0)return;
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
                if(pendingUpdate&&searching==null){
                    pendingUpdate=false;
                    if(!String.IsNullOrWhiteSpace(query.Text))Search(false,true);
                }
            }catch(OperationCanceledException){}
            catch(Exception ex){if(!closed&&generation==version)Detail(ex.GetBaseException().Message);}
            finally{syncing=false;}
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
            folder=path;Load(null,true);
        }
        async void Load(SpaceScan scan,bool reuse=false){
            if(closed)return;
            Release(!reuse);
            if(!reuse){fallback.Clear();manual.Clear();}
            var source=new CancellationTokenSource();building=source;var ct=source.Token;
            scopeText.Text=folder==null?L.S("Все диски","All drives","全部磁盘"):folder.Length<=26?folder:folder.Substring(0,3)+"…\\"+Path.GetFileName(folder);scope.ToolTip=folder??All;
            V.Name(scope,"find-scope",scopeText.Text);
            refresh.Content=V.Icon("\uE71A",14,"Accent");refresh.Padding=new Thickness(0);refresh.Visibility=Visibility.Visible;((Grid)refresh.Parent).ColumnDefinitions[3].Width=new GridLength(38);refresh.ToolTip=L.T("Остановить");V.Name(refresh,"find-refresh",refresh.ToolTip.ToString());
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
                    Detail(L.S("Читаем имена","Reading names","正在读取名称")+"  ·  "+path);
                    try{
                        bool notify=fallback.Contains(path),paused=manual.Contains(path);
                        bool cache=path.Length==3&&new DriveInfo(path).DriveType==DriveType.Fixed;
                        var index=await Task.Run(()=>FindIndex.Open(path,scan,ct,notify,paused));
                        if(ct.IsCancellationRequested){index.Dispose();ct.ThrowIfCancellationRequested();}
                        if(cache)volumes[path]=index;
                        sources.Add(index);Search(false);
                    }catch(OperationCanceledException){throw;}
                    catch(Exception ex){ct.ThrowIfCancellationRequested();warning=path+"  ·  "+ex.GetBaseException().Message;}
                }
            }catch(OperationCanceledException){if(building==source)warning=L.S("Поиск остановлен. F5 — обновить.","Scan stopped. Press F5 to refresh.","扫描已停止。按 F5 刷新。");}
            catch(Exception e){if(building==source)warning=e.GetBaseException().Message;}
            finally{
                source.Dispose();
                if(!closed&&building==source){
                    building=null;if(inline){refresh.Visibility=Visibility.Collapsed;((Grid)refresh.Parent).ColumnDefinitions[3].Width=new GridLength(0);}refresh.Padding=new Thickness(0);refresh.Content=V.Icon("\uE72C");refresh.ToolTip=Reload;V.Name(refresh,"find-refresh",Reload);
                    Summary();Search(false);
                }
            }
        }
        async void Search(bool delay,bool live=false){
            if(searching!=null){searching.Cancel();searching=null;}
            if(!live){results.ItemsSource=null;empty.Visibility=Visibility.Visible;}
            string term=query.Text.Trim();
            welcome.Visibility=term.Length==0&&kind!=3?Visibility.Visible:Visibility.Collapsed;
            bool appsOnly=kind==3;
            if(appsOnly)Detail(AppsLabel);
            else if(building==null&&info.Text.StartsWith(AppsLabel+" · "))Summary();
            bool useApps=appsOnly||kind==0&&folder==null&&term.Length>0&&term.IndexOfAny(new[]{'*','?','\\',':','/'})<0;
            var appMatches=useApps?programs.Where(p=>term.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).All(t=>p.Name.IndexOf(t,StringComparison.CurrentCultureIgnoreCase)>=0))
                .OrderByDescending(p=>p.Name.Equals(term,StringComparison.CurrentCultureIgnoreCase)).ThenByDescending(p=>p.Name.StartsWith(term,StringComparison.CurrentCultureIgnoreCase)).ToList():new List<FindIndex.Hit>();
            if(sources.Count==0&&!appsOnly&&appMatches.Count==0){
                empty.Text=building==null?warning??L.S("Нет доступных дисков","No drives available","没有可用驱动器"):
                    L.S("Готовим список файлов…\nМожно ввести запрос уже сейчас.","Collecting names…\nYou can start typing now.","正在收集名称…\n现在就可以输入搜索词。");
                Message(building!=null?L.S("Можно вводить запрос","Start typing to search","可开始输入搜索词"):empty.Text);return;
            }
            if(term.Length==0&&!appsOnly){
                empty.Text=L.S("Быстрый поиск по формату","Find by file type","按类型快速查找");
                Message(L.S("Пример  ext:pdf;docx  !черновик","Example  ext:pdf;docx  !draft","示例  ext:pdf;docx  !草稿"));return;
            }
            var task=new CancellationTokenSource();searching=task;
            var token=task.Token;var data=sources.ToArray();int mode=kind;
            if(!live){empty.Text="";Message(L.S("Поиск…","Searching…","搜索中…"));}
            try{
                if(delay)await Task.Delay(100,token);
                var found=appsOnly?new FindIndex.Matches():await Task.Run(()=>FindIndex.Search(data,term,mode,token));
                if(appMatches.Count>0){
                    found.Total+=appMatches.Count;
                    found.Results.InsertRange(0,appsOnly?appMatches:appMatches.Take(5));
                    if(!appsOnly&&found.Results.Count>FindIndex.Matches.Limit)found.Results.RemoveRange(FindIndex.Matches.Limit,found.Results.Count-FindIndex.Matches.Limit);
                }
                if(closed||searching!=task)return;
                if(!live||!SameRows(found.Results)){
                    var selected=results.SelectedItem as FindIndex.Hit;
                    results.ItemsSource=found.Results;
                    if(found.Total>0){
                        empty.Visibility=Visibility.Collapsed;
                        int keep=selected==null?-1:found.Results.FindIndex(x=>x.Path==selected.Path);
                        results.SelectedIndex=Math.Max(0,keep);
                        if(keep<0||results.IsKeyboardFocusWithin)results.ScrollIntoView(results.SelectedItem);
                    }else{
                        empty.Text=appsOnly&&loadingApps?L.S("Ищем программы…","Finding apps…","正在查找应用…"):L.S("Ничего не найдено","No matches","没有找到匹配项");
                        empty.Visibility=Visibility.Visible;
                    }
                }
                string text=L.S("Найдено ","Matches ","匹配 ")+found.Total.ToString("N0");
                if(found.Total>found.Results.Count)text+=L.S("   ·   Показано ","   ·   Showing ","   ·   显示 ")+found.Results.Count;
                Message(text);if(found.Total>0)notice.ToolTip="Enter — "+(found.Results[0].App?LaunchText:Reveal)+"\nCtrl+C — "+Copy;
            }catch(OperationCanceledException){}
            catch(Exception e){if(searching==task&&!closed)Message(e.GetBaseException().Message);}
            finally{if(searching==task)searching=null;task.Dispose();}
        }
        void Action(FindIndex.Hit hit,bool copy){
            try{
                if(copy){Clipboard.SetText(hit.Path);Message(L.S("Путь скопирован","Path copied","已复制路径"));return;}
                if(hit.App){FindApps.Launch(hit);return;}
                if(!File.Exists(hit.Path)&&!Directory.Exists(hit.Path))throw new IOException(L.S("Объект недоступен. Обновите список клавишей F5.","Item unavailable. Press F5 to refresh.","项目不可用。按 F5 刷新。"));
                Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(hit.Path));
            }catch(Exception e){Message(e.GetBaseException().Message);}
        }
        public sealed class ResultRow:Decorator {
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
                    var row=V.Grid(44,-1,77,36,36);row.Margin=new Thickness(4,4,4,4);
                    var art=hit.App?FindApps.Icon(hit):null;
                    if(art!=null)V.At(row,new Image{Source=art,Width=27,Height=27});
                    else if(hit.App)V.At(row,V.IconTile("\uE71D","#48A7FF",28));
                    else V.At(row,SpaceArt.Item(hit.Name,hit.Folder,27));
                    string verb=hit.App?LaunchText:Reveal;
                    int end=hit.Path.LastIndexOf('\\');
                    string dir=hit.App?L.S("Приложение Windows","Windows app","Windows 应用"):hit.Path.Substring(0,Math.Max(3,end));
                    if(hit.Root.Length>3&&dir.StartsWith(hit.Root,StringComparison.OrdinalIgnoreCase))
                        dir=dir.Substring(hit.Root.LastIndexOf('\\')+1);
                    if(dir.Length>46){
                        int cut=dir.IndexOf('\\',dir.Length-42);
                        dir=dir.Substring(0,Math.Min(3,dir.Length))+"…\\"+dir.Substring(cut>=0?cut+1:dir.Length-39);
                    }
                    var pathLabel=One(dir,12,"Muted");pathLabel.Margin=V.M(2,0);
                    var body=V.Stack(One(hit.Name,14,"Ink",true),pathLabel);
                    var open=V.Flat(body,()=>{var view=OwnerView();if(view==null)return;var list=ItemsControl.ContainerFromElement(view.results,this) as ListBoxItem;if(list!=null)list.IsSelected=true;},hit.Name);
                    open.MouseDoubleClick+=(sender,a)=>{if(a.ChangedButton==MouseButton.Left){a.Handled=true;Act(hit,false);}};
                    open.ToolTip=hit.Path+"\n"+L.S("Двойной щелчок — ","Double-click to ","双击以")+verb;V.At(row,open,1);
                    var bytes=One(hit.App?LaunchText:hit.Folder?"":Platform.Size(hit.Size),12,"Muted");bytes.HorizontalAlignment=HorizontalAlignment.Right;bytes.Margin=new Thickness(0,0,10,0);if(hit.App){
                        var go=V.Btn(LaunchText,()=>Act(hit,false));go.FontSize=12;go.Padding=new Thickness(4);go.MinHeight=26;go.ToolTip=LaunchText+" · "+hit.Name;
                        V.At(row,go,2);
                    }else V.At(row,bytes,2);
                    V.At(row,V.IconButton("\uE8C8",Copy,()=>Act(hit,true)),3);
                    if(!hit.App)V.At(row,V.IconButton("\uE838",verb,()=>Act(hit,false)),4);
                    else row.ColumnDefinitions[4].Width=new GridLength(0);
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

using System;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Automation;

namespace Clicknwin {
    internal partial class Shell {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file,int index,int x,int y,out IntPtr icon,out uint id,uint n,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        static readonly Dictionary<string,BitmapSource> ProgramImages=new Dictionary<string,BitmapSource>();
        static Image AppIcon(TrayInfo info,int size){
            var tinted=ShortcutArt.CanColor(info.App.Id)?ShortcutArt.Current(info.App.Id,size):null;
            if(tinted!=null)return new Image{Source=tinted,Width=size,Height=size,Stretch=Stretch.Uniform};
            if(info.App.Id=="beam")return StoreIcon("softbeam",size);
            if(info.App.Id=="translate")return StoreIcon("translate",size);
            string path=info.RunningPath??info.Path;
            if(info.Builtin)path=BlueResources.FileName;
            return FileImage(path,size,info.App.Art,info.Builtin?-54:0);
        }
        internal static BitmapSource ReadResourceIcon(string path,int resource){
            IntPtr h;uint index;
            if(PrivateExtractIcons(path,resource,64,64,out h,out index,1,0)!=1||h==IntPtr.Zero)return null;
            try{
                var picture=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                picture.Freeze();return picture;
            }finally{DestroyIcon(h);}
        }
        static Image FileImage(string path,int size,string fallback,int resource=0){
            if(!String.IsNullOrEmpty(path)){
                string key=resource==0?path:path+"|"+resource;
                BitmapSource picture;
                if(!ProgramImages.TryGetValue(key,out picture)){
                    picture=ReadResourceIcon(path,resource);
                    if(picture!=null)ProgramImages[key]=picture;
                }
                if(picture!=null){
                    var image=new Image{Source=picture,Width=size,Height=size,Stretch=Stretch.Uniform};
                    RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);return image;
                }
            }
            return V.Fluent(fallback,size);
        }
        static CheckBox Toggle(string id,string name,string tip,bool value,Action<bool> apply){
            var sw=new CheckBox{IsChecked=value,Style=(Style)Application.Current.FindResource("Switch"),ToolTip=tip,VerticalAlignment=VerticalAlignment.Center};
            V.Name(sw,id,name);V.OnCheck(sw,()=>apply(sw.IsChecked==true));return sw;
        }
        static bool NeedsInstall(TrayInfo info){
            return info.Builtin||!info.Installed||info.App.Id=="beam"&&SoftbeamAdapter.Old(info.Path);
        }
        static TextBlock OneLine(string text,double size,string tone="Ink",bool bold=false){
            var field=V.Text(text,size,tone,bold);
            field.TextWrapping=TextWrapping.NoWrap;field.TextTrimming=TextTrimming.CharacterEllipsis;
            return field;
        }
        readonly HashSet<string> wantedPrograms=new HashSet<string>();
        // Only the STA worker reads process, shortcut and package state. Filtering
        // reuses the last complete snapshot and never starts a scan per character.
        TrayInfo[] programSnapshot;
        readonly Stopwatch programAge=new Stopwatch();
        int programRevision;
        bool readingPrograms,waitingForPrograms;
        string programReadError;
        void InvalidatePrograms(){
            ForgetStoreInventory();
            programRevision++;
            programSnapshot=null;
            programReadError=null;
        }
        async void ReadProgramsAsync(){
            if(readingPrograms||programSnapshot!=null)return;
            readingPrograms=true;
            int revision=programRevision;
            try{
                var result=await Sta(DirectInstall.ReadPrograms);
                if(revision==programRevision){
                    programSnapshot=result;
                    programAge.Restart();
                }
            }catch(Exception e){
                if(revision==programRevision)programReadError=e.GetBaseException().Message;
            }finally{
                readingPrograms=false;
                // Render reads the current query, even if it changed during discovery.
                if(waitingForPrograms&&IsLoaded&&!busy)ScheduleRender();
            }
        }
        FrameworkElement ShifrusRow(bool compact,double left){
            var item=PackageShelf.ById(PackageShelf.Shifrus);
            var row=V.Grid(-1,108,44);row.Margin=new Thickness(0,0,7,0);
            var label=V.Grid(compact?36:43,-1);V.At(label,CatalogLogo(item));
            V.At(label,V.Stack(OneLine(item.Name,14,"Ink",true),OneLine(item.Hint,12,"Muted")),1);
            label.Margin=new Thickness(left,9,0,9);label.ToolTip=item.Name+" · "+item.Hint;V.At(row,label);
            bool installed=storeInventory!=null&&storeInventory.ContainsKey(item.Id);
            var action=installed?V.Btn(L.T("Открыть"),()=>OpenCatalogProduct(item)):PortableButton(item);
            if(installed){action.ToolTip=item.Name;V.Name(action,"tray-shifrus",L.T("Открыть")+" · "+item.Name);}
            action.IsEnabled=storeRead==null&&programSnapshot!=null;
            action.Height=32;action.Padding=new Thickness(5,4,5,4);V.At(row,action,1);
            Button more=null;
            more=V.IconButton("\uE712",item.Name,()=>ProductMenu(item,more));
            more.Width=32;more.Height=32;V.Name(more,"program-info-shifrus",item.Name);V.At(row,more,2);
            row.MouseRightButtonUp+=(s,e)=>{e.Handled=true;ProductMenu(item,more);};
            return row;
        }
        FrameworkElement SearchProgramRow(TrayInfo p,bool compact,double left){
            var app=p.App;
            var searchRow=V.Grid(-1,108,44);searchRow.Margin=new Thickness(0,0,7,0);
            var findLabel=V.Grid(compact?36:43,-1);var icon=ShortcutArt.Current("find",30);
            if(icon==null)V.At(findLabel,SpaceArt.Icon("search",30));
            else V.At(findLabel,new Image{Source=icon,Width=30,Height=30});
            ((FrameworkElement)findLabel.Children[0]).HorizontalAlignment=HorizontalAlignment.Left;
            V.At(findLabel,V.Stack(OneLine("Search",14,"Ink",true),OneLine(app.Description,12,"Muted")),1);
            findLabel.Margin=new Thickness(left,9,0,9);
            V.At(searchRow,findLabel);
            var run=V.Btn(L.T("Открыть"),OpenSearch);run.Height=32;run.Padding=new Thickness(5,4,5,4);
            run.ToolTip="Search";V.Name(run,"tray-find",L.T("Открыть")+" Search");V.At(searchRow,run,1);
            Button options=null;
            Action showOptions=()=>{
                var commands=SpaceView.Menu(options);
                FindView.ShortcutMenu(commands,()=>{
                    try{FindView.DesktopShortcut();SetStatus(FindView.Created,"Good");}
                    catch(Exception ex){Error(FindView.DesktopLabel,ex);}
                },()=>ShowSearch(true));
                commands.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});
                FindView.MenuItem(commands,"find-color","\uE790",L.T("Цвет ярлыков"),()=>ProgramColors(new[]{p}));
                options.ContextMenu=commands;commands.IsOpen=true;
            };
            options=V.IconButton("\uE712",FindView.ActionsLabel,showOptions);
            options.Width=32;options.Height=32;
            V.Name(options,"program-info-find",FindView.ActionsLabel);
            V.At(searchRow,options,2);
            searchRow.MouseRightButtonUp+=(s,e)=>{e.Handled=true;showOptions();};
            return searchRow;
        }
        void TrayPage(HashSet<string> matches=null){
            if(programSnapshot!=null&&programAge.Elapsed.TotalSeconds>=15)InvalidatePrograms();
            if(matches==null&&programSnapshot!=null){
                refreshStore=()=>Render(true);
                ReadStoreInventory();
            }
            // The bundled program works even when Windows is still enumerating
            // third-party installs or has failed to return an inventory.
            bool onlySearch=matches!=null&&matches.Count==1&&matches.Contains("find")&&wantedPrograms.Count==0;
            if(onlySearch||programSnapshot==null&&(matches==null||matches.Contains("find"))){
                bool compact=ActualWidth>0&&ActualWidth<950;
                Subhead(L.T(matches==null?"Автор рекомендует":"Программы"));
                var searchRow=SearchProgramRow(new TrayInfo{App=TrayApp.Find,Path=Platform.Exe},compact,compact?10:14);
                body.Children.Add(V.Box(matches==null?V.Stack(ShifrusRow(compact,compact?10:14),V.Rule(),searchRow):searchRow));
                if(onlySearch)return;
            }
            if(programSnapshot!=null){DrawTray(programSnapshot,matches);return;}
            if(programReadError!=null){
                var retry=V.Btn(L.T("Повторить"),Reload);
                retry.HorizontalAlignment=HorizontalAlignment.Left;
                body.Children.Add(V.Stack(V.Text(L.T("Не удалось прочитать программы. ")+programReadError,13,"Muted"),retry));
                return;
            }
            waitingForPrograms=true;
            var hint=V.Text(L.T("Проверяем установленные программы…"),13,"Muted");
            hint.Margin=V.M(6,12);body.Children.Add(hint);
            ReadProgramsAsync();
        }
        // The curated shelf uses the same canonical IDs and installed snapshot
        // as Catalog. It never adds packages to the user's tray or startup list.
        internal static readonly string[] FeaturedPackages={
            "Valve.Steam","EpicGames.EpicGamesLauncher","msstore:9NKSQGP7F2NH","Telegram.TelegramDesktop",
            "Spotify.Spotify","chen08209.FlClash","2dust.v2rayN","zed.rainxch.githubstore"
        };
        static int FeaturedGroup(string id){
            switch(id){
                case "find":case "translate":case "beam":case PackageShelf.Ide:case PackageShelf.Light:return 0;
                case "firefox":case "catalog:msstore:9NKSQGP7F2NH":case "catalog:Telegram.TelegramDesktop":return 1;
                case "catalog:Valve.Steam":case "catalog:EpicGames.EpicGamesLauncher":case "catalog:Spotify.Spotify":return 2;
                case "catalog:chen08209.FlClash":case "catalog:2dust.v2rayN":return 3;
                case "catalog:zed.rainxch.githubstore":case "ear":case "monitor":case "bin":return 4;
                default:return DirectInstall.Browser(id)?5:6;
            }
        }
        static string FeaturedTitle(int group){
            switch(group){
                case 0:return L.T("Автор рекомендует")+"  ·  "+PackageShelf.Author;
                case 1:return L.S("Интернет и общение","Web and messaging","上网和通讯");
                case 2:return L.S("Игры и музыка","Games and music","游戏和音乐");
                case 3:return L.S("Сеть и прокси","Network and proxies","网络和代理");
                case 4:return L.T("Утилиты и трей");
                case 5:return L.T("Другие браузеры");
                case 6:return PackageShelf.GroupName("Extensions");
                default:return L.T("Программы");
            }
        }
        internal static bool SuggestedProgram(string id){return FeaturedGroup(id)<5;}
        TrayInfo FeaturedEntry(string id){
            var item=PackageShelf.ById(id);
            return new TrayInfo{
                App=item.IsIde?new TrayApp(id,item.Name,item.Hint,"apps",""):new TrayApp("catalog:"+id,item.Name,item.Hint,"apps","",id),
                IsStore=(storeInventory!=null&&storeInventory.ContainsKey(id))||Packages.PendingRestart(id)
            };
        }
        static bool Selectable(TrayInfo p){return NeedsInstall(p);}
        static string LaunchText(TrayInfo p){
            if(!p.Running&&new[]{"bin","quicklook","ear","monitor"}.Contains(p.App.Id))return L.T("Запустить");
            return L.T("Открыть");
        }
        static bool ProgramUpdate(TrayInfo p){return p.App.Id=="beam"&&p.Installed&&Selectable(p);}
        void QuickLookHelp(){
            var w=new Sheet(this,L.T("Как пользоваться QuickLook"),L.T("Выберите файл в Проводнике одним щелчком."));
            var row=V.Grid(0,-1);
            var key=V.Box(V.Text(L.T("Пробел"),14,"Ink",true),"Button",6);
            key.Padding=new Thickness(16,6,16,6);key.VerticalAlignment=VerticalAlignment.Center;
            V.At(row,key);
            var how=V.Text(L.T("Нажмите, чтобы открыть предпросмотр. Нажмите ещё раз, чтобы закрыть его."));
            how.Margin=new Thickness(14,0,0,0);V.At(row,how,1);w.Body.Children.Add(row);
            var tray=V.Text(L.T("Настройки QuickLook доступны через значок рядом с часами."),13,"Muted");
            tray.Margin=V.M(16,0);w.Body.Children.Add(tray);
            w.ActionButton(L.T("Понятно"),true,true).IsDefault=true;w.ShowDialog();
        }
        Button QuickLookQuestion(){
            var mark=V.Text("?",13,"Accent",true);mark.HorizontalAlignment=HorizontalAlignment.Center;
            var circle=new Border{Child=mark,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
                Width=19,Height=19,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            circle.SetResourceReference(Border.BorderBrushProperty,"Accent");
            string label=L.T("Как пользоваться QuickLook");
            var help=V.Flat(circle,QuickLookHelp,label);
            help.Width=32;help.Height=32;help.ToolTip=label+L.T(" · Выберите файл в Проводнике и нажмите пробел.");
            V.Name(help,"tray-quicklook",label);return help;
        }
        static FrameworkElement RunningLabel(){
            var panel=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            var dot=new System.Windows.Shapes.Ellipse{Width=7,Height=7,Margin=new Thickness(0,0,7,0)};
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"Good");
            panel.Children.Add(dot);panel.Children.Add(V.Text(L.T("Работает"),13,"Muted"));
            panel.ToolTip=L.T("QuickLook работает в области уведомлений");return panel;
        }
        void DrawTray(TrayInfo[] programs,HashSet<string> matches){
            var entries=programs.Concat(new[]{PackageShelf.Ide,PackageShelf.Light}.Concat(FeaturedPackages).Select(FeaturedEntry)).ToArray();
            var shown=entries.Where(p=>matches==null||matches.Contains(p.App.Id))
                .OrderBy(x=>x.App.Id=="find"?-1:x.App.Id=="translate"?0:x.App.Id=="beam"?1:x.App.Id=="firefox"?2:x.App.FromCatalog?3:4).ToArray();
            // The master checkbox is local to this view. The review dialog shows the entire selection, even after a search.
            var candidates=entries.Where(Selectable).ToArray();
            if(storeInventory!=null)wantedPrograms.IntersectWith(candidates.Select(p=>p.App.Id));
            else wantedPrograms.RemoveWhere(id=>!id.StartsWith("catalog:")&&!candidates.Any(x=>x.App.Id==id));
            var checks=new Dictionary<TrayInfo,CheckBox>();
            var actions=new Dictionary<TrayInfo,Button>();
            bool choose=shown.Any(Selectable);
            bool single=shown.Count(Selectable)==1;
            Border selectionBar=null;
            var top=V.Grid(0,0,-1,0,0);
            var all=Master("programs-all",on=>{foreach(var c in checks.Values)c.IsChecked=on;});
            all.ToolTip=L.T("Отметить все доступные программы в этом списке");
            var recommended=Preset("programs",L.T("Добавить к выбору недостающие программы из рекомендаций"),()=>{
                foreach(var c in checks)if(SuggestedProgram(c.Key.App.Id))c.Value.IsChecked=true;
            });
            var total=OneLine("",12,"Muted");total.Margin=new Thickness(6,0,6,0);
            var outside=OneLine("",12,"Accent",true);
            outside.Visibility=Visibility.Collapsed;
            Func<TrayInfo[]> selected=()=>candidates.Where(x=>wantedPrograms.Contains(x.App.Id)).ToArray();
            var go=V.Btn("",()=>InstallPrograms(selected()),true);
            go.Padding=new Thickness(12,5,12,5);
            Button menu=null;
            menu=V.IconButton("\uE8FD",L.T("Списки программ, источники установки и сворачивание в трей"),()=>ProgramMenu(menu,entries));
            V.Name(menu,"program-menu",L.T("Списки программ и источники установки"));menu.Margin=new Thickness(5,0,0,0);
            if(choose||wantedPrograms.Count>0){
                if(choose&&!single)V.At(top,all);
                if(!single&&shown.Any(x=>Selectable(x)&&SuggestedProgram(x.App.Id)))V.At(top,recommended,1);
                // Keep filtered selections visible even when the optional count no longer fits.
                if(choose){
                    V.Rows(top,0,0);
                    V.At(top,total,2);
                    outside.Margin=V.M(5,0);
                }else outside.Margin=new Thickness(0,0,8,0);
                Grid.SetColumnSpan(outside,choose?5:3);
                V.At(top,outside,0,choose?1:0);
                V.At(top,go,3);if(!single||matches!=null)V.At(top,menu,4);
                top.SizeChanged+=(s,e)=>{
                    bool small=e.NewSize.Width<500;
                    recommended.Content=small?(object)V.Icon("\uE734",16,"Ink"):L.T("Рекомендуемые");
                    total.Visibility=small?Visibility.Collapsed:Visibility.Visible;
                };
                selectionBar=Bar(top);
                shelf.Children.Add(selectionBar);
            }
            Action update=()=>{
                SetMaster(all,checks.Values);
                var picks=selected();int n=picks.Length;
                // A lone search hit can be installed directly. Show the review bar
                // only for an explicit selection, including picks outside the filter.
                if(selectionBar!=null)selectionBar.Visibility=n==0&&(single||!choose)?Visibility.Collapsed:Visibility.Visible;
                var hidden=picks.Where(x=>!checks.ContainsKey(x)).Select(x=>x.App.Name).ToArray();
                outside.Visibility=hidden.Length>0?Visibility.Visible:Visibility.Collapsed;
                outside.Text=hidden.Length==0?"":L.T("Выбрано вне поиска")+(hidden.Length>1?" ("+hidden.Length+")":"")+" · "+String.Join(", ",hidden);
                outside.ToolTip=hidden.Length>0?outside.Text:null;
                V.Name(outside,"programs-outside-search",outside.Text);
                string verb=n>0&&picks.All(ProgramUpdate)?L.T("Обновить"):picks.Any(ProgramUpdate)?L.T("Продолжить"):L.T("Установить");
                go.Content=verb+" ("+n+")";go.IsEnabled=n>0&&(!picks.Any(x=>FeaturedProduct(x.App)!=null)||storeRead==null);
                go.Visibility=n>0?Visibility.Visible:Visibility.Collapsed;
                go.ToolTip=L.T("Проверить список и источники перед установкой\n")+String.Join(", ",picks.Select(p=>p.App.Name));
                V.Name(go,"programs-install",verb+L.T(" выбранные программы · ")+n);
                total.Text=hidden.Length>0?"":n>0?L.T("Выбрано · ")+n+L.T(" из ")+checks.Count:L.T("Доступно · ")+checks.Count;
                foreach(var item in checks){
                    var p=item.Key;bool marked=Marked(item.Value);var action=actions[p];
                    string label=marked?L.T("Снять выбор"):n>0?L.T("Добавить"):ProgramUpdate(p)?L.T("Обновить"):L.T("Установить");
                    action.Content=label;
                    action.ToolTip=marked?L.T("Снять отметку · ")+p.App.Name:n>0?L.T("Добавить к выбранным · ")+p.App.Name:InstallHint(p.App);
                    V.Name(action,"program-install-"+p.App.Id,label+" · "+p.App.Name);
                }
            };
            bool compact=ActualWidth>0&&ActualWidth<950;
            bool gutter=choose||shown.Any(p=>p.App.Id=="quicklook"&&p.Running&&!Selectable(p));
            double inset=compact?10:14;
            foreach(var group in shown.GroupBy(x=>matches!=null?-1:FeaturedGroup(x.App.Id)).OrderBy(x=>x.Key)){
                var header=V.Grid(-1,0);header.Margin=V.M(1,8);
                V.At(header,V.Text(FeaturedTitle(group.Key),15,"Ink",true));
                if(group.Key==0&&matches==null){
                    var colors=V.Flat(V.Text(L.T("Цвет ярлыков"),13,"Accent",true),()=>ProgramColors(programs),L.T("Цвет ярлыков"));
                    colors.Padding=new Thickness(6,4,2,4);V.Name(colors,"program-colors",L.T("Изменить цвет ярлыков установленных программ"));
                    if(!programs.Any(ShortcutArt.Supported))colors.Visibility=Visibility.Collapsed;
                    if(menu.Parent!=null)V.At(header,colors,1);
                    else{
                        var end=new StackPanel{Orientation=Orientation.Horizontal};
                        end.Children.Add(colors);end.Children.Add(menu);V.At(header,end,1);
                    }
                }
                body.Children.Add(header);
                var list=new StackPanel();
                if(group.Key==0)list.Children.Add(ShifrusRow(compact,inset+(gutter?30:0)));
                foreach(var info in group){
                    var p=info;var app=p.App;
                    if(app.Id=="find"){
                        if(list.Children.Count!=0)list.Children.Add(V.Rule());
                        list.Children.Add(SearchProgramRow(p,compact,inset+(gutter?30:0)));continue;
                    }
                    bool available=Selectable(p);
                    var row=V.Grid(-1,108,44);row.Margin=new Thickness(0,0,7,0);
                    var package=FeaturedProduct(app);
                    bool ide=package!=null&&package.IsIde;
                    string key=ide?package.PortableKey:app.Id;
                    FrameworkElement art=package==null?AppIcon(p,30):CatalogLogo(package);
                    if(available&&DirectInstall.Browser(app.Id)){
                        string accent=app.Id=="firefox"?"#EC8039":app.Id=="chrome"?"#38AF72":app.Id=="edge"?"#339CF3":"#7B81DE";
                        art=V.IconTile(app.Id=="firefox"?"\uE7C1":app.Id=="chrome"?"\uE774":app.Id=="edge"?"\uE909":"\uE71B",accent,30);
                    }
                    if(available&&app.Id=="firefox")art=CatalogLogo(PackageShelf.ById("Mozilla.Firefox"));
                    if(available&&app.Id=="ear")art=CatalogLogo(PackageShelf.ById("msstore:9NBLGGH516XP"));
                    if(app.Id=="ear"&&Skin.Dark&&p.Running&&ShortcutArt.Current("ear",30)==null)art=V.IconTile("\uE767","#6CCBFD",30);
                    art.HorizontalAlignment=HorizontalAlignment.Left;
                    var name=OneLine(app.Name,14,"Ink",true);
                    string detail=app.Id=="rgb"?L.S("Подсветка устройств · OpenRGB","Device lighting · OpenRGB","设备灯光 · OpenRGB"):app.Description;
                    if(package!=null)detail=Packages.PendingRestart(package.Id)?Packages.AwaitingRestart:package.Hint;
                    bool guide=app.Id=="quicklook"&&p.Running&&!available;
                    if(guide)detail=compact?L.T("Выберите файл и нажмите пробел"):L.T("Выберите файл в Проводнике и нажмите пробел");
                    else if(!compact&&!available&&p.Running&&!DirectInstall.Browser(app.Id))detail=L.T("Запущено  ·  ")+detail;
                    var title=V.Stack(name,OneLine(detail,12,"Muted"));
                    title.VerticalAlignment=VerticalAlignment.Center;title.Margin=new Thickness(0,0,8,0);
                    var entry=V.Grid(compact?36:43,-1);V.At(entry,art);V.At(entry,title,1);
                    row.ToolTip=app.Name+" · "+detail+(p.Path!=null?"\n"+p.Path:"");
                    Button action=null;
                    if(package!=null&&storeRead!=null){
                        V.At(row,V.Text("…",14,"Muted"),1);
                        entry.Margin=new Thickness(inset+(gutter?30:0),8,0,8);V.At(row,entry);
                    }else if(available){
                        var c=Choice("",wantedPrograms.Contains(app.Id));c.Content=entry;
                        c.Margin=new Thickness(0);c.Padding=new Thickness(inset,8,0,8);
                        c.ToolTip=(ProgramUpdate(p)?L.T("Выбрать для обновления · "):L.T("Выбрать для установки · "))+app.Name;
                        V.Name(c,"program-pick-"+app.Id,(string)c.ToolTip);
                        checks.Add(p,c);V.At(row,c);
                        action=V.Btn("",()=>{
                            if(wantedPrograms.Count==0)InstallProgram(p);
                            else c.IsChecked=!Marked(c);
                        });
                        actions.Add(p,action);
                        V.OnCheck(c,()=>{if(Marked(c))wantedPrograms.Add(app.Id);else wantedPrograms.Remove(app.Id);update();});
                    }else{
                        entry.Margin=new Thickness(inset+(gutter?30:0),8,0,8);V.At(row,entry);
                        if(ide){
                            action=V.Btn(L.T("Открыть"),()=>OpenCatalogProduct(package));
                            V.Name(action,"tray-"+key,L.T("Открыть")+" · "+app.Name);action.ToolTip=app.Name;
                        }else if(package!=null){
                            FindIndex.Hit launcher;
                            if(!Packages.PendingRestart(package.Id)&&storeLaunchers!=null&&storeLaunchers.TryGetValue(package.Id,out launcher)){
                                action=V.Btn(L.T("Открыть"),()=>OpenStoreApp(launcher));
                                V.Name(action,"tray-"+app.Id,L.T("Открыть")+" · "+app.Name);action.ToolTip=app.Name;
                            }else{
                                var status=OneLine(L.T("Установлено"),12,"Good");
                                status.HorizontalAlignment=HorizontalAlignment.Center;V.At(row,status,1);
                            }
                        }else if(guide){
                            var help=QuickLookQuestion();help.HorizontalAlignment=HorizontalAlignment.Left;
                            help.Margin=new Thickness(inset-6,0,0,0);V.At(row,help);
                            V.At(row,RunningLabel(),1);
                        }else{
                            string verb=LaunchText(p);
                            action=V.Btn(verb,()=>OpenProgram(p));
                            string hint=app.Id=="bin"&&p.Running?L.T("Открыть корзину Windows"):verb+" · "+app.Name;
                            V.Name(action,"tray-"+app.Id,hint);action.ToolTip=hint;
                        }
                    }
                    if(action!=null){
                        action.Height=32;action.Padding=new Thickness(5,4,5,4);action.VerticalAlignment=VerticalAlignment.Center;
                        V.At(row,action,1);
                    }
                    Button more=null;
                    Action infoAction=()=>{if(ide)ProductMenu(package,more);else if(package!=null)PackageDetails(package,true);else ProgramActions(p,more);};
                    more=V.IconButton(package==null||ide?"\uE712":"\uE946",app.Name,infoAction);
                    row.MouseRightButtonUp+=(s,e)=>{e.Handled=true;infoAction();};
                    more.Width=32;more.Height=32;
                    V.Name(more,"program-info-"+key,(package==null?L.T("Сведения и выбор файла · "):
                        L.S("Сведения о приложении","App details","应用详情")+" · ")+app.Name);V.At(row,more,2);
                    if(list.Children.Count!=0)list.Children.Add(V.Rule());list.Children.Add(row);
                }
                var card=V.Box(list);card.Margin=V.M(0,13);body.Children.Add(card);
            }
            update();
            if(matches==null){
                var browse=V.Flat(V.Text(L.T("Найти портативную программу на диске…"),13,"Accent"),()=>{
                    var path=FileChoice(L.T("Выберите установленную программу"),L.T("Приложения|*.exe"));if(path==null)return;
                    try{
                        var match=programs.FirstOrDefault(x=>x.App.Id!="find"&&x.App.Accepts(path)&&x.App.Id!="cent");
                        if(match!=null&&match.App.Id=="chrome"&&(FileVersionInfo.GetVersionInfo(path).ProductName??"").IndexOf("Cent",StringComparison.OrdinalIgnoreCase)>=0)
                            match=programs.First(x=>x.App.Id=="cent");
                        if(match==null)throw new IOException(L.T("Выберите EXE одной из программ в списке."));
                        match.App.Remember(path);InvalidatePrograms();Render(true);
                    }catch(Exception e){Error(L.T("Выбор программы"),e);}
                },L.T("Указать путь к программе"));
                browse.HorizontalAlignment=HorizontalAlignment.Left;browse.Padding=new Thickness(6,5,6,6);
                body.Children.Add(browse);
            }
        }
        void OpenProgram(TrayInfo info){
            if(info.App.Id=="find"){OpenSearch();return;}
            var app=info.App;string name=app.Name;
            bool running=info.Running;
            if(app.Id=="beam"){RunAction(name,async()=>new Outcome(await Sta(()=>SoftbeamAdapter.Command(info.Path,"show"))));return;}
            if(DirectInstall.Browser(app.Id)){RunAction(name,async()=>new Outcome(await Sta(()=>{app.Start(info,false);return L.T("Открыто · ")+name;})));return;}
            if(running && app.Id=="quicklook"){
                Sheet.Report(this,name,L.T("Для предпросмотра выберите файл в Проводнике и нажмите пробел. Меню QuickLook — у значка в трее."));
                return;
            }
            if(running && app.Id=="bin"){Platform.Open("shell:RecycleBinFolder");return;}
            if(running && (app.Id=="ear"||app.Id=="monitor"||app.Id=="rgb")){
                RunAction(name,async()=>{
                    if(await Task.Run(()=>InvokeTray(app)))return new Outcome(L.T("Открыто из области уведомлений · ")+name);
                    return new Outcome(L.T("Откройте ")+name+L.T(" в скрытых значках панели задач. Для открытия из Click’n’Win переместите значок в видимую часть трея."),L.T("Значок скрыт в области уведомлений."),true);
                });return;
            }
            RunAction(name,async()=>new Outcome(await Sta(()=>{
                app.Start(info,false);
                for(int i=0;i<30 && !running && !TrayAppIsRunning(info);i++)System.Threading.Thread.Sleep(200);
                if(!running && !TrayAppIsRunning(info))return L.T("Запрос на запуск отправлен. Обновите состояние клавишей F5.");
                return L.T("Открыто · ")+name;
            })));
        }
        static bool TrayAppIsRunning(TrayInfo i){return i.Builtin?TrayBin.Active:i.App.Id=="everything"?EverythingDark.Running(i.Path)!=null:i.App.RunningFile()!=null;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
        // Use the exposed primary action on the app's notification icon. Do not send mouse clicks.
        internal static bool InvokeTray(TrayApp app,bool dryRun=false){
            foreach(var cls in new[]{"Shell_TrayWnd","TopLevelWindowForOverflowXamlIsland"}){
                IntPtr handle=FindWindow(cls,null);if(handle==IntPtr.Zero)continue;
                try{
                    var root=AutomationElement.FromHandle(handle);
                    var items=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"NotifyItemIcon"));
                    foreach(AutomationElement item in items){
                        string name=item.Current.Name??"";
                        if(!name.Equals(app.Name,StringComparison.OrdinalIgnoreCase) && !name.StartsWith(app.Name+":",StringComparison.OrdinalIgnoreCase)
                            && !name.StartsWith(app.Name+" ",StringComparison.OrdinalIgnoreCase))continue;
                        object pattern;
                        if(!item.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))continue;
                        if(!dryRun)((InvokePattern)pattern).Invoke();
                        return true;
                    }
                }catch(ElementNotAvailableException){}catch(COMException){}catch(InvalidOperationException){}
            }
            return false;
        }
        void RevealProgram(string path){
            try{Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(path));}
            catch(Exception e){Error(L.T("Показать в папке"),e);}
        }
        void PickProgramFile(TrayApp app){
            var dlg=new Microsoft.Win32.OpenFileDialog{Title=L.T("Выберите ")+app.DefaultExe,Filter=L.T("Приложения (*.exe)|*.exe"),CheckFileExists=true};
            if(dlg.ShowDialog(this)!=true)return;
            try{app.Remember(dlg.FileName);InvalidatePrograms();Render(true);}
            catch(Exception ex){Error(L.T("Путь к программе"),ex);}
        }
        System.Windows.Controls.ContextMenu BuildProgramActions(TrayInfo info,Button target){
            var app=info.App;
            var menu=SpaceView.Menu(target);
            Action separator=()=>{if(menu.Items.Count>0)menu.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});};
            if(!info.Installed&&app.Id!="everything")
                FindView.MenuItem(menu,"program-setup-"+app.Id,"\uE896",L.T("Установить"),()=>InstallProgram(info));
            bool portable=app.Id=="translate"&&AddPortableAction(menu,"translate","program-portable-"+app.Id);
            if(app.Id=="everything"&&EverythingDark.Managed(info.Path)){
                FindView.MenuItem(menu,"program-dark","\uE708",L.T("Включить тёмную тему"),()=>RunAction(app.Name,async()=>new Outcome(await Sta(()=>{
                    EverythingDark.Open(false,true);return L.T("В Everything отправлена команда включить тёмную тему.");
                }))));
                if(EverythingDark.Previous!=null)
                    FindView.MenuItem(menu,"program-restore","\uE7A7",L.T("Вернуться к прежней версии"),()=>RunAction(app.Name,async()=>new Outcome(await Sta(()=>EverythingDark.Restore()))));
            }
            if(ShortcutArt.Supported(info))
                FindView.MenuItem(menu,"program-color-"+app.Id,"\uE790",L.T("Цвет ярлыков…"),()=>ProgramColors(new[]{info}));
            if(!portable&&info.Path!=null&&File.Exists(info.Path))
                FindView.MenuItem(menu,"program-location-"+app.Id,"\uE838",L.T("Показать в папке"),()=>RevealProgram(info.Path));
            FindView.MenuItem(menu,"program-exe-"+app.Id,"\uE8E5",L.T("Указать EXE…"),()=>PickProgramFile(app));
            if(info.Builtin&&info.Running){
                separator();
                FindView.MenuItem(menu,"program-stop-"+app.Id,"\uE711",L.T("Закрыть значок корзины"),TrayBin.Stop);
            }else if(info.Installed&&!portable&&!info.Builtin&&app.Id!="everything"){
                separator();
                FindView.MenuItem(menu,"program-remove-"+app.Id,"\uE74D",RemovalTitle,()=>{
                    removalSearch=app.Id=="translate"?"Translate":app.Name;removalType=0;Go("uninstall");
                });
                ((MenuItem)menu.Items[menu.Items.Count-1]).ToolTip=L.T("Открыть список установленных приложений. Переносимые версии могут отсутствовать в этом списке.");
            }
            return menu;
        }
        void ProgramActions(TrayInfo info,Button target){
            var menu=BuildProgramActions(info,target);
            target.ContextMenu=menu;menu.IsOpen=true;
        }
        static PackageShelf FeaturedProduct(TrayApp app){
            if(app.Id==PackageShelf.Ide||app.Id==PackageShelf.Light)return PackageShelf.ById(app.Id);
            return app.FromCatalog?PackageShelf.ById(app.Package):null;
        }
        void InstallProgram(TrayInfo info){
            var item=FeaturedProduct(info.App);
            if(item!=null){InstallSelected(new[]{item});return;}
            // The one-app review offers an explicit portable destination for Translate.
            if(info.App.Id=="translate"){InstallSelected(new[]{PackageShelf.ById(PackageShelf.Translate)});return;}
            InstallPrograms(new[]{info});
        }
        internal static string InstallHint(TrayApp app){
            var item=FeaturedProduct(app);
            if(item!=null)return item.Source+" · "+app.Name;
            if(app.Id=="beam")return L.S("Проверим версию на GitHub и сравним с версией в комплекте.","We check GitHub against the bundled version.","将比较 GitHub 与内置版本。");
            if(app.Id=="translate")return L.S("Последний стабильный выпуск с GitHub с проверкой SHA-256.","Latest stable GitHub release with SHA-256 verification.","从 GitHub 下载最新稳定版并验证 SHA-256。");
            if(app.Id=="bin")return L.T("MajorGeeks · оригинальный мастер MiniBin 6.6 для личного использования. Проверим SHA-256.");
            if(app.Id=="cent")return L.T("Сайт Cent Browser · архив 5.3.1184.79 без подписи, 149 МБ. Проверим SHA-256 и распакуем в профиль без запуска EXE.");
            if(app.Id=="firefox")return L.T("Полный установщик Mozilla на русском языке для Windows x64. Проверим цифровую подпись Mozilla Corporation.");
            if(DirectInstall.Browser(app.Id))return L.T("Установщик с сайта ")+(app.Id=="chrome"?"Google":"Microsoft")+L.T(" с проверкой цифровой подписи.");
            if(app.Id=="rgb")return L.T("Оригинальный MSI OpenRGB 1.1 с Codeberg. Проверим SHA-256.");
            return L.T("Пакет ")+app.Package+L.T(" из Microsoft Store.");
        }
        void ShowStoreChoices(List<TrayApp> apps){
            var w=new Sheet(this,L.T("Установка из Microsoft Store"),L.T("Автоматическая установка недоступна. Откройте страницу приложения, нажмите «Установить» и обновите список клавишей F5."));
            foreach(var entry in apps){
                var app=entry;
                var b=V.Btn(app.Name+"   ↗",()=>{
                    try{
                        if(TrayApp.Registered("Microsoft.WindowsStore_8wekyb3d8bbwe"))Platform.Open("ms-windows-store://pdp/?ProductId="+app.Package);
                        else Platform.Open("https://apps.microsoft.com/detail/"+app.Package);
                    }catch(Exception e){Sheet.Report(w,app.Name,e.Message);}
                });b.Margin=V.M(4,4);w.Body.Children.Add(b);
            }
            w.ActionButton(L.T("Закрыть"),true,true);w.ShowDialog();
        }
        void InstallPrograms(TrayInfo[] selected){
            if(selected.Length==0||busy)return;
            if(selected.Length==1&&FeaturedProduct(selected[0].App)!=null){InstallProgram(selected[0]);return;}
            bool winget=Packages.HasWinGet();
            var plans=selected.Select(info=>new InstallPlan(info.App,winget)).ToArray();
            bool upgrade=selected.All(ProgramUpdate);
            if(!upgrade&&!SelectInstallSources(plans))return;
            string tone=upgrade?null:installTone;
            RunAction(upgrade?L.T("Обновить"):L.T("Установка программ"),()=>ExecutePrograms(selected,plans,tone));
        }
        async Task<Outcome> ExecutePrograms(TrayInfo[] selected,InstallPlan[] plans,string tone){
                bool artError=false;
                int done=0;var report=new List<string>();var store=new List<TrayApp>();
                for(int i=0;i<selected.Length;i++){
                    var app=selected[i].App;var plan=plans[i];
                    var product=FeaturedProduct(app);
                    SetStatus(L.T("Установка ")+(i+1)+L.T(" из ")+selected.Length+" · "+app.Name,"Accent");
                    try{
                        string detail=await Sta(()=>{
                            if(product!=null)return plan.Install();
                            var before=DirectInstall.ReadPrograms().First(t=>t.App==app);
                            if(!NeedsInstall(before))return app.Name+L.T(" уже установлено.");
                            plan.Install();
                            for(int pass=0;pass<6;pass++){
                                var actual=DirectInstall.ReadPrograms().First(t=>t.App==app);
                                if(!NeedsInstall(actual))return app.Name+L.T(" · установлено · ")+plan.Name(plan.LastUsed);
                                System.Threading.Thread.Sleep(400);
                            }
                            throw new IOException(L.T("Windows не подтвердила установку. Укажите путь к EXE, если использовали другую папку."));
                        });
                        if(product!=null){
                            storeConfirmed.Add(product.Id);storeFailed.Remove(product.Id);storeProofAge.Restart();
                            packageChoices.Remove(product.Id);
                            detail=app.Name+" · "+(Packages.PendingRestart(product.Id)?Packages.AwaitingRestart:
                                detail!=null&&detail.StartsWith(L.T("Уже установлено: "),StringComparison.Ordinal)?L.T("Уже установлено"):L.T("Готово"));
                        }
                        wantedPrograms.Remove(app.Id);report.Add(detail);done++;
                        if(tone!=null&&ShortcutArt.CanColor(app.Id)){
                            try{
                                report.Add(await Sta(()=>ShortcutArt.Apply(DirectInstall.ReadPrograms().First(t=>t.App==app),tone,false)));
                            }catch(Exception e){artError=true;report.Add(app.Name+L.T(" · Не удалось обновить ярлык · ")+e.Message);}
                        }
                    }catch(OperationCanceledException){report.Add(app.Name+L.T(" · установка отменена"));}
                    catch(StoreInstallException ex){store.Add(app);report.Add(app.Name+" · "+ex.Message);}
                    catch(Exception ex){report.Add(app.Name+" · "+(plan.LastUsed==null?plan.Caption:plan.Name(plan.LastUsed))+" · "+ex.Message);}
                }
                if(store.Count>0)ShowStoreChoices(store);
                bool incomplete=done!=selected.Length;
                return new Outcome(String.Join("\r\n\r\n",report),L.T("Установлено ")+done+L.T(" из ")+selected.Length+(artError?L.T(" · Проверьте ярлыки"):""),tone!=null||done+store.Count<selected.Length){Partial=incomplete||artError};
        }
    }
}

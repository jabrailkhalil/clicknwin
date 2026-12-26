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
            if(info.App.Id=="beam")return V.Img("softbeam",size);
            if(info.App.Id=="translate")return V.Img("translate",size);
            string path=info.RunningPath??info.Path;
            if(info.Builtin)path=BlueResources.FileName;
            return FileImage(path,size,info.App.Art,info.Builtin?-54:0);
        }
        static Image FileImage(string path,int size,string fallback,int resource=0){
            BitmapSource picture;
            if(!String.IsNullOrEmpty(path)){
                if(!ProgramImages.TryGetValue(path,out picture)){
                    IntPtr h;uint index;
                    if(PrivateExtractIcons(path,resource,64,64,out h,out index,1,0)==1 && h!=IntPtr.Zero){
                        try{
                            picture=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                            picture.Freeze();ProgramImages[path]=picture;
                        }finally{DestroyIcon(h);}
                    }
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
        void TrayPage(HashSet<string> matches=null){
            if(matches==null)Heading(L.T("Программы"),null);
            if(programSnapshot!=null&&programAge.Elapsed.TotalSeconds>=15)InvalidatePrograms();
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
        internal static bool SuggestedProgram(string id){return id=="translate"||id=="beam"||id=="firefox";}
        static bool IntegratedBar(TrayInfo p){return p.App.Id=="ttb"&&(p.Installed||TaskbarEngine.Supported);}
        static bool Selectable(TrayInfo p){return !IntegratedBar(p)&&NeedsInstall(p);}
        static string LaunchText(TrayInfo p){
            if(IntegratedBar(p))return L.T("Настроить");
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
            var shown=programs.Where(p=>matches==null||matches.Contains(p.App.Id))
                .OrderBy(x=>x.App.Id=="translate"?0:x.App.Id=="beam"?1:DirectInstall.Browser(x.App.Id)?2:3).ToArray();
            // The master checkbox is local to this view. The review dialog shows the entire selection, even after a search.
            var candidates=programs.Where(Selectable).ToArray();
            wantedPrograms.IntersectWith(candidates.Select(p=>p.App.Id));
            var checks=new Dictionary<TrayInfo,CheckBox>();
            var actions=new Dictionary<TrayInfo,Button>();
            bool choose=shown.Any(Selectable);
            bool single=matches!=null && shown.Count(Selectable)==1;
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
            menu=V.IconButton("\uE8FD",L.T("Списки программ, источники установки и сворачивание в трей"),()=>ProgramMenu(menu,programs));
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
                V.At(top,go,3);V.At(top,menu,4);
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
                go.Content=verb+" ("+n+")";go.IsEnabled=n>0;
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
            foreach(var group in shown.GroupBy(x=>matches!=null?-1:SuggestedProgram(x.App.Id)?0:DirectInstall.Browser(x.App.Id)?1:2)){
                var header=V.Grid(-1,0);header.Margin=V.M(1,8);
                V.At(header,V.Text(group.Key<0?L.T("Программы"):group.Key==0?L.T("Автор рекомендует"):group.Key==1?L.T("Другие браузеры"):L.T("Утилиты и трей"),15,"Ink",true));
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
                foreach(var info in group){
                    var p=info;var app=p.App;
                    bool available=Selectable(p);
                    var row=V.Grid(-1,108,36);row.Margin=new Thickness(0,0,7,0);
                    FrameworkElement art=AppIcon(p,30);
                    if(available&&DirectInstall.Browser(app.Id)){
                        string accent=app.Id=="firefox"?"#EC8039":app.Id=="chrome"?"#38AF72":app.Id=="edge"?"#339CF3":"#7B81DE";
                        art=V.IconTile(app.Id=="firefox"?"\uE7C1":app.Id=="chrome"?"\uE774":app.Id=="edge"?"\uE909":"\uE71B",accent,30);
                    }
                    if(app.Id=="ear"&&Skin.Dark&&p.Running&&ShortcutArt.Current("ear",30)==null)art=V.IconTile("\uE767","#6CCBFD",30);
                    if(IntegratedBar(p))art=V.Fluent("tray",28);
                    art.HorizontalAlignment=HorizontalAlignment.Left;
                    var name=OneLine(IntegratedBar(p)?L.T("Прозрачная панель задач"):app.Name,14,"Ink",true);
                    string detail=IntegratedBar(p)?L.T("Оформление  ·  TranslucentTB"):app.Description;
                    bool everything=app.Id=="everything",managed=everything&&EverythingDark.Managed(p.Path);
                    if(everything)detail=managed?L.T("1.5 β  ·  Профиль Click'n'Win"):available?L.T("1.5 β  ·  Тёмная тема в комплекте"):EverythingDark.Label(p.Path);
                    bool guide=app.Id=="quicklook"&&p.Running&&!available;
                    if(guide)detail=compact?L.T("Выберите файл и нажмите пробел"):L.T("Выберите файл в Проводнике и нажмите пробел");
                    else if(!compact&&!available&&!IntegratedBar(p)&&p.Running&&!DirectInstall.Browser(app.Id))detail=L.T("Запущено  ·  ")+detail;
                    var title=V.Stack(name,OneLine(detail,12,"Muted"));
                    title.VerticalAlignment=VerticalAlignment.Center;title.Margin=new Thickness(0,0,8,0);
                    var entry=V.Grid(compact?36:43,-1);V.At(entry,art);V.At(entry,title,1);
                    row.ToolTip=app.Name+" · "+detail+(p.Path!=null?"\n"+p.Path:"");
                    row.MouseRightButtonUp+=(s,e)=>{e.Handled=true;ProgramOptions(p);};
                    Button action=null;
                    if(available){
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
                        if(guide){
                            var help=QuickLookQuestion();help.HorizontalAlignment=HorizontalAlignment.Left;
                            help.Margin=new Thickness(inset-6,0,0,0);V.At(row,help);
                            V.At(row,RunningLabel(),1);
                        }else{
                            string verb=LaunchText(p);
                            action=V.Btn(verb,()=>{if(IntegratedBar(p)){ShowTaskbarSettings();}else OpenProgram(p);});
                            string hint=app.Id=="bin"&&p.Running?L.T("Открыть корзину Windows"):IntegratedBar(p)?L.T("Настроить прозрачность панели задач"):verb+" · "+app.Name;
                            V.Name(action,"tray-"+app.Id,hint);action.ToolTip=hint;
                        }
                    }
                    if(action!=null){
                        action.Height=32;action.Padding=new Thickness(5,4,5,4);action.VerticalAlignment=VerticalAlignment.Center;
                        V.At(row,action,1);
                    }
                    var more=V.IconButton("\uE712",L.T("Сведения и выбор EXE · ")+app.Name,()=>ProgramOptions(p));
                    V.Name(more,"program-info-"+app.Id,L.T("Сведения и выбор файла · ")+app.Name);V.At(row,more,2);
                    if(list.Children.Count!=0)list.Children.Add(V.Rule());list.Children.Add(row);
                }
                var card=V.Box(list);card.Margin=V.M(0,13);body.Children.Add(card);
            }
            update();
            if(matches==null){
                var browse=V.Flat(V.Text(L.T("Найти портативную программу на диске…"),13,"Accent"),()=>{
                    var path=FileChoice(L.T("Выберите установленную программу"),L.T("Приложения|*.exe"));if(path==null)return;
                    try{
                        var match=programs.FirstOrDefault(x=>x.App.Accepts(path)&&x.App.Id!="cent");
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
            var app=info.App;string name=app.Name;
            bool running=info.Running;
            if(app.Id=="beam"){RunAction(name,async()=>new Outcome(await Sta(()=>SoftbeamAdapter.Command(info.Path,"show"))));return;}
            if(DirectInstall.Browser(app.Id)){RunAction(name,async()=>new Outcome(await Sta(()=>{app.Start(info,false);return L.T("Открыто · ")+name;})));return;}
            if(running && (app.Id=="ttb"||app.Id=="quicklook")){ProgramOptions(info);return;}
            if(running && app.Id=="bin"){Platform.Open("shell:RecycleBinFolder");return;}
            if(running && (app.Id=="ear"||app.Id=="monitor"||app.Id=="rgb")){
                RunAction(name,async()=>{
                    if(await Task.Run(()=>InvokeTray(app)))return new Outcome(L.T("Открыто из области уведомлений · ")+name);
                    return new Outcome(L.T("Откройте ")+name+L.T(" в скрытых значках панели задач. Для открытия из Click'n'Win переместите значок в видимую часть трея."),L.T("Значок скрыт в области уведомлений."),true);
                });return;
            }
            RunAction(name,async()=>new Outcome(await Sta(()=>{
                app.Start(info,false);
                for(int i=0;i<30 && !running && !TrayAppIsRunning(info);i++)System.Threading.Thread.Sleep(200);
                if(!running && !TrayAppIsRunning(info))return L.T("Запрос на запуск отправлен. Обновите состояние клавишей F5.");
                return L.T("Открыто · ")+name;
            })));
        }
        void TaskbarSetting(){
            var ttb=TrayStartup.Read().First(t=>t.App.Id=="ttb");
            bool local=TaskbarEngine.Local(ttb),clear=false;string error=null;
            bool available=local?TaskbarEngine.Supported:ttb.Installed;
            if(available)try{
                clear=local?(TaskbarEngine.AtLogin()||TaskbarEngine.Owned(ttb.RunningPath))&&Transparency.IsClear(TaskbarEngine.Config):
                    Transparency.IsClear(Transparency.FileName(ttb)) && ttb.Running;
            }catch(Exception e){error=e.Message;}
            var row=V.Grid(38,-1,0);row.Margin=new Thickness(16,12,16,12);
            V.At(row,V.Icon("\uE737",20,"Accent"));
            string detail=!available?L.T("Для этой версии Windows нужна версия из Microsoft Store."):
                local?L.T("Включается при входе в Windows. Компонент TranslucentTB уже в комплекте."):
                L.T("Используется ваш TranslucentTB.")+(ttb.Automatic?L.T(" Запуск при входе включён."):L.T(" При включении добавится автозапуск."));
            var name=V.Stack(V.Text(L.T("Прозрачная панель задач"),14,"Ink",true),V.Text(error??detail,12,"Muted"));
            name.Margin=new Thickness(5,0,12,0);V.At(row,name,1);
            if(available){
                var toggle=Toggle("taskbar-clear",L.T("Прозрачная панель задач"),L.T("Сразу изменить фон панели задач и настроить запуск при входе. Компонент работает в фоне."),clear,
                    value=>RunAction(L.T("Прозрачность панели задач"),async()=>new Outcome(await Sta(()=>TaskbarEngine.Change(ttb,value)))));
                if(error!=null){toggle.IsEnabled=false;toggle.ToolTip=error;}V.At(row,toggle,2);
            }else V.At(row,V.Btn(L.T("Установить"),()=>InstallProgram(ttb),true),2);
            var feature=V.Box(row);feature.Margin=V.M(0,12);body.Children.Add(feature);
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
        void DarkSearch(TrayInfo info){
            var w=new Sheet(this,L.T("Тёмная тема Everything"),L.T("Установить ")+EverythingDark.Version+L.T(" из комплекта и открыть поиск. Это бета-версия с отдельным индексом. Прежняя установка и её настройки сохранятся."),true);
            var pin=Choice(L.T("Переключить закреплённый ярлык Everything на версию 1.5"),true);
            bool canPin=EverythingDark.CanPin(info.Path);
            if(canPin){V.Name(pin,"everything-pin",L.T("Переключить ярлык на панели задач"));w.Body.Children.Add(pin);}
            var tip=V.Text(L.T("Первый запуск может запросить установку службы для индексации. Автозапуск прежней версии останется без изменений. Вернуться к ней можно через «…» в списке программ."),13,"Muted");
            tip.Margin=V.M(10,0);w.Body.Children.Add(tip);
            var cancel=w.ActionButton(L.T("Отмена"),false,false);cancel.IsCancel=true;w.ActionButton(L.T("Установить и открыть"),true,true);
            if(w.ShowDialog()!=true)return;
            bool update=canPin&&Marked(pin);
            RunAction(L.T("Тёмная тема Everything"),async()=>new Outcome(await Sta(()=>{
                string result=EverythingDark.Install(info.Path,update);
                EverythingDark.Open(false,true);
                return result+(update?L.T(" · Ярлык обновлён"):"");
            })));
        }
        void ProgramOptions(TrayInfo info){
            var app=info.App;
            string name=info.Builtin?L.T("Корзина Click'n'Win"):app.Name;
            var w=new Sheet(this,name,app.Description);
            string description=info.Builtin?L.T("Корзина работает внутри Click'n'Win. Если у вас уже есть MiniBin, укажите путь к MiniBin.exe."):
                info.IsStore?L.T("Установлено из Microsoft Store"):info.Path??(IntegratedBar(info)?L.T("Компонент панели задач входит в Click'n'Win."):L.T("Не установлено"));
            var detail=V.Text(description,13);detail.Margin=new Thickness(15,0,0,0);
            var row=V.Grid(48,-1);V.At(row,AppIcon(info,42));V.At(row,detail,1);w.Body.Children.Add(row);
            if(info.Running && !info.Builtin && !TaskbarEngine.Owned(info.Path)){
                var text=V.Text(app.Id=="quicklook"?L.T("Для предпросмотра выберите файл в Проводнике и нажмите пробел. Меню QuickLook — у значка в трее."):L.T("Программа работает. Её меню доступно через значок в области уведомлений."),13,"Muted");text.Margin=V.M(14,0);w.Body.Children.Add(text);
            }
            if(app.Id=="everything"){
                if(info.Installed&&!EverythingDark.Managed(info.Path)){
                    var dark=V.Btn(L.T("Перейти на тёмную версию 1.5"),()=>{w.Close();DarkSearch(info);});
                    V.Name(dark,"everything-dark",L.T("Перейти на Everything 1.5 с тёмной темой"));
                    dark.Margin=V.M(10,0);dark.HorizontalAlignment=HorizontalAlignment.Left;
                    dark.ToolTip=L.T("Использовать тёмную версию 1.5 β из комплекта. Текущая установка сохранится.");
                    w.Body.Children.Add(dark);
                }
                SearchVersions(w);
            }
            else if(info.Installed&&!info.Builtin&&!IntegratedBar(info)){
                var remove=V.Btn(L.T("Удаление в параметрах Windows"),()=>Platform.Open("ms-settings:appsfeatures"));
                remove.Margin=V.M(10,0);remove.HorizontalAlignment=HorizontalAlignment.Left;
                remove.ToolTip=L.T("Открыть список установленных приложений. Переносимые версии могут отсутствовать в этом списке.");
                V.Name(remove,"program-remove-"+app.Id,L.T("Открыть удаление программ в Windows"));w.Body.Children.Add(remove);
            }
            if(app.Id=="everything"&&EverythingDark.Managed(info.Path)){
                var dark=V.Btn(L.T("Включить тёмную тему"),()=>{w.Close();RunAction(name,async()=>new Outcome(await Sta(()=>{
                    EverythingDark.Open(false,true);return L.T("В Everything отправлена команда включить тёмную тему.");
                })));});
                dark.Margin=V.M(10,0);dark.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(dark);
                if(EverythingDark.Previous!=null){
                    var back=V.Btn(L.T("Вернуться к прежней версии"),()=>{w.Close();RunAction(name,async()=>new Outcome(await Sta(()=>EverythingDark.Restore())));});
                    back.ToolTip=L.T("Восстановить прежний путь и переключённый ярлык. Версия 1.5 и её индекс сохранятся.");
                    back.Margin=V.M(8,0);back.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(back);
                }
            }
            if(IntegratedBar(info)){
                var style=V.Btn(L.T("Настроить прозрачность"),()=>{w.Close();ShowTaskbarSettings();});
                V.Name(style,"program-taskbar-settings",L.T("Настроить прозрачность"));
                style.Margin=V.M(10,0);style.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(style);
            }
            if(ShortcutArt.Supported(info)){
                    var paint=V.Btn(L.T("Цвет ярлыков…"),()=>{w.Close();ProgramColors(new[]{info});});paint.Margin=V.M(10,0);paint.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(paint);
                }
            if(info.Path!=null && File.Exists(info.Path)){
                var locate=V.Btn(L.T("Показать в папке"),()=>{try{Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(info.Path));}catch(Exception e){Sheet.Report(w,app.Name,e.Message);}});
                locate.Margin=V.M(10,0);locate.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(locate);
            }
            if(info.Builtin && info.Running){
                var stop=V.Btn(L.T("Закрыть значок корзины"),()=>{TrayBin.Stop();w.Close();});stop.Margin=V.M(14,0);stop.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(stop);
            }
            w.Actions.Children.Add(V.Btn(L.T("Указать EXE…"),()=>{
                var dlg=new Microsoft.Win32.OpenFileDialog{Title=L.T("Выберите ")+app.DefaultExe,Filter=L.T("Приложения (*.exe)|*.exe"),CheckFileExists=true};
                if(dlg.ShowDialog(w)!=true)return;
                try{app.Remember(dlg.FileName);w.Close();}catch(Exception ex){Sheet.Report(w,L.T("Путь к программе"),ex.Message);}
            }));
            w.ActionButton(L.T("Закрыть"),true,true);w.ShowDialog();InvalidatePrograms();Render(true);
        }
        void InstallProgram(TrayInfo info){InstallPrograms(new[]{info});}
        internal static string InstallHint(TrayApp app){
            if(app.Id=="beam")return L.T("Версия ")+SoftbeamAdapter.Version+L.T(" из комплекта Click'n'Win. Сохранится в вашем профиле.");
            if(app.Id=="translate")return L.T("GitHub · версия 1.8.3, 210 МБ. Проверим SHA-256. Windows может предупредить о сертификате.");
            if(app.Id=="bin")return L.T("MajorGeeks · оригинальный мастер MiniBin 6.6 для личного использования. Проверим SHA-256.");
            if(app.Id=="everything")return L.T("Тёмная ")+EverythingDark.Version+L.T(" от voidtools, в комплекте. Отдельный индекс. При первом запуске может понадобиться служба поиска.");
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
            bool winget=Packages.HasWinGet();
            var plans=selected.Select(info=>new InstallPlan(info.App,winget)).ToArray();
            if(!SelectInstallSources(plans))return;
            string tone=installTone;
            RunAction(L.T("Установка программ"),()=>ExecutePrograms(selected,plans,tone));
        }
        async Task<Outcome> ExecutePrograms(TrayInfo[] selected,InstallPlan[] plans,string tone){
                bool artError=false;
                int done=0;var report=new List<string>();var store=new List<TrayApp>();
                for(int i=0;i<selected.Length;i++){
                    var app=selected[i].App;var plan=plans[i];
                    SetStatus(L.T("Установка ")+(i+1)+L.T(" из ")+selected.Length+" · "+app.Name,"Accent");
                    try{
                        string detail=await Sta(()=>{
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

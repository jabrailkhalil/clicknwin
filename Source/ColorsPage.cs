using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        // A locked Shell Icons key must not prevent startup. Applying a theme
        // still reads the actual setting strictly in ChangeTheme.
        static string DisplayTone(){
            try{return FolderIcons.SystemTone();}
            catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}
            catch(System.Security.SecurityException){return null;}
        }
        string selectedTone=FolderIcons.Classic?DisplayTone()??"blue":WindowsIconFile.Tone();
        readonly HashSet<string> paletteTargets=new HashSet<string>();
        bool restartIcons;
        static Image Sample(string id,string tone,int size){
            return new Image{Source=IconPalette.ColorPreview(id,size,tone),Width=size,Height=size,Stretch=Stretch.Uniform};
        }
        static UIElement PaletteStrip(string id,string tone,Action<string> select,Func<string,Image> sample=null){
            var grid=sample==null?V.Grid(-1,-1,-1,-1,-1,-1):V.Grid(-1,-1,-1,-1,-1,-1,-1,-1);grid.Margin=V.M(8,12);
            var options=new Dictionary<string,Border>();
            Action<string> change=value=>{
                foreach(var pair in options){
                    bool on=pair.Key==value;
                    pair.Value.SetResourceReference(Border.BorderBrushProperty,on?"Accent":"Line");
                    pair.Value.SetResourceReference(Border.BackgroundProperty,on?"Selected":"Card");
                    pair.Value.BorderThickness=new Thickness(on?2:1);pair.Value.Padding=new Thickness(on?0:1);
                }
            };
            foreach(string key in sample==null?IconPalette.Tones:ShortcutArt.Tones){
                var value=key;var n=V.Text(value=="white"?L.T("Контур"):value=="mono"?L.S("Ч/Б","B&W","黑白"):IconPalette.Label(value),12);n.HorizontalAlignment=HorizontalAlignment.Center;n.Margin=V.M(3,0);
                var b=V.Flat(V.Stack(sample==null?Sample(id,key,42):sample(key),n),()=>{change(value);select(value);},n.Text);b.ToolTip=value=="white"?L.T("Белый контур на прозрачном фоне"):L.T("Выбрать цвет · ")+n.Text;
                V.Name(b,"color-"+key,n.Text);b.Padding=new Thickness(0,7,0,7);
                var frame=V.Box(b,"Card",8);frame.Margin=new Thickness(2,0,2,0);
                V.At(grid,frame,options.Count);options.Add(key,frame);
            }
            change(tone);return grid;
        }
        sealed class FolderChoice {
            internal string Tone;
            internal string Mark="";
            internal bool Undo;
        }
        Sheet FolderChooser(string path,FolderChoice choice){
            var w=new Sheet(this,L.T("Значок отдельной папки"),Path.GetFileName(path.TrimEnd('\\')),true);
            var personal=FolderIcons.PersonalTarget(path);
            string baseId=personal==null?"folder":personal.Id;
            var top=V.Grid(65,-1,0);top.Margin=V.M(0,6);
            var preview=new Image{Width=56,Height=56};V.At(top,preview);
            var summary=V.Text("",15,"Ink",true);summary.Margin=new Thickness(9,0,9,0);
            var where=OneLine(path,12,"Muted");where.Margin=new Thickness(9,2,9,0);where.ToolTip=path;
            var info=V.Stack(summary,where);info.VerticalAlignment=VerticalAlignment.Center;V.At(top,info,1);
            var prev=V.Btn(L.T("Вернуть прежний"),()=>{choice.Undo=true;w.DialogResult=true;});
            prev.VerticalAlignment=VerticalAlignment.Center;V.At(top,prev,2);w.Body.Children.Add(top);
            var tiles=new System.Windows.Controls.Primitives.UniformGrid{Columns=8};
            var images=new List<Image>();var borders=new List<Border>();
            Func<string,int,ImageSource> picture=(mark,n)=>mark==""?IconPalette.ColorPreview(baseId,n,choice.Tone):FolderMarks.Paint(choice.Tone,mark,n);
            Action<bool> update=repaint=>{
                preview.Source=picture(choice.Mark,112);
                summary.Text=IconPalette.Label(choice.Tone)+" · "+FolderMarks.Name(choice.Mark);
                for(int i=0;i<images.Count;i++){
                    string mark=FolderMarks.Ids[i];
                    if(repaint)images[i].Source=picture(mark,88);
                    bool on=mark==choice.Mark;
                    borders[i].SetResourceReference(Border.BorderBrushProperty,on?"Accent":"Line");
                    borders[i].SetResourceReference(Border.BackgroundProperty,on?"Selected":"Card");
                    borders[i].BorderThickness=new Thickness(on?2:1);borders[i].Padding=new Thickness(on?0:1);
                }
            };
            w.Body.Children.Add(PaletteStrip(baseId,choice.Tone,v=>{choice.Tone=v;update(true);}));
            var caption=V.Text(L.S("Эмблема","Symbol","图案"),14,"Ink",true);caption.Margin=V.M(1,6);w.Body.Children.Add(caption);
            foreach(string item in FolderMarks.Ids){
                string mark=item;var name=FolderMarks.Name(mark);
                var sample=new Image{Width=45,Height=45};images.Add(sample);
                var b=V.Flat(sample,()=>{choice.Mark=mark;update(false);},name);
                b.Padding=new Thickness(1,3,1,3);b.ToolTip=name;
                V.Name(b,"folder-mark-"+(mark==""?"base":mark),name);
                var border=V.Box(b,"Card",9);border.Margin=new Thickness(3);
                borders.Add(border);tiles.Children.Add(border);
            }
            tiles.SizeChanged+=(s,e)=>{int cols=e.NewSize.Width>=478?8:4;if(tiles.Columns!=cols)tiles.Columns=cols;};
            w.Body.Children.Add(tiles);
            update(true);
            w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var apply=w.ActionButton(L.T("Применить"),true,true);V.Name(apply,"folder-apply",L.T("Применить"));
            return w;
        }
        // Hashing imageres and resolving redirected personal folders can block
        // for seconds. Only the still-current page may consume this snapshot.
        sealed class FolderSnapshot {
            internal readonly string Installed=DisplayTone();
            internal readonly List<FolderTarget> Folders=new List<FolderTarget>();
            internal readonly Dictionary<string,string> Tones=new Dictionary<string,string>();
            internal FolderSnapshot(){
                foreach(var folder in FolderIcons.PersonalFolders()){
                    if(String.IsNullOrEmpty(folder.Path)||!Directory.Exists(folder.Path))continue;
                    try{Tones[folder.Id]=FolderIcons.PersonalTone(folder);Folders.Add(folder);}
                    catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }
        }
        Task<FolderSnapshot> folderRead;
        async void IconsPage(){
            int revision=renderRevision;
            var loading=V.Text(L.S("Читаем настройки значков…","Reading icon settings…","正在读取图标设置…"),13,"Muted");
            body.Children.Add(loading);
            try{
                if(folderRead==null||folderRead.IsCompleted)folderRead=Task.Run(()=>new FolderSnapshot());
                var snapshot=await folderRead;
                if(revision!=renderRevision||page!="appearance"||appearanceFilter!="Значки"||!body.Children.Contains(loading))return;
                body.Children.Remove(loading);
                DrawIcons(snapshot);
            }catch(Exception ex){
                if(revision==renderRevision){loading.Text=ex.GetBaseException().Message;SetStatus(loading.Text,"Alert");}
            }
        }
        void DrawIcons(FolderSnapshot snapshot){
            string installed=snapshot.Installed;
            var headingTop=V.Grid(-1,0,0);headingTop.Margin=V.M(0,4);
            V.At(headingTop,V.Text(L.T("Цвет папок"),17,"Ink",true));
            Button appButton=null;
            appButton=V.Btn(L.T("Значки программ"),async()=>{
                appButton.IsEnabled=false;
                try{
                    var programs=await Sta(DirectInstall.ReadPrograms);
                    if(appButton.IsLoaded&&!busy)ProgramColors(programs);
                }catch(Exception e){if(appButton.IsLoaded)SetStatus(e.GetBaseException().Message,"Alert");}
                finally{appButton.IsEnabled=true;}
            });
            V.Name(appButton,"open-program-art",L.T("Цветные и контурные значки программ"));V.At(headingTop,appButton,1);
            var cache=V.Btn(L.S("Обновить кэш","Refresh cache","刷新缓存"),()=>Operate(Item("refresh"),null));
            V.Name(cache,"refresh-icons",Item("refresh").Title);cache.ToolTip=Item("refresh").Detail;
            cache.Margin=new Thickness(8,0,0,0);V.At(headingTop,cache,2);body.Children.Add(headingTop);
            var all=snapshot.Folders;
            var checks=new Dictionary<string,CheckBox>();
            var top=V.Grid(0,-1,0,0);Action update=null;
            bool batching=false;
            Action<bool,bool> mark=(personal,on)=>{
                batching=true;
                try{foreach(var pair in checks)if(!personal||pair.Key!="global")pair.Value.IsChecked=on;}
                finally{batching=false;update();}
            };
            var master=Master("theme-all",on=>mark(false,on));master.ToolTip=L.T("Выбрать или снять выбор со всех папок, включая системный набор");
            master.Content=V.Text(L.T("Все папки"),14);V.Name(master,"theme-all",L.T("Выбрать все папки и системный набор"));
            var total=V.Text("",12,"Muted");total.Margin=new Thickness(6,0,5,0);
            Action<bool> run=undo=>ChangeTheme(undo,selectedTone,paletteTargets.Contains("global"),restartIcons&&paletteTargets.Contains("global"),all.Where(t=>paletteTargets.Contains(t.Id)).ToArray());
            var apply=V.Btn(L.T("Применить"),()=>run(false),true);V.Name(apply,"theme-apply",L.T("Применить выбранный цвет"));
            var undoButton=V.Btn(L.T("Вернуть прежние"),()=>run(true));undoButton.Margin=new Thickness(0,0,8,0);V.Name(undoButton,"undo-blue",L.T("Вернуть прежние значки"));
            V.At(top,master);V.At(top,total,1);V.At(top,undoButton,2);V.At(top,apply,3);FitTotal(top,total);shelf.Children.Add(Bar(top));
            undoButton.ToolTip=L.T("Восстановить прежние значки отмеченных папок");
            var hint=V.Text(L.T("Выберите цвет, отметьте папки ниже и нажмите «Применить»."),13,"Muted");hint.Margin=V.M(2,2);body.Children.Add(hint);
            var samples=new Dictionary<string,Image>();
            var miniatures=new Dictionary<string,Image>();
            body.Children.Add(PaletteStrip("folder",selectedTone,v=>{selectedTone=v;foreach(var m in miniatures)m.Value.Source=FolderMarks.Paint(v,m.Key,64);foreach(var pair in samples)pair.Value.Source=IconPalette.ColorPreview(pair.Key,38,v);}));
            var single=V.Grid(-1,0);
            var examples=new StackPanel{Orientation=Orientation.Horizontal,ClipToBounds=true};
            foreach(var symbol in new[]{"star","code","heart","work","school","photo"}){
                string symbolId=symbol;
                var icon=new Image{Width=32,Height=32,Margin=new Thickness(2,0,5,0),Source=FolderMarks.Paint(selectedTone,symbolId,64)};
                miniatures.Add(symbolId,icon);
                var tile=V.Flat(icon,()=>SelectedFolder(null,symbolId),FolderMarks.Name(symbolId));
                V.Name(tile,"quick-folder-"+symbolId,FolderMarks.Name(symbolId));tile.ToolTip=FolderMarks.Name(symbolId);
                examples.Children.Add(tile);
            }
            V.At(single,examples);
            var gallery=V.Btn(L.S("Выбрать значок для папки…","Choose a folder icon…","选择文件夹图标…"),()=>SelectedFolder(null));
            V.Name(gallery,"folder-picker",gallery.Content.ToString());V.At(single,gallery,1);
            examples.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            gallery.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            double minimum=examples.DesiredSize.Width+gallery.DesiredSize.Width+12;
            examples.Visibility=Visibility.Collapsed;
            single.SizeChanged+=(s,e)=>{examples.Visibility=e.NewSize.Width<minimum?Visibility.Collapsed:Visibility.Visible;};
            single.Margin=V.M(0,10);body.Children.Add(single);
            var heading=V.Grid(-1,0);heading.Margin=V.M(4,8);
            V.At(heading,V.Text(L.T("Где изменить значки"),15,"Ink",true));
            V.At(heading,Preset("folders",L.T("Добавить личные папки к выбору. Состояние системного набора сохранится."),()=>{
                mark(true,true);
            }),1);body.Children.Add(heading);
            var shellOptions=V.Grid(-1,-1.35);shellOptions.Margin=V.M(0,14);
            V.Rows(shellOptions,0,0);
            bool? stacked=null;
            Action<double> layoutOptions=width=>{
                bool narrow=width<765;
                if(stacked==narrow)return;
                stacked=narrow;
                for(int n=0;n<shellOptions.Children.Count;n++){
                    var box=(Border)shellOptions.Children[n];Grid.SetColumn(box,narrow?0:n);Grid.SetRow(box,narrow?n:0);
                    Grid.SetColumnSpan(box,narrow?2:1);
                    box.Margin=narrow?V.M(n==0?0:7,0):new Thickness(n==0?0:4,0,n==0?4:0,0);
                }
            };
            int index=0;
            foreach(string flag in new[]{"icons-only","hide-arrows"}){
                var item=Item(flag);bool state=false;string error=null;
                try{state=item.Read();}catch(Exception e){error=e.GetBaseException().Message;}
                var labels=V.Stack(V.Text(item.Title,14,"Ink",true),V.Text(error??(flag=="icons-only"?L.T("Сразу скрывает миниатюры файлов"):ExplorerOptions.ArrowNote(state)),12,"Muted"));
                labels.Margin=new Thickness(0,0,6,0);
                var cb=new CheckBox{Style=(Style)FindResource("Switch"),IsChecked=state,IsEnabled=error==null,ToolTip=error??item.Detail};
                ToolTipService.SetShowOnDisabled(cb,true);
                if(flag=="hide-arrows"){
                    var row=V.Grid(43,-1);V.At(row,ArrowExample(!state,31));V.At(row,labels,1);cb.Content=row;
                }else cb.Content=labels;
                cb.Padding=new Thickness(15,10,7,10);cb.HorizontalContentAlignment=HorizontalAlignment.Stretch;V.OnCheck(cb,()=>Operate(item,Marked(cb)));
                V.Name(cb,"act-"+flag,item.Title);var choice=V.Grid(-1,0);V.At(choice,cb);
                if(flag=="hide-arrows"&&error==null){
                    var repair=V.Btn(L.T("Исправить"),()=>ArrowPreview(true,true));
                    repair.VerticalAlignment=VerticalAlignment.Center;repair.Padding=new Thickness(9,5,9,5);repair.Margin=new Thickness(0,0,10,0);
                    repair.ToolTip=L.T("Скрыть стрелки и убрать чёрные квадраты. Перед обновлением значков появится подтверждение.");
                    V.Name(repair,"repair-arrows",L.T("Исправить чёрные квадраты на ярлыках"));V.At(choice,repair,1);
                }
                var wrap=V.Box(choice);wrap.Margin=new Thickness(index==0?0:4,0,index==0?4:0,0);V.At(shellOptions,wrap,index++);
            }
            layoutOptions(body.ActualWidth);
            shellOptions.SizeChanged+=(s,e)=>{if(e.WidthChanged)layoutOptions(e.NewSize.Width);};
            body.Children.Insert(body.Children.IndexOf(heading),shellOptions);
            var pile=new StackPanel();
            var restart=Choice(L.T("Перезапустить Проводник и сбросить кэш"),restartIcons);restart.Margin=new Thickness(45,0,10,12);
            restart.ToolTip=L.T("Обычно значки обновляются без перезапуска. Включите один раз, если остались старые эскизы.");
            V.Name(restart,"refresh-after-theme",L.T("Перезапустить Проводник и сбросить кэш"));V.OnCheck(restart,()=>restartIcons=Marked(restart));
            Action<string,string,string,string> add=(id,icon,label,desc)=>{
                var line=V.Grid(46,-1);var image=Sample(icon,selectedTone,38);samples[icon]=image;V.At(line,image);
                var caption=V.Stack(V.Text(label,14,"Ink",true),V.Text(desc,12,"Muted"));caption.Margin=new Thickness(5,0,0,0);V.At(line,caption,1);
                var box=new CheckBox{Content=line,VerticalContentAlignment=VerticalAlignment.Center,IsChecked=paletteTargets.Contains(id),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(16,10,16,10),ToolTip=label+" · "+desc};
                V.Name(box,"theme-"+id,label);V.OnCheck(box,()=>{if(!batching)update();});checks[id]=box;
                if(pile.Children.Count>0)pile.Children.Add(V.Rule());pile.Children.Add(box);
            };
            string description=FolderIcons.Classic?L.T("Windows 10 · Отдельные ICO. Нужны права администратора. Папки с эскизами могут сохранить прежний вид."):
                L.T("Системный набор для всех пользователей. Нужны права администратора.");
            add("global","explorer",FolderIcons.Classic?L.T("Обычные папки, ZIP и ярлыки Проводника"):L.T("Обычные папки, архивы и Проводник"),
                (installed!=null?L.T("Сейчас · ")+IconPalette.Label(installed)+". ":"")+description);
            pile.Children.Add(restart);
            foreach(var t in all){
                string current=snapshot.Tones[t.Id];
                add(t.Id,t.Id,t.Name,current==null?L.T("Свой значок Windows"):L.T("Сейчас · ")+IconPalette.Label(current));
            }
            update=()=>{
                paletteTargets.Clear();foreach(var pair in checks)if(Marked(pair.Value))paletteTargets.Add(pair.Key);
                SetMaster(master,checks.Values);apply.IsEnabled=undoButton.IsEnabled=paletteTargets.Count!=0;
                total.Text=paletteTargets.Count==0?L.T("Отметьте папки ниже"):paletteTargets.Contains("global")?L.T("Включён системный набор"):L.T("Только личные папки");
                apply.Content=paletteTargets.Count==0?L.T("Применить"):L.T("Применить (")+paletteTargets.Count+")";
                if(!paletteTargets.Contains("global")){restartIcons=false;restart.IsChecked=false;}
                restart.Visibility=paletteTargets.Contains("global")?Visibility.Visible:Visibility.Collapsed;
            };
            update();var panel=V.Box(pile);panel.Margin=V.M(0,12);body.Children.Add(panel);
            FeatureGroup(L.T("Проверка и отдельные папки"),new[]{"blue-view"}.Select(Item));
        }
        static Grid ArrowExample(bool arrow,int size){
            var icon=new Grid{Width=size,Height=size,FlowDirection=FlowDirection.LeftToRight,VerticalAlignment=VerticalAlignment.Center};
            icon.Children.Add(Brand.Mark(size));
            if(arrow){
                var sign=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 1,13 L 9,5 L 5,5 L 5,2 L 14,2 L 14,11 L 11,11 L 11,7 L 3,15 Z"),
                    Fill=Skin.Brush("#1551A3"),Stretch=Stretch.Uniform,Margin=new Thickness(size*.045)};
                var badge=new Border{Child=sign,Background=Brushes.White,BorderBrush=Skin.Brush("#89909D"),BorderThickness=new Thickness(1),
                    Width=size*.44,Height=size*.44,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,CornerRadius=new CornerRadius(2)};
                icon.Children.Add(badge);
            }
            return icon;
        }
        void ArrowPreview(bool hide,bool repair){
            if(busy)return;
            bool foreign=ExplorerOptions.PreviousMapping();
            string title=repair?L.T("Исправить значки ярлыков?"):hide?L.T("Скрыть стрелки ярлыков?"):L.T("Вернуть стрелки ярлыков?");
            var w=new Sheet(this,title,L.T("Настройка действует для всех пользователей. Потребуются права администратора."));
            var row=V.Grid(-1,-1);row.Margin=V.M(4,10);
            for(int i=0;i<2;i++){
                bool arrow=i==0,selected=arrow!=hide;
                var label=V.Text(arrow?L.T("Со стрелкой"):L.T("Без стрелки"),13,selected?"Accent":"Muted",selected);
                label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=V.M(9,0);
                var panel=V.Box(V.Stack(ArrowExample(arrow,54),label),selected?"Selected":"Canvas",9,12);
                panel.Margin=new Thickness(i==0?0:4,0,i==0?4:0,0);
                if(selected)panel.SetResourceReference(Border.BorderBrushProperty,"Accent");
                V.At(row,panel,i);
            }
            w.Body.Children.Add(row);
            var prior=Choice(L.T("Восстановить значок другой программы"),false);
            if(foreign){
                if(hide)w.Body.Children.Add(V.Text(L.T("Прежняя настройка другой программы сохранится. Её можно вернуть при отключении."),13,"Muted"));
                else{
                    prior.ToolTip=L.T("Если прежняя программа оставила чёрный квадрат, оставьте этот пункт выключенным для возврата стандартных стрелок.");
                    w.Body.Children.Add(prior);
                    w.Body.Children.Add(V.Text(L.T("Оставьте выключенным, чтобы вернуть обычные стрелки Windows."),12,"Muted"));
                }
            }
            if(repair)w.Body.Children.Add(V.Text(L.T("Скроем стрелки и проверим тестовый ярлык. Чтобы убрать чёрные квадраты из кэша, оставьте включённым перезапуск."),13,"Muted"));
            var now=Choice(L.T("Перезапустить Проводник и обновить кэш значков"),repair);
            V.Name(now,"arrow-refresh",L.T("Перезапустить Проводник и обновить кэш значков"));
            now.ToolTip=L.T("Закрывает окна Проводника, затем снова открывает доступные папки. Кэш эскизов фотографий сохранится.");
            now.Margin=V.M(12,5);w.Body.Children.Add(now);
            w.Body.Children.Add(V.Text(L.T("Окна папок временно закроются. Без перезапуска старые значки могут остаться до следующего входа в Windows."),12,"Muted"));
            var cancel=w.ActionButton(L.T("Отмена"),false,false);cancel.IsDefault=true;cancel.IsCancel=true;
            w.ActionButton(repair?L.T("Исправить"):hide?L.T("Скрыть"):L.T("Вернуть"),true,true);
            if(w.ShowDialog()!=true){Render(true);return;}
            bool restart=Marked(now),restore=!hide&&foreign&&Marked(prior);
            RunAction(repair?L.T("Исправить значки ярлыков"):hide?L.T("Скрыть стрелки ярлыков"):L.T("Вернуть стрелки ярлыков"),async()=>{
                await Task.Run(()=>ExplorerOptions.SetArrows(hide,!hide&&foreign&&!restore));
                if(ExplorerOptions.Hidden()!=hide)throw new IOException(L.T("Windows не подтвердила настройку ярлыков."));
                string result="";
                if(restart){
                    try{result=await Sta(ExplorerRefresh.RefreshArrows);}
                    catch(Exception ex){
                        return new Outcome(L.T("Настройка сохранена. ")+ex.GetBaseException().Message+
                            L.T("\r\nДля полного обновления значков выйдите из учётной записи Windows и войдите снова."),
                            L.T("Настройка сохранена. Кэш обновлён не полностью."),true){Partial=true};
                    }
                }
                int check=await Task.Run(()=>ArrowCheck.CheckShell());
                if(check==4)return new Outcome(L.T("На тестовом ярлыке виден чёрный квадрат. ")+
                    (restore||!restart?L.T("Нажмите «Исправить» и подтвердите обновление кэша значков."):
                    L.T("Выйдите из учётной записи Windows и войдите снова. Если квадрат останется, верните стандартные стрелки.")),
                    L.T("На тестовом ярлыке остался чёрный квадрат."),true){Partial=true};
                if(restore)return new Outcome(L.T("Восстановлена прежняя настройка другой программы. ")+result);
                bool ok=check==(hide?0:2);
                if(!ok)return new Outcome(L.T("Настройка сохранена. Windows пока не подтвердила вид тестового ярлыка. ")+
                    (restart?L.T("Выйдите из учётной записи и войдите снова."):L.T("Для обновления старых значков перезапустите Проводник или войдите в Windows заново.")),
                    L.T("Настройка сохранена. Вид ярлыка пока не подтверждён."),true){Partial=true};
                string status=hide?L.T("На тестовом ярлыке нет стрелки или квадрата."):L.T("Стрелки Windows восстановлены.");
                if(!restart)status+=L.T(" Старые значки обновятся при следующем входе.");
                return new Outcome(status+" "+result,status);
            });
        }
    }
}

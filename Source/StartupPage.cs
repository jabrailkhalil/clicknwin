using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clicknwin {
    internal partial class Shell {
        StartupRow[] startups;
        readonly Stack<KeyValuePair<string,string>> removedEntries=new Stack<KeyValuePair<string,string>>();
        string startupSearch="";bool onlyOn;
        void StartupMenu(Button owner){
            var menu=new System.Windows.Controls.ContextMenu{PlacementTarget=owner,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
                Style=(Style)FindResource("TrayPopup"),FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            Action<string,string,string,Action> add=(id,label,icon,action)=>{
                AddTrayItem(menu,label,icon,action);V.Name((MenuItem)menu.Items[menu.Items.Count-1],"startup-"+id,label);
            };
            add("enabled",onlyOn?L.T("Показать все"):L.T("Только включённые"),"\uE71C",()=>{onlyOn=!onlyOn;Render();});
            add("export",L.T("Сохранить профиль…"),"\uE898",()=>StartupProfileDialog(false));
            add("import",L.T("Загрузить профиль…"),"\uE8B5",()=>StartupProfileDialog(true));
            var removable=startups.Where(StartupList.CanRemove).ToArray();
            var missing=removable.Where(x=>x.Missing).ToArray();
            if(missing.Length>0)add("missing",L.T("Убрать записи без файла…"),"\uE8E0",()=>RemoveStartup(missing));
            if(removable.Length>0)add("remove",L.T("Убрать несколько…"),"\uE74D",()=>RemoveStartup(removable));
            if(removedEntries.Count>0)add("undo",L.T("Вернуть удалённую запись"),"\uE7A7",RestoreStartup);
            add("system",L.T("Службы и задания Windows"),"\uE713",()=>RunAction(L.T("Системная автозагрузка"),async()=>new Outcome(await Sta(StartupList.SystemList),L.T("Сведения о службах и заданиях получены."),true,true)));
            add("windows",L.T("Автозагрузка Windows"),"\uE8A7",()=>Operate(Item("autorun"),null));
            menu.IsOpen=true;
        }
        static int StartupGroup(StartupRow x){
            if(!x.Editable&&!StartupList.CanRemove(x))return 5;
            switch(x.Group){
                case "Run":case "Run32":return 0;
                case "StartupFolder":return 1;
                case "Scheduler":return 2;
                case "Package":return 3;
                default:return 4;
            }
        }
        static bool SuggestedLogin(StartupRow item){
            return new[]{"beam","translate","ear","quicklook","monitor","bin"}.Contains(item.TrayId)||
                TrayApp.All.Any(t=>t.Family!=null&&t.Family==item.Family);
        }
        void LoginSuggestions(){
            var candidates=startups.Where(SuggestedLogin).OrderByDescending(x=>x.TrayId=="beam"||x.TrayId=="translate").ToArray();
            if(candidates.Length==0){SetStatus(L.T("Сначала установите программы из раздела «Программы»."));return;}
            var w=new Sheet(this,L.T("Рекомендуемая автозагрузка"),L.T("Выберите, что запускать при входе в Windows. Уже включённые программы сохранятся. Другие записи останутся без изменений."),true);
            var choices=new Dictionary<StartupRow,CheckBox>();
            var selected=new HashSet<string>();
            foreach(var row in candidates){
                string id=row.TrayId??row.Family;
                bool can=row.Editable&&!row.On&&!row.Missing&&!row.NeedsAdmin&&!candidates.Any(x=>x.On&&id==(x.TrayId??x.Family))&&selected.Add(id);
                bool suggest=row.TrayId=="beam"||row.TrayId=="translate";
                var check=Choice(row.Name+(row.On?L.T("  ·  Уже включено"):!can?L.T("  ·  Настраивается отдельно"):""),row.On||can&&suggest);
                check.IsEnabled=can;check.ToolTip=row.DisplayPath??row.Path??row.Source??row.Name;
                check.Margin=V.M(10,10);w.Body.Children.Add(V.Rule());w.Body.Children.Add(check);
                if(can)choices.Add(row,check);
            }
            if(choices.Count==0){
                w.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;w.ShowDialog();return;
            }
            w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var apply=w.ActionButton(L.T("Включить выбранные"),true,true);V.Name(apply,"startup-accept-recommended",L.T("Включить выбранные программы при входе"));
            Action update=()=>apply.IsEnabled=choices.Values.Any(Marked);
            foreach(var check in choices.Values)V.OnCheck(check,update);update();
            if(w.ShowDialog()!=true)return;
            var add=choices.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            RunAction(L.T("Рекомендуемая автозагрузка"),async()=>{
                int done=0;var report=new List<string>();
                foreach(var row in add){
                    try{
                        string result=await Sta(()=>StartupList.Change(row,true));
                        var actual=await Sta(StartupList.ForDisplay);
                        if(!actual.Any(x=>x.On&&(row.TrayId!=null?row.TrayId==x.TrayId:row.Family!=null&&row.Family==x.Family)))
                            throw new IOException(L.T("Windows не подтвердила запуск."));
                        report.Add(result);done++;
                    }catch(Exception e){report.Add(row.Name+" · "+e.Message);}
                }
                startups=null;return new Outcome(String.Join("\r\n",report),L.T("Включено ")+done+L.T(" из ")+add.Length,done!=add.Length){Partial=done!=add.Length};
            });
        }
        bool preparingStartup;
        void DrawStartup(){
            Heading(L.T("Автозагрузка"),null);
            if(preparingStartup){body.Children.Add(V.Text(L.T("Проверяем ярлыки, реестр, приложения и задания…"),13,"Muted"));return;}
            if(startups==null){Loading(L.T("Проверяем ярлыки, реестр, приложения и задания…"),ct=>StartupList.ForDisplay(),v=>startups=v);return;}
            var bar=V.Grid(-1,0,0,0);bar.Margin=V.M(0,12);
            var field=new TextBox{Text=startupSearch,ToolTip=L.T("Поиск по названию, пути или источнику"),Padding=new Thickness(10,6,9,6)};
            var input=new Grid();input.Children.Add(field);var placeholder=OneLine(L.T("Найти программу"),13,"Muted");placeholder.Margin=new Thickness(11,0,4,0);placeholder.IsHitTestVisible=false;input.Children.Add(placeholder);
            V.Name(field,"startup-search",L.T("Поиск по автозагрузке"));V.At(bar,input);
            var add=V.Btn(L.T("+  Добавить"),()=>{
                var d=new OpenFileDialog{Title=L.T("Добавить в автозагрузку"),Filter=L.T("Ярлыки и приложения|*.lnk;*.exe"),Multiselect=true,DereferenceLinks=false};
                if(d.ShowDialog(this)==true)AddStartup(d.FileNames);
            },true);add.Margin=new Thickness(10,0,6,0);add.ToolTip=L.T("Выберите программу или перетащите EXE и ярлыки в список.");
            V.Name(add,"startup-add",L.T("Добавить в автозагрузку"));V.At(bar,add,1);
            Button more=null;
            more=V.IconButton("\uE712",L.T("Фильтр, профили, удаление и службы"),()=>StartupMenu(more));V.Name(more,"startup-more",L.T("Другие действия"));V.At(bar,more,3);
            var folder=V.IconButton("\uE8B7",L.T("Открыть папку автозагрузки"),()=>{
                try{Platform.Open("shell:startup");}catch(Exception ex){Error(L.T("Папка автозагрузки"),ex);}
            });
            V.Name(folder,"startup-folder",L.T("Открыть папку автозагрузки"));V.At(bar,folder,2);
            shelf.Children.Add(bar);
            var guidance=V.Grid(-1,0);guidance.Margin=V.M(1,13);
            var usage=V.Text(L.T("Перетащите ярлык или EXE сюда либо на «Автозагрузку» слева. Подтвердите запуск при входе в Windows."),13,"Muted");usage.Margin=new Thickness(0,0,14,0);
            V.At(guidance,usage);
            V.At(guidance,Preset("startup",L.T("Выбрать программы для входа в Windows. Изменения потребуют подтверждения."),LoginSuggestions),1);shelf.Children.Add(guidance);
            BackgroundSettings();
            var list=new StackPanel{Background=System.Windows.Media.Brushes.Transparent,MinHeight=240};
            var drop=new Border{Child=list,Background=System.Windows.Media.Brushes.Transparent};
            V.Name(drop,"startup-drop",L.T("Перетащите сюда ярлыки или EXE"));body.Children.Add(drop);
            string[] headings={L.T("Реестр"),L.T("Папка автозагрузки"),L.T("Планировщик"),L.T("Приложения Windows"),L.T("Другие программы"),L.T("Управляет Windows")};
            Action draw=()=>{
                list.Children.Clear();placeholder.Visibility=field.Text==""?Visibility.Visible:Visibility.Collapsed;
                startupSearch=field.Text;
                var visible=startups.Where(x=>!(x.Group=="StartupFolder"&&x.ShortcutArguments==TrayCommand&&String.Equals(x.Path,Platform.Exe,StringComparison.OrdinalIgnoreCase))&&(!onlyOn||x.On)&&(x.Name+" "+x.Source+" "+x.Path+" "+x.Entry).IndexOf(startupSearch.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
                if(onlyOn){
                    var reset=V.Flat(V.Text(L.T("Только включённые   ×"),13,"Accent"),()=>{onlyOn=false;Render();},L.T("Сбросить фильтр"));
                    reset.HorizontalAlignment=HorizontalAlignment.Left;reset.Padding=new Thickness(6,4,6,4);list.Children.Add(reset);
                }
                int index=0;
                foreach(var group in visible.GroupBy(StartupGroup).OrderBy(g=>g.Key)){
                    var head=V.Text(headings[group.Key],15,"Ink",true);head.Margin=V.M(2,8);list.Children.Add(head);
                    var items=new StackPanel();
                    foreach(var x in group.OrderBy(y=>y.Name,StringComparer.CurrentCultureIgnoreCase)){
                        if(items.Children.Count>0)items.Children.Add(V.Rule());
                        items.Children.Add(StartupLine(x,index++));
                    }
                    var card=V.Box(items);card.Margin=V.M(0,14);list.Children.Add(card);
                }
                if(visible.Length==0){var empty=V.Text(L.T("Нет подходящих записей."),14,"Muted");empty.Margin=new Thickness(15);list.Children.Add(empty);}
            };
            field.TextChanged+=(s,e)=>{draw();scroll.ScrollToTop();};draw();
        }
        Grid StartupLine(StartupRow item,int index){
            var row=V.Grid(42,-1,0,38);row.Margin=new Thickness(14,7,7,7);
            var app=TrayApp.All.FirstOrDefault(x=>x.Id==item.TrayId || x.Family!=null&&x.Family==item.Family || x.Name==item.Name);
            var image=item.PackageImage!=null?new Image{Source=item.PackageImage,Width=28,Height=28}:app==null?FileImage(item.Path,28,"apps"):AppIcon(new TrayInfo{App=app,Path=item.IconPath??item.Path},28);
            if(app!=null&&app.Id=="ear"&&Skin.Dark&&ShortcutArt.Current("ear",28)==null){
                var audio=V.IconTile("\uE767","#6CCBFD",28);audio.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,audio);
            }else{image.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,image);}
            string hint=item.DisplayPath??item.Path??(item.Group=="Package"?L.T("Запуск при входе в Windows"):item.Source);
            if(item.Missing)hint=L.T("Файл не найден · ")+hint;
            if(!item.Editable&&!item.Missing)hint=item.Reason+" "+(item.On?L.T("Запуск включён."):L.T("Запуск выключен."));
            var text=V.Stack(OneLine(item.Name,14,"Ink",true),OneLine(hint,12,item.Missing?"Alert":"Muted"));
            text.VerticalAlignment=VerticalAlignment.Center;text.Margin=new Thickness(0,0,10,0);
            bool task=item.Group=="Scheduler";
            bool file=!item.Missing&&File.Exists(item.DisplayPath??item.Path);
            Action locate=()=>{
                try{
                    if(file)Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(item.DisplayPath??item.Path));
                    else Operate(Item(task?"scheduler":"autorun"),null);
                }catch(Exception e){Error(item.Name,e);}
            };
            string action=file?L.T("Показать файл"):task?L.T("Открыть планировщик"):L.T("Открыть автозагрузку Windows");
            var details=V.Flat(text,locate,action+" · "+item.Name);
            details.ToolTip=item.Name+"\n"+item.Source+(item.Path==null?"":"\n"+item.Path)+"\n"+action;V.At(row,details,1);
            if(item.Editable){
                string label=(item.On?L.T("Выключить"):L.T("Включить"))+L.T(" автозапуск ")+item.Name;
                string tip=label+(item.NeedsAdmin&&!Platform.Admin?L.T(" · Windows может запросить права администратора"):"");
                var sw=Toggle("startup-change-"+index,label,tip,item.On,on=>RunAction(item.Name,async()=>{
                    string status;
                    try{status=await Sta(()=>StartupList.Change(item,on));}
                    catch{startups=null;throw;}
                    startups=null;startups=await Sta(StartupList.ForDisplay);
                    bool confirmed=startups.Any(x=>x.On==on&&(item.Group=="Known"?x.TrayId==item.TrayId:
                        x.Entry==item.Entry&&x.Group==item.Group&&x.Personal==item.Personal&&x.Family==item.Family));
                    if(!confirmed)throw new IOException(L.T("Windows не подтвердила новое состояние. Проверьте параметры автозагрузки."));
                    return new Outcome(status);
                }));
                sw.Margin=new Thickness(6,0,8,0);V.At(row,sw,2);
            }else if(!item.Missing){
                var open=V.IconButton("\uE8A7",task?L.T("Открыть планировщик"):L.T("Открыть автозагрузку Windows"),()=>Operate(Item(task?"scheduler":"autorun"),null));V.At(row,open,3);
            }
            if(item.Editable&&task)V.At(row,V.IconButton("\uE8A7",L.T("Управление заданием в планировщике"),()=>Operate(Item("scheduler"),null)),3);
            if(StartupList.CanRemove(item)){
                var button=V.IconButton("\uE711",L.T("Убрать из автозагрузки · ")+item.Name,()=>RemoveStartup(new[]{item}));
                V.Name(button,"startup-remove-"+index,L.T("Убрать из автозагрузки ")+item.Name);V.At(row,button,3);
            }
            return row;
        }
        void RemoveStartup(StartupRow[] items){
            var w=new Sheet(this,L.T("Убрать из автозагрузки?"),L.T("Сами приложения останутся на диске. Запись можно вернуть в меню «…» до закрытия Click’n’Win."),true);
            var checks=items.Select(x=>Choice(x.Name+"  ·  "+x.Source,items.Length==1)).ToArray();
            var all=Master("startup-all",on=>{foreach(var b in checks)b.IsChecked=on;});
            if(checks.Length>1){w.Body.Children.Add(all);w.Body.Children.Add(V.Rule());}
            w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var remove=w.ActionButton(L.T("Убрать"),true,true);
            Action update=()=>{SetMaster(all,checks);remove.IsEnabled=checks.Any(Marked);};
            foreach(var c in checks){w.Body.Children.Add(c);V.OnCheck(c,update);}
            update();
            if(w.ShowDialog()!=true)return;
            var selected=items.Where((x,i)=>Marked(checks[i])).ToArray();if(selected.Length==0)return;
            RunAction(L.T("Удаление из автозагрузки"),async()=>{
                try{
                    foreach(var x in selected)removedEntries.Push(new KeyValuePair<string,string>(await Sta(()=>StartupList.RemoveEntry(x)),x.Name));
                    return new Outcome(L.T("Удалено записей из автозагрузки — ")+selected.Length+".");
                }finally{startups=null;}
            });
        }
        void RestoreStartup(){
            if(removedEntries.Count==0)return;var entry=removedEntries.Peek();
            if(!Sheet.Confirm(this,L.T("Вернуть запись?"),entry.Value+L.T(" снова появится в списке автозагрузки."),L.T("Вернуть")))return;
            RunAction(L.T("Восстановление автозагрузки"),async()=>{
                string name=await Sta(()=>StartupList.RestoreEntry(entry.Key));removedEntries.Pop();startups=null;return new Outcome(L.T("Возвращено · ")+name);
            });
        }
        void StartupProfileDialog(bool import){
            RunAction(L.T("Профиль автозагрузки"),async()=>{
                if(!import){
                    var save=new SaveFileDialog{FileName="clicknwin-startup.xml",Filter=L.T("Профиль XML|*.xml")};
                    if(save.ShowDialog(this)!=true)return null;
                    string path=save.FileName;await Task.Run(()=>StartupList.ExportProfile(path,startups));
                    return new Outcome(L.T("Состояния личных записей сохранены."));
                }
                var file=new OpenFileDialog{Filter=L.T("Профиль XML|*.xml")};if(file.ShowDialog(this)!=true)return null;
                var profile=StartupList.ReadProfile(file.FileName);
                var diff=startups.Where(x=>StartupList.ProfileCandidate(x)&&profile.ContainsKey(StartupList.Key(x))&&x.On!=profile[StartupList.Key(x)]).ToArray();
                if(diff.Length==0)return new Outcome(L.T("Для найденных записей нет изменений."));
                var w=new Sheet(this,L.T("Применить профиль?"),L.T("Изменятся только найденные личные записи. Новые команды не создаются."),true);
                var checks=diff.Select(x=>Choice((x.On?L.T("Выключить · "):L.T("Включить · "))+x.Name,true)).ToArray();
                foreach(var c in checks)w.Body.Children.Add(c);w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;w.ActionButton(L.T("Применить"),true,true);
                if(w.ShowDialog()!=true)return null;
                try{int n=0;foreach(var row in diff.Where((x,i)=>Marked(checks[i]))){await Sta(()=>StartupList.Change(row,!row.On));n++;}
                    return new Outcome(L.T("Изменено записей — ")+n+".");}finally{startups=null;}
            });
        }
    }
}

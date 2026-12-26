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
        void EnableStartupDrop(FrameworkElement area){
            area.AllowDrop=true;
            area.DragOver+=(s,e)=>{e.Effects=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            area.Drop+=(s,e)=>{e.Handled=true;var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null&&!busy)AddStartup(files);};
        }
        void StartupMenu(Button owner){
            var menu=new System.Windows.Controls.ContextMenu{PlacementTarget=owner,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
                Style=(Style)FindResource("TrayPopup"),FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            Action<string,string,string,Action> add=(id,label,icon,action)=>{
                AddTrayItem(menu,label,icon,action);V.Name((MenuItem)menu.Items[menu.Items.Count-1],"startup-"+id,label);
            };
            add("enabled",onlyOn?"Показать все":"Только включённые","\uE71C",()=>{onlyOn=!onlyOn;Render();});
            add("export","Сохранить профиль…","\uE898",()=>StartupProfileDialog(false));
            add("import","Загрузить профиль…","\uE8B5",()=>StartupProfileDialog(true));
            var removable=startups.Where(StartupList.CanRemove).ToArray();
            var missing=removable.Where(x=>x.Missing).ToArray();
            if(missing.Length>0)add("missing","Убрать записи без файла…","\uE8E0",()=>RemoveStartup(missing));
            if(removable.Length>0)add("remove","Убрать несколько…","\uE74D",()=>RemoveStartup(removable));
            if(removedEntries.Count>0)add("undo","Вернуть удалённую запись","\uE7A7",RestoreStartup);
            add("system","Службы и задания Windows","\uE713",()=>RunAction("Системная автозагрузка",async()=>new Outcome(await Sta(StartupList.SystemList),"Сведения о службах и заданиях получены.",true,true)));
            add("windows","Автозагрузка Windows","\uE8A7",()=>Operate(Item("autorun"),null));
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
            return new[]{"beam","translate","everything","ear","quicklook","monitor","bin"}.Contains(item.TrayId)||
                TrayApp.All.Any(t=>t.Id!="ttb"&&t.Family!=null&&t.Family==item.Family);
        }
        void LoginSuggestions(){
            var candidates=startups.Where(SuggestedLogin).OrderByDescending(x=>x.TrayId=="beam"||x.TrayId=="translate").ToArray();
            if(candidates.Length==0){SetStatus("Сначала установите программы из раздела «Программы».");return;}
            var w=new Sheet(this,"Рекомендуемая автозагрузка","Выберите, что запускать при входе в Windows. Уже включённые программы сохранятся. Другие записи останутся без изменений.",true);
            var choices=new Dictionary<StartupRow,CheckBox>();
            var selected=new HashSet<string>();
            foreach(var row in candidates){
                string id=row.TrayId??row.Family;
                bool can=row.Editable&&!row.On&&!row.Missing&&!row.NeedsAdmin&&!candidates.Any(x=>x.On&&id==(x.TrayId??x.Family))&&selected.Add(id);
                bool suggest=row.TrayId=="beam"||row.TrayId=="translate"||row.TrayId=="everything";
                var check=Choice(row.Name+(row.On?"  ·  Уже включено":!can?"  ·  Настраивается отдельно":""),row.On||can&&suggest);
                check.IsEnabled=can;check.ToolTip=row.DisplayPath??row.Path??row.Source??row.Name;
                check.Margin=V.M(10,10);w.Body.Children.Add(V.Rule());w.Body.Children.Add(check);
                if(can)choices.Add(row,check);
            }
            if(choices.Count==0){
                w.ActionButton("Закрыть",false,false).IsCancel=true;w.ShowDialog();return;
            }
            w.ActionButton("Отмена",false,false).IsCancel=true;
            var apply=w.ActionButton("Включить выбранные",true,true);V.Name(apply,"startup-accept-recommended","Включить выбранные программы при входе");
            Action update=()=>apply.IsEnabled=choices.Values.Any(Marked);
            foreach(var check in choices.Values)V.OnCheck(check,update);update();
            if(w.ShowDialog()!=true)return;
            var add=choices.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            RunAction("Рекомендуемая автозагрузка",async()=>{
                int done=0;var report=new List<string>();
                foreach(var row in add){
                    try{
                        string result=await Sta(()=>StartupList.Change(row,true));
                        var actual=await Sta(StartupList.ForDisplay);
                        if(!actual.Any(x=>x.On&&(row.TrayId!=null?row.TrayId==x.TrayId:row.Family!=null&&row.Family==x.Family)))
                            throw new IOException("Windows не подтвердила запуск.");
                        report.Add(result);done++;
                    }catch(Exception e){report.Add(row.Name+" · "+e.Message);}
                }
                startups=null;return new Outcome(String.Join("\r\n",report),"Включено "+done+" из "+add.Length,done!=add.Length){Partial=done!=add.Length};
            });
        }
        void DrawStartup(){
            Heading("Автозагрузка",null);
            if(startups==null){Loading("Проверяем ярлыки, реестр, приложения и задания…",ct=>StartupList.ForDisplay(),v=>startups=v);return;}
            var bar=V.Grid(-1,0,0,0);bar.Margin=V.M(0,12);
            var field=new TextBox{Text=startupSearch,ToolTip="Поиск по названию, пути или источнику",Padding=new Thickness(10,6,9,6)};
            var input=new Grid();input.Children.Add(field);var placeholder=OneLine("Найти программу",13,"Muted");placeholder.Margin=new Thickness(11,0,4,0);placeholder.IsHitTestVisible=false;input.Children.Add(placeholder);
            V.Name(field,"startup-search","Поиск по автозагрузке");V.At(bar,input);
            var add=V.Btn("+  Добавить",()=>{
                var d=new OpenFileDialog{Title="Добавить в автозагрузку",Filter="Ярлыки и приложения|*.lnk;*.exe",Multiselect=true,DereferenceLinks=false};
                if(d.ShowDialog(this)==true)AddStartup(d.FileNames);
            },true);add.Margin=new Thickness(10,0,6,0);add.ToolTip="Выберите программу или перетащите EXE и ярлыки в список.";
            V.Name(add,"startup-add","Добавить в автозагрузку");V.At(bar,add,1);
            Button more=null;
            more=V.IconButton("\uE712","Фильтр, профили, удаление и службы",()=>StartupMenu(more));V.Name(more,"startup-more","Другие действия");V.At(bar,more,3);
            var folder=V.IconButton("\uE8B7","Открыть папку автозагрузки",()=>{
                try{Platform.Open("shell:startup");}catch(Exception ex){Error("Папка автозагрузки",ex);}
            });
            V.Name(folder,"startup-folder","Открыть папку автозагрузки");V.At(bar,folder,2);
            EnableStartupDrop(bar);shelf.Children.Add(bar);
            var guidance=V.Grid(-1,0);guidance.Margin=V.M(1,13);
            var usage=V.Text("Перетащите сюда ярлык или EXE. Переключатель задаёт запуск при входе в Windows. Уже запущенные приложения продолжат работать.",13,"Muted");usage.Margin=new Thickness(0,0,14,0);
            V.At(guidance,usage);
            V.At(guidance,Preset("startup","Выбрать программы для входа в Windows. Изменения потребуют подтверждения.",LoginSuggestions),1);shelf.Children.Add(guidance);
            var list=new StackPanel{Background=System.Windows.Media.Brushes.Transparent,MinHeight=240};
            var drop=new Border{Child=list,Background=System.Windows.Media.Brushes.Transparent};
            EnableStartupDrop(drop);V.Name(drop,"startup-drop","Перетащите сюда ярлыки или EXE");body.Children.Add(drop);
            string[] headings={"Реестр","Папка автозагрузки","Планировщик","Приложения Windows","Другие программы","Управляет Windows"};
            Action draw=()=>{
                list.Children.Clear();placeholder.Visibility=field.Text==""?Visibility.Visible:Visibility.Collapsed;
                startupSearch=field.Text;
                var visible=startups.Where(x=>(!onlyOn||x.On)&&(x.Name+" "+x.Source+" "+x.Path+" "+x.Entry).IndexOf(startupSearch.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
                if(onlyOn){
                    var reset=V.Flat(V.Text("Только включённые   ×",13,"Accent"),()=>{onlyOn=false;Render();},"Сбросить фильтр");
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
                if(visible.Length==0){var empty=V.Text("Нет подходящих записей.",14,"Muted");empty.Margin=new Thickness(15);list.Children.Add(empty);}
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
            string hint=item.DisplayPath??item.Path??(item.Group=="Package"?"Запуск при входе в Windows":item.Source);
            if(item.Missing)hint="Файл не найден · "+hint;
            if(!item.Editable&&!item.Missing)hint=item.Reason+" "+(item.On?"Запуск включён.":"Запуск выключен.");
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
            string action=file?"Показать файл":task?"Открыть планировщик":"Открыть автозагрузку Windows";
            var details=V.Flat(text,locate,action+" · "+item.Name);
            details.ToolTip=item.Name+"\n"+item.Source+(item.Path==null?"":"\n"+item.Path)+"\n"+action;V.At(row,details,1);
            if(item.Editable){
                string label=(item.On?"Выключить":"Включить")+" автозапуск "+item.Name;
                string tip=label+(item.NeedsAdmin&&!Platform.Admin?" · Windows может запросить права администратора":"");
                var sw=Toggle("startup-change-"+index,label,tip,item.On,on=>RunAction(item.Name,async()=>{
                    string status;
                    try{status=await Sta(()=>StartupList.Change(item,on));}
                    catch{startups=null;throw;}
                    startups=null;startups=await Sta(StartupList.ForDisplay);
                    bool confirmed=startups.Any(x=>x.On==on&&(item.Group=="Known"?x.TrayId==item.TrayId:
                        x.Entry==item.Entry&&x.Group==item.Group&&x.Personal==item.Personal&&x.Family==item.Family));
                    if(!confirmed)throw new IOException("Windows не подтвердила новое состояние. Проверьте параметры автозагрузки.");
                    return new Outcome(status);
                }));
                sw.Margin=new Thickness(6,0,8,0);V.At(row,sw,2);
            }else if(!item.Missing){
                var open=V.IconButton("\uE8A7",task?"Открыть планировщик":"Открыть автозагрузку Windows",()=>Operate(Item(task?"scheduler":"autorun"),null));V.At(row,open,3);
            }
            if(item.Editable&&task)V.At(row,V.IconButton("\uE8A7","Управление заданием в планировщике",()=>Operate(Item("scheduler"),null)),3);
            if(StartupList.CanRemove(item)){
                var button=V.IconButton("\uE711","Убрать из автозагрузки · "+item.Name,()=>RemoveStartup(new[]{item}));
                V.Name(button,"startup-remove-"+index,"Убрать из автозагрузки "+item.Name);V.At(row,button,3);
            }
            return row;
        }
        void AddStartup(string[] paths){
            RunAction("Добавление в автозагрузку",async()=>{
                var candidates=new List<StartupCandidate>();var issues=new List<string>();
                await Sta(()=>{
                    foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
                        try{
                            var app=StartupList.Candidate(path);
                            if(startups.Any(x=>x.Group!="Known"&&String.Equals(x.Path,app.Target,StringComparison.OrdinalIgnoreCase))||candidates.Any(x=>String.Equals(x.Target,app.Target,StringComparison.OrdinalIgnoreCase)))
                                issues.Add(app.FileName+" уже в списке.");
                            else candidates.Add(app);
                        }catch(Exception ex){issues.Add(Path.GetFileName(path)+" · "+ex.GetBaseException().Message);}
                    }
                    return true;
                });
                if(candidates.Count==0)throw new IOException(String.Join("\r\n",issues));
                var w=new Sheet(this,"Добавить в автозагрузку?","Проверьте путь и аргументы. При следующем входе Windows откроет выбранные программы. Исходные файлы останутся на месте.",true);
                var destinations=new WrapPanel{Margin=V.M(0,8)};
                string target="StartupFolder";
                string[] titles={"Папка автозагрузки","Реестр","Планировщик"};
                int index=0;
                foreach(string id in new[]{"StartupFolder","Run","Scheduler"}){
                    var key=id;string caption=titles[index++];
                    var choice=new RadioButton{Content=V.Text(caption,13),GroupName="source",IsChecked=key==target,Margin=new Thickness(0,6,16,6)};
                    choice.Checked+=(s,e)=>target=key;V.Name(choice,"startup-add-"+id,caption);destinations.Children.Add(choice);
                }
                w.Body.Children.Add(destinations);
                foreach(var item in candidates)InformationRow(w.Body,item.FileName,item.Target+" "+item.Arguments);
                if(issues.Count>0)w.Body.Children.Add(V.Text(String.Join("\r\n",issues),13,"Alert"));
                w.ActionButton("Отмена",false,false).IsCancel=true;w.ActionButton("Добавить",true,true);if(w.ShowDialog()!=true)return null;
                try{
                    int complete=0;
                    foreach(var item in candidates){try{issues.Add(await Sta(()=>StartupList.AddApp(item,target)));complete++;}catch(Exception e){issues.Add(item.FileName+" · "+e.Message);}}
                    onlyOn=false;startupSearch="";scroll.ScrollToTop();
                    return new Outcome(String.Join("\r\n",issues),"Добавлено "+complete+" из "+issues.Count,issues.Count>1||complete==0){Partial=complete<issues.Count};
                }finally{startups=null;}
            });
        }
        void RemoveStartup(StartupRow[] items){
            var w=new Sheet(this,"Убрать из автозагрузки?","Сами приложения останутся на диске. Запись можно вернуть в меню «…» до закрытия Click'n'Win.",true);
            var checks=items.Select(x=>Choice(x.Name+"  ·  "+x.Source,items.Length==1)).ToArray();
            var all=Master("startup-all",on=>{foreach(var b in checks)b.IsChecked=on;});
            if(checks.Length>1){w.Body.Children.Add(all);w.Body.Children.Add(V.Rule());}
            w.ActionButton("Отмена",false,false).IsCancel=true;
            var remove=w.ActionButton("Убрать",true,true);
            Action update=()=>{SetMaster(all,checks);remove.IsEnabled=checks.Any(Marked);};
            foreach(var c in checks){w.Body.Children.Add(c);V.OnCheck(c,update);}
            update();
            if(w.ShowDialog()!=true)return;
            var selected=items.Where((x,i)=>Marked(checks[i])).ToArray();if(selected.Length==0)return;
            RunAction("Удаление из автозагрузки",async()=>{
                try{
                    foreach(var x in selected)removedEntries.Push(new KeyValuePair<string,string>(await Sta(()=>StartupList.RemoveEntry(x)),x.Name));
                    return new Outcome("Удалено записей из автозагрузки — "+selected.Length+".");
                }finally{startups=null;}
            });
        }
        void RestoreStartup(){
            if(removedEntries.Count==0)return;var entry=removedEntries.Peek();
            if(!Sheet.Confirm(this,"Вернуть запись?",entry.Value+" снова появится в списке автозагрузки.","Вернуть"))return;
            RunAction("Восстановление автозагрузки",async()=>{
                string name=await Sta(()=>StartupList.RestoreEntry(entry.Key));removedEntries.Pop();startups=null;return new Outcome("Возвращено · "+name);
            });
        }
        void StartupProfileDialog(bool import){
            RunAction("Профиль автозагрузки",async()=>{
                if(!import){
                    var save=new SaveFileDialog{FileName="clicknwin-startup.xml",Filter="Профиль XML|*.xml"};
                    if(save.ShowDialog(this)!=true)return null;
                    string path=save.FileName;await Task.Run(()=>StartupList.ExportProfile(path,startups));
                    return new Outcome("Состояния личных записей сохранены.");
                }
                var file=new OpenFileDialog{Filter="Профиль XML|*.xml"};if(file.ShowDialog(this)!=true)return null;
                var profile=StartupList.ReadProfile(file.FileName);
                var diff=startups.Where(x=>StartupList.ProfileCandidate(x)&&profile.ContainsKey(StartupList.Key(x))&&x.On!=profile[StartupList.Key(x)]).ToArray();
                if(diff.Length==0)return new Outcome("Для найденных записей нет изменений.");
                var w=new Sheet(this,"Применить профиль?","Изменятся только найденные личные записи. Новые команды не создаются.",true);
                var checks=diff.Select(x=>Choice((x.On?"Выключить · ":"Включить · ")+x.Name,true)).ToArray();
                foreach(var c in checks)w.Body.Children.Add(c);w.ActionButton("Отмена",false,false).IsCancel=true;w.ActionButton("Применить",true,true);
                if(w.ShowDialog()!=true)return null;
                try{int n=0;foreach(var row in diff.Where((x,i)=>Marked(checks[i]))){await Sta(()=>StartupList.Change(row,!row.On));n++;}
                    return new Outcome("Изменено записей — "+n+".");}finally{startups=null;}
            });
        }
    }
}

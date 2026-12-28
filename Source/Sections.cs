using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        readonly HashSet<string> expanded=new HashSet<string>();
        readonly Dictionary<string,bool> pending=new Dictionary<string,bool>();
        static Feature Item(string id){return Catalog.All.Single(x=>x.Id==id);}
        void Fold(string id,string title,string hint,UIElement content){
            var area=V.Grid(0,-1,0);area.Margin=new Thickness(16,12,16,12);
            var label=V.Stack(V.Text(title,14,"Ink",true));
            if(!String.IsNullOrEmpty(hint)){var sub=V.Text(hint,12,"Muted");sub.Margin=V.M(3,0);label.Children.Add(sub);}
            label.Margin=new Thickness(0,0,12,0);V.At(area,label,1);
            var arrow=V.Icon("\uE70D",14);V.At(area,arrow,2);
            var part=V.Stack(V.Rule(),content);
            Action redraw=()=>{bool open=expanded.Contains(id);part.Visibility=open?Visibility.Visible:Visibility.Collapsed;arrow.Text=open?"\uE70E":"\uE70D";};
            var btn=V.Flat(area,()=>{if(!expanded.Add(id))expanded.Remove(id);redraw();},title);btn.ToolTip=L.T("Развернуть или свернуть · ")+title;
            V.Name(btn,"fold-"+id,title);redraw();
            var card=V.Box(V.Stack(btn,part));card.Margin=V.M(0,9);body.Children.Add(card);
        }
        void FoldActions(string id,string title,string hint,params string[] ids){
            var list=new StackPanel();
            foreach(var f in ids.Select(Item).Where(item=>item.Available)){
                if(list.Children.Count!=0)list.Children.Add(V.Rule());
                list.Children.Add(FeatureRow(f));
            }
            if(list.Children.Count!=0)Fold(id,title,hint,list);
        }
        static Button Preset(string id,string hint,Action apply){
            var b=V.Btn(L.T("Рекомендуемые"),apply);b.ToolTip=hint;
            b.Padding=new Thickness(10,5,10,5);b.Margin=new Thickness(0,0,6,0);
            V.Name(b,id+"-recommended",L.T("Рекомендуемые · ")+hint);return b;
        }
        static void FitTotal(Grid top,TextBlock text){
            text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;
            top.SizeChanged+=(s,e)=>text.Visibility=e.NewSize.Width<605?Visibility.Collapsed:Visibility.Visible;
        }
        static readonly string[] RecommendedOptions={"extensions","pc","quality","context-path","hide-tips","vc-install","net481","webview"};
        // These settings are staged both in search results and on their own pages.
        // Individual toggles, including the two icon controls, act immediately.
        static bool StagedSetting(Feature f){
            return f.Read!=null&&(f.Section=="appearance"||f.Section=="menu"||f.Section=="system")
                &&f.Id!="hide-arrows"&&f.Id!="icons-only";
        }
        string appearanceFilter="Значки";
        internal void PlayerSettings(){
            RestoreTray();ShowTaskbarSettings();
        }
        void ShowTaskbarSettings(){
            // The filter stores a stable catalog key. Only the displayed tab is translated.
            appearanceFilter="Панель задач";
            Go("appearance");
        }
        static string AppearanceTab(string group){
            return group.StartsWith("Панель")?"Панель задач":group=="Цвет и рабочий стол"?"Рабочий стол":"Проводник";
        }
        void AppearanceTabs(){
            var tabs=V.Grid(-1,-1,-1,-1,-1);
            string[] glyphs={"\uECA5","\uE8B7","\uE7F4","\uE770","\uE962"};
            int i=0;
            foreach(string label in new[]{"Значки","Проводник","Панель задач","Рабочий стол","Курсор"}){
                bool active=appearanceFilter==label;
                string caption=L.T(label);
                var art=V.Icon(glyphs[i],17,active?"Accent":"Muted");art.Margin=V.M(0,4);
                var text=V.Text(caption,13,active?"Accent":"Ink",true);
                text.TextWrapping=TextWrapping.NoWrap;text.FontFamily=FontFamily;
                // Reserve the width of the active label even for an inactive tab.
                // Switching tabs must not move its neighbours or split a translation.
                text.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
                tabs.ColumnDefinitions[i].Width=new GridLength(Math.Max(78,text.DesiredSize.Width+21),GridUnitType.Star);
                if(!active)text.FontWeight=FontWeights.Normal;
                var title=new Viewbox{Child=text,StretchDirection=StretchDirection.DownOnly};
                var content=V.Stack(art,title);content.VerticalAlignment=VerticalAlignment.Center;
                var btn=V.Flat(content,()=>{if(!active){appearanceFilter=label;Render();}},caption);
                if(active)btn.SetResourceReference(Control.BackgroundProperty,"Selected");
                btn.Padding=new Thickness(6,5,6,5);btn.MinHeight=50;
                btn.ToolTip=caption;V.Name(btn,"appearance-tab-"+i,caption);V.At(tabs,btn,i++);
            }
            var strip=V.Box(tabs,"Card",10,3);strip.Margin=V.M(0,13);shelf.Children.Add(strip);
        }
        bool SeeAppearance(string group){return page!="appearance"||appearanceFilter==AppearanceTab(group);}
        void SectionPage(Section sec){
            Heading(sec.Name,null);
            if(page=="drivers"){DriversPage();return;}
            var all=Catalog.All.Where(f=>f.Section==page&&f.Available).ToList();
            var skip=new[]{"startup-list","pc-summary","reserve-query","power-status","compact-query"};
            all.RemoveAll(x=>skip.Contains(x.Id));
            if(page=="appearance"){
                AppearanceTabs();
                if(appearanceFilter=="Значки"){IconsPage();return;}
                if(appearanceFilter=="Курсор"){CursorsPage();return;}
                if(appearanceFilter=="Рабочий стол")SelectionColorsSetting();
                if(SeeAppearance("Панель")){
                    TaskbarSetting();
                    FeatureGroup(L.S("Правый клик на панели задач","Right-click on the taskbar","任务栏右键菜单"),new[]{Item("endtask")});
                    all.RemoveAll(x=>x.Id=="endtask");
                    MusicSetting();ShortcutSettings();
                }
                all.RemoveAll(x=>!SeeAppearance(x.Group)||new[]{"blue","blue-view","folder","hide-arrows","icons-only"}.Contains(x.Id));
            }
            if(page=="tools"){
                FeatureGroup(L.S("Управление окнами","Window management","窗口管理"),new[]{Item("pin")});all.RemoveAll(x=>x.Id=="pin");
                var quickTools=new[]{Item("awake"),Item("batch-rename"),Item("clipboard-text"),Item("mouse")};
                QuickTools(quickTools);
                DrawDisks();all.RemoveAll(x=>x.Id=="check-disk"||quickTools.Contains(x));
            }
            var primary=page=="tools"?new[]{"security","restore-create","power-timer"}:
                page=="menu"?new[]{"classic-menu","context-manager"}:page=="system"?new[]{"power"}:new string[0];
            if(primary.Length>0){
                FeatureGroup(page=="tools"?L.T("Рекомендуемые действия"):page=="menu"?L.T("Редактор меню"):L.T("Электропитание"),primary.Select(Item));
                all.RemoveAll(x=>primary.Contains(x.Id));
            }
            bool install=page=="apps";
            var edits=all.Where(f=>!DirectInstall.Browser(f.Id)).Where(f=>install?(Packages.Online.ContainsKey(f.Id)||new[]{"vc-install","dx-install","net481","vc-legacy","vs-install","icaros"}.Contains(f.Id)):f.Read!=null).ToArray();
            if(edits.Length==1&&!StagedSetting(edits[0]))FeatureGroup(L.T("Параметр Windows"),edits);
            else if(edits.Length>0)SelectionPage(edits,install);
            all.RemoveAll(x=>edits.Contains(x)||DirectInstall.Browser(x.Id));
            foreach(var group in all.GroupBy(f=>f.Group)){
                if(!SeeAppearance(group.Key))continue;
                string label=group.Key;
                if(page=="appearance"&&label=="Проводник")label=L.T("Параметры Windows");
                if(page=="apps"&&group.Any(x=>x.Id=="inventory"))label=L.T("Установленные приложения и настройки Windows");
                if(page=="system"&&group.Any(x=>x.Id=="ultimate"))label=L.T("Гибернация, производительность и резерв");
                FeatureGroup(L.T(label),group);
            }
        }
        static bool WebViewInstalled(){
            string[] dirs={Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),PortableApps.Local};
            foreach(string root in dirs)try{
                string path=Path.Combine(root,@"Microsoft\EdgeWebView\Application");
                if(Directory.Exists(path)&&Directory.GetDirectories(path).Any(dir=>File.Exists(Path.Combine(dir,"msedgewebview2.exe"))))return true;
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return false;
        }
        static bool BulkSafe(Feature f,bool install){
            if(install)return f.Id!="vs-install"&&f.Id!="vc-legacy";
            return !f.Admin && f.Question==null && f.Id!="auto-end" && f.Id!="service-split";
        }
        void SelectionPage(Feature[] features,bool install,bool searching=false){
            var boxes=new Dictionary<Feature,CheckBox>();var was=new Dictionary<Feature,bool>();var notes=new Dictionary<Feature,TextBlock>();
            var top=V.Grid(0,0,-1,0,0);var total=V.Text("",12,"Muted");total.Margin=new Thickness(6,0,6,0);
            string verb=install?L.T("Установить"):L.T("Применить");
            var go=V.Btn(verb,()=>{},true);V.Name(go,"selection-apply",install?L.T("Установить отмеченные приложения"):L.T("Применить изменения"));
            bool batching=false;
            Action update=null;
            Action<Func<Feature,bool>,bool> mark=(include,on)=>{
                batching=true;
                try{foreach(var p in boxes)if(p.Value.IsEnabled&&include(p.Key))p.Value.IsChecked=on;}
                finally{batching=false;update();}
            };
            var master=Master("selection-all",on=>{
                mark(f=>BulkSafe(f,install),on);
            });
            master.ToolTip=install?L.T("Выбрать доступные компоненты. Visual Studio и старые пакеты Visual C++ отмечаются вручную."):L.T("Отметить или снять галочки в этом списке. Строки с пометкой «Вручную» сохранят свой выбор.");
            var reset=V.IconButton("\uE7A7",L.T("Отменить изменения в этом списке"),()=>{
                batching=true;
                try{foreach(var p in boxes)p.Value.IsChecked=was[p.Key];}
                finally{batching=false;update();}
            });
            V.Name(reset,"selection-reset",L.T("Отменить изменения"));reset.Margin=new Thickness(0,0,8,0);
            var suggested=features.Where(f=>RecommendedOptions.Contains(f.Id)&&BulkSafe(f,install)).ToArray();
            var recommended=Preset("selection",L.T("Добавить к выбору, сохранив остальные отметки.\n")+String.Join("\n",suggested.Select(f=>"• "+f.Title)),()=>{
                if(!suggested.Any(f=>boxes[f].IsEnabled&&!Marked(boxes[f]))){
                    SetStatus(install?L.T("Рекомендуемые компоненты уже выбраны или установлены."):L.T("Доступные рекомендации уже отмечены."));
                    return;
                }
                mark(f=>suggested.Contains(f),true);
            });
            if(suggested.Length==0)recommended.Visibility=Visibility.Collapsed;
            bool single=searching&&features.Length==1;
            if(!single){V.At(top,master);V.At(top,recommended,1);}
            V.At(top,total,2);V.At(top,reset,3);V.At(top,go,4);FitTotal(top,total);
            var selectionBar=Bar(top);
            if(page=="appearance"&&appearanceFilter=="Панель задач"&&!searching)body.Children.Add(selectionBar);
            else shelf.Children.Add(selectionBar);
            update=()=>{
                int count=0,enabling=0;
                foreach(var pair in boxes){
                    var f=pair.Key;bool after=Marked(pair.Value);
                    bool changed=pair.Value.IsEnabled&&was[f]!=after;
                    if(changed){pending[f.Id]=after;count++;if(after)enabling++;}else pending.Remove(f.Id);
                    notes[f].Text=changed?(install?L.T("Выбрано"):after?L.T("Включить"):L.T("Выключить")):
                        pair.Value.IsEnabled&&!BulkSafe(f,install)?L.T("Вручную"):"";
                    notes[f].SetResourceReference(TextBlock.ForegroundProperty,changed?"Accent":"Muted");
                    notes[f].Visibility=notes[f].Text.Length>0?Visibility.Visible:Visibility.Collapsed;
                }
                SetMaster(master,boxes.Where(p=>BulkSafe(p.Key,install)).Select(p=>p.Value));
                total.Text=count==0?(install?L.T("Выберите компоненты"):L.T("Включённые уже отмечены")):
                    install?L.T("Потребуется подтверждение"):enabling==0?L.T("Выключить ")+count:
                    enabling==count?L.T("Включить ")+count:L.T("Включить ")+enabling+L.T("  ·  Выключить ")+(count-enabling);
                go.Content=count==0?verb:verb+" ("+count+")";
                reset.IsEnabled=go.IsEnabled=count!=0;
                if(single)selectionBar.Visibility=count==0?Visibility.Collapsed:Visibility.Visible;
            };
            var grouped=features.GroupBy(f=>searching?Catalog.Sections.Single(s=>s.Id==f.Section).Name:f.Group).ToList();
            
            foreach(var group in grouped){
                var list=new StackPanel();
                foreach(var f in group){
                    bool before=false,installed=false;string error=null;
                    try{
                        if(!f.Available)error=L.T("Недоступно в этой версии Windows");
                        else if(!install)before=f.Read();
                        else if(f.Id=="webview"&&WebViewInstalled()||f.Id=="net481"&&Packages.NetReady()||
                            f.Id=="vc-install"&&Packages.VcVersion("x64")!=null&&Packages.VcVersion("x86")!=null)installed=true;
                    }catch(Exception e){error=e.GetBaseException().Message;}
                    var row=V.Grid(-1,0);
                    var labels=V.Stack(V.Text(f.Title,14,"Ink",true));labels.Margin=new Thickness(10,0,8,0);
                    var text=V.Text(error??(installed?L.T("Уже установлено  ·  ")+f.Detail:f.Detail),12,"Muted");text.Margin=V.M(3,0);
                    labels.Children.Add(text);V.At(row,labels);
                    var state=V.Text("",12,"Accent",true);notes.Add(f,state);V.At(row,state,1);
                    bool enabled=error==null&&!installed;
                    string tip=error??(f.Detail+(installed?"\n"+L.T("Уже установлено. Повторная установка не требуется."):
                        install&&Packages.Online.ContainsKey(f.Id)?"\nWinGet  ·  "+Packages.Online[f.Id]:""));
                    var box=new CheckBox{Content=row,Padding=new Thickness(16,10,16,10),IsChecked=enabled&&pending.ContainsKey(f.Id)?pending[f.Id]:installed||before,IsEnabled=enabled,
                        HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=tip};
                    ToolTipService.SetShowOnDisabled(box,true);
                    ToolTipService.SetInitialShowDelay(box,380);ToolTipService.SetShowDuration(box,18000);
                    ToolTipService.SetPlacement(box,System.Windows.Controls.Primitives.PlacementMode.Mouse);
                    V.Name(box,"act-"+f.Id,f.Title);V.OnCheck(box,()=>{if(!batching)update();});
                    boxes.Add(f,box);was.Add(f,installed||before);
                    if(list.Children.Count>0)list.Children.Add(V.Rule());list.Children.Add(box);
                }
                Subhead(L.T(group.Key));var b=V.Box(list);b.Margin=V.M(0,12);body.Children.Add(b);
            }
            update();
            go.Click+=(s,e)=>{
                var selected=features.Where(f=>pending.ContainsKey(f.Id)).Select(f=>new{Item=f,Value=pending[f.Id]}).ToList();
                if(selected.Count==0)return;
                var w=new Sheet(this,install?L.T("Установить выбранные программы?"):L.T("Применить изменения?"),install?L.T("Может потребоваться интернет и подтверждение Windows. Продолжая, вы принимаете условия выбранных издателей."):L.T("Будут изменены только перечисленные параметры."),true);
                foreach(var edit in selected){
                    var f=edit.Item;
                    InformationRow(w.Body,install?L.T("Установить"):edit.Value?L.T("Включить"):L.T("Выключить"),f.Title+
                        (f.Question!=null||!BulkSafe(f,install)?"\r\n"+(f.Question??f.Detail):""));
                }
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;w.ActionButton(install?L.T("Установить"):L.T("Применить"),true,true);
                if(w.ShowDialog()!=true)return;
                RunAction(install?L.T("Установка приложений"):L.T("Изменение настроек"),async()=>{
                    var log=new List<string>();int completed=0;
                    foreach(var edit in selected){
                        Feature f=edit.Item;
                        bool value=edit.Value;SetStatus(f.Title+"…","Accent");
                        try{
                            string outcome=await Task.Run(()=>{
                                if(install)return Packages.IsManaged(f.Id)?Worker.Elevated(f.Id):Packages.Winget(f.Id);
                                if(f.Read()!=value)f.Write(value);
                                if(f.Read()!=value)throw new IOException(L.T("Windows не подтвердила изменение."));
                                return value?L.T("Включено"):L.T("Выключено");
                            });
                            pending.Remove(f.Id);completed++;log.Add(f.Title+" — "+outcome);
                        }catch(Exception ex){
                            log.Add(f.Title+" — "+ex.GetBaseException().Message);
                            if(ex is OperationCanceledException||ex is System.ComponentModel.Win32Exception && ((System.ComponentModel.Win32Exception)ex).NativeErrorCode==1223)break;
                        }
                    }
                    string summary=L.T("Выполнено ")+completed+L.T(" из ")+selected.Count;
                    return new Outcome(summary+"\r\n"+String.Join("\r\n",log),summary,completed!=selected.Count||install){Partial=completed!=selected.Count};
                });
            };
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        CancellationTokenSource inspection,cleanup;
        string inspectionError,cleanResult;
        CacheSweep[] caches;
        readonly HashSet<string> checkedCaches=new HashSet<string>();
        readonly Dictionary<string,SweepResult> cleaned=new Dictionary<string,SweepResult>();
        void CancelInspection(){if(inspection!=null){inspection.Cancel();inspection=null;}}
        void ResetPage(){
            CancelInspection();inspectionError=null;availableUpdates=null;caches=null;installed=null;startups=null;driverEntries=null;pc=null;packageNames=null;
            cleaned.Clear();checkedCaches.Clear();cleanResult=null;
        }
        async void InspectPage<T>(Func<CancellationToken,T> request,Action<T> done){
            var ticket=new CancellationTokenSource();inspection=ticket;
            try{
                var result=await Sta(()=>request(ticket.Token));
                if(ticket.IsCancellationRequested)return;
                done(result);
            }catch(OperationCanceledException){return;}
            catch(Exception e){if(!ticket.IsCancellationRequested)inspectionError=e.GetBaseException().Message;}
            finally{
                if(inspection==ticket){
                    inspection=null;
                    ScheduleRender();
                }
                ticket.Dispose();
            }
        }
        void Loading<T>(string text,Func<CancellationToken,T> request,Action<T> done){
            var row=V.Grid(-1,0);row.Margin=new Thickness(16);
            V.At(row,V.Text(inspectionError??text,14,"Muted"));
            if(inspectionError==null){
                var bar=new ProgressBar{Width=85,Height=4,IsIndeterminate=true};bar.SetResourceReference(Control.ForegroundProperty,"Accent");V.At(row,bar,1);
                if(inspection==null)InspectPage(request,done);
            }else V.At(row,V.Btn(L.T("Повторить"),Reload),1);
            body.Children.Add(V.Box(row));
        }
        static bool Marked(CheckBox cb){return cb.IsChecked==true;}
        sealed class SelectionBox : CheckBox {
            readonly Action<bool> select;
            internal SelectionBox(Action<bool> select){this.select=select;}
            // Mouse, Space and UI Automation share OnToggle. A programmatic
            // IsChecked update from SetMaster must never reselect the list.
            protected override void OnToggle(){
                bool value=IsChecked!=true;
                IsChecked=value;
                select(value);
            }
        }
        static CheckBox Master(string id,Action<bool> select){
            var master=new SelectionBox(select){Content=V.Text(L.T("Выбрать всё"),14),IsChecked=false,VerticalContentAlignment=VerticalAlignment.Center,Style=(Style)Application.Current.FindResource(typeof(CheckBox))};master.Margin=new Thickness(0,0,9,0);
            V.Name(master,id,L.T("Выбрать всё"));return master;
        }
        static void SetMaster(CheckBox master,IEnumerable<CheckBox> entries){
            var items=entries.Where(x=>x.IsEnabled).ToArray();
            master.IsEnabled=items.Length>0;
            master.IsChecked=items.Length>0&&items.All(Marked)?true:items.Any(Marked)?(bool?)null:false;
        }
        static Border Bar(Grid row){
            row.Margin=new Thickness(13,10,12,10);
            var border=V.Box(row,"Card",10);border.Margin=V.M(0,12);return border;
        }
        void DrawClean(){
            Heading(L.T("Очистка"),null);
            if(caches==null){Loading(L.T("Ищем кэш и временные файлы…"),CacheSweep.Scan,v=>{
                caches=v;checkedCaches.RemoveWhere(id=>!v.Any(c=>c.Id==id && c.Available&&!c.Personal));
            });
                var note=V.Text(L.T("Пока идёт подсчёт, можно открыть системную очистку или посмотреть ОЗУ."),12,"Muted");note.Margin=V.M(10,9);body.Children.Add(note);
                SystemClean();MemoryButton();return;}
            var controls=new Dictionary<CacheSweep,CheckBox>();var labels=new Dictionary<CacheSweep,TextBlock>();
            var top=V.Grid(0,0,-1,0,0);var total=V.Text("",13,"Muted");total.Margin=new Thickness(6,0,6,0);
            var apply=V.Btn(L.T("Очистить"),()=>{},true);V.Name(apply,"cache-clean",L.T("Очистить выбранные категории"));
            Action update=null;
            bool batching=false;
            Action<Func<CacheSweep,bool>,bool> mark=(include,on)=>{
                batching=true;
                try{foreach(var pair in controls)if(pair.Value.IsEnabled&&include(pair.Key))pair.Value.IsChecked=on;}
                finally{batching=false;update();}
            };
            Func<CacheSweep,bool> suggested=c=>!c.Manual&&!c.Id.StartsWith("packages-")&&c.Id!="windows-cache"&&c.Id!="edge-cache";
            var clear=V.IconButton("\uE7A7",L.T("Снять все отметки, включая выбранные вручную"),()=>mark(c=>true,false));clear.Margin=new Thickness(0,0,8,0);
            V.Name(clear,"cache-reset",L.T("Снять все отметки"));
            var master=Master("cache-all",on=>{
                mark(c=>!c.Manual,on);
            });
            master.ToolTip=L.T("Отметить или снять выбор со всех доступных категорий кэша. Раздел «Вручную» сохраняет свой выбор.");
            if(caches.Any(c=>c.Available&&c.Manual)){master.Content=V.Text(L.T("Весь кэш"),14);V.Name(master,"cache-all",L.T("Весь кэш"));}
            var recommended=Preset("cache",L.T("Добавить к выбору доступный кэш без архивов, пакетов и обновлений. Ваши отметки сохранятся."),()=>{
                mark(suggested,true);
            });
            V.At(top,master);V.At(top,recommended,1);V.At(top,total,2);V.At(top,clear,3);V.At(top,apply,4);
            FitTotal(top,total);
            var normal=Bar(top);shelf.Children.Add(normal);
            var active=V.Grid(-1,0);var current=V.Text("",14,"Ink",true);V.At(active,current);
            var stop=V.Btn(L.T("Остановить"),()=>{if(cleanup!=null){cleanup.Cancel();current.Text=L.T("Завершаем текущую операцию…");}});V.At(active,stop,1);
            var running=Bar(active);running.Visibility=Visibility.Collapsed;shelf.Children.Add(running);
            if(cleanResult!=null){
                var summary=V.Text(cleanResult,13,"Ink",true);summary.Margin=V.M(0,10);body.Children.Add(summary);
            }
            update=()=>{
                var selected=controls.Where(x=>x.Value.IsEnabled&&Marked(x.Value)).Select(x=>x.Key).ToList();
                SetMaster(master,controls.Where(x=>!x.Key.Manual).Select(x=>x.Value));
                checkedCaches.Clear();foreach(var c in selected)checkedCaches.Add(c.Id);
                clear.IsEnabled=apply.IsEnabled=selected.Count>0;
                recommended.IsEnabled=controls.Any(x=>x.Value.IsEnabled&&suggested(x.Key)&&!Marked(x.Value));
                long bytes=controls.Where(x=>x.Value.IsEnabled&&x.Key.Id!="downloads").Sum(x=>x.Key.Size);
                total.Text=selected.Count==0?L.T("Доступно ")+Platform.Size(bytes):L.T("Выбрано ")+selected.Count;
                apply.Content=selected.Any(x=>x.Personal)?L.S("Проверить…","Review…","检查…"):selected.Count==0?L.T("Очистить"):L.T("Очистить · ")+Platform.Size(selected.Sum(x=>x.Size));
            };
            var notice=V.Text(caches.Any(c=>c.Available)?L.S("Кэш удаляется сразу. Загрузки и корзину выбирайте отдельно, с подтверждением.","Cache files are deleted immediately. Downloads and the Recycle Bin require separate selection and review.","缓存文件将直接删除。下载和回收站需单独选择并确认。"):L.T("Доступных файлов для удаления сейчас нет."),13,"Muted");
            notice.Margin=V.M(0,8);body.Children.Add(notice);
            var ordered=caches.GroupBy(c=>c.Personal?6:cleaned.ContainsKey(c.Id)&&cleaned[c.Id].Done?4:c.Busy?2:c.Locked.Count>0&&!c.Available?5:!c.Available?3:c.Manual?1:0).OrderBy(g=>g.Key==6?-1:g.Key==5?1:g.Key);
            foreach(var group in ordered){
                var pile=new StackPanel();
                foreach(var candidate in group){
                    var c=candidate;
                    SweepResult result;cleaned.TryGetValue(c.Id,out result);bool done=result!=null&&result.Done&&(!c.Personal||!c.Available);
                    string hint=result!=null?result.Summary+(c.Busy?L.T(" · закройте ")+c.ProcessHint:""):c.Busy?L.T("Закройте ")+c.ProcessHint+L.T(" и обновите список."):c.Skipped>0?c.Hint+L.T(" Недоступно ")+c.Skipped+".":c.Hint;
                    if(c.Personal&&!c.Available&&c.Skipped>0)hint=L.S("Не удалось проверить. Обновите список.","Could not check this location. Refresh the list.","无法检查此位置。请刷新列表。");
                    if(c.Personal&&c.Available&&result!=null)hint+=" · "+c.Hint;
                    if(c.Locked.Count>0)hint=(result!=null||c.Available?hint+"\n":"")+c.LockText;
                    var info=V.Text(hint,12,done?"Good":result!=null||c.Busy?"Alert":"Muted");info.Margin=V.M(3,0);
                    var title=V.Text(c.Name,14,"Ink",true);
                    var contents=V.Stack(title,info);contents.Margin=new Thickness(0,0,8,0);
                    var check=new CheckBox{IsChecked=c.Available&&!done&&checkedCaches.Contains(c.Id),
                        IsEnabled=c.Available&&!done,VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=hint};
                    V.Name(check,"cache-"+c.Id,c.Name);ToolTipService.SetShowOnDisabled(check,true);
                    V.OnCheck(check,()=>{if(!batching&&!busy)update();});
                    controls[c]=check;labels[c]=info;
                    var row=V.Grid(-1,45);
                    var caption=V.Grid(-1,0);V.At(caption,contents);
                    var size=V.Text(done?L.T("Готово"):group.Key==5?L.T("Занято"):c.Personal&&!c.Available&&c.Skipped>0?L.S("Недоступно","Unavailable","不可用"):!c.Available&&!c.Busy?L.T("Пусто"):Platform.Size(c.Size),14,done?"Good":c.Available?"Ink":"Muted",true);
                    size.VerticalAlignment=VerticalAlignment.Center;V.At(caption,size,1);
                    if((!c.Available&&!c.Personal)||done){
                        var readOnly=V.Grid(30,-1);readOnly.Margin=new Thickness(16,10,0,10);
                        var glyph=V.Icon(done?"\uE73E":group.Key==3?"\uE738":"\uE72E",16,done?"Good":"Muted");
                        glyph.HorizontalAlignment=HorizontalAlignment.Left;V.At(readOnly,glyph);V.At(readOnly,caption,1);V.At(row,readOnly);V.Name(readOnly,"cache-state-"+c.Id,c.Name+" · "+hint);
                    }else{check.Content=caption;check.Padding=new Thickness(16,10,0,10);V.At(row,check);}
                    var details=V.IconButton("\uE76C",L.T("Посмотреть файлы · ")+c.Name,()=>{if(c.Id=="recycle")Platform.Open("shell:RecycleBinFolder");else CacheDetails(this,c);});details.IsEnabled=c.Id=="recycle"||c.Locked.Count>0||c.Files.Count>0&&!done;
                    details.HorizontalAlignment=HorizontalAlignment.Center;details.Visibility=details.IsEnabled?Visibility.Visible:Visibility.Hidden;
                    V.Name(details,"cache-paths-"+c.Id,L.T("Файлы · ")+c.Name);V.At(row,details,1);
                    if(pile.Children.Count>0)pile.Children.Add(V.Rule());pile.Children.Add(row);
                }
                string titleGroup=new[]{L.T("Кэш и временные файлы"),L.T("Вручную"),L.T("Занято программами"),L.T("Нет доступных файлов"),L.T("Очищены доступные файлы"),L.T("Используется Windows и приложениями"),L.S("Личные файлы","Personal files","个人文件")}[group.Key];
                if(group.Key==6||group.Key==0||group.Key==1||group.Key==4||group.Key==5){
                    Subhead(titleGroup);var card=V.Box(pile);card.Margin=V.M(0,12);body.Children.Add(card);
                }else Fold("cache-"+group.Key,titleGroup,L.T("Категорий · ")+group.Count()+"   •   "+Platform.Size(group.Sum(c=>c.Size)),pile);
            }
            apply.Click+=async(s,e)=>{
                var selected=caches.Where(c=>Marked(controls[c])&&c.Available).OrderBy(c=>c.CleanOrder).ToArray();
                if(selected.Length==0||busy)return;
                var chosen=new HashSet<TempFile>();
                if(selected.Any(x=>x.Personal)&&!ReviewPersonal(selected,chosen))return;
                var owner=new System.Windows.Interop.WindowInteropHelper(this).Handle;
                var cancel=new CancellationTokenSource();cleanup=cancel;
                busy=true;EnableControls(false);shelf.IsEnabled=true;normal.Visibility=Visibility.Collapsed;running.Visibility=Visibility.Visible;
                var results=new List<SweepResult>();
                try{
                    int n=0;
                    foreach(var c in selected){
                        if(cancel.IsCancellationRequested)break;
                        n++;string title=n+L.T(" из ")+selected.Length+"  ·  "+c.Name;
                        current.Text=title;labels[c].Text=L.T("Очистка…");controls[c].BringIntoView();
                        SweepResult res;
                        try{
                            int countTotal=c.Id=="downloads"?chosen.Count:c.Files.Count;
                            Action<int> progress=count=>Dispatcher.BeginInvoke(new Action(()=>current.Text=title+"  ·  "+count+" / "+countTotal));
                            if(c.Personal)res=await Sta(()=>c.ExecutePersonal(owner,chosen,cancel.Token,progress));
                            else res=await Task.Run(()=>c.Execute(cancel.Token,progress));
                        }catch(OperationCanceledException){break;}
                        catch(Exception ex){res=new SweepResult{Name=c.Name,Reason=ex.GetBaseException().Message,Left=c.Files.Count};}
                        results.Add(res);cleaned[c.Id]=res;
                        if(res.Done||c.Personal){controls[c].IsChecked=false;checkedCaches.Remove(c.Id);}
                        labels[c].Text=res.Summary;labels[c].SetResourceReference(TextBlock.ForegroundProperty,res.Done?"Good":"Alert");
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                    }
                    cleanResult=(cancel.IsCancellationRequested?L.T("Остановлено. "):"")+L.T("Очищено ")+results.Count(x=>x.Done)+L.T(" из ")+selected.Length+L.T(" · удалено файлов ")+results.Sum(x=>x.Removed)+" · "+Platform.Size(results.Sum(x=>x.Bytes));
                    if(results.Any(x=>x.Moved>0))cleanResult+=L.S(" · в корзину "," · moved to bin "," · 移至回收站 ")+results.Sum(x=>x.Moved);
                    Record(L.T("Очистка"),results.Count(x=>x.Done)==selected.Length?L.T("Готово"):L.T("Частично"),cleanResult+"\r\n"+String.Join("\r\n",results.Select(r=>r.Message)));
                    SetStatus(cleanResult,results.Count(x=>x.Done)==selected.Length?"Good":"Alert");
                    current.Text=L.T("Проверяем остаток…");
                    caches=await Sta(()=>caches.Select(c=>c.Recheck()).ToArray());
                    foreach(var personal in caches.Where(c=>c.Personal))checkedCaches.Remove(personal.Id);
                    foreach(var c in caches){
                        SweepResult result;if(!cleaned.TryGetValue(c.Id,out result))continue;
                        if(!c.Personal&&result.Done&&c.Files.Count!=0){result.Fresh=true;checkedCaches.Remove(c.Id);}
                        if(!c.Available)checkedCaches.Remove(c.Id);
                    }
                }catch(Exception ex){Error(L.T("Очистка"),ex);caches=null;}
                finally{cleanup=null;cancel.Dispose();busy=false;EnableControls(true);Render();}
            };
            update();
            SystemClean();MemoryButton();
            FoldActions("c-system",L.T("Другие средства Windows"),L.T("Store, языки, автоматическая очистка и профили"),
                "disk-clean","refresh","store-cache","storage","region","clean-settings","clean-profile","storage-auto");
            FoldActions("c-more",L.T("Освободить больше места"),L.T("Дубликаты, сжатие папок и системных компонентов"),
                "files-dupes","files-pack","analyze","component-clean","compact-on","compact-off");
        }
        void MemoryButton(){
            var ram=V.Grid(43,-1,0);ram.Margin=new Thickness(13,11,14,11);V.At(ram,V.IconTile("\uE950","#70ABFF",34));
            V.At(ram,V.Stack(V.Text(L.T("Оперативная память"),14,"Ink",true),V.Text(L.T("Выберите приложения, которым можно временно сократить объём занятой ОЗУ."),12,"Muted")),1);
            V.At(ram,V.Icon("\uE76C",14),2);var memory=V.Flat(ram,MemoryDialog,L.T("Освободить оперативную память"));
            V.Name(memory,"clean-memory",L.T("Оперативная память"));var box=V.Box(memory);box.Margin=V.M(0,10);body.Children.Add(box);
        }
    }
}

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
        bool discoverCaches;
        TextBlock scanLabel;
        string scanCategory;
        void UpdateScanLabel(){
            if(scanLabel==null)return;
            string title=scanCategory??(discoverCaches?CacheSweep.SmartLabel:L.T("Ищем кэш и временные файлы…"));
            scanLabel.Text=title+(caches==null?"":"   ·   "+L.T("Категорий · ")+caches.Length);
        }
        CacheSweep[] ScanForPage(CancellationToken token,bool discover){
            var finished=new List<CacheSweep>();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            Func<bool> active=()=>!token.IsCancellationRequested&&inspection!=null&&inspection.Token==token&&page=="clean";
            Action<string> starting=name=>Dispatcher.BeginInvoke(new Action(()=>{
                if(!active())return;
                scanCategory=name;
                UpdateScanLabel();
            }),System.Windows.Threading.DispatcherPriority.Background);
            var standard=CacheSweep.ScanProgress(token,item=>{
                finished.Add(item);
                // Show the first result immediately, then batch updates so large
                // catalogs don't cause one full WPF layout per completed row.
                if(finished.Count>1&&clock.ElapsedMilliseconds<650)return;
                var snapshot=finished.OrderByDescending(c=>c.Size).ToArray();
                clock.Restart();
                Dispatcher.BeginInvoke(new Action(()=>{
                    if(!active())return;
                    caches=snapshot;
                    ScheduleRender();
                }),System.Windows.Threading.DispatcherPriority.Background);
            },starting);
            if(discover)starting(CacheSweep.SmartLabel);
            return discover?CacheSweep.WithDiscovery(standard,token):standard;
        }
        void DiscoverySwitch(){
            var box=new CheckBox{IsChecked=discoverCaches,VerticalContentAlignment=VerticalAlignment.Center,
                Content=V.Text(CacheSweep.SmartLabel,14,"Ink",true),ToolTip=CacheSweep.SmartHint};
            V.Name(box,"cache-discovery",CacheSweep.SmartLabel);
            var active=caches.Where(c=>c.Discovered&&c.Available).ToArray();
            string hint=CacheSweep.SmartHint;
            if(discoverCaches)hint=active.Length==0?
                L.S("Дополнительного кэша старше 7 дней не найдено.","No additional cache older than 7 days was found.","没有找到超过 7 天的额外缓存。"):
                L.S("Выберите приложения в разделе «Дополнительный кэш».","Select apps under Additional cache.","请在“额外缓存”下选择应用。")+" · "+Platform.Size(active.Sum(c=>c.Size));
            var note=V.Text(hint,12,"Muted");note.Margin=new Thickness(30,3,6,0);
            var panel=V.Stack(box,note);panel.Margin=new Thickness(1,3,1,7);body.Children.Add(panel);
            V.OnCheck(box,()=>{
                if(busy||inspection!=null)return;
                discoverCaches=Marked(box);
                checkedCaches.RemoveWhere(CacheSweep.IsDiscovery);
                inspectionError=null;
                if(discoverCaches){
                    // Reuse the checked snapshot instead of rescanning every known
                    // browser, installer and personal location for this opt-in.
                    var snapshot=caches;
                    InspectPage(token=>CacheSweep.WithDiscovery(snapshot,token),found=>caches=found);
                }else caches=caches.Where(c=>!c.Discovered).ToArray();
                ScheduleRender();
            });
        }
        const string CleanSelection="clean-selection.txt";
        static bool CachePreference(string id){
            return !CacheSweep.IsDiscovery(id)&&!String.Equals(id,NvidiaCleanup.Id,StringComparison.OrdinalIgnoreCase)&&!String.Equals(id,"downloads",StringComparison.OrdinalIgnoreCase)&&!String.Equals(id,"recycle",StringComparison.OrdinalIgnoreCase);
        }
        readonly HashSet<string> checkedCaches=new HashSet<string>(Choices.Load(CleanSelection).Where(CachePreference),StringComparer.OrdinalIgnoreCase);
        void ClearPersonalSelection(){checkedCaches.Remove("downloads");checkedCaches.Remove("recycle");checkedCaches.Remove(NvidiaCleanup.Id);checkedCaches.RemoveWhere(CacheSweep.IsDiscovery);}
        void SaveCleanSelection(){
            try{Choices.Save(CleanSelection,new HashSet<string>(checkedCaches.Where(CachePreference),StringComparer.OrdinalIgnoreCase));}catch(Exception e){SetStatus(e.Message,"Alert");}
        }
        readonly Dictionary<string,SweepResult> cleaned=new Dictionary<string,SweepResult>();
        void CancelInspection(){
            scanLabel=null;scanCategory=null;
            if(inspection!=null){inspection.Cancel();inspection=null;}
        }
        void ResetPage(){
            CancelInspection();inspectionError=null;availableUpdates=null;caches=null;installed=null;startups=null;driverEntries=null;pc=null;packageNames=null;
            discoverCaches=false;ClearPersonalSelection();cleaned.Clear();cleanResult=null;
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
                    inspection=null;scanLabel=null;scanCategory=null;
                    ScheduleRender();
                }
                ticket.Dispose();
            }
        }
        void Loading<T>(string text,Func<CancellationToken,T> request,Action<T> done){
            var row=V.Grid(-1,0);row.Margin=new Thickness(16);
            var pending=V.Grid(inspectionError==null?74:0,-1);
            if(inspectionError==null)V.At(pending,page=="clean"?ActivityArt.Create(true):page=="drivers"?ActivityArt.Search():page=="tray"?ActivityArt.Updates():ActivityArt.Create(false));
            var label=V.Text(inspectionError??text,14,"Muted");
            if(page=="clean"&&inspectionError==null){scanLabel=label;UpdateScanLabel();}
            V.At(pending,label,1);V.At(row,pending);
            if(inspectionError==null){
                var bar=V.Meter();bar.Width=85;bar.Margin=new Thickness(8,0,14,0);V.At(row,bar,1);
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
        internal static string CleanupSummary(IList<SweepResult> results,int selected,bool stopped){
            var lines=new List<string>();
            if(stopped)lines.Add(L.T("Остановлено. ").Trim());
            int removed=results.Sum(x=>x.Removed);
            if(removed>0)lines.Add(L.T("Удалено ")+removed+" · "+Platform.Size(results.Sum(x=>x.Bytes)));
            var downloads=results.FirstOrDefault(x=>x.Downloads);
            if(downloads!=null)lines.Add(L.S("Загрузки в корзине","Downloads moved to bin","移入回收站的下载文件")+" · "+downloads.Moved);
            int locked=results.Sum(x=>x.Locked+x.Excluded);
            if(locked>0)lines.Add(L.S("Заняты программами","Files in use","使用中的文件")+" · "+locked);
            int skipped=results.Sum(x=>Math.Max(0,x.Left-x.Locked-x.Denied)+x.Denied+x.Unseen);
            if(skipped>0)lines.Add(L.S("Пропущено файлов","Skipped files","已跳过文件")+" · "+skipped);
            if(results.Any(x=>x.Fresh))lines.Add(L.S("Кэш создан заново","Cache recreated","缓存已重新生成"));
            int failed=results.Count(x=>x.Reason!=null)+Math.Max(0,selected-results.Count);
            if(failed>0)lines.Add(L.S("Не обработано категорий","Categories not processed","未处理的类别")+" · "+failed);
            return lines.Count>0?String.Join("   •   ",lines):L.S("Нечего удалять","Nothing to delete","没有要删除的文件");
        }
        void DrawClean(){
            Heading(L.T("Очистка"),null);
            bool discover=discoverCaches;
            if(caches==null||inspectionError!=null){
                Loading(L.T("Ищем кэш и временные файлы…"),token=>ScanForPage(token,discover),v=>caches=v);
                var note=V.Text(L.T("Пока идёт подсчёт, можно открыть системную очистку или посмотреть ОЗУ."),12,"Muted");note.Margin=V.M(10,9);body.Children.Add(note);
                SystemClean();MemoryButton();return;}
            bool scanning=inspection!=null;
            var snapshot=caches;
            var controls=new Dictionary<CacheSweep,CheckBox>();var labels=new Dictionary<CacheSweep,TextBlock>();
            var top=V.Grid(0,0,-1,0,0);var total=V.Text("",13,"Muted");total.Margin=new Thickness(6,0,6,0);
            var apply=V.Btn(L.T("Очистить"),()=>{},true);V.Name(apply,"cache-clean",L.T("Очистить выбранные категории"));
            Action update=null;
            bool batching=false;
            Action<Func<CacheSweep,bool>,bool> mark=(include,on)=>{
                batching=true;
                try{foreach(var pair in controls)if(pair.Value.IsEnabled&&include(pair.Key))pair.Value.IsChecked=on;}
                finally{
                    batching=false;
                    foreach(var pair in controls)if(include(pair.Key)){
                        if(!on)checkedCaches.Remove(pair.Key.Id);
                        else if(pair.Value.IsEnabled)checkedCaches.Add(pair.Key.Id);
                    }
                    SaveCleanSelection();update();
                }
            };
            Func<CacheSweep,bool> suggested=c=>!c.Manual&&!c.Id.StartsWith("packages-")&&c.Id!="windows-cache"&&c.Id!="edge-cache";
            var clear=V.IconButton("\uE7A7",L.T("Снять все отметки, включая выбранные вручную"),()=>mark(c=>true,false));clear.Margin=new Thickness(0,0,8,0);
            V.Name(clear,"cache-reset",L.T("Снять все отметки"));
            var master=Master("cache-all",on=>{
                mark(c=>!c.Manual,on);
            });
            master.ToolTip=L.T("Отметить или снять выбор со всех доступных категорий кэша. Раздел «Вручную» сохраняет свой выбор.");
            if(caches.Any(c=>c.Available&&c.Manual)){master.Content=V.Text(L.S("Основной кэш","Main cache","主要缓存"),14);V.Name(master,"cache-all",L.S("Основной кэш","Main cache","主要缓存"));}
            var recommended=Preset("cache",L.T("Добавить к выбору доступный кэш без архивов, пакетов и обновлений. Ваши отметки сохранятся."),()=>{
                mark(suggested,true);
            });
            V.At(top,master);V.At(top,recommended,1);V.At(top,total,2);V.At(top,clear,3);V.At(top,apply,4);
            FitTotal(top,total);
            var compactTotal=V.Text("",13,"Ink",true);compactTotal.Margin=V.M(0,5);
            compactTotal.Visibility=Visibility.Collapsed;
            top.SizeChanged+=(s,e)=>compactTotal.Visibility=total.Visibility==Visibility.Collapsed?Visibility.Visible:Visibility.Collapsed;
            body.Children.Add(compactTotal);
            var normal=Bar(top);shelf.Children.Add(normal);
            var active=V.Grid(76,-1,0);V.At(active,ActivityArt.Create(true));var current=V.Text("",14,"Ink",true);V.At(active,current,1);
            var stop=V.Btn(L.T("Остановить"),()=>{if(cleanup!=null){cleanup.Cancel();current.Text=L.T("Завершаем текущую операцию…");}});V.At(active,stop,2);
            var running=Bar(active);running.Visibility=Visibility.Collapsed;shelf.Children.Add(running);
            if(cleanResult!=null){
                var summary=V.Text(cleanResult,13,"Ink",true);summary.TextWrapping=TextWrapping.Wrap;summary.Margin=V.M(0,10);body.Children.Add(summary);
            }
            update=()=>{
                var selected=controls.Where(x=>x.Value.IsEnabled&&Marked(x.Value)).Select(x=>x.Key).ToList();
                SetMaster(master,controls.Where(x=>!x.Key.Manual).Select(x=>x.Value));
                clear.IsEnabled=checkedCaches.Count>0;apply.IsEnabled=!scanning&&selected.Count>0;
                if(scanning)master.IsEnabled=false;
                recommended.IsEnabled=!scanning&&controls.Any(x=>x.Value.IsEnabled&&suggested(x.Key)&&!Marked(x.Value));
                long bytes=controls.Where(x=>x.Value.IsEnabled&&!x.Key.Personal).Sum(x=>x.Key.Size);
                total.Text=selected.Count==0?L.T("Доступно ")+Platform.Size(bytes):L.T("Выбрано ")+selected.Count;
                compactTotal.Text=total.Text;
                apply.Content=selected.Count==1&&selected[0].Id=="downloads"?L.S("Выбрать файлы…","Select files…","选择文件…"):selected.Count==1&&selected[0].Id=="recycle"?L.S("Очистить корзину","Empty bin","清空回收站"):selected.Any(x=>x.Personal||x.Nvidia!=null)?L.T("Очистить")+"…":selected.Count==0?L.T("Очистить"):L.T("Очистить · ")+Platform.Size(selected.Sum(x=>x.Size));
            };
            if(scanning){
                scanLabel=V.Text("",13,"Muted");UpdateScanLabel();
                var progress=V.Stack(scanLabel,V.Meter(3));
                progress.Margin=V.M(0,8);body.Children.Add(progress);
            }
            var notice=V.Text(scanning?L.T("Можно отмечать готовые категории. Очистка станет доступна после проверки."):caches.Any(c=>c.Available)?L.S("Кэш удаляется сразу. Загрузки и корзину выбирайте отдельно, с подтверждением.","Cache files are deleted immediately. Downloads and the Recycle Bin require separate selection and review.","缓存文件将直接删除。下载和回收站需单独选择并确认。"):L.T("Доступных файлов для удаления сейчас нет."),13,"Muted");
            notice.Margin=V.M(0,8);body.Children.Add(notice);
            long locked=caches.Where(c=>!c.Personal).Sum(c=>c.LockedSize);
            long activeBytes=caches.Where(c=>c.Busy).Sum(c=>c.Size);
            long recent=caches.Sum(c=>c.TooRecent);
            if(locked>0||recent>0||activeBytes>0){
                string reason=L.S("Вне очистки","Excluded","本次不清理")+
                    (activeBytes>0?L.S("  ·  открытые программы ","  ·  running apps ","  ·  程序运行中 ")+Platform.Size(activeBytes):"")+
                    (locked>0?L.S("  ·  занято ","  ·  in use ","  ·  占用 ")+Platform.Size(locked):"")+
                    (recent>0?L.S("  ·  слишком новые файлы ","  ·  recent files ","  ·  新文件 ")+Platform.Size(recent):"");
                var explanation=V.Text(reason,12,"Muted");explanation.Margin=V.M(0,8);body.Children.Add(explanation);
            }
            if(!scanning)DiscoverySwitch();
            var ordered=caches.GroupBy(c=>c.Discovered?7:c.Personal?6:c.DriverWaiting?5:cleaned.ContainsKey(c.Id)&&cleaned[c.Id].Done?4:c.Busy&&c.Size>0?2:c.Locked.Count>0&&!c.Available?5:!c.Available?3:c.Manual?1:0).OrderBy(g=>g.Key==7?-2:g.Key==6?-1:g.Key==5?1:g.Key);
            foreach(var group in ordered){
                var pile=new StackPanel();
                foreach(var candidate in group){
                    var c=candidate;
                    SweepResult result=null;if(!c.DriverWaiting)cleaned.TryGetValue(c.Id,out result);bool done=result!=null&&result.Done&&!c.Available;
                    string hint=result!=null?result.Summary+(c.Busy&&c.Size>0?L.T(" · закройте ")+c.ProcessHint:""):c.Busy&&c.Size>0?L.T("Закройте ")+c.ProcessHint+L.T(" и обновите список."):c.Skipped>0?c.Hint+L.T(" Недоступно ")+c.Skipped+".":c.Hint;
                    if(c.TooRecent>0)hint+=L.S(" · новее срока "," · newer than cutoff "," · 近期文件 ")+Platform.Size(c.TooRecent);
                    if(c.Personal&&!c.Available&&c.Skipped>0)hint=L.S("Не удалось проверить. Обновите список.","Could not check this location. Refresh the list.","无法检查此位置。请刷新列表。");
                    if(c.Personal&&c.Available&&result!=null)hint+=" · "+c.Hint;
                    if(c.Locked.Count>0)hint=(result!=null||c.Available?hint+"\n":"")+c.LockText;
                    var info=V.Text(hint,12,done?"Good":result!=null||c.Busy?"Alert":"Muted");info.Margin=V.M(3,0);
                    var title=V.Text(c.Name,14,"Ink",true);
                    var contents=V.Stack(title,info);contents.Margin=new Thickness(0,0,8,0);
                    var check=new CheckBox{IsChecked=c.Available&&!done&&checkedCaches.Contains(c.Id),
                        IsEnabled=c.Available&&!done,VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=hint};
                    V.Name(check,"cache-"+c.Id,c.Name);ToolTipService.SetShowOnDisabled(check,true);
                    V.OnCheck(check,()=>{if(!batching&&!busy){if(Marked(check))checkedCaches.Add(c.Id);else checkedCaches.Remove(c.Id);SaveCleanSelection();update();}});
                    controls[c]=check;labels[c]=info;
                    var row=V.Grid(-1,45);
                    var caption=V.Grid(-1,0);V.At(caption,contents);
                    var size=V.Text(done?L.T("Готово"):group.Key==5?L.T("Занято"):!c.Available&&c.Skipped>0&&c.Size==0?L.S("Недоступно","Unavailable","不可用"):!c.Available&&c.Size==0?(c.TooRecent>0?L.S("Слишком рано","Too recent","文件较新"):L.T("Пусто")):Platform.Size(c.Size),14,done?"Good":c.Available?"Ink":"Muted",true);
                    size.VerticalAlignment=VerticalAlignment.Center;V.At(caption,size,1);
                    if((!c.Available&&!c.Personal)||done){
                        var readOnly=V.Grid(30,-1);readOnly.Margin=new Thickness(16,10,0,10);
                        var glyph=V.Icon(done?"\uE73E":group.Key==3?"\uE738":"\uE72E",16,done?"Good":"Muted");
                        glyph.HorizontalAlignment=HorizontalAlignment.Left;V.At(readOnly,glyph);V.At(readOnly,caption,1);V.At(row,readOnly);V.Name(readOnly,"cache-state-"+c.Id,c.Name+" · "+hint);
                    }else{check.Content=caption;check.Padding=new Thickness(16,10,0,10);V.At(row,check);}
                    var details=V.IconButton("\uE8FD",L.T("Посмотреть файлы · ")+c.Name,()=>{if(c.Id=="recycle")Platform.Open("shell:RecycleBinFolder");else CacheDetails(this,c);});details.IsEnabled=c.Id=="recycle"||c.Locked.Count>0||c.Files.Count>0&&!done;
                    details.HorizontalAlignment=HorizontalAlignment.Center;details.Visibility=details.IsEnabled?Visibility.Visible:Visibility.Hidden;
                    V.Name(details,"cache-paths-"+c.Id,L.T("Файлы · ")+c.Name);V.At(row,details,1);
                    if(pile.Children.Count>0)pile.Children.Add(V.Rule());pile.Children.Add(row);
                }
                string titleGroup=new[]{L.T("Кэш и временные файлы"),L.T("Вручную"),L.T("Занято программами"),L.T("Нет доступных файлов"),L.T("Очищены доступные файлы"),L.T("Используется Windows и приложениями"),L.S("Личные файлы","Personal files","个人文件"),L.S("Дополнительный кэш","Additional cache","额外缓存")}[group.Key];
                if(group.Key==7||group.Key==6||group.Key==0||group.Key==1||group.Key==4||group.Key==5){
                    Subhead(titleGroup);var card=V.Box(pile);card.Margin=V.M(0,12);body.Children.Add(card);
                }else Fold("cache-"+group.Key,titleGroup,L.T("Категорий · ")+group.Count()+"   •   "+Platform.Size(group.Sum(c=>c.Size)),pile);
            }
            apply.Click+=async(s,e)=>{
                if(scanning||inspection!=null||caches!=snapshot||busy)return;
                var selected=caches.Where(c=>Marked(controls[c])&&c.Available).OrderBy(c=>c.CleanOrder).ToArray();
                if(selected.Length==0||busy)return;
                var chosen=new HashSet<TempFile>();
                var driver=selected.FirstOrDefault(x=>x.Nvidia!=null);
                if(driver!=null&&!ReviewNvidia(driver))return;
                if(selected.Any(x=>x.Personal)&&!ReviewPersonal(selected,chosen))return;
                if(chosen.Count==0)selected=selected.Where(x=>x.Id!="downloads").ToArray();
                if(selected.Length==0)return;
                ClearPersonalSelection();
                SaveCleanSelection();
                cleaned.Clear();
                var owner=new System.Windows.Interop.WindowInteropHelper(this).Handle;
                var cancel=new CancellationTokenSource();cleanup=cancel;
                busy=true;EnableControls(false);shelf.IsEnabled=true;normal.Visibility=Visibility.Collapsed;running.Visibility=Visibility.Visible;
                var results=new List<SweepResult>();
                try{
                    int n=0;
                    foreach(var c in selected){
                        if(cancel.IsCancellationRequested)break;
                        n++;string title=n+L.T(" из ")+selected.Length+"  ·  "+c.Name;
                        if(c.Nvidia!=null)title=L.S("Сверяем файлы с установщиком NVIDIA","Comparing files with the NVIDIA installer","正在与 NVIDIA 安装程序核对文件");
                        current.Text=title;labels[c].Text=c.Nvidia!=null?title:L.T("Очистка…");controls[c].BringIntoView();
                        SweepResult res;
                        try{
                            int countTotal=c.Id=="downloads"?chosen.Count:c.Files.Count;
                            Action<int> progress=count=>Dispatcher.BeginInvoke(new Action(()=>current.Text=title+"  ·  "+count+" / "+countTotal));
                            if(c.Personal)res=await Sta(()=>c.ExecutePersonal(owner,chosen,cancel.Token,progress));
                            else res=await Task.Run(()=>c.Execute(cancel.Token,progress));
                        }catch(OperationCanceledException){break;}
                        catch(Exception ex){res=new SweepResult{Name=c.Name,Reason=ex.GetBaseException().Message,Left=c.Files.Count};}
                        results.Add(res);cleaned[c.Id]=res;
                        if(res.Done||c.Personal||c.Nvidia!=null){controls[c].IsChecked=false;}
                        labels[c].Text=res.Done?L.T("Проверяем остаток…"):res.Summary;
                        labels[c].SetResourceReference(TextBlock.ForegroundProperty,res.Done?"Muted":"Alert");
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                    }
                    current.Text=L.T("Проверяем остаток…");stop.IsEnabled=false;
                    caches=await Sta(()=>{
                        var refreshed=CacheSweep.Refresh(snapshot);
                        return discover?CacheSweep.WithDiscovery(refreshed,CancellationToken.None):refreshed;
                    });
                    foreach(var c in caches){
                        SweepResult result;
                        if(cleaned.TryGetValue(c.Id,out result))result.Verify(c);
                    }
                    bool allDone=!cancel.IsCancellationRequested&&results.Count==selected.Length&&results.All(x=>x.Done);
                    cleanResult=CleanupSummary(results,selected.Length,cancel.IsCancellationRequested);
                    Record(L.T("Очистка"),allDone?L.T("Готово"):L.T("Частично"),cleanResult+"\r\n"+String.Join("\r\n",results.Select(r=>r.Message)));
                    SetStatus(cleanResult,allDone?"Good":"Alert");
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

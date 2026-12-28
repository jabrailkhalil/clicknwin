using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Clicknwin {
    internal partial class Shell {
        class Outcome {
            public string Detail,Short;public bool Show,Search,Partial;
            public Action Present;
            public Outcome(string detail,string brief=null,bool show=false,bool search=false){Detail=detail;Short=brief;Show=show;Search=search;}
        }
        // Shell COM and native choosers need an STA. Maintenance never blocks the dispatcher.
        static Task<T> Sta<T>(Func<T> fn){
            var t=new TaskCompletionSource<T>();
            var thread=new Thread(()=>{try{t.SetResult(fn());}catch(Exception e){t.SetException(e);}}){IsBackground=true};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();return t.Task;
        }
        void EnableControls(bool enable){
            releaseBar.IsEnabled=removalHost.IsEnabled=purchaseBar.IsEnabled=guideButton.IsEnabled=shelf.IsEnabled=body.IsEnabled=navigation.IsEnabled=themeButton.IsEnabled=search.IsEnabled=enable;refreshButton.IsEnabled=languageButton.IsEnabled=enable;
            progress.Visibility=enable?Visibility.Collapsed:Visibility.Visible;
        }
        async void RunAction(string name,Func<Task<Outcome>> work){
            if(busy)return;busy=true;ResetStoreProof();EnableControls(false);SetStatus(L.T("Выполняется: ")+name+"…","Accent");
            try{
                var result=await work();if(result==null)throw new OperationCanceledException();
                string summary=result.Short??result.Detail;
                Record(name,result.Partial?L.T("Частично"):L.T("Готово"),result.Detail);SetStatus(summary,result.Partial?"Alert":"Good");
                if(result.Present!=null)result.Present();
                else if(result.Show)Sheet.Report(this,name,result.Detail,result.Search);
            }catch(OperationCanceledException){SetStatus(L.T("Действие отменено."));}
            catch(Win32Exception ex){if(ex.NativeErrorCode==1223)SetStatus(L.T("Запрос прав отменён."));else Error(name,ex);}
            catch(Exception ex){Error(name,ex);}
            finally{busy=false;EnableControls(true);InvalidatePrograms();Render(true);}
        }
        void Operate(Feature f,bool? toggle){
            if(busy)return;
            if(!f.Available){SetStatus(L.T("Недоступно в этой версии Windows"));return;}
            if(f.Id=="clip-history"){ClipboardHistory();return;}
            if(f.Id=="clipboard-text"){TextDialog();return;}
            if(f.Id=="mouse"){PointerDialog();return;}
            if(f.Id=="awake"){AwakeDialog();return;}
            if(f.Id=="batch-rename"){RenameDialog();return;}
            if(f.Id=="context-manager"){
                if(PortableApps.Manager()!=null){
                    try{if(!PortableApps.OpenManager())SetStatus(L.T("Редактор уже открыт. Для смены языка закройте его и откройте снова."));}
                    catch(Win32Exception e){if(e.NativeErrorCode==1223)SetStatus(L.T("Запуск отменён."));else Error(f.Title,e);}
                    catch(Exception e){Error(f.Title,e);}return;
                }
                if(!Sheet.Confirm(this,f.Title,f.Question,L.T("Установить")))return;
                RunAction(f.Title,async()=>{
                    string path=await Task.Run(()=>{
                        var installed=PortableApps.InstallManager();
                        ManagerLanguage.Prepare(installed);
                        return installed;
                    });
                    return new Outcome(L.T("Файл проверен · ")+path,L.T("Установлено. Нажмите «Открыть» рядом с Context Menu Manager."));
                });return;
            }
            if(f.Id=="drivers-list"){DriversDialog();return;}
            if(f.Id=="restore-create"){CheckpointDialog();return;}
            if(f.Id=="pc-summary"){Go("device");return;}
            if(f.Id=="startup-list"){Go("startup");return;}
            if(f.Id=="ram-clean"){MemoryDialog();return;}
            if(f.Id=="native-clean"){ChooseSystemClean();return;}
            if(f.Id=="disk-space"){Go("space");return;}
            if(f.Id=="cache-sweep"){Go("clean");return;}
            if(f.Id=="compact-query"||f.Id=="power-status"||f.Id=="reserve-query"){Go("device");return;}
            if(f.Id=="packaged-apps"){Go("packages");return;}
            if(f.Id=="startup-save"||f.Id=="startup-load"){StartupSettings(f);return;}
            if(f.Id=="open-with"||f.Id=="vc-visibility"){VisibilityPage(f);return;}
            if(f.Id=="power-timer"){TimerPage(f);return;}
            if(MaintenanceIds.Contains(f.Id)){Maintenance(f);return;}
            if(FileOp(f.Id)){FileOperation(f.Id.Substring(6));return;}
            if(f.Id=="check-disk"){Go("tools");return;}
            if(f.Id=="blue"){Go("icons");return;}
            if(f.Id=="folder"){SelectedFolder(null);return;}
            if(f.Id=="blue-view"){CheckFolder();return;}
            if(f.Id=="power"){ChoosePower();return;}
            if(f.Id=="temp"||f.Id=="edge-cache"||f.Id=="windows-cache"){TempCleanup(f);return;}
            if(f.Id=="dns-set"){DnsSettings();return;}
            if(f.Id=="driver-remove"){RemoveDriver();return;}
            if(f.Id=="remove-app"){RemoveApp();return;}
            if(f.Id=="hide-arrows"&&toggle.HasValue){ArrowPreview(toggle.Value,false);return;}
            if(f.Question!=null && toggle!=false && !Sheet.Confirm(this,f.Title,f.Question,f.Button??L.T("Применить"))){if(toggle.HasValue)Render(true);return;}
            RunAction(f.Title,async()=>{
                if(f.IsLink){
                    Platform.Open(f.Target,f.Args);
                    return new Outcome(f.Target+(f.Args==null?"":" "+f.Args),L.T("Открыто: ")+f.Title+".");
                }
                if(f.Read!=null){
                    bool desired=toggle.Value;await Task.Run(()=>f.Write(desired));
                    if(f.Read()!=desired)throw new IOException(L.T("Windows вернула прежнее значение."));
                    pending.Remove(f.Id);
                    return new Outcome(L.T("Настройка «")+f.Title+"» "+(desired?L.T("включена."):L.T("выключена.")));
                }
                if(f.Id=="pin"){
                    PinWindows.Enable(new WindowInteropHelper(this).Handle,toggle.Value);
                    return new Outcome(PinWindows.Enabled?L.T("Ctrl + Пробел зарегистрировано. Выберите окно и нажмите сочетание."):L.T("Сочетание Ctrl + Пробел освобождено."));
                }
                if(f.Id=="refresh")return new Outcome(await Sta(ExplorerRefresh.Rebuild));
                if(f.Id=="locks"){
                    string path=FileChoice(L.T("Выберите занятый файл"),L.T("Все файлы|*.*"));if(path==null)return null;
                    string r=await Task.Run(()=>LockOwners.Find(path));return new Outcome(path+"\r\n\r\n"+r,L.T("Проверка файла завершена."),true);
                }
                if(f.Id=="inventory"){
                    string r=await Task.Run(()=>InstalledApps.List());return new Outcome(r,L.T("Список программ получен."),true,true);
                }
                if(f.Id=="wallpaper"){
                    string p=FileChoice(L.T("Выберите обои"),L.T("Изображения|*.jpg;*.jpeg;*.png;*.bmp"));if(p==null)return null;
                    if(!Platform.SystemParametersInfo(20,0,p,3))throw new Win32Exception();
                    return new Outcome(L.T("Windows приняла обои: ")+p);
                }
                if(f.Id=="store-cache"){
                    string r=await Task.Run(()=>{
                        using(var p=Process.Start(new ProcessStartInfo(Platform.SystemExe("wsreset.exe")){UseShellExecute=false,CreateNoWindow=true})){
                            p.WaitForExit();if(p.ExitCode!=0)throw new IOException(L.T("WSReset вернул код ")+p.ExitCode+".");return L.T("WSReset завершился с кодом 0.");
                        }});
                    return new Outcome(r);
                }
                if(f.Id=="store-restore"){
                    string msg=await Task.Run(()=>{
                        const string store="Microsoft.WindowsStore_8wekyb3d8bbwe";
                        if(TrayApp.Registered(store))return L.T("Microsoft Store уже установлен.");
                        using(var ws=Process.Start(new ProcessStartInfo(Platform.SystemExe("wsreset.exe"),"-i"){UseShellExecute=false,CreateNoWindow=true})){
                            for(int i=0;i<120;i++){
                                if(TrayApp.Registered(store))return L.T("Установка Microsoft Store подтверждена.");
                                if(ws.HasExited && ws.ExitCode!=0)throw new IOException(L.T("WSReset вернул код ")+ws.ExitCode+".");
                                Thread.Sleep(1000);
                            }
                        }
                        throw new IOException(L.T("Windows за две минуты не подтвердила установку магазина."));
                    });return new Outcome(msg);
                }
                if(Packages.IsManaged(f.Id)){
                    if(f.Id=="net481" && Packages.NetReady())return new Outcome(L.T(".NET Framework 4.8.1 или новее уже установлен."));
                    if(f.Id=="vc-install" && Packages.VcVersion("x64")!=null && Packages.VcVersion("x86")!=null){
                        string versions=L.T("Уже установлены Visual C++ v14: x86 ")+Packages.VcVersion("x86")+", x64 "+Packages.VcVersion("x64")+".";
                        return new Outcome(versions);
                    }
                    string r=await Task.Run(()=>Worker.Elevated(f.Id));return new Outcome(r,r.Replace("\r\n","   ·   "));
                }
                if(Packages.Online.ContainsKey(f.Id)||f.Id=="vc-legacy"){
                    string r=await Task.Run(()=>Packages.Winget(f.Id));return new Outcome(r,L.T("Установка проверена: ")+f.Title+".");
                }
                if(Worker.IsCommand(f.Id)){
                    string r=await Task.Run(()=>f.Admin?Worker.Elevated(f.Id):Worker.Run(f.Id));
                    return new Outcome(r,L.T("Получен результат: ")+f.Title+".",true,true);
                }
                throw new InvalidOperationException(L.T("Для этого действия нет обработчика."));
            });
        }
        string FileChoice(string title,string filter){
            var dialog=new OpenFileDialog{Title=title,Filter=filter,CheckFileExists=true,Multiselect=false};
            return dialog.ShowDialog(this)==true?dialog.FileName:null;
        }
        static CheckBox Choice(string title,bool value){
            var c=new CheckBox{Content=V.Text(title,14),IsChecked=value,Margin=V.M(5,5),VerticalContentAlignment=VerticalAlignment.Center};
            c.SetResourceReference(Control.ForegroundProperty,"Ink");return c;
        }
        void ChangeTheme(bool undo,string tone,bool system,bool restart,FolderTarget[] targets){
            if(busy||(!system&&targets.Length==0))return;
            string title=undo?L.T("Вернуть прежние значки"):L.T("Новый цвет · ")+IconPalette.Label(tone);
            bool classic=system&&FolderIcons.Classic;
            string detail=classic?L.T("Windows 10 использует отдельные файлы ICO. Для обычных папок нужны права администратора. Системные файлы Windows останутся без изменений."):
                system?L.T("Для обычных папок и Проводника изменится графика системного ресурса imageres.dll.mun. Нужны права администратора. Обновление Windows может вернуть исходные значки."):L.T("Изменятся только выбранные личные папки.");
            var ask=new Sheet(this,title,detail);
            if(classic){
                InformationRow(ask.Body,L.T("Для всех"),L.T("Обычные папки"));
                InformationRow(ask.Body,L.T("Текущий пользователь"),L.T("Ярлыки Проводника и ZIP-архивы"));
            }else if(system)InformationRow(ask.Body,L.T("Для всех"),L.T("Папки, архивы, системные каталоги и ярлыки Проводника"));
            if(targets.Length>0)InformationRow(ask.Body,L.T("Личные папки"),String.Join(", ",targets.Select(t=>t.Name)));
            if(restart)InformationRow(ask.Body,L.T("Перезапуск"),L.T("Панель задач ненадолго исчезнет. Завершите копирование файлов. Раскладка вкладок может измениться."));
            else if(classic)InformationRow(ask.Body,L.T("Проводник"),L.T("Если остались прежние значки, выйдите из учётной записи и войдите снова."));
            else if(system)InformationRow(ask.Body,L.T("Эскизы"),L.T("Обновим открытые папки без перезапуска Проводника."));
            ask.ActionButton(L.T("Отмена"),false,false).IsCancel=true;ask.ActionButton(undo?L.T("Восстановить"):L.T("Применить"),true,true);
            if(ask.ShowDialog()!=true)return;
            restartIcons=false;
            RunAction(title,async()=>{
                var ok=new List<string>();var fail=new List<string>();
                if(system){
                    ok.Add(await Task.Run(()=>Worker.Elevated(undo?"icons-undo":"icons-tone-"+tone)));
                    try{ok.Add(await Sta(()=>ExplorerIcons.Change(undo,tone)));}catch(Exception e){fail.Add(e.Message);}
                    if(!classic&&BluePreviews.HasSaved){
                        try{ok.Add(await Sta(BluePreviews.Undo));}catch(Exception e){fail.Add(e.Message);}
                    }
                }
                if(targets.Length>0){
                    try{string r=await Task.Run(()=>FolderIcons.PersonalOnly(undo,tone,targets.Select(t=>t.Id).ToArray()));ok.Add(L.T("Личные папки: ")+(r==""?L.T("изменений не требовалось"):r));}
                    catch(Exception e){fail.Add(L.T("Личные папки: ")+e.Message);}
                }
                if(system){
                    string actual=await Task.Run(()=>FolderIcons.SystemTone());
                    if(undo?actual!=null:actual!=tone)fail.Add(L.T("Проверка системного набора не пройдена."));
                    try{ok.Add(restart && fail.Count==0?await Sta(ExplorerRefresh.Rebuild):classic?await Sta(ExplorerRefresh.RefreshOpenWindows):await Task.Run(()=>FolderThumbnails.Refresh()));}
                    catch(Exception e){
                        if(fail.Count>0)throw new IOException(String.Join("\r\n",fail.Concat(ok).Concat(new[]{e.Message})));
                        ok.Add(L.T("Настройки значков сохранены. ")+e.Message);
                        return new Outcome(String.Join("\r\n",ok),L.T("Значки сохранены. Обновление Проводника выполнено не полностью."),true){Partial=true};
                    }
                }
                if(fail.Count>0)throw new IOException(String.Join("\r\n",fail.Concat(ok)));
                string result=undo?L.T("Прежние значки восстановлены."):L.T("Цвет значков · ")+IconPalette.Label(tone);
                return new Outcome(String.Join("\r\n",ok),result);
            });
        }
        void CheckFolder(){
            try{
                string p=Pick.Folder(L.T("Проверить крупный значок папки"),new WindowInteropHelper(this).Handle);
                if(p==null)return;
                RunAction(L.T("Проверка значка"),async()=>{
                    var picture=await Sta(()=>ShellPreview.ReadFresh(p));
                    string detected=IconPalette.Tones.FirstOrDefault(t=>IconPalette.MatchesTone(picture,t));
                    var w=new Sheet(this,L.T("Значок из Проводника"),p);
                    w.Body.Children.Add(new Image{Source=picture,Width=196,Height=196,Stretch=System.Windows.Media.Stretch.Uniform});
                    string message=(detected!=null?L.T("Цвет значка · ")+IconPalette.Label(detected):L.T("У папки свой значок или цвет Windows."))+"  "+(ExplorerOptions.IconsOnly()?L.T("Эскизы файлов выключены."):L.T("Эскизы файлов разрешены."));
                    w.Body.Children.Add(V.Text(message,14,"Muted"));w.ActionButton(L.T("Закрыть"),true,true);w.ShowDialog();
                    return new Outcome(p+"\r\n"+message,L.T("Проверка значка завершена."));
                });
            }catch(Exception e){Error(L.T("Значок папки"),e);}
        }
        void SelectedFolder(string path,string mark=""){
            if(busy)return;
            try{
                if(path==null)path=Pick.Folder(L.T("Выберите папку для оформления"),new WindowInteropHelper(this).Handle);
                if(path==null)return;
                if(!Directory.Exists(path))throw new DirectoryNotFoundException(path);
                var choice=new FolderChoice{Tone=selectedTone,Mark=mark};
                if(FolderChooser(path,choice).ShowDialog()!=true)return;
                RunAction(L.T("Значок отдельной папки"),async()=>{
                    await Task.Run(()=>FolderIcons.SelectMark(path,choice.Undo,choice.Tone,choice.Mark));
                    return new Outcome(L.T("Значок ")+(choice.Undo?L.T("восстановлен"):L.T("изменён"))+". "+path);
                });
            }catch(Exception e){Error(L.T("Значок папки"),e);}
        }
        void ChoosePower(){
            try{
                var plans=PowerPlan.All();var win=new Sheet(this,L.T("Схема электропитания"),L.T("Схемы, зарегистрированные на этом компьютере."));
                PowerPlan selected=null;
                foreach(var plan in plans){var radio=new RadioButton{Content=V.Text(plan.Name+(plan.Active?L.T("  ·  активна"):""),14),Margin=V.M(5,5),GroupName="power"};
                    radio.Checked+=(s,e)=>selected=plan;win.Body.Children.Add(radio);radio.IsChecked=plan.Active;}
                win.ActionButton(L.T("Отмена"),false,false).IsCancel=true;win.ActionButton(L.T("Применить"),true,true);
                if(win.ShowDialog()!=true||selected==null)return;
                RunAction(L.T("Схема электропитания"),async()=>{await Task.Run(()=>selected.Activate());return new Outcome(L.T("Активная схема: ")+selected.Name);});
            }catch(Exception e){Error(L.T("Схема электропитания"),e);}
        }
        void TempCleanup(Feature f){
            RunAction(f.Title,async()=>{
                bool cache=f.Id!="temp";string root=cache?TempScan.CacheRoot(f.Id):TempScan.Root;
                var result=await Task.Run(()=>TempScan.Inspect(root,cache));
                string summary=L.T("Найдено файлов: ")+result.Files.Count+L.T(". Размер: ")+Platform.Size(result.Bytes)+L.T(" · недоступно ")+result.Skipped+L.T(" · занято ")+result.Locked.Count+".";
                if(result.Files.Count==0)return new Outcome(summary,null,true);
                var w=new Sheet(this,f.Title,summary+L.T(" Будут удалены перечисленные файлы старше семи дней."),true);
                var list=new TextBox{IsReadOnly=true,Text=String.Join("\r\n",result.Files.Select(item=>item.Path+"  ·  "+Platform.Size(item.Length))),TextWrapping=TextWrapping.Wrap,Height=245,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10),VerticalContentAlignment=VerticalAlignment.Top};
                w.Body.Children.Add(list);w.ActionButton(L.T("Закрыть"),false,false).IsDefault=true;w.ActionButton(L.T("Удалить ")+Platform.Size(result.Bytes),true,true);
                if(w.ShowDialog()!=true)return new Outcome(summary,L.T("Сканирование завершено. Файлы сохранены."));
                string r=await Task.Run(()=>cache?Worker.Elevated(f.Id+"-"+result.Digest()):result.Clean(root));return new Outcome(r,null,true);
            });
        }
        void RemoveDriver(){
            RunAction(L.T("Удаление пакета драйвера"),async()=>{
                string info=await Task.Run(()=>Worker.Run("drivers-list"));var groups=System.Text.RegularExpressions.Regex.Split(info.Trim(),@"(?:\r?\n)[ \t]*(?:\r?\n)+");
                var items=groups.Select(g=>new{Text=g,Match=System.Text.RegularExpressions.Regex.Match(g,@"\boem\d+\.inf\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)}).Where(g=>g.Match.Success).ToList();
                if(items.Count==0)return new Outcome(info,L.T("Пакеты OEM не найдены."),true,true);
                var win=new Sheet(this,L.T("Удаление пакета драйвера"),L.T("Выберите пакет из хранилища. PnPUtil проверит, используется ли он. Принудительное удаление отключено."),true);
                var list=new ListBox{Height=158,DisplayMemberPath="Value",ItemsSource=items.Select(g=>new KeyValuePair<string,string>(g.Match.Value,g.Match.Value+"    "+g.Text.Split('\n').Skip(1).FirstOrDefault())).ToList()};
                list.SetResourceReference(Control.BackgroundProperty,"Card");list.SetResourceReference(Control.ForegroundProperty,"Ink");
                var detail=V.Text("",12,"Muted");detail.Margin=V.M(7,0);win.Body.Children.Add(list);win.Body.Children.Add(detail);
                win.ActionButton(L.T("Отмена"),false,false).IsCancel=true;var next=win.ActionButton(L.T("Выбрать"),true,true);next.IsEnabled=false;
                list.SelectionChanged+=(s,e)=>{next.IsEnabled=list.SelectedIndex>=0;if(next.IsEnabled)detail.Text=items[list.SelectedIndex].Text;};
                if(win.ShowDialog()!=true||list.SelectedIndex<0)return null;
                string id=items[list.SelectedIndex].Match.Value.ToLowerInvariant();
                if(!Sheet.Confirm(this,L.T("Удалить ")+id+"?",items[list.SelectedIndex].Text,L.T("Удалить пакет")))return null;
                string result=await Task.Run(()=>Worker.Elevated("remove-"+id));return new Outcome(result,L.T("PnPUtil завершил операцию."),true);
            });
        }
        void RemoveApp(){
            RunAction(L.T("Управление приложениями"),async()=>{
                var apps=await Task.Run(()=>Packages.ManagedApps());
                var win=new Sheet(this,L.T("Удаление приложения"),L.T("Поиск по идентификатору зарегистрированного пакета WinGet."),true);
                var filter=new TextBox{Padding=new Thickness(9,6,9,6),Margin=V.M(0,8)};
                var list=new ListBox{Height=240,ItemsSource=apps};
                list.SetResourceReference(Control.BackgroundProperty,"Card");list.SetResourceReference(Control.ForegroundProperty,"Ink");
                filter.TextChanged+=(s,e)=>list.ItemsSource=apps.Where(p=>p.IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                win.Body.Children.Add(filter);win.Body.Children.Add(list);
                win.ActionButton(L.T("Отмена"),false,false).IsCancel=true;var next=win.ActionButton(L.T("Выбрать"),true,true);next.IsEnabled=false;
                list.SelectionChanged+=(s,e)=>next.IsEnabled=list.SelectedItem!=null;
                if(win.ShowDialog()!=true||list.SelectedItem==null)return null;string id=(string)list.SelectedItem;
                if(!Sheet.Confirm(this,L.T("Удалить приложение?"),id+L.T(" будет удалено через WinGet. Настройки приложения могут быть потеряны."),L.T("Удалить")))return null;
                var before=await Task.Run(()=>UninstallCatalog.Desktop(CancellationToken.None));
                var text=await Task.Run(()=>Packages.Uninstall(id));
                installed=null;
                var after=await Task.Run(()=>UninstallCatalog.Desktop(CancellationToken.None));
                var removed=before.Apps.Where(a=>!after.Apps.Any(p=>p.Key==a.Key)).ToList();
                if(!before.Partial&&!after.Partial&&removed.Count==1&&!UninstallCatalog.Present(removed[0])&&
                   String.Equals(removed[0].Id,id,StringComparison.OrdinalIgnoreCase)){
                    var outcome=await AfterRemoval(removed[0]);
                    Record(RemovalTitle+" · "+removed[0].Name,L.T("Готово"),outcome.Detail);
                    return outcome;
                }
                var details=String.Join("\r\n\r\n",await Task.Run(()=>removed.Take(5).Select(a=>a.Name+"\r\n"+
                    RemovalReview.Inspect(a.Name,a.Vendor,new List<RemovalTrace>())).ToArray()));
                return new Outcome(text+"\r\n"+L.S("Нет однозначной связи с записью WinGet. Ключи оставлены.",
                    "No unique match for the WinGet ID. Registry keys retained.","无法唯一匹配 WinGet ID。已保留注册表项。")+"\r\n"+details,text,true);
            });
        }
    }
}


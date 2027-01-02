using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        internal static string UpdateTitle{get{return L.S("Обновление cliknwin","Update cliknwin","更新 cliknwin");}}
        static string UpdateFile(string key){return Path.Combine(Platform.UserStore,key+".txt");}
        static string UpdateSetting(string key){
            try{var path=UpdateFile(key);if(File.Exists(path)&&new FileInfo(path).Length<100)return File.ReadAllText(path).Trim();}catch(Exception){}
            return "";
        }
        static void SetUpdateSetting(string key,string value){Platform.AtomicWrite(UpdateFile(key),Encoding.ASCII.GetBytes(value));}
        Version availableRelease;
        const string SkippedFile="skip-release.txt";
        static System.Collections.Generic.HashSet<string> SkippedReleases(){
            var ids=Choices.Load(SkippedFile);
            ids.RemoveWhere(id=>{
                Version v;
                return !Version.TryParse(id,out v)||v.Build<0||v.Revision>=0||v.ToString(3)!=id||v<=AppRelease.Current;
            });
            return ids;
        }
        static bool Newer(Version v){return v!=null&&v>AppRelease.Current&&!SkippedReleases().Contains(v.ToString(3));}
        static string IgnoreTitle{get{return L.S("Игнорировать","Ignore","忽略");}}
        static string DownloadTitle{get{return L.S("Скачать","Download","下载");}}
        static string DownloadHint{get{return L.S("Сохранить в «Загрузки» без установки","Save to Downloads without installing","仅保存到下载文件夹，不安装");}}
        static string IgnoreHint{get{return L.S("Пропустить только этот выпуск. Вернуть можно в списке «Игнорируемые».","Skip only this release. Restore it from Ignored.","仅跳过此版本。可在已忽略列表中恢复。");}}
        bool SetReleaseIgnored(string id,bool ignore){
            if(busy)return false;
            try{
                var ids=SkippedReleases();
                if(ignore)ids.Add(id);else ids.Remove(id);
                Choices.Save(SkippedFile,ids);
                if(!ignore){
                    showIgnored=false;notifiedRelease=null;checkAfter=DateTime.MinValue;
                    if(dismissedRelease!=null&&dismissedRelease.ToString(3)==id)dismissedRelease=null;
                }
                return true;
            }catch(Exception e){Error(UpdateTitle,e);return false;}
        }
        async void DownloadRelease(Version target){
            if(busy||installingRelease||target==null||target<AppRelease.Current)return;
            busy=true;EnableControls(false);
            string path;
            try{
                SetStatus(L.S("Скачиваем и проверяем обновление…","Downloading and verifying the update…","正在下载并验证更新…"));
                // A download must never become an automatic install when the window is hidden.
                if(target>AppRelease.Current)SetUpdateSetting("download-only-release",target.ToString(3));
                path=await Task.Run(()=>AppRelease.DownloadOnly(target,Platform.Known(CacheSweep.DownloadId)));
            }catch(Exception e){Error(UpdateTitle,e);return;}
            finally{busy=false;EnableControls(true);}
            Record(UpdateTitle,L.T("Готово"),path);
            Render(true);
            SetStatus(L.S("Сохранено в «Загрузки»","Saved to Downloads","已保存到下载文件夹")+" · "+Path.GetFileName(path));
        }
        readonly System.Windows.Threading.DispatcherTimer updateTimer=new System.Windows.Threading.DispatcherTimer();
        DateTime checkAfter,installAfter;
        bool stoppingUpdates,checkingRelease,installingRelease,updateSheet,updateBalloon;
        Version notifiedRelease;
        DateTime noticeTime;
        const string NoticeFormat="yyyyMMddHHmmss";
        // A successful network check is not a notification. Remember only a
        // notice shown to the user. Never use these files to select a package.
        bool NoticeDue(Version version,DateTime now){
            if(!Newer(version)||dismissedRelease==version||UpdateMode()!="1"||
                UpdateSetting("download-only-release")==version.ToString(3))return false;
            DateTime last=noticeTime;
            if(notifiedRelease!=version&&(UpdateSetting("latest-release")!=version.ToString(3)||
                !DateTime.TryParseExact(UpdateSetting("update-day"),NoticeFormat,CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out last)))return true;
            return now<last||now-last>=TimeSpan.FromDays(1);
        }
        void RememberNotice(Version version,DateTime now){
            if(version==null)return;
            if(notifiedRelease==version&&now>=noticeTime&&now-noticeTime<TimeSpan.FromMinutes(1))return;
            notifiedRelease=version;
            noticeTime=now;
            try{
                SetUpdateSetting("update-day",now.ToString(NoticeFormat,CultureInfo.InvariantCulture));
                SetUpdateSetting("latest-release",version.ToString(3));
            }catch(Exception error){HostError(UpdateTitle,error);}
        }
        static string UpdatePreference(){
            string value=UpdateSetting("update-check");
            return value=="0"||value=="1"||value=="auto"?value:null;
        }
        // A missing, unreadable or damaged preference cannot opt into background requests.
        static string UpdateMode(){return UpdatePreference()??"0";}
        static string ReminderInvitation(){
            return PortableRelease.Text(
                "Сейчас проверка ручная. Выберите «Уведомлять», чтобы проверять GitHub при запуске и каждые 6 часов.",
                "Checks are manual. Choose Notify me to check GitHub at startup and every 6 hours.",
                "当前仅手动检查。选择“通知我”即可在启动时及每 6 小时检查一次 GitHub。",
                "Manuelle Prüfung. Mit „Benachrichtigen“ wird GitHub beim Start und alle 6 Stunden geprüft.",
                "Vérification manuelle. Choisissez « Me prévenir » pour consulter GitHub au démarrage puis toutes les 6 heures.",
                "Comprobación manual. Elige «Avisarme» para consultar GitHub al iniciar y cada 6 horas.");
        }
        void StartUpdates(){
            updateTimer.Interval=TimeSpan.FromMinutes(1);
            updateTimer.Tick+=(s,e)=>CheckForNewVersion();
            Closed+=(s,e)=>{stoppingUpdates=true;updateTimer.Stop();};
            IsVisibleChanged+=(s,e)=>{
                if(IsVisible){
                    startupPage=page;
                    RefreshReleaseBar();
                    if(availableRelease!=null&&!busy&&page=="tray"&&programSection==2&&!showIgnored)ScheduleRender();
                }
                else if(!stoppingUpdates&&!exitTray&&availableRelease!=null){
                    if(releaseBar!=null&&releaseBar.Visibility==Visibility.Visible&&availableRelease==notifiedRelease)
                        RememberNotice(availableRelease,DateTime.UtcNow);
                    Dispatcher.BeginInvoke(new Action(CheckForNewVersion));
                }
            };
            updateTimer.Start();
            try{
                string error=AppRelease.LastFailure();
                if(error!=null){
                    installAfter=DateTime.UtcNow.AddHours(6);
                    HostError(UpdateTitle,new IOException(error));
                }
                AppRelease.ClearStage();
            }catch(Exception e){HostError(UpdateTitle,e);}
            CheckForNewVersion();
        }
        Task<Version> releaseQuery;
        async Task<Version> QueryRelease(){
            // The manual and tray checks may arrive in the same dispatcher turn.
            if(releaseQuery!=null)return await releaseQuery;
            try{
                releaseQuery=Task.Run(()=>AppRelease.Latest());
                var latest=await releaseQuery;
                availableRelease=latest;
                checkAfter=DateTime.UtcNow.AddHours(6);
                return latest;
            }catch{
                availableRelease=null;RefreshReleaseBar();
                if(!busy&&IsVisible&&page=="tray"&&programSection==2&&!showIgnored)ScheduleRender();
                checkAfter=DateTime.UtcNow.AddMinutes(15);
                throw;
            }finally{releaseQuery=null;}
        }
        bool CanInstallHidden(Version v){
            return !stoppingUpdates&&!exitTray&&Resident==this&&!IsVisible&&!busy&&!updateSheet&&IsEnabled&&
                (popup==null||!popup.IsOpen)&&(quickWindow==null||!quickWindow.IsVisible)&&
                UpdateMode()=="auto"&&Newer(v)&&v==availableRelease&&v!=dismissedRelease&&UpdateSetting("download-only-release")!=v.ToString(3);
        }
        async void CheckForNewVersion(){
            if(Resident!=this||checkingRelease||installingRelease||stoppingUpdates||exitTray||updateSheet||UpdateMode()=="0")return;
            checkingRelease=true;
            try{
                if(DateTime.UtcNow>=checkAfter){
                    await QueryRelease();
                    if(stoppingUpdates||updateSheet||UpdateMode()=="0")return;
                    RefreshReleaseBar();
                    if(!busy&&IsVisible&&page=="tray"&&programSection==2&&!showIgnored&&String.IsNullOrWhiteSpace(search.Text))
                        ScheduleRender();
                }
                var v=availableRelease;
                if(!Newer(v)||busy||IsVisible||quickIcon==null||UpdateSetting("download-only-release")==v.ToString(3))return;
                if(CanInstallHidden(v)){
                    if(DateTime.UtcNow<installAfter)return;
                    // Search and folder dialogs have their own process. Leave them alone.
                    try{AppRelease.CheckSearchClosed(Platform.AppDir);}catch(IOException){return;}
                    ApplyOwnUpdate(v,true);
                }else if(NoticeDue(v,DateTime.UtcNow)){
                    updateBalloon=true;
                    quickIcon.ShowBalloonTip(7000,UpdateTitle,L.S("Доступна версия ","Available version ","可用版本 ")+v.ToString(3),System.Windows.Forms.ToolTipIcon.Info);
                    RememberNotice(v,DateTime.UtcNow);
                }
            }catch(Exception ex){HostError(UpdateTitle,ex);}
            finally{checkingRelease=false;}
        }
        Border releaseBar;
        Version dismissedRelease;
        string startupPage="home";
        bool OfferBanner(Version version){
            return version!=null&&version>AppRelease.Current&&Resident==this&&IsVisible&&!stoppingUpdates&&!exitTray&&
                (page=="home"||page==startupPage)&&!(page=="tray"&&programSection==2)&&
                String.IsNullOrWhiteSpace(search.Text)&&version!=dismissedRelease&&UpdateMode()!="0"&&
                Newer(version)&&UpdateSetting("download-only-release")!=version.ToString(3);
        }
        void RefreshReleaseBar(){
            if(releaseBar==null)return;
            var target=availableRelease;
            if(!OfferBanner(target)){
                releaseBar.Visibility=Visibility.Collapsed;
                releaseBar.Child=null;
                return;
            }
            // The user has seen the notice. Do not send a second notification on hide.
            if(notifiedRelease!=target||releaseBar.Visibility!=Visibility.Visible)RememberNotice(target,DateTime.UtcNow);
            var row=V.Grid(43,-1,0,36);V.Rows(row,0,0);
            row.Margin=new Thickness(12,9,7,9);
            var icon=V.IconTile("\uE896","#3298ED",34);
            icon.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,icon);
            string title=L.S("Доступно обновление","Update available","有可用更新");
            var label=V.Stack(V.Text(title,14,"Ink",true),
                V.Text(AppRelease.DisplayVersion+"  →  "+target.ToString(3),12,"Muted"));
            label.VerticalAlignment=VerticalAlignment.Center;V.At(row,label,1);
            var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
            string openTitle=L.S("К обновлениям","View updates","查看更新");
            var open=V.Flat(V.Text(openTitle,13,"Accent",true),()=>Go("app-updates"),openTitle);
            open.Padding=new Thickness(6,5,6,5);
            V.Name(open,"release-open",openTitle);
            var ignore=V.Btn(IgnoreTitle,()=>{
                if(availableRelease!=target||!SetReleaseIgnored(target.ToString(3),true))return;
                updateBalloon=false;
                RefreshReleaseBar();
            });
            ignore.ToolTip=IgnoreHint;V.Name(ignore,"release-ignore",IgnoreHint);
            var install=V.Btn(L.T("Обновить"),()=>{
                if(availableRelease==target&&Newer(target))ApplyOwnUpdate(target);
            },true);
            V.Name(install,"release-install",UpdateTitle+" "+target.ToString(3));
            foreach(var button in new[]{open,ignore,install}){
                button.VerticalAlignment=VerticalAlignment.Center;
                button.Margin=new Thickness(0,2,8,2);
                actions.Children.Add(button);
            }
            V.At(row,actions,2);
            string later=L.S("Скрыть до следующего запуска","Hide until next launch","隐藏至下次启动");
            var close=V.IconButton("\uE711",later,()=>{
                dismissedRelease=target;
                RememberNotice(target,DateTime.UtcNow);
                RefreshReleaseBar();
            });
            V.Name(close,"release-dismiss",later);V.At(row,close,3);
            // Measure actual translated labels, including the current Windows text scale.
            actions.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            label.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            double threshold=43+label.DesiredSize.Width+14+actions.DesiredSize.Width+36;
            Action<double> fit=width=>{
                bool narrow=width<threshold;
                Grid.SetRow(actions,narrow?1:0);Grid.SetColumn(actions,narrow?0:2);
                Grid.SetColumnSpan(actions,narrow?4:1);
                Grid.SetColumnSpan(label,narrow?2:1);
                actions.Margin=V.M(narrow?6:0,0);
            };
            fit(main.ActualWidth-59);
            row.SizeChanged+=(s,e)=>{if(e.WidthChanged)fit(e.NewSize.Width);};
            releaseBar.Child=V.Box(row,"Selected",10,0);
            releaseBar.Visibility=Visibility.Visible;
        }
        void DrawSelfUpdate(){
            var row=V.Grid(43,-1,0);row.Margin=new Thickness(12,9,12,9);
            V.At(row,Brand.Mark(30));
            var offered=availableRelease;
            bool canUpdate=Newer(offered);
            string version=AppRelease.DisplayVersion+(canUpdate?"   →   "+offered.ToString(3):"");
            var label=V.Stack(OneLine(Brand.DisplayName,14,"Ink",true),OneLine(version,12,"Muted"));
            if(!canUpdate&&UpdatePreference()==null)label.Children.Add(V.Text(ReminderInvitation(),12,"Muted"));
            V.At(row,label,1);
            var actions=new StackPanel{Orientation=Orientation.Horizontal};
            var button=V.Btn(canUpdate?L.T("Обновить"):L.S("Проверить","Check","检查"),()=>{
                if(canUpdate&&offered==availableRelease&&Newer(offered))ApplyOwnUpdate(offered);
                else OpenUpdates();
            },canUpdate);
            V.Name(button,"update-own-app",UpdateTitle);actions.Children.Add(button);
            if(canUpdate){
                var download=V.Btn(DownloadTitle,()=>DownloadRelease(offered));
                download.ToolTip=DownloadHint;V.Name(download,"download-own-app",DownloadHint);
                var ignore=V.Btn(IgnoreTitle,()=>{if(SetReleaseIgnored(offered.ToString(3),true))Render(true);});
                ignore.ToolTip=IgnoreHint;V.Name(ignore,"ignore-own-app",IgnoreHint);
                foreach(var b in new[]{download,ignore}){
                    b.Margin=new Thickness(7,0,0,0);actions.Children.Add(b);
                }
            }
            V.At(row,actions,2);
            if(canUpdate){
                V.Rows(row,0,0);
                row.SizeChanged+=(s,e)=>{
                    bool compact=row.ActualWidth<actions.DesiredSize.Width+199;
                    Grid.SetRow(actions,compact?1:0);Grid.SetColumn(actions,compact?0:2);Grid.SetColumnSpan(actions,compact?3:1);
                    actions.Margin=V.M(compact?9:0,0);
                };
            }
            var block=V.Box(row);block.Margin=V.M(0,10);body.Children.Add(block);
        }
        void OpenUpdates(){
            if(busy||updateSheet)return;
            string mode=Platform.Portable?"Portable":AppRelease.Installed?"Windows Installer":"EXE";
            var dialog=new Sheet(this,UpdateTitle,mode+"   ·   "+AppRelease.DisplayVersion+"   ·   GitHub",true);
            var status=V.Text(L.S("Проверяем последний выпуск…","Checking the latest release…","正在检查最新版本…"),15,"Ink",true);
            dialog.Body.Children.Add(status);
            var labels=new[]{L.S("Автоматически","Automatic","自动"),L.S("Уведомлять","Notify me","通知我"),L.S("Вручную","Manual","手动")};
            var hints=new[]{
                L.S("Когда cliknwin в трее и Search закрыт, обновление установится в фоне. Настройки сохранятся.",
                    "Updates install in the background when cliknwin is in the tray and Search is closed. Your settings are kept.",
                    "cliknwin 位于托盘且搜索已关闭时，自动在后台安装更新并保留设置。"),
                PortableRelease.Text("Проверяем при запуске и каждые 6 часов. В трее напоминаем раз в сутки. Для установки нажмите «Обновить».",
                    "Checks at startup and every 6 hours. One tray reminder per day. Select Update to install.",
                    "启动时及每 6 小时检查一次。每天在托盘提醒一次。点击更新后才会安装。",
                    "Prüfung beim Start und alle 6 Stunden. Eine Erinnerung pro Tag im Infobereich. Zum Installieren auf „Aktualisieren“ klicken.",
                    "Vérification au démarrage et toutes les 6 heures. Un rappel par jour dans la zone de notification. Cliquez sur « Mettre à jour » pour installer.",
                    "Se comprueba al iniciar y cada 6 horas. Un aviso diario en la bandeja. Pulsa «Actualizar» para instalar."),
                L.S("Проверяем обновления только при открытии этого окна.","Check for updates only when you open this window.","仅在打开此窗口时检查更新。")
            };
            var keys=new[]{"auto","1","0"};
            var options=V.Grid(-1,-1,-1);
            var buttons=new Button[3];
            var hint=V.Text("",13,"Muted");hint.Margin=V.M(8,16);
            Action refresh=()=>{
                string preference=UpdatePreference();
                int selected=Array.IndexOf(keys,preference??"0");
                hint.Text=preference==null?ReminderInvitation():selected==0&&!StayInTray()
                    ? L.S("Для автоматической установки включите «Сворачивать cliknwin в трей» в разделе «Автозагрузка».",
                        "For automatic installation, enable Keep cliknwin in the tray in Startup.",
                        "如需自动安装，请在启动设置中启用将 cliknwin 最小化到托盘。")
                    : hints[selected];
                for(int i=0;i<3;i++){
                    StoreSelection(buttons[i],selected==i);
                    buttons[i].SetResourceReference(Control.BackgroundProperty,selected==i?"Selected":"Card");
                    buttons[i].SetResourceReference(Control.ForegroundProperty,selected==i?"Ink":"Muted");
                }
            };
            for(int i=0;i<3;i++){
                int pos=i;
                var label=V.Text(labels[i],14,"Ink");label.TextAlignment=TextAlignment.Center;label.VerticalAlignment=VerticalAlignment.Center;
                var b=V.Flat(label,()=>{
                    try{
                        SetUpdateSetting("update-check",keys[pos]);
                        notifiedRelease=null;installAfter=DateTime.MinValue;
                        refresh();
                    }catch(Exception ex){status.Text=ex.GetBaseException().Message;}
                },labels[i]);
                b.Height=38;StoreMouseRelease(b);
                V.Name(b,"updates-"+keys[i],labels[i]);buttons[i]=b;V.At(options,b,i);
            }
            refresh();
            var strip=V.Box(options,"Card",10,3);strip.Margin=V.M(16,0);
            dialog.Body.Children.Add(strip);dialog.Body.Children.Add(hint);
            var components=V.Text(L.S("Один пакет обновляет cliknwin, Search и удаление программ.","cliknwin, Search and Uninstaller update together.","cliknwin、搜索和卸载程序将一起更新。"),13,"Ink",true);
            components.Margin=V.M(0,9);dialog.Body.Children.Add(components);
            Version target=null;
            bool saveOnly=false;
            var fallback=V.Btn("GitHub  ↗",()=>Platform.Open(AppRelease.Releases));
            fallback.Visibility=Visibility.Collapsed;dialog.Body.Children.Add(fallback);
            dialog.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;
            var skip=V.Btn(IgnoreTitle,()=>{
                if(SetReleaseIgnored(target.ToString(3),Newer(target)))dialog.DialogResult=false;
            });
            var download=V.Btn(DownloadTitle,()=>{saveOnly=true;dialog.DialogResult=true;});
            download.ToolTip=DownloadHint;V.Name(download,"download-release",DownloadHint);
            foreach(var b in new[]{skip,download}){
                b.Margin=new Thickness(7,0,0,0);dialog.Actions.Children.Add(b);
            }
            var update=dialog.ActionButton(L.T("Обновить"),true,true);
            V.Name(update,"install-release",UpdateTitle);
            skip.Visibility=update.Visibility=download.Visibility=Visibility.Collapsed;
            Action<Version> showRelease=latest=>{
                availableRelease=target=latest;
                if(installingRelease)status.Text=L.S("Скачиваем и проверяем обновление…","Downloading and verifying the update…","正在下载并验证更新…");
                else if(latest>AppRelease.Current){
                    status.Text=L.S("Доступна версия ","Available version ","可用版本 ")+latest.ToString(3);
                    bool ignored=!Newer(latest);
                    if(!ignored&&UpdateMode()!="0")RememberNotice(latest,DateTime.UtcNow);
                    skip.Content=ignored?L.S("Вернуть","Restore","恢复"):IgnoreTitle;
                    skip.ToolTip=ignored?skip.Content:IgnoreHint;
                    V.Name(skip,"ignore-release",skip.Content+" · "+latest.ToString(3));
                    if(ignored)status.Text=L.S("Игнорируемые","Ignored","已忽略")+" · "+latest.ToString(3);
                    skip.Visibility=download.Visibility=Visibility.Visible;
                    update.Visibility=ignored?Visibility.Collapsed:Visibility.Visible;
                }else{
                    status.Text=L.S("Установлена актуальная версия","You’re up to date","已是最新版本");
                    if(latest==AppRelease.Current)download.Visibility=Visibility.Visible;
                }
            };
            dialog.Loaded+=async(s,e)=>{
                try{
                    var latest=await QueryRelease();
                    if(!dialog.IsVisible)return;
                    showRelease(latest);
                    if(installingRelease){
                        while(dialog.IsVisible&&installingRelease)await Task.Delay(250);
                        if(dialog.IsVisible)showRelease(latest);
                    }
                }catch(Exception error){
                    fallback.Visibility=Visibility.Visible;
                    status.Text=error is InvalidDataException||error is System.Security.Cryptography.CryptographicException
                        ? AppRelease.Invalid().Message
                        : L.S("GitHub недоступен. Попробуйте позже или скачайте вручную.","GitHub is unavailable. Try again later or download manually.","无法连接 GitHub。请稍后重试或手动下载。");
                }
            };
            bool submit;
            updateSheet=true;
            try{submit=dialog.ShowDialog()==true;}finally{updateSheet=false;}
            if(!submit||target==null){Render(true);return;}
            if(saveOnly)DownloadRelease(target);else ApplyOwnUpdate(target);
        }
        async void ApplyOwnUpdate(Version target,bool background=false){
            if(busy||installingRelease||target==null||target<=AppRelease.Current)return;
            installingRelease=true;
            try{
                if(!background){
                    busy=true;EnableControls(false);
                    SetStatus(L.S("Скачиваем и проверяем обновление…","Downloading and verifying the update…","正在下载并验证更新…"));
                }
                string helper=await Task.Run(()=>AppRelease.Stage(target));
                if(background&&!CanInstallHidden(target))return;
                AppRelease.CheckSearchClosed(Platform.AppDir);
                var process=Process.Start(new ProcessStartInfo(helper,background?"--apply-release-tray":"--apply-release"){WorkingDirectory=Path.GetDirectoryName(helper),UseShellExecute=false});
                if(process==null)throw new IOException(helper);process.Dispose();
            }catch(Exception e){
                if(background){installAfter=DateTime.UtcNow.AddMinutes(15);HostError(UpdateTitle,e);}
                else{busy=false;EnableControls(true);Error(UpdateTitle,e);}
                return;
            }finally{installingRelease=false;}
            busy=false;QuitTray();
        }
        void RemoveSelf(InstalledApp app){
            if(busy||!AppRelease.OwnInstall(app))return;
            var sheet=new Sheet(this,RemovalTitle,L.S("Закрыть cliknwin и удалить установленную копию?","Close and uninstall cliknwin?","关闭并卸载 cliknwin？"));
            string title=L.S("Удалить также настройки, историю и резервные копии","Also remove settings, history and backups","同时删除设置、历史记录和备份");
            var clear=Choice(title,false);V.Name(clear,"uninstall-user-data",title);
            sheet.Body.Children.Add(clear);
            var note=V.Text("",13,"Muted");note.Margin=V.M(6,0);sheet.Body.Children.Add(note);
            Action describe=()=>note.Text=Marked(clear)?
                L.S("Файлы профиля всех обычных копий cliknwin попадут в корзину. Копии записей автозагрузки в реестре будут удалены безвозвратно. Откат по этим данным станет недоступен. Настройки Windows, активные темы и другие приложения сохранятся.",
                "Profile files shared by non-portable copies go to the Recycle Bin. Startup backups in the registry are permanently deleted. You lose rollback from these records. Windows settings, active themes and other apps stay.",
                "所有非便携版本共享的配置文件将移至回收站。注册表中的启动项备份将永久删除，无法再用它们还原。Windows 设置、当前主题及其他应用将保留。"):
                L.S("При повторной установке настройки, отчёты и резервные копии будут доступны.","Your settings, reports and backups will be available if you reinstall.","重新安装时仍可使用设置、报告和备份。");
            V.OnCheck(clear,describe);describe();
            var cancel=sheet.ActionButton(L.T("Отмена"),false,false);cancel.IsDefault=true;cancel.IsCancel=true;
            sheet.ActionButton(L.T("Удалить"),true,true);
            if(sheet.ShowDialog()!=true)return;
            try{
                if(!app.Same(UninstallCatalog.Lookup(app)))throw UninstallCatalog.Changed();
                var plan=UninstallCatalog.Plan(app);
                if(plan==null)throw UninstallCatalog.Changed();
                if(ServiceLogin.Enabled)ServiceLogin.Configure(false);
                if(Marked(clear)){
                    AppDataRemoval.Recycle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                    AppDataRemoval.ForgetStartupBackups(Microsoft.Win32.Registry.CurrentUser);
                }
                using(var p=Process.Start(plan)){if(p==null)throw new IOException(Brand.DisplayName);}
                QuitTray();
            }catch(Exception ex){Error(RemovalTitle,ex);}
        }
    }
}

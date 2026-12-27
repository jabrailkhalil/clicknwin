using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        internal static string UpdateTitle{get{return L.S("Обновление Click’n’Win","Update Click’n’Win","更新 Click’n’Win");}}
        static string UpdateFile(string key){return Path.Combine(Platform.UserStore,key+".txt");}
        static string UpdateSetting(string key){
            try{var path=UpdateFile(key);if(File.Exists(path)&&new FileInfo(path).Length<100)return File.ReadAllText(path).Trim();}catch(Exception){}
            return "";
        }
        static void SetUpdateSetting(string key,string value){Platform.AtomicWrite(UpdateFile(key),Encoding.ASCII.GetBytes(value));}
        Version availableRelease;
        bool Newer(Version v){return v!=null&&v>AppRelease.Current&&UpdateSetting("skip-release")!=v.ToString(3);}
        internal async void CheckForNewVersion(){
            try{
                await Task.Run(()=>AppRelease.ClearStage());
                if(UpdateSetting("update-check")=="0")return;
                string day=DateTime.UtcNow.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture);
                if(UpdateSetting("update-day")==day){
                    Version cached;
                    if(Version.TryParse(UpdateSetting("latest-release"),out cached))availableRelease=cached;
                }else{
                    availableRelease=await Task.Run(()=>AppRelease.Latest());
                    SetUpdateSetting("latest-release",availableRelease.ToString());
                    SetUpdateSetting("update-day",day);
                }
                if(Newer(availableRelease)&&!busy&&IsVisible&&
                   (page=="home"||page=="tray"&&programSection==2&&!showIgnored&&String.IsNullOrWhiteSpace(search.Text)))
                    ScheduleRender();
            }catch(Exception){/* Never block startup or show a dialog for failed background checks. */}
        }
        void DrawSelfUpdate(){
            var row=V.Grid(43,-1,0);row.Margin=new Thickness(12,9,12,9);
            V.At(row,Brand.Mark(30));
            string version=AppRelease.DisplayVersion+(Newer(availableRelease)?"   →   "+availableRelease.ToString(3):"");
            var label=V.Stack(OneLine(Brand.DisplayName,14,"Ink",true),OneLine(version,12,"Muted"));
            V.At(row,label,1);
            var offered=availableRelease;
            bool canUpdate=Newer(offered);
            var button=V.Btn(canUpdate?L.T("Обновить"):L.S("Проверить","Check","检查"),()=>{
                if(canUpdate&&Newer(offered))ApplyOwnUpdate(offered);
                else OpenUpdates();
            },canUpdate);
            V.Name(button,"update-own-app",UpdateTitle);V.At(row,button,2);
            var block=V.Box(row);block.Margin=V.M(0,10);body.Children.Add(block);
        }
        void OpenUpdates(){
            if(busy)return;
            string mode=Platform.Portable?"Portable":AppRelease.Installed?"Windows Installer":"EXE";
            var dialog=new Sheet(this,UpdateTitle,mode+"   ·   "+AppRelease.DisplayVersion+"   ·   GitHub",true);
            var status=V.Text(L.S("Проверяем последний выпуск…","Checking the latest release…","正在检查最新版本…"),15,"Ink",true);
            dialog.Body.Children.Add(status);
            var hint=V.Text(L.S("Установим после подтверждения. Проверим подпись и SHA-256. Программа перезапустится с сохранением настроек.",
                "Confirm before installing. The app verifies the signature and SHA-256, then restarts with your settings.",
                "安装前需确认。应用会验证签名和 SHA-256，然后保留设置并重新启动。"),13,"Muted");hint.Margin=V.M(6,14);dialog.Body.Children.Add(hint);
            var components=V.Text(L.S("Один пакет обновляет Click’n’Win, Search и удаление программ.","Click’n’Win, Search and Uninstaller update together.","Click’n’Win、搜索和卸载程序将一起更新。"),13,"Ink",true);
            components.Margin=V.M(0,9);dialog.Body.Children.Add(components);
            var auto=Choice(L.S("Проверять GitHub при запуске раз в день","Check GitHub at startup once a day","每天启动时检查一次 GitHub"),UpdateSetting("update-check")!="0");
            V.Name(auto,"updates-auto",UpdateTitle);
            V.OnCheck(auto,()=>SetUpdateSetting("update-check",Marked(auto)?"1":"0"));dialog.Body.Children.Add(auto);
            var download=V.Btn(L.S("Скачать вручную","Manual download","手动下载")+"  ↗",()=>Platform.Open(AppRelease.Releases+"latest"));
            var links=new WrapPanel{Margin=V.M(10,4)};
            foreach(var button in new[]{download,V.Btn("Portable ZIP  ↓",()=>Platform.Open(AppRelease.Releases+"latest/download/clicknwin-portable.zip")),
                V.Btn("Windows MSI  ↓",()=>Platform.Open(AppRelease.Releases+"latest/download/clicknwin-setup.msi"))}){
                button.Margin=new Thickness(0,0,8,6);links.Children.Add(button);
            }
            if(Platform.Portable){
                var folder=V.Btn(L.S("Открыть папку","Open folder","打开文件夹"),()=>Platform.Open(Platform.AppDir));
                folder.Margin=new Thickness(0,0,8,6);links.Children.Add(folder);
            }
            dialog.Body.Children.Add(links);
            Version target=null;
            dialog.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;
            var skip=V.Btn(L.S("Пропустить версию","Skip this version","跳过此版本"),()=>{
                SetUpdateSetting("skip-release",target.ToString(3));dialog.DialogResult=false;
            });
            skip.Margin=new Thickness(7,0,0,0);dialog.Actions.Children.Add(skip);
            var update=dialog.ActionButton(L.S("Обновить сейчас","Update now","立即更新"),true,true);
            skip.Visibility=update.Visibility=Visibility.Collapsed;
            dialog.Loaded+=async(s,e)=>{
                try{
                    var latest=await Task.Run(()=>AppRelease.Latest());
                    if(!dialog.IsVisible)return;
                    availableRelease=target=latest;
                    if(latest>AppRelease.Current){
                        status.Text=L.S("Доступна версия ","Available version ","可用版本 ")+latest.ToString(3);
                        skip.Visibility=update.Visibility=Visibility.Visible;
                    }else status.Text=L.S("Установлена актуальная версия","You’re up to date","已是最新版本");
                }catch(Exception){status.Text=L.S("GitHub недоступен. Попробуйте позже или скачайте вручную.","GitHub is unavailable. Try again later or download manually.","无法连接 GitHub。请稍后重试或手动下载。");}
            };
            if(dialog.ShowDialog()!=true||target==null){Render(true);return;}
            ApplyOwnUpdate(target);
        }
        async void ApplyOwnUpdate(Version target){
            if(busy||target==null||target<=AppRelease.Current)return;
            busy=true;EnableControls(false);
            try{
                SetStatus(L.S("Скачиваем и проверяем обновление…","Downloading and verifying the update…","正在下载并验证更新…"));
                string helper=await Task.Run(()=>AppRelease.Stage(target));
                var process=Process.Start(new ProcessStartInfo(helper,"--apply-release"){WorkingDirectory=Path.GetDirectoryName(helper),UseShellExecute=false});
                if(process==null)throw new IOException(helper);process.Dispose();
            }catch(Exception e){busy=false;EnableControls(true);Error(UpdateTitle,e);return;}
            busy=false;QuitTray();
        }
        void RemoveSelf(InstalledApp app){
            if(busy||!AppRelease.OwnInstall(app))return;
            var sheet=new Sheet(this,RemovalTitle,L.S("Закрыть Click’n’Win и удалить установленную копию?","Close and uninstall Click’n’Win?","关闭并卸载 Click’n’Win？"));
            string title=L.S("Удалить также настройки, историю и резервные копии","Also remove settings, history and backups","同时删除设置、历史记录和备份");
            var clear=Choice(title,false);V.Name(clear,"uninstall-user-data",title);
            sheet.Body.Children.Add(clear);
            var note=V.Text("",13,"Muted");note.Margin=V.M(6,0);sheet.Body.Children.Add(note);
            Action describe=()=>note.Text=Marked(clear)?
                L.S("Файлы профиля всех обычных копий Click’n’Win попадут в корзину. Копии записей автозагрузки в реестре будут удалены безвозвратно. Откат по этим данным станет недоступен. Настройки Windows, активные темы и другие приложения сохранятся.",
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
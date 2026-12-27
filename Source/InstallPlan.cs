using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Diagnostics;

namespace Clicknwin {
    internal sealed class InstallPlan {
        internal readonly TrayApp App;
        internal readonly bool HasWinGet;
        internal string Pick="auto",LastUsed;
        internal string LocalFile;
        internal StoreRelease Release;
        internal string Package {
            get {
                switch(App.Id){
                    case "firefox":return "Mozilla.Firefox";
                    case "edge":return "Microsoft.Edge";
                    case "chrome":return "Google.Chrome";
                    case "monitor":return "emoacht.Monitorian";
                    case "quicklook":return "QL-Win.QuickLook";
                    default:return App.Package;
                }
            }
        }
        internal InstallPlan(TrayApp app,bool winget){
            App=app;HasWinGet=winget;
            if(app.Id=="translate"){
                var bundle=Path.Combine(Path.GetDirectoryName(Platform.Exe),"Packages",TrayApp.TranslateFile);
                var cache=Path.Combine(Platform.UserStore,"Downloads",TrayApp.TranslateFile);
                LocalFile=File.Exists(bundle)?bundle:File.Exists(cache)?cache:null;
            }
        }
        internal string Primary {
            get {
                // WinGet tracks new OpenRGB builds. The explicit direct route
                // remains pinned to the audited Codeberg 1.1 MSI for offline catalogs.
                if(App.Id=="rgb"&&HasWinGet)return "winget";
                return App.Id=="beam"?(Release!=null&&Release.PreferBundle?"embedded":"github"):App.Route(HasWinGet);}
        }
        internal bool Alternative {get{return !App.FromCatalog&&App.Id!="everything"&&HasWinGet&&App.Family==null&&Package!=null;}}
        internal string Selected {get{return Pick=="auto"?Primary:Pick;}}
        internal IEnumerable<string> Choices(){
            if(Alternative)yield return "auto";
            if(App.Id=="beam")yield return "github";
            yield return App.Route(HasWinGet);
            if(App.Id=="everything")yield return "direct";
            if(Alternative||HasWinGet&&(App.Id=="everything"||App.Id=="monitor"||App.Id=="quicklook"))yield return "winget";
            if(App.Id=="translate")yield return "local";
            if(HasWinGet && App.Family!=null)yield return "store-page";
        }
        bool NamedStore{get{return App.FromCatalog&&Package.StartsWith("msstore:",StringComparison.Ordinal);}}
        internal string Name(string route){
            switch(route){
                case "auto":return L.T("Авто · ")+Name(Primary);
                case "msstore":return "Microsoft Store";
                case "store-page":return L.T("Страница Store");
                case "winget":return NamedStore?"Microsoft Store":"WinGet";
                case "local":return L.T("Файл на ПК");
                case "embedded":return App.Id=="everything"?L.T("Тёмная 1.5 β"):L.T("В комплекте");
                case "majorgeeks":return "MajorGeeks";
                case "github":return "GitHub";
                case "direct":
                    switch(App.Id){
                        case "firefox":return "Mozilla";
                        case "chrome":return "Google";
                        case "edge":return "Microsoft";
                        case "rgb":return "Codeberg";
                        case "cent":return "Cent Browser";
                        case "everything":return "1.4 · Chocolatey";
                    }
                    break;
            }
            throw new InvalidOperationException(L.T("Неизвестный источник установки."));
        }
        internal string Caption{get{return Name(Pick=="auto"&&!Alternative?Primary:Pick);}}
        internal string Hint {
            get{
                if(App.Id=="everything"&&Selected=="direct")return L.T("Классическая светлая 1.4.1.1032 из архива Chocolatey. Проверим подпись и SHA-256.");
                if(Selected=="winget"&&NamedStore)return "Microsoft Store · "+Package.Substring(8)+" · WinGet";
                if(Selected=="winget")return L.T("Пакет ")+Package+L.T(" из каталога WinGet. Загрузку и проверку выполняет Windows.");
                if(Selected=="store-page")return L.T("Откроется выбор ссылок Microsoft Store для ручной установки.");
                if(Selected=="local")return L.T("Click’n’Translate 1.8.3 с диска. Проверим размер и SHA-256. Windows может предупредить о сертификате.")
                    .Replace("1.8.3",Release==null?"1.8.3":Release.Version.ToString());
                if(App.Id=="beam"&&Release!=null&&Pick=="auto")return Release.Summary;
                if(App.Id=="beam"&&Selected=="embedded")return L.T("В комплекте")+" · "+SoftbeamAdapter.Version+" · SHA-256";
                if(Selected=="github"&&Release!=null)return Release.Summary;
                if(App.Id==PackageShelf.Ide||App.Id==PackageShelf.Light)return "GitHub · x64 · SHA-256";
                return Shell.InstallHint(App)+(Pick=="auto"&&Alternative?L.T(" Если сервер недоступен, попробуем WinGet."):"");
            }
        }
        static bool NetworkOnly(WebException e){
            var response=e.Response as HttpWebResponse;
            if(response!=null){
                int code=(int)response.StatusCode;response.Dispose();
                return code==403||code==404||code==408||code==429||code>=500;
            }
            return e.Status==WebExceptionStatus.NameResolutionFailure||e.Status==WebExceptionStatus.ConnectFailure||
                e.Status==WebExceptionStatus.Timeout||e.Status==WebExceptionStatus.ReceiveFailure||
                e.Status==WebExceptionStatus.ConnectionClosed||e.Status==WebExceptionStatus.ProxyNameResolutionFailure;
        }
        // Only a transport failure before launch can advance to a second provider.
        internal string Execute(Func<string,string> run){
            if(Pick!="auto"&&!Choices().Contains(Pick))throw new IOException(L.T("Этот источник недоступен."));
            LastUsed=Selected;
            try{return run(LastUsed);}
            catch(WebException e){
                if(!NetworkOnly(e)||Pick!="auto"||!Alternative||LastUsed=="winget")throw;
                LastUsed="winget";
                return run(LastUsed);
            }
        }
        internal string Install(){return InstallSelectedSource(CancellationToken.None);}
        internal string InstallSelectedSource(CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            if(StoreRelease.KeyOf(App.Id)!=null&&(Pick=="auto"||Pick=="github")&&Release==null)
                Release=StoreRelease.Resolve(App.Id,cancel);
            return Execute(route=>{
                cancel.ThrowIfCancellationRequested();
                if(route=="github"&&(App.Id==PackageShelf.Ide||App.Id==PackageShelf.Light)){
                    PackageShelf.InstallEdition(App.Id,cancel,Release);
                    return App.Name+" · "+L.T("Готово");
                }
                if(route=="github"&&App.Id=="beam")return SoftbeamAdapter.InstallRelease(Release,cancel);
                if(route=="direct")return DirectInstall.Install(App.Id,cancel);
                if(route=="winget")return Packages.NamedPackage(Package,cancel);
                var watch=route=="local"||route=="github"||route=="majorgeeks"?InstallationLedger.Begin(App.Name):null;
                string outcome;
                if(route=="local"){
                    if(App.Id!="translate" || String.IsNullOrEmpty(LocalFile))throw new IOException(L.T("Выберите проверяемый установщик."));
                    outcome=App.TranslateInstall(LocalFile,Release,cancel);
                }else if(route=="github"&&App.Id=="translate"){
                    outcome=App.TranslateInstall(null,Release,cancel);
                }else if(route=="majorgeeks")outcome=MiniBinSource.Install(cancel);
                else outcome=App.InstallFrom(route);
                if(watch!=null)watch.Finish();
                return outcome;
            });
        }
        static string CheckWinget(string id,bool store,CancellationToken cancel){
            var start=new ProcessStartInfo(Packages.WinGetPath(),"show --id "+id+" --exact --source "+(store?"msstore":"winget")+" --disable-interactivity"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Platform.SystemDir};
            using(var p=Process.Start(start)){
                p.BeginOutputReadLine();p.BeginErrorReadLine();
                var watch=Stopwatch.StartNew();
                while(!p.WaitForExit(100)){
                    if(cancel.IsCancellationRequested||watch.ElapsedMilliseconds>14500){
                        try{p.Kill();}catch(InvalidOperationException){}
                        cancel.ThrowIfCancellationRequested();throw new TimeoutException(L.T("Каталог не ответил вовремя."));
                    }
                }
                if(p.ExitCode!=0)throw new IOException(L.T("Каталог не подтвердил пакет ")+id+".");
                return L.T("Пакет найден");
            }
        }
        internal string Probe(CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            switch(Selected){
                case "local":
                    if(String.IsNullOrEmpty(LocalFile))throw new IOException(L.T("Файл не выбран."));
                    Platform.EnsureNormal(LocalFile);
                    if(Release==null){
                        if(!TrayApp.TranslateValid(LocalFile))throw new IOException(L.T("Файл не соответствует релизу 1.8.3."));
                    }else using(var stream=File.OpenRead(LocalFile))if(!Release.Need(false).Verified(stream))throw StoreRelease.BadData();
                    return L.T("SHA-256 совпадает");
                case "embedded":
                    if(!(App.Id=="everything"?EverythingDark.EmbeddedValid():SoftbeamAdapter.EmbeddedValid()))throw new IOException(L.T("Повреждён встроенный файл."));
                    return L.T("SHA-256 совпадает");
                case "majorgeeks":return MiniBinSource.Probe(cancel);
                case "github":
                    Release=null;
                    Release=StoreRelease.Resolve(App.Id,cancel);
                    if(Release.PreferBundle&&Pick=="github")throw new IOException(Release.Summary);
                    return Release.Summary;
                case "direct":
                    try{return DirectInstall.Probe(DirectInstall.Url(App.Id),cancel);}
                    catch(WebException e){
                        cancel.ThrowIfCancellationRequested();
                        if(!NetworkOnly(e)||Pick!="auto"||!Alternative||LastUsed=="winget")throw;
                        return "WinGet · "+CheckWinget(Package,false,cancel);
                    }
                case "winget":return CheckWinget(NamedStore?Package.Substring(8):Package,NamedStore,cancel);
                case "msstore":return CheckWinget(App.Package,true,cancel);
                case "store-page":return TrayApp.Registered("Microsoft.WindowsStore_8wekyb3d8bbwe")?L.T("Магазин установлен"):L.T("Через браузер");
                default:throw new IOException(L.T("Нельзя проверить источник."));
            }
        }
    }
}

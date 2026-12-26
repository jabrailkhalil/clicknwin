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
        internal string Package {
            get {
                switch(App.Id){
                    case "firefox":return "Mozilla.Firefox";
                    case "edge":return "Microsoft.Edge";
                    case "chrome":return "Google.Chrome";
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
            get {return App.Id=="translate"&&LocalFile!=null?"local":App.Route(HasWinGet);}
        }
        internal bool Alternative {get{return App.Id!="everything"&&HasWinGet&&App.Family==null&&Package!=null;}}
        internal string Selected {get{return Pick=="auto"?Primary:Pick;}}
        internal IEnumerable<string> Choices(){
            if(Alternative)yield return "auto";
            yield return App.Route(HasWinGet);
            if(App.Id=="everything")yield return "direct";
            if(Alternative||App.Id=="everything"&&HasWinGet)yield return "winget";
            if(App.Id=="translate")yield return "local";
            if(HasWinGet && App.Family!=null)yield return "store-page";
        }
        internal string Name(string route){
            switch(route){
                case "auto":return L.T("Авто · ")+Name(Primary);
                case "msstore":return "Microsoft Store";
                case "store-page":return L.T("Страница Store");
                case "winget":return "WinGet";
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
                if(Selected=="winget")return L.T("Пакет ")+Package+L.T(" из каталога WinGet. Загрузку и проверку выполняет Windows.");
                if(Selected=="store-page")return L.T("Откроется выбор ссылок Microsoft Store для ручной установки.");
                if(Selected=="local")return L.T("Click’n’Translate 1.8.3 с диска. Проверим размер и SHA-256. Windows может предупредить о сертификате.");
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
                if(!NetworkOnly(e)||Pick!="auto"||!Alternative)throw;
                LastUsed="winget";
                return run(LastUsed);
            }
        }
        internal string Install(){
            return Execute(route=>{
                if(route=="winget")return Packages.NamedPackage(Package);
                var watch=route=="local"||route=="github"||route=="majorgeeks"?InstallationLedger.Begin(App.Name):null;
                string outcome;
                if(route=="local"){
                    if(App.Id!="translate" || String.IsNullOrEmpty(LocalFile))throw new IOException(L.T("Выберите проверяемый установщик."));
                    outcome=App.TranslateInstall(LocalFile);
                }else outcome=App.InstallFrom(route);
                if(watch!=null)watch.Finish();
                return outcome;
            });
        }
        static string Remote(string url,CancellationToken cancel){
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.Timeout=req.ReadWriteTimeout=8500;req.AllowAutoRedirect=true;req.MaximumAutomaticRedirections=6;
            req.UserAgent="clicknwin/0.12";req.KeepAlive=false;
            using(cancel.Register(req.Abort)){
                using(var response=(HttpWebResponse)req.GetResponse()){
                        if(response.ResponseUri.Scheme!="https" || (response.StatusCode!=HttpStatusCode.PartialContent && response.StatusCode!=HttpStatusCode.OK))
                            throw new IOException(L.T("Сервер не подтвердил доступность файла."));
                        if((response.ContentType??"").StartsWith("text/",StringComparison.OrdinalIgnoreCase))
                            throw new IOException(L.T("Вместо установщика получена веб-страница."));
                        using(var input=response.GetResponseStream())if(input.ReadByte()<0)throw new IOException(L.T("Сервер вернул пустой файл."));
                        return L.T("Файл доступен");
                }
            }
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
                    if(!TrayApp.TranslateValid(LocalFile))throw new IOException(L.T("Файл не соответствует релизу 1.8.3."));
                    return L.T("SHA-256 совпадает");
                case "embedded":
                    if(!(App.Id=="everything"?EverythingDark.EmbeddedValid():SoftbeamAdapter.EmbeddedValid()))throw new IOException(L.T("Повреждён встроенный файл."));
                    return L.T("SHA-256 совпадает");
                case "majorgeeks":return MiniBinSource.Probe(cancel);
                case "github":return Remote(TrayApp.TranslateUrl,cancel);
                case "direct":
                    try{return Remote(DirectInstall.Url(App.Id),cancel);}
                    catch(WebException e){
                        cancel.ThrowIfCancellationRequested();
                        if(!NetworkOnly(e)||Pick!="auto"||!Alternative)throw;
                        return "WinGet · "+CheckWinget(Package,false,cancel);
                    }
                case "winget":return CheckWinget(Package,false,cancel);
                case "msstore":return CheckWinget(Package,true,cancel);
                case "store-page":return TrayApp.Registered("Microsoft.WindowsStore_8wekyb3d8bbwe")?L.T("Магазин установлен"):L.T("Через браузер");
                default:throw new IOException(L.T("Нельзя проверить источник."));
            }
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Diagnostics;
using System.Threading;
using System.Linq;
using Microsoft.Win32;
using System.Security.Cryptography;

namespace Clicknwin {
    internal static class DirectInstall {
        internal static readonly TrayApp[] Browsers={
            new TrayApp("chrome","Google Chrome","Браузер Google","cloud","chrome"),
            new TrayApp("firefox","Mozilla Firefox","Браузер Mozilla","cloud","firefox"),
            new TrayApp("edge","Microsoft Edge","Браузер Microsoft","cloud","msedge"),
            new TrayApp("cent","Cent Portable","Переносной Cent Browser 5.3.1184.79","cloud","chrome")
        };
        internal static bool Browser(string id){return id=="cent"||id=="edge"||id=="chrome"||id=="firefox";}
        static string CentFolder {get{return Path.Combine(Platform.UserStore,"Programs","Cent Portable");}}
        static bool CentLayout(string dir){
            return File.Exists(Path.Combine(dir,"chrome.exe")) && File.Exists(Path.Combine(dir,"5.3.1184.79","cbportable")) &&
                File.Exists(Path.Combine(dir,"5.3.1184.79","chrome.dll"));
        }
        internal const string FirefoxFamily="Mozilla.Firefox_n80bbvh6b1yt2";
        internal static string Locate(string id){
            if(id=="cent")return CentLayout(CentFolder)?Path.Combine(CentFolder,"chrome.exe"):null;
            var exe=id=="firefox"?"firefox.exe":id=="chrome"?"chrome.exe":"msedge.exe";
            var product=id=="firefox"?@"Mozilla Firefox":id=="chrome"?@"Google\Chrome\Application":@"Microsoft\Edge\Application";
            foreach(var root in new[]{Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}){
                string dir=Environment.GetFolderPath(root);if(String.IsNullOrEmpty(dir))continue;
                string file=Path.Combine(dir,product,exe);
                if(File.Exists(file))return file;
            }
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}){
                using(var reg=hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+exe)){
                    var s=reg==null?null:reg.GetValue(null) as string;
                    if(String.IsNullOrWhiteSpace(s))continue;
                    string path=Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));
                    if(path.Length>3 && path[1]==':' && path[2]=='\\'&& Path.GetFileName(path).Equals(exe,StringComparison.OrdinalIgnoreCase)&&File.Exists(path))return path;
                }
            }
            return null;
        }
        internal static TrayInfo BrowserInfo(TrayApp x){
                var info=new TrayInfo{App=x};
                try{info.Path=x.Locate(null);}catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
                if(x.Id=="firefox" && info.Path==null){
                    info.IsStore=TrayApp.Registered(FirefoxFamily);
                    info.RunningPath=x.RunningFile();
                    if(!info.IsStore&&x.Accepts(info.RunningPath))info.Path=info.RunningPath;
                }
                return info;
        }
        internal static TrayInfo[] ReadPrograms(){
            return new[]{new TrayInfo{App=TrayApp.Find,Path=Platform.Exe}}.Concat(
                TrayStartup.Read().Where(i=>i.App.Id!="everything")).Concat(Browsers.Select(BrowserInfo)).ToArray();
        }
        internal static string Url(string id){
            switch(id){
                case "firefox":return "https://download.mozilla.org/?product=firefox-latest-ssl&os=win64&lang=ru";
                case "chrome":return "https://dl.google.com/chrome/install/latest/chrome_installer.exe";
                case "edge":return "https://go.microsoft.com/fwlink/?linkid=2109047&Channel=Stable&language=ru&brand=M100";
                case "cent":return "https://static.centbrowser.com/win_stable/5.3.1184.79/centbrowser_5.3.1184.79_x64_portable.exe";
                case "rgb":return "https://codeberg.org/OpenRGB/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.msi";
                case "everything":return "https://community.chocolatey.org/api/v2/package/Everything/1.4.11032";
                default:throw new ArgumentException(L.T("Нет прямой ссылки для этого приложения."));
            }
        }
        internal static void Verify(string id,string file){
            string expected;
            switch(id){
                case "firefox":
                    RuntimeInstaller.VerifyPublisher(file,"Mozilla Corporation");
                    if(!String.Equals(FileVersionInfo.GetVersionInfo(file).ProductName,"Firefox",StringComparison.OrdinalIgnoreCase))
                        throw new IOException(L.T("Ожидался установщик Mozilla Firefox."));
                    return;
                case "chrome":RuntimeInstaller.VerifyPublisher(file,"Google LLC");return;
                case "edge":RuntimeInstaller.VerifyMicrosoft(file);return;
                case "cent":expected="5BF4C47D9F55AB19B3357C71C6608465C2369794E66BF7D3AE6EAD6CAA3581BE";break;
                case "everything":expected="C42EFAD041D4C0BB4D4AC97AE7CBE89F153EC1FE078772392E749C7F5D5282D3";break;
                case "rgb":expected="A4CE48A5E1532750AD4F5248424D42F7F2C710775CEE88DB070CCDB63C549CAA";break;
                default:throw new ArgumentException();
            }
            if(id=="everything")RuntimeInstaller.VerifyPublisher(file,"voidtools PTY LTD");
            using(var f=File.OpenRead(file))using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")!=expected)throw new IOException(L.T("Контрольная сумма файла не совпала. Установка остановлена."));
            }
        }
        // Only the original publisher-signed installer is taken from the archive.
        static void FetchEverything(string url,string file){
            string package=file+".zip";
            try{
                Download(url,package);
                using(var data=File.OpenRead(package))
                using(var archive=new ZipArchive(data,ZipArchiveMode.Read)){
                    var entry=archive.Entries.SingleOrDefault(x=>x.FullName.Replace('\\','/')=="tools/Everything-1.4.1.1032.x64-Setup.exe");
                    if(entry==null||entry.Length!=1998736)throw new IOException(L.T("Состав пакета Everything изменился."));
                    using(var input=entry.Open())using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        byte[] buffer=new byte[32768];int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0){
                            if(output.Length+n>entry.Length)throw new InvalidDataException();
                            output.Write(buffer,0,n);
                        }
                    }
                }
                TrayApp.SetWebOrigin(file,url);
            }finally{if(File.Exists(package))File.Delete(package);}
        }
        internal static void Download(string url,string file){
            var req=(HttpWebRequest)WebRequest.Create(url);req.Timeout=30000;req.ReadWriteTimeout=35000;
            req.UserAgent="clicknwin/0.12";req.MaximumAutomaticRedirections=6;
            using(var res=(HttpWebResponse)req.GetResponse()){
                if(res.ResponseUri.Scheme!="https"||res.StatusCode!=HttpStatusCode.OK)throw new IOException(L.T("Не удалось получить установщик по HTTPS."));
                using(var input=res.GetResponseStream())using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] data=new byte[65536];int count;
                    while((count=input.Read(data,0,data.Length))>0){
                        if(output.Length+count>300L*1024*1024)throw new IOException(L.T("Слишком большой файл."));
                        output.Write(data,0,count);
                    }
                    if(output.Length==0 || res.ContentLength>0&&res.ContentLength!=output.Length)throw new IOException(L.T("Загрузка прервалась."));
                }
            }
            TrayApp.SetWebOrigin(file,url);
        }
        internal static string Fetch(string id,string folder){
            string url=Url(id);Platform.EnsureNormal(folder);Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,id+"-"+Guid.NewGuid().ToString("N")+(id=="rgb"?".msi":".exe"));
            try{if(id=="everything")FetchEverything(url,file);else Download(url,file);Verify(id,file);return file;}
            catch{if(File.Exists(file))File.Delete(file);throw;}
        }
        internal static void UnpackCent(string file,string target){
            Platform.EnsureNormal(target);
            if(Directory.Exists(target)||File.Exists(target))throw new IOException(L.T("Папка Cent Portable занята. Выберите готовую копию через «Указать путь к программе»."));
            var stage=Path.Combine(Path.GetDirectoryName(target),"cent-"+Guid.NewGuid().ToString("N"));
            Platform.EnsureNormal(stage);
            using(var locked=File.OpenRead(file)){
                Verify("cent",file);
                Directory.CreateDirectory(stage);
                Platform.Command("tar.exe","-xf "+Platform.Quote(file)+" -C "+Platform.Quote(stage)).Checked();
                if(!CentLayout(stage))throw new IOException(L.T("Не удалось проверить распакованные файлы Cent."));
                TrayApp.SetWebOrigin(Path.Combine(stage,"chrome.exe"),Url("cent"));
                Directory.Move(stage,target);
            }
        }
        internal static string Install(string id){
            bool browser=Browser(id);
            var app=browser?Browsers.First(x=>x.Id==id):TrayApp.ById(id);
            if(browser && Locate(id)!=null)return app.Name+L.T(" уже установлен.");
            string file=Fetch(id,Path.Combine(Platform.UserStore,"Downloads"));
            try{
                var watch=id=="cent"?null:InstallationLedger.Begin(app.Name);
                if(id=="cent")UnpackCent(file,CentFolder);
                else using(var locked=File.OpenRead(file)){
                    Verify(id,file);
                    var start=id=="rgb"?new ProcessStartInfo(Platform.SystemExe("msiexec.exe"),"/i "+Platform.Quote(file)+" /passive /norestart"):new ProcessStartInfo(file);
                    if(id=="everything"||id=="firefox")start.Arguments="/S";
                    start.WorkingDirectory=Path.GetDirectoryName(file);start.UseShellExecute=true;
                    using(var p=Process.Start(start)){
                        if(p==null)throw new IOException(L.T("Windows не запустила установщик."));
                        p.WaitForExit();
                        if(p.ExitCode==1602||p.ExitCode==1223)throw new OperationCanceledException();
                        if(p.ExitCode!=0&&p.ExitCode!=3010)throw new IOException(L.T("Код завершения установщика ")+p.ExitCode+".");
                    }
                }
                for(int i=0;i<15;i++){
                    if((browser?Locate(id):app.Locate(app.RunningFile()))!=null){
                        if(watch!=null)watch.Finish();
                        return app.Name+L.T(" · установка подтверждена.");
                    }
                    Thread.Sleep(400);
                }
                throw new IOException(L.T("Файлы ")+app.Name+L.T(" не найдены после установки. Проверьте путь или обновите список клавишей F5."));
            }finally{try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}

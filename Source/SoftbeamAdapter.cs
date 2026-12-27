using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Clicknwin {
    internal static class SoftbeamAdapter {
        const string Digest="B285C9A9BBE6ECA2504F1F77795AF963512B646D44BEA2660089BE26ABB43113";
        internal const string Version="1.2.4";
        static readonly Lazy<byte[]> Embedded=new Lazy<byte[]>(()=>Platform.Resource("Softbeam.exe"));
        internal static string Sidecar {get{return Path.Combine(Path.GetDirectoryName(Platform.Exe),"Source","Libraries","Softbeam.exe");}}
        internal static string Target {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Softbeam","Softbeam.exe");}}
        static string Hash(byte[] bytes){
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","");
        }
        internal static bool EmbeddedValid(){return Hash(Embedded.Value)==Digest;}
        internal static bool Valid(string path){
            return File.Exists(path)&&new FileInfo(path).Length==Embedded.Value.Length && Hash(File.ReadAllBytes(path))==Digest;
        }
        internal static bool CopyName(string path){
            if(!Regex.IsMatch(Path.GetFileName(path),@"^Softbeam ?\([0-9]{1,6}\)\.exe$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return false;
            try{return FileVersionInfo.GetVersionInfo(path).ProductName=="Softbeam";}
            catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        internal static bool Old(string path){
            if(String.IsNullOrEmpty(path)||!File.Exists(path))return false;
            var v=FileVersionInfo.GetVersionInfo(path);
            return v.ProductName=="Softbeam" && new System.Version(v.FileMajorPart,v.FileMinorPart,v.FileBuildPart)<new System.Version(Version);
        }
        internal static string Extract(string path){
            Platform.EnsureNormal(path);
            if(Valid(path))return path;
            if(File.Exists(path))throw new IOException(L.T("Файл Softbeam.exe уже существует. Выберите установленную копию через «Указать EXE»."));
            var content=Embedded.Value;
            if(Hash(content)!=Digest)throw new IOException(L.T("Повреждён встроенный Softbeam."));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string staging=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var output=new FileStream(staging,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(content,0,content.Length);output.Flush(true);}
                if(!Valid(staging))throw new IOException(L.T("Не удалось проверить сохранённый Softbeam."));
                File.Move(staging,path);
            }finally{if(File.Exists(staging))File.Delete(staging);}
            if(!Valid(path))throw new IOException(L.T("Не удалось проверить сохранённый Softbeam."));
            return path;
        }
        internal static string Install(){
            var path=Target;
            if(File.Exists(path)&&!Valid(path))path=Path.Combine(Platform.UserStore,"Softbeam",Version,"Softbeam.exe");
            TrayApp.ById("beam").Remember(Extract(path));
            return "Softbeam "+Version+L.T(" установлен. Нажмите «Открыть».");
        }
        // Same update identity as the independent Softbeam application.
        const string ReleaseKey="RUNTMSAAAADE1x0HuhXEv4nKE/RCzYTzfo4B3S90ZAmxUYk2/OYrC7F6HVTGs5f2eys+3kNxDyfk7TyywJa8DGqNss4GHWEO";
        internal static bool VerifyRelease(Stream stream,byte[] proof,StoreRelease release){
            if(release==null||release.Key!="beam"||proof==null||proof.Length!=64||!release.Setup.Verified(stream))return false;
            using(var sigBytes=new MemoryStream(proof))if(!release.Proof.Verified(sigBytes))return false;
            stream.Position=0;
            using(var key=CngKey.Import(Convert.FromBase64String(ReleaseKey),CngKeyBlobFormat.EccPublicBlob))
            using(var verifier=new ECDsaCng(key))using(var sha=SHA256.Create())
                return verifier.VerifyHash(sha.ComputeHash(stream),proof);
        }
        internal static string InstallRelease(StoreRelease release,CancellationToken cancel){
            if(release==null||release.Key!="beam")throw StoreRelease.BadData();
            cancel.ThrowIfCancellationRequested();
            if(release.PreferBundle)throw new IOException(release.Summary+" · "+PortableRelease.Text(
                "Выбери версию из комплекта, чтобы избежать отката.","Choose the bundled version to prevent a downgrade.",
                "请选择内置版本以免降级。","Wähle die mitgelieferte Version, um ein Downgrade zu vermeiden.",
                "Choisissez la version intégrée pour éviter une rétrogradation.","Elige la versión incluida para evitar una versión anterior."));
            string folder=Path.Combine(Platform.UserStore,"Softbeam",release.Version.ToString());
            string target=Path.Combine(folder,"Softbeam.exe");
            Platform.EnsureNormal(target);Directory.CreateDirectory(folder);
            string staging=Path.Combine(folder,Guid.NewGuid().ToString("N")+".exe"),proof=staging+".sig";
            try{
                release.Proof.Download(proof,cancel);
                release.Setup.Download(staging,cancel);
                byte[] sig=File.ReadAllBytes(proof);
                using(var guard=File.OpenRead(staging)){
                    if(!VerifyRelease(guard,sig,release))throw StoreRelease.BadData();
                    var info=FileVersionInfo.GetVersionInfo(staging);
                    if(info.ProductName!="Softbeam"||info.OriginalFilename!="Softbeam.exe"||
                       new System.Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart)!=release.Version)throw StoreRelease.BadData();
                }
                cancel.ThrowIfCancellationRequested();
                if(!File.Exists(target))File.Move(staging,target);
                using(var installed=File.OpenRead(target)){
                    if(!VerifyRelease(installed,sig,release))throw StoreRelease.BadData();
                    TrayApp.ById("beam").Remember(target);
                }
                return "Softbeam "+release.Version+L.T(" установлен. Нажмите «Открыть».");
            }finally{
                if(File.Exists(staging))File.Delete(staging);
                if(File.Exists(proof))File.Delete(proof);
            }
        }
        static bool Ready(){
            EventWaitHandle found;
            if(!EventWaitHandle.TryOpenExisting(@"Local\Softbeam.1.ready",out found))return false;
            using(found)return found.WaitOne(0);
        }
        internal static bool Exists(){
            EventWaitHandle found;
            if(!EventWaitHandle.TryOpenExisting(@"Local\Softbeam.1.show",out found))return false;
            found.Dispose();return true;
        }
        internal static string Failure(int code){
            if(code==3)return L.T("Открытая копия Softbeam не отвечает. Закройте её через значок в трее и повторите запуск.");
            string log=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Softbeam\startup.log");
            return (code==-1?L.T("Softbeam не подтвердил готовность за 12 секунд."):L.T("Softbeam завершился до открытия панели. Код ")+code+".")+
                (File.Exists(log)?L.T("\r\nЖурнал запуска: ")+log:L.T("\r\nПроверьте наличие .NET Framework 4.8 и доступ к папке приложения."));
        }
        static void Send(string path,string command){
            bool running=Exists();
            using(var proc=Process.Start(new ProcessStartInfo(path,"--"+command){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)})){
                if(proc==null)throw new IOException(L.T("Windows не запустила Softbeam."));
                var elapsed=Stopwatch.StartNew();
                while(elapsed.ElapsedMilliseconds<12000){
                    if(!running&&Ready()&&Exists())return;
                    if(proc.WaitForExit(100)){
                        if(proc.ExitCode!=0)throw new IOException(Failure(proc.ExitCode));
                        if(Ready()&&Exists())return;
                        if(!Exists())throw new IOException(Failure(0));
                        if(running)throw new IOException(L.T("Открыта прежняя версия Softbeam. Закройте её через значок в трее и снова нажмите «Открыть»."));
                        Thread.Sleep(100);
                    }
                }
                throw new IOException(Failure(-1));
            }
        }
        internal static string Command(string path,string command){
            if(command!="show" && command!="login-tray")throw new ArgumentException();
            if(!TrayApp.ById("beam").Accepts(path))throw new FileNotFoundException(L.T("Укажите файл Softbeam.exe."));
            if(Old(path))throw new IOException(L.T("Обновите Softbeam до версии ")+Version+".");
            Send(path,command);
            return L.T("Softbeam запущен.");
        }
    }
}

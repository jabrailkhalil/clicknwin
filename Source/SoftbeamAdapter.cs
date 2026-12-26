using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Clicknwin {
    internal static class SoftbeamAdapter {
        const string Digest="E888499247B9B0BEE7174444B36A45C2DE69A82FCEE8968E46390BD671D43DBA";
        internal const string Version="1.2.3";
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

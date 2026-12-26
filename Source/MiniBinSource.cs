using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Clicknwin {
    // MiniBin is never redistributed. The confirmed action downloads the original installer.
    internal static class MiniBinSource {
        const string Name="MiniBin-6.6.0.0-Setup.exe";
        const string Digest="5B4A0E1530237A6C13C483AB8852187F090EA386A8BDC59F58D0143E1D9CB57D";
        const int Size=104597;
        static byte[] ReadLimited(Stream input,int limit){
            using(var output=new MemoryStream()){
                var buf=new byte[16384];int n;
                while((n=input.Read(buf,0,buf.Length))>0){
                    if(output.Length+n>limit)throw new IOException(L.T("Слишком большой ответ сервера MiniBin."));
                    output.Write(buf,0,n);
                }
                return output.ToArray();
            }
        }
        static byte[] Get(string address,string referer){
            var req=(HttpWebRequest)WebRequest.Create(address);
            req.Timeout=req.ReadWriteTimeout=15000;
            req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            req.AllowAutoRedirect=false;
            req.UserAgent="clicknwin/0.12";
            if(referer!=null)req.Referer=referer;
            using(var response=(HttpWebResponse)req.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK)throw new IOException(L.T("Сервер MiniBin недоступен."));
                using(var stream=response.GetResponseStream())return ReadLimited(stream,1024*1024);
            }
        }
        static bool Valid(Stream file){
            using(var hash=SHA256.Create())return file.Length==Size&&BitConverter.ToString(hash.ComputeHash(file)).Replace("-","")==Digest;
        }
        internal static byte[] Unpack(byte[] zip){
            using(var stream=new MemoryStream(zip))
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)){
                if(archive.Entries.Count!=1 || archive.Entries[0].FullName!=Name || archive.Entries[0].Length!=Size)
                    throw new InvalidDataException(L.T("Состав архива MiniBin изменился."));
                using(var input=archive.Entries[0].Open()){
                    var bytes=ReadLimited(input,Size);
                    using(var file=new MemoryStream(bytes))if(!Valid(file))throw new InvalidDataException(L.T("Контрольная сумма MiniBin не совпала."));
                    return bytes;
                }
            }
        }
        internal static string Probe(System.Threading.CancellationToken cancel){
            for(int i=1;i<=2;i++){
                cancel.ThrowIfCancellationRequested();
                try{
                    string page="https://www.majorgeeks.com/mg/getmirror/minibin,"+i+".html";
                    string url=Mirror(page);cancel.ThrowIfCancellationRequested();
                    Unpack(Get(url,page));return L.T("SHA-256 совпадает");
                }catch(WebException){if(i==2)throw;}
            }
            throw new IOException(L.T("Сервер MiniBin недоступен."));
        }
        static string Mirror(string page){
            string url=Regex.Match(Encoding.UTF8.GetString(Get(page,null)),@"https://files[0-9]+\.majorgeeks\.com/[a-z0-9]+/appearance/minibin\.zip").Value;
            if(url=="")throw new IOException(L.T("Зеркало MiniBin изменилось."));
            return url;
        }
        internal static string Fetch(string folder){
            string path=Path.Combine(folder,Name);
            Platform.EnsureNormal(path);Directory.CreateDirectory(folder);
            if(File.Exists(path))using(var existing=File.OpenRead(path))if(Valid(existing)){
                TrayApp.SetWebOrigin(path,"https://www.majorgeeks.com/files/details/minibin.html");return path;
            }
            Exception error=null;
            for(int mirror=1;mirror<=2;mirror++){
                string page="https://www.majorgeeks.com/mg/getmirror/minibin,"+mirror+".html";
                try{
                    string url=Mirror(page);
                    byte[] data=Unpack(Get(url,page));
                    string part=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
                    try{
                        using(var f=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(data,0,data.Length);
                        TrayApp.SetWebOrigin(part,url);
                        if(File.Exists(path))File.Replace(part,path,null);else File.Move(part,path);
                        TrayApp.SetWebOrigin(path,url);
                    }finally{if(File.Exists(part))File.Delete(part);}
                    return path;
                }catch(Exception e){error=e;}
            }
            throw new IOException(L.T("Не удалось получить MiniBin с MajorGeeks. ")+error.Message);
        }
        internal static string Install(){
            var file=Fetch(Path.Combine(Platform.UserStore,"Downloads"));
            using(var guard=File.OpenRead(file)){
                if(!Valid(guard))throw new InvalidDataException(L.T("Установщик MiniBin изменился."));
                using(var p=Process.Start(new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)})){
                    if(p==null)throw new IOException(L.T("Не удалось запустить установщик MiniBin."));
                    p.WaitForExit();if(p.ExitCode!=0)throw new IOException(L.T("Установка MiniBin не завершена."));
                }
            }
            var app=TrayApp.ById("bin");
            if(app.Locate(app.RunningFile())==null)throw new IOException(L.T("MiniBin не найден. Если выбрана другая папка, укажите MiniBin.exe в свойствах программы."));
            return L.T("MiniBin установлен.");
        }
    }
}

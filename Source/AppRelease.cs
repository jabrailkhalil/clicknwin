using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace Clicknwin {
    internal static class AppRelease {
        internal const string Releases="https://github.com/jabrailkhalil/clicknwin/releases/";
        const string Pin="AB623BCAB117CF0AC9A0701FE9DF2CA7BFB1DCFFB81A74C7610E20D647AF784E";
        const string Index="SHA256SUMS.txt",Zip="clicknwin-portable.zip",Installer="clicknwin-setup.msi";
        const string NewZip="cliknwin-portable.zip",NewInstaller="cliknwin-setup.msi";
        const string ReleasePage="https://api.github.com/repos/jabrailkhalil/clicknwin/releases?per_page=100";
        static readonly string[] Files={"cliknwin.Search.exe","ExplorerTAP.dll","ExplorerTAP-LICENSE.md","ExplorerTAP-2026.4-source.zip","Jepri-Cursors-LICENSE.txt","cliknwin.exe"};
        internal static readonly Version Current=typeof(AppRelease).Assembly.GetName().Version;
        internal static string DisplayVersion{get{return Current.ToString(3)+(Current.Revision>0?" preview "+Current.Revision:"");}}
        internal static bool Installed{get{return File.Exists(Path.Combine(Platform.AppDir,"installed.txt"))&&!Platform.Portable;}}
        internal static string Package{get{return Installed?Installer:Zip;}}
        internal static bool OwnInstall(InstalledApp app){
            return Installed&&app.Msi&&Brand.IsProduct(app.Name)&&app.Vendor=="clickn.dev"&&
                String.Equals(app.Folder,Platform.AppDir,StringComparison.OrdinalIgnoreCase);
        }
        internal static InvalidDataException Invalid(){return new InvalidDataException(L.S("Подпись, версия или содержимое обновления не прошли проверку.","Update signature, version or contents failed verification.","更新签名、版本或内容验证失败。"));}
        static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");}
        static byte[] Fetch(string uri,int limit){
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent=Brand.UserAgent;request.Timeout=20000;request.ReadWriteTimeout=20000;
            request.MaximumAutomaticRedirections=5;
            if(uri==ReleasePage){
                request.AllowAutoRedirect=false;
                request.Accept="application/vnd.github+json";
                request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            }
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK||response.ResponseUri.Scheme!="https"||response.ContentLength>limit)throw Invalid();
                using(var input=response.GetResponseStream())using(var data=new MemoryStream()){
                    var buffer=new byte[65536];int n;
                    while((n=input.Read(buffer,0,buffer.Length))>0){if(data.Length+n>limit)throw Invalid();data.Write(buffer,0,n);}
                    return data.ToArray();
                }
            }
        }
        static Version StableTag(string tag){
            // Only canonical Windows release tags. Never strip a platform,
            // preview or architecture suffix to manufacture a download URL.
            if(String.IsNullOrEmpty(tag)||tag.Length>15||!Regex.IsMatch(tag,@"\Av(?:0|[1-9][0-9]{0,3})(?:\.(?:0|[1-9][0-9]{0,3})){2}\z"))return null;
            return new Version(tag.Substring(1)+".0");
        }
        static Version LatestTag(){
            var request=(HttpWebRequest)WebRequest.Create(Releases+"latest");
            request.Method="HEAD";request.UserAgent=Brand.UserAgent;
            request.Timeout=15000;request.MaximumAutomaticRedirections=4;
            using(var response=(HttpWebResponse)request.GetResponse()){
                string prefix=Releases+"tag/",uri=response.ResponseUri.AbsoluteUri;
                if(response.StatusCode!=HttpStatusCode.OK||!uri.StartsWith(prefix,StringComparison.Ordinal))throw Invalid();
                return StableTag(uri.Substring(prefix.Length));
            }
        }
        static object Field(JsonMap entry,string key){
            object value;
            return entry!=null&&entry.TryGetValue(key,out value)?value:null;
        }
        static bool WindowsName(string name,bool installed){
            return installed?(name==Installer||name==NewInstaller):(name==Zip||name==NewZip);
        }
        // The global latest release may be for macOS. Metadata only nominates
        // a Windows tag. It never supplies a download URL or a trusted digest.
        static Version WindowsRelease(string json,bool installed){
            if(String.IsNullOrWhiteSpace(json)||json.Length>6291456)throw Invalid();
            object[] entries;
            try{entries=new JavaScriptSerializer{MaxJsonLength=6291456,RecursionLimit=30}.DeserializeObject(json) as object[];}
            catch(ArgumentException){throw Invalid();}
            catch(InvalidOperationException){throw Invalid();}
            if(entries==null||entries.Length>100)throw Invalid();
            Version best=null;
            foreach(var entry in entries){
                var row=entry as JsonMap;
                string tag=Field(row,"tag_name") as string;
                var v=StableTag(tag);
                if(v==null||!Object.Equals(Field(row,"draft"),false)||!Object.Equals(Field(row,"prerelease"),false))continue;
                var assets=Field(row,"assets") as object[];
                if((Field(row,"html_url") as string)!=Releases+"tag/"+tag||assets==null||assets.Length>1000)throw Invalid();
                if(!assets.Any(f=>WindowsName(Field(f as JsonMap,"name") as string,installed)))continue;
                if(best==v)throw Invalid();
                if(best==null||v>best)best=v;
            }
            if(best==null)throw Invalid();
            return best;
        }
        internal static Version Latest(){
            // Keep normal checks independent of the anonymous API quota.
            // Require the publisher's signed Windows index even for notices.
            byte[] manifest,sig;
            try{
                var latest=LatestTag();
                if(latest!=null&&WindowsPackage(FetchIndex(latest,out manifest,out sig),Installed)!=null)return latest;
            }catch(WebException e){
                using(var response=e.Response as HttpWebResponse){
                    if(response==null||response.StatusCode!=HttpStatusCode.NotFound)throw;
                }
            }
            var candidate=WindowsRelease(new UTF8Encoding(false,true).GetString(Fetch(ReleasePage,6291456)),Installed);
            if(WindowsPackage(FetchIndex(candidate,out manifest,out sig),Installed)==null)throw Invalid();
            return candidate;
        }
        internal static string DownloadUrl(Version v,string file){return Releases+"download/v"+v.ToString(3)+"/"+file;}
        static byte[] Read(string path,int max){
            Platform.EnsureNormal(path);
            if(!File.Exists(path)||new FileInfo(path).Length>max)throw Invalid();
            return File.ReadAllBytes(path);
        }
        static Dictionary<string,string> VerifyIndex(byte[] manifest,byte[] signature,Version version){
            var cms=new SignedCms(new ContentInfo(manifest),true);
            cms.Decode(signature);
            if(!cms.Detached||cms.SignerInfos.Count!=1||cms.SignerInfos[0].DigestAlgorithm.Value!="2.16.840.1.101.3.4.2.1"||
                cms.SignerInfos[0].Certificate==null||Hash(cms.SignerInfos[0].Certificate.RawData)!=Pin)throw Invalid();
            cms.CheckSignature(true);
            return ParseIndex(manifest,version);
        }
        static Dictionary<string,string> ParseIndex(byte[] manifest,Version version){
            var expected=new Dictionary<string,string>();
            foreach(string raw in Encoding.ASCII.GetString(manifest).TrimEnd().Split('\n')){
                var match=Regex.Match(raw.TrimEnd('\r'),@"\A([a-f0-9]{64})  ([a-z0-9A-Z._-]+)\z");
                if(!match.Success||expected.ContainsKey(match.Groups[2].Value))throw Invalid();
                expected.Add(match.Groups[2].Value,match.Groups[1].Value.ToUpperInvariant());
            }
            string hash;
            if(!expected.TryGetValue("version.txt",out hash)||hash!=Hash(Encoding.ASCII.GetBytes(version.ToString(3)+"\n")))throw Invalid();
            return expected;
        }
        static string WindowsPackage(Dictionary<string,string> expected,bool installed){
            string legacy=installed?Installer:Zip,renamed=installed?NewInstaller:NewZip;
            return expected.ContainsKey(renamed)?renamed:expected.ContainsKey(legacy)?legacy:null;
        }
        static void VerifyFile(Dictionary<string,string> expected,byte[] file,string name){
            string digest;
            if(!(WindowsName(name,true)||WindowsName(name,false))||!expected.TryGetValue(name,out digest)||digest!=Hash(file))throw Invalid();
        }
        internal static void Verify(byte[] manifest,byte[] signature,byte[] file,string name,Version version){
            VerifyFile(VerifyIndex(manifest,signature,version),file,name);
        }
        internal static void CheckSearchClosed(string root){
            using(var self=Process.GetCurrentProcess()){
                foreach(string file in new[]{Brand.CurrentExe,Brand.PreviousExe})
                foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file)))using(p){
                    if(p.Id==self.Id)continue;
                    try{
                        if(String.Equals(p.MainModule.FileName,Path.Combine(root,file),StringComparison.OrdinalIgnoreCase))
                            throw new IOException(L.S("Закройте дополнительные окна cliknwin и Search и повторите обновление.","Close other cliknwin and Search windows and retry the update.","请关闭其他 cliknwin 和搜索窗口，然后重试更新。"));
                    }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                }
            }
            foreach(string file in new[]{Brand.SearchExe,Brand.PreviousSearchExe,"ClickNSearch.exe"})
                CheckLauncherClosed(Path.Combine(root,file));
        }
        static void CheckLauncherClosed(string path){
            if(!File.Exists(path))return;
            Platform.EnsureNormal(path);
            try{using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){}}
            catch(IOException){
                throw new IOException(L.S("Закройте отдельное окно Search и повторите обновление.","Close the standalone Search window and retry the update.","请关闭独立搜索窗口，然后重试更新。"));
            }
            foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))using(p){
                try{if(String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))
                    throw new IOException(L.S("Закройте отдельное окно Search и повторите обновление.","Close the standalone Search window and retry the update.","请关闭独立搜索窗口，然后重试更新。"));}
                catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
        }
        static void ValidateSet(string root,Version version){
            bool oldNames=!File.Exists(Path.Combine(root,Brand.CurrentExe));
            foreach(var name in oldNames?new[]{Brand.PreviousExe,Brand.PreviousSearchExe}:new[]{Brand.CurrentExe,Brand.SearchExe}){
                var path=Path.Combine(root,name);Platform.EnsureNormal(path);
                Version actual;
                if(!File.Exists(path)||!Version.TryParse(FileVersionInfo.GetVersionInfo(path).FileVersion,out actual)||actual!=version)throw Invalid();
            }
        }
        static Dictionary<string,string> FetchIndex(Version version,out byte[] manifest,out byte[] sig){
            manifest=Fetch(DownloadUrl(version,Index),4096);
            sig=Fetch(DownloadUrl(version,Index+".p7s"),32768);
            return VerifyIndex(manifest,sig,version);
        }
        static byte[] FetchVerified(Version version,out string name,out byte[] manifest,out byte[] sig){
            var expected=FetchIndex(version,out manifest,out sig);
            name=WindowsPackage(expected,Installed);
            if(name==null)throw Invalid();
            var bytes=Fetch(DownloadUrl(version,name),48000000);
            VerifyFile(expected,bytes,name);
            return bytes;
        }
        internal static string DownloadOnly(Version version,string directory){
            if(version==null||version<Current)throw Invalid();
            if(String.IsNullOrEmpty(directory)||!Directory.Exists(directory))throw new DirectoryNotFoundException(directory);
            string name;
            byte[] manifest,sig;
            var bytes=FetchVerified(version,out name,out manifest,out sig);
            return SaveDownload(directory,Path.GetFileNameWithoutExtension(name)+"-"+version.ToString(3),Path.GetExtension(name),bytes);
        }
        static string SaveDownload(string directory,string stem,string ext,byte[] bytes){
            string temp=Path.Combine(directory,"clicknwin-"+Guid.NewGuid().ToString("N")+".tmp");
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                try{file.Write(bytes,0,bytes.Length);file.Flush(true);}
                catch{file.Dispose();File.Delete(temp);throw;}
            }
            try{
                for(int i=0;i<1000;i++){
                    string target=Path.Combine(directory,stem+(i==0?"":" ("+i+")")+ext);
                    if(File.Exists(target)){
                        try{
                            Platform.EnsureNormal(target);
                            if(new FileInfo(target).Length==bytes.Length&&Hash(Read(target,48000000))==Hash(bytes))return target;
                        }catch(IOException){}catch(UnauthorizedAccessException){}
                        continue;
                    }
                    try{File.Move(temp,target);return target;}
                    catch(IOException){if(!File.Exists(target))throw;}
                }
                throw new IOException(directory);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        internal static string Stage(Version version){
            if(version<=Current)throw Invalid();
            CheckSearchClosed(Platform.AppDir);
            string stage=Path.Combine(Platform.AppDir,".clicknwin-update");
            Platform.EnsureNormal(stage);Directory.CreateDirectory(stage);
            string name;
            // Reuse a verified download if the user reopened the window before restart.
            string helper=Path.Combine(stage,"apply.exe");
            try{
                if(File.Exists(helper)&&Encoding.ASCII.GetString(Read(Path.Combine(stage,"version.txt"),30))==version.ToString(3)
                    &&Hash(Read(helper,48000000))==Hash(Read(Platform.Exe,48000000))){
                    var expected=VerifyIndex(Read(Path.Combine(stage,Index),4096),Read(Path.Combine(stage,Index+".p7s"),32768),version);
                    name=WindowsPackage(expected,Installed);
                    if(name==null)throw Invalid();
                    VerifyFile(expected,Read(Path.Combine(stage,name),48000000),name);
                    return helper;
                }
            }catch(Exception error){Trace.TraceWarning(error.Message);}
            byte[] manifest,sig;
            var bytes=FetchVerified(version,out name,out manifest,out sig);
            Platform.AtomicWrite(Path.Combine(stage,Index),manifest);
            Platform.AtomicWrite(Path.Combine(stage,Index+".p7s"),sig);
            Platform.AtomicWrite(Path.Combine(stage,name),bytes);
            Platform.AtomicWrite(Path.Combine(stage,"version.txt"),Encoding.ASCII.GetBytes(version.ToString(3)));
            Platform.AtomicWrite(helper,File.ReadAllBytes(Platform.Exe));
            return helper;
        }
        internal static void ReplacePortable(string root,byte[] bundle,Version version){
            var payload=new Dictionary<string,byte[]>();
            using(var zip=new ZipArchive(new MemoryStream(bundle),ZipArchiveMode.Read)){
                foreach(string file in Files){
                    var e=zip.Entries.Single(x=>x.FullName==file);
                    if(e.Length<=0||e.Length>36000000)throw Invalid();
                    using(var s=e.Open())using(var b=new MemoryStream()){s.CopyTo(b);bool oldNames=!File.Exists(Path.Combine(root,Brand.CurrentExe))&&File.Exists(Path.Combine(root,Brand.PreviousExe));
                        string target=!oldNames?file:file==Brand.CurrentExe?Brand.PreviousExe:file==Brand.SearchExe?Brand.PreviousSearchExe:file;
                        payload.Add(target,b.ToArray());}
                }
            }
            var restored=new Dictionary<string,byte[]>();
            try{
                foreach(var pair in payload){
                    string path=Path.Combine(root,pair.Key);Platform.EnsureNormal(path);
                    var old=File.Exists(path)?Read(path,48000000):null;
                    if(old!=null&&Hash(old)==Hash(pair.Value))continue;
                    Platform.AtomicWrite(path,pair.Value);restored.Add(path,old);
                    if(Hash(File.ReadAllBytes(path))!=Hash(pair.Value))throw Invalid();
                }
                ValidateSet(root,version);
            }catch{
                foreach(var pair in restored){
                    if(pair.Value==null)File.Delete(pair.Key);else Platform.AtomicWrite(pair.Key,pair.Value);
                }
                throw;
            }
        }
        internal static int Apply(bool background){
            string restart=null;
            try{
                var stage=new DirectoryInfo(Platform.AppDir);
                if(stage.Name!=".clicknwin-update"||stage.Parent==null)throw Invalid();
                string root=stage.Parent.FullName;
                string exe=Path.Combine(root,Brand.CurrentExe);
                if(!File.Exists(exe))exe=Path.Combine(root,Brand.PreviousExe);
                if(Hash(Read(exe,48000000))!=Hash(Read(Platform.Exe,48000000)))throw Invalid();
                bool installed=File.Exists(Path.Combine(root,"installed.txt"))&&!File.Exists(Path.Combine(root,"portable.txt"));
                string v=Encoding.ASCII.GetString(Read(Path.Combine(stage.FullName,"version.txt"),30));
                Version version=StableTag("v"+v);if(version==null||version<=Current)throw Invalid();
                var expected=VerifyIndex(Read(Path.Combine(stage.FullName,Index),4096),Read(Path.Combine(stage.FullName,Index+".p7s"),32768),version);
                string name=WindowsPackage(expected,installed);
                if(name==null)throw Invalid();
                string file=Path.Combine(stage.FullName,name);
                using(var guard=File.OpenRead(file)){
                    byte[] data=Read(file,48000000);
                    VerifyFile(expected,data,name);
                    for(int i=0;;i++){
                        try{using(File.Open(exe,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}break;}
                        catch(IOException){if(i>120)throw;Thread.Sleep(150);}
                    }
                    restart=exe;
                    CheckSearchClosed(root);
                    if(installed){
                        using(var p=Process.Start(new ProcessStartInfo(Platform.SystemExe("msiexec.exe"),"/i "+Platform.Quote(file)+(background?" /quiet /norestart":" /passive /norestart")){UseShellExecute=true})){
                            p.WaitForExit();if(p.ExitCode==3010)return 0;if(p.ExitCode!=0)throw new IOException("Windows Installer · "+p.ExitCode);
                        }
                    }else ReplacePortable(root,data,version);
                }
                ValidateSet(root,version);
                Process.Start(new ProcessStartInfo(exe,background?Shell.TrayCommand:""){UseShellExecute=true,WorkingDirectory=root});return 0;
            }catch(Exception e){
                if(background){
                    try{
                        if(restart!=null&&Hash(Read(restart,48000000))==Hash(Read(Platform.Exe,48000000))){
                            Platform.AtomicWrite(Path.Combine(Platform.AppDir,"failed.txt"),Encoding.UTF8.GetBytes(e.GetBaseException().Message));
                            Process.Start(new ProcessStartInfo(restart,Shell.TrayCommand){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(restart)});
                        }
                    }catch(Exception error){Trace.TraceError(error.Message);}
                    return 1;
                }
                System.Windows.MessageBox.Show(e.GetBaseException().Message+"\n"+Releases,Shell.UpdateTitle);
                return 1;
            }
        }
        internal static string LastFailure(){
            string stage=Path.Combine(Platform.AppDir,".clicknwin-update");
            if(!Directory.Exists(stage))return null;
            Platform.EnsureNormal(stage);
            string failure=Path.Combine(stage,"failed.txt");
            if(!File.Exists(failure))return null;
            string detail=Encoding.UTF8.GetString(Read(failure,32768));
            File.Delete(failure);
            return detail;
        }
        internal static void ClearStage(){
            string stage=Path.Combine(Platform.AppDir,".clicknwin-update");
            try{
                if(!Directory.Exists(stage))return;
                Platform.EnsureNormal(stage);
                // Only retire a completed stage belonging to this release.
                if(Encoding.ASCII.GetString(Read(Path.Combine(stage,"version.txt"),30))!=Current.ToString(3))return;
                foreach(string file in new[]{"apply.exe",Index,Index+".p7s",Installer,Zip,NewInstaller,NewZip,"failed.txt","version.txt"}){
                    var path=Path.Combine(stage,file);Platform.EnsureNormal(path);File.Delete(path);
                }
                Directory.Delete(stage,false);
            }catch(Exception){}
        }
    }
}

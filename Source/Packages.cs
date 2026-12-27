using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Clicknwin {
    internal class OfficialPackage {
        internal readonly string Name,Url,Hash;
        internal OfficialPackage(string name,string url,string hash){Name=name;Url=url;Hash=hash;}
        internal static readonly string Cache=Path.Combine(Platform.MachineStore,"Packages");
        internal string PathInCache {get{return Path.Combine(Cache,Name);}}
        internal bool Valid(string path){
            if(!File.Exists(path))return false;
            using(var f=File.OpenRead(path))using(var sha=SHA256.Create()){
                if(!BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").Equals(Hash,StringComparison.OrdinalIgnoreCase))return false;
            }
            RuntimeInstaller.VerifyMicrosoft(path);return true;
        }
        internal string Ensure(){
            Platform.EnsureNormal(PathInCache);Directory.CreateDirectory(Cache);
            if(Valid(PathInCache))return PathInCache;
            string part=Path.Combine(Cache,Guid.NewGuid().ToString("N")+".exe");
            try{
                string portable=Path.Combine(Path.GetDirectoryName(Platform.Exe),"Packages",Name);
                if(File.Exists(portable))File.Copy(portable,part,false);
                else{
                    try{
                        var req=(HttpWebRequest)WebRequest.Create(Url);req.Timeout=60000;req.ReadWriteTimeout=60000;
                        using(var response=(HttpWebResponse)req.GetResponse())using(var src=response.GetResponseStream())
                        using(var dest=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))src.CopyTo(dest);
                    }catch(WebException e){throw new IOException(L.T("Офлайн-копия ")+Name+L.T(" недоступна, загрузка с серверов Microsoft не удалась. ")+e.Message);}
                }
                if(!Valid(part))throw new IOException(L.T("Контрольная сумма пакета ")+Name+L.T(" не совпала. Установка остановлена."));
                if(File.Exists(PathInCache))File.Replace(part,PathInCache,null);else File.Move(part,PathInCache);
                return PathInCache;
            }finally{if(File.Exists(part))File.Delete(part);}
        }
    }
    internal static class Packages {
        internal static readonly Dictionary<string,string> Online=new Dictionary<string,string>{
            {"rgb","OpenRGB.OpenRGB"},{"everything","voidtools.Everything"},{"vs-install","Microsoft.VisualStudio.Community"},{"icaros","Xanashi.Icaros"}};
        static readonly OfficialPackage Net=new OfficialPackage("NDP481-Web.exe","https://go.microsoft.com/fwlink/?LinkId=2203304","05E9ADA305FD0013A6844E7657F06ED330887093E3DF59C11CB528B86EFA3FBF");
        static readonly OfficialPackage Repair=new OfficialPackage("NetFxRepairTool.exe","https://download.microsoft.com/download/2/b/d/2bde5459-2225-48b8-830c-ae19caf038f1/NetFxRepairTool.exe","4B8F1A54B8CAA28594D39C4628F6AD28EAF4A26D538BAB2F1EAB79E61199B142");
        internal static bool NetReady(){
            return Convert.ToInt32(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release",0))>=533320;
        }
        const string BaseVC="https://download.visualstudio.microsoft.com/download/pr/78d061c5-9ef3-42ab-98ed-3309d1095dc4/";
        const string X64="9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9";
        const string X86="7B0117E6E20E9E349029C000A8A2715A52CF37C15B6BB697B2908E8BC7066CDF";
        static readonly OfficialPackage VC64=new OfficialPackage("VC_redist.x64.exe",BaseVC+X64+"/VC_redist.x64.exe",X64);
        static readonly OfficialPackage VC86=new OfficialPackage("VC_redist.x86.exe",BaseVC+X86+"/VC_redist.x86.exe",X86);
        static readonly OfficialPackage DX=new OfficialPackage("directx_Jun2010_redist.exe","https://download.microsoft.com/download/8/4/a/84a35bf1-dafe-4ae8-82af-ad2ae20b6b14/directx_Jun2010_redist.exe","053F76DCBB28802E23341B6A787E3B0791C0FA5C8D4D011B1044172DBF89C73B");
        static readonly Version V14=new Version(14,52,37029,0);
        internal static Version VcVersion(string arch){
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
            using(var k=root.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\"+arch)){
                if(k==null||Convert.ToInt32(k.GetValue("Installed",0))!=1)continue;Version v;
                if(Version.TryParse(Convert.ToString(k.GetValue("Version","")).TrimStart('v','V'),out v))return v;
            }
            return null;
        }
        static int Silent(string path,string args,string cwd){
            using(var p=Process.Start(new ProcessStartInfo(path,args){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true})){
                p.WaitForExit();int code=p.ExitCode;
                if(code==1602 || code==1223)throw new OperationCanceledException();
                if(code!=0&&code!=3010&&code!=unchecked((int)0x80070666))throw new IOException(Path.GetFileName(path)+L.T(" завершился с кодом ")+code+" (0x"+code.ToString("X8")+").");
                return code;
            }
        }
        internal static bool IsManaged(string id){return id=="vc-install"||id=="vc-update"||id=="dx-install"||id=="packages-cache"||id=="net481"||id=="net-repair";}
        internal static string Run(string id){
            Platform.EnsureNormal(OfficialPackage.Cache);Directory.CreateDirectory(OfficialPackage.Cache);
            using(var guard=new FileStream(Path.Combine(OfficialPackage.Cache,"install.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                if(id=="net481" || id=="net-repair"){
                    bool repair=id=="net-repair";
                    if(!repair && NetReady())return L.T(".NET Framework 4.8.1 или новее уже установлен.");
                    string path=(repair?Repair:Net).Ensure();
                    int result=Silent(path,repair?"/q /n":"/quiet /norestart",OfficialPackage.Cache);
                    if(result==3010)return L.T("Для завершения нужна перезагрузка.");
                    if(repair && result!=0)throw new IOException(L.T("Код восстановления .NET Framework: ")+result+".");
                    if(!repair && !NetReady())throw new IOException(L.T("Установка .NET Framework не подтверждена."));
                    return repair?L.T("Средство восстановления .NET Framework завершилось с кодом 0."):L.T(".NET Framework 4.8.1 установлен.");
                }
                if(id=="packages-cache"){
                    return String.Join("\r\n",new[]{VC86,VC64,DX,Net,Repair}.Select(p=>{p.Ensure();return L.T("Проверен ")+p.Name;}))+
                        L.T("\r\n\r\nОфлайн-кэш: ")+OfficialPackage.Cache;
                }
                if(id=="vc-install"||id=="vc-update"){
                    var results=new List<string>();
                    foreach(string arch in new[]{"x86","x64"}){
                        var old=VcVersion(arch);
                        if(old!=null&&(id=="vc-install"||old>=V14)){results.Add(arch+L.T(" — уже установлен ")+old);continue;}
                        var package=arch=="x64"?VC64:VC86;string path=package.Ensure();
                        int code=Silent(path,"/install /quiet /norestart",OfficialPackage.Cache);
                        var actual=VcVersion(arch);if(actual==null||actual<V14)throw new IOException(L.T("Установщик завершился, но версия ")+arch+L.T(" в реестре не подтвердилась."));
                        results.Add(arch+L.T(" — установлен ")+actual+(code==3010?L.T(" · требуется перезагрузка"):""));
                    }
                    return "Microsoft Visual C++ v14\r\n"+String.Join("\r\n",results);
                }
                if(id!="dx-install")throw new ArgumentException(L.T("Неизвестный пакет."));
                string redist=DX.Ensure();
                string unpack=Path.Combine(OfficialPackage.Cache,"dx-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(unpack);
                try{
                    int extraction=Silent(redist,"/Q /T:"+Platform.Quote(unpack),OfficialPackage.Cache);
                    if(extraction!=0)throw new IOException(L.T("Не удалось распаковать DirectX."));
                    string setup=Path.Combine(unpack,"DXSETUP.exe");
                    RuntimeInstaller.VerifyMicrosoft(setup);
                    int code=Silent(setup,"/silent",unpack);
                    if(code!=0&&code!=3010)throw new IOException(L.T("Код DirectX Setup: ")+code);
                    return L.T("DirectX Setup применил пакет June 2010. Код ")+code+"."+(code==3010?L.T(" Windows запросила перезагрузку."):"");
                }finally{
                    Platform.EnsureNormal(unpack);
                    if(String.Equals(Path.GetDirectoryName(Path.GetFullPath(unpack)),OfficialPackage.Cache,StringComparison.OrdinalIgnoreCase)){
                        foreach(string f in Directory.GetFiles(unpack))File.Delete(f);
                        Directory.Delete(unpack,false);
                    }
                }
            }
        }
        internal static string Winget(string id){return WithInstallLock(()=>InstallSelection(id));}
        // The installer can finish asynchronously on the next boot. Never run the
        // same installer twice in this process while its registration is pending.
        static readonly HashSet<string> restartPending=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal static bool PendingRestart(string id){lock(restartPending)return restartPending.Contains(id);}
        internal static bool NeedsRestart(int code){
            return code==3010||code==unchecked((int)0x8A150109)||code==unchecked((int)0x8A15010B);
        }
        internal static void MarkRestart(string id){lock(restartPending)restartPending.Add(id);}
        internal static string AwaitingRestart{get{return L.S("Ожидает перезагрузки","Pending restart","等待重启");}}
        internal static void CheckRestartFailure(int code){
            if(code==unchecked((int)0x8A15010A))
                throw new IOException(L.S("Перезагрузите компьютер и повторите установку.","Restart your computer and try installing again.","请重启电脑，然后重新安装。"));
        }
        internal static bool ValidPackageId(string id){
            // Catalog/profile values are identifiers only, never options or installer paths.
            return !String.IsNullOrEmpty(id)&&System.Text.RegularExpressions.Regex.IsMatch(id,
                @"\A(?:[A-Za-z0-9][A-Za-z0-9_.+\-]{1,179}|msstore:[A-Za-z0-9]{12})\z");
        }
        internal static string NamedPackage(string package,CancellationToken cancel=default(CancellationToken)){
            cancel.ThrowIfCancellationRequested();
            if(!ValidPackageId(package))throw new InvalidDataException(package);
            return WithInstallLock(()=>InstallWithWinget(package,cancel));
        }
        internal static T WithInstallLock<T>(Func<T> install){
            Directory.CreateDirectory(Platform.UserStore);
            string path=Path.Combine(Platform.UserStore,"winget-install.lock");Platform.EnsureNormal(path);
            FileStream guard;
            try{guard=new FileStream(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);}
            catch(IOException e){if((e.HResult&65535)==32)throw new IOException(L.T("В другом окне Click’n’Win уже выполняется установка."));throw;}
            using(guard)return install();
        }
        static string InstallSelection(string id){
            if(DirectInstall.Browser(id))return DirectInstall.Install(id);
            if(id=="vc-legacy"){
                var lines=new List<string>();var errors=new List<string>();
                foreach(string year in new[]{"2005","2008","2010","2012","2013"})foreach(string arch in new[]{"x86","x64"}){
                    string p="Microsoft.VCRedist."+year+"."+arch;
                    try{InstallWithWinget(p);lines.Add(year+" "+arch+L.T(" — установлен"));}
                    catch(Exception ex){errors.Add(p+" — "+ex.Message);}
                }
                string text=String.Join("\r\n",lines.Concat(errors));if(errors.Count>0)throw new IOException(text);return text;
            }
            string package;
            if(!Online.TryGetValue(id,out package))throw new ArgumentException(L.T("Неизвестное приложение."));
            return InstallWithWinget(package);
        }
        internal static bool HasWinGet(){
            try{return File.Exists(WinGetPath());}catch(FileNotFoundException){return false;}
        }
        internal static string WinGetPath(){
            string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WindowsApps\winget.exe");
            if(!File.Exists(exe))throw new FileNotFoundException(L.T("В этой учётной записи недоступен WinGet. Установите «Установщик приложений» из Microsoft Store."));
            return exe;
        }
        internal static string InstallWithWinget(string package,CancellationToken cancel=default(CancellationToken)){
            cancel.ThrowIfCancellationRequested();
            if(!ValidPackageId(package))throw new InvalidDataException(package);
            string requested=package;
            if(PendingRestart(requested))return AwaitingRestart;
            string source=package.StartsWith("msstore:",StringComparison.Ordinal)?"msstore":"winget";
            if(source=="msstore")package=package.Substring(8);
            string exe=WinGetPath();
            string query="list --exact --id "+package+" --source "+source+" --disable-interactivity --accept-source-agreements";
            var before=ReadWinget(exe,query,cancel);
            cancel.ThrowIfCancellationRequested();
            if(before.Code==0&&ProgramUpdateInfo.PackagePresent(before.Text,package,source,null))
                return L.T("Уже установлено: ")+package+".\r\n"+before.Text.Trim();
            if(before.Code!=unchecked((int)0x8A150014))throw new IOException(L.T("WinGet не смог проверить пакет ")+package+".\r\n"+before.Text);
            string args="install --exact --id "+package+" --source "+source+" --no-upgrade --silent --disable-interactivity --accept-package-agreements --accept-source-agreements";
            var watch=source=="winget"?InstallationLedger.Begin(package):null;
            cancel.ThrowIfCancellationRequested();
            var result=RunWinget(exe,args);
            CheckRestartFailure(result.Code);
            if(NeedsRestart(result.Code)){
                MarkRestart(requested);
                if(watch!=null)watch.Finish();
                return AwaitingRestart;
            }
            if(result.Code!=0 && result.Code!=unchecked((int)0x8A15002B))throw new IOException("WinGet ("+result.Code.ToString("X8")+").\r\n"+result.Text);
            var installed=ReadWinget(exe,query,CancellationToken.None);
            if(installed.Code!=0||!ProgramUpdateInfo.PackagePresent(installed.Text,package,source,null))
                throw new IOException(L.T("WinGet не подтвердил наличие пакета.\r\n")+installed.Text);
            if(watch!=null)watch.Finish();
            return installed.Text.Trim();
        }
        internal static List<string> ManagedApps(){
            string exe=WinGetPath();Directory.CreateDirectory(Platform.UserStore);
            string temp=Path.Combine(Platform.UserStore,"installed-"+Guid.NewGuid().ToString("N")+".json");
            try{
                RunWinget(exe,"export --output "+Platform.Quote(temp)+" --source winget --disable-interactivity").Checked();
                using(var f=File.OpenRead(temp))using(var xml=JsonReaderWriterFactory.CreateJsonReader(f,XmlDictionaryReaderQuotas.Max)){
                    return XDocument.Load(xml).Descendants("PackageIdentifier").Select(e=>e.Value).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n).ToList();
                }
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        internal static string Uninstall(string package){
            if(!System.Text.RegularExpressions.Regex.IsMatch(package,@"\A[A-Za-z0-9][A-Za-z0-9_.+\-]{0,180}\z"))throw new IOException(L.T("Недопустимый идентификатор пакета."));
            string result=RunWinget(WinGetPath(),"uninstall --id "+package+" --exact --source winget --silent --disable-interactivity").Checked();
            if(ManagedApps().Contains(package,StringComparer.OrdinalIgnoreCase))throw new IOException(L.T("Пакет всё ещё зарегистрирован: ")+package+"\r\n"+result);
            return L.T("Пакет удалён: ")+package+".";
        }
        internal static CommandResult RunWinget(string exe,string args){
            return RunWingetCore(exe,args,null);
        }
        // Only a read-only list/show child started here can be interrupted. An
        // installer already running must finish, including its post-check.
        internal static CommandResult ReadWinget(string exe,string args,CancellationToken token){
            if(!args.StartsWith("list ",StringComparison.Ordinal)&&!args.StartsWith("show ",StringComparison.Ordinal))
                throw new ArgumentException("Expected a WinGet query.","args");
            token.ThrowIfCancellationRequested();
            return RunWingetCore(exe,args,token);
        }
        static CommandResult RunWingetCore(string exe,string args,CancellationToken? query){
            var si=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=Platform.SystemDir};
            using(var p=Process.Start(si)){
                var o=p.StandardOutput.ReadToEndAsync();var e=p.StandardError.ReadToEndAsync();
                if(query.HasValue){
                    var elapsed=Stopwatch.StartNew();
                    while(!p.WaitForExit(200)||!Task.WaitAll(new Task[]{o,e},200)){
                        if(!query.Value.IsCancellationRequested&&elapsed.Elapsed.TotalSeconds<90)continue;
                        try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                        query.Value.ThrowIfCancellationRequested();
                        throw new TimeoutException(L.S("WinGet не ответил. Повторите проверку.","WinGet timed out. Try again.","WinGet 响应超时。请重试。"));
                    }
                    query.Value.ThrowIfCancellationRequested();
                }else{
                    p.WaitForExit();Task.WaitAll(o,e);
                }
                return new CommandResult{Code=p.ExitCode,Text=o.Result+"\r\n"+e.Result};
            }
        }
    }
}


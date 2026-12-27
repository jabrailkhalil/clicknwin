using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace Clicknwin {
    // A Chrome or Edge PWA has its own per-user registration, but shares
    // a signed executable, a profile and an install directory with the browser.
    // Never use the desktop application cleanup pipeline for these records.
    internal static class UninstallWebApp {
        internal static bool IsEntry(InstalledApp app){
            return !app.Store&&(
                (app.Command??"").IndexOf("--uninstall-app-id",StringComparison.OrdinalIgnoreCase)>=0||
                (app.Icon??"").IndexOf(@"\Web Applications\_crx_",StringComparison.OrdinalIgnoreCase)>=0);
        }
        internal static string Label{get{return L.S("Веб-приложение","Web app","Web 应用");}}
        const string Profile=@"(?<profile>Default|Profile [1-9][0-9]{0,5})";
        // Chromium quotes either the entire switch or its value for a profile
        // containing spaces. No URLs, custom data directories or extra flags.
        static readonly Regex Command=new Regex(
            @"\A(?:""(?<file>[^""]+)""|(?<file>[^""]+?\.exe)) +"+
            @"(?:""--profile-directory="+Profile+@"""|--profile-directory="""+Profile+@"""|--profile-directory=(?<profile>Default)) +"+
            @"--uninstall-app-id=(?<id>[a-p]{32})\z",RegexOptions.CultureInvariant);
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static bool TrustedPath(string exe,string browser){
            foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}){
                string root=Environment.GetFolderPath(folder);
                if(root.Length!=0&&Same(exe,Path.Combine(root,browser,"Application",Path.GetFileName(exe))))return true;
            }
            return false;
        }
        // Chromium's GetUninstallStringKey uses the UTF-16 profile path followed
        // by the app ID, preserving case. MD5 here only reproduces its registry
        // key name. Windows verifies the publisher separately before launch.
        static string Registration(string profilePath,string appId){
            using(var md5=MD5.Create()){
                byte[] value=md5.ComputeHash(Encoding.Unicode.GetBytes(profilePath+appId));
                return BitConverter.ToString(value).Replace("-","").ToLowerInvariant();
            }
        }
        internal static ProcessStartInfo Plan(InstalledApp app){
            return PlanForProfile(app,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        }
        static ProcessStartInfo PlanForProfile(InstalledApp app,string local){
            if(app.Store||app.Machine||app.X86||app.Msi||app.History||String.IsNullOrEmpty(app.Command)||
               app.Command.Length>4096||String.IsNullOrWhiteSpace(app.Name)||String.IsNullOrEmpty(app.Id))return null;
            var parsed=Command.Match(app.Command);
            if(!parsed.Success)return null;
            string exe=parsed.Groups["file"].Value;
            string leaf=Path.GetFileName(exe);
            bool edge=Same(leaf,"msedge.exe")||Same(leaf,"msedge_proxy.exe");
            if(!edge&&!Same(leaf,"chrome.exe")&&!Same(leaf,"chrome_proxy.exe"))return null;
            string browser=edge?@"Microsoft\Edge":@"Google\Chrome";
            if(!TrustedPath(exe,browser)||!UninstallCatalog.ValidLocal(exe))return null;
            string company=edge?"Microsoft Corporation":"Google LLC";
            if(!Same(app.Vendor,browser)&&!Same(app.Vendor,company)&&!Same(app.Vendor,app.Name))return null;
            if(String.IsNullOrWhiteSpace(local))return null;
            string profile=parsed.Groups["profile"].Value,appId=parsed.Groups["id"].Value;
            string home=Path.Combine(local,browser,"User Data",profile);
            if(!Same(app.Id,Registration(home,appId)))return null;

            // Require an independent registration for this app in exactly the
            // same browser profile. A friendly app name alone is not unique.
            int index;
            string icon=UninstallIcons.Parse(app.Icon,out index);
            if(icon==null||index!=0||!Same(Path.GetExtension(icon),".ico")||
               !Same(Path.GetDirectoryName(icon),Path.Combine(home,"Web Applications","_crx_"+appId)))return null;
            string expected=app.Name;
            foreach(char c in Path.GetInvalidFileNameChars())expected=expected.Replace(c,'_');
            if(!Same(Path.GetFileNameWithoutExtension(icon),expected))return null;
            Platform.EnsureNormal(icon);
            Platform.EnsureNormal(exe);
            if(!File.Exists(icon)||!File.Exists(exe))return null;
            RuntimeInstaller.VerifyPublisher(exe,company);
            var info=FileVersionInfo.GetVersionInfo(exe);
            if(!Same(info.OriginalFilename,leaf)||!Same(info.ProductName,edge?"Microsoft Edge":"Google Chrome"))return null;

            string flag="--profile-directory="+profile;
            string args=(profile=="Default"?flag:Platform.Quote(flag))+" --uninstall-app-id="+appId;
            return new ProcessStartInfo(exe,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)};
        }
        static string Browser(ProcessStartInfo plan){
            return Path.GetFileName(plan.FileName).StartsWith("msedge",StringComparison.OrdinalIgnoreCase)?"Microsoft Edge":"Google Chrome";
        }
        internal static Sheet Confirm(Window owner,InstalledApp app,ProcessStartInfo plan){
            string profile=Command.Match(app.Command).Groups["profile"].Value;
            string title=L.S("Удалить ","Uninstall ","卸载 ")+app.Name+"?";
            var prompt=new Sheet(owner,title,L.S(
                "Браузер удалит только это веб-приложение. Если появится запрос, подтвердите удаление в браузере.",
                "The browser will uninstall only this web app. If prompted, confirm the removal in the browser.",
                "浏览器只会卸载此 Web 应用。如果浏览器显示提示，请确认卸载。"));
            var row=V.Grid(35,-1);
            V.At(row,V.Icon("\uE774",20,"Accent"));
            V.At(row,V.Stack(V.Text(Browser(plan),14,"Ink",true),
                V.Text(L.S("Профиль","Profile","个人资料")+" · "+profile,13,"Muted")),1);
            prompt.Body.Children.Add(V.Box(row,"Canvas",8,10));
            var cancel=prompt.ActionButton(L.T("Отмена"),false,false);cancel.IsDefault=true;cancel.IsCancel=true;
            var remove=prompt.ActionButton(L.S("Удалить","Uninstall","卸载"),true,true);
            V.Name(remove,"uninstall-webapp-confirm",remove.Content+" · "+app.Name);
            return prompt;
        }
        // A running browser hands the command to its existing process. Its
        // helper's exit code cannot tell us whether the user confirmed.
        internal static async Task<bool> WaitForRemoval(Func<bool> registered,int attempts,int delay){
            for(int i=0;i<attempts;i++){
                if(!registered())return true;
                await Task.Delay(delay);
            }
            return !registered();
        }
        internal static Task<bool> Remove(InstalledApp app,ProcessStartInfo requested){
            if(requested==null||!app.WebApp)throw UninstallCatalog.Changed();
            // Derive the path again from the record, never from a caller's
            // ProcessStartInfo. Hold the verified image through CreateProcess.
            var parsed=Command.Match(app.Command);
            if(!parsed.Success)throw UninstallCatalog.Changed();
            string path=parsed.Groups["file"].Value;
            if(path!=requested.FileName||!UninstallCatalog.ValidLocal(path))throw UninstallCatalog.Changed();
            Platform.EnsureNormal(path);
            using(var guard=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                var fresh=UninstallCatalog.Plan(app);
                if(fresh==null||fresh.FileName!=requested.FileName||fresh.Arguments!=requested.Arguments||
                   !app.Same(UninstallCatalog.Lookup(app)))throw UninstallCatalog.Changed();
                using(var process=Process.Start(fresh)){
                    if(process==null)throw new IOException(Label);
                }
            }
            return WaitForRemoval(()=>UninstallCatalog.Present(app),80,400);
        }
    }
}

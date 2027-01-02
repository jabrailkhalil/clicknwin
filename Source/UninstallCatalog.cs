using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Windows.Management.Deployment;
using Windows.ApplicationModel;

namespace Clicknwin {
    internal sealed class InstalledApp {
        internal string Name,Vendor,Version,Id,Command,Folder,Icon,Date,Package,Family;
        internal System.Windows.Media.Imaging.BitmapSource Image;
        internal string Logo;
        internal string[] CacheBefore;
        internal MsiFootprint Footprint;
        internal List<RemovalTraces.Binding> Bindings;
        internal List<RemovalTraces.ProductProfile> Profiles;
        internal List<StartupRow> RunBefore;
        internal bool Machine,X86,Msi,History,AutoClean,Recorded,ArtReady;
        internal long Size;
        internal bool Store {get{return Package!=null;}}
        internal bool WebApp {get{return UninstallWebApp.IsEntry(this);}}
        internal string Source {get{return Store?"Microsoft Store / MSIX":WebApp?UninstallWebApp.Label:(Msi?"MSI":"Win32")+"  ·  "+
            (Machine?L.S("Все пользователи","All users","所有用户"):L.S("Мой профиль","My account","当前用户"))+(X86?"  ·  x86":"");}}
        internal string Key {get{return Store?Package:(Machine?"HKLM":"HKCU")+(X86?"32":"64")+"\\"+Id;}}
        internal bool Same(InstalledApp other){
            return other!=null&&other.Key==Key&&other.Name==Name&&other.Vendor==Vendor&&other.Version==Version&&other.Command==Command
                &&other.Folder==Folder&&other.Icon==Icon&&other.Msi==Msi;
        }
    }

    internal sealed class UninstallCatalog {
        internal readonly List<InstalledApp> Apps=new List<InstalledApp>();
        internal bool Partial,StorePartial;
        internal const string Branch=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        internal static RegistryKey Hive(bool machine,bool x86){
            return RegistryKey.OpenBaseKey(machine?RegistryHive.LocalMachine:RegistryHive.CurrentUser,x86?RegistryView.Registry32:RegistryView.Registry64);
        }
        static string Read(RegistryKey key,string name){
            string v=key.GetValue(name) as string;
            return v==null?"":v.Trim();
        }
        static InstalledApp FromKey(RegistryKey key,string id,bool machine,bool x86){
            if(key==null||Object.Equals(key.GetValue("SystemComponent"),1)||Object.Equals(key.GetValue("NoRemove"),1)||
               Read(key,"ParentKeyName")!=""||Read(key,"ReleaseType").EndsWith("Update",StringComparison.OrdinalIgnoreCase))return null;
            string name=Read(key,"DisplayName"),command=Read(key,"UninstallString");
            if(name.Length==0||command.Length==0||name.Length>512||name.Any(Char.IsControl))return null;
            Guid code;
            bool msi=Guid.TryParseExact(id,"B",out code)&&(Object.Equals(key.GetValue("WindowsInstaller"),1)||
                Regex.IsMatch(command,@"^""?(?:[A-Za-z]:\\Windows\\(?:System32|SysWOW64)\\)?msiexec(?:\.exe)?""?\s",RegexOptions.IgnoreCase));
            object kb=key.GetValue("EstimatedSize");
            var app=new InstalledApp{Name=name,Vendor=Read(key,"Publisher"),Version=Read(key,"DisplayVersion"),Id=id,
                Machine=machine,X86=x86,Msi=msi,Command=command,Folder=Read(key,"InstallLocation").Trim('"').TrimEnd('\\'),
                Icon=Read(key,"DisplayIcon"),Date=Read(key,"InstallDate"),Size=kb is int&&((int)kb)>0?(long)(int)kb*1024:0};
            RemovalTraces.InferInstallFolder(app);
            if(app.Date.Length!=8||!app.Date.All(Char.IsDigit))app.Date="";
            return app;
        }
        internal static InstalledApp Lookup(InstalledApp app){
            using(var h=Hive(app.Machine,app.X86))
            using(var k=h.OpenSubKey(Branch+"\\"+app.Id))return FromKey(k,app.Id,app.Machine,app.X86);
        }
        internal static bool Present(InstalledApp app){
            if(app.Store)return new PackageManager().FindPackagesForUser("").Any(p=>p.Id.Name==app.Id);
            using(var h=Hive(app.Machine,app.X86))
            using(var k=h.OpenSubKey(Branch+"\\"+app.Id))return k!=null;
        }
        internal static UninstallCatalog ReadAll(CancellationToken token){
            var result=Desktop(token);
            try{
                foreach(var p in new PackageManager().FindPackagesForUser("")){
                    token.ThrowIfCancellationRequested();
                    try{
                        if(!Removable(p))continue;
                        var v=p.Id.Version;
                        result.Apps.Add(new InstalledApp{Package=p.Id.FullName,Family=p.Id.FamilyName,Name=String.IsNullOrWhiteSpace(p.DisplayName)?p.Id.Name:p.DisplayName,
                            Id=p.Id.Name,Vendor=p.PublisherDisplayName??"",Version=v.Major+"."+v.Minor+"."+v.Build+"."+v.Revision,
                            Icon="",Date="",Folder="",Command=""});
                        try{var logo=p.Logo;if(logo!=null&&logo.IsFile)result.Apps.Last().Logo=logo.LocalPath;}catch(Exception){}
                    }catch(Exception){result.StorePartial=true;}
                }
            }catch(OperationCanceledException){throw;}catch(Exception){result.StorePartial=true;}
            foreach(var app in result.Apps){
                token.ThrowIfCancellationRequested();
                app.Recorded=InstallationLedger.Count(app)>=0;
            }
            return result;
        }
        static bool Removable(Package p){
            if(p.IsFramework||p.IsResourcePackage||p.IsBundle||p.IsDevelopmentMode||p.SignatureKind==PackageSignatureKind.System)return false;
            if(p.Id.Name=="Microsoft.DesktopAppInstaller"||p.Id.Name=="Microsoft.WindowsStore"||p.Id.Name=="Microsoft.StorePurchaseApp"||
               p.Id.Name=="Microsoft.SecHealthUI"||p.Id.Name.StartsWith("Microsoft.LanguageExperiencePack",StringComparison.OrdinalIgnoreCase)||
               p.Id.Name.StartsWith("MicrosoftWindows.",StringComparison.OrdinalIgnoreCase)||
               p.Id.Name.StartsWith("Microsoft.Windows.",StringComparison.OrdinalIgnoreCase))return false;
            return !p.InstalledLocation.Path.StartsWith(Platform.Win+"\\",StringComparison.OrdinalIgnoreCase);
        }
        internal static UninstallCatalog Desktop(CancellationToken token){
            var result=new UninstallCatalog();
            // The current user's Uninstall branch is shared by the 32/64 views on modern Windows.
            foreach(bool machine in new[]{false,true})foreach(bool x86 in new[]{false,true}){
                if(!machine&&x86)continue;
                try{
                    using(var h=Hive(machine,x86))using(var group=h.OpenSubKey(Branch)){
                        if(group==null)continue;
                        foreach(var id in group.GetSubKeyNames()){
                            token.ThrowIfCancellationRequested();
                            try{using(var key=group.OpenSubKey(id)){
                                var app=FromKey(key,id,machine,x86);
                                if(app!=null)result.Apps.Add(app);
                            }}catch(Exception){result.Partial=true;}
                        }
                    }
                }catch(OperationCanceledException){throw;}catch(Exception){result.Partial=true;}
            }
            return result;
        }
        internal static bool ValidLocal(string path){
            return !String.IsNullOrWhiteSpace(path)&&path.Length>3&&Char.IsLetter(path[0])&&path[1]==':'&&path[2]=='\\'&&
                path.IndexOf(':',2)<0&&path.IndexOfAny(new[]{'\0','\r','\n','"','/','*','?'})<0&&
                new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed&&Path.GetFullPath(path)==path;
        }
        // Never feed UninstallString to a shell, script interpreter or command-line splitter that probes partial paths.
        internal static ProcessStartInfo Plan(InstalledApp app){
            if(app.Store)return null;
            // Do not let a malformed browser registration reach the legacy
            // executable handler, even if its file name contains "setup".
            if(app.WebApp){
                try{return UninstallWebApp.Plan(app);}
                catch(Exception){return null;}
            }
            if(app.Msi){
                Guid code;if(!Guid.TryParseExact(app.Id,"B",out code))return null;
                return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),"/x "+code.ToString("B")+" /passive /norestart"){UseShellExecute=true};
            }
            try{
                string raw=app.Command;
                if(String.IsNullOrWhiteSpace(raw)||raw.IndexOfAny(new[]{'\0','\r','\n'})>=0)return null;
                var m=Regex.Match(raw,@"^(?:""([^""]+\.exe)""|([^""]+?\.exe))(?:\s+(.*))?$",RegexOptions.IgnoreCase);
                if(!m.Success)return null;
                string exe=m.Groups[1].Success?m.Groups[1].Value:m.Groups[2].Value;
                if(!ValidLocal(exe)||!File.Exists(exe)||exe.StartsWith(Platform.Win+"\\",StringComparison.OrdinalIgnoreCase))return null;
                string leaf=Path.GetFileNameWithoutExtension(exe);
                bool mozilla=leaf.Equals("helper",StringComparison.OrdinalIgnoreCase)&&app.Vendor=="Mozilla"&&
                    exe.Equals(app.Folder+@"\uninstall\helper.exe",StringComparison.OrdinalIgnoreCase);
                if(!mozilla&&!Regex.IsMatch(leaf,@"(?:unins|uninst|uninstall|remove|setup|installer|update|maintenance)",RegexOptions.IgnoreCase))return null;
                Platform.EnsureNormal(exe);
                return new ProcessStartInfo(exe,m.Groups[3].Value){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(exe)};
            }catch(Exception){return null;}
        }
        internal static async Task<bool> Remove(InstalledApp app,ProcessStartInfo command){
            if(app.Store){
                var pm=new PackageManager();
                if(!pm.FindPackagesForUser("").Any(p=>p.Id.FullName==app.Package&&Removable(p)))throw Changed();
                var op=pm.RemovePackageAsync(app.Package);
                while(op.Status==Windows.Foundation.AsyncStatus.Started)await Task.Delay(180);
                if(op.Status==Windows.Foundation.AsyncStatus.Canceled)throw new OperationCanceledException();
                var result=op.GetResults();
                if(result.ExtendedErrorCode!=null)throw new IOException(result.ErrorText,result.ExtendedErrorCode);
            }else{
                var now=Lookup(app);
                if(!app.Same(now))throw Changed();
                var fresh=Plan(now);
                if(fresh==null||command==null||fresh.FileName!=command.FileName||fresh.Arguments!=command.Arguments)throw Changed();
                if(now.WebApp)return await UninstallWebApp.Remove(now,fresh);
                app.Footprint=MsiFootprint.Capture(app);
                RemovalTraces.Capture(app);
                using(var p=Process.Start(fresh)){
                    if(p==null)return false;
                    if(!await Task.Run(()=>p.WaitForExit(45000)))return false;
                    if(p.ExitCode==1602||p.ExitCode==1223)throw new OperationCanceledException();
                    if(p.ExitCode!=0&&(!app.Msi||p.ExitCode!=3010))return false;
                }
            }
            for(int i=0;i<12;i++){
                if(!Present(app))return true;
                await Task.Delay(350);
            }
            return false;
        }
        internal static IOException Changed(){return new IOException(L.S("Данные изменились. Обновите список клавишей F5.","The data changed. Press F5 to refresh.","数据已更改，请按 F5 刷新。"));}
    }
}

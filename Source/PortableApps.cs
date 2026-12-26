using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class PortableApps {
        internal static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        internal static readonly string Pins=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        internal static IEnumerable<string> UserLinks(){
            yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            yield return Pins;
        }
        internal static IEnumerable<string> Links(string root,int depth){
            if(String.IsNullOrEmpty(root)||!Directory.Exists(root))yield break;
            string[] names,dirs;
            try{
                if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)yield break;
                names=Directory.GetFiles(root,"*.lnk");
                dirs=depth>0?Directory.GetDirectories(root):new string[0];
            }catch(IOException){yield break;}catch(UnauthorizedAccessException){yield break;}
            foreach(string path in names)yield return path;
            foreach(string dir in dirs)foreach(string path in Links(dir,depth-1))yield return path;
        }
        static bool LocalFile(string path){
            return !String.IsNullOrEmpty(path)&&path.Length>3&&path[1]==':'&&path[2]=='\\'&&
                path.IndexOfAny(Path.GetInvalidPathChars())<0&&File.Exists(path);
        }
        static string ReadTarget(string file){
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{return (string)link.TargetPath;}finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        internal static string Find(TrayApp app){
            if(app.Id=="ttb"||app.Id=="beam"||app.Id=="cent"||app.Id=="chrome")return null;
            foreach(string process in app.Processes){
                string name=process+".exe";
                foreach(string root in new[]{Path.GetDirectoryName(Platform.Exe),Path.Combine(Path.GetDirectoryName(Platform.Exe),"Portable"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"PortableApps"),
                    Path.Combine(Local,"Microsoft","WinGet","Links"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"scoop","apps",process,"current")}){
                    foreach(var path in new[]{Path.Combine(root,name),Path.Combine(root,process,name),Path.Combine(root,process+"Portable",name)})
                        if(LocalFile(path)&&app.Accepts(path))return app.NormalPath(path);
                }
            }
            if(app.Id=="everything"){
                foreach(string service in new[]{"Everything","Everything (1.5a)"}){
                    var line=(string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\"+service,"ImagePath",null);
                    if(String.IsNullOrEmpty(line))continue;
                    int stop=line.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
                    if(stop<0)continue;
                    var file=Environment.ExpandEnvironmentVariables(line.Substring(0,stop+4).Trim().Trim('"'));
                    if(LocalFile(file)&&app.Accepts(file))return app.NormalPath(file);
                }
            }
            foreach(string dir in UserLinks().Concat(new[]{Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)})){
                foreach(string link in Links(dir,dir.EndsWith("Programs",StringComparison.OrdinalIgnoreCase)?2:0)){
                    if(!app.Processes.Any(p=>Path.GetFileName(link).IndexOf(p,StringComparison.OrdinalIgnoreCase)>=0))continue;
                    try{
                        string path=ReadTarget(link);
                        if(LocalFile(path)&&app.Accepts(path))return app.NormalPath(path);
                    }catch(COMException){}catch(UnauthorizedAccessException){}catch(IOException){}
                }
            }
            return null;
        }
        const string ManagerHash="1352C2222D2D28DD1A8824334F16C0676DFE88CD7211DE873EC9B125F6782EC7";
        const string ManagerUrl="https://github.com/BluePointLilac/ContextMenuManager/releases/download/3.3.3.1/ContextMenuManager.NET.4.0.exe";
        internal static string Digest(byte[] bytes){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }
        static bool ValidManager(string file){
            if(!LocalFile(file)||new FileInfo(file).Length>12*1024*1024)return false;
            return Digest(File.ReadAllBytes(file))==ManagerHash;
        }
        static string ManagedPath {get{return Path.Combine(Platform.UserStore,@"Programs\ContextMenuManager\ContextMenuManager.exe");}}
        internal static string Manager(){
            foreach(var root in new[]{Path.Combine(Local,"Microsoft","WinGet"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WinGet")}){
                try{
                    string dir=Path.Combine(root,"Packages");
                    if(Directory.Exists(dir))foreach(var folder in Directory.GetDirectories(dir,"BluePointLilac.ContextMenuManager_*")){
                        string path=Path.Combine(folder,"ContextMenuManager.exe");
                        if(ValidManager(path))return path;
                    }
                    var linked=Path.Combine(root,"Links","ContextMenuManager.exe");
                    if(ValidManager(linked))return linked;
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return ValidManager(ManagedPath)?ManagedPath:null;
        }
        internal static string InstallManager(){
            var path=Manager();if(path!=null)return path;
            string issue=null;
            if(Packages.HasWinGet()){
                try{Packages.NamedPackage("BluePointLilac.ContextMenuManager");}catch(Exception e){issue=e.Message;}
                path=Manager();if(path!=null)return path;
            }
            var output=ManagedPath;Platform.EnsureNormal(output);
            if(File.Exists(output))throw new IOException(L.T("Файл в папке clicknwin отличается от версии 3.3.3.1. Проверьте ")+output);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            string temp=output+"."+Guid.NewGuid().ToString("N")+".download";
            try{
                DirectInstall.Download(ManagerUrl,temp);
                if(!ValidManager(temp))throw new IOException(L.T("Контрольная сумма ContextMenuManager не совпадает."));
                File.Move(temp,output);
                return Manager()??Missing();
            }catch(Exception e){throw new IOException((issue==null?"":"WinGet · "+issue+"\r\n")+"GitHub · "+e.Message);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        static string Missing(){throw new IOException(L.T("Файл ContextMenuManager не найден или отличается от выпуска 3.3.3.1."));}
        internal static bool OpenManager(){
            string file=Manager()??Missing();
            ManagerLanguage.Prepare(file);
            using(var self=Process.GetCurrentProcess()){
                bool open=false;
                foreach(var instance in Process.GetProcessesByName("ContextMenuManager")){
                    using(instance)try{if(instance.SessionId==self.SessionId)open=true;}catch(InvalidOperationException){}
                }
                if(open)return false;
            }
            Process.Start(new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)});
            return true;
        }
    }
}

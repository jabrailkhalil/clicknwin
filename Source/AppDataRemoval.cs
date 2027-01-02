using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Clicknwin {
    // Limit removal to our files. Programs, user downloads, live themes and their
    // restore state may still be in use after the MSI is removed.
    internal static class AppDataRemoval {
        static readonly string[] Settings={
            "store-favorites.txt","wheel-mode.txt","reviewed-removals.txt","ignored-updates.txt","clean-selection.txt","language.txt","journal.tsv","my-setup.json","search-key.txt","search-position.txt","search-layout.txt","keep-in-tray.txt",
            "background-services.txt","taskbar-style.txt","music-source.txt","music-launch.txt","music-excluded.txt","start-search.txt",
            "music-layout.txt","page-tips.txt","update-day.txt","latest-release.txt","skip-release.txt",
            "update-check.txt","download-only-release.txt","previews.lock","theme.lock","winget-install.lock","explorer-icons.xml.lock"
        };
        static IEnumerable<string> Paths(string root){
            foreach(var name in Settings)yield return Path.Combine(root,name);
            yield return Path.Combine(root,"Profiles","before.json");
            foreach(string name in new[]{"Install records","RemovedStartup","Registry backups"}){
                string dir=Path.Combine(root,name);
                if(!Directory.Exists(dir))continue;
                Platform.EnsureNormal(dir);
                if(name=="Registry backups"){
                    foreach(string backup in Directory.GetDirectories(dir)){
                        if(!Regex.IsMatch(Path.GetFileName(backup),@"^\d{4}-\d\d-\d\d_\d{6}-[a-f0-9]{8}$"))continue;
                        Platform.EnsureNormal(backup);
                        foreach(string file in Directory.GetFiles(backup))
                            if(Regex.IsMatch(Path.GetFileName(file),@"^\d{2,}\.reg$"))yield return file;
                    }
                }else foreach(string file in Directory.GetFiles(dir)){
                    if(Regex.IsMatch(Path.GetFileName(file),name=="Install records"?@"^[a-fA-F0-9]{64}\.txt$":@"^[a-f0-9]{32}\.(link|name)$"))
                        yield return file;
                }
            }
        }
        internal static void Recycle(IntPtr owner){
            string root=Platform.UserStore;
            if(!Directory.Exists(root))return;
            Platform.EnsureNormal(root);
            string bin=Path.Combine(root,Brand.DisplayName+"-"+Guid.NewGuid().ToString("N"));
            var moved=new List<string>();
            var folders=new HashSet<string>();
            try{
                foreach(var path in Paths(root).Where(File.Exists).ToArray()){
                    Platform.EnsureNormal(path);
                    string target=Path.Combine(bin,path.Substring(root.Length+1));
                    Platform.EnsureNormal(target);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Move(path,target);moved.Add(path);
                    for(var dir=Path.GetDirectoryName(path);dir!=root&&dir!=null;dir=Path.GetDirectoryName(dir))folders.Add(dir);
                }
                if(moved.Count>0&&!RecycleFile.Folder(owner,bin))throw new IOException(bin);
            }catch{
                foreach(var path in moved){
                    string target=Path.Combine(bin,path.Substring(root.Length+1));
                    if(File.Exists(target)&&!File.Exists(path))File.Move(target,path);
                }
                throw;
            }
            foreach(string dir in folders.OrderByDescending(x=>x.Length)){
                try{Platform.EnsureNormal(dir);Directory.Delete(dir,false);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        internal static void ForgetStartupBackups(RegistryKey user){
            using(var folder=user.OpenSubKey(@"Software\clicknwin\RemovedStartup",true)){
                if(folder==null)return;
                foreach(string id in folder.GetSubKeyNames()){
                    Guid token;if(!Guid.TryParseExact(id,"N",out token))continue;
                    using(var key=folder.OpenSubKey(id)){
                        if(key==null||key.SubKeyCount!=0||key.ValueCount!=2||!(key.GetValue("Name") is string)||
                           !(key.GetValue("Original",null,RegistryValueOptions.DoNotExpandEnvironmentNames) is string))continue;
                    }
                    folder.DeleteSubKey(id,false);
                }
            }
        }
    }
}

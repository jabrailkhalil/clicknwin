using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace Clicknwin {
    // Match the exact, registered product to a single Start menu entry. Do not
    // invoke an uninstall string, an icon's resource path or a guessed executable.
    internal static class StoreLaunch {
        // A registered portable may have no uninstall record. Only recognise a
        // known label paired with the exact local program, never a shortcut or
        // a guessed path. FindApps.Launch rechecks the shell item on each click.
        internal static bool Portable(string id,FindIndex.Hit hit){
            string exe;
            switch(id){
                case "zed.rainxch.githubstore":exe="Komi-Store.exe";break;
                case "chen08209.FlClash":exe="FlClash.exe";break;
                case "2dust.v2rayN":exe="v2rayN.exe";break;
                case "Spotify.Spotify":exe="Spotify.exe";break;
                case "Valve.Steam":exe="steam.exe";break;
                case "EpicGames.EpicGamesLauncher":exe="EpicGamesLauncher.exe";break;
                case "Telegram.TelegramDesktop":exe="Telegram.exe";break;
                default:return false;
            }
            if(hit==null||!hit.App||!(String.Equals(hit.Name,PackageShelf.ById(id).Name,StringComparison.OrdinalIgnoreCase)||
                    String.Equals(hit.Name,Alias(id),StringComparison.OrdinalIgnoreCase)))return false;
            foreach(var path in new[]{hit.AppId,hit.Path}){
                if(String.IsNullOrEmpty(path)||path.Length<4||path[1]!=':'||path[2]!='\\'||
                   !path.EndsWith("\\"+exe,StringComparison.OrdinalIgnoreCase))continue;
                try{if(UninstallCatalog.ValidLocal(path)&&File.Exists(path))return true;}
                catch(ArgumentException){}catch(NotSupportedException){}catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            }
            return false;
        }
        static string Alias(string package){
            switch(package){
                case "zed.rainxch.githubstore":return "Komi-Store";
                case "Telegram.TelegramDesktop":return "Telegram Desktop";
                case "Google.Chrome":return "Google Chrome";
                case "Microsoft.Edge":return "Microsoft Edge";
                case "Mozilla.Firefox":return "Mozilla Firefox";
                case "Microsoft.VisualStudioCode":return "Visual Studio Code";
                case "7zip.7zip":return "7-Zip File Manager";
                case "OBSProject.OBSStudio":return "OBS Studio (64bit)";
                case "VideoLAN.VLC":return "VLC media player";
                case "Brave.Brave":return "Brave";
                case "Microsoft.PowerToys":return "PowerToys";
                case "Spotify.Spotify":return "Spotify";
                case "Anomaly.OpenCode.Desktop":return "OpenCode";
                case "msstore:9NKSQGP7F2NH":return "WhatsApp";
                case "msstore:9NT1R1C2HH7J":return "ChatGPT Classic";
                case "Zoom.Zoom":return "Zoom Workplace";
                case "BluePointLilac.ContextMenuManager":return "ContextMenuManager";
                default:return null;
            }
        }
        internal static Dictionary<string,FindIndex.Hit> Match(IEnumerable<string> installed,IEnumerable<FindIndex.Hit> registered){
            var result=new Dictionary<string,FindIndex.Hit>(StringComparer.OrdinalIgnoreCase);
            var unique=new Dictionary<string,FindIndex.Hit>(StringComparer.OrdinalIgnoreCase);
            foreach(var entry in registered){
                if(!entry.App||String.IsNullOrWhiteSpace(entry.Name)||String.IsNullOrWhiteSpace(entry.Path))continue;
                FindIndex.Hit other;
                if(!unique.TryGetValue(entry.Name,out other))unique.Add(entry.Name,entry);
                else if(other!=null&&(!String.Equals(other.Path,entry.Path,StringComparison.OrdinalIgnoreCase)||
                        !String.Equals(other.AppId,entry.AppId,StringComparison.OrdinalIgnoreCase)))unique[entry.Name]=null;
            }
            foreach(string id in installed){
                var item=PackageShelf.ById(id);
                if(item==null)continue;
                var alias=Alias(item.Id);
                FindIndex.Hit entry,alternative=null;
                bool found=unique.TryGetValue(item.Name,out entry);
                if(alias!=null&&unique.TryGetValue(alias,out alternative)){
                    if(found&&entry!=alternative)continue;
                    entry=alternative;
                }
                if(entry==null)continue;
                // A packaged app can share its label with a desktop edition.
                // Match its actual package family even for WinGet-sourced apps.
                string appId=String.IsNullOrEmpty(entry.AppId)?entry.Path:entry.AppId;
                int separator=appId.IndexOf('!');
                if(separator>=0){
                    if(separator==0||separator==appId.Length-1||appId.LastIndexOf('!')!=separator||
                       PackageShelf.MatchFamily(appId.Substring(0,separator))!=item)continue;
                }else if(item.Source=="Microsoft Store")continue;
                else if(String.Equals(appId,"MSEdge",StringComparison.OrdinalIgnoreCase)&&item.Id!="Microsoft.Edge"||
                        String.Equals(appId,"Chrome",StringComparison.OrdinalIgnoreCase)&&item.Id!="Google.Chrome")continue;
                result[item.Id]=entry;
            }
            // One ambiguous shortcut must not open two different editions.
            var ambiguous=result.GroupBy(x=>x.Value.Path,StringComparer.OrdinalIgnoreCase)
                .Where(g=>g.Count()>1).SelectMany(g=>g.Select(x=>x.Key)).ToArray();
            foreach(string key in ambiguous)result.Remove(key);
            return result;
        }
    }
}

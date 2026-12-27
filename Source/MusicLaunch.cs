using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Text;
using Microsoft.Win32;

namespace Clicknwin {
    // Never use a session's free-form AUMID, track name or preference file
    // as a shell command. Only these two built-in choices are launchable.
    internal static class MusicLaunch {
        const string Modern="Microsoft.ZuneMusic_8wekyb3d8bbwe";
        const string SpotifyApp="SpotifyAB.SpotifyMusic_zpdnekdrzrea0";
        static string Settings{get{return Path.Combine(Platform.UserStore,"music-launch.txt");}}
        internal static string Name(bool spotify){return spotify?"Spotify":L.S("Медиаплеер Windows","Windows Media Player","Windows 媒体播放器");}
        internal static string ActionText(bool spotify){
            return L.S("Открыть ","Open ","打开 ")+Name(spotify);
        }
        internal static bool Preferred(){
            try{
                var file=new FileInfo(Settings);
                if(!file.Exists)return Target(true)!=null;
                if(file.Length>16)return false;
                Platform.EnsureNormal(file.FullName);
                return File.ReadAllText(file.FullName)=="spotify";
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        internal static void Save(bool spotify){
            Platform.AtomicWrite(Settings,Encoding.ASCII.GetBytes(spotify?"spotify":"windows"));
        }
        internal static string Target(bool spotify){
            try{return Resolve(spotify);}
            catch(System.Security.SecurityException){return null;}
            catch(UnauthorizedAccessException){return null;}
            catch(IOException){return null;}
        }
        static readonly object gate=new object();
        static readonly Task[] launches=new Task[2];
        // Never block the WPF dispatcher on activation of a Store app or a slow shell extension.
        internal static async Task Start(bool spotify){
            Task operation;int index=spotify?1:0;
            lock(gate){
                var pending=launches[index];
                if(pending!=null&&!pending.IsCompleted)operation=pending;
                else operation=launches[index]=Task.Run(()=>{
                    string path=Target(spotify);
                    if(path==null)throw new FileNotFoundException(Name(spotify));
                    if(Path.IsPathRooted(path)){
                        using(var child=Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false})){
                            if(child==null)throw new IOException(Name(spotify));
                        }
                    }else Platform.Open(path);
                });
            }
            if(await Task.WhenAny(operation,Task.Delay(5500))!=operation){
                // Reuse a still-running activation on a retry instead of spawning duplicates.
                Observe(operation);
                throw new TimeoutException(Name(spotify));
            }
            await operation;
        }
        static async void Observe(Task task){try{await task.ConfigureAwait(false);}catch{}}
        static string Resolve(bool spotify){
            if(spotify){
                var spotifyPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Spotify","Spotify.exe");
                if(Path.IsPathRooted(spotifyPath)&&File.Exists(spotifyPath))return spotifyPath;
                if(TrayApp.Registered(SpotifyApp))return @"shell:AppsFolder\"+SpotifyApp+"!Spotify";
                using(var key=Registry.ClassesRoot.OpenSubKey("spotify")){
                    if(key!=null&&key.GetValue("URL Protocol")!=null)return "spotify:";
                }
                return null;
            }
            if(TrayApp.Registered(Modern))return @"shell:AppsFolder\"+Modern+"!Microsoft.ZuneMusic";
            foreach(var root in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}){
                string dir=Environment.GetFolderPath(root);
                if(String.IsNullOrEmpty(dir))continue;
                string exe=Path.Combine(dir,@"Windows Media Player\wmplayer.exe");
                if(File.Exists(exe))return exe;
            }
            return null;
        }
    }
}

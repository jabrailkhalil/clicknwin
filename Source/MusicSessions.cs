using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Clicknwin {
    internal enum Transport { Previous, PlayPause, Next }
    internal sealed class MusicTrack {
        internal string Key,App,Title,Artist;
        internal bool Playing,CanBack,CanNext,CanPlay;
        internal BitmapSource Cover;
        internal Func<Transport,Task<bool>> Command;
        internal bool Allows(Transport command){
            return command==Transport.Previous?CanBack:command==Transport.Next?CanNext:CanPlay;
        }
        internal Task<bool> Send(Transport command){
            return Command!=null&&Allows(command)?Command(command):Task.FromResult(false);
        }
    }

    // Session choice and taskbar probing adapted from RDirven/TaskbarPlayer (MIT).
    // See Libraries/TaskbarPlayer-LICENSE.txt, also included as a resource.
    internal sealed class MusicSessions {
        Manager manager;
        string last,coverKey;
        BitmapSource artwork;
        // Use the OS WinMDs directly, so a separate Windows SDK isn't needed to build.
        static async Task<T> Wait<T>(IAsyncOperation<T> op){
            var timer=Stopwatch.StartNew();
            try{
                while(op.Status==AsyncStatus.Started){
                    if(timer.ElapsedMilliseconds>2200){op.Cancel();throw new TimeoutException();}
                    await Task.Delay(25).ConfigureAwait(false);
                }
                return op.GetResults();
            }finally{try{op.Close();}catch{}}
        }
        internal static string Clean(string value){
            if(String.IsNullOrWhiteSpace(value))return "";
            string s=new string(value.Take(180).Where(c=>!Char.IsControl(c)&&!(c>='\u202A'&&c<='\u202E')).ToArray()).Trim();
            return s.Length>0&&Char.IsHighSurrogate(s[s.Length-1])?s.Substring(0,s.Length-1):s;
        }
        internal static string Friendly(string app){
            string id=Clean(app),name=id.ToLowerInvariant();
            if(name.Contains("spotify"))return "Spotify";
            if(name.Contains("zunemusic"))return "Медиаплеер";
            if(name.Contains("firefox"))return "Firefox";
            if(name.Contains("msedge"))return "Microsoft Edge";
            if(name.Contains("chrome"))return "Chrome";
            if(name.Contains("yandex")&&name.Contains("music"))return "Яндекс Музыка";
            if(id.Length>=14&&id.All(Uri.IsHexDigit))return "Браузер или плеер";
            id=id.Split('\\','/').Last().Split('!','_').First();
            if(id.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))id=id.Substring(0,id.Length-4);
            return String.IsNullOrEmpty(id)?"Медиаплеер":id;
        }
        internal static MusicTrack Pick(IList<MusicTrack> all,string chosen,string current,string previous){
            return all.FirstOrDefault(x=>x.Key==chosen)??all.FirstOrDefault(x=>x.Key==current&&x.Playing)??
                all.FirstOrDefault(x=>x.Playing)??all.FirstOrDefault(x=>x.Key==previous)??
                all.FirstOrDefault(x=>x.Key==current)??all.FirstOrDefault();
        }
        async Task<BitmapSource> Cover(IRandomAccessStreamReference thumbnail){
            if(thumbnail==null)return null;
            try{
                using(var stream=await Wait(thumbnail.OpenReadAsync())){
                    if(stream.Size==0||stream.Size>2097152)return null;
                    using(var reader=new DataReader(stream.GetInputStreamAt(0))){
                        uint length=await Wait<uint>(reader.LoadAsync((uint)stream.Size));
                        if(length!=stream.Size)return null;
                        byte[] data=new byte[length];reader.ReadBytes(data);
                        using(var bytes=new MemoryStream(data,false)){
                            var image=new BitmapImage();image.BeginInit();image.StreamSource=bytes;
                            image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=84;image.DecodePixelHeight=84;
                            image.EndInit();image.Freeze();return image;
                        }
                    }
                }
            }catch{return null;}
        }
        static Task<bool> Send(Session session,Transport action){
            var p=session.GetPlaybackInfo();var c=p.Controls;
            if(action==Transport.Next)return c.IsNextEnabled?Wait(session.TrySkipNextAsync()):Task.FromResult(false);
            if(action==Transport.Previous)return c.IsPreviousEnabled?Wait(session.TrySkipPreviousAsync()):Task.FromResult(false);
            if(c.IsPlayPauseToggleEnabled)return Wait(session.TryTogglePlayPauseAsync());
            if(p.PlaybackStatus==Status.Playing)return c.IsPauseEnabled?Wait(session.TryPauseAsync()):Task.FromResult(false);
            return c.IsPlayEnabled?Wait(session.TryPlayAsync()):Task.FromResult(false);
        }
        internal async Task<MusicTrack[]> Read(string chosen){
            try{
                if(manager==null)manager=await Wait(Manager.RequestAsync());
                var current=manager.GetCurrentSession();string active=null;
                var all=new List<MusicTrack>();var sessions=new Dictionary<string,Session>();
                foreach(var session in manager.GetSessions()){
                    try{
                        var info=session.GetPlaybackInfo();var c=info.Controls;
                        if(info.PlaybackStatus==Status.Closed)continue;
                        string app=session.SourceAppUserModelId??"",key=app;int i=1;
                        while(sessions.ContainsKey(key))key=app+"#"+(++i);
                        bool playing=info.PlaybackStatus==Status.Playing;
                        var track=new MusicTrack{Key=key,App=Friendly(app),Playing=playing,
                            CanPlay=c.IsPlayPauseToggleEnabled||(playing?c.IsPauseEnabled:c.IsPlayEnabled),
                            CanBack=c.IsPreviousEnabled,CanNext=c.IsNextEnabled,Command=action=>Send(session,action)};
                        if(session==current)active=key;
                        all.Add(track);sessions.Add(key,session);
                    }catch(Exception){/* The source may have closed during enumeration. */}
                }
                if(active==null&&current!=null)try{active=current.SourceAppUserModelId;}catch{}
                MusicTrack first=Pick(all,chosen,active,last);
                if(first==null){last=coverKey=null;artwork=null;return new MusicTrack[0];}
                last=first.Key;all.Remove(first);all.Insert(0,first);
                try{
                    var meta=await Wait(sessions[first.Key].TryGetMediaPropertiesAsync());
                    first.Title=Clean(meta.Title);first.Artist=Clean(meta.Artist);
                    string k=first.Key+"\n"+first.Title+"\n"+first.Artist;
                    if(coverKey!=k){
                        artwork=await Cover(meta.Thumbnail);coverKey=k;
                    }
                    first.Cover=artwork;
                }catch(Exception){/* A player can support transport without publishing metadata. */}
                return all.ToArray();
            }catch{manager=null;throw;}
        }
    }
}

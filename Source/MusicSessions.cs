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
using Repeat=Windows.Media.MediaPlaybackAutoRepeatMode;
using Status=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Clicknwin {
    internal enum Transport { Previous, PlayPause, Next, Shuffle, Repeat }
    internal sealed class MusicTrack {
        internal string Key,SourceId,App,Title,Artist;
        internal bool Playing,CanBack,CanNext,CanPlay;
        internal bool CanShuffle,CanRepeat,Shuffled;
        internal int RepeatMode;
        internal double Duration,Position,Rate;
        internal DateTime Sample;
        internal Func<double,Task<bool>> Seek;
        internal double Elapsed(){
            double value=Position+(Playing&&Sample!=default(DateTime)?Math.Max(0,(DateTime.UtcNow-Sample).TotalSeconds)*Rate:0);
            return Math.Min(Duration,Math.Max(0,value));
        }
        internal BitmapSource Cover;
        internal Func<Transport,Task<bool>> Command;
        internal bool Allows(Transport command){
            if(command==Transport.Shuffle)return CanShuffle;
            if(command==Transport.Repeat)return CanRepeat;
            return command==Transport.Previous?CanBack:command==Transport.Next?CanNext:CanPlay;
        }
        internal Task<bool> Send(Transport command){
            return Command!=null&&Allows(command)?Command(command):Task.FromResult(false);
        }
    }

    // Session choice and taskbar probing adapted from RDirven/TaskbarPlayer (MIT).
    // See Libraries/TaskbarPlayer-LICENSE.txt, also included as a resource.
    internal sealed class MusicSessions {
        internal const string Exclusions="music-excluded.txt";
        internal static HashSet<string> Excluded(){return Choices.Load(Exclusions);}
        internal static bool ValidId(string id){return !String.IsNullOrWhiteSpace(id)&&id.Length<=180&&!id.Any(Char.IsControl);}
        internal static MusicTrack[] Allowed(IEnumerable<MusicTrack> tracks,HashSet<string> excluded){
            return tracks.Where(t=>!excluded.Contains(t.SourceId)).ToArray();
        }
        internal static async Task<string[]> Sources(){
            var manager=await Wait(Manager.RequestAsync());
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var session in manager.GetSessions()){
                try{string id=session.SourceAppUserModelId;if(ValidId(id))ids.Add(id);}catch{ /* Session ended. */ }
            }
            return ids.ToArray();
        }
        Manager manager;
        string last,coverKey;
        BitmapSource artwork;
        static Task<T> Wait<T>(IAsyncOperation<T> op){return WinOperation.Wait(op,2200);}
        internal static string Clean(string value){
            if(String.IsNullOrWhiteSpace(value))return "";
            string s=new string(value.Take(180).Where(c=>!Char.IsControl(c)&&!(c>='\u202A'&&c<='\u202E')).ToArray()).Trim();
            return s.Length>0&&Char.IsHighSurrogate(s[s.Length-1])?s.Substring(0,s.Length-1):s;
        }
        internal static string Friendly(string app){
            string id=Clean(app),name=id.ToLowerInvariant();
            if(name.Contains("spotify"))return "Spotify";
            if(name.Contains("zunemusic"))return L.T("Медиаплеер");
            if(name.Contains("firefox"))return "Firefox";
            if(name.Contains("msedge"))return "Microsoft Edge";
            if(name.Contains("chrome"))return "Chrome";
            if(name.Contains("yandex")&&name.Contains("music"))return L.T("Яндекс Музыка");
            if(id.Length>=14&&id.All(Uri.IsHexDigit))return L.T("Браузер или плеер");
            id=id.Split('\\','/').Last().Split('!','_').First();
            if(id.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))id=id.Substring(0,id.Length-4);
            return String.IsNullOrEmpty(id)?L.T("Медиаплеер"):id;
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
                            image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=168;image.DecodePixelHeight=168;
                            image.EndInit();image.Freeze();return image;
                        }
                    }
                }
            }catch{return null;}
        }
        static Task<bool> Send(Session session,Transport action){
            var p=session.GetPlaybackInfo();var c=p.Controls;
            if(action==Transport.Shuffle)return c.IsShuffleEnabled?Wait(session.TryChangeShuffleActiveAsync(!(p.IsShuffleActive??false))):Task.FromResult(false);
            if(action==Transport.Repeat){
                if(!c.IsRepeatEnabled)return Task.FromResult(false);
                var next=p.AutoRepeatMode==Repeat.List?Repeat.Track:p.AutoRepeatMode==Repeat.Track?Repeat.None:Repeat.List;
                return Wait(session.TryChangeAutoRepeatModeAsync(next));
            }
            if(action==Transport.Next)return c.IsNextEnabled?Wait(session.TrySkipNextAsync()):Task.FromResult(false);
            if(action==Transport.Previous)return c.IsPreviousEnabled?Wait(session.TrySkipPreviousAsync()):Task.FromResult(false);
            if(c.IsPlayPauseToggleEnabled)return Wait(session.TryTogglePlayPauseAsync());
            if(p.PlaybackStatus==Status.Playing)return c.IsPauseEnabled?Wait(session.TryPauseAsync()):Task.FromResult(false);
            return c.IsPlayEnabled?Wait(session.TryPlayAsync()):Task.FromResult(false);
        }
        static void Timeline(Session source,MusicTrack track){
            var info=source.GetPlaybackInfo();var controls=info.Controls;
            track.CanRepeat=controls.IsRepeatEnabled;
            track.RepeatMode=info.AutoRepeatMode==Repeat.List?1:info.AutoRepeatMode==Repeat.Track?2:0;
            track.CanShuffle=controls.IsShuffleEnabled;track.Shuffled=info.IsShuffleActive??false;
            var t=source.GetTimelineProperties();
            double length=(t.EndTime-t.StartTime).TotalSeconds;
            if(length<=0||length>604800)return;
            track.Duration=length;track.Position=(t.Position-t.StartTime).TotalSeconds;
            double rate=info.PlaybackRate??1;
            track.Rate=rate>=0&&rate<=16?rate:1;
            track.Sample=t.LastUpdatedTime.UtcDateTime;
            if(controls.IsPlaybackPositionEnabled){
                track.Seek=seconds=>{
                    var current=source.GetTimelineProperties();
                    if(!source.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled||current.StartTime!=t.StartTime||current.EndTime!=t.EndTime)return Task.FromResult(false);
                    var target=t.StartTime+TimeSpan.FromSeconds(Math.Max(0,Math.Min(length,seconds)));
                    if(t.MaxSeekTime>t.MinSeekTime)target=target<t.MinSeekTime?t.MinSeekTime:target>t.MaxSeekTime?t.MaxSeekTime:target;
                    return Wait(source.TryChangePlaybackPositionAsync(target.Ticks));
                };
            }
        }
        internal async Task<MusicTrack[]> Read(string chosen){
            try{
                if(manager==null)manager=await Wait(Manager.RequestAsync());
                var current=manager.GetCurrentSession();string active=null;
                var all=new List<MusicTrack>();var sessions=new Dictionary<string,Session>();
                var excluded=Excluded();
                foreach(var session in manager.GetSessions()){
                    try{
                        string app=session.SourceAppUserModelId??"",key=app;int i=1;
                        if(excluded.Contains(app))continue;
                        var info=session.GetPlaybackInfo();var c=info.Controls;
                        if(info.PlaybackStatus==Status.Closed)continue;
                        while(sessions.ContainsKey(key))key=app+"#"+(++i);
                        bool playing=info.PlaybackStatus==Status.Playing;
                        var track=new MusicTrack{Key=key,SourceId=app,App=Friendly(app),Playing=playing,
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
                try{Timeline(sessions[first.Key],first);}catch(Exception){/* Live streams may omit timing. */}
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

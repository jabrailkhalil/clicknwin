using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal static class Media {
        internal static readonly string[] Pictures={".png",".jpg",".jpeg",".bmp",".gif",".tiff",".tif",".webp",".avif"};
        internal static readonly string[] Movies={".mp4",".mkv",".mov",".avi",".m4v",".wmv",".webm",".mpg",".mpeg",".flv",".ts"};
        internal static readonly string[] Sounds={".mp3",".flac",".wav",".aac",".m4a",".ogg",".opus",".wma"};
        internal sealed class Preset {
            internal string Args,Extension;
            string name;
            internal string Name {get{return L.T(name);}set{name=value;}}
            internal Preset(string name,string ext,string args){Name=name;Extension=ext;Args=args;}
        }
        const string VideoCodec=" -c:v libx264 -preset fast -crf 22 -pix_fmt yuv420p -c:a aac -movflags +faststart";
        static Preset Scale(string name,string expression,string ext,bool video=false){
            return new Preset(name,ext,"-vf "+Platform.Quote(expression)+(video?VideoCodec:" -frames:v 1"));
        }
        internal static readonly Preset[] ImagePresets={
            new Preset("PNG · без потерь","png","-frames:v 1 -compression_level 9"),
            new Preset("JPEG · высокое качество","jpg","-frames:v 1 -q:v 2"),
            new Preset("WebP · без потерь","webp","-frames:v 1 -c:v libwebp -lossless 1"),
            new Preset("WebP · сжатие","webp","-frames:v 1 -c:v libwebp -quality 80"),
            Scale("PNG · 50 %","scale=ceil(iw*0.5):ceil(ih*0.5):flags=lanczos","png"),
            Scale("PNG · 70 %","scale=ceil(iw*0.7):ceil(ih*0.7):flags=lanczos","png"),
            Scale("PNG · 90 %","scale=ceil(iw*0.9):ceil(ih*0.9):flags=lanczos","png"),
            Scale("PNG · 200 %","scale=iw*2:ih*2:flags=lanczos","png"),
            Scale(L.T("PNG · до 256 пикселей"),"scale='min(256,iw)':'min(256,ih)':force_original_aspect_ratio=decrease","png"),
            Scale(L.T("PNG · до 512 пикселей"),"scale='min(512,iw)':'min(512,ih)':force_original_aspect_ratio=decrease","png"),
            Scale(L.T("PNG · до 1024 пикселей"),"scale='min(1024,iw)':'min(1024,ih)':force_original_aspect_ratio=decrease","png"),
            Scale(L.T("PNG · до 2048 пикселей"),"scale='min(2048,iw)':'min(2048,ih)':force_original_aspect_ratio=decrease","png"),
            new Preset("PNG · палитра 256 цветов","png","-filter_complex \"split[a][b];[a]palettegen[p];[b][p]paletteuse\" -frames:v 1")
        };
        internal static readonly Preset[] AudioPresets={
            new Preset("Звук MP3 · 192 кбит/с","mp3","-map 0:a:0 -vn -c:a libmp3lame -b:a 192k"),
            new Preset("Звук FLAC · без потерь","flac","-map 0:a:0 -vn -c:a flac"),
            new Preset("Звук WAV · PCM","wav","-map 0:a:0 -vn -c:a pcm_s16le"),
            new Preset("Звук AAC · 192 кбит/с","m4a","-map 0:a:0 -vn -c:a aac -b:a 192k")
        };
        internal static readonly Preset[] VideoPresets=new[]{
            Scale("MP4 · H.264","pad=ceil(iw/2)*2:ceil(ih/2)*2","mp4",true),
            Scale(L.T("MP4 · до 1080p"),"scale=-2:'min(1080,ceil(ih/2)*2)'","mp4",true),
            Scale(L.T("MP4 · до 720p"),"scale=-2:'min(720,ceil(ih/2)*2)'","mp4",true),
            Scale(L.T("MP4 · до 480p"),"scale=-2:'min(480,ceil(ih/2)*2)'","mp4",true),
            new Preset("MKV · без перекодирования","mkv","-c copy"),
            new Preset("WebM · VP9 и Opus","webm","-c:v libvpx-vp9 -b:v 0 -crf 34 -c:a libopus"),
            new Preset("GIF · первые 10 секунд","gif","-t 10 -vf \"fps=12,scale='min(iw,640)':-1\""),
            new Preset("Первый кадр · PNG","png","-frames:v 1")
        }.Concat(AudioPresets).ToArray();
        internal static Preset[] Formats(string path){
            var ext=Path.GetExtension(path).ToLowerInvariant();
            if(Pictures.Contains(ext))return ImagePresets;
            if(Movies.Contains(ext))return VideoPresets;
            if(Sounds.Contains(ext))return AudioPresets;
            throw new IOException(L.T("Этот формат не поддерживается."));
        }
        internal static string Tool(string name){
            string exe=name+".exe";
            foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}){
                foreach(string rel in new[]{@"Microsoft\WinGet\Links",@"WinGet\Links",name,Path.Combine(name,"bin"),Path.Combine("Programs",name)}){
                    string path=Path.Combine(root,rel,exe);if(File.Exists(path))return path;
                }
            }
            return null;
        }
        internal static string Run(string exe,string args,string directory,CancellationToken cancel){
            var ps=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=directory,
                RedirectStandardError=true,RedirectStandardOutput=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};
            cancel.ThrowIfCancellationRequested();
            using(var p=Process.Start(ps)){
                var e=p.StandardError.ReadToEndAsync();var o=p.StandardOutput.ReadToEndAsync();
                while(!p.WaitForExit(200)){
                    if(cancel.IsCancellationRequested){
                        try{p.Kill();}catch(InvalidOperationException){}p.WaitForExit();break;
                    }
                }
                cancel.ThrowIfCancellationRequested();
                Task.WaitAll(e,o);
                if(p.ExitCode!=0)throw new IOException(Path.GetFileName(exe)+L.T(" · код ")+p.ExitCode+"\r\n"+e.Result.Trim());
                return o.Result.Trim();
            }
        }
        static string Finish(string tmp,string prefix,string ext){
            if(!File.Exists(tmp)||new FileInfo(tmp).Length==0)throw new IOException(L.T("Не получен выходной файл."));
            for(int i=1;i<=1000;i++){
                string result=prefix+(i==1?"":" ("+i+")")+"."+ext;
                if(File.Exists(result)||Directory.Exists(result))continue;
                File.Move(tmp,result);return result;
            }
            throw new IOException(L.T("Не удалось выбрать свободное имя."));
        }
        internal static string ConvertFile(string exe,string input,int index,CancellationToken ct){
            var formats=Formats(input);if(index<0||index>=formats.Length)throw new ArgumentOutOfRangeException();
            var preset=formats[index];string dir=Path.GetDirectoryName(input);
            Platform.EnsureNormal(input);
            if(!File.Exists(input))throw new FileNotFoundException(input);
            string tmp=Path.Combine(dir,".clicknwin-"+Guid.NewGuid().ToString("N")+"."+preset.Extension);
            try{
                Run(exe,"-nostdin -hide_banner -loglevel error -n -threads 4 -filter_threads 2 -protocol_whitelist file -i "+Platform.Quote(input)+
                    " -map_metadata -1 "+preset.Args+" -threads 4 "+Platform.Quote(tmp),Platform.SystemDir,ct);
                ct.ThrowIfCancellationRequested();
                return Finish(tmp,Path.Combine(dir,Path.GetFileNameWithoutExtension(input)+" · Click'n'Win"),preset.Extension);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        internal static string WatchUrl(string url){
            Uri uri;
            if(!Uri.TryCreate(url.Trim(),UriKind.Absolute,out uri) || uri.Scheme!="https" || !uri.IsDefaultPort || !String.IsNullOrEmpty(uri.UserInfo))
                throw new IOException(L.T("Вставьте ссылку https на отдельное видео YouTube."));
            string id=null;
            if(uri.Host=="youtu.be")id=uri.AbsolutePath.Trim('/');
            if(new[]{"youtube.com","m.youtube.com","www.youtube.com","music.youtube.com"}.Contains(uri.Host)){
                if(uri.AbsolutePath=="/watch"){
                    var arg=uri.Query.TrimStart('?').Split('&').FirstOrDefault(s=>s.StartsWith("v="));if(arg!=null)id=arg.Substring(2);
                }else if(uri.AbsolutePath.StartsWith("/shorts/"))id=uri.AbsolutePath.Substring(8).TrimEnd('/');
            }
            if(id==null || !System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-zA-Z0-9_-]{11}\z"))throw new IOException(L.T("Проверьте ссылку на отдельное видео YouTube."));
            return "https://www.youtube.com/watch?v="+id;
        }
        static void Fetch(string exe,string url,string file,string format,CancellationToken ct){
            Run(exe,"--ignore-config --no-playlist --no-progress --no-overwrites --no-part --no-cache-dir --no-plugin-dirs --no-simulate --fixup never -f "+
                Platform.Quote(format)+" -o "+Platform.Quote(file.Replace("%","%%"))+" -- "+Platform.Quote(url),Platform.SystemDir,ct);
        }
        internal static string Download(string exe,string ff,string url,string dir,CancellationToken ct){
            url=WatchUrl(url);Platform.EnsureNormal(dir);
            var prefix=Path.Combine(dir,".clicknwin-"+Guid.NewGuid().ToString("N"));
            string video=prefix+"-v.mp4",sound=prefix+"-a.m4a",file=prefix+".mp4";
            try{
                Fetch(exe,url,video,"bv[ext=mp4][height<=1080][protocol=https]/bv[ext=mp4]/b[ext=mp4]",ct);
                Fetch(exe,url,sound,"ba[ext=m4a][protocol=https]/ba[ext=m4a]/b[ext=mp4]",ct);
                Run(ff,"-nostdin -loglevel error -n -i "+Platform.Quote(video)+" -i "+Platform.Quote(sound)+
                    " -map 0:v:0 -map 1:a:0 -c copy -movflags +faststart "+Platform.Quote(file),Platform.SystemDir,ct);
                ct.ThrowIfCancellationRequested();
                return Finish(file,Path.Combine(dir,"YouTube "+url.Substring(url.Length-11)),"mp4");
            }finally{foreach(var part in new[]{file,video,sound})if(File.Exists(part))File.Delete(part);}
        }
    }
}

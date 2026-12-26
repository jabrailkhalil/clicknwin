using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace Clicknwin {
    // Shared by the preview, the flyout and the independent taskbar window.
    internal static class MusicLook {
        internal const int DefaultTransparency=68,DefaultPosition=0;
        internal static int Transparency{get;private set;}
        internal static int Position{get;private set;}
        internal static event Action Changed;
        internal static event Action<string> SaveError;
        static readonly string FileName=Path.Combine(Platform.UserStore,"music-layout.txt");
        static readonly DispatcherTimer save=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(85)};
        static DateTime lastRead;
        static bool dirty;
        static MusicLook(){
            Transparency=DefaultTransparency;Position=DefaultPosition;
            save.Tick+=(s,e)=>Flush();
            if(Application.Current!=null)Application.Current.Exit+=(s,e)=>Flush();
            Read();
        }
        static void Set(int opacity,int offset,bool remember){
            int alpha=Math.Max(0,Math.Min(100,opacity)),x=Math.Max(0,Math.Min(100,offset));
            if(alpha==Transparency&&x==Position)return;
            Transparency=alpha;Position=x;
            if(remember){dirty=true;if(!save.IsEnabled)save.Start();}
            if(Changed!=null)Changed();
        }
        internal static void Fade(int percent){Set(percent,Position,true);}
        internal static void Move(int percent){Set(Transparency,percent,true);}
        internal static void Reset(){Set(DefaultTransparency,DefaultPosition,true);}
        internal static void Flush(){
            save.Stop();if(!dirty)return;
            dirty=false;
            try{
                Platform.AtomicWrite(FileName,Encoding.ASCII.GetBytes(Transparency+" "+Position));
                lastRead=File.GetLastWriteTimeUtc(FileName);
            }catch(Exception e){
                if(SaveError!=null)SaveError(L.T("Не удалось сохранить вид плеера. ")+e.GetBaseException().Message);
            }
        }
        internal static void Read(){
            if(dirty)return;
            try{
                var f=new FileInfo(FileName);
                if(!f.Exists||f.LastWriteTimeUtc==lastRead||f.Length>32)return;
                Platform.EnsureNormal(FileName);
                string[] value=File.ReadAllText(FileName).Trim().Split(' ');
                int opacity,x;
                if(value.Length==2&&Int32.TryParse(value[0],out opacity)&&Int32.TryParse(value[1],out x))
                    Set(opacity,x,false);
                lastRead=f.LastWriteTimeUtc;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static FileSystemWatcher Watch(Dispatcher dispatcher){
            try{
                if(!Directory.Exists(Platform.UserStore))return null;
                var w=new FileSystemWatcher(Platform.UserStore,Path.GetFileName(FileName));
                FileSystemEventHandler read=(s,e)=>{
                    if(!dispatcher.HasShutdownStarted)dispatcher.BeginInvoke(new Action(Read));
                };
                w.Changed+=read;w.Created+=read;w.Renamed+=(s,e)=>read(s,e);
                w.EnableRaisingEvents=true;return w;
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return null;
        }
    }
}

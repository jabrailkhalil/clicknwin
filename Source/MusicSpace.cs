using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Forms;
using Rect=System.Drawing.Rectangle;

namespace Clicknwin {
    // Slider travel consists solely of free taskbar space. Adjacent ranges skip the
    // Start button and pinned apps without covering them, even during a drag.
    internal sealed class MusicSlots {
        readonly List<Rect> windows=new List<Rect>();
        readonly List<int> distances=new List<int>();
        int length;
        internal void Add(Rect gap,int width){
            int travel=gap.Width-width;
            if(travel<0)return;
            if(windows.Count>0)length++;
            windows.Add(new Rect(gap.Location,new System.Drawing.Size(width,gap.Height)));
            distances.Add(travel);length+=travel;
        }
        internal Rect At(int percent){
            int offset=(int)Math.Round(length*Math.Max(0,Math.Min(100,percent))/100.0);
            for(int i=0;i<windows.Count;i++){
                if(offset<=distances[i]){
                    var box=windows[i];box.Offset(offset,0);return box;
                }
                offset-=distances[i]+1;
            }
            return Rect.Empty;
        }
        internal int Nearest(int left){
            int best=0;long delta=Int64.MaxValue;
            for(int i=0;i<=100;i++){
                long d=Math.Abs((long)At(i).Left-left);
                if(d<delta){best=i;delta=d;}
            }
            return best;
        }
    }
    // Adapted from TaskbarPlayer/TaskbarProbe.cs, MIT, Robert-Jan (2026).
    // Only read Explorer's UI Automation tree, never parent a window into Explorer.
    internal static class MusicSpace {
        const string Frame="Taskbar.TaskbarFrameAutomationPeer";
        [StructLayout(LayoutKind.Sequential)]struct Bounds {
            internal int Left,Top,Right,Bottom;
            internal Rect Rect{get{return Rect.FromLTRB(Left,Top,Right,Bottom);}}
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds rect);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder name,int max);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
        internal static IntPtr Tray{get{return FindWindow("Shell_TrayWnd",null);}}
        internal static Rect Band(IntPtr tray){
            Bounds r;
            if(tray==IntPtr.Zero||!IsWindowVisible(tray)||!GetWindowRect(tray,out r))return Rect.Empty;
            return r.Rect;
        }
        [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point point);
        [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
        internal static bool CoveredByTaskbar(IntPtr tray,Rect space){
            if(tray==IntPtr.Zero||space.IsEmpty)return false;
            var point=new System.Drawing.Point(space.Left+space.Width/2,space.Top+space.Height/2);
            var hit=WindowFromPoint(point);
            return hit==tray||hit!=IntPtr.Zero&&GetAncestor(hit,2)==tray;
        }
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
        [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,uint attribute,out int value,int size);
        internal static bool CoversMonitor(Rect window,Rect screen,string name){
            if(name=="Progman"||name=="WorkerW"||name=="Shell_TrayWnd"||name=="Shell_SecondaryTrayWnd")return false;
            // Some borderless games leave a pixel for the auto-hide edge.
            return window.Left<=screen.Left+1&&window.Top<=screen.Top+1&&
                window.Right>=screen.Right-1&&window.Bottom>=screen.Bottom-1;
        }
        static bool Fullscreen(IntPtr h,Rect screen){
            Bounds bounds;
            if(h==IntPtr.Zero||!IsWindowVisible(h)||IsIconic(h)||!GetWindowRect(h,out bounds)||
               !CoversMonitor(bounds.Rect,screen,""))return false;
            var name=new StringBuilder(128);
            if(GetClassName(h,name,name.Capacity)==0||!CoversMonitor(bounds.Rect,screen,name.ToString()))return false;
            int cloaked;
            return DwmGetWindowAttribute(h,14,out cloaked,sizeof(int))!=0||cloaked==0;
        }
        internal static bool Visible(Rect band){
            if(band.IsEmpty)return false;
            Rect screen=Screen.FromRectangle(band).Bounds;
            if(!screen.Contains(band.Left+band.Width/2,band.Top+band.Height/2))return false;
            var fg=GetForegroundWindow();
            if(Fullscreen(fg,screen))return false;
            // A game may cover the monitor before it owns keyboard focus.
            // Sample visible windows, not the whole Z order: a game hidden
            // behind a maximized app must not suppress the player after Alt+Tab.
            IntPtr last=IntPtr.Zero;
            for(int i=1;i<=3;i++){
                int x=screen.Left+screen.Width*i/4,y=screen.Top+screen.Height*i/4;
                var hit=GetAncestor(WindowFromPoint(new System.Drawing.Point(x,y)),2);
                if(hit!=last&&hit!=fg&&Fullscreen(hit,screen))return false;
                last=hit;
            }
            return true;
        }
        internal const int Width=286,Height=38;
        internal static Rect Choose(Rect band,Rect[] occupied,double scale){
            return Slots(band,occupied,scale).At(0);
        }
        internal static MusicSlots Slots(Rect band,Rect[] occupied,double scale){
            var slots=new MusicSlots();
            if(scale<=0||band.Width<=band.Height||band.Height/scale<32)return slots;
            int edge=(int)Math.Ceiling(7*scale),height=(int)Math.Round(Math.Min(Height*scale,band.Height-2));
            int start=band.Left;
            var gaps=new List<Rect>();
            foreach(var r in occupied.Where(x=>x.IntersectsWith(band)).OrderBy(x=>x.Left).Concat(new[]{new Rect(band.Right,band.Top,1,1)})){
                if(r.Left-start>edge*2)gaps.Add(new Rect(start+edge,band.Top+(band.Height-height)/2,r.Left-start-2*edge,height));
                start=Math.Max(start,r.Right);
            }
            bool usable=gaps.Any(g=>g.Width>=Math.Ceiling(144*scale));
            foreach(var gap in gaps){
                if(gap.Width>=Math.Ceiling(225*scale))slots.Add(gap,Math.Min(gap.Width,(int)Math.Round(Width*scale)));
                else if(gap.Width>=Math.Ceiling(144*scale))slots.Add(gap,(int)Math.Round(144*scale));
                else if(!usable)slots.Add(gap,(int)Math.Round(42*scale));
            }
            return slots;
        }
        // Always call on an MTA worker. A hung Explorer must never block the playback buttons.
        internal static MusicSlots Probe(IntPtr tray,Rect band){
            if(tray==IntPtr.Zero||band.IsEmpty)return new MusicSlots();
            try{
                var root=AutomationElement.FromHandle(tray);
                var cache=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
                cache.Add(AutomationElement.BoundingRectangleProperty);cache.Add(AutomationElement.ClassNameProperty);
                var filter=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),
                    new PropertyCondition(AutomationElement.ClassNameProperty,"TrayNotifyWnd"),
                    new PropertyCondition(AutomationElement.ClassNameProperty,Frame));
                AutomationElementCollection found;
                using(cache.Activate())found=root.FindAll(TreeScope.Descendants,filter);
                var buttons=new List<Rect>();bool tasks=false,frame=false;
                foreach(AutomationElement element in found){
                    var r=element.Cached.BoundingRectangle;
                    if(r.IsEmpty||r.Width<=0||r.Height<=0)continue;
                    var rect=Rect.FromLTRB((int)Math.Floor(r.Left),(int)Math.Floor(r.Top),(int)Math.Ceiling(r.Right),(int)Math.Ceiling(r.Bottom));
                    if(!rect.IntersectsWith(band))continue;
                    string cls=element.Cached.ClassName??"";
                    if(cls==Frame){frame=rect.Width>=band.Width*.85;continue;}
                    if(cls.StartsWith("Taskbar.TaskListButton",StringComparison.Ordinal))tasks=true;
                    buttons.Add(rect);
                }
                if(!frame||!tasks||buttons.Count<2)return null;
                return Slots(band,buttons.ToArray(),GetDpiForWindow(tray)/96.0);
            }catch{return null;}
        }
    }
}

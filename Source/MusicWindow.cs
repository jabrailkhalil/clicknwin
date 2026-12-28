using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Rect=System.Drawing.Rectangle;

namespace Clicknwin {
    internal sealed class MusicWindow:Window,IDisposable {
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr h,int index,int style);
        [DllImport("user32.dll")]static extern IntPtr SetCapture(IntPtr window);
        [DllImport("user32.dll")]static extern IntPtr GetCapture();
        [DllImport("user32.dll")]static extern bool ReleaseCapture();
        Button down;
        bool dragging,contextPending;
        int grip,origin;
        MusicSlots slots=new MusicSlots();
        System.IO.FileSystemWatcher watch;
        readonly DispatcherTimer dragWatch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
        readonly MusicStrip bar=new MusicStrip(true);
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        Forms.NotifyIcon icon;
        System.Drawing.Icon graphic;
        IntPtr hwnd,tray;
        Rect band,space;
        bool probing,disposed;
        int misses,missingBand;
        EventWaitHandle stop,ready,fallback;
        int ticks;
        DateTime probeTime;
        internal Action HostStop;
        internal MusicWindow(){
            Title=L.T("Click’n’Win · Музыка");WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;ShowActivated=false;ShowInTaskbar=false;Background=Brushes.Transparent;
            Topmost=true;UseLayoutRounding=true;Content=bar;Width=MusicSpace.Width;Height=MusicSpace.Height;Left=Top=0;
            SourceInitialized+=(s,e)=>{
                hwnd=new WindowInteropHelper(this).Handle;
                SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000000|0x80);
                HwndSource.FromHwnd(hwnd).AddHook(BarMessage);
            };
            timer.Tick+=(s,e)=>Tick();
            // Mouse capture is limited outside a non-activating window. While dragging our
            // cover only, continue across the gap occupied by Start without taking focus.
            dragWatch.Tick+=(s,e)=>{
                if(down==null||!bar.CanDrag(down)||GetCapture()!=hwnd){
                    ReleasePress();return;
                }
                // Do not swallow a queued WM_LBUTTONUP when the dispatcher is busy.
                if(Forms.Control.MouseButtons==Forms.MouseButtons.Left)Drag(Forms.Control.MousePosition.X);
            };
        }
        // The non-activating strip has no keyboard focus. Resolve clicks in its own client
        // coordinates even if WPF never promotes the mouse message on an inactive window.
        Button At(IntPtr point){
            int raw=unchecked((int)point.ToInt64());
            var client=new Point((short)raw,(short)(raw>>16));
            var target=HwndSource.FromHwnd(hwnd).CompositionTarget;
            if(target==null)return null;
            var node=bar.InputHitTest(target.TransformFromDevice.Transform(client)) as DependencyObject;
            while(node!=null&&node!=bar){
                var button=node as Button;
                if(button!=null)return button.IsEnabled?button:null;
                node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);
            }
            return null;
        }
        void ReleasePress(){
            var button=down;down=null;dragWatch.Stop();
            if(dragging){dragging=false;MusicLook.Flush();}
            ToolTipService.SetIsEnabled(bar,true);
            if(button!=null)button.ClearValue(OpacityProperty);
            if(GetCapture()==hwnd)ReleaseCapture();
        }
        void Drag(int screenX){
            if(down==null||!bar.CanDrag(down)||space.IsEmpty)return;
            if(!dragging&&Math.Abs(screenX-origin)<Math.Max(5,space.Height/9))return;
            dragging=true;down.Opacity=1;
            MusicLook.Move(slots.Nearest(screenX-grip));
        }
        IntPtr BarMessage(IntPtr handle,int message,IntPtr wp,IntPtr lp,ref bool handled){
            if(disposed)return IntPtr.Zero;
            if(message==0x21){handled=true;return new IntPtr(3);} // MA_NOACTIVATE
            // The desktop widget does not activate on click. Handle native mouse
            // and system context requests once, independently of media state.
            if(message==0x205||message==0x7B){
                handled=true;
                if(down!=null)ReleasePress();
                if(!contextPending){
                    contextPending=true;
                    Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                        contextPending=false;
                        if(!disposed&&IsVisible)bar.OpenMenu(false);
                    }));
                }
                return IntPtr.Zero;
            }
            if(message==0x201||message==0x203){
                down=At(lp);
                if(down!=null){
                    handled=true;down.Opacity=.7;SetCapture(handle);
                    if(bar.CanDrag(down)&&!space.IsEmpty){
                        grip=unchecked((short)lp.ToInt64());origin=space.Left+grip;
                        ToolTipService.SetIsEnabled(bar,false);dragWatch.Start();
                    }
                }
            }else if(message==0x200&&down!=null&&bar.CanDrag(down)&&(wp.ToInt64()&1)!=0){
                Drag(space.Left+unchecked((short)lp.ToInt64()));handled=true;
            }else if(message==0x202&&down!=null){
                handled=true;
                var pressed=down;bool click=!dragging&&pressed==At(lp);ReleasePress();
                if(click)Dispatcher.BeginInvoke(new Action(()=>{
                    if(!disposed&&pressed.IsEnabled)pressed.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,pressed));
                }));
            }else if((message==0x215||message==0x1F||message==0x18&&wp==IntPtr.Zero)&&down!=null)ReleasePress();
            return IntPtr.Zero;
        }
        internal void Start(EventWaitHandle quit,EventWaitHandle signal,EventWaitHandle alt){
            stop=quit;ready=signal;fallback=alt;
            MusicLook.Changed+=PositionChanged;MusicLook.SaveError+=Warn;
            watch=MusicLook.Watch(Dispatcher);
            new WindowInteropHelper(this).EnsureHandle();
            bar.Start();Tick();timer.Start();
        }
        void Warn(string detail){
            try{Journal.Add(L.T("Вид плеера"),L.T("Ошибка"),detail);}catch{}
        }
        void PositionChanged(){
            var next=slots.At(MusicLook.Position);
            if(disposed||next==space)return;
            space=next;
            if(MusicSpace.Visible(band))Place(space);
        }
        void TrayMode(bool value){
            if(value&&icon==null&&HostStop==null){
                graphic=Brand.Tray();
                icon=new Forms.NotifyIcon{Icon=graphic,Text=L.T("Музыка · Click’n’Win")};
                icon.MouseClick+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(!disposed)bar.OpenMenu(true);}));
            }
            if(icon!=null&&icon.Visible!=value)icon.Visible=value;
            if(value)fallback.Set();else fallback.Reset();
            ready.Set();
        }
        internal void Place(Rect location){
            if(location.IsEmpty){if(IsVisible)Hide();return;}
            var source=HwndSource.FromHwnd(hwnd);
            if(source==null||source.CompositionTarget==null)return;
            var scale=source.CompositionTarget.TransformToDevice;
            double width=location.Width/scale.M11,height=location.Height/scale.M22;
            Width=width;Height=height;Left=location.Left/scale.M11;Top=location.Top/scale.M22;
            bar.Fit(width,height);
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            if(!IsVisible)Show();
            if(!bar.MenuOpen)SetWindowPos(hwnd,new IntPtr(-1),location.Left,location.Top,location.Width,location.Height,0x10|0x200);
        }
        void RestoreInput(IntPtr taskbar,Rect slot){
            if(down!=null||bar.MenuOpen||!MusicSpace.CoveredByTaskbar(taskbar,slot))return;
            const int noResize=1,noMove=2,noActivate=0x10,noOwnerOrder=0x200;
            SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,noResize|noMove|noActivate|noOwnerOrder);
        }
        async void Probe(){
            probing=true;probeTime=DateTime.UtcNow;
            var h=tray;var b=band;
            MusicSlots result;
            try{result=await Task.Run(()=>MusicSpace.Probe(h,b));}
            catch(Exception e){Warn(e.Message);return;}
            finally{probing=false;}
            if(disposed||h!=tray||b!=band)return;
            if(result==null){
                // A failed shell query says nothing about occupancy. Retain the last valid slot.
                if(space.IsEmpty)TrayMode(true);
                return;
            }
            if(down!=null||bar.MenuOpen)return;
            var next=result.At(MusicLook.Position);
            // UI Automation can return a transient empty result while the
            // shell is animating. Avoid a hide/show cycle on a single miss.
            if(next.IsEmpty&&!space.IsEmpty&&++misses<4)return;
            misses=0;slots=result;
            bool moved=next!=space;space=next;
            TrayMode(space.IsEmpty);
            if((moved||!IsVisible)&&MusicSpace.Visible(band))Place(space);
        }
        void Tick(){
            if(disposed)return;
            if(stop.WaitOne(0)){if(HostStop!=null)HostStop();else{Dispose();Application.Current.Shutdown();}return;}
            MusicLook.Read();
            bool poll=++ticks%6==0;
            if(poll){
                bool dark=Skin.Dark;string mode=Skin.Mode;
                Skin.Mode=Skin.ReadMode();
                bool useDark=Skin.Mode=="dark"||(Skin.Mode!="light"&&Platform.Dword(Platform.Personalize,"AppsUseLightTheme",1)==0);
                if(dark!=useDark||mode!=Skin.Mode)Skin.Apply();
            }
            IntPtr h=MusicSpace.Tray;var b=MusicSpace.Band(h);
            // Explorer briefly removes/recreates the band while changing its pins and icons.
            // Keep the last safe slot only while the same screen geometry is valid.
            if(b.IsEmpty&&!band.IsEmpty&&++missingBand<3){
                if(IsVisible&&!MusicSpace.Visible(band))Hide();
                return;
            }
            if(!b.IsEmpty)missingBand=0;
            if(h!=tray||b!=band){
                tray=h;band=b;poll=true;misses=0;
                if(b.IsEmpty||!b.Contains(space)){
                    slots=new MusicSlots();space=Rect.Empty;Place(space);
                }
            }
            bool visible=MusicSpace.Visible(band);
            if(!visible){if(IsVisible)Hide();}
            else if(!space.IsEmpty&&(!IsVisible||WindowState==WindowState.Minimized))Place(space);
            // Explorer may move its topmost window in front when a taskbar
            // button disappears. Restore order only if the taskbar itself is
            // receiving hits inside our slot. Never cover another app or menu.
            else RestoreInput(tray,space);
            if(band.IsEmpty){if(ticks>=6)TrayMode(true);return;}
            if((poll||ticks==1||misses>0||space.IsEmpty&&ticks%3==0)&&!probing)Probe();
            if(probing&&space.IsEmpty&&(DateTime.UtcNow-probeTime).TotalSeconds>4)TrayMode(true);
        }
        public void Dispose(){
            if(disposed)return;disposed=true;timer.Stop();ReleasePress();bar.Stop();MusicLook.Flush();
            MusicLook.Changed-=PositionChanged;MusicLook.SaveError-=Warn;
            if(watch!=null)watch.Dispose();
            if(icon!=null){icon.Visible=false;icon.Dispose();graphic.Dispose();}
            Close();
        }
    }
}

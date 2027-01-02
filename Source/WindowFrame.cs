using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Shapes;

namespace Clicknwin {
    // Let Windows handle the caption, resize margins, system menu and keyboard
    // commands. Only the interactive islands take mouse input from the caption.
    internal sealed class WindowFrame {
        const double Height=48, Grip=6;
        readonly Window owner;
        readonly Border frame;
        readonly Grid rows;
        readonly Button maximize;
        readonly Path maxGlyph;
        readonly Button minimize,close,logo;
        readonly Grid bar;
        readonly StackPanel buttons;
        UIElement currentBody,currentSearch;

        internal WindowFrame(Window window){
            owner=window;
            WindowChrome.SetWindowChrome(owner,new WindowChrome{
                ResizeBorderThickness=new Thickness(Grip),CaptionHeight=Height-Grip,
                CornerRadius=new CornerRadius(10),GlassFrameThickness=new Thickness(0),
                UseAeroCaptionButtons=false
            });
            // HwndSource checks the most recent hook first. Register after
            // WindowChrome so it cannot consume a Snap hit as HTCLIENT.
            if(Platform.Windows.IsWindows11)
                owner.SourceInitialized+=(s,e)=>HwndSource.FromHwnd(new WindowInteropHelper(owner).Handle).AddHook(Snap);
            rows=new Grid();V.Rows(rows,Height,-1);
            frame=V.Box(rows,"Side",0);
            frame.SetResourceReference(Border.BorderBrushProperty,"FrameLine");
            owner.Content=frame;
            bar=V.Grid(-1,-1.55,-1);
            var top=V.Box(bar,"Side",0);
            top.BorderThickness=new Thickness(0,0,0,1);
            V.At(rows,top);

            var mark=new Image{Source=owner.Icon,Width=23,Height=23};
            RenderOptions.SetBitmapScalingMode(mark,BitmapScalingMode.HighQuality);
            logo=V.Flat(mark,ShowMenu,Brand.DisplayName);
            logo.Margin=new Thickness(10,0,0,0);logo.Width=34;logo.Height=34;
            WindowChrome.SetIsHitTestVisibleInChrome(logo,true);
            var name=V.Text(Brand.DisplayName,16,"Ink",true);
            name.Margin=new Thickness(5,0,0,1);
            var brand=V.Grid(0,0);brand.HorizontalAlignment=HorizontalAlignment.Left;
            V.At(brand,logo);V.At(brand,name,1);V.At(bar,brand);
            buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)};
            minimize=Control("minimize","M1 6.5 H11",()=>SystemCommands.MinimizeWindow(owner));
            maximize=Control("maximize","M0 0",ToggleSize);
            maxGlyph=(Path)maximize.Content;
            close=Control("close","M1.5 1.5 L10.5 10.5 M10.5 1.5 L1.5 10.5",owner.Close);
            buttons.Children.Add(minimize);buttons.Children.Add(maximize);buttons.Children.Add(close);
            V.At(bar,buttons,2);
            bar.ColumnDefinitions[0].MinWidth=140;
            bar.ColumnDefinitions[2].MinWidth=140;
            owner.StateChanged+=(s,e)=>Sync();
            owner.SizeChanged+=(s,e)=>{if(owner.WindowState==WindowState.Maximized)Fit();};
        }

        static Button Control(string id,string path,Action invoke){
            var glyph=new Path{Data=Geometry.Parse(path),Width=12,Height=12,StrokeThickness=1.15,
                StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            glyph.SetBinding(Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){
                RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(Button),1)});
            var b=V.Flat(glyph,invoke,id);
            b.SetResourceReference(FrameworkElement.StyleProperty,"TitleControl");
            b.Tag=id;V.Name(b,"title-"+id,id);
            WindowChrome.SetIsHitTestVisibleInChrome(b,true);
            return b;
        }

        internal void Show(UIElement body,Border search){
            // Rebuilding the localized shell replaces the search and body only.
            if(currentBody!=null)rows.Children.Remove(currentBody);
            if(currentSearch!=null)bar.Children.Remove(currentSearch);
            currentBody=body;currentSearch=search;
            V.At(rows,body,0,1);
            if(search!=null){
                search.MaxWidth=296;search.VerticalAlignment=VerticalAlignment.Center;
                WindowChrome.SetIsHitTestVisibleInChrome(search,true);
                V.At(bar,search,1);
            }
            Sync();
        }
        void ShowMenu(){
            var source=PresentationSource.FromVisual(owner);
            if(source==null)return;
            var px=logo.PointToScreen(new Point(0,logo.ActualHeight));
            SystemCommands.ShowSystemMenu(owner,source.CompositionTarget.TransformFromDevice.Transform(px));
        }
        void ToggleSize(){
            if(owner.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(owner);
            else SystemCommands.MaximizeWindow(owner);
        }
        static void Label(Button button,string title){
            button.ToolTip=title;
            System.Windows.Automation.AutomationProperties.SetName(button,title);
        }
        void Sync(){
            string[] labels;
            switch(L.Code){
                case "ru":labels=new[]{"Свернуть","Развернуть","Восстановить","Закрыть","Меню окна"};break;
                case "de":labels=new[]{"Minimieren","Maximieren","Wiederherstellen","Schließen","Fenstermenü"};break;
                case "fr":labels=new[]{"Réduire","Agrandir","Restaurer","Fermer","Menu de la fenêtre"};break;
                case "es":labels=new[]{"Minimizar","Maximizar","Restaurar","Cerrar","Menú de la ventana"};break;
                case "zh":labels=new[]{"最小化","最大化","还原","关闭","窗口菜单"};break;
                default:labels=new[]{"Minimize","Maximize","Restore","Close","Window menu"};break;
            }
            bool full=owner.WindowState==WindowState.Maximized;
            maxGlyph.Data=Geometry.Parse(full?"M1 3.5 H8.5 V11 H1 Z M3.5 3.5 V1 H11 V8.5 H8.5":"M1.25 1.25 H10.75 V10.75 H1.25 Z");
            Label(logo,labels[4]);Label(minimize,labels[0]);Label(maximize,labels[full?2:1]);Label(close,labels[3]);
            // The very top-right pixel should still close a maximized window.
            buttons.Margin=new Thickness(0,0,full?0:7,0);
            close.Width=full?49:42;close.Height=full?Height-1:32;
            close.Padding=new Thickness(0,0,full?7:0,0);
            frame.BorderThickness=new Thickness(full?0:1);
            Fit();
        }

        // Give Windows 11 the real maximize hit target for Snap Layouts. The
        // remaining caption is still managed by WindowChrome. Hold the mouse
        // until release so dragging away cancels a press as on a normal button.
        const int HitTest=0x84,MaxButton=9,NcMove=0xA0,NcDown=0xA1,NcDoubleClick=0xA3,NcLeave=0x2A2,
                  MouseMove=0x200,MouseUp=0x202,CaptureChanged=0x215;
        [StructLayout(LayoutKind.Sequential)]struct TrackInfo{public int Size,Flags;public IntPtr Window;public int Time;}
        [DllImport("user32.dll")]static extern bool TrackMouseEvent(ref TrackInfo tracking);
        [DllImport("user32.dll")]static extern IntPtr SetCapture(IntPtr window);
        [DllImport("user32.dll")]static extern bool ReleaseCapture();
        bool pressed,hovered;
        static Point MessagePoint(IntPtr lParam){
            long value=lParam.ToInt64();
            return new Point(unchecked((short)value),unchecked((short)(value>>16)));
        }
        bool OverMax(Point screen){
            if(!maximize.IsVisible||!maximize.IsEnabled||!owner.IsEnabled)return false;
            return new Rect(maximize.RenderSize).Contains(maximize.PointFromScreen(screen));
        }
        void Hover(bool active){
            if(active==hovered)return;
            hovered=active;
            if(active)maximize.SetResourceReference(Button.BackgroundProperty,"Line");
            else maximize.Background=Brushes.Transparent;
        }
        IntPtr Snap(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
            switch(message){
                case HitTest:
                    if(OverMax(MessagePoint(lp))){handled=true;return new IntPtr(MaxButton);}
                    break;
                case NcMove:
                    if(wp.ToInt64()==MaxButton){
                        Hover(true);
                        var track=new TrackInfo{Size=Marshal.SizeOf(typeof(TrackInfo)),Flags=0x12,Window=hwnd};
                        TrackMouseEvent(ref track);
                    }else Hover(false);
                    break;
                case NcDown:case NcDoubleClick:
                    if(wp.ToInt64()==MaxButton){
                        handled=true;pressed=true;SetCapture(hwnd);Hover(true);
                    }
                    break;
                case NcLeave:
                    if(!pressed)Hover(false);
                    break;
                case MouseMove:case MouseUp:
                    if(pressed){
                        var point=MessagePoint(lp);
                        RectPx rect;
                        if(!GetWindowRect(hwnd,out rect))break;
                        bool over=OverMax(new Point(rect.Left+point.X,rect.Top+point.Y));
                        if(message==MouseUp){
                            pressed=false;ReleaseCapture();Hover(false);
                            if(over)ToggleSize();
                        }else Hover(over);
                        handled=true;
                    }
                    break;
                case CaptureChanged:
                    if(pressed){pressed=false;Hover(false);}
                    break;
            }
            return IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]struct RectPx{public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int Size;public RectPx Bounds,Work;public int Flags;}
        [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr window,int flags);
        [DllImport("user32.dll")]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out RectPx rect);

        // A maximized HWND can extend beyond its monitor's work area by the
        // width of the invisible resize frame. Only inset the clipped pixels.
        void Fit(){
            var padding=new Thickness(0);
            if(owner.WindowState==WindowState.Maximized){
                var source=PresentationSource.FromVisual(owner) as HwndSource;
                var info=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
                RectPx rect;
                if(source!=null && GetWindowRect(source.Handle,out rect) &&
                    GetMonitorInfo(MonitorFromWindow(source.Handle,2),ref info)){
                    var dip=source.CompositionTarget.TransformFromDevice;
                    var work=info.Work;
                    padding=new Thickness(Math.Max(0,work.Left-rect.Left)*dip.M11,Math.Max(0,work.Top-rect.Top)*dip.M22,
                        Math.Max(0,rect.Right-work.Right)*dip.M11,Math.Max(0,rect.Bottom-work.Bottom)*dip.M22);
                }
            }
            frame.Padding=padding;
        }
    }
}

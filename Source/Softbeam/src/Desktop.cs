using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Screen = System.Windows.Forms.Screen;

namespace Softbeam
{
    internal sealed partial class Desk
    {
        readonly Dictionary<string,Overlay> layers=new Dictionary<string,Overlay>();
        readonly bool[] registered=new bool[4];
        readonly DispatcherTimer saveTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(400) };
        readonly DispatcherTimer refreshTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(350) };
        readonly DispatcherTimer pointerTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(22) };
        Forms.NotifyIcon tray;
        Forms.ContextMenu trayMenu;
        Forms.MenuItem showItem,lightItem,quitItem;
        System.Drawing.Icon smallIcon;
        IntPtr hwnd;
        bool active,closing,captureFailed;
        bool dirty,saveWarned;

        // Previous releases kept their choice next to the ClickNWin shortcut.
        // Import only the name. Images come from Softbeam's own embedded resource.
        internal static string ColorDirectory=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"clicknwin\ShortcutIcons\beam");
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
        // Classic System.Drawing.Icon treats some small PNG-backed ICO frames as raw pixels.
        // Decode the exact DPI frame with WIC before handing a native HICON to NotifyIcon.
        static System.Drawing.Icon NativeIcon(System.Windows.Media.Imaging.BitmapSource source)
        {
            int width=source.PixelWidth,height=source.PixelHeight;
            if(width<1 || height<1 || width>256 || height>256)throw new System.IO.InvalidDataException();
            var image=new System.Windows.Media.Imaging.FormatConvertedBitmap(source,System.Windows.Media.PixelFormats.Bgra32,null,0);
            using(var bitmap=new System.Drawing.Bitmap(width,height,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                var rect=new System.Drawing.Rectangle(0,0,width,height);
                var data=bitmap.LockBits(rect,System.Drawing.Imaging.ImageLockMode.WriteOnly,bitmap.PixelFormat);
                try { image.CopyPixels(Int32Rect.Empty,data.Scan0,data.Stride*height,data.Stride); }
                finally { bitmap.UnlockBits(data); }
                IntPtr handle=bitmap.GetHicon();
                try { using(var native=System.Drawing.Icon.FromHandle(handle))return (System.Drawing.Icon)native.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
        internal void RefreshTrayIcon()
        {
            System.Drawing.Icon next;
            System.Windows.Media.Imaging.BitmapSource windowIcon;
            try
            {
                int size=Math.Max(16,Forms.SystemInformation.SmallIconSize.Width);
                next=NativeIcon(TrayGlyph.Render(mark,s.IconTone,size));
            }
            catch(Exception)
            {
                try { next=NativeIcon(mark); }
                catch(Exception) { next=(System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone(); }
            }
            try { windowIcon=TrayGlyph.Render(mark,s.IconTone,96); }
            catch(Exception) { windowIcon=mark; }
            var old=smallIcon;smallIcon=next;
            if(tray!=null)tray.Icon=smallIcon;
            Icon=windowIcon;
            if(logo!=null)logo.Source=windowIcon;
            if(iconPreview!=null)iconPreview.Source=windowIcon;
            if(old!=null)old.Dispose();
        }

        void Attach()
        {
            saveTimer.Tick += delegate { Save(); };
            refreshTimer.Tick += delegate { DisplaysChanged(); };
            pointerTimer.Tick += delegate { FollowCursor(); };
            SourceInitialized += delegate {
                hwnd=new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hwnd).AddHook(Messages);
                RegisterKeys();
                Place(screens[0],true);
                RefreshTrayIcon();
                showItem=new Forms.MenuItem("",delegate { OpenPanel(); }) { DefaultItem=true };
                lightItem=new Forms.MenuItem("",delegate { SetActive(!active); });
                quitItem=new Forms.MenuItem("",delegate { Quit(); });
                trayMenu=new Forms.ContextMenu(new [] { showItem,lightItem,new Forms.MenuItem("-"),quitItem });
                tray=new Forms.NotifyIcon { Icon=smallIcon,Text="Softbeam",ContextMenu=trayMenu,Visible=true };
                tray.MouseClick += delegate(object sender,Forms.MouseEventArgs e) {
                    if (e.Button==Forms.MouseButtons.Left) OpenPanel();
                    if (e.Button==Forms.MouseButtons.Middle) SetActive(!active);
                };
                UpdateTray();
                Paint();
                RefreshHardware(true);
            };
            // Handle Alt+F4 and the taskbar's Close command like the caption button.
            // WPF must finish the native close event before we can hide a window.
            Closing += delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                if (quitting || !IsVisible || tray==null || !tray.Visible || s.OnClose==CloseAction.Quit) return;
                e.Cancel=true;
                Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(RequestClose));
            };
            Closed += delegate {
                closing=true;
                if (transfer!=null) transfer.Cancel();
                ready=null;
                updateTimer.Stop();
                refreshTimer.Stop();
                StopAll();
                FinishHardware();
                Save();
                ReleaseKeys();
                if (tray!=null) { tray.Visible=false; tray.Dispose(); }
                if (trayMenu!=null) trayMenu.Dispose();
                if (smallIcon!=null) smallIcon.Dispose();
            };
        }

        void Save()
        {
            saveTimer.Stop();
            if (!dirty) return;
            dirty=!s.Write(settingsPath);
            if (dirty && !saveWarned)
            {
                saveWarned=true;
                Warn(T("Не удалось сохранить настройки.","Could not save your settings."));
            }
        }

        void Warn(string message)
        {
            if (tray!=null && !closing) tray.ShowBalloonTip(4500,"Softbeam",message,Forms.ToolTipIcon.Warning);
        }

        void UpdateTray()
        {
            if (tray==null) return;
            tray.Text=active ? T("Softbeam • Свет включён | ПКМ — меню","Softbeam • Light on | Right-click for menu"):
                T("Softbeam • Свет выключен | ПКМ — меню","Softbeam • Light off | Right-click for menu");
            showItem.Text=T("Открыть Softbeam","Show Softbeam");
            lightItem.Text=active ? T("Выключить свет","Turn off light"):T("Включить свет","Turn on light");
            quitItem.Text=T("Выйти из Softbeam","Quit Softbeam");
        }

        void ReleaseKeys()
        {
            for (int i=0;i<registered.Length;++i)
            {
                if (registered[i]) Native.UnregisterHotKey(hwnd,400+i);
                registered[i]=false;
            }
        }

        void RegisterKeys()
        {
            ReleaseKeys();
            if (!s.Keys || hwnd==IntPtr.Zero) return;
            uint[] keys={0x4C,0x4B,0x21,0x22};
            for (int i=0;i<keys.Length;i++)
                registered[i]=Native.RegisterHotKey(hwnd,400+i,0x3u | (i<2 ? 0x4000u:0),keys[i]);
        }

        IntPtr Messages(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled)
        {
            if (closing) return IntPtr.Zero;
            if (message==0x312)
            {
                handled=true;
                switch ((int)w)
                {
                    case 400:SetActive(!active);break;
                    case 401:OpenPanel();break;
                    case 402:Adjust(5);break;
                    case 403:Adjust(-5);break;
                }
            }
            if (message==0x7E || (message==0x1A && (int)w==0x2F)) // WM_DISPLAYCHANGE or SPI_SETWORKAREA
            {
                // A former secondary may now be the only usable screen.
                if (message==0x7E && active) SetActive(false);
                refreshTimer.Stop();
                refreshTimer.Start();
            }
            if (message==0x2E0) // WM_DPICHANGED
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(KeepVisible));
            if (message==0x218 && (int)w==4 && active) SetActive(false); // suspend
            if (message==0x218 && (int)w==18) // resume after a monitor may have gone to sleep before restoration
            {
                refreshTimer.Stop();
                refreshTimer.Start();
            }
            return IntPtr.Zero;
        }

        void DisplaysChanged()
        {
            refreshTimer.Stop();
            if (closing) return;
            var current=Settings.CurrentScreens();
            if (current.Length==0) return;
            screens=current;
            s.Validate(screens);
            RefreshHardware(true);
            KeepVisible();
            Build();
            Changed();
        }

        internal void Adjust(int delta)
        {
            s.Modify(screens,p=>p.Level=Math.Min(100,Math.Max(1,p.Level+delta)));
            Changed();
        }

        internal static System.Drawing.Rectangle FitPanel(System.Drawing.Rectangle area,double dpi,int left,int top,bool centre)
        {
            if (area.Width<=0 || area.Height<=0) return System.Drawing.Rectangle.Empty;
            if (!(dpi>0) || Double.IsInfinity(dpi)) dpi=1;
            double scale=Math.Min(dpi,Math.Min(Math.Max(1,area.Width-16)/W,Math.Max(1,area.Height-16)/H));
            int w=Math.Max(1,(int)Math.Round(W*scale)),h=Math.Max(1,(int)Math.Round(H*scale));
            int x=centre ? area.Left+(area.Width-w)/2:Math.Min(area.Right-w,Math.Max(area.Left,left));
            int y=centre ? area.Top+(area.Height-h)/2:Math.Min(area.Bottom-h,Math.Max(area.Top,top));
            return new System.Drawing.Rectangle(x,y,w,h);
        }

        void Place(Screen screen,bool centre)
        {
            var area=System.Drawing.Rectangle.Intersect(screen.WorkingArea,screen.Bounds);
            if (area.Width<=16 || area.Height<=16) area=screen.Bounds;
            Native.Bounds old;
            if (!Native.GetWindowRect(hwnd,out old) || old.Right<=area.Left || old.Left>=area.Right ||
                old.Bottom<=area.Top || old.Top>=area.Bottom) centre=true;
            var r=FitPanel(area,Native.Scale(screen),old.Left,old.Top,centre);
            if (!r.IsEmpty) Native.SetWindowPos(hwnd,Native.Topmost,r.X,r.Y,r.Width,r.Height,Native.NoActivate);
        }

        void KeepVisible()
        {
            if (hwnd==IntPtr.Zero || closing) return;
            var here=Screen.FromHandle(hwnd) ?? screens[0];
            if (active && s.OnScreen(here.DeviceName,here.Primary)==Shape.Box)
                Place(screens.FirstOrDefault(x => s.OnScreen(x.DeviceName,x.Primary)!=Shape.Box) ?? screens[0],true);
            else Place(here,false);
        }

        void FloatPanel()
        {
            if (!IsVisible || hwnd==IntPtr.Zero) return;
            Native.SetWindowPos(hwnd,Native.Topmost,0,0,0,0,Native.NoActivate|Native.NoMove|Native.NoSize);
        }

        internal void StartInTray()
        {
            // Create the native message target, icon and hotkeys without showing the window first.
            new WindowInteropHelper(this).EnsureHandle();
            if (tray==null || !tray.Visible) { OpenPanel(); return; }
            StartUpdates();
        }

        internal void OpenPanel()
        {
            if (closing) return;
            if (WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
            if (!IsVisible) Show();
            KeepVisible();
            FloatPanel();
            if (ShowActivated) Activate();
        }

        void ToTray()
        {
            if (tray==null || !tray.Visible) return;
            DismissClose();
            Hide();
            Save();
        }

        void StopAll()
        {
            pointerTimer.Stop();
            StopHardware();
            foreach (Overlay layer in layers.Values) layer.Close();
            layers.Clear();
            captureFailed=false;
        }

        void FollowCursor()
        {
            System.Drawing.Point p;
            System.Drawing.Point? pos=Native.GetCursorPos(out p) ? p : (System.Drawing.Point?)null;
            foreach (Overlay layer in layers.Values) layer.Follow(pos);
        }

        void Illuminate()
        {
            bool raised=false;
            bool failed=false;
            bool follow=false,box=false;
            foreach (Screen screen in screens)
            {
                string key=screen.DeviceName;
                Shape? shape=s.OnScreen(key,screen.Primary);
                Overlay layer;
                if (!shape.HasValue)
                {
                    if (layers.TryGetValue(key,out layer)) { layer.Close(); layers.Remove(key); }
                    continue;
                }
                var profile=s.For(key);
                var area=profile.ClearTaskbar ? screen.WorkingArea : screen.Bounds;
                follow|=profile.Follow;
                box|=shape.Value==Shape.Box;
                if (!layers.TryGetValue(key,out layer))
                {
                    layer=new Overlay(area);
                    layers.Add(key,layer);
                    raised=true;
                }
                else if (layer.Area!=area) { layer.Position(area); raised=true; }
                layer.Update(profile,shape.Value,s.Exclude);
                if (s.Exclude && !layer.ExclusionActive) failed=true;
            }
            if (failed && !captureFailed)
                Warn(T("Приложение записи может видеть свет. Проверь предпросмотр.",
                       "The light may be visible in recordings. Check the capture preview."));
            captureFailed=failed;
            SyncHardware(false);
            FollowCursor();
            pointerTimer.IsEnabled=follow;
            if (raised || box)
            {
                KeepVisible();
                FloatPanel();
            }
        }

        internal void SetActive(bool enabled)
        {
            if (closing || enabled==active) return;
            if (enabled)
            {
                var current=Settings.CurrentScreens();
                if (current.Length==0) { Warn(T("Экран временно недоступен.","Display temporarily unavailable.")); return; }
                screens=current;
                s.Validate(screens);
                RefreshHardware(false);
            }
            active=enabled;
            if (enabled) Illuminate();
            else StopAll();
            UpdateTray();
            Paint();
        }

        void Changed()
        {
            if (active) Illuminate();
            Paint();
            UpdateTray();
            QueueSave();
        }

        void QueueSave()
        {
            dirty=true;
            saveTimer.Stop();
            saveTimer.Start();
        }

        internal void Command(string verb)
        {
            if (closing) return;
            switch (verb)
            {
                case "icon": RefreshTrayIcon(); break;
                case "tray": ToTray(); break;
                case "toggle": SetActive(!active); break;
                case "on": SetActive(true); break;
                case "off": SetActive(false); break;
                case "brighter": Adjust(5); break;
                case "dimmer": Adjust(-5); break;
                case "quit": Quit(); break;
                default: OpenPanel(); break;
            }
        }
    }
}

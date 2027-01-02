using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using Icon=System.Drawing.Icon;

namespace Clicknwin {
    internal static class Brand {
        internal const string DisplayName="cliknwin";
        internal static readonly string UserAgent=DisplayName+"/"+typeof(Brand).Assembly.GetName().Version.ToString(3);
        internal const string LegacyName="Click'n'Win";
        internal const string PriorName="Click’n’Win";
        internal const string CurrentExe=DisplayName+".exe",PreviousExe="clicknwin.exe";
        internal const string SearchExe=DisplayName+".Search.exe",PreviousSearchExe="ClickNWin.Search.exe";
        internal static readonly string[] Names={DisplayName,PriorName,LegacyName,"ClickNWin","Click and Win"};
        internal static bool IsProduct(string name){
            return Array.Exists(Names,value=>String.Equals(value,name,StringComparison.OrdinalIgnoreCase));
        }
        internal static bool IsExecutable(string name){
            return String.Equals(name,CurrentExe,StringComparison.OrdinalIgnoreCase)||
                   String.Equals(name,PreviousExe,StringComparison.OrdinalIgnoreCase);
        }
        // A missing executable in this very bundle can be the result of an upgrade.
        // A second copy in a different folder (or still present) belongs to its owner.
        internal static bool ReplacedExecutable(string target){
            var old=System.IO.Path.Combine(Platform.AppDir,PreviousExe);
            return String.Equals(System.IO.Path.GetFileName(Platform.Exe),CurrentExe,StringComparison.OrdinalIgnoreCase)&&
                   String.Equals(target,old,StringComparison.OrdinalIgnoreCase)&&!System.IO.File.Exists(old);
        }
        internal const string SearchName="Search";
        internal const string Translator="Click’n’Translate";
        // Reuse an existing installation's shortcuts and restore records without creating duplicates.
        internal static string StartupLink(string folder,string suffix){
            foreach(string prefix in Names){
                string existing=System.IO.Path.Combine(folder,prefix+suffix);
                if(System.IO.File.Exists(existing))return existing;
            }
            return System.IO.Path.Combine(folder,DisplayName+suffix);
        }
        internal static string StartGroup(string programs){
            foreach(string previous in Names)
                if(System.IO.Directory.Exists(System.IO.Path.Combine(programs,previous)))return previous;
            return DisplayName;
        }
        internal static string StartName{get{return StartGroup(Environment.GetFolderPath(Environment.SpecialFolder.Programs));}}
        [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int m,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file,int index,int x,int y,out IntPtr icon,out uint id,uint n,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        internal static Image Mark(int size){
            var image=new Image{Source=Platform.AssetIcon("brand",256),Width=size,Height=size,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            return image;
        }
        // Select the frame in physical pixels instead of stretching the default 32 px shell icon.
        static Icon Frame(int pixels){
            IntPtr h;uint id;
            if(PrivateExtractIcons(Platform.Exe,0,pixels,pixels,out h,out id,1,0)!=1||h==IntPtr.Zero)
                return Icon.ExtractAssociatedIcon(Platform.Exe);
            try{using(var temp=Icon.FromHandle(h))return (Icon)temp.Clone();}
            finally{DestroyIcon(h);}
        }
        internal static Icon Tray(){return Frame(Math.Max(16,System.Windows.Forms.SystemInformation.SmallIconSize.Width));}
        internal static void Attach(Window window){
            Icon small=null,large=null;
            Action refresh=()=>{
                var hwnd=new WindowInteropHelper(window).Handle;
                if(hwnd==IntPtr.Zero||Object.ReferenceEquals(window.Icon,SpaceArt.UninstallerIcon))return;
                double dpi=VisualTreeHelper.GetDpi(window).DpiScaleX;
                var s=Frame((int)Math.Round(16*dpi));var l=Frame((int)Math.Round(32*dpi));
                SendMessage(hwnd,0x80,IntPtr.Zero,s.Handle);SendMessage(hwnd,0x80,new IntPtr(1),l.Handle);
                if(small!=null)small.Dispose();if(large!=null)large.Dispose();small=s;large=l;
            };
            window.SourceInitialized+=(s,e)=>refresh();
            window.DpiChanged+=(s,e)=>window.Dispatcher.BeginInvoke(new Action(()=>{if(window.IsVisible)refresh();}));
            window.Closed+=(s,e)=>{if(small!=null)small.Dispose();if(large!=null)large.Dispose();};
        }
    }
}

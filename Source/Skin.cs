using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class Skin {
        internal static bool Dark;internal static string Mode;
        internal static event Action PaletteChanged;
        static readonly string[] Names={"Canvas","Side","Card","Button","Line","Ink","Muted","Accent","OnAccent","Selected","HeroA","HeroB","Good","Alert","FrameLine"};
        static readonly string[] Night={"#101114","#0B0C0E","#191B1F","#282B30","#19FFFFFF","#F5F6F7","#A9AFB8","#8EE4BF","#0D211D","#19372E","#19252A","#101114","#8EE4BF","#FFBE83","#303338"};
        static readonly string[] Day={"#F5F7F8","#EDF1F2","#FFFFFF","#FFFFFF","#1A102B2D","#152124","#556267","#006C54","#FFFFFF","#D5EDE5","#DBF3EC","#F4F7FA","#126B45","#9C4B13","#CAD3D4"};
        internal static Brush Brush(string hex){
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;
        }
        static string ModeFile{get{return System.IO.Path.Combine(Platform.UserStore,"theme.txt");}}
        internal static string ReadMode(){
            if(Platform.Portable)try{
                var file=new System.IO.FileInfo(ModeFile);
                if(file.Exists&&file.Length<=16){
                    Platform.EnsureNormal(file.FullName);
                    string value=System.IO.File.ReadAllText(file.FullName).Trim();
                    if(value=="system"||value=="dark"||value=="light")return value;
                }
            }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\clicknwin","Theme","system") as string??"system";
        }
        internal static void Apply(){
            Mode=ReadMode();
            Dark=Mode=="dark" || (Mode!="light"&&Platform.Dword(Platform.Personalize,"AppsUseLightTheme",1)==0);
            Paint();
        }
        internal static void Paint(){
            var col=Dark?Night:Day;
            // Preserve brush identity. Replacing resource keys invalidates every dynamic
            // lookup in the visual tree, especially expensive with an open search list.
            var resources=Application.Current.Resources;
            for(int i=0;i<Names.Length;i++){
                var brush=resources[Names[i]] as SolidColorBrush;
                var color=(Color)ColorConverter.ConvertFromString(col[i]);
                if(brush==null||brush.IsFrozen)resources[Names[i]]=new SolidColorBrush(color);
                else if(brush.Color!=color)brush.Color=color;
            }
            var glow=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#131617":"#F0F6F5")).Color,0));
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#111214":"#F5F7F8")).Color,.48));
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#101114":"#F6F7F8")).Color,1));
            var old=resources["Surface"] as LinearGradientBrush;
            if(old==null||old.IsFrozen)resources["Surface"]=glow;
            else old.GradientStops=glow.GradientStops;
            if(PaletteChanged!=null)PaletteChanged();
        }
        internal static void Cycle(){
            SetMode(Dark?"light":"dark");
        }
        internal static void SetMode(string next){
            if(Platform.Portable)Platform.AtomicWrite(ModeFile,System.Text.Encoding.ASCII.GetBytes(next));
            else Registry.SetValue(@"HKEY_CURRENT_USER\Software\clicknwin","Theme",next);
            Apply();
        }
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
        internal static void Chrome(Window w){
            int dark=Dark?1:0;IntPtr hwnd=new System.Windows.Interop.WindowInteropHelper(w).Handle;
            if(hwnd!=IntPtr.Zero){
                DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));
                if(!Platform.Windows.IsWindows11)return;
                int round=2;DwmSetWindowAttribute(hwnd,33,ref round,sizeof(int));
                int caption=Dark?0x0E0C0B:0xF2F1ED;
                DwmSetWindowAttribute(hwnd,35,ref caption,sizeof(int));
            }
        }
    }
}

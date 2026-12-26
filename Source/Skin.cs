using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class Skin {
        internal static bool Dark;internal static string Mode;
        internal static event Action PaletteChanged;
        static readonly string[] Names={"Canvas","Side","Card","Button","Line","Ink","Muted","Accent","OnAccent","Selected","HeroA","HeroB","Good","Alert"};
        static readonly string[] Night={"#111620","#0C111B","#1C2330","#293446","#19FFFFFF","#F2F6FC","#ABB8CD","#8EC9FF","#081C26","#203B5D","#1E2127","#111620","#80D8AF","#FFBE83"};
        static readonly string[] Day={"#F6F8FC","#E9EFF8","#FFFFFF","#FFFFFF","#19000000","#152035","#55637B","#0067C0","#FFFFFF","#D4E7FF","#EDF4FE","#F6F2F9","#126B45","#9C4B13"};
        internal static Brush Brush(string hex){
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;
        }
        internal static void Apply(){
            Mode=Registry.GetValue(@"HKEY_CURRENT_USER\Software\clicknwin","Theme","system") as string??"system";
            Dark=Mode=="dark" || (Mode!="light"&&Platform.Dword(Platform.Personalize,"AppsUseLightTheme",1)==0);
            Paint();
        }
        internal static void Paint(){
            var col=Dark?Night:Day;
            for(int i=0;i<Names.Length;i++)Application.Current.Resources[Names[i]]=Brush(col[i]);
            var glow=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#151D2C":"#E3EFFD")).Color,0));
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#121925":"#F3F5F8")).Color,.48));
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#111620":"#F6F8FC")).Color,1));
            glow.Freeze();Application.Current.Resources["Surface"]=glow;
            if(PaletteChanged!=null)PaletteChanged();
        }
        internal static void Cycle(){
            string next=Mode=="system"?"light":Mode=="light"?"dark":"system";
            Registry.SetValue(@"HKEY_CURRENT_USER\Software\clicknwin","Theme",next);Apply();
        }
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
        internal static void Chrome(Window w){
            int dark=Dark?1:0;IntPtr hwnd=new System.Windows.Interop.WindowInteropHelper(w).Handle;
            if(hwnd!=IntPtr.Zero){
                DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));
                int round=2;DwmSetWindowAttribute(hwnd,33,ref round,sizeof(int));
                int caption=Dark?0x1B110C:0xFAF2EA;
                DwmSetWindowAttribute(hwnd,35,ref caption,sizeof(int));
            }
        }
    }
}

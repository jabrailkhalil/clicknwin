using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Clicknwin {
    internal static partial class CursorTheme {
        internal sealed class Set {
            internal string Id,Name,Scheme;
            internal string[] Paths;
        }
        // Windows stores Pin before Person in the scheme string but exposes
        // both as named values in HKCU. Do not copy the localization resource.
        static Set WindowsSet(int size){
            string root=Path.Combine(Platform.Win,"Cursors");
            string suffix=size==64?"_xl":size==48?"_l":"";
            using(var schemes=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes")){
                if(schemes==null)return null;
                foreach(string scheme in schemes.GetValueNames()){
                    string[] paths=Convert.ToString(schemes.GetValue(scheme)).Split(',').Take(17).ToArray();
                    if(paths.Length!=17||!String.Equals(Path.GetFileName(paths[0]),"aero_arrow"+suffix+".cur",StringComparison.OrdinalIgnoreCase))continue;
                    if(paths.Any(x=>x!=""&&(!String.Equals(Path.GetDirectoryName(x),root,StringComparison.OrdinalIgnoreCase)||!File.Exists(x))))continue;
                    var swap=paths[15];paths[15]=paths[16];paths[16]=swap;
                    return new Set{Id="standard",Name=L.S("Windows · Стандарт","Windows default","Windows 默认"),Scheme=scheme,Paths=paths};
                }
            }
            return null;
        }
        // Reference the installed theme in place. Never package or overwrite it.
        static Set LocalDark(){
            string root=Path.Combine(Platform.Win,"Cursors","W11_dark_v2.2");
            if(!Directory.Exists(root))return null;
            var paths=Files.Select(f=>Path.Combine(root,f=="working.cur"?"working.ani":f=="busy.cur"?"busy.ani":f)).ToArray();
            if(!paths.All(File.Exists))return null;
            return new Set{Id="local-dark",Name="W11 Dark",Scheme="W11 Dark",Paths=paths};
        }
        internal static List<Set> Additional(){
            var sets=new List<Set>();
            var standard=WindowsSet(32);
            if(standard!=null)sets.Add(standard);
            sets.Add(new Set{Id=CursorArt.Id(CursorArt.Contour),Name="Contour"});
            var local=LocalDark();if(local!=null)sets.Add(local);
            sets.Add(new Set{Id=CursorArt.Id(CursorArt.Arc),Name=CursorArt.Names[CursorArt.Arc]});
            for(int i=0;i<CursorArt.Names.Length;i++)
                if(i!=CursorArt.Arc&&i!=CursorArt.Contour)sets.Add(new Set{Id=CursorArt.Id(i),Name=CursorArt.Names[i]});
            return sets;
        }
        static void Validate(string path){
            if(path=="")return;
            Platform.EnsureNormal(path);
            if(!UninstallCatalog.ValidLocal(path)||new FileInfo(path).Length>(path.EndsWith(".ani",StringComparison.OrdinalIgnoreCase)?4194304:2097152))throw new InvalidDataException(path);
            var handle=LoadCursorFromFile(path);if(handle==IntPtr.Zero)throw new InvalidDataException(path);
            DestroyCursor(handle);
        }
        static Image PreviewImage(BitmapSource icon){
            // Transparent padding depends on the hotspot. Centre the visible shape
            // in a fixed cell, ignoring faint shadow pixels when measuring bounds.
            int w=icon.PixelWidth,h=icon.PixelHeight,left=w,top=h,right=0,bottom=0;
            var pixels=new byte[w*h*4];
            new FormatConvertedBitmap(icon,PixelFormats.Bgra32,null,0).CopyPixels(pixels,w*4,0);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                if(pixels[(y*w+x)*4+3]<128)continue;
                left=Math.Min(x,left);right=Math.Max(x+1,right);
                top=Math.Min(y,top);bottom=Math.Max(y+1,bottom);
            }
            double dx=Math.Round(16.0*(w-left-right)/w),dy=Math.Round(16.0*(h-top-bottom)/h);
            var image=new Image{Source=icon,Width=32,Height=32,Margin=new Thickness(7+dx,8+dy,7-dx,8-dy),
                SnapsToDevicePixels=true,UseLayoutRounding=true,IsHitTestVisible=false};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            return image;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr LoadImage(IntPtr module,string file,uint type,int x,int y,uint flags);
        internal static Image Preview(string path){return NativePreview(path,0);}
        static Image NativePreview(string path,int extent){
            Platform.EnsureNormal(path);
            var handle=extent==0?LoadCursorFromFile(path):LoadImage(IntPtr.Zero,path,2,extent,extent,16);if(handle==IntPtr.Zero)throw new InvalidDataException();
            try{
                var icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                icon.Freeze();return PreviewImage(icon);
            }finally{DestroyCursor(handle);}
        }
    }
    internal partial class Shell {
        static string LicenseTitle{get{return L.S("Компоненты и лицензии","Components and licenses","组件和许可");}}
        void Licenses(){
            var w=new Sheet(this,LicenseTitle,Brand.DisplayName,true);
            Action<string,string,string> intro=(title,hint,url)=>{
                var line=V.Grid(-1,34);line.Margin=new Thickness(0,9,0,9);
                V.At(line,V.Stack(V.Text(title,14,"Ink",true),V.Text(hint,12,"Muted")));
                V.At(line,V.IconButton("\uE8A7",title+" · "+url,()=>{try{Platform.Open(url);}catch(Exception e){Error(title,e);}}),1);
                if(w.Body.Children.Count>0)w.Body.Children.Add(V.Rule());
                w.Body.Children.Add(line);
            };
            var player=V.Btn("TaskbarPlayer · Robert-Jan · MIT",()=>Sheet.Report(this,"TaskbarPlayer · MIT",System.Text.Encoding.UTF8.GetString(Platform.Resource("TaskbarPlayer-LICENSE.txt")),true));
            player.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(player);
            intro("WinUtil · CT Tech Group LLC","MIT · config/applications.json · aae45786","https://github.com/ChrisTitusTech/winutil/tree/aae45786e58737aa1eb8d6694d20100178a07895");
            w.Body.Children.Add(V.Btn("WinUtil · MIT",()=>Sheet.Report(w,"WinUtil",System.Text.Encoding.UTF8.GetString(Platform.Resource("WinUtil-LICENSE.txt")))));
            string owners=L.S("Логотипы принадлежат владельцам программ и служат для их распознавания.","Logos belong to their respective owners and identify the apps.","标志归各自所有者所有，仅用于识别应用。");
            intro("Package Icons · Winhance",owners,"https://github.com/memstechtips/package-icons/tree/073e44564dd6222e9d1716f623fc3177bda9e534");
            intro("UniGetUI · Devolutions + site icons",owners,"https://github.com/Devolutions/UniGetUI/tree/main/WebBasedData");
            intro("Komi Store · Komi Store Foundation","Apache-2.0 · "+owners,"https://github.com/komi-store/komi-store/tree/1ff45b15dfa8d36933406a08202f3135ea6409ae");
            intro("FlClash · concord-net","GPL-3.0 · "+owners,"https://github.com/concord-net/FlClash/tree/3bd22c49e67c1ae805a6278d102bd317435ad844");
            intro("v2rayN · 2dust","GPL-3.0 · "+owners,"https://github.com/2dust/v2rayN/tree/78a52fa24dd3baab1af822a341eb3047ee13d792");
            intro("Devicon · konpa","MIT · v2.16.0 · Visual Studio","https://github.com/devicons/devicon/tree/v2.16.0");
            w.Body.Children.Add(V.Btn("Devicon · MIT",()=>Sheet.Report(w,"Devicon",System.Text.Encoding.UTF8.GetString(Platform.Resource("Devicon-LICENSE.txt")))));
            intro("Xynapse · Jabrail","MIT","https://github.com/jabrailkhalil/xynapse/releases");
            intro("FluentFlyout · unchihugo",L.S("Идея карточки плеера · GPL-3.0","Media card inspiration · GPL-3.0","媒体卡片设计参考 · GPL-3.0"),"https://github.com/unchihugo/FluentFlyout");
            intro("TranslucentTB 2026.4 · ExplorerTAP",L.S("GPLv3. Подписанная библиотека для оформления панели задач загружается в Проводник до выхода из системы. Исходники и лицензия рядом с EXE.",
                "GPLv3. The signed renderer can remain in Explorer until sign-out. Source and license are beside the executable.","GPLv3。签名库可能在资源管理器内保留至注销。源码和许可位于程序目录。"),"https://github.com/TranslucentTB/TranslucentTB/tree/2026.4/ExplorerTAP");
            w.ActionButton(L.T("Закрыть"),true,true);w.ShowDialog();
        }
    }
}

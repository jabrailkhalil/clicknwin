using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clicknwin {
    internal static partial class CursorTheme {
        internal sealed class Set {
            internal string Id,Name,Scheme;
            internal bool Dark,Local;
            internal string[] Paths;
        }
        static readonly string[] Moga={"Normal Select.cur","Help Select.cur","Working In Background.ani","Busy.ani","Precision Select.cur","Text Select.cur","HandWriting.cur","Unavailable.cur","Vertical Resize.cur","Horizontal Resize.cur","Diagonal Resize 1.cur","Diagonal Resize 2.cur","Move.cur","Alternate Select.cur","Link Select.cur","Person Select.cur","Location Select.cur"};
        static string LocalSets {get{return Path.Combine(Platform.UserStore,"Cursors","Imported");}}
        internal static List<Set> Additional(){
            var sets=new List<Set>();
            string root=Path.Combine(Platform.Win,"Cursors");
            using(var schemes=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes")){
                if(schemes!=null){
                    Action<string,string,string,bool> add=(id,scheme,label,dark)=>{
                        var paths=Convert.ToString(schemes.GetValue(scheme)).Split(',').Take(17).ToArray();
                        if(paths.Length!=17||paths[0]==""||paths.Any(x=>x!=""&&(!String.Equals(Path.GetDirectoryName(x),root,StringComparison.OrdinalIgnoreCase)||!File.Exists(x))))return;
                        var swap=paths[15];paths[15]=paths[16];paths[16]=swap;
                        sets.Add(new Set{Id=id,Name=label,Scheme=scheme,Paths=paths,Dark=dark});
                    };
                    add("standard","Windows Aero",L.S("Windows · Стандарт","Windows default","Windows 默认"),false);
                    add("large","Windows Aero L",L.S("Windows · Крупный","Windows · Large","Windows · 大号"),false);
                    add("black","Windows Black",L.S("Контрастный","High contrast","高对比度"),true);
                    add("inverted","Windows Inverted",L.S("Инверсия","Inverted","反色"),true);
                    add("magnified","Magnified",L.S("Увеличенный","Magnified","放大"),false);
                }
            }
            if(Directory.Exists(LocalSets)){
                Platform.EnsureNormal(LocalSets);
                foreach(var dir in Directory.EnumerateDirectories(LocalSets).Take(24)){
                    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
                    var paths=Files.Select(f=>Path.Combine(dir,f)).ToArray();
                    if(!paths.All(File.Exists))continue;
                    string name=Path.GetFileName(dir);
                    sets.Add(new Set{Id="local-"+name,Name=name,Scheme=name,Paths=paths,Dark=name.StartsWith("Bibata Classic")||name.IndexOf("black",StringComparison.OrdinalIgnoreCase)>=0||name.IndexOf("dark",StringComparison.OrdinalIgnoreCase)>=0,Local=true});
                }
            }
            return sets;
        }
        static void Validate(string path){
            if(path=="")return;
            Platform.EnsureNormal(path);
            if(!UninstallCatalog.ValidLocal(path)||new FileInfo(path).Length>(path.EndsWith(".ani",StringComparison.OrdinalIgnoreCase)?4194304:2097152))throw new InvalidDataException(path);
            var handle=LoadCursorFromFile(path);if(handle==IntPtr.Zero)throw new InvalidDataException(path);
            DestroyCursor(handle);
        }
        internal static Image Preview(string path){
            Platform.EnsureNormal(path);
            var handle=LoadCursorFromFile(path);if(handle==IntPtr.Zero)throw new InvalidDataException();
            try{
                var icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                icon.Freeze();return new Image{Source=icon,Width=33,Height=33,Margin=new Thickness(5,0,5,0)};
            }finally{DestroyCursor(handle);}
        }
        internal static void Import(string path){
            if(!UninstallCatalog.ValidLocal(path))throw new InvalidDataException(Title);
            Platform.EnsureNormal(path);
            string folder=Directory.Exists(Path.Combine(path,"cursor"))?Path.Combine(path,"cursor"):path;
            var src=File.Exists(Path.Combine(folder,Files[0]))?Files:Moga;
            if(!src.All(n=>File.Exists(Path.Combine(folder,n))))throw new IOException(L.S("Нужны все 17 файлов в формате W11 или Moga.","Select all 17 files in a W11 or Moga folder.","请选择带有全部 17 个指针文件的 W11 或 Moga 文件夹。"));
            string name=Path.GetFileName(path);
            if(name.Length>56||name.Trim()!=name||name.EndsWith(".")||name.Any(Char.IsControl))throw new InvalidDataException(Title);
            string dest=Path.Combine(LocalSets,name);
            Platform.EnsureNormal(dest);
            if(Directory.Exists(dest)||Directory.Exists(LocalSets)&&Directory.EnumerateDirectories(LocalSets).Take(24).Count()==24)
                throw new IOException(L.S("Набор уже добавлен или достигнут лимит в 24 набора.","Set already imported or limit of 24 reached.","已导入该方案或已达到 24 个方案上限。"));
            var data=new byte[17][];
            for(int i=0;i<17;i++){
                string file=Path.Combine(folder,src[i]);Validate(file);
                data[i]=File.ReadAllBytes(file);
            }
            Directory.CreateDirectory(LocalSets);
            string stage=Path.Combine(LocalSets,"."+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try{
                for(int i=0;i<17;i++){
                    string f=Path.Combine(stage,Files[i]);File.WriteAllBytes(f,data[i]);Validate(f);
                }
                Directory.Move(stage,dest);
            }finally{
                if(Directory.Exists(stage)){
                    foreach(string n in Files){string file=Path.Combine(stage,n);if(File.Exists(file))File.Delete(file);}
                    Directory.Delete(stage);
                }
            }
        }
    }
    internal partial class Shell {
        static string LicenseTitle{get{return L.S("Компоненты и лицензии","Components and licenses","组件和许可");}}
        void Licenses(){
            var w=new Sheet(this,LicenseTitle,Brand.DisplayName,true);
            Action<string,string,string> intro=(title,hint,url)=>{
                var b=V.Btn(title+"  ↗",()=>{try{Platform.Open(url);}catch(Exception e){Error(title,e);}});
                b.HorizontalAlignment=HorizontalAlignment.Left;b.ToolTip=url;
                w.Body.Children.Add(b);
                var p=V.Text(hint,13,"Muted");p.Margin=V.M(4,14);w.Body.Children.Add(p);
            };
            intro("WinUtil · CT Tech Group LLC","MIT · config/applications.json · aae45786","https://github.com/ChrisTitusTech/winutil/tree/aae45786e58737aa1eb8d6694d20100178a07895");
            w.Body.Children.Add(V.Btn("WinUtil · MIT",()=>Sheet.Report(w,"WinUtil",System.Text.Encoding.UTF8.GetString(Platform.Resource("WinUtil-LICENSE.txt")))));
            string owners=L.S("Логотипы принадлежат владельцам программ и служат для их распознавания.","Logos belong to their respective owners and identify the apps.","标志归各自所有者所有，仅用于识别应用。");
            intro("Package Icons · Winhance",owners,"https://github.com/memstechtips/package-icons/tree/073e44564dd6222e9d1716f623fc3177bda9e534");
            intro("UniGetUI · Devolutions + site icons",owners,"https://github.com/Devolutions/UniGetUI/tree/main/WebBasedData");
            intro("Devicon · konpa","MIT · v2.16.0 · Visual Studio","https://github.com/devicons/devicon/tree/v2.16.0");
            w.Body.Children.Add(V.Btn("Devicon · MIT",()=>Sheet.Report(w,"Devicon",System.Text.Encoding.UTF8.GetString(Platform.Resource("Devicon-LICENSE.txt")))));
            intro("Xynapse · Jabrail","MIT · 1.108.1","https://github.com/jabrailkhalil/xynapse");
            intro("FluentFlyout · unchihugo",L.S("Идея карточки плеера · GPL-3.0","Media card inspiration · GPL-3.0","媒体卡片设计参考 · GPL-3.0"),"https://github.com/unchihugo/FluentFlyout");
            intro("Bibata · Kaiz Ahmed","GPL-3.0 · v2.0.7","https://github.com/ful1e5/Bibata_Cursor/tree/v2.0.7");
            intro("W11 Cursors · Jepri Creations",L.S("Версия 2.2. Бесплатное распространение с указанием авторства. Другие наборы доступны на странице автора.",
                "Version 2.2. Free redistribution with credit. More sets on the creator’s profile.","版本 2.2，署名后允许免费分发。更多方案见作者主页。"),"https://www.deviantart.com/jepricreations");
            intro("Moga · moyash",L.S("Поддержка импорта из локальной папки.","Import from a local folder.","支持从本地文件夹导入。"),"https://ko-fi.com/moyash");
            intro("TranslucentTB 2026.4 · ExplorerTAP",L.S("GPLv3. Подписанная библиотека для оформления панели задач загружается в Проводник до выхода из системы. Исходники и лицензия рядом с EXE.",
                "GPLv3. The signed renderer can remain in Explorer until sign-out. Source and license are beside the executable.","GPLv3。签名库可能在资源管理器内保留至注销。源码和许可位于程序目录。"),"https://github.com/TranslucentTB/TranslucentTB/tree/2026.4/ExplorerTAP");
            w.ActionButton(L.T("Закрыть"),true,true);w.ShowDialog();
        }
    }
}

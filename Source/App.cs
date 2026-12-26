using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using Microsoft.Win32;

[assembly:System.Reflection.AssemblyTitle(Clicknwin.Brand.DisplayName)]
[assembly:System.Reflection.AssemblyProduct(Clicknwin.Brand.DisplayName)]
[assembly:System.Reflection.AssemblyDescription("Локальная настройка Windows")]
[assembly:System.Reflection.AssemblyVersion("0.19.1.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace Clicknwin {
    internal class Program {
        [STAThread] public static int Main(string[] args){
            try{
                AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
                    string name=new System.Reflection.AssemblyName(e.Name).Name;
                    if(name!="AsmResolver" && name!="AsmResolver.PE" && name!="AsmResolver.PE.File")return null;
                    return System.Reflection.Assembly.Load(Platform.Resource(name+".dll"));
                };
                L.Initialize();
                if(args.Length==3 && args[0]=="--worker")return Worker.Serve(args[1],args[2]);
                if(args.Length==1 && args[0]=="--probe-arrow")return ArrowCheck.Probe();
                if(args.Length==1 && args[0]=="--tray-bin")return TrayBin.Run();
                if(args.Length==1 && args[0]=="--folder-thumbnails")return FolderThumbnails.Run();
                if(args.Length==2 && args[0]=="--tray-open")return TrayStartup.Open(args[1]);
                bool action=(args.Length==2 || args.Length==3) && args[0]=="--menu" && ShellCommands.Rich(args[1]);
                if(!action && (args.Length==2 || args.Length==3) && args[0]=="--menu")return ShellCommands.Run(args);
                if(args.Length==3 && args[0]=="--probe-tone")return Array.IndexOf(IconPalette.Tones,args[1])>=0 && IconPalette.MatchesTone(ShellPreview.Read(Path.GetFullPath(args[2]),128),args[1])?0:3;
                if(args.Length==2 && args[0]=="--probe-gray")return IconPalette.IsGray(ShellPreview.Read(Path.GetFullPath(args[1]),128))?0:3;
                if(args.Length==2 && args[0]=="--probe-blue")return ShellPreview.LooksBlue(ShellPreview.Read(Path.GetFullPath(args[1]),128))?0:3;
                if(args.Length==2 && args[0]=="--read-preview"){ShellPreview.WritePreview(Path.GetFullPath(args[1]));return 0;}
                if(args.Length==2&&args[0]=="--copy-path"){
                    string path=Path.GetFullPath(args[1]);Clipboard.SetDataObject(path,true);return 0;
                }
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                Skin.Apply();using(var src=new MemoryStream(Platform.Resource("theme.xaml")))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(src));
                if(args.Length==1 && args[0]=="--music-bar")return MusicHost.Run(app);
                Catalog.Init();
                var w=new Shell(args.Length==2 && args[0]=="--folder"?args[1]:null);
                if(action)w.FromMenu(args[1],args.Length==3?Path.GetFullPath(args[2]):null);
                app.DispatcherUnhandledException+=(s,e)=>{e.Handled=true;w.InterfaceError(e.Exception);};
                return app.Run(w);
            }catch(Exception e){
                if(args.Length>0 && (args[0]=="--tray-open"||args[0]=="--tray-bin"||args[0]=="--music-bar")){
                    try{Journal.Add(args[0]=="--music-bar"?L.T("Музыка на панели задач"):L.T("Запуск в трее"),L.T("Ошибка"),e.GetBaseException().Message);}catch{}return 1;
                }
                if(args.Length==0||(args[0]!="--worker"&&!args[0].StartsWith("--probe-",StringComparison.Ordinal)&&args[0]!="--read-preview"))MessageBox.Show(e.GetBaseException().Message,Brand.DisplayName,MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
    }
    internal static class Skin {
        internal static bool Dark;internal static string Mode;
        internal static event Action PaletteChanged;
        static readonly string[] Names={"Canvas","Side","Card","Button","Line","Ink","Muted","Accent","OnAccent","Selected","HeroA","HeroB","Good","Alert"};
        static readonly string[] Night={"#202126","#24262C","#2D2E34","#3A3B40","#17FFFFFF","#F8F9FB","#BCC0CA","#67C8FF","#081C26","#15FFFFFF","#1E2127","#24212B","#80D8AF","#FFBE83"};
        static readonly string[] Day={"#F3F5F8","#F1F5FC","#FEFEFF","#FFFFFF","#19000000","#191C23","#5B616C","#0067C0","#FFFFFF","#0D000000","#EDF4FE","#F6F2F9","#126B45","#9C4B13"};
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
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#192738":"#E3EFFD")).Color,0));
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#202125":"#F3F5F8")).Color,.48));
            glow.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(Dark?"#24212B":"#F4F0FB")).Color,1));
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
                int caption=Dark?0x27211E:0xFAF2EA;
                DwmSetWindowAttribute(hwnd,35,ref caption,sizeof(int));
            }
        }
    }
    internal class Entry {public string Name,Text,State;public DateTime Time;}
    internal static class Journal {
        internal static readonly string FilePath=Path.Combine(Platform.UserStore,"journal.tsv");
        static string Encode(string s){return Convert.ToBase64String(Encoding.UTF8.GetBytes(s??""));}
        static string Decode(string s){return Encoding.UTF8.GetString(Convert.FromBase64String(s));}
        internal static List<Entry> Read(){
            var list=new List<Entry>();if(!File.Exists(FilePath))return list;
            using(var f=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var r=new StreamReader(f,Encoding.UTF8)){
                string line;while((line=r.ReadLine())!=null){
                    var p=line.Split('\t');if(p.Length!=4)continue;DateTime t;
                    if(!DateTime.TryParseExact(p[0],"O",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out t))continue;
                    try{list.Add(new Entry{Time=t.ToLocalTime(),State=p[1],Name=Decode(p[2]),Text=Decode(p[3])});}catch(FormatException){}
                }
            }
            list.Reverse();return list;
        }
        internal static void Add(string title,string state,string message){
            Directory.CreateDirectory(Platform.UserStore);
            Platform.EnsureNormal(FilePath);
            string body=message.Length>32000?message.Substring(0,32000)+"\r\n…":message;
            string line=DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture)+"\t"+state+"\t"+Encode(title)+"\t"+Encode(body)+Environment.NewLine;
            using(var f=new FileStream(FilePath,FileMode.Append,FileAccess.Write,FileShare.Read)){
                var bytes=Encoding.UTF8.GetBytes(line);f.Write(bytes,0,bytes.Length);
            }
        }
    }
}


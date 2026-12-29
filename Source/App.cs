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
[assembly:System.Reflection.AssemblyVersion("0.23.0.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace Clicknwin {
    internal class Program {
        // Repoint only existing, identified links. Upgrading must not opt the
        // user back into a disabled integration, or start a background host.
        static void UpgradeTools(){
            try{ShellCommands.UpgradePaths();}
            catch(Exception ex){Trace.TraceWarning("Menu commands: "+ex.Message);}
            foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.DesktopDirectory}){
                try{FindLink.UpgradePersonalTools(Environment.GetFolderPath(folder));}
                catch(Exception ex){Trace.TraceWarning("Tool shortcut: "+ex.Message);}
            }
        }
        [STAThread] public static int Main(string[] args){
            try{
                AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
                    string name=new System.Reflection.AssemblyName(e.Name).Name;
                    if(name!="AsmResolver" && name!="AsmResolver.PE" && name!="AsmResolver.PE.File")return null;
                    return System.Reflection.Assembly.Load(Platform.Resource(name+".dll"));
                };
                if(args.Length==1&&(args[0]=="--install-login"||args[0]=="--uninstall-login")){
                    if(!AppRelease.Installed)return 2;
                    try{
                        if(args[0]=="--install-login")ServiceLogin.InitializeDefaults();
                        else ServiceLogin.RemoveOwnLogin();
                        return 0;
                    }catch(Exception){return 1;}
                }
                if(args.Length==1&&(args[0]=="--apply-release"||args[0]=="--apply-release-tray"))return AppRelease.Apply(args[0]=="--apply-release-tray");
                L.Initialize();
                if(args.Length==1&&args[0]=="--upgrade-links"){
                    if(!AppRelease.Installed)return 2;
                    try{ServiceLogin.UpgradeLogin();}
                    catch(Exception ex){Trace.TraceWarning("Startup shortcut: "+ex.Message);}
                    UpgradeTools();
                    return 0;
                }
                if(args.Length==3 && args[0]=="--worker")return Worker.Serve(args[1],args[2]);
                if(args.Length==1 && (args[0]==TaskbarEngine.Command||args[0]==TaskbarEngine.GlassCommand))return TaskbarEngine.Run(args[0]==TaskbarEngine.GlassCommand);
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
                if(args.Length==1 && (args[0]=="--find"||args[0]=="--pin-search"))return FindLink.Run(app,args[0]=="--pin-search");
                Catalog.Init();
                if(args.Length==0||args.Length==1&&args[0]==Shell.TrayCommand){
                    UpgradeTools();
                    try{ContextMenu.RefreshFolderVerb();}
                    catch(Exception ex){Trace.TraceWarning("Folder command: "+ex.Message);}
                    return Shell.RunMain(app,args.Length!=0);
                }
                bool removal=args.Length==1&&args[0]=="--uninstall";
                if(removal)FindLink.IdentifyUninstaller();
                var w=new Shell(args.Length==2 && args[0]=="--folder"?args[1]:null);
                if(removal)w.OpenUninstaller();
                if(action)w.FromMenu(args[1],args.Length==3?Path.GetFullPath(args[2]):null);
                app.DispatcherUnhandledException+=(s,e)=>{e.Handled=true;w.InterfaceError(e.Exception);};
                return app.Run(w);
            }catch(Exception e){
                if(args.Length>0 && (args[0]==Shell.TrayCommand||args[0]==TaskbarEngine.Command||args[0]==TaskbarEngine.GlassCommand||args[0]=="--tray-open"||args[0]=="--tray-bin"||args[0]=="--music-bar")){
                    try{Journal.Add(args[0]=="--music-bar"?L.T("Музыка на панели задач"):L.T("Запуск в трее"),L.T("Ошибка"),e.GetBaseException().Message);}catch{}return 1;
                }
                if(args.Length==0||(args[0]!="--worker"&&!args[0].StartsWith("--probe-",StringComparison.Ordinal)&&args[0]!="--read-preview"))MessageBox.Show(e.GetBaseException().Message,Brand.DisplayName,MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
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


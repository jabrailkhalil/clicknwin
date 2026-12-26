using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class TrayApp {
        internal readonly string Id,Name,Art,Package,Family,Task,AppId,Args;
        readonly string description;
        internal string Description {get{return Id=="find"?L.S("Встроенный поиск файлов и папок","Built-in file and folder search","内置文件和文件夹搜索"):L.T(description);}}
        internal string SearchText {
            get {
                string extra="";
                switch(Id){
                    case "beam":extra="лампа софтбин софтбим кольцевой свет SoftBin ring light 补光灯";break;
                    case "translate":
                        extra="ClicknTranslate Click’n’Translate Click and Translate кликнтрайслейт кликнтранслейт клик энд транслейт переводчик "+
                            "OCR screenshot screen capture extract text from image to text Text Extractor скриншот распознование распознание распознать "+
                            "текст с картинки изображения снимка фото выделенного текста снимок снимков экрана скопировать извлечь 截图 文字识别 识别文字 图片转文字 屏幕取词";
                        break;
                    case "firefox":extra="мозилла фаерфокс файрфокс лиса";break;
                    case "chrome":extra="хром";break;
                    case "cent":extra="цент";break;
                    case "rgb":extra="open rgb подсветка опенргб светодиоды цвета rgb lighting led 灯效";break;
                    case "edge":extra="эдж";break;
                    case "find":extra="поиск файлов и папок найти файл поиск по диску everything эверифинг эверитинг файлы искать find files folders file search pdf freespace 文件搜索 查找文件";break;
                    case "everything":extra="эверифинг эверитинг файлы file search 文件搜索";break;
                }
                if(DirectInstall.Browser(Id))extra+=" браузер браузеры browser browsers 浏览器";
                return Name+" "+L.Keywords(description)+" "+Id+" "+extra;
            }
        }
        internal readonly string[] Processes;
        internal TrayApp(string id,string name,string desc,string art,string processes,string package=null,string args="",string family=null,string appId=null,string task=null){
            Id=id;Name=name;description=desc;Art=art;Package=package;Args=args;Family=family;AppId=appId;Task=task;
            Processes=processes.Split(',');
        }
        internal static readonly TrayApp Find=new TrayApp("find",Brand.SearchName,"Поиск файлов","search","clicknwin");
        // Retain legacy startup recognition for users of the old search integration.
        internal static readonly TrayApp[] All={
            new TrayApp("bin","MiniBin","Корзина в области уведомлений","clean","MiniBin"),
            new TrayApp("ear","EarTrumpet","Громкость отдельных приложений","board","EarTrumpet","9NBLGGH516XP","","40459File-New-Project.EarTrumpet_1sdd7yawvg6ne","EarTrumpet","EarTrumpet"),
            new TrayApp("monitor","Monitorian","Яркость подключённых мониторов","bright","MonitorianPlus,Monitorian","9NW33J738BL0","","10186emoacht.Monitorian_0q7myvhtpbc7w","Monitorian","MonitorianStartupTask"),
            new TrayApp("beam","Softbeam","Кольцевая лампа для видеозвонков","bright","Softbeam",null,"--login-tray"),
            new TrayApp("translate",Brand.Translator,"Распознавание и перевод текста с экрана","apps","ClicknTranslateApp,ClicknTranslate",null,"--autostart"),
            new TrayApp("everything","Everything","Мгновенный поиск по именам файлов","list","Everything,Everything64,Everything32,Everything-1.5a,Everything64-1.5a,EverythingPortable","voidtools.Everything","-startup"),
            new TrayApp("quicklook","QuickLook","Просмотр файлов по пробелу","media","QuickLook","9NV4BS3L1H4S","","21090PaddyXu.QuickLook_egxr34yet59cg","Main","QuickLookTask"),
            new TrayApp("rgb","OpenRGB","Управление подсветкой устройств","color","OpenRGB","OpenRGB.OpenRGB","--startminimized")
        };
        internal static TrayApp ById(string id){return All.First(a=>a.Id==id);}
        internal string Aumid {get{return Family+"!"+AppId;}}
        internal string PackageData{get{return Family==null?null:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Packages",Family);}}
        internal bool Store{get{return Family!=null && Registered(Family);}}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern int GetPackagesByPackageFamily(string name,ref uint count,IntPtr names,ref uint len,IntPtr buffer);
        internal static bool Registered(string family){
            if(String.IsNullOrEmpty(family))return false;
            uint count=0,len=0;
            try{int status=GetPackagesByPackageFamily(family,ref count,IntPtr.Zero,ref len,IntPtr.Zero);return (status==122||status==0)&&count>0;}
            catch(EntryPointNotFoundException){return false;}
            catch(DllNotFoundException){return false;}
        }
        internal string RunningFile(){
            int session=Process.GetCurrentProcess().SessionId;
            foreach(var name in Processes)foreach(var p in Process.GetProcessesByName(name))using(p){
                try{if(p.SessionId==session)return p.MainModule.FileName;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
            }
            return null;
        }
        internal string DefaultExe {get{return (Id=="translate"?"ClicknTranslate":Id=="everything"?"Everything":Processes.Last())+".exe";}}
        internal bool Accepts(string path){
            return !String.IsNullOrWhiteSpace(path) && File.Exists(path) &&
                (Processes.Any(p=>String.Equals(p+".exe",Path.GetFileName(path),StringComparison.OrdinalIgnoreCase)) || Id=="beam"&&SoftbeamAdapter.CopyName(path));
        }
        internal string NormalPath(string path){
            if(!Accepts(path))return null;
            if(Id=="translate" && Path.GetFileName(path).Equals("ClicknTranslateApp.exe",StringComparison.OrdinalIgnoreCase)){
                string launcher=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path),"..",DefaultExe));
                if(File.Exists(launcher))return launcher;
            }
            return Path.GetFullPath(path);
        }
        static string Paths=@"HKEY_CURRENT_USER\Software\clicknwin\TrayPaths";
        internal void Remember(string path){
            string valid=NormalPath(path);
            if(valid==null)throw new IOException(L.T("Ожидается файл ")+DefaultExe+".");
            if(path.StartsWith(@"\\") || path.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps") + "\\",StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("Укажите локальную переносимую копию приложения."));
            Registry.SetValue(Paths,Id,valid);
        }
        internal string Locate(string running){
            string chosen=Registry.GetValue(Paths,Id,null) as string;
            var specified=String.IsNullOrEmpty(chosen)||chosen.StartsWith(@"\\")?null:NormalPath(chosen);
            if(specified!=null)return specified;
            if(Id=="everything" && EverythingDark.Valid(EverythingDark.Target))return EverythingDark.Target;
            if(Id=="beam" && SoftbeamAdapter.Valid(SoftbeamAdapter.Target))return SoftbeamAdapter.Target;
            if(DirectInstall.Browser(Id))return DirectInstall.Locate(Id)??PortableApps.Find(this);
            if(running!=null && Accepts(running))return NormalPath(running);
            foreach(string program in Processes){
                string name=program+".exe";
                foreach(string root in new[]{@"HKEY_LOCAL_MACHINE\",@"HKEY_CURRENT_USER\"}){
                    string appPath=Registry.GetValue(root+@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+name,"",null) as string;
                    if(Accepts(appPath))return NormalPath(appPath);
                }
                foreach(string dir in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs"),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}){
                    string candidate=Path.Combine(dir,program,name);if(Accepts(candidate))return NormalPath(candidate);
                }
                foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}){
                    using(var uninstall=hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")){
                        if(uninstall==null)continue;
                        foreach(string sub in uninstall.GetSubKeyNames())using(var entry=uninstall.OpenSubKey(sub)){
                            if(entry==null)continue;
                            string label=entry.GetValue("DisplayName","") as string;
                            if(String.IsNullOrEmpty(label)||!label.StartsWith(program,StringComparison.OrdinalIgnoreCase))continue;
                            string location=entry.GetValue("InstallLocation") as string;
                            if(String.IsNullOrEmpty(location) || !Path.IsPathRooted(location) || location.StartsWith(@"\\"))continue;
                            var candidate=Path.Combine(location,name);
                            if(Accepts(candidate))return NormalPath(candidate);
                        }
                    }
                }
            }
            return PortableApps.Find(this);
        }
        internal void Start(TrayInfo info,bool background){
            if(DirectInstall.Browser(Id)){
                if(Id=="firefox" && info.IsStore){Platform.Open("shell:AppsFolder\\"+DirectInstall.FirefoxFamily+"!App");return;}
                if(!Accepts(info.Path))throw new IOException(L.T("Браузер не найден. Обновите список клавишей F5."));
                Platform.Open(info.Path);return;
            }
            if(info.Running && (background||Id=="bin"||Id=="quicklook"))return;
            if(Id=="everything"&&EverythingDark.Managed(info.Path)){EverythingDark.Open(background);return;}
            if(Id=="beam"){SoftbeamAdapter.Command(info.Path,background?"login-tray":"show");return;}
            if(info.Builtin){Platform.Open(Platform.Exe,"--tray-bin");return;}
            if(info.IsStore){Platform.Open("shell:AppsFolder\\"+Aumid);return;}
            if(!Accepts(info.Path))throw new IOException(L.T("Не найден ")+DefaultExe+L.T(". Укажите путь к программе."));
            var start=new ProcessStartInfo(info.Path,background?Args:""){WorkingDirectory=Path.GetDirectoryName(info.Path),UseShellExecute=true};
            Process.Start(start);
        }
        internal string Route(bool winget){
            if(Family!=null)return winget?"msstore":"store-page";
            if(Id=="beam")return "embedded";
            if(Id=="translate")return "github";
            if(Id=="bin")return "majorgeeks";
            if(DirectInstall.Browser(Id)||Id=="rgb")return "direct";
            throw new InvalidOperationException(L.T("Не задан источник установки для ")+Name+".");
        }
        internal string InstallFrom(string route){
            if(Id=="everything"||Id=="find")throw new InvalidOperationException(L.T("Отдельная установка не требуется."));
            switch(route){
                case "embedded":if(Id!="beam")throw new InvalidOperationException();return SoftbeamAdapter.Install();
                case "github":return TranslateInstall();
                case "majorgeeks":return MiniBinSource.Install();
                case "direct":return DirectInstall.Install(Id);
            }
            if(Package==null)throw new IOException(L.T("Отдельная установка не требуется."));
            if(Family!=null){
                if(Registered(Family))return L.T("Уже установлено: ")+Name;
                if(route=="store-page")throw new StoreInstallException(L.T("Требуется установка через Microsoft Store."));
                var res=Packages.RunWinget(Packages.WinGetPath(),"install --source msstore --id "+Package+" --exact --silent --disable-interactivity --accept-package-agreements --accept-source-agreements");
                for(int pass=0;pass<8&&!Registered(Family);pass++)Thread.Sleep(400);
                if(!Registered(Family)){
                    if(res.Code==1602||res.Code==1223)throw new OperationCanceledException();
                    throw new StoreInstallException(L.T("Microsoft Store не подтвердил установку ")+Name+".\r\n"+res.Text.Trim());
                }
            }else throw new IOException(L.T("Недоступный источник программы."));
            return Name+L.T(" установлено.");
        }
        internal const string TranslateFile="Click-n-Translate-1.8.3-windows-x64-installer.exe";
        const string TranslateDigest="E53F9C693BDEC932D39F88858E65CBF4F4D00DDE07E979477172CD5E073354D3";
        internal static bool TranslateValid(string file){
            using(var stream=File.OpenRead(file))using(var sha=SHA256.Create())
                return stream.Length==219695480 && BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")==TranslateDigest;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint mode,uint attrs,IntPtr template);
        internal static void SetWebOrigin(string file,string url){
            using(var h=CreateFile(file+":Zone.Identifier",0x40000000,1,IntPtr.Zero,2,0,IntPtr.Zero)){
                if(h.IsInvalid)throw new System.ComponentModel.Win32Exception();
                using(var stream=new FileStream(h,FileAccess.Write)){
                    var bytes=Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl="+url+"\r\n");
                    stream.Write(bytes,0,bytes.Length);
                }
            }
        }
        internal const string TranslateUrl="https://github.com/jabrailkhalil/clickntranslate/releases/download/v1.8.3/"+TranslateFile;
        internal static string FetchTranslate(string folder){
            Platform.EnsureNormal(folder);Directory.CreateDirectory(folder);
            string url=TranslateUrl;
            string file=Path.Combine(folder,TranslateFile);Platform.EnsureNormal(file);
            if(!File.Exists(file) || !TranslateValid(file)){
                string part=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
                try{
                    DirectInstall.Download(url,part);
                    if(!TranslateValid(part))throw new IOException(L.T("Контрольная сумма установщика Click’n’Translate не совпала с релизом."));
                    SetWebOrigin(part,url);
                    if(File.Exists(file))File.Replace(part,file,null);else File.Move(part,file);
                }finally{if(File.Exists(part))File.Delete(part);}
            }
            SetWebOrigin(file,url);
            return file;
        }
        internal string TranslateInstall(string local=null){
            string file=local??FetchTranslate(Path.Combine(Platform.UserStore,"Downloads"));
            Platform.EnsureNormal(file);
            string folder=Path.GetDirectoryName(file);
            using(var guard=File.OpenRead(file)){
                if(!TranslateValid(file))throw new IOException(L.T("Загруженный файл был изменён."));
                using(var p=Process.Start(new ProcessStartInfo(file,"/VERYSILENT /NORESTART /SP- /TASKS=\"\""){UseShellExecute=true,WorkingDirectory=folder})){
                    p.WaitForExit();if(p.ExitCode==2)throw new OperationCanceledException();
                    if(p.ExitCode!=0)throw new IOException(L.T("Установщик Click’n’Translate завершился с кодом ")+p.ExitCode+".");
                }
            }
            if(Locate(RunningFile())==null)throw new IOException(L.T("Установка Click’n’Translate не подтверждена. Проверьте путь к программе."));
            return L.T("Click’n’Translate 1.8.3 установлен.");
        }
    }

    internal sealed class StoreInstallException:IOException {
        internal StoreInstallException(string message):base(message){}
    }
    internal sealed class TrayInfo {
        internal TrayApp App;
        internal string Path,RunningPath,Startup,ExistingLink;
        internal bool IsStore,Builtin,TaskPresent,TaskEnabled;
        internal bool Running{get{return RunningPath!=null || Builtin && TrayBin.Active || App.Id=="beam" && SoftbeamAdapter.Exists();}}
        internal bool Installed{get{return Builtin || IsStore || Path!=null;}}
        internal bool Automatic{get{return Startup!=null;}}
    }
}

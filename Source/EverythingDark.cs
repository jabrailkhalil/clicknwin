using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Clicknwin {
    // The named instance keeps commands, preferences and index away from 1.4.
    internal static partial class EverythingDark {
        internal const string Version="1.5.0.1427b";
        // Keep the original internal instance id so existing indexes, links and profiles stay usable.
        internal const string Args="-instance ClickAndWin";
        const string WindowTitle="$s?{$s - }$a?{$a - }$d?{$d - }$f?{$f - }$t<if:isadmin:, [Администратор]><if:isdbreadonly:, [Только чтение]><if:issafemode:, [Безопасный режим]>";
        static readonly string[] Titles={"window_title_format="+WindowTitle,"dialog_title_format=$s?{$s - }$t","taskbar_notification_title_format=$t"};
        internal static string TitleArgs(){
            string config=Path.Combine(Home,"Everything-ClickAndWin.ini");
            if(!File.Exists(config)||new FileInfo(config).Length>2097152)return "";
            var values=File.ReadAllLines(config);
            // Customize only empty default formats. Respect advanced user overrides.
            return String.Concat(Titles.Where(v=>values.Contains(v.Substring(0,v.IndexOf('=')+1)))
                .Select(v=>" -config-value "+Platform.Quote(v)));
        }
        const string ZipHash="A51793F7B6795AC450C8BCC13ABB13877A89A598AD69F08FCC071C82855CC7A2";
        const string ExeHash="704FA496301221BD7BD34B236078511DB992749FF241C39DAAFD61F4E9327C05";
        static string Home {get{return Path.Combine(Platform.UserStore,"Programs","Everything");}}
        internal static string Target {get{return Path.Combine(Home,"Everything.exe");}}
        internal static string Icon {get{return Path.Combine(Home,"Everything-ClickAndWin.ico");}}
        static string Pin {get{return Path.Combine(PortableApps.Pins,"Everything.lnk");}}
        static string Backup {get{return Path.Combine(Home,"previous-pin.bin");}}
        static string PreviousFile {get{return Path.Combine(Home,"previous.txt");}}
        internal static string Previous {
            get {
                if(!File.Exists(PreviousFile)||new FileInfo(PreviousFile).Length>32768)return null;
                string path=File.ReadAllText(PreviousFile);
                return !path.StartsWith(@"\\")&&Path.IsPathRooted(path)&&!Managed(path)&&TrayApp.ById("everything").Accepts(path)?path:null;
            }
        }
        static bool Equal(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static bool Managed(string path){return Equal(path,Target);}
        internal static bool EmbeddedValid(){return PortableApps.Digest(Platform.Resource("Everything.zip"))==ZipHash;}
        internal static bool Valid(string path){
            return File.Exists(path)&&new FileInfo(path).Length==5163688&&PortableApps.Digest(File.ReadAllBytes(path))==ExeHash;
        }
        internal static string Running(string desired){
            if(desired==null)return null;
            int session=Process.GetCurrentProcess().SessionId;
            foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(desired)))using(p)try{
                if(p.SessionId==session&&Equal(p.MainModule.FileName,desired))return desired;
            }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
            return null;
        }
        static void WriteOnce(string path,byte[] bytes){
            Platform.EnsureNormal(path);
            if(!File.Exists(path))Platform.AtomicWrite(path,bytes);
            else if(new FileInfo(path).Length!=bytes.Length||!File.ReadAllBytes(path).SequenceEqual(bytes))
                throw new IOException(L.T("В папке уже есть другой файл. Он сохранён без изменений.\r\n")+path);
        }
        internal static void Prepare(){
            byte[] zip=Platform.Resource("Everything.zip");
            if(PortableApps.Digest(zip)!=ZipHash)throw new IOException(L.T("Контрольная сумма Everything не совпала."));
            using(var archive=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read)){
                foreach(string name in new[]{"Everything.lng","Everything.exe"}){
                    var entry=archive.Entries.Single(e=>e.FullName==name);
                    using(var stream=entry.Open())using(var bytes=new MemoryStream()){
                        stream.CopyTo(bytes);WriteOnce(Path.Combine(Home,name),bytes.ToArray());
                    }
                }
            }
            if(!Valid(Target))throw new IOException(L.T("Файл Everything не прошёл проверку."));
            RuntimeInstaller.VerifyPublisher(Target,"voidtools PTY LTD");
            WriteOnce(Path.Combine(Home,"License.txt"),Platform.Resource("Everything-LICENSE.txt"));
            string config=Path.Combine(Home,"Everything-ClickAndWin.ini");
            Platform.EnsureNormal(config);
            if(!File.Exists(config)){
                string lang=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru"?"language=1049\r\n":"";
                Platform.AtomicWrite(config,Encoding.UTF8.GetBytes("[Everything]\r\napp_data=0\r\nrun_as_admin=0\r\nallow_dark_mode=1\r\ntheme=2\r\n"+lang+String.Join("\r\n",Titles)+"\r\n"));
            }
        }
        internal static void Open(bool background,bool dark=false){
            Platform.EnsureNormal(Target);
            if(!Valid(Target))throw new IOException(L.T("Изменён файл Everything 1.5. Проверьте путь в «Программах»."));
            var start=new ProcessStartInfo(Target,Args+TitleArgs()+(dark?" -config-value theme=2":"")+(background?" -startup":"")){
                WorkingDirectory=Home,UseShellExecute=true};
            using(var p=Process.Start(start)){
                if(p!=null&&p.WaitForExit(600)&&p.ExitCode!=0)throw new IOException(L.T("Everything завершилась с кодом ")+p.ExitCode+".");
            }
        }
        internal static bool Matches(string file,string target,string args){
            if(!File.Exists(file)||target==null||new FileInfo(file).Length>1048576)return false;
            Platform.EnsureNormal(file);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{return Equal((string)link.TargetPath,target)&&Equal((string)link.Arguments,args);}
                finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        internal static bool CanPin(string previous){
            try{return !Managed(previous)&&!File.Exists(Backup)&&Matches(Pin,previous,"");}catch(Exception){return false;}
        }
        static void Link(string file,string icon,bool pin){
            Platform.EnsureNormal(file);
            if(!pin&&File.Exists(file)){
                if(!Matches(file,Target,Args))throw new IOException(L.T("В меню «Пуск» уже есть другой ярлык Everything 1.5."));
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{
                    link.TargetPath=Target;link.Arguments=Args;link.WorkingDirectory=Home;
                    link.IconLocation=(icon??Target)+",0";
                    link.Save();
                }finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
            if(!Matches(file,Target,Args))throw new IOException(L.T("Не удалось проверить ярлык Everything."));
            Platform.SHChangeNotify(0x2000,0x0005,file,IntPtr.Zero);
        }
        internal static void ReplacePin(string file,string expected,bool undo){
            Platform.EnsureNormal(file);Platform.EnsureNormal(Backup);
            if(undo){
                if(!File.Exists(Backup))return;
                if(!Matches(file,Target,Args)||new FileInfo(Backup).Length>1048576||
                    !(File.Exists(Backup+".sha")&&PortableApps.Digest(File.ReadAllBytes(file))==File.ReadAllText(Backup+".sha")||
                      ShortcutArt.DarkPinUnchanged(file,false)))
                    throw new IOException(L.T("Закреплённый ярлык изменён. Сохранена текущая версия."));
                var check=Path.Combine(Home,Guid.NewGuid().ToString("N")+".lnk");
                try{
                    var bytes=File.ReadAllBytes(Backup);Platform.AtomicWrite(check,bytes);
                    if(!Matches(check,expected,""))throw new IOException(L.T("Исходный ярлык не прошёл проверку."));
                    ShortcutArt.DarkPinUnchanged(file,true);
                    Platform.AtomicWrite(file,bytes);File.Delete(Backup);File.Delete(Backup+".sha");
                }finally{if(File.Exists(check))File.Delete(check);}
                Platform.SHChangeNotify(0x2000,0x0005,file,IntPtr.Zero);
            }else{
                if(File.Exists(Backup)||!Matches(file,expected,""))throw new IOException(L.T("Ярлык Everything изменился. Обновите список."));
                byte[] original=File.ReadAllBytes(file);
                Platform.AtomicWrite(Backup,original);
                try{
                    Link(file,null,true);
                    Platform.AtomicWrite(Backup+".sha",Encoding.ASCII.GetBytes(PortableApps.Digest(File.ReadAllBytes(file))));
                }catch{Platform.AtomicWrite(file,original);File.Delete(Backup);throw;}
            }
        }
        internal static string Install(string old=null,bool pin=false){
            return InstallAt(old,pin,PortableApps.UserLinks().ToArray());
        }
        internal static string InstallAt(string old,bool pin,string[] roots){
            Prepare();
            var app=TrayApp.ById("everything");
            string pinned=Path.Combine(roots[2],"Everything.lnk");
            Link(Path.Combine(roots[1],Brand.StartGroup(roots[1]),"Everything 1.5.lnk"),Target,false);
            if(!Managed(old)&&app.Accepts(old))Platform.AtomicWrite(PreviousFile,Encoding.UTF8.GetBytes(old));
            if(pin)ReplacePin(pinned,old,false);
            try{
                string marker=Path.Combine(ShortcutArt.DirectoryPath,"everything","selected.txt");
                if(File.Exists(marker)&&new FileInfo(marker).Length<=12){
                    string tone=File.ReadAllText(marker);
                    if(ShortcutArt.Tones.Contains(tone))ShortcutArt.ApplyAt(new TrayInfo{App=app,Path=Target},tone,false,roots,Icon);
                }
                app.Remember(Target);
            }catch{if(pin)ReplacePin(pinned,old,true);throw;}
            return "Everything "+Version+L.T(" · Пуск → ")+Brand.StartGroup(roots[1])+" → Everything 1.5";
        }
        internal static string Restore(){
            return RestoreAt(Pin);
        }
        internal static string RestoreAt(string pinned){
            string previous=Previous;
            if(previous==null)throw new IOException(L.T("Предыдущий файл не найден. Укажите EXE вручную."));
            if(File.Exists(Backup)&&Matches(pinned,Target,Args))ReplacePin(pinned,previous,true);
            TrayApp.ById("everything").Remember(previous);
            return L.T("Выбрана прежняя версия Everything. Открытые окна сохранены.");
        }
    }
}

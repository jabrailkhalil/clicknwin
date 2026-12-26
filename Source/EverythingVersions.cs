using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clicknwin {
    internal static partial class EverythingDark {
        internal static string Label(string exe){
            if(File.Exists(exe))try{
                var v=FileVersionInfo.GetVersionInfo(exe);
                if(v.FileMajorPart==1)return "1."+v.FileMinorPart+(v.FileMinorPart==4?L.T("  ·  Светлая версия"):L.T("  ·  Поиск по файлам"));
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return L.T("Поиск по именам файлов");
        }
        // Never run an arbitrary uninstall command supplied by a profile or the per-user registry.
        internal static string Classic(){
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            using(var hklm=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
            using(var key=hklm.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Everything")){
                if(key==null||!Equal(key.GetValue("Publisher") as string,"voidtools")||
                   !Convert.ToString(key.GetValue("DisplayVersion")).StartsWith("1.4.",StringComparison.Ordinal))continue;
                foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}){
                    if(String.IsNullOrEmpty(root))continue;
                    string dir=Path.Combine(root,"Everything");
                    string wizard=Path.Combine(dir,"Uninstall.exe"),exe=Path.Combine(dir,"Everything.exe");
                    if(!Equal(Convert.ToString(key.GetValue("UninstallString")).Trim('"'),wizard)||!File.Exists(wizard)||!File.Exists(exe))continue;
                    var info=FileVersionInfo.GetVersionInfo(exe);
                    if(info.FileMajorPart!=1||info.FileMinorPart!=4)continue;
                    Platform.EnsureNormal(wizard);Platform.EnsureNormal(exe);
                    return wizard;
                }
            }
            return null;
        }
        internal static string LaunchClassic(){
            var wizard=Classic();
            if(wizard==null)throw new IOException(L.T("Не найден штатный мастер Everything 1.4. Обновите список клавишей F5."));
            var folder=Path.GetDirectoryName(wizard);
            RuntimeInstaller.VerifyPublisher(Path.Combine(folder,"Everything.exe"),"voidtools PTY LTD");
            var product=FileVersionInfo.GetVersionInfo(wizard);
            if(product.ProductName!="Everything"||product.ProductMajorPart!=1||product.ProductMinorPart!=4)
                throw new IOException(L.T("Версия мастера изменилась. Откройте удаление программ в параметрах Windows."));
            using(var process=Process.Start(new ProcessStartInfo(wizard){UseShellExecute=true,WorkingDirectory=folder})){
                if(process==null)throw new IOException(L.T("Windows не открыла мастер удаления."));
                process.WaitForExit();
            }
            for(int i=0;i<15&&Classic()!=null;i++)Thread.Sleep(200);
            if(Classic()!=null)throw new IOException(L.T("Удаление 1.4 не подтверждено. Если мастер ещё открыт, завершите его и нажмите F5."));
            return L.T("Мастер удаления Everything 1.4 завершён. Профиль 1.5 сохранён.");
        }
        static bool ServiceUsesTarget(){
            using(var services=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services")){
                if(services==null)throw new IOException(L.T("Не удалось проверить службу Everything."));
                foreach(var name in services.GetSubKeyNames().Where(s=>s.StartsWith("Everything",StringComparison.OrdinalIgnoreCase)))
                using(var service=services.OpenSubKey(name)){
                    if(service!=null&&Convert.ToString(service.GetValue("ImagePath")).IndexOf(Target,StringComparison.OrdinalIgnoreCase)>=0)return true;
                }
            }
            return false;
        }
        internal static string RemovePortable(){
            if(!Valid(Target))throw new IOException(L.T("Файл 1.5 изменился. Удаление отменено."));
            Platform.EnsureNormal(Target);
            if(ServiceUsesTarget())throw new IOException(L.T("В Everything 1.5 откройте «Сервис → Настройки → Основные» и отключите службу Everything для этой версии. Затем повторите удаление."));
            if(Running(Target)!=null){
                using(var p=Process.Start(new ProcessStartInfo(Target,Args+" -exit -wait"){UseShellExecute=true,WorkingDirectory=Home})){
                    if(p==null||!p.WaitForExit(7000))throw new IOException(L.T("Закройте Everything 1.5 через «Файл → Выход» и повторите."));
                }
            }
            if(Running(Target)!=null)throw new IOException(L.T("Версия 1.5 ещё открыта. Завершите её через «Файл → Выход»."));
            var current=TrayStartup.Read().First(i=>i.App.Id=="everything");
            string previous=Previous;
            bool selected=Managed(current.Path);
            if(selected&&previous==null&&current.Automatic&&!TrayStartup.External(current))TrayStartup.Change(current.App,false);
            RemoveAt(PortableApps.UserLinks().ToArray(),previous);
            if(selected&&previous!=null)current.App.Remember(previous);
            return L.T("Everything 1.5 удалена. Настройки и индекс оставлены в вашем профиле.");
        }
        internal static void RemoveAt(string[] roots,string previous){
            Platform.EnsureNormal(Target);
            if(!Valid(Target)||Running(Target)!=null)throw new IOException(L.T("Удаление невозможно. Проверьте версию и закройте Everything 1.5."));
            string start=Path.Combine(roots[1],Brand.StartGroup(roots[1]),"Everything 1.5.lnk");
            string pin=Path.Combine(roots[2],"Everything.lnk");
            bool own=Matches(start,Target,Args);
            if(previous!=null&&File.Exists(Backup)&&Matches(pin,Target,Args))ReplacePin(pin,previous,true);
            string language=Path.Combine(Home,"Everything.lng");
            Platform.EnsureNormal(language);
            bool original=File.Exists(language)&&new FileInfo(language).Length==1497630&&
                PortableApps.Digest(File.ReadAllBytes(language))=="4A04B8CD8CFEA84BE82661C4688CB6858FA07470E6AFE550E1A8E70795B1D4BF";
            File.Delete(Target);
            if(File.Exists(Target))throw new IOException(L.T("Windows не подтвердила удаление Everything 1.5."));
            if(original)File.Delete(language);
            if(own&&Matches(start,Target,Args)){
                ShortcutArt.DarkPinUnchanged(start,true);
                File.Delete(start);Platform.SHChangeNotify(4,5,start,IntPtr.Zero);
            }
        }
    }

    internal partial class Shell {
        void SearchVersions(Sheet w){
            var header=V.Text(L.T("Версии и удаление"),15,"Ink",true);header.Margin=V.M(16,6);w.Body.Children.Add(header);
            bool classic=EverythingDark.Classic()!=null,portable=EverythingDark.Valid(EverythingDark.Target);
            if(!classic&&!portable){
                var settings=V.Btn(L.T("Установленные приложения Windows"),()=>Platform.Open("ms-settings:appsfeatures"));
                settings.HorizontalAlignment=HorizontalAlignment.Left;w.Body.Children.Add(settings);return;
            }
            foreach(bool isPortable in new[]{false,true}){
                if(isPortable?!portable:!classic)continue;
                bool dark=isPortable;
                string label=dark?"Everything 1.5 β":"Everything 1.4";
                var row=V.Grid(-1,0);row.Margin=V.M(9,9);
                V.At(row,V.Stack(V.Text(label,14,"Ink",true),V.Text(dark?L.T("Переносимая версия Click’n’Win"):L.T("Светлая версия · мастер voidtools"),12,"Muted")));
                var remove=V.Btn(L.T("Удалить…"),()=>{
                    string hint=dark?L.T("Закроется только версия 1.5. Удалятся файлы программы и ярлык из «Пуска». Индекс и настройки сохранятся. Если прежней версии нет, созданный Click’n’Win автозапуск будет отключён."):
                        L.T("Откроется мастер voidtools для старой светлой версии. Он может удалить её службу и автозапуск. Выберите, какие данные оставить. У версии 1.5 отдельный профиль.");
                    if(!Sheet.Confirm(w,L.T("Удалить ")+label+"?",hint,dark?L.T("Удалить"):L.T("Открыть мастер")))return;
                    w.Close();
                    RunAction(L.T("Удаление ")+label,async()=>new Outcome(await Sta(()=>dark?EverythingDark.RemovePortable():EverythingDark.LaunchClassic())));
                });
                V.Name(remove,dark?"remove-search-dark":"remove-search-old",L.T("Удалить ")+label);
                V.At(row,remove,1);w.Body.Children.Add(V.Rule());w.Body.Children.Add(row);
            }
        }
    }
}

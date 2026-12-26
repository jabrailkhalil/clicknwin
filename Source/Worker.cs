using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class Worker {
        static readonly Dictionary<string,string[]> Commands=new Dictionary<string,string[]> {
            {"check-disk",new[]{"chkdsk.exe",Path.GetPathRoot(Platform.Win).TrimEnd('\\')}},
            {"analyze",new[]{"dism.exe","/Online /Cleanup-Image /AnalyzeComponentStore"}},
            {"component-clean",new[]{"dism.exe","/Online /Cleanup-Image /StartComponentCleanup /NoRestart"}},
            {"compact-query",new[]{"compact.exe","/CompactOS:query"}},
            {"compact-on",new[]{"compact.exe","/CompactOS:always"}},
            {"compact-off",new[]{"compact.exe","/CompactOS:never"}},
            {"power-status",new[]{"powercfg.exe","/a"}},
            {"hibernate-on",new[]{"powercfg.exe","/hibernate on"}},
            {"hibernate-off",new[]{"powercfg.exe","/hibernate off"}},
            {"reserve-query",new[]{"dism.exe","/English /Online /Get-ReservedStorageState"}},
            {"reserve-on",new[]{"dism.exe","/Online /Set-ReservedStorageState /State:Enabled /NoRestart"}},
            {"reserve-off",new[]{"dism.exe","/Online /Set-ReservedStorageState /State:Disabled /NoRestart"}},
            {"drivers-list",new[]{"pnputil.exe","/enum-drivers"}},
            {"devices-scan",new[]{"pnputil.exe","/scan-devices"}},
            {"image-check",new[]{"dism.exe","/Online /Cleanup-Image /CheckHealth"}}
        };
        internal static bool IsCommand(string id){return Commands.ContainsKey(id)||id=="drivers-export"||id=="drivers-install"||id=="drivers-folder"||id=="ultimate"||id=="device-issues";}
        internal static string Run(string id){
            if(id=="device-issues")return DeviceIssues.Report();
            if(id=="arrows-hide"||id=="arrows-reset"||id=="arrows-standard")return ExplorerOptions.SaveArrows(id=="arrows-hide",id=="arrows-standard");
            if(id.StartsWith("volume-",StringComparison.Ordinal))return DiskMaintenance.Execute(id);
            if(id=="restore-create")return SystemCheckpoints.Create();
            if(id.StartsWith("startup-switch-",StringComparison.Ordinal))return StartupList.ApplyRequested(id);
            if(id.StartsWith("win-sweep-",StringComparison.Ordinal))return WindowsCleanup.Run(id.Substring(10));
            if(id=="driver-candidates")return WindowsTools.Drivers();
            if(System.Text.RegularExpressions.Regex.IsMatch(id,@"\Astale-oem[0-9]{1,8}\.inf\z")){
                string inf=id.Substring(6);
                if(!WindowsTools.Drivers().Split('\n').Any(line=>line.StartsWith(inf+" ")))throw new IOException(L.T("Список драйверов изменился."));
                var result=Platform.Command("pnputil.exe","/delete-driver "+inf);
                string message=result.Checked();
                if(result.Code!=3010 && System.Text.RegularExpressions.Regex.IsMatch(Run("drivers-list"),@"\b"+System.Text.RegularExpressions.Regex.Escape(inf)+@"\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    throw new IOException(L.T("Пакет всё ещё зарегистрирован. ")+message);
                return message;
            }
            if(id=="firmware"||id=="recovery-boot")return Platform.Command("shutdown.exe",id=="firmware"?"/r /fw /t 0":"/r /o /t 0").Checked();
            if(id=="clean-profile"||id=="clean-settings")return WindowsTools.DiskProfile(id=="clean-profile");
            if(id.StartsWith("delay."))return WindowsTools.Delay(id);
            if(id.StartsWith("ether."))return WindowsTools.ChangeEthernet(id);
            if(id.StartsWith("dns."))return DnsChoice.Apply(id);
            if(System.Text.RegularExpressions.Regex.IsMatch(id,@"\A(edge-cache|windows-cache)-[0-9A-F]{64}\z")){
                int split=id.LastIndexOf('-');return TempScan.CleanCache(id.Substring(0,split),id.Substring(split+1));
            }
            if(id.StartsWith("enable-") || id.StartsWith("disable-")){
                var setting=id.Substring(id.IndexOf('-')+1);
                if(!WinCleanSettings.Admin(setting))throw new ArgumentException(L.T("Неизвестная настройка."));
                WinCleanSettings.Write(setting,id.StartsWith("enable-"));return L.T("Параметр проверен.");
            }
            if(id=="vc-show" || id=="vc-hide")return VisibilityTools.SetRuntimes(id=="vc-hide");
            if(Packages.IsManaged(id))return Packages.Run(id);
            if(id.StartsWith("icons-tone-",StringComparison.Ordinal) && Array.IndexOf(IconPalette.Tones,id.Substring(11))>=0)return FolderIcons.Machine(false,id.Substring(11));
            if(id=="icons-apply"||id=="icons-undo"||id=="icons-gray")return FolderIcons.Machine(id=="icons-undo",id=="icons-gray"?"gray":"blue");
            if(System.Text.RegularExpressions.Regex.IsMatch(id,@"\Aremove-oem[0-9]{1,8}\.inf\z"))
                return Platform.Command("pnputil.exe","/delete-driver "+id.Substring(7)).Checked();
            if(id=="drivers-folder"){
                string path=Pick.Folder(L.T("Выберите папку с драйверами"));
                if(path==null)throw new OperationCanceledException();
                if(MessageBoxAnswer(path)==false)throw new OperationCanceledException();
                return Platform.Command("pnputil.exe","/add-driver "+Platform.Quote(Path.Combine(path,"*.inf"))+" /subdirs /install").Checked();
            }
            if(id=="ultimate"){
                var scheme=new Guid("01307834-063e-434d-8d35-af3e5e24ad07");
                if(!PowerPlan.All().Any(p=>p.Id==scheme))
                    Platform.Command("powercfg.exe","/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61 "+scheme).Checked();
                var entry=PowerPlan.All().First(p=>p.Id==scheme);entry.Activate();
                return L.T("Активная схема: ")+entry.Name+L.T(". Прежнюю можно выбрать в списке схем электропитания.");
            }
            if(id=="drivers-export"){
                string parent=Pick.Folder(L.T("Куда сохранить копию драйверов"));if(parent==null)throw new OperationCanceledException();
                string dest=Path.Combine(parent,"clicknwin-drivers-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,4));
                Directory.CreateDirectory(dest);
                string report=Platform.Command("pnputil.exe","/export-driver * "+Platform.Quote(dest)).Checked();
                int count=Directory.EnumerateFiles(dest,"*.inf",SearchOption.AllDirectories).Count();
                return L.T("Папка экспорта: ")+dest+L.T("\r\nФайлов INF: ")+count+"\r\n\r\n"+report;
            }
            if(id=="drivers-install"){
                var d=new OpenFileDialog{Title=L.T("Выберите пакет драйвера"),Filter=L.T("Пакет драйвера (*.inf)|*.inf"),CheckFileExists=true};
                if(d.ShowDialog()!=true)throw new OperationCanceledException();
                return Platform.Command("pnputil.exe","/add-driver "+Platform.Quote(d.FileName)+" /install").Checked();
            }
            string[] c;if(!Commands.TryGetValue(id,out c))throw new ArgumentException(L.T("Неизвестная операция."));
            string res=Platform.Command(c[0],c[1]).Checked();
            if(id=="hibernate-on"||id=="hibernate-off")res+="\r\n"+Platform.Command("powercfg.exe","/a").Checked();
            if(id=="reserve-on"||id=="reserve-off")res+="\r\n"+Platform.Command("dism.exe","/Online /Get-ReservedStorageState").Checked();
            if(id=="compact-on"||id=="compact-off")res+="\r\n"+Platform.Command("compact.exe","/CompactOS:query").Text;
            return String.IsNullOrWhiteSpace(res)?L.T("Команда Windows завершена с кодом 0."):res.Trim();
        }
        static bool MessageBoxAnswer(string path){
            return System.Windows.MessageBox.Show(L.T("Установить совместимые драйверы из этой папки и её подпапок?\r\n\r\n")+path,
                Brand.DisplayName,System.Windows.MessageBoxButton.OKCancel,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.Cancel)==System.Windows.MessageBoxResult.OK;
        }
        internal static string Elevated(string id){
            string token=Guid.NewGuid().ToString("N");
            var acl=new PipeSecurity();
            using(var identity=WindowsIdentity.GetCurrent())acl.AddAccessRule(new PipeAccessRule(identity.User,PipeAccessRights.FullControl,AccessControlType.Allow));
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),PipeAccessRights.ReadWrite,AccessControlType.Allow));
            using(var server=new NamedPipeServerStream("clicknwin-"+token,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,65536,acl)){
                var wait=server.BeginWaitForConnection(null,null);
                var si=new ProcessStartInfo(Platform.Exe,"--worker "+id+" "+token){UseShellExecute=true,WorkingDirectory=Platform.SystemDir};
                if(!Platform.Admin)si.Verb="runas";
                using(var child=Process.Start(si)){
                    while(!wait.AsyncWaitHandle.WaitOne(120)){
                        if(child.HasExited && !wait.AsyncWaitHandle.WaitOne(120))throw new IOException(L.T("Системный модуль завершился до подключения. Код ")+child.ExitCode+".");
                    }
                    server.EndWaitForConnection(wait);
                    int code;string value;
                    using(var r=new BinaryReader(server,Encoding.UTF8,true)){code=r.ReadInt32();value=r.ReadString();}
                    child.WaitForExit();
                    if(code==2)throw new OperationCanceledException();
                    if(code!=0||child.ExitCode!=0)throw new IOException(value);
                    return value;
                }
            }
        }
        internal static int Serve(string id,string token){
            Guid parsed;if(!Guid.TryParseExact(token,"N",out parsed))return 1;
            using(var p=new NamedPipeClientStream(".","clicknwin-"+token,PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Anonymous)){
                p.Connect(6000);int code;string message;
                try{if(!Platform.Admin)throw new UnauthorizedAccessException(L.T("Действию нужны права администратора."));message=Run(id);code=0;}
                catch(OperationCanceledException){code=2;message=L.T("Отменено.");}
                catch(Exception e){code=1;message=e.GetBaseException().Message;}
                using(var w=new BinaryWriter(p,Encoding.UTF8,true)){w.Write(code);w.Write(message);w.Flush();}
                return code;
            }
        }
    }
    internal static class Pick {
        [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]class Dialog {}
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItem{
            void Bind(IntPtr a,ref Guid b,ref Guid c,out IntPtr d);void Parent(out IItem item);
            void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)]out string path);
        }
        [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog {
            [PreserveSig]int Show(IntPtr owner); void SetFileTypes(uint n,IntPtr specs);void SetFileTypeIndex(uint i);void GetFileTypeIndex(out uint i);
            void Advise(IntPtr client,out uint cookie);void Unadvise(uint cookie);void SetOptions(uint flags);void GetOptions(out uint flags);
            void SetDefaultFolder(IItem f);void SetFolder(IItem f);void GetFolder(out IItem f);void GetCurrentSelection(out IItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string n);void GetFileName(out IntPtr s);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string text);void GetResult(out IItem result);
        }
        internal static string Folder(string title,IntPtr owner=default(IntPtr)){
            var d=(IFileDialog)new Dialog();
            try{
                uint flags;d.GetOptions(out flags);d.SetOptions(flags|0x20u|0x40u|0x800u);d.SetTitle(title);
                int hr=d.Show(owner);if(hr==unchecked((int)0x800704c7))return null;if(hr<0)Marshal.ThrowExceptionForHR(hr);
                IItem item;d.GetResult(out item);
                try{string path;item.GetDisplayName(0x80058000,out path);return path;}finally{Marshal.FinalReleaseComObject(item);}
            }finally{Marshal.FinalReleaseComObject(d);}
        }
    }
}


using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace Clicknwin {
    internal static class WindowsIconFile {
        static readonly string Live=BlueResources.FileName;
        static readonly string State=Path.Combine(Platform.MachineStore,"imageres.xml");
        const string LayerStyle="paper-edge-1";

        internal static bool Gray(){return Tone()=="gray";}
        internal static string Tone(){
            try{
                string tone=File.Exists(State)?(string)XElement.Load(State).Attribute("palette"):null;
                if(Array.IndexOf(IconPalette.Tones,tone)>=0)return tone;
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Xml.XmlException){}
            return "blue";
        }
        internal static bool IsInstalled(){
            try{return File.Exists(State) && (string)XElement.Load(State).Attribute("installed")==Hash(Live);}
            catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
            catch(System.Xml.XmlException){return false;}
        }

        static string Hash(string path){
            using(var file=File.OpenRead(path))
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
        }
        static string Original(string digest){
            var version=FileVersionInfo.GetVersionInfo(Live);
            string component=String.Format("amd64_microsoft-windows-imageres_31bf3856ad364e35_{0}.{1}.{2}.{3}_none_*",
                version.FileMajorPart,version.FileMinorPart,version.FileBuildPart,version.FilePrivatePart);
            foreach(string dir in Directory.EnumerateDirectories(Path.Combine(Platform.Win,"WinSxS"),component)){
                string candidate=Path.Combine(dir,"imageres.dll.mun");
                Platform.EnsureNormal(candidate);
                if(File.Exists(candidate) && Hash(candidate)==digest)return candidate;
            }
            throw new IOException(L.T("Оригинал этой версии imageres.dll.mun не найден в хранилище компонентов Windows."));
        }
        internal static string Change(bool undo,string tone){
            if(!Platform.Admin)throw new UnauthorizedAccessException(L.T("Для системной темы нужны права администратора."));
            Platform.EnsureNormal(Live);Platform.EnsureNormal(State);
            Directory.CreateDirectory(Platform.MachineStore);
            using(var guard=new FileStream(Path.Combine(Platform.MachineStore,"imageres.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
                return ChangeLocked(undo,tone);
        }
        static string ChangeLocked(bool undo,string tone){
            ReleaseOldImages(Platform.MachineStore);
            string digest=Hash(Live);
            var saved=File.Exists(State)?XElement.Load(State):null;
            bool applied=saved!=null && (string)saved.Attribute("installed")==digest;
            if(undo && !applied){
                if(BlueResources.IsBlue(Live))throw new IOException(L.T("Данные установленной темы изменились. Проверьте версию Windows."));
                return L.T("Windows уже использует штатный ресурс.");
            }
            if(!undo && applied && Tone()==tone && (string)saved.Attribute("layers")==LayerStyle)return L.T("Этот набор уже установлен.");
            string expected=applied?(string)saved.Attribute("original"):digest;
            string original=Original(expected);
            string staging=Path.Combine(Platform.MachineStore,Guid.NewGuid().ToString("N")+".mun");
            try{
                string installed;
                int count=0;
                using(var guard=new FileStream(original,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                    if(undo){
                        installed=expected;
                    }else{
                        count=BlueResources.PrepareTone(original,staging,tone);
                        installed=Hash(staging);
                        var pending=new XElement("theme",new XAttribute("palette",tone),new XAttribute("layers",LayerStyle),new XAttribute("original",expected),new XAttribute("installed",installed));
                        Platform.AtomicWrite(State,Encoding.UTF8.GetBytes(pending.ToString()));
                    }
                    using(new RestoreAccess()){
                        if(undo){
                            if(!CreateHardLink(staging,original,IntPtr.Zero))throw new Win32Exception();
                        }else{
                            var security=File.GetAccessControl(original);
                            var clone=new FileSecurity();
                            clone.SetSecurityDescriptorBinaryForm(security.GetSecurityDescriptorBinaryForm(),
                                AccessControlSections.Owner|AccessControlSections.Group|AccessControlSections.Access);
                            File.SetAccessControl(staging,clone);
                        }
                        Swap(staging,Live,digest,installed,applied && expected!=digest);
                    }
                }
                if(Hash(Live)!=installed || Hash(original)!=expected)throw new IOException(L.T("Windows не подтвердила смену системного ресурса."));
                if(undo)File.Delete(State);
                return undo?L.T("Возвращён оригинал Windows из WinSxS."):IconPalette.Label(tone)+L.T(" · заменено групп значков: ")+count+L.T(". Версия файла Windows сохранена.");
            }catch{
                if(!undo && Hash(Live)==digest){
                    if(saved!=null)Platform.AtomicWrite(State,Encoding.UTF8.GetBytes(saved.ToString()));
                    else if(File.Exists(State))File.Delete(State);
                }
                throw;
            }finally{
                TryUnlink(staging);
            }
        }

        static void TryUnlink(string path){
            try{if(File.Exists(path))File.Delete(path);}catch(UnauthorizedAccessException){}catch(IOException){}
        }

        // A mapped resource can remain referenced by shell clients after a successful swap.
        // Only retire our own temporary names. Never alter the contents or ACL of a link.
        static void ReleaseOldImages(string directory){
            foreach(string path in Directory.GetFiles(directory,"imageres-*.inuse")){
                string[] name=Path.GetFileNameWithoutExtension(path).Split('-');
                Guid token;
                if(name.Length!=3 || name[0]!="imageres" || !Guid.TryParseExact(name[1],"N",out token) ||
                    name[2].Length!=64 || Path.GetExtension(path)!=".inuse")continue;
                try{
                    Platform.EnsureNormal(path);
                    if(Hash(path)==name[2])TryUnlink(path);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }

        static IOException SwapError(int code){
            string reason=code==32 || code==33?
                L.T("Файл занят. Закройте окна с просмотром значков и повторите применение."):
                code==5?L.T("Windows не разрешила замену. Проверьте ограничения доступа к системным файлам."):
                new Win32Exception(code).Message;
            return new IOException(L.T("Не удалось заменить imageres.dll.mun (код ")+code+"). "+reason);
        }

        static void Swap(string staging,string live,string before,string after,bool ours){
            string held=null;
            try{
                for(int retry=0;;){
                    if(Hash(staging)!=after)throw new IOException(L.T("Подготовленный файл значков изменился после проверки."));
                    if(Hash(live)!=before)throw new IOException(L.T("Windows обновила набор значков во время подготовки. Повторите применение."));
                    int code=Rename(staging,live);
                    if(code==0)return;
                    // A loaded image cannot lose its last NTFS name. The stock image has
                    // another name in WinSxS. A previously installed theme normally doesn't.
                    if(code==5 && ours && held==null){
                        string name="imageres-"+Guid.NewGuid().ToString("N")+"-"+before+".inuse";
                        string path=Path.Combine(Path.GetDirectoryName(staging),name);
                        if(!CreateHardLink(path,live,IntPtr.Zero))throw SwapError(Marshal.GetLastWin32Error());
                        held=path;
                        if(Hash(held)!=before)throw new IOException(L.T("При смене темы изменилась прежняя версия файла значков."));
                        continue;
                    }
                    if((code==32 || code==33) && retry<3){
                        System.Threading.Thread.Sleep(100<<retry++);
                        continue;
                    }
                    throw SwapError(code);
                }
            }finally{
                if(held!=null)TryUnlink(held);
            }
        }

        // Change just the directory entry. Never write into a hard link to WinSxS.
        static int Rename(string staging,string live){
            const uint deleteAccess=0x10000,backupSemantics=0x02000000;
            using(var file=CreateFile(staging,deleteAccess,FileShare.ReadWrite|FileShare.Delete,IntPtr.Zero,3,backupSemantics,IntPtr.Zero)){
                if(file.IsInvalid)throw new IOException(L.T("Открытие подготовленного набора. ")+new Win32Exception().Message);
                byte[] path=Encoding.Unicode.GetBytes(live);
                int size=24+path.Length;
                IntPtr buffer=Marshal.AllocHGlobal(size);
                try{
                    // FileRenameInfoEx with REPLACE_IF_EXISTS | POSIX_SEMANTICS.
                    // Existing shell clients may keep reading their old mapping.
                    Marshal.WriteInt64(buffer,0,3);
                    Marshal.WriteInt64(buffer,8,0);
                    Marshal.WriteInt32(buffer,16,path.Length);
                    Marshal.Copy(path,0,IntPtr.Add(buffer,20),path.Length);
                    Marshal.WriteInt32(buffer,20+path.Length,0);
                    return SetFileInformationByHandle(file,22,buffer,(uint)size)?0:Marshal.GetLastWin32Error();
                }finally{Marshal.FreeHGlobal(buffer);}
            }
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,FileShare share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle h,int kind,IntPtr info,uint n);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateHardLink(string link,string existing,IntPtr security);

        // Only the elevated icon worker needs to restore the Microsoft owner on the new data file.
        sealed class RestoreAccess : IDisposable {
            [StructLayout(LayoutKind.Sequential,Pack=4)]
            struct Privilege {public int Count;public long Luid;public int Attributes;}
            [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
            static extern bool LookupPrivilegeValue(string system,string name,out long luid);
            [DllImport("advapi32.dll",SetLastError=true)]
            static extern bool AdjustTokenPrivileges(IntPtr token,bool all,ref Privilege change,int length,out Privilege old,out int used);
            readonly WindowsIdentity user;
            Privilege previous;
            internal RestoreAccess(){
                var privilege=new Privilege{Count=1,Attributes=2};
                if(!LookupPrivilegeValue(null,"SeRestorePrivilege",out privilege.Luid))throw new Win32Exception();
                user=WindowsIdentity.GetCurrent(TokenAccessLevels.Query|TokenAccessLevels.AdjustPrivileges);
                int bytes;
                if(!AdjustTokenPrivileges(user.Token,false,ref privilege,Marshal.SizeOf(privilege),out previous,out bytes) || Marshal.GetLastWin32Error()==1300){
                    int error=Marshal.GetLastWin32Error();user.Dispose();throw new Win32Exception(error);
                }
            }
            public void Dispose(){
                int used;Privilege ignored;
                if(previous.Count!=0)AdjustTokenPrivileges(user.Token,false,ref previous,Marshal.SizeOf(previous),out ignored,out used);
                user.Dispose();
            }
        }
    }
}

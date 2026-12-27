using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Clicknwin {
    // Original cleanup paths use metadata only. Discovered Simple Cache
    // entries also require the format marker on this exact validated handle.
    internal partial class TempFile {
        internal DateTime Created;
        uint volume;
        ulong id;
        long changed;
        internal string Identity {get{return volume+"-"+id+"-"+Created.Ticks+"-"+changed;}}
        internal const FileAttributes Cloud=(FileAttributes)(0x40000|0x400000);
        internal const FileAttributes Protected=FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Offline|Cloud;
        internal const FileAttributes Unsafe=Protected|FileAttributes.ReadOnly|FileAttributes.Directory;
        internal enum Probe { Ready, Locked, Changed, Denied, Protected }
        [StructLayout(LayoutKind.Sequential)]
        struct HandleInfo {
            internal uint Attributes,CreatedLow,CreatedHigh,AccessLow,AccessHigh,WriteLow,WriteHigh;
            internal uint Volume,SizeHigh,SizeLow,Links,IdHigh,IdLow;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct BasicInfo {
            internal long Created,Accessed,Written,Changed;
            internal uint Attributes;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle h,out HandleInfo info);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle h,int kind,out BasicInfo info,uint size);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle h,StringBuilder path,uint size,uint flags);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle h,int kind,ref byte disposition,uint size);

        static Probe Failure(){
            int e=Marshal.GetLastWin32Error();
            if(e==32||e==33||e==1224)return Probe.Locked;
            return e==2||e==3?Probe.Changed:Probe.Denied;
        }
        static bool MatchesPath(SafeFileHandle h,string path){
            var final=new StringBuilder(path.Length+16);
            uint length=GetFinalPathNameByHandleW(h,final,(uint)final.Capacity,0);
            return length!=0&&length<final.Capacity&&String.Equals(final.ToString(),@"\\?\"+path,StringComparison.OrdinalIgnoreCase);
        }
        // Validate the resolved directory in one operation rather than re-reading
        // every ancestor for every child of a deep package cache.
        internal static bool DirectoryMatches(string path){
            const uint attributes=0x80,openDirectory=0x02000000,openReparse=0x00200000;
            using(var h=CreateFileW(path,attributes,7,IntPtr.Zero,3,openDirectory|openReparse,IntPtr.Zero)){
                HandleInfo info;
                return !h.IsInvalid&&GetFileInformationByHandle(h,out info)&&
                    ((FileAttributes)info.Attributes&(Protected|FileAttributes.Directory))==FileAttributes.Directory&&MatchesPath(h,path);
            }
        }
        internal Probe Capture(FileInfo file,bool busy){
            Path=file.FullName;Length=file.Length;Modified=file.LastWriteTimeUtc;Created=file.CreationTimeUtc;
            return Check(true,busy,false);
        }
        internal bool CanMove(){return Check(false,false,false)==Probe.Ready;}
        internal Probe Remove(){return Check(false,false,true);}
        Probe Check(bool capture,bool busy,bool remove){
            const uint readAttributes=0x80,readData=1,del=0x10000,openExisting=3,openReparse=0x200000;
            // Do not block an active application while estimating its (unavailable) cache.
            uint access=readAttributes|(busy?0u:readData)|(remove?del:0u);
            using(var h=CreateFileW(Path,access,busy?7u:0u,IntPtr.Zero,openExisting,openReparse,IntPtr.Zero)){
                if(h.IsInvalid)return Failure();
                var result=Validate(h,capture);
                if(result!=Probe.Ready)return result;
                if(SimpleCache&&(!MatchesPath(h,Path)||!HasCacheHeader(h)))return Probe.Protected;
                if(remove&&!SetPending(h,true))return Failure();
            }
            return remove&&File.Exists(Path)?Probe.Changed:Probe.Ready;
        }
        // Keep the exact objects open when the entire install cache must pass
        // validation before the first deletion. Never request DELETE on the archive.
        internal SafeFileHandle Hold(bool forRemoval){
            var h=CreateFileW(Path,forRemoval?0x10081u:0x81u,forRemoval?0u:1u,IntPtr.Zero,3,0x200000,IntPtr.Zero);
            try{
                if(h.IsInvalid||Validate(h,false)!=Probe.Ready)
                    throw new IOException(L.T("Список файлов изменился. Повторите сканирование."));
                return h;
            }catch{h.Dispose();throw;}
        }
        internal static bool SetPending(SafeFileHandle h,bool pending){
            byte value=(byte)(pending?1:0);
            return SetFileInformationByHandle(h,4,ref value,1);
        }
        internal static void RemoveEmptyDirectory(string path){
            // FileDispositionInfo refuses nonempty directories. Never recurse here.
            using(var h=CreateFileW(path,0x10080,0,IntPtr.Zero,3,0x02200000,IntPtr.Zero)){
                HandleInfo info;
                if(!h.IsInvalid&&GetFileInformationByHandle(h,out info)&&
                    ((FileAttributes)info.Attributes&Unsafe)==FileAttributes.Directory&&MatchesPath(h,path))
                    SetPending(h,true);
            }
        }
        Probe Validate(SafeFileHandle h,bool capture){
            HandleInfo info;
            if(!GetFileInformationByHandle(h,out info))return Failure();
            if(info.Links!=1||((FileAttributes)info.Attributes&Unsafe)!=0)return Probe.Protected;
            ulong fileId=((ulong)info.IdHigh<<32)|info.IdLow;
            if(fileId==0)return Probe.Protected;
            BasicInfo basic;
            if(!GetFileInformationByHandleEx(h,0,out basic,(uint)Marshal.SizeOf(typeof(BasicInfo))))return Failure();
            if((((long)info.SizeHigh<<32)|info.SizeLow)!=Length||basic.Created!=Created.ToFileTimeUtc()||
                basic.Written!=Modified.ToFileTimeUtc()||((FileAttributes)basic.Attributes&Unsafe)!=0)return Probe.Changed;
            if(capture){
                volume=info.Volume;id=fileId;changed=basic.Changed;
                return Probe.Ready;
            }
            if(id!=fileId||volume!=info.Volume||changed!=basic.Changed)return Probe.Changed;
            // An ancestor may have been redirected since enumeration. Fail closed even
            // for an alias to the same file. Delete through this handle, never by name.
            if(!MatchesPath(h,Path))return Probe.Changed;
            return Probe.Ready;
        }
    }
}

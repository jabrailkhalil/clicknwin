using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Clicknwin {
    internal sealed partial class SpaceScan {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path,int access,int share,IntPtr security,int disposition,int flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle dir,int info,IntPtr output,int size);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle device,uint code,byte[] query,int queryLength,
            [Out]byte[] reply,int replyLength,out int received,IntPtr overlapped);
        internal static int ReaderCount(DriveInfo drive){
            if(drive.DriveType!=DriveType.Fixed||Environment.ProcessorCount<4)return 1;
            // Request a seek-penalty descriptor only. No raw disk reads or elevation.
            const uint storageQueryProperty=0x2D1400;
            using(var volume=CreateFileW(@"\\.\"+drive.Name.Substring(0,2),0,7,IntPtr.Zero,3,0,IntPtr.Zero)){
                if(volume.IsInvalid)return 1;
                byte[] query=new byte[12],reply=new byte[12];int read;
                query[0]=7; // StorageDeviceSeekPenaltyProperty, PropertyStandardQuery
                if(!DeviceIoControl(volume,storageQueryProperty,query,query.Length,reply,reply.Length,out read,IntPtr.Zero)
                    ||read<9||reply[8]!=0)return 1;
                return Math.Min(4,Environment.ProcessorCount/2);
            }
        }
        sealed class DirectoryBuffer:IDisposable {
            internal const int Length=64*1024;
            internal readonly IntPtr Pointer=Marshal.AllocHGlobal(Length);
            public void Dispose(){Marshal.FreeHGlobal(Pointer);}
        }
        // FILE_ID_BOTH_DIR_INFO (x64). Enumerate directory metadata in batches.
        // File IDs are scoped to this NTFS volume. Reparse points never cross volumes.
        bool Collect(DirectoryBuffer buffer,SpaceFolder folder,string path){
            const int list=1,share=7,open=3,backupSemantics=0x2000000,openReparse=0x200000;
            const int fileIdBothDirectoryInfo=10,header=104;
            using(var handle=CreateFileW(Native(path),list,share,IntPtr.Zero,open,backupSemantics|openReparse,IntPtr.Zero)){
                if(handle.IsInvalid)return false;
                bool first=true;
                for(;;){
                    Check();
                    if(!GetFileInformationByHandleEx(handle,fileIdBothDirectoryInfo,buffer.Pointer,DirectoryBuffer.Length)){
                        int code=Marshal.GetLastWin32Error();
                        if(code==18)return true;
                        // Never restart a directory already partly visited.
                        if(first)return false;
                        folder.Unreadable=true;Skip(folder,path);return true;
                    }
                    first=false;
                    int offset=0;
                    while(true){
                        Check();
                        var p=IntPtr.Add(buffer.Pointer,offset);
                        int next=Marshal.ReadInt32(p,0),length=Marshal.ReadInt32(p,60);
                        int remaining=DirectoryBuffer.Length-offset;
                        if(length<=0||(length&1)!=0||length>remaining-header||
                           next!=0&&(next<header+length||next>remaining-header||(next&7)!=0))
                            throw new IOException(L.S("Ошибка чтения каталога","Cannot read directory data","目录读取错误"));
                        bool dot=(length==2||length==4)&&Marshal.ReadInt16(p,header)=='.'&&
                            (length==2||Marshal.ReadInt16(p,header+2)=='.');
                        if(!dot){
                            string name=Marshal.PtrToStringUni(IntPtr.Add(p,header),length/2);
                            Record(folder,path,name,(uint)Marshal.ReadInt32(p,56),Marshal.ReadInt64(p,40),
                                Math.Max(0,Marshal.ReadInt64(p,48)),Marshal.ReadInt64(p,24),Marshal.ReadInt64(p,96));
                        }
                        if(next==0)break;
                        offset+=next;
                    }
                }
            }
        }
    }
}

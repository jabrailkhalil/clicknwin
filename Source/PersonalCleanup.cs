using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;

namespace Clicknwin {
    internal sealed partial class CacheSweep {
        internal long BinCount;
        BinSnapshot binSnapshot;
        internal bool Personal {get{return Id=="downloads"||Id=="recycle";}}
        internal int CleanOrder {get{return Id=="recycle"?0:Id=="downloads"?1:2;}}
        internal string DownloadRoot;
        internal const string DownloadId="374DE290-123F-4565-9164-39C4925E467B";
        static readonly string[] ProtectedFolders={
            "B4BFCC3A-DB2C-424C-B029-7FE99A87C641","FDD39AD0-238F-46AF-ADB4-6C85480369C7",
            "33E28130-4E1E-4676-835A-98395C3BC3BB","4BD8D571-6D19-48D3-BE97-422220080E43",
            "18989B1D-99B5-455B-841C-AB7C74E4DDFC"
        };
        internal static CacheSweep PersonalScan(string id,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            if(id=="downloads")return ScanDownloads(Platform.Known(DownloadId),ct);
            if(id!="recycle")throw new ArgumentException("id");
            return RecycleScan(BinSnapshot.Read(ct));
        }
        static CacheSweep RecycleScan(BinSnapshot snapshot){
            var bin=new CacheSweep("recycle",L.S("Корзина","Recycle Bin","回收站"),
                L.S("Удалить содержимое безвозвратно со всех дисков.","Permanently empty your Recycle Bin on all drives.","永久清空所有驱动器上的个人回收站。"),"\uE74D"){Manual=true};
            bin.binSnapshot=snapshot;
            if(bin.binSnapshot==null)bin.Skipped++;
            else{bin.BinCount=bin.binSnapshot.Count;bin.Size=bin.binSnapshot.Bytes;}
            return bin;
        }
        static bool SafeDownloads(string path){
            if(String.IsNullOrWhiteSpace(path)||path.StartsWith(@"\\")||!Path.IsPathRooted(path))return false;
            path=Path.GetFullPath(path).TrimEnd('\\');
            if(path.Length<4||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed||!Directory.Exists(path))return false;
            Platform.EnsureNormal(path);
            foreach(string other in ProtectedFolders.Select(Platform.Known).Concat(new[]{
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)})){
                if(!String.IsNullOrEmpty(other)&&String.Equals(path,other.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return false;
            }
            return true;
        }
        sealed class DownloadFile:TempFile {}
        static bool FinishedFile(FileInfo f){
            return f.Exists&&(f.Attributes&(Unsafe|FileAttributes.Hidden))==0 &&
                !f.Name.StartsWith(".")&&!f.Name.StartsWith("~")&&!f.Name.EndsWith("~")&&
                !Extension(f,".tmp",".part",".crdownload",".download",".partial",".aria2",".opdownload",".filepart",".bc!",".!ut",".!qb",".temp",".td")&&
                !File.Exists(f.FullName+".aria2")&&!File.Exists(f.FullName+".part")&&
                !String.Equals(f.FullName,Platform.Exe,StringComparison.OrdinalIgnoreCase);
        }
        internal static CacheSweep ScanDownloads(string root,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            var scan=new CacheSweep("downloads",L.S("Загрузки","Downloads","下载"),
                L.S("Выберите файлы для переноса в корзину. Вложенные папки останутся.","Review files before moving them to the Recycle Bin. Subfolders stay in place.","选择要移至回收站的文件。保留所有子文件夹。"),"\uE896"){Manual=true};
            try{
                if(!SafeDownloads(root)){scan.Skipped++;return scan;}
                scan.DownloadRoot=Path.GetFullPath(root).TrimEnd('\\');
                foreach(var f in new DirectoryInfo(root).EnumerateFiles()){
                    ct.ThrowIfCancellationRequested();
                    try{
                        if(!FinishedFile(f))continue;
                        var file=new DownloadFile();
                        var state=file.Capture(f,false);
                        if(state==TempFile.Probe.Locked){scan.Locked.Add(file);continue;}
                        if(state!=TempFile.Probe.Ready){if(state!=TempFile.Probe.Protected)scan.Skipped++;continue;}
                        scan.Files.Add(file);scan.Size+=file.Length;
                    }catch(IOException){scan.Skipped++;}catch(UnauthorizedAccessException){scan.Skipped++;}
                }
            }catch(IOException){scan.Skipped++;}catch(UnauthorizedAccessException){scan.Skipped++;}
            scan.Files.Sort((a,b)=>b.Length.CompareTo(a.Length));
            return scan;
        }
        internal static bool OlderDownload(TempFile file,DateTime cutoff){
            var f=file as DownloadFile;
            return f!=null&&f.Modified<cutoff&&f.Created<cutoff;
        }
        internal bool CanRecycle(TempFile file){
            var sample=file as DownloadFile;
            if(sample==null||!String.Equals(Path.GetDirectoryName(sample.Path),DownloadRoot,StringComparison.OrdinalIgnoreCase))return false;
            try{
                Platform.EnsureNormal(file.Path);
                var f=new FileInfo(file.Path);
                if(!FinishedFile(f)||f.Length!=sample.Length||f.LastWriteTimeUtc!=sample.Modified||f.CreationTimeUtc!=sample.Created)return false;
                return sample.CanMove();
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        internal SweepResult ExecutePersonal(IntPtr owner,HashSet<TempFile> chosen,CancellationToken ct,Action<int> progress){
            ct.ThrowIfCancellationRequested();
            if(Id=="recycle"){
                if(TrayBin.EmptyReviewed(owner,binSnapshot,ct))return new SweepResult{Name=Name,Removed=binSnapshot.Count,Bytes=binSnapshot.Bytes};
                return new SweepResult{Name=Name,Reason=L.S("Корзина не очищена. Проверьте её содержимое.","Bin not emptied. Review its contents.","回收站未清空，请检查其中的项目。")};
            }
            if(Id!="downloads"||chosen==null||chosen.Count==0||!SafeDownloads(DownloadRoot)||
                !String.Equals(DownloadRoot,(Platform.Known(DownloadId)??"").TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.S("Обновите список загрузок.","Refresh the download list.","请刷新下载列表。"));
            int moved=0,visited=0;
            foreach(var file in Files.Where(chosen.Contains)){
                if(ct.IsCancellationRequested)break;
                try{
                    if(CanRecycle(file)&&RecycleFile.Move(owner,file.Path))moved++;
                }catch(COMException ex){if(ex.ErrorCode==unchecked((int)0x800704C7))break;}
                catch(IOException){}catch(UnauthorizedAccessException){}
                if(++visited%16==0)progress(visited);
            }
            return new SweepResult{Name=Name,Downloads=true,Moved=moved,Left=chosen.Count-moved,Cancelled=ct.IsCancellationRequested};
        }
    }

    // One reviewed file at a time on an STA. Never retry by permanently deleting a file.
    public static class RecycleFile {
        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation {
            void Advise(IntPtr sink,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage(IntPtr text);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item,IntPtr name,IntPtr sink);
            void RenameItems(IntPtr items,IntPtr name);
            void MoveItem(IntPtr item,IntPtr dest,IntPtr name,IntPtr sink);
            void MoveItems(IntPtr items,IntPtr dest);
            void CopyItem(IntPtr item,IntPtr dest,IntPtr name,IntPtr sink);
            void CopyItems(IntPtr items,IntPtr dest);
            void DeleteItem(IntPtr item,ISink sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr dest,uint attrs,IntPtr name,IntPtr template,IntPtr sink);
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }
        [ComVisible(true),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ISink {
            void StartOperations();void FinishOperations(int hr);
            void PreRenameItem(uint flags,IntPtr item,IntPtr name);
            void PostRenameItem(uint flags,IntPtr item,IntPtr name,int hr,IntPtr next);
            void PreMoveItem(uint flags,IntPtr item,IntPtr dest,IntPtr name);
            void PostMoveItem(uint flags,IntPtr item,IntPtr dest,IntPtr name,int hr,IntPtr next);
            void PreCopyItem(uint flags,IntPtr item,IntPtr dest,IntPtr name);
            void PostCopyItem(uint flags,IntPtr item,IntPtr dest,IntPtr name,int hr,IntPtr next);
            [PreserveSig]int PreDeleteItem(uint flags,IntPtr item);
            void PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr next);
            void PreNewItem(uint flags,IntPtr dest,IntPtr name);
            void PostNewItem(uint flags,IntPtr dest,IntPtr name,IntPtr template,uint attrs,int hr,IntPtr next);
            void UpdateProgress(uint total,uint done);void ResetTimer();void PauseTimer();void ResumeTimer();
        }
        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        public sealed class Guard:ISink {
            internal bool Recycled;
            public void StartOperations(){}public void FinishOperations(int hr){}
            public void PreRenameItem(uint flags,IntPtr item,IntPtr name){}
            public void PostRenameItem(uint flags,IntPtr item,IntPtr name,int hr,IntPtr next){}
            public void PreMoveItem(uint flags,IntPtr item,IntPtr dest,IntPtr name){}
            public void PostMoveItem(uint flags,IntPtr item,IntPtr dest,IntPtr name,int hr,IntPtr next){}
            public void PreCopyItem(uint flags,IntPtr item,IntPtr dest,IntPtr name){}
            public void PostCopyItem(uint flags,IntPtr item,IntPtr dest,IntPtr name,int hr,IntPtr next){}
            public int PreDeleteItem(uint flags,IntPtr item){
                const uint recycle=0x80; // TSF_DELETE_RECYCLE_IF_POSSIBLE
                return (flags&recycle)!=0?0:unchecked((int)0x800704C7);
            }
            public void PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr next){Recycled=hr>=0&&next!=IntPtr.Zero;}
            public void PreNewItem(uint flags,IntPtr dest,IntPtr name){}
            public void PostNewItem(uint flags,IntPtr dest,IntPtr name,IntPtr template,uint attrs,int hr,IntPtr next){}
            public void UpdateProgress(uint total,uint done){}public void ResetTimer(){}public void PauseTimer(){}public void ResumeTimer(){}
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);
        internal static bool Move(IntPtr owner,string path){return Recycle(owner,path,false);}
        internal static bool Folder(IntPtr owner,string path){return Recycle(owner,path,true);}
        static bool Recycle(IntPtr owner,string path,bool folder){
            if(folder!=Directory.Exists(path))return false;
            var id=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
            IntPtr item=IntPtr.Zero;
            try{
                SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out item);
                const uint recycleOnDelete=0x80000, nukeWarning=0x4000, noRecursion=0x1000, silent=4, noConfirm=16;
                op.SetOperationFlags(recycleOnDelete|nukeWarning|(folder?0:noRecursion)|silent|noConfirm);
                op.SetOwnerWindow(owner);
                var guard=new Guard();
                op.DeleteItem(item,guard);op.PerformOperations();
                bool aborted;op.GetAnyOperationsAborted(out aborted);
                return !aborted&&guard.Recycled&&!File.Exists(path)&&!Directory.Exists(path);
            }finally{
                if(item!=IntPtr.Zero)Marshal.Release(item);
                Marshal.FinalReleaseComObject(op);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Clicknwin {
    internal partial class TempFile {
        // Resolve an alias or junction of a personal folder without reading any
        // files in it. The resolved location is an exclusion, never a scan root.
        internal static string PersonalTarget(string path){
            if(path.StartsWith(@"\\",StringComparison.Ordinal)||path.Length<3||path[1]!=':')return null;
            uint flags=0x02000000; // FILE_FLAG_BACKUP_SEMANTICS
            using(var h=CreateFileW(path,0,7,IntPtr.Zero,3,flags,IntPtr.Zero)){
                if(h.IsInvalid)return null;
                var b=new StringBuilder(512);
                uint length=GetFinalPathNameByHandleW(h,b,(uint)b.Capacity,0);
                if(length>=(uint)b.Capacity&&length<32768){
                    b=new StringBuilder((int)length+1);
                    length=GetFinalPathNameByHandleW(h,b,(uint)b.Capacity,0);
                }
                if(length==0||length>=(uint)b.Capacity)return null;
                string result=b.ToString();
                return result.StartsWith(@"\\?\",StringComparison.Ordinal)&&result.Length>6&&result[5]==':'?result.Substring(4):null;
            }
        }
    }

    internal sealed partial class CacheSweep {
        internal static IEnumerable<string> PersonalIds(){
            yield return DownloadId;
            foreach(string id in ProtectedFolders)yield return id;
        }
    }

    // A user can move Downloads, Documents, Desktop or a media library directly
    // under a cache root. Personal files then remain accessible only via an
    // explicit workflow, even when the ordinary cache was selected first.
    internal sealed class CacheExclusions {
        readonly string[] paths;
        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid folder,uint flags,IntPtr token,out IntPtr path);
        static string Configured(string item){
            IntPtr path=IntPtr.Zero;
            try{
                var id=new Guid(item);
                // Do not materialize directories that a user has removed.
                if(SHGetKnownFolderPath(ref id,0x4000,IntPtr.Zero,out path)<0)return null;
                return Marshal.PtrToStringUni(path);
            }finally{if(path!=IntPtr.Zero)Marshal.FreeCoTaskMem(path);}
        }
        internal static CacheExclusions Current(){
            var protectedPaths=new List<string>();
            foreach(string id in CacheSweep.PersonalIds()){
                string path=Configured(id);
                if(id==CacheSweep.DownloadId){
                    // Match the exact path used by the manual Downloads picker.
                    string current=Platform.Known(id);
                    if(!String.IsNullOrWhiteSpace(current))protectedPaths.Add(current);
                    else if(String.IsNullOrWhiteSpace(path))throw new IOException(L.T("Список файлов изменился. Повторите сканирование."));
                }
                if(!String.IsNullOrWhiteSpace(path))protectedPaths.Add(path);
            }
            return new CacheExclusions(protectedPaths.ToArray());
        }
        internal CacheExclusions(string[] folders){
            var set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in folders){
                if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path))continue;
                string full=Path.GetFullPath(path);
                if(!set.Add(full.TrimEnd('\\')))continue;
                var resolved=TempFile.PersonalTarget(full);
                if(resolved!=null)set.Add(resolved.TrimEnd('\\'));
            }
            paths=new string[set.Count];set.CopyTo(paths);
        }
        static bool Within(string path,string parent){
            return path.StartsWith(parent,StringComparison.OrdinalIgnoreCase)
                &&(path.Length==parent.Length||path[parent.Length]=='\\');
        }
        // The caller supplies canonical absolute paths from DirectoryInfo or
        // Path.GetFullPath. Avoid allocations in the per-file deletion loop.
        internal bool Contains(string path){
            foreach(var parent in paths)if(Within(path,parent))return true;
            return false;
        }
        internal bool Intersects(string directory){
            string root=Path.GetFullPath(directory).TrimEnd('\\');
            foreach(var path in paths)if(Within(path,root)||Within(root,path))return true;
            return false;
        }
    }
}

using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Clicknwin {
    // A shell client can keep the old MUN mapped. Request thumbnails from a fresh
    // STA process and let Windows write its own cache, without touching folder dates.
    internal static class FolderThumbnails {
        [ComImport,Guid("50EF4544-AC9F-4A8E-B21B-8A26180DB13F")]class LocalCache{}
        [ComImport,Guid("F676C15D-596A-4CE2-8234-33996F445DB1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IThumbnailCache {
            [PreserveSig]int GetThumbnail(IntPtr item,uint size,uint flags,out IntPtr bitmap,out uint info,out Guid id);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out IntPtr item);
        const uint CacheOnly=1,ForceExtraction=4;
        const FileAttributes Skip=FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.Offline;

        static bool Query(IThumbnailCache cache,IntPtr item,uint flags){
            IntPtr bitmap;uint info;Guid id;
            int hr=cache.GetThumbnail(item,256,flags,out bitmap,out info,out id);
            if(bitmap==IntPtr.Zero)return false;
            Marshal.Release(bitmap);
            return hr>=0;
        }
        static bool Regenerate(IThumbnailCache cache,string path){
            if((File.GetAttributes(path)&Skip)!=0)return false;
            string ini=Path.Combine(path,"desktop.ini");
            if(File.Exists(ini) && ((File.GetAttributes(ini)&FileAttributes.ReparsePoint)!=0 ||
                Platform.IniGet(ini,"IconResource")!=null || Platform.IniGet(ini,"IconFile")!=null))return false;
            Guid iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");IntPtr item;
            if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item)<0)return false;
            try{
                if(!Query(cache,item,CacheOnly) || !Query(cache,item,ForceExtraction))return false;
                Platform.SHChangeNotify(0x2000,5,path,IntPtr.Zero);
                return true;
            }finally{Marshal.Release(item);}
        }
        static int Update(IEnumerable<string> roots){
            var cache=(IThumbnailCache)new LocalCache();
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int done=0,seen=0;
            var clock=Stopwatch.StartNew();
            try{
                foreach(string folder in roots){
                    if(String.IsNullOrEmpty(folder)||folder.Length<3||folder[1]!=':'||folder[2]!='\\'||!Char.IsLetter(folder[0]))continue;
                    if(!visited.Add(folder.TrimEnd('\\')))continue;
                    try{
                        if(new DriveInfo(folder.Substring(0,3)).DriveType!=DriveType.Fixed)continue;
                        Platform.EnsureNormal(folder);
                        foreach(string path in Directory.EnumerateDirectories(folder)){
                            if(++seen>512 || clock.ElapsedMilliseconds>7500)return done;
                            try{if(Regenerate(cache,path))done++;}
                            catch(IOException){}catch(UnauthorizedAccessException){}catch(COMException){}
                        }
                    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                }
            }finally{Marshal.FinalReleaseComObject(cache);}
            return done;
        }
        internal static int Run(){
            try{
                var folders=ExplorerRefresh.Locations();
                folders.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                folders.AddRange(Directory.GetLogicalDrives());
                int done=Update(folders);
                string msg=L.T("Обновлено эскизов папок: ")+done+". "+ExplorerRefresh.RefreshOpenWindows();
                using(var output=Console.OpenStandardOutput()){
                    var bytes=Encoding.UTF8.GetBytes(msg);
                    output.Write(bytes,0,bytes.Length);
                }
                return 0;
            }catch(Exception){return 1;}
        }
        internal static string Refresh(){
            var start=new ProcessStartInfo(Platform.Exe,"--folder-thumbnails"){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8
            };
            using(var child=Process.Start(start)){
                if(!child.WaitForExit(16000)){
                    try{child.Kill();}catch(InvalidOperationException){}
                    throw new IOException(L.T("Истекло время обновления эскизов. Проводник оставлен открытым."));
                }
                string result=child.StandardOutput.ReadToEnd();
                if(child.ExitCode!=0 || String.IsNullOrWhiteSpace(result))
                    throw new IOException(L.T("Не удалось обновить все эскизы открытых папок. Нажмите F5 в нужном окне."));
                return result;
            }
        }
    }
}

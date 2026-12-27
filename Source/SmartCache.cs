using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Clicknwin {
    internal partial class TempFile {
        // Only the optional discovery mode requests an eight-byte format check.
        // Never follow the path again to read a potentially different file.
        internal bool SimpleCache;
        [DllImport("kernel32.dll",EntryPoint="ReadFile",SetLastError=true)]
        static extern bool ReadCacheHeader(SafeFileHandle h,out ulong header,uint size,out uint read,IntPtr offset);
        bool HasCacheHeader(SafeFileHandle h){
            ulong header;uint read;
            return Length>=48&&ReadCacheHeader(h,out header,8,out read,IntPtr.Zero)&&read==8&&
                header==0xfcfb6d1ba7725c30UL; // Chromium simple_entry_format.h
        }
    }

    // 6 input statistics -> 6 tanh units -> logistic score, trained offline
    // by Checks/TrainCacheModel.py on synthetic directory structure only.
    // The model shortlists profiles, it never authorizes a deletion.
    internal static class CacheModel {
        static readonly double[] W={
            1.82209017, -0.80107646, 0.40536631, 0.95905572, 0.17692933, 0.25324155, -2.20772051, 3.64779145,
            2.50906794, -0.81065356, 0.95054056, 0.41261236, 0.57966325, -0.00973193, -2.74004457, 4.54183354,
            1.64243384, -0.14866885, 0.74000311, -0.26290266, -0.21756836, 0.12665374, -1.46439196, 2.29956546,
            -0.40878533, -0.13421868, -0.08195132, -0.53107951, -0.24128597, -0.06070235, 0.53580432, -0.90659852,
            -0.55687490, 0.10843166, -0.33591971, -0.30548053, -0.08302277, -0.36314103, 0.78147593, -1.19046787,
            0.64166745, -0.04399812, 0.14161416, 0.09673622, -0.18075481, -0.06862814, -0.15128013, 0.56862764,
            -1.20880287
        };
        internal static double Score(int hits,int items,bool index,bool table,bool sibling,bool profile){
            if(hits<=0||items<hits)return 0;
            double[] x={(double)hits/items,Math.Min(1,hits/32.0),index?1:0,table?1:0,sibling?1:0,profile?1:0};
            double value=W[48];
            for(int j=0;j<48;j+=8){
                double sum=W[j+6];
                for(int k=0;k<6;k++)sum+=x[k]*W[j+k];
                value+=W[j+7]*Math.Tanh(sum);
            }
            return 1/(1+Math.Exp(-value));
        }
    }

    internal sealed partial class CacheSweep {
        const string SmartPrefix="discovered-";
        internal bool Discovered{get{return IsDiscovery(Id);}}
        internal static bool IsDiscovery(string id){return id!=null&&id.StartsWith(SmartPrefix,StringComparison.Ordinal);}
        internal static string SmartLabel{get{return L.S("Найти дополнительный кэш","Find additional caches","查找更多缓存");}}
        internal static string SmartHint{get{return L.S("Локальная нейросеть ищет кэш других приложений. Файлы старше 7 дней можно выбрать вручную.","A local neural network looks for other app caches. Select files older than 7 days by category.","本地神经网络查找其他应用的缓存。可按类别手动选择超过 7 天的文件。");}}
        static readonly string[] SmartLocations={@"Cache\Cache_Data",@"Code Cache\js",@"Code Cache\wasm"};
        static readonly string[] ProfileLocations={"","Default",@"User Data\Default",@"EBWebView\Default"};
        static readonly HashSet<string> IgnoreApp=new HashSet<string>(new[]{"Temp","Packages","Microsoft","Windows","MicrosoftEdgeUpdate",
            "NVIDIA","NVIDIA Corporation","AMD","Intel","Google Drive","OneDrive","Dropbox","node_modules","Documents","Desktop","Downloads",
            "Local","LocalLow","Roaming","Cache","Code Cache","Service Worker","Local Storage","User Data","System","History","AppData"},StringComparer.OrdinalIgnoreCase);
        static bool CacheName(FileInfo f){
            var n=f.Name;
            if(n.Length!=18||n[16]!='_'||(n[17]!='0'&&n[17]!='1'))return false;
            for(int i=0;i<16;i++)if(!(n[i]>='0'&&n[i]<='9'||n[i]>='a'&&n[i]<='f'))return false;
            return true;
        }
        static bool CacheMarker(string path){
            var f=new FileInfo(path);
            return f.Exists&&(f.Attributes&Unsafe)==0&&f.Length>0;
        }
        static bool ValidIndex(string root){
            if(!TempFile.DirectoryMatches(root))return false;
            return CacheMarker(Path.Combine(root,"index"))||
                (TempFile.DirectoryMatches(Path.Combine(root,"index-dir"))&&CacheMarker(Path.Combine(root,@"index-dir\the-real-index")));
        }
        static bool Candidate(string root,string profile,CancellationToken ct){
            int count=0,hits=0;
            foreach(var f in new DirectoryInfo(root).EnumerateFiles()){
                ct.ThrowIfCancellationRequested();
                if(f.Name=="index")continue;
                if(++count>128){count--;break;}
                if(CacheName(f))hits++;
            }
            if(hits==0)return false;
            var index=CacheMarker(Path.Combine(root,"index"));
            var table=TempFile.DirectoryMatches(Path.Combine(root,"index-dir"))&&CacheMarker(Path.Combine(root,@"index-dir\the-real-index"));
            var sibling=Directory.Exists(Path.Combine(profile,"GPUCache"))||Directory.Exists(Path.Combine(profile,"DawnCache"));
            var prefs=File.Exists(Path.Combine(profile,"Preferences"))||Directory.Exists(Path.Combine(profile,"Local Storage"));
            return (index||table)&&CacheModel.Score(hits,count,index,table,sibling,prefs)>.80;
        }
        static List<string> AppFolders(string parent,CacheExclusions exclude,int max,CancellationToken ct){
            var result=new List<string>();
            try{
                if(!TempFile.DirectoryMatches(parent)||exclude.Contains(parent))return result;
                int visited=0;
                foreach(var dir in new DirectoryInfo(parent).EnumerateDirectories()){
                    ct.ThrowIfCancellationRequested();
                    if(++visited>max)break;
                    if(dir.Name.StartsWith(".",StringComparison.Ordinal)||IgnoreApp.Contains(dir.Name)||
                       (dir.Attributes&TempFile.Protected)!=0||exclude.Contains(dir.FullName))continue;
                    result.Add(dir.FullName);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return result;
        }
        internal static CacheSweep[] Discover(CacheSweep[] standard,string local,string roaming,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            var excluded=CacheExclusions.Current();
            var blocked=standard.SelectMany(s=>s.roots).ToArray();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var results=new List<CacheSweep>();
            var active=Processes();
            var now=DateTime.UtcNow;
            foreach(var home in new[]{local,roaming}){
                if(String.IsNullOrEmpty(home)||home.StartsWith(@"\\")||!Path.IsPathRooted(home)||
                   new DriveInfo(Path.GetPathRoot(home)).DriveType!=DriveType.Fixed)continue;
                var top=AppFolders(home,excluded,400,ct);
                // Direct products first, then one vendor level. No general tree walk.
                var apps=top.Concat(top.SelectMany(p=>AppFolders(p,excluded,16,ct)).Take(600));
                foreach(string app in apps){
                    ct.ThrowIfCancellationRequested();
                    if(results.Count>=64)break;
                    string name=Path.GetFileName(app);
                    foreach(var layout in ProfileLocations){
                        var profile=Path.Combine(app,layout);
                        if(layout!=""&&!Directory.Exists(profile))continue;
                        CacheSweep entry=null;
                        foreach(var leaf in SmartLocations){
                            string path=Path.Combine(profile,leaf);
                            try{
                                if(!Directory.Exists(path)||excluded.Intersects(path)||!seen.Add(path)||
                                   blocked.Any(d=>SameOrChild(path,d)||SameOrChild(d,path)))continue;
                                Platform.EnsureNormal(path);
                                if(!TempFile.DirectoryMatches(path)||!Candidate(path,profile,ct))continue;
                                if(entry==null){
                                    string relative=profile.Substring(home.TrimEnd('\\').Length+1).TrimEnd('\\');
                                    string caption=relative.Replace("\\"," · ");
                                    var id=SmartPrefix+(home==local?"L":"R")+relative.ToUpperInvariant();
                                    entry=new CacheSweep(id,caption,L.S("Кэш приложения старше 7 дней. При следующем запуске он создастся заново.",
                                        "App cache older than 7 days. The app can rebuild it on launch.","超过 7 天的缓存。应用启动时可重新生成。"),"\uE74C",
                                        name+","+name.Replace(" ","")+","+Path.GetFileName(Path.GetDirectoryName(app))){
                                        Manual=true,Days=7,topOnly=true,Filter=CacheName};
                                    entry.Busy=entry.BlockedBy(active);
                                }
                                entry.Add(path);
                                if(entry.roots.Contains(path))entry.Measure(path,ct,now,excluded);
                            }catch(IOException){}catch(UnauthorizedAccessException){}
                        }
                        if(entry!=null&&(entry.Size>0||entry.Locked.Count>0))results.Add(entry);
                    }
                }
            }
            return results.OrderByDescending(c=>c.Size).ToArray();
        }
        internal static CacheSweep[] WithDiscovery(CacheSweep[] standard,CancellationToken ct){
            var more=Discover(standard,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),ct);
            return standard.Concat(more).ToArray();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    // All resolution runs on the catalog worker. Never use icon metadata to launch or remove files.
    internal static class UninstallIcons {
        [DllImport("msi.dll",CharSet=CharSet.Unicode)]
        static extern uint MsiGetProductInfo(string product,string property,StringBuilder value,ref uint length);
        static string InstallerIcon(InstalledApp app){
            if(!app.Msi)return null;
            var text=new StringBuilder(4096);
            uint length=(uint)text.Capacity;
            return MsiGetProductInfo(app.Id,"ProductIcon",text,ref length)==0?text.ToString():null;
        }
        static string Normalize(string s){
            return String.Concat(RemovalTraces.Product(s).Where(Char.IsLetterOrDigit)).ToUpperInvariant();
        }
        internal static string Parse(string specification,out int index){
            index=0;
            if(String.IsNullOrWhiteSpace(specification)||specification.Length>4096)return null;
            string path=Environment.ExpandEnvironmentVariables(specification.Trim().TrimStart('@')).Trim();
            int comma=path.LastIndexOf(',');
            if(comma>0&&Int32.TryParse(path.Substring(comma+1),out index))path=path.Substring(0,comma).TrimEnd();
            if(path.Length>=2&&path[0]=='"'&&path[path.Length-1]=='"')path=path.Substring(1,path.Length-2);
            if(!Regex.IsMatch(path,@"^[A-Za-z]:\\")||Regex.IsMatch(path,@"\\\.{1,2}(?:\\|$)"))return null;
            path=Regex.Replace(path,@"\\{2,}",@"\");
            return UninstallCatalog.ValidLocal(path)?path:null;
        }
        static BitmapSource Read(string spec,Dictionary<string,BitmapSource> cache){
            try{
                int index;
                string path=Parse(spec,out index);
                if(path==null)return null;
                string key=path+"|"+index;
                BitmapSource art;
                if(cache.TryGetValue(key,out art))return art;
                cache[key]=null;
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if(ext!=".exe"&&ext!=".dll"&&ext!=".ico"&&ext!=".png"&&ext!=".icl")return null;
                Platform.EnsureNormal(path);
                if(!File.Exists(path))return null;
                if(ext==".png"){
                    using(var file=File.OpenRead(path)){
                        if(file.Length>4194304)return null;
                        var png=new BitmapImage();
                        png.BeginInit();png.CacheOption=BitmapCacheOption.OnLoad;
                        png.DecodePixelWidth=64;png.StreamSource=file;png.EndInit();png.Freeze();
                        art=png;
                    }
                }else art=Shell.ReadResourceIcon(path,index);
                return cache[key]=art;
            }catch(Exception){return null;}
        }
        static BitmapSource InFolder(InstalledApp app,string name,Dictionary<string,BitmapSource> cache,CancellationToken token){
            if(name.Length<3||!UninstallCatalog.ValidLocal(app.Folder))return null;
            Platform.EnsureNormal(app.Folder);
            // Do not probe a whole drive or recurse into unrelated products.
            foreach(string path in Directory.EnumerateFiles(app.Folder,"*.exe").Take(120)){
                token.ThrowIfCancellationRequested();
                if(Normalize(Path.GetFileNameWithoutExtension(path))==name)return Read(path,cache);
            }
            return null;
        }
        internal static void Resolve(List<InstalledApp> apps,CancellationToken token){
            new Resolver().Load(apps,token);
        }
        internal sealed class Resolver {
            List<FindIndex.Hit> menu;
            ILookup<string,FindIndex.Hit> byTitle;
            readonly Dictionary<string,BitmapSource> cache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
            internal void Load(IEnumerable<InstalledApp> apps,CancellationToken token){
                token.ThrowIfCancellationRequested();
                if(menu==null){
                    try{menu=FindApps.Catalog(token);}
                    catch(OperationCanceledException){throw;}
                    catch(Exception){menu=new List<FindIndex.Hit>();}
                    byTitle=menu.ToLookup(h=>Normalize(h.Name));
                }
                foreach(var app in apps){
                    if(app.ArtReady)continue;
                    token.ThrowIfCancellationRequested();
                    try{
                        if(app.Store){
                            var hit=menu.FirstOrDefault(h=>h.AppId.StartsWith(app.Family+"!",StringComparison.OrdinalIgnoreCase));
                            app.Image=(hit==null?null:FindApps.Icon(hit))??Read(app.Logo,cache);
                        }else{
                            app.Image=Read(app.Icon,cache);
                            if(app.Image==null&&app.Msi)app.Image=Read(InstallerIcon(app),cache);
                            // The classic Python Launcher MSI can omit both DisplayIcon
                            // and InstallLocation. Only read resources from known local paths.
                            if(app.Image==null&&app.Name=="Python Launcher"&&app.Vendor=="Python Software Foundation"){
                                var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                                if(!String.IsNullOrEmpty(local))app.Image=Read(Path.Combine(local,@"Programs\Python\Launcher\py.exe"),cache);
                                if(app.Image==null)app.Image=Read(Path.Combine(Platform.Win,"py.exe"),cache);
                            }
                        }
                        if(app.Image!=null)continue;
                        string name=Normalize(app.Name);
                        var candidates=byTitle[name];
                        if(name.Length>=3&&candidates.Count()==1)app.Image=FindApps.Icon(candidates.First());
                        if(app.Image==null&&!app.Store)app.Image=InFolder(app,name,cache,token);
                    }catch(OperationCanceledException){throw;}
                    catch(Exception){/* Inaccessible or missing artwork must not hide an app. */}
                    finally{app.ArtReady=true;}
                }
            }
        }
    }
}

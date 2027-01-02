using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Controls;

namespace Clicknwin {
    // The local library stores identifiers only. Publisher URLs and executable
    // arguments always come from the shipped catalog and the package manager.
    internal static class StoreFavorites {
        const string FileName="store-favorites.txt";
        static string Location{get{return Path.Combine(Platform.UserStore,FileName);}}
        internal static HashSet<string> Load(){
            string path=Location;
            if(!File.Exists(path))return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Platform.EnsureNormal(path);
            if(new FileInfo(path).Length>128*1024)throw new InvalidDataException(FileName);
            var bytes=File.ReadAllBytes(path);
            string text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');
            if(text.Any(c=>Char.IsControl(c)&&c!='\n'&&c!='\r'))throw new InvalidDataException(FileName);
            return PackageShelf.KnownIds(text.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries));
        }
        internal static HashSet<string> Save(IEnumerable<string> selected){
            var canonical=PackageShelf.KnownIds(selected);
            string text=String.Join("\n",canonical.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));
            Platform.AtomicWrite(Location,new UTF8Encoding(false).GetBytes(text));
            return canonical;
        }
    }

    internal partial class Shell {
        internal static string StoreTitle {
            get {
                switch(L.Code){
                    case "ru":return "Магазин";
                    case "de":return "Store";
                    case "es":return "Tienda";
                    case "fr":return "Boutique";
                    case "zh":return "应用商店";
                    default:return "Store";
                }
            }
        }
        enum StoreFilter {All,Available,Installed,Favorites}
        StoreFilter storeFilter;
        TextBox storeSearch;
        Action refreshStore,refreshLaunchButtons;
        HashSet<string> storeStars;
        Dictionary<string,string> storeInventory;
        Dictionary<string,FindIndex.Hit> storeLaunchers;
        readonly Stopwatch storeAge=new Stopwatch();
        CancellationTokenSource storeRead;
        string storeError,storeStarsError;

        // A portable WinGet result may precede, or never create, a Windows
        // uninstall entry. Keep the receipt until refresh or the next local scan.
        readonly HashSet<string> storeConfirmed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> storeFailed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Stopwatch storeProofAge=new Stopwatch();
        void ResetStoreProof(){
            storeConfirmed.Clear();storeFailed.Clear();storeProofAge.Reset();
        }
        void ReconcileInstallations(Dictionary<string,string> result){
            if(storeProofAge.Elapsed.TotalSeconds>=30)ResetStoreProof();
            foreach(var id in storeConfirmed)if(!result.ContainsKey(id))result.Add(id,"");
            foreach(var item in PackageShelf.All)if(Packages.PendingRestart(item.Id)&&!result.ContainsKey(item.Id))result.Add(item.Id,"");
        }

        static bool IsStoreQuery(string query){
            switch(CommandSearch.Normalize(query).Replace(" ","")){
                case "clicknstore":case "clickandstore":case "магазин":case "магазинпрограмм":
                case "программы":case "каталог":case "приложения":case "store":case "apps":
                case "catalog":case "programs":case "catalogue":case "boutique":case "applications":
                case "programme":case "katalog":case "tienda":case "catalogo":case "programas":
                case "商店":case "应用商店":case "目录":case "应用":return true;
                default:return false;
            }
        }
        void ForgetStoreInventory(){
            var previous=storeRead;storeRead=null;
            if(previous!=null)previous.Cancel();
            storeInventory=null;storeLaunchers=null;storeError=null;storeAge.Reset();
        }
        void LoadFavorites(){
            if(storeStars!=null)return;
            try{storeStars=StoreFavorites.Load();storeStarsError=null;}
            catch(Exception e){
                storeStars=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                storeStarsError=e.GetBaseException().Message;
            }
        }
        bool ToggleFavorite(PackageShelf entry,out bool refresh){
            refresh=false;
            try{
                // Honor the visible intent while retaining changes made by another window.
                bool remove=storeStars.Contains(entry.Id);
                var updated=StoreFavorites.Load();
                refresh=storeStarsError!=null||!storeStars.SetEquals(updated);
                storeStarsError=null;
                if(remove)updated.Remove(entry.Id);else updated.Add(entry.Id);
                storeStars=StoreFavorites.Save(updated);
                return true;
            }catch(Exception e){Error(StarTitle,e);return false;}
        }
        // Never start discovery on a keystroke. A refresh invalidates the ticket,
        // so an older asynchronous result cannot override a more recent scan.
        async void ReadStoreInventory(){
            if(storeRead!=null||storeInventory!=null||storeError!=null)return;
            var request=new CancellationTokenSource();
            storeRead=request;
            var snapshot=programAge.Elapsed.TotalSeconds<15?programSnapshot:null;
            try{
                Dictionary<string,FindIndex.Hit> launchers=null;
                var result=await Sta(()=>{
                    var products=PackageShelf.InstalledWithTray(request.Token,snapshot);
                    try{
                        var registered=FindApps.Catalog(request.Token);
                        var candidates=products.Keys.Concat(FeaturedPackages).Distinct().Where(id=>PackageShelf.ById(id)!=null&&!PackageShelf.ById(id).Ours);
                        launchers=StoreLaunch.Match(candidates,registered);
                        foreach(var pair in launchers){
                            if(!products.ContainsKey(pair.Key)&&StoreLaunch.Portable(pair.Key,pair.Value))products.Add(pair.Key,"");
                        }
                    }catch(OperationCanceledException){throw;}
                    catch(Exception){/* The inventory still works when the Start menu is unavailable. */}
                    return products;
                });
                if(request!=storeRead||request.IsCancellationRequested)return;
                ReconcileInstallations(result);
                storeInventory=result;
                packageChoices.RemoveWhere(id=>result.ContainsKey(id));
                storeAge.Restart();
                storeLaunchers=launchers??new Dictionary<string,FindIndex.Hit>();
            }catch(OperationCanceledException){}
            catch(Exception ex){if(request==storeRead)storeError=ex.GetBaseException().Message;}
            finally{
                bool current=request==storeRead;
                if(current)storeRead=null;
                request.Dispose();
                if(current&&refreshStore!=null&&IsLoaded&&!busy)refreshStore();
            }
        }
        async void OpenStoreApp(FindIndex.Hit target){
            try{await Sta(()=>{FindApps.Launch(target);return true;});}
            catch(Exception e){Error(target.Name,e);}
        }
        bool InStoreView(PackageShelf item){
            switch(storeFilter){
                case StoreFilter.Favorites:return storeStars.Contains(item.Id);
                case StoreFilter.Installed:return storeInventory!=null&&storeInventory.ContainsKey(item.Id);
                case StoreFilter.Available:return storeInventory!=null&&!storeInventory.ContainsKey(item.Id);
                default:return true;
            }
        }
        static string StarTitle{get{return L.S("Избранное","Favorites","收藏");}}
        static string InstalledTitle{get{return L.S("Установленные","Installed apps","已安装");}}
        static string FilterTitle(StoreFilter f){
            switch(f){
                case StoreFilter.Installed:return InstalledTitle;
                case StoreFilter.Available:return L.S("Доступные","Available apps","可安装");
                case StoreFilter.Favorites:return StarTitle;
                default:return L.S("Все","All","全部");
            }
        }
    }
}

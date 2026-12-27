using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal static class FindApps {
        // Keep equality and Release statically bound. The dynamic binder can retain
        // a per-instance rule for each transient Shell object after a refresh.
        static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
        internal static List<FindIndex.Hit> Catalog(CancellationToken token){
            token.ThrowIfCancellationRequested();
            var rows=new List<FindIndex.Hit>();
            dynamic shell=null,apps=null,items=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                apps=shell.NameSpace("shell:AppsFolder");if((object)apps==null)return rows;
                items=apps.Items();int n=items.Count;
                for(int i=0;i<n;i++){
                    token.ThrowIfCancellationRequested();
                    dynamic item=null;
                    try{
                        item=items.Item(i);if((object)item==null)continue;
                        string name=(string)item.Name,path=(string)item.Path;
                        if(String.IsNullOrWhiteSpace(name)||String.IsNullOrWhiteSpace(path)||path.Contains("://")||path.StartsWith(@"\\")||
                            path.IndexOf('"')>=0||path.Any(Char.IsControl))continue;
                        string id=(string)item.ExtendedProperty("System.AppUserModel.ID");
                        if(String.IsNullOrEmpty(id))id=path;
                        if(id.Contains("://")||id.Any(Char.IsControl)||id.Contains("\"")||id.StartsWith(@"\\")||id.Length>512)continue;
                        rows.Add(new FindIndex.Hit{App=true,Name=name,Root="",Path=path,AppId=id});
                    }catch(COMException){}catch(InvalidCastException){}finally{Release((object)item);}
                }
            }finally{Release((object)items);Release((object)apps);Release((object)shell);}
            return rows.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        internal static void Launch(FindIndex.Hit hit){
            if(!hit.App)return;
            dynamic shell=null,apps=null,items=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                apps=shell.NameSpace("shell:AppsFolder");items=apps.Items();int n=items.Count;
                for(int i=0;i<n;i++){
                    dynamic item=null;
                    try{
                        item=items.Item(i);
                        if((object)item!=null&&(string)item.Name==hit.Name&&(string)item.Path==hit.Path){
                            string id=(string)item.ExtendedProperty("System.AppUserModel.ID");
                            if(String.IsNullOrEmpty(id))id=hit.Path;
                            if(!String.Equals(id,hit.AppId,StringComparison.OrdinalIgnoreCase))continue;
                            item.InvokeVerb();return;
                        }
                    }finally{Release((object)item);}
                }
            }finally{Release((object)items);Release((object)apps);Release((object)shell);}
            throw new InvalidOperationException(L.S("Приложение недоступно. Нажмите F5.","App unavailable. Press F5.","应用不可用，请按 F5。"));
        }
        internal static BitmapSource Icon(FindIndex.Hit hit){
            if(hit.Art==null&&!hit.Tried){
                hit.Tried=true;
                try{hit.Art=StartupList.PackageIcon(hit.AppId);}catch(Exception){}
            }
            return hit.Art;
        }
    }
}
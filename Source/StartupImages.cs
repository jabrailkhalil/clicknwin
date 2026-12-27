using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal static partial class StartupList {
        internal static void PackageImages(List<StartupRow> list){
            var rows=list.Where(x=>x.Group=="Package" && x.IconPath==null).ToArray();
            if(rows.Length==0)return;
            dynamic shell=null,apps=null,items=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                apps=shell.NameSpace("shell:AppsFolder");if((object)apps==null)return;
                items=apps.Items();
                int count=items.Count;
                for(int i=0;i<count;i++){
                    dynamic item=null;
                    try{
                        item=items.Item(i);if((object)item==null)continue;
                        string id=(string)item.Path??"";
                        int split=id.IndexOf('!');if(split<1)continue;
                        string family=id.Substring(0,split);
                        var row=rows.FirstOrDefault(x=>x.PackageImage==null&&x.Family==family);
                        if(row!=null)row.PackageImage=PackageIcon(id);
                    }catch(COMException){}catch(ArgumentException){}catch(InvalidOperationException){}finally{Release((object)item);}
                }
            }finally{Release((object)items);Release((object)apps);Release((object)shell);}
        }
    }
}

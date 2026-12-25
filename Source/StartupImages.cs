using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal static partial class StartupList {
        [StructLayout(LayoutKind.Sequential)]struct IconSize{internal int Width,Height;}
        [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory{
            [PreserveSig]int GetImage(IconSize size,uint flags,out IntPtr bitmap);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IImageFactory image);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
        internal static BitmapSource PackageIcon(string id){
            IImageFactory image=null;IntPtr bitmap=IntPtr.Zero;
            try{
                var guid=typeof(IImageFactory).GUID;
                if(SHCreateItemFromParsingName(@"shell:AppsFolder\"+id,IntPtr.Zero,ref guid,out image)!=0||image==null)return null;
                if(image.GetImage(new IconSize{Width=64,Height=64},4,out bitmap)!=0||bitmap==IntPtr.Zero)return null;
                var icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                icon.Freeze();return icon;
            }finally{if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);Release(image);}
        }
        internal static void PackageImages(List<StartupRow> list){
            var rows=list.Where(x=>x.Group=="Package" && x.IconPath==null).ToArray();
            if(rows.Length==0)return;
            dynamic shell=null,apps=null,items=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                apps=shell.NameSpace("shell:AppsFolder");if(apps==null)return;
                items=apps.Items();
                int count=items.Count;
                for(int i=0;i<count;i++){
                    dynamic item=null;
                    try{
                        item=items.Item(i);if(item==null)continue;
                        string id=(string)item.Path??"";
                        int split=id.IndexOf('!');if(split<1)continue;
                        string family=id.Substring(0,split);
                        var row=rows.FirstOrDefault(x=>x.PackageImage==null&&x.Family==family);
                        if(row!=null)row.PackageImage=PackageIcon(id);
                    }catch(COMException){}catch(ArgumentException){}catch(InvalidOperationException){}finally{Release(item);}
                }
            }finally{Release(items);Release(apps);Release(shell);}
        }
    }
}

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace Clicknwin {
    internal static class ArrowCheck {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint PrivateExtractIcons(string file,int index,int x,int y,out IntPtr icon,out uint id,uint n,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")]static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr h,int w,int hei,uint step,IntPtr brush,uint flags);
        [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,byte[] buf,uint mode,out IntPtr data,IntPtr f,uint offset);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr bmp);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr bmp);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern bool GdiFlush();
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct SHINFO{public IntPtr icon;public int index;public uint attr;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string name;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(string path,uint attrib,out SHINFO info,uint len,uint flags);
        [DllImport("shell32.dll")]static extern int SHGetImageList(int kind,ref Guid iid,out IntPtr list);
        [DllImport("comctl32.dll")]static extern IntPtr ImageList_GetIcon(IntPtr list,int index,uint flags);
        [DllImport("comctl32.dll")]static extern bool ImageList_GetIconSize(IntPtr list,out int width,out int height);
        static int[] Pixels(IntPtr h,int size,int colour,uint mode){
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero),ptr;
            var info=new byte[40];info[0]=40;info[12]=1;info[14]=32;
            Array.Copy(BitConverter.GetBytes(size),0,info,4,4);
            Array.Copy(BitConverter.GetBytes(-size),0,info,8,4);
            IntPtr bmp=CreateDIBSection(dc,info,0,out ptr,IntPtr.Zero,0),previous=SelectObject(dc,bmp);
            try{
                if(dc==IntPtr.Zero||bmp==IntPtr.Zero||ptr==IntPtr.Zero||previous==IntPtr.Zero)throw new IOException(L.T("Не удалось подготовить проверку значка."));
                var data=new int[size*size];
                for(int i=0;i<data.Length;i++)data[i]=colour;
                Marshal.Copy(data,0,ptr,data.Length);
                if(!DrawIconEx(dc,0,0,h,size,size,0,IntPtr.Zero,mode))throw new IOException("DrawIconEx");
                GdiFlush();Marshal.Copy(ptr,data,0,data.Length);return data;
            }finally{SelectObject(dc,previous);DeleteObject(bmp);DeleteDC(dc);}
        }
        static bool Visible(int a,int b){
            // Allow a 1/255 alpha plane and a rounding step in each composition.
            for(int bit=0;bit<24;bit+=8)if(Math.Abs(((a>>bit)&255)-((b>>bit)&255))>3)return true;
            return false;
        }
        static bool Clear(IntPtr h,int size,int colour){
            foreach(int pixel in Pixels(h,size,colour,3)){
                if(((pixel^colour)&0xffffff)==0)continue;
                if(Visible(pixel,colour))return false;
            }
            return true;
        }
        internal static void Inspect(string file){
            foreach(int size in ExplorerOptions.OverlaySizes){
                IntPtr h;uint id;uint n=PrivateExtractIcons(file,0,size,size,out h,out id,1,0);
                if(n!=1||h==IntPtr.Zero)throw new IOException(L.T("Windows не смогла прочитать значок размером ")+size+L.T(" пикс. Настройка оставлена без изменений."));
                try{
                    // Also exercise a downsampled shell overlay. Explorer may
                    // draw it smaller than the ICO entry it loaded.
                    int scaled=Math.Max(8,size*5/8);
                    if(!Clear(h,scaled,0x243650)||!Clear(h,scaled,0xfae8da))
                        throw new IOException(L.S("Ошибка масштабирования значка","Icon scaling failed","图标缩放失败")+" · "+size);
                    bool masked=true;
                    foreach(int p in Pixels(h,size,0,1))if((p&0xffffff)!=0xffffff){masked=false;break;}
                    if(!masked||!Clear(h,size,0x243650)||!Clear(h,size,0xfae8da))throw new IOException(L.T("Windows рисует непрозрачный значок размером ")+size+L.T(" пикс. Изменение отменено."));
                }finally{DestroyIcon(h);}
            }
        }
        // Ask the shell for the actual overlay slot and compare two renders of the
        // same image-list index. A successful DrawIconEx on the ICO alone is insufficient.
        internal static int CheckLink(string path){
            SHINFO info;
            const uint flags=0x100u|0x4000u|0x60u; // ICON | SYSICONINDEX | ADDOVERLAYS | OVERLAYINDEX
            var result=SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(SHINFO)),flags);
            if(result==IntPtr.Zero||info.icon==IntPtr.Zero)return 3;
            DestroyIcon(info.icon);
            int index=info.index&0xffffff,slot=(info.index>>24)&255;
            if(slot==0||slot>15)return 3;
            var iid=new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
            bool same=false,changed=false;
            foreach(int kind in new[]{1,0,2,3,4}){
                IntPtr list;
                if(SHGetImageList(kind,ref iid,out list)<0||list==IntPtr.Zero)return 3;
                IntPtr plain=IntPtr.Zero,linked=IntPtr.Zero;
                try{
                    int size,height;
                    if(!ImageList_GetIconSize(list,out size,out height)||size!=height||size<8||size>512)return 3;
                    plain=ImageList_GetIcon(list,index,1);
                    linked=ImageList_GetIcon(list,index,(uint)(1|(slot<<8)));
                    if(plain==IntPtr.Zero||linked==IntPtr.Zero)return 3;
                    bool differs=false;
                    foreach(int bg in new[]{0x263850,0xfae8da}){
                        var a=Pixels(plain,size,bg,3);var b=Pixels(linked,size,bg,3);
                        int black=0;
                        for(int i=0;i<a.Length;i++){
                            if(!Visible(a[i],b[i]))continue;
                            differs=true;
                            if(i%size<size/2&&i/size>=size/2&&(b[i]&0xffffff)==0)black++;
                        }
                        if(black>size*size/16)return 4;
                    }
                    if(differs)changed=true;else same=true;
                }finally{
                    if(plain!=IntPtr.Zero)DestroyIcon(plain);
                    if(linked!=IntPtr.Zero)DestroyIcon(linked);
                    Marshal.Release(list);
                }
            }
            return same&&!changed?0:!same&&changed?2:3;
        }
        // A fresh shell image list avoids reusing this process's pre-change overlay.
        internal static int Probe(){
            string path=Path.Combine(Platform.UserStore,"check-arrow-"+Guid.NewGuid().ToString("N")+".lnk");
            try{
                Platform.EnsureNormal(path);Directory.CreateDirectory(Platform.UserStore);
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                try{
                    dynamic link=shell.CreateShortcut(path);
                    try{link.TargetPath=Platform.Exe;link.Save();}
                    finally{Marshal.FinalReleaseComObject(link);}
                }finally{Marshal.FinalReleaseComObject(shell);}
                return CheckLink(path);
            }catch{return 3;}
            finally{try{File.Delete(path);}catch{}}
        }
        internal static int CheckShell(){
            try{
                using(var p=Process.Start(new ProcessStartInfo(Platform.Exe,"--probe-arrow"){UseShellExecute=false,CreateNoWindow=true})){
                    return p.WaitForExit(9000)?p.ExitCode:3;
                }
            }catch{return 3;}
        }
    }
}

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
        static int Count(int[] a,int colour){
            int changed=0;foreach(int p in a)if((p&0xffffff)!=colour)changed++;return changed;
        }
        internal static void Inspect(string file){
            foreach(int size in new[]{16,18,20,22,24,28,30,32,36,40,44,48,56,60,64,72,80,96,112,120,128,192,256}){
                IntPtr h;uint id;uint n=PrivateExtractIcons(file,0,size,size,out h,out id,1,0);
                if(n!=1||h==IntPtr.Zero)throw new IOException(L.T("Windows не смогла прочитать значок размером ")+size+L.T(" пикс. Настройка оставлена без изменений."));
                try{
                    int dark=Count(Pixels(h,size,0x243650,3),0x243650);
                    int white=Count(Pixels(h,size,0xfae8da,3),0xfae8da);
                    int mask=Count(Pixels(h,size,0,1),0xffffff);
                    if(dark+white+mask!=0)throw new IOException(L.T("Windows рисует непрозрачный значок размером ")+size+L.T(" пикс. Изменение отменено."));
                }finally{DestroyIcon(h);}
            }
        }
        static int[] Shell(string path,bool overlay,bool small,int size,int background){
            SHINFO info;
            uint flags=0x100u|(small?1u:0)|(overlay?0x60u:0u);
            var ret=SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(SHINFO)),flags);
            if(ret==IntPtr.Zero||info.icon==IntPtr.Zero)throw new IOException("SHGetFileInfo");
            try{return Pixels(info.icon,size,background,3);}finally{DestroyIcon(info.icon);}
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
                bool changed=false,same=false;
                foreach(bool small in new[]{true,false}){
                    int size=small?24:48;
                    foreach(int bg in new[]{0x263850,0xfae8da}){
                        var plain=Shell(Platform.Exe,false,small,size,bg);
                        var linked=Shell(path,true,small,size,bg);
                        int differences=0,black=0;
                        for(int i=0;i<plain.Length;i++){
                            if(((plain[i]^linked[i])&0xffffff)==0)continue;
                            differences++;
                            if(i%size<size/2&&i/size>=size/2&&(linked[i]&0xffffff)==0)black++;
                        }
                        if(black>size*size/16)return 4;
                        if(differences==0)same=true;
                        else changed=true;
                    }
                }
                return same&&!changed?0:!same&&changed?2:3;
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

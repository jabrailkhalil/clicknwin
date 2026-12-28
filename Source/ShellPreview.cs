using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

namespace Clicknwin {
    internal static class ShellPreview {
        [StructLayout(LayoutKind.Sequential)]struct Size {public int W,H;}
        [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImages {[PreserveSig]int GetImage(Size size,uint flags,out IntPtr bitmap);}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,FileShare share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileTime(SafeFileHandle file,IntPtr created,IntPtr accessed,ref long modified);
        internal static void Invalidate(string path){
            // Windows indexes folder thumbnails by the directory stamp, not desktop.ini's stamp.
            // FILE_WRITE_ATTRIBUTES works even when a program is using the folder as its current directory.
            using(var h=CreateFile(path,0x100,FileShare.ReadWrite|FileShare.Delete,IntPtr.Zero,3,0x02000000,IntPtr.Zero)){
                if(!h.IsInvalid){
                    DateTime stamp=Directory.GetLastWriteTimeUtc(path),now=DateTime.UtcNow;
                    long time=(Math.Abs((stamp-now).TotalSeconds)<1.1?stamp.AddSeconds(2):now).ToFileTimeUtc();
                    SetFileTime(h,IntPtr.Zero,IntPtr.Zero,ref time);
                }
            }
            Platform.SHChangeNotify(0x2000,0x1005,path,IntPtr.Zero);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IImages item);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr bitmap);
        internal static BitmapSource Read(string path,int size){
            IImages item;Guid iid=typeof(IImages).GUID;int hr=SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
            if(hr<0)Marshal.ThrowExceptionForHR(hr);
            try{
                IntPtr handle;hr=item.GetImage(new Size{W=size,H=size},1,out handle);
                if(hr<0)Marshal.ThrowExceptionForHR(hr);
                try{
                    var img=Imaging.CreateBitmapSourceFromHBitmap(handle,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    img.Freeze();return img;
                }finally{DeleteObject(handle);}
            }finally{Marshal.FinalReleaseComObject(item);}
        }
        internal static void WritePreview(string path){
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(Read(path,256)));
            using(var image=new MemoryStream())using(var output=Console.OpenStandardOutput()){
                encoder.Save(image);image.Position=0;image.CopyTo(output);
            }
        }
        internal static BitmapSource ReadFresh(string path){
            // Each shell client keeps its own thumbnail cache, even after SHChangeNotify.
            var start=new ProcessStartInfo(Platform.Exe,"--read-preview "+Platform.Quote(path)){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
            };
            using(var process=Process.Start(start))using(var stream=new MemoryStream()){
                var copied=process.StandardOutput.BaseStream.CopyToAsync(stream);
                if(!process.WaitForExit(15000)){process.Kill();throw new IOException(L.T("Истекло время получения эскиза."));}
                copied.GetAwaiter().GetResult();
                if(process.ExitCode!=0||stream.Length==0)throw new IOException(L.T("Проводник не вернул изображение папки."));
                stream.Position=0;
                var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var frame=decoder.Frames[0];frame.Freeze();return frame;
            }
        }
        // Large shell thumbnails and the small system image list can contain different artwork.
        // Compare only strongly coloured pixels, ignoring transparent and neutral label pixels.
        internal static bool LooksBlue(BitmapSource bitmap){
            var b=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
            int stride=b.PixelWidth*4;byte[] data=new byte[stride*b.PixelHeight];
            b.CopyPixels(data,stride,0);int blue=0,chroma=0;
            for(int i=stride*(b.PixelHeight/2);i<data.Length;i+=4){
                int r=data[i+2],g=data[i+1],v=data[i];
                if(Math.Max(r,Math.Max(g,v))-Math.Min(r,Math.Min(g,v))<35)continue;
                // Violet also has a strong blue channel, but unlike the blue
                // folder gradient it has more red than green.
                chroma++;if(v-r>32 && v>=g-6 && g>r)blue++;
            }
            return chroma>15 && blue*100>chroma*64;
        }
        internal static bool Verify(string path,string tone="blue"){
            for(int attempt=0;attempt<3;attempt++){
                Thread.Sleep(120*(attempt+1));
                Invalidate(path);
                using(var p=Process.Start(new ProcessStartInfo(Platform.Exe,"--probe-tone "+tone+" "+Platform.Quote(path)){UseShellExecute=false,CreateNoWindow=true})){
                    if(!p.WaitForExit(9000)){p.Kill();return false;}
                    if(p.ExitCode==0)return true;
                }
            }
            return false;
        }
    }
}


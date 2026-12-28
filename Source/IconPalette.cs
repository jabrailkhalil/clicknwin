using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    // All resolutions are created locally. Windows uses a separate icon path per colour.
    internal static class IconPalette {
        internal static readonly string[] Tones={"blue","mint","violet","rose","amber","gray"};
        static readonly string[] Labels={"Синий","Мята","Сирень","Роза","Янтарь","Серый"};
        internal static int[] ColorFor(string tone){return RGB[Index(tone)];}
        static readonly int[][] RGB={new[]{25,174,246},new[]{25,194,139},new[]{144,106,244},new[]{239,83,145},new[]{239,149,32},new[]{156,156,156}};
        static int Index(string tone){int i=Array.IndexOf(Tones,tone);if(i<0)throw new ArgumentException(L.T("Неизвестный цвет."));return i;}
        internal static string Label(string tone){return L.T(Labels[Index(tone)]);}
        internal static string DirectoryName(string tone){Index(tone);return Char.ToUpperInvariant(tone[0])+tone.Substring(1)+"Icon";}
        // The 256px BlueIcon frame has the small paper edge, including the highlight.
        // Select it by dimensions: 128px is first in some palettes.
        internal static BitmapSource FilledFolder(byte[] icon,string tone){
            using(var input=new MemoryStream(icon)){
                var decoder=new IconBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var image=decoder.Frames.FirstOrDefault(f=>f.PixelWidth==256 && f.PixelHeight==256);
                if(image==null)throw new InvalidDataException(L.T("Нет полного значка папки размером 256 пикселей."));
                return TintFrame(image,tone);
            }
        }
        // Group 5 is the Windows back panel. Group 6 covers the actual file preview.
        internal static byte[] FolderLayer(byte[] data,int size,string tone,BitmapSource cover){
            int[] rgb=RGB[Index(tone)];
            if(size<1 || size>256 || data.Length<24)throw new InvalidDataException(L.T("Неверный размер слоя папки."));
            byte[] pixels=null;
            if(cover!=null){
                var scaled=size==256?cover:new TransformedBitmap(cover,new ScaleTransform(size/256.0,size/256.0));
                var frame=new FormatConvertedBitmap(scaled,PixelFormats.Bgra32,null,0);
                if(frame.PixelWidth!=size || frame.PixelHeight!=size)throw new InvalidDataException(L.T("Ошибка масштабирования значка папки."));
                pixels=new byte[size*size*4];frame.CopyPixels(pixels,size*4,0);
            }
            if(data[0]==137 && data[1]==80 && data[2]==78 && data[3]==71){
                if(BitConverter.ToInt32(data,16)!=System.Net.IPAddress.HostToNetworkOrder(size) ||
                   BitConverter.ToInt32(data,20)!=System.Net.IPAddress.HostToNetworkOrder(size))
                    throw new InvalidDataException(L.T("Размер PNG не совпадает с размером слоя папки."));
                using(var stream=new MemoryStream(data))
                using(var output=new MemoryStream()){
                    if(pixels==null){
                        var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                        var frame=new FormatConvertedBitmap(decoder.Frames[0],PixelFormats.Bgra32,null,0);
                        pixels=new byte[size*size*4];
                        frame.CopyPixels(pixels,size*4,0);
                        TintAmber(pixels,0,size*size,rgb);
                    }
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4)));
                    png.Save(output);
                    return output.ToArray();
                }
            }
            // Uncompressed BGRA icon with a second 1-bit AND mask below the pixels.
            if(data.Length<40+4*size*size || BitConverter.ToInt32(data,0)!=40 ||
               BitConverter.ToInt32(data,4)!=size || BitConverter.ToInt32(data,8)!=2*size ||
               BitConverter.ToUInt16(data,12)!=1 || BitConverter.ToUInt16(data,14)!=32 ||
               BitConverter.ToInt32(data,16)!=0)throw new InvalidDataException(L.T("Неизвестный формат слоя папки Windows."));
            byte[] result=(byte[])data.Clone();
            if(pixels==null)TintAmber(result,40,size*size,rgb);
            else{
                // Windows DIB rows and the padded 1-bit AND mask are both bottom-up.
                int stride=size*4,mask=40+size*stride,maskStride=((size+31)/32)*4;
                if(result.Length!=mask+size*maskStride)throw new InvalidDataException(L.T("Неверный размер маски папки."));
                Array.Clear(result,mask,result.Length-mask);
                for(int y=0;y<size;y++){
                    int row=40+y*stride;
                    Array.Copy(pixels,(size-1-y)*stride,result,row,stride);
                    for(int x=0;x<size;x++)if(result[row+4*x+3]==0)
                        result[mask+y*maskStride+x/8]|=(byte)(128>>(x%8));
                }
            }
            return result;
        }
        static void TintAmber(byte[] pixels,int start,int count,int[] rgb){
            for(int i=start;i<start+4*count;i+=4){
                int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
                if(pixels[i+3]==0 || r<g || g<=b || r-b<8)continue;
                // Preserve the white component of the gradient and its shadow.
                int white=Math.Max(0,(b*255-r*24)/231);
                for(int c=0;c<3;c++)
                    pixels[i+c]=(byte)(white+((r-white)*rgb[2-c]+127)/255);
            }
        }
        internal static byte[] Gray(byte[] source){return Recolor(source,"gray");}
        static BitmapSource TintFrame(BitmapSource frame,string tone){
            if(tone=="blue"){frame.Freeze();return frame;}
            var rgb=RGB[Index(tone)];
            var f=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
            int width=f.PixelWidth,height=f.PixelHeight;
            if(width>256 || height>256)throw new IOException(L.T("Недопустимый размер значка."));
            var b=new byte[width*height*4];f.CopyPixels(b,width*4,0);
            for(int i=0;i<b.Length;i+=4){
                var l=(byte)((b[i]*18+b[i+1]*183+b[i+2]*55+128)>>8);
                if(tone=="gray"){b[i]=b[i+1]=b[i+2]=l;continue;}
                if(b[i]-b[i+2]<16 || b[i]<b[i+1]-12)continue;
                for(int k=0;k<3;k++){
                    int primary=rgb[2-k];
                    b[i+k]=(byte)(l<=146?primary*l/146:primary+(255-primary)*(l-146)/109);
                }
            }
            var picture=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,b,width*4);
            picture.Freeze();return picture;
        }
        internal static byte[] Recolor(byte[] source,string tone){
            if(tone=="blue")return source;
            using(var input=new MemoryStream(source))
            using(var output=new MemoryStream())
            using(var w=new BinaryWriter(output)){
                var decoder=new IconBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var frames=decoder.Frames;
                w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)frames.Count);
                int offset=6+16*frames.Count;
                foreach(var frame in frames){
                    int width=frame.PixelWidth,height=frame.PixelHeight;
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(TintFrame(frame,tone)));
                    long row=output.Position;output.Position=offset;png.Save(output);
                    int next=checked((int)output.Position);output.Position=row;
                    w.Write((byte)width);w.Write((byte)height);w.Write((ushort)0);
                    w.Write((ushort)1);w.Write((ushort)32);w.Write(next-offset);w.Write(offset);offset=next;
                }
                return output.ToArray();
            }
        }
        internal static BitmapSource Preview(string id,int size){
            return ColorPreview(id,size,"gray");
        }
        // The palette displays one frame, not a serialized multi-size ICO.
        // Cache only small, frozen previews of the built-in artwork.
        static readonly Dictionary<string,BitmapSource> previews=new Dictionary<string,BitmapSource>();
        internal static BitmapSource ColorPreview(string id,int size,string tone){
            string key=id+"|"+size+"|"+tone;
            BitmapSource image;
            lock(previews)if(previews.TryGetValue(key,out image))return image;
            image=FolderMarks.Personal(id)?FolderMarks.Paint(tone,id,size):TintFrame(Platform.AssetIcon(id,size),tone);
            lock(previews){
                if(previews.Count>=96)previews.Clear();
                previews[key]=image;
            }
            return image;
        }
        internal static bool MatchesTone(BitmapSource picture,string tone){
            if(tone=="gray")return IsGray(picture);
            if(tone=="blue")return ShellPreview.LooksBlue(picture);
            var target=RGB[Index(tone)];int span=target.Max()-target.Min();
            var bmp=new FormatConvertedBitmap(picture,PixelFormats.Bgra32,null,0);
            var pixels=new byte[bmp.PixelWidth*bmp.PixelHeight*4];bmp.CopyPixels(pixels,bmp.PixelWidth*4,0);
            int total=0,matching=0;
            for(int i=pixels.Length/8*4;i<pixels.Length;i+=4){
                if(pixels[i+3]<160)continue;
                int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
                int range=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b));if(range<26)continue;
                total++;
                if(Math.Abs((r-g)*span-(target[0]-target[1])*range)<.18*range*span &&
                   Math.Abs((g-b)*span-(target[1]-target[2])*range)<.18*range*span)matching++;
            }
            return total>20&&matching>total*.55;
        }
        internal static bool IsGray(BitmapSource picture){
            var bitmap=new FormatConvertedBitmap(picture,PixelFormats.Bgra32,null,0);
            var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
            int total=0,neutral=0;
            for(int i=pixels.Length/8*4;i<pixels.Length;i+=4){
                if(pixels[i+3]<160)continue;
                total++;
                if(Math.Abs(pixels[i]-pixels[i+1])<10 && Math.Abs(pixels[i+1]-pixels[i+2])<10)neutral++;
            }
            return total>80 && neutral>total*.86;
        }
    }
}

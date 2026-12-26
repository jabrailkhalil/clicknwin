using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal static class SpaceArt {
        static readonly Dictionary<string,DrawingImage> images=new Dictionary<string,DrawingImage>();
        static LinearGradientBrush Fade(string a,string b){
            return new LinearGradientBrush(((SolidColorBrush)Skin.Brush(a)).Color,((SolidColorBrush)Skin.Brush(b)).Color,72);
        }
        static void Shape(DrawingContext dc,Brush fill,string path){dc.DrawGeometry(fill,null,Geometry.Parse(path));}
        static DrawingImage Picture(string key){
            DrawingImage result;
            if(images.TryGetValue(key,out result))return result;
            var group=new DrawingGroup();
            using(var g=group.Open()){
                g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,32,32));
                var blue=Fade("#50E2FF","#0363DD");
                var navy=Fade("#237EF4","#1737AC");
                var white=Skin.Brush("#ECFAFF");
                if(key=="cleanup"){
                    // A mint bin, distinct from both the app package and the disk chart.
                    Shape(g,Fade("#5DF5C6","#088669"),"M 5,10 L 27,10 L 25,27 Q 24,30 21,30 L 11,30 Q 8,30 7,27 Z");
                    var edge=new Pen(Skin.Brush("#C9FFF4"),2.4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    g.DrawLine(edge,new Point(12,14),new Point(13,25));g.DrawLine(edge,new Point(20,14),new Point(19,25));
                    g.DrawRoundedRectangle(Skin.Brush("#00BE94"),null,new Rect(11,2,10,5),2,2);
                    g.DrawRoundedRectangle(Fade("#78FFD1","#04B390"),null,new Rect(2,5,28,4),2,2);
                }else if(key=="menu"){
                    g.DrawRoundedRectangle(Fade("#CB9CFF","#7034CA"),null,new Rect(2,3,28,26),5,5);
                    for(int i=0;i<3;i++){
                        g.DrawEllipse(white,null,new Point(8,9+i*7),1.6,1.6);
                        g.DrawRoundedRectangle(Brushes.White,null,new Rect(12,7.8+i*7,12,2.4),1.1,1.1);
                    }
                }else if(key=="drivers"){
                    var pin=new Pen(Skin.Brush("#F2AC36"),2.3){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    for(int i=0;i<4;i++){
                        double x=7+i*6;
                        g.DrawLine(pin,new Point(x,2),new Point(x,30));g.DrawLine(pin,new Point(2,x),new Point(30,x));
                    }
                    g.DrawRoundedRectangle(Fade("#FFCE5D","#D46C14"),null,new Rect(4,4,24,24),5,5);
                    g.DrawRoundedRectangle(Skin.Brush("#FFF2BE"),null,new Rect(9,9,14,14),3,3);
                    g.DrawRoundedRectangle(Skin.Brush("#CF7728"),null,new Rect(12,12,8,8),1.5,1.5);
                }else if(key=="disk"){
                    g.DrawRoundedRectangle(navy,null,new Rect(1,14,30,15),4,4);
                    Shape(g,Fade("#CDF6FF","#48A7FB"),"M 2,17 L 6,5 Q 6,3 10,3 L 22,3 Q 26,3 26,5 L 30,17 Z");
                    g.DrawRoundedRectangle(blue,null,new Rect(1,15,30,11),4,4);
                    g.DrawRoundedRectangle(white,null,new Rect(5,20,12,2),1,1);
                    g.DrawEllipse(Skin.Brush("#86FFBB"),null,new Point(25,21),2,2);
                }else if(key=="chart"){
                    g.DrawEllipse(navy,null,new Point(15,17),14,14);
                    Shape(g,blue,"M 14,3 A 14,14 0 0 0 3,24 L 14,17 Z");
                    Shape(g,Fade("#C2A0FF","#6944DF"),"M 17,1 A 14,14 0 0 1 31,15 L 17,15 Z");
                    g.DrawEllipse(Skin.Brush("#DDF7FF"),null,new Point(15,17),5,5);
                }else if(key=="search"){
                    // A distinct lower-left grip remains legible even in a 16 px shell image.
                    var handle=new Pen(Fade("#007CFF","#123DC2"),6.2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    g.DrawLine(handle,new Point(4.5,27.5),new Point(12.5,19.5));
                    g.DrawEllipse(Fade("#B1F7FF","#43BFFF"),new Pen(Fade("#13C5FF","#0248D4"),4.7),new Point(19.2,12.7),9.35,9.35);
                    Shape(g,Skin.Brush("#A8FFFFFF"),"M 14,12 Q 14.5,7.3 19.8,7.4 Q 21,7.8 20,9 Q 16.9,9.4 15.6,12.6 Q 14.9,13.3 14,12 Z");
                }else if(key=="music"||key=="taskbar"||key=="uninstall"){
                    // Native vector artwork down to 16 px. Leave optical padding for the taskbar.
                    var glaze=new LinearGradientBrush{StartPoint=new Point(.12,0),EndPoint=new Point(.76,1)};
                    glaze.GradientStops.Add(new GradientStop(Color.FromRgb(14,202,255),0));
                    glaze.GradientStops.Add(new GradientStop(Color.FromRgb(0,104,248),.51));
                    glaze.GradientStops.Add(new GradientStop(Color.FromRgb(44,40,208),1));
                    if(key=="music")glaze=Fade("#FF8985","#CD175E");
                    if(key=="uninstall")glaze=Fade("#FFBD59","#F25628");
                    if(key=="taskbar")glaze=Fade("#59E8CB","#037D86");
                    g.DrawRoundedRectangle(glaze,null,new Rect(1,1,30,30),8.5,8.5);
                    Shape(g,Skin.Brush("#27001B83"),"M 1,20 Q 15,28 31,8 L 31,22 Q 31,31 22,31 L 10,31 Q 1,31 1,22 Z");
                    var line=new Pen(Brushes.White,3.2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    if(key=="uninstall"){
                        Shape(g,Skin.Brush("#FFF5D4"),"M 5,10 L 15,5 L 25,10 L 15,15 Z");
                        Shape(g,Brushes.White,"M 5,11.8 L 14,16.3 L 14,26 L 5,21.5 Z");
                        Shape(g,Skin.Brush("#ACFFFFFF"),"M 16,16.3 L 25,11.8 L 25,21.5 L 16,26 Z");
                        g.DrawEllipse(Skin.Brush("#B02F11"),null,new Point(22.5,22),7,7);
                        g.DrawLine(new Pen(Brushes.White,2.4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},new Point(19,22),new Point(26,22));
                    }else if(key=="music"){
                        int[] bars={3,10,17,8,4};
                        for(int i=0;i<5;i++){
                            double h=bars[i]/2.0;
                            g.DrawLine(line,new Point(6.6+i*4.7,16-h),new Point(6.6+i*4.7,16+h));
                        }
                    }else{
                        g.DrawRoundedRectangle(Skin.Brush("#57FFFFFF"),null,new Rect(5,7,22,18),3,3);
                        g.DrawRoundedRectangle(Brushes.White,null,new Rect(5,18,22,7),2.6,2.6);
                        for(int i=0;i<3;i++)g.DrawRoundedRectangle(navy,null,new Rect(10+i*4.5,20,3,3),.9,.9);
                    }
                }else if(key=="folder"){
                    Shape(g,navy,"M 1,8 Q 1,4 5,4 L 11,4 Q 13,4 16,8 L 27,8 Q 31,8 31,12 L 31,23 Q 31,27 27,27 L 5,27 Q 1,27 1,23 Z");
                    g.DrawRoundedRectangle(white,null,new Rect(3,10,26,12),2,2);
                    Shape(g,blue,"M 1,15 Q 1,12 5,12 L 12,12 Q 14,12 16,10 L 28,10 Q 31,10 31,13 L 31,24 Q 31,28 27,28 L 5,28 Q 1,28 1,24 Z");
                }else{
                    var tint=key=="pdf"?Fade("#FF8073","#D51F38"):key=="word"?Fade("#62B9FF","#2156D2"):key=="media"?Fade("#FF87AB","#C3387B"):key=="archive"?Fade("#FFCB54","#E67C25"):
                        key=="image"?Fade("#52E4D4","#008F95"):key=="code"?Fade("#BF99FF","#7245E0"):blue;
                    Shape(g,tint,"M 5,5 Q 5,2 8,2 L 19,2 L 27,10 L 27,27 Q 27,30 24,30 L 8,30 Q 5,30 5,27 Z");
                    Shape(g,Skin.Brush("#BFFFFFFF"),"M 19,2 L 19,8 Q 19,10 21,10 L 27,10 Z");
                    if(key=="media")Shape(g,white,"M 13,13 L 22,19 L 13,25 Z");
                    else if(key=="image")Shape(g,white,"M 8,24 L 14,15 L 18,21 L 21,18 L 25,24 Z");
                    else if(key=="archive")for(int i=0;i<5;i++)g.DrawRectangle(white,null,new Rect(12+i%2*3,5+i*4,4,3));
                    else if(key=="code")Shape(g,white,"M 14,13 L 8,19 L 14,25 L 14,21 L 12,19 L 14,17 Z M 18,13 L 24,19 L 18,25 L 18,21 L 20,19 L 18,17 Z");
                    else for(int i=0;i<3;i++)g.DrawRoundedRectangle(white,null,new Rect(10,14+4*i,i==2?7:12,2),1,1);
                }
            }
            result=new DrawingImage(group);result.Freeze();images.Add(key,result);return result;
        }
        internal static Image Icon(string key,int size){
            return new Image{Source=Picture(key),Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        }
        internal static Image Item(SpaceEntry e,int size){
            return Item(e.Name,e.Folder!=null,size);
        }
        internal static Image Item(string name,bool folder,int size){
            if(folder)return Icon("folder",size);
            int i=name.LastIndexOf('.');
            switch(i<0?"":name.Substring(i).ToLowerInvariant()){
                case ".pdf":return Icon("pdf",size);
                case ".doc":case ".docx":return Icon("word",size);
                case ".jpg":case ".png":case ".jpeg":case ".gif":case ".webp":case ".svg":return Icon("image",size);
                case ".7z":case ".zip":case ".rar":case ".gz":case ".tar":return Icon("archive",size);
                case ".mp3":case ".mkv":case ".mp4":case ".wav":case ".mov":case ".avi":return Icon("media",size);
                case ".js":case ".cs":case ".py":case ".html":case ".xml":case ".json":case ".exe":return Icon("code",size);
                default:return Icon("file",size);
            }
        }
        internal static ImageSource UninstallerIcon {get{return Picture("uninstall");}}
        internal static ImageSource SearchIcon {get{return Picture("search");}}
        internal static byte[] ShortcutIcon(){return IconBytes("search");}
        internal static byte[] IconBytes(string glyph){
            int[] sizes={16,20,24,32,40,48,64,128,256};
            using(var mem=new MemoryStream())
            using(var writer=new BinaryWriter(mem)){
                writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);
                int offset=6+16*sizes.Length;
                for(int i=0;i<sizes.Length;i++){
                    int px=sizes[i];var v=new DrawingVisual();
                    using(var dc=v.RenderOpen())dc.DrawImage(Picture(glyph),new Rect(0,0,px,px));
                    var bitmap=new RenderTargetBitmap(px,px,96,96,PixelFormats.Pbgra32);bitmap.Render(v);
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
                    var data=new MemoryStream();png.Save(data);
                    mem.Position=6+i*16;writer.Write((byte)px);writer.Write((byte)px);writer.Write((short)0);
                    writer.Write((short)1);writer.Write((short)32);writer.Write((int)data.Length);writer.Write(offset);
                    mem.Position=offset;data.WriteTo(mem);offset+=(int)data.Length;data.Dispose();
                }
                return mem.ToArray();
            }
        }
    }
}

using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using G=System.Windows.Media;

namespace Clicknwin {
    // Shared vector paths for cursors and folder emblems.
    internal static class VectorArt {
        internal static GraphicsPath Outline(string data){
            var path=new GraphicsPath(FillMode.Alternate);
            foreach(var f in G.Geometry.Parse(data).GetFlattenedPathGeometry(.042,G.ToleranceType.Absolute).Figures){
                var last=f.StartPoint;path.StartFigure();
                Action<System.Windows.Point> line=next=>{
                    path.AddLine((float)last.X,(float)last.Y,(float)next.X,(float)next.Y);
                    last=next;
                };
                foreach(var piece in f.Segments){
                    var lines=piece as G.PolyLineSegment;
                    if(lines!=null)foreach(var p in lines.Points)line(p);
                    else line(((G.LineSegment)piece).Point);
                }
                if(f.IsClosed)path.CloseFigure();
            }
            return path;
        }
    }

    // All coordinates are in a 32-unit design space. The drawings are local
    // vector paths, independent of installed themes, fonts and other software.
    internal static class CursorArt {
        internal static readonly string[] Names={
            "Ink","Slice","Kite","Dart","Arc","Needle","Paper","Wing","Loop","Pulse","Chester","Doc","Contour"
        };
        internal static string Id(int n){return "cn-"+Names[n].ToLowerInvariant();}
        internal static int Find(string id){
            for(int i=0;i<Names.Length;i++)if(Id(i)==id)return i;
            return -1;
        }
        // Windows picks the frame closest to its per-monitor cursor extent.
        // Store every style size at each stock resolution. The visible shape,
        // not the bitmap extent, determines how large the pointer will look.
        static readonly int[] Extents={32,48,64,96,128};
        internal const int Arc=4,Contour=12;
        internal const int Regular=48;
        // A path is flattened at subpixel tolerance before rasterization.
        // Using GDI+ for the pixel buffer lets Apply work off the UI thread.
        sealed class Drawing {
            readonly Graphics canvas;
            internal float X=16,Y=16;
            readonly float rimWidth;
            internal Drawing(Graphics canvas,float factor){
                this.canvas=canvas;
                // Keep a visible rim around even the smallest pointer on low-DPI panels.
                rimWidth=Math.Max(2.82f,2.15f/factor);
            }
            static Pen Stroke(Color tone,float thickness){
                return new Pen(tone,thickness){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            }
            void Shape(string path){
                using(var shape=VectorArt.Outline(path))using(var rim=Stroke(Color.White,rimWidth)){
                    canvas.DrawPath(rim,shape);
                    canvas.FillPath(Brushes.Black,shape);
                }
            }
            void White(string path,float w=1.6f){
                using(var shape=VectorArt.Outline(path))using(var pen=Stroke(Color.White,w))canvas.DrawPath(pen,shape);
            }
            void Line(string path,float w=2.3f){
                using(var shape=VectorArt.Outline(path))using(var rim=Stroke(Color.White,w+rimWidth))using(var ink=Stroke(Color.Black,w)){
                    canvas.DrawPath(rim,shape);canvas.DrawPath(ink,shape);
                }
            }
            void Dot(float x,float y,float r,bool white=true){
                canvas.FillEllipse(white?Brushes.White:Brushes.Black,x-r,y-r,2*r,2*r);
            }
            void Pointer(int n){
                X=3;Y=3;
                switch(n){
                    case 0: // Rounded, balanced stem.
                        Shape("M3 4 Q3 2 4.7 3.4 L24 18 Q26 20 23 20 L16.5 20 20.5 27 Q20.9 28 20 28.5 L17 30 Q16 30 15.5 29 L11 22 5 27 Q3 28.5 3 26 Z");break;
                    case 1: // Low-profile wedge with a diagonal cut.
                        Shape("M3 3 L29 16 15 18.5 9 29 Z");break;
                    case 2:
                        Shape("M3 3 L29 13 19 18 13 29 Z");
                        White("M9 9 L19 18",1.3f);break;
                    case 3: // Split tail.
                        Shape("M3 3 L29 23 16 20 12 29 Z");
                        White("M8 9 L16 20",1.35f);break;
                    case Arc: // A short, smooth arrow with a rounded tip and a scooped trailing edge.
                        Shape("M5.6 4.85 C5.6 2.6 7.25 2.05 8.8 3.5 L24.55 19.2 C26.1 20.7 25.55 22.45 23.2 22.55 C16.45 22.85 13.85 24.9 9.3 28.5 Q5.6 31.3 5.6 26.75 Z");
                        X=6.1f;Y=3.75f;break;
                    case 5: // Slender technical pointer.
                        Shape("M3 3 L20 12 14 14 27 27 25 29 12 16 9 22 Z");break;
                    case 6: // Folded paper plane.
                        Shape("M3 3 L29 11 19 16 17 24 13 20 7 28 Z");
                        White("M8 8 L18.7 16 13 20",1.45f);break;
                    case 7: // Swept wing.
                        Shape("M3 3 Q16 5 29 18 L18 17 25 25 14 21 10 29 Q10 15 3 3 Z");break;
                    case 8: // Hollow ring.
                        Shape("M3 3 L21 10 C32 15 29 28 19 28 Q12 28 9 20 Z M18 14 A5 5 0 1 0 18.01 14 Z");break;
                    case 9:
                        Shape("M3 3 L26 19 16 19 20 26 16 28 11 20 4 26 Z");
                        White("M6 15 H9 L11 11 13 17 15 14 H18",1.4f);break;
                    case 10: // Chester, two pointed ears and a small muzzle.
                        Shape("M3 3 L18 10 11 12 9 19 Z");
                        Shape("M11 19 L11 12 Q11 10 13 11 L17 15 Q20 14 23 15 L27 11 Q29 10 29 12 L29 19 C32 26 26 29 20 29 C13 29 8 26 11 19 Z");
                        Dot(15.7f,21,1.35f);Dot(24.4f,21,1.35f);
                        White("M18 24 Q19 25.5 20 24 Q21 25.5 22 24",1.2f);break;
                    case Contour:
                        // Dark rounded pointer with a crisp white rim, anchored
                        // at the same tip as the compact W11 dark pointer.
                        Shape("M5 5 C5 2.1 7.1 1.9 9 3.6 L25.2 18.6 Q28 21.6 24.4 22.8 C17.4 23.9 14.2 25.1 9 29.2 Q5 32.3 5 27.8 Z");
                        X=5.9f;Y=3.8f;break;
                    case 11: // Doc, antenna and rounded visor.
                        Shape("M3 3 L19 10 11 12 8 19 Z");
                        Line("M21 12 V16",1.8f);Dot(21,11,2.6f);Dot(21,11,1.5f,false);
                        Shape("M16 16 H25 Q30 16 30 22 Q30 28 25 28 H16 Q11 28 11 22 Q11 16 16 16 Z");
                        White("M17 21 V23 M24 21 V23",2.4f);break;
                    default:throw new ArgumentOutOfRangeException();
                }
            }
            void Hand(){
                X=12;Y=3;
                Shape("M10 17 V5.4 C10 2 14.5 2 14.5 5.4 V12 C15 9 19 9 19 12 V13 C19.5 10 23.5 11 23.5 14 V15 C24 12.5 28 13.5 28 16.5 V20 Q28 24 25 29 H12 Q11 25 4 18 C1 15 5 12 8 15 Z");
                White("M14.5 12 V16 M19 13 V16 M23.5 15 V17",1.1f);
            }
            void Resize(float angle){
                canvas.TranslateTransform(16,16);canvas.RotateTransform(angle);canvas.TranslateTransform(-16,-16);
                Shape("M16 2 L23 10 H18 V22 H23 L16 30 9 22 H14 V10 H9 Z");
            }
            void Mini(int style,bool hand){
                var save=canvas.Save();
                canvas.TranslateTransform(.7f,.7f);canvas.ScaleTransform(.69f,.69f);
                if(hand)Hand();else Pointer(style);
                X=.7f+X*.69f;Y=.7f+Y*.69f;
                canvas.Restore(save);
            }
            internal void Draw(int style,int role){
                switch(role){
                    case 0:Pointer(style);break;
                    case 1:Mini(style,false);Line("M20 7 C20 2.4 29 2.4 29 7 C29 10 24.5 9.5 24.5 12",2.55f);
                        Dot(24.5f,16.3f,2.8f);Dot(24.5f,16.3f,1.55f,false);break;
                    case 2:Mini(style,false);Line("M28.2 11 A5.6 5.6 0 1 1 24.5 3.3",3.2f);break;
                    case 3:
                        Shape("M6 4 H26 Q26 11 19 16 Q26 21 26 28 H6 Q6 21 13 16 Q6 11 6 4 Z");
                        White("M10 9 H22 M10 24 L16 20 22 24",1.8f);break;
                    case 4:Line("M16 3 V29 M3 16 H29",1.55f);break;
                    case 5:Line("M10 4 H22 M16 4 V28 M10 28 H22",2.3f);break;
                    case 6:X=3;Y=29;Shape("M3 29 L6 20 22 4 Q24 2 26 4 L28 6 Q30 8 28 10 L12 26 Z");White("M7 20 L12 25 M20 7 L25 12",1.65f);break;
                    case 7:Line("M16 4 A12 12 0 1 1 15.99 4 Z M7.5 7.5 L24.5 24.5",3.8f);break;
                    case 8:Resize(0);break;
                    case 9:Resize(90);break;
                    case 10:Resize(-45);break;
                    case 11:Resize(45);break;
                    case 12:Shape("M16 2 L21 8 H17.5 V14.5 H24 V11 L30 16 24 21 V17.5 H17.5 V24 H21 L16 30 11 24 H14.5 V17.5 H8 V21 L2 16 8 11 V14.5 H14.5 V8 H11 Z");break;
                    case 13:Y=3;Shape("M16 3 L27 16 H19 V29 H13 V16 H5 Z");break;
                    case 14:Hand();break;
                    case 15:Mini(style,true);Shape("M17 27 Q17 20 23.5 20 Q30 20 30 27 V28 H17 Z");
                        Dot(23.5f,15.8f,5.25f);Dot(23.5f,15.8f,4,false);break;
                    case 16:Mini(style,true);Shape("M24 29 Q18 23 18 19 A6 6 0 0 1 30 19 Q30 23 24 29 Z");Dot(24,19,2.55f);break;
                    default:throw new ArgumentOutOfRangeException();
                }
            }
        }
        sealed class Frame {
            internal int Size;
            internal ushort X,Y;
            internal byte[] Dib;
        }
        static Frame Render(int style,int role,int step,int size){
            if(style<0||style>=Names.Length||role<0||role>=17||(step!=32&&step!=48&&step!=64)||size<16||size>128)
                throw new ArgumentOutOfRangeException();
            int samples=size<=32?5:size<=48?4:size<=64?3:2;
            int wide=size*samples;
            float fraction=step==32?.485f:step==48?.68f:.947f;
            float inset=16*(1-fraction);
            bool crisp=style==Contour&&role==0;
            if(crisp){fraction=step==32?.49f:step==48?.635f:.84f;inset=step==32?9.1f:step==48?7.4f:3.4f;}
            float left=crisp?-.4f:inset;
            var raw=new byte[wide*wide*4];
            float scale=size/32f;
            Drawing drawing;
            using(var bitmap=new Bitmap(wide,wide,PixelFormat.Format32bppPArgb)){
                using(var canvas=Graphics.FromImage(bitmap)){
                    canvas.SmoothingMode=SmoothingMode.AntiAlias;canvas.PixelOffsetMode=PixelOffsetMode.Half;
                    canvas.ScaleTransform(scale*samples,scale*samples);
                    canvas.TranslateTransform(left,inset);canvas.ScaleTransform(fraction,fraction);
                    drawing=new Drawing(canvas,scale*fraction);drawing.Draw(style,role);
                }
                var bits=bitmap.LockBits(new Rectangle(0,0,wide,wide),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                try{Marshal.Copy(bits.Scan0,raw,0,raw.Length);}finally{bitmap.UnlockBits(bits);}
            }
            int stride=((size+31)/32)*4;
            int colorBytes=size*size*4;
            byte[] pixels=new byte[colorBytes+stride*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                int a=0,light=0;
                for(int yy=0;yy<samples;yy++){
                    int src=((y*samples+yy)*wide+x*samples)*4;
                    for(int xx=0;xx<samples;xx++,src+=4){light+=raw[src];a+=raw[src+3];}
                }
                int row=size-1-y;
                int dest=(row*size+x)*4;
                // DIB rows are bottom up with straight-alpha BGRA. Use a
                // DWORD-aligned, one-bit AND mask as well as an alpha plane.
                int alpha=(a+samples*samples/2)/(samples*samples);
                if(alpha==0)pixels[colorBytes+row*stride+(x>>3)]|=(byte)(128>>(x&7));
                else{
                    pixels[dest]=pixels[dest+1]=pixels[dest+2]=(byte)Math.Min(255,(light*255+a/2)/a);
                    pixels[dest+3]=(byte)alpha;
                }
            }
            using(var buffer=new MemoryStream())using(var w=new BinaryWriter(buffer)){
                w.Write(40);w.Write(size);w.Write(2*size);w.Write((ushort)1);w.Write((ushort)32);
                w.Write(0);w.Write(pixels.Length);w.Write(0);w.Write(0);w.Write(0);w.Write(0);
                w.Write(pixels);w.Flush();
                return new Frame{Size=size,Dib=buffer.ToArray(),
                    X=(ushort)Math.Floor((left+drawing.X*fraction)*scale),
                    Y=(ushort)Math.Floor((inset+drawing.Y*fraction)*scale)};
            }
        }
        static byte[] Encode(Frame[] frames,bool icon){
            using(var buffer=new MemoryStream())using(var w=new BinaryWriter(buffer)){
                w.Write((ushort)0);w.Write((ushort)(icon?1:2));w.Write((ushort)frames.Length);
                int offset=6+frames.Length*16;
                foreach(var f in frames){
                    w.Write((byte)f.Size);w.Write((byte)f.Size);w.Write((ushort)0);
                    w.Write(icon?(ushort)1:f.X);w.Write(icon?(ushort)32:f.Y);
                    w.Write(f.Dib.Length);w.Write(offset);
                    offset+=f.Dib.Length;
                }
                foreach(var f in frames)w.Write(f.Dib);
                w.Flush();
                return buffer.ToArray();
            }
        }
        internal static byte[] Preview(int style,int role,int step,int extent){
            return Encode(new[]{Render(style,role,step,extent)},true);
        }
        internal static byte[] Build(int style,int role,int size){
            return Encode(Array.ConvertAll(Extents,extent=>Render(style,role,size,extent)),false);
        }
    }
}

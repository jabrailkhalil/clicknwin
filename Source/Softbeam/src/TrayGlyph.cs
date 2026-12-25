using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Softbeam
{
    // Same palette and luminosity mapping as ClickNWin's ShortcutArt. Work on
    // the frame drawn for this size, so the 16 px tray glyph stays legible.
    internal static class TrayGlyph
    {
        internal static readonly string[] Names={"default","blue","mint","violet","rose","amber","gray","white"};
        static readonly int[][] Colors={
            new[]{25,174,246},new[]{25,194,139},new[]{144,106,244},
            new[]{239,83,145},new[]{239,149,32},new[]{156,156,156}
        };

        internal static bool Valid(string tone) { return Array.IndexOf(Names,tone)>=0; }

        internal static string FromLegacy(string directory)
        {
            try
            {
                string path=Path.Combine(directory,"selected.txt");
                var old=new FileInfo(path);
                if (old.Exists && old.Length<=16 && (old.Attributes&FileAttributes.ReparsePoint)==0)
                {
                    string value=File.ReadAllText(path).Trim();
                    if (Valid(value)) return value;
                }
            }
            catch (IOException) {}
            catch (UnauthorizedAccessException) {}
            return "default";
        }

        internal static BitmapSource Render(BitmapFrame mark,string tone,int target)
        {
            var frame=mark.Decoder.Frames.OrderBy(f=>Math.Abs(f.PixelWidth-target)).First();
            if (!Valid(tone) || tone=="default") return frame;
            int size=frame.PixelWidth;
            if (tone=="white") return Outline(size);
            var image=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
            var bytes=new byte[size*size*4];image.CopyPixels(bytes,size*4,0);
            int[] rgb=Colors[Array.IndexOf(Names,tone)-1];
            for(int i=0;i<bytes.Length;i+=4){
                if(bytes[i+3]==0)continue;
                int low=Math.Min(bytes[i],Math.Min(bytes[i+1],bytes[i+2])),high=Math.Max(bytes[i],Math.Max(bytes[i+1],bytes[i+2]));
                int y=(bytes[i]*18+bytes[i+1]*183+bytes[i+2]*55+128)>>8;
                int light=(y*2+high+low)/4;
                for(int channel=0;channel<3;channel++){
                    int value=rgb[2-channel];
                    bytes[i+channel]=(byte)(tone=="gray"?y:light<=136?value*light/136:value+(255-value)*(light-136)/119);
                }
            }
            var output=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,bytes,size*4);output.Freeze();return output;
        }
        // Draw the same sunrise as tools/Icon.cs with one stroke per ray. Edge
        // detection produced duplicate strokes which merged at tray sizes.
        static BitmapSource Outline(int size)
        {
            var visual=new DrawingVisual();
            var sunrise=Geometry.Parse("M19,39 A13,13 0 0 1 45,39 M15,45 L49,45");
            double line=Math.Max(3.2,70.0/size);
            using (var dc=visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(size/64.0,size/64.0));
                var shadow=new Pen(new SolidColorBrush(Color.FromArgb(172,18,24,33)),line+Math.Max(2.6,80.0/size));
                foreach (var pen in new[]{ shadow,new Pen(Brushes.White,line) })
                {
                    pen.StartLineCap=pen.EndLineCap=PenLineCap.Round;
                    dc.DrawRoundedRectangle(null,pen,new System.Windows.Rect(5,5,54,54),13,13);
                    dc.DrawGeometry(null,pen,sunrise);
                    for (int i=-2;i<=2;i++)
                    {
                        double angle=i*Math.PI/4.8;
                        double x=Math.Sin(angle),y=-Math.Cos(angle);
                        dc.DrawLine(pen,new System.Windows.Point(32+19*x,39+19*y),new System.Windows.Point(32+23*x,39+23*y));
                    }
                }
                dc.Pop();
            }
            var output=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
            output.Render(visual);
            output.Freeze();
            return output;
        }
    }
}

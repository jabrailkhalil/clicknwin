using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D=System.Drawing;

namespace Clicknwin {
    // All symbols are drawn locally. Keep a separate .ico for each choice so Explorer
    // can cache two folders with the same base colour and different artwork.
    internal static class FolderMarks {
        internal static readonly string[] Ids={"","star","heart","work","school","code","terminal","photo","film","music","game","cloud","book","done","lock","bolt",
            "desktop","documents","downloads","pictures","videos","archive","tools","brush","mail","clock","finance","travel","globe","box","calendar","shield"};
        internal static bool Personal(string id){
            switch(id){
                case "desktop":case "documents":case "downloads":case "pictures":case "music":case "videos":return true;
                default:return false;
            }
        }
        internal static string Name(string id){
            switch(id){
                case "":return L.S("Без эмблемы","Original","原始图标");
                case "star":return L.S("Избранное","Favorites","收藏");
                case "heart":return L.S("Личное","Personal","个人");
                case "work":return L.S("Работа","Work","工作");
                case "school":return L.S("Учёба","School","学习");
                case "code":return L.S("Код","Code","代码");
                case "terminal":return L.S("Терминал","Terminal","终端");
                case "photo":return L.S("Фото","Photos","照片");
                case "film":return L.S("Видео","Video","视频");
                case "music":return L.S("Музыка","Music","音乐");
                case "game":return L.S("Игры","Games","游戏");
                case "cloud":return L.S("Облако","Cloud","云端");
                case "book":return L.S("Книги","Books","书籍");
                case "done":return L.S("Готово","Done","完成");
                case "lock":return L.S("Замок","Lock","锁");
                case "bolt":return L.S("Молния","Lightning","闪电");
                case "desktop":return L.S("Рабочий стол","Desktop","桌面");
                case "documents":return L.S("Документы","Documents","文档");
                case "downloads":return L.S("Загрузки","Downloads","下载");
                case "pictures":return L.S("Изображения","Pictures","图片");
                case "videos":return L.S("Видеокамера","Video camera","摄像机");
                case "archive":return L.S("Архив","Archive","归档");
                case "tools":return L.S("Инструменты","Tools","工具");
                case "brush":return L.S("Дизайн","Design","设计");
                case "mail":return L.S("Почта","Mail","邮件");
                case "clock":return L.S("Недавние","Recent","最近");
                case "finance":return L.S("Финансы","Finance","财务");
                case "travel":return L.S("Поездки","Travel","旅行");
                case "globe":return L.S("Интернет","Internet","互联网");
                case "box":return L.S("Пакеты","Packages","软件包");
                case "calendar":return L.S("Календарь","Calendar","日历");
                case "shield":return L.S("Защита","Protection","保护");
                default:throw new ArgumentException("mark");
            }
        }
        // 24-unit symbols with no font or external image dependency. Holes use even-odd fill.
        static string Shape(string id){
            switch(id){
                case "star":return "M12,0 L15.6,7.4 24,8.5 18,14.4 19.5,23 12,19 4.5,23 6,14.4 0,8.5 8.4,7.4 Z";
                case "heart":return "M12 22 C9 19 0 14 0 7.5 C0 1 8 0 12 5 C16 0 24 1 24 7.5 C24 14 15 19 12 22 Z";
                case "work":return "M1 6H7V4Q7 2 9 2H15Q17 2 17 4V6H23Q24 6 24 8V12H14V10H10V12H0V8Q0 6 1 6Z M9 6H15V4H9Z M0 14H10V16H14V14H24V20Q24 22 22 22H2Q0 22 0 20Z";
                case "school":return "M0 8L12 2L24 8L12 14Z M4 12.5L12 16.5L20 12.5V18Q12 24 4 18Z M22 11L24 10V19H22Z";
                case "code":return "M6 5L8 7L3 12L8 17L6 19L-1 12Z M18 5L25 12L18 19L16 17L21 12L16 7Z M13 2H16L11 22H8Z";
                case "terminal":return "M3 2H21Q24 2 24 5V19Q24 22 21 22H3Q0 22 0 19V5Q0 2 3 2Z M5 6L3 8L7 12L3 16L5 18L11 12Z M12 15H20V18H12Z";
                case "photo":return "M2 5H6L8 2H16L18 5H22Q24 5 24 7V19Q24 21 22 21H2Q0 21 0 19V7Q0 5 2 5Z M6 13A6 6 0 1 0 18 13A6 6 0 1 0 6 13Z M9 13A3 3 0 1 0 15 13A3 3 0 1 0 9 13Z";
                case "film":return "M4 3H20Q24 3 24 7V17Q24 21 20 21H4Q0 21 0 17V7Q0 3 4 3Z M9 7L17 12L9 17Z";
                case "music":return "M6 5L22 1V16C22 21 14 22 14 17C14 14 17 13 19 13V7L9 9.5V19C9 24 1 25 1 20C1 17 4 16 6 16Z";
                case "game":return "M7 4Q12 6 17 4Q22 3 24 17Q24 24 17 17H7Q0 24 0 17Q2 3 7 4Z M6 8V10H4V12H6V14H8V12H10V10H8V8Z M14 12A1.5 1.5 0 1 0 17 12A1.5 1.5 0 1 0 14 12Z M18 9A1.5 1.5 0 1 0 21 9A1.5 1.5 0 1 0 18 9Z";
                case "cloud":return "M5 20C-2 20 -2 10 5 10C5 1 18 1 19 10C26 10 26 20 19 20Z";
                case "book":return "M0 4Q6 2 11 6V22Q6 18 0 20Z M13 6Q18 2 24 4V20Q18 18 13 22Z";
                case "done":return "M0 12L4 8L10 14L20 3L24 7L10 22Z";
                case "lock":return "M5 10V7C5 -2 19 -2 19 7V10H20Q22 10 22 12V21Q22 23 20 23H4Q2 23 2 21V12Q2 10 4 10Z M8 10H16V7C16 2 8 2 8 7Z M10.5 14H13.5V19H10.5Z";
                case "bolt":return "M14 0L3 14H10L8 24L21 9H14L17 0Z";
                case "desktop":return "M2 2H22Q24 2 24 4V17Q24 19 22 19H14V21H18V23H6V21H10V19H2Q0 19 0 17V4Q0 2 2 2Z M3 5H21V15H3Z";
                case "documents":return "M5 0H14L21 7V22Q21 24 19 24H5Q3 24 3 22V2Q3 0 5 0Z M13 2V8H19Z M6 11H17V13H6Z M6 16H15V18H6Z";
                case "downloads":return "M10 0H14V12L19 7L22 10L12 20L2 10L5 7L10 12Z M1 21H23V24H1Z";
                case "pictures":return "M3 2H21Q24 2 24 5V19Q24 22 21 22H3Q0 22 0 19V5Q0 2 3 2Z M3 5V17L8 12L11 15L16 9L21 14V5Z M6 9A2 2 0 1 1 10 9A2 2 0 1 1 6 9Z";
                case "videos":return "M3 3H14Q17 3 17 6V18Q17 21 14 21H3Q0 21 0 18V6Q0 3 3 3Z M19 9L24 5V19L19 15Z";
                case "archive":return "M1 1H23Q24 1 24 2V7H0V2Q0 1 1 1Z M2 9H22V20Q22 23 19 23H5Q2 23 2 20Z M8 12V15H16V12Z";
                case "tools":return "M23 5A7.5 7.5 0 0 1 14 14L6 22A3 3 0 1 1 2 18L10 10A7.5 7.5 0 0 1 19 1L14 6L18 10Z M3.1 20A1.1 1.1 0 1 0 5.3 20A1.1 1.1 0 1 0 3.1 20Z";
                case "brush":return "M7 14L19 1C22 -2 26 2 23 5L11 17Z M5 15C10 14 12 20 7 22Q4 24 0 23Q3 21 2 19Q2 16 5 15Z";
                case "mail":return "M2 3H22Q24 3 24 5L12 13L0 5Q0 3 2 3Z M0 8L12 16L24 8V19Q24 21 22 21H2Q0 21 0 19Z";
                case "clock":return "M0 12A12 12 0 1 1 24 12A12 12 0 1 1 0 12Z M10 4H13V11L18 14L16 17L10 13Z";
                case "finance":return "M3 3H21Q24 3 24 6V8H14Q10 8 10 12T14 16H24V18Q24 21 21 21H3Q0 21 0 18V6Q0 3 3 3Z M14 10H24V14H14A2 2 0 0 1 14 10Z";
                case "travel":return "M22 0C24 0 25 2 23 4L17 10L20 20L17 22L12 14L7 19L7 23L5 24L3 21L0 19L1 17L5 17L10 12L2 7L4 4L14 7L20 1Z";
                case "globe":return "M0 12A12 12 0 1 0 24 12A12 12 0 1 0 0 12Z M2.6 10.7Q3 5 8 3Q6 6 6 10.7Z M2.6 13.3H6Q6 18 8 21Q3 19 2.6 13.3Z M21.4 10.7Q21 5 16 3Q18 6 18 10.7Z M21.4 13.3H18Q18 18 16 21Q21 19 21.4 13.3Z M8.7 10.7Q12 -6 15.3 10.7Z M8.7 13.3Q12 30 15.3 13.3Z";
                case "box":return "M12 0L23 5.5L12 11L1 5.5Z M1 8L11 13V24L1 18.5Z M23 8L13 13V24L23 18.5Z";
                case "calendar":return "M3 3H5V0H8V3H16V0H19V3H21Q23 3 23 5V21Q23 23 21 23H3Q1 23 1 21V5Q1 3 3 3Z M4 9H20V20H4Z M6 11H9V14H6Z M11 11H14V14H11Z M6 16H9V19H6Z";
                case "shield":return "M12 0Q18 4 22 4V10Q22 19 12 24Q2 19 2 10V4Q6 4 12 0Z M12 4Q16 6.5 19 6.5V10Q19 17 12 20Z";
                default:throw new ArgumentException("mark");
            }
        }
        static readonly Dictionary<string,BitmapSource> Layers=new Dictionary<string,BitmapSource>();
        static BitmapSource Layer(string tone){
            lock(Layers){
                BitmapSource b;
                if(!Layers.TryGetValue(tone,out b)){
                    b=IconPalette.FilledFolder(Platform.Resource("folder.ico"),tone);
                    Layers.Add(tone,b);
                }
                return b;
            }
        }
        internal static BitmapSource Paint(string tone,string mark,int size){
            // RenderTargetBitmap can produce fully transparent frames on a
            // software-only desktop. Scale with WIC and draw into the same
            // premultiplied pixel buffer for both the picker and the ICO.
            if(size<1||size>256)throw new ArgumentOutOfRangeException("size");
            BitmapSource layer=Layer(tone);
            if(size!=256)layer=new TransformedBitmap(layer,new ScaleTransform(size/256.0,size/256.0));
            int stride=size*4;
            var pixels=new byte[stride*size];
            new FormatConvertedBitmap(layer,PixelFormats.Pbgra32,null,0).CopyPixels(pixels,stride,0);
            var rgb=IconPalette.ColorFor(tone);
            var ink=D.Color.FromArgb(245,(int)(rgb[0]*.43),(int)(rgb[1]*.43),(int)(rgb[2]*.43));
            var pin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
            try{
                using(var bitmap=new D.Bitmap(size,size,stride,D.Imaging.PixelFormat.Format32bppPArgb,pin.AddrOfPinnedObject()))
                using(var canvas=D.Graphics.FromImage(bitmap))
                using(var brush=new D.SolidBrush(ink))
                using(var shape=VectorArt.Outline(Shape(mark))){
                    var bounds=shape.GetBounds();
                    float scale=size*(size<=24?.42f:.37f)/Math.Max(bounds.Width,bounds.Height);
                    canvas.SmoothingMode=D.Drawing2D.SmoothingMode.AntiAlias;
                    canvas.PixelOffsetMode=D.Drawing2D.PixelOffsetMode.Half;
                    canvas.TranslateTransform(size*.5f-(bounds.Left+bounds.Width*.5f)*scale,
                        size*.555f-(bounds.Top+bounds.Height*.5f)*scale);
                    canvas.ScaleTransform(scale,scale);
                    canvas.FillPath(brush,shape);
                }
            }finally{pin.Free();}
            var frame=BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,pixels,stride);
            frame.Freeze();return frame;
        }
        internal static byte[] Build(string tone,string mark){
            if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA){
                byte[] result=null;Exception error=null;
                var worker=new Thread(new ThreadStart(()=>{try{result=Build(tone,mark);}catch(Exception e){error=e;}}));
                worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);
                worker.Start();worker.Join();
                if(error!=null)throw new IOException(Name(mark),error);
                return result;
            }
            int[] sizes={16,20,24,32,40,48,64,96,128,256};
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream)){
                writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
                var frames=new List<byte[]>();int offset=6+16*sizes.Length;
                foreach(int n in sizes){
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(Paint(tone,mark,n)));
                    using(var s=new MemoryStream()){
                        png.Save(s);var bytes=s.ToArray();frames.Add(bytes);
                        writer.Write((byte)(n%256));writer.Write((byte)(n%256));writer.Write((ushort)0);
                        writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(bytes.Length);writer.Write(offset);
                        offset+=bytes.Length;
                    }
                }
                foreach(var f in frames)writer.Write(f);
                return stream.ToArray();
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    // All art is local. Decode only rows the user opens, on the WPF dispatcher.
    internal static class PackageArt {
        static ZipArchive atlas;
        static readonly Dictionary<string,BitmapSource> recent=new Dictionary<string,BitmapSource>();
        static readonly Queue<string> order=new Queue<string>();
        static BitmapSource Read(string id){
            if(String.IsNullOrEmpty(id))return null;
            if(id=="msstore:9NBLGGH516XP")id="File-New-Project.EarTrumpet";
            // Same verified artwork for the desktop / CLI and current / classic variants.
            if(String.Equals(id,"Anomaly.OpenCode.Desktop",StringComparison.OrdinalIgnoreCase))id="Anomaly.OpenCode";
            if(String.Equals(id,"OpenAI.ChatGPT",StringComparison.OrdinalIgnoreCase))id="msstore:9NT1R1C2HH7J";
            string key=id.ToLowerInvariant().Replace(':','_')+".png";
            BitmapSource found;if(recent.TryGetValue(key,out found))return found;
            try{
                if(atlas==null)atlas=new ZipArchive(typeof(PackageArt).Assembly.GetManifestResourceStream("CatalogIcons.zip"),ZipArchiveMode.Read);
                var entry=atlas.GetEntry(key);if(entry==null)return null;
                using(var part=entry.Open())
                using(var stream=new System.IO.MemoryStream()){
                    part.CopyTo(stream);stream.Position=0;
                    var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=56;image.DecodePixelHeight=56;
                    image.StreamSource=stream;image.EndInit();image.Freeze();
                    if(recent.Count>=48)recent.Remove(order.Dequeue());
                    recent.Add(key,image);order.Enqueue(key);
                    return image;
                }
            }catch(Exception){return null;}
        }
        internal static FrameworkElement Logo(string id,string name){
            var bitmap=Read(id);
            if(bitmap!=null){
                var image=new Image{Width=30,Height=30,Source=bitmap,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
                // Keep transparent monochrome marks legible in either theme. The
                // original pixels stay intact when the palette changes in place.
                bool darkLogo=id=="GitHub.cli"||id=="PeterPawlowski.foobar2000"||id=="Microsoft.NuGet"||
                    id=="OPAutoClicker.OPAutoClicker"||id=="Tox.qTox"||id=="Rustlang.Rust.MSVC"||
                    id=="Overwolf.CurseForge"||id=="Unity.UnityHub";
                if(darkLogo||id=="Famatech.AdvancedIPScanner"||id=="Docker.DockerDesktop"||id=="xM4ddy.OFGB"||id=="Xournal++.Xournal++"){
                    image.Width=image.Height=26;
                    var badge=V.Box(image,"Card",7,2,false);badge.Background=Skin.Brush(darkLogo?"#E2EBF6":"#32425F");
                    badge.HorizontalAlignment=HorizontalAlignment.Left;badge.VerticalAlignment=VerticalAlignment.Center;return badge;
                }
                return image;
            }
            // Local feature glyphs for packages without a verified mark.
            FrameworkElement art=null;
            switch(id){
                case "Spotify.Spotify":
                    // Same scalable mark as the taskbar player. No icon downloads.
                    var circle=new Grid{Width=28,Height=28};
                    circle.Children.Add(new System.Windows.Shapes.Ellipse{Fill=Skin.Brush("#1ED760")});
                    circle.Children.Add(new System.Windows.Shapes.Path{
                        Data=Geometry.Parse("M5,10 Q14,6.6 23,11 M6.5,14 Q14,11 21.5,15 M8,18 Q14,15.8 20,19"),
                        Stroke=Skin.Brush("#101914"),StrokeThickness=2.2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
                    art=circle;break;
                case "BluePointLilac.ContextMenuManager":art=V.IconTile("\uE8FD","#508FD1",30);break;
                case "Schniz.fnm":art=V.IconTile("\uE756","#44BA83",30);break;
                case "JesseDuffield.lazygit":art=V.IconTile("\uE943","#F48C54",30);break;
                case "Fleex255.PolicyPlus":art=V.IconTile("\uE9D5","#6294F0",30);break;
                case "BitSum.ProcessLasso":art=V.IconTile("\uE950","#2AC1D5",30);break;
                case PackageShelf.Ide:art=V.IconTile("\uE943","#9681FF",30);break;
            }
            if(art!=null){art.HorizontalAlignment=HorizontalAlignment.Left;return art;}
            string letters=String.IsNullOrWhiteSpace(name)?"?":System.Globalization.StringInfo.GetNextTextElement(name.Trim().TrimStart('.').PadRight(1,'?')).ToUpperInvariant();
            string[] colors={"#16678E","#5559A6","#237567","#865390","#955829","#2561AB"};
            var mark=V.Text(letters,15,"Ink",true);mark.Foreground=Brushes.White;mark.HorizontalAlignment=HorizontalAlignment.Center;mark.TextWrapping=TextWrapping.NoWrap;
            var tile=V.Box(mark,"Card",7,0,false);tile.Width=tile.Height=30;tile.HorizontalAlignment=HorizontalAlignment.Left;
            tile.Background=(Brush)new BrushConverter().ConvertFromString(colors[letters[0]%colors.Length]);return tile;
        }
    }
}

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
            string key=id.ToLowerInvariant().Replace(':','_')+".png";
            BitmapSource found;if(recent.TryGetValue(key,out found))return found;
            try{
                if(atlas==null)atlas=new ZipArchive(typeof(PackageArt).Assembly.GetManifestResourceStream("CatalogIcons.zip"),ZipArchiveMode.Read);
                var entry=atlas.GetEntry(key);if(entry==null)return null;
                using(var part=entry.Open())
                using(var stream=new System.IO.MemoryStream()){
                    part.CopyTo(stream);stream.Position=0;
                    var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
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
                if(id=="Famatech.AdvancedIPScanner"||id=="Docker.DockerDesktop"||id=="xM4ddy.OFGB"){
                    var badge=V.Box(image,"Card",7,1,false);badge.Background=Skin.Brush("#32425F");
                    badge.HorizontalAlignment=HorizontalAlignment.Left;badge.VerticalAlignment=VerticalAlignment.Center;return badge;
                }
                return image;
            }
            // Local feature glyphs for packages without a verified mark.
            switch(id){
                case "Schniz.fnm":return V.IconTile("\uE756","#44BA83",30);
                case "JesseDuffield.lazygit":return V.IconTile("\uE943","#F48C54",30);
                case "Fleex255.PolicyPlus":return V.IconTile("\uE9D5","#6294F0",30);
                case "BitSum.ProcessLasso":return V.IconTile("\uE950","#2AC1D5",30);
            }
            if(id==PackageShelf.Ide){
                var art=V.IconTile("\uE943","#9681FF",30);art.HorizontalAlignment=HorizontalAlignment.Left;return art;
            }
            string letters=String.IsNullOrWhiteSpace(name)?"?":System.Globalization.StringInfo.GetNextTextElement(name.Trim().TrimStart('.').PadRight(1,'?')).ToUpperInvariant();
            string[] colors={"#16678E","#5559A6","#237567","#865390","#955829","#2561AB"};
            var mark=V.Text(letters,15,"Ink",true);mark.Foreground=Brushes.White;mark.HorizontalAlignment=HorizontalAlignment.Center;mark.TextWrapping=TextWrapping.NoWrap;
            var tile=V.Box(mark,"Card",7,0,false);tile.Width=tile.Height=30;tile.HorizontalAlignment=HorizontalAlignment.Left;
            tile.Background=(Brush)new BrushConverter().ConvertFromString(colors[letters[0]%colors.Length]);return tile;
        }
    }
}

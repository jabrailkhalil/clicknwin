using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal static class ActivityArt {
        // Original Click’n’Translate Pets v18 cells. Cache each decoded strip once.
        static readonly Lazy<BitmapSource[]> click=Frames("click"),raf=Frames("bubu"),chester=Frames("mochi"),doc=Frames("orbit");
        static readonly Lazy<BitmapSource> welcome=new Lazy<BitmapSource>(()=>{
            using(var stream=new MemoryStream(Platform.Resource("pet-welcome.png"))){
                var frame=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                frame.Freeze();return frame;
            }
        });
        internal static FrameworkElement Welcome(){
            var art=new Image{Source=welcome.Value,Width=72,Height=78,Stretch=Stretch.Uniform,
                VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
                IsHitTestVisible=false,Focusable=false};
            RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.HighQuality);
            return art;
        }
        internal static FrameworkElement Create(bool cleaning){
            return cleaning?Play(raf.Value,new[]{280,110,110,140,140,320}):Play(click.Value,new[]{150,150,150,150,150,280});
        }
        internal static FrameworkElement Search(){return Play(doc.Value,new[]{150,150,150,150,150,280});}
        internal static FrameworkElement Updates(){return Play(chester.Value,new[]{150,150,150,150,150,260});}
        static Lazy<BitmapSource[]> Frames(string name){
            return new Lazy<BitmapSource[]>(()=>{
                BitmapSource strip;
                using(var stream=new MemoryStream(Platform.Resource("pet-"+name+".png")))
                    strip=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                strip.Freeze();
                var frames=new BitmapSource[6];
                for(int i=0;i<frames.Length;i++){
                    var cell=new CroppedBitmap(strip,new Int32Rect(i*192,0,192,208));
                    cell.Freeze();frames[i]=cell;
                }
                return frames;
            });
        }
        static FrameworkElement Play(BitmapSource[] frames,int[] durations){
            var image=new Image{Source=frames[0],Width=56,Height=56,Stretch=Stretch.Uniform,
                VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
                IsHitTestVisible=false,Focusable=false};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            var sequence=new ObjectAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever};
            int elapsed=0;
            for(int i=0;i<frames.Length;i++){
                sequence.KeyFrames.Add(new DiscreteObjectKeyFrame(frames[i],KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(elapsed))));
                elapsed+=durations[i];
            }
            // Rest between gestures. No distortion, interpolation, or permanent timer.
            sequence.KeyFrames.Add(new DiscreteObjectKeyFrame(frames[0],KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(elapsed))));
            sequence.Duration=TimeSpan.FromMilliseconds(elapsed+1500);
            sequence.Freeze();
            image.IsVisibleChanged+=(s,e)=>image.BeginAnimation(Image.SourceProperty,
                image.IsVisible&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast?sequence:null);
            image.Unloaded+=(s,e)=>image.BeginAnimation(Image.SourceProperty,null);
            return image;
        }
    }
}

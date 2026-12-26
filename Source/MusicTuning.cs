using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal sealed class MusicTuning:Grid {
        readonly Slider transparency=new Slider(),position=new Slider();
        readonly TextBlock level=V.Text("",12,"Accent",true),side=V.Text("",12,"Accent",true);
        bool changing;
        internal MusicTuning(bool vertical){
            var fade=Row(transparency,level,L.T("Прозрачность фона"),"music-transparency",
                L.T("От непрозрачного фона до полностью прозрачного. Обложка и кнопки останутся видны."),MusicLook.Fade);
            var move=Row(position,side,L.T("Положение"),"music-position",
                L.T("Переместить плеер влево или вправо по свободным участкам панели задач."),MusicLook.Move);
            if(vertical){
                MinWidth=218;Margin=new Thickness(5,2,5,0);
                move.Margin=V.M(5,0);Children.Add(V.Stack(fade,move));
            }else{
                ColumnDefinitions.Add(new ColumnDefinition());ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(28)});
                ColumnDefinitions.Add(new ColumnDefinition());V.At(this,fade);V.At(this,move,2);
            }
            Loaded+=(s,e)=>{MusicLook.Read();MusicLook.Changed+=Sync;Sync();};
            Unloaded+=(s,e)=>{MusicLook.Changed-=Sync;MusicLook.Flush();};
            Sync();
        }
        FrameworkElement Row(Slider slider,TextBlock output,string title,string id,string tip,Action<int> change){
            var line=V.Grid(-1,0);V.At(line,V.Text(title,12,"Ink",true));
            output.Margin=new Thickness(5,0,0,0);V.At(line,output,1);
            slider.Style=(Style)FindResource("SettingSlider");
            slider.FlowDirection=FlowDirection.LeftToRight;slider.Minimum=0;slider.Maximum=100;
            slider.TickFrequency=1;slider.SmallChange=1;slider.LargeChange=10;slider.IsSnapToTickEnabled=true;
            slider.ToolTip=tip;V.Name(slider,id,title);
            slider.ValueChanged+=(s,e)=>{if(!changing)change((int)Math.Round(e.NewValue));};
            slider.LostMouseCapture+=(s,e)=>MusicLook.Flush();
            return V.Stack(line,slider);
        }
        void Sync(){
            changing=true;
            try{
                transparency.Value=MusicLook.Transparency;position.Value=MusicLook.Position;
                level.Text=MusicLook.Transparency+" %";
                side.Text=MusicLook.Position==0?L.T("Слева"):MusicLook.Position==100?L.T("Справа"):MusicLook.Position+" %";
            }finally{changing=false;}
        }
        internal static Border Preview(){
            var bar=new MusicStrip(false){Width=MusicSpace.Width,Height=MusicSpace.Height,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left};
            V.Name(bar,"music-preview",L.T("Управление воспроизведением"));
            var band=new Grid{Height=56,FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(10,0,10,0)};
            band.Children.Add(bar);
            Action move=()=>{
                if(band.ActualWidth<=0)return;
                double available=band.ActualWidth;
                bar.Width=Math.Min(MusicSpace.Width,available);
                bar.Margin=new Thickness((available-bar.Width)*MusicLook.Position/100.0,0,0,0);
            };
            band.SizeChanged+=(s,e)=>move();
            band.Loaded+=(s,e)=>{MusicLook.Changed+=move;move();};
            band.Unloaded+=(s,e)=>MusicLook.Changed-=move;
            var frame=V.Box(band,"Canvas",9,0,false);frame.Margin=V.M(13,13);
            Action paint=()=>{
                var wash=new LinearGradientBrush{StartPoint=new Point(.02,0),EndPoint=new Point(1,.36)};
                string[] colours=Skin.Dark?new[]{"#173D60","#295778","#4E5080","#202C51"}:new[]{"#BFDCF7","#B9DEEF","#DAD5F7","#C0CEF1"};
                for(int i=0;i<colours.Length;i++)wash.GradientStops.Add(new GradientStop(((SolidColorBrush)Skin.Brush(colours[i])).Color,i/3.0));
                frame.Background=wash;
            };
            frame.Loaded+=(s,e)=>{Skin.PaletteChanged+=paint;paint();};frame.Unloaded+=(s,e)=>Skin.PaletteChanged-=paint;
            V.Name(frame,"music-preview-band",L.T("Расположение плеера"));return frame;
        }
    }
}

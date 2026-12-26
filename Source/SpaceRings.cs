using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace Clicknwin {
    internal sealed partial class SpaceView {
        sealed class Sector {
            internal SpaceEntry Item;
            internal double Start,Sweep;
            internal int Depth,Color;
        }
        void Divide(List<Sector> sectors,List<SpaceEntry> parts,long total,int depth,double angle,double sweep,int color){
            for(int i=0;i<parts.Count;i++){
                var item=parts[i];
                double length=sweep*((double)item.Measure(disk)/total);
                if(length>.006){
                    var segment=new Sector{Item=item,Start=angle,Sweep=length,Depth=depth,Color=depth==0?i:color};
                    sectors.Add(segment);
                    if(depth<2&&length>.055&&item.Folder!=null)
                        Divide(sectors,Parts(item.Folder,10),item.Measure(disk),depth+1,angle,length,segment.Color);
                }
                angle+=length;
            }
        }
        static Point Polar(double center,double radius,double angle){
            return new Point(center+Math.Sin(angle)*radius,center-Math.Cos(angle)*radius);
        }
        static Geometry Wedge(double center,double radius,double band,Sector part){
            double from=part.Start+.002,to=part.Start+part.Sweep-.002;
            var outer=new Size(radius,radius);
            var inner=new Size(radius-band,radius-band);
            var shape=new StreamGeometry();
            using(var g=shape.Open()){
                g.BeginFigure(Polar(center,radius,from),true,true);
                g.ArcTo(Polar(center,radius,to),outer,0,to-from>Math.PI,SweepDirection.Clockwise,true,false);
                g.LineTo(Polar(center,radius-band,to),true,false);
                g.ArcTo(Polar(center,radius-band,from),inner,0,to-from>Math.PI,SweepDirection.Counterclockwise,true,false);
            }
            shape.Freeze();return shape;
        }
        static Brush SectorBrush(SpaceEntry item,int color){
            return Skin.Brush(item.Group!=null?"#59647B":MapColors[color%MapColors.Length]);
        }
        void ExplorePart(SpaceEntry part){
            if(part.Group!=null){tab=0;Navigate(part.Parent);}else Choose(part);
        }
        UIElement BuildRings(){
            var folder=current;
            long total=folder.Measure(disk);
            var parts=Parts(folder,10);var sectors=new List<Sector>();
            Divide(sectors,parts,total,0,0,2*Math.PI,0);
            var area=V.Grid(-1,-.88);area.Margin=new Thickness(12,9,10,9);
            var legend=new StackPanel{Margin=new Thickness(8,0,2,0)};
            var chart=new Grid{ClipToBounds=true,Margin=new Thickness(4)};
            V.At(area,chart);V.At(area,V.Scroll(legend),1);
            var canvas=new Canvas{ClipToBounds=true,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            V.Name(canvas,"space-rings",L.S("Карта вложенных папок","Nested folder chart","嵌套文件夹图表"));V.At(chart,canvas);
            var center=Short(Format(total),14,"Ink",true);center.HorizontalAlignment=HorizontalAlignment.Center;
            center.IsHitTestVisible=false;V.At(chart,center);
            var shapes=new List<System.Windows.Shapes.Path>();
            foreach(var s in sectors){
                var item=s.Item;
                string tooltip=(item.Group!=null?item.Name:item.Location)+"\n"+Format(item.Measure(disk))+"  ·  "+Percent(item.Measure(disk),total);
                var arc=new System.Windows.Shapes.Path{Fill=SectorBrush(item,s.Color),Stroke=V.B("Card"),StrokeThickness=1,
                    Cursor=Cursors.Hand,ToolTip=tooltip,Opacity=1-.16*s.Depth};
                arc.MouseEnter+=(o,e)=>{arc.Opacity=.65;center.Text=Format(item.Measure(disk));};
                arc.MouseLeave+=(o,e)=>{arc.Opacity=1-.16*s.Depth;center.Text=Format(total);};
                arc.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;ExplorePart(item);};
                canvas.Children.Add(arc);shapes.Add(arc);
                if(s.Depth!=0)continue;
                var line=V.Grid(19,-1,50);line.Margin=new Thickness(6,7,6,7);
                var swatch=new Border{Width=10,Height=10,Background=SectorBrush(item,s.Color),CornerRadius=new CornerRadius(3)};
                V.At(line,swatch);
                V.At(line,V.Stack(Short(item.Name,13,"Ink",true),Short(Format(item.Measure(disk)),12,"Muted")),1);
                var pct=Short(Percent(item.Measure(disk),total),12,"Muted");pct.HorizontalAlignment=HorizontalAlignment.Right;V.At(line,pct,2);
                var link=V.Flat(line,()=>ExplorePart(item),item.Name);link.ToolTip=tooltip;
                V.Name(link,"space-ring-"+s.Color,item.Name);legend.Children.Add(link);
            }
            chart.SizeChanged+=(o,e)=>{
                double size=Math.Min(chart.ActualHeight,chart.ActualWidth);
                canvas.Width=canvas.Height=size;
                center.Visibility=size>154?Visibility.Visible:Visibility.Collapsed;
                if(size<=12)return;
                double r=size/2,band=r*.21;
                for(int i=0;i<shapes.Count;i++)shapes[i].Data=Wedge(r,r-1-(2-sectors[i].Depth)*band,band,sectors[i]);
            };
            return V.Box(area);
        }
    }
}

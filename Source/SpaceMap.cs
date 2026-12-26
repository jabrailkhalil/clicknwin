using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal sealed partial class SpaceView {
        static readonly string[] MapColors={"#155CB3","#0A6D79","#6448A3","#2E596F","#905229","#245B98","#81506D","#346848"};
        bool rings;
        List<SpaceEntry> Parts(SpaceFolder folder,int limit){
            // Bound the sort when the folder contains hundreds of thousands of files.
            var entries=new List<SpaceEntry>(limit+1);
            long remainder=folder.Measure(disk);
            foreach(var entry in folder.Items()){
                long value=entry.Measure(disk);
                if(value<=0||entries.Count==limit&&entries[limit-1].Measure(disk)>=value)continue;
                int index=entries.Count;
                while(index>0&&entries[index-1].Measure(disk)<value)index--;
                entries.Insert(index,entry);
                if(entries.Count>limit)entries.RemoveAt(limit);
            }
            while(entries.Count>5&&entries.Last().Measure(disk)<remainder*.012)entries.RemoveAt(entries.Count-1);
            foreach(var item in entries)remainder-=item.Measure(disk);
            if(remainder>0)entries.Add(new SpaceEntry(folder,L.S("Остальные","Other items","其他项目"),remainder,null,remainder){Group="other"});
            return entries;
        }
        UIElement BuildMap(){
            var parts=Parts(current,15);
            bool more=parts.Count!=0&&parts.Last().Group!=null;
            var canvas=new Canvas{ClipToBounds=true};
            V.Name(canvas,"space-map",L.S("Карта занятого места","Storage map","空间分布图"));
            canvas.SizeChanged+=(s,e)=>{
                canvas.Children.Clear();
                if(e.NewSize.Width>1&&e.NewSize.Height>1&&parts.Count>0)
                    Tiles(canvas,parts,0,parts.Count,current.Measure(disk),new Rect(new Point(),e.NewSize),more);
            };
            return canvas;
        }
        void Tiles(Canvas canvas,List<SpaceEntry> entries,int start,int count,long total,Rect rect,bool hasRemainder){
            if(count>1){
                int left=1;long sum=entries[start].Measure(disk);
                while(left<count-1&&Math.Abs(.5-(double)(sum+entries[start+left].Measure(disk))/total)<Math.Abs(.5-(double)sum/total)){
                    sum+=entries[start+left].Measure(disk);left++;
                }
                var a=rect;var b=rect;
                if(rect.Width>=rect.Height){a.Width=rect.Width*((double)sum/total);b.X+=a.Width;b.Width=Math.Max(0,rect.Width-a.Width);}
                else{a.Height=rect.Height*((double)sum/total);b.Y+=a.Height;b.Height=Math.Max(0,rect.Height-a.Height);}
                Tiles(canvas,entries,start,left,sum,a,hasRemainder);
                Tiles(canvas,entries,start+left,count-left,total-sum,b,hasRemainder);
                return;
            }
            var item=entries[start];
            bool rest=hasRemainder&&start==entries.Count-1;
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,ClipToBounds=true};
            string size=Format(item.Measure(disk)),fraction=Percent(item.Measure(disk),current.Measure(disk));
            bool big=rect.Width>180&&rect.Height>110;
            var title=Short(item.Name,big?17:13,"Ink",true);title.Foreground=Brushes.White;text.Children.Add(title);
            if(rect.Height>55){
                var value=Short(size+(rect.Width>145?"  ·  "+fraction:""),big?15:12);
                value.Foreground=Brushes.White;value.Margin=V.M(4,0);text.Children.Add(value);
            }
            var panel=new Border{Child=text,CornerRadius=new CornerRadius(8),Padding=new Thickness(big?15:6,2,big?15:6,2),
                Background=Skin.Brush(rest?"#4E5667":MapColors[start%MapColors.Length]),ClipToBounds=true};
            var button=V.Flat(panel,()=>{if(rest){tab=0;Draw();}else Choose(item);},item.Name+" · "+size);
            button.Width=Math.Max(0,rect.Width-4);button.Height=Math.Max(0,rect.Height-4);button.MinHeight=button.MinWidth=0;
            button.ClipToBounds=true;
            var hint=rest?L.S("Открыть дерево","Show tree","查看树状图"):item.Folder==null?Explore:FolderHint;
            button.ToolTip=item.Name+"\n"+size+"  ·  "+fraction+"\n"+hint;
            button.ContextMenu=EntryMenu(item);
            V.Name(button,"space-tile-"+start,item.Name+" · "+size);
            Canvas.SetLeft(button,rect.Left+2);Canvas.SetTop(button,rect.Top+2);canvas.Children.Add(button);
        }
    }
}

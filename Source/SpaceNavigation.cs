using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Clicknwin {
    internal sealed partial class SpaceView {
        readonly Stack<SpaceFolder> back=new Stack<SpaceFolder>(),forward=new Stack<SpaceFolder>();
        TextBox address;
        bool editing;
        static string PathPrompt {get{return L.S("Вставьте путь к папке или диску","Enter a folder or drive path","输入文件夹或驱动器路径");}}
        internal void EditPath(){
            if(job!=null)return;
            if(address==null){editing=true;Draw();}
            if(address!=null){address.Focus();address.SelectAll();}
        }
        void History(bool next){
            var from=next?forward:back;
            if(from.Count==0)return;
            (next?back:forward).Push(current);
            Navigate(from.Pop(),false);
        }
        void Up(){
            if(current.Parent!=null)Navigate(current.Parent);
            else{
                string parent=Path.GetDirectoryName(current.Location);
                if(parent!=null)Start(parent);
            }
        }
        internal static SpaceFolder ResolveFolder(SpaceFolder root,string path){
            string basePath=root.Name.TrimEnd('\\');
            if(path.TrimEnd('\\').Equals(basePath,StringComparison.OrdinalIgnoreCase))return root;
            if(!path.StartsWith(basePath+"\\",StringComparison.OrdinalIgnoreCase))return null;
            var current=root;
            foreach(string part in path.Substring(basePath.Length+1).TrimEnd('\\').Split('\\')){
                if(current.Children==null)return null;
                var match=current.Children.FirstOrDefault(c=>c.Name==part);
                if(match==null)match=current.Children.FirstOrDefault(c=>String.Equals(c.Name,part,StringComparison.OrdinalIgnoreCase));
                if(match==null)return null;
                current=match;
            }
            return current;
        }
        void FollowPath(string input){
            if(job!=null)return;
            string path=Environment.ExpandEnvironmentVariables(input.Trim().Trim('"')).Replace('/','\\');
            if(path.Length==2&&path[1]==':')path+="\\";
            try{
                if(path.Length<3||path[1]!=':'||path[2]!='\\'||!Char.IsLetter(path[0]))throw new IOException(PathPrompt);
                path=Path.GetFullPath(path);
                if(path.Length>3)path=path.TrimEnd('\\');
                var known=result==null?null:ResolveFolder(result.Root,path);
                if(known!=null){locations=false;problem=null;Navigate(known);return;}
                Start(path);
            }catch(Exception e){Sheet.Report(owner,PathPrompt,e.GetBaseException().Message);}
        }
        UIElement PathEdit(string value){
            var row=V.Grid(-1,38);
            var box=new TextBox{Text=value,ToolTip=PathPrompt+"  ·  Ctrl+L",MaxLength=32767,Padding=new Thickness(10,6,8,6)};
            address=box;V.Name(box,"space-address",PathPrompt);V.At(row,box);
            var hint=Short(PathPrompt,13,"Muted");hint.IsHitTestVisible=false;hint.Margin=new Thickness(18,0,9,0);
            hint.Visibility=value.Length==0?Visibility.Visible:Visibility.Collapsed;V.At(row,hint);
            box.TextChanged+=(s,e)=>hint.Visibility=box.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            box.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Enter){e.Handled=true;FollowPath(box.Text);}
                else if(e.Key==Key.Escape){e.Handled=true;if(locations)box.Clear();else{editing=false;Draw();}}
            };
            V.At(row,Glyph("space-go","\uE72A",L.S("Перейти по пути","Go to path","前往路径"),()=>FollowPath(box.Text)),1);
            return row;
        }
        UIElement Trail(SpaceFolder folder){
            string path=folder.Location;
            if(editing)return PathEdit(path);
            var host=V.Grid(-1,36);
            var crumbs=new Grid{ClipToBounds=true};
            Action rebuild=()=>{
                crumbs.Children.Clear();crumbs.ColumnDefinitions.Clear();
                double available=crumbs.ActualWidth;
                int limit=available>=420?4:available>=300?3:available>=175?2:1;
                var parts=new List<SpaceFolder>();
                for(var p=folder;p!=null&&parts.Count<limit;p=p.Parent)parts.Add(p);
                parts.Reverse();
                int col=0;
                if(parts[0].Parent!=null){
                    var top=parts[0].Parent;
                    var more=Glyph("space-ancestors","\uE712",L.S("Родительские папки","Parent folders","上级文件夹"),()=>{});
                    more.Click+=(s,e)=>{
                        var menu=Menu(more);
                        for(var p=top;p!=null;p=p.Parent){
                            var parent=p;Command(menu,"space-ancestor",parent.Parent==null&&parent.Name.Length>3?Path.GetFileName(parent.Name):parent.Name,()=>Navigate(parent));
                        }
                        menu.IsOpen=true;
                    };
                    crumbs.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(36)});V.At(crumbs,more,col++);
                }
                foreach(var part in parts){
                    var link=part;
                    if(col>0){
                        crumbs.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
                        V.At(crumbs,V.Icon("\uE76C",10),col++);
                    }
                    var text=part.Parent==null&&part.Name.Length>3?Path.GetFileName(part.Name):part.Name;
                    var label=Short(text,14,link==folder?"Ink":"Accent",true);
                    var b=V.Flat(label,()=>{if(link==folder)EditPath();else Navigate(link);},text);
                    b.Padding=new Thickness(5,2,5,2);b.ToolTip=link.Location;
                    V.Name(b,link==folder?"space-current":"space-crumb",text);
                    crumbs.ColumnDefinitions.Add(new ColumnDefinition{Width=link==folder?new GridLength(1,GridUnitType.Star):GridLength.Auto,
                        MaxWidth=link==folder?Double.PositiveInfinity:Math.Max(25,(available-42)/limit-12)});
                    V.At(crumbs,b,col++);
                }
            };
            crumbs.SizeChanged+=(s,e)=>{if(e.WidthChanged)rebuild();};V.At(host,crumbs);
            var edit=Glyph("space-edit","\uE70F",PathPrompt+"  ·  Ctrl+L",EditPath);
            V.At(host,edit,1);host.ToolTip=path;return host;
        }
        UIElement Navigation(SpaceFolder view){
            var row=V.Grid(36,36,36,-1,36,36);
            var prev=Glyph("space-back","\uE72B",L.S("Назад","Back","后退")+"  ·  Alt+←",()=>History(false));
            var next=Glyph("space-forward","\uE72A",L.S("Вперёд","Forward","前进")+"  ·  Alt+→",()=>History(true));
            var up=Glyph("space-up","\uE74A",L.S("На уровень выше","Up one level","上一级")+"  ·  Alt+↑",Up);
            prev.IsEnabled=back.Count!=0;next.IsEnabled=forward.Count!=0;up.IsEnabled=view.Parent!=null||view.Name.Length>3;
            V.At(row,prev);V.At(row,next,1);V.At(row,up,2);V.At(row,Trail(view),3);
            V.At(row,Glyph("space-explore","\uE838",Explore,()=>{
                try{Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),Platform.Quote(SpaceScan.Validate(view.Location)));}
                catch(Exception e){Sheet.Report(owner,Explore,e.GetBaseException().Message);}
            }),4);
            V.At(row,Glyph("space-copy","\uE8C8",Copy,()=>CopyPath(view.Location)),5);
            return row;
        }
    }
}

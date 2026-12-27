using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal static class SelectionColors {
        internal static RegistryKey User=Registry.CurrentUser;
        const string Key=@"Control Panel\Colors",Previous=@"Software\clicknwin\Previous\Selection";
        static readonly string[] Names={"Hilight","HotTrackingColor"};
        static readonly int[] Elements={13,26};
        [DllImport("user32.dll")]static extern bool SetSysColors(int count,int[] indexes,int[] colors);
        [DllImport("user32.dll")]static extern int GetSysColor(int index);
        internal static string Title{get{return L.S("Цвет выделения","Selection color","选择框颜色");}}
        internal static readonly string[] Hex={"#0078D7","#000000","#333B48","#25407B","#116859","#6B41A8","#A02D54","#313131","#505050","#686868","#808080","#989898","#B34513","#006B7A"};
        internal static string Label(int i){
            return new[]{L.S("Windows · Синий","Windows · Blue","Windows 蓝色"),L.S("Чёрный","Black","黑色"),L.S("Графит","Graphite","石墨色"),
                L.S("Индиго","Indigo","靛蓝"),L.S("Изумруд","Emerald","翡翠绿"),L.S("Фиолетовый","Purple","紫色"),L.S("Вишня","Cherry","樱桃红"),
                L.S("Уголь","Charcoal","炭灰"),L.S("Асфальт","Asphalt","暗灰"),L.S("Серый","Gray","灰色"),
                L.S("Сталь","Steel","钢灰"),L.S("Серебро","Silver","银灰"),L.S("Медь","Copper","铜色"),L.S("Бирюза","Teal","青色")}[i];
        }
        static string[] Values(int index){
            var c=(Color)ColorConverter.ConvertFromString(Hex[index]);
            string rgb=c.R+" "+c.G+" "+c.B;
            return new[]{rgb,index==0?"0 102 204":rgb};
        }
        static string[] Read(RegistryKey key){
            return Names.Select(n=>{
                object o=key.GetValue(n,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                if(o!=null&&key.GetValueKind(n)!=RegistryValueKind.String)throw new InvalidDataException(n);
                return (string)o;
            }).ToArray();
        }
        static void Write(RegistryKey key,string[] values){
            for(int i=0;i<2;i++){
                if(values[i]==null)key.DeleteValue(Names[i],false);
                else key.SetValue(Names[i],values[i],RegistryValueKind.String);
            }
            if(!Read(key).SequenceEqual(values))throw new IOException(Title);
        }
        internal static int Current(){
            using(var key=User.OpenSubKey(Key)){
                if(key!=null){
                    var values=Read(key);
                    for(int i=0;i<Hex.Length;i++)if(Values(i).SequenceEqual(values))return i;
                }
            }
            return -1;
        }
        internal static bool CanRestore(){using(var b=User.OpenSubKey(Previous))return b!=null&&Object.Equals(b.GetValue("Ready"),1);}
        internal static string Apply(int index){return SaveColor(index,null);}
        internal static string Custom(byte red,byte green,byte blue){
            string rgb=red+" "+green+" "+blue;
            return SaveColor(0,new[]{rgb,rgb});
        }
        static string SaveColor(int index,string[] custom){
            bool restore=index==-1;
            if(index< -1||index>=Hex.Length)throw new ArgumentOutOfRangeException();
            if(SystemParameters.HighContrast&&User==Registry.CurrentUser)throw new InvalidOperationException(L.S("Включена контрастная тема.","A high contrast theme is active.","高对比度主题已启用。"));
            if(restore&&!CanRestore())throw new InvalidOperationException(Title);
            using(var key=User.CreateSubKey(Key))using(var saved=User.CreateSubKey(Previous)){
                var old=Read(key);
                int[] live=Elements.Select(i=>GetSysColor(i)).ToArray();
                if(!CanRestore()){
                    Write(saved,old);
                    for(int n=0;n<2;n++)saved.SetValue("Live"+n,live[n]);
                    saved.SetValue("Ready",1);
                }
                var next=restore?Read(saved):custom??Values(index);
                int[] colors=new int[2];
                for(int n=0;n<2;n++){
                    if(restore)colors[n]=(int)saved.GetValue("Live"+n);
                    else{
                        var c=next[n].Split(' ').Select(Byte.Parse).ToArray();
                        colors[n]=c[0]+(c[1]<<8)+(c[2]<<16);
                    }
                }
                try{
                    Write(key,next);
                    if(User==Registry.CurrentUser&&!SetSysColors(2,Elements,colors))throw new IOException(Title);
                    if(restore)saved.DeleteValue("Ready",false);
                }catch{
                    Write(key,old);
                    if(User==Registry.CurrentUser)SetSysColors(2,Elements,live);
                    throw;
                }
            }
            return L.S("Если рамка не изменилась, выйдите из учётной записи и войдите снова.","If the rectangle hasn't changed, sign out and back in.","如果选择框未变更，请注销并重新登录。");
        }
    }

    internal partial class Shell {
        void SelectionColorsSetting(){
            int active=-1;bool undo=false;
            try{active=SelectionColors.Current();undo=SelectionColors.CanRestore();}catch(Exception e){body.Children.Add(V.Text(e.Message,12,"Alert"));return;}
            var panel=new StackPanel();
            var head=V.Grid(-1,0);V.At(head,V.Text(SelectionColors.Title,15,"Ink",true));
            Action<int> apply=i=>RunAction(SelectionColors.Title,()=>System.Threading.Tasks.Task.FromResult(new Outcome(SelectionColors.Apply(i))));
            var reset=V.Btn(L.S("Вернуть прежний","Restore previous","恢复原色"),()=>apply(-1));reset.IsEnabled=undo;
            V.Name(reset,"selection-undo",reset.Content.ToString());V.At(head,reset,1);panel.Children.Add(head);
            var row=V.Grid(178,-1);row.Margin=V.M(10,10);
            var desktop=V.Grid(-1,-1,-1);desktop.Margin=new Thickness(9,8,9,8);
            V.At(desktop,SpaceArt.Item("Folder",true,29));
            V.At(desktop,SpaceArt.Item("Photo.jpg",false,30),1);
            V.At(desktop,SpaceArt.Item("Document.pdf",false,28),2);
            var sample=new Grid{Width=158,Height=78,HorizontalAlignment=HorizontalAlignment.Left};
            sample.Children.Add(V.Box(desktop,"Surface",9,0));
            var rect=new Border{BorderThickness=new Thickness(1),Margin=new Thickness(9,10,57,9)};
            sample.Children.Add(rect);V.At(row,sample);
            var transform=new ScaleTransform();
            rect.RenderTransform=transform;
            Action animate=()=>{
                if(!SystemParameters.ClientAreaAnimation)return;
                var motion=new System.Windows.Media.Animation.DoubleAnimation(.04,1,TimeSpan.FromMilliseconds(420)){
                    EasingFunction=new System.Windows.Media.Animation.QuadraticEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut},
                    FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop};
                transform.BeginAnimation(ScaleTransform.ScaleXProperty,motion);
                transform.BeginAnimation(ScaleTransform.ScaleYProperty,motion);
            };
            sample.Loaded+=(s,e)=>animate();
            sample.MouseEnter+=(s,e)=>animate();
            var palette=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};V.At(row,palette,1);
            // Old monochrome IDs stay valid in imported profiles, without taking up the palette.
            var options=new[]{0,3,5,6,12,4,13,2,1};
            Func<int,Color> tone=i=>(Color)ColorConverter.ConvertFromString(SelectionColors.Hex[i]);
            var current=active<0?SystemColors.HighlightColor:tone(active);
            var pending=current;
            int choice=active;
            var samples=new System.Collections.Generic.Dictionary<int,Border>();
            var bottom=V.Grid(0,-1,0);bottom.Margin=V.M(4,8);
            var caption=OneLine("",13,"Muted");caption.Margin=new Thickness(10,0,9,0);V.At(bottom,caption,1);
            var commit=V.Btn(L.T("Применить"),()=>{
                int saved=choice;var color=pending;
                if(saved>=0)apply(saved);
                else RunAction(SelectionColors.Title,()=>System.Threading.Tasks.Task.FromResult(new Outcome(SelectionColors.Custom(color.R,color.G,color.B))));
            },true);
            V.Name(commit,"selection-apply",L.T("Применить"));V.At(bottom,commit,2);
            var chip=new Border{Width=17,Height=17,CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,7,0)};
            Action<Color> preview=c=>{
                rect.BorderBrush=new SolidColorBrush(c);
                rect.Background=new SolidColorBrush(c){Opacity=.29};
            };
            Action sync=()=>{
                preview(pending);
                bool dirty=choice!=active||pending!=current;
                commit.IsEnabled=dirty;
                chip.Background=new SolidColorBrush(pending);
                var hex=String.Format("#{0:X2}{1:X2}{2:X2}",pending.R,pending.G,pending.B);
                var name=choice<0?L.S("Свой цвет","Custom color","自定义颜色"):SelectionColors.Label(choice);
                caption.Text=name+"  "+hex;caption.ToolTip=caption.Text;
                foreach(var pair in samples){
                    if(pair.Key==choice)pair.Value.SetResourceReference(Border.BorderBrushProperty,"Accent");
                    else pair.Value.BorderBrush=Brushes.Transparent;
                }
            };
            foreach(int i in options){
                int index=i;
                string label=SelectionColors.Label(index);
                var circle=new Border{Width=26,Height=26,CornerRadius=new CornerRadius(13),Background=new SolidColorBrush(tone(index)),
                    BorderBrush=Skin.Brush("#6098A4B5"),BorderThickness=new Thickness(1)};
                var ring=new Border{Child=circle,Padding=new Thickness(2),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(17)};
                samples[index]=ring;
                var b=V.Flat(ring,()=>{choice=index;pending=tone(index);sync();animate();},label);
                b.ToolTip=label;b.Padding=new Thickness(2);b.Margin=new Thickness(1);V.Name(b,"selection-"+index,label);
                b.MouseEnter+=(s,e)=>{preview(tone(index));animate();};b.MouseLeave+=(s,e)=>preview(pending);
                b.GotKeyboardFocus+=(s,e)=>preview(tone(index));b.LostKeyboardFocus+=(s,e)=>preview(pending);
                palette.Children.Add(b);
            }
            string pickLabel=L.S("Свой цвет…","Custom color…","自定义颜色…");
            var pick=V.Btn(pickLabel,()=>{
                using(var dialog=new System.Windows.Forms.ColorDialog{FullOpen=true,AnyColor=true}){
                    dialog.Color=System.Drawing.Color.FromArgb(pending.R,pending.G,pending.B);
                    var owner=new System.Windows.Forms.NativeWindow();
                    owner.AssignHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                    try{
                        if(dialog.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK)return;
                    }finally{owner.ReleaseHandle();}
                    pending=Color.FromRgb(dialog.Color.R,dialog.Color.G,dialog.Color.B);
                    choice=options.FirstOrDefault(i=>i>0&&tone(i)==pending);
                    if(choice==0)choice=-1;
                    sync();animate();
                }
            });
            var custom=new StackPanel{Orientation=Orientation.Horizontal};
            custom.Children.Add(chip);custom.Children.Add(V.Text(pickLabel,13));pick.Content=custom;
            V.Name(pick,"selection-custom",pickLabel);V.At(bottom,pick);
            panel.Children.Add(row);panel.Children.Add(bottom);
            panel.Children.Add(V.Text(L.S("Выберите оттенок для предпросмотра. «Применить» изменит рамку выделения, выделение текста и ссылки в классических приложениях.",
                "Choose a color to preview it. Apply changes the selection rectangle, highlighted text and links in desktop apps.",
                "选择颜色进行预览。点击“应用”后，选框、传统应用的文本选中背景及链接颜色将改变。"),12,"Muted"));
            sync();
            var card=V.Box(panel,"Card",10,14);card.Margin=V.M(0,10);body.Children.Add(card);
        }
    }
}

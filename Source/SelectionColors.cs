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
        internal static readonly string[] Hex={"#0078D7","#000000","#333B48","#25407B","#116859","#6B41A8","#A02D54"};
        internal static string Label(int i){
            return new[]{L.S("Windows · Синий","Windows · Blue","Windows 蓝色"),L.S("Чёрный","Black","黑色"),L.S("Графит","Graphite","石墨色"),
                L.S("Индиго","Indigo","靛蓝"),L.S("Изумруд","Emerald","翡翠绿"),L.S("Фиолетовый","Purple","紫色"),L.S("Вишня","Cherry","樱桃红")}[i];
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
        internal static string Apply(int index){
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
                var next=restore?Read(saved):Values(index);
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
            var row=V.Grid(88,-1);row.Margin=V.M(8,7);
            var example=V.Box(V.Icon("\uE8B7",26,"Muted"),"Surface",6,4);example.Margin=new Thickness(0,0,10,0);example.Height=52;
            var rect=new Border{BorderThickness=new Thickness(1),Margin=new Thickness(14,9,16,5)};
            var sample=new Grid();sample.Children.Add(example);sample.Children.Add(rect);V.At(row,sample);
            var palette=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};V.At(row,palette,1);
            Action<int> preview=i=>{
                rect.Visibility=i<0?Visibility.Hidden:Visibility.Visible;
                if(i<0)return;
                rect.BorderBrush=Skin.Brush(SelectionColors.Hex[i]);rect.Background=Skin.Brush("#47"+SelectionColors.Hex[i].Substring(1));
            };
            preview(active);
            for(int j=0;j<SelectionColors.Hex.Length;j++){
                int index=j;string label=SelectionColors.Label(j);
                var swatch=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(14),Background=Skin.Brush(SelectionColors.Hex[j]),
                    BorderBrush=Skin.Brush("#8098B0"),BorderThickness=new Thickness(1)};
                if(j==active){var tick=V.Icon("\uE73E",14);tick.Foreground=Brushes.White;swatch.Child=tick;}
                var b=V.Flat(swatch,()=>apply(index),label);b.ToolTip=label;b.Padding=new Thickness(5);b.Margin=new Thickness(1);
                V.Name(b,"selection-"+j,label);b.MouseEnter+=(s,e)=>preview(index);b.MouseLeave+=(s,e)=>preview(active);
                b.GotKeyboardFocus+=(s,e)=>preview(index);b.LostKeyboardFocus+=(s,e)=>preview(active);palette.Children.Add(b);
            }
            panel.Children.Add(row);
            panel.Children.Add(V.Text(L.S("Наведите для просмотра, нажмите для применения. Меняется также выделение текста и цвет ссылок в классических приложениях. Иногда нужен повторный вход в Windows.",
                "Hover to preview, click to apply. Also changes classic text selection and links. Some windows require signing out and back in.",
                "悬停预览，点击应用。也会影响传统应用的选中文本与链接颜色。部分窗口需重新登录。"),12,"Muted"));
            var card=V.Box(panel,"Card",10,14);card.Margin=V.M(0,10);body.Children.Add(card);
        }
    }
}

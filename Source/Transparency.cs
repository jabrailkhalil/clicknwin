using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Text;
using System.Windows.Media;

namespace Clicknwin {
    internal sealed class PanelStyle {
        internal int Effect,Fade=70,Radius=30,Tint;
        internal bool Line;
        internal static readonly string[] Colors={"171A21","F1F4FA","1374CF","7647C7","11806A"};
        static string FileName{get{return Path.Combine(Platform.UserStore,"taskbar-style.txt");}}
        internal uint Color{
            get{
                if(Effect==0)return 0;
                var rgb=Convert.ToUInt32(Colors[Tint],16);
                uint alpha=(uint)Math.Round((100-Fade)*2.55);
                return (alpha<<24)|((rgb&255)<<16)|(rgb&65280)|(rgb>>16);
            }
        }
        internal static PanelStyle Read(){
            try{
                if(File.Exists(FileName)&&new FileInfo(FileName).Length<80){
                    Platform.EnsureNormal(FileName);
                    string[] parts=File.ReadAllText(FileName).Split(',');
                    int e,f,r,c;
                    if(parts.Length==5&&Int32.TryParse(parts[0],out e)&&e>=0&&e<=3&&Int32.TryParse(parts[1],out f)&&f>=0&&f<=100&&
                        Int32.TryParse(parts[2],out r)&&r>=1&&r<=90&&Int32.TryParse(parts[3],out c)&&c>=0&&c<Colors.Length)
                        return new PanelStyle{Effect=e,Fade=f,Radius=r,Tint=c,Line=parts[4]=="1"};
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return new PanelStyle();
        }
        internal void Save(){
            Platform.AtomicWrite(FileName,Encoding.ASCII.GetBytes(Effect+","+Fade+","+Radius+","+Tint+","+(Line?"1":"0")));
            TaskbarEngine.RefreshStyle();
        }
    }
    internal partial class Shell {
        void TaskbarSetting(){
            bool modern=TaskbarWindows.Modern,enabled=TaskbarEngine.Active,glass=enabled&&TaskbarEngine.GlassActive;
            var style=PanelStyle.Read();
            string detail=L.S("Включается при входе в Windows. Значки сохраняют яркость.","Starts at sign-in. Icons stay bright.","登录时启用，保持图标亮度。");
            string basic=L.S("Совместимый режим уменьшает яркость всей панели вместе со значками.","Compatibility mode dims the entire bar, including icons.","兼容模式会同时降低图标和背景的亮度。");
            if(ServiceLogin.OptedOut)detail=L.S("До выхода из Click’n’Win. Автозагрузка выключена.","Until you quit Click’n’Win. Startup is off.","仅在运行期间生效，自动启动已关闭。");
            bool fallback=modern&&enabled&&!glass;
            Action<bool,bool> apply=(on,useGlass)=>{
                if(on&&useGlass&&!glass&&!Sheet.Confirm(this,TaskbarEngine.Title,L.S(
                    "Click’n’Win будет менять фон в Проводнике и запускаться при входе. Компонент оформления может оставаться в Проводнике до выхода из Windows. Подробности в разделе «Об устройстве → Компоненты и лицензии».",
                    "Click’n’Win changes the background in Explorer and starts at sign-in. The appearance component may stay in Explorer until sign-out. See About this PC → Components and licenses.",
                    "Click’n’Win 将更改资源管理器中的背景并在登录时启动。外观组件可能会一直保留到注销。详见关于本机中的组件和许可。"),L.T("Включить"))){Render(true);return;}
                RunAction(TaskbarEngine.Title,async()=>new Outcome(await Sta(()=>TaskbarEngine.SwitchMode(on,useGlass))));
            };
            var row=V.Grid(35,-1,0,modern?41:0);row.Margin=new Thickness(13,10,14,10);
            V.At(row,SpaceArt.Icon("taskbar",26));
            string hint=modern&&!fallback?detail:basic;
            var name=V.Stack(V.Text(TaskbarEngine.Title,14,"Ink",true),V.Text(hint,12,"Muted"));
            name.Margin=new Thickness(5,0,10,0);V.At(row,name,1);
            V.At(row,Toggle("taskbar-clear",TaskbarEngine.Title,hint,enabled,value=>apply(value,value&&modern)),2);
            var contents=V.Stack(row);
            if(modern){
                string fallbackText=L.S("Совместимый режим","Compatibility mode","兼容模式");
                Button more=null;
                more=V.IconButton("\uE712",fallbackText,()=>{
                    var menu=SpaceView.Menu(more);
                    SpaceView.Command(menu,"taskbar-soft",fallbackText,()=>apply(true,false),!fallback);
                    menu.IsOpen=true;
                });
                more.ToolTip=basic;V.At(row,more,3);
                if(style.Effect==0){style.Fade=100;style.Line=false;}
                var options=V.Grid(-1,-1,-1,-1);options.Margin=new Thickness(11,0,11,8);
                var labels=new[]{L.S("Прозрачно","Transparent","透明"),L.S("Цвет","Tint","纯色"),L.S("Размытие","Blur","模糊"),L.S("Акрил","Acrylic","亚克力")};
                Action save=()=>{try{style.Save();}catch(Exception e){Error(TaskbarEngine.Title,e);}};
                for(int i=0;i<4;i++){
                    int k=i;bool chosen=!fallback&&style.Effect==k;
                    var btn=V.Btn(labels[k],()=>{
                        style.Effect=k;style.Line=false;if(k==0)style.Fade=100;else if(style.Fade==100)style.Fade=70;save();
                        if(!glass)apply(true,true);else Render(true);
                    },chosen);
                    btn.Margin=new Thickness(2,0,2,0);btn.Padding=new Thickness(3,4,3,4);btn.FontSize=13;
                    btn.ToolTip=labels[i]+(i==0?" · 100 %":"");
                    V.Name(btn,i==0?"taskbar-glass":"taskbar-effect-"+k,labels[k]);V.At(options,btn,i);
                }
                contents.Children.Add(options);
                if(!fallback){
                    var colors=V.Grid(-1,0);colors.Margin=new Thickness(15,1,15,4);
                    V.At(colors,V.Text(L.S("Оттенок","Tint color","颜色"),13));
                    var palette=new StackPanel{Orientation=Orientation.Horizontal};
                    string[] colorNames={L.S("Графит","Graphite","石墨"),L.S("Снег","Snow","雪白"),L.S("Синий","Blue","蓝色"),L.S("Сирень","Lilac","淡紫"),L.S("Мята","Mint","薄荷")};
                    for(int i=0;i<PanelStyle.Colors.Length;i++){
                        int k=i;
                        var b=V.Btn("",()=>{style.Tint=k;save();Render(true);});
                        b.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+PanelStyle.Colors[i]));b.Width=34;b.Height=27;b.MinHeight=25;b.Padding=new Thickness(0);b.Margin=new Thickness(4,0,0,0);
                        if(style.Tint==i){b.BorderThickness=new Thickness(2);b.SetResourceReference(Control.BorderBrushProperty,"Accent");}
                        b.ToolTip=colorNames[i];V.Name(b,"taskbar-tint-"+i,colorNames[i]);palette.Children.Add(b);
                    }
                    V.At(colors,palette,1);
                    Action<bool> control=blur=>{
                        var line=V.Grid(126,-1,54);line.Margin=new Thickness(15,1,15,3);
                        string text=blur?L.S("Радиус","Radius","半径"):L.S("Прозрачность","Transparency","透明度");
                        var bar=new Slider{Style=(Style)FindResource("SettingSlider"),Minimum=blur?1:0,Maximum=blur?90:100,TickFrequency=1,IsSnapToTickEnabled=true,Value=blur?style.Radius:style.Fade,ToolTip=text};
                        var current=V.Text("",12,"Accent",true);current.HorizontalAlignment=HorizontalAlignment.Right;
                        Action show=()=>current.Text=(int)bar.Value+(blur?" px":" %");show();
                        bar.ValueChanged+=(s,e)=>{if(blur)style.Radius=(int)bar.Value;else {
                            style.Fade=(int)bar.Value;
                            if(style.Effect==0||style.Effect==1){
                                style.Effect=style.Fade==100?0:1;style.Line=false;
                                foreach(Button btn in options.Children){
                                    bool active=Grid.GetColumn(btn)==style.Effect;
                                    btn.SetResourceReference(Control.BackgroundProperty,active?"Accent":"Button");
                                    btn.SetResourceReference(Control.ForegroundProperty,active?"OnAccent":"Ink");
                                }
                                colors.Visibility=style.Effect==0?Visibility.Collapsed:Visibility.Visible;
                            }
                        }show();if(!bar.IsMouseCaptureWithin)save();};
                        bar.LostMouseCapture+=(s,e)=>save();
                        V.Name(bar,blur?"taskbar-radius":"taskbar-fade",text);
                        V.At(line,V.Text(text,13));V.At(line,bar,1);V.At(line,current,2);contents.Children.Add(line);
                    };
                    control(false);if(style.Effect==2)control(true);
                    if(style.Effect==0)colors.Visibility=Visibility.Collapsed;
                    contents.Children.Add(colors);
                }
            }
            var feature=V.Box(contents);feature.Margin=V.M(0,10);body.Children.Add(feature);
        }
    }
}

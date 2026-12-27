using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading.Tasks;

namespace Clicknwin {
    internal sealed partial class MusicStrip {
        Popup flyout;
        Action paint;
        bool Expanded{get{return flyout!=null&&flyout.IsOpen;}}
        static string CardLabel{get{return L.S("Карточка трека","Now playing","正在播放");}}
        static string Clock(double seconds){
            if(seconds>=86400)return (int)(seconds/3600)+TimeSpan.FromSeconds(seconds).ToString(@"\:mm\:ss");
            return TimeSpan.FromSeconds(Math.Max(0,seconds)).ToString(seconds>=3600?@"h\:mm\:ss":@"m\:ss");
        }
        void HideCard(){if(flyout!=null)flyout.IsOpen=false;}
        void ShowCard(){
            if(Expanded){HideCard();return;}
            if(Current==null){Launch(spotify);return;}
            var panel=new StackPanel();
            var card=V.Box(panel,"Card",14,16);card.Width=348;var frame=new Border{Child=card,Padding=new Thickness(2)};
            card.UseLayoutRounding=true;TextElement.SetFontFamily(card,TextElement.GetFontFamily(this));
            var pop=new Popup{PlacementTarget=this,Placement=PlacementMode.Top,VerticalOffset=-6,StaysOpen=false,AllowsTransparency=true,Child=frame};
            flyout=pop;
            var top=V.Grid(-1,34,34);panel.Children.Add(top);
            var app=Line(13,true);V.At(top,app);
            var options=V.IconButton("\uE712",L.S("Источник и настройки","Source and settings","来源与设置"),()=>{
                HideCard();Dispatcher.BeginInvoke(new Action(()=>OpenMenu(false)));
            });V.At(top,options,1);
            V.At(top,V.IconButton("\uE711",L.T("Закрыть"),HideCard),2);
            var meta=V.Grid(82,-1);meta.Margin=V.M(10,12);panel.Children.Add(meta);
            var cover=V.Box(null,"Selected",9,0,false);cover.Width=cover.Height=70;cover.HorizontalAlignment=HorizontalAlignment.Left;V.At(meta,cover);
            var name=Line(16,true);name.LineHeight=23;var by=Line(13,false);by.LineHeight=20;
            var label=V.Stack(name,by);label.VerticalAlignment=VerticalAlignment.Center;V.At(meta,label,1);
            var progress=new Slider{Style=(Style)FindResource("SettingSlider"),IsMoveToPointEnabled=true,IsSnapToTickEnabled=false,SmallChange=5,LargeChange=15};
            string seek=L.S("Перемотка","Seek","调整进度");V.Name(progress,"now-seek",seek);
            var times=V.Grid(-1,-1);var from=Line(12,false);var to=Line(12,false);to.HorizontalAlignment=HorizontalAlignment.Right;
            V.At(times,from);V.At(times,to,1);
            var time=V.Stack(progress,times);panel.Children.Add(time);
            var transport=V.Grid(-1,-1,-1,-1,-1);transport.Margin=V.M(10,2);panel.Children.Add(transport);
            var commands=new[]{Transport.Shuffle,Transport.Previous,Transport.PlayPause,Transport.Next,Transport.Repeat};
            var buttons=new Button[5];
            for(int i=0;i<5;i++){
                var command=commands[i];
                var b=V.IconButton("",Caption(command),()=>Execute(command));buttons[i]=b;
                b.HorizontalAlignment=HorizontalAlignment.Center;
                if(i==2){b.Width=b.Height=44;}
                V.At(transport,b,i);
            }
            var pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
            var commit=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
            bool sync=false,editing=false;
            string media=null;
            Action tick=()=>{
                var t=Current;if(t==null||editing||sending)return;
                sync=true;progress.Value=t.Elapsed();sync=false;from.Text=Clock(progress.Value);
            };
            paint=()=>{
                var t=Current;if(t==null){HideCard();return;}
                string key=t.Key+"\n"+t.Title+"\n"+t.Artist;
                if(key!=media){commit.Stop();editing=false;media=key;}
                app.Text=problem??t.App;app.ToolTip=app.Text;
                name.Text=String.IsNullOrEmpty(t.Title)?t.App:t.Title;name.ToolTip=name.Text;
                by.Text=String.IsNullOrEmpty(t.Artist)?(t.Playing?L.T("Сейчас играет"):L.T("На паузе")):t.Artist;by.ToolTip=by.Text;
                cover.Child=t.Cover==null?SpaceArt.Icon("music",44):null;
                if(t.Cover==null)cover.SetResourceReference(Border.BackgroundProperty,"Selected");
                else cover.Background=new ImageBrush(t.Cover){Stretch=Stretch.UniformToFill};
                time.Visibility=t.Duration>0?Visibility.Visible:Visibility.Collapsed;
                sync=true;progress.Maximum=Math.Max(t.Duration,1);sync=false;
                progress.IsEnabled=t.Seek!=null&&!sending;
                progress.ToolTip=t.Seek==null?L.T("Плеер не поддерживает эту команду"):seek;
                ToolTipService.SetShowOnDisabled(progress,true);
                to.Text=Clock(t.Duration);tick();
                string[] glyphs={"\uE8B1","\uE892",t.Playing?"\uE769":"\uE768","\uE893",t.RepeatMode==2?"\uE8ED":"\uE8EE"};
                for(int i=0;i<buttons.Length;i++){
                    var b=buttons[i];var c=commands[i];bool on=i==0&&t.Shuffled||i==4&&t.RepeatMode!=0;
                    b.Content=i==2?(object)V.Box(V.Icon(glyphs[i],20,"OnAccent"),"Accent",22,0,false):V.Icon(glyphs[i],19,on?"Accent":"Ink");
                    string text=Caption(c);V.Name(b,"now-"+c.ToString().ToLowerInvariant(),text);
                    b.IsEnabled=t.Allows(c)&&!sending;
                    b.ToolTip=t.Allows(c)?text:text+" · "+L.T("Плеер не поддерживает эту команду");
                    ToolTipService.SetShowOnDisabled(b,true);
                }
            };
            progress.ValueChanged+=(s,e)=>{
                if(sync||sending)return;
                editing=true;from.Text=Clock(progress.Value);commit.Stop();commit.Start();
            };
            commit.Tick+=(s,e)=>{
                if(progress.IsMouseCaptureWithin||Mouse.LeftButton==MouseButtonState.Pressed)return;
                commit.Stop();editing=false;
                if(pop.IsOpen&&Current!=null&&Current.Seek!=null)SeekTo(Current,progress.Value);
            };
            pulse.Tick+=(s,e)=>tick();
            card.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;HideCard();}};
            pop.Opened+=(s,e)=>{
                var h=PresentationSource.FromVisual(card) as HwndSource;
                if(h!=null&&widget)SetForegroundWindow(h.Handle);
                if(!widget)Keyboard.Focus(buttons[2]);
                pulse.Start();
            };
            pop.Closed+=(s,e)=>{pulse.Stop();commit.Stop();if(flyout==pop){flyout=null;paint=null;}};
            paint();pop.IsOpen=true;
        }
        async void SeekTo(MusicTrack t,double position){
            if(t!=Current||sending||t.Seek==null)return;
            sending=true;Update(items,null);bool ok=false;
            try{ok=await SendWithTimeout(()=>t.Seek(position));if(ok){t.Sample=DateTime.UtcNow;t.Position=position;}}
            catch(Exception){ok=false;}
            finally{sending=false;}
            if(!ok)Failure(L.T("Плеер отклонил команду"));
            else{Update(items,null);Refresh();}
        }
    }
}

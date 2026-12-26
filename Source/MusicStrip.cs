using System;
using System.IO;
using System.Windows.Documents;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Shape=System.Windows.Shapes.Path;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed partial class MusicStrip:Border {
        readonly MusicSessions sessions=new MusicSessions();
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1800)};
        readonly Button source,previous,play,next;
        readonly TextBlock song,artist;
        readonly Shape playGlyph;
        readonly Border art,disc;
        readonly StackPanel label,controls;
        readonly DropShadowEffect shadow=new DropShadowEffect{BlurRadius=4,ShadowDepth=1,Direction=270};
        static readonly Geometry Play=Geometry.Parse("M 4,2 L 13,8 4,14 Z");
        static readonly Geometry Pause=Geometry.Parse("M 3.5,2.5 H 6.2 V 13.5 H 3.5 Z M 9.8,2.5 H 12.5 V 13.5 H 9.8 Z");
        static readonly Geometry Skip=Geometry.Parse("M 2.5,2.4 L 10.8,8 2.5,13.6 Z M 11.6,2.8 H 13.5 V 13.2 H 11.6 Z");
        static Shape Symbol(Geometry geometry,bool invert,bool flip){
            var shape=new Shape{Data=geometry,Width=16,Height=16,Stretch=Stretch.None,VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Center,StrokeLineJoin=PenLineJoin.Round,StrokeThickness=.65,SnapsToDevicePixels=false};
            shape.SetResourceReference(Shape.FillProperty,invert?"Canvas":"Ink");shape.SetResourceReference(Shape.StrokeProperty,invert?"Canvas":"Ink");
            if(flip)shape.RenderTransform=new RotateTransform(180,8,8);
            return shape;
        }
        internal bool CanDrag(Button b){return b==source;}
        internal void Restyle(){
            double opacity=(100-MusicLook.Transparency)/100.0;
            var tint=Skin.Dark?Color.FromRgb(26,29,37):Color.FromRgb(253,254,255);
            tint.A=(byte)Math.Round(255*opacity);
            Background=new SolidColorBrush(tint);
            shadow.Color=Skin.Dark?Colors.Black:Colors.White;
            shadow.Opacity=MusicLook.Transparency/100.0*.85;
            var effect=MusicLook.Transparency>35?shadow:null;
            controls.Effect=label.Effect=effect;
        }
        readonly bool widget;
        bool reading,sending,refreshAgain,spotify;
        static string RightClick {get{return L.S("Правая кнопка — плеер и настройки","Right-click for players and settings","右键选择播放器和设置");}}
        string preferred,problem;
        static string Preference{get{return System.IO.Path.Combine(Platform.UserStore,"music-source.txt");}}
        DateTime readAt;
        void Choose(string key){
            string path=Preference;Platform.EnsureNormal(path);
            if(key==null){if(File.Exists(path))File.Delete(path);}
            else Platform.AtomicWrite(path,System.Text.Encoding.UTF8.GetBytes(key));
            readAt=DateTime.MinValue;preferred=key;Refresh();
        }
        void LoadChoice(){
            try{
                string path=Preference;
                var file=new FileInfo(path);
                if(!file.Exists){preferred=null;readAt=DateTime.MinValue;return;}
                if(file.LastWriteTimeUtc==readAt)return;
                Platform.EnsureNormal(path);
                preferred=file.Length>0&&file.Length<=2048?File.ReadAllText(path):null;
                readAt=file.LastWriteTimeUtc;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        MusicTrack[] items=new MusicTrack[0];
        MusicTrack Current{get{return items.FirstOrDefault();}}
        System.Windows.Controls.ContextMenu menu;
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
        internal bool MenuOpen{get{return Expanded||menu!=null&&menu.IsOpen;}}
        static TextBlock Line(double size,bool bold){
            var t=V.Text("",size,bold?"Ink":"Muted",bold);
            t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;
            t.LineHeight=bold?16:14;t.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            return t;
        }
        internal MusicStrip(bool standalone){
            spotify=MusicLaunch.Preferred();widget=standalone;TextElement.SetFontFamily(this,new FontFamily("Segoe UI Variable Text, Segoe UI"));FlowDirection=FlowDirection.LeftToRight;
            UseLayoutRounding=true;CornerRadius=new CornerRadius(9);
            var row=V.Grid(-1,0);Child=row;
            // Transparent layered windows only receive input over pixels with non-zero alpha.
            if(widget)row.Background=Skin.Brush("#01000000");
            var info=V.Grid(34,-1);song=Line(12.5,true);artist=Line(11.5,false);
            artist.SetResourceReference(TextBlock.ForegroundProperty,"Ink");artist.Opacity=.81;
            label=V.Stack(song,artist);label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(6,0,6,0);
            art=V.Box(null,"Selected",6,0,false);art.Width=art.Height=30;art.VerticalAlignment=VerticalAlignment.Center;
            V.At(info,art);V.At(info,label,1);
            source=V.Flat(info,ShowCard,L.T("Выбор плеера"));source.Margin=new Thickness(3,1,1,1);source.MinHeight=0;
            V.Name(source,"music-source",L.T("Выбор плеера"));V.At(row,source);
            controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,4,0)};
            previous=TransportButton(Symbol(Skip,false,true),Transport.Previous);
            playGlyph=Symbol(Play,true,false);
            disc=V.Box(playGlyph,"Ink",16,0,false);disc.Width=disc.Height=26;
            play=TransportButton(disc,Transport.PlayPause);
            next=TransportButton(Symbol(Skip,false,false),Transport.Next);
            V.At(row,controls,1);
            Restyle();
            SizeChanged+=(s,e)=>Fit(e.NewSize.Width,e.NewSize.Height);
            IsVisibleChanged+=(s,e)=>{if(!IsVisible)HideCard();};
            MouseRightButtonUp+=(s,e)=>{e.Handled=true;OpenMenu(false);};
            timer.Tick+=(s,e)=>Refresh();
            Loaded+=(s,e)=>{MusicLook.Changed+=Restyle;Skin.PaletteChanged+=Restyle;Restyle();if(!standalone)Start();};
            Unloaded+=(s,e)=>{MusicLook.Changed-=Restyle;Skin.PaletteChanged-=Restyle;if(!standalone)Stop();};
            Update(new MusicTrack[0],null);
        }
        internal void Fit(double width,double height){
            label.Visibility=width<225?Visibility.Collapsed:Visibility.Visible;
            controls.Visibility=width<139?Visibility.Collapsed:Visibility.Visible;
            double size=Math.Max(22,Math.Min(30,Math.Floor(height-5)));
            art.Width=art.Height=Math.Min(size,30);
            disc.Width=disc.Height=Math.Min(size,26);
            foreach(Button b in controls.Children)b.Height=size;
            if(height<35)artist.Visibility=Visibility.Collapsed;else artist.Visibility=Visibility.Visible;
        }
        Button TransportButton(UIElement icon,Transport command){
            var btn=V.Flat(icon,()=>Execute(command),Caption(command));
            btn.Width=30;btn.Height=30;btn.MinHeight=0;btn.HorizontalContentAlignment=HorizontalAlignment.Center;btn.VerticalContentAlignment=VerticalAlignment.Center;
            btn.Margin=new Thickness(1,0,1,0);btn.Focusable=!widget;
            controls.Children.Add(btn);return btn;
        }
        string Caption(Transport command){
            if(command==Transport.Shuffle)return Current!=null&&Current.Shuffled?L.S("Выключить перемешивание","Disable shuffle","关闭随机播放"):L.S("Перемешать","Shuffle","随机播放");
            if(command==Transport.Repeat)return Current!=null&&Current.RepeatMode==1?L.S("Повторять один трек","Repeat one","单曲循环"):
                Current!=null&&Current.RepeatMode==2?L.S("Без повтора","Disable repeat","关闭循环"):L.S("Повторять всё","Repeat all","列表循环");
            return command==Transport.Previous?L.T("Предыдущий трек"):command==Transport.Next?L.T("Следующий трек"):
                Current==null?MusicLaunch.ActionText(spotify):Current.Playing?L.T("Пауза"):L.T("Воспроизвести");
        }
        void ButtonState(Button b,Transport command){
            string caption=Caption(command);
            bool enabled=Current==null?command==Transport.PlayPause:Current.Allows(command);
            b.IsEnabled=enabled&&!sending;
            b.ToolTip=enabled?caption:Current==null?L.T("Сначала включите музыку"):L.T("Плеер не поддерживает эту команду");
            ToolTipService.SetShowOnDisabled(b,true);V.Name(b,"music-"+command.ToString().ToLowerInvariant(),caption);
        }
        internal void Update(MusicTrack[] tracks,string error){
            items=tracks;
            // A saved session may have closed. Keep real active players usable.
            problem=error;
            var t=Current;
            string title=t==null?(spotify?"Spotify":L.S("Медиаплеер","Media Player","媒体播放器")):String.IsNullOrEmpty(t.Title)?t.App:t.Title;
            string sub=error??(t==null?L.T("Открыть"):String.IsNullOrEmpty(t.Artist)?String.IsNullOrEmpty(t.Title)?t.Playing?L.T("Сейчас играет"):L.T("На паузе"):t.App:t.Artist);
            song.Text=title;artist.Text=sub;
            string click=t==null?MusicLaunch.ActionText(spotify):CardLabel;
            V.Name(source,"music-source",click);
            source.ToolTip=(t==null?"":title+" · "+sub+"\n")+click+"\n"+RightClick;
            if(t!=null&&t.Cover!=null){
                art.Child=null;art.Background=new ImageBrush(t.Cover){Stretch=Stretch.UniformToFill};
            }else{
                if(art.Child==null){
                    art.Background=Brushes.Transparent;
                    var logo=SpaceArt.Icon("music",30);logo.ClearValue(WidthProperty);logo.ClearValue(HeightProperty);
                    art.Child=logo;
                }
            }
            playGlyph.Data=t!=null&&t.Playing?Pause:Play;
            ButtonState(previous,Transport.Previous);ButtonState(play,Transport.PlayPause);ButtonState(next,Transport.Next);
            if(paint!=null)paint();
        }
        internal void Start(){timer.Start();Refresh();}
        internal void Stop(){HideCard();timer.Stop();if(menu!=null)menu.IsOpen=false;}
        async void Refresh(){
            if(!timer.IsEnabled)return;
            if(reading||sending){refreshAgain=true;return;}
            reading=true;refreshAgain=false;
            try{
                MusicLook.Read();LoadChoice();spotify=MusicLaunch.Preferred();string key=preferred;
                var tracks=await Task.Run(()=>sessions.Read(key));
                if(key==preferred&&timer.IsEnabled&&!sending)Update(tracks,null);
            }catch{if(timer.IsEnabled)Update(new MusicTrack[0],L.T("Windows не отвечает"));}
            finally{reading=false;if(refreshAgain&&!sending)Refresh();}
        }
        void Failure(string reason){
            Update(items,reason);
            if(widget&&(!IsVisible||label.Visibility!=Visibility.Visible))OpenMenu(!IsVisible);
        }
        void Launch(bool useSpotify,bool remember){
            try{
                string target=MusicLaunch.Target(useSpotify);
                if(target==null){
                    if(!useSpotify){OpenFile();return;}
                    Failure(L.S("Spotify не установлен","Spotify is not installed","未安装 Spotify"));return;
                }
                Platform.Open(target);
                if(remember){
                    MusicLaunch.Save(useSpotify);spotify=useSpotify;
                    Choose(null);
                    Update(items,null);
                }
            }catch{Failure(L.S("Не удалось открыть плеер","Couldn't open the player","无法打开播放器"));}
        }
        void OpenFile(){
            try{
                var dlg=new OpenFileDialog{Title=L.T("Открыть в вашем плеере"),Filter=L.T("Музыка|*.mp3;*.wav;*.flac;*.m4a;*.ogg;*.opus;*.aac;*.wma"),CheckFileExists=true};
                if(dlg.ShowDialog()!=true)return;
                string ext=System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
                if(!new[]{".mp3",".wav",".flac",".m4a",".ogg",".opus",".aac",".wma"}.Contains(ext))return;
                Platform.Open(dlg.FileName);
            }catch{Failure(L.T("Не удалось открыть файл"));}
        }
        internal async void Execute(Transport command){
            if(sending)return;
            var t=Current;
            if(t==null){if(command==Transport.PlayPause)Launch(spotify,false);return;}
            if(!t.Allows(command))return;
            sending=true;Update(items,null);
            bool ok=false;
            try{ok=await Task.Run(()=>t.Send(command));if(ok)await Task.Delay(130);}catch{}
            finally{sending=false;}
            if(ok){Update(items,null);Refresh();}
            else Failure(L.T("Плеер отклонил команду"));
        }
        void MenuItem(System.Windows.Controls.ContextMenu m,string caption,string glyph,Action action,bool selected=false){
            var row=V.Grid(24,-1);
            V.At(row,V.Icon(selected?"\uE73E":glyph,15,selected?"Accent":"Muted"));
            var text=V.Text(caption,13,selected?"Accent":"Ink",selected);text.Margin=new Thickness(7,0,6,0);V.At(row,text,1);
            var item=new MenuItem{Header=row,Style=(Style)FindResource("TrayCommand")};
            V.Name(item,"music-menu-"+m.Items.Count,caption);
            item.Click+=(s,e)=>{m.IsOpen=false;Dispatcher.BeginInvoke(new Action(()=>{
                try{action();}catch{Failure(L.T("Не удалось выполнить действие"));}
            }));};
            m.Items.Add(item);
        }
        void Section(System.Windows.Controls.ContextMenu m,string caption){
            var heading=V.Text(caption,12,"Muted",true);
            heading.Margin=new Thickness(5,2,5,0);
            m.Items.Add(new MenuItem{Header=heading,IsEnabled=false,Style=(Style)FindResource("TrayCommand")});
        }
        void Divider(System.Windows.Controls.ContextMenu m){m.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});}
        internal void OpenMenu(bool tray){
            if(Expanded)HideCard();
            if(menu!=null&&menu.IsOpen){menu.IsOpen=false;return;}
            var m=new System.Windows.Controls.ContextMenu{Placement=tray?PlacementMode.MousePoint:PlacementMode.Top,PlacementTarget=tray?null:this,
                VerticalOffset=tray?0:-6,Style=(Style)FindResource("TrayPopup"),MaxHeight=Math.Min(560,SystemParameters.WorkArea.Height-20),
                FontFamily=TextElement.GetFontFamily(this),UseLayoutRounding=true,SnapsToDevicePixels=true,FlowDirection=FlowDirection};
            menu=m;
            var header=V.Stack(Line(13,true),Line(12,false));header.Margin=new Thickness(12,7,10,7);
            ((TextBlock)header.Children[0]).Text=song.Text;((TextBlock)header.Children[1]).Text=problem??artist.Text;
            var top=new MenuItem{IsEnabled=false,Header=header,Style=(Style)FindResource("TrayCommand")};
            m.Items.Add(top);Divider(m);
            if(Current!=null){
                if(IsVisible)MenuItem(m,CardLabel,"\uE8D6",ShowCard);
                foreach(var c in new[]{Transport.Previous,Transport.PlayPause,Transport.Next}){
                    if(Current.Allows(c))MenuItem(m,Caption(c),c==Transport.Previous?"\uE892":c==Transport.Next?"\uE893":Current.Playing?"\uE769":"\uE768",()=>Execute(c));
                }
                if(Current.CanPlay||Current.CanBack||Current.CanNext)Divider(m);
            }
            if(items.Length>0)MenuItem(m,L.T("Активный плеер"),"\uE8D6",()=>Choose(null),preferred==null||!items.Any(t=>t.Key==preferred));
            foreach(var track in items){
                string name=track.App+(track.Playing?L.T("  ·  играет"):"");
                if(items.Count(t=>t.App==track.App)>1)name+="  "+(Array.IndexOf(items,track)+1);
                MenuItem(m,name,"\uE8D6",()=>Choose(track.Key),preferred==track.Key);
            }
            if(items.Length>0)Divider(m);
            Section(m,L.S("Запустить и запомнить","Open and remember","打开并记住选择"));
            if(MusicLaunch.Target(false)!=null)MenuItem(m,MusicLaunch.Name(false),"\uE768",()=>Launch(false,true),!spotify);
            if(MusicLaunch.Target(true)!=null)MenuItem(m,"Spotify","\uE8D6",()=>Launch(true,true),spotify);
            MenuItem(m,L.T("Открыть аудиофайл"),"\uE8E5",OpenFile);
            if(widget){
                Divider(m);
                var tuning=new MusicTuning(true);
                m.Items.Add(new MenuItem{Header=tuning,StaysOpenOnClick=true,Style=(Style)FindResource("TrayCommand")});
                Divider(m);
            }
            if(widget)MenuItem(m,L.T("Выключить панель и автозапуск"),"\uE711",MusicHost.Disable);
            m.Opened+=(s,e)=>{
                var h=PresentationSource.FromVisual(m) as HwndSource;
                if(h!=null&&widget){
                    SetForegroundWindow(h.Handle);
                    h.AddHook(MenuKey);
                }
            };
            m.Closed+=(s,e)=>{if(menu==m)menu=null;};m.IsOpen=true;
        }
        IntPtr MenuKey(IntPtr hwnd,int message,IntPtr key,IntPtr data,ref bool handled){
            if(message==0x100&&key.ToInt32()==27&&menu!=null&&menu.IsOpen){handled=true;menu.IsOpen=false;}
            return IntPtr.Zero;
        }
    }
}

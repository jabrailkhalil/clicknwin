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
        MusicSessions sessions=new MusicSessions();
        Task<MusicTrack[]> stalled;
        static async void Observe(Task task){try{await task.ConfigureAwait(false);}catch{}}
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
        bool reading,sending,refreshAgain,spotify,launching;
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
        MenuItem nowPlaying;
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
            IsVisibleChanged+=(s,e)=>{
                if(!IsVisible){HideCard();if(menu!=null)menu.IsOpen=false;}
            };
            if(!widget)MouseRightButtonUp+=(s,e)=>{e.Handled=true;OpenMenu(false);};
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
            if(height<35||String.IsNullOrEmpty(artist.Text))artist.Visibility=Visibility.Collapsed;else artist.Visibility=Visibility.Visible;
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
            b.IsEnabled=enabled&&!sending&&!launching;
            b.ToolTip=enabled?caption:Current==null?L.T("Сначала включите музыку"):L.T("Плеер не поддерживает эту команду");
            ToolTipService.SetShowOnDisabled(b,true);V.Name(b,"music-"+command.ToString().ToLowerInvariant(),caption);
        }
        internal void Update(MusicTrack[] tracks,string error){
            // A preference can change in another window while metadata is loading.
            items=MusicSessions.Allowed(tracks,MusicSessions.Excluded());
            // A saved session may have closed. Keep real active players usable.
            problem=error;
            var t=Current;
            // Do not let an open "Now playing" command launch an app after
            // its session disappears. Keep the remaining commands accessible.
            if(nowPlaying!=null)nowPlaying.Visibility=t==null?Visibility.Collapsed:Visibility.Visible;
            string title=t==null?(spotify?"Spotify":L.S("Медиаплеер","Media Player","媒体播放器")):String.IsNullOrEmpty(t.Title)?t.App:t.Title;
            string sub=error??(t==null?(launching?L.S("Запуск…","Starting…","正在启动…"):""):String.IsNullOrEmpty(t.Artist)?String.IsNullOrEmpty(t.Title)?t.Playing?L.T("Сейчас играет"):L.T("На паузе"):t.App:t.Artist);
            song.Text=title;artist.Text=sub;artist.Visibility=String.IsNullOrEmpty(sub)||art.Height<30?Visibility.Collapsed:Visibility.Visible;
            string click=t==null?MusicLaunch.ActionText(spotify):CardLabel;
            V.Name(source,"music-source",click);
            source.ToolTip=(t==null?"":title+" · "+sub+"\n")+click+"\n"+RightClick;
            source.IsEnabled=!launching;
            if(t!=null&&t.Cover!=null){
                art.Child=null;art.Background=new ImageBrush(t.Cover){Stretch=Stretch.UniformToFill};
            }else{
                bool branded=t==null?spotify:t.App=="Spotify";
                if(art.Child==null||!Object.Equals(art.Tag,branded)){
                    art.Tag=branded;art.Background=Brushes.Transparent;
                    if(branded){
                        var circle=new Grid{Width=28,Height=28};
                        circle.Children.Add(new System.Windows.Shapes.Ellipse{Fill=Brushes.White});
                        circle.Children.Add(new Shape{Data=Geometry.Parse("M5,10 Q14,6.6 23,11 M6.5,14 Q14,11 21.5,15 M8,18 Q14,15.8 20,19"),
                            Stroke=Skin.Brush("#1B2432"),StrokeThickness=2.2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
                        art.Child=new Viewbox{Child=circle};
                    }else art.Child=new Viewbox{Child=SpaceArt.Icon("music",30)};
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
                // A synchronous call into a disconnected media provider can hang
                // before WinRT returns an async operation. Allow one replacement
                // reader, never a new worker on every timer tick.
                var reader=sessions;
                var read=Task.Run(()=>reader.Read(key));
                if(await Task.WhenAny(read,Task.Delay(4600))!=read){
                    if(timer.IsEnabled)Update(items,L.T("Windows не отвечает"));
                    if(stalled==null||stalled.IsCompleted){
                        stalled=read;Observe(read);sessions=new MusicSessions();
                        return;
                    }
                }
                var tracks=await read;
                if(key==preferred&&timer.IsEnabled&&!sending)Update(tracks,null);
            }catch{if(timer.IsEnabled)Update(items,L.T("Windows не отвечает"));}
            finally{reading=false;if(refreshAgain&&!sending)Refresh();}
        }
        void Failure(string reason){
            Update(items,reason);
            if(widget&&(!IsVisible||label.Visibility!=Visibility.Visible))OpenMenu(!IsVisible);
        }
        internal Func<bool,Task> ActivatePlayer=MusicLaunch.Start;
        async void Launch(bool useSpotify){
            if(launching)return;
            launching=true;Update(items,null);
            string message=null;
            try{
                await ActivatePlayer(useSpotify);
                await Task.Delay(320);
            }catch(FileNotFoundException){message=L.S("Плеер не найден","Player not found","找不到播放器");}
            catch{message=L.S("Не удалось открыть плеер","Couldn't open the player","无法打开播放器");}
            finally{launching=false;Update(items,message);}
            if(message==null)Refresh();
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
        static async Task<bool> SendWithTimeout(Func<Task<bool>> request){
            var operation=Task.Run(request);
            if(await Task.WhenAny(operation,Task.Delay(3200)).ConfigureAwait(false)==operation)return await operation.ConfigureAwait(false);
            Observe(operation);return false;
        }
        internal async void Execute(Transport command){
            if(sending)return;
            var t=Current;
            if(t==null){if(command==Transport.PlayPause)Launch(spotify);return;}
            if(!t.Allows(command))return;
            sending=true;Update(items,null);
            bool ok=false;
            try{
                ok=await SendWithTimeout(()=>t.Send(command));
                if(ok)await Task.Delay(130);
            }catch{}
            finally{sending=false;}
            if(ok){Update(items,null);Refresh();}
            else Failure(L.T("Плеер отклонил команду"));
        }
        MenuItem MenuItem(System.Windows.Controls.ContextMenu m,string caption,string glyph,Action action,bool selected=false){
            var row=V.Grid(24,-1);
            V.At(row,V.Icon(glyph,15,selected?"Accent":"Muted"));
            var text=V.Text(caption,13,selected?"Accent":"Ink",selected);text.Margin=new Thickness(7,0,6,0);V.At(row,text,1);
            var item=new MenuItem{Header=row,Style=(Style)FindResource("TrayCommand")};
            V.Name(item,"music-menu-"+m.Items.Count,caption);
            item.Click+=(s,e)=>{m.IsOpen=false;Dispatcher.BeginInvoke(new Action(()=>{
                try{action();}catch{Failure(L.T("Не удалось выполнить действие"));}
            }));};
            m.Items.Add(item);return item;
        }
        void Section(System.Windows.Controls.ContextMenu m,string caption){
            var heading=V.Text(caption,12,"Muted",true);
            heading.Margin=new Thickness(5,2,5,0);
            m.Items.Add(new MenuItem{Header=heading,IsEnabled=false,Style=(Style)FindResource("TrayCommand")});
        }
        void Divider(System.Windows.Controls.ContextMenu m){m.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});}
        internal void OpenMenu(bool tray){
            if(Expanded)HideCard();
            if(menu!=null&&menu.IsOpen){
                if(menu.IsVisible&&PresentationSource.FromVisual(menu)!=null)return;
                menu.IsOpen=false;
            }
            var m=new System.Windows.Controls.ContextMenu{Placement=tray?PlacementMode.MousePoint:PlacementMode.Top,PlacementTarget=tray?null:this,
                VerticalOffset=tray?0:-6,Style=(Style)FindResource("TrayPopup"),MaxHeight=Math.Min(560,SystemParameters.WorkArea.Height-20),
                FontFamily=TextElement.GetFontFamily(this),UseLayoutRounding=true,SnapsToDevicePixels=true,FlowDirection=FlowDirection};
            menu=m;
            m.MinWidth=205;m.MaxWidth=300;
            if(IsVisible&&Current!=null)nowPlaying=MenuItem(m,CardLabel,"\uE8D6",()=>{if(Current!=null)ShowCard();});
            MenuItem(m,L.S("Выбрать плеер","Choose player","选择播放器"),"\uE8D6",()=>PlayerPicker(tray));
            MenuItem(m,L.T("Открыть аудиофайл"),"\uE8E5",OpenFile);
            if(widget){
                Divider(m);
                MenuItem(m,L.S("Настройки плеера","Player settings","播放器设置"),"\uE713",()=>{
                    if(Shell.Resident!=null)Shell.Resident.PlayerSettings();
                    else Platform.Open(Platform.Exe);
                });
            }
            m.Opened+=(s,e)=>{
                var h=PresentationSource.FromVisual(m) as HwndSource;
                if(h!=null&&widget){
                    SetForegroundWindow(h.Handle);
                    h.AddHook(MenuKey);
                }
            };
            m.Closed+=(s,e)=>{if(menu==m){menu=null;nowPlaying=null;}};m.IsOpen=true;
        }
        void PlayerPicker(bool tray){
            var m=new System.Windows.Controls.ContextMenu{Placement=tray?PlacementMode.MousePoint:PlacementMode.Top,PlacementTarget=tray?null:this,
                VerticalOffset=tray?0:-6,Style=(Style)FindResource("TrayPopup"),MinWidth=215,MaxWidth=320,
                FontFamily=TextElement.GetFontFamily(this),UseLayoutRounding=true,SnapsToDevicePixels=true};
            menu=m;
            if(items.Length>0){
                MenuItem(m,L.T("Активный плеер"),"\uE768",()=>Choose(null),preferred==null);
                foreach(var track in items){
                    string caption=track.App+(track.Playing?L.T("  ·  играет"):"");
                    if(items.Count(t=>t.App==track.App)>1)caption+="  "+(Array.IndexOf(items,track)+1);
                    MenuItem(m,caption,"\uE8D6",()=>Choose(track.Key),preferred==track.Key);
                }
                Divider(m);
            }
            var active=items.Select(t=>t.SourceId).Where(MusicSessions.ValidId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var excluded=MusicSessions.Excluded();
            if(active.Length!=0)Section(m,L.S("Исключить источник","Exclude source","排除来源"));
            foreach(string id in active)
                MenuItem(m,MusicSessions.Friendly(id),"\uE711",()=>SetExcluded(id,true)).ToolTip=id;
            if(excluded.Count!=0)Section(m,L.S("Вернуть источник","Restore source","恢复来源"));
            foreach(string id in excluded)
                MenuItem(m,MusicSessions.Friendly(id),"\uE8A7",()=>SetExcluded(id,false)).ToolTip=id;
            if(active.Length+excluded.Count>0)Divider(m);
            Section(m,L.S("Если ничего не играет","When idle","空闲时打开"));
            foreach(bool flag in new[]{true,false}){
                if(MusicLaunch.Target(flag)==null)continue;
                MenuItem(m,MusicLaunch.Name(flag),"\uE768",()=>{
                    var match=items.FirstOrDefault(x=>flag?x.App=="Spotify":x.Key.IndexOf("ZuneMusic",StringComparison.OrdinalIgnoreCase)>=0);
                    MusicLaunch.Save(flag);spotify=flag;
                    Choose(match==null?null:match.Key);
                    if(match==null)Launch(flag);
                },spotify==flag);
            }
            m.Opened+=(s,e)=>{var h=PresentationSource.FromVisual(m) as HwndSource;if(h!=null&&widget){SetForegroundWindow(h.Handle);h.AddHook(MenuKey);}};
            m.Closed+=(s,e)=>{if(menu==m){menu=null;nowPlaying=null;}};m.IsOpen=true;
        }
        void SetExcluded(string id,bool exclude){
            var excluded=MusicSessions.Excluded();
            if(exclude)excluded.Add(id);else excluded.Remove(id);
            Choices.Save(MusicSessions.Exclusions,excluded);
            bool reset=exclude&&items.Any(t=>t.SourceId==id&&t.Key==preferred);
            Update(items,null);
            if(reset)Choose(null);else Refresh();
        }
        IntPtr MenuKey(IntPtr hwnd,int message,IntPtr key,IntPtr data,ref bool handled){
            if(message==0x100&&key.ToInt32()==27&&menu!=null&&menu.IsOpen){handled=true;menu.IsOpen=false;}
            return IntPtr.Zero;
        }
    }
}

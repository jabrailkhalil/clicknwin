using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal static class V {
        static readonly Dictionary<string,BitmapSource> Photos=new Dictionary<string,BitmapSource>();
        internal static BitmapSource Picture(string asset){
            BitmapSource result;
            if(!Photos.TryGetValue(asset,out result)){
                using(var data=new System.IO.MemoryStream(Platform.Resource("fluent."+asset+".png"))){
                    result=BitmapFrame.Create(data,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                    result.Freeze();Photos.Add(asset,result);
                }
            }
            return result;
        }
        internal static Image Fluent(string name,int size=22){
            var img=new Image{Source=Picture(name),Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center};
            RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);return img;
        }
        internal static Brush B(string key){return (Brush)Application.Current.FindResource(key);}
        internal static Thickness M(double top,double bottom){return new Thickness(0,top,0,bottom);}
        internal static Grid Grid(params double[] sizes){
            var grid=new Grid();
            foreach(double n in sizes)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=n<0?new GridLength(-n,GridUnitType.Star):n==0?GridLength.Auto:new GridLength(n)});
            return grid;
        }
        internal static void At(Grid g,UIElement item,int col=0,int row=0){System.Windows.Controls.Grid.SetColumn(item,col);System.Windows.Controls.Grid.SetRow(item,row);g.Children.Add(item);}
        internal static void Rows(Grid grid,params double[] sizes){
            foreach(double n in sizes)grid.RowDefinitions.Add(new RowDefinition{Height=n<0?new GridLength(-n,GridUnitType.Star):n==0?GridLength.Auto:new GridLength(n)});
        }
        internal static TextBlock Text(string text,double size=14,string tone="Ink",bool bold=false){
            var t=new TextBlock{Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
            t.SetResourceReference(TextBlock.ForegroundProperty,tone);return t;
        }
        internal static TextBlock Icon(string glyph,double size=19,string tone="Muted"){
            var t=Text(glyph,size,tone);t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");t.TextWrapping=TextWrapping.NoWrap;
            t.HorizontalAlignment=HorizontalAlignment.Center;t.TextAlignment=TextAlignment.Center;return t;
        }
        internal static Border Box(UIElement child,string background="Card",double radius=10,double padding=0,bool line=true){
            var b=new Border{Child=child,CornerRadius=new CornerRadius(radius),Padding=new Thickness(padding),BorderThickness=new Thickness(line?1:0)};
            b.SetResourceReference(Border.BackgroundProperty,background);b.SetResourceReference(Border.BorderBrushProperty,"Line");return b;
        }
        // WPF's native indeterminate bar draws an opaque light strip in dark mode.
        // Keep the track in the palette and animate only the accent on screen.
        internal static ProgressBar Meter(double height=4,bool indeterminate=true){
            var bar=new ProgressBar{Height=height,IsIndeterminate=indeterminate,IsHitTestVisible=false,
                Template=(ControlTemplate)Application.Current.FindResource("ActivityMeter")};
            bar.SetResourceReference(Control.ForegroundProperty,"Accent");
            bar.SetResourceReference(Control.BackgroundProperty,"Line");
            if(indeterminate){
                bar.IsVisibleChanged+=(s,e)=>{
                    if(bar.IsVisible)bar.ApplyTemplate();
                    var fill=bar.Template.FindName("PART_Indicator",bar) as Border;
                    if(fill==null)return;
                    fill.OpacityMask=null;
                    if(!bar.IsVisible)return;
                    var motion=new TranslateTransform();
                    var mask=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0),RelativeTransform=motion};
                    mask.GradientStops.Add(new GradientStop(Colors.Transparent,.35));
                    mask.GradientStops.Add(new GradientStop(Colors.White,.36));
                    mask.GradientStops.Add(new GradientStop(Colors.White,.64));
                    mask.GradientStops.Add(new GradientStop(Colors.Transparent,.65));
                    fill.OpacityMask=mask;
                    if(SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast){
                        var slide=new System.Windows.Media.Animation.DoubleAnimation(
                            -.65,.65,TimeSpan.FromSeconds(1.7)){RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever};
                        if(RenderCapability.Tier==0)System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(slide,15);
                        motion.BeginAnimation(TranslateTransform.XProperty,slide);
                    }
                };
            }
            return bar;
        }
        internal static void OnCheck(CheckBox box,Action change){
            RoutedEventHandler changed=(s,e)=>change();
            box.Checked+=changed;box.Unchecked+=changed;
        }
        internal static Button Btn(string label,Action action,bool primary=false){
            var b=new Button{Content=label,FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal};
            if(primary){b.SetResourceReference(Control.BackgroundProperty,"Accent");b.SetResourceReference(Control.ForegroundProperty,"OnAccent");b.BorderThickness=new Thickness(0);}
            b.Click+=(s,e)=>action();return b;
        }
        internal static Button Flat(UIElement content,Action action,string name){
            var b=new Button{Content=content,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
            AutomationProperties.SetName(b,name);b.Click+=(s,e)=>action();return b;
        }
        internal static Button IconButton(string glyph,string name,Action action){
            var b=Flat(Icon(glyph,18,"Muted"),action,name);b.Width=36;b.Height=36;b.ToolTip=name;return b;
        }
        internal static Border IconTile(string glyph,string hex,int size=38){
            var c=(Color)ColorConverter.ConvertFromString(hex);
            if(!Skin.Dark){c=Color.FromRgb((byte)(c.R*.61),(byte)(c.G*.61),(byte)(c.B*.61));}
            var ico=Icon(glyph,size*.46);ico.Foreground=new SolidColorBrush(c);
            var border=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(8),Child=ico,
                Background=new SolidColorBrush(Color.FromArgb((byte)(Skin.Dark?24:19),c.R,c.G,c.B)),VerticalAlignment=VerticalAlignment.Center};
            return border;
        }
        internal static Image Img(string asset,int px){return new Image{Source=Platform.AssetIcon(asset,px),Width=px,Height=px,Stretch=Stretch.Uniform};}
        internal static void Name(FrameworkElement e,string id,string name){AutomationProperties.SetAutomationId(e,id);AutomationProperties.SetName(e,name);}
        internal static StackPanel Stack(params UIElement[] parts){var s=new StackPanel();foreach(var p in parts)s.Children.Add(p);return s;}
        internal static Border Rule(){var b=new Border{Height=1};b.SetResourceReference(Border.BackgroundProperty,"Line");return b;}
        internal static ScrollViewer Scroll(UIElement content){return new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};}
    }
    internal class Sheet : Window {
        internal readonly StackPanel Body=new StackPanel();
        internal readonly WrapPanel Actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        internal Sheet(Window parent,string title,string hint,bool big=false){
            Owner=parent;Language=L.Tag;Title=title+" · "+Brand.DisplayName;UseLayoutRounding=true;SnapsToDevicePixels=true;Icon=parent.Icon;WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Brand.Attach(this);
            ShowInTaskbar=false;FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
            Width=Math.Min(big?720:530,SystemParameters.WorkArea.Width-36);MaxHeight=SystemParameters.WorkArea.Height-40;
            SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.CanResize;MinWidth=Math.Min(big?560:400,Width);
            SetResourceReference(BackgroundProperty,"Canvas");SetResourceReference(ForegroundProperty,"Ink");
            var root=new Grid();V.Rows(root,0,-1,0);new WindowFrame(this).Show(root,null);root.SetResourceReference(Panel.BackgroundProperty,"Card");
            var text=V.Stack(V.Text(title,22,"Ink",true));
            if(!String.IsNullOrEmpty(hint)){var h=V.Text(hint,14,"Muted");h.Margin=V.M(7,0);text.Children.Add(h);}
            text.Margin=new Thickness(24,20,24,16);V.At(root,text);
            var sc=V.Scroll(Body);sc.Margin=new Thickness(24,0,24,22);
            sc.MaxHeight=Math.Max(110,Math.Min(big?450:330,SystemParameters.WorkArea.Height-310));V.At(root,sc,0,1);
            Actions.Margin=new Thickness(22,14,22,14);
            var footer=V.Box(Actions,"Canvas",0,0);footer.BorderThickness=new Thickness(0,1,0,0);V.At(root,footer,0,2);
            SourceInitialized+=(s,e)=>Skin.Chrome(this);PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
        }
        internal Button ActionButton(string name,bool positive,bool primary){
            var b=V.Btn(name,()=>DialogResult=positive,primary);b.MinWidth=100;b.Margin=new Thickness(7,0,0,0);
            Actions.Children.Add(b);return b;
        }
        internal static bool Confirm(Window parent,string title,string detail,string action){
            var w=new Sheet(parent,title,detail);var cancel=w.ActionButton(L.T("Отмена"),false,false);cancel.IsCancel=true;cancel.IsDefault=true;
            w.ActionButton(action,true,true);return w.ShowDialog()==true;
        }
        internal static void Report(Window parent,string title,string message,bool searchable=false){
            bool compact=!searchable&&message.Length<220&&message.Count(ch=>ch=='\n')<4;
            var w=new Sheet(parent,title,null,!compact);
            var box=new TextBox{Text=message,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MinHeight=compact?54:80,
                Height=compact?Double.NaN:Math.Max(120, Math.Min(322,SystemParameters.WorkArea.Height-295)),FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize=13,Padding=new Thickness(12),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalContentAlignment=VerticalAlignment.Top,BorderThickness=new Thickness(0),
                Background=Brushes.Transparent,FocusVisualStyle=null};
            box.SetResourceReference(Control.ForegroundProperty,"Ink");
            box.Padding=new Thickness(0,4,8,4);
            box.SetValue(TextBlock.LineHeightProperty,21d);
            if(searchable){
                var filter=new TextBox{Padding=new Thickness(9,6,9,6),Margin=V.M(0,8),ToolTip=L.T("Фильтр по тексту отчёта")};
                AutomationProperties.SetName(filter,L.T("Найти в списке"));var lbl=V.Text(L.T("Фильтр по списку"),12,"Muted");lbl.Margin=V.M(0,4);w.Body.Children.Add(lbl);w.Body.Children.Add(filter);
                string[] lines=message.Split(new[]{"\r\n","\n"},StringSplitOptions.None);
                filter.TextChanged+=(s,e)=>box.Text=String.IsNullOrWhiteSpace(filter.Text)?message:
                    String.Join(Environment.NewLine,lines.Where(l=>l.IndexOf(filter.Text,StringComparison.CurrentCultureIgnoreCase)>=0));
            }
            w.Body.Children.Add(box);var copy=V.Btn(L.T("Скопировать"),()=>{try{Clipboard.SetDataObject(box.Text,true);}catch(System.Runtime.InteropServices.COMException){box.SelectAll();box.Focus();}});
            w.Actions.Children.Add(copy);var close=w.ActionButton(L.T("Закрыть"),true,true);close.IsDefault=true;
            if(!searchable)w.Loaded+=(s,e)=>close.Focus();
            w.ShowDialog();
        }
    }
}


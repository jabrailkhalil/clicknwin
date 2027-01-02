using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Clicknwin {
    internal static partial class CursorTheme {
        internal static RegistryKey User=Registry.CurrentUser;
        const string Key=@"Control Panel\Cursors",Backup=@"Software\clicknwin\Previous\Cursor";
        static readonly string[] Roles={"Arrow","Help","AppStarting","Wait","Crosshair","IBeam","NWPen","No","SizeNS","SizeWE","SizeNWSE","SizeNESW","SizeAll","UpArrow","Hand","Person","Pin","","Scheme Source","CursorBaseSize"};
        static readonly string[] Files={"pointer.cur","help.cur","working.cur","busy.cur","precision.cur","beam.cur","handwriting.cur","unavailable.cur","vert.cur","horz.cur","dgn1.cur","dgn2.cur","move.cur","alternate.cur","link.cur","person.cur","pin.cur"};
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool SystemParametersInfo(uint action,uint arg,IntPtr data,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadCursorFromFile(string path);
        [DllImport("user32.dll")]static extern bool DestroyCursor(IntPtr cursor);
        internal static string Title{get{return L.S("Курсор","Cursor","指针");}}
        static string Folder(int index,int size){
            return Path.Combine(Platform.UserStore,"Cursors","Clickn-v2",CursorArt.Id(index)+"-"+size);
        }
        static readonly System.Collections.Generic.Dictionary<string,BitmapSource> samples=new System.Collections.Generic.Dictionary<string,BitmapSource>();
        internal static Image Sample(string tone,string icon){
            return SizePreview(tone,icon,64,48);
        }
        [DllImport("user32.dll")]static extern int GetSystemMetricsForDpi(int metric,uint dpi);
        internal static int Extent(uint dpi){
            int px=GetSystemMetricsForDpi(13,dpi);
            return Math.Max(32,Math.Min(128,px));
        }
        internal static Image SizePreview(string tone,string icon,int step,int extent){
            if(tone=="local-dark"){
                var local=LocalDark();if(local==null)throw new InvalidDataException(Title);
                return NativePreview(local.Paths[0],extent);
            }
            if(tone=="standard"){
                var set=WindowsSet(step);if(set==null)throw new InvalidDataException(Title);
                return NativePreview(set.Paths[0],extent);
            }
            int index=CursorArt.Find(tone);
            int role=Array.IndexOf(Files,icon+".cur");
            if(index<0||role<0)throw new ArgumentException();
            // The monochrome interaction shapes are shared across styles.
            string key=(role==0||role==1||role==2?index:0)+":"+role+":"+step+":"+extent;
            BitmapSource sample;
            if(!samples.TryGetValue(key,out sample)){
                byte[] data=CursorArt.Preview(index,role,step,extent);
                var decoder=new IconBitmapDecoder(new MemoryStream(data),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                sample=decoder.Frames[0];sample.Freeze();samples.Add(key,sample);
            }
            return PreviewImage(sample);
        }
        static bool Match(RegistryKey key,string[] paths){
            for(int i=0;i<Files.Length;i++){
                string file=Convert.ToString(key.GetValue(Roles[i]));
                if(!String.Equals(file,paths[i],StringComparison.OrdinalIgnoreCase))return false;
                if(file!=""&&!File.Exists(file))return false;
            }
            return true;
        }
        internal static string Current(){
            int ignored;return ReadCurrent(out ignored);
        }
        static string ReadCurrent(out int step){
            step=CursorArt.Regular;
            using(var root=User.OpenSubKey(Key)){
                if(root==null)return "";
                var local=LocalDark();
                if(local!=null&&Match(root,local.Paths))return local.Id;
                string arrow=Convert.ToString(root.GetValue("Arrow"));
                foreach(int size in new[]{32,48,64}){
                    var standard=WindowsSet(size);
                    if(standard!=null&&Match(root,standard.Paths)){step=size;return standard.Id;}
                    for(int i=0;i<CursorArt.Names.Length;i++){
                        string folder=Folder(i,size);
                        if(String.Equals(arrow,Path.Combine(folder,Files[0]),StringComparison.OrdinalIgnoreCase)&&
                            Match(root,Files.Select(n=>Path.Combine(folder,n)).ToArray())){step=size;return CursorArt.Id(i);}
                    }
                }
            }
            return "";
        }
        static Set Prepare(string tone,int size){
            if(tone=="local-dark"){
                var local=LocalDark();if(local==null)throw new InvalidDataException(Title);
                foreach(var file in local.Paths)Validate(file);
                return local;
            }
            if(tone=="standard"){
                var standard=WindowsSet(size);
                if(standard==null)throw new InvalidDataException(Title);
                foreach(var path in standard.Paths)Validate(path);
                return standard;
            }
            int style=CursorArt.Find(tone);
            if(style<0)throw new ArgumentException(Title);
            string folder=Folder(style,size);
            var paths=Files.Select(n=>Path.Combine(folder,n)).ToArray();
            for(int i=0;i<Files.Length;i++){
                string path=paths[i];
                byte[] data=CursorArt.Build(style,i,size);
                Platform.EnsureNormal(path);
                if(!File.Exists(path)||new FileInfo(path).Length!=data.Length||!File.ReadAllBytes(path).SequenceEqual(data))
                    Platform.AtomicWrite(path,data);
                Validate(path);
            }
            return new Set{Id=tone,Name=CursorArt.Names[style],Scheme="cliknwin "+CursorArt.Names[style],Paths=paths};
        }
        internal static bool CanRestore(){using(var key=User.OpenSubKey(Backup))return key!=null&&Object.Equals(key.GetValue("Ready"),1);}
        sealed class Snapshot {
            readonly object[] values=new object[Roles.Length];
            readonly RegistryValueKind[] kinds=new RegistryValueKind[Roles.Length];
            internal Snapshot(RegistryKey key){
                for(int i=0;i<Roles.Length;i++){
                    object item=key.GetValue(Roles[i],null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if(item==null)continue;
                    if(!(item is string)&&!(item is int))throw new InvalidDataException(Roles[i]);
                    values[i]=item;kinds[i]=key.GetValueKind(Roles[i]);
                }
            }
            internal void Restore(RegistryKey key){
                for(int i=0;i<Roles.Length;i++){
                    if(values[i]==null)key.DeleteValue(Roles[i],false);
                    else key.SetValue(Roles[i],values[i],kinds[i]);
                    if(!Object.Equals(key.GetValue(Roles[i],null,RegistryValueOptions.DoNotExpandEnvironmentNames),values[i]))throw new IOException(Roles[i]);
                }
            }
        }
        static void Refresh(){
            if(User==Registry.CurrentUser&&!SystemParametersInfo(0x57,0,IntPtr.Zero,2))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static int Size(){
            int step;ReadCurrent(out step);return step;
        }
        internal static string SizeName(int step){
            return step==32?L.S("Маленький","Small","小"):
                step==64?L.S("Большой","Large","大"):L.S("Обычный","Regular","普通");
        }
        internal static string Apply(string tone){return Sized(tone,0);}
        internal static string Sized(string tone,int size){
            if(size!=0&&size!=32&&size!=48&&size!=64)throw new ArgumentOutOfRangeException();
            bool undo=tone=="restore";
            if(undo&&!CanRestore())throw new InvalidOperationException(Title);
            int native=size!=0?size:Size();
            native=native>=56?64:native>=40?48:32;
            if(tone=="local-dark")native=CursorArt.Regular;
            var preset=undo?null:Prepare(tone,native);
            using(var key=User.CreateSubKey(Key)){
                var before=new Snapshot(key);
                bool saved=CanRestore();
                if(!saved)using(var copy=User.CreateSubKey(Backup)){before.Restore(copy);copy.SetValue("Ready",1);}
                try{
                    if(undo){using(var copy=User.OpenSubKey(Backup))new Snapshot(copy).Restore(key);}
                    else{
                        for(int i=0;i<Files.Length;i++)key.SetValue(Roles[i],preset.Paths[i],RegistryValueKind.ExpandString);
                        key.SetValue("",preset.Scheme,RegistryValueKind.String);
                        key.SetValue("Scheme Source",tone=="standard"?2:1,RegistryValueKind.DWord);
                        // Keep the user's accessibility scale. Size is encoded in the
                        // selected scheme or in the multiresolution asset itself.
                        int applied;
                        if(ReadCurrent(out applied)!=tone||applied!=native)throw new IOException(Title);
                    }
                    Refresh();
                }catch{
                    before.Restore(key);Refresh();if(!saved)User.DeleteSubKey(Backup,false);throw;
                }
                if(undo)User.DeleteSubKey(Backup,false);
            }
            return undo?L.S("Прежние курсоры восстановлены.","Previous cursors restored.","已恢复之前的指针。"):
                preset.Name+" · "+SizeName(native);
        }
    }

    internal partial class Shell {
        void CursorsPage(){
            string active="";
            try{active=CursorTheme.Current();}catch(Exception e){body.Children.Add(V.Text(e.Message,12,"Alert"));}
            var header=V.Grid(-1,0);header.Margin=V.M(0,10);
            V.At(header,V.Text(L.S("Вид указателя","Pointer style","指针样式"),16,"Ink",true));
            var restore=V.Btn(L.S("Вернуть прежний набор","Restore previous set","恢复原方案"),()=>ChangeCursor("restore"));
            V.Name(restore,"cursor-restore",restore.Content.ToString());restore.IsEnabled=CursorTheme.CanRestore();
            V.At(header,restore,1);body.Children.Add(header);
            var all=CursorTheme.Additional();
            int currentSize=CursorTheme.Size();
            int step=currentSize>=56?2:currentSize>=40?1:0;
            string selectedId=String.IsNullOrEmpty(active)?CursorArt.Id(CursorArt.Contour):active;
            var sizeBar=new Slider{Style=(Style)FindResource("SettingSlider"),Minimum=0,Maximum=2,TickFrequency=1,SmallChange=1,LargeChange=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Value=step};
            var sizeText=V.Text("",13,"Accent",true);
            var apply=V.Btn(L.T("Применить"),()=>{
                int size=32+16*(int)sizeBar.Value;
                string id=selectedId;
                RunAction(CursorTheme.Title,async()=>new Outcome(await Task.Run(()=>CursorTheme.Sized(id,size))));
            },true);
            apply.VerticalAlignment=VerticalAlignment.Center;V.Name(apply,"cursor-apply",L.T("Применить"));
            string caption=L.S("Размер","Size","大小");
            V.Name(sizeBar,"cursor-size",caption);sizeBar.ToolTip=caption;
            var demo=new Border{Width=72,Height=64,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            string lastSample=null;
            Action sync=()=>{
                int size=32+16*(int)sizeBar.Value;
                sizeBar.IsEnabled=selectedId!="local-dark";
                if(!sizeBar.IsEnabled)size=CursorArt.Regular;
                sizeText.Text=CursorTheme.SizeName(size);
                var picked=all.FirstOrDefault(k=>k.Id==selectedId);
                uint dpi=(uint)Math.Round(System.Windows.Media.VisualTreeHelper.GetDpi(demo).PixelsPerInchX);
                string sampleKey=selectedId+":"+size+":"+dpi;
                if(picked!=null&&lastSample!=sampleKey){
                    lastSample=sampleKey;
                    try{
                        int extent=CursorTheme.Extent(dpi);
                        var image=CursorTheme.SizePreview(picked.Id,"pointer",size,extent);
                        double unit=extent*96.0/dpi;
                        var m=image.Margin;
                        double x=(m.Left-7)*unit/32,y=(m.Top-8)*unit/32;
                        image.Width=image.Height=unit;image.Margin=new Thickness(x,y,-x,-y);
                        demo.Child=image;
                    }catch(Exception){demo.Child=V.Icon("\uE962",22);}
                }
                sizeBar.ToolTip=caption+" · "+sizeText.Text;
                demo.Visibility=picked==null?Visibility.Hidden:Visibility.Visible;
                apply.IsEnabled=picked!=null&&(active!=selectedId||size!=currentSize);
            };
            sizeBar.ValueChanged+=(s,e)=>sync();
            demo.Loaded+=(s,e)=>sync();
            DpiChangedEventHandler changeDpi=(s,e)=>demo.Dispatcher.BeginInvoke(sync);
            demo.Loaded+=(s,e)=>DpiChanged+=changeDpi;
            demo.Unloaded+=(s,e)=>DpiChanged-=changeDpi;
            var cards=new System.Collections.Generic.Dictionary<string,Border>();
            var grid=new Grid();
            int cols=0;
            Action<double> place=width=>{
                int n=width<432?2:width<615?3:4;
                if(cols==n)return;
                cols=n;grid.RowDefinitions.Clear();grid.ColumnDefinitions.Clear();
                for(int col=0;col<n;col++)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                int cell=0;
                foreach(Button choice in grid.Children){
                    bool wide=(choice.Tag as string)=="standard";
                    int col=cell%n;
                    if(col==0)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                    choice.Margin=new Thickness(col==0?0:4,0,wide||col==n-1?0:4,8);
                    Grid.SetColumn(choice,col);Grid.SetColumnSpan(choice,wide?n:1);Grid.SetRow(choice,cell/n);
                    cell+=wide?n:1;
                }
            };
            foreach(var kit in all){
                bool standard=kit.Id=="standard";
                bool selected=selectedId==kit.Id;
                var row=V.Grid(50,-1);
                row.Height=50;row.Margin=new Thickness(0,0,6,0);
                if(standard){row.ColumnDefinitions[1].Width=GridLength.Auto;row.Height=35;row.HorizontalAlignment=HorizontalAlignment.Center;}
                try{
                    var view=kit.Paths!=null?CursorTheme.Preview(kit.Paths[0]):CursorTheme.Sample(kit.Id,"pointer");
                    if(kit.Paths==null)view.Width=view.Height=36;
                    else {view.Width=view.Height=35;var offset=view.Margin;view.Margin=new Thickness(offset.Left-7,offset.Top-8,offset.Right-7,offset.Bottom-8);}
                    V.At(row,view);
                }catch(Exception){V.At(row,V.Icon("\uE962",22));}
                var label=OneLine(kit.Name,13,"Ink",true);
                label.Margin=new Thickness(5,0,1,0);
                V.At(row,label,1);
                var card=V.Box(row,selected?"Selected":"Card",9,4);
                if(selected)card.SetResourceReference(Border.BorderBrushProperty,"Accent");
                cards.Add(kit.Id,card);
                var choose=V.Flat(card,()=>{
                    selectedId=kit.Id;
                    if(selectedId=="local-dark")sizeBar.Value=1;
                    foreach(var pair in cards){
                        pair.Value.SetResourceReference(Border.BorderBrushProperty,pair.Key==selectedId?"Accent":"Line");
                        pair.Value.SetResourceReference(Border.BackgroundProperty,pair.Key==selectedId?"Selected":"Card");
                    }
                    sync();
                },kit.Name);
                choose.ToolTip=kit.Name+" · "+(active==kit.Id?L.S("Сейчас используется","Currently in use","正在使用"):L.S("Выбрать","Select","选择"));
                V.Name(choose,"cursor-"+kit.Id,kit.Name);
                choose.Tag=kit.Id;grid.Children.Add(choose);
            }
            var sizes=V.Grid(0,0,-1,0,0);sizeText.MinWidth=84;sizeText.Margin=new Thickness(0,0,10,0);
            V.At(sizes,demo);V.At(sizes,V.Text(caption,14),1);sizeBar.Margin=new Thickness(14,0,14,0);
            V.At(sizes,sizeBar,2);V.At(sizes,sizeText,3);V.At(sizes,apply,4);
            body.Children.Add(V.Box(sizes,"Card",10,9));sync();
            var info=V.Text(L.S("Выберите набор и размер, затем нажмите «Применить». Предыдущий набор можно восстановить.","Choose a style and size, then Apply. You can restore the previous set.","选择样式和大小，然后应用。可以恢复以前的方案。"),12,"Muted");
            info.Margin=V.M(9,9);body.Children.Add(info);
            place(body.ActualWidth>0?body.ActualWidth:630);
            grid.SizeChanged+=(s,e)=>{if(e.WidthChanged)place(e.NewSize.Width);};
            body.Children.Add(grid);
        }
        void ChangeCursor(string tone){
            RunAction(CursorTheme.Title,async()=>new Outcome(await Task.Run(()=>CursorTheme.Apply(tone))));
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;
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
        static readonly string[] Roles={"Arrow","Help","AppStarting","Wait","Crosshair","IBeam","NWPen","No","SizeNS","SizeWE","SizeNWSE","SizeNESW","SizeAll","UpArrow","Hand","Person","Pin","","Scheme Source"};
        static readonly string[] Files={"pointer.cur","help.cur","working.ani","busy.ani","precision.cur","beam.cur","handwriting.cur","unavailable.cur","vert.cur","horz.cur","dgn1.cur","dgn2.cur","move.cur","alternate.cur","link.cur","person.cur","pin.cur"};
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool SystemParametersInfo(uint action,uint arg,IntPtr data,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadCursorFromFile(string path);
        [DllImport("user32.dll")]static extern bool DestroyCursor(IntPtr cursor);
        internal static string Title{get{return L.S("Курсор","Cursor","指针");}}
        static string Folder(string tone){
            if(tone!="dark"&&tone!="light")throw new ArgumentException();
            return Path.Combine(Platform.UserStore,"Cursors","Jepri-v2.2",tone);
        }
        static byte[] Read(ZipArchive zip,string path){
            var entry=zip.GetEntry(path);
            if(entry==null||entry.Length<16||entry.Length>524288)throw new InvalidDataException(path);
            using(var src=entry.Open())using(var bytes=new MemoryStream()){src.CopyTo(bytes);return bytes.ToArray();}
        }
        internal static Image Sample(string tone,string icon){
            using(var zip=new ZipArchive(new MemoryStream(Platform.Resource("Jepri-W11.zip")))){
                byte[] data=Read(zip,tone+"/"+icon+".cur");
                // Decode the embedded image as an icon for preview only. Preserve the real hotspots on disk.
                data[2]=1;data[10]=1;data[11]=0;data[12]=32;data[13]=0;
                var decoder=new IconBitmapDecoder(new MemoryStream(data),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                return new Image{Source=decoder.Frames[0],Width=39,Height=39,Margin=new Thickness(5,0,5,0)};
            }
        }
        internal static string Current(){
            using(var root=User.OpenSubKey(Key)){
                if(root==null)return "";
                foreach(var kit in Additional()){
                    bool match=true;
                    for(int i=0;i<Files.Length;i++){
                        if(!String.Equals(Convert.ToString(root.GetValue(Roles[i])),kit.Paths[i],StringComparison.OrdinalIgnoreCase)){match=false;break;}
                    }
                    if(match)return kit.Id;
                }
                using(var zip=new ZipArchive(new MemoryStream(Platform.Resource("Jepri-W11.zip")))){
                    foreach(string tone in new[]{"dark","light"}){
                        bool same=true;
                        for(int i=0;i<Files.Length;i++){
                            string file=root.GetValue(Roles[i]) as string;
                            if(String.IsNullOrEmpty(file)||!String.Equals(Path.GetFileName(file),Files[i],StringComparison.OrdinalIgnoreCase)||
                                !UninstallCatalog.ValidLocal(file)||!File.Exists(file)||new FileInfo(file).Length>524288||
                                !File.ReadAllBytes(file).SequenceEqual(Read(zip,tone+"/"+Files[i]))){same=false;break;}
                        }
                        if(same)return tone;
                    }
                }
            }
            return "";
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
        internal static string Apply(string tone){
            bool undo=tone=="restore";
            if(undo&&!CanRestore())throw new InvalidOperationException(Title);
            var preset=Additional().FirstOrDefault(k=>k.Id==tone);
            if(preset!=null)foreach(string path in preset.Paths)Validate(path);
            if(!undo&&preset==null){
                var folder=Folder(tone);
                using(var zip=new ZipArchive(new MemoryStream(Platform.Resource("Jepri-W11.zip")))){
                    foreach(string f in Files){
                        string path=Path.Combine(folder,f);
                        var bytes=Read(zip,tone+"/"+f);Platform.EnsureNormal(path);
                        if(!File.Exists(path)||new FileInfo(path).Length!=bytes.Length||!File.ReadAllBytes(path).SequenceEqual(bytes))Platform.AtomicWrite(path,bytes);
                        var cursor=LoadCursorFromFile(path);
                        if(cursor==IntPtr.Zero)throw new InvalidDataException(f);
                        DestroyCursor(cursor);
                    }
                    Platform.AtomicWrite(Path.Combine(folder,"LICENSE.txt"),Read(zip,"LICENSE.txt"));
                }
            }
            using(var key=User.CreateSubKey(Key)){
                var before=new Snapshot(key);
                bool saved=CanRestore();
                if(!saved)using(var copy=User.CreateSubKey(Backup)){before.Restore(copy);copy.SetValue("Ready",1);}
                try{
                    if(undo){using(var copy=User.OpenSubKey(Backup))new Snapshot(copy).Restore(key);}
                    else if(preset!=null){
                        for(int i=0;i<Files.Length;i++)key.SetValue(Roles[i],preset.Paths[i],RegistryValueKind.ExpandString);
                        key.SetValue("",preset.Scheme,RegistryValueKind.String);
                        key.SetValue("Scheme Source",preset.Local?1:2);
                        if(Current()!=tone)throw new IOException(Title);
                    }else{
                        for(int i=0;i<Files.Length;i++)key.SetValue(Roles[i],Path.Combine(Folder(tone),Files[i]),RegistryValueKind.ExpandString);
                        key.SetValue("","W11 Cursors "+(tone=="dark"?"Dark":"Light")+" Free v2.2 by Jepri Creations",RegistryValueKind.String);
                        key.SetValue("Scheme Source",1);
                        if(Current()!=tone)throw new IOException(Title);
                    }
                    Refresh();
                }catch{
                    before.Restore(key);Refresh();if(!saved)User.DeleteSubKey(Backup,false);throw;
                }
                if(undo)User.DeleteSubKey(Backup,false);
            }
            return undo?L.S("Прежние курсоры восстановлены.","Previous cursors restored.","已恢复之前的指针。"):
                preset!=null?preset.Name+" · 17": "Jepri Creations · W11 "+(tone=="dark"?"Dark":"Light")+" · 17";
        }
    }

    internal partial class Shell {
        void CursorsPage(){
            string active="";
            try{active=CursorTheme.Current();}catch(Exception e){body.Children.Add(V.Text(e.Message,12,"Alert"));}
            var header=V.Grid(-1,0,0);header.Margin=V.M(0,8);
            var restore=V.Btn(L.S("Вернуть прежний набор","Restore previous set","恢复原方案"),()=>ChangeCursor("restore"));
            V.Name(restore,"cursor-restore",restore.Content.ToString());restore.IsEnabled=CursorTheme.CanRestore();restore.HorizontalAlignment=HorizontalAlignment.Left;
            V.At(header,restore);
            var load=V.Btn(L.S("Из папки…","Import folder…","从文件夹导入…"),()=>{
                try{
                    var selected=Pick.Folder(L.S("Папка с 17 курсорами CUR и ANI","Folder with 17 CUR and ANI cursors","选择含 17 个 CUR 和 ANI 指针的文件夹"),new System.Windows.Interop.WindowInteropHelper(this).Handle);
                    if(selected==null)return;
                    CursorTheme.Import(selected);Render(true);
                    SetStatus(L.S("Набор добавлен. Выберите его для применения.","Cursor set added. Select it to apply.","已添加，选择即可应用。"));
                }catch(Exception e){Error(CursorTheme.Title,e);}
            });
            V.Name(load,"cursor-import",load.Content.ToString());V.At(header,MoreCursors(),1);V.At(header,load,2);body.Children.Add(header);
            var help=V.Text(L.S("Нажмите на набор, чтобы применить его. Сохраним прежнюю схему.","Select a set to apply it. Your original scheme is saved.","选择即可应用。将保留之前的方案。"),12,"Muted");help.Margin=V.M(0,10);body.Children.Add(help);
            var all=CursorTheme.Additional();
            all.Insert(Math.Min(1,all.Count),new CursorTheme.Set{Id="dark",Name=L.S("W11 · Чёрный","W11 · Black","W11 · 黑色"),Dark=true});
            all.Insert(Math.Min(2,all.Count),new CursorTheme.Set{Id="light",Name=L.S("W11 · Белый","W11 · White","W11 · 白色")});
            int cols=ActualWidth>0&&ActualWidth<858?2:3;
            var grid=cols==2?V.Grid(-1,-1):V.Grid(-1,-1,-1);
            for(int i=0;i<all.Count;i++){
                if(i%cols==0)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                var kit=all[i];bool selected=active==kit.Id;
                var examples=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                foreach(int n in new[]{0,14,12}){
                    try{
                        var view=kit.Paths==null?CursorTheme.Sample(kit.Id,n==0?"pointer":n==14?"link":"move"):CursorTheme.Preview(kit.Paths[n==14&&kit.Paths[14]==""?1:n]);
                        examples.Children.Add(view);
                    }catch(Exception){examples.Children.Add(V.Icon("\uE962",22));}
                }
                var preview=V.Box(new Viewbox{Child=examples,StretchDirection=StretchDirection.DownOnly},"Card",7,4,false);preview.Height=58;
                preview.Background=Skin.Brush(kit.Dark?"#E8F0FB":"#2A3447");
                var label=OneLine((selected?"✓  ":"")+kit.Name,13,selected?"Accent":"Ink",true);
                label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=V.M(6,1);
                var card=V.Box(V.Stack(preview,label),selected?"Selected":"Card",9,7);
                if(selected)card.SetResourceReference(Border.BorderBrushProperty,"Accent");
                var choose=V.Flat(card,()=>{if(!selected)ChangeCursor(kit.Id);},kit.Name);
                choose.ToolTip=kit.Name+" · "+(selected?L.S("Сейчас используется","Currently in use","正在使用"):L.S("Применить сразу","Apply now","立即应用"));
                V.Name(choose,"cursor-"+kit.Id,kit.Name);choose.Margin=new Thickness(i%cols==0?0:4,0,i%cols==cols-1?0:4,8);
                V.At(grid,choose,i%cols,i/cols);
            }
            body.Children.Add(grid);
            var credits=V.Btn(L.S("Ещё наборы и лицензии","More sets and licenses","更多方案和许可"),Licenses);
            credits.HorizontalAlignment=HorizontalAlignment.Left;V.Name(credits,"cursor-author",credits.Content.ToString());body.Children.Add(credits);
        }
        void ChangeCursor(string tone){
            RunAction(CursorTheme.Title,async()=>new Outcome(await Task.Run(()=>CursorTheme.Apply(tone))));
        }
    }
}
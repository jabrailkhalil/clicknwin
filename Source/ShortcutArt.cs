using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal static class ShortcutArt {
        internal static readonly string[] Tones=IconPalette.Tones.Concat(new[]{"white","mono"}).ToArray();
        internal static string DirectoryPath {get{return Path.Combine(Platform.UserStore,"ShortcutIcons");}}
        internal static BitmapSource Current(string id,int size){
            string folder=Path.Combine(DirectoryPath,id);
            string marker=Path.Combine(folder,"selected.txt");
            try{
                if(!File.Exists(marker)||new FileInfo(marker).Length>12)return null;
                string tone=File.ReadAllText(marker);
                if(!Tones.Contains(tone))return null;
                string path=Path.Combine(folder,tone+".ico");Platform.EnsureNormal(path);
                if(!File.Exists(path)||new FileInfo(path).Length>1048576)return null;
                using(var stream=File.OpenRead(path)){
                    var frames=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames;
                    var frame=frames.OrderBy(f=>Math.Abs(f.PixelWidth-size*2)).First();frame.Freeze();return frame;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(FormatException){}catch(ArgumentException){}
            return null;
        }
        static string StoreId(TrayInfo p){return p.App.Id=="firefox"?DirectInstall.FirefoxFamily+"!App":p.App.Aumid;}
        internal static bool CanColor(string id){return id!="taskbar";}
        internal static bool Supported(TrayInfo p){
            return p.App.Id=="find"?Equal(p.Path,Platform.Exe):CanColor(p.App.Id)&&!p.Builtin&&p.Installed&&(p.IsStore||p.App.Accepts(p.Path));
        }
        static bool Equal(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file,int index,int x,int y,out IntPtr icon,out uint id,uint n,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        internal static BitmapSource Source(TrayInfo p){
            if(!Supported(p))throw new IOException(L.T("Сначала установите ")+p.App.Name+".");
            if(p.App.Id=="find"){
                using(var data=new MemoryStream(SpaceArt.IconBytes("search"))){
                    var frame=new IconBitmapDecoder(data,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames.OrderByDescending(f=>f.PixelWidth).First();
                    frame.Freeze();return frame;
                }
            }
            if(p.IsStore){
                var store=StartupList.PackageIcon(StoreId(p));if(store!=null)return store;
            }
            string file=p.Path??p.RunningPath;
            IntPtr h;uint index;
            if(file!=null&&PrivateExtractIcons(file,0,256,256,out h,out index,1,0)==1&&h!=IntPtr.Zero){
                try{
                    var icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    icon.Freeze();return icon;
                }finally{DestroyIcon(h);}
            }
            throw new IOException(L.T("Не удалось получить значок ")+p.App.Name+".");
        }
        internal static BitmapSource Tint(BitmapSource original,string tone,int size){
            var scaled=new TransformedBitmap(original,new ScaleTransform((double)size/original.PixelWidth,(double)size/original.PixelHeight));
            var image=new FormatConvertedBitmap(scaled,PixelFormats.Bgra32,null,0);
            var bytes=new byte[size*size*4];image.CopyPixels(bytes,size*4,0);
            if(tone=="white")return Outline(bytes,size);
            int[] rgb=IconPalette.ColorFor(tone=="mono"?"gray":tone);
            for(int i=0;i<bytes.Length;i+=4){
                if(bytes[i+3]==0)continue;
                int low=Math.Min(bytes[i],Math.Min(bytes[i+1],bytes[i+2])),high=Math.Max(bytes[i],Math.Max(bytes[i+1],bytes[i+2]));
                int y=(bytes[i]*18+bytes[i+1]*183+bytes[i+2]*55+128)>>8;
                // Keep near-neutral details and distinguish warm shells from cool inner emblems.
                double warm=(bytes[i+2]-bytes[i])/255.0;
                double amount=Math.Min(1,(high-low)/52.0);
                double l=Math.Max(0,Math.Min(1,(y*.74+high*.26)/255.0+.12*warm));
                for(int channel=0;channel<3;channel++){
                    double value=rgb[2-channel];
                    double body=l<.59?value*Math.Pow(l/.59,1.35):value+(255-value)*(l-.59)/.41;
                    double inner=(channel==0?118:channel==1?50:34)*(.38+l);
                    double blend=Math.Max(0,-warm)*.78;
                    double ink=body*(1-blend)+inner*blend;
                    bytes[i+channel]=(byte)Math.Round(tone=="gray"?y:tone=="mono"?Math.Min(242,Math.Max(25,(y-110)*4+120)):ink*amount+y*(1-amount));
                }
            }
            var output=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,bytes,size*4);output.Freeze();return output;
        }
        // Use the alpha silhouette and strong interior luminance boundaries.
        // A thin dark rim keeps the white stroke visible on a light taskbar.
        static BitmapSource Outline(byte[] b,int size){
            int count=size*size;
            var edge=new byte[count];var light=new byte[count];
            for(int i=0;i<count;i++)light[i]=(byte)((b[4*i]*18+b[4*i+1]*183+b[4*i+2]*55)/256);
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                int i=y*size+x,a=b[4*i+3];if(a<36)continue;
                int contrast=0;
                for(int yy=-1;yy<=1;yy++)for(int xx=-1;xx<=1;xx++){
                    if(xx==0&&yy==0)continue;
                    if(x+xx<0||y+yy<0||x+xx>=size||y+yy>=size){contrast=255;continue;}
                    int j=i+yy*size+xx,other=b[4*j+3];
                    if(a>other)contrast=Math.Max(contrast,(a-other)*2);
                    if(other>=120){
                        int delta=light[i]-light[j];
                        int hue=Math.Abs((b[i*4+2]-b[i*4])-(b[j*4+2]-b[j*4]));
                        if(delta>32||delta>0&&hue>100)contrast=Math.Max(contrast,Math.Max(5*(delta-26),2*(hue-58)));
                    }
                }
                edge[i]=(byte)Math.Min(255,contrast);
            }
            double radius=Math.Max(.35,size*.011);int margin=(int)Math.Ceiling(radius+1);
            var result=new byte[4*count];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                double ink=0,shadow=0;
                for(int yy=Math.Max(0,y-margin);yy<=Math.Min(y+margin,size-1);yy++)
                for(int xx=Math.Max(0,x-margin);xx<=Math.Min(x+margin,size-1);xx++){
                    int e=edge[yy*size+xx];if(e==0)continue;
                    double d=Math.Sqrt((xx-x)*(xx-x)+(yy-y)*(yy-y));
                    ink=Math.Max(ink,e*Math.Min(1,radius+.65-d));
                    shadow=Math.Max(shadow,e*.53*Math.Min(1,radius+1.6-d));
                }
                int i=4*(y*size+x);double a=ink+shadow*(1-ink/255);
                if(a<1)continue;
                result[i]=result[i+1]=result[i+2]=(byte)Math.Min(255,25+230*ink/a);
                result[i+3]=(byte)Math.Min(255,a);
            }
            var output=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,result,size*4);
            output.Freeze();return output;
        }
        internal static byte[] Icon(BitmapSource source,string tone){
            int[] sizes={16,20,24,32,40,48,64,96,128,256};
            using(var target=new MemoryStream())using(var writer=new BinaryWriter(target)){
                writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
                int offset=6+sizes.Length*16;
                foreach(int size in sizes){
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(Tint(source,tone,size)));
                    long row=target.Position;target.Position=offset;png.Save(target);
                    int next=(int)target.Position;target.Position=row;
                    writer.Write((byte)size);writer.Write((byte)size);writer.Write((ushort)0);
                    writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(next-offset);writer.Write(offset);offset=next;
                }
                return target.ToArray();
            }
        }
        static string Key(TrayInfo p,string path){
            return Path.Combine(DirectoryPath,p.App.Id,(p.App.Id=="everything"&&EverythingDark.Managed(p.Path)?"dark-":"")+PortableApps.Digest(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
        }
        // A pin can be recolored between switching to the portable search and switching back.
        internal static bool DarkPinUnchanged(string file,bool clear){
            string key=Key(new TrayInfo{App=TrayApp.ById("everything"),Path=EverythingDark.Target},file);
            if(!File.Exists(key+".sha"))return false;
            if(PortableApps.Digest(File.ReadAllBytes(file))!=File.ReadAllText(key+".sha"))return false;
            if(clear)foreach(var ext in new[]{".created",".original",".sha"}){
                Platform.EnsureNormal(key+ext);File.Delete(key+ext);
            }
            return true;
        }
        static void Notify(string path){Platform.SHChangeNotify(0x2000,0x0005,path,IntPtr.Zero);}
        static void Restore(string file,string key){
            if(File.Exists(key+".original"))Platform.AtomicWrite(file,File.ReadAllBytes(key+".original"));
            else if(File.Exists(key+".created"))File.Delete(file);
            else throw new IOException(L.T("Нет сохранённого состояния ")+file);
            foreach(string suffix in new[]{".created",".original",".sha"})if(File.Exists(key+suffix))File.Delete(key+suffix);
            Notify(file);
        }
        static bool Stage(string file,string key,bool undo){
            Platform.EnsureNormal(file);Platform.EnsureNormal(key);
            foreach(var suffix in new[]{".created",".original",".sha"})Platform.EnsureNormal(key+suffix);
            if(File.Exists(key+".sha")){
                if(!File.Exists(file)||PortableApps.Digest(File.ReadAllBytes(file))!=File.ReadAllText(key+".sha"))
                    throw new IOException(L.T("Файл изменился после применения цвета. Он сохранён без изменений · ")+file);
                if(undo){Restore(file,key);return false;}
                return true;
            }
            if(undo)return false;
            if(File.Exists(file)){
                if(new FileInfo(file).Length>4*1024*1024)throw new IOException(L.T("Файл слишком большой · ")+file);
                Platform.AtomicWrite(key+".original",File.ReadAllBytes(file));
            }else Platform.AtomicWrite(key+".created",new byte[0]);
            return true;
        }
        static void Commit(string file,string key){
            Platform.AtomicWrite(key+".sha",Encoding.ASCII.GetBytes(PortableApps.Digest(File.ReadAllBytes(file))));
            Notify(file);
        }
        static bool ChangeLink(TrayInfo p,string file,string icon,bool undo,bool create,bool pinned=false){
            string key=Key(p,file);
            if(undo&&!File.Exists(key+".sha"))return false;
            if(!File.Exists(file)&&(!create||undo))return false;
            string target=p.IsStore?Path.Combine(Platform.Win,"explorer.exe"):p.Path;
            string args=p.App.Id=="find"?"--find":p.IsStore?@"shell:AppsFolder\"+StoreId(p):p.App.Id=="everything"&&EverythingDark.Managed(target)?EverythingDark.Args:"";
            Platform.EnsureNormal(file);
            if(create&&!undo)Directory.CreateDirectory(Path.GetDirectoryName(file));
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{
                    if(File.Exists(file)){
                        if(p.App.Id=="find"&&Equal((string)link.TargetPath,FindLink.Target))target=FindLink.Target;
                        if(!Equal((string)link.TargetPath,target))return false;
                        string command=link.Arguments;
                        if((p.IsStore||args!="")?!Equal(command,args):!String.IsNullOrEmpty(command)&&!Equal(command,"-osint")&&
                            (!pinned||command.IndexOf("--app",StringComparison.OrdinalIgnoreCase)>=0))return false;
                        if(create&&!File.Exists(key+".sha")&&args!=EverythingDark.Args&&p.App.Id!="find")return false;
                    }
                    if(!Stage(file,key,undo))return undo;
                    bool existed=File.Exists(file);byte[] before=existed?File.ReadAllBytes(file):null;
                    try{
                        if(!existed){link.TargetPath=target;link.Arguments=args;link.WorkingDirectory=Path.GetDirectoryName(target);}
                        link.IconLocation=icon+",0";link.Save();
                        dynamic read=shell.CreateShortcut(file);
                        try{
                            string location=read.IconLocation;
                            if(!Equal(read.TargetPath,target)||!Equal(location.Replace(", ",","),icon+",0"))throw new IOException(L.T("Не удалось проверить ярлык ")+file);
                        }finally{Marshal.FinalReleaseComObject(read);}
                        Commit(file,key);
                    }catch{
                        if(existed)Platform.AtomicWrite(file,before);else if(File.Exists(file))File.Delete(file);
                        throw;
                    }
                    return true;
                }finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        internal static string EverythingIcon(string exe,string roaming){
            if(EverythingDark.Managed(exe))return EverythingDark.Icon;
            string dir=Path.GetDirectoryName(exe),ini=Path.Combine(dir,"Everything.ini");
            if(File.Exists(ini)&&new FileInfo(ini).Length<1048576){
                var option=File.ReadLines(ini).FirstOrDefault(line=>line.StartsWith("app_data=",StringComparison.OrdinalIgnoreCase));
                if(option!=null&&option.Trim()=="app_data=0")return Path.Combine(dir,"Everything.ico");
                if(option!=null&&option.Trim()=="app_data=1")return Path.Combine(roaming,"Everything.ico");
            }
            if(!Directory.Exists(roaming)&&File.Exists(ini))return Path.Combine(dir,"Everything.ico");
            return Path.Combine(roaming,"Everything.ico");
        }
        internal static string Apply(TrayInfo p,string tone,bool undo){
            var roots=PortableApps.UserLinks().ToArray();
            string actual=p.App.Id=="everything"&&!p.IsStore&&p.Path!=null?EverythingIcon(p.Path,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Everything")):null;
            return ApplyAt(p,tone,undo,roots,actual);
        }
        internal static string ApplyAt(TrayInfo p,string tone,bool undo,string[] roots,string everythingFile){
            if(!Supported(p))throw new IOException(L.T("Нет файла приложения."));
            string icon=Path.Combine(DirectoryPath,p.App.Id,tone+".ico");
            byte[] data=null;
            if(!undo){data=Icon(Source(p),tone);Platform.AtomicWrite(icon,data);}
            int found=0;var details=new List<string>();
            bool dark=p.App.Id=="everything"&&EverythingDark.Managed(p.Path);
            string group=Path.Combine(roots[1],Brand.StartGroup(roots[1]));
            string created=Path.Combine(group,dark?"Everything 1.5.lnk":p.App.Name+".lnk");
            const string oldTranslator="Click’n’Translate";
            if(p.App.Id=="translate"&&File.Exists(Path.Combine(group,oldTranslator+".lnk")))created=Path.Combine(group,oldTranslator+".lnk");
            var linkNames=p.App.Processes.Concat(p.App.Id=="translate"?new[]{p.App.Name,oldTranslator}:new[]{p.App.Name});
            foreach(string root in roots){
                foreach(string file in PortableApps.Links(root,Equal(root,roots[1])?3:0).ToArray()){
                    if(Equal(file,created)||Equal(Path.GetDirectoryName(file),Environment.GetFolderPath(Environment.SpecialFolder.Startup)))continue;
                    if(!Equal(root,roots[2])&&!linkNames.Any(s=>Path.GetFileName(file).IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0))continue;
                    try{if(ChangeLink(p,file,icon,undo,false,Equal(root,roots[2])))found++;}
                    catch(COMException){}catch(UnauthorizedAccessException){details.Add(L.T("Нет доступа к ")+file);}
                }
            }
            if(dark||undo||found==0||File.Exists(Key(p,created)+".sha")){
                if(ChangeLink(p,created,icon,undo,true)){found++;if(!undo)details.Add(L.T("Ярлык в «Пуск → ")+Brand.StartGroup(roots[1])+"»");}
            }
            if(p.App.Id=="everything"&&!p.IsStore){
                string file=everythingFile,key=Key(p,file);
                try{
                    if(Stage(file,key,undo)){Platform.AtomicWrite(file,data);Commit(file,key);}
                    details.Add(L.T("Перезапустите Everything через «Файл → Выход», чтобы обновить его значок."));
                }catch(UnauthorizedAccessException){details.Add(L.T("Нет доступа к Everything.ico. Изменены только ярлыки."));}
            }
            if(found==0&&!undo)throw new IOException(L.T("Не найден подходящий ярлык. Проверьте «Пуск → ")+Brand.StartGroup(roots[1])+"».");
            string marker=Path.Combine(DirectoryPath,p.App.Id,"selected.txt");Platform.EnsureNormal(marker);
            if(undo){if(File.Exists(marker))File.Delete(marker);}else Platform.AtomicWrite(marker,Encoding.ASCII.GetBytes(tone));
            return p.App.Name+" · "+(undo?L.T("Восстановлено"):L.T("Обновлено"))+L.T(" ярлыков ")+found+". "+String.Join(" ",details);
        }
    }
}

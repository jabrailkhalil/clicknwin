using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Clicknwin {
    // WinClean context-menu commands, limited to the current account and these verbs.
    internal static class ShellCommands {
        internal static RegistryKey User=Registry.CurrentUser;
        const string Options=@"Software\clicknwin\Menu";
        internal static bool Option(string name){
            using(var key=User.OpenSubKey(Options))return key!=null && Object.Equals(key.GetValue(name),1);
        }
        internal static void Style(RegistryKey key){
            bool shift=Option("ShiftOnly");string position=Option("AtTop")?"Top":"Bottom";
            if(shift)key.SetValue("Extended","");else key.DeleteValue("Extended",false);
            key.SetValue("Position",position);
            if(!Object.Equals(key.GetValue("Position"),position) || (key.GetValue("Extended")!=null)!=shift)
                throw new IOException(L.T("Windows не подтвердила расположение команды."));
        }
        static IEnumerable<string> Registered(){
            foreach(var verb in Titles.Keys)if(Active(verb))foreach(string path in Keys(verb))yield return path;
            foreach(bool copy in new[]{true,false})if(ContextMenu.Active(copy))yield return ContextMenu.PathFor(copy);
        }
        internal static void SetOption(string name,bool value){
            if(name!="ShiftOnly" && name!="AtTop")throw new ArgumentException(L.T("Неизвестный параметр меню."));
            bool before=Option(name);
            var targets=Registered().ToArray();
            using(var options=User.CreateSubKey(Options)){
                options.SetValue(name,value?1:0);
                try{
                    foreach(string path in targets)using(var key=User.OpenSubKey(path,true)){
                        if(key!=null)Style(key);
                    }
                }catch{
                    options.SetValue(name,before?1:0);
                    foreach(string path in targets)try{
                        using(var key=User.OpenSubKey(path,true))if(key!=null)Style(key);
                    }catch(UnauthorizedAccessException){}catch(IOException){}
                    throw;
                }
            }
            if(User==Registry.CurrentUser)Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
        }
        static readonly string[] Pictures={".png",".jpg",".jpeg",".bmp",".gif",".tiff",".webp"};
        internal static readonly Dictionary<string,string> Titles=new Dictionary<string,string>{
            {"sizes","Размеры папок · FreeSpace"},{"jpg","Конвертировать в JPG"},{"ico","Конвертировать в ICO"},
            {"clear","Очистить буфер обмена"},{"restart","Перезапустить Проводник"},
            {"cmd","Командная строка"},{"regedit","Редактор реестра"},{"extract","Извлечь содержимое"},
            {"media","Обработать видео или звук"},{"picture","Изменить размер и формат"},{"youtube","Скачать с YouTube в эту папку"},
            {"lens","Поиск по изображению в Google"},{"dupes","Найти дубликаты"},{"locked","Проверить занятый файл"},{"pack","Сжать или распаковать"}
        };
        internal static bool Rich(string verb){return new[]{"sizes","media","picture","youtube","lens","dupes","locked","pack"}.Contains(verb);}
        static IEnumerable<string> Keys(string verb){
            if(!Titles.ContainsKey(verb))throw new ArgumentException("Команда не поддерживается.");
            string[] groups;
            if(verb=="jpg" || verb=="ico")groups=Pictures.Where(x=>verb=="ico" || (x!=".jpg" && x!=".jpeg"))
                .Select(x=>@"SystemFileAssociations\"+x).ToArray();
            else if(verb=="extract"||verb=="dupes"||verb=="sizes")groups=new[]{"Directory"};
            else if(verb=="media")groups=Media.Movies.Concat(Media.Sounds).Select(x=>@"SystemFileAssociations\"+x).ToArray();
            else if(verb=="lens"||verb=="picture")groups=Media.Pictures.Select(x=>@"SystemFileAssociations\"+x).ToArray();
            else if(verb=="locked")groups=new[]{"*"};
            else if(verb=="pack")groups=new[]{@"SystemFileAssociations\.exe",@"SystemFileAssociations\.dll","Directory"};
            else groups=new[]{@"Directory\Background"};
            return groups.Select(k=>@"Software\Classes\"+k+@"\shell\clicknwin."+verb);
        }
        static string Command(string verb){
            string args=verb=="cmd"||verb=="youtube"?" \"%V\\.\"":Rich(verb)||verb=="extract"||verb=="jpg"||verb=="ico"?" \"%1\"":"";
            return Platform.Quote(Platform.Exe)+" --menu "+verb+args;
        }
        // Repair only exact, previously registered per-user commands after the
        // executable rename. Do not register missing verbs or reset custom icons.
        internal static void UpgradePaths(){
            string old=Path.Combine(Platform.AppDir,Brand.PreviousExe);
            if(!Brand.ReplacedExecutable(old))return;
            string previous=Platform.Quote(old),current=Platform.Quote(Platform.Exe);
            bool changed=false;
            Action<string,string> upgrade=(path,command)=>{
                string before=previous+command.Substring(current.Length);
                using(var root=User.OpenSubKey(path,true)){
                    if(root==null)return;
                    using(var key=root.OpenSubKey("command",true)){
                        if(key==null||!String.Equals(key.GetValue("") as string,before,StringComparison.OrdinalIgnoreCase))return;
                        key.SetValue("",command);
                        changed=true;
                        if(String.Equals(root.GetValue("Icon") as string,previous+",0",StringComparison.OrdinalIgnoreCase))
                            root.SetValue("Icon",current+",0");
                    }
                }
            };
            foreach(bool copy in new[]{true,false})upgrade(ContextMenu.PathFor(copy),ContextMenu.Command(copy));
            foreach(string verb in Titles.Keys)foreach(string path in Keys(verb))upgrade(path,Command(verb));
            if(changed&&User==Registry.CurrentUser)Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
        }
        internal static bool Active(string verb){
            return Keys(verb).All(path=>{
                using(var cmd=User.OpenSubKey(path+@"\command"))return cmd!=null && String.Equals(cmd.GetValue("") as string,Command(verb),StringComparison.OrdinalIgnoreCase);
            });
        }
        internal static void Set(string verb,bool enabled){
            foreach(var path in Keys(verb)){
                if(enabled){
                    using(var root=User.CreateSubKey(path)){
                        root.SetValue("MUIVerb",Titles[verb]);root.SetValue("Icon",Platform.Quote(Platform.Exe)+",0");
                        Style(root);root.SetValue("MultiSelectModel","Single");
                        using(var cmd=root.CreateSubKey("command"))cmd.SetValue("",Command(verb));
                    }
                }else{
                    using(var root=User.OpenSubKey(path)){
                        if(root==null || !Object.Equals(root.GetValue("MUIVerb"),Titles[verb]))continue;
                        if(root.GetSubKeyNames().Any(n=>n!="command"))throw new IOException(L.T("Другие команды в разделе ")+path+".");
                    }
                    User.DeleteSubKey(path+@"\command",false);User.DeleteSubKey(path,false);
                }
            }
            if(Active(verb)!=enabled)throw new IOException(L.T("Windows не подтвердила состояние меню."));
            if(User==Registry.CurrentUser)Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
        }
        static bool Confirm(string message){
            return MessageBox.Show(message,Brand.DisplayName,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
        }
        internal static int Run(string[] args){
            string verb=args[1];if(!Titles.ContainsKey(verb))return 1;
            string path=args.Length==3?Path.GetFullPath(args[2]):null;
            switch(verb){
                case "cmd":
                    if(!Directory.Exists(path) || path.StartsWith(@"\\"))throw new IOException("Выберите локальный каталог.");
                    Process.Start(new ProcessStartInfo(Platform.SystemExe("cmd.exe"),"/d"){UseShellExecute=true,WorkingDirectory=path});break;
                case "regedit":Platform.Open(Path.Combine(Platform.Win,"regedit.exe"));break;
                case "clear":Clipboard.Clear();break;
                case "restart":
                    if(Confirm(L.T("Перезапустить Проводник и сбросить кэш значков и эскизов? Завершите операции с файлами. Панель задач ненадолго исчезнет.")))ExplorerRefresh.Rebuild();
                    break;
                case "extract":
                    if(!Directory.Exists(path) || Directory.GetParent(path)==null)throw new IOException(L.T("Выберите папку внутри диска."));
                    if(Confirm(L.T("Переместить содержимое на уровень выше, затем убрать пустую папку?\r\n\r\n")+path+L.T("\r\n\r\nПри совпадении имён операция будет отменена.")))Extract(path);
                    break;
                case "jpg":case "ico":ConvertPicture(path,verb);break;
            }
            return 0;
        }
        internal static void Extract(string source){
            string path=Path.GetFullPath(source).TrimEnd('\\');
            if(path.StartsWith(@"\\") || path.Length<4 || !Directory.Exists(path))throw new IOException(L.T("Выберите локальную папку."));
            Platform.EnsureNormal(path);
            string parent=Path.GetDirectoryName(path);
            if(parent==null || (File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System))!=0)
                throw new IOException(L.T("Эту папку нельзя разобрать."));
            var protectedFolders=FolderIcons.MachineFolders().Concat(FolderIcons.PersonalFolders()).Select(f=>f.Path)
                .Concat(new[]{Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)});
            if(protectedFolders.Any(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase)))
                throw new IOException(L.T("Выберите обычную папку."));
            var moves=Directory.GetFileSystemEntries(path).Select(file=>new{From=file,To=Path.Combine(parent,Path.GetFileName(file)),Dir=Directory.Exists(file)}).ToArray();
            if(moves.Length==0)throw new IOException(L.T("В папке нет файлов."));
            foreach(var f in moves){
                Platform.EnsureNormal(f.From);
                if(File.Exists(f.To)||Directory.Exists(f.To))throw new IOException(L.T("Совпадение имени. Содержимое осталось на месте.\r\n")+f.To);
                if(Path.GetFileName(f.From).Equals("desktop.ini",StringComparison.OrdinalIgnoreCase))
                    throw new IOException(L.T("В папке есть собственный desktop.ini. Перенос отменён, чтобы сохранить оформление."));
            }
            int done=0;
            try{
                foreach(var f in moves){if(f.Dir)Directory.Move(f.From,f.To);else File.Move(f.From,f.To);done++;}
                Directory.Delete(path,false);
            }catch{
                for(int i=done-1;i>=0;i--){
                    var f=moves[i];if(f.Dir)Directory.Move(f.To,f.From);else File.Move(f.To,f.From);
                }
                throw;
            }
        }
        static byte[] Encode(BitmapSource bmp,BitmapEncoder encoder){
            using(var output=new MemoryStream()){
                encoder.Frames.Add(BitmapFrame.Create(bmp));encoder.Save(output);return output.ToArray();
            }
        }
        static byte[] Icon(BitmapSource image){
            int[] sizes={16,24,32,48,64,128,256};
            var frames=new List<byte[]>();
            foreach(int size in sizes){
                var view=new DrawingVisual();
                double ratio=(double)size/Math.Max(image.PixelWidth,image.PixelHeight),w=ratio*image.PixelWidth,h=ratio*image.PixelHeight;
                RenderOptions.SetBitmapScalingMode(view,BitmapScalingMode.HighQuality);
                using(var dc=view.RenderOpen())dc.DrawImage(image,new Rect((size-w)/2,(size-h)/2,w,h));
                var bmp=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bmp.Render(view);
                frames.Add(Encode(bmp,new PngBitmapEncoder()));
            }
            using(var data=new MemoryStream())using(var writer=new BinaryWriter(data)){
                writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
                int offset=6+sizes.Length*16;
                for(int i=0;i<sizes.Length;i++){
                    writer.Write((byte)sizes[i]);writer.Write((byte)sizes[i]);writer.Write((ushort)0);
                    writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(frames[i].Length);writer.Write(offset);
                    offset+=frames[i].Length;
                }
                foreach(byte[] frame in frames)writer.Write(frame);
                return data.ToArray();
            }
        }
        internal static string ConvertPicture(string path,string format){
            if(!File.Exists(path) || !Pictures.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase))
                throw new IOException("Нужен файл изображения.");
            byte[] data;
            using(var stream=File.OpenRead(path)){
                var src=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand).Frames[0];
                if((long)src.PixelWidth*src.PixelHeight>60000000)throw new IOException(L.T("Разрешение больше 60 мегапикселей."));
                if(format=="ico")data=Icon(src);
                else if(format=="jpg"){
                    var view=new DrawingVisual();var bounds=new Rect(0,0,src.PixelWidth,src.PixelHeight);
                    using(var dc=view.RenderOpen()){dc.DrawRectangle(Brushes.White,null,bounds);dc.DrawImage(src,bounds);}
                    var bitmap=new RenderTargetBitmap(src.PixelWidth,src.PixelHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(view);
                    data=Encode(bitmap,new JpegBitmapEncoder{QualityLevel=95});
                }else throw new IOException(L.T("Неизвестный формат."));
            }
            string main=Path.Combine(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path));
            string target=main+"."+format;
            for(int i=2;File.Exists(target)||Directory.Exists(target);i++)target=main+" ("+i+")."+format;
            using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(data,0,data.Length);
            Platform.Updated(target);return target;
        }
    }
}

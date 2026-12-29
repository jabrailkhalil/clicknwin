using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Clicknwin {
    // Official Windows ZIPs. Validate version, size and digest together. Never
    // derive a download URL or an executable name from a user's import file.
    internal sealed class PortableRelease {
        internal readonly string Id,Name,Folder,Entry,Prefix,Url,Digest;
        internal readonly long Size;
        readonly string required;
        PortableRelease(string id,string name,string product,string prefix,string url,long size,string sha,string requiredFile){
            Id=id;Name=name;Folder=product+" Portable";Entry=product+".exe";Prefix=prefix;
            Url=url;Size=size;Digest=sha;required=requiredFile;
        }
        static readonly PortableRelease Ide=new PortableRelease("xynapse","Xynapse","Xynapse","",
            "https://github.com/jabrailkhalil/xynapse/releases/download/v1.108.1/Xynapse-portable-win32-x64-1.108.1.zip",
            308267213,"4CE87ADE3799A22F63F04DCEF0AECEBBB9C43E39C04B975C87DE7BD19C05082F",@"resources\app\product.json");
        static readonly PortableRelease Light=new PortableRelease("xynapse-light","Xynapse Light","XynapseLight","",
            "https://github.com/jabrailkhalil/xynapse/releases/download/light-v1.108.1/Xynapse-Light-portable-win32-x64-1.108.1.zip",
            298803511,"3ABB7C5857E000FE552BE0E1820AC0A3182902659756B715AD966A3F2FB8D041",@"resources\app\product.json");
        static readonly PortableRelease Translator=new PortableRelease("translate","Click’n’Translate","ClicknTranslate","ClicknTranslate/",
            "https://github.com/jabrailkhalil/clickntranslate/releases/download/v1.8.3/Click-n-Translate-1.8.3-windows-portable-x64.zip",
            307001116,"45AB8A1F088AA4B1BAF39405EC0910825ED9E90E76D610F63640C84217128EEF",@"app\ClicknTranslateApp.exe");
        static readonly PortableRelease Shifrus=new PortableRelease("shifrus","Shifrus","Shifrus","",null,0,null,"version.txt");
        internal static PortableRelease For(string id){
            if(id=="shifrus"||id==PackageShelf.Shifrus)return Shifrus;
            return id=="xynapse-light"||id==PackageShelf.Light?Light:id=="xynapse"||id==PackageShelf.Ide?Ide:id=="translate"||id==PackageShelf.Translate?Translator:null;
        }
        internal static string Text(string ru,string en,string zh,string de,string fr,string es){
            switch(L.Code){case "ru":return ru;case "zh":return zh;case "de":return de;case "fr":return fr;case "es":return es;default:return en;}
        }
        internal string Hint{get{return "Portable · ZIP · "+(version==null?"":Platform.Size(Size)+" · ")+"SHA-256\n"+
            Text("Без мастера. Выбери папку, и мы создадим в ней «{0}».","No setup wizard. Pick a folder to create “{0}” in it.","无需安装向导。选择一个文件夹，在其中创建“{0}”。",
                "Ohne Assistent. Wähle einen Ordner, in dem „{0}“ angelegt wird.","Sans assistant. Choisissez un dossier où créer « {0} ».","Sin asistente. Elige la carpeta donde crear «{0}».").Replace("{0}",Folder);}}
        string Record{get{return Path.Combine(Platform.UserStore,Id+"-portable.txt");}}
        internal static void PreferManualPath(string id,string exe){
            var product=For(id);
            if(product==null||!File.Exists(product.Record)||String.Equals(Find(id),exe,StringComparison.OrdinalIgnoreCase))return;
            // An explicit choice from "Select EXE" supersedes only our preference.
            Platform.AtomicWrite(product.Record,new byte[0]);
        }
        static bool Local(string path){
            if(String.IsNullOrEmpty(path)||path.Length<3||!Char.IsLetter(path[0])||path[1]!=':'||path[2]!='\\'||path.IndexOf(':',2)>=0||Path.GetFullPath(path)!=path)return false;
            DriveType drive=new DriveInfo(path.Substring(0,3)).DriveType;
            return drive==DriveType.Fixed||drive==DriveType.Removable;
        }
        bool Ready(string folder){
            string launch=Path.Combine(folder,Entry),extra=Path.Combine(folder,required);
            Platform.EnsureNormal(launch);Platform.EnsureNormal(extra);
            return File.Exists(launch)&&File.Exists(extra);
        }
        internal static string Find(string id){
            var product=For(id);
            if(product==null)return null;
            try{
                var info=new FileInfo(product.Record);
                if(!info.Exists||info.Length>2048)return null;
                Platform.EnsureNormal(info.FullName);
                string root=File.ReadAllText(info.FullName);
                if(!Local(root)||!Path.GetFileName(root).Equals(product.Folder,StringComparison.OrdinalIgnoreCase)||!product.Ready(root))return null;
                return Path.Combine(root,product.Entry);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(NotSupportedException){}
            return null;
        }
        static readonly Regex Reserved=new Regex(@"^(?:CON|NUL|AUX|PRN|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³])(?:\s*\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly char[] Invalid=Path.GetInvalidFileNameChars();
        static string Child(string root,string relative){
            foreach(var part in relative.Split('/')){
                if(part.Length==0||part.EndsWith(".",StringComparison.Ordinal)||part.EndsWith(" ",StringComparison.Ordinal)||
                   part.IndexOfAny(Invalid)>=0||Reserved.IsMatch(part))throw new InvalidDataException();
            }
            string result=Path.GetFullPath(Path.Combine(root,relative.Replace('/','\\')));
            if(!result.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            return result;
        }
        static IOException Conflict(string target){
            return new IOException(Text("Путь занят. Выбери другую папку. Существующие файлы сохранены.","Choose another folder. Existing files were kept.","此路径已占用。请选择其他文件夹。原文件已保留。",
                "Wähle einen anderen Ordner. Vorhandene Dateien bleiben erhalten.","Choisissez un autre dossier. Les fichiers existants sont conservés.","Elige otra carpeta. Se han conservado los archivos existentes.")+"\n"+target);
        }
        // Keep the original ZIP pins for the first supported release only.
        // Installation always binds to a freshly validated repo and tag.
        Version version;
        bool updating;
        const string Receipt=".clicknwin-version";
        internal PortableRelease Bind(StoreRelease release,bool upgrade){
            if(release==null||release.Key!=Id)throw StoreRelease.BadData();
            var file=release.Need(true);
            return new PortableRelease(Id,Name,Path.GetFileNameWithoutExtension(Entry),Prefix,file.Url,file.Size,file.Digest,required){
                version=release.Version,updating=upgrade
            };
        }
        // Read the program's own version too. Its built-in updater may have
        // installed a newer version since our last portable receipt.
        Version PackageVersion(string folder){
            string extra=Path.Combine(folder,required);
            Platform.EnsureNormal(extra);
            Version v;
            if(Id=="shifrus"){
                if(new FileInfo(extra).Length>50||!Version.TryParse(File.ReadAllText(extra).Trim(),out v))throw StoreRelease.BadData();
                return v;
            }
            if(Id!="translate"){
                if(new FileInfo(extra).Length>(2<<20))throw StoreRelease.BadData();
                object number,product;
                var map=new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(extra)) as Dictionary<string,object>;
                if(map==null||!map.TryGetValue("version",out number)||!Version.TryParse(number as string,out v)||
                   !map.TryGetValue("nameShort",out product)||product as string!=Name)throw StoreRelease.BadData();
                return v;
            }
            string manifest=Path.Combine(folder,"program-files.sha256");
            Platform.EnsureNormal(manifest);
            if(File.Exists(manifest)){
                if(new FileInfo(manifest).Length>(8<<20))throw StoreRelease.BadData();
                using(var reader=File.OpenText(manifest)){
                    string first=reader.ReadLine();
                    const string label="# ClicknTranslate ";
                    if(first==null||!first.StartsWith(label,StringComparison.Ordinal)||!Version.TryParse(first.Substring(label.Length),out v))
                        throw StoreRelease.BadData();
                    return v;
                }
            }
            // A previously installed 1.8.3 may lack the text manifest.
            using(var hash=SHA256.Create())using(var stream=File.OpenRead(extra)){
                if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")!="60C5013BEC6879BDFF68847A27867ECE1811D9D917A0B1FB261E0CDF4E88C139")throw StoreRelease.BadData();
                return new Version(1,8,3);
            }
        }
        Version CurrentVersion(string folder){
            Version v=PackageVersion(folder);
            string stamp=Path.Combine(folder,Receipt);
            Platform.EnsureNormal(stamp);
            if(File.Exists(stamp)){
                Version receipt;
                if(new FileInfo(stamp).Length>50||!Version.TryParse(File.ReadAllText(stamp),out receipt))throw StoreRelease.BadData();
                if(receipt>v)v=receipt;
            }
            return v;
        }
        internal string Current(string parent){
            if(!updating)return null;
            var old=CurrentVersion(Destination(parent));
            if(old<version)return null;
            return (old==version?Text("Установлена последняя версия","Already up to date","已是最新版本","Bereits aktuell","Déjà à jour","Ya está al día"):
                Text("Локальная версия новее","Local version is newer","本地版本更新","Lokale Version ist neuer","Version locale plus récente","La versión local es más reciente"))+" · "+old;
        }
        void CheckClosed(){
            foreach(var name in Id=="translate"?new[]{"ClicknTranslate","ClicknTranslateApp"}:new[]{Path.GetFileNameWithoutExtension(Entry)}){
                var open=System.Diagnostics.Process.GetProcessesByName(name);
                foreach(var process in open)process.Dispose();
                if(open.Length>0)throw new IOException(Text("Закрой программу перед обновлением.","Close the app before updating.","更新前请先关闭应用。",
                    "Schließe die App vor dem Update.","Fermez l’application avant la mise à jour.","Cierra la aplicación antes de actualizar.")+" "+Name);
            }
        }
        static void CopyProfile(string from,string to,CancellationToken cancel){
            Platform.EnsureNormal(from);Platform.EnsureNormal(to);
            Directory.CreateDirectory(to);
            foreach(string item in Directory.EnumerateFileSystemEntries(from)){
                cancel.ThrowIfCancellationRequested();
                string dest=Child(to,Path.GetFileName(item));
                Platform.EnsureNormal(item);Platform.EnsureNormal(dest);
                if(Directory.Exists(item))CopyProfile(item,dest,cancel);
                else File.Copy(item,dest,false);
            }
        }
        // Never patch an active tree in place. Keep an unmodified sibling
        // including the old program and user data, even after a successful swap.
        internal string Backup{get;private set;}
        void PublishUpdate(string parent,string target,string stage,CancellationToken cancel){
            if(Current(parent)!=null)throw Conflict(target);
            CheckClosed();
            string data=Path.Combine(target,"data");
            if(Directory.Exists(data))CopyProfile(data,Path.Combine(stage,"data"),cancel);
            cancel.ThrowIfCancellationRequested();
            string backup=target+".previous-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
            Platform.EnsureNormal(stage);Destination(parent);CheckClosed();
            Directory.Move(target,backup);
            try{Directory.Move(stage,target);}
            catch{
                if(!Directory.Exists(target)&&!File.Exists(target))Directory.Move(backup,target);
                throw;
            }
            Backup=backup;
        }
        string Destination(string parent){
            if(!Local(parent)||!Directory.Exists(parent))throw new IOException(L.T("Укажите локальную переносимую копию приложения."));
            Platform.EnsureNormal(parent);
            string target=Path.Combine(parent,Folder);
            if(updating){
                if(version==null||!String.Equals(Path.Combine(target,Entry),Find(Id),StringComparison.OrdinalIgnoreCase))throw Conflict(target);
                Platform.EnsureNormal(target);
            }else if(File.Exists(target)||Directory.Exists(target))throw Conflict(target);
            return target;
        }
        // Verify while holding the archive open. Only publish a complete tree.
        internal string Unpack(string zip,string parent,CancellationToken cancel,Action<int> progress){
            string target=Destination(parent);
            string stage=Path.Combine(parent,".cnw-"+Guid.NewGuid().ToString("N").Substring(0,16));
            if(File.Exists(stage)||Directory.Exists(stage))throw Conflict(stage);
            cancel.ThrowIfCancellationRequested();
            using(var src=File.OpenRead(zip)){
                using(var sha=SHA256.Create()){
                    if(src.Length!=Size||BitConverter.ToString(sha.ComputeHash(src)).Replace("-","")!=Digest)
                        throw new IOException(L.T("Контрольная сумма файла не совпала. Установка остановлена."));
                }
                src.Position=0;cancel.ThrowIfCancellationRequested();
                using(var archive=new ZipArchive(src,ZipArchiveMode.Read)){
                    var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var plan=new List<KeyValuePair<ZipArchiveEntry,string>>();
                    long total=0;
                    if(archive.Entries.Count>12000)throw new InvalidDataException();
                    foreach(var entry in archive.Entries){
                        cancel.ThrowIfCancellationRequested();
                        string name=entry.FullName;
                        bool dir=name.EndsWith("/",StringComparison.Ordinal);
                        int attr=entry.ExternalAttributes,kind=(attr>>16)&0xf000;
                        if(!name.StartsWith(Prefix,StringComparison.Ordinal)||(attr&0x400)!=0||(kind!=0&&kind!=(dir?0x4000:0x8000))||
                           entry.Length<0||entry.Length>384L*1024*1024||(dir&&entry.Length!=0))throw new InvalidDataException();
                        string relative=name.Substring(Prefix.Length);
                        if(dir)relative=relative.Substring(0,relative.Length-1);
                        string path=Child(stage,relative);
                        if(!paths.Add(path)||(total+=entry.Length)>1200L*1024*1024)throw new InvalidDataException();
                        plan.Add(new KeyValuePair<ZipArchiveEntry,string>(entry,path));
                    }
                    if(!paths.Contains(Path.Combine(stage,Entry))||!paths.Contains(Path.Combine(stage,required)))throw new InvalidDataException();
                    if(new DriveInfo(parent.Substring(0,3)).AvailableFreeSpace<total)throw new IOException(Text(
                        "Не хватает места на диске.","Not enough free disk space.","磁盘空间不足。","Nicht genug freier Speicherplatz.","Espace disque insuffisant.","No hay espacio suficiente."));
                    Directory.CreateDirectory(stage);
                    bool moved=false;
                    try{
                        long done=0;byte[] buffer=new byte[131072];int last=64;
                        foreach(var step in plan){
                            cancel.ThrowIfCancellationRequested();
                            var entry=step.Key;string path=step.Value;
                            bool dir=entry.FullName.EndsWith("/",StringComparison.Ordinal);
                            string container=dir?path:Path.GetDirectoryName(path);
                            Platform.EnsureNormal(container);Directory.CreateDirectory(container);Platform.EnsureNormal(container);
                            if(dir)continue;
                            using(var input=entry.Open())using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                                int read;
                                while((read=input.Read(buffer,0,buffer.Length))>0){
                                    cancel.ThrowIfCancellationRequested();
                                    if(output.Position+read>entry.Length)throw new InvalidDataException();
                                    output.Write(buffer,0,read);done+=read;
                                    int value=65+(int)(34*done/total);
                                    if(value>last){last=value;progress(value);}
                                }
                                if(output.Length!=entry.Length)throw new InvalidDataException();
                            }
                            // The alternate stream suffix can push valid package paths past MAX_PATH.
                            TrayApp.SetWebOrigin(@"\\?\"+path,Url);
                        }
                        if(!Ready(stage))throw new InvalidDataException();
                        cancel.ThrowIfCancellationRequested();
                        Destination(parent);
                        if(version!=null){
                            if(PackageVersion(stage)!=version)throw StoreRelease.BadData();
                            string receipt=Path.Combine(stage,Receipt);
                            using(var file=new FileStream(receipt,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                                var bytes=Encoding.UTF8.GetBytes(version.ToString());file.Write(bytes,0,bytes.Length);
                            }
                        }
                        if(updating)PublishUpdate(parent,target,stage,cancel);
                        else Directory.Move(stage,target);
                        moved=true;
                        if(!updating)Platform.AtomicWrite(Record,new UTF8Encoding(false).GetBytes(target));
                        progress(100);
                        return Path.Combine(target,Entry);
                    }finally{
                        if(!moved&&Directory.Exists(stage)){
                            Platform.EnsureNormal(stage);
                            Directory.Delete(stage,true);
                        }
                    }
                }
            }
        }
        internal string Download(string parent,CancellationToken cancel,Action<int> progress){
            if(version==null)throw StoreRelease.BadData();
            if(updating)CheckClosed();
            Destination(parent);
            string file=Path.Combine(parent,".cnw-"+Guid.NewGuid().ToString("N")+".zip");
            try{
                DirectInstall.DownloadPortable(Url,file,Size,cancel,progress);
                cancel.ThrowIfCancellationRequested();
                progress(64);
                return Unpack(file,parent,cancel,progress);
            }catch(IOException){
                cancel.ThrowIfCancellationRequested();
                throw;
            }catch(WebException ex){
                if(ex.Response!=null)ex.Response.Dispose();
                cancel.ThrowIfCancellationRequested();
                throw new IOException(Text("GitHub не ответил. Проверь подключение и повтори загрузку.","GitHub download failed. Check your connection and try again.",
                    "GitHub 下载失败。请检查连接并重试。","GitHub-Download fehlgeschlagen. Prüfe die Verbindung.","Échec du téléchargement GitHub. Vérifiez la connexion.","Error al descargar de GitHub. Comprueba tu conexión."));
            }finally{if(File.Exists(file))File.Delete(file);}
        }
    }

    internal partial class Shell {
        // Native folder dialog is the last confirmation. No EXE is started.
        void InstallPortable(string id){TransferPortable(id,false,null);}
        void UpdatePortable(string id){TransferPortable(id,true,null);}
        void TransferPortable(string id,bool update,StoreRelease selected){
            PortableRelease product=PortableRelease.For(id);
            if(product==null||busy)return;
            string title=product.Name+" Portable";
            string folder;
            try{
                if(update){
                    string previous=PortableRelease.Find(id);
                    if(previous==null)throw new FileNotFoundException(product.Name);
                    folder=Path.GetDirectoryName(Path.GetDirectoryName(previous));
                }else folder=Pick.Folder(L.T("Выбрать папку")+"  ·  "+product.Folder,new WindowInteropHelper(this).Handle);
                if(String.IsNullOrEmpty(folder))return;
            }catch(Exception ex){Error(title,ex);return;}
            RunAction(title,async()=>{
                using(var cancel=new CancellationTokenSource()){
                    var current=OneLine(title,14,"Ink",true);
                    var meter=V.Meter(4,false);meter.Maximum=100;meter.Margin=V.M(6,0);
                    V.Name(meter,"portable-progress",title);
                    Button stop=null;
                    stop=V.Btn(L.T("Отмена"),()=>{stop.IsEnabled=false;cancel.Cancel();});
                    V.Name(stop,"portable-cancel",L.T("Отмена"));
                    var bar=V.Grid(-1,0);bar.Margin=new Thickness(14,9,10,9);
                    var state=V.Stack(current,meter);state.VerticalAlignment=VerticalAlignment.Center;state.Margin=new Thickness(0,0,14,0);
                    V.At(bar,state);V.At(bar,stop,1);
                    progress.Visibility=messageBar.Visibility=Visibility.Collapsed;
                    purchaseBar.Child=V.Box(bar);purchaseBar.IsEnabled=true;purchaseBar.Visibility=Visibility.Visible;
                    string path;
                    try{
                        meter.IsIndeterminate=true;
                        var source=selected??await Task.Run(()=>StoreRelease.Resolve(id,cancel.Token));
                        product=product.Bind(source,update);
                        string currentVersion=await Task.Run(()=>product.Current(folder));
                        if(currentVersion!=null)return new Outcome(title+" · "+currentVersion,currentVersion);
                        meter.IsIndeterminate=false;
                        var status=new Progress<int>(value=>{
                            current.Text=title+"  ·  "+source.Version+"  ·  "+value+" %";
                            meter.Value=value;
                        });
                        path=await Task.Run(()=>Packages.WithInstallLock(()=>product.Download(folder,cancel.Token,((IProgress<int>)status).Report)));
                    }finally{purchaseBar.Visibility=Visibility.Collapsed;}
                    string key=id=="xynapse"?PackageShelf.Ide:id=="xynapse-light"?PackageShelf.Light:"app:"+id;
                    packageChoices.Remove(key);storeFailed.Remove(key);
                    installed=null;availableUpdates=null;
                    string saved=product.Backup==null?"":"\n"+L.T("Резервная копия")+" · "+product.Backup;
                    return new Outcome(title+"\n"+path+saved,title+" · "+L.T("Готово"));
                }
            });
        }
    }
}

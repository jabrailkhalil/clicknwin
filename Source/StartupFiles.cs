using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class StartupCandidate {
        internal string Source,FileName,Target,Arguments,Fingerprint;
        internal string Destination {get{return Path.Combine(StartupList.Folder,FileName);}}
    }
    internal static partial class StartupList {
        internal static string Removed=Path.Combine(Platform.UserStore,"RemovedStartup");
        static string Digest(string file){
            using(var h=SHA256.Create())using(var stream=File.OpenRead(file))return BitConverter.ToString(h.ComputeHash(stream));
        }
        static bool Personal(string path){
            if(String.IsNullOrEmpty(path)||path.StartsWith(@"\\")||!Path.IsPathRooted(path)||!File.Exists(path))return false;
            Platform.EnsureNormal(path);
            return new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed;
        }
        internal static StartupCandidate Candidate(string selected){
            string path=Path.GetFullPath(selected);
            if(!Personal(path))throw new IOException("Выберите локальный файл программы или ярлык.");
            string ext=Path.GetExtension(path).ToLowerInvariant(),dest=Path.GetFileNameWithoutExtension(path)+".lnk";
            if(ext!=".exe" && ext!=".lnk")throw new IOException("Подходят программы EXE и ярлыки LNK.");
            if(dest.StartsWith("clicknwin-",StringComparison.OrdinalIgnoreCase))throw new IOException("Для этого ярлыка используйте «Автозагрузка».");
            var item=new StartupCandidate{Source=path,FileName=dest,Target=path,Arguments=""};
            if(ext==".lnk"){
                if(new FileInfo(path).Length>1048576)throw new IOException("Некорректный ярлык.");
                item.Fingerprint=Digest(path);
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")),link=null;
                try{
                    link=shell.CreateShortcut(path);
                    item.Target=LocalExe((string)link.TargetPath);item.Arguments=(string)link.Arguments??"";
                }finally{Release(link);Release(shell);}
            }
            if(!Personal(item.Target) || item.Target.StartsWith(Platform.Win+"\\",StringComparison.OrdinalIgnoreCase) ||
                !item.Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || item.Target.StartsWith(Folder+"\\",StringComparison.OrdinalIgnoreCase))
                throw new IOException("Нужен ярлык установленного настольного приложения. Системные команды и недоступные файлы пропускаются.");
            if(File.Exists(item.Destination))throw new IOException("В папке автозагрузки уже есть "+dest+". Исходный ярлык сохранён.");
            return item;
        }
        internal static string AddShortcut(StartupCandidate item){
            Platform.EnsureNormal(Folder);Directory.CreateDirectory(Folder);
            var fresh=Candidate(item.Source);
            if(item.Target!=fresh.Target||item.Arguments!=fresh.Arguments||item.Fingerprint!=fresh.Fingerprint||item.FileName!=fresh.FileName)
                throw new IOException("Файл изменился. Выберите его заново.");
            string tmp=Path.Combine(Folder,".clicknwin-"+Guid.NewGuid().ToString("N")+".lnk");
            try{
                if(item.Fingerprint!=null){
                    File.Copy(item.Source,tmp,false);
                    if(Digest(tmp)!=item.Fingerprint)throw new IOException("Ярлык изменился во время копирования.");
                }else{
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")),link=null;
                    try{
                        link=shell.CreateShortcut(tmp);link.TargetPath=item.Target;
                        link.WorkingDirectory=Path.GetDirectoryName(item.Target);link.Save();
                    }finally{Release(link);Release(shell);}
                }
                var test=new List<StartupRow>();Shortcuts(test,Folder,User);
                if(!test.Any(t=>t.Entry==Path.GetFileName(tmp)&&String.Equals(t.Path,item.Target,StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("Windows не подтвердила путь в ярлыке.");
                File.Move(tmp,item.Destination);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
            var state=Flag(User,"StartupFolder",item.FileName) as byte[];
            return item.FileName+(state!=null && state.Length>0 && (state[0]&1)!=0?" добавлен. Ранее выключен в Windows. Включите в списке.":" добавлен в автозагрузку.");
        }
        static StartupRow Current(StartupRow original){
            var list=new List<StartupRow>();
            var root=original.Personal?User:Machine;
            if(original.Group=="Run"||original.Group=="Run32")RegistryItems(list,root,original.Group=="Run32");
            if(original.Group=="StartupFolder")Shortcuts(list,original.Personal?Folder:SharedFolder,root);
            return list.FirstOrDefault(x=>x.Entry==original.Entry&&x.Path==original.Path&&x.Identity==original.Identity&&x.On==original.On);
        }
        internal static bool CanRemove(StartupRow item){
            return item.Personal && item.Path!=null && !item.Path.StartsWith(Platform.Win+"\\",StringComparison.OrdinalIgnoreCase) && (item.Group=="Run" || (item.Group=="StartupFolder" && item.Entry.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)))
                && (item.Editable||item.Missing) ;
        }
        internal static string RemoveEntry(StartupRow item){
            if(!CanRemove(item))throw new IOException("Этой записью управляет Windows.");
            var match=Current(item);
            if(match==null||!CanRemove(match))throw new IOException("Запись изменилась. Обновите список.");
            Platform.EnsureNormal(Removed);Directory.CreateDirectory(Removed);
            string token=Guid.NewGuid().ToString("N");
            if(match.Group=="StartupFolder"){
                string path=Path.Combine(Folder,match.Entry);
                Platform.EnsureNormal(path);
                string dest=Path.Combine(Removed,token+".link");
                File.Copy(path,dest,false);
                if(Digest(dest)!=Digest(path))throw new IOException("Не удалось проверить сохранённый ярлык.");
                Platform.AtomicWrite(Path.Combine(Removed,token+".name"),Encoding.UTF8.GetBytes(match.Entry));
                File.Delete(path);
            }else{
                using(var k=User.OpenSubKey(Run,true)){
                    if(k==null||!Object.Equals(k.GetValue(match.Entry,null,RegistryValueOptions.DoNotExpandEnvironmentNames),match.Identity))
                        throw new IOException("Команда изменилась.");
                    var kind=k.GetValueKind(match.Entry);
                    if(kind!=RegistryValueKind.String && kind!=RegistryValueKind.ExpandString)throw new IOException("Неподдерживаемая запись.");
                    using(var backup=User.CreateSubKey(@"Software\clicknwin\RemovedStartup\"+token)){
                        backup.SetValue("Name",match.Entry);backup.SetValue("Original",match.Identity,kind);
                        if(!Object.Equals(backup.GetValue("Original",null,RegistryValueOptions.DoNotExpandEnvironmentNames),match.Identity))throw new IOException("Не удалось сохранить запись.");
                    }
                    k.DeleteValue(match.Entry);
                }
            }
            if(Current(match)!=null)throw new IOException("Запись по-прежнему присутствует в автозагрузке.");
            return token;
        }
        internal static string RestoreEntry(string token){
            Guid parsed;
            if(!Guid.TryParseExact(token,"N",out parsed))throw new ArgumentException();
            string backup=@"Software\clicknwin\RemovedStartup\"+token;
            using(var saved=User.OpenSubKey(backup)){
                if(saved!=null){
                    string name=saved.GetValue("Name") as string;
                    string value=saved.GetValue("Original",null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    if(String.IsNullOrEmpty(name)||String.IsNullOrEmpty(value))throw new InvalidDataException();
                    using(var run=User.CreateSubKey(Run)){
                        if(run.GetValue(name)!=null)throw new IOException("Имя уже занято. Ничего не перезаписано.");
                        run.SetValue(name,value,saved.GetValueKind("Original"));
                        if(!Object.Equals(run.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames),value))throw new IOException("Запись не подтверждена.");
                    }
                    User.DeleteSubKey(backup);return name;
                }
            }
            string link=Path.Combine(Removed,token+".link"),marker=Path.Combine(Removed,token+".name");
            Platform.EnsureNormal(link);Platform.EnsureNormal(marker);Platform.EnsureNormal(Folder);
            string filename=File.ReadAllText(marker);
            if(filename!=Path.GetFileName(filename)||!filename.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))throw new IOException("Неверное имя ярлыка.");
            string restored=Path.Combine(Folder,filename);
            File.Copy(link,restored,false);
            if(Digest(link)!=Digest(restored))throw new IOException("Не удалось проверить ярлык.");
            File.Delete(link);File.Delete(marker);return filename;
        }
        internal static string Key(StartupRow row){
            using(var alg=SHA256.Create()){
                var identity=String.Join("\n",row.Group,row.Entry,row.Source,row.Group=="Package"||row.Group=="Run"?row.Identity:row.Group=="Scheduler"?row.Path+"\n"+row.TaskProfile:row.Path);
                return BitConverter.ToString(alg.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","");
            }
        }
        internal static void ExportProfile(string path,StartupRow[] items){
            if(!String.Equals(Path.GetExtension(path),".xml",StringComparison.OrdinalIgnoreCase))throw new IOException("Выберите файл XML.");
            var rows=items.Where(x=>ProfileCandidate(x)).GroupBy(Key).Select(g=>g.First()).ToArray();
            if(rows.Length==0)throw new IOException("Нет доступных личных записей.");
            var xml=new XElement("startup",new XAttribute("version","1"),rows.Select(r=>new XElement("entry",new XAttribute("key",Key(r)),new XAttribute("name",r.Name),new XAttribute("on",r.On?"1":"0"))));
            Platform.AtomicWrite(path,Encoding.UTF8.GetBytes(xml.ToString()));
            var check=ReadProfile(path);
            if(rows.Any(r=>!check.ContainsKey(Key(r))||check[Key(r)]!=r.On))throw new IOException("Экспорт не подтверждён.");
        }
        internal static Dictionary<string,bool> ReadProfile(string path){
            var result=new Dictionary<string,bool>();
            var opt=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=512000,IgnoreWhitespace=true};
            using(var reader=XmlReader.Create(path,opt)){
                var root=XDocument.Load(reader).Root;
                if(root==null || root.Name!="startup" || (string)root.Attribute("version")!="1" || root.Attributes().Count()!=1 || root.Value.Trim()!="")
                    throw new InvalidDataException("Выберите профиль из раздела «Автозагрузка».");
                foreach(var e in root.Elements()){
                    string key=(string)e.Attribute("key"),on=(string)e.Attribute("on");
                    if(e.Name!="entry"||e.HasElements||e.Attributes().Count()!=3||e.Attribute("name")==null||key==null||key.Length!=64||key.Any(c=>!Uri.IsHexDigit(c))||
                        (on!="0"&&on!="1")||result.ContainsKey(key))throw new InvalidDataException("Некорректная запись профиля.");
                    result[key]=on=="1";
                }
            }
            if(result.Count==0)throw new InvalidDataException("Профиль пуст.");
            return result;
        }
    }
}

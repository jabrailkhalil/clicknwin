using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Clicknwin {
    internal class FolderTarget {
        public string Id,Name,Path;
        public FolderTarget(string id,string name,string path){Id=id;Name=name;Path=path;}
    }
    internal static partial class FolderIcons {
        internal const string ShellKey=Platform.Explorer+@"\Shell Icons";
        // Windows 10 has a different imageres layout. Use standalone files,
        // never the Windows 11 resource offsets or its thumbnail layers.
        internal static bool Classic {get{return Platform.Windows.IsWindows10;}}
        internal static string ClassicIcon(string id,string tone){return Asset(true,id,tone)+",0";}
        static string ClassicTone(RegistryKey hive){
            using(var key=hive.OpenSubKey(ShellKey)){
                if(key==null)return null;
                string closed=key.GetValue("3") as string,open=key.GetValue("4") as string;
                return IconPalette.Tones.FirstOrDefault(t=>Matches(closed,Asset(true,"folder",t))&&Matches(open,Asset(true,"folder-open",t)));
            }
        }
        internal static string SystemTone(){
            return Classic?ClassicTone(Registry.LocalMachine):WindowsIconFile.IsInstalled()?WindowsIconFile.Tone():null;
        }
        internal static readonly string LegacyRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"clicknwindows");
        // A shell customization outlives the executable, including a portable copy.
        static readonly string Profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"clicknwin");
        static string Store(bool system){return system?Platform.MachineStore:Profile;}
        static string Asset(bool system,string id,string tone="blue",string mark=""){
            return AssetPath(system,id,tone,mark,false);
        }
        static string AssetPath(bool system,string id,string tone,string mark,bool previous){
            string root=Path.Combine(Store(system),IconPalette.DirectoryName(tone));
            // Explorer caches an icon by path and index even after the file's contents change.
            if(!system && id!="folder")root=Path.Combine(root,previous?"v3":"v4");
            if(mark!=""){
                if(system||!FolderMarks.Ids.Contains(mark))throw new ArgumentException("mark");
                return Path.Combine(root,previous?"Marks-v1":"Marks-v2",id+"-"+mark+".ico");
            }
            return Path.Combine(root,id+".ico");
        }
        internal static List<FolderTarget> MachineFolders(){
            return new List<FolderTarget>{
                new FolderTarget("windows","Windows",Platform.Win),
                new FolderTarget("x64","Program Files",Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
                new FolderTarget("x86","Program Files (x86)",Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
                new FolderTarget("users",L.T("Пользователи"),Platform.Known("0762D272-C50A-4BB0-A382-697DCD729B80"))};
        }
        internal static List<FolderTarget> PersonalFolders(){
            return new List<FolderTarget>{
                new FolderTarget("desktop",L.T("Рабочий стол"),Platform.Known("B4BFCC3A-DB2C-424C-B029-7FE99A87C641")),
                new FolderTarget("documents",L.T("Документы"),Platform.Known("FDD39AD0-238F-46AF-ADB4-6C85480369C7")),
                new FolderTarget("downloads",L.T("Загрузки"),Platform.Known("374DE290-123F-4565-9164-39C4925E467B")),
                new FolderTarget("pictures",L.T("Изображения"),Platform.Known("33E28130-4E1E-4676-835A-98395C3BC3BB")),
                new FolderTarget("music",L.T("Музыка"),Platform.Known("4BD8D571-6D19-48D3-BE97-422220080E43")),
                new FolderTarget("videos",L.T("Видео"),Platform.Known("18989B1D-99B5-455B-841C-AB7C74E4DDFC"))};
        }
        static string Ini(string dir){return Path.Combine(dir,"desktop.ini");}
        internal static bool Matches(string current,string file){
            if(String.IsNullOrWhiteSpace(current))return false;
            return String.Equals(current.Replace("\"","").Trim(),file+",0",StringComparison.OrdinalIgnoreCase) && File.Exists(file);
        }
        internal static bool Owned(string current,bool machine,string id){
            if(String.IsNullOrEmpty(current))return false;
            if(machine)return IconPalette.Tones.Any(tone=>Matches(current,Asset(true,id,tone)));
            return Identify(current,id)!=null;
        }
        internal static bool Configured(FolderTarget t,bool machine,string tone){
            if(String.IsNullOrEmpty(t.Path)||!Directory.Exists(t.Path))return false;
            string current=Platform.IniGet(Ini(t.Path),"IconResource");
            return (machine ? Matches(current,Asset(true,t.Id,tone)) || tone=="blue" && Matches(current,Path.Combine(LegacyRoot,"BlueIcon",t.Id+".ico")) : PersonalTone(t)==tone) &&
                (File.GetAttributes(t.Path)&(FileAttributes.ReadOnly|FileAttributes.System))!=0;
        }
        internal static string PersonalTone(FolderTarget t){
            string current=Platform.IniGet(Ini(t.Path),"IconResource");
            if(String.IsNullOrEmpty(current)||(File.GetAttributes(t.Path)&(FileAttributes.ReadOnly|FileAttributes.System))==0)return null;
            var icon=Identify(current,t.Id);
            return icon!=null && File.Exists(icon.Path)?icon.Tone:null;
        }
        internal static List<Tuple<string,bool>> Status(string tone="blue"){
            var result=new List<Tuple<string,bool>>();
            bool system=SystemTone()==tone;
            result.Add(Tuple.Create(L.T("Системный набор"),system));
            result.Add(Tuple.Create(L.T("Проводник"),system && ExplorerIcons.Configured(tone)));
            using(var k=Registry.LocalMachine.OpenSubKey(ShellKey)){
                foreach(string id in new[]{"folder","folder-open"}){
                    string slot=id=="folder"?"3":"4";
                    string v=k==null?null:k.GetValue(slot) as string;
                    result.Add(Tuple.Create(id=="folder"?L.T("Обычная папка"):L.T("Открытая папка"), Matches(v,Asset(true,id,tone))||tone=="blue" && Matches(v,Path.Combine(LegacyRoot,"BlueIcon",id+".ico"))));
                }
            }
            foreach(bool machine in new[]{true,false})
                foreach(var t in machine?MachineFolders():PersonalFolders()){
                    if(!String.IsNullOrEmpty(t.Path) && Directory.Exists(t.Path))result.Add(Tuple.Create(t.Name,Configured(t,machine,tone)));
                }
            return result;
        }
        static void ValidateFolder(string dir){
            if(String.IsNullOrWhiteSpace(dir)||!Directory.Exists(dir))throw new DirectoryNotFoundException(L.T("Папка недоступна: ")+dir);
            if(dir.StartsWith(@"\\") || String.Equals(Path.GetPathRoot(dir).TrimEnd('\\'),dir.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("Выберите локальную папку внутри диска."));
            Platform.EnsureNormal(dir);Platform.EnsureNormal(Ini(dir));
        }
        static void InstallAsset(bool machine,string id,string tone,string mark=""){
            string path=Asset(machine,id,tone,mark);
            string symbol=mark==""&&!machine&&FolderMarks.Personal(id)?id:mark;
            byte[] bytes;
            if(machine&&id=="archive"){
                using(var data=new MemoryStream(Platform.Resource("BlueIcon.zip")))
                using(var zip=new ZipArchive(data,ZipArchiveMode.Read))bytes=BlueResources.Entry(zip,"174.ico");
            }else bytes=symbol!=""?FolderMarks.Build(tone,symbol):Platform.Resource(id+".ico");
            if(symbol==""&&id!="blank")bytes=IconPalette.Recolor(bytes,tone);
            Platform.EnsureNormal(path);
            if(!File.Exists(path)||new FileInfo(path).Length!=bytes.Length||!File.ReadAllBytes(path).SequenceEqual(bytes)){
                ValidateIcon(bytes);
                Platform.AtomicWrite(path,bytes);
            }
            if(!ValidIcon(path))throw new InvalidDataException(Path.GetFileName(path));
        }
        internal static XElement Baseline(string path){
            string ini=Ini(path);var e=new XElement("folder",new XAttribute("path",path),new XAttribute("dirFlags",(int)File.GetAttributes(path)));
            if(File.Exists(ini)){e.SetAttributeValue("fileFlags",(int)File.GetAttributes(ini));string v=Platform.IniGet(ini,"IconResource");if(v!=null)e.Add(new XElement("value",v));}
            return e;
        }
        internal static void SetFolder(string dir,string value,XElement restore){
            ValidateFolder(dir);
            string ini=Ini(dir);
            if(!File.Exists(ini) && value!=null) File.WriteAllText(ini,"[.ShellClassInfo]\r\n",Encoding.Unicode);
            if(File.Exists(ini)){
                FileAttributes flags=File.GetAttributes(ini);
                if((flags&FileAttributes.ReadOnly)!=0)File.SetAttributes(ini,flags&~FileAttributes.ReadOnly);
                try { Platform.IniWrite(ini,"IconResource",value); }
                finally{if(File.Exists(ini))File.SetAttributes(ini,restore!=null && restore.Attribute("fileFlags")!=null?
                    (FileAttributes)(int)restore.Attribute("fileFlags"): flags|FileAttributes.System|FileAttributes.Hidden);}
                if(restore!=null && restore.Attribute("fileFlags")==null && File.Exists(ini) &&
                    File.ReadAllText(ini).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).All(l=>l.Trim()==""||l.Trim().Equals("[.ShellClassInfo]",StringComparison.OrdinalIgnoreCase))){
                    File.SetAttributes(ini,FileAttributes.Normal);File.Delete(ini);
                }
            }
            var attr=File.GetAttributes(dir);
            var expected=restore==null?FileAttributes.ReadOnly:((FileAttributes)(int)restore.Attribute("dirFlags")&FileAttributes.ReadOnly);
            var newAttr=(attr&~FileAttributes.ReadOnly)|expected;
            if(attr!=newAttr)File.SetAttributes(dir,newAttr);
            var actual=File.Exists(ini)?Platform.IniGet(ini,"IconResource"):null;
            if(!String.Equals((actual??"").Trim('"'),(value??"").Trim('"'),StringComparison.OrdinalIgnoreCase))throw new IOException(L.T("Windows не подтвердила значок папки ")+dir);
            ShellPreview.Invalidate(dir);Platform.Updated(dir);
        }
        // Import only the old icon setting. The incoming XML never supplies a privileged destination.
        static XElement LegacyEntry(XElement dict,string key){
            if(dict==null)return null;
            var entry=dict.Elements().FirstOrDefault(n=>n.Name.LocalName=="DCT");
            if(entry==null)return null;
            var row=entry.Elements().FirstOrDefault(n=>n.Elements().Any(v=>(string)v.Attribute("N")=="Key" && v.Value==key));
            return row==null?null:row.Elements().FirstOrDefault(v=>(string)v.Attribute("N")=="Value");
        }
        static XElement Legacy(){
            string p=Path.Combine(LegacyRoot,"prior-state.xml");
            if(!File.Exists(p))return null;
            Platform.EnsureNormal(p);
            return XDocument.Load(p).Root.Elements().FirstOrDefault();
        }
        static XElement LegacyFolder(XElement old,FolderTarget t){
            var v=LegacyEntry(LegacyEntry(old,"folders"),t.Id);
            if(v==null)return null;
            var entry=new XElement("folder",new XAttribute("path",t.Path),new XAttribute("dirFlags",(int)LegacyEntry(v,"directoryFlags")));
            if((bool)LegacyEntry(v,"exists")){
                entry.SetAttributeValue("fileFlags",(int)LegacyEntry(v,"fileFlags"));
                byte[] bytes=Convert.FromBase64String((string)LegacyEntry(v,"bytes"));
                using(var mem=new MemoryStream(bytes))
                using(var reader=new StreamReader(mem,Encoding.Default,true)){
                    string line;bool section=false;
                    while((line=reader.ReadLine())!=null){
                        line=line.Trim();if(line.StartsWith("[")){section=line.Equals("[.ShellClassInfo]",StringComparison.OrdinalIgnoreCase);continue;}
                        int eq=line.IndexOf('=');
                        if(section && eq>0 && line.Substring(0,eq).Trim().Equals("IconResource",StringComparison.OrdinalIgnoreCase)){entry.Add(new XElement("value",line.Substring(eq+1).Trim()));break;}
                    }
                }
            }
            return entry;
        }
        static void Save(string path,XElement xml){Platform.AtomicWrite(path,Encoding.UTF8.GetBytes(xml.ToString()));}
        static string ProcessFolders(bool machine,bool undo,List<FolderTarget> targets,bool single,string tone,string mark=""){
            string root=Store(machine);Platform.EnsureNormal(root);Directory.CreateDirectory(root);
            string journal=Path.Combine(root,single?"selected-folders.xml":"folder-theme.xml");
            Platform.EnsureNormal(journal);
            var done=new List<string>();var failed=new List<string>();
            using(var guard=new FileStream(Path.Combine(root,"theme.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                var state=machine?(File.Exists(journal)?XElement.Load(journal):new XElement("theme")):ReadTheme(journal);
                bool classic=machine&&Classic;
                var old=machine&&!classic?Legacy():null;
                if(machine)ProcessSlots(Registry.LocalMachine,state,journal,old,undo,tone,classic);
                foreach(var t in targets){
                    if(!single && (String.IsNullOrEmpty(t.Path)||!Directory.Exists(t.Path)))continue;
                    try{
                        ValidateFolder(t.Path);
                        string current=Platform.IniGet(Ini(t.Path),"IconResource");string asset=Asset(machine,t.Id,tone,mark);
                        bool legacy=machine && Matches(current,Path.Combine(LegacyRoot,"BlueIcon",t.Id+".ico"));
                        bool previous=Owned(current,machine,t.Id)||!machine && !single && Matches(current,Path.Combine(root,"BlueIcon",t.Id+".ico"));
                        var entry=state.Elements("folder").FirstOrDefault(e=>String.Equals((string)e.Attribute("path"),t.Path,StringComparison.OrdinalIgnoreCase));
                        if(undo){
                            if(!machine && !single)KnownFolderIcons.Set(t.Id,asset,true,state,()=>Save(journal,state));
                            if(entry==null && legacy)entry=LegacyFolder(old,t);
                            if(entry==null){if(single)throw new IOException(L.T("Для этой папки нет сохранённого значка."));continue;}
                            if(Matches(current,asset)||legacy||previous||String.Equals(current,asset+",0",StringComparison.OrdinalIgnoreCase)){
                                string saved=(string)entry.Element("value");
                                SetFolder(t.Path,machine?saved:RestoredIcon(saved,t.Id),entry);
                            }
                            if(entry.Parent!=null)entry.Remove();
                            Save(journal,state);
                        }else{
                            InstallAsset(machine,t.Id,tone,mark);
                            if(entry==null || (!Matches(current,asset) && !legacy && !previous)){
                                if(entry!=null)entry.Remove();
                                entry=(legacy?LegacyFolder(old,t):null)??Baseline(t.Path);
                                if(!machine && previous)entry.Elements("value").Remove();
                                state.Add(entry);Save(journal,state);
                            }
                            SetFolder(t.Path,asset+",0",null);
                            if(!machine && !single)KnownFolderIcons.Set(t.Id,asset,false,state,()=>Save(journal,state));
                            if(!machine && !ShellPreview.Verify(t.Path,tone))throw new IOException(L.T("Проводник пока показывает прежний значок."));
                        }
                        done.Add(t.Name);
                    }catch(Exception e){failed.Add(t.Name+" — "+e.Message);}
                }
                if(undo && !state.HasElements && File.Exists(journal))File.Delete(journal);
            }
            Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
            string details=String.Join(", ",done);
            if(failed.Count>0)throw new IOException(L.T("Обработано: ")+(details==""?"0":details)+".\r\n"+String.Join("\r\n",failed));
            return details;
        }
        static XElement SlotBackup(RegistryKey k,string slot,XElement old,bool legacy){
            var row=new XElement("slot",new XAttribute("id",slot));
            var prior=legacy?LegacyEntry(LegacyEntry(old,"slots"),slot):null;
            if(prior!=null){
                if((bool)LegacyEntry(prior,"present")){row.SetAttributeValue("kind",(string)LegacyEntry(prior,"kind"));row.Value=(string)LegacyEntry(prior,"value");}
            }else if(k.GetValueNames().Contains(slot)){
                var kind=k.GetValueKind(slot);
                if(kind!=RegistryValueKind.String && kind!=RegistryValueKind.ExpandString)throw new IOException(L.T("Неизвестный тип настройки значка ")+slot+".");
                row.SetAttributeValue("kind",kind);row.Value=(string)k.GetValue(slot,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            }
            return row;
        }
        static void ProcessSlots(RegistryKey hive,XElement state,string journal,XElement old,bool undo,string tone,bool classic){
            bool empty=false;
            string[] slots=classic?new[]{"3","4"}:new[]{"3","4","179"};
            using(var existing=hive.OpenSubKey(ShellKey)){
                if(undo && existing==null)return;
                if(state.Attribute("hadKey")==null)state.SetAttributeValue("hadKey",old!=null && LegacyEntry(old,"keyExisted")!=null?(bool)LegacyEntry(old,"keyExisted"):existing!=null);
                if(!undo&&existing!=null)foreach(string name in slots){
                    object value=existing.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if(value!=null&&!(value is string))throw new IOException(L.T("Неизвестный тип настройки значка ")+name+".");
                }
            }
            if(classic&&!undo){
                InstallAsset(true,"explorer",tone);
                InstallAsset(true,"archive",tone);
            }
            using(var k=hive.CreateSubKey(ShellKey)){
                foreach(string slot in slots){
                    string id=slot=="3"?"folder":slot=="4"?"folder-open":"blank";string file=Asset(true,id,tone);
                    string current=k.GetValue(slot) as string;bool legacy=!classic&&Matches(current,Path.Combine(LegacyRoot,"BlueIcon",id+".ico"));
                    var saved=state.Elements("slot").FirstOrDefault(r=>(string)r.Attribute("id")==slot);
                    if(undo){
                        if(saved==null && legacy)saved=SlotBackup(k,slot,old,true);
                        if(saved==null)continue;
                        if(legacy||Owned(current,true,id)||String.Equals(current,file+",0",StringComparison.OrdinalIgnoreCase)){
                            if(saved.Attribute("kind")==null)k.DeleteValue(slot,false);
                            else k.SetValue(slot,saved.Value,(RegistryValueKind)Enum.Parse(typeof(RegistryValueKind),(string)saved.Attribute("kind")));
                        }
                        if(saved.Parent!=null)saved.Remove();
                        Save(journal,state);
                    }else{
                        InstallAsset(true,id,tone);
                        if(saved==null||(!legacy && !Owned(current,true,id))){
                            if(saved!=null)saved.Remove();
                            state.Add(SlotBackup(k,slot,old,legacy));Save(journal,state);
                        }
                        k.SetValue(slot,file+",0",slot=="179"?RegistryValueKind.ExpandString:RegistryValueKind.String);
                        if(!Matches(k.GetValue(slot) as string,file))throw new IOException(L.T("Реестр не подтвердил значок ")+slot+".");
                    }
                }
                empty=k.ValueCount==0&&k.SubKeyCount==0;
            }
            if(undo && empty && (bool?)state.Attribute("hadKey")==false)hive.DeleteSubKey(ShellKey,false);
        }
        internal static string Machine(bool undo,string tone="blue"){
            if(Classic){
                if(!Platform.Admin)throw new UnauthorizedAccessException(L.T("Для системной темы нужны права администратора."));
                ProcessFolders(true,undo,new List<FolderTarget>(),false,tone);
                return L.T("Обычные папки")+" · Windows 10";
            }
            var resource=WindowsIconFile.Change(undo,tone);
            return resource+"\r\n"+ProcessFolders(true,undo,MachineFolders(),false,tone);
        }
        internal static string PersonalOnly(bool undo,string tone,string[] ids){
            var selected=PersonalFolders().Where(f=>ids.Contains(f.Id)).ToList();
            if(selected.Count==0||selected.Any(x=>String.IsNullOrEmpty(x.Path)||!Directory.Exists(x.Path)))throw new IOException(L.T("Одна из выбранных папок недоступна."));
            return ProcessFolders(false,undo,selected,false,tone);
        }
        internal static FolderTarget PersonalTarget(string dir){
            return PersonalFolders().FirstOrDefault(t=>t.Path!=null && String.Equals(t.Path.TrimEnd('\\'),dir.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase));
        }
        internal static string Selected(string dir,bool undo,string tone="blue"){return SelectMark(dir,undo,tone,"");}
        internal static string SelectMark(string dir,bool undo,string tone,string mark){
            ValidateFolder(dir);
            var personal=PersonalTarget(dir);
            if(personal!=null)return ProcessFolders(false,undo,new List<FolderTarget>{personal},false,tone,mark);
            return ProcessFolders(false,undo,new List<FolderTarget>{new FolderTarget("folder",Path.GetFileName(dir),dir)},true,tone,mark);
        }
    }
}


using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class ExplorerOptions {
        const string Backup=@"Software\clicknwin\ShortcutOverlay";
        internal static bool IconsOnly(){return Platform.Dword(Platform.Advanced,"IconsOnly",0)!=0;}
        internal static void SetIconsOnly(bool enabled){
            const string policy=@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
            foreach(var root in new[]{Registry.CurrentUser,Registry.LocalMachine}){
                using(var key=root.OpenSubKey(policy)){
                    if(!enabled&&key!=null&&Object.Equals(key.GetValue("DisableThumbnails"),1))
                        throw new IOException(L.T("Эскизы отключены политикой Windows."));
                }
            }
            Platform.SetDword(Platform.Advanced,"IconsOnly",enabled?1:0);
            Platform.Notify("ShellState");
            Shell.StaRefresh();
        }
        static string FileName {get{return Path.Combine(Platform.MachineStore,"ShortcutOverlay","clear-v4.ico");}}
        static string V3File {get{return Path.Combine(Platform.MachineStore,"ShortcutOverlay","clear-v3.ico");}}
        static string V2File {get{return Path.Combine(Platform.MachineStore,"ShortcutOverlay","clear-v2.ico");}}
        static string PreviousFile {get{return Path.Combine(Platform.MachineStore,"ShortcutOverlay","transparent.ico");}}
        static readonly Lazy<byte[]> Required=new Lazy<byte[]>(Transparent);
        static object Raw(RegistryKey key,string name){
            return key==null?null:key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        static bool PointsTo(object value,string icon){
            return String.Equals(value as string,icon+",0",StringComparison.OrdinalIgnoreCase);
        }
        static bool Earlier(object value){
            return PointsTo(value,V3File)||PointsTo(value,V2File)||PointsTo(value,PreviousFile);
        }
        static object Setting(RegistryKey hive){
            using(var key=hive.OpenSubKey(FolderIcons.ShellKey))return Raw(key,"29");
        }
        static bool ValidFile(){
            if(!File.Exists(FileName))return false;
            Platform.EnsureNormal(FileName);
            // Validate every byte without allocating another 2.5 MB image or
            // using a pair of LINQ enumerators for each refresh of the page.
            byte[] expected=Required.Value,buffer=new byte[32768];
            using(var stream=File.OpenRead(FileName)){
                if(stream.Length!=expected.Length)return false;
                int offset=0,read;
                while((read=stream.Read(buffer,0,buffer.Length))>0){
                    if(read>expected.Length-offset)return false;
                    for(int i=0;i<read;i++)if(buffer[i]!=expected[offset+i])return false;
                    offset+=read;
                }
                return offset==expected.Length;
            }
        }
        internal static bool Hidden(){
            object account=Setting(Registry.CurrentUser);
            return PointsTo(Setting(Registry.LocalMachine),FileName)&&(account==null||PointsTo(account,FileName))&&ValidFile();
        }
        internal static bool PreviousMapping(){
            foreach(var root in new[]{Registry.LocalMachine,Registry.CurrentUser}){
                object current=Setting(root);
                if(current==null)continue;
                if(!Earlier(current)&&!PointsTo(current,FileName))return true;
                using(var store=root.OpenSubKey(Backup))if(Raw(store,"Old")!=null)return true;
            }
            return false;
        }
        internal static string ArrowNote(bool hidden){
            if(hidden)return L.T("Выключите, чтобы вернуть стрелки");
            object active=Setting(Registry.CurrentUser)??Setting(Registry.LocalMachine);
            if(Earlier(active)||PointsTo(active,FileName))return L.T("Обновить значок прежней версии");
            return active!=null?L.T("Есть настройка другой программы"):L.T("Без стрелок на рабочем столе и в папках");
        }
        // Include native small, large and extra-large image-list sizes at common
        // 100–500% scales. Explorer scales the overlay independently of its target.
        internal static readonly int[] OverlaySizes={16,18,20,22,24,28,30,32,36,40,44,48,52,56,60,64,
            68,72,76,80,84,88,96,100,104,108,112,120,128,132,136,144,152,156,160,168,180,192,204,216,228,240,256};
        internal static byte[] Transparent(){
            int[] sizes=OverlaySizes;
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){
                w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
                int offset=6+sizes.Length*16;
                foreach(int size in sizes){
                    int bytes=size*size*4,maskLength=((size+31)/32)*4*size;
                    int length=40+bytes+maskLength;
                    w.Write((byte)size);w.Write((byte)size);w.Write((ushort)0);
                    w.Write((ushort)1);w.Write((ushort)32);w.Write(length);w.Write(offset);
                    long entry=stream.Position;stream.Position=offset;
                    w.Write(40);w.Write(size);w.Write(size*2);w.Write((ushort)1);w.Write((ushort)32);
                    w.Write(0);w.Write(bytes);w.Write(new byte[16]);
                    // A tiny marker can disappear when Explorer resamples a cached
                    // overlay to a non-native size. Keep alpha nonzero across the
                    // entire image, even after cropping, with a transparent AND mask.
                    var pixels=new byte[bytes];
                    for(int i=3;i<bytes;i+=4)pixels[i]=1;
                    w.Write(pixels);
                    w.Write(Enumerable.Repeat((byte)255,maskLength).ToArray());
                    offset+=length;stream.Position=entry;
                }
                return stream.ToArray();
            }
        }
        internal static void Change(RegistryKey key,RegistryKey store,string icon,bool hide){
            var original=Raw(key,"29");
            bool mine=PointsTo(original,icon);
            var owned=Raw(store,"Owned") as string;
            bool migrates=Earlier(original)&&owned!=null&&PointsTo(original,owned);
            if(hide){
                if(mine&&Object.Equals(Raw(store,"Owned"),icon))return;
                if(original!=null&&!(original is string))throw new IOException(L.T("Обнаружена нестандартная настройка стрелок. Она оставлена без изменений."));
                if(!migrates&&!mine){
                    if(original!=null)store.SetValue("Old",original,key.GetValueKind("29"));
                    else store.DeleteValue("Old",false);
                }
                store.SetValue("Owned",icon,RegistryValueKind.String);
                key.SetValue("29",icon+",0",RegistryValueKind.String);
                if(!PointsTo(Raw(key,"29"),icon))throw new IOException(L.T("Windows не подтвердила настройку стрелок."));
            }else{
                if(!mine||!Object.Equals(Raw(store,"Owned"),icon))throw new IOException(L.T("Настройка изменилась вне Click’n’Win. Обновите список."));
                var before=Raw(store,"Old");
                if(before==null)key.DeleteValue("29",false);else key.SetValue("29",before,store.GetValueKind("Old"));
                if(!Object.Equals(Raw(key,"29"),before))throw new IOException(L.T("Windows не подтвердила восстановление стрелок."));
                store.DeleteValue("Owned",false);store.DeleteValue("Old",false);
            }
        }
        static void SetOverlay(RegistryKey key,RegistryKey store,bool hide,bool standard){
            if(!hide&&standard){
                if(!PointsTo(Raw(key,"29"),FileName)||!Object.Equals(Raw(store,"Owned"),FileName))
                    throw new IOException(L.T("Настройка стрелок уже изменилась. Обновите список."));
                key.DeleteValue("29",false);
                if(Raw(key,"29")!=null)throw new IOException(L.T("Windows не подтвердила возврат стандартной стрелки."));
                store.DeleteValue("Owned",false);store.DeleteValue("Old",false);
            }else Change(key,store,FileName,hide);
        }
        internal static bool UserOverride(){return Setting(Registry.CurrentUser)!=null;}
        internal static string SaveArrows(bool hide,bool standard=false){
            if(!Platform.Admin)throw new UnauthorizedAccessException(L.T("Нужны права администратора."));
            Platform.EnsureNormal(FileName);
            if(hide){
                if(!ValidFile())Platform.AtomicWrite(FileName,Required.Value);
                if(!ValidFile())throw new IOException(L.T("Не удалось сохранить прозрачный значок."));
                ArrowCheck.Inspect(FileName);
            }
            using(var key=Registry.LocalMachine.CreateSubKey(FolderIcons.ShellKey))
            using(var store=Registry.LocalMachine.CreateSubKey(Backup))SetOverlay(key,store,hide,standard);
            if(PointsTo(Setting(Registry.LocalMachine),FileName)!=hide)throw new IOException(L.T("Не удалось проверить стрелки ярлыков."));
            return L.T("Параметр стрелок записан.");
        }
        internal static void Arrows(bool hide){SetArrows(hide,false);}
        internal static void SetArrows(bool hide,bool standard){
            bool personal=UserOverride();
            // The profile belongs to the interactive user, even if a different account accepts UAC.
            using(var key=personal?Registry.CurrentUser.OpenSubKey(FolderIcons.ShellKey,true):null)
            using(var store=personal?Registry.CurrentUser.CreateSubKey(Backup):null){
                object previous=Raw(key,"29");
                if(personal&&!(previous is string))throw new IOException(L.T("Не удалось прочитать личную настройку стрелок. Она оставлена без изменений."));
                if(personal&&!hide&&(!PointsTo(previous,FileName)||!Object.Equals(Raw(store,"Owned"),FileName)))
                    throw new IOException(L.T("Личная настройка стрелок уже изменилась. Обновите список."));
                Worker.Elevated(hide?"arrows-hide":standard?"arrows-standard":"arrows-reset");
                if(personal){
                    if(!Object.Equals(Raw(key,"29"),previous))throw new IOException(L.T("Личная настройка изменилась во время применения. Обновите список."));
                    SetOverlay(key,store,hide,standard);
                }
            }
            Platform.Notify("ShellState");Shell.StaRefresh();
        }
    }
    internal partial class Shell {
        internal static void StaRefresh(){
            try{Sta(()=>ExplorerRefresh.RefreshOpenWindows()).Wait(2400);}catch(AggregateException){}
        }
    }
}

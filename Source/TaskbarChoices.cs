using System;
using System.IO;
using Microsoft.Win32;

namespace Clicknwin {
    // Persistent Explorer preferences. No injected code, login item or running helper.
    internal static class TaskbarChoices {
        const string Backup=@"Software\clicknwin\TaskbarOptions";
        static string Name(WindowsProfile os,bool small){
            return !small?"TaskbarGlomLevel":os.IsWindows10?"TaskbarSmallIcons":"IconSizePreference";
        }
        static int On(WindowsProfile os,bool small){return !small?2:os.IsWindows10?1:0;}
        static void ValidateVersion(WindowsProfile os,bool small){
            if(!os.Supports(small?"taskbar-small":"taskbar-separate"))
                throw new IOException(L.T("Недоступно в этой версии Windows"));
        }
        static void Validate(bool small){
            ValidateVersion(Platform.Windows,small);
            if(!small){
                const string policy=@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
                foreach(var hive in new[]{Registry.LocalMachine,Registry.CurrentUser})
                    using(var key=hive.OpenSubKey(policy)){
                        if(key!=null&&key.GetValue("NoTaskGrouping")!=null)throw new IOException(L.T("Группировкой управляет политика Windows."));
                    }
            }
        }
        static int Max(string name){return name=="TaskbarSmallIcons"?1:2;}
        static int Value(RegistryKey key,string name){
            object v=key==null?null:key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(v==null)return -1;
            if(!(v is int)||(int)v<0||(int)v>Max(name))throw new IOException(L.T("Нестандартное значение ")+name+L.T(". Параметр оставлен без изменений."));
            return (int)v;
        }
        internal static bool Enabled(bool small){
            Validate(small);
            using(var key=Registry.CurrentUser.OpenSubKey(Platform.Advanced))return Value(key,Name(Platform.Windows,small))==On(Platform.Windows,small);
        }
        internal static void Change(WindowsProfile os,RegistryKey key,RegistryKey store,bool small,bool enabled){
            ValidateVersion(os,small);
            string name=Name(os,small);
            int before=Value(key,name),on=On(os,small);
            if((before==on)==enabled)return;
            int desired=on;
            if(enabled)store.SetValue(name,before,RegistryValueKind.DWord);
            else{
                object restored=store.GetValue(name,-1);
                if(!(restored is int)||(int)restored< -1||(int)restored>Max(name)||(int)restored==on)
                    throw new IOException(L.T("Не удалось определить прежний вид кнопок. Откройте настройки панели в Windows."));
                desired=(int)restored;
            }
            if(desired==-1)key.DeleteValue(name,false);
            else key.SetValue(name,desired,RegistryValueKind.DWord);
            if(Value(key,name)!=desired)throw new IOException(L.T("Windows не подтвердила настройку панели задач."));
            if(!enabled)store.DeleteValue(name,false);
        }
        internal static void Apply(bool small,bool enabled){
            Validate(small);
            using(var key=Registry.CurrentUser.CreateSubKey(Platform.Advanced))
            using(var store=Registry.CurrentUser.CreateSubKey(Backup))Change(Platform.Windows,key,store,small,enabled);
            Platform.Notify("TraySettings");
        }
    }
}

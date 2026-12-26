using System;
using System.IO;
using Microsoft.Win32;

namespace Clicknwin {
    // Persistent Explorer preferences. No injected code, login item or running helper.
    internal static class TaskbarChoices {
        const string Backup=@"Software\clicknwin\TaskbarOptions";
        static string Name(bool small){return small?"IconSizePreference":"TaskbarGlomLevel";}
        static int On(bool small){return small?0:2;}
        static void Validate(bool small){
            int build=Platform.Build;
            int revision=Convert.ToInt32(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","UBR",0));
            if(small?(build<26100||build==26100&&revision<4484):(build<22621||build==22621&&revision<2361))
                throw new IOException(small?L.T("Требуется Windows 11 с обновлением 26100.4484 или новее."):L.T("Требуется Windows 11 с обновлением 22621.2361 или новее."));
            if(!small){
                const string policy=@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
                foreach(var hive in new[]{Registry.LocalMachine,Registry.CurrentUser})
                    using(var key=hive.OpenSubKey(policy)){
                        if(key!=null&&key.GetValue("NoTaskGrouping")!=null)throw new IOException(L.T("Группировкой управляет политика Windows."));
                    }
            }
        }
        static int Value(RegistryKey key,string name){
            object v=key==null?null:key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(v==null)return -1;
            if(!(v is int)||(int)v<0||(int)v>2)throw new IOException(L.T("Нестандартное значение ")+name+L.T(". Параметр оставлен без изменений."));
            return (int)v;
        }
        internal static bool Enabled(bool small){
            Validate(small);
            using(var key=Registry.CurrentUser.OpenSubKey(Platform.Advanced))return Value(key,Name(small))==On(small);
        }
        internal static void Change(RegistryKey key,RegistryKey store,bool small,bool enabled){
            string name=Name(small);
            int before=Value(key,name),on=On(small);
            if((before==on)==enabled)return;
            int desired=on;
            if(enabled)store.SetValue(name,before,RegistryValueKind.DWord);
            else{
                object restored=store.GetValue(name,-1);
                if(!(restored is int)||(int)restored< -1||(int)restored>2||(int)restored==on)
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
            using(var store=Registry.CurrentUser.CreateSubKey(Backup))Change(key,store,small,enabled);
            Platform.Notify("TraySettings");
        }
    }
}

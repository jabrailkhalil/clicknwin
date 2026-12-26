using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Clicknwin {
    // Fixed WinClean menu entries. Keep the previous value, including its type,
    // and never delete a CLSID, policy branch or another program's custom data.
    internal static class WinCleanSettings {
        const string Pin="System.IsPinnedToNameSpaceTree";
        const string International=@"Control Panel\International";
        const string Start=@"Software\Microsoft\Windows\CurrentVersion\Start";
        const string Sticky=@"Control Panel\Accessibility\StickyKeys";
        const string Lang=@"Software\Microsoft\CTF\LangBar";
        const string SettingsId="86087352AA5143429F7B2776584659D4";
        const string Saved=@"Software\clicknwin\Previous\";
        internal static RegistryKey User=Registry.CurrentUser,Machine=Registry.LocalMachine;
        sealed class Value {
            public readonly string Key,Name;
            public readonly object Enabled,Disabled;
            public Value(string key,string name,object enabled,object disabled=null){
                Key=key;Name=name;Enabled=enabled;Disabled=disabled;
            }
        }
        static Value[] Navigation(string guid){
            return new[]{new Value(@"Software\Classes\CLSID\"+guid,Pin,0),new Value(@"Software\Classes\Wow6432Node\CLSID\"+guid,Pin,0)};
        }
        static Value[] FastFolder(){
            var list=new List<Value>{new Value(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell","FolderType","NotSpecified")};
            foreach(var kind in new[]{"Audio","Image","Video"})foreach(var verb in new[]{"Play","Enqueue"})
                list.Add(new Value(@"Software\Classes\SystemFileAssociations\Directory."+kind+@"\shell\"+verb,"LegacyDisable",""));
            return list.ToArray();
        }
        static int SplitThreshold(){
            var info=new Microsoft.VisualBasic.Devices.ComputerInfo();
            return (int)Math.Min(Int32.MaxValue,info.TotalPhysicalMemory/1024UL+1024000UL);
        }
        const string Errors=@"Software\Microsoft\Windows\Windows Error Reporting";
        static readonly Dictionary<string,Value[]> Tweaks=new Dictionary<string,Value[]>{
            {"taskbar-left",new[]{new Value(Platform.Advanced,"TaskbarAl",0,1)}},
            {"hide-onedrive",new[]{new Value(@"Software\Classes\CLSID\{018D5C66-4533-4307-9B53-224DE2ED1FE6}",Pin,0,1)}},
            {"web-search",new[]{new Value(@"Software\Policies\Microsoft\Windows\Explorer","DisableSearchBoxSuggestions",1)}},
            {"copilot-legacy",new[]{new Value(@"Software\Policies\Microsoft\Windows\WindowsCopilot","TurnOffWindowsCopilot",1)}},
            {"recall-off",new[]{new Value(@"Software\Policies\Microsoft\Windows\WindowsAI","DisableAIDataAnalysis",1)}},
            {"ad-id",new[]{new Value(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo","Enabled",0,1)}},
            {"diagnostics-basic",new[]{new Value(@"Software\Policies\Microsoft\Windows\DataCollection","AllowTelemetry",1)}},
            {"finish-setup",new[]{new Value(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement","ScoobeSystemSettingEnabled",0,1)}},
            {"audio-ducking",new[]{new Value(@"Software\Microsoft\Multimedia\Audio","UserDuckingPreference",3,1)}},
            {"quality",new[]{new Value(@"Control Panel\Desktop","JPEGImportQuality",100,85)}},
            {"reports-limit",new[]{new Value(Errors,"MaxArchiveCount",25),new Value(Errors,"MaxQueueCount",25)}},
            {"cache-size",new[]{new Value(Platform.Explorer,"Max Cached Icons","4096")}},
            {"service-split",new[]{new Value(@"SYSTEM\CurrentControlSet\Control","SvcHostSplitThresholdInKB",SplitThreshold())}},
            {"hide-home",Navigation("{f874310e-b6b7-47dc-bc84-b9e6b38f5903}")},
            {"hide-gallery",Navigation("{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}")},
            {"hide-network",new[]{new Value(@"Software\Classes\CLSID\{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}",Pin,0)}},
            {"classic-bar",new[]{new Value(@"Software\Classes\CLSID\{6480100b-5a83-4d1e-9f69-8ae5a88e9a33}\InprocServer32","","")}},
            {"classic-menu",new[]{new Value(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32","","")}},
            {"day",new[]{new Value(International,"sShortDate","ddd, dd.MM.yy","dd.MM.yyyy")}},
            {"hide-search",new[]{new Value(@"Software\Microsoft\Windows\CurrentVersion\Search","SearchboxTaskbarMode",0,1)}},
            {"hide-lang",new[]{new Value(Lang,"ShowStatus",3,0)}},
            {"hide-recommended",new[]{new Value(@"Software\Policies\Microsoft\Windows\Explorer","HideRecommendedSection",1)}},
            {"recent-folders",new[]{
                new Value(Platform.Explorer,"ShowRecent",0),
                new Value(Platform.Explorer,"ShowFrequent",0),
                new Value(Platform.Explorer,"ShowCloudFilesInQuickAccess",0),
                new Value(Platform.Explorer,"ShowRecommendations",0)}},
            {"start-suggestions",new[]{
                new Value(Platform.Advanced,"Start_IrisRecommendations",0,1),
                new Value(Platform.Advanced,"Start_AccountNotifications",0,1)}},
            {"hide-lock",new[]{new Value(@"Software\Policies\Microsoft\Windows\Personalization","NoLockScreen",1),
                new Value(@"Software\Policies\Microsoft\Windows\Personalization","NoLockScreenCamera",1)}},
            {"hide-widgets",new[]{new Value(@"Software\Policies\Microsoft\Dsh","AllowNewsAndInterests",0)}},
            {"fast-folder",FastFolder()},
            {"resume-off",new[]{
                new Value(@"Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration","IsResumeAllowed",0,1),
                new Value(@"Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration","IsOneDriveResumeAllowed",0,1)}},
            {"drivers-manual",new[]{
                new Value(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Metadata","PreventDeviceMetadataFromNetwork",1),
                new Value(@"SOFTWARE\Policies\Microsoft\Windows\Device Metadata","PreventDeviceMetadataFromNetwork",1),
                new Value(@"SOFTWARE\Policies\Microsoft\Windows\DriverSearching","SearchOrderConfig",0),
                new Value(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate","ExcludeWUDriversInQualityUpdate",1)}},
            {"auto-end",new[]{new Value(@"Control Panel\Desktop","AutoEndTasks","1")}},
            {"hide-tips",new[]{
                new Value(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-338389Enabled",0,1),
                new Value(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-310093Enabled",0,1),
                new Value(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","ContentDeliveryAllowed",0,1),
                new Value(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SystemPaneSuggestionsEnabled",0,1)}}
        };
        internal static bool Admin(string id){return id=="diagnostics-basic"||id=="cache-size" || id=="reports-limit" || id=="service-split" || id=="hide-lock" || id=="hide-widgets" || id=="drivers-manual";}
        static object Get(RegistryKey root,string path,string name){
            using(var key=root.OpenSubKey(path))return key==null?null:key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        static bool Active(RegistryKey root,Value v){
            using(var key=root.OpenSubKey(v.Key)){
                if(key==null)return false;
                var existing=key.GetValue(v.Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                if(v.Name=="" && existing==null)return key.ValueCount==0 && key.SubKeyCount==0;
                return Object.Equals(existing,v.Enabled);
            }
        }
        static int HotkeyFlags(){
            int n;if(!Int32.TryParse(Convert.ToString(Get(User,Sticky,"Flags")??"510"),out n))throw new IOException(L.T("Windows вернула неизвестный формат StickyKeys."));
            return n;
        }
        static List<string> Places(){
            var raw=Get(User,Start,"VisiblePlaces")??new byte[0];
            var bytes=raw as byte[];
            if(bytes==null || (bytes.Length%16!=0 && bytes.Any(b=>b!=0)))throw new IOException(L.T("У этой версии Windows другой формат списка папок «Пуска»."));
            var ids=new List<string>();
            for(int i=0;i+16<=bytes.Length;i+=16)ids.Add(BitConverter.ToString(bytes,i,16).Replace("-",""));
            return ids;
        }
        internal static bool Read(string id){
            if(id=="diagnostics-basic"&&Object.Equals(Get(Machine,@"Software\Policies\Microsoft\Windows\DataCollection","AllowTelemetry"),0))
                throw new IOException(L.S("Уже задан более строгий уровень диагностики.","A stricter diagnostic level is already configured.","已设置更严格的诊断策略。"));
            if(id=="settings-icon")return Places().Contains(SettingsId);
            if(id=="sticky-hotkey")return (HotkeyFlags()&4)==0;
            return Tweaks[id].All(v=>Active(Admin(id)?Machine:User,v));
        }
        static void SetOne(RegistryKey root,string id,int index,Value param,bool on){
            string save=Saved+id+"."+index;
            object current=Get(root,param.Key,param.Name);
            if(param.Name=="" && current!=null && !Object.Equals(current,""))
                throw new IOException(L.T("В этом разделе зарегистрировано другое расширение. Изменения отменены."));
            if(current!=null && !(current is int) && !(current is string))throw new IOException(L.T("Неизвестный тип настройки ")+param.Name+".");
            object next=on?param.Enabled:param.Disabled;
            RegistryValueKind kind=next is int?RegistryValueKind.DWord:RegistryValueKind.String;
            using(var key=root.OpenSubKey(param.Key)){
                bool active=Active(root,param);
                if(on){
                    if(active && Get(root,save,"Kind")!=null)return;
                    using(var prev=root.CreateSubKey(save)){
                        prev.SetValue("Kind",current==null?-1:(int)key.GetValueKind(param.Name));
                        prev.SetValue("Exists",key==null?0:1);
                        if(current!=null)prev.SetValue("Value",current,key.GetValueKind(param.Name));
                    }
                    if(active)return;
                }else{
                    var stored=Get(root,save,"Kind");
                    if(stored!=null){
                        if(!active){root.DeleteSubKey(save,false);return;}
                        kind=(RegistryValueKind)(int)stored;
                        next=(int)kind==-1?null:Get(root,save,"Value");
                        if(param.Name=="" && next!=null && !Object.Equals(next,""))throw new IOException(L.T("Неверное сохранённое значение оболочки."));
                    }else if(!active)return;
                }
            }
            if(next!=null){
                using(var key=root.CreateSubKey(param.Key))key.SetValue(param.Name,next,kind);
            }else{
                bool empty=false;
                using(var key=root.OpenSubKey(param.Key,true)){
                    if(key!=null){key.DeleteValue(param.Name,false);empty=key.ValueCount==0 && key.SubKeyCount==0;}
                }
                if(empty && (param.Name=="" || Object.Equals(Get(root,save,"Exists"),0)))root.DeleteSubKey(param.Key,false);
            }
            if(!Object.Equals(Get(root,param.Key,param.Name),next))throw new IOException(L.T("Не удалось записать ")+param.Name+".");
            if(!on)root.DeleteSubKey(save,false);
        }
        internal static void Write(string id,bool on){
            if(Admin(id) && Machine==Registry.LocalMachine && !Platform.Admin){
                Worker.Elevated((on?"enable-":"disable-")+id);return;
            }
            if(Read(id)==on)return;
            if(id=="settings-icon"){
                var places=Places();if(on)places.Add(SettingsId);else places.RemoveAll(p=>p==SettingsId);
                string text=String.Concat(places);
                var bytes=Enumerable.Range(0,text.Length/2).Select(i=>Convert.ToByte(text.Substring(i*2,2),16)).ToArray();
                using(var k=User.CreateSubKey(Start))k.SetValue("VisiblePlaces",bytes,RegistryValueKind.Binary);
            }else if(id=="sticky-hotkey"){
                int flags=HotkeyFlags();
                using(var k=User.CreateSubKey(Sticky))k.SetValue("Flags",(on?flags&~4:flags|4).ToString(),RegistryValueKind.String);
            }else{
                var root=Admin(id)?Machine:User;
                var steps=Tweaks[id];int i=0;
                try{
                    for(;i<steps.Length;i++)SetOne(root,id,i,steps[i],on);
                    if(id=="hide-lang" && User==Registry.CurrentUser){
                        Platform.Command(@"WindowsPowerShell\v1.0\powershell.exe","-NoProfile -NonInteractive -Command \"Set-WinLanguageBarOption "+
                            (on?"-UseLegacyLanguageBar ":"")+"-ErrorAction Stop\"").Checked();
                    }
                }catch{
                    if(on)for(int j=i-1;j>=0;j--)SetOne(root,id,j,steps[j],false);
                    throw;
                }
            }
            if(User==Registry.CurrentUser)Platform.Notify(id=="quality"?@"Control Panel\Desktop":id=="audio-ducking"?@"Software\Microsoft\Multimedia\Audio":id=="day"?"intl":id=="sticky-hotkey"?"Accessibility":"TraySettings");
            if(Read(id)!=on)throw new IOException(L.T("Windows не подтвердила настройку."));
        }
    }
}

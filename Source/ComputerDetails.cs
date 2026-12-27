using System;
using System.IO;
using System.Management;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class ComputerDetails {
        [StructLayout(LayoutKind.Sequential)]struct MemoryInfo{
            public uint Length,Usage; public ulong Physical,Available,Page,FreePage,Virtual,FreeVirtual,Extended;
        }
        [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemoryInfo info);
        [DllImport("kernel32.dll")]static extern ulong GetTickCount64();
        internal string SystemName,Build,Up,Memory,MemoryTotal;
        internal readonly List<KeyValuePair<string,string>> Rows=new List<KeyValuePair<string,string>>();
        void Add(string name,string value){if(!String.IsNullOrWhiteSpace(value))Rows.Add(new KeyValuePair<string,string>(name,value.Trim()));}
        static string Read(ManagementBaseObject o,string id){return Convert.ToString(o[id]).Trim();}
        static void Query(string what,Action<ManagementBaseObject> handle){
            try{
                using(var q=new ManagementObjectSearcher("SELECT "+what)){
                    q.Options.Timeout=TimeSpan.FromSeconds(4);
                    using(var result=q.Get())foreach(ManagementBaseObject item in result)using(item)handle(item);
                }
            }catch(ManagementException){}catch(COMException){}catch(UnauthorizedAccessException){}catch(TimeoutException){}
        }
        [DllImport("kernel32.dll")]static extern bool GetFirmwareType(out int kind);
        static string Join(params string[] values){return String.Join(" · ",values.Where(x=>!String.IsNullOrWhiteSpace(x)&&x!="0").Distinct());}
        void Hardware(){
            Query("Manufacturer,Model,TotalPhysicalMemory FROM Win32_ComputerSystem",o=>{
                Add(L.S("Модель ПК","PC model","电脑型号"),Join(Read(o,"Manufacturer"),Read(o,"Model")));
            });
            int firmware;
            if(GetFirmwareType(out firmware)&&firmware>0)Add(L.S("Загрузка","Firmware","固件"),firmware==2?"UEFI":"BIOS");
            try{
                object state=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State","UEFISecureBootEnabled",null);
                if(state is int)Add("Secure Boot",(int)state==1?L.S("Включено","On","已启用"):L.S("Выключено","Off","已关闭"));
            }catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            Add(L.S("Версия Windows","Windows version","Windows 版本"),Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","DisplayVersion","")));
            Query("LastBootUpTime,InstallDate FROM Win32_OperatingSystem",o=>{
                foreach(bool boot in new[]{true,false}){
                    var stamp=Read(o,boot?"LastBootUpTime":"InstallDate");
                    if(stamp.Length>=14)try{
                        Add(boot?L.S("Последний запуск","Last boot","上次启动"):L.S("Установка ОС","OS installed","系统安装时间"),ManagementDateTimeConverter.ToDateTime(stamp).ToString(boot?"g":"d"));
                    }catch(ArgumentException){}
                }
            });
            Query("Name,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate FROM Win32_VideoController",o=>{
                string w=Read(o,"CurrentHorizontalResolution"),h=Read(o,"CurrentVerticalResolution"),hz=Read(o,"CurrentRefreshRate");
                if(w!=""&&h!="")Add(L.S("Экран","Display","显示器"),Join(w+" × "+h,hz!=""&&hz!="0"&&hz!="1"?hz+L.S(" Гц"," Hz"," Hz"):"",Read(o,"Name")));
            });
            Query("Name,Speed FROM Win32_NetworkAdapter WHERE NetConnectionStatus=2 AND PhysicalAdapter=True",o=>{
                long speed;bool valid=Int64.TryParse(Read(o,"Speed"),out speed)&&speed>0&&speed<1000000000000;
                Add(L.S("Сеть","Network","网络"),Join(Read(o,"Name"),valid?(speed/1000000.0).ToString("0.#")+L.S(" Мбит/с"," Mbps"," Mbps"):""));
            });
            Query("Name,EstimatedChargeRemaining FROM Win32_Battery",o=>{
                int charge;if(Int32.TryParse(Read(o,"EstimatedChargeRemaining"),out charge)&&charge>=0&&charge<=100)
                    Add(L.S("Аккумулятор","Battery","电池"),Join(Read(o,"Name"),charge+" %"));
            });
            // Show one physical audio controller, preferring the onboard codec over HDMI and streaming endpoints.
            string audio=null;int best=0;
            Query("Name,PNPDeviceID,Status FROM Win32_SoundDevice WHERE Status='OK'",o=>{
                string name=Read(o,"Name"),bus=Read(o,"PNPDeviceID").Split('\\')[0].ToUpperInvariant();
                if(name.Length==0||bus=="ROOT"||bus=="SWD"||bus=="BTHENUM")return;
                int score=bus=="HDAUDIO"||bus=="INTELAUDIO"?4:bus=="USB"?3:bus=="PCI"?2:1;
                if(System.Text.RegularExpressions.Regex.IsMatch(name,"HDMI|Display Audio|NVIDIA|AMD High Definition",System.Text.RegularExpressions.RegexOptions.IgnoreCase))score=1;
                if(score>best){audio=name;best=score;}
            });
            Add(L.S("Звуковая карта","Audio controller","声卡"),audio);
            Query("AllocatedBaseSize,CurrentUsage FROM Win32_PageFileUsage",o=>{
                long max,used;if(Int64.TryParse(Read(o,"AllocatedBaseSize"),out max)&&Int64.TryParse(Read(o,"CurrentUsage"),out used))
                    Add(L.S("Файл подкачки","Page file","分页文件"),Platform.Size(used*1048576)+L.S(" из "," of "," / ")+Platform.Size(max*1048576));
            });
        }
        internal static long AvailableBytes(){
            var mem=new MemoryInfo{Length=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
            if(!GlobalMemoryStatusEx(ref mem))throw new IOException(L.T("Системный счётчик памяти недоступен."));
            return (long)mem.Available;
        }
        internal static ComputerDetails Collect(){
            var info=new ComputerDetails();
            info.SystemName=Platform.WindowsName.Trim();
            info.Build=L.T("Сборка ")+Platform.Build+"."+Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","UBR",0)+"  ·  x64";
            var span=TimeSpan.FromMilliseconds(GetTickCount64());
            info.Up=(span.Days>0?span.Days+L.T(" дн. "):"")+span.Hours+L.T(" ч ")+span.Minutes+L.T(" мин");
            var mem=new MemoryInfo{Length=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
            if(GlobalMemoryStatusEx(ref mem)){
                info.MemoryTotal=Platform.Size((long)mem.Physical);
                info.Memory=Platform.Size((long)mem.Available);
            }else info.Memory=info.MemoryTotal=L.T("Нет данных");
            Query("Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor",o=>{
                info.Add(L.T("Процессор"),Read(o,"Name")+L.T("\r\nЯдра — ")+Read(o,"NumberOfCores")+L.T("   ·   Потоки — ")+Read(o,"NumberOfLogicalProcessors"));
            });
            if(info.Rows.Count==0)info.Add(L.T("Процессор"),Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","")));
            Query("Name,DriverVersion FROM Win32_VideoController",o=>info.Add(L.T("Графика"),Read(o,"Name")+L.T("\r\nДрайвер ")+Read(o,"DriverVersion")));
            var modules=new List<string>();long fitted=0;
            Query("Capacity,ConfiguredClockSpeed,Speed FROM Win32_PhysicalMemory",o=>{
                long capacity;string speed=Read(o,"ConfiguredClockSpeed");
                if(speed==""||speed=="0")speed=Read(o,"Speed");
                if(Int64.TryParse(Read(o,"Capacity"),out capacity)){fitted+=capacity;modules.Add(Platform.Size(capacity)+(speed==""||speed=="0"?"":" · "+speed+L.T(" МТ/с")));}
            });
            if(fitted>0)info.MemoryTotal=Platform.Size(fitted);
            if(modules.Count>0)info.Add(L.T("Память"),String.Join("   +   ",modules.GroupBy(m=>m).Select(g=>(g.Count()>1?g.Count()+" × ":"")+g.Key)));
            Query("Manufacturer,Product FROM Win32_BaseBoard",o=>info.Add(L.T("Плата"),Read(o,"Manufacturer")+" "+Read(o,"Product")));
            Query("SMBIOSBIOSVersion,Manufacturer FROM Win32_BIOS",o=>info.Add("BIOS",Read(o,"Manufacturer")+" · "+Read(o,"SMBIOSBIOSVersion")));
            Query("Model,Size FROM Win32_DiskDrive WHERE MediaType='Fixed hard disk media'",o=>{
                long size;if(Int64.TryParse(Read(o,"Size"),out size))info.Add(L.T("Накопитель"),Read(o,"Model")+" · "+Platform.Size(size));
            });
            foreach(var d in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){
                try{if(d.IsReady)info.Add(L.T("Том ")+d.Name.TrimEnd('\\'),d.DriveFormat+L.T("   ·   Доступно ")+Platform.Size(d.AvailableFreeSpace)+L.T(" из ")+Platform.Size(d.TotalSize));}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            info.Hardware();
            return info;
        }
        internal string Report(){
            return SystemName+"\r\n"+Build+L.T("\r\nВремя работы — ")+Up+L.T("\r\nОЗУ — ")+MemoryTotal+L.T(", доступно ")+Memory+"\r\n"+
                String.Join("\r\n",Rows.Select(p=>p.Key+" — "+p.Value));
        }
    }
}

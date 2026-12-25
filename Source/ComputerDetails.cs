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
        internal static long AvailableBytes(){
            var mem=new MemoryInfo{Length=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
            if(!GlobalMemoryStatusEx(ref mem))throw new IOException("Системный счётчик памяти недоступен.");
            return (long)mem.Available;
        }
        internal static ComputerDetails Collect(){
            var info=new ComputerDetails();
            info.SystemName=Platform.WindowsName.Trim();
            info.Build="Сборка "+Platform.Build+"."+Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","UBR",0)+"  ·  x64";
            var span=TimeSpan.FromMilliseconds(GetTickCount64());
            info.Up=(span.Days>0?span.Days+" дн. ":"")+span.Hours+" ч "+span.Minutes+" мин";
            var mem=new MemoryInfo{Length=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
            if(GlobalMemoryStatusEx(ref mem)){
                info.MemoryTotal=Platform.Size((long)mem.Physical);
                info.Memory=Platform.Size((long)mem.Available);
            }else info.Memory=info.MemoryTotal="Нет данных";
            Query("Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor",o=>{
                info.Add("Процессор",Read(o,"Name")+"\r\nЯдра — "+Read(o,"NumberOfCores")+"   ·   Потоки — "+Read(o,"NumberOfLogicalProcessors"));
            });
            if(info.Rows.Count==0)info.Add("Процессор",Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","")));
            Query("Name,DriverVersion FROM Win32_VideoController",o=>info.Add("Графика",Read(o,"Name")+"\r\nДрайвер "+Read(o,"DriverVersion")));
            var modules=new List<string>();
            Query("Capacity,ConfiguredClockSpeed,Speed FROM Win32_PhysicalMemory",o=>{
                long capacity;string speed=Read(o,"ConfiguredClockSpeed");
                if(speed==""||speed=="0")speed=Read(o,"Speed");
                if(Int64.TryParse(Read(o,"Capacity"),out capacity))modules.Add(Platform.Size(capacity)+(speed==""||speed=="0"?"":" · "+speed+" МТ/с"));
            });
            if(modules.Count>0)info.Add("Память",String.Join("   +   ",modules.GroupBy(m=>m).Select(g=>(g.Count()>1?g.Count()+" × ":"")+g.Key)));
            Query("Manufacturer,Product FROM Win32_BaseBoard",o=>info.Add("Плата",Read(o,"Manufacturer")+" "+Read(o,"Product")));
            Query("SMBIOSBIOSVersion,Manufacturer FROM Win32_BIOS",o=>info.Add("BIOS",Read(o,"Manufacturer")+" · "+Read(o,"SMBIOSBIOSVersion")));
            Query("Model,Size FROM Win32_DiskDrive WHERE MediaType='Fixed hard disk media'",o=>{
                long size;if(Int64.TryParse(Read(o,"Size"),out size))info.Add("Накопитель",Read(o,"Model")+" · "+Platform.Size(size));
            });
            foreach(var d in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){
                try{if(d.IsReady)info.Add("Том "+d.Name.TrimEnd('\\'),d.DriveFormat+"   ·   Доступно "+Platform.Size(d.AvailableFreeSpace)+" из "+Platform.Size(d.TotalSize));}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return info;
        }
        internal string Report(){
            return SystemName+"\r\n"+Build+"\r\nВремя работы — "+Up+"\r\nОЗУ — "+MemoryTotal+", доступно "+Memory+"\r\n"+
                String.Join("\r\n",Rows.Select(p=>p.Key+" — "+p.Value));
        }
    }
}

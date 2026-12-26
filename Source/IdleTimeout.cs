using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Clicknwin {
    // Change AC only. An existing timeout is saved per power scheme, in seconds.
    internal static class IdleTimeout {
        [DllImport("powrprof.dll")]static extern uint PowerReadACValueIndex(IntPtr root,ref Guid plan,ref Guid sub,ref Guid setting,out uint value);
        [DllImport("powrprof.dll")]static extern uint PowerWriteACValueIndex(IntPtr root,ref Guid plan,ref Guid sub,ref Guid setting,uint value);
        static void Check(uint error){if(error!=0)throw new Win32Exception((int)error);}
        static PowerPlan Active(){return PowerPlan.All().Single(p=>p.Active);}
        static Guid Group(bool disk){return new Guid(disk?"0012ee47-9041-4b5d-9b77-535fba8b1442":"7516b95f-f776-4464-8c53-06167f40cc99");}
        static Guid Key(bool disk){return new Guid(disk?"6738e2c4-e8a5-4a42-b16a-e040e769756e":"3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");}
        static uint Get(Guid plan,bool disk){
            uint n;Guid sub=Group(disk),setting=Key(disk);
            Check(PowerReadACValueIndex(IntPtr.Zero,ref plan,ref sub,ref setting,out n));return n;
        }
        internal static bool Disabled(bool disk){return Get(Active().Id,disk)==0;}
        internal static void Change(bool disk,bool on){
            var plan=Active();Guid sub=Group(disk),setting=Key(disk);
            Update(plan.Id,disk,on,()=>Get(plan.Id,disk),n=>{
                if(Active().Id!=plan.Id)throw new IOException(L.S("Схема питания изменилась. Нажмите F5.","Power plan changed. Press F5.","电源计划已更改，请按 F5。"));
                Check(PowerWriteACValueIndex(IntPtr.Zero,ref plan.Id,ref sub,ref setting,n));
                if(Active().Id==plan.Id)plan.Activate();
            });
        }
        internal static void Update(Guid id,bool disk,bool on,Func<uint> read,Action<uint> write){
            uint old=read();
            if(on==(old==0))return;
            string name=id.ToString("N")+(disk?"-disk":"-screen");
            using(var prev=WinCleanSettings.User.CreateSubKey(@"Software\clicknwin\Previous\AC")){
                uint value=0;
                if(on)prev.SetValue(name,(long)old,RegistryValueKind.QWord);
                else{
                    var saved=prev.GetValue(name);
                    if(saved!=null&&(!(saved is long)||(long)saved<=0||(long)saved>UInt32.MaxValue))throw new InvalidDataException(name);
                    value=saved==null?(disk?1200u:600u):(uint)(long)saved;
                }
                try{
                    write(value);
                    if(read()!=value)throw new IOException(L.T("Windows не подтвердила настройку."));
                }catch{
                    if(read()==value)write(old);
                    throw;
                }
                if(!on)prev.DeleteValue(name,false);
            }
        }
    }
}
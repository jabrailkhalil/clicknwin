using System;
using System.IO;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal sealed class AppMemory {
        internal string Name;
        internal int Id;
        internal long Start,Size;
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("psapi.dll",SetLastError=true)]static extern bool EmptyWorkingSet(IntPtr process);
        [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(int access,bool inherit,int id);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetProcessTimes(IntPtr handle,out long creation,out long exit,out long kernel,out long user);
        internal static AppMemory[] Read(){
            var list=new List<AppMemory>();
            using(var here=Process.GetCurrentProcess()){
                foreach(var p in Process.GetProcesses())using(p){
                    try{
                        if(p.SessionId!=here.SessionId || p.MainWindowHandle==IntPtr.Zero || !IsWindowVisible(p.MainWindowHandle))continue;
                        var path=p.MainModule.FileName;
                        if(path.StartsWith(Platform.Win+"\\",StringComparison.OrdinalIgnoreCase))continue;
                        list.Add(new AppMemory{Id=p.Id,Name=p.ProcessName,Start=p.StartTime.ToUniversalTime().ToFileTimeUtc(),Size=p.WorkingSet64});
                    }catch(Win32Exception){}catch(InvalidOperationException){}catch(NotSupportedException){}
                }
            }
            return list.OrderByDescending(x=>x.Size).ToArray();
        }
        internal string Trim(){
            var h=OpenProcess(0x1000|0x100,false,Id);
            if(h==IntPtr.Zero)throw new Win32Exception();
            try{
                long start,end,k,u;
                if(!GetProcessTimes(h,out start,out end,out k,out u)||start!=Start)throw new IOException(L.T("Приложение было перезапущено."));
                if(!EmptyWorkingSet(h))throw new Win32Exception();
                System.Threading.Thread.Sleep(300);
                using(var p=Process.GetProcessById(Id)){
                    if(p.StartTime.ToUniversalTime().ToFileTimeUtc()!=Start)throw new IOException(L.T("Приложение было перезапущено."));
                    long after=p.WorkingSet64;
                    return Name+"   ·   "+Platform.Size(Size)+" → "+(after>0?Platform.Size(after):L.T("Windows пересчитывает объём"));
                }
            }finally{CloseHandle(h);}
        }
    }
    internal partial class Shell {
        void MemoryDialog(){
            RunAction(L.T("Оперативная память"),async()=>{
                var items=await Task.Run(()=>AppMemory.Read());
                var w=new Sheet(this,L.T("Оперативная память"),L.T("Сейчас доступно ")+Platform.Size(ComputerDetails.AvailableBytes())+L.T(". Windows сократит рабочий набор выбранных приложений. При повторном обращении данные загрузятся снова, возможны задержки."),true);
                var selected=new List<AppMemory>();
                var checks=new List<CheckBox>();
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
                var go=w.ActionButton(L.T("Освободить"),true,true);go.IsEnabled=false;V.Name(go,"ram-apply",L.T("Сократить рабочие наборы выбранных приложений"));
                var master=Master("ram-all",on=>{foreach(var box in checks)box.IsChecked=on;});
                w.Body.Children.Add(master);
                foreach(var item in items){
                    var app=item;var row=V.Grid(-1,103);row.Margin=V.M(4,4);
                    var box=Choice(item.Name+"   ·   PID "+item.Id,false);checks.Add(box);
                    V.OnCheck(box,()=>{if(Marked(box))selected.Add(app);else selected.Remove(app);go.IsEnabled=selected.Count!=0;SetMaster(master,checks);});
                    V.At(row,box);V.At(row,V.Text(Platform.Size(item.Size),13,"Muted"),1);w.Body.Children.Add(V.Rule());w.Body.Children.Add(row);
                }
                SetMaster(master,checks);
                if(items.Length==0)w.Body.Children.Add(V.Text(L.T("Нет подходящих приложений с открытым окном."),14,"Muted"));
                if(w.ShowDialog()!=true||selected.Count==0)return null;
                long before=ComputerDetails.AvailableBytes();
                string[] details=await Task.Run(()=>selected.Select(app=>{try{return app.Trim();}catch(Exception e){return app.Name+L.T(" · пропущено, ")+e.Message;}}).ToArray());
                long after=ComputerDetails.AvailableBytes();
                return new Outcome(L.T("Свободно во всей системе   ")+Platform.Size(before)+" → "+Platform.Size(after)+L.T("\r\n\r\nРабочие наборы приложений\r\n")+String.Join("\r\n",details)+L.T("\r\n\r\nОбъём свободной памяти меняется во время работы программ. Файлы на диске не удалялись."),L.T("Доступно ")+Platform.Size(after)+L.T(" ОЗУ"),true);
            });
        }
    }
}

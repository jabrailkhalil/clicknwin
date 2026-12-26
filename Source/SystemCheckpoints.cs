using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Clicknwin {
    internal sealed class RestoreEntry {
        internal uint Id;
        internal string Name;
        internal DateTime Created;
        internal RestoreEntry(uint id,string name,DateTime created){Id=id;Name=name;Created=created;}
    }
    // WinUtil's settings checkpoint, through the Windows SystemRestore provider.
    // Leave protection, service settings and the Windows creation interval unchanged.
    internal static class SystemCheckpoints {
        internal static RestoreEntry[] Read(){
            var entries=new System.Collections.Generic.List<RestoreEntry>();
            using(var query=new ManagementObjectSearcher(@"root\default","SELECT SequenceNumber,Description,CreationTime FROM SystemRestore"))
            using(var results=query.Get()){
                foreach(ManagementObject row in results)using(row){
                    entries.Add(new RestoreEntry(Convert.ToUInt32(row["SequenceNumber"]),Convert.ToString(row["Description"]),
                        ManagementDateTimeConverter.ToDateTime((string)row["CreationTime"])));
                }
            }
            return entries.OrderByDescending(x=>x.Created).ToArray();
        }
        internal static string Summary(RestoreEntry[] entries){
            if(entries.Length==0)return L.T("Windows не вернула ни одной точки восстановления.");
            return L.T("Последняя точка · ")+entries[0].Created.ToString("dd.MM.yyyy HH:mm")+"  ·  "+entries[0].Name;
        }
        static uint Submit(string name){
            using(var service=new ManagementClass(@"\\.\root\default:SystemRestore"))
            using(var input=service.GetMethodParameters("CreateRestorePoint")){
                input["Description"]=name;input["RestorePointType"]=(uint)12;input["EventType"]=(uint)100;
                using(var output=service.InvokeMethod("CreateRestorePoint",input,null)){
                    if(output==null||output["ReturnValue"]==null)throw new IOException(L.T("Служба восстановления не вернула результат."));
                    return Convert.ToUInt32(output["ReturnValue"]);
                }
            }
        }
        internal static string Check(string name,RestoreEntry[] before,Func<string,uint> submit,Func<RestoreEntry[]> read,Action wait){
            uint code=submit(name);
            if(code!=0)throw new IOException(L.T("Windows отклонила создание точки (0x")+code.ToString("X8")+L.T("). Проверьте защиту системного диска."));
            for(int i=0;i<10;i++){
                var current=read().FirstOrDefault(point=>point.Name==name&&!before.Any(old=>old.Id==point.Id));
                if(current!=null)return L.T("Создана точка № ")+current.Id+" · "+current.Created.ToString("dd.MM.yyyy HH:mm")+" · "+current.Name;
                if(i!=9)wait();
            }
            throw new IOException(L.T("Новой точки в Windows нет. Возможные причины — недавняя точка или выключенная защита диска. ")+Summary(before));
        }
        internal static string Create(){
            var before=Read();
            var name="Click’n’Win "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+Guid.NewGuid().ToString("N").Substring(0,6);
            return Check(name,before,Submit,Read,()=>Thread.Sleep(800));
        }
    }

    internal partial class Shell {
        void CheckpointDialog(){
            RunAction(L.T("Точка восстановления"),async()=>{
                string info=L.T("Для проверки точек Windows запросит права администратора.");
                if(Platform.Admin){
                    try{info=await Task.Run(()=>SystemCheckpoints.Summary(SystemCheckpoints.Read()));}
                    catch(ManagementException){info=L.T("Список точек недоступен. Проверьте защиту системы.");}
                    catch(UnauthorizedAccessException){info=L.T("Для чтения точек не хватает прав.");}
                }
                var w=new Sheet(this,L.T("Создать точку восстановления?"),L.T("Сохранится состояние системных файлов и параметров Windows. Для личных файлов нужна отдельная резервная копия."));
                w.Body.Children.Add(V.Text(info,14,"Ink",true));
                var detail=V.Text(L.T("По умолчанию Windows может пропустить создание, если за последние сутки уже есть точка. Click’n’Win проверит, появилась ли новая запись."),13,"Muted");
                detail.Margin=V.M(10,8);w.Body.Children.Add(detail);
                var settings=V.Flat(V.Text(L.T("Защита системы   ↗"),13,"Accent"),()=>{try{Platform.Open(Platform.SystemExe("SystemPropertiesProtection.exe"));}catch(Exception e){Sheet.Report(w,L.T("Защита системы"),e.Message);}},L.T("Открыть защиту системы"));
                settings.HorizontalAlignment=HorizontalAlignment.Left;settings.Padding=new Thickness(0,6,8,2);w.Body.Children.Add(settings);
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;w.ActionButton(L.T("Создать"),true,true);
                if(w.ShowDialog()!=true)return null;
                string result=await Task.Run(()=>Worker.Elevated("restore-create"));
                return new Outcome(result,result,true);
            });
        }
    }
}

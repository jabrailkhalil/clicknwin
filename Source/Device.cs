using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        ComputerDetails pc;
        string[] packageNames;
        string powerName,sleepMode,hibernate,compact,reserved;
        [DllImport("powrprof.dll")]static extern byte IsPwrSuspendAllowed();
        [DllImport("powrprof.dll")]static extern byte IsPwrHibernateAllowed();
        static string ReadCompact(){
            var text=Platform.Command("compact.exe","/CompactOS:query").Text.ToLowerInvariant();
            if(text.Contains("not in the compact")||text.Contains("не находится")||text.Contains("не сжата"))return "Выключено";
            if(text.Contains("is in the compact")||text.Contains("система находится")||text.Contains("система сжата"))return "Включено";
            return "Не удалось определить";
        }
        void DrawDevice(){
            Heading("Об устройстве",null);
            if(pc==null){
                Loading("Читаем характеристики и параметры Windows…",ct=>{
                    var data=ComputerDetails.Collect();
                    string plan="Нет данных",mode="Нет данных",hib="Нет данных",state="Нет данных";
                    try{plan=PowerPlan.All().First(p=>p.Active).Name;}catch{}
                    try{
                        mode=IsPwrSuspendAllowed()!=0?"Доступен":"Недоступен";
                        hib=IsPwrHibernateAllowed()!=0?"Доступна":"Недоступна";
                        string p=Platform.Command("powercfg.exe","/a").Checked().Replace("\r","").Trim().Split(new[]{"\n\n"},StringSplitOptions.None)[0];
                        if(p.Contains("(S3)"))mode="Обычный сон (S3)";
                        if(p.Contains("(S0"))mode="Современный режим ожидания (S0)";
                    }catch{}
                    try{state=ReadCompact();}catch{}
                    return new {data,plan,mode,hib,state};
                },v=>{pc=v.data;powerName=v.plan;sleepMode=v.mode;hibernate=v.hib;compact=v.state;});return;
            }
            var head=V.Grid(-1,0);head.Margin=V.M(0,14);V.At(head,V.Stack(V.Text(pc.SystemName,18,"Ink",true),V.Text(pc.Build,13,"Muted")));
            var copy=V.Btn("Скопировать",()=>{});copy.Click+=(s,e)=>{
                var report=pc.Report()+"\r\nСхема питания — "+powerName+"\r\nРежим сна — "+sleepMode+"\r\nГибернация — "+hibernate+"\r\nCompactOS — "+compact+"\r\nРезерв — "+(reserved??"Нет данных");
                try{Clipboard.SetDataObject(report,true);copy.Content="Скопировано";}catch(COMException){Sheet.Report(this,"Об устройстве",report);}
            };V.Name(copy,"pc-copy","Скопировать сведения о компьютере");V.At(head,copy,1);body.Children.Add(head);
            var metrics=V.Grid(-1,-1,-1);Metric(metrics,0,"Установлено ОЗУ",pc.MemoryTotal);Metric(metrics,1,"Доступно ОЗУ",pc.Memory);Metric(metrics,2,"Время работы",pc.Up);body.Children.Add(metrics);
            Subhead("Питание и хранилище");
            var list=new StackPanel();
            Action<string,string,string,Button> line=(label,status,hint,button)=>{
                var area=V.Grid(-1,0);area.Margin=new Thickness(15,11,15,11);
                var name=V.Text(label+"  ·  "+status,14,"Ink",true);var t=V.Text(hint,12,"Muted");t.Margin=new Thickness(0,4,8,0);
                V.At(area,V.Stack(name,t));if(button!=null){button.VerticalAlignment=VerticalAlignment.Center;V.At(area,button,1);}
                if(list.Children.Count!=0)list.Children.Add(V.Rule());list.Children.Add(area);
            };
            line("Схема питания",powerName,"Определяет баланс производительности и энергопотребления.",V.Btn("Сменить",()=>{ChoosePower();pc=null;}));
            line("Режим сна",sleepMode,"Во сне компьютер расходует меньше энергии, оставляя открытые программы в оперативной памяти.",null);
            line("Гибернация",hibernate,"Сохраняет сеанс на диске и позволяет полностью отключить питание.",null);
            line("Сжатие Windows",compact,"CompactOS экономит место, сжимая системные файлы.",null);
            line("Резерв для обновлений",reserved??"Нет данных","Windows может держать часть диска свободной для установки обновлений. Для чтения статуса DISM запросит права администратора.",
                V.Btn(reserved==null?"Узнать статус":"Обновить",()=>RunAction("Резерв для обновлений",async()=>{
                    var output=await Task.Run(()=>Worker.Elevated("reserve-query"));
                    reserved=output.IndexOf("Disabled",StringComparison.OrdinalIgnoreCase)>=0?"Выключен":output.IndexOf("Enabled",StringComparison.OrdinalIgnoreCase)>=0?"Включён":"Windows не сообщила статус";
                    return new Outcome("Резерв для обновлений — "+reserved);
                })));
            var block=V.Box(list);block.Margin=V.M(0,14);body.Children.Add(block);
            Subhead("Характеристики");
            var details=new StackPanel{Margin=new Thickness(14,0,10,0)};foreach(var row in pc.Rows)InformationRow(details,row.Key,row.Value);
            body.Children.Add(V.Box(details));
        }
        void DrawPackages(){
            Heading("Пакеты Windows",null);
            var top=V.Grid(-1,0);top.Margin=V.M(0,12);
            var back=V.Flat(V.Text("‹  Все приложения",14,"Accent"),()=>Go("apps"),"К приложениям");back.HorizontalAlignment=HorizontalAlignment.Left;V.At(top,back);
            V.At(top,V.Btn("Параметры Windows  ↗",()=>Operate(Item("apps"),null)),1);shelf.Children.Add(top);
            if(packageNames==null){Loading("Ищем установленные пакеты…",ct=>WindowsTools.PackagesForUser(),v=>packageNames=v);return;}
            var help=V.Text("Крестик удалит выбранный пакет только для вашей учётной записи после подтверждения.",13,"Muted");help.Margin=V.M(0,12);body.Children.Add(help);
            var list=new StackPanel();
            foreach(var name in packageNames){
                var id=name;string title=WindowsTools.Builtins[id];var row=V.Grid(38,-1,42);row.Margin=new Thickness(14,9,10,9);
                V.At(row,V.Icon("\uE8FD",19));V.At(row,V.Stack(V.Text(title,14,"Ink",true),V.Text(id,12,"Muted")),1);
                var remove=V.IconButton("\uE711","Удалить "+title,()=>{
                    if(!Sheet.Confirm(this,"Удалить «"+title+"»?",id+"\r\nМогут быть удалены локальные данные приложения. Другие пользователи сохранят свою копию.","Удалить"))return;
                    RunAction(title,async()=>{try{return new Outcome(await Task.Run(()=>WindowsTools.Remove(id)));}finally{packageNames=null;}});
                });
                V.Name(remove,"remove-"+id,"Удалить "+title);V.At(row,remove,2);
                if(list.Children.Count!=0)list.Children.Add(V.Rule());list.Children.Add(row);
            }
            if(packageNames.Length==0)body.Children.Add(V.Text("В списке поддерживаемых приложений нет установленных пакетов.",14,"Muted"));
            else body.Children.Add(V.Box(list));
        }
    }
}

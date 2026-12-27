using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        static void Metric(Grid row,int column,string label,string value){
            var val=V.Text(value,16,"Ink",true);val.Margin=V.M(4,0);
            var card=V.Box(V.Stack(V.Text(label,12,"Muted"),val),"Canvas",8,12);
            card.Margin=new Thickness(column==0?0:4,0,column==2?0:4,12);
            V.At(row,card,column);
        }
        static void InformationRow(StackPanel body,string label,string detail){
            var line=V.Grid(-.33,-1);line.Margin=new Thickness(3,10,8,10);
            V.At(line,V.Text(label,13,"Muted"));
            V.At(line,V.Text(detail,14),1);body.Children.Add(V.Rule());body.Children.Add(line);
        }
        static void CacheDetails(Window parent,CacheSweep category){
            var w=new Sheet(parent,category.Name,category.Locked.Count>0?L.T("Занятые файлы исключены из очистки и общего размера. Поиск меняет только вид списка."):L.T("Файлы из последнего сканирования. Фильтр изменяет только показ списка."),true);
            var field=new TextBox{ToolTip=L.T("Найти по части имени или пути"),Padding=new Thickness(8,6,8,6),Margin=V.M(4,8)};
            V.Name(field,"cache-filter",L.T("Поиск по пути"));w.Body.Children.Add(V.Text(L.T("Найти файл"),12,"Muted"));w.Body.Children.Add(field);
            var view=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=Math.Min(257,Math.Max(90,SystemParameters.WorkArea.Height-410)),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(9),VerticalContentAlignment=VerticalAlignment.Top,FontSize=12};
            V.Name(view,"cache-paths",L.T("Пути к файлам и их размер"));w.Body.Children.Add(view);
            var offset=0;
            var snapshot=category.Files.Concat(category.Locked).ToArray();
            var files=snapshot;
            var counter=V.Text("",12,"Muted");
            var pager=V.Grid(-1,42,42);pager.Margin=V.M(7,0);V.At(pager,counter);w.Body.Children.Add(pager);
            var prev=V.IconButton("\uE76B",L.T("Предыдущие файлы"),()=>{});var next=V.IconButton("\uE76C",L.T("Следующие файлы"),()=>{});
            V.At(pager,prev,1);V.At(pager,next,2);
            Action redraw=()=>{
                prev.IsEnabled=offset>0;next.IsEnabled=offset+100<files.Length;
                counter.Text=files.Length==0?L.T("Совпадений нет"):(offset+1)+"–"+Math.Min(files.Length,offset+100)+L.T(" из ")+files.Length;
                view.Text=String.Join("\r\n\r\n",files.Skip(offset).Take(100).Select(p=>(category.Locked.Contains(p)?L.T("Занято · "):"")+p.Path+"   ·   "+Platform.Size(p.Length)));
                view.ScrollToHome();
            };
            field.TextChanged+=(s,e)=>{offset=0;files=snapshot.Where(p=>p.Path.IndexOf(field.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToArray();redraw();};
            if(category.Locked.Count!=0){
                var button=V.Btn(L.T("Кто использует?"),()=>{});V.Name(button,"cache-owners",L.T("Показать программы, использующие файлы"));
                button.ToolTip=L.T("Проверить до 12 занятых файлов через диспетчер перезапуска Windows. Приложения останутся открыты.");
                button.Click+=async(s,e)=>{
                    button.IsEnabled=false;
                    try{
                        string report=await Task.Run(()=>String.Join("\n",category.Locked.Take(12).Select(p=>{
                            try{return LockOwners.Find(p.Path);}catch(Exception ex){return ex.GetBaseException().Message;}
                        }).SelectMany(x=>x.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)).Distinct()));
                        if(w.IsVisible)Sheet.Report(w,L.T("Кто использует файлы"),report);
                    }finally{button.IsEnabled=true;}
                };
                w.Actions.Children.Add(button);
            }
            if(category.Nvidia!=null)w.Actions.Children.Add(DriverLocation(w,category.Nvidia));
            prev.Click+=(s,e)=>{offset=Math.Max(0,offset-100);redraw();};next.Click+=(s,e)=>{if(offset+100<files.Length)offset+=100;redraw();};
            redraw();w.ActionButton(L.T("Закрыть"),false,true).IsCancel=true;w.ShowDialog();
        }
    }
}

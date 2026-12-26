using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        internal sealed class DriverEntry {
            internal string Inf,File,Company,Version,Device,Raw;
        }
        DriverEntry[] driverEntries;
        internal static DriverEntry[] DriverInventory(){
            string info=Worker.Run("drivers-list");
            var list=new List<DriverEntry>();
            foreach(string record in Regex.Split(info.Trim(),@"(?:\r?\n)[ \t]*(?:\r?\n)+")){
                var match=Regex.Match(record,@"\boem\d+\.inf\b",RegexOptions.IgnoreCase);
                if(!match.Success)continue;
                var values=record.Split('\n').Where(x=>x.Contains(":")).Select(x=>x.Substring(x.IndexOf(':')+1).Trim()).ToArray();
                var version=Regex.Match(record,@"\b\d+\.\d+\.\d+(\.\d+)+\b");
                list.Add(new DriverEntry{Inf=match.Value,File=values.ElementAtOrDefault(1)??match.Value,
                    Company=values.ElementAtOrDefault(2)??"",Version=version.Value,Device=values.ElementAtOrDefault(3)??"",Raw=record.Trim()});
            }
            if(list.Count==0&&Regex.IsMatch(info,@"\boem\d+\.inf\b",RegexOptions.IgnoreCase))throw new IOException(L.T("Windows изменила формат отчёта PnPUtil."));
            var names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            try{
                using(var query=new ManagementObjectSearcher("SELECT InfName,DeviceName FROM Win32_PnPSignedDriver"))
                using(var devices=query.Get()){
                    foreach(ManagementObject device in devices)using(device){
                        string inf=device["InfName"] as string,name=device["DeviceName"] as string;
                        if(!String.IsNullOrEmpty(inf)&&!String.IsNullOrEmpty(name)&&!names.ContainsKey(inf))names.Add(inf,name);
                    }
                }
            }catch(ManagementException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.COMException){}
            foreach(var d in list)if(names.ContainsKey(d.Inf))d.Device=names[d.Inf];
            return list.OrderBy(d=>d.Device).ThenBy(d=>d.File).ToArray();
        }
        void DriversDialog(){showDrivers=true;Go("drivers");}
        bool showDrivers;
        void DriversPage(){
            FeatureGroup(L.T("Рекомендуем начать с копии"),new[]{"drivers-export","optional-updates"}.Select(Item));
            FeatureGroup(L.T("Установить драйверы"),new[]{"drivers-install","drivers-folder","devices-scan","devices"}.Select(Item));
            FeatureGroup(L.T("Управление пакетами"),new[]{"old-drivers","driver-remove","drivers-manual","driver-store"}.Select(Item));
            Subhead(L.T("Установленные драйверы"));
            if(driverEntries==null){
                Loading(L.T("Читаем хранилище драйверов Windows…"),ct=>DriverInventory(),v=>driverEntries=v);return;
            }
            var input=new TextBox{Padding=new Thickness(10,6,9,6),ToolTip=L.T("Поиск по устройству, издателю, версии или INF-файлу")};
            V.Name(input,"act-drivers-list",L.T("Поиск по установленным драйверам"));
            var caption=V.Text("",12,"Muted");caption.Margin=V.M(0,8);body.Children.Add(caption);
            input.Margin=V.M(0,10);body.Children.Add(input);
            var results=new StackPanel();body.Children.Add(V.Box(results));int count=12;
            Action draw=null;
            draw=()=>{
                results.Children.Clear();
                string filter=input.Text.Trim();
                var data=driverEntries.Where(d=>(d.Device+"\n"+d.Raw).IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
                caption.Text=L.T("Сторонние пакеты в хранилище Windows · ")+data.Length+L.T(" из ")+driverEntries.Length+L.T(". Поиск по устройству, издателю или INF.");
                foreach(var d in data.Take(count)){
                    if(results.Children.Count>0)results.Children.Add(V.Rule());
                    var line=V.Grid(-1,0);line.Margin=new Thickness(15,9,15,9);
                    var labels=V.Stack(V.Text(String.IsNullOrWhiteSpace(d.Device)?d.File:d.Device,14,"Ink",true),V.Text(String.Join("  ·  ",new[]{d.Company,d.Version,d.File}.Where(x=>!String.IsNullOrEmpty(x))),12,"Muted"));
                    labels.Margin=new Thickness(0,0,10,0);V.At(line,labels);V.At(line,V.Text(d.Inf,13,"Muted"),1);line.ToolTip=d.Raw;results.Children.Add(line);
                }
                if(data.Length==0)results.Children.Add(V.Box(V.Text(L.T("Пакеты не найдены."),13,"Muted"),"Card",8,15,false));
                if(data.Length>count){
                    var next=V.Btn(L.T("Показать ещё ")+Math.Min(20,data.Length-count),()=>{count+=20;draw();});
                    next.Margin=new Thickness(12);next.HorizontalAlignment=HorizontalAlignment.Left;results.Children.Add(next);
                }
            };
            input.TextChanged+=(s,e)=>{count=12;draw();};draw();
            if(showDrivers){
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
                    if(!input.IsLoaded||page!="drivers")return;
                    showDrivers=false;input.Focus();
                    scroll.ScrollToVerticalOffset(Math.Max(0,input.TranslatePoint(new Point(),body).Y-65));
                }));
            }
        }
    }
}

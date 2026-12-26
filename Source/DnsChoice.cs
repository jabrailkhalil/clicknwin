using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class DnsChoice {
        internal int Index;
        internal string Name,Key;
        internal string[] Current;
        internal static readonly Dictionary<string,string[]> Providers=new Dictionary<string,string[]>{
            {"Cloudflare",new[]{"1.1.1.1","1.0.0.1"}},{"Google",new[]{"8.8.8.8","8.8.4.4"}},
            {"Quad9",new[]{"9.9.9.9","149.112.112.112"}},{"OpenDNS",new[]{"208.67.222.222","208.67.220.220"}}
        };
        internal static List<DnsChoice> All(){
            var items=new List<DnsChoice>();
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.NetworkInterfaceType==NetworkInterfaceType.Loopback || !nic.Supports(NetworkInterfaceComponent.IPv4) || nic.OperationalStatus!=OperationalStatus.Up)continue;
                var props=nic.GetIPProperties();var addr=props.GetIPv4Properties();Guid guid;
                if(addr==null || !Guid.TryParse(nic.Id,out guid))continue;
                items.Add(new DnsChoice{Index=addr.Index,Name=nic.Name,Key=guid.ToString("N"),
                    Current=props.DnsAddresses.Where(ip=>ip.AddressFamily==AddressFamily.InterNetwork).Select(ip=>ip.ToString()).ToArray()});
            }
            return items;
        }
        internal static string[] Parse(string primary,string secondary){
            var entries=new[]{primary.Trim(),secondary.Trim()}.Where(s=>s!="").ToArray();
            if(entries.Length==0 || primary.Trim()=="" || entries.Distinct().Count()!=entries.Length)throw new IOException(L.T("Введите основной адрес. Второй адрес должен отличаться от первого."));
            foreach(string address in entries){
                IPAddress ip;
                if(!IPAddress.TryParse(address,out ip) || ip.AddressFamily!=AddressFamily.InterNetwork ||
                    ip.ToString()!=address || ip.GetAddressBytes()[0]>=224 || ip.GetAddressBytes()[0]==0)
                    throw new IOException(L.T("Проверьте IPv4-адрес. Допустимая запись — 1.1.1.1."));
            }
            return entries;
        }
        internal string Command(string[] addresses){
            return "dns."+Key+"-"+(addresses.Length==0?"auto":String.Join("-",addresses));
        }
        internal bool IsAutomatic(){
            string key=@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\"+new Guid(Key).ToString("B");
            return String.IsNullOrWhiteSpace(Registry.GetValue(key,"NameServer","") as string);
        }
        void Set(string[] addresses){
            string first=addresses.Length==0?"source=dhcp":"source=static address="+addresses[0]+" validate=no";
            Platform.Command("netsh.exe","interface ipv4 set dnsservers name="+Index+" "+first).Checked();
            for(int i=1;i<addresses.Length;i++)Platform.Command("netsh.exe","interface ipv4 add dnsservers name="+Index+" address="+addresses[i]+" index="+(i+1)+" validate=no").Checked();
        }
        internal static string Apply(string request){
            var parts=request.Substring(4).Split('-');
            if(parts.Length<2||parts.Length>3)throw new ArgumentException(L.T("Неверные параметры DNS."));
            var adapter=All().FirstOrDefault(n=>n.Key==parts[0]);
            if(adapter==null)throw new IOException(L.T("Указанный адаптер не подключён."));
            var entries=parts.Length==2&&parts[1]=="auto"?new string[0]:Parse(parts[1],parts.Length==3?parts[2]:"");
            var old=adapter.IsAutomatic()?new string[0]:adapter.Current;
            try{
                adapter.Set(entries);
                for(int i=0;i<16;i++){
                    Thread.Sleep(260);
                    var now=All().FirstOrDefault(n=>n.Key==adapter.Key);
                    if(now!=null && (entries.Length==0?now.IsAutomatic():now.Current.SequenceEqual(entries)))
                        return now.Name+" · DNS "+(entries.Length==0?L.T("автоматически"):String.Join(", ",now.Current));
                }
                throw new IOException(L.T("Windows не подтвердила новый DNS."));
            }catch(Exception e){
                try{adapter.Set(old);}catch(Exception rollback){throw new IOException(e.Message+L.T(" Не удалось вернуть DNS: ")+rollback.Message);}
                throw new IOException(e.Message+L.T(" Выполнена команда возврата прежних адресов."));
            }
        }
    }
    internal partial class Shell {
        void DnsSettings(){
            RunAction(L.T("DNS для сетевого адаптера"),async()=>{
                var interfaces=await Task.Run(()=>DnsChoice.All());
                if(interfaces.Count==0)throw new IOException(L.T("Нет подключённых IPv4-адаптеров."));
                var w=new Sheet(this,L.T("DNS для адаптера"),L.T("Изменится только DNS выбранного подключения IPv4. Для записи нужны права администратора."));
                DnsChoice selected=null;
                foreach(var nic in interfaces){
                    var radio=new RadioButton{GroupName="adapter",Content=V.Text(nic.Name+"  ·  "+String.Join(", ",nic.Current),13),Margin=V.M(4,5)};
                    radio.Checked+=(s,e)=>selected=nic;w.Body.Children.Add(radio);
                    if(interfaces.Count==1)radio.IsChecked=true;
                }
                var group=new WrapPanel{Margin=V.M(12,6)};
                var fields=V.Grid(-1,-1);TextBox primary=new TextBox{Padding=new Thickness(9,6,9,6)},secondary=new TextBox{Padding=new Thickness(9,6,9,6)};
                primary.Margin=new Thickness(0,0,6,0);secondary.Margin=new Thickness(6,0,0,0);
                V.Name(primary,"dns-first",L.T("Основной DNS"));V.Name(secondary,"dns-second",L.T("Резервный DNS"));
                var automatic=Choice(L.T("Получать DNS автоматически"),false);
                automatic.Checked+=(s,e)=>fields.IsEnabled=false;automatic.Unchecked+=(s,e)=>fields.IsEnabled=true;
                foreach(var pair in DnsChoice.Providers){
                    var button=V.Btn(pair.Key,()=>{automatic.IsChecked=false;primary.Text=pair.Value[0];secondary.Text=pair.Value[1];});
                    button.ToolTip=String.Join(", ",pair.Value);button.Margin=new Thickness(0,0,7,5);group.Children.Add(button);
                }
                w.Body.Children.Add(group);w.Body.Children.Add(V.Text(L.T("Основной и резервный адреса"),12,"Muted"));
                fields.Margin=V.M(5,6);V.At(fields,primary);V.At(fields,secondary,1);w.Body.Children.Add(fields);w.Body.Children.Add(automatic);
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
                string cmd=null;
                w.Actions.Children.Add(V.Btn(L.T("Применить"),()=>{
                    try{
                        if(selected==null)throw new IOException(L.T("Сначала выберите подключение."));
                        cmd=selected.Command(automatic.IsChecked==true?new string[0]:DnsChoice.Parse(primary.Text,secondary.Text));
                        w.DialogResult=true;
                    }catch(IOException ex){Sheet.Report(w,L.T("Параметры DNS"),ex.Message);}
                },true));
                if(w.ShowDialog()!=true)return null;
                return new Outcome(await Task.Run(()=>Worker.Elevated(cmd)));
            });
        }
    }
}

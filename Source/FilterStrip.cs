using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        // Keep the search field and the focused button alive when filtering either list.
        static Border FilterStrip(string id, string[] labels, int active, Action<int> changed) {
            var strip=new WrapPanel();
            var holder=V.Box(strip,"Card",10,3);
            holder.HorizontalAlignment=HorizontalAlignment.Left;
            holder.VerticalAlignment=VerticalAlignment.Center;
            var buttons=new Button[labels.Length];
            var texts=new TextBlock[labels.Length];
            Action update=()=>{
                for(int i=0;i<labels.Length;i++) {
                    var tab=buttons[i];
                    bool current=i==active;
                    if(current)tab.SetResourceReference(Control.BackgroundProperty,"Selected");
                    else tab.Background=Brushes.Transparent;
                    texts[i].SetResourceReference(TextBlock.ForegroundProperty,current?"Accent":"Ink");
                    texts[i].FontWeight=current?FontWeights.SemiBold:FontWeights.Normal;
                    AutomationProperties.SetItemStatus(tab,current?L.S("Выбрано","Selected","已选择"):"");
                    tab.IsTabStop=current;
                }
            };
            for(int i=0;i<labels.Length;i++) {
                int n=i;
                texts[n]=V.Text(labels[n],13);
                var b=V.Flat(texts[n],()=>{
                    if(active==n)return;
                    active=n;update();changed(n);
                },labels[n]);
                buttons[n]=b;
                b.Padding=new Thickness(12,5,12,5);
                b.MinHeight=30;b.MinWidth=50;
                b.HorizontalContentAlignment=HorizontalAlignment.Center;
                b.VerticalContentAlignment=VerticalAlignment.Center;
                b.PreviewKeyDown+=(s,e)=>{
                    if(e.Key!=Key.Left&&e.Key!=Key.Right&&e.Key!=Key.Home&&e.Key!=Key.End)return;
                    int dir=(e.Key==Key.Right?1:-1)*(b.FlowDirection==FlowDirection.RightToLeft?-1:1);
                    int next=e.Key==Key.Home?0:e.Key==Key.End?labels.Length-1:(n+dir+labels.Length)%labels.Length;
                    e.Handled=true;
                    buttons[next].Focus();
                    buttons[next].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
                V.Name(b,id+"-"+n,labels[n]);strip.Children.Add(b);
            }
            update();
            return holder;
        }
    }
}

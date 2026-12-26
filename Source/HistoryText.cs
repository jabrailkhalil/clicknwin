using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WinClipboard=Windows.ApplicationModel.DataTransfer.Clipboard;
using Windows.ApplicationModel.DataTransfer;

namespace Clicknwin {
    internal partial class Shell {
        internal static IEnumerable<string> Clips(IEnumerable<string> lines,string query){
            return lines.Where(v=>v.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0);
        }
        void ClipboardHistory(){
            string title=Item("clip-history").Title;
            var w=new Sheet(this,title,L.S("Текст из журнала Windows (Win + V). Выберите запись, чтобы скопировать. Click’n’Win не сохраняет историю.",
                "Text from Windows history (Win + V). Select a row to copy. Click’n’Win does not save these entries.","从 Windows 历史记录 (Win + V) 读取文本。选择即可复制，不保留记录。"),true);
            var prompt=L.S("Поиск по тексту","Search text","搜索文本");
            var query=new TextBox{ToolTip=prompt,Padding=new Thickness(9,6,9,6)};
            V.Name(query,"history-filter",prompt);
            var search=V.Grid(30,-1);V.At(search,V.Icon("\uE721",15));V.At(search,query,1);w.Body.Children.Add(search);
            var status=V.Text(L.S("Читаем журнал…","Reading history…","正在读取历史记录…"),12,"Muted");status.Margin=V.M(8,8);
            w.Body.Children.Add(status);
            var list=new StackPanel();w.Body.Children.Add(list);
            var entries=new List<string>();
            Action draw=()=>{
                list.Children.Clear();
                foreach(var value in Clips(entries,query.Text)){
                    var b=V.Btn("",()=>{
                        try{System.Windows.Clipboard.SetText(value);w.Close();}
                        catch(Exception ex){status.Text=ex.GetBaseException().Message;}
                    });
                    var line=V.Text(value.Length>350?value.Substring(0,350)+"…":value,13);line.MaxHeight=64;line.TextTrimming=TextTrimming.CharacterEllipsis;
                    b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Content=line;b.Margin=V.M(0,5);b.ToolTip=L.T("Скопировать");list.Children.Add(b);
                }
                status.Text=L.T("Найдено: ")+list.Children.Count;
            };
            query.TextChanged+=(s,e)=>draw();
            w.Loaded+=async(s,e)=>{
                query.Focus();
                try{
                    var data=await WinOperation.Wait(WinClipboard.GetHistoryItemsAsync(),3000);
                    if(!w.IsVisible)return;
                    if(data.Status!=ClipboardHistoryItemsResultStatus.Success){
                        status.Text=L.S("Разрешите журнал буфера обмена в параметрах Windows.","Enable clipboard history in Windows Settings.","请在 Windows 设置中启用剪贴板历史记录。");query.IsEnabled=false;return;
                    }
                    foreach(var item in data.Items.Take(40)){
                        if(!w.IsVisible)return;
                        try{
                            if(!item.Content.Contains(StandardDataFormats.Text))continue;
                            string text=await WinOperation.Wait(item.Content.GetTextAsync(),1300);
                            if(!w.IsVisible)return;
                            if(!String.IsNullOrWhiteSpace(text))entries.Add(text);
                        }catch(Exception){/* Entry no longer available. */}
                    }
                    draw();
                }catch(Exception ex){if(w.IsVisible)status.Text=ex.GetBaseException().Message;}
            };
            w.Actions.Children.Add(V.Btn(L.S("Параметры Windows","Windows Settings","Windows 设置"),()=>Platform.Open("ms-settings:clipboard")));
            w.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;
            w.ShowDialog();entries.Clear();list.Children.Clear();
        }
    }
}

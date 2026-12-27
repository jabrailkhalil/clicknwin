using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Clicknwin {
    internal partial class Shell {
        string programTone="blue";
        string installTone;
        static Image ArtSample(BitmapSource icon,string tone,int size){
            return new Image{Source=ShortcutArt.Tint(icon,tone,size*2),Width=size,Height=size};
        }
        void ProgramColors(TrayInfo[] programs){
            if(programs.Length>1&&!programs.Any(x=>x.App.Id=="xynapse")){
                string path=PackageShelf.FindIde();
                if(path!=null)programs=programs.Concat(new[]{new TrayInfo{App=new TrayApp("xynapse","Xynapse","Xynapse","apps","Xynapse"),Path=path}}).ToArray();
            }
            var installed=programs.Where(ShortcutArt.Supported).OrderBy(x=>x.App.Id=="firefox"?0:SuggestedProgram(x.App.Id)||x.App.Id=="xynapse"?1:2).ToArray();
            if(installed.Length==0){Sheet.Report(this,L.T("Цвет ярлыков"),L.T("Сначала установите программу или укажите путь к EXE через кнопку «…» в её строке."));return;}
            var w=new Sheet(this,L.T("Цвет ярлыков"),L.T("Изменятся личные ярлыки на рабочем столе, в «Пуске» и на панели задач. Если ярлыка нет, он появится в «Пуск → ")+Brand.StartName+"».",true);
            var windows=V.Text(L.S("Здесь меняются ярлыки. Вид лампы в трее выбирается в Softbeam. Перезапустите открытые приложения, чтобы увидеть новый значок.","This changes shortcuts. Set the tray icon in Softbeam. Restart open apps to see the new icon.","在 Softbeam 中更改灯光图标。重启已打开的应用以显示新图标。"),13,"Muted");w.Body.Children.Add(windows);
            var checks=new Dictionary<TrayInfo,CheckBox>();var samples=new Dictionary<Image,BitmapSource>();
            var labels=new StackPanel();
            var all=Master("art-all",on=>{foreach(var c in checks.Values)c.IsChecked=on;});
            all.Margin=new Thickness(0,6,0,10);
            bool undo=false;
            var reset=V.Btn(L.T("Вернуть исходные"),()=>{undo=true;w.DialogResult=true;});
            reset.Margin=new Thickness(0,0,6,0);V.Name(reset,"art-reset",L.T("Вернуть исходные значки выбранных программ"));w.Actions.Children.Add(reset);
            w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var apply=w.ActionButton(L.T("Применить"),true,true);V.Name(apply,"art-apply",L.T("Перекрасить выбранные ярлыки"));
            Action update=()=>{SetMaster(all,checks.Values);reset.IsEnabled=apply.IsEnabled=checks.Values.Any(Marked);};
            foreach(var p in installed){
                BitmapSource original=null;
                try{original=ShortcutArt.Source(p);}catch(IOException){}catch(System.Runtime.InteropServices.COMException){}
                var c=Choice("",installed.Length==1&&original!=null);
                var name=V.Text(p.App.Name+(original==null?L.T("  ·  Нет изображения"):""),14);
                var row=V.Grid(44,-1);V.At(row,name,1);
                if(original!=null){
                    var image=ArtSample(original,programTone,26);samples.Add(image,original);V.At(row,image);
                }
                c.Content=row;c.Margin=V.M(7,7);c.IsEnabled=original!=null;
                V.Name(c,"art-"+p.App.Id,p.App.Name);labels.Children.Add(V.Rule());labels.Children.Add(c);
                if(original!=null){checks.Add(p,c);V.OnCheck(c,update);}
            }
            if(samples.Count>0)w.Body.Children.Add(PaletteStrip(null,programTone,value=>{
                programTone=value;foreach(var pair in samples)pair.Key.Source=ShortcutArt.Tint(pair.Value,value,52);
            },tone=>ArtSample(samples.Values.First(),tone,40)));
            w.Body.Children.Add(all);w.Body.Children.Add(labels);update();
            if(w.ShowDialog()!=true)return;
            var selected=checks.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            if(selected.Length==0)return;
            RunAction(L.T("Цвет ярлыков"),async()=>await Sta(()=>{
                var results=new List<string>();int completed=0;
                foreach(var p in selected){
                    try{results.Add(ShortcutArt.Apply(p,programTone,undo));completed++;}
                    catch(Exception e){results.Add(p.App.Name+" · "+e.Message);}
                }
                return new Outcome(String.Join("\r\n\r\n",results),L.T("Обработано ")+completed+L.T(" из ")+selected.Length,true){Partial=completed<selected.Length};
            }));
        }
        CheckBox OfferColor(Sheet w,InstallPlan[] plans){
            if(!plans.Any(p=>ShortcutArt.CanColor(p.App.Id)))return null;
            var option=Choice(L.T("Выбрать цвет или белый контур после установки"),false);
            option.Margin=V.M(12,6);V.Name(option,"install-color",L.T("Изменить цвет ярлыков после установки"));
            var palette=PaletteStrip(null,programTone,tone=>programTone=tone,
                tone=>ArtSample(Platform.AssetIcon("brand",96),tone,38));
            var area=V.Stack(palette,V.Text(L.T("Для новых программ без личного ярлыка создадим его в «Пуск → ")+Brand.StartName+L.T("». На панели задач активное окно может сохранить свой значок."),12,"Muted"));
            area.Visibility=Visibility.Collapsed;
            V.OnCheck(option,()=>{area.Visibility=Marked(option)?Visibility.Visible:Visibility.Collapsed;if(Marked(option))Dispatcher.BeginInvoke(new Action(()=>area.BringIntoView()));});
            w.Body.Children.Add(V.Rule());w.Body.Children.Add(option);w.Body.Children.Add(area);
            return option;
        }
    }
}

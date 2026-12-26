using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Threading;
using System.Threading.Tasks;

namespace Clicknwin {
    internal partial class Shell {
        // The confirmation holds an immutable list of programs. Each source choice lasts for this installation only.
        sealed class InstallLine {
            internal InstallPlan Plan;
            internal TextBlock State,Hint,Source;
            internal Button Button;
            internal void Describe(){
                Source.Text=Plan.Caption;
                Hint.Text=Plan.Hint;
                if(Button!=null){
                    Button.ToolTip=Plan.Selected=="local"?Plan.LocalFile:"Выбрать источник для "+Plan.App.Name;
                    V.Name(Button,"provider-"+Plan.App.Id,"Источник для "+Plan.App.Name+" · "+Plan.Caption);
                }
                Show(null,false);
            }
            internal void Show(string message,bool failed){
                State.Text=message??"";State.ToolTip=message;
                State.Visibility=String.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
                State.SetResourceReference(TextBlock.ForegroundProperty,failed?"Alert":"Good");
            }
        }
        void ChooseProvider(Sheet w,InstallLine item){
            var menu=new System.Windows.Controls.ContextMenu{PlacementTarget=item.Button,Placement=PlacementMode.Bottom,
                Style=(Style)FindResource("TrayPopup"),FlowDirection=w.FlowDirection,FontFamily=w.FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            var plan=item.Plan;
            foreach(string route in plan.Choices()){
                string key=route;
                string label=key=="auto"?"Автоматически":key=="local"?"Выбрать файл на ПК…":plan.Name(key);
                string current=plan.Pick=="auto"&&!plan.Alternative?plan.Primary:plan.Pick;
                AddTrayItem(menu,label,key==current?"\uE73E":"",()=>{
                    if(!w.IsVisible)return;
                    if(key=="local"){
                        var file=new Microsoft.Win32.OpenFileDialog{Title="Выберите установщик Click'n'Translate 1.8.3",Filter="Установщик Windows|*.exe",CheckFileExists=true};
                        if(file.ShowDialog(w)!=true)return;
                        plan.LocalFile=file.FileName;
                    }
                    plan.Pick=key;item.Describe();
                });
                V.Name((MenuItem)menu.Items[menu.Items.Count-1],"provider-pick-"+key,label);
            }
            menu.IsOpen=true;
        }
        bool SelectInstallSources(InstallPlan[] plans,bool inspect=false){
            var w=new Sheet(this,inspect?"Источники установки":"Установить программы?",inspect?
                "Проверьте доступность файлов и каталогов. Выбор источника в этом окне действует только для проверки. Установка не запустится.":
                "Проверьте список и источники. Продолжая, вы принимаете условия издателей.",true);
            var lines=new List<InstallLine>();
            foreach(var p in plans){
                var item=new InstallLine{Plan=p,Source=OneLine("",13,"Accent",true),Hint=V.Text("",12,"Muted"),State=V.Text("",12,"Good",true)};
                lines.Add(item);
                var row=V.Grid(-1,0);row.Margin=V.M(12,12);
                item.Hint.Margin=V.M(3,0);item.State.Margin=V.M(5,0);
                var content=V.Stack(V.Text(p.App.Name,14,"Ink",true),item.Hint,item.State);
                content.Margin=new Thickness(0,0,14,0);V.At(row,content);
                if(p.Choices().Skip(1).Any()){
                    var choice=V.Grid(-1,22);
                    V.At(choice,item.Source);V.At(choice,V.Icon("\uE70D",11,"Accent"),1);
                    item.Button=V.Flat(choice,()=>ChooseProvider(w,item),"Источник");
                    item.Button.Padding=new Thickness(8,6,2,6);item.Button.VerticalAlignment=VerticalAlignment.Center;
                    V.At(row,item.Button,1);
                }else{item.Source.Margin=new Thickness(5,0,7,0);V.At(row,item.Source,1);}
                item.Describe();
                w.Body.Children.Add(V.Rule());w.Body.Children.Add(row);
            }
            var color=inspect?null:OfferColor(w,plans);
            var cancel=new CancellationTokenSource();
            var check=V.Btn("Проверить источники",()=>{});
            V.Name(check,"sources-check","Проверить доступность выбранных источников");
            check.ToolTip="Проверим доступ к файлу или наличие пакета в каталоге. Установка не запустится.";
            check.Margin=new Thickness(0,0,6,0);w.Actions.Children.Add(check);
            w.ActionButton(inspect?"Закрыть":"Отмена",false,false).IsCancel=true;
            var confirm=inspect?null:w.ActionButton("Установить",true,true);
            if(confirm!=null)V.Name(confirm,"sources-accept","Установить выбранные программы");
            w.Closed+=(s,e)=>cancel.Cancel();
            check.Click+=async(s,e)=>{
                check.IsEnabled=false;if(confirm!=null)confirm.IsEnabled=false;check.Content="Проверяем…";
                foreach(var line in lines){
                    if(line.Button!=null)line.Button.IsEnabled=false;
                    line.Show("Проверяем…",false);line.State.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
                }
                var ct=cancel.Token;
                using(var slots=new SemaphoreSlim(3)){
                    try{
                        await Task.WhenAll(lines.Select(async line=>{
                            try{
                                await slots.WaitAsync(ct);
                                try{
                                    string label=await Task.Run(()=>line.Plan.Probe(ct),ct);
                                    if(!ct.IsCancellationRequested)line.Show(label,false);
                                }finally{slots.Release();}
                            }catch(OperationCanceledException){}
                            catch(Exception ex){
                                if(!ct.IsCancellationRequested){
                                    string detail=ex.GetBaseException().Message;
                                    line.Show(ex is System.Net.WebException?"Нет доступа к источнику":ex is IOException||ex is TimeoutException?ex.Message:"Проверка не удалась",true);
                                    line.State.ToolTip=detail;
                                }
                            }
                        }));
                    }finally{
                        if(!ct.IsCancellationRequested){
                            check.IsEnabled=true;if(confirm!=null)confirm.IsEnabled=true;check.Content="Проверить снова";
                            foreach(var line in lines)if(line.Button!=null)line.Button.IsEnabled=true;
                        }
                    }
                }
            };
            bool confirmed=w.ShowDialog()==true;
            if(!inspect)installTone=confirmed&&color!=null&&Marked(color)?programTone:null;
            return confirmed;
        }
    }
}

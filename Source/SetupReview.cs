using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        async void FromGitHub(){
            var w=new Sheet(this,"Набор с GitHub","Вставьте ссылку на публичный файл JSON. После загрузки вы увидите список настроек и программ.",true);
            var input=new TextBox{MaxLength=2048,Padding=new Thickness(9,7,9,7),ToolTip="Ссылка на страницу файла GitHub или на raw.githubusercontent.com"};
            V.Name(input,"setup-url","Ссылка на набор GitHub");w.Body.Children.Add(input);
            var sample=V.Text("https://github.com/owner/repo/blob/main/setup.json",12,"Muted");sample.Margin=V.M(6,0);w.Body.Children.Add(sample);
            var help=V.Text("Чтобы поделиться своим набором, откройте «Мой набор», нажмите «Экспорт…» и разместите JSON в репозитории.",13,"Muted");help.Margin=V.M(12,0);w.Body.Children.Add(help);
            w.ActionButton("Отмена",false,false).IsCancel=true;
            var open=w.ActionButton("Загрузить",true,true);open.IsEnabled=false;open.IsDefault=true;
            input.TextChanged+=(s,e)=>open.IsEnabled=!String.IsNullOrWhiteSpace(input.Text);
            w.ContentRendered+=(s,e)=>input.Focus();
            if(w.ShowDialog()!=true)return;
            string url=input.Text;
            SetupSet result=null;
            busy=true;EnableControls(false);SetStatus("Загрузка набора с GitHub…","Accent");
            try{result=await Task.Run(()=>SetupSet.Fetch(url));}
            catch(Exception e){Error("Набор с GitHub",e);}
            finally{busy=false;EnableControls(true);}
            if(result!=null){messageBar.Visibility=Visibility.Collapsed;Review(result);}
        }
        void Review(SetupSet preset,bool edit=false){
            var tray=preset.Programs.Length!=0||edit?DirectInstall.ReadPrograms():new TrayInfo[0];
            ReviewAt(preset,edit,tray);
        }
        void ReviewAt(SetupSet preset,bool edit,TrayInfo[] programs){
            var w=new Sheet(this,edit?"Мой набор":preset.Name,edit?
                "Отметьте настройки и программы для этого или другого компьютера. Сохранить набор можно без применения.":
                "Оставьте галочки у нужных пунктов. Уже настроенные параметры и установленные программы будут пропущены.",true);
            var chosen=new Dictionary<string,CheckBox>();var apps=new Dictionary<string,CheckBox>();
            var changes=new Dictionary<Feature,CheckBox>();var installs=new Dictionary<TrayInfo,CheckBox>();
            var providers=new Dictionary<TrayInfo,InstallPlan>();
            Action<string> header=title=>{var t=V.Text(title,15,"Ink",true);t.Margin=V.M(9,8);w.Body.Children.Add(t);};
            Func<string,string,string,bool,bool,CheckBox> add=(id,name,desc,value,enabled)=>{
                var subtitle=V.Text(desc,12,"Muted");subtitle.Margin=V.M(2,0);
                var fields=V.Stack(V.Text(name,14,"Ink",true),subtitle);fields.Margin=new Thickness(5,0,9,0);
                var c=Choice("",value);c.Content=fields;c.Margin=V.M(9,9);c.IsEnabled=enabled;
                c.HorizontalContentAlignment=HorizontalAlignment.Stretch;c.ToolTip=desc;ToolTipService.SetShowOnDisabled(c,true);
                w.Body.Children.Add(V.Rule());V.Name(c,"setup-"+id,name);
                if(enabled)w.Body.Children.Add(c);
                else{
                    c.Content=null;
                    bool done=desc.StartsWith("Уже ",StringComparison.Ordinal);
                    var state=V.Grid(24,-1);state.Margin=V.M(9,9);
                    V.At(state,V.Icon(done?"\uE73E":"\uE946",16,done?"Good":"Muted"));
                    V.At(state,fields,1);V.Name(state,"setup-state-"+id,name+" · "+desc);w.Body.Children.Add(state);
                }
                return c;
            };
            if(edit||preset.Settings.Length>0)header("Настройки Windows");
            foreach(string id in edit?SetupSet.Allowed:preset.Settings){
                var item=Item(id);
                bool on=false;string error=null;
                if(item.MinBuild>Platform.Build)error="Недоступно в этой версии Windows";
                else if(item.Read==null||item.Write==null||!BulkSafe(item,false))error="Настраивается только в своём разделе";
                else try{on=item.Read();}catch(Exception e){error=e.GetBaseException().Message;}
                bool needed=error==null&&!on;
                var c=add(id,item.Title,error??((on?"Уже включено  ·  ":"")+item.Detail),
                    preset.Settings.Contains(id)&&(edit||needed),edit||needed);
                chosen[id]=c;if(needed)changes.Add(item,c);
            }
            if(edit||preset.Programs.Length>0)header("Программы");
            bool winget=programs.Length!=0&&Packages.HasWinGet();
            foreach(var info in programs.Where(i=>edit||preset.Programs.Contains(i.App.Id))
                .OrderBy(x=>x.App.Id=="translate"?0:x.App.Id=="beam"?1:SuggestedProgram(x.App.Id)?2:3)){
                var app=info.App;bool needed=Selectable(info);
                var provider=new InstallPlan(app,winget);providers[info]=provider;
                string detail=needed?provider.Caption+"  ·  "+provider.Hint:
                    IntegratedBar(info)?"Настраивается в разделе «Оформление»":"Уже установлено  ·  "+app.Description;
                var c=add(app.Id,app.Name,detail,preset.Programs.Contains(app.Id)&&(edit||needed),edit||needed);
                apps.Add(app.Id,c);if(needed)installs.Add(info,c);
            }
            if(installs.Count>0){
                var hint=V.Text("При установке вы принимаете условия выбранных издателей. Некоторые программы запросят подключение к интернету или разрешение Windows.",12,"Muted");
                hint.Margin=V.M(12,0);w.Body.Children.Add(hint);
            }
            Func<SetupSet> selection=()=>new SetupSet("Мой набор",chosen.Where(p=>Marked(p.Value)).Select(p=>p.Key).ToArray(),
                apps.Where(p=>Marked(p.Value)).Select(p=>p.Key).ToArray());
            Button export=null,save=null;
            if(edit){
                export=V.Btn("Экспорт…",()=>{
                    var dlg=new Microsoft.Win32.SaveFileDialog{Title="Экспорт набора",Filter="Набор JSON|*.json",FileName="setup.json",AddExtension=true};
                    if(dlg.ShowDialog(w)!=true)return;
                    try{selection().Save(dlg.FileName);export.Content="Экспортировано";}catch(Exception e){Sheet.Report(w,"Экспорт набора",e.Message);}
                });
                export.ToolTip="Сохранить JSON, чтобы перенести набор на другой компьютер или разместить на GitHub.";
                V.Name(export,"setup-export","Экспортировать набор JSON");w.Actions.Children.Add(export);
                save=V.Btn("Сохранить",()=>{
                    try{selection().Save(SetupSet.Mine);w.DialogResult=false;Render(true);SetStatus("Мой набор сохранён на этом компьютере.");}
                    catch(Exception e){Sheet.Report(w,"Сохранение набора",e.Message);}
                });
                V.Name(save,"setup-save","Сохранить мой набор без применения");save.Margin=new Thickness(7,0,0,0);w.Actions.Children.Add(save);
            }
            w.ActionButton("Закрыть",false,false).IsCancel=true;
            var go=w.ActionButton("Применить",true,true);V.Name(go,"setup-apply","Применить настройки и установить программы");
            Action update=()=>{
                int n=changes.Values.Count(Marked)+installs.Values.Count(Marked);
                go.IsEnabled=n>0;go.Content=n>0?"Применить ("+n+")":(changes.Count+installs.Count==0?"Всё настроено":"Применить");
                if(edit)save.IsEnabled=export.IsEnabled=chosen.Values.Any(Marked)||apps.Values.Any(Marked);
            };
            foreach(var c in chosen.Values.Concat(apps.Values))V.OnCheck(c,update);
            update();
            if(w.ShowDialog()!=true)return;
            var selected=changes.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            var install=installs.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            RunAction(edit?"Мой набор":preset.Name,async()=>{
                var log=new List<string>();bool partial=false;int success=0;
                foreach(var f in selected){
                    SetStatus(f.Title+"…","Accent");
                    try{
                        await Task.Run(()=>{
                            if(!f.Read())f.Write(true);
                            if(!f.Read())throw new IOException("Windows не подтвердила изменение.");
                        });
                        pending.Remove(f.Id);log.Add(f.Title+" · включено");success++;
                    }catch(Exception e){partial=true;log.Add(f.Title+" · "+e.GetBaseException().Message);}
                }
                string title=selected.Length==0?"":"Настроено "+success+" из "+selected.Length;
                if(install.Length>0){
                    var result=await ExecutePrograms(install,install.Select(x=>providers[x]).ToArray(),null);
                    partial|=result.Partial;log.Add(result.Detail);title+=(title.Length==0?"":"  ·  ")+result.Short;
                }
                return new Outcome(String.Join("\r\n",log),title,partial){Partial=partial};
            });
        }
    }
}

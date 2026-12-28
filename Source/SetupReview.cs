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
            var w=new Sheet(this,L.T("Набор с GitHub"),L.T("Вставьте ссылку на публичный файл JSON. После загрузки вы увидите список настроек и программ."),true);
            var input=new TextBox{MaxLength=2048,Padding=new Thickness(9,7,9,7),ToolTip=L.T("Ссылка на страницу файла GitHub или на raw.githubusercontent.com")};
            V.Name(input,"setup-url",L.T("Ссылка на набор GitHub"));w.Body.Children.Add(input);
            var sample=V.Text("https://github.com/owner/repo/blob/main/setup.json",12,"Muted");sample.Margin=V.M(6,0);w.Body.Children.Add(sample);
            var help=V.Text(L.T("Чтобы поделиться своим набором, откройте «Мой набор», нажмите «Экспорт…» и разместите JSON в репозитории."),13,"Muted");help.Margin=V.M(12,0);w.Body.Children.Add(help);
            w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var open=w.ActionButton(L.T("Загрузить"),true,true);open.IsEnabled=false;open.IsDefault=true;
            input.TextChanged+=(s,e)=>open.IsEnabled=!String.IsNullOrWhiteSpace(input.Text);
            w.ContentRendered+=(s,e)=>input.Focus();
            if(w.ShowDialog()!=true)return;
            string url=input.Text;
            SetupSet result=null;
            busy=true;EnableControls(false);SetStatus(L.T("Загрузка набора с GitHub…"),"Accent");
            try{result=await Task.Run(()=>SetupSet.Fetch(url));}
            catch(Exception e){Error(L.T("Набор с GitHub"),e);}
            finally{busy=false;EnableControls(true);}
            if(result!=null){messageBar.Visibility=Visibility.Collapsed;Review(result);}
        }
        async void Review(SetupSet preset,bool edit=false){
            if(busy)return;
            var tray=new TrayInfo[0];
            if(preset.Programs.Length!=0||edit){
                try{
                    busy=true;EnableControls(false);
                    SetStatus(L.S("Сверяем программы и параметры…","Checking apps and settings…","正在核对应用和设置…"));
                    tray=await Sta(()=>DirectInstall.ReadPrograms());
                    messageBar.Visibility=Visibility.Collapsed;
                }catch(Exception e){Error(L.T("Мой набор"),e);return;}
                finally{busy=false;EnableControls(true);}
            }
            try{ReviewAt(preset,edit,tray);}catch(Exception e){Error(L.T("Мой набор"),e);}
        }
        void ReviewAt(SetupSet preset,bool edit,TrayInfo[] programs){
            var w=new Sheet(this,edit?L.T("Мой набор"):preset.Name,edit?
                L.T("Выберите программы и настройки. «Сохранить» запомнит список на этом ПК, «Экспорт» запишет его в файл. Обе команды оставят Windows без изменений."):
                L.T("Оставьте галочки у нужных пунктов. Уже настроенные параметры и установленные программы будут пропущены."),true);
            var chosen=new Dictionary<string,CheckBox>();var apps=new Dictionary<string,CheckBox>();
            var changes=new Dictionary<Feature,CheckBox>();var installs=new Dictionary<TrayInfo,CheckBox>();
            var providers=new Dictionary<TrayInfo,InstallPlan>();
            Action<string> header=title=>{var t=V.Text(title,15,"Ink",true);t.Margin=V.M(9,8);w.Body.Children.Add(t);};
            Func<string,string,string,bool,bool,bool,CheckBox> add=(id,name,desc,value,enabled,done)=>{
                var subtitle=V.Text(desc,12,"Muted");subtitle.Margin=V.M(2,0);
                var fields=V.Stack(V.Text(name,14,"Ink",true),subtitle);fields.Margin=new Thickness(5,0,9,0);
                var c=Choice("",value);c.Content=fields;c.Margin=V.M(9,9);c.IsEnabled=enabled;
                c.HorizontalContentAlignment=HorizontalAlignment.Stretch;c.ToolTip=desc;ToolTipService.SetShowOnDisabled(c,true);
                w.Body.Children.Add(V.Rule());V.Name(c,"setup-"+id,name);
                if(enabled)w.Body.Children.Add(c);
                else{
                    c.Content=null;
                    var state=V.Grid(24,-1);state.Margin=V.M(9,9);
                    V.At(state,V.Icon(done?"\uE73E":"\uE946",16,done?"Good":"Muted"));
                    V.At(state,fields,1);V.Name(state,"setup-state-"+id,name+" · "+desc);w.Body.Children.Add(state);
                }
                return c;
            };
            var settings=(edit?SetupSet.Allowed:preset.Settings).Select(Item).Where(x=>x.Available).ToArray();
            // Retain foreign options in a saved set without offering to run them on this PC.
            var skipped=preset.Settings.Where(id=>!Item(id).Available).ToArray();
            if(skipped.Length>0)w.Body.Children.Add(SkippedOptions(skipped));
            if(settings.Length>0)header(L.T("Настройки Windows"));
            foreach(var item in settings){
                string id=item.Id;
                bool on=false;string error=null;
                if(item.Read==null||item.Write==null||!BulkSafe(item,false))error=L.T("Настраивается только в своём разделе");
                else try{on=item.Read();}catch(Exception e){error=e.GetBaseException().Message;}
                bool needed=error==null&&!on;
                var c=add(id,item.Title,error??((on?L.T("Уже включено  ·  "):"")+item.Detail),
                    preset.Settings.Contains(id)&&(edit||needed),edit||needed,error==null&&on);
                chosen[id]=c;if(needed)changes.Add(item,c);
            }
            if(edit||preset.Programs.Length>0)header(L.T("Программы"));
            bool winget=programs.Length!=0&&Packages.HasWinGet();
            foreach(var info in programs.Where(i=>edit||preset.Programs.Contains(i.App.Id))
                .OrderBy(x=>x.App.Id=="translate"?0:x.App.Id=="beam"?1:SuggestedProgram(x.App.Id)?2:3)){
                var app=info.App;bool needed=Selectable(info);
                var provider=new InstallPlan(app,winget);providers[info]=provider;
                string detail=needed?provider.Caption+"  ·  "+provider.Hint:
                    L.T("Уже установлено  ·  ")+app.Description;
                var c=add(app.Id,app.Name,detail,preset.Programs.Contains(app.Id)&&(edit||needed),edit||needed,!needed);
                apps.Add(app.Id,c);if(needed)installs.Add(info,c);
            }
            if(installs.Count>0){
                var hint=V.Text(L.T("При установке вы принимаете условия выбранных издателей. Некоторые программы запросят подключение к интернету или разрешение Windows."),12,"Muted");
                hint.Margin=V.M(12,0);w.Body.Children.Add(hint);
            }
            Func<SetupSet> selection=()=>new SetupSet(L.T("Мой набор"),chosen.Where(p=>Marked(p.Value)).Select(p=>p.Key).Concat(skipped).ToArray(),
                apps.Where(p=>Marked(p.Value)).Select(p=>p.Key).ToArray());
            Button export=null,save=null;
            if(edit){
                export=V.Btn(L.T("Экспорт…"),()=>{
                    var dlg=new Microsoft.Win32.SaveFileDialog{Title=L.T("Экспорт набора"),Filter=L.T("Набор JSON|*.json"),FileName="setup.json",AddExtension=true};
                    if(dlg.ShowDialog(w)!=true)return;
                    try{selection().Save(dlg.FileName);export.Content=L.T("Экспортировано");}catch(Exception e){Sheet.Report(w,L.T("Экспорт набора"),e.Message);}
                });
                export.ToolTip=L.T("Сохранить JSON, чтобы перенести набор на другой компьютер или разместить на GitHub.");
                V.Name(export,"setup-export",L.T("Экспортировать набор JSON"));w.Actions.Children.Add(export);
                save=V.Btn(L.T("Сохранить"),()=>{
                    try{selection().Save(SetupSet.Mine);w.DialogResult=false;Render(true);SetStatus(L.T("Мой набор сохранён на этом компьютере."));}
                    catch(Exception e){Sheet.Report(w,L.T("Сохранение набора"),e.Message);}
                });
                V.Name(save,"setup-save",L.T("Сохранить мой набор без применения"));save.Margin=new Thickness(7,0,0,0);w.Actions.Children.Add(save);
            }
            w.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;
            var go=w.ActionButton(L.T("Применить"),true,true);V.Name(go,"setup-apply",L.T("Применить настройки и установить программы"));
            if(skipped.Length!=0&&changes.Count+installs.Count==0)go.Visibility=Visibility.Collapsed;
            Action update=()=>{
                int n=changes.Values.Count(Marked)+installs.Values.Count(Marked);
                go.IsEnabled=n>0;go.Content=n>0?L.T("Применить (")+n+")":(changes.Count+installs.Count==0?L.T("Всё настроено"):L.T("Применить"));
                if(edit)save.IsEnabled=export.IsEnabled=skipped.Length>0||chosen.Values.Any(Marked)||apps.Values.Any(Marked);
            };
            foreach(var c in chosen.Values.Concat(apps.Values))V.OnCheck(c,update);
            update();
            if(w.ShowDialog()!=true)return;
            var selected=changes.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            var install=installs.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            RunAction(edit?L.T("Мой набор"):preset.Name,async()=>{
                var log=new List<string>();bool partial=false;int success=0;
                foreach(var f in selected){
                    SetStatus(f.Title+"…","Accent");
                    try{
                        await Task.Run(()=>{
                            if(!f.Read())f.Write(true);
                            if(!f.Read())throw new IOException(L.T("Windows не подтвердила изменение."));
                        });
                        pending.Remove(f.Id);log.Add(f.Title+L.T(" · включено"));success++;
                    }catch(Exception e){partial=true;log.Add(f.Title+" · "+e.GetBaseException().Message);}
                }
                string title=selected.Length==0?"":L.T("Настроено ")+success+L.T(" из ")+selected.Length;
                if(install.Length>0){
                    var result=await ExecutePrograms(install,install.Select(x=>providers[x]).ToArray(),null);
                    partial|=result.Partial;log.Add(result.Detail);title+=(title.Length==0?"":"  ·  ")+result.Short;
                }
                return new Outcome(String.Join("\r\n",log),title,partial){Partial=partial};
            });
        }
    }
}

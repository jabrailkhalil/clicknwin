using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal sealed class StartupRequest {
        internal StartupCandidate App;
        internal StartupRow Resume;
    }
    internal sealed class StartupPreview : List<StartupRequest> {
        internal int AlreadyRunningAtLogin;
    }
    internal static partial class StartupList {
        static bool SameTarget(StartupRow row,StartupCandidate app){
            return row.Group!="Known" && String.Equals(row.Path,app.Target,StringComparison.OrdinalIgnoreCase);
        }
        static bool CanResume(StartupRow row,StartupCandidate app){
            if(row.On||row.NeedsAdmin||!row.Personal||!row.Editable)return false;
            if(row.Group=="StartupFolder")return row.ShortcutArguments==app.Arguments;
            if(row.Group!="Run")return false;
            var expected=Platform.Quote(app.Target)+(app.Arguments.Length==0?"":" "+app.Arguments);
            return row.Identity==expected || (app.Arguments.Length==0 && row.Identity==app.Target);
        }
        internal static StartupPreview PlanDrop(string[] paths,StartupRow[] inventory,List<string> notes){
            var requests=new StartupPreview();
            foreach(string path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
                try{
                    var app=InspectCandidate(path);
                    var rows=inventory.Where(x=>SameTarget(x,app)).ToArray();
                    if(rows.Any(x=>x.On)){
                        requests.AlreadyRunningAtLogin++;
                        notes.Add(app.FileName+" · "+L.T("Автозапуск уже настроен."));continue;
                    }
                    if(requests.Any(x=>String.Equals(x.App.Target,app.Target,StringComparison.OrdinalIgnoreCase))){
                        notes.Add(app.FileName+" · "+L.T("Повтор в списке."));continue;
                    }
                    var resume=rows.FirstOrDefault(x=>CanResume(x,app));
                    if(resume==null && rows.Length!=0){
                        notes.Add(app.FileName+" · "+L.T("Для этой программы уже есть другая запись. Проверьте её в списке."));continue;
                    }
                    if(resume==null && (File.Exists(app.Destination)||requests.Any(x=>x.Resume==null &&
                            String.Equals(x.App.FileName,app.FileName,StringComparison.OrdinalIgnoreCase)))){
                        notes.Add(app.FileName+" · "+L.T("Имя ярлыка уже занято."));continue;
                    }
                    requests.Add(new StartupRequest{App=app,Resume=resume});
                }catch(Exception e){notes.Add(Path.GetFileName(path)+" · "+e.GetBaseException().Message);}
            }
            return requests;
        }
        static StartupRow FindPersonal(string group,string entry,StartupCandidate app){
            var rows=new List<StartupRow>();
            if(group=="StartupFolder")Shortcuts(rows,Folder,User);
            else RegistryItems(rows,User,false);
            var row=rows.SingleOrDefault(x=>x.Entry==entry&&SameTarget(x,app));
            if(row==null||!row.Editable||group=="StartupFolder"&&row.ShortcutArguments!=app.Arguments)
                throw new IOException(L.T("Запись изменилась. Обновите список."));
            return row;
        }
        // Run only after the user approves the individual paths and arguments shown in the sheet.
        internal static string ConfirmStartup(StartupRequest request,string group,StartupRow[] latest){
            var app=request.App;
            var existing=request.Resume;
            var match=latest.Where(x=>SameTarget(x,app)).ToArray();
            if(match.Any(x=>x.On))return app.FileName+" · "+L.T("Автозапуск уже настроен.");
            if(existing!=null){
                if(!match.Any(x=>x.Group==existing.Group && x.Entry==existing.Entry && x.Identity==existing.Identity && CanResume(x,app)))
                    throw new IOException(L.T("Запись изменилась. Обновите список."));
                Change(existing,true);
                if(!FindPersonal(existing.Group,existing.Entry,app).On)throw new IOException(L.T("Windows не подтвердила запуск."));
            }else{
                if(match.Length!=0)throw new IOException(L.T("Запись изменилась. Обновите список."));
                string result=AddApp(app,group);
                if(group=="Scheduler")return result;
                var entry=group=="StartupFolder"?app.FileName:Path.GetFileNameWithoutExtension(app.FileName);
                var actual=FindPersonal(group,entry,app);
                // Windows may remember a disabled approval flag even after the previous link was deleted.
                if(!actual.On){
                    if(!CanResume(actual,app))throw new IOException(L.T("Запись изменилась. Обновите список."));
                    Change(actual,true);
                    if(!FindPersonal(group,entry,app).On)throw new IOException(L.T("Windows не подтвердила запуск."));
                }
            }
            return app.FileName+" · "+L.T("Автозапуск включён.");
        }
    }

    internal partial class Shell {
        void EnableStartupDrop(FrameworkElement area,bool tab){
            area.AllowDrop=tab;
            Border highlight=null;
            if(!tab){
                highlight=V.Box(null,"Selected",10,0);
                highlight.IsHitTestVisible=false;highlight.Visibility=Visibility.Collapsed;
                highlight.BorderThickness=new Thickness(2);highlight.Margin=new Thickness(12);
                highlight.SetResourceReference(Border.BorderBrushProperty,"Accent");
                Grid.SetRowSpan(highlight,3);Panel.SetZIndex(highlight,5);V.At(main,highlight);
            }
            Action<bool> draw=on=>{
                if(tab){
                    if(on)((Button)area).SetResourceReference(Control.BackgroundProperty,"Selected");
                    else UpdateNav();
                }else highlight.Visibility=on?Visibility.Visible:Visibility.Collapsed;
            };
            DragEventHandler preview=(s,e)=>{
                if(!tab&&SpaceVisible)return;
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                bool ok=!busy && (tab || page=="startup" && String.IsNullOrWhiteSpace(search.Text)) &&
                    (e.AllowedEffects&DragDropEffects.Copy)!=0;
                draw(ok);e.Effects=ok?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
            };
            area.PreviewDragEnter+=preview;area.PreviewDragOver+=preview;
            area.PreviewDragLeave+=(s,e)=>draw(false);
            area.PreviewDrop+=(s,e)=>{
                if(!tab&&SpaceVisible)return;
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                preview(s,e);draw(false);
                if(e.Effects!=DragDropEffects.Copy)return;
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files==null||files.Length==0)return;
                // End Explorer's drag transaction before loading shortcuts on the STA.
                Dispatcher.BeginInvoke(new Action(()=>{
                    if(!busy && IsLoaded)AddStartup(files,true);
                }));
            };
        }
        void AddStartup(string[] paths,bool dropped=false){
            if(busy)return;
            CancelInspection();
            preparingStartup=true;
            try{if(page!="startup" || search.Text.Length>0)Go("startup");}
            finally{preparingStartup=false;}
            RunAction(L.T("Добавление в автозагрузку"),async()=>{
                var notes=new List<string>();
                var requests=await Sta(()=>StartupList.PlanDrop(paths,StartupList.Read(),notes));
                startups=null;
                if(requests.Count==0){
                    string text=String.Join(Environment.NewLine,notes);
                    bool alreadyOn=notes.Count>0 && notes.Count==requests.AlreadyRunningAtLogin;
                    return new Outcome(text,notes.FirstOrDefault(),notes.Count>1){Partial=!alreadyOn};
                }
                var w=new Sheet(this,L.T("Запускать при входе в Windows?"),
                    L.T("Проверьте программы и аргументы. Исходные файлы останутся на месте."),true);
                string target="StartupFolder";
                if(!dropped && requests.Any(x=>x.Resume==null)){
                    var destinations=new WrapPanel{Margin=V.M(0,8)};
                    string[] titles={L.T("Папка автозагрузки"),L.T("Реестр"),L.T("Планировщик")};
                    int index=0;
                    foreach(string id in new[]{"StartupFolder","Run","Scheduler"}){
                        var key=id;string caption=titles[index++];
                        var choice=new RadioButton{Content=V.Text(caption,13),GroupName="source",IsChecked=key==target,Margin=new Thickness(0,6,16,6)};
                        choice.Checked+=(s,e)=>target=key;V.Name(choice,"startup-add-"+id,caption);destinations.Children.Add(choice);
                    }
                    w.Body.Children.Add(destinations);
                }
                var checks=new Dictionary<StartupRequest,CheckBox>();
                foreach(var request in requests){
                    var app=request.App;
                    string title=Path.GetFileNameWithoutExtension(app.FileName);
                    string cmd=Platform.Quote(app.Target)+(app.Arguments.Length==0?"":" "+app.Arguments);
                    var label=V.Text(title,14,"Ink",true);
                    var path=V.Text(cmd,13,"Muted");path.Margin=V.M(3,0);
                    var content=V.Stack(label,path);
                    if(request.Resume!=null)content.Children.Add(V.Text(L.T("Включить существующую запись")+" · "+request.Resume.Source,12,"Accent"));
                    var c=Choice("",true);c.Content=content;c.Margin=V.M(10,10);
                    c.HorizontalContentAlignment=HorizontalAlignment.Stretch;V.Name(c,"startup-file-"+checks.Count,title+" · "+cmd);
                    checks[request]=c;w.Body.Children.Add(V.Rule());w.Body.Children.Add(c);
                }
                if(notes.Count>0)w.Body.Children.Add(V.Text(String.Join("\r\n",notes),13,"Muted"));
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
                var apply=w.ActionButton(L.T("Включить"),true,true);V.Name(apply,"startup-confirm",L.T("Включить выбранные программы при входе"));
                foreach(var check in checks.Values)V.OnCheck(check,()=>apply.IsEnabled=checks.Values.Any(Marked));
                if(w.ShowDialog()!=true)return null;
                var selected=requests.Where(r=>Marked(checks[r])).ToArray();
                var latest=await Sta(StartupList.Read);
                int done=0;
                var errors=new List<string>();
                foreach(var request in selected){
                    try{notes.Add(await Sta(()=>StartupList.ConfirmStartup(request,target,latest)));done++;}
                    catch(Exception ex){errors.Add(request.App.FileName+" · "+ex.GetBaseException().Message);}
                }
                onlyOn=false;startupSearch="";scroll.ScrollToTop();
                var status=done==1 && errors.Count==0?notes.Last():L.T("Включено ")+done+L.T(" из ")+selected.Length;
                return new Outcome(String.Join("\r\n",notes.Concat(errors)),status,errors.Count!=0){Partial=errors.Count!=0};
            });
        }
    }
}

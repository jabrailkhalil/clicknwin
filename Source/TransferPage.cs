using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        static string ValueSlot(string id){return id.StartsWith("key:")?"key":id.StartsWith("color:")?"color":id.Split(':')[1];}
        static string TransferGroup(string item){
            if(item.StartsWith("remove:"))return L.S("Удаление приложений Windows","Remove Windows apps","删除 Windows 应用");
            if(item.StartsWith("msstore:"))return "Microsoft Store";
            if(item.StartsWith("package:"))return "WinGet";
            if(item.StartsWith("app:"))return L.T("Программы");
            if(item.StartsWith("key:")||Transfer.Modules.Contains(ValueSlot(item))||TrayApp.All.Any(a=>a.Id==ValueSlot(item)))return L.T("Автозагрузка");
            return L.S("Настройки Windows","Windows settings","Windows 设置");
        }
        string TransferCaption(string token){
            var parts=token.Split(':');string id=parts[1];
            switch(parts[0]){
                case "key":return KeyHeading+" · "+KeyLabel(Int32.Parse(id));
                case "color":return SelectionColors.Title+" · "+SelectionColors.Label(Int32.Parse(id));
                case "app":return id==PackageShelf.Light?"Xynapse Light":id==PackageShelf.Ide?"Xynapse":ProgramProfiles.CatalogApps().Single(a=>a.Id==id).Name;
                case "msstore":return PackageShelf.ById(token).Name;
                case "package":var product=PackageShelf.ById(id);return product==null?id:product.Name+"  ·  "+id;
                case "remove":return L.T(WindowsTools.Builtins[id])+"  ·  "+id;
            }
            string text=Transfer.Tweaks.Contains(id)?Item(id).Title:id=="login"?Brand.DisplayName:id=="index"?ServiceLogin.IndexTitle:
                id=="music"?L.T("Музыка на панели задач"):id=="glass"?TaskbarEngine.Title:id=="wheel"?WheelLabel:TrayApp.ById(id).Name;
            return text+"  ·  "+(parts[0]=="on"?L.T("Включено"):L.T("Выключено"));
        }
        static string TransferInfo{get{return L.S("Профиль Windows","Windows profile","Windows 配置");}}
        // Keep both rows aligned. At narrow widths (or with long translations)
        // the actions wrap below the label instead of squeezing it away.
        sealed class HomeActions : Panel {
            readonly TextBlock heading;
            readonly WrapPanel actions=new WrapPanel();
            bool stacked;
            internal HomeActions(string label,params Button[] commands){
                heading=V.Text(label,14,"Ink",true);
                Children.Add(heading);Children.Add(actions);
                foreach(var command in commands){
                    command.MinHeight=30;
                    if(Double.IsNaN(command.Width))command.Padding=new Thickness(12,5,12,5);
                    else command.Width=command.Height=30;
                    command.Margin=new Thickness(7,3,0,3);
                    actions.Children.Add(command);
                }
            }
            protected override Size MeasureOverride(Size available){
                var room=new Size(available.Width,Double.PositiveInfinity);
                heading.Measure(room);actions.Measure(room);
                var title=heading.DesiredSize;var tools=actions.DesiredSize;
                stacked=title.Width+tools.Width+12>available.Width||tools.Height>44;
                return stacked?new Size(Math.Max(title.Width,tools.Width),title.Height+tools.Height+7):
                    new Size(title.Width+tools.Width+12,Math.Max(title.Height,tools.Height));
            }
            protected override Size ArrangeOverride(Size size){
                if(stacked){
                    heading.Arrange(new Rect(0,3,size.Width,heading.DesiredSize.Height));
                    actions.Arrange(new Rect(-7,heading.DesiredSize.Height+7,size.Width+7,actions.DesiredSize.Height));
                }else{
                    double width=actions.DesiredSize.Width;
                    heading.Arrange(new Rect(0,0,Math.Max(0,size.Width-width-12),size.Height));
                    actions.Arrange(new Rect(size.Width-width,0,width,size.Height));
                }
                return size;
            }
        }
        void TransferBar(StackPanel parent){
            var settings=V.Btn(L.T("Сохранить настройки"),ExportSettings);
            var write=V.Btn(L.T("Полный профиль…"),()=>TransferDialog(null));
            var read=V.Btn(L.S("Импорт","Import","导入"),()=>{
                string path=FileChoice(Transfer.Title,L.T("Набор JSON|*.json"));if(path!=null)TransferDialog(path);
            });
            var last=V.IconButton("\uE7A7",L.S("Вернуть настройки до импорта","Review settings before last import","查看上次导入前的设置"),()=>TransferDialog(Transfer.Rollback));
            last.Visibility=File.Exists(Transfer.Rollback)?Visibility.Visible:Visibility.Collapsed;
            V.Name(read,"transfer-load",Transfer.Title);V.Name(write,"transfer-save",Transfer.Title);
            V.Name(settings,"transfer-settings",L.T("Сохранить настройки"));
            var line=V.Rule();line.Margin=V.M(6,6);parent.Children.Add(line);
            parent.Children.Add(new HomeActions(Transfer.Title,settings,write,read,last));
            var detail=V.Text(L.T("Сохраните поддерживаемые настройки Windows в файл. В полный профиль можно добавить список программ для установки."),12,"Muted");
            detail.Margin=V.M(3,5);parent.Children.Add(detail);
        }
        async void ExportSettings(){
            if(busy)return;
            try{
                var dlg=new Microsoft.Win32.SaveFileDialog{Title=Transfer.Title,Filter=L.T("Набор JSON|*.json"),FileName=Brand.DisplayName+"-Settings.json",AddExtension=true};
                if(dlg.ShowDialog(this)!=true)return;
                string path=dlg.FileName;
                busy=true;EnableControls(false);
                var snap=await Sta(()=>{
                    var current=new Transfer.Snapshot();
                    current.ReadSettings();
                    Transfer.Save(path,current.Values.Values.ToArray());
                    return current;
                });
                SetStatus(L.T("Экспортировано")+" · "+snap.Values.Count+(snap.Notes.Count==0?"":" · "+L.S("Не удалось прочитать · ","Could not read · ","无法读取 · ")+String.Join(", ",snap.Notes.Take(6))));
            }catch(Exception e){Error(Transfer.Title,e);}
            finally{busy=false;EnableControls(true);}
        }
        async void TransferDialog(string path){
            if(busy)return;
            string[] requested=null;bool save=path==null;
            var snap=new Transfer.Snapshot();
            try{
                if(!save)requested=Transfer.Load(path);
                busy=true;EnableControls(false);SetStatus(L.S("Сверяем программы и параметры…","Checking apps and settings…","正在核对应用和设置…"));
                await Sta(()=>{snap.ReadProfile(requested);return true;});
                messageBar.Visibility=Visibility.Collapsed;
            }catch(Exception e){Error(Transfer.Title,e);return;}finally{busy=false;EnableControls(true);}
            try{ReviewTransfer(snap,save?snap.Options.ToArray():requested,save);}
            catch(Exception e){Error(Transfer.Title,e);}
        }
        static TextBlock SkippedOptions(string[] ids){
            var titles=ids.Select(id=>Item(id).Title).ToArray();
            var text=V.Text(L.T("Пропущено несовместимых настроек")+" · "+ids.Length,12,"Muted");
            text.ToolTip=String.Join(Environment.NewLine,titles);
            text.Margin=V.M(0,5);
            return text;
        }
        void ReviewTransfer(Transfer.Snapshot snap,string[] tokens,bool save){
            string help=save?L.S("Сохраняются настройки и названия программ без личных файлов. Отметьте ненужные приложения Windows вручную.",
                "Saves settings and app IDs without personal files. Select any unwanted Windows apps manually.","只保存设置和应用 ID，不含个人文件。手动选择要删除的 Windows 应用。"):
                L.S("Проверьте изменения. Недоступные и совпадающие пункты пропускаются. Установку и удаление подтвердите отдельно.",
                "Review changes. Unavailable or matching items are skipped. Installs and removals require confirmation.","请查看更改。跳过不支持及已匹配项。安装和卸载需另行确认。");
            var skipped=tokens.Where(t=>!Transfer.Compatible(t)).Select(ValueSlot).ToArray();
            if(skipped.Length>0)tokens=tokens.Where(Transfer.Compatible).ToArray();
            var d=new Sheet(this,Transfer.Title,help,true);
            if(skipped.Length>0)d.Body.Children.Add(SkippedOptions(skipped));
            if(snap.Notes.Count>0)d.Body.Children.Add(V.Text(L.S("Не удалось прочитать · ","Could not read · ","无法读取 · ")+String.Join(", ",snap.Notes.Take(6)),12,"Alert"));
            var choices=new Dictionary<string,CheckBox>();
            string verb=save?L.S("Сохранить","Save","保存"):L.T("Применить");
            var cancel=d.ActionButton(L.T("Отмена"),false,false);cancel.IsCancel=true;
            var yes=d.ActionButton(verb,true,true);
            Action count=()=>{int n=choices.Values.Count(Marked);yes.Content=verb+"  ·  "+n;yes.IsEnabled=n!=0;};
            foreach(var group in tokens.GroupBy(TransferGroup)){
                var line=V.Grid(-1,0);line.Margin=V.M(12,5);V.At(line,V.Text(group.Key,15,"Ink",true));
                var boxes=new List<CheckBox>();d.Body.Children.Add(line);
                bool remove=group.First().StartsWith("remove:");
                if(!remove){
                    var mark=V.Btn(L.S("Все / снять","All / none","全选 / 清空"),()=>{
                        bool on=boxes.Any(c=>!Marked(c));foreach(var c in boxes)c.IsChecked=on;
                    });mark.Padding=new Thickness(8,3,8,3);V.At(line,mark,1);
                }
                foreach(string token in group){
                    bool install=TransferOrder(token)==0;
                    string id=ValueSlot(token),old=null;bool known=snap.Values.TryGetValue(id,out old);
                    if(!save&&(install?snap.Installed.Contains(token):remove?!snap.Removable.Contains(id):known&&old==token))continue;
                    bool available=save||install||remove||known||token.StartsWith("color:")||TrayApp.All.Any(a=>a.Id==id);
                    string name=TransferCaption(token);
                    if(!save&&known){
                        string previous=TransferCaption(old),prefix=previous.Substring(0,previous.IndexOf('·')+1);
                        name=previous+"   →   "+(name.StartsWith(prefix,StringComparison.Ordinal)?name.Substring(prefix.Length).Trim():name);
                    }
                    if(!available)name+=" · "+L.S("Недоступно","Unavailable","不可用");
                    bool select=available&&!remove&&(save||!install&&id!="glass"&&id!="diagnostics-basic"&&id!="hide-widgets"&&id!="login");
                    var check=Choice(name,select);check.ToolTip=name;check.Margin=V.M(4,4);
                    check.IsEnabled=available;V.Name(check,"profile-"+token,name);
                    d.Body.Children.Add(check);
                    if(available){boxes.Add(check);choices[token]=check;V.OnCheck(check,count);}
                }
                if(boxes.Count==0)line.Visibility=Visibility.Collapsed;
            }
            if(choices.Count==0){
                yes.Visibility=Visibility.Collapsed;
                cancel.Content=L.T("Закрыть");
                d.Body.Children.Add(V.Text(L.S("Нет доступных изменений.","No changes available.","没有可应用的更改。")));
            }
            count();if(d.ShowDialog()!=true)return;
            var picked=choices.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
            if(save){
                var dlg=new Microsoft.Win32.SaveFileDialog{Title=Transfer.Title,Filter=L.T("Набор JSON|*.json"),FileName=Brand.DisplayName+"-PC.json",AddExtension=true};
                if(dlg.ShowDialog(this)!=true)return;
                Transfer.Save(dlg.FileName,picked);SetStatus(L.T("Экспортировано")+" · "+picked.Length);return;
            }
            ApplyTransfer(snap,picked);
        }
    }
}

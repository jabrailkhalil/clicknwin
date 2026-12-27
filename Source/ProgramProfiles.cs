using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clicknwin {
    // Adapted from WinUtil Invoke-WPFImpex and Update-WinUtilSelections (MIT, WinUtil-LICENSE.txt).
    // Only application identifiers are imported. Never accept commands, package sources or file paths.
    internal static class ProgramProfiles {
        [DataContract]sealed class Document {
            [DataMember(Name="clicknwin",EmitDefaultValue=false)]internal int Version;
            [DataMember(Name="programs",EmitDefaultValue=false)]internal string[] Ids;
            [DataMember(EmitDefaultValue=false)]internal string[] WPFInstall=null;
        }
        static readonly Dictionary<string,string> WinUtil=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"WPFInstallchrome","chrome"},{"WPFInstallfirefox","firefox"},{"WPFInstalledge","edge"},
            {"WPFInstalleartrumpet","ear"},{"WPFInstallopenrgb","rgb"},
            {"WPFInstalleverything","everything"}
        };
        internal static TrayApp[] CatalogApps(){return new[]{TrayApp.Find}.Concat(TrayApp.All.Where(a=>a.Id!="everything")).Concat(DirectInstall.Browsers).ToArray();}
        internal static string[] Validate(IEnumerable<string> names,bool fromWinUtil,out int skipped){
            skipped=0;var chosen=new HashSet<string>(StringComparer.Ordinal);
            var known=CatalogApps().Select(x=>x.Id).Concat(new[]{PackageShelf.Ide,PackageShelf.Light})
                .Concat(Shell.FeaturedPackages.Select(id=>"catalog:"+id)).ToArray();
            foreach(string value in names){
                if(String.IsNullOrWhiteSpace(value)||value.Length>96)throw new InvalidDataException(L.T("Недопустимая запись в списке."));
                string id=value;
                if(fromWinUtil&&!WinUtil.TryGetValue(value,out id)){skipped++;continue;}
                if(id=="ttb"){skipped++;continue;} // removed legacy tray application
                if(id=="everything")id="find";
                if(!known.Contains(id))throw new InvalidDataException(L.T("Неизвестная программа в профиле Click’n’Win."));
                chosen.Add(id);
            }
            if(chosen.Count==0)throw new InvalidDataException(L.T("В списке нет программ, поддерживаемых Click’n’Win."));
            return known.Where(chosen.Contains).ToArray();
        }
        internal static void Save(string path,string[] ids){
            int skipped;
            var document=new Document{Version=1,Ids=Validate(ids,false,out skipped)};
            using(var output=new MemoryStream()){
                new DataContractJsonSerializer(typeof(Document)).WriteObject(output,document);
                Platform.AtomicWrite(path,output.ToArray());
            }
            if(!Read(path,out skipped).SequenceEqual(document.Ids))throw new IOException(L.T("Windows не подтвердила сохранение списка."));
        }
        static T Parse<T>(string text){
            using(var input=new MemoryStream(Encoding.UTF8.GetBytes(text)))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(input);
        }
        internal static string[] Read(string path,out int skipped){
            string text;
            using(var input=File.OpenRead(path)){
                if(input.Length==0||input.Length>65536)throw new InvalidDataException(L.T("Ожидается список JSON до 64 КБ."));
                using(var reader=new StreamReader(input,Encoding.UTF8,true))text=reader.ReadToEnd().Trim();
            }
            return ReadText(text,out skipped);
        }
        internal static string[] ReadText(string text,out int skipped){
            try{
                if(text.StartsWith("[",StringComparison.Ordinal))return Validate(Parse<string[]>(text),true,out skipped);
                if(text.StartsWith("\"",StringComparison.Ordinal))return Validate(new[]{Parse<string>(text)},true,out skipped);
                if(text.StartsWith("{",StringComparison.Ordinal)){
                    var doc=Parse<Document>(text);
                    if(doc.Version==1&&doc.Ids!=null&&doc.WPFInstall==null)return Validate(doc.Ids,false,out skipped);
                    if(doc.Version==0&&doc.Ids==null&&doc.WPFInstall!=null)return Validate(doc.WPFInstall,true,out skipped);
                }
            }catch(SerializationException){throw new InvalidDataException(L.T("Не удалось прочитать список программ JSON."));}
            throw new InvalidDataException(L.T("Выберите список Click’n’Win или профиль WinUtil."));
        }
    }

    internal partial class Shell {
        void ProgramMenu(Button owner,TrayInfo[] programs){
            var menu=new System.Windows.Controls.ContextMenu{PlacementTarget=owner,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
                Style=(Style)FindResource("TrayPopup"),FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            AddTrayItem(menu,L.T("Загрузить список…"),"\uE8B5",()=>ProgramProfile(programs,true));
            AddTrayItem(menu,L.T("Сохранить список…"),"\uE898",()=>ProgramProfile(programs,false));
            AddTrayItem(menu,L.T("Источники установки…"),"\uE774",()=>{
                var plans=programs.OrderBy(x=>x.App.Id=="translate"?0:x.App.Id=="beam"?1:DirectInstall.Browser(x.App.Id)?2:3)
                    .Select(x=>new InstallPlan(x.App,Packages.HasWinGet())).ToArray();
                SelectInstallSources(plans,true);
            });
            AddTrayItem(menu,L.T("Свернуть в трей"),"\uE74A",MinimizeToTray);
            menu.IsOpen=true;
        }
        void ProgramProfile(TrayInfo[] programs,bool import){
            string filter=L.T("Список программ (*.json)|*.json");
            if(!import){
                var w=new Sheet(this,L.T("Сохранить список"),L.T("Отметьте программы для другого компьютера. Сохраняются только названия из каталога, без путей и личных данных."),true);
                var checks=programs.Select(x=>Choice(x.App.Name,!NeedsInstall(x)||wantedPrograms.Contains(x.App.Id))).ToArray();
                var all=Master("save-all-apps",on=>{foreach(var c in checks)c.IsChecked=on;});
                w.Body.Children.Add(all);w.Body.Children.Add(V.Rule());
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
                var save=w.ActionButton(L.T("Сохранить…"),true,true);
                Action update=()=>{SetMaster(all,checks);save.IsEnabled=checks.Any(Marked);};
                foreach(var c in checks){w.Body.Children.Add(c);V.OnCheck(c,update);}update();
                if(w.ShowDialog()!=true)return;
                var path=new SaveFileDialog{FileName="clicknwin-apps.json",Filter=filter};
                if(path.ShowDialog(this)!=true)return;
                var ids=programs.Where((x,i)=>Marked(checks[i])).Select(x=>x.App.Id).ToArray();
                ProgramProfiles.Save(path.FileName,ids);SetStatus(L.T("Сохранено программ · ")+ids.Length);return;
            }
            var dlg=new OpenFileDialog{Title=L.T("Список Click’n’Win или WinUtil"),Filter=filter};
            if(dlg.ShowDialog(this)!=true)return;
            LoadPrograms(dlg.FileName,programs);
        }
        void LoadPrograms(string path,TrayInfo[] programs){
            int skipped;var ids=ProgramProfiles.Read(path,out skipped);
            var missing=programs.Where(x=>ids.Contains(x.App.Id)&&Selectable(x)).ToArray();
            string summary=L.T("Уже установлено · ")+(ids.Length-missing.Length)+(skipped==0?"":L.T("    Пропущено записей WinUtil · ")+skipped);
            if(missing.Length==0){Sheet.Report(this,L.T("Все доступные программы уже есть"),summary);return;}
            var w=new Sheet(this,L.T("Выбрать программы из списка?"),summary+L.T("\nГалочки заменят текущий выбор. Установка начнётся только после отдельного подтверждения."),true);
            foreach(var info in missing){
                var line=V.Text(info.App.Name,14,"Ink",true);line.Margin=V.M(4,4);w.Body.Children.Add(line);
            }
            w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;w.ActionButton(L.T("Выбрать"),true,true);
            if(w.ShowDialog()!=true)return;
            wantedPrograms.Clear();foreach(var entry in missing)wantedPrograms.Add(entry.App.Id);
            Render();SetStatus(L.T("Выбрано программ · ")+missing.Length);
        }
    }
}

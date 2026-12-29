using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Clicknwin {
    // Profiles contain only known identifiers and switches. Never load a target path or a command from a profile.
    internal static class StartupProfile {
        internal static Dictionary<string,bool> Read(string path){
            var options=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16384,IgnoreWhitespace=true};
            XElement root;
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(input.Length>32768)throw new IOException(L.T("Слишком большой файл профиля."));
                using(var reader=XmlReader.Create(input,options))root=XDocument.Load(reader).Root;
            }
            if(root==null || root.Name!="clicknwin" || (string)root.Attribute("version")!="1" || root.Attributes().Count()!=1 || root.Value.Trim()!="")
                throw new InvalidDataException(L.T("Выберите профиль автозапуска cliknwin."));
            var states=new Dictionary<string,bool>();
            foreach(var item in root.Elements()){
                string id=(string)item.Attribute("id"),value=(string)item.Attribute("enabled");
                if(item.Name!="app"||item.HasElements||item.Attributes().Count()!=2||!TrayApp.All.Any(a=>a.Id==id)||states.ContainsKey(id)||(value!="1"&&value!="0"))
                    throw new InvalidDataException(L.T("В профиле повторяется программа или есть неизвестные параметры."));
                states.Add(id,value=="1");
            }
            if(states.Count==0)throw new InvalidDataException(L.T("Пустой профиль автозапуска."));
            return states;
        }
        internal static void Save(string path,TrayInfo[] data){
            if(!String.Equals(Path.GetExtension(path),".xml",StringComparison.OrdinalIgnoreCase))throw new IOException(L.T("Сохраните профиль в формате XML."));
            var apps=data.Where(t=>t.Installed).ToArray();
            var doc=new XElement("clicknwin",new XAttribute("version",1),apps.Select(i=>new XElement("app",new XAttribute("id",i.App.Id),new XAttribute("enabled",i.Automatic?1:0))));
            Platform.AtomicWrite(path,Encoding.UTF8.GetBytes(doc.ToString()));
            var read=Read(path);
            if(read.Count!=apps.Length||apps.Any(i=>read[i.App.Id]!=i.Automatic))throw new IOException(L.T("Профиль записан с ошибкой."));
        }
        internal static string Apply(TrayInfo[] selected,Dictionary<string,bool> states){
            var log=new List<string>();var failed=false;
            foreach(var item in selected){
                try{
                    if(!item.Installed || TrayStartup.External(item))throw new IOException(L.T("Управляется в Windows."));
                    log.Add(TrayStartup.Change(item.App,states[item.App.Id]));
                }catch(Exception e){log.Add(item.App.Name+" — "+e.GetBaseException().Message);failed=true;}
            }
            var message=String.Join("\r\n",log);
            if(failed)throw new IOException(L.T("Профиль применён не полностью.\r\n")+message);
            return message;
        }
    }
    internal partial class Shell {
        void StartupSettings(Feature feature){
            string filter=L.T("Профиль cliknwin (*.xml)|*.xml");
            RunAction(feature.Title,async()=>{
                if(feature.Id=="startup-save"){
                    var dlg=new SaveFileDialog{Title=feature.Title,Filter=filter,DefaultExt=".xml",FileName=Brand.DisplayName+"-startup.xml",AddExtension=true,OverwritePrompt=true};
                    if(dlg.ShowDialog(this)!=true)return null;
                    string target=dlg.FileName;
                    await Sta(()=>{StartupProfile.Save(target,TrayStartup.Read());return true;});
                    return new Outcome(L.T("Профиль автозапуска сохранён и проверен. ")+target);
                }
                string file=FileChoice(feature.Title,filter);
                if(file==null)return null;
                var profile=await Task.Run(()=>StartupProfile.Read(file));
                var current=await Sta(TrayStartup.Read);
                var w=new Sheet(this,L.T("Изменения автозапуска"),L.T("Отметьте изменения для этого компьютера. Профиль содержит только названия программ из трея и их состояние. Настройки Windows со стрелкой меняются отдельно."),true);
                var edits=current.Where(t=>profile.ContainsKey(t.App.Id) && t.Automatic!=profile[t.App.Id]).ToArray();
                var allowed=edits.Where(t=>t.Installed && !TrayStartup.External(t)).ToArray();
                var boxes=allowed.Select(t=>Choice((profile[t.App.Id]?L.T("Включить"):L.T("Отключить"))+"   ·   "+t.App.Name,false)).ToArray();
                foreach(var b in boxes)w.Body.Children.Add(b);
                foreach(var t in edits.Except(allowed))w.Body.Children.Add(V.Text(t.App.Name+(t.Installed?L.T("   ·   Управляет Windows"):L.T("   ·   Нет на ПК")),13,"Muted"));
                if(edits.Length==0)return new Outcome(L.T("Автозапуск уже соответствует профилю."),null,true);
                w.ActionButton(L.T("Закрыть"),false,false).IsCancel=true;
                if(boxes.Length>0){
                    var next=w.ActionButton(L.T("Применить"),true,true);next.IsEnabled=false;
                    foreach(var b in boxes)V.OnCheck(b,()=>next.IsEnabled=boxes.Any(c=>c.IsChecked==true));
                }
                if(w.ShowDialog()!=true)return null;
                var selected=allowed.Where((t,i)=>boxes[i].IsChecked==true).ToArray();
                if(selected.Length==0)return null;
                return new Outcome(await Sta(()=>StartupProfile.Apply(selected,profile)),L.T("Профиль применён. Изменено программ — ")+selected.Length+".",true);
            });
        }
    }
}

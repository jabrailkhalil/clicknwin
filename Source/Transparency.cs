using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Data=System.Collections.Generic.Dictionary<string,object>;

namespace Clicknwin {
    internal static class Transparency {
        static readonly string[] States={"desktop_appearance","visible_window_appearance","maximized_window_appearance",
            "start_opened_appearance","search_opened_appearance","task_view_opened_appearance","battery_saver_appearance"};
        internal static string FileName(TrayInfo app){
            string root=app.IsStore?System.IO.Path.Combine(app.App.PackageData,"RoamingState"):System.IO.Path.GetDirectoryName(app.Path);
            return System.IO.Path.Combine(root,"settings.json");
        }
        static Data Load(string file){
            Platform.EnsureNormal(file);
            if(!File.Exists(file))return new Data();
            if(new FileInfo(file).Length>1048576)throw new IOException(L.T("Слишком большой файл параметров TranslucentTB."));
            string raw=File.ReadAllText(file);
            var json=new StringBuilder();bool quoted=false;
            for(int i=0;i<raw.Length;i++){
                char ch=raw[i];
                if(quoted && ch=='\\' && i+1<raw.Length){json.Append(ch).Append(raw[++i]);continue;}
                if(ch=='"')quoted=!quoted;
                if(!quoted && ch=='/' && i+1<raw.Length){
                    if(raw[i+1]=='/'){while(i<raw.Length && raw[i]!='\n')i++;json.Append(' ');continue;}
                    if(raw[i+1]=='*'){
                        i=raw.IndexOf("*/",i+2,StringComparison.Ordinal);if(i<0)throw new InvalidDataException(L.T("Незакрытый комментарий."));i++;continue;
                    }
                }
                json.Append(ch);
            }
            var result=new JavaScriptSerializer().Deserialize<Data>(json.ToString());
            if(result==null)throw new InvalidDataException(L.T("Не удалось прочитать параметры TranslucentTB."));
            return result;
        }
        static bool Applies(Data section,string name){
            return name==States[0] || (section.ContainsKey("enabled") && Object.Equals(section["enabled"],true));
        }
        internal static bool IsClear(string file){
            var data=Load(file);
            if(!data.ContainsKey(States[0]))return false;
            foreach(var name in States){
                if(!data.ContainsKey(name))continue;
                var section=data[name] as Data;
                if(section==null)throw new InvalidDataException(L.T("Формат настроек TranslucentTB не поддерживается."));
                if(!Applies(section,name))continue;
                if(!section.ContainsKey("accent") || !Object.Equals(section["accent"],"clear") ||
                    (section.ContainsKey("color") && !Object.Equals(section["color"],"#00000000")))return false;
            }
            return true;
        }
        internal static void Set(string file,bool clear){
            var data=Load(file);
            foreach(var name in States){
                if(!data.ContainsKey(name)){
                    if(name!=States[0])continue;
                    data[name]=new Data();
                }
                var section=data[name] as Data;
                if(section==null)throw new InvalidDataException(L.T("Неизвестный формат настроек TranslucentTB."));
                if(!Applies(section,name))continue;
                section["accent"]=clear?"clear":"normal";
                if(clear)section["color"]="#00000000";
            }
            Platform.AtomicWrite(file,Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data)));
            if(IsClear(file)!=clear)throw new IOException(L.T("Проверьте параметры TranslucentTB в трее."));
        }
        internal static string Change(TrayInfo info,bool on){
            if(!info.Installed)throw new IOException(L.T("Установите TranslucentTB."));
            string path=FileName(info);
            if(IsClear(path)!=on)Set(path,on);
            if(!info.Running && on){
                info.App.Start(info,false);
                for(int i=0;i<40 && info.App.RunningFile()==null;i++)Thread.Sleep(250);
                if(info.App.RunningFile()==null)throw new IOException(L.T("Запуск TranslucentTB не подтверждён."));
            }
            Thread.Sleep(500);
            if(IsClear(path)!=on)throw new IOException(L.T("TranslucentTB изменил параметры. Проверьте конфигурацию приложения."));
            return on?L.T("Для активных режимов TranslucentTB выбрана прозрачность."):L.T("Выбран обычный фон Windows.");
        }
    }
}

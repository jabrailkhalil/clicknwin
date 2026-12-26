using System;
using System.IO;
using System.Text;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Clicknwin {
    // A profile holds only positive choices from the local catalog. No commands, paths or installers.
    internal sealed class SetupSet {
        readonly string rawName;
        internal string Name {get{return L.T(rawName);}}
        internal readonly string[] Settings,Programs;
        internal static readonly string[] Allowed={"extensions","pc","hide-tips","context-path","hidden","quality","app-theme","shell-theme","endtask","seconds","taskview"};
        internal static readonly SetupSet Basic=new SetupSet("Базовая настройка","extensions pc hide-tips","translate beam firefox");
        internal static readonly SetupSet Work=new SetupSet("Работа с файлами","extensions pc hidden context-path","find quicklook");
        internal static readonly SetupSet Night=new SetupSet("Тёмное оформление","app-theme shell-theme","");
        internal static readonly SetupSet Author=new SetupSet("Программы автора","","translate beam");
        internal static readonly SetupSet Empty=new SetupSet("Мой набор","","");
        internal static string Mine {get{return Path.Combine(Platform.UserStore,"my-setup.json");}}
        static string[] Names(string value){return value.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);}
        SetupSet(string name,string options,string apps):this(name,Names(options),Names(apps)){}
        internal SetupSet(string name,string[] options,string[] apps){
            rawName=name;Settings=options.Distinct().ToArray();Programs=apps.Where(id=>id!="ttb").Select(id=>id=="everything"?"find":id).Distinct().ToArray();
            if(Settings.Except(Allowed).Any()||Programs.Except(ProgramProfiles.CatalogApps().Select(a=>a.Id)).Any())
                throw new InvalidDataException(L.T("В наборе есть неизвестные параметры или программы."));
        }
        [DataContract]sealed class FileData {
            [DataMember(Name="clicknwin",Order=0)]public int Version;
            [DataMember(Name="settings",Order=1)]public string[] Options;
            [DataMember(Name="programs",Order=2)]public string[] Apps;
        }
        internal void Save(string path){
            var data=new FileData{Version=2,Options=Settings,Apps=Programs};
            if(Settings.Length+Programs.Length==0)throw new IOException(L.T("Сначала выберите параметры или программы."));
            using(var output=new MemoryStream()){
                new DataContractJsonSerializer(typeof(FileData)).WriteObject(output,data);
                Platform.AtomicWrite(path,output.ToArray());
            }
        }
        internal static SetupSet Parse(string text){
            text=text.TrimStart('\uFEFF').Trim();
            if(text.Length==0||Encoding.UTF8.GetByteCount(text)>65536)throw new InvalidDataException(L.T("Укажите файл JSON размером до 64 КБ."));
            try{
                if(text.StartsWith("{",StringComparison.Ordinal)){
                    using(var input=new MemoryStream(Encoding.UTF8.GetBytes(text))){
                        var data=(FileData)new DataContractJsonSerializer(typeof(FileData)).ReadObject(input);
                        if(data.Version==2){
                            if(data.Options==null||data.Apps==null||data.Options.Length+data.Apps.Length==0)
                                throw new InvalidDataException(L.T("Нужны списки settings и programs. Выберите хотя бы один пункт."));
                            return new SetupSet(L.T("Загруженный набор"),data.Options,data.Apps);
                        }
                    }
                }
                int skipped;
                var ids=ProgramProfiles.ReadText(text,out skipped);
                return new SetupSet(L.T("Список программ")+(skipped>0?L.T(" · пропущено ")+skipped:""),new string[0],ids);
            }catch(SerializationException){throw new InvalidDataException(L.T("Не удалось прочитать файл. Выберите набор Click’n’Win или список программ WinUtil в формате JSON."));}
        }
        static SetupSet Read(Stream input){
            using(var data=new MemoryStream()){
                var block=new byte[4096];int read;
                while((read=input.Read(block,0,block.Length))>0){
                    if(data.Length+read>65536)throw new InvalidDataException(L.T("Набор превышает 64 КБ."));
                    data.Write(block,0,read);
                }
                return Parse(new UTF8Encoding(false,true).GetString(data.ToArray()));
            }
        }
        internal static SetupSet Load(string file){using(var input=File.OpenRead(file))return Read(input);}
        internal static Uri Raw(string url){
            Uri uri;
            if(!Uri.TryCreate(url.Trim(),UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsDefaultPort||
               uri.UserInfo.Length!=0||uri.Query.Length!=0||uri.Fragment.Length!=0||
               (uri.Host!="github.com"&&uri.Host!="raw.githubusercontent.com"))
                throw new InvalidDataException(L.T("Скопируйте полную ссылку HTTPS на публичный JSON в GitHub."));
            var parts=uri.AbsolutePath.TrimStart('/').Split('/').Select(Uri.UnescapeDataString).ToList();
            if(uri.Host=="github.com"){
                if(parts.Count<5||parts[2]!="blob")throw new InvalidDataException(L.T("Откройте JSON на GitHub и скопируйте адрес самого файла."));
                parts.RemoveAt(2);
            }
            if(parts.Count<4||parts.Any(x=>x=="."||x==".."||!Regex.IsMatch(x,@"\A[\p{L}\p{N} ._-]+\z"))||
               !parts.Last().EndsWith(".json",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.T("Выберите публичный файл .json в репозитории GitHub."));
            return new Uri("https://raw.githubusercontent.com/"+String.Join("/",parts.Select(Uri.EscapeDataString)));
        }
        internal static SetupSet Fetch(string url){
            var req=(HttpWebRequest)WebRequest.Create(Raw(url));
            req.Method="GET";req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=12000;
            req.UseDefaultCredentials=false;req.UserAgent="ClickNWin/0.13";
            using(var response=(HttpWebResponse)req.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>65536)
                    throw new InvalidDataException(L.T("GitHub не вернул файл набора до 64 КБ."));
                using(var input=response.GetResponseStream())return Read(input);
            }
        }
    }
}

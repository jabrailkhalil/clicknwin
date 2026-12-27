using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Markup;

namespace Clicknwin {
    // Translate only application-owned strings. File names, identifiers and Windows output
    // are data. In particular, do not change CurrentCulture or parse translated values.
    internal static class L {
        [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();
        static readonly Lazy<Dictionary<string,string[]>> messages=new Lazy<Dictionary<string,string[]>>(()=>
            new JavaScriptSerializer().Deserialize<Dictionary<string,string[]>>(Encoding.UTF8.GetString(Platform.Resource("messages.json"))));
        internal static string Mode {get; private set;}
        internal static string Code {get; private set;}
        static L(){Mode="system";Code="ru";}
        static string FileName {get{return Path.Combine(Platform.UserStore,"language.txt");}}
        internal static string Resolve(string preference,string system){
            switch(preference=="system"?system:preference){
                case "de":case "es":case "fr":return preference=="system"?system:preference;
                case "ru":return "ru";
                case "zh":return "zh";
                default:return "en";
            }
        }
        static string WindowsLanguage(){
            try{return CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).TwoLetterISOLanguageName;}
            catch(CultureNotFoundException){return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;}
        }
        static string Normalize(string mode){return mode=="ru"||mode=="zh"||mode=="en"||mode=="de"||mode=="fr"||mode=="es"?mode:"system";}
        internal static void Initialize(){
            string preference=null;
            try{if(File.Exists(FileName))preference=File.ReadAllText(FileName).Trim();}
            catch(IOException){}catch(UnauthorizedAccessException){}
            Mode=Normalize(preference);Code=Resolve(Mode,WindowsLanguage());
        }
        internal static bool Refresh(){
            string next=Resolve(Mode,WindowsLanguage());
            if(next==Code)return false;
            Code=next;return true;
        }
        internal static void Select(string mode){
            mode=Normalize(mode);
            Directory.CreateDirectory(Platform.UserStore);
            string file=FileName,temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(temp,mode,new UTF8Encoding(false));
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            }finally{if(File.Exists(temp))File.Delete(temp);}
            Mode=mode;Refresh();
        }
        static readonly Lazy<Dictionary<string,string[]>> extra=new Lazy<Dictionary<string,string[]>>(()=>
            new JavaScriptSerializer().Deserialize<Dictionary<string,string[]>>(Encoding.UTF8.GetString(Platform.Resource("europe.json"))));
        static string European(string en,string lang){
            int index=lang=="de"?0:lang=="fr"?1:lang=="es"?2:-1;
            if(index<0||String.IsNullOrEmpty(en))return en;
            string[] set;string key=en.Trim();
            if(key.Length==0||!extra.Value.TryGetValue(key,out set))return en;
            int start=en.Length-en.TrimStart().Length;
            return en.Substring(0,start)+set[index]+en.Substring(start+key.Length);
        }
        internal static string S(string ru,string en,string zh){return Code=="ru"?ru:Code=="zh"?zh:European(en,Code);}
        internal static string T(string raw){return Translate(raw,Code);}
        internal static string Translate(string raw,string lang){
            if(lang=="ru"||String.IsNullOrEmpty(raw))return raw;
            string[] pair;string key=raw.Trim();
            if(key.Length==0||!messages.Value.TryGetValue(key,out pair))return raw;
            var translated=lang=="zh"?pair[1]:European(pair[0],lang);
            if(key.Length==raw.Length)return translated;
            int start=raw.Length-raw.TrimStart().Length;
            return raw.Substring(0,start)+translated+raw.Substring(start+key.Length);
        }
        internal static string Keywords(string raw){
            if(String.IsNullOrEmpty(raw))return "";
            // This index lives longer than the current display language.
            string en=Translate(raw,"en");
            return raw+" "+en+" "+Translate(raw,"zh")+" "+European(en,"de")+" "+European(en,"fr")+" "+European(en,"es");
        }
        internal static XmlLanguage Tag {get{return XmlLanguage.GetLanguage(Code=="de"?"de-DE":Code=="fr"?"fr-FR":Code=="es"?"es-ES":S("ru-RU","en-US","zh-CN"));}}
    }
}

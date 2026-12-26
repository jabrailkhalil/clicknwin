using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
                case "ru":return "ru";
                case "zh":return "zh";
                default:return "en";
            }
        }
        static string WindowsLanguage(){
            try{return CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).TwoLetterISOLanguageName;}
            catch(CultureNotFoundException){return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;}
        }
        static string Normalize(string mode){return mode=="ru"||mode=="zh"||mode=="en"?mode:"system";}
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
        internal static string S(string ru,string en,string zh){return Code=="ru"?ru:Code=="zh"?zh:en;}
        internal static string T(string raw){return Translate(raw,Code);}
        internal static string Translate(string raw,string lang){
            if(lang=="ru"||String.IsNullOrEmpty(raw))return raw;
            string[] pair;string key=raw.Trim();
            if(key.Length==0||!messages.Value.TryGetValue(key,out pair))return raw;
            var translated=pair[lang=="zh"?1:0];
            if(key.Length==raw.Length)return translated;
            int start=raw.Length-raw.TrimStart().Length;
            return raw.Substring(0,start)+translated+raw.Substring(start+key.Length);
        }
        internal static string Keywords(string raw){
            return raw+" "+Translate(raw,"en")+" "+Translate(raw,"zh");
        }
        internal static XmlLanguage Tag {get{return XmlLanguage.GetLanguage(S("ru-RU","en-US","zh-CN"));}}
    }
    internal partial class Shell {
        Button LanguageButton(){
            string title=L.S("Язык интерфейса","Language","界面语言");
            Button b=null;
            b=V.IconButton("\uE774",title,()=>OpenLanguageMenu(b));
            V.Name(b,"language",title);
            b.ToolTip=title+"  ·  "+L.S("Русский","English","简体中文");
            return b;
        }
        void OpenLanguageMenu(Button owner){
            if(busy)return;
            var menu=new System.Windows.Controls.ContextMenu{PlacementTarget=owner,Placement=PlacementMode.Bottom,Style=(Style)FindResource("TrayPopup"),
                Language=Language,FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            owner.ContextMenu=menu;
            string[] modes={"system","ru","en","zh"};
            string[] labels={L.S("Как в Windows","Use Windows language","跟随 Windows 语言"),"Русский","English","简体中文"};
            for(int i=0;i<modes.Length;i++){
                string mode=modes[i];
                AddTrayItem(menu,labels[i],L.Mode==mode?"\uE73E":"",()=>ChangeLanguage(mode));
                var item=(MenuItem)menu.Items[i];
                V.Name(item,"language-"+mode,labels[i]);
                if(L.Mode==mode)System.Windows.Automation.AutomationProperties.SetItemStatus(item,L.S("Выбрано","Selected","已选择"));
            }
            menu.Closed+=(s,e)=>owner.ContextMenu=null;
            menu.IsOpen=true;
        }
        void ChangeLanguage(string mode){
            if(busy)return;
            try{L.Select(mode);}
            catch(Exception e){Error(L.S("Не удалось сохранить язык","Could not save language","无法保存语言设置"),e);return;}
            RefreshLanguage();
        }
        void RefreshLanguage(){
            string query=search.Text;
            double offset=scroll.VerticalOffset;
            noticeTimer.Stop();
            lastStatus=L.T("Готово");
            // Discard cached display text and in-flight inspections, keeping selections by ID.
            CancelInspection();inspectionError=null;caches=null;startups=null;pc=null;driverEntries=null;packageNames=null;
            InvalidatePrograms();
            navButtons.Clear();
            Build();
            sideCol.Width=new GridLength(ActualWidth<940?201:224);
            FitSidebar();
            if(query.Length!=0)search.Text=query;else Render();
            scroll.ScrollToVerticalOffset(offset);
        }
    }
}

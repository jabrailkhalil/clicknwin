using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;

namespace Clicknwin {
    internal static class ManagerLanguage {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern int GetPrivateProfileString(string section,string name,string fallback,StringBuilder value,int length,string path);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool WritePrivateProfileString(string section,string name,string value,string path);
        static string Read(string path,string section,string name){
            var value=new StringBuilder(4096);
            GetPrivateProfileString(section,name,"",value,value.Capacity,path);
            return value.ToString().Trim();
        }
        internal static void Prepare(string exe){
            Configure(Path.GetDirectoryName(exe),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        }
        // ContextMenuManager 3.3.3.1 chooses its configuration directory before
        // loading the form. It only reads the selected dictionary at startup.
        internal static void Configure(string folder,string roaming){
            string portable=Path.Combine(folder,"Config");
            string root=Directory.Exists(portable)?portable:Path.Combine(roaming,@"ContextMenuManager\Config");
            string settings=Path.Combine(root,"Config.ini");
            string dictionary=Path.Combine(root,@"Languages\ru-RU.ini");
            Platform.EnsureNormal(settings);
            string language=Read(settings,"General","Language");
            if(language.Length>0&&!language.Equals("ru-RU",StringComparison.OrdinalIgnoreCase))return;
            Platform.EnsureNormal(dictionary);
            if(!File.Exists(dictionary)||new FileInfo(dictionary).Length==0){
                string text=Encoding.UTF8.GetString(Platform.Resource("ContextMenuManager-ru-RU.ini")).TrimStart('\uFEFF');
                text=text.Replace("\r\n","\n").Replace("\n","\r\n");
                Platform.AtomicWrite(dictionary,Encoding.Unicode.GetBytes("\uFEFF"+text));
            }
            if(!Read(dictionary,"General","Language").StartsWith("ru-RU",StringComparison.OrdinalIgnoreCase)
                ||Read(dictionary,"ToolBar","Home").Length==0)
                throw new IOException(L.T("Не удалось прочитать русский словарь. Существующий файл сохранён. Проверьте ")+dictionary);
            if(language.Length!=0)return;
            if(!File.Exists(settings)||new FileInfo(settings).Length==0)
                Platform.AtomicWrite(settings,Encoding.Unicode.GetBytes("\uFEFF[General]\r\nLanguage=ru-RU\r\n"));
            else if(!WritePrivateProfileString("General","Language","ru-RU",settings))
                throw new IOException(L.T("Не удалось сохранить язык Context Menu Manager. Проверьте права на ")+settings);
            if(Read(settings,"General","Language")!="ru-RU")
                throw new IOException(L.T("Context Menu Manager не подтвердил русский язык. Проверьте ")+settings);
        }
    }
}

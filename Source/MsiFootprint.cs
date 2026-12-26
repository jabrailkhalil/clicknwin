using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Clicknwin {
    // Read the cached MSI in read-only mode. No repair, activation or Win32_Product queries.
    // These records are for reporting only. They never authorize registry or file deletion.
    internal sealed class MsiFootprint {
        [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiGetProductInfo(string product,string property,StringBuilder value,ref uint length);
        [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabase(string path,IntPtr mode,out uint db);
        [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenView(uint db,string query,out uint view);
        [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view,uint args);
        [DllImport("msi.dll")] static extern uint MsiViewFetch(uint view,out uint record);
        [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiRecordGetString(uint record,uint field,StringBuilder value,ref uint length);
        [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern int MsiGetComponentPath(string product,string component,StringBuilder value,ref uint length);
        [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);
        readonly HashSet<string> files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool incomplete;
        static string Read(uint record,uint i){
            uint size=2048;var sb=new StringBuilder((int)size);
            return MsiRecordGetString(record,i,sb,ref size)==0?sb.ToString():"";
        }
        void Query(uint db,string sql,Action<uint> inspect){
            uint view;
            if(MsiDatabaseOpenView(db,sql,out view)!=0)return;
            try{
                if(MsiViewExecute(view,0)!=0){incomplete=true;return;}
                for(int i=0;i<4096;i++){
                    uint row;uint status=MsiViewFetch(view,out row);
                    if(status!=0){if(status!=259)incomplete=true;return;}
                    try{inspect(row);}catch(Exception){incomplete=true;}finally{MsiCloseHandle(row);}
                }
                incomplete=true;
            }finally{MsiCloseHandle(view);}
        }
        static bool KeyExists(string name){
            using(var h=UninstallCatalog.Hive(name.StartsWith("HKLM"),false))
            using(var k=h.OpenSubKey(name.Substring(5)))return k!=null;
        }
        internal static MsiFootprint Capture(InstalledApp app){
            if(!app.Msi||app.History)return null;
            try{
                uint size=2048,db;var buf=new StringBuilder((int)size);
                if(MsiGetProductInfo(app.Id,"LocalPackage",buf,ref size)!=0)return null;
                string path=Path.GetFullPath(buf.ToString());
                if(!path.StartsWith(Path.Combine(Platform.Win,"Installer")+'\\',StringComparison.OrdinalIgnoreCase)||
                    !path.EndsWith(".msi",StringComparison.OrdinalIgnoreCase))return null;
                Platform.EnsureNormal(path);
                if(MsiOpenDatabase(path,IntPtr.Zero,out db)!=0)return null;
                var m=new MsiFootprint();
                try{
                    m.Query(db,"SELECT `ComponentId` FROM `Component`",row=>{
                        Guid code;if(!Guid.TryParse(Read(row,1),out code))return;
                        uint n=2048;var file=new StringBuilder((int)n);
                        if(MsiGetComponentPath(app.Id,code.ToString("B").ToUpperInvariant(),file,ref n)!=3)return;
                        var target=file.ToString();
                        if(!UninstallCatalog.ValidLocal(target)||!File.Exists(target))return;
                        Platform.EnsureNormal(target);m.files.Add(target);
                    });
                    m.Query(db,"SELECT `Root`, `Key` FROM `Registry`",row=>{
                        var root=Read(row,1);var key=Read(row,2);
                        if(!Regex.IsMatch(key,@"\A[\p{L}0-9 ._\-\\+()]{1,240}\z")||key.Contains("..")||key.StartsWith("\\"))return;
                        if(root=="0")key=@"Software\Classes\"+key;
                        else if(root!="1"&&root!="2"&&root!="-1")return;
                        if(!key.StartsWith(@"Software\",StringComparison.OrdinalIgnoreCase))return;
                        string loc=(root=="1"||root!="2"&&!app.Machine?"HKCU\\":"HKLM\\")+key;
                        if(KeyExists(loc))m.keys.Add(loc);
                    });
                }finally{MsiCloseHandle(db);}
                return m;
            }catch(Exception){return null;}
        }
        internal string Report(){
            var remaining=new List<string>();
            foreach(string path in files){
                try{File.GetAttributes(path);remaining.Add(path);}
                catch(FileNotFoundException){}catch(DirectoryNotFoundException){}catch(Exception){incomplete=true;}
            }
            foreach(string key in keys)try{if(KeyExists(key))remaining.Add(key);}catch(Exception){incomplete=true;}
            return "Windows Installer · "+L.S("файлов","files","文件")+" "+files.Count+" · "+L.S("разделов реестра","registry keys","注册表项")+" "+keys.Count+
                "\r\n"+L.S("Осталось по списку MSI","Remaining MSI locations","剩余 MSI 路径")+" · "+remaining.Count+
                (incomplete?" · "+L.S("проверено частично","partial check","检查不完整"):"")+"\r\n"+String.Join("\r\n",remaining)+"\r\n\r\n";
        }
    }
}

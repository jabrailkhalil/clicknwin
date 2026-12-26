using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Clicknwin {
    // Remove only the per-directory icons written by clicknwin 0.3.
    internal static class BluePreviews {
        static readonly string Root=Path.Combine(Platform.UserStore,"Previews");
        static readonly string History=Path.Combine(Platform.UserStore,"previews.xml");
        static bool Ours(string value){
            if(String.IsNullOrEmpty(value))return false;
            string file=value.Trim('"').Replace("\"","");
            return file.StartsWith(Root+"\\",StringComparison.OrdinalIgnoreCase)&&file.EndsWith(".ico,0",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool HasSaved {get{return File.Exists(History);}}
        static void Save(XElement state){Platform.AtomicWrite(History,Encoding.UTF8.GetBytes(state.ToString()));}
        internal static string Undo(){
            if(!File.Exists(History))return L.T("Сохранённых замен эскизов нет.");
            Platform.EnsureNormal(History);int count=0;var errors=new List<string>();
            using(var guard=new FileStream(Path.Combine(Platform.UserStore,"previews.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                var state=XElement.Load(History);
                foreach(var e in state.Elements("folder").ToList()){
                    string path=(string)e.Attribute("path");
                    try{
                        if(!Directory.Exists(path)){errors.Add(path+L.T(" — каталог недоступен, копия сохранена."));continue;}
                        if(Ours(Platform.IniGet(Path.Combine(path,"desktop.ini"),"IconResource"))){
                            FolderIcons.SetFolder(path,(string)e.Element("value"),e);count++;
                        }
                        e.Remove();Save(state);
                    }catch(Exception ex){errors.Add(path+" — "+ex.Message);}
                }
                if(!state.HasElements){
                    File.Delete(History);
                    if(Directory.Exists(Root)){
                        Platform.EnsureNormal(Root);
                        foreach(string p in Directory.GetFiles(Root,"*.ico")){
                            if(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(p),@"\A[0-9a-f]{64}\.ico\z"))File.Delete(p);
                        }
                    }
                }
            }
            if(errors.Count!=0)throw new IOException(String.Join("\r\n",errors));
            return L.T("Снято старых обложек Click’n’Win: ")+count+".";
        }
    }
}


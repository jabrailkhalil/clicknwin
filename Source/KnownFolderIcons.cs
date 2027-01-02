using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class KnownFolderIcons {
        // The physical directory and its entries in Home / This PC have separate icons.
        static readonly Dictionary<string,string[]> Classes=new Dictionary<string,string[]>{
            {"desktop",new[]{"{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}"}},
            {"documents",new[]{"{A8CDFF1C-4878-43BE-B5FD-F8091C1C60D0}","{D3162B92-9365-467A-956B-92703ACA08AF}"}},
            {"downloads",new[]{"{374DE290-123F-4565-9164-39C4925E467B}","{088E3905-0323-4B02-9826-5D99428E115F}"}},
            {"pictures",new[]{"{3ADD1653-EB32-4CB0-BBD7-DFA0ABB5ACCA}","{24AD3AD4-A569-4530-98E1-AB02F9417AA8}"}},
            {"music",new[]{"{1CF1260C-4DD0-4EBB-811F-33C572699FDE}","{3DFDF296-DBEC-4FB4-81D1-6A3438BCF4DE}"}},
            {"videos",new[]{"{A0953C92-50DC-43BF-BE83-3742FED03C9C}","{F86FA3AB-70D2-4FC7-9C99-FCBF05467F3A}"}}
        };
        static string IconKey(string id){return @"Software\Classes\CLSID\"+id+@"\DefaultIcon";}
        internal static bool HasReference(RegistryKey user,string folder){
            foreach(string id in Classes[folder])
                using(var key=user.OpenSubKey(IconKey(id)))
                    if(key!=null && FolderIcons.Owned(key.GetValue("") as string,false,folder))return true;
            return false;
        }
        internal static bool Repair(RegistryKey user,string folder,Func<string,string,string> replacement,XElement state,Action save){
            bool changed=false;
            foreach(string id in Classes[folder]){
                string path=IconKey(id);
                using(var key=user.OpenSubKey(path)){
                    if(key==null)continue;
                    string current=key.GetValue("") as string;
                    string next=replacement(current,folder);
                    if(next==null)continue;
                    if(!state.Elements("namespaceIcon").Any(x=>(string)x.Attribute("id")==id))
                        state.Add(new XElement("namespaceIcon",new XAttribute("id",id),new XAttribute("hadClass",true),new XAttribute("hadKey",true)));
                    save();
                    using(var write=user.OpenSubKey(path,true)){
                        if(write==null || current!=(write.GetValue("") as string))continue;
                        write.SetValue("",next,RegistryValueKind.String);
                        if(next!=(write.GetValue("") as string))throw new IOException(path);
                        changed=true;
                    }
                }
            }
            return changed;
        }
        internal static void RemoveEmpty(string path){
            RemoveEmptyAt(Registry.CurrentUser,path);
        }
        internal static void RemoveEmptyAt(RegistryKey user,string path){
            using(var key=user.OpenSubKey(path)){
                if(key==null || key.SubKeyCount!=0 || key.ValueCount!=0)return;
            }
            user.DeleteSubKey(path,false);
        }
        internal static void Set(string folder,string file,bool undo,XElement state,Action save){
            foreach(string id in Classes[folder]){
                string path=@"Software\Classes\CLSID\"+id,icon=path+@"\DefaultIcon";
                string desired=file+",0";
                var row=state.Elements("namespaceIcon").FirstOrDefault(e=>(string)e.Attribute("id")==id);
                using(var cls=Registry.CurrentUser.OpenSubKey(path))
                using(var key=Registry.CurrentUser.OpenSubKey(icon)){
                    object current=key==null?null:key.GetValue("",null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                    bool same=String.Equals(current as string,desired,StringComparison.OrdinalIgnoreCase);
                    bool ours=same||FolderIcons.Owned(current as string,false,folder);
                    if(undo){
                        if(row==null)continue;
                        if(ours){
                            using(var write=Registry.CurrentUser.OpenSubKey(icon,true)){
                                var kind=(string)row.Attribute("kind");
                                if(kind==null)write.DeleteValue("",false);
                                else write.SetValue("",FolderIcons.RestoredIcon(row.Value,folder),(RegistryValueKind)Enum.Parse(typeof(RegistryValueKind),kind));
                            }
                            if(!(bool)row.Attribute("hadKey"))RemoveEmpty(icon);
                            if(!(bool)row.Attribute("hadClass"))RemoveEmpty(path);
                        }
                        row.Remove();save();continue;
                    }
                    using(var registered=Registry.LocalMachine.OpenSubKey(icon)){if(registered==null)continue;}
                    if(row==null || !ours){
                        if(current!=null && !(current is string))throw new IOException(L.T("Windows использует нестандартное значение значка ")+id+".");
                        if(row!=null)row.Remove();
                        row=new XElement("namespaceIcon",new XAttribute("id",id),new XAttribute("hadClass",cls!=null),new XAttribute("hadKey",key!=null));
                        if(current!=null && !ours){row.SetAttributeValue("kind",key.GetValueKind("").ToString());row.Value=(string)current;}
                        state.Add(row);save();
                    }
                    if(!same)using(var write=Registry.CurrentUser.CreateSubKey(icon))write.SetValue("",desired,RegistryValueKind.String);
                }
            }
            Platform.SHChangeNotify(0x08000000,0x1000,null,IntPtr.Zero);
        }
    }
}

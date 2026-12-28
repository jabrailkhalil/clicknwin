using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Clicknwin {
    // Windows 11 uses imageres group 5325 (zero-based index 265) for both shortcuts.
    // Change only IconLocation. Preserve the shell PIDL, arguments and pin arrangement.
    internal static class ExplorerIcons {
        const string Icon=@"%SystemRoot%\SystemResources\imageres.dll.mun,265";
        const string Archive=@"%SystemRoot%\System32\imageres.dll,165";
        static readonly string State=Path.Combine(Platform.UserStore,"explorer-icons.xml");
        static IEnumerable<string> Links(){
            var appData=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach(var dir in new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Path.Combine(appData,@"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar")}){
                if(String.IsNullOrEmpty(dir))continue;
                foreach(string name in new[]{"File Explorer.lnk","Проводник.lnk"}){
                    string path=Path.Combine(dir,name);
                    if(File.Exists(path))yield return path;
                }
            }
        }
        static bool Equal(string a,string b){
            return String.Equals(Environment.ExpandEnvironmentVariables(a??"").Replace(", ",","),
                Environment.ExpandEnvironmentVariables(b??"").Replace(", ",","),StringComparison.OrdinalIgnoreCase);
        }
        static string Location(string path,string value=null){
            Platform.EnsureNormal(path);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(path);
                try{
                    string target=link.TargetPath;
                    if(!String.IsNullOrEmpty(target) && !Equal(target,Path.Combine(Platform.Win,"explorer.exe")))
                        throw new IOException(L.T("Другой файл в ярлыке ")+path+".");
                    if(value!=null){link.IconLocation=value;link.Save();}
                    return (string)link.IconLocation;
                }finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        static string Desired(string id,string tone){
            return FolderIcons.Classic?FolderIcons.ClassicIcon(id,tone):id=="explorer"?Icon:Archive;
        }
        static bool Owned(string current,string id){
            return IconPalette.Tones.Any(t=>Equal(current,FolderIcons.ClassicIcon(id,t)))||
                !FolderIcons.Classic&&Equal(current,id=="explorer"?Icon:Archive);
        }
        internal static bool Configured(string tone){
            try{var links=Links().ToArray();return links.Length!=0 && links.All(p=>Equal(Location(p),Desired("explorer",tone)));}
            catch(IOException){return false;}catch(COMException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        static void Save(XElement state){Platform.AtomicWrite(State,Encoding.UTF8.GetBytes(state.ToString()));}
        static void SetLink(string path,XElement state,bool undo,string icon){
            string current=Location(path);
            var entry=state.Elements("shortcut").FirstOrDefault(e=>Equal((string)e.Attribute("path"),path));
            if(undo && entry==null)return;
            bool ours=Owned(current,"explorer");
            if(!undo&&!Equal(current,icon)&&(entry==null||!ours)){
                if(entry!=null)entry.Remove();
                entry=new XElement("shortcut",new XAttribute("path",path),current);state.Add(entry);Save(state);
            }
            if(undo?ours:!Equal(current,icon)){
                string desired=undo?entry.Value:icon;
                Location(path,desired);
                if(!Equal(Location(path),desired))throw new IOException(L.T("Не удалось обновить ярлык ")+path+".");
            }
            Platform.Updated(path);
            if(undo){entry.Remove();Save(state);}
        }
        static void SetArchive(RegistryKey user,string id,XElement state,bool undo,string icon){
            var entry=state.Elements("archive").FirstOrDefault(e=>(string)e.Attribute("id")==id);
            if(undo && entry==null)return;
            string parent=@"Software\Classes\"+id,sub=parent+@"\DefaultIcon";
            using(var cls=user.OpenSubKey(parent))
            using(var key=user.OpenSubKey(sub)){
                object current=key==null?null:key.GetValue("",null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                bool ours=Owned(current as string,"archive");
                if(!undo){
                    if(Equal(current as string,icon))return;
                    if(!ours||entry==null){
                        if(current!=null && !(current is string))throw new IOException(L.T("Неизвестный тип значка ")+id+".");
                        if(entry!=null)entry.Remove();
                        entry=new XElement("archive",new XAttribute("id",id),new XAttribute("hadClass",cls!=null),new XAttribute("hadKey",key!=null));
                        if(current!=null){entry.SetAttributeValue("kind",key.GetValueKind(""));entry.Value=(string)current;}
                        state.Add(entry);Save(state);
                    }
                    using(var write=user.CreateSubKey(sub)){
                        write.SetValue("",icon,RegistryValueKind.ExpandString);
                        if(!Equal(write.GetValue("") as string,icon))throw new IOException(L.T("Не сохранён значок ")+id+".");
                    }
                    return;
                }
                if(ours){
                    using(var write=user.OpenSubKey(sub,true)){
                        if(entry.Attribute("kind")==null)write.DeleteValue("",false);
                        else write.SetValue("",entry.Value,(RegistryValueKind)Enum.Parse(typeof(RegistryValueKind),(string)entry.Attribute("kind")));
                    }
                    if(!(bool)entry.Attribute("hadKey"))KnownFolderIcons.RemoveEmptyAt(user,sub);
                    if(!(bool)entry.Attribute("hadClass"))KnownFolderIcons.RemoveEmptyAt(user,parent);
                }
                entry.Remove();Save(state);
            }
        }
        internal static string Change(bool undo,string tone){
            Platform.EnsureNormal(State);Directory.CreateDirectory(Platform.UserStore);
            using(var guard=new FileStream(State+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                var state=File.Exists(State)?XElement.Load(State):new XElement("icons");
                var paths=Links().ToArray();
                foreach(var path in paths)SetLink(path,state,undo,Desired("explorer",tone));
                var classes=FolderIcons.Classic?new[]{"CompressedFolder"}:new[]{"CompressedFolder","ArchiveFolder"};
                foreach(string id in classes)SetArchive(Registry.CurrentUser,id,state,undo,Desired("archive",tone));
                if(!state.HasElements && File.Exists(State))File.Delete(State);
                Platform.SHChangeNotify(0x08000000,0,null,IntPtr.Zero);
                return L.T("Проверено ярлыков Проводника: ")+paths.Length+(FolderIcons.Classic?" · ZIP":L.T(". Обработаны значки архивов ZIP и других форматов."));
            }
        }
    }
}

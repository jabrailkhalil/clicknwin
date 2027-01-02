using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Clicknwin {
    internal static partial class FolderIcons {
        sealed class Reference {
            internal string Tone,Mark,Path;
        }
        // Ownership is independent of existence. Never open a path supplied by desktop.ini.
        static Reference Identify(string value,string id){
            if(String.IsNullOrWhiteSpace(value))return null;
            string v=value.Trim().Replace("\"","");
            if(!v.EndsWith(",0",StringComparison.Ordinal))return null;
            v=v.Substring(0,v.Length-2);
            string mark="";
            int start=v.LastIndexOf('\\')+1;
            if(v.Substring(start).StartsWith(id+"-",StringComparison.OrdinalIgnoreCase)){
                mark=FolderMarks.Ids.Skip(1).FirstOrDefault(m=>String.Equals(v.Substring(start),id+"-"+m+".ico",StringComparison.OrdinalIgnoreCase));
                if(mark==null)return null;
            }
            foreach(string tone in IconPalette.Tones){
                if(v.IndexOf(@"\"+IconPalette.DirectoryName(tone)+@"\",StringComparison.OrdinalIgnoreCase)<0)continue;
                foreach(bool previous in new[]{false,true}){
                    string path=AssetPath(false,id,tone,mark,previous);
                    string suffix=path.Substring(Profile.Length);
                    if(String.Equals(v,path,StringComparison.OrdinalIgnoreCase) ||
                       String.Equals(v,Platform.UserStore+suffix,StringComparison.OrdinalIgnoreCase) ||
                       (v.Length>3 && v[1]==':' && v[2]=='\\' && (v.EndsWith(@"\ClickNWin\Data"+suffix,StringComparison.OrdinalIgnoreCase)||v.EndsWith(@"\cliknwin\Data"+suffix,StringComparison.OrdinalIgnoreCase))))
                        return new Reference{Tone=tone,Mark=mark,Path=v};
                }
            }
            return null;
        }
        static void ValidateIcon(byte[] data){
            using(var stream=new MemoryStream(data)){
                var decoder=new IconBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                if(decoder.Frames.Count==0)throw new InvalidDataException();
                foreach(var frame in decoder.Frames){
                    int n=frame.PixelWidth;
                    if(n<=0||n>256||frame.PixelHeight!=n)throw new InvalidDataException();
                    int stride=(n*frame.Format.BitsPerPixel+7)/8;
                    frame.CopyPixels(new byte[stride*n],stride,0);
                }
            }
        }
        static bool ValidIcon(string path){
            try{
                if(!File.Exists(path)||new FileInfo(path).Length>3000000)return false;
                Platform.EnsureNormal(path);
                ValidateIcon(File.ReadAllBytes(path));return true;
            }catch(Exception){return false;}
        }
        static XElement ReadTheme(string journal){
            Platform.EnsureNormal(journal);
            var state=File.Exists(journal)?XElement.Load(journal):new XElement("theme");
            string old=Path.Combine(Platform.UserStore,Path.GetFileName(journal));
            if(!Platform.Portable||!File.Exists(old)||String.Equals(old,journal,StringComparison.OrdinalIgnoreCase))return state;
            Platform.EnsureNormal(old);
            foreach(var row in XElement.Load(old).Elements()){
                string key=row.Name=="folder"?"path":row.Name=="namespaceIcon"?"id":null;
                if(key==null||row.Attribute(key)==null)continue;
                if(!state.Elements(row.Name).Any(x=>String.Equals((string)x.Attribute(key),(string)row.Attribute(key),StringComparison.OrdinalIgnoreCase)))
                    state.Add(new XElement(row));
            }
            return state;
        }
        static string Replacement(string value,string id){
            var icon=Identify(value,id);
            if(icon==null)return null;
            if(icon.Path.StartsWith(Profile+@"\",StringComparison.OrdinalIgnoreCase)&&ValidIcon(icon.Path))return null;
            InstallAsset(false,id,icon.Tone,icon.Mark);
            return Asset(false,id,icon.Tone,icon.Mark)+",0";
        }
        internal static string RestoredIcon(string value,string id){
            // Some older releases captured an already broken portable path as the backup.
            return Replacement(value,id)??value;
        }
        internal static void RepairPersonal(){
            RepairAt(PersonalFolders(),Registry.CurrentUser);
        }
        static void RepairAt(System.Collections.Generic.List<FolderTarget> targets,RegistryKey user){
            // No installation, theme or registry entries are created on a clean profile.
            if(!targets.Any(t=>FolderMarks.Personal(t.Id)&&
                ((Directory.Exists(t.Path)&&Identify(Platform.IniGet(Ini(t.Path),"IconResource"),t.Id)!=null) ||
                 KnownFolderIcons.HasReference(user,t.Id))))return;
            Platform.EnsureNormal(Profile);Directory.CreateDirectory(Profile);
            string gate=Path.Combine(Profile,"theme.lock"),journal=Path.Combine(Profile,"folder-theme.xml");
            Platform.EnsureNormal(gate);
            using(var guard=new FileStream(gate,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                var state=ReadTheme(journal);
                bool changed=false;
                foreach(var t in targets.Where(x=>FolderMarks.Personal(x.Id))){
                    try{
                        if(Directory.Exists(t.Path)){
                            ValidateFolder(t.Path);
                            string prior=Platform.IniGet(Ini(t.Path),"IconResource");
                            string next=Replacement(prior,t.Id);
                            if(next!=null && prior==Platform.IniGet(Ini(t.Path),"IconResource")){
                                if(!state.Elements("folder").Any(e=>String.Equals((string)e.Attribute("path"),t.Path,StringComparison.OrdinalIgnoreCase))){
                                    var entry=Baseline(t.Path);entry.Elements("value").Remove();state.Add(entry);
                                }
                                Save(journal,state);
                                SetFolder(t.Path,next,null);changed=true;
                            }
                        }
                    }catch(Exception e){Shell.HostError(t.Name,e);}
                    try{
                        changed|=KnownFolderIcons.Repair(user,t.Id,Replacement,state,()=>Save(journal,state));
                    }catch(Exception e){Shell.HostError(t.Name,e);}
                }
                if(changed)Platform.SHChangeNotify(0x08000000,0x2000,null,IntPtr.Zero);
            }
        }
    }
}

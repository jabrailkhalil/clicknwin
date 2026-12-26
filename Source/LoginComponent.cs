using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class LoginComponent {
        readonly string Link,Arguments,description;
        internal LoginComponent(string file,string command,string title){Link=file;Arguments=command;description=title;}
        internal bool Linked(string file,bool current){
            if(!File.Exists(file))return false;
            Platform.EnsureNormal(file);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{
                    string target=link.TargetPath;
                    return (string)link.Arguments==Arguments&&(String.Equals(target,Platform.Exe,StringComparison.OrdinalIgnoreCase)
                        ||!current&&String.Equals(Path.GetFileName(target),"clicknwin.exe",StringComparison.OrdinalIgnoreCase));
                }finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
        }
        internal bool Login(){
            if(!Linked(Link,true))return false;
            var state=Registry.GetValue(@"HKEY_CURRENT_USER\"+Platform.Explorer+@"\StartupApproved\StartupFolder",Path.GetFileName(Link),null) as byte[];
            return state==null||state.Length==0||(state[0]&1)==0;
        }
        internal void SetLink(string file,bool on){
            bool mine=Linked(file,false);
            if(!on){if(mine)File.Delete(file);return;}
            if(mine&&Linked(file,true))return;
            if(!mine&&File.Exists(file))throw new IOException(L.T("Ярлык с таким именем уже занят. Измените его имя в автозагрузке."));
            Platform.EnsureNormal(file);Directory.CreateDirectory(Path.GetDirectoryName(file));
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{
                dynamic link=shell.CreateShortcut(file);
                try{
                    link.TargetPath=Platform.Exe;link.Arguments=Arguments;link.WorkingDirectory=Path.GetDirectoryName(Platform.Exe);
                    link.Description=description;link.Save();
                }finally{Marshal.FinalReleaseComObject(link);}
            }finally{Marshal.FinalReleaseComObject(shell);}
            if(!Linked(file,true))throw new IOException(L.S("Не удалось проверить ярлык автозапуска.","Could not verify the startup shortcut.","无法验证启动快捷方式。"));
        }
    }
}

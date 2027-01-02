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
            string target,arguments;
            StartupList.ReadLink(file,out target,out arguments,false);
            return arguments==Arguments&&(String.Equals(target,Platform.Exe,StringComparison.OrdinalIgnoreCase)
                ||!current&&Brand.IsExecutable(Path.GetFileName(target)));
        }
        internal bool CanReplace(string file){
            if(!File.Exists(file))return false;
            Platform.EnsureNormal(file);
            string target,args;
            StartupList.ReadLink(file,out target,out args,false);
            return args==Arguments&&(String.Equals(target,Platform.Exe,StringComparison.OrdinalIgnoreCase)||Brand.ReplacedExecutable(target));
        }
        internal bool Login(){
            return Linked(Link,true)&&ServiceLogin.Approved(Link);
        }
        internal void SetLink(string file,bool on){
            bool mine=CanReplace(file);
            if(!on){if(mine)File.Delete(file);return;}
            if(mine&&Linked(file,true))return;
            if(!mine&&File.Exists(file))throw new IOException(L.T("Ярлык с таким именем уже занят. Измените его имя в автозагрузке."));
            Platform.EnsureNormal(file);Directory.CreateDirectory(Path.GetDirectoryName(file));
            string stage=Path.Combine(Path.GetDirectoryName(file),Guid.NewGuid().ToString("N")+".lnk");
            try{
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                try{
                    dynamic link=shell.CreateShortcut(stage);
                    try{
                        link.TargetPath=Platform.Exe;link.Arguments=Arguments;link.WorkingDirectory=Path.GetDirectoryName(Platform.Exe);
                        link.Description=description;link.Save();
                    }finally{Marshal.ReleaseComObject((object)link);}
                }finally{Marshal.ReleaseComObject((object)shell);}
                if(!Linked(stage,true))throw new IOException(stage);
                if(mine){
                    if(!CanReplace(file))throw new IOException(file);
                    File.Replace(stage,file,null);
                }else File.Move(stage,file);
            }finally{if(File.Exists(stage))File.Delete(stage);}
            if(!Linked(file,true))throw new IOException(L.S("Не удалось проверить ярлык автозапуска.","Could not verify the startup shortcut.","无法验证启动快捷方式。"));
        }
    }
}

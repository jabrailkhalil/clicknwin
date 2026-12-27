using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Clicknwin {
    internal static partial class StartupList {
        internal static void ReadLink(string source,out string target,out string arguments,bool fixedOnly=true){
            // A private shell link per call avoids WScript's shared automation
            // object when Store, Startup and the portable inventory overlap.
            var link=(IShellLinkW)new ShellLink();
            try{
                ((IPersistFile)link).Load(source,0);
                var buffer=new StringBuilder(32768);
                // SLGP_RAWPATH: do not resolve missing targets or display shell dialogs.
                link.GetPath(buffer,buffer.Capacity,IntPtr.Zero,4);
                target=fixedOnly?LocalExe("\""+buffer.ToString()+"\""):Environment.ExpandEnvironmentVariables(buffer.ToString());
                buffer.Clear();
                link.GetArguments(buffer,buffer.Capacity);
                arguments=buffer.ToString();
            }finally{Release(link);}
        }
        static void CreateLink(string file,string target){
            var link=(IShellLinkW)new ShellLink();
            try{
                link.SetPath(target);link.SetWorkingDirectory(Path.GetDirectoryName(target));
                ((IPersistFile)link).Save(file,true);
            }finally{Release(link);}
        }
    }
}

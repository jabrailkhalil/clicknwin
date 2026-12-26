using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Clicknwin {
    internal static partial class StartupList {
        // IShellLinkW keeps names and arguments independent of the current ANSI code page.
        [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink {}
        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW {
            void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,IntPtr data,uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder args,int count);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int value);
            void SetShowCmd(int value);
            void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path,uint reserved);
            void Resolve(IntPtr window,uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
        static void ReadLink(string source,out string target,out string arguments){
            var link=(IShellLinkW)new ShellLink();
            try{
                ((IPersistFile)link).Load(source,0);
                var buffer=new StringBuilder(32768);
                // SLGP_RAWPATH: do not resolve missing targets or display shell dialogs.
                link.GetPath(buffer,buffer.Capacity,IntPtr.Zero,4);
                target=LocalExe("\""+buffer.ToString()+"\"");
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

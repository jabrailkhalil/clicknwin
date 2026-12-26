using System;
using System.Runtime.InteropServices;

namespace Clicknwin {
    internal static class Pick {
        [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]class Dialog {}
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItem{
            void Bind(IntPtr a,ref Guid b,ref Guid c,out IntPtr d);void Parent(out IItem item);
            void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)]out string path);
        }
        [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog {
            [PreserveSig]int Show(IntPtr owner); void SetFileTypes(uint n,IntPtr specs);void SetFileTypeIndex(uint i);void GetFileTypeIndex(out uint i);
            void Advise(IntPtr client,out uint cookie);void Unadvise(uint cookie);void SetOptions(uint flags);void GetOptions(out uint flags);
            void SetDefaultFolder(IItem f);void SetFolder(IItem f);void GetFolder(out IItem f);void GetCurrentSelection(out IItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string n);void GetFileName(out IntPtr s);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string text);void GetResult(out IItem result);
        }
        internal static string Folder(string title,IntPtr owner=default(IntPtr)){
            var d=(IFileDialog)new Dialog();
            try{
                uint flags;d.GetOptions(out flags);d.SetOptions(flags|0x20u|0x40u|0x800u);d.SetTitle(title);
                int hr=d.Show(owner);if(hr==unchecked((int)0x800704c7))return null;if(hr<0)Marshal.ThrowExceptionForHR(hr);
                IItem item;d.GetResult(out item);
                try{string path;item.GetDisplayName(0x80058000,out path);return path;}finally{Marshal.FinalReleaseComObject(item);}
            }finally{Marshal.FinalReleaseComObject(d);}
        }
    }
}

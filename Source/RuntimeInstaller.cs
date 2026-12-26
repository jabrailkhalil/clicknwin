using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Clicknwin {
    internal static class RuntimeInstaller {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        class WinFile {
            public uint Size=(uint)Marshal.SizeOf(typeof(WinFile));
            [MarshalAs(UnmanagedType.LPWStr)]public string Path;
            public IntPtr Handle=IntPtr.Zero,Subject=IntPtr.Zero;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        class TrustData {
            public uint Size=(uint)Marshal.SizeOf(typeof(TrustData));
            public IntPtr Policy=IntPtr.Zero,Sip=IntPtr.Zero;
            public uint UI=2,Revocation=0,Union=1;
            public IntPtr File;
            public uint Action=0;public IntPtr State=IntPtr.Zero,URL=IntPtr.Zero;
            public uint Flags=0x1000,Context=0;
        }
        [DllImport("wintrust.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,[In,Out]TrustData state);
        internal static void VerifyMicrosoft(string path){VerifyPublisher(path,"Microsoft Corporation");}
        internal static void VerifyPublisher(string path,string publisher){
            string full=Path.GetFullPath(path);
            if(!Path.GetExtension(full).Equals(".exe",StringComparison.OrdinalIgnoreCase))throw new IOException(L.T("Ожидается установщик EXE."));
            using(var guard=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read)){
                var file=new WinFile{Path=full,Handle=guard.SafeFileHandle.DangerousGetHandle()};var ptr=Marshal.AllocHGlobal(Marshal.SizeOf(file));
                try{
                    Marshal.StructureToPtr(file,ptr,false);
                    var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                    if(WinVerifyTrust(new IntPtr(-1),ref action,new TrustData{File=ptr})!=0)throw new IOException(L.T("Windows не подтвердила подпись выбранного файла."));
                }finally{Marshal.DestroyStructure(ptr,typeof(WinFile));Marshal.FreeHGlobal(ptr);}
                using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(full))){
                    if(!cert.GetNameInfo(X509NameType.SimpleName,false).Equals(publisher,StringComparison.OrdinalIgnoreCase))
                        throw new IOException(L.T("Установщик должен быть подписан ")+publisher+".");
                }
            }
        }
    }
}


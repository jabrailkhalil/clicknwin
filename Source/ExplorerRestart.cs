using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Clicknwin {
    // Limit Restart Manager to the exact shell process that owns this desktop.
    // Register by PID and creation time, never by a list of files or services.
    internal sealed class ExplorerRestart : IDisposable {
        const uint RmExplorer=4,RmShutdownOnlyRegistered=0x10;
        [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]
        static extern int RmRegisterResources(uint handle,uint files,IntPtr names,uint count,LockOwners.Unique[] apps,uint services,IntPtr serviceNames);
        [DllImport("rstrtmgr.dll")]static extern int RmShutdown(uint handle,uint flags,IntPtr callback);
        [DllImport("rstrtmgr.dll")]static extern int RmRestart(uint handle,uint flags,IntPtr callback);
        readonly uint session;
        bool active;
        internal ExplorerRestart(Process shell){
            if(!String.Equals(shell.MainModule.FileName,Path.Combine(Platform.Win,"explorer.exe"),StringComparison.OrdinalIgnoreCase) ||
                shell.SessionId!=Process.GetCurrentProcess().SessionId)
                throw new IOException(L.T("Окно Проводника принадлежит другому процессу или сеансу."));
            long ticks=shell.StartTime.ToFileTimeUtc();
            var app=new LockOwners.Unique{Id=(uint)shell.Id,Start=new System.Runtime.InteropServices.ComTypes.FILETIME{
                dwLowDateTime=(int)ticks,dwHighDateTime=(int)(ticks>>32)}};
            int error=LockOwners.RmStartSession(out session,0,new StringBuilder(33));
            if(error!=0)throw new Win32Exception(error);
            active=true;
            try{
                error=RmRegisterResources(session,0,IntPtr.Zero,1,new[]{app},0,IntPtr.Zero);
                if(error!=0)throw new Win32Exception(error);
                uint needed,count=1,flags;var items=new LockOwners.Info[1];
                error=LockOwners.RmGetList(session,out needed,ref count,items,out flags);
                var info=items[0];
                if(error!=0 || flags!=0 || count!=1 || !info.Restartable || info.Type!=RmExplorer ||
                   info.Proc.Id!=app.Id || info.Session!=shell.SessionId ||
                   info.Proc.Start.dwHighDateTime!=app.Start.dwHighDateTime || info.Proc.Start.dwLowDateTime!=app.Start.dwLowDateTime)
                    throw new IOException(L.T("Windows не подтвердила возможность перезапуска Проводника. Окна оставлены открытыми."));
            }catch{Dispose();throw;}
        }
        internal int Shutdown(){return RmShutdown(session,RmShutdownOnlyRegistered,IntPtr.Zero);}
        internal int Restart(){return RmRestart(session,0,IntPtr.Zero);}
        public void Dispose(){if(active){active=false;LockOwners.RmEndSession(session);}}
    }
}

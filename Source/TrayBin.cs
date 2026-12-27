using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using Forms=System.Windows.Forms;

namespace Clicknwin {
    // Standalone fallback for computers without MiniBin. Windows owns both the
    // contents and the confirmation UI. Only this small process runs at logon.
    internal static class TrayBin {
        const string Marker=@"Local\clicknwin.TrayBin.v1";
        [StructLayout(LayoutKind.Sequential)]struct Info{public int Size;public long Bytes,Items;}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHQueryRecycleBin(string path,ref Info data);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHEmptyRecycleBin(IntPtr owner,string path,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint PrivateExtractIcons(string file,int index,int x,int y,out IntPtr icon,out uint id,uint n,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        internal static bool ReadSize(out long items,out long bytes){
            var info=new Info{Size=Marshal.SizeOf(typeof(Info))};
            int hr=SHQueryRecycleBin(null,ref info);
            items=info.Items;bytes=info.Bytes;
            return hr==0 && items>=0 && bytes>=0;
        }
        internal static bool EmptyReviewed(IntPtr owner,BinSnapshot reviewed,System.Threading.CancellationToken ct){
            if(reviewed==null||reviewed.Count==0||!reviewed.Matches(BinSnapshot.Read(ct)))return false;
            ct.ThrowIfCancellationRequested();
            // Windows retains its final confirmation. The Shell API empties all
            // current items, so a change during that dialog cannot be excluded.
            if(SHEmptyRecycleBin(owner,null,0)!=0)return false;
            var after=BinSnapshot.Read(System.Threading.CancellationToken.None);
            return after!=null&&after.Count==0;
        }
        internal static bool Active{get{EventWaitHandle ev;if(!EventWaitHandle.TryOpenExisting(Marker,out ev))return false;ev.Dispose();return true;}}
        internal static void Stop(){EventWaitHandle ev;if(EventWaitHandle.TryOpenExisting(Marker,out ev))using(ev)ev.Set();}
        static Icon Artwork(int id){
            IntPtr h;uint index;
            if(PrivateExtractIcons(BlueResources.FileName,-id,32,32,out h,out index,1,0)!=1 || h==IntPtr.Zero)return (Icon)SystemIcons.Application.Clone();
            try{return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
        }
        internal static int Run(){
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,Marker,out first)){
                if(!first)return 0;
                Forms.Application.EnableVisualStyles();
                using(var empty=Artwork(55))using(var full=Artwork(54))
                using(var tray=new Forms.NotifyIcon())using(var menu=new Forms.ContextMenuStrip())
                using(var timer=new Forms.Timer{Interval=750}){
                    Action open=()=>Platform.Open("shell:RecycleBinFolder");
                    menu.Items.Add(L.T("Открыть корзину"),null,(s,e)=>open());
                    var clear=menu.Items.Add(L.T("Очистить корзину…"),null,(s,e)=>{
                        int hr=SHEmptyRecycleBin(IntPtr.Zero,null,0);
                        if(hr<0 && hr!=unchecked((int)0x800704C7))Forms.MessageBox.Show(L.T("Не удалось очистить корзину. Код ")+hr.ToString("X8"),Brand.DisplayName);
                    });
                    menu.Items.Add(new Forms.ToolStripSeparator());
                    menu.Items.Add(L.T("Открыть Click’n’Win"),null,(s,e)=>Platform.Open(Platform.Exe));
                    menu.Items.Add(L.T("Выход"),null,(s,e)=>Forms.Application.ExitThread());
                    tray.ContextMenuStrip=menu;tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)open();};
                    Action refresh=()=>{
                        var data=new Info{Size=Marshal.SizeOf(typeof(Info))};int result=SHQueryRecycleBin(null,ref data);
                        clear.Enabled=result==0 && data.Items>0;
                        tray.Icon=clear.Enabled?full:empty;
                        tray.Text=result==0?L.T("Корзина · ")+data.Items+" · "+Platform.Size(data.Bytes):L.T("Корзина");
                    };
                    int ticks=0;
                    timer.Tick+=(s,e)=>{if(signal.WaitOne(0))Forms.Application.ExitThread();else if(++ticks%8==0)refresh();};
                    refresh();tray.Visible=true;timer.Start();
                    try{Forms.Application.Run();}finally{timer.Stop();tray.Visible=false;}
                }
                return 0;
            }
        }
    }
}

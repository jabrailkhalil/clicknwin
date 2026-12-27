using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace Clicknwin {
    // The Recycle Bin is a virtual Shell folder. Keep only in-memory hashes of
    // its opaque child identifiers. Never resolve a path or open a deleted file.
    internal sealed class BinSnapshot {
        const int TimeLimitMs=3000, MaxItems=50000, MaxInput=64*1024*1024;
        static readonly SemaphoreSlim reader=new SemaphoreSlim(1,1);
        readonly HashSet<string> ids;
        internal readonly long Bytes;
        internal int Count {get{return ids.Count;}}
        BinSnapshot(HashSet<string> ids,long bytes){this.ids=ids;Bytes=bytes;}

        internal bool Matches(BinSnapshot current){
            return Count>0&&current!=null&&Count==current.Count&&Bytes==current.Bytes&&ids.SetEquals(current.ids);
        }
        static Tuple<long,long> Totals(){
            long items,bytes;
            return TrayBin.ReadSize(out items,out bytes)?Tuple.Create(items,bytes):null;
        }
        internal static BinSnapshot Read(CancellationToken ct){
            return ReadBounded(Totals,RecycleIds,TimeLimitMs,ct);
        }

        // A Shell extension may block inside an unmanaged call. Only one
        // read-only STA may remain outstanding. A late result cannot start
        // cleanup. The caller must receive and validate a completed snapshot.
        static BinSnapshot ReadBounded(Func<Tuple<long,long>> totals,Func<IEnumerable<byte[]>> children,
                                       int milliseconds,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            var clock=Stopwatch.StartNew();
            if(!reader.Wait(milliseconds,ct))return null;
            BinSnapshot result=null;
            Func<bool> stop=()=>ct.IsCancellationRequested||clock.ElapsedMilliseconds>=milliseconds;
            Thread worker;
            try{
                worker=new Thread(()=>{
                    try{result=Collect(totals,children,stop);}
                    catch(Exception){result=null;}
                    finally{reader.Release();}
                }){IsBackground=true,Name="Recycle Bin review"};
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }catch{reader.Release();throw;}
            while(!worker.Join(25)){
                ct.ThrowIfCancellationRequested();
                if(stop())return null;
            }
            ct.ThrowIfCancellationRequested();
            return stop()?null:result;
        }
        static BinSnapshot Collect(Func<Tuple<long,long>> totals,Func<IEnumerable<byte[]>> children,Func<bool> stop){
            if(stop())return null;
            var before=totals();
            if(stop()||before==null||before.Item1<0||before.Item1>MaxItems||before.Item2<0)return null;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            if(before.Item1==0)return before.Item2==0?new BinSnapshot(ids,0):null;
            int budget=MaxInput;
            using(var sha=SHA256.Create()){
                foreach(byte[] child in children()){
                    if(stop()||ids.Count>=before.Item1||child==null||child.Length<5||child.Length>budget||
                        BitConverter.ToUInt16(child,0)!=child.Length-2||BitConverter.ToUInt16(child,child.Length-2)!=0)
                        return null;
                    budget-=child.Length;
                    if(!ids.Add(Convert.ToBase64String(sha.ComputeHash(child))))return null;
                }
            }
            if(stop()||ids.Count!=before.Item1||!before.Equals(totals()))return null;
            return new BinSnapshot(ids,before.Item2);
        }

        [ComImport,Guid("000214E6-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder {
            [PreserveSig]int ParseDisplayName(IntPtr owner,IntPtr context,IntPtr name,IntPtr eaten,IntPtr pidl,IntPtr attributes);
            [PreserveSig]int EnumObjects(IntPtr owner,uint flags,out IEnumIDList items);
        }
        [ComImport,Guid("000214F2-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumIDList {
            [PreserveSig]int Next(uint count,out IntPtr item,out uint fetched);
        }
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHGetKnownFolderIDList(ref Guid folder,uint flags,IntPtr token,out IntPtr pidl);
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHBindToObject(IntPtr parent,IntPtr pidl,IntPtr context,ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)]out IShellFolder folder);
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern uint ILGetSize(IntPtr pidl);

        static IEnumerable<byte[]> RecycleIds(){
            var id=new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC"); // FOLDERID_RecycleBinFolder
            IntPtr pidl;
            if(SHGetKnownFolderIDList(ref id,0,IntPtr.Zero,out pidl)!=0||pidl==IntPtr.Zero)throw new IOException();
            try{foreach(var child in ChildIds(pidl))yield return child;}
            finally{Marshal.FreeCoTaskMem(pidl);}
        }
        static IEnumerable<byte[]> ChildIds(IntPtr pidl){
            var iid=typeof(IShellFolder).GUID;
            IShellFolder folder=null;
            IEnumIDList items=null;
            try{
                if(SHBindToObject(IntPtr.Zero,pidl,IntPtr.Zero,ref iid,out folder)!=0||folder==null)throw new IOException();
                const uint folders=0x20,files=0x40,hidden=0x80,systemHidden=0x10000;
                // S_FALSE here would contradict the positive count at the start.
                if(folder.EnumObjects(IntPtr.Zero,folders|files|hidden|systemHidden,out items)!=0||items==null)throw new IOException();
                while(true){
                    IntPtr child;
                    uint fetched;
                    int hr=items.Next(1,out child,out fetched);
                    if(hr<0)throw new IOException();
                    try{
                        if(hr==1&&fetched==0&&child==IntPtr.Zero)yield break;
                        if(hr!=0||fetched!=1||child==IntPtr.Zero)throw new IOException();
                        uint length=ILGetSize(child);
                        if(length<5||length>UInt16.MaxValue+2)throw new IOException();
                        var data=new byte[length];
                        Marshal.Copy(child,data,0,data.Length);
                        yield return data;
                    }finally{if(child!=IntPtr.Zero)Marshal.FreeCoTaskMem(child);}
                }
            }finally{
                if(items!=null)Marshal.ReleaseComObject(items);
                if(folder!=null)Marshal.ReleaseComObject(folder);
            }
        }
    }
}

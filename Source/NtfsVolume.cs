using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Threading;
using System.Threading.Tasks;

namespace Clicknwin {
    // All operations are read-only. Only a fixed local drive root is eligible.
    // No privilege changes, journal creation, volume locks or user data streams.
    internal sealed class NtfsVolume:IDisposable {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path,uint access,int share,IntPtr security,int disposition,int flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle volume,uint code,byte[] input,int length,[Out]byte[] output,int capacity,out int bytes,IntPtr overlap);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFilePointerEx(SafeFileHandle handle,long distance,out long position,int mode);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool ReadFile(SafeFileHandle handle,IntPtr buffer,int size,out int read,IntPtr overlapped);

        const uint VolumeData=0x90064,FileRecord=0x90068,QueryJournal=0x900f4,ReadJournal=0x900bb;
        readonly SafeFileHandle handle;
        readonly long clusters,first;
        internal readonly long Serial,Length;
        internal readonly int Cluster,Stride;
        static IOException Failure(){return new IOException("NTFS: "+new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);}
        internal static void Require(bool ok){if(!ok)throw new InvalidDataException("NTFS metadata");}
        internal static int U16(byte[] b,int i){return b[i]|(b[i+1]<<8);}
        internal static int I32(byte[] b,int i){return b[i]|(b[i+1]<<8)|(b[i+2]<<16)|(b[i+3]<<24);}
        internal static long I64(byte[] b,int i){return (uint)I32(b,i)|((long)I32(b,i+4)<<32);}
        int Query(uint operation,byte[] input,byte[] output){
            int n;
            if(!DeviceIoControl(handle,operation,input,input==null?0:input.Length,output,output.Length,out n,IntPtr.Zero))throw Failure();
            Require(n>=0&&n<=output.Length);return n;
        }
        internal NtfsVolume(string root){
            Require(root.Length==3&&root[1]==':'&&root[2]=='\\'&&Char.ToUpperInvariant(root[0])>='A'&&Char.ToUpperInvariant(root[0])<='Z');
            var drive=new DriveInfo(root);
            Require(drive.DriveType==DriveType.Fixed&&drive.DriveFormat=="NTFS");
            handle=CreateFileW(@"\\.\"+root.Substring(0,2),0x80000000,7,IntPtr.Zero,3,0,IntPtr.Zero);
            try{
                if(handle.IsInvalid)throw Failure();
                var b=new byte[128];Require(Query(VolumeData,null,b)>=104&&U16(b,100)==3&&U16(b,102)==1);
                Serial=I64(b,0);clusters=I64(b,16);Cluster=I32(b,44);Stride=I32(b,48);Length=I64(b,56);first=I64(b,64);
                Require((Stride==1024||Stride==4096)&&Cluster>=Stride&&Cluster<=65536&&(Cluster&(Cluster-1))==0);
                Require(clusters>0&&clusters<=Int64.MaxValue/Cluster&&Length>0&&Length%Stride==0&&first>0&&first<clusters);
            }catch{Dispose();throw;}
        }
        public void Dispose(){handle.Dispose();}

        internal struct Extent {
            internal long Start,Bytes;
        }
        // Decode the mapping pairs only for record zero's unnamed, nonresident
        // DATA stream. Reject sparse, incomplete or multi-segment maps.
        internal List<Extent> Map(){
            var b=new byte[Stride+16];
            int n=Query(FileRecord,new byte[8],b);
            int start=12,end=start+Stride;
            Require(n>=end&&I64(b,0)==0&&I32(b,8)==Stride&&I32(b,start)==0x454c4946);
            int attr=start+U16(b,start+20);
            Require(attr>=start+48);
            while(attr<=end-64){
                int type=I32(b,attr),length=I32(b,attr+4);
                Require(length>=24&&length<=end-attr&&type!=-1);
                if(type==128&&b[attr+9]==0){
                    Require(b[attr+8]==1&&length>=64&&U16(b,attr+12)==0&&I64(b,attr+16)==0&&I64(b,attr+48)>=Length);
                    int pos=attr+U16(b,attr+32),limit=attr+length;
                    Require(pos>=attr+64&&pos<limit);
                    long lcn=0,total=0;
                    var result=new List<Extent>();
                    while(pos<limit&&b[pos]!=0){
                        int header=b[pos++],width=header&15,delta=header>>4;
                        Require(width>=1&&width<=8&&delta>=1&&delta<=8&&pos<=limit-width-delta);
                        long count=0;
                        for(int i=0;i<width;i++)count|=(long)b[pos++]<<(8*i);
                        long change=0;
                        for(int i=0;i<delta;i++)change|=(long)b[pos++]<<(8*i);
                        int shift=64-8*delta;change=(change<<shift)>>shift;
                        lcn=checked(lcn+change);
                        Require(count>0&&lcn>0&&lcn<=clusters-count&&(result.Count!=0||lcn==first));
                        total=checked(total+count);
                        result.Add(new Extent{Start=lcn*Cluster,Bytes=count*Cluster});
                    }
                    Require(pos<limit&&total==I64(b,attr+24)+1&&total>=1+(Length-1)/Cluster);
                    return result;
                }
                attr+=length;
            }
            throw new InvalidDataException("NTFS: $MFT");
        }
        internal void Blocks(Action<IntPtr,int,long> parse,CancellationToken cancel){
            var extents=Map();
            const int batch=4*1024*1024;
            // Keep at most one read and one parser in flight. The parser owns
            // its buffer until joined, including on cancellation or a short read.
            IntPtr mem=Marshal.AllocHGlobal(2*batch+65535);
            Task parsing=null;
            try{
                IntPtr aligned=new IntPtr((mem.ToInt64()+65535)&~65535L);
                long remaining=Length;int offset=0;
                foreach(var extent in extents){
                    if(remaining==0)break;
                    long position;
                    if(!SetFilePointerEx(handle,extent.Start,out position,0)||position!=extent.Start)throw Failure();
                    long left=Math.Min(remaining,extent.Bytes);
                    while(left>0){
                        cancel.ThrowIfCancellationRequested();
                        int want=(int)Math.Min(batch,left),n;
                        IntPtr buffer=IntPtr.Add(aligned,offset);
                        if(!ReadFile(handle,buffer,want,out n,IntPtr.Zero)||n!=want)throw Failure();
                        if(parsing!=null)parsing.GetAwaiter().GetResult();
                        long firstRecord=(Length-remaining)/Stride;
                        parsing=Task.Run(()=>parse(buffer,want,firstRecord));
                        offset=batch-offset;
                        left-=n;remaining-=n;
                    }
                }
                if(parsing!=null){parsing.GetAwaiter().GetResult();parsing=null;}
                Require(remaining==0);
                // Discard the whole attempt if the map moved underneath the scan.
                var now=Map();Require(now.Count==extents.Count);
                for(int i=0;i<now.Count;i++)Require(now[i].Start==extents[i].Start&&now[i].Bytes==extents[i].Bytes);
            }finally{
                try{if(parsing!=null)parsing.GetAwaiter().GetResult();}
                finally{Marshal.FreeHGlobal(mem);}
            }
        }

        internal struct Cursor {
            internal long Serial,Journal,Next;
            internal bool Valid {get{return Journal!=0;}}
            internal bool Accept(long serial,long journal,long first,long next){
                return Valid&&Serial==serial&&Journal==journal&&Next>=first&&Next<=next;
            }
        }
        internal Cursor Checkpoint(){
            long firstUsn;return Checkpoint(out firstUsn);
        }
        Cursor Checkpoint(out long firstUsn){
            var data=new byte[80];Require(Query(QueryJournal,null,data)>=56);
            firstUsn=Math.Max(I64(data,8),I64(data,24));
            return new Cursor{Serial=Serial,Journal=I64(data,0),Next=I64(data,16)};
        }
        // Drain a bounded interval, never advance past an incomplete buffer.
        internal Cursor Changes(Cursor cursor,HashSet<long> parents,CancellationToken cancel){
            long firstUsn;
            var target=Checkpoint(out firstUsn);
            Require(cursor.Accept(Serial,target.Journal,firstUsn,target.Next));
            if(cursor.Next==target.Next)return cursor;
            var input=new byte[40];var buffer=new byte[256*1024];
            // All updates except pure close records. A folder rename contributes
            // both old and new parent IDs. Timeouts/BytesToWaitFor stay zero.
            Buffer.BlockCopy(BitConverter.GetBytes(0x7fffffffu),0,input,8,4);
            Buffer.BlockCopy(BitConverter.GetBytes(cursor.Journal),0,input,32,8);
            int pages=0;
            while(cursor.Next<target.Next){
                cancel.ThrowIfCancellationRequested();
                Require(++pages<=128);
                Buffer.BlockCopy(BitConverter.GetBytes(cursor.Next),0,input,0,8);
                int n=Query(ReadJournal,input,buffer);
                Require(n>=8);
                long resume=I64(buffer,0);Require(resume>cursor.Next);
                for(int p=8;p<n;){
                    Require(n-p>=60&&U16(buffer,p+4)==2);
                    int len=I32(buffer,p);Require(len>=60&&len<=n-p&&(len&7)==0);
                    parents.Add(I64(buffer,p+16));Require(parents.Count<=8192);
                    p+=len;
                }
                cursor.Next=resume;
            }
            return cursor;
        }
    }
}

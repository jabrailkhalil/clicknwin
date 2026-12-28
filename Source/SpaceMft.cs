using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Clicknwin {
    internal sealed partial class SpaceScan {
        internal bool FromMft;
        internal FindIndex NameIndex;
        internal string Fallback;
        internal NtfsVolume.Cursor Journal;
        static bool CanReadTable(string root){
            return root.Length==3&&Platform.Admin&&new DriveInfo(root).DriveType==DriveType.Fixed;
        }
        // Keep the result private until every page has been verified. A failed
        // read may not contribute rows or partial totals to the directory scan.
        static SpaceScan Table(string root,CancellationToken cancel,Action<SpaceProgress> progress,ManualResetEventSlim gate,bool namesOnly,bool notifications){
            using(var volume=new NtfsVolume(root)){
                var scan=new SpaceScan(root,cancel,progress){running=gate,FromMft=true};
                try{
                    try{scan.Journal=volume.Checkpoint();}catch(IOException){}catch(InvalidDataException){}
                    new MftReader(scan,volume).Read(namesOnly,notifications);
                    if(namesOnly)scan.NameIndex.FinishTable(scan,cancel);
                    else scan.Sum(true);
                    return scan;
                }finally{scan.running=null;scan.progress=null;}
            }
        }

        sealed class MftReader {
            struct RecordData {
                internal string Name;
                internal long Parent,Size,Allocation,Time;
                internal uint Attributes;
                internal ushort Sequence;
                internal bool Directory {get{return (Attributes&DirectoryBit)!=0;}}
            }
            struct OtherName {
                internal long Target,Parent;
                internal string Name;
            }
            readonly SpaceScan scan;
            readonly NtfsVolume volume;
            readonly RecordData[] records;
            readonly SpaceFolder[] folders;
            readonly HashSet<long> compressedFiles=new HashSet<long>();
            readonly List<OtherName> names=new List<OtherName>();
            readonly Dictionary<long,RecordData> extra=new Dictionary<long,RecordData>();
            readonly byte[] block=new byte[4*1024*1024];
            readonly int stride;
            const long Mask=0xffffffffffffL;
            const int RootId=5;
            internal MftReader(SpaceScan scan,NtfsVolume volume){
                this.scan=scan;this.volume=volume;stride=volume.Stride;
                long count=volume.Length/stride;
                NtfsVolume.Require(count>16&&count<=12000000);
                records=new RecordData[(int)count];
                folders=new SpaceFolder[records.Length];
            }
            // Restore the two overwritten bytes at the end of each transfer
            // stride only after checking the update sequence across the record.
            internal static bool Restore(byte[] b,int at,int stride){
                int usa=NtfsVolume.U16(b,at+4),count=NtfsVolume.U16(b,at+6);
                if(usa<42||count!=1+stride/512||usa+count*2>510||usa+count*2>NtfsVolume.U16(b,at+20))return false;
                usa+=at;
                for(int i=1;i<count;i++){
                    int end=at+512*i-2;
                    if(b[end]!=b[usa]||b[end+1]!=b[usa+1])return false;
                    b[end]=b[usa+i*2];b[end+1]=b[usa+i*2+1];
                }
                return true;
            }
            void ParseBlock(IntPtr ptr,int count,long first){
                Marshal.Copy(ptr,block,0,count);
                for(int off=0;off<count;off+=stride){
                    int id=(int)first+off/stride;
                    if((id&1023)==0)scan.Check();
                    if(id<16&&id!=RootId)continue;
                    int flags=NtfsVolume.U16(block,off+22);
                    if((flags&1)==0)continue;
                    NtfsVolume.Require(NtfsVolume.I32(block,off)==0x454c4946&&Restore(block,off,stride));
                    Parse(id,off,flags);
                }
                if(scan.progress!=null&&scan.clock.ElapsedMilliseconds>=180){
                    scan.progress(new SpaceProgress(scan,scan.Root.Name+"   ·   MFT   "+((first+count/stride)*100/records.Length)+"%"));
                    scan.clock.Restart();
                }
            }
            void Parse(int number,int at,int flags){
                var b=block;
                int used=NtfsVolume.I32(b,at+24),start=NtfsVolume.U16(b,at+20);
                NtfsVolume.Require(used>=52&&used<=stride&&start>=48&&start<=used-4&&NtfsVolume.I32(b,at+44)==number);
                long parentRecord=NtfsVolume.I64(b,at+32);
                var r=new RecordData{Sequence=(ushort)NtfsVolume.U16(b,at+16)};
                long id=parentRecord!=0?parentRecord:(uint)number|((long)r.Sequence<<48);
                int p=at+start,end=at+used;
                bool hasData=false,standard=false;
                while(p<=end-4){
                    int type=NtfsVolume.I32(b,p);
                    if(type==-1)break;
                    NtfsVolume.Require(p<=end-24);
                    int len=NtfsVolume.I32(b,p+4);
                    NtfsVolume.Require(len>=24&&len<=end-p&&(len&7)==0);
                    if(type==16||type==48||type==192&&b[p+8]==0||type==128&&b[p+9]==0){
                        if(b[p+8]==0){
                            int size=NtfsVolume.I32(b,p+16),value=NtfsVolume.U16(b,p+20);
                            NtfsVolume.Require(value>=24&&size>=0&&value<=len-size);
                            int v=p+value;
                            if(type==16){
                                NtfsVolume.Require(size>=36);
                                standard=true;r.Time=NtfsVolume.I64(b,v+8);
                                // On disk 0x40000 marks extended attributes. Only the
                                // directory enumeration API reuses it for RECALL_ON_OPEN.
                                r.Attributes=(uint)NtfsVolume.I32(b,v+32)&~0x40000u;
                            }else if(type==48){
                                NtfsVolume.Require(size>=66);
                                int chars=b[v+64];
                                NtfsVolume.Require(chars>0&&66+chars*2<=size);
                                // Namespace 2 is the DOS alias, not a second link.
                                if(b[v+65]!=2){
                                    long parent=NtfsVolume.I64(b,v);
                                    string name=Encoding.Unicode.GetString(b,v+66,chars*2);
                                    NtfsVolume.Require(name.IndexOf('\\')<0&&name.IndexOf('/')<0&&name.IndexOf(':')<0&&name.IndexOf('\0')<0&&
                                        (number==RootId||name!="."&&name!=".."));
                                    if(r.Name==null&&parentRecord==0){r.Name=name;r.Parent=parent;}
                                    else names.Add(new OtherName{Target=id,Parent=parent,Name=name});
                                }
                            }else if(type==192){
                                // WOF is file compression, not a path redirect.
                                if(size>=4&&(uint)NtfsVolume.I32(b,v)==0x80000017u)compressedFiles.Add(id);
                            }else{
                                // Match the allocation reported by directory enumeration.
                                r.Size=size;r.Allocation=(size+7)&~7;hasData=true;
                            }
                        }else{
                            NtfsVolume.Require(type==128&&b[p+8]==1&&len>=64);
                            if(NtfsVolume.I64(b,p+16)==0){
                                bool compressed=(NtfsVolume.U16(b,p+12)&0x8001)!=0;
                                NtfsVolume.Require(!compressed||len>=72);
                                r.Size=NtfsVolume.I64(b,p+48);
                                r.Allocation=NtfsVolume.I64(b,p+(compressed?64:40));
                                NtfsVolume.Require(r.Size>=0&&r.Allocation>=0);hasData=true;
                            }
                        }
                    }
                    p+=len;
                }
                NtfsVolume.Require(p<=end-4&&NtfsVolume.I32(b,p)==-1);
                if(parentRecord!=0){
                    if(hasData)extra[parentRecord]=r;
                    return;
                }
                NtfsVolume.Require(standard);
                if((flags&2)!=0)r.Attributes|=DirectoryBit;
                records[number]=r;
                if((r.Attributes&Exclude)==0){
                    if(r.Directory)scan.Folders++;
                    else{scan.Files++;scan.Bytes+=r.Size;}
                }
            }
            int Resolve(long reference){
                long n=reference&Mask;
                return n>0&&n<records.Length&&records[n].Sequence==(ushort)((ulong)reference>>48)?(int)n:0;
            }
            long Reference(int index){return (uint)index|((long)records[index].Sequence<<48);}
            SpaceFolder Directory(int index,int depth){
                if(index==0)return null;
                if(folders[index]!=null)return folders[index];
                NtfsVolume.Require(depth<512);
                var item=records[index];
                if(!item.Directory||item.Name==null||(item.Attributes&Exclude)!=0)return null;
                var parent=Directory(Resolve(item.Parent),depth+1);
                if(parent==null)return null;
                var child=new SpaceFolder(item.Name,parent){Identity=Reference(index)};
                if(scan.NameIndex!=null)scan.NameIndex.TableFolder(child);
                else{
                    if(parent.Children==null)parent.Children=new List<SpaceFolder>();
                    parent.Children.Add(child);parent.Folders++;
                }
                scan.Folders++;
                return folders[index]=child;
            }
            void Add(int number,long parentId,string name){
                var parent=folders[Resolve(parentId)];
                if(parent==null)return;
                var r=records[number];
                if(!r.Directory&&(r.Attributes&0x400)!=0&&compressedFiles.Contains(Reference(number)))
                    r.Attributes&=~0x400u;
                if((r.Attributes&Exclude)!=0){
                    scan.Skip(parent,parent.Location,name,r.Attributes);scan.Skipped++;return;
                }
                if(r.Directory)return;
                if(scan.NameIndex!=null)scan.NameIndex.TableFile(parent,name,r.Size);
                else scan.Record(parent,null,name,r.Attributes,r.Size,r.Allocation,r.Time,Reference(number));
                scan.Files++;scan.Bytes+=r.Size;
            }
            internal void Read(bool namesOnly,bool notifications){
                volume.Blocks(ParseBlock,scan.cancel);
                scan.Check();
                long estimate=scan.Files+scan.Folders+names.Count,dirs=scan.Folders;
                scan.Files=scan.Folders=scan.Bytes=0;
                foreach(var pair in extra){
                    int n=Resolve(pair.Key);
                    if(n!=0){records[n].Size=pair.Value.Size;records[n].Allocation=pair.Value.Allocation;}
                }
                NtfsVolume.Require(records[RootId].Directory&&records[RootId].Name==".");
                folders[RootId]=scan.Root;scan.Root.Identity=Reference(RootId);
                if(namesOnly)scan.NameIndex=new FindIndex(scan,estimate,dirs,notifications);
                for(int i=0;i<names.Count;i++){
                    var alias=names[i];int target=Resolve(alias.Target);
                    if(target==0||records[target].Name!=null)continue;
                    records[target].Parent=alias.Parent;records[target].Name=alias.Name;
                    names[i]=new OtherName();
                }
                for(int i=16;i<records.Length;i++){
                    if((i&4095)==0)scan.Check();
                    if(records[i].Directory)Directory(i,0);
                }
                // Keep hard-link attribution consistent with directory scans.
                Comparison<SpaceFolder> byName=(a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);
                if(!namesOnly)for(int i=0;i<folders.Length;i++){
                    if((i&4095)==0)scan.Check();
                    var f=folders[i];
                    if(f!=null&&f.Children!=null&&f.Children.Count>1)f.Children.Sort(byName);
                }
                for(int i=16;i<records.Length;i++){
                    if((i&4095)==0)scan.Check();
                    if(records[i].Name!=null)Add(i,records[i].Parent,records[i].Name);
                }
                foreach(var link in names){
                    scan.Check();int target=Resolve(link.Target);
                    if(target!=0)Add(target,link.Parent,link.Name);
                }
            }
        }
    }
}

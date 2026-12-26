using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Threading;

namespace Clicknwin {
    // A compact, mutable index. Names are shared with FreeSpace, but the result tree
    // can be collected independently. Full paths are assembled for visible hits.
    internal sealed partial class FindIndex {
        struct Item {
            internal string Name;
            internal int Parent,First,Next;
            internal long Identity;
            internal uint Mask;
            internal long Size;
            internal bool Folder {get{return Size<0;}}
            internal Item(string name,int parent,long size){
                Name=name;Parent=parent;Size=size;Mask=Letters(name);First=Next=0;Identity=0;
            }
        }
        internal sealed class Hit {
            internal string Name,Path,Root,AppId;
            internal bool App,Tried;
            internal System.Windows.Media.Imaging.BitmapSource Art;
            internal long Size;
            internal bool Folder;
        }
        internal sealed class Matches {
            internal const int Limit=200;
            internal long Total;
            internal readonly List<Hit> Results=new List<Hit>();
        }
        Item[] items;
        int used,free,count;
        readonly Dictionary<long,int> foldersById;
        NtfsVolume.Cursor cursor;
        internal readonly string Root;
        internal readonly long Skipped;
        internal readonly DateTime Started;
        internal int Count{get{return Volatile.Read(ref count);}}
        // A 32-bit signature of adjacent character pairs skips most unrelated
        // names. A full ordinal comparison still decides every match.
        static uint Letters(string name){
            uint mask=0;int last=0;
            for(int j=0;j<name.Length;j++){
                int c=name[j];
                if(Char.IsSurrogate((char)c))return UInt32.MaxValue;
                if(c>=128)c=Char.ToUpperInvariant((char)c);
                else if(c>=97&&c<=122)c-=32;
                if(j>0)mask|=1u<<((last*19+c*7)^(last>>5)^(c>>3));
                last=c;
            }
            return mask;
        }
        internal FindIndex(SpaceScan scan,CancellationToken cancel):this(scan,cancel,false){}
        FindIndex(SpaceScan scan,CancellationToken cancel,bool notifications){
            var root=scan.Root;Root=root.Name;Skipped=root.Skipped;Started=scan.Started;
            if(!notifications)cursor=scan.Journal;
            if(cursor.Valid)foldersById=new Dictionary<long,int>(checked((int)root.Folders+1));
            items=new Item[checked((int)(root.Files+root.Folders+1)+1024)];
            AppendTree(root,-1,cancel);
            if(count!=root.Files+root.Folders)throw new IOException(L.S("Повторите сканирование.","Rescan the folder.","请重新扫描文件夹。"));
        }
        void AppendTree(SpaceFolder root,int parent,CancellationToken cancel){
            var pending=new Stack<KeyValuePair<SpaceFolder,int>>();
            pending.Push(new KeyValuePair<SpaceFolder,int>(root,parent));
            while(pending.Count>0){
                cancel.ThrowIfCancellationRequested();
                var visit=pending.Pop();var node=visit.Key;
                int id=Append(new Item(node.Name,visit.Value,~node.Bytes){Identity=node.Identity});
                if(node.Children!=null)for(int i=node.Children.Count-1;i>=0;i--)
                    pending.Push(new KeyValuePair<SpaceFolder,int>(node.Children[i],id));
                if(node.Leaves!=null)foreach(var f in node.Leaves){
                    if((count&1023)==0)cancel.ThrowIfCancellationRequested();
                    Append(new Item(f.Name,id,f.Bytes));
                }
            }
        }
        int Append(Item item){
            int id;
            if(free!=0){id=free;free=items[id].Next;}
            else{
                if(used==items.Length)Array.Resize(ref items,checked(used+Math.Max(4096,used/16)));
                id=used++;
            }
            if(item.Parent>=0){item.Next=items[item.Parent].First;items[item.Parent].First=id;count++;}
            if(foldersById!=null&&item.Identity!=0)foldersById[item.Identity]=id;
            items[id]=item;
            return id;
        }
        string Location(int i){
            var names=new Stack<string>();
            while(i>0){names.Push(items[i].Name);i=items[i].Parent;}
            return names.Count==0?Root:Root.TrimEnd('\\')+"\\"+String.Join("\\",names);
        }

        static bool Glob(string name,string pattern){
            int p=0,i=0,retry=-1,star=-1;
            while(i<name.Length){
                if(p<pattern.Length&&(pattern[p]=='?'||Char.ToUpperInvariant(name[i])==Char.ToUpperInvariant(pattern[p]))){p++;i++;}
                else if(p<pattern.Length&&pattern[p]=='*'){star=p++;retry=i;}
                else if(star<0)return false;
                else{p=star+1;i=++retry;}
            }
            while(p<pattern.Length&&pattern[p]=='*')p++;
            return p==pattern.Length;
        }
        static string[] Terms(string raw){
            bool quoted=false;
            var results=new List<string>();var term=new StringBuilder();
            foreach(char c in raw.Replace('/','\\')){
                if(c=='"'){quoted=!quoted;continue;}
                if(!quoted&&Char.IsWhiteSpace(c)){if(term.Length!=0){results.Add(term.ToString());term.Clear();}}
                else term.Append(c);
            }
            if(term.Length!=0)results.Add(term.ToString());
            return results.ToArray();
        }
        internal static Matches Search(FindIndex[] indexes,string query,int kind,CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            var report=new Matches();
            var terms=Terms(query);
            if(terms.Length==0)return report;
            const StringComparison comparison=StringComparison.OrdinalIgnoreCase;
            uint mask=0;
            var suffix=new bool[terms.Length];var wildcard=new bool[terms.Length];var exclude=new bool[terms.Length];
            var dirs=new string[terms.Length];var extensions=new string[terms.Length][];
            for(int j=0;j<terms.Length;j++){
                if(terms[j].Length>1&&terms[j][0]=='!'){exclude[j]=true;terms[j]=terms[j].Substring(1);}
                if(terms[j].StartsWith("ext:",comparison)){
                    extensions[j]=Array.ConvertAll(terms[j].Substring(4).Split(';'),x=>"."+x.TrimStart('.'));
                    continue;
                }
                if(terms[j].Length==2&&terms[j][1]==':')terms[j]+="\\";
                int sep=terms[j].LastIndexOf('\\');
                if(sep>=0){
                    dirs[j]=terms[j].Substring(0,sep);
                    terms[j]=terms[j].Substring(sep+1);
                }
                if(terms[j].StartsWith("*.",StringComparison.Ordinal)&&terms[j].IndexOf('*',1)<0&&terms[j].IndexOf('?')<0){
                    suffix[j]=true;terms[j]=terms[j].Substring(1);
                }else wildcard[j]=terms[j].IndexOf('*')>=0||terms[j].IndexOf('?')>=0;
                if(!exclude[j]&&!wildcard[j]){
                    uint termMask=Letters(terms[j]);if(termMask!=UInt32.MaxValue)mask|=termMask;
                }
            }
            var ranks=new[]{new List<Hit>(),new List<Hit>(),new List<Hit>()};
            foreach(var index in indexes)lock(index){
                cancel.ThrowIfCancellationRequested();
                var data=index.items;int lastParent=-2;string parent=null;
                for(int i=1;i<index.used;i++){
                    if((i&1023)==0)cancel.ThrowIfCancellationRequested();
                    if((data[i].Mask&mask)!=mask||data[i].Name==null||kind==1&&data[i].Folder||kind==2&&!data[i].Folder)continue;
                    string name=data[i].Name;
                    bool match=true;
                    for(int t=0;t<terms.Length;t++){
                        string term=terms[t];
                        if(extensions[t]!=null){
                            match=false;
                            if(!data[i].Folder)foreach(string ext in extensions[t])if(name.EndsWith(ext,comparison)){match=true;break;}
                        }else if(suffix[t])match=!data[i].Folder&&name.EndsWith(term,comparison);
                        else if(wildcard[t])match=Glob(name,term);
                        else if(dirs[t]!=null)match=name.StartsWith(term,comparison);
                        else match=name.IndexOf(term,comparison)>=0;
                        if(match&&dirs[t]!=null){
                            if(lastParent!=data[i].Parent){lastParent=data[i].Parent;parent=index.Location(lastParent).TrimEnd('\\');}
                            var dir=dirs[t];
                            match=dir.Length==0||parent.EndsWith(dir,comparison)||
                                (parent.Length>dir.Length&&parent[dir.Length]=='\\'&&parent.StartsWith(dir,comparison));
                        }
                        if(exclude[t])match=!match;
                        if(!match)break;
                    }
                    if(!match)continue;
                    report.Total++;
                    int rank=String.Equals(name,query,comparison)?0:name.StartsWith(terms[0],comparison)?1:2;
                    if(ranks[rank].Count<Matches.Limit){
                        var entry=data[i];
                        ranks[rank].Add(new Hit{Name=name,Path=index.Location(i),Root=index.Root,Folder=entry.Folder,Size=entry.Folder?~entry.Size:entry.Size});
                    }
                }
            }
            foreach(var group in ranks)foreach(var hit in group){
                if(report.Results.Count==Matches.Limit)return report;
                report.Results.Add(hit);
            }
            return report;
        }
    }
}

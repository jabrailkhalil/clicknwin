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
        internal long Skipped {get;private set;}
        internal readonly DateTime Started;
        internal int Count{get{return Volatile.Read(ref count);}}
        internal FindIndex(SpaceScan scan,CancellationToken cancel):this(scan,cancel,false){}
        FindIndex(string root){
            Root=root;Started=DateTime.Now;
            items=new Item[16384];
            Append(new Item(root,-1,~0L));
        }
        // Build directly from the validated NTFS names. Search needs neither
        // allocation accounting nor a second copy of every file in a SpaceFolder.
        internal FindIndex(SpaceScan scan,long capacity,long directories,bool notifications){
            Root=scan.Root.Name;Started=scan.Started;
            if(!notifications)cursor=scan.Journal;
            if(cursor.Valid)foldersById=new Dictionary<long,int>(checked((int)directories+1));
            items=new Item[checked((int)capacity+1024)];
            Append(new Item(Root,-1,~0L){Identity=scan.Root.Identity});
        }
        internal void TableFolder(SpaceFolder folder){
            folder.SearchId=Append(new Item(folder.Name,folder.Parent.SearchId,~0L){Identity=folder.Identity});
        }
        internal void TableFile(SpaceFolder parent,string name,long bytes){
            Append(new Item(name,parent.SearchId,bytes));
            items[parent.SearchId].Size-=bytes;
        }
        internal void FinishTable(SpaceScan scan,CancellationToken token){
            if(count!=scan.Files+scan.Folders)throw new InvalidDataException("NTFS index");
            // Directory IDs precede files and every parent precedes its children.
            for(int i=checked((int)scan.Folders);i>0;i--){
                if((i&4095)==0)token.ThrowIfCancellationRequested();
                items[items[i].Parent].Size-=~items[i].Size;
            }
            if(~items[0].Size!=scan.Bytes)throw new InvalidDataException("NTFS sizes");
            Skipped=scan.Skipped;
        }
        // The parent has already been published. Only complete directory batches
        // are visible to a query, and no filesystem read holds this lock.
        void AddDirectory(SpaceFolder folder,CancellationToken token){
            lock(this){
                token.ThrowIfCancellationRequested();
                int parent=folder.SearchId;
                if(folder.Children!=null)foreach(var child in folder.Children)
                    child.SearchId=Append(new Item(child.Name,parent,~0L){Identity=child.Identity});
                if(folder.Leaves!=null)foreach(var file in folder.Leaves){
                    if((count&1023)==0)token.ThrowIfCancellationRequested();
                    Append(new Item(file.Name,parent,file.Bytes));
                }
                if(folder.Bytes!=0)Adjust(parent,folder.Bytes);
            }
        }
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
                if(used==items.Length)Array.Resize(ref items,checked(used+Math.Max(4096,Math.Min(262144,used/2))));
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

        static char Fold(char c){
            if(c>=128)return Char.ToUpperInvariant(c);
            return c>='a'&&c<='z'?(char)(c-32):c;
        }
        static bool Glob(string name,string pattern){
            int p=0,i=0,retry=-1,star=-1;
            // Match a fixed suffix from the end without retrying every prefix.
            // A question mark consumes a Unicode scalar, including a UTF-16 pair.
            if(pattern.Length>0&&pattern[0]=='*'&&pattern.IndexOf('*',1)<0){
                i=name.Length;
                for(p=pattern.Length-1;p>0;p--){
                    if(i==0)return false;
                    i--;
                    if(pattern[p]=='?'){
                        if(i>0&&Char.IsSurrogatePair(name,i-1))i--;
                    }else if(Fold(name[i])!=Fold(pattern[p]))return false;
                }
                return true;
            }
            while(i<name.Length){
                if(p<pattern.Length&&pattern[p]=='?'){p++;i+=Char.IsSurrogatePair(name,i)?2:1;}
                else if(p<pattern.Length&&Fold(name[i])==Fold(pattern[p])){p++;i++;}
                else if(p<pattern.Length&&pattern[p]=='*'){star=p++;retry=i;}
                else if(star<0)return false;
                else{p=star+1;retry+=Char.IsSurrogatePair(name,retry)?2:1;i=retry;}
            }
            while(p<pattern.Length&&pattern[p]=='*')p++;
            return p==pattern.Length;
        }
        static string PlainPath(string path){
            return path.Length>=7&&path.StartsWith(@"\\?\",StringComparison.Ordinal)&&path[5]==':'&&path[6]=='\\'
                ?path.Substring(4):path;
        }
        internal struct Term {
            internal readonly string Text;
            internal readonly bool Exclude;
            internal Term(string text,bool negative){
                Exclude=negative&&text.Length>1;
                Text=PlainPath(Exclude?text.Substring(1):text);
            }
        }
        internal static Term[] Terms(string raw){
            bool quoted=false,negative=false;
            var results=new List<Term>();var term=new StringBuilder();
            raw=PlainPath(raw.Replace('/','\\'));
            // A path pasted from Explorer may have spaces and no quotes.
            // Keep the entire absolute path before optional query operators.
            if(raw.Length>=3&&raw[1]==':'&&raw[2]=='\\'){
                int split=raw.Length,leaf=3;
                bool mask=false;
                for(int pos=3;pos<raw.Length;pos++){
                    char c=raw[pos];
                    // Keep the normal tokenizer for quoted path components.
                    // Quotes in a later filter must not split an earlier path.
                    if(c=='"'){split=-1;break;}
                    if(c=='\\'){leaf=pos+1;mask=false;continue;}
                    if(c=='*'||c=='?'){mask=true;continue;}
                    if(!Char.IsWhiteSpace(c)||pos+1==raw.Length)continue;
                    char next=raw[pos+1];
                    // "Photo *.png" includes the space in the filename mask.
                    bool filter=(next=='*'||next=='?')&&(pos==leaf||mask);
                    if(next=='!'||next=='"'||filter||String.Compare(raw,pos+1,"ext:",0,4,StringComparison.OrdinalIgnoreCase)==0){
                        split=pos;break;
                    }
                }
                if(split>=0){
                    results.Add(new Term(raw.Substring(0,split).TrimEnd(),false));
                    if(split==raw.Length)return results.ToArray();
                    raw=raw.Substring(split);
                }
            }
            foreach(char c in raw){
                if(c=='"'){quoted=!quoted;continue;}
                if(!quoted&&Char.IsWhiteSpace(c)){
                    if(term.Length!=0){results.Add(new Term(term.ToString(),negative));term.Clear();}
                }else{
                    // !"two words" excludes a phrase. "!two words" is a literal.
                    if(term.Length==0)negative=!quoted&&c=='!';
                    term.Append(c);
                }
            }
            if(term.Length!=0)results.Add(new Term(term.ToString(),negative));
            return results.ToArray();
        }
        static bool InDirectory(string parent,string directory,string[] pattern){
            if(directory.Length==0)return true;
            if(pattern!=null){
                // Match whole path components. A star in one folder name
                // cannot consume a separator or the name of its parent.
                string[] parts=parent.Split('\\');
                for(int start=0;start<=parts.Length-pattern.Length;start++){
                    int n=0;
                    while(n<pattern.Length&&Glob(parts[start+n],pattern[n]))n++;
                    if(n==pattern.Length)return true;
                }
                return false;
            }
            for(int start=0;start<parent.Length;){
                int at=parent.IndexOf(directory,start,StringComparison.OrdinalIgnoreCase);
                if(at<0)break;
                int end=at+directory.Length;
                // A relative query can start at the last word of a folder
                // (e.g. "文件\cop" in "Папка, 文件"). Never split a word,
                // or loosen an absolute path or a later folder in a query.
                bool boundary=at==0||parent[at-1]=='\\'||Char.IsWhiteSpace(parent[at-1]);
                if(boundary&&(end==parent.Length||parent[end]=='\\'))return true;
                start=at+1;
            }
            return false;
        }
        internal static Matches Search(FindIndex[] indexes,string query,int kind,CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            var report=new Matches();
            var parsed=Terms(query);
            if(parsed.Length==0)return report;
            var terms=Array.ConvertAll(parsed,t=>t.Text);
            const StringComparison comparison=StringComparison.OrdinalIgnoreCase;
            uint mask=0;
            var suffix=new bool[terms.Length];var wildcard=new bool[terms.Length];
            var dirs=new string[terms.Length];var extensions=new string[terms.Length][];
            var directoryPatterns=new string[terms.Length][];var extensionMasks=new uint[terms.Length][];
            var lastParent=new int[terms.Length];var inside=new bool[terms.Length];
            var wildChars=new[]{'*','?'};
            for(int j=0;j<terms.Length;j++){
                if(terms[j].StartsWith("ext:",comparison)){
                    extensions[j]=Array.ConvertAll(terms[j].Substring(4).Split(';'),x=>"."+x.TrimStart('.'));
                    extensionMasks[j]=Array.ConvertAll(extensions[j],x=>{uint value=Letters(x);return value==UInt32.MaxValue?0:value;});
                    if(!parsed[j].Exclude&&extensions[j].Length==1)mask|=extensionMasks[j][0];
                    continue;
                }
                if(terms[j].Length==2&&terms[j][1]==':')terms[j]+="\\";
                int sep=terms[j].LastIndexOf('\\');
                if(sep>=0){
                    dirs[j]=terms[j].Substring(0,sep);
                    if(dirs[j].IndexOfAny(wildChars)>=0)directoryPatterns[j]=dirs[j].Split('\\');
                    terms[j]=terms[j].Substring(sep+1);
                }
                if(terms[j].StartsWith("*.",StringComparison.Ordinal)&&terms[j].IndexOf('*',1)<0&&terms[j].IndexOf('?')<0){
                    suffix[j]=true;terms[j]=terms[j].Substring(1);
                }else wildcard[j]=terms[j].IndexOf('*')>=0||terms[j].IndexOf('?')>=0;
                if(!parsed[j].Exclude){
                    // Only continuous literals are required by a wildcard.
                    // Never infer a pair of characters across '*' or '?'.
                    foreach(var part in terms[j].Split(wildChars)){
                        uint termMask=Letters(part);if(termMask!=UInt32.MaxValue)mask|=termMask;
                    }
                }
            }
            var ranks=new[]{new List<Hit>(),new List<Hit>(),new List<Hit>()};
            foreach(var index in indexes)lock(index){
                cancel.ThrowIfCancellationRequested();
                var data=index.items;int parentId=-1;string parent=null;
                for(int t=0;t<lastParent.Length;t++)lastParent[t]=-1;
                for(int i=1;i<index.used;i++){
                    if((i&1023)==0)cancel.ThrowIfCancellationRequested();
                    if((data[i].Mask&mask)!=mask||data[i].Name==null||kind==1&&data[i].Folder||kind==2&&!data[i].Folder)continue;
                    string name=data[i].Name;
                    bool match=true;
                    for(int t=0;t<terms.Length;t++){
                        string term=terms[t];
                        if(extensions[t]!=null){
                            match=false;
                            if(!data[i].Folder)for(int e=0;e<extensions[t].Length;e++){
                                uint required=extensionMasks[t][e];
                                if((data[i].Mask&required)==required&&name.EndsWith(extensions[t][e],comparison)){match=true;break;}
                            }
                        }else if(suffix[t])match=!data[i].Folder&&name.EndsWith(term,comparison);
                        else if(wildcard[t])match=Glob(name,term);
                        else if(dirs[t]!=null)match=name.StartsWith(term,comparison);
                        else match=name.IndexOf(term,comparison)>=0;
                        if(match&&dirs[t]!=null){
                            if(lastParent[t]!=data[i].Parent){
                                lastParent[t]=data[i].Parent;
                                if(parentId!=data[i].Parent){parentId=data[i].Parent;parent=index.Location(parentId).TrimEnd('\\');}
                                inside[t]=InDirectory(parent,dirs[t],directoryPatterns[t]);
                            }
                            match=inside[t];
                        }
                        if(parsed[t].Exclude)match=!match;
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

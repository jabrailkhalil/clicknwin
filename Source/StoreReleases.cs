using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using JsonMap = System.Collections.Generic.Dictionary<string,object>;

namespace Clicknwin {
    internal sealed class StoreAsset {
        internal readonly string Name,Url,Digest;
        internal readonly long Size;
        internal StoreAsset(string name,string url,long size,string digest){Name=name;Url=url;Size=size;Digest=digest;}
        internal bool Verified(Stream file){
            if(file.Length!=Size)return false;
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==Digest;
        }
        internal void Download(string filename,CancellationToken cancel,Action<int> progress=null){
            try{
                DirectInstall.DownloadPortable(Url,filename,Size,cancel,progress);
                cancel.ThrowIfCancellationRequested();
                using(var stream=File.OpenRead(filename))if(!Verified(stream))throw StoreRelease.BadData();
            }catch(WebException ex){if(ex.Response!=null)ex.Response.Dispose();cancel.ThrowIfCancellationRequested();throw StoreRelease.Unavailable();}
             catch(IOException){cancel.ThrowIfCancellationRequested();throw;}
        }
    }

    // One release is resolved for each product chosen by the user. Xynapse
    // and Xynapse Light share a repo, not a tag namespace or a filename.
    internal sealed class StoreRelease {
        internal readonly string Key,Tag;
        internal readonly Version Version;
        internal readonly StoreAsset Setup,Portable,Proof;
        static readonly Regex Number=new Regex(@"\A(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}\z",RegexOptions.CultureInvariant);
        static readonly Regex Checksum=new Regex(@"\Asha256:[0-9a-fA-F]{64}\z",RegexOptions.CultureInvariant);
        const string Owner="jabrailkhalil";
        internal static string KeyOf(string key){
            switch(key){
                case PackageShelf.Shifrus:case "shifrus":return "shifrus";
                case PackageShelf.Ide:case "xynapse":return "xynapse";
                case PackageShelf.Light:case "xynapse-light":return "xynapse-light";
                case PackageShelf.Translate:case "translate":return "translate";
                case PackageShelf.Beam:case "beam":return "beam";
                default:return null;
            }
        }
        static string Repo(string key){
            if(key=="shifrus")return "shifrus";
            if(key=="xynapse"||key=="xynapse-light")return "xynapse";
            if(key=="translate")return "clickntranslate";
            if(key=="beam")return "Softbeam";
            throw new ArgumentOutOfRangeException("key");
        }
        internal static IOException Unavailable(){
            return new IOException(PortableRelease.Text(
                "GitHub не ответил. Проверить свежую версию не удалось. Повтори попытку позже.",
                "GitHub could not confirm the latest version. Try again later.",
                "无法从 GitHub 确认最新版本。请稍后重试。",
                "GitHub konnte die aktuelle Version nicht bestätigen. Versuche es später erneut.",
                "Impossible de vérifier la dernière version sur GitHub. Réessayez plus tard.",
                "No se pudo confirmar la última versión en GitHub. Inténtalo más tarde."));
        }
        internal static IOException BadData(){
            return new IOException(PortableRelease.Text(
                "Не удалось подтвердить источник, размер или SHA-256 файла последнего релиза. Установка остановлена.",
                "Could not verify the latest release file’s source, size or SHA-256. Installation stopped.",
                "无法验证最新版本的来源、大小或 SHA-256。已停止安装。",
                "Quelle, Größe oder SHA-256 der neuesten Version nicht bestätigt. Installation gestoppt.",
                "Source, taille ou SHA-256 de la dernière version non confirmée. Installation arrêtée.",
                "Origen, tamaño o SHA-256 de la última versión sin verificar. Instalación detenida."));
        }
        static string Str(JsonMap map,string field){
            object v;
            return map!=null&&map.TryGetValue(field,out v)?v as string:null;
        }
        // Match only the product's own stable tag namespace. One repository
        // also publishes assistant builds, BVC tooling and both IDE editions.
        static Version ParseTag(string key,string tag){
            if(tag.Length>80)return null;
            string product;
            switch(key){
                case "shifrus":product=@"(?:shifrus[-_])?";break;
                case "xynapse-light":product=@"(?:xynapse[-_]?)?light[-_]";break;
                case "xynapse":product=@"(?:xynapse[-_])?";break;
                case "translate":product=@"(?:(?:click[-_]?n[-_]?)?translate[-_])?";break;
                case "beam":product=@"(?:softbeam[-_])?";break;
                default:throw BadData();
            }
            var m=Regex.Match(tag,@"\A"+product+@"(?:release[-_])?v?([0-9.]+)\z",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
            Version v;string n=m.Groups[1].Value;
            return m.Success&&Number.IsMatch(n)&&Version.TryParse(n,out v)?v:null;
        }
        // Asset aliases may reorder platform, role and version tokens. A
        // foreign edition, architecture, debug build, checksum sidecar or
        // ambiguous pair can never silently become the installer.
        static bool AssetName(string key,string name,string version,bool portable){
            if(String.IsNullOrEmpty(name)||name.Length>160||!Regex.IsMatch(name,@"\A[A-Za-z0-9._-]+\z"))return false;
            string extension=portable?".zip":".exe";
            if(!name.EndsWith(extension,StringComparison.OrdinalIgnoreCase))return false;
            string stem=name.Substring(0,name.Length-4).ToLowerInvariant();
            string product=key=="xynapse-light"?"xynapse[-_]?light":key=="translate"?"click[-_]?n[-_]?translate":key=="beam"?"softbeam":"xynapse";
            var prefix=Regex.Match(stem,@"\A"+product+@"(?=$|[-_.]|setup|installer|portable)",RegexOptions.CultureInvariant);
            if(!prefix.Success)return false;
            string tail=stem.Substring(prefix.Length);
            if(key=="beam"&&tail.Length==0)return true;
            if(tail.Length==0||tail.EndsWith("-")||tail.EndsWith("_")||tail.EndsWith("."))return false;
            if(tail[0]=='-'||tail[0]=='_'||tail[0]=='.')tail=tail.Substring(1);
            var expected=new Regex(@"(^|[-_.])v?"+Regex.Escape(version)+@"(?=$|[-_.])",RegexOptions.CultureInvariant);
            if(expected.Matches(tail).Count>1)return false;
            tail=expected.Replace(tail,"$1~");
            bool platform=false,architecture=false,role=false,hasVersion=false;
            foreach(string part in tail.Split('-','_','.')){
                switch(part){
                    case "~":hasVersion=true;break;
                    case "windows":case "win":case "win32":
                        if(platform)return false;platform=true;break;
                    case "win64":case "windows64":
                        if(platform||architecture)return false;architecture=platform=true;break;
                    case "x64":case "amd64":
                        if(architecture)return false;architecture=true;break;
                    case "setup":case "installer":
                        if(role||portable||key=="beam")return false;role=true;break;
                    case "portable":
                        if(role||!portable)return false;role=true;break;
                    default:return false;
                }
            }
            if(key=="beam")return !portable&&(architecture||platform||hasVersion);
            return architecture&&role;
        }
        static StoreAsset PickAsset(JsonMap[] files,string folder,string key,string v,bool portable,long limit,string pin){
            string matched=null;
            foreach(var file in files){
                string name=Str(file,"name");
                if(!AssetName(key,name,v,portable))continue;
                if(matched!=null)throw BadData();
                matched=name;
            }
            return matched==null?null:ReadAsset(files,folder,matched,limit,pin);
        }
        static StoreAsset ReadAsset(JsonMap[] files,string folder,string name,long limit,string pin=null){
            var matching=files.Where(f=>String.Equals(Str(f,"name"),name,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matching.Length==0)return null;
            if(matching.Length!=1)throw BadData();
            var row=matching[0];object n;
            string hash=Str(row,"digest")??"";
            if(Str(row,"name")!=name||Str(row,"state")!="uploaded"||Str(row,"browser_download_url")!=folder+name||
               !row.TryGetValue("size",out n)||(!(n is int)&&!(n is long))||!Checksum.IsMatch(hash))throw BadData();
            long size=Convert.ToInt64(n);
            string digest=hash.Substring(7).ToUpperInvariant();
            if(size<=0||size>limit||(pin!=null&&digest!=pin))throw BadData();
            return new StoreAsset(name,folder+name,size,digest);
        }
        StoreRelease(string key,string tag,Version version,JsonMap row){
            Key=key;Version=version;Tag=tag;
            string baseUrl="https://github.com/"+Owner+"/"+Repo(key)+"/releases/";
            object raw;
            if(Str(row,"html_url")!=baseUrl+"tag/"+tag||!row.TryGetValue("assets",out raw)||!(raw is object[]))throw BadData();
            var files=((object[])raw).Select(x=>x as JsonMap).ToArray();
            if(files.Length>1000||files.Any(file=>String.IsNullOrEmpty(Str(file,"name"))))throw BadData();
            string folder=baseUrl+"download/"+tag+"/",v=version.ToString();
            if(key=="shifrus"){
                if(version<new Version(1,4,6))throw BadData();
                Portable=ReadAsset(files,folder,"Shifrus-"+v+"-Windows.zip",128L<<20);
                if(Portable==null)throw BadData();
                return;
            }
            if(key=="beam"){
                Setup=PickAsset(files,folder,key,v,false,32L<<20,null);
                if(Setup==null)throw BadData();
                Proof=ReadAsset(files,folder,Setup.Name+".sig",64);
                if(Proof==null||Proof.Size!=64)throw BadData();
                return;
            }
            bool light=key=="xynapse-light",translator=key=="translate";
            var product=PortableRelease.For(key);
            var baseline=new Version(translator?"1.8.3":"1.108.1");
            if(version<baseline)throw BadData();
            string pin=translator?TrayApp.TranslateDigest:light?PackageShelf.LightDigest:PackageShelf.Digest;
            Setup=PickAsset(files,folder,key,v,false,512L<<20,baseline==version?pin:null);
            Portable=PickAsset(files,folder,key,v,true,640L<<20,baseline==version?product.Digest:null);
            if(Setup==null&&Portable==null)throw BadData();
            if(version==baseline&&Portable!=null&&Portable.Size!=product.Size)throw BadData();
            if(version==baseline&&Setup!=null&&Setup.Size!=(translator?219695480L:light?214230892L:218593843L))throw BadData();
        }
        internal StoreAsset Need(bool portable){
            var asset=portable?Portable:Setup;
            if(asset==null)throw BadData();
            return asset;
        }
        internal bool PreferBundle{get{return Key=="beam"&&Version<=new Version(SoftbeamAdapter.Version);}}
        internal string Summary{
            get{
                if(PreferBundle)return "GitHub "+Version+" · "+L.T("В комплекте")+" "+SoftbeamAdapter.Version;
                var file=Need(Key=="shifrus");
                return "GitHub · "+Version+(Key=="shifrus"?" · ZIP":"")+" · x64 · "+Platform.Size(file.Size)+" · SHA-256";
            }
        }
        // Coalesce overlapping requests for the two Xynapse editions. Never
        // persist release JSON or use old data after a network failure.
        sealed class PageRequest {
            internal readonly ManualResetEventSlim Done=new ManualResetEventSlim(false);
            internal string Data;
            internal Exception Error;
            internal bool Abandoned;
        }
        static readonly Dictionary<string,PageRequest> Pending=new Dictionary<string,PageRequest>();
        static DateTime retryAfter;
        static IOException Throttled(){
            return new IOException(PortableRelease.Text(
                "GitHub временно ограничил запросы. Повтори попытку позже.",
                "GitHub has temporarily limited requests. Try again later.",
                "GitHub 暂时限制了请求。请稍后重试。",
                "GitHub begrenzt Anfragen vorübergehend. Versuche es später erneut.",
                "GitHub limite temporairement les requêtes. Réessayez plus tard.",
                "GitHub está limitando temporalmente las solicitudes. Inténtalo más tarde."));
        }
        internal static int RetrySeconds(int code,string remaining,string retry,string reset,long now){
            if(code!=429&&(code!=403||(remaining!="0"&&String.IsNullOrEmpty(retry))))return 0;
            long seconds;
            if(Int64.TryParse(retry,out seconds)&&seconds>0)return (int)Math.Min(seconds,3600);
            if(Int64.TryParse(reset,out seconds)&&seconds>now)return (int)Math.Min(seconds-now,3600);
            return 60;
        }
        static string ReadPage(string repo,int page,CancellationToken ct,Func<string,int,CancellationToken,string> fetch){
            string key=repo+"/"+page;PageRequest call;bool owner;
            // The first dialog owns the HTTP cancellation token. If it closes,
            // still-open dialogs can join a new request under their own deadline.
            do{
                ct.ThrowIfCancellationRequested();
                lock(Pending){
                    if(retryAfter>DateTime.UtcNow)throw Throttled();
                    owner=!Pending.TryGetValue(key,out call);
                    if(owner)Pending.Add(key,call=new PageRequest());
                }
                if(owner)break;
                call.Done.Wait(ct);
            }while(call.Abandoned);
            if(owner){
                try{call.Data=fetch(repo,page,ct);}
                catch(WebException e){
                    using(var response=e.Response as HttpWebResponse){
                        int seconds=response==null?0:RetrySeconds((int)response.StatusCode,response.Headers["X-RateLimit-Remaining"],
                            response.Headers["Retry-After"],response.Headers["X-RateLimit-Reset"],DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                        if(seconds>0){
                            lock(Pending)retryAfter=DateTime.UtcNow.AddSeconds(seconds);
                            call.Error=Throttled();
                        }else if(response==null&&ct.IsCancellationRequested)call.Abandoned=true;
                        else call.Error=Unavailable();
                    }
                }catch(Exception e){
                    // Cancellation during a response body read can also surface
                    // as a closed stream instead of WebException.RequestCanceled.
                    if(ct.IsCancellationRequested&&(e is OperationCanceledException||e is IOException||e is ObjectDisposedException))
                        call.Abandoned=true;
                    else call.Error=e as IOException??Unavailable();
                }
                finally{
                    lock(Pending)Pending.Remove(key);
                    call.Done.Set();
                }
            }
            ct.ThrowIfCancellationRequested();
            if(call.Error!=null)throw call.Error;
            return call.Data;
        }
        static string Fetch(string repo,int page,CancellationToken ct){
            var uri=new Uri("https://api.github.com/repos/"+Owner+"/"+repo+"/releases?per_page=100&page="+page);
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent=Brand.UserAgent;request.Accept="application/vnd.github+json";
            request.AllowAutoRedirect=false;request.Timeout=request.ReadWriteTimeout=11000;
            request.Headers[HttpRequestHeader.CacheControl]="no-cache";
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(ct.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK||response.ResponseUri!=uri)throw Unavailable();
                using(var src=response.GetResponseStream())using(var bytes=new MemoryStream()){
                    var buffer=new byte[32768];int n;
                    while((n=src.Read(buffer,0,buffer.Length))>0){
                        ct.ThrowIfCancellationRequested();
                        if(bytes.Length+n>6291456)throw BadData();
                        bytes.Write(buffer,0,n);
                    }
                    return new UTF8Encoding(false,true).GetString(bytes.ToArray());
                }
            }
        }
        // Choose a full stable tag first. Never fall back to an older release
        // just because the newest one is incomplete, renamed or malformed.
        internal static StoreRelease Resolve(string id,CancellationToken ct){
            string key=KeyOf(id),repo=Repo(key);
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(ct)){
                limit.CancelAfter(TimeSpan.FromSeconds(16));
                try{return Select(key,i=>ReadPage(repo,i,limit.Token,Fetch),limit.Token);}
                catch(OperationCanceledException){ct.ThrowIfCancellationRequested();throw Unavailable();}
                catch(IOException){ct.ThrowIfCancellationRequested();throw;}
            }
        }
        internal static StoreRelease Select(string key,Func<int,string> page,CancellationToken ct){
            key=KeyOf(key);Repo(key);
            var parser=new JavaScriptSerializer{MaxJsonLength=6291456,RecursionLimit=30};
            Version best=null;JsonMap winner=null;string tag=null;
            for(int i=1;i<=8;i++){
                ct.ThrowIfCancellationRequested();
                object[] list;
                // WebException inherits InvalidOperationException. Let Resolve
                // report connection failures separately from malformed metadata.
                string payload=page(i);
                ct.ThrowIfCancellationRequested();
                if(String.IsNullOrWhiteSpace(payload)||payload.Length>6291456)throw BadData();
                try{list=parser.DeserializeObject(payload) as object[];}
                catch(ArgumentException){throw BadData();}
                catch(InvalidOperationException){throw BadData();}
                if(list==null||list.Length>100)throw BadData();
                foreach(object entry in list){
                    var row=entry as JsonMap;
                    string name=Str(row,"tag_name");
                    if(String.IsNullOrEmpty(name))throw BadData();
                    Version version=ParseTag(key,name);
                    if(version==null)continue;
                    object draft,pre;
                    if(!row.TryGetValue("draft",out draft)||!(draft is bool)||!row.TryGetValue("prerelease",out pre)||!(pre is bool))throw BadData();
                    if((bool)draft||(bool)pre)continue;
                    if(version==best)throw BadData();
                    if(best==null||version>best){best=version;winner=row;tag=name;}
                }
                if(list.Length<100){
                    ct.ThrowIfCancellationRequested();
                    if(winner==null)throw BadData();
                    return new StoreRelease(key,tag,best,winner);
                }
            }
            throw BadData();
        }
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class PackageShelf {
        internal string Id,Group,Name;
        string previousGroup;
        // These are local catalog IDs, never WinGet arguments. Keep the same
        // names as the transfer profile for the two downloadable tray apps.
        internal const string Shifrus="app:shifrus",Translate="app:translate",Beam="app:beam",Finder="app:find",Host="app:clicknwin",Author="clickn.dev";
        internal bool Included{get{return Id==Finder||Id==Host;}}
        internal bool IsIde{get{return Id==Ide||Id==Light;}}
        internal bool PortableOnly{get{return Id==Shifrus;}}
        internal string PortableKey{get{return Id==Ide?"xynapse":Id==Light?"xynapse-light":Id==Translate?"translate":Id==Shifrus?"shifrus":null;}}
        internal bool Ours{get{return PortableKey!=null||Id==Beam||Included;}}
        internal TrayApp Direct{get{return Id==Translate?TrayApp.ById("translate"):Id==Beam?TrayApp.ById("beam"):null;}}
        internal string Source{get{return Included?L.T("В комплекте"):Ours?"GitHub":Id.StartsWith("msstore:",StringComparison.Ordinal)?"Microsoft Store":"WinGet";}}
        internal const string Ide="Xynapse";
        internal const string Light="XynapseLight";
        internal const string LightDigest="5DADED5F08A694E763ECCCA5559EAFBEDE99705AB55EF13E7C469716527183B4";
        internal const string Digest="4901860A979233B5E5042B4440CEB9DBBBCE446513107DE272D0620A14043E0A";
        internal static string Title{get{return L.S("Каталог","Catalog","目录");}}
        internal static string GroupName(string id){
            switch(id){
                case Author:return Author;
                case "Extensions":return L.S("Дополнения","More tools","扩展工具");
                case "Utilities":return L.T("Утилиты");
                case "Files":return L.S("Файлы и диски","Files & storage","文件与存储");
                case "Security":return L.S("Безопасность","Security","安全");
                case "Diagnostics":return L.S("Диагностика","Diagnostics","诊断");
                case "Development":return L.S("Разработка","Development","开发");
                case "Pro Tools":return L.S("Профессиональные","Pro tools","专业工具");
                case "Document":return L.S("Документы","Documents","文档");
                case "Games":return L.S("Игры","Games","游戏");
                case "Browsers":return L.S("Браузеры","Browsers","浏览器");
                case "Communications":return L.S("Общение","Communication","通讯");
                case "Multimedia Tools":return L.S("Мультимедиа","Multimedia","多媒体");
                case "Microsoft Tools":return "Microsoft";
                case "Selfhosted Tools":return L.S("Серверы","Self-hosted","自托管");
                default:return L.S("Все категории","All categories","全部类别");
            }
        }
        static readonly Dictionary<string,PackageShelf> identifiers=new Dictionary<string,PackageShelf>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,PackageShelf> families=new Dictionary<string,PackageShelf>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,PackageShelf> products=new Dictionary<string,PackageShelf>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,PackageShelf> registrations=new Dictionary<string,PackageShelf>(StringComparer.OrdinalIgnoreCase);
        internal static readonly PackageShelf[] All=Read();
        internal static PackageShelf ById(string id){
            // Migrate old saved selections to the publisher's Store channel.
            if(String.Equals(id,"File-New-Project.EarTrumpet",StringComparison.OrdinalIgnoreCase))id="msstore:9NBLGGH516XP";
            PackageShelf value;return id!=null&&identifiers.TryGetValue(id,out value)?value:null;
        }
        internal static HashSet<string> KnownIds(IEnumerable<string> ids){
            var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(ids!=null)foreach(string id in ids){
                var match=ById(id);
                if(match!=null)result.Add(match.Id);
            }
            return result;
        }
        static void Register(Dictionary<string,PackageShelf> index,string key,PackageShelf item){
            // Ambiguous registrations must never resolve to the first catalog entry.
            PackageShelf other;
            if(key.Length>0)index[key]=index.TryGetValue(key,out other)&&other!=item?null:item;
        }
        static PackageShelf[] Read(){
            var list=new List<PackageShelf>{
                new PackageShelf{Id=Shifrus,Name="Shifrus",Group=Author},
                new PackageShelf{Id=Ide,Name=Ide,Group="Development"},
                new PackageShelf{Id=Light,Name="Xynapse Light",Group="Development"},
                new PackageShelf{Id=Translate,Name=Brand.Translator,Group=Author},
                new PackageShelf{Id=Beam,Name="Softbeam",Group=Author},
                new PackageShelf{Id=Host,Name=Brand.DisplayName,Group=Author},
                new PackageShelf{Id=Finder,Name="Search",Group=Author}
            };
            foreach(var item in list)identifiers.Add(item.Id,item);
            // Catalog: ID, category, title; optional normalized product names, publishers,
            // package families, stable ARP keys, previous category. The extra columns are
            // offline identity hints from the WinGet public index and Microsoft Store.
            // These are never used as installer commands, paths or package IDs.
            foreach(var ln in Encoding.UTF8.GetString(Platform.Resource("WinUtilApps.tsv")).Split('\n')){
                var t=ln.Trim('\r','\uFEFF').Split('\t');
                if(t.Length<3||t.Length>8||t[1]==""||t[2]==""||identifiers.ContainsKey(t[0])||!Packages.ValidPackageId(t[0]))continue;
                var p=new PackageShelf{Id=t[0],Group=t[1],Name=t[2],previousGroup=t.Length==8?t[7]:null};
                identifiers.Add(p.Id,p);list.Add(p);
                if(t.Length>=6)foreach(string family in t[5].Split('|'))Register(families,family,p);
                if(t.Length>=5)foreach(string vendor in t[4].Split('|')){
                    if(vendor=="")continue;
                    foreach(string name in t[3].Split('|'))if(name!="")Register(registrations,vendor+"\n"+name,p);
                    if(t.Length>=7)foreach(string product in t[6].Split('|'))if(product!="")Register(products,vendor+"\n"+product,p);
                }
            }
            return list.ToArray();
        }
        static readonly Regex CompanySuffix=new Regex(@"(?:[,\s]+(?:incorporated|inc|llc|ltd|corporation|corp|gmbh|limited)\.?)+$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex NameSuffix=new Regex(@"\s+(?:\((?:(?:x64|x86|arm64|32[- ]bit|64[- ]bit)(?: (?:x64|x86|arm64|[a-z]{2,3}(?:-[a-z]{2,4})?))?|user)\)|(?:-\s*)?(?:version\s+|v)?[0-9]+(?:\.[0-9]+){1,4})$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex VcRuntime=new Regex(@"\AMicrosoft Visual C\+\+(?: (?:2015(?:[-–]20[0-9]{2})?|2017|2019|2022))? Redistributable \((x86|x64)\)(?: - 14(?:\.[0-9]+){1,3})?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static string Fold(string name,bool product=false){return new string(name.Where(c=>Char.IsLetterOrDigit(c)||(product&&c=='+')).ToArray()).ToLowerInvariant();}
        internal static PackageShelf MatchFamily(string family){
            PackageShelf p;return family!=null&&families.TryGetValue(family,out p)?p:null;
        }
        internal static PackageShelf MatchDesktop(string packageId,string source,string key,string title,string publisher,string version){
            // Do not infer identity by title for a record from a different source.
            if(String.Equals(source,"msstore",StringComparison.OrdinalIgnoreCase))return ById("msstore:"+packageId);
            if(!String.IsNullOrEmpty(source)&&!String.Equals(source,"winget",StringComparison.OrdinalIgnoreCase)&&
               !String.Equals(source,"Microsoft.Winget.Source_8wekyb3d8bbwe",StringComparison.OrdinalIgnoreCase))return null;
            if(!String.IsNullOrEmpty(packageId)){
                var exact=ById(packageId);
                if(exact==null||exact.Source!="WinGet")return null;
                // A vendor/title pair identifying another known product is a conflict.
                var named=MatchDesktop(null,null,key,title,publisher,version);
                return named!=null&&named!=exact?null:exact;
            }
            if(String.IsNullOrWhiteSpace(publisher)||publisher.Length>256||String.IsNullOrWhiteSpace(title)||title.Length>512)return null;
            string vendor=Fold(CompanySuffix.Replace(publisher.Trim(),""));
            if(vendor.Length==0)return null;
            if(vendor=="корпорациямайкрософт")vendor="microsoft";
            string label=title.Trim(),shorter;
            while((shorter=NameSuffix.Replace(label,"")).Length<label.Length)label=shorter;
            string name=Fold(label,true);
            Version v;Version.TryParse(version,out v);
            if(vendor=="microsoft"&&v!=null){
                if(name=="microsoftnetwindowsdesktopruntime"||name=="microsoftwindowsdesktopruntime"){
                    if(Regex.IsMatch(title,@"\((x86|arm64|32[- ]bit)\)",RegexOptions.IgnoreCase))return null;
                    var stated=Regex.Match(title,@"\b(\d+)\.\d+(?:\.\d+)*");
                    if(stated.Success&&stated.Groups[1].Value!=v.Major.ToString())return null;
                    name+=v.Major;
                }
                else if(name.StartsWith("microsoftvisualc++",StringComparison.Ordinal)&&v.Major==14){
                    var vc=VcRuntime.Match(title.Trim());
                    if(vc.Success)name="microsoftvisualc++redistributable"+vc.Groups[1].Value;
                }
            }
            PackageShelf byName,byKey;
            registrations.TryGetValue(vendor+"\n"+name,out byName);
            products.TryGetValue(vendor+"\n"+key,out byKey);
            if(byKey!=null&&byName!=null&&byKey!=byName)return null;
            // A stable uninstall key alone cannot distinguish Helper, Canary and ESR.
            var match=byName;
            // Versioned packages can reuse an identical ARP name across generations.
            if(match==null)return null;
            switch(match.Id){
                case "Python.Python.3.14":return v!=null&&v.Major==3&&v.Minor==14?match:null;
                case "RubyInstallerTeam.Ruby.4.0":return v!=null&&v.Major==4&&v.Minor==0?match:null;
                case "GIMP.GIMP.3":return v!=null&&v.Major==3?match:null;
                case "SublimeHQ.SublimeText.4":return v!=null&&v.Major==4?match:null;
            }
            return match;
        }
        static Version VersionCore(string value){
            if(String.IsNullOrEmpty(value))return null;
            var match=Regex.Match(value,@"\A[vV]?(\d+(?:\.\d+){1,3})(?:[a-zA-Z +_(-].*)?\z");
            Version parsed;
            return match.Success&&Version.TryParse(match.Groups[1].Value,out parsed)?parsed:null;
        }
        static void Remember(Dictionary<string,string> result,PackageShelf p,string version){
            if(p==null)return;
            if(String.IsNullOrWhiteSpace(version)||version.Length>64||version.Any(Char.IsControl))version="";
            string prior;
            if(!result.TryGetValue(p.Id,out prior)||prior.Length==0){result[p.Id]=version;return;}
            var a=VersionCore(prior);var b=VersionCore(version);
            if(b!=null&&(a==null||b>a))result[p.Id]=version;
        }
        static string Value(RegistryKey key,string name){return (key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string??"").Trim();}
        static void VisitRegistrations(CancellationToken token,Func<RegistryKey,string,string,bool> visit){
            foreach(bool machine in new[]{false,true})foreach(bool x86 in new[]{false,true}){
                if(x86&&(!machine||!Environment.Is64BitOperatingSystem))continue;
                token.ThrowIfCancellationRequested();
                try{
                    using(var hive=UninstallCatalog.Hive(machine,x86))
                    using(var branch=hive.OpenSubKey(UninstallCatalog.Branch)){
                        if(branch==null)continue;
                        foreach(string id in branch.GetSubKeyNames()){
                            token.ThrowIfCancellationRequested();
                            try{
                                using(var k=branch.OpenSubKey(id)){
                                    if(k==null)continue;
                                    string title=Value(k,"DisplayName");
                                    if(title.Length==0||title.Length>512||Object.Equals(k.GetValue("SystemComponent"),1)||Value(k,"ParentKeyName")!="")continue;
                                    if(visit(k,id,title))return;
                                }
                            }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}
                        }
                    }
                }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}
            }
        }
        // Bundles can hide their component entries in Add/Remove Programs. Use their
        // runtime registrations, not a match on "Microsoft" or a redist filename.
        static void ReadRuntimes(Dictionary<string,string> result,CancellationToken token){
            foreach(string arch in new[]{"x86","x64"}){
                token.ThrowIfCancellationRequested();
                try{
                    var v=Packages.VcVersion(arch);
                    if(v!=null&&v.Major==14)Remember(result,ById("Microsoft.VCRedist.2015+."+arch),v.ToString());
                }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}catch(FormatException){}catch(OverflowException){}catch(InvalidCastException){}
            }
            foreach(bool x86 in new[]{true,false}){
                token.ThrowIfCancellationRequested();
                try{
                    using(var hive=UninstallCatalog.Hive(true,x86))
                    using(var fx=hive.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App")){
                        if(fx==null)continue;
                        foreach(string name in fx.GetValueNames()){
                            token.ThrowIfCancellationRequested();
                            Version v;
                            if(Version.TryParse(name,out v)&&v.Minor==0&&v.Build>=0&&Object.Equals(fx.GetValue(name),1))
                                Remember(result,ById("Microsoft.DotNet.DesktopRuntime."+v.Major),v.ToString());
                        }
                    }
                }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}
            }
        }
        // Never feed an ID from Favorites into a program launcher. The only two
        // direct distributions are resolved through the same map as Featured.
        internal TrayInfo ReadDirect(){
            var app=Direct;
            if(app==null)throw new ArgumentException("Expected a bundled app definition.");
            var info=new TrayInfo{App=app};
            try{
                info.RunningPath=app.RunningFile();
                info.Path=app.Locate(info.RunningPath);
            }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}
            catch(System.Runtime.InteropServices.COMException){}catch(System.ComponentModel.Win32Exception){}
            if(info.Path==null&&app.Accepts(info.RunningPath))info.Path=info.RunningPath;
            return info;
        }
        // A read-only local snapshot, not an inventory of unregistered portable apps.
        // No WinGet process, source refresh, network request, icon extraction or uninstall
        // command parsing here. An unrecognized or unreadable entry is not proof of absence.
        // Before installing a selection, WinGet checks the exact package again.
        internal static Dictionary<string,string> Installed(CancellationToken token){
            return InstalledWithTray(token,null);
        }
        internal static Dictionary<string,string> InstalledWithTray(CancellationToken token,TrayInfo[] snapshot){
            token.ThrowIfCancellationRequested();
            var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(FindIdeLocal(Ide)!=null)result[Ide]="";
            if(FindIdeLocal(Light)!=null)result[Light]="";
            if(FindShifrus()!=null)result[Shifrus]="";
            result[Host]=AppRelease.DisplayVersion;
            result[Finder]=AppRelease.DisplayVersion;
            foreach(var id in new[]{Translate,Beam}){
                token.ThrowIfCancellationRequested();
                var entry=ById(id);
                var info=(snapshot==null?null:snapshot.FirstOrDefault(x=>x.App==entry.Direct))??entry.ReadDirect();
                if(info.Installed)result[id]="";
            }
            VisitRegistrations(token,(k,id,title)=>{
                string version=Value(k,"DisplayVersion");
                var edition=IdeEdition(title);
                var match=edition!=null&&IdeLocation(Value(k,"InstallLocation"),edition)!=null?ById(edition):
                    MatchDesktop(Value(k,"WinGetPackageIdentifier"),Value(k,"WinGetSourceIdentifier"),id,title,Value(k,"Publisher"),version);
                Remember(result,match,version);
                return false;
            });
            ReadRuntimes(result,token);
            token.ThrowIfCancellationRequested();
            try{
                foreach(var package in new Windows.Management.Deployment.PackageManager().FindPackagesForUser("")){
                    token.ThrowIfCancellationRequested();
                    try{
                        if(package.IsFramework||package.IsResourcePackage||package.IsBundle)continue;
                        var id=package.Id;var p=MatchFamily(id.FamilyName);
                        if(p==null)continue;
                        var v=id.Version;
                        Remember(result,p,v.Major+"."+v.Minor+"."+v.Build+"."+v.Revision);
                    }catch(OperationCanceledException){throw;}catch(Exception){/* an MSIX registration can disappear during the scan */}
                }
            }catch(OperationCanceledException){throw;}catch(Exception){/* AppX may not be available in this Windows edition */}
            token.ThrowIfCancellationRequested();
            return result;
        }
        // Local search aliases are display words only and cannot become commands.
        static string SearchTerms(string id){
            switch(id){
                case Shifrus:return "шифрус privacy приватность трекеры фильтр трекеров защита от слежки tracker blocking firefox windows";
                case Ide:return Author+" xynapse ide synopsys xenops ксенопс синопс";
                case Light:return Author+" xynapse light synopsys xenops ксенопс синопс школа школьник обучение python javascript typescript c++ sqlite html учеба school classroom école educación";
                case Finder:return "cliknwin clicknwin search поиск файлов и папок find files folders 电脑搜索";
                case Host:return "cliknwin clicknwin click and win кликивин настройка windows";
                case Translate:return TrayApp.ById("translate").SearchText;
                case Beam:return TrayApp.ById("beam").SearchText;
                case "7zip.7zip":return "7 зип 7зип zip rar архивы архиватор сжатие распаковка archiver compression";
                case "M2Team.NanaZip":case "Giorgiotani.Peazip":case "RARLab.WinRAR":
                    return "zip rar архивы архиватор сжатие распаковка archiver compression";
                case "Google.Chrome":return "гугл хром googlechrome chromium";
                case "Mozilla.Firefox":case "Mozilla.Firefox.ESR":return "фаерфокс файрфокс мозилла";
                case "Microsoft.Edge":return "эдж майкрософт";
                case "Microsoft.PowerToys":return "power toys павертойс пауэртойс повер тойс powerrename fancyzones";
                case "Microsoft.VisualStudioCode":return "vs code vscode";
                case "VideoLAN.VLC":return "mp3 mp4 видео плеер видеоплеер проигрыватель медиаплеер player";
                case "Telegram.TelegramDesktop":return "телеграм телега";
                case "Discord.Discord":return "дискорд";
                case "qBittorrent.qBittorrent":return "торрент торент битторрент magnet";
                case "Notepad++.Notepad++":return "блокнот нотепад текстовый редактор text editor";
                case "Microsoft.WindowsTerminal":return "консоль терминал командная строка command line";
                case "OpenAI.ChatGPT":case "msstore:9NT1R1C2HH7J":return "чатгпт чат гпт chat gpt";
                case "AIMP.AIMP":case "PeterPawlowski.foobar2000":return "mp3 музыка плеер аудиоплеер проигрыватель";
                case "TrackerSoftware.PDF-XChangeEditor":case "PDFgear.PDFgear":return "pdf редактор правка editor";
                case "AnyDesk.AnyDesk":return "анидеск энидеск удаленный доступ remote desktop";
                case "TeamViewer.TeamViewer":return "тимвьювер удаленный доступ remote desktop";
                case "msstore:9NBLGGH516XP":return "микшер громкость звук volume mixer";
                case "ShareX.ShareX":return "скриншот снимок экрана screenshot";
                case "CrystalDewWorld.CrystalDiskInfo":return "здоровье диска температура ssd hdd smart";
                case "Guru3D.Afterburner":return "мониторинг видеокарты fps мси афтербернер";
                case "TheDocumentFoundation.LibreOffice":return "офис либреофис таблицы презентации office spreadsheets";
                case "msstore:9NKSQGP7F2NH":return "вотсап ватсап вацап";
                case "Spotify.Spotify":return "спотифай спотик";
                case "OBSProject.OBSStudio":return "обс стрим стриминг screencast";
                case "Valve.Steam":return "стим";
                case "zed.rainxch.githubstore":return "коми коми-стор komi-store komistore github store";
                case "2dust.v2rayN":return "v2ray vpn прокси";
                case "chen08209.FlClash":return "fl clash флклэш vpn прокси";
                case "EpicGames.EpicGamesLauncher":return "эпик геймс epicgames";
                case "OpenRGB.OpenRGB":return "open rgb подсветка";
                case "voidtools.Everything":return "эверифинг эверитинг поиск файлов";
                case "BlenderFoundation.Blender":return "блендер";
                case "REALiX.HWiNFO":return "датчики температура sensors hardware";
                case "JAMSoftware.TreeSize.Free":case "AntibodySoftware.WizTree":case "WinDirStat.WinDirStat":
                    return "размер папок занято место disk space folder size";
                default:return "";
            }
        }
        // Build the strings once per active language. Filter is used on every
        // text change in both the settings and app catalogue search boxes.
        [ThreadStatic] static string indexedLanguage;
        [ThreadStatic] static string[] labels;
        // Correct look-alikes only in mixed words of a missed display query.
        // Never translate installation IDs, saved selections or executable paths.
        static string LatinWord(string word){
            const string lookalikes="авекмнорстух",latin="abekmhopctyx";
            if(!word.Any(c=>c>='a'&&c<='z'))return word;
            var letters=word.ToCharArray();
            for(int i=0;i<letters.Length;i++){
                int at=lookalikes.IndexOf(letters[i]);
                if(at>=0)letters[i]=latin[at];
            }
            return new string(letters);
        }
        static bool Matches(PackageShelf item,string label,string word){
            // A vendor name is a prefix of the ID. Avoid finding "Steam" in
            // GitExtensionsTeam while retaining vendor and partial product lookup.
            return label.IndexOf(word,StringComparison.Ordinal)>=0||
                item.Id.StartsWith(word,StringComparison.OrdinalIgnoreCase);
        }
        bool InGroup(string group){return group==null||Group==group||group==Author&&Ours;}
        internal static IEnumerable<PackageShelf> Filter(string query,string group){
            query=(query??"").Trim();
            var exact=ById(query);
            if(exact!=null)return exact.InGroup(group)?new[]{exact}:new PackageShelf[0];
            var words=CommandSearch.Normalize(query).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            if(words.Length==0)return All.Where(p=>p.InGroup(group));
            if(labels==null||indexedLanguage!=L.Code){
                labels=All.Select(p=>CommandSearch.Normalize(p.Id.Substring(p.Id.IndexOf('.')+1)+" "+p.Name+" "+p.Hint+" "+p.Group+" "+GroupName(p.Group)+" "+SearchTerms(p.Id)+
                    (p.previousGroup==null?"":" "+p.previousGroup+" "+GroupName(p.previousGroup)))).ToArray();
                indexedLanguage=L.Code;
            }
            var index=labels;
            var found=All.Where((p,i)=>p.InGroup(group)&&words.All(w=>Matches(p,index[i],w))).ToArray();
            if(found.Length!=0)return found;
            // Try the original keystrokes first, before normalization loses
            // punctuation keys such as the apostrophe mapped to Russian э.
            var swapped=CommandSearch.SwapLayout(query);
            if(swapped!=null){
                var alternate=CommandSearch.Normalize(swapped).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(alternate.Length>0){
                    var direct=All.Where((p,i)=>p.InGroup(group)&&alternate.All(w=>Matches(p,index[i],w))).ToArray();
                    if(direct.Length!=0||words.Length==1)return direct;
                }
            }
            // Keep correctly typed terms when only one word was entered using
            // the other layout. Never broaden a successful literal query.
            var alternatives=words.Select(word=>{
                var latin=LatinWord(word);
                var swap=CommandSearch.SwapLayout(word);
                return swap==null?latin:CommandSearch.Normalize(swap);
            }).ToArray();
            if(words.SequenceEqual(alternatives))return found;
            return All.Where((p,i)=>{
                if(!p.InGroup(group))return false;
                for(int j=0;j<words.Length;j++){
                    if(!Matches(p,index[i],words[j])&&(alternatives[j].Length==0||!Matches(p,index[i],alternatives[j])))return false;
                }
                return true;
            });
        }
        internal string Hint{
            get{
                switch(Id){
                    case Shifrus:return StoreCopy.ShifrusHint;
                    case Translate:case Beam:return Direct.Description;
                    case Finder:return TrayApp.Find.Description;
                    case Host:return StoreCopy.HostHint;
                    case Light:return StoreCopy.SchoolHint;
                    case "Ditto.Ditto":return L.S("История буфера","Clipboard history","剪贴板历史");
                    case "RandyRants.SharpKeys":return L.S("Переназначение клавиш","Key remapping","键位重映射");
                    case "CrystalRich.LockHunter":return L.S("Занятые файлы","Locked files","被占用的文件");
                    case "NirSoft.Volumouse":return L.S("Громкость колёсиком","Volume by scrolling","滚轮音量");
                    case "Brio.FolderSize":return L.S("Размеры папок","Folder sizes","文件夹大小");
                }
                if(Id=="Microsoft.PowerToys")return L.S("Набор утилит · клавиши, окна, переименование","Utility suite · keys, windows and rename","实用工具集 · 按键、窗口、重命名");
                if(Id==Ide)return L.S("Среда разработки с ИИ · открытый код","Open-source IDE with AI assistance","开源 AI 开发环境");
                return StoreCopy.Description(Id);
            }
        }
        static readonly Regex IdeTitle=new Regex(@"^Xynapse(?<school>\s*Light)?(?:$|\s)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static string IdeEdition(string title){
            var m=IdeTitle.Match(title??"");
            return m.Success?(m.Groups["school"].Success?Light:Ide):null;
        }
        static string IdeLocation(string folder,string edition){
            if(String.IsNullOrWhiteSpace(folder))return null;
            try{
                folder=folder.Trim('"').TrimEnd('\\');
                if(!UninstallCatalog.ValidLocal(folder))return null;
                string exe=Path.Combine(folder,edition+".exe");
                return File.Exists(exe)?exe:null;
            }catch(ArgumentException){}catch(NotSupportedException){}catch(IOException){}catch(UnauthorizedAccessException){}
            return null;
        }
        static string FindIdeLocal(string edition){
            string portable=PortableRelease.Find(ById(edition).PortableKey);
            if(portable!=null)return portable;
            foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}){
                if(String.IsNullOrEmpty(root))continue;
                foreach(string folder in new[]{edition,ById(edition).Name}.Distinct()){
                    string location=IdeLocation(Path.Combine(root,"Programs",folder),edition)??IdeLocation(Path.Combine(root,folder),edition);
                    if(location!=null)return location;
                }
            }
            return null;
        }
        // A standalone GitHub download can already be in the tray. A Run
        // value is only a hint, never a command to execute or an update target.
        // Validate the EXE against the release manifest independently of the
        // version.txt in its folder. Store-managed ZIPs use the current feed.
        internal static string KnownShifrus(string path){
            try{
                if(String.IsNullOrEmpty(path)||path.Length<4||!Char.IsLetter(path[0])||path[1]!=':'||
                    path[2]!='\\'||path.IndexOf(':',2)>=0||Path.GetFullPath(path)!=path)return null;
                // The ZIP and the direct GitHub download use different names
                // for the same binary. Always verify its contents below.
                string file=Path.GetFileName(path);
                if(!String.Equals(file,"Shifrus.exe",StringComparison.OrdinalIgnoreCase)&&
                   !String.Equals(file,"shifrus-windows-amd64.exe",StringComparison.OrdinalIgnoreCase))return null;
                var drive=new DriveInfo(path.Substring(0,3)).DriveType;
                if(drive!=DriveType.Fixed&&drive!=DriveType.Removable)return null;
                Platform.EnsureNormal(path);
                var exe=new FileInfo(path);
                if(!exe.Exists||(exe.Length!=12095488&&exe.Length!=12141568))return null;
                using(var hash=SHA256.Create())using(var stream=File.OpenRead(path)){
                    const string v146="AE3C71AEDFA4CBEFBE16F25EAC146FC6910FF9277494D34C17DEDAB1398333D3";
                    const string v147="74A05A495325B66C8DEB87D75D3D3013B0080742FB7204F6FC02B9742B801A04";
                    string digest=BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","");
                    return digest==v146||digest==v147?path:null;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            catch(NotSupportedException){}catch(System.Security.SecurityException){}
            return null;
        }
        internal static string FindShifrus(){
            string managed=PortableRelease.Find(Shifrus);
            if(managed!=null)return managed;
            try{
                const string end="\" --tray";
                string cmd=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run","Shifrus",null) as string;
                if(cmd!=null&&cmd.Length>end.Length+1&&cmd[0]=='"'&&cmd.EndsWith(end,StringComparison.Ordinal)){
                    string path=KnownShifrus(cmd.Substring(1,cmd.Length-end.Length-1));
                    if(path!=null)return path;
                }
            }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}
            string match=null;
            foreach(var name in new[]{"Shifrus","shifrus-windows-amd64"})
            foreach(var process in Process.GetProcessesByName(name))using(process){
                if(match!=null)continue;
                try{
                    var module=process.MainModule;
                    if(module!=null)match=KnownShifrus(module.FileName);
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(NotSupportedException){}
            }
            return match;
        }
        internal static string FindIde(){return FindEdition(Ide);}
        internal static string FindLight(){return FindEdition(Light);}
        static string FindEdition(string edition){
            string local=FindIdeLocal(edition);
            if(local!=null)return local;
            VisitRegistrations(CancellationToken.None,(key,id,title)=>{
                if(IdeEdition(title)==edition)local=IdeLocation(Value(key,"InstallLocation"),edition);
                return local!=null;
            });
            return local;
        }
        internal static bool Verified(Stream file){return CheckIdeDigest(file,Digest);}
        static bool CheckIdeDigest(Stream file,string expected){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==expected;
        }
        internal static void InstallIde(CancellationToken cancel=default(CancellationToken)){
            InstallEdition(Ide,cancel);
        }
        internal static void InstallLight(CancellationToken cancel=default(CancellationToken)){
            InstallEdition(Light,cancel);
        }
        internal static void InstallEdition(string edition,CancellationToken cancel,StoreRelease release=null){
            if(edition!=Ide&&edition!=Light)throw StoreRelease.BadData();
            cancel.ThrowIfCancellationRequested();
            Packages.WithInstallLock(()=>{InstallIdeLocked(edition,cancel,release);return true;});
        }
        static void InstallIdeLocked(string edition,CancellationToken cancel,StoreRelease release){
            cancel.ThrowIfCancellationRequested();
            if(FindEdition(edition)!=null)return;
            cancel.ThrowIfCancellationRequested();
            if(!Environment.Is64BitOperatingSystem)throw new PlatformNotSupportedException("Windows x64");
            string dir=Path.Combine(Platform.UserStore,"Downloads");
            Platform.EnsureNormal(dir);Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,edition+"Setup-"+Guid.NewGuid().ToString("N")+".exe");
            try{
                if(release==null)release=StoreRelease.Resolve(edition,cancel);
                if(release.Key!=StoreRelease.KeyOf(edition))throw StoreRelease.BadData();
                var setup=release.Need(false);
                setup.Download(file,cancel);
                cancel.ThrowIfCancellationRequested();
                using(var guard=File.OpenRead(file)){
                    if(!setup.Verified(guard))throw new IOException(L.T("Контрольная сумма файла не совпала. Установка остановлена."));
                    cancel.ThrowIfCancellationRequested();
                    var watch=InstallationLedger.Begin(edition);
                    cancel.ThrowIfCancellationRequested();
                    using(var process=Process.Start(new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=dir})){
                        if(process==null)throw new IOException(edition);
                        process.WaitForExit();if(process.ExitCode!=0)throw new IOException(edition+" · "+process.ExitCode);
                    }
                    if(FindEdition(edition)==null)throw new IOException(ById(edition).Name+" · "+L.T("Windows не подтвердила установку. Укажите путь к EXE, если использовали другую папку."));
                    if(watch!=null)watch.Finish();
                }
            }finally{try{File.Delete(file);}catch(IOException){}}
        }
    }
}

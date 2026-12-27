using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Clicknwin {
    internal sealed class SweepResult {
        internal string Name,Reason;
        internal int Moved,Removed,Left,Unseen,Locked,Denied,Excluded;
        internal long Bytes;
        internal bool Cancelled,Fresh,Downloads;
        internal bool Done {get{return Reason==null && !Cancelled && !Fresh && Left==0 && Unseen==0 && Excluded==0 && Locked==0 && Denied==0;}}
        internal void Verify(CacheSweep current){
            if(current==null||Reason!=null||Cancelled)return;
            Unseen=Math.Max(Unseen,current.Skipped);
            // Downloads are a reviewed subset. The bin may legitimately contain
            // files just moved there by the same run.
            if(current.Personal)return;
            // The verification snapshot supersedes older lock counts.
            Locked=Math.Min(Locked,current.Locked.Count);
            Excluded=current.Locked.Count-Locked;
            Fresh=Left==0&&current.Files.Count>0;
        }
        internal string Summary {get{
            if(Reason!=null)return Reason;
            return (Cancelled?L.T("Остановлено · "):"")+(Downloads?L.S("В корзину · ","Recycled · ","已移至回收站 · ")+Moved:L.T("Удалено ")+Removed+" · "+Platform.Size(Bytes))+
                (Fresh?L.S(" · снова есть файлы"," · files available again"," · 再次检测到文件"):"")+(Left>Locked+Denied?L.T(" · пропущено ")+(Left-Locked-Denied):"")+
                (Locked+Excluded>0?L.T(" · занято ")+(Locked+Excluded):"")+(Unseen+Denied>0?L.T(" · недоступно ")+(Unseen+Denied):"");
        }}
        internal string Message {get{return Name+" — "+Summary;}}
    }
    internal sealed partial class CacheSweep {
        internal int Days;
        internal bool Manual;
        internal TempScan AdminScan;
        Func<FileInfo,bool> Filter;
        internal bool Available {get{return !Busy && (Files.Count>0 || BinCount>0);}}
        internal CacheSweep Recheck(){
            if(Personal)return PersonalScan(Id,CancellationToken.None);
            if(sourceLocal!=null)return Collect(sourceLocal,sourceRoaming,CancellationToken.None,Id).Single();
            var item=new CacheSweep(Id,Name,Hint,Glyph,String.Join(",",processNames)){Manual=Manual};
            if(AdminScan!=null)try{item.LoadAdmin(CancellationToken.None);}
            catch(IOException){item.Skipped++;}catch(UnauthorizedAccessException){item.Skipped++;}
            return item;
        }
        static bool Extension(FileInfo file,params string[] extensions){return extensions.Contains(file.Extension,StringComparer.OrdinalIgnoreCase);}
        void Children(string root,string pattern,string sub,bool web,CancellationToken ct){
            try{
                if(!Directory.Exists(root))return;
                Platform.EnsureNormal(root);
                foreach(var dir in new DirectoryInfo(root).EnumerateDirectories(pattern)){
                    ct.ThrowIfCancellationRequested();
                    if((dir.Attributes&TempFile.Protected)!=0)continue;
                    string path=Path.Combine(dir.FullName,sub);
                    if(web)Web(path);else Add(path);
                }
            }catch(IOException){Skipped++;}catch(UnauthorizedAccessException){Skipped++;}
        }
        static void MoreCategories(List<CacheSweep> list,string local,string roaming,CancellationToken ct){
            var temp=new CacheSweep("temp-extra",L.T("Остатки установки и распаковки"),L.T("В Temp старше 7 дней. Только кэш, файлы журналов установки и промежуточные файлы."),"\uE8B7"){
                Days=7,Filter=f=>Extension(f,".cache",".tmpfile",".tempfile",".tmp~")||
                    (Extension(f,".log")&&(f.Name.StartsWith("dd_",StringComparison.OrdinalIgnoreCase)||f.Name.StartsWith("MSI",StringComparison.OrdinalIgnoreCase)||f.Name.StartsWith("setup",StringComparison.OrdinalIgnoreCase)))};
            temp.Add(Path.Combine(local,"Temp"));list.Add(temp);
            var appTemp=new CacheSweep("app-temp",L.T("Временные файлы приложений Windows"),L.T("Кэш и временные файлы в TempState старше 7 дней."),"\uE71D"){
                Days=7,Filter=f=>Extension(f,".tmp",".temp",".cache")};
            appTemp.Children(Path.Combine(local,"Packages"),"*","TempState",false,ct);list.Add(appTemp);
            var crashes=new CacheSweep("dumps",L.T("Дампы сбоев приложений"),L.T("Файлы .dmp и .mdmp старше 7 дней. Могут пригодиться для поиска причин сбоев."),"\uE946"){
                Days=7,Manual=true,Filter=f=>Extension(f,".dmp",".mdmp")};
            crashes.Add(Path.Combine(local,"CrashDumps"));list.Add(crashes);
            var reports=new CacheSweep("reports",L.T("Архив отчётов об ошибках"),L.T("Обработанные отчёты Windows из личного архива WER старше 7 дней. Очередь отправки сохраняется."),"\uE9D9"){
                Days=7,Manual=true,Filter=f=>Extension(f,".wer",".dmp",".mdmp",".hdmp",".cab",".xml",".tmp")};
            reports.Add(Path.Combine(local,@"Microsoft\Windows\WER\ReportArchive"));list.Add(reports);
            var moreGpu=new CacheSweep("gpu",L.T("Дополнительные шейдеры игр"),L.T("Кэш драйверов Intel, NVIDIA и AMD старше суток. При запуске игры возможна перекомпиляция."),"\uE7F4"){Days=1};
            foreach(var p in new[]{@"Intel\ShaderCache",@"Intel\D3DSCache",@"AMD\DxcCacheV2",@"AMD\OglCache",@"AMD\D3DSCache",@"NVIDIA\DXCacheV2",@"NVIDIA\OptixCache",@"NVIDIA Corporation\NV_Cache"})moreGpu.Add(Path.Combine(local,p));
            moreGpu.Children(Path.Combine(local,"NVIDIA"),"PerDriverVersion","DXCache",false,ct);
            moreGpu.Children(Path.Combine(local,@"NVIDIA\PerDriverVersion"),"*","DXCache",false,ct);
            moreGpu.Children(Path.Combine(local,@"NVIDIA\PerDriverVersion"),"*","GLCache",false,ct);list.Add(moreGpu);
            foreach(string spec in new[]{@"steam|Steam|steam,steamwebhelper|Steam\htmlcache",@"epic|Epic Games|EpicGamesLauncher,EpicWebHelper|EpicGamesLauncher\Saved",
                @"origin|Origin и EA app|Origin,OriginWebHelperService,EADesktop,EACefSubProcess|Origin",@"bnet|Battle.net|Battle.net,Battle.net Helper|Battle.net\BrowserCaches",
                @"launcher|Rockstar Games|Launcher,SocialClubHelper|Rockstar Games\Launcher\WebCache"}){
                string[] s=spec.Split('|');var app=new CacheSweep(s[0],s[1],L.T("Кэш страниц и графики игрового клиента. Игры, сохранения и авторизация остаются."),"\uE7FC",s[2]);
                string root=Path.Combine(local,s[3]);
                if(s[0]=="epic")app.Children(root,"webcache*","",true,ct);
                else if(s[0]=="bnet")app.Children(root,"*","",true,ct);
                else if(s[0]=="origin"){app.Web(Path.Combine(root,"Origin","cache"));app.Web(Path.Combine(root,"WebCache"));app.Web(Path.Combine(local,@"Electronic Arts\EA Desktop\CEF"));}
                else app.Profiles(root);
                list.Add(app);
            }
            foreach(string spec in new[]{@"discordptb|Discord PTB|DiscordPTB|discordptb",@"discordcanary|Discord Canary|DiscordCanary|discordcanary",
                @"notion|Notion|Notion|Notion",@"obsidian|Obsidian|Obsidian|obsidian",@"zoom|Zoom|Zoom|Zoom\data\WebKit",
                @"postman|Postman|Postman|Postman",@"signal|Signal|Signal|Signal",@"figma|Figma|Figma|Figma",
                @"miro|Miro|Miro,RealtimeBoard|RealtimeBoard",@"broadcast|NVIDIA Broadcast|NVIDIA Broadcast,NVIDIA Broadcast UI,nvidia-broadcast|nvidia-broadcast",
                @"github|GitHub Desktop|GitHubDesktop|GitHub Desktop",@"docker|Docker Desktop|Docker Desktop|Docker Desktop",
                @"insiders|VS Code Insiders|Code - Insiders|Code - Insiders",@"vscodium|VSCodium|VSCodium|VSCodium",@"windsurf|Windsurf|Windsurf|Windsurf",
                @"element|Element|Element|Element",@"mattermost|Mattermost|Mattermost|Mattermost",@"linear|Linear|Linear|Linear",
                @"todoist|Todoist|Todoist|Todoist",@"trello|Trello|Trello|Trello",@"joplin|Joplin|Joplin|@joplin\app-desktop",
                @"bitwarden|Bitwarden|Bitwarden|Bitwarden",@"teams-classic-skype|Skype|Skype|Microsoft\Skype for Desktop",
                @"ani|AniLibrix|anilibrix|anilibrix",@"insomnia|Insomnia|Insomnia|Insomnia",@"logseq|Logseq|Logseq|Logseq",
                @"gitkraken|GitKraken|gitkraken|GitKraken",@"affine|AFFiNE|AFFiNE|affine",@"marktext|MarkText|MarkText,marktext|marktext",
                @"zed-web|Zulip|Zulip|Zulip",@"claude|Claude|Claude|Claude",@"antigravity|Antigravity|Antigravity|Antigravity",
                @"xynapse|Xynapse|Xynapse|Xynapse",@"teams-new|Microsoft Teams|ms-teams|Microsoft\TeamsNew",
                @"cursor|Cursor|Cursor|Cursor",@"codex|Codex|Codex|Codex",@"chatgpt|ChatGPT|ChatGPT|ChatGPT"}){
                string[] s=spec.Split('|');
                var item=new CacheSweep(s[0],s[1],L.T("Кэш интерфейса и графики. Настройки и данные аккаунта остаются."),"\uE71D",s[2]);
                item.Web(Path.Combine(roaming,s[3]));list.Add(item);
            }
            foreach(string spec in new[]{@"chromium|Chromium|chromium,chrome|Chromium\User Data",@"canary|Chrome Canary|chrome|Google\Chrome SxS\User Data",
                @"chromebeta|Chrome Beta|chrome|Google\Chrome Beta\User Data",@"chromedev|Chrome Dev|chrome|Google\Chrome Dev\User Data",
                @"edgedev|Edge Dev|msedge|Microsoft\Edge Dev\User Data",@"edgecanary|Edge Canary|msedge|Microsoft\Edge SxS\User Data",
                @"bravebeta|Brave Beta|brave|BraveSoftware\Brave-Browser-Beta\User Data",@"bravenightly|Brave Nightly|brave|BraveSoftware\Brave-Browser-Nightly\User Data",
                @"thunderbird|Thunderbird|thunderbird|Thunderbird\Profiles",@"floorp|Floorp|floorp|Floorp\Profiles",
                @"edgebeta|Edge Beta|msedge|Microsoft\Edge Beta\User Data",@"thorium|Thorium|thorium|Thorium\User Data",@"browser-mail|Атом|atom|Mail.Ru\Atom\User Data",
                @"librewolf|LibreWolf|librewolf|librewolf\Profiles",@"waterfox|Waterfox|waterfox|Waterfox\Profiles",@"zen|Zen Browser|zen|zen\Profiles"}){
                string[] s=spec.Split('|');var item=new CacheSweep(s[0],s[1],L.T("Кэш страниц. Пароли, история и закладки сохраняются."),"\uE774",s[2]);
                item.Profiles(Path.Combine(local,s[3]),s[3].EndsWith("Profiles",StringComparison.Ordinal));list.Add(item);
            }
            // Only the browser cache subdirectories in each known WebView profile.
            foreach(string spec in new[]{@"outlook|Outlook|olk|Microsoft\Olk\EBWebView",
                @"whatsapp|WhatsApp|WhatsApp,WhatsApp.Root|Packages\5319275A.WhatsAppDesktop_cv1g1gvanyjgm\LocalState\EBWebView",
                @"widgets|Windows Widgets|Widgets,WidgetService|Packages\MicrosoftWindows.Client.WebExperience_cw5n1h2txyewy\LocalState\EBWebView"}){
                string[] s=spec.Split('|');
                var view=new CacheSweep(s[0],s[1],L.T("Кэш интерфейса и графики. Настройки и данные аккаунта остаются."),"\uE71D",s[2]);
                view.Profiles(Path.Combine(local,s[3]));list.Add(view);
            }
            // Only dedicated, regenerable subfolders. Never include a profile or package root.
            foreach(var spec in new[]{@"codex-store|Codex (Store)|Codex|OpenAI.Codex_*|LocalCache\Roaming\Codex",
                @"chatgpt-store|ChatGPT (Store)|ChatGPT|OpenAI.ChatGPT-Desktop_*|LocalCache\Roaming\ChatGPT",
                @"spotify-store|Spotify (Store)|Spotify|SpotifyAB.SpotifyMusic_*|LocalCache\Local\Spotify",
                @"discord-store|Discord (Store)|Discord|Discord.Discord_*|LocalCache\Roaming\discord"}){
                string[] s=spec.Split('|');
                var view=new CacheSweep(s[0],s[1],L.T("Кэш интерфейса и графики. Настройки и данные аккаунта остаются."),"\uE71D",s[2]);
                view.Children(Path.Combine(local,"Packages"),s[3],s[4],true,ct);
                view.Children(Path.Combine(local,"Packages"),s[3],Path.Combine(s[4],"Default"),true,ct);
                list.Add(view);
            }
            foreach(string spec in new[]{@"whale|Whale|whale|Naver\Naver Whale\User Data",@"cent|Cent Browser|chrome|CentBrowser\User Data",
                @"arc|Arc|Arc|The Browser Company\Arc\User Data",@"cromite|Cromite|chrome|Cromite\User Data"}){
                var s=spec.Split('|');
                var web=new CacheSweep(s[0],s[1],L.T("Кэш страниц. Пароли, история и закладки сохраняются."),"\uE774",s[2]);
                web.Profiles(Path.Combine(local,s[3]));list.Add(web);
            }
            // Chromium stores downloaded CRX files under their 64-character hash.
            // Each application owns its own roots and process gate. Keep metadata.json.
            foreach(var spec in new[]{@"crx|Chrome|chrome|Google\Chrome\User Data",@"crx-edge|Edge|msedge|Microsoft\Edge\User Data",
                @"crx-brave|Brave|brave|BraveSoftware\Brave-Browser\User Data",@"crx-yandex|Яндекс Браузер|browser|Yandex\YandexBrowser\User Data",@"crx-spotify|Spotify|Spotify|Spotify"}){
                string[] s=spec.Split('|');
                var crx=new CacheSweep("packages-"+s[0],s[1]+" · "+L.S("Пакеты обновлений","Update packages","更新包"),
                    L.S("Загруженные пакеты старше 7 дней. Расширения и их настройки сохраняются.","Downloaded packages older than 7 days. Installed extensions and settings are kept.","仅清理超过 7 天的更新包，保留扩展及其设置。"),"\uE774",s[2]){
                    Days=7,Manual=true,topOnly=true,Filter=f=>Extension(f,".crx")||(f.Name.Length==64&&f.Name.All(Uri.IsHexDigit))};
                foreach(string child in new[]{"component_crx_cache","extensions_crx_cache"})crx.Add(Path.Combine(local,s[3],child));
                list.Add(crx);
            }
            // Match registry/package.jsonl or registry/@scope/package.jsonl, never
            // the content-addressable store, dlx, lockfiles, or the private mirror.
            var mirrors=new[]{"metadata","metadata-full","metadata-full-filtered"}
                .Select(child=>Path.Combine(local,@"pnpm-cache\v11",child)).ToArray();
            var pnpm=new CacheSweep("packages-pnpm","pnpm · "+L.S("Метаданные пакетов","Package metadata","软件包元数据"),
                L.T("pnpm хранит сведения о доступных версиях библиотек. Удалятся записи старше 7 дней. При следующей установке pnpm запросит их по сети."),"\uE943","pnpm,node"){
                Days=7,Manual=true,Filter=f=>{
                    if(!Extension(f,".jsonl")||f.Directory==null)return false;
                    var parent=f.Directory;
                    var registry=parent.Name.StartsWith("@",StringComparison.Ordinal)?parent.Parent:parent;
                    return registry!=null&&registry.Parent!=null&&mirrors.Contains(registry.Parent.FullName,StringComparer.OrdinalIgnoreCase);
                }};
            foreach(string path in mirrors)pnpm.Add(path);
            list.Add(pnpm);
            // Resolve the real known folder only for the current profile. A supplied
            // profile (tests, preview) must never reach into the running user's data.
            string low=String.Equals(local,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),StringComparison.OrdinalIgnoreCase)
                ?Platform.Known("A520A1A4-1780-4FF6-BD18-167343C5AF16")
                :Path.GetFileName(local.TrimEnd('\\')).Equals("Local",StringComparison.OrdinalIgnoreCase)
                    ?Path.Combine(Path.GetDirectoryName(Path.GetFullPath(local).TrimEnd('\\')),"LocalLow"):null;
            if(!String.IsNullOrEmpty(low)){
                foreach(string vendor in new[]{"NVIDIA","AMD"}){
                    var dx=new CacheSweep("shader-low-"+vendor.ToLowerInvariant(),vendor+" · DirectX",
                        L.T("Шейдеры DirectX, NVIDIA и AMD старше суток. Игры могут повторно собрать их при запуске."),"\uE7F4"){
                        Days=1,topOnly=true,Filter=f=>Extension(f,vendor=="NVIDIA"?".nvph":".parc")};
                    dx.Add(Path.Combine(low,vendor,"DXCache"));
                    if(vendor=="NVIDIA"){
                        var perVersion=Path.Combine(low,vendor,"PerDriverVersion");
                        dx.Add(Path.Combine(perVersion,"DXCache"));
                        dx.Children(perVersion,"*","DXCache",false,ct);
                    }
                    list.Add(dx);
                }
            }
            foreach(string product in new[]{"NVIDIA App","NVIDIA Overlay"}){
                var cef=new CacheSweep(product=="NVIDIA App"?"nv-app":"nv-overlay",product,L.T("Кэш интерфейса и графики. Настройки и данные аккаунта остаются."),"\uE7F4",product);
                cef.Profiles(Path.Combine(local,"NVIDIA Corporation",product,"CefCache"));list.Add(cef);
            }
            var apple=new CacheSweep("apple","Apple Music",L.T("Только кэш обложек. Загруженная музыка сохраняется."),"\uE8D6","AppleMusic,iTunes");
            apple.Children(Path.Combine(local,"Packages"),"AppleInc.AppleMusic_*",@"LocalCache\Local\Apple Computer\Apple Music\Artwork Cache",false,ct);
            apple.Add(Path.Combine(local,@"Apple Computer\iTunes\Cache\Artwork"));list.Add(apple);
            var media=new CacheSweep("adobe",L.T("Кэш медиа Adobe"),L.T("Промежуточные файлы звука и эскизы старше 7 дней. В следующем сеансе возможна повторная обработка."),"\uE8B2","Adobe Premiere Pro,AfterFX,Adobe Media Encoder,Audition"){
                Days=7,Manual=true,Filter=f=>Extension(f,".cfa",".pek",".ims",".mpgindex")};
            media.Add(Path.Combine(roaming,@"Adobe\Common\Media Cache Files"));list.Add(media);
            var vscode=new CacheSweep("code-build",L.T("Старые версии кэша VS Code"),L.T("Скомпилированный код из CachedData старше 7 дней."),"\uE943","Code"){Days=7};
            vscode.Add(Path.Combine(roaming,@"Code\CachedData"));list.Add(vscode);
        }
    }
}

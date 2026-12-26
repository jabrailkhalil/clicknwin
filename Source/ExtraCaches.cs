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
        internal bool Done {get{return Reason==null && !Cancelled && Left==0 && Unseen==0;}}
        internal string Summary {get{
            if(Reason!=null)return Reason;
            return (Cancelled?L.T("Остановлено · "):"")+(Downloads?L.S("В корзину · ","Recycled · ","已移至回收站 · ")+Moved:L.T("Удалено ")+Removed+" · "+Platform.Size(Bytes))+
                (Fresh?L.T(" · появились новые файлы, нажмите F5"):"")+(Left>Locked+Denied?L.T(" · пропущено ")+(Left-Locked-Denied):"")+
                (Locked>0?L.T(" · занято ")+Locked:"")+(Unseen+Denied>0?L.T(" · недоступно ")+(Unseen+Denied):"");
        }}
        internal string Message {get{return Name+" — "+Summary+(Excluded>0?L.T(" · изначально занято ")+Excluded:"");}}
    }
    internal sealed partial class CacheSweep {
        internal int Days;
        internal bool Manual;
        internal TempScan AdminScan;
        Func<FileInfo,bool> Filter;
        internal bool Available {get{return !Busy && (Files.Count>0 || BinCount>0);}}
        internal CacheSweep Recheck(){
            if(Personal)return PersonalScan(Id,CancellationToken.None);
            var item=new CacheSweep(Id,Name,Hint,Glyph,String.Join(",",processNames)){Manual=Manual,Filter=Filter,Days=Days};
            item.Busy=item.Running();
            if(AdminScan!=null){
                try{item.AdminScan=TempScan.Inspect(TempScan.CacheRoot(Id),true);
                    item.Files.AddRange(item.AdminScan.Files);item.Skipped=item.AdminScan.Skipped;item.Size=item.AdminScan.Bytes;
                }catch(IOException){item.Skipped++;}catch(UnauthorizedAccessException){item.Skipped++;}
            }else{
                foreach(var root in roots)item.Add(root);
                foreach(var root in item.roots)item.Measure(root,CancellationToken.None);
            }
            return item;
        }
        static bool Extension(FileInfo file,params string[] extensions){return extensions.Contains(file.Extension,StringComparer.OrdinalIgnoreCase);}
        void Children(string root,string pattern,string sub,bool web,CancellationToken ct){
            try{
                if(!Directory.Exists(root))return;
                Platform.EnsureNormal(root);
                foreach(var dir in new DirectoryInfo(root).EnumerateDirectories(pattern)){
                    ct.ThrowIfCancellationRequested();
                    if((dir.Attributes&(FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)continue;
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

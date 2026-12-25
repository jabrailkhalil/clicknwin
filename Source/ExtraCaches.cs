using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Clicknwin {
    internal sealed class SweepResult {
        internal string Name,Reason;
        internal int Removed,Left,Unseen,Locked,Denied,Excluded;
        internal long Bytes;
        internal bool Cancelled,Fresh;
        internal bool Done {get{return Reason==null && !Cancelled && Left==0 && Unseen==0;}}
        internal string Summary {get{
            if(Reason!=null)return Reason;
            return (Cancelled?"Остановлено · ":"")+"Удалено "+Removed+" · "+Platform.Size(Bytes)+
                (Fresh?" · появились новые файлы, нажмите F5":"")+(Left>Locked+Denied?" · пропущено "+(Left-Locked-Denied):"")+
                (Locked>0?" · занято "+Locked:"")+(Unseen+Denied>0?" · недоступно "+(Unseen+Denied):"");
        }}
        internal string Message {get{return Name+" — "+Summary+(Excluded>0?" · изначально занято "+Excluded:"");}}
    }
    internal sealed partial class CacheSweep {
        internal int Days;
        internal bool Manual;
        internal TempScan AdminScan;
        Func<FileInfo,bool> Filter;
        internal bool Available {get{return !Busy && Files.Count>0;}}
        internal CacheSweep Recheck(){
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
            var temp=new CacheSweep("temp-extra","Остатки установки и распаковки","В Temp старше 7 дней. Только кэш, файлы журналов установки и промежуточные файлы.","\uE8B7"){
                Days=7,Filter=f=>Extension(f,".cache",".tmpfile",".tempfile",".tmp~")||
                    (Extension(f,".log")&&(f.Name.StartsWith("dd_",StringComparison.OrdinalIgnoreCase)||f.Name.StartsWith("MSI",StringComparison.OrdinalIgnoreCase)||f.Name.StartsWith("setup",StringComparison.OrdinalIgnoreCase)))};
            temp.Add(Path.Combine(local,"Temp"));list.Add(temp);
            var appTemp=new CacheSweep("app-temp","Временные файлы приложений Windows","Кэш и временные файлы в TempState старше 7 дней.","\uE71D"){
                Days=7,Filter=f=>Extension(f,".tmp",".temp",".cache")};
            appTemp.Children(Path.Combine(local,"Packages"),"*","TempState",false,ct);list.Add(appTemp);
            var crashes=new CacheSweep("dumps","Дампы сбоев приложений","Файлы .dmp и .mdmp старше 7 дней. Могут пригодиться для поиска причин сбоев.","\uE946"){
                Days=7,Manual=true,Filter=f=>Extension(f,".dmp",".mdmp")};
            crashes.Add(Path.Combine(local,"CrashDumps"));list.Add(crashes);
            var reports=new CacheSweep("reports","Архив отчётов об ошибках","Обработанные отчёты Windows из личного архива WER старше 7 дней. Очередь отправки сохраняется.","\uE9D9"){
                Days=7,Manual=true,Filter=f=>Extension(f,".wer",".dmp",".mdmp",".hdmp",".cab",".xml",".tmp")};
            reports.Add(Path.Combine(local,@"Microsoft\Windows\WER\ReportArchive"));list.Add(reports);
            var moreGpu=new CacheSweep("gpu","Дополнительные шейдеры игр","Кэш драйверов Intel, NVIDIA и AMD старше суток. При запуске игры возможна перекомпиляция.","\uE7F4"){Days=1};
            foreach(var p in new[]{@"Intel\ShaderCache",@"Intel\D3DSCache",@"AMD\DxcCacheV2",@"AMD\OglCache",@"AMD\D3DSCache",@"NVIDIA\DXCacheV2",@"NVIDIA\OptixCache",@"NVIDIA Corporation\NV_Cache"})moreGpu.Add(Path.Combine(local,p));
            moreGpu.Children(Path.Combine(local,"NVIDIA"),"PerDriverVersion","DXCache",false,ct);
            moreGpu.Children(Path.Combine(local,@"NVIDIA\PerDriverVersion"),"*","DXCache",false,ct);
            moreGpu.Children(Path.Combine(local,@"NVIDIA\PerDriverVersion"),"*","GLCache",false,ct);list.Add(moreGpu);
            foreach(string spec in new[]{@"steam|Steam|steam,steamwebhelper|Steam\htmlcache",@"epic|Epic Games|EpicGamesLauncher,EpicWebHelper|EpicGamesLauncher\Saved",
                @"origin|Origin и EA app|Origin,OriginWebHelperService,EADesktop,EACefSubProcess|Origin",@"bnet|Battle.net|Battle.net,Battle.net Helper|Battle.net\BrowserCaches",
                @"launcher|Rockstar Games|Launcher,SocialClubHelper|Rockstar Games\Launcher\WebCache"}){
                string[] s=spec.Split('|');var app=new CacheSweep(s[0],s[1],"Кэш страниц и графики игрового клиента. Игры, сохранения и авторизация остаются.","\uE7FC",s[2]);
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
                @"cursor|Cursor|Cursor|Cursor",@"codex|Codex|Codex|Codex",@"chatgpt|ChatGPT|ChatGPT|ChatGPT"}){
                string[] s=spec.Split('|');
                var item=new CacheSweep(s[0],s[1],"Кэш интерфейса и графики. Настройки и данные аккаунта остаются.","\uE71D",s[2]);
                item.Web(Path.Combine(roaming,s[3]));list.Add(item);
            }
            foreach(string spec in new[]{@"chromium|Chromium|chromium,chrome|Chromium\User Data",@"canary|Chrome Canary|chrome|Google\Chrome SxS\User Data",
                @"edgebeta|Edge Beta|msedge|Microsoft\Edge Beta\User Data",@"thorium|Thorium|thorium|Thorium\User Data",@"browser-mail|Атом|atom|Mail.Ru\Atom\User Data",
                @"librewolf|LibreWolf|librewolf|librewolf\Profiles",@"waterfox|Waterfox|waterfox|Waterfox\Profiles",@"zen|Zen Browser|zen|zen\Profiles"}){
                string[] s=spec.Split('|');var item=new CacheSweep(s[0],s[1],"Кэш страниц. Пароли, история и закладки сохраняются.","\uE774",s[2]);
                item.Profiles(Path.Combine(local,s[3]),s[3].EndsWith("Profiles",StringComparison.Ordinal));list.Add(item);
            }
            var apple=new CacheSweep("apple","Apple Music","Только кэш обложек. Загруженная музыка сохраняется.","\uE8D6","AppleMusic,iTunes");
            apple.Children(Path.Combine(local,"Packages"),"AppleInc.AppleMusic_*",@"LocalCache\Local\Apple Computer\Apple Music\Artwork Cache",false,ct);
            apple.Add(Path.Combine(local,@"Apple Computer\iTunes\Cache\Artwork"));list.Add(apple);
            var media=new CacheSweep("adobe","Кэш медиа Adobe","Промежуточные файлы звука и эскизы старше 7 дней. В следующем сеансе возможна повторная обработка.","\uE8B2","Adobe Premiere Pro,AfterFX,Adobe Media Encoder,Audition"){
                Days=7,Manual=true,Filter=f=>Extension(f,".cfa",".pek",".ims",".mpgindex")};
            media.Add(Path.Combine(roaming,@"Adobe\Common\Media Cache Files"));list.Add(media);
            var vscode=new CacheSweep("code-build","Старые версии кэша VS Code","Скомпилированный код из CachedData старше 7 дней.","\uE943","Code"){Days=7};
            vscode.Add(Path.Combine(roaming,@"Code\CachedData"));list.Add(vscode);
        }
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal sealed class ProgramUpdateInfo {
        internal string Name,Id,Current,Available;
        // The Windows AnyDesk installer registers "ad 9.8.6", while its
        // WinGet manifest uses "9.8.6". Preserve strict equality for other IDs.
        static string VersionText(string id,string version){
            return String.Equals(id,"AnyDesk.AnyDesk",StringComparison.OrdinalIgnoreCase)&&
                Regex.IsMatch(version??"",@"\Aad [0-9]+(?:\.[0-9]+){1,3}\z",RegexOptions.IgnoreCase)
                ?version.Substring(3):version;
        }
        internal string Versions{get{return VersionText(Id,Current)+"  →  "+Available;}}
        internal string Caption{get{
            if(String.IsNullOrEmpty(Current))return Name;
            string clean=Regex.Replace(Name,@"\s+(?:(?:version|версия)\s+)?"+Regex.Escape(Current)+@"\z","",RegexOptions.IgnoreCase);
            return clean.Length==0?Name:clean;
        }}
        internal System.Windows.Media.Imaging.BitmapSource Image;
        internal static readonly string Query="list --upgrade-available --source winget --disable-interactivity";
        // WinGet TableOutput pads display columns, not UTF-16 offsets. Count a
        // combining sequence once and reserve two cells for wide CJK glyphs.
        static int CellWidth(string line,int index){
            int cp=Char.ConvertToUtf32(line,index);
            return cp>=0x1100&&(cp<=0x115F||cp==0x2329||cp==0x232A||
                (cp>=0x2E80&&cp<=0xA4CF&&cp!=0x303F)||(cp>=0xAC00&&cp<=0xD7A3)||
                (cp>=0xF900&&cp<=0xFAFF)||(cp>=0xFE10&&cp<=0xFE19)||
                (cp>=0xFE30&&cp<=0xFE6F)||(cp>=0xFF01&&cp<=0xFF60)||
                (cp>=0xFFE0&&cp<=0xFFE6)||(cp>=0x1F300&&cp<=0x1FAFF)||
                (cp>=0x20000&&cp<=0x3FFFD))?2:1;
        }
        static string[] Lines(string raw){
            return Regex.Replace(raw??"",@"\x1b\[[0-9;?]*[A-Za-z]","").Split('\n')
                .Select(s=>s.TrimEnd().Split('\r').Last().TrimStart('\uFEFF')).ToArray();
        }
        static readonly Regex SourceHeader=new Regex(@"\s(?:Source|Источник|Quelle|Origen|Origem|Origine|Bron|源|來源|ソース|원본)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex IdHeader=new Regex(@"^(?:id|ид|идентификатор|标识符|識別碼|識別子|identificador|identifiant|장치\.ID)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static int[] Columns(string header){
            // A single space is valid when the header is wider than every value.
            // Korean WinGet labels contain spaces. Preserve their exact cell width.
            header=header.Replace("장치 ID","장치.ID").Replace("사용 가능","사용.가능");
            var words=Regex.Matches(header,@"\S+").Cast<Match>().ToArray();
            if(words.Length<3||words.Length>5||!IdHeader.IsMatch(words[1].Value))
                words=Regex.Matches(header,@"\S.*?(?=\s{2,}|$)").Cast<Match>().ToArray();
            if(words.Length<3||words.Length>5||!IdHeader.IsMatch(words[1].Value))return null;
            var columns=new int[words.Length];int column=0,next=1;
            var iter=StringInfo.GetTextElementEnumerator(header);
            while(iter.MoveNext()&&next<columns.Length){
                if(iter.ElementIndex==words[next].Index)columns[next++]=column;
                column+=CellWidth(header,iter.ElementIndex);
            }
            return next==columns.Length?columns:null;
        }
        static string[] Cells(string line,int[] columns){
            if(line.Any(Char.IsControl))return null;
            int column=0,next=1,start=0;
            var cells=new string[columns.Length];
            var iter=StringInfo.GetTextElementEnumerator(line);
            while(iter.MoveNext()&&next<columns.Length){
                int pos=iter.ElementIndex;
                if(column>=columns[next]){
                    if(column!=columns[next]||pos==0||line[pos-1]!=' ')return null;
                    cells[next-1]=line.Substring(start,pos-start).TrimEnd();
                    next++;start=pos;
                }
                column+=CellWidth(line,pos);
            }
            if(next!=columns.Length)return null;
            cells[next-1]=line.Substring(start).TrimEnd();
            return cells;
        }
        static bool NoUpdates(string line){
            if((line.Contains("--include-unknown")||line.Contains("--include-pinned"))&&Regex.IsMatch(line,@"^(?:Несколько \()?[0-9]+"))return true;
            return Regex.IsMatch(line,@"^(?:No (?:applicable|available) upgrade found|No packages need an update|(?:Применимые|Доступные) обновления не найдены|"+
                @"Es wurde kein anwendbares Upgrade gefunden|Kein verfügbares Upgrade gefunden|No se ha encontrado ninguna actualización (?:aplicable|disponible)|"+
                @"Aucune mise à niveau applicable trouvée|Mise à niveau disponible introuvable|找不到(?:适用|適用|可用)的升[级級]|"+
                @"(?:適用|利用)可能なアップグレード[はが]見つかりませんでした|(?:적용|사용) 가능한 업그레이드를 찾을 수 없습니다|"+
                @"Nenhuma atualização (?:aplicável|disponível) foi encontrada|Non è stato trovato alcun aggiornamento applicabile|Non sono stati trovati aggiornamenti disponibili)[.。]?$",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }
        // WinGet prints separate tables for packages requiring explicit targeting
        // and for pins. Never merge those into the ordinary selection.
        static bool PinnedHeader(string line){
            return Regex.IsMatch(line,@"explicit targeting|pin that needs|явный выбор целевого|используют закрепление|explizite Zielgruppenadressierung|Pin, der vor|"+
                @"destino explícito|pin que debe|ciblage explicite|épingle qui doit|显式目标|需要在升级前移除|明確顯示目標|更新前需要先移除的釘選|"+
                @"明示的対象化|削除する必要があるピン|명시적 대상 지정|업그레이드 전에 제거해야 하는 PIN|segmentação explícita|pin que precisa|targeting esplicito|PIN che deve",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }
        internal static List<ProgramUpdateInfo> Parse(string raw){
            var rows=new List<ProgramUpdateInfo>();
            var lines=Lines(raw);
            int sep=Array.FindIndex(lines,l=>Regex.IsMatch(l,@"^-{8,}$"));
            if(sep<0&&lines.Any(NoUpdates))return rows;
            if(sep<=0)throw Unsupported();
            if(lines.Take(sep-1).Any(PinnedHeader))return rows;
            var columns=Columns(lines[sep-1]);
            if(columns==null||columns.Length<4||(columns.Length==4&&SourceHeader.IsMatch(lines[sep-1])))throw Unsupported();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ambiguous=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var line in lines.Skip(sep+1)){
                if(line==""||Regex.IsMatch(line,@"^-{8,}$"))break;
                var cells=Cells(line,columns);
                if(cells==null||(cells.Length==5&&!String.Equals(cells[4],"winget",StringComparison.OrdinalIgnoreCase)))continue;
                string id=cells[1];
                if(!Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9_.+\-]{1,179}\z")||!id.Contains("."))continue;
                if(!seen.Add(id))ambiguous.Add(id);
                string name=cells[0].Trim(),current=cells[2].Trim(),next=cells[3].Trim();
                if(name==""||current==""||next==""||current==next||current.Contains("…")||next.Contains("…")||next.Length>100||
                   !Regex.IsMatch(next,@"\A[\p{L}0-9][\p{L}0-9 ._()+\-]*\z"))continue;
                rows.Add(new ProgramUpdateInfo{Name=name,Id=id,Current=current,Available=next});
            }
            rows.RemoveAll(x=>ambiguous.Contains(x.Id));
            if(rows.Count==0)throw Unsupported();
            return rows;
        }
        static Exception Unsupported(){return new InvalidDataException(L.S("WinGet вернул список в неизвестном формате. Обновите «Установщик приложений».","Unexpected WinGet output. Update App Installer.","无法读取 WinGet 列表。请更新应用安装程序。"));}
        internal static List<ProgramUpdateInfo> Check(){return QueryUpdates(CancellationToken.None);}
        static List<ProgramUpdateInfo> QueryUpdates(CancellationToken token){
            token.ThrowIfCancellationRequested();
            var result=Packages.ReadWinget(Packages.WinGetPath(),Query,token);
            if(result.Code==unchecked((int)0x8A150014)||result.Code==unchecked((int)0x8A15002B))return new List<ProgramUpdateInfo>();
            return Parse(result.Checked());
        }
        // Resolve icons off the UI thread, only for this list. The installer and
        // subsequent version checks continue to use only WinGet IDs and versions.
        internal static List<ProgramUpdateInfo> ForDisplay(CancellationToken token){
            var rows=QueryUpdates(token);
            token.ThrowIfCancellationRequested();
            if(rows.Count==0)return rows;
            try{
                var byName=UninstallCatalog.Desktop(token).Apps.ToLookup(x=>x.Name,StringComparer.OrdinalIgnoreCase);
                var matched=new Dictionary<ProgramUpdateInfo,InstalledApp>();
                foreach(var row in rows){
                    token.ThrowIfCancellationRequested();
                    var apps=byName[row.Name];
                    var candidates=(apps.Count()>1?apps.Where(x=>x.Version==row.Current):apps).Take(2).ToList();
                    if(candidates.Count==1)matched.Add(row,candidates[0]);
                }
                if(matched.Count>0)UninstallIcons.Resolve(matched.Values.Distinct().ToList(),token);
                foreach(var pair in matched)pair.Key.Image=pair.Value.Image;
            }catch(OperationCanceledException){throw;}
            catch(Exception){/* Fall back to the local catalogue when artwork is unavailable. */}
            return rows;
        }
        internal string Upgrade(){
            return UpgradeAndVerify(CancellationToken.None)?L.T("Требуется перезагрузка."):Name+"  ·  "+Available;
        }
        // A substring match could accept 1.20 instead of 1.2, or a proposed
        // version in the Available column while the old version is still installed.
        internal bool Installed(string output){
            if(PackagePresent(output,Id,"winget",Available))return true;
            // Some older clients return the single exact row without headers.
            // Accept it only with the full product name, ID and target version.
            if(String.IsNullOrEmpty(Name)||String.IsNullOrEmpty(Id)||String.IsNullOrEmpty(Available))return false;
            var rows=Lines(output).Where(x=>x.Length!=0).ToArray();
            return rows.Length==1&&Regex.IsMatch(rows[0],@"\A"+Regex.Escape(Name)+@"[ \t]{2,}"+
                Regex.Escape(Id)+@"[ \t]{2,}"+Regex.Escape(Available)+@"\z",RegexOptions.CultureInvariant);
        }
        internal static bool PackagePresent(string output,string package,string source,string expected){
            if(String.IsNullOrEmpty(package)||(source!="winget"&&source!="msstore"))return false;
            var lines=Lines(output);
            int sep=Array.FindIndex(lines,l=>Regex.IsMatch(l,@"^-{8,}$"));
            if(sep<0){
                var raw=lines.Where(s=>s.Length>0).ToArray();
                string version=expected==null?@"v?[0-9][\p{L}0-9._()+\-]*":Regex.Escape(expected);
                return raw.Length==1&&Regex.IsMatch(raw[0],@"\A"+Regex.Escape(package)+@"[ \t]+"+version+@"[ \t]+"+source+@"\z",
                    RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            }
            if(sep==0)return false;
            var columns=Columns(lines[sep-1]);
            if(columns==null)return false;
            bool hasSource=columns.Length==5||SourceHeader.IsMatch(lines[sep-1]);
            bool found=false;
            foreach(string line in lines.Skip(sep+1)){
                if(line==""||Regex.IsMatch(line,@"^-{8,}$"))break;
                var cells=Cells(line,columns);
                // Empty trailing Available cells are not printed by WinGet.
                if(cells==null&&!hasSource&&columns.Length==4)cells=Cells(line,columns.Take(3).ToArray());
                if(cells==null||!String.Equals(cells[1],package,StringComparison.OrdinalIgnoreCase))continue;
                if(cells[2]==""||(hasSource&&!String.Equals(cells[cells.Length-1],source,StringComparison.OrdinalIgnoreCase)))return false;
                if(found||(expected!=null&&!String.Equals(VersionText(package,cells[2]),VersionText(package,expected),StringComparison.Ordinal)))return false;
                found=true;
            }
            return found;
        }
        // True means the installer succeeded but needs a restart.
        internal bool UpgradeAndVerify(CancellationToken cancellation){
            cancellation.ThrowIfCancellationRequested();
            return Packages.WithInstallLock(()=>UpgradeLocked(cancellation));
        }
        bool UpgradeLocked(CancellationToken cancellation){
            if(Packages.PendingRestart(Id))return true;
            var fresh=QueryUpdates(cancellation).SingleOrDefault(x=>x.Id==Id&&x.Available==Available&&x.Current==Current);
            // A cancellation during the version check must not start an installer.
            cancellation.ThrowIfCancellationRequested();
            if(fresh==null){
                // A previous installer in this queue may already have updated the package.
                if(Installed(Packages.ReadWinget(Packages.WinGetPath(),"list --id "+Id+" --exact --source winget --disable-interactivity",cancellation).Checked()))return false;
                throw UninstallCatalog.Changed();
            }
            var update=Packages.RunWinget(Packages.WinGetPath(),"upgrade --id "+fresh.Id+" --exact --version "+Platform.Quote(fresh.Available)+
                " --source winget --disable-interactivity");
            Packages.CheckRestartFailure(update.Code);
            if(Packages.NeedsRestart(update.Code)){Packages.MarkRestart(Id);return true;}
            update.Checked();
            var verify=Packages.ReadWinget(Packages.WinGetPath(),"list --id "+fresh.Id+" --exact --source winget --disable-interactivity",CancellationToken.None).Checked();
            if(!fresh.Installed(verify))throw new IOException(L.S("WinGet не подтвердил новую версию. Обновите список.","WinGet could not confirm the new version. Refresh the list.","WinGet 未确认新版本，请刷新列表。"));
            return false;
        }
    }

    internal partial class Shell {
        List<ProgramUpdateInfo> availableUpdates;
        const string IgnoreList="ignored-updates.txt";
        // A refresh may replace both ends of a proposed upgrade. Select only
        // the exact versions the user reviewed, even if the package ID survives.
        readonly HashSet<string> pickedUpdates=new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string,string> updateErrors=new Dictionary<string,string>(StringComparer.Ordinal);
        static string UpdateKey(ProgramUpdateInfo item){return item.Id+"\n"+item.Current+"\n"+item.Available;}
        static string UpdateSelectedTitle{get{return L.S("Обновить выбранные","Update selected","更新所选应用");}}
        bool showIgnored;
        void SetIgnored(string id,bool ignore){
            if(busy)return;
            var ids=Choices.Load(IgnoreList);
            if(ignore)ids.Add(id);else ids.Remove(id);
            try{Choices.Save(IgnoreList,ids);}
            catch(Exception e){Error(L.T("Обновить"),e);return;}
            if(ignore)pickedUpdates.RemoveWhere(key=>key.StartsWith(id+"\n",StringComparison.OrdinalIgnoreCase));
            if(ids.Count==0&&SkippedReleases().Count==0)showIgnored=false;
            Render(true);
        }
        void DrawUpdates(){
            var ignored=Choices.Load(IgnoreList);
            var skipped=SkippedReleases();
            int ignoredCount=ignored.Count+skipped.Count;
            if(ignoredCount==0)showIgnored=false;
            if(!showIgnored)DrawSelfUpdate();
            if(ignoredCount>0){
                string title=L.S("Игнорируемые","Ignored","已忽略")+" · "+ignoredCount;
                string text=showIgnored?L.S("К обновлениям","Back to updates","返回更新"):title;
                var heading=V.Grid(-1,0);heading.Margin=V.M(1,8);
                var toggle=V.Flat(V.Text(text,13,"Accent",true),()=>{showIgnored=!showIgnored;Render();},text);
                V.Name(toggle,"updates-ignored",text);toggle.Padding=new Thickness(9,4,9,4);
                string source=availableUpdates==null?"WinGet":"WinGet · "+availableUpdates.Count(x=>!ignored.Contains(x.Id));
                V.At(heading,OneLine(showIgnored?title:source,14,"Ink",true));V.At(heading,toggle,1);body.Children.Add(heading);
                if(showIgnored){
                    var list=new StackPanel();body.Children.Add(V.Box(list));
                    foreach(var release in skipped.OrderByDescending(x=>new Version(x))){
                        var line=V.Grid(44,-1,0);line.Margin=new Thickness(14,10,12,10);
                        V.At(line,Brand.Mark(30));
                        V.At(line,V.Stack(OneLine(Brand.DisplayName,14,"Ink",true),OneLine(release,12,"Muted")),1);
                        var restore=V.Btn(L.S("Вернуть","Restore","恢复"),()=>{
                            if(SetReleaseIgnored(release,false)){
                                Render(true);
                                CheckForNewVersion();
                            }
                        });
                        V.Name(restore,"unignore-release-"+release,restore.Content+" · "+Brand.DisplayName+" "+release);
                        V.At(line,restore,2);
                        if(list.Children.Count>0)list.Children.Add(V.Rule());list.Children.Add(line);
                    }
                    foreach(var id in ignored.OrderBy(x=>x)){
                        var saved=availableUpdates==null?null:availableUpdates.FirstOrDefault(x=>String.Equals(x.Id,id,StringComparison.OrdinalIgnoreCase));
                        var line=V.Grid(44,-1,0);line.Margin=new Thickness(14,10,12,10);
                        string name=saved==null?id:saved.Name;
                        V.At(line,saved==null||saved.Image==null?PackageArt.Logo(id,name):InstalledIcon(saved.Image));
                        var label=V.Stack(OneLine(name,14,"Ink",true),OneLine(saved==null?L.S("Скрыто в Click’n’Win","Hidden in Click’n’Win","在 Click’n’Win 中隐藏"):id,12,"Muted"));
                        label.Margin=new Thickness(0,0,9,0);label.ToolTip=id;V.At(line,label,1);
                        var restore=V.Btn(L.S("Вернуть","Restore","恢复"),()=>SetIgnored(id,false));
                        V.Name(restore,"unignore-"+id,restore.Content+" · "+name);V.At(line,restore,2);
                        if(list.Children.Count>0)list.Children.Add(V.Rule());list.Children.Add(line);
                    }
                    return;
                }
            }
            if(availableUpdates==null){
                Loading(L.S("Проверяем версии через WinGet…","Checking versions with WinGet…","正在通过 WinGet 检查版本…"),
                    ct=>ProgramUpdateInfo.ForDisplay(ct),list=>availableUpdates=list);return;
            }
            var rebooting=availableUpdates.Where(x=>!ignored.Contains(x.Id)&&Packages.PendingRestart(x.Id)).ToList();
            var visible=availableUpdates.Where(x=>!ignored.Contains(x.Id)&&!Packages.PendingRestart(x.Id)).ToList();
            if(rebooting.Count!=0){
                body.Children.Add(V.Box(V.Text(Packages.AwaitingRestart+" · "+String.Join(", ",rebooting.Select(x=>x.Name)),13,"Muted"),"Card",10,16));
                if(visible.Count==0){pickedUpdates.Clear();return;}
            }
            pickedUpdates.IntersectWith(visible.Select(UpdateKey));
            var known=new HashSet<string>(availableUpdates.Select(UpdateKey),StringComparer.Ordinal);
            foreach(var key in updateErrors.Keys.Where(k=>!known.Contains(k)).ToArray())updateErrors.Remove(key);
            if(visible.Count==0&&availableUpdates.Count>0){
                body.Children.Add(V.Text(L.S("Все найденные обновления скрыты.","All available updates are hidden.","已隐藏所有可用更新。"),13,"Muted"));return;
            }
            if(visible.Count==0){
                body.Children.Add(V.Box(V.Text(L.S("WinGet не нашёл доступных обновлений.","WinGet found no updates.","WinGet 未发现更新。")), "Card",10,16));return;
            }
            // Keep selection and the one action reachable even at the bottom of a long list.
            var checks=new Dictionary<ProgramUpdateInfo,CheckBox>();
            bool marking=false;
            Action sync=null;
            Action<bool> mark=on=>{
                marking=true;
                try{foreach(var box in checks.Values)box.IsChecked=on;}
                finally{marking=false;}
                sync();
            };
            var all=Master("updates-all",mark);
            var clear=V.IconButton("\uE7A7",L.T("Снять все отметки"),()=>mark(false));
            V.Name(clear,"updates-reset",L.T("Снять все отметки"));
            var apply=V.Btn("",()=>UpgradeSelected(visible.Where(x=>Marked(checks[x])).ToArray()),true);
            var warning=L.S("Сохраните работу. Установщик может закрыть программу.","Save your work. The installer may close the app.","请先保存工作，安装程序可能会关闭应用。");
            apply.ToolTip=warning;
            var bar=V.Grid(0,0,-1,0);bar.Margin=new Thickness(14,8,9,8);
            V.At(bar,all);V.At(bar,clear,1);V.At(bar,apply,3);
            purchaseBar.Child=V.Box(bar);purchaseBar.Visibility=Visibility.Visible;
            sync=()=>{
                pickedUpdates.Clear();
                foreach(var pair in checks)if(Marked(pair.Value))pickedUpdates.Add(UpdateKey(pair.Key));
                SetMaster(all,checks.Values);
                clear.IsEnabled=apply.IsEnabled=pickedUpdates.Count>0;
                string text=UpdateSelectedTitle+" · "+pickedUpdates.Count;
                apply.Content=text;V.Name(apply,"updates-apply",text);
            };
            var stack=new StackPanel();body.Children.Add(V.Box(stack));
            foreach(var item in visible){
                string key=UpdateKey(item);
                var check=new CheckBox{IsChecked=pickedUpdates.Contains(key),VerticalAlignment=VerticalAlignment.Center};
                check.ToolTip=L.T("Выбрать для обновления · ")+item.Name;
                V.Name(check,"pick-update-"+item.Id,check.ToolTip+" · "+item.Available);
                checks.Add(item,check);V.OnCheck(check,()=>{if(!marking)sync();});
                var label=V.Stack(OneLine(item.Caption,14,"Ink",true),OneLine(item.Versions,12,"Muted"));
                label.ToolTip=item.Name+"\n"+item.Id+"\n"+item.Current+" → "+item.Available;
                label.Margin=new Thickness(0,0,9,0);
                string error;
                if(updateErrors.TryGetValue(key,out error)){
                    var message=OneLine(error,12,"Alert");message.ToolTip=error;label.Children.Add(message);
                }
                var row=V.Grid(34,44,-1,0,0);row.Margin=new Thickness(14,10,12,10);
                V.At(row,check);V.At(row,item.Image==null?PackageArt.Logo(item.Id,item.Name):InstalledIcon(item.Image),1);V.At(row,label,2);
                var update=V.Btn(L.T("Обновить"),()=>Upgrade(item));
                V.Name(update,"upgrade-"+item.Id,item.Name+" · "+item.Available);
                update.ToolTip=item.Id+" · "+item.Available+"\n"+warning;V.At(row,update,3);
                var skip=V.Btn(L.S("Игнорировать","Ignore","忽略"),()=>SetIgnored(item.Id,true));
                update.VerticalAlignment=skip.VerticalAlignment=VerticalAlignment.Center;
                skip.Margin=new Thickness(7,0,0,0);V.Name(skip,"ignore-"+item.Id,skip.Content+" · "+item.Name);
                skip.ToolTip=L.S("Скрыть все версии в Click’n’Win. Вернуть можно в списке игнорируемых.","Hide all versions here. Restore from Ignored.","隐藏所有版本，可在已忽略列表恢复。");V.At(row,skip,4);
                if(stack.Children.Count>0)stack.Children.Add(V.Rule());stack.Children.Add(row);
            }
            sync();
        }
        void UpgradeSelected(ProgramUpdateInfo[] items){
            if(busy||items.Length==0)return;
            string title=L.S("Обновления программ","App updates","应用更新");
            RunAction(title,()=>RunUpdates(items));
        }
        Action<int,string,string> PackageProgress(CancellationTokenSource cancel,int count,bool upgrading){
            string prefix=upgrading?"updates":"catalog";
            var current=OneLine("",14,"Ink",true);
            var meter=V.Meter(4,false);meter.Maximum=count;meter.Margin=V.M(6,0);
            V.Name(meter,prefix+"-progress",upgrading?UpdateSelectedTitle:L.T("Установить"));
            Button stop=null;
            stop=V.Btn(L.S("Отменить очередь","Cancel queue","取消队列"),()=>{
                cancel.Cancel();stop.IsEnabled=false;
                current.Text=upgrading?L.S("Завершаем текущее обновление…","Finishing current update…","正在完成当前更新…"):
                    L.S("Завершаем текущую установку…","Finishing current installation…","正在完成当前安装…");
            });
            stop.VerticalAlignment=VerticalAlignment.Center;
            stop.ToolTip=upgrading?L.S("Отменить оставшиеся обновления. Запущенный установщик завершит работу.","Cancel pending updates. The current installer will finish.","取消余下的更新。已启动的安装程序将继续运行。"):
                L.S("Отменить оставшиеся установки. Запущенный установщик завершит работу.","Cancel pending installs. The current installer will finish.","取消余下的安装。已启动的安装程序将继续运行。");
            V.Name(stop,prefix+"-cancel",stop.Content.ToString());
            var bar=V.Grid(53,-1,0);bar.Margin=new Thickness(10,6,9,6);
            var art=ActivityArt.Updates();art.Width=art.Height=42;V.At(bar,art);
            var state=V.Stack(current,meter);state.VerticalAlignment=VerticalAlignment.Center;state.Margin=new Thickness(0,0,14,0);
            V.At(bar,state,1);V.At(bar,stop,2);
            progress.Visibility=messageBar.Visibility=Visibility.Collapsed;
            purchaseBar.Child=V.Box(bar);purchaseBar.IsEnabled=true;purchaseBar.Visibility=Visibility.Visible;
            return (done,name,detail)=>{
                meter.Value=done;
                if(name==null){
                    stop.IsEnabled=false;
                    current.Text=done+" / "+count+"   "+detail;
                }else current.Text=(done+1)+" / "+count+"   "+name;
                current.ToolTip=detail;
            };
        }
        Sheet UpdateReport(string summary,string log,ProgramUpdateInfo[] items,Dictionary<string,string> failures,HashSet<string> restart,List<ProgramUpdateInfo> pending){
            string titleText=L.T("Обновления программ");
            var sheet=new Sheet(this,titleText,summary,true);
            foreach(var item in items.OrderByDescending(x=>failures.ContainsKey(x.Id))){
                string problem;
                bool failed=failures.TryGetValue(item.Id,out problem),reboot=restart.Contains(item.Id),skipped=pending.Contains(item);
                string tone=failed?"Alert":reboot||skipped?"Muted":"Good";
                string status=failed?L.T("Ошибка"):reboot?Packages.AwaitingRestart:skipped?
                    L.S("Не запущено","Not started","未启动"):L.S("Обновлено","Updated","已更新");
                var row=V.Grid(42,-1,0);row.Margin=new Thickness(10,11,10,11);
                V.At(row,item.Image==null?PackageArt.Logo(item.Id,item.Name):InstalledIcon(item.Image));
                var title=OneLine(item.Caption,14,"Ink",true);title.ToolTip=item.Name+" · "+item.Id;
                var label=V.Stack(title,OneLine(item.Versions,12,"Muted"));label.Margin=new Thickness(0,0,10,0);
                if(failed){
                    var reason=OneLine(problem.Split('\r','\n').FirstOrDefault()??"",12,"Alert");
                    reason.ToolTip=problem;label.Children.Add(reason);
                }
                V.At(row,label,1);
                var badge=V.Grid(23,0);
                V.At(badge,V.Icon(failed?"\uE783":reboot?"\uE777":skipped?"\uE823":"\uE73E",15,tone));
                V.At(badge,V.Text(status,13,tone,true),1);V.At(row,badge,2);
                if(sheet.Body.Children.Count!=0)sheet.Body.Children.Add(V.Rule());
                sheet.Body.Children.Add(row);
            }
            sheet.Actions.Children.Add(V.Btn(L.S("Подробнее","Details","详情"),()=>Sheet.Report(sheet,titleText,log)));
            sheet.ActionButton(L.T("Закрыть"),true,true).IsDefault=true;
            return sheet;
        }
        async Task<Outcome> RunUpdates(ProgramUpdateInfo[] items){
            using(var cancel=new CancellationTokenSource()){
                var show=PackageProgress(cancel,items.Length,true);
                int updated=0,failed=0,waiting=0;
                var log=new List<string>();
                var errors=new Dictionary<string,string>();var restart=new HashSet<string>();
                var shown=new List<ProgramUpdateInfo>();
                var pending=new List<ProgramUpdateInfo>(items);
                foreach(var item in items){
                    if(cancel.IsCancellationRequested)break;
                    string key=UpdateKey(item);
                    if(Choices.Load(IgnoreList).Contains(item.Id)){pickedUpdates.Remove(key);pending.Remove(item);continue;}
                    string detail=item.Name+"  ·  "+item.Id+"  ·  "+item.Current+" → "+item.Available;
                    show(updated+failed+waiting,item.Name,detail);
                    try{
                        bool reboot=await Task.Run(()=>item.UpgradeAndVerify(cancel.Token));
                        if(reboot){waiting++;restart.Add(item.Id);}else updated++;
                        pickedUpdates.Remove(key);updateErrors.Remove(key);
                        log.Add(detail+"\n"+(reboot?L.T("Требуется перезагрузка."):L.S("Обновлено","Updated","已更新")));
                    }catch(Exception e){
                        if(e is OperationCanceledException&&cancel.IsCancellationRequested)break;
                        string message=e.GetBaseException().Message;
                        updateErrors[key]=errors[item.Id]=message;failed++;
                        log.Add(detail+"\n"+L.T("Ошибка")+" · "+message);
                    }
                    shown.Add(item);pending.Remove(item);
                }
                string notStarted=L.S("Не запущено","Not started","未启动");
                if(pending.Count>0)log.Add(notStarted+"\n"+String.Join("\n",pending.Select(x=>x.Name+"  ·  "+x.Id)));
                string summary=L.S("Обновлено","Updated","已更新")+" · "+updated+
                    (failed>0?"   "+L.S("Ошибок","Failed","失败")+" · "+failed:"")+
                    (pending.Count>0?"   "+notStarted+" · "+pending.Count:"")+
                    (waiting>0?"   "+Packages.AwaitingRestart+" · "+waiting:"");
                show(updated+failed+waiting,null,summary);
                availableUpdates=null;installed=null;
                bool partial=failed>0||pending.Count>0;
                var result=new Outcome(summary+"\n\n"+String.Join("\n\n",log),summary){Partial=partial};
                if(partial||waiting>0)result.Present=()=>UpdateReport(summary,result.Detail,shown.Concat(pending).ToArray(),errors,restart,pending).ShowDialog();
                return result;
            }
        }
        void Upgrade(ProgramUpdateInfo picked){
            UpgradeSelected(new[]{picked});
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clicknwin {
    // Older journal records only carry a display name. They can be used to
    // locate and display candidates but never authorize a registry deletion.
    internal static class RemovalReview {
        static readonly string[] prefixes={"Удаление программ · ","Uninstaller · ","卸载程序 · "};
        internal static List<Entry> Recent(){
            return Journal.Read().Where(e=>prefixes.Any(p=>e.Name.StartsWith(p,StringComparison.Ordinal))&&
                new[]{"Удалено · ","Uninstalled · ","已卸载 · "}.Any(p=>e.Text.StartsWith(p,StringComparison.Ordinal))).
                GroupBy(e=>Label(e),StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).Take(30).ToList();
        }
        internal static string Label(Entry item){
            return item.Name.Substring(item.Name.IndexOf(" · ",StringComparison.Ordinal)+3);
        }
        static bool Safe(string name){
            return !String.IsNullOrWhiteSpace(name)&&name.Length>=4&&name.Length<125&&name.TrimEnd(' ','.')==name&&
                name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!name.Contains("..")&&name.All(c=>!Char.IsControl(c));
        }
        internal const string HistoryFile="reviewed-removals.txt";
        internal static string Id(Entry entry){
            return PortableApps.Digest(Encoding.UTF8.GetBytes(entry.Name+"\n"+entry.Time.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        internal static string Inspect(string name,string vendor,List<RemovalTrace> approved){
            return InspectDetailed(name,vendor,approved,null);
        }
        internal static string InspectDetailed(string name,string vendor,List<RemovalTrace> approved,Action<bool,int> completed){
            var product=RemovalTraces.Product(name);
            if(!Safe(product))return L.S("Название неоднозначно. Изменений нет.","Ambiguous name. Nothing changed.","名称不明确，未更改。");
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase){product};
            string first=product.Split(' ')[0];
            var owners=new HashSet<string>(roots,StringComparer.OrdinalIgnoreCase);
            if(Safe(first)&&first.Length>=5)owners.Add(first);
            if(Safe(vendor))owners.Add(vendor);
            foreach(string brand in new[]{"Microsoft","Microsoft Corporation","OpenAI","Voidtools","Meishe","Insta360","Insta360 Studio","Adobe","Google","Mozilla","Valve","JetBrains","WindowsApps"})owners.Add(brand);
            var watch=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var folders=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            string slug=String.Concat(product.Where(Char.IsLetterOrDigit));
            Func<string,bool> match=raw=>{
                if(String.IsNullOrEmpty(raw))return false;
                if(raw.Length>250)return false;
                string leaf=raw.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?raw.Substring(0,raw.Length-4):raw;
                leaf=RemovalTraces.Product(leaf);
                return roots.Contains(leaf)||(slug.Length>=5&&(String.Equals(slug,String.Concat(leaf.Where(Char.IsLetterOrDigit)),StringComparison.OrdinalIgnoreCase)||
                    leaf.StartsWith(slug+".",StringComparison.OrdinalIgnoreCase)||leaf.StartsWith(slug+" ",StringComparison.OrdinalIgnoreCase)||
                    leaf.StartsWith(slug+"_",StringComparison.OrdinalIgnoreCase)||leaf.EndsWith("."+slug,StringComparison.OrdinalIgnoreCase)));
            };
            // Match full path components, not arbitrary fragments or typed document names.
            Func<object,bool> reference=value=>{
                string path=value as string;
                if(String.IsNullOrWhiteSpace(path)||path.Length>4096)return false;
                return path.Split('\\','/','"',',').Any(chunk=>match(chunk.Trim()));
            };
            Action<string> add=full=>{if(!approved.Any(t=>String.Equals(t.ShortPath,full,StringComparison.OrdinalIgnoreCase)))watch.Add(full);};
            int inspected=0,unreadable=0;
            const string cur=@"SOFTWARE\Microsoft\Windows\CurrentVersion\";
            var branches=new[]{@"SOFTWARE",@"SOFTWARE\Classes",@"SOFTWARE\Classes\Applications",cur+"App Paths",cur+"Uninstall",
                cur+"Run",cur+"RunOnce",cur+"RunOnceEx",cur+"Explorer\\StartupApproved\\Run",cur+"Explorer\\StartupApproved\\Run32",
                cur+"Explorer\\StartupApproved\\StartupFolder",cur+"Explorer\\ShellIconOverlayIdentifiers",
                @"SOFTWARE\WOW6432Node\RegisteredApplications",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce",
                @"SOFTWARE\Classes\Drive\shell",@"SOFTWARE\Classes\DesktopBackground\Shell",@"SOFTWARE\Classes\AllFilesystemObjects\shell",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",@"SOFTWARE\RegisteredApplications",@"SOFTWARE\WOW6432Node",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths",@"SOFTWARE\Classes\Directory\shell",
                @"SOFTWARE\Classes\Directory\Background\shell",@"SOFTWARE\Classes\Folder\shell",@"SOFTWARE\Classes\*\shell",
                @"SOFTWARE\Classes\*\shellex\ContextMenuHandlers",@"SOFTWARE\Classes\AllFilesystemObjects\shellex\ContextMenuHandlers",
                @"SOFTWARE\Classes\Directory\shellex\ContextMenuHandlers",@"SOFTWARE\Classes\Folder\shellex\ContextMenuHandlers",
                @"SOFTWARE\Classes\Directory\Background\shellex\ContextMenuHandlers",@"SYSTEM\CurrentControlSet\Services"};
            foreach(bool machine in new[]{false,true}){
                using(var root=UninstallCatalog.Hive(machine,false)){
                    foreach(string parent in branches){
                        if(!machine&&parent.StartsWith("SYSTEM"))continue;
                        try{
                            using(var group=root.OpenSubKey(parent)){
                                if(group==null)continue;
                                inspected++;
                                var prefix=(machine?"HKLM":"HKCU")+"\\"+parent+"\\";
                                foreach(string entry in group.GetSubKeyNames()){
                                    bool known=match(entry);
                                    if(known)add(prefix+entry);
                                    bool settings=parent==@"SOFTWARE"||parent==@"SOFTWARE\WOW6432Node";
                                    if(settings&&!entry.StartsWith("{",StringComparison.Ordinal)){
                                        try{using(var child=group.OpenSubKey(entry)){
                                            if(child==null)continue;
                                            inspected++;
                                            foreach(string sub in child.GetSubKeyNames())
                                                if(match(sub))add(prefix+entry+"\\"+sub);
                                        }}catch(UnauthorizedAccessException){unreadable++;}catch(System.Security.SecurityException){unreadable++;}
                                    }else if(!known&&(parent.EndsWith("Uninstall")||parent.StartsWith("SYSTEM")||parent.EndsWith("App Paths")||parent.EndsWith(@"\shell",StringComparison.OrdinalIgnoreCase)||parent.EndsWith(@"\Applications"))){
                                        try{using(var child=group.OpenSubKey(entry)){
                                            if(child==null)continue;
                                            inspected++;
                                            if(match(child.GetValue("DisplayName") as string)||reference(child.GetValue("ImagePath"))||
                                                reference(child.GetValue("InstallLocation"))||reference(child.GetValue("DisplayIcon"))||reference(child.GetValue("")))add(prefix+entry);
                                            else if(parent.EndsWith(@"\shell",StringComparison.OrdinalIgnoreCase)||parent.EndsWith(@"\Applications")){
                                                using(var cmd=child.OpenSubKey(parent.EndsWith(@"\shell",StringComparison.OrdinalIgnoreCase)?"command":@"shell\open\command"))
                                                    if(cmd!=null&&reference(cmd.GetValue("")))add(prefix+entry);
                                            }
                                        }}catch(UnauthorizedAccessException){unreadable++;}catch(System.Security.SecurityException){unreadable++;}
                                    }
                                }
                                if(parent.EndsWith("\\Run")||parent.EndsWith("\\RunOnce")||parent.Contains("\\StartupApproved\\")||parent.EndsWith("RegisteredApplications"))
                                    foreach(var value in group.GetValueNames())if(match(value)||reference(group.GetValue(value)))add(prefix+"["+value+"]");
                            }
                        }catch(UnauthorizedAccessException){unreadable++;}catch(System.Security.SecurityException){unreadable++;}catch(IOException){unreadable++;}
                    }
                }
            }
            foreach(var location in new[]{Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.CommonApplicationData,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}){
                string root=Environment.GetFolderPath(location);
                if(String.IsNullOrEmpty(root))continue;
                foreach(string parent in owners.Concat(new[]{"","Programs"})){
                    if(parent=="WindowsApps")continue;
                    foreach(string leaf in new[]{product,slug}){
                        if(!Safe(leaf))continue;
                        var dir=Path.Combine(root,parent,leaf);
                        if(Directory.Exists(dir))folders.Add(dir);
                        if(File.Exists(dir+".lnk"))folders.Add(dir+".lnk");
                    }
                }
            }
            // User profiles often use a developer name that differs from the name in Add/Remove Programs.
            foreach(var location in new[]{Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.CommonApplicationData}){
                try{
                    string dir=Environment.GetFolderPath(location);if(String.IsNullOrWhiteSpace(dir))continue;
                    foreach(string owner in Directory.EnumerateDirectories(dir)){
                        try{
                            if((File.GetAttributes(owner)&FileAttributes.ReparsePoint)!=0)continue;
                            foreach(string leaf in new[]{product,slug}){
                                if(!Safe(leaf))continue;
                                string full=Path.Combine(owner,leaf);
                                if(Directory.Exists(full))folders.Add(full);
                            }
                        }catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            // Look for old COM servers by the registered DLL/EXE path. COM ownership can be shared.
            if(slug.Length>=5)foreach(bool machine in new[]{true,false}){
                using(var root=UninstallCatalog.Hive(machine,false)){
                    foreach(string path in new[]{@"SOFTWARE\Classes\CLSID",@"SOFTWARE\Classes\WOW6432Node\CLSID"}){
                        try{using(var clsids=root.OpenSubKey(path)){
                            if(clsids==null)continue;inspected++;
                            foreach(string id in clsids.GetSubKeyNames()){
                                try{using(var c=clsids.OpenSubKey(id)){
                                    if(c==null)continue;
                                    foreach(string child in new[]{"InprocServer32","LocalServer32"}){
                                        using(var server=c.OpenSubKey(child)){
                                            if(server==null)continue;
                                            string command=server.GetValue("") as string;
                                            if(String.IsNullOrWhiteSpace(command))continue;
                                            if(command.IndexOf("\\"+product+"\\",StringComparison.OrdinalIgnoreCase)>=0||
                                               command.IndexOf("\\"+slug+".",StringComparison.OrdinalIgnoreCase)>=0)
                                                add((machine?"HKLM":"HKCU")+"\\"+path+"\\"+id+"\\"+child);
                                        }
                                    }
                                }}catch(UnauthorizedAccessException){unreadable++;}catch(System.Security.SecurityException){unreadable++;}
                            }
                        }}catch(IOException){unreadable++;}catch(UnauthorizedAccessException){unreadable++;}catch(System.Security.SecurityException){unreadable++;}
                    }
                }
            }
            var b=new StringBuilder();
            b.AppendLine(L.S("Проверено разделов реестра · ","Registry branches inspected · ","已检查注册表分支 · ")+inspected+
                (unreadable>0?L.S("   Недоступно · ","   Unavailable · ","   无法读取 · ")+unreadable:""));
            if(approved.Count>0){
                b.AppendLine().AppendLine(L.S("Подтверждённые записи","Verified entries","已确认的项")+" · "+approved.Count);
                foreach(var t in approved)b.AppendLine(t.ShortPath);
            }
            if(watch.Count>0){
                b.AppendLine().AppendLine(L.S("Совпадения по имени · только просмотр. Могут использоваться другими программами.","Name matches · review only. Other apps may still use these keys.","名称匹配 · 仅供查看，其他应用可能仍在使用。"));
                foreach(string v in watch)b.AppendLine(v);
            }
            if(folders.Count>0){
                b.AppendLine().AppendLine(L.S("Данные на диске · оставлены, могут содержать настройки и проекты.","App data retained · may include settings or projects.","保留的应用数据 · 可能含有设置和项目。"));
                foreach(string v in folders)b.AppendLine(v);
            }
            if(watch.Count==0&&folders.Count==0&&approved.Count==0)b.AppendLine(L.S("В проверенных разделах и папках совпадений нет.","No matches in the locations checked.","已检查的位置中没有匹配项。"));
            if(completed!=null)completed(inspected>0&&watch.Count==0&&folders.Count==0&&approved.Count==0,unreadable);
            return b.ToString().TrimEnd();
        }
    }

    internal partial class Shell {
        static string RemovalReports {get{return L.S("Проверка остатков","Review leftovers","检查残留");}}
        string removalSummary,removalDetails;
        void PastRemovals(){
            try{
                var allItems=RemovalReview.Recent();
                var reviewed=Choices.Load(RemovalReview.HistoryFile);
                var history=allItems.Where(h=>!reviewed.Contains(RemovalReview.Id(h))).ToList();
                var rows=new Dictionary<Entry,FrameworkElement>();
                var status=V.Text("",13,"Good",true);status.Visibility=Visibility.Collapsed;status.Margin=V.M(0,10);
                Button all=null;
                int limited=0;
                Action<Entry,string,int> finish=(entry,report,unreadable)=>{
                    if(unreadable>0)limited++;
                    Journal.Add(RemovalReports+" · "+RemovalReview.Label(entry),unreadable>0?L.T("Частично"):L.T("Готово"),report);
                    reviewed.IntersectWith(allItems.Select(RemovalReview.Id));
                    reviewed.Add(RemovalReview.Id(entry));Choices.Save(RemovalReview.HistoryFile,reviewed);
                    history.Remove(entry);rows[entry].Visibility=Visibility.Collapsed;
                    if(all!=null){
                        all.Content=L.S("Проверить все","Scan all","检查全部")+" · "+history.Count;
                        all.Visibility=history.Count==0?Visibility.Collapsed:Visibility.Visible;
                    }
                    status.Visibility=Visibility.Visible;
                    status.SetResourceReference(TextBlock.ForegroundProperty,limited>0?"Alert":"Good");
                    status.Text=limited>0?L.S("В проверенных местах следов нет. Часть разделов недоступна. Подробности в журнале.","No matches in scanned locations. Some keys were inaccessible. See the log.","已检查位置未发现残留。部分注册表项无法访问，请查看日志。"):L.S("Проверено. В доступных папках и реестре следов нет. Отчёт в журнале.","Checked. No traces in scanned folders or registry keys. See the log.","已检查，未发现残留。详见日志。");
                };
                var dialog=new Sheet(this,RemovalReports,L.S("Проверьте, что осталось на компьютере. Сначала покажем список. Общие ключи и личные файлы оставим.",
                    "Review traces of past removals. Shared keys and personal files are protected.","查看报告或按名称检查已卸载的应用。名称匹配仅供查看。"),true);
                dialog.Body.Children.Add(status);
                if(history.Count==0)dialog.Body.Children.Add(V.Text(L.S("Нет удалений, ожидающих проверки.","No removals awaiting review.","没有待检查的卸载记录。"),14,"Muted"));
                if(history.Count>0){
                    all=V.Btn(L.S("Проверить все","Scan all","检查全部")+"  ·  "+history.Count,()=>{},true);
                    all.Margin=V.M(0,8);all.HorizontalAlignment=HorizontalAlignment.Left;V.Name(all,"rescan-all",RemovalReports);
                    all.Click+=async(s,e)=>{
                        all.IsEnabled=false;
                        try{
                            var pending=history.ToArray();
                            var reports=new List<string>();
                            dialog.Body.IsEnabled=false;
                            foreach(var h in pending){
                                if(!dialog.IsVisible)return;
                                string n=RemovalReview.Label(h);var app=RemovalTraces.Historical(n);
                                bool empty=false;int missed=0;
                                var report=await System.Threading.Tasks.Task.Run(()=>RemovalReview.InspectDetailed(n,null,RemovalTraces.Scan(app),(v,m)=>{empty=v&&OrphanData.Candidates(app).Count==0;missed=m;}));
                                if(!dialog.IsVisible)return;
                                if(empty)finish(h,report,missed);else reports.Add(n+"\r\n"+report);
                            }
                            if(dialog.IsVisible&&reports.Count>0)Sheet.Report(dialog,RemovalReports,String.Join("\r\n\r\n",reports),true);
                        }catch(Exception ex){if(dialog.IsVisible)Sheet.Report(dialog,RemovalReports,ex.GetBaseException().Message);}
                        finally{all.IsEnabled=true;dialog.Body.IsEnabled=true;}
                    };
                    var bar=new StackPanel{Orientation=Orientation.Horizontal};
                    all.Margin=new Thickness(0,0,9,0);bar.Children.Add(all);
                    DeepButton(dialog,bar,history.Select(RemovalReview.Label).ToArray());dialog.Body.Children.Add(bar);
                }
                foreach(var e in history){
                    var name=RemovalReview.Label(e);
                    var row=V.Grid(-1,0,0);row.Margin=V.M(8,8);
                    var label=OneLine(name,14,"Ink",true);label.ToolTip=name;
                    V.At(row,V.Stack(label,V.Text(e.Time.ToString("g"),12,"Muted")));
                    var report=V.Btn(L.S("Отчёт","Report","报告"),()=>Sheet.Report(dialog,name,e.Text));
                    report.Margin=new Thickness(10,0,8,0);V.At(row,report,1);
                    Button scan=null;
                    scan=V.Btn(L.S("Проверить","Scan","检查"),async()=>{
                        dialog.Body.IsEnabled=false;
                        try{
                            var app=RemovalTraces.Historical(name);
                            var dataLog=await RemainingData(dialog,app);
                            var matches=await System.Threading.Tasks.Task.Run(()=>RemovalTraces.Scan(app));
                            bool empty=false;int missed=0;
                            var result=dataLog+await System.Threading.Tasks.Task.Run(()=>RemovalReview.InspectDetailed(name,null,matches,(v,m)=>{empty=v&&OrphanData.Candidates(app).Count==0;missed=m;}));
                            if(!dialog.IsVisible)return;
                            if(empty){finish(e,result,missed);if(!String.IsNullOrWhiteSpace(dataLog))Sheet.Report(dialog,name,result);return;}
                            if(matches.Count==0){Sheet.Report(dialog,name,result);return;}
                            var check=new Sheet(dialog,name,L.S("Можно убрать пустой раздел. Сначала сохраним REG-копию. Файлы останутся на месте.",
                                "Back up and remove the empty registry key. Files will stay in place.","可在备份后删除空注册表项，保留文件。"),true);
                            check.Body.Children.Add(V.Text(result,13));
                            var cancel=check.ActionButton(L.T("Закрыть"),false,false);cancel.IsDefault=true;cancel.IsCancel=true;
                            check.ActionButton(L.S("Копия и очистка","Back up and clean","备份并清理"),true,true);
                            if(check.ShowDialog()!=true)return;
                            var folder=await System.Threading.Tasks.Task.Run(()=>RemovalTraces.Clean(app,matches.ToArray()));
                            string receipt=L.S("Очищено ключей · ","Keys removed · ","已清理 · ")+matches.Count+"\r\n"+
                                String.Join("\r\n",matches.Select(m=>m.ShortPath))+"\r\nREG · "+folder;
                            bool clean=false;missed=0;
                            string after=await System.Threading.Tasks.Task.Run(()=>RemovalReview.InspectDetailed(name,null,RemovalTraces.Scan(app),
                                (v,m)=>{clean=v&&OrphanData.Candidates(app).Count==0;missed=m;}));
                            receipt+="\r\n\r\n"+after;
                            if(clean&&dialog.IsVisible)finish(e,receipt,missed);
                            else Journal.Add(RemovalReports+" · "+name,L.T("Готово"),receipt);
                            if(dialog.IsVisible)Sheet.Report(dialog,name,receipt);
                        }catch(Exception ex){if(dialog.IsVisible)Sheet.Report(dialog,name,ex.GetBaseException().Message);}
                        finally{dialog.Body.IsEnabled=true;}
                    });
                    V.Name(scan,"rescan-"+dialog.Body.Children.Count,name);V.At(row,scan,2);
                    rows[e]=V.Stack(row,V.Rule());dialog.Body.Children.Add(rows[e]);
                }
                bool reopen=false;
                if(allItems.Count>0){
                    var again=V.Btn(L.S("Вернуть проверенные","Show reviewed","显示已检查项"),()=>{
                        reviewed.Clear();Choices.Save(RemovalReview.HistoryFile,reviewed);reopen=true;dialog.Close();
                    });
                    V.Name(again,"reviewed-back",again.Content.ToString());
                    again.Margin=new Thickness(0,0,9,0);
                    dialog.Actions.Children.Add(again);
                    again.SetBinding(UIElement.IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=dialog.Body,
                        Mode=System.Windows.Data.BindingMode.OneWay});
                    again.Visibility=history.Count<allItems.Count?Visibility.Visible:Visibility.Collapsed;
                    status.IsVisibleChanged+=(s,e)=>{if(status.IsVisible)again.Visibility=Visibility.Visible;};
                }
                dialog.ActionButton(L.T("Закрыть"),true,true).IsDefault=true;dialog.ShowDialog();
                if(reopen)Dispatcher.BeginInvoke(new Action(PastRemovals));
            }catch(Exception e){Error(RemovalReports,e);}
        }
        Outcome Receipt(string done,string status,string details){
            removalSummary=String.IsNullOrEmpty(status)?done:done+"   ·   "+status;
            removalDetails=String.IsNullOrWhiteSpace(details)?null:removalSummary+"\r\n\r\n"+details;
            return new Outcome(removalDetails??removalSummary,removalSummary,removalDetails!=null);
        }
    }
}

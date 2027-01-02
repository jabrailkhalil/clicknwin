using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal sealed partial class FindIndex {
        // One pass over names per volume, even for a long removal history. Paths are materialized only for candidates.
        internal void FindRelated(Dictionary<string,string> names,Dictionary<string,SortedSet<string>> paths,CancellationToken cancel){
            var allowed=new HashSet<string>(new[]{".exe",".lnk",".dll",".ini",".json",".db",".log",".config",".sys",".url"},StringComparer.OrdinalIgnoreCase);
            lock(this)for(int i=1;i<used;i++){
                if((i&2047)==0)cancel.ThrowIfCancellationRequested();
                string leaf=items[i].Name;
                if(String.IsNullOrEmpty(leaf))continue;
                string product;
                if(!names.TryGetValue(leaf,out product)){
                    if(items[i].Folder)continue;
                    int dot=leaf.LastIndexOf('.');
                    if(dot<3||leaf.Length-dot>8||!allowed.Contains(leaf.Substring(dot))||!names.TryGetValue(leaf.Substring(0,dot),out product))continue;
                }
                var found=paths[product];if(found.Count>=100)continue;
                string full=Location(i);
                if(full.IndexOf(@"\$Recycle.Bin\",StringComparison.OrdinalIgnoreCase)>=0||full.IndexOf(@"\System Volume Information\",StringComparison.OrdinalIgnoreCase)>=0)continue;
                found.Add(full);
            }
        }
    }
    internal static class RemovalSearch {
        internal static string Inspect(string[] products,string[] drives,CancellationToken token,Action<string> progress){
            var names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var results=new Dictionary<string,SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(string display in products){
                string product=RemovalTraces.Product(display);
                if(product.Length<4||product.Length>120)continue;
                results[display]=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                names[product]=display;
                string slug=String.Concat(product.Where(Char.IsLetterOrDigit));
                if(slug.Length>=4)names[slug]=display;
                if(product=="ChatGPT (Beta)")names["ChatGPT"]=display;
            }
            var b=new StringBuilder();long seen=0,skipped=0;
            foreach(string drive in drives){
                token.ThrowIfCancellationRequested();progress(drive);
                try{
                    using(var index=FindIndex.Open(drive,null,token,false,true)){
                        index.FindRelated(names,results,token);
                        seen+=index.Count;skipped+=index.Skipped;
                    }
                }catch(OperationCanceledException){throw;}catch(Exception ex){b.AppendLine(drive+" · "+ex.GetBaseException().Message);}
            }
            b.AppendLine(L.S("Проверено объектов","Items checked","已检查")+" · "+seen.ToString("N0")+"   "+L.S("Пропущено","Skipped","已跳过")+" · "+skipped.ToString("N0"));
            b.AppendLine(L.S("По имени и расширению. До 100 путей на программу. Установленные копии, документы и общие файлы могут совпадать. Ничего не удалено.",
                "Name and extension matches, up to 100 paths per app. Installed copies, documents and shared files may match. No changes made.",
                "按名称和扩展名匹配，每个应用最多 100 条路径。可能包含已安装副本、文档和共享文件，未删除任何内容。"));
            foreach(var pair in results){
                b.AppendLine().AppendLine(pair.Key+"  ·  "+pair.Value.Count+(pair.Value.Count==100?"+":""));
                foreach(var path in pair.Value)b.AppendLine(path);
            }
            return b.ToString();
        }
    }
    internal partial class Shell {
        static void DeepButton(Sheet parent,StackPanel host,string[] products){
            var title=L.S("Искать на всех дисках","Search all drives","搜索所有磁盘");
            var deep=V.Btn(title,()=>{});deep.FontSize=13;
            V.Name(deep,"leftover-disks",title);
            deep.ToolTip=L.S("Локальные диски. Только просмотр найденных путей.","Local drives. Results are read-only.","搜索本地磁盘，仅查看结果。");
            CancellationTokenSource running=null;
            parent.Closed+=(s,e)=>{if(running!=null)running.Cancel();};
            deep.Click+=async(s,e)=>{
                if(running!=null){running.Cancel();return;}
                running=new CancellationTokenSource();var ct=running.Token;
                try{
                    string report=await Task.Run(()=>RemovalSearch.Inspect(products,DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)
                        .Select(d=>d.Name).ToArray(),ct,path=>deep.Dispatcher.BeginInvoke(new Action(()=>deep.Content=L.T("Остановить")+"  ·  "+path))));
                    if(parent.IsVisible&&!ct.IsCancellationRequested)Sheet.Report(parent,title,report,true);
                }catch(OperationCanceledException){}catch(Exception ex){if(parent.IsVisible)Sheet.Report(parent,title,ex.GetBaseException().Message);}
                finally{running.Dispose();running=null;deep.Content=title;}
            };
            host.Children.Add(deep);
        }
        static async Task<string> RemainingData(Window owner,InstalledApp app){
            var paths=await Task.Run(()=>OrphanData.Candidates(app));
            if(paths.Count==0){
                var known=OrphanData.IsXynapse(app.Name)?OrphanData.EditorProfiles().Where(Directory.Exists).ToArray():new string[0];
                if(known.Length!=0)return L.S("Профили сохранены","Profiles retained","已保留配置文件")+"\r\n"+String.Join("\r\n",known)+"\r\n";
                return L.S("Подтверждённых папок для очистки нет.","No verified folders to clean.","未找到可确认清理的文件夹。")+"\r\n";
            }
            var labels=paths.ToDictionary(p=>p,OrphanData.ProfileDetail);
            Func<IEnumerable<string>,string> kept=items=>String.Join("\r\n",items.Select(p=>L.S("Оставлено","Kept","已保留")+"   "+labels[p]));
            if(!owner.IsVisible)return kept(paths)+"\r\n";
            var sheet=new Sheet(owner,app.Name,OrphanData.IsXynapse(app.Name)?
                L.S("Выберите данные для корзины. В профилях есть кэш, настройки и сеансы. Их может использовать Portable или Light.",
                "Select data to recycle. Profiles contain caches, settings and sessions, and may be shared with Portable or Light.",
                "请选择要移至回收站的数据。配置文件含缓存、设置和会话，便携版或轻量版也可能使用它们。"):L.S("В этих папках могут быть проекты и настройки. Выберите только то, что хотите переместить в корзину.",
                "These folders may contain projects and settings. Select only the folders to move to the Recycle Bin.","文件夹中可能包含项目和设置。请只选择需要移到回收站的文件夹。"),true);
            var boxes=new Dictionary<string,CheckBox>();
            var all=Master("removal-all-folders",on=>{foreach(var b in boxes.Values)b.IsChecked=on;});
            sheet.Body.Children.Add(all);
            foreach(string p in paths){var c=Choice("",false);c.Content=V.Text(labels[p],13);c.ToolTip=p;sheet.Body.Children.Add(c);boxes.Add(p,c);}
            var skip=sheet.ActionButton(L.S("Оставить","Keep","保留"),false,false);skip.IsCancel=true;skip.IsDefault=true;
            var clean=sheet.ActionButton(L.S("В корзину","Recycle","移到回收站"),true,true);clean.IsEnabled=false;
            foreach(var c in boxes.Values)V.OnCheck(c,()=>{clean.IsEnabled=boxes.Values.Any(v=>Marked(v));SetMaster(all,boxes.Values);});
            if(sheet.ShowDialog()!=true)return kept(paths)+"\r\n";
            var selected=boxes.Where(k=>Marked(k.Value)).Select(k=>k.Key).ToArray();
            var hwnd=new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            var text=await Sta(()=>OrphanData.Clean(app,selected,hwnd));
            if(selected.Length<paths.Count)text+="\r\n"+kept(paths.Except(selected));
            Journal.Add(RemovalReports+" · "+app.Name,L.T("Готово"),text);
            return text+"\r\n\r\n";
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        bool ReviewNvidia(CacheSweep item){
            var package=item.Nvidia;
            var w=new Sheet(this,item.Name,
                L.S("cliknwin сверит каждый файл с подписанным установщиком. Если копии отличаются, они останутся на диске.",
                    "cliknwin will compare every file with the signed installer. Any mismatch stops this cleanup.",
                    "cliknwin 会逐个比对已签名安装程序中的文件。如有不同，将保留所有副本。"));
            var size=V.Text(Platform.Size(item.Size)+" · "+L.S("Только распакованные копии","Extracted copies only","仅解压副本"),15,"Ink",true);
            size.Margin=V.M(0,8);w.Body.Children.Add(size);
            var warning=V.Text(L.S("Для переустановки или отката через NVIDIA App может понадобиться интернет. Текущий драйвер и обновление приложения сохранятся.",
                "Reinstalling or rolling back through NVIDIA App may require internet access. The installed driver and the app update will stay in place.",
                "通过 NVIDIA App 重新安装或回滚时可能需要联网。已安装的驱动程序和应用更新将保留。"),13,"Muted");
            w.Body.Children.Add(warning);
            var saved=V.Text(L.S("На диске останется установщик","Installer kept on disk","将保留安装程序")+" · "+Platform.Size(package.Archive.Length),13,"Ink",true);
            saved.Margin=V.M(16,3);w.Body.Children.Add(saved);
            var path=V.Text(Path.GetFileName(package.Archive.Path),12,"Muted");path.ToolTip=package.Archive.Path;
            path.Margin=V.M(0,10);w.Body.Children.Add(path);
            w.Body.Children.Add(DriverLocation(w,package));
            var cancel=w.ActionButton(L.T("Отмена"),false,false);cancel.IsDefault=true;cancel.IsCancel=true;
            var apply=w.ActionButton(L.S("Удалить копии","Remove copies","删除副本"),true,true);
            V.Name(apply,"nvidia-remove",apply.Content.ToString());
            return w.ShowDialog()==true;
        }
        static Button DriverLocation(Window parent,NvidiaCleanup pack){
            var show=V.Btn(L.T("Показать в папке"),()=>{
                try{
                    Platform.EnsureNormal(pack.Archive.Path);
                    Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(pack.Archive.Path));
                }catch(Exception e){Sheet.Report(parent,"NVIDIA",e.Message);}
            });
            show.HorizontalAlignment=HorizontalAlignment.Left;show.ToolTip=pack.Archive.Path;
            V.Name(show,"nvidia-installer",L.T("Показать в папке"));return show;
        }
        static string PersonalAction(bool moveFiles,bool emptyBin,bool clearCaches){
            if(moveFiles){
                if(emptyBin)return L.S("Очистить и переместить","Empty bin and move files","清空并移入文件");
                if(clearCaches)return L.S("Очистить кэш и переместить","Clear caches and move files","清除缓存并移入文件");
                return L.S("В корзину","Move to bin","移至回收站");
            }
            if(emptyBin&&clearCaches)return L.S("Очистить корзину и кэш","Empty the bin and clear caches","清空回收站并清除缓存");
            if(emptyBin)return L.S("Очистить корзину","Empty bin","清空回收站");
            return L.T("Очистить");
        }
        bool ReviewPersonal(CacheSweep[] items,HashSet<TempFile> chosen){
            var downloads=items.FirstOrDefault(c=>c.Id=="downloads");
            var bin=items.FirstOrDefault(c=>c.Id=="recycle");
            var w=new Sheet(this,L.S("Подтвердите очистку","Review cleanup","确认清理"),
                downloads==null?null:L.S("Выберите загрузки для переноса в корзину. Папки и незавершённые загрузки останутся.",
                    "Select downloads to move to the Recycle Bin. Folders and partial downloads stay in place.",
                    "选择要移到回收站的下载文件。文件夹和未完成的下载将保留。"),downloads!=null);
            if(bin!=null){
                var tip=V.Text(L.S("Безвозвратно очистить корзину на всех дисках","Permanently empty the Recycle Bin on all drives","永久清空所有驱动器上的回收站")+
                    " · "+bin.BinCount+" · "+Platform.Size(bin.Size),14,"Alert",true);
                tip.Margin=V.M(0,8);w.Body.Children.Add(tip);
                if(downloads!=null)w.Body.Children.Add(V.Text(L.S("Сначала очистим корзину, затем переместим в неё загрузки.",
                    "The bin will be emptied first, so you can restore the downloads.","先清空回收站，再移入下载文件，便于恢复。"),13,"Muted"));
            }
            bool clearCaches=items.Any(x=>!x.Personal);
            if(clearCaches){
                var line=V.Text(L.S("Удалить выбранный кэш","Delete selected caches","删除选定的缓存")+" · "+Platform.Size(items.Where(x=>!x.Personal).Sum(x=>x.Size)),13);
                line.Margin=V.M(4,8);w.Body.Children.Add(line);
            }
            var cancel=w.ActionButton(L.T("Отмена"),false,false);cancel.IsDefault=true;cancel.IsCancel=true;
            var confirm=w.ActionButton(PersonalAction(downloads!=null,bin!=null,clearCaches),true,true);
            V.Name(confirm,"review-confirm",confirm.Content.ToString());
            if(downloads!=null){
                var cutoff=DateTime.UtcNow.AddDays(-30);
                var files=downloads.Files;
                var old=files.Where(f=>CacheSweep.OlderDownload(f,cutoff)).ToArray();
                // Selecting a category does not authorize moving any personal file.
                chosen.Clear();
                var heading=V.Text(downloads.DownloadRoot,13,"Muted");heading.Margin=V.M(10,6);w.Body.Children.Add(heading);
                var list=new StackPanel();
                var counter=V.Text("",13,"Ink",true);counter.VerticalAlignment=VerticalAlignment.Center;
                int offset=0;const int page=40;
                Action draw=null,update=null;
                var all=Master("downloads-all",on=>{if(on)chosen.UnionWith(files);else chosen.Clear();draw();});
                var reset=V.Btn(L.S("Старше 30 дней","Older than 30 days","超过 30 天"),()=>{chosen.Clear();chosen.UnionWith(old);draw();});
                reset.Margin=new Thickness(0,0,10,0);reset.IsEnabled=old.Length>0;
                var head=new WrapPanel{Margin=V.M(4,6)};
                head.Children.Add(all);head.Children.Add(reset);head.Children.Add(counter);
                w.Body.Children.Add(head);
                var pager=V.Grid(-1,40,40);
                var range=V.Text("",12,"Muted");range.VerticalAlignment=VerticalAlignment.Center;
                var prev=V.IconButton("\uE76B",L.T("Предыдущие файлы"),()=>{offset-=page;draw();});
                var next=V.IconButton("\uE76C",L.T("Следующие файлы"),()=>{offset+=page;draw();});
                V.At(pager,range);V.At(pager,prev,1);V.At(pager,next,2);
                if(files.Count>page)w.Body.Children.Add(pager);
                w.Body.Children.Add(list);
                update=()=>{
                    confirm.IsEnabled=chosen.Count!=0||bin!=null||clearCaches;
                    confirm.Content=PersonalAction(chosen.Count!=0||(!clearCaches&&bin==null),bin!=null,clearCaches)+(chosen.Count>0?" · "+chosen.Count:"");
                    V.Name(confirm,"review-confirm",confirm.Content.ToString());
                    all.IsChecked=chosen.Count==0?false:chosen.Count==files.Count?true:(bool?)null;
                    counter.Text=chosen.Count==0?L.S("Загрузки останутся на месте","Downloads will stay in place","保留所有下载文件"):L.S("В корзину ","Move to bin ","移至回收站 ")+chosen.Count+" / "+files.Count+" · "+Platform.Size(chosen.Sum(f=>f.Length));
                };
                draw=()=>{
                    list.Children.Clear();prev.IsEnabled=offset>0;next.IsEnabled=offset+page<files.Count;
                    range.Text=(offset+1)+"–"+Math.Min(files.Count,offset+page)+L.T(" из ")+files.Count;
                    foreach(var sample in files.Skip(offset).Take(page)){
                        var file=sample;
                        var caption=V.Grid(-1,0);var name=Path.GetFileName(file.Path);
                        V.At(caption,V.Text(name,13));
                        var right=V.Text(file.Modified.ToLocalTime().ToString("d",L.Tag.GetSpecificCulture())+" · "+Platform.Size(file.Length),12,"Muted");
                        right.Margin=new Thickness(10,0,4,0);V.At(caption,right,1);
                        var check=new CheckBox{Content=caption,IsChecked=chosen.Contains(file),HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=V.M(6,6),ToolTip=file.Path};
                        V.Name(check,"download-"+(offset+list.Children.Count),name);
                        V.OnCheck(check,()=>{if(Marked(check))chosen.Add(file);else chosen.Remove(file);update();});
                        list.Children.Add(check);
                    }
                    update();
                };
                draw();
            }
            return w.ShowDialog()==true;
        }
    }
}

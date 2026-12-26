using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed partial class SpaceView {
        bool disk;
        SpaceReport copies;
        static string OnDisk {get{return L.S("На диске","Size on disk","占用空间");}}
        static string Logical {get{return L.S("Размер","Size","大小");}}
        static string DupLabel {get{return L.S("Дубликаты","Duplicates","重复文件");}}
        static string DifferenceLabel {get{return L.S("Изменения размеров папок","Folder size changes","文件夹大小变化");}}
        static string DiskHint {get{return L.S("Место, выделенное NTFS. Жёсткие ссылки учитываются один раз, у первого найденного пути. Служебные данные тома не входят.",
            "NTFS allocation. Hard links count once at the first path found. Volume metadata is excluded.",
            "NTFS 分配空间。硬链接仅在首次遇到的路径计入一次。不包括卷元数据。");}}
        string DiskText {get{return disk?OnDisk:Logical;}}
        static System.Windows.Controls.ContextMenu Menu(Button target){
            return new System.Windows.Controls.ContextMenu{PlacementTarget=target,Placement=PlacementMode.Bottom,Style=(Style)Application.Current.FindResource("TrayPopup"),
                Language=target.Language,FlowDirection=target.FlowDirection,FontFamily=target.FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
        }
        static void Command(System.Windows.Controls.ContextMenu menu,string id,string label,Action handler,bool enable=true){
            var action=new MenuItem{Header=V.Text(label,14,"Ink"),Style=(Style)Application.Current.FindResource("TrayCommand"),IsEnabled=enable};
            V.Name(action,id,label);action.Click+=(s,e)=>{menu.IsOpen=false;handler();};menu.Items.Add(action);
        }
        void More(Button target){
            var menu=Menu(target);
            Command(menu,"space-refresh",L.S("Повторить анализ  ·  F5","Rescan  ·  F5","重新扫描  ·  F5"),RefreshScan);
            Command(menu,"space-copies",L.S("Найти дубликаты…","Find duplicates…","查找重复文件…"),FindCopies);
            Command(menu,"space-export",L.S("Экспорт папки в CSV…","Export folder to CSV…","将文件夹导出为 CSV…"),()=>Save(false));
            Command(menu,"space-save",L.S("Сохранить снимок анализа…","Save scan snapshot…","保存扫描快照…"),()=>Save(true));
            Command(menu,"space-load",L.S("Сравнить со снимком…","Compare with snapshot…","与快照比较…"),()=>Compare(false));
            if(previous!=null)Command(menu,"space-compare",L.S("Изменения с прошлого анализа","Changes since last scan","自上次扫描以来的变化"),()=>Compare(true));
            Command(menu,"space-clear",L.S("Закрыть результаты","Close results","关闭结果"),()=>{
                locations=true;previous=null;result=null;current=null;copies=null;disk=false;tab=0;
                ResetList();ResetFilters();Draw();
            });
            menu.IsOpen=true;
        }
        void FindCopies(){
            if(!Sheet.Confirm(owner,DupLabel,current.Location+"\n\n"+L.S(
                "Прочитаем доступные непустые файлы одинакового размера во вложенных папках и сравним SHA-256. Это может занять время. Ничего не удаляется.",
                "Read matching-size, nonempty files in this folder and its subfolders and compare SHA-256. This may take time. Nothing is deleted.",
                "读取此文件夹及子文件夹中大小相等的非空文件并比较 SHA-256。可能需要一些时间，不会删除任何内容。"),L.T("Поиск дубликатов")))return;
            Work(DupLabel,(ct,report)=>{
                var matches=SpaceReport.Copies(result,current,ct,report);
                return ()=>{copies=matches;tab=4;disk=false;};
            },true);
        }
        void Save(bool snapshot){
            var dialog=new SaveFileDialog{FileName="FreeSpace-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+(snapshot?".cnwspace":".csv"),
                Filter=snapshot?"FreeSpace|*.cnwspace":"CSV|*.csv",AddExtension=true,OverwritePrompt=true};
            if(dialog.ShowDialog(owner)!=true)return;
            string file=dialog.FileName;
            Work(snapshot?"FreeSpace":"CSV",(ct,report)=>{
                if(snapshot)SpaceSnapshot.Capture(result,ct).Save(file,ct);
                else SpaceReport.Export(result,current,file,ct);
                return ()=>Sheet.Report(owner,L.S("Сохранено","Saved","已保存"),file);
            });
        }
        void Compare(bool last){
            string file=null;
            if(!last){
                var dialog=new OpenFileDialog{Filter="FreeSpace|*.cnwspace",CheckFileExists=true};
                if(dialog.ShowDialog(owner)!=true)return;
                file=dialog.FileName;
            }
            Work(DifferenceLabel,(ct,report)=>{
                var source=last?previous:SpaceSnapshot.Load(file,result.Root.Name,ct);
                var text=source.Difference(result,ct);
                return ()=>Sheet.Report(owner,DifferenceLabel,text,true);
            });
        }
        async void Work(string title,Func<CancellationToken,Action<string>,Action> work,bool background=false,bool interactive=false){
            if(job!=null)return;
            var ticket=new CancellationTokenSource();job=ticket;
            request=current.Location;operation=title;Draw();
            IProgress<string> progress=new Progress<string>(path=>{if(job==ticket&&location!=null)location.Text=path;});
            Action done=null;
            try{
                done=await Task.Run(()=>work(ticket.Token,progress.Report));
                if(ticket.IsCancellationRequested)done=null;
            }catch(OperationCanceledException){}
            catch(Exception e){string error=e.GetBaseException().Message;done=()=>Sheet.Report(owner,title,error);}
            finally{job=null;ticket.Dispose();operation=null;}
            if(!owner.IsLoaded)return;
            if(done!=null){
                if(host.IsVisible||background)done();
                else if(!interactive)pending=done;
            }
            Draw();
        }
        Action pending;
        void Recycle(SpaceEntry file){
            string label=L.T("В корзину");
            if(file.Folder!=null||file.Group!=null||job!=null)return;
            if(!Sheet.Confirm(owner,label,file.Location+"\n"+Format(file.Bytes)+"\n\n"+
                L.S("Место освободится после очистки корзины.","Space is reclaimed when the Recycle Bin is emptied.","清空回收站后将释放空间。"),label))return;
            IntPtr hwnd=new WindowInteropHelper(owner).Handle;
            try{
                SpaceReport.Verify(file);
                if(file.Original!=null){
                    SpaceReport.Verify(file.Original);
                    // Re-check the other copy before offering a move.
                    Work(label,(ct,report)=>{
                        FileMaintenance.ValidatePair(new FileMaintenance.Pair{Keep=file.Note,Extra=file.Location,Hash=file.Digest},ct);
                        return ()=>MoveFile(file,hwnd);
                    },false,true);
                }else MoveFile(file,hwnd);
            }catch(Exception e){Sheet.Report(owner,label,e.GetBaseException().Message);}
        }
        void MoveFile(SpaceEntry file,IntPtr hwnd){
            try{
                SpaceReport.Verify(file);
                if(file.Original!=null)SpaceReport.Verify(file.Original);
                if(!RecycleFile.Move(hwnd,file.Location))
                    throw new IOException(L.S("Windows не подтвердила перенос в корзину. Обновите результаты.",
                        "Windows did not confirm recycling the file. Refresh the results.","Windows 未确认移入回收站。请刷新结果。"));
                RefreshScan();
            }catch(Exception e){Sheet.Report(owner,L.T("В корзину"),e.GetBaseException().Message);}
        }
    }
}

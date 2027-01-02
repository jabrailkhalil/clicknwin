using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        SpaceView spaceView;
        FindView fileSearch;
        FindWindow quickWindow;
        FindLink.Session searchHost;
        bool quickLauncher;
        void PrimeLauncher(){
            if(Resident!=this||Platform.Admin)return;
            try{quickLauncher=ClaimSearch(false,false);}catch(Exception ex){HostError(Brand.SearchName,ex);}
        }
        bool ClaimSearch(bool pin,bool notify){
            if(searchHost!=null)return true;
            var session=new FindLink.Session(Application.Current,pin,ShowSearch,notify);
            if(!session.First){session.Dispose();return false;}
            searchHost=session;
            CancelSearchTakeover();
            return true;
        }
        void ReleaseSearch(){
            CancelSearchTakeover();
            if(searchHost!=null&&startSearch==null&&!quickLauncher){searchHost.Dispose();searchHost=null;}
            if(fileSearch!=null){fileSearch.Stop();fileSearch=null;}
        }
        void EnsureFindView(){
            if(fileSearch==null)fileSearch=new FindView(null);
        }
        void OpenQuickSearch(){OpenSearch();}
        void OpenSearch(){ShowSearch(false);}
        void ShowSearch(bool pin){
            try{
                if(quickWindow!=null){
                    if(pin)quickWindow.PinSearch();else quickWindow.BringForward();
                    return;
                }
                // Outside resident mode the search process can outlive the main window.
                if(!searchResident&&startSearch==null&&!quickLauncher){
                    if(!FindLink.Session.Wake(pin))Platform.Open(FindLink.Target,pin?"--pin-search":"--find");
                    return;
                }
                if(!ClaimSearch(pin,true))return;
                try{
                    EnsureFindView();
                    fileSearch.KeepIndex(searchResident);
                    var win=OpenHostedSearch();
                    if(pin)win.PinSearch();else win.BringForward();
                }catch{if(quickWindow!=null)quickWindow.Close();ReleaseSearch();throw;}
            }catch(Exception e){Error(SpaceView.FindTitle,e);}
        }
        FindWindow OpenHostedSearch(bool activate=true){
            var win=new FindWindow(null,fileSearch){ShowActivated=activate};
            quickWindow=win;
            win.Closed+=(s,e)=>{
                quickWindow=null;
                if(!searchResident)ReleaseSearch();
            };
            win.Show();
            return win;
        }
        void EnableSpaceDrop(Button button){
            button.AllowDrop=true;
            button.ToolTip=L.S("Перетащите папку для анализа","Drop a folder to scan it","拖入文件夹以扫描");
            DragEventHandler accept=(s,e)=>{
                bool ready=!busy&&(spaceView==null||!spaceView.Running)&&SpaceView.Dropped(e)!=null&&
                    (e.AllowedEffects&DragDropEffects.Copy)!=0;
                e.Handled=true;e.Effects=ready?DragDropEffects.Copy:DragDropEffects.None;
                if(ready)button.SetResourceReference(Control.BackgroundProperty,"Selected");
            };
            button.DragEnter+=accept;button.DragOver+=accept;
            button.DragLeave+=(s,e)=>UpdateNav();
            button.Drop+=(s,e)=>{
                accept(s,e);UpdateNav();
                if(e.Effects==DragDropEffects.None)return;
                string path=SpaceView.Dropped(e);
                Dispatcher.BeginInvoke(new Action(()=>{
                    if(!IsLoaded||busy)return;
                    Go("space");
                    if(SpaceVisible&&spaceView!=null)spaceView.Start(path);
                }));
            };
        }
        Border spaceHost;
        bool SpaceVisible {get{return page=="space"&&String.IsNullOrWhiteSpace(search.Text);}}
    }

    internal sealed partial class SpaceView {
        readonly Window owner;
        ManualResetEventSlim gate;
        SpaceSnapshot previous;
        string operation;
        bool Paused {get{return gate!=null&&!gate.IsSet;}}
        Border host;
        CancellationTokenSource job;
        SpaceScan result;
        SpaceFolder current;
        string request,problem;
        bool locations=true;
        TextBlock counts,location;
        SpaceProgress recent;
        internal SpaceView(Window parent){owner=parent;}
        internal void Attach(Border target){
            if(host!=target){
                host=target;
                host.AllowDrop=true;host.Background=Brushes.Transparent;
                host.DragOver+=OnDrag;host.DragEnter+=OnDrag;host.Drop+=OnDrop;
                host.PreviewKeyDown+=OnKey;
            }
            Draw();
            if(pending!=null){var show=pending;pending=null;owner.Dispatcher.BeginInvoke(show);}
        }
        static string Format(long bytes){
            if(bytes<1024L*1024*1024*1024)return Platform.Size(bytes);
            return (bytes/(1024d*1024*1024*1024)).ToString("0.##")+" "+L.S("ТБ","TB","TB");
        }
        static string Totals(long files,long folders){
            return L.S("Файлов","Files","文件")+"  "+files.ToString("N0")+"    ·    "+L.S("Папок","Folders","文件夹")+"  "+folders.ToString("N0");
        }
        static TextBlock Short(string text,int size=13,string tone="Ink",bool bold=false){
            var label=V.Text(text,size,tone,bold);label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
            return label;
        }
        static Button Button(string id,string label,Action click,bool primary=false){
            var b=V.Btn(label,click,primary);V.Name(b,id,label);b.Padding=new Thickness(11,5,11,5);return b;
        }
        static Button Glyph(string id,string icon,string label,Action click){
            var b=V.IconButton(icon,label,click);V.Name(b,id,label);return b;
        }
        internal bool FindFiles(){
            if(locations||job!=null||result==null)return false;
            if(tab!=2)SelectTab(2);
            filter.Focus();filter.SelectAll();return true;
        }
        void OnKey(object sender,KeyEventArgs e){
            if(e.Handled||e.OriginalSource==address)return;
            if(Keyboard.Modifiers==ModifierKeys.Alt&&!locations&&job==null&&current!=null){
                var key=e.Key==Key.System?e.SystemKey:e.Key;
                if(key==Key.Left)History(false);else if(key==Key.Right)History(true);else if(key==Key.Up)Up();else return;
                e.Handled=true;return;
            }
            if(Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.OriginalSource is TextBox&&e.Key!=Key.Escape)return;
            if(e.Key==Key.Escape){
                if(job!=null)Cancel();
                else if(tab==2&&filter!=null&&(searchTerm.Length>0||minimum>0||older>0||extension!=null||emptyOnly)){
                    ResetFilters();Draw();filter.Focus();
                }else if(!locations){editing=false;locations=true;Draw();}else return;
                e.Handled=true;
            }else if(e.Key==Key.Back&&!locations&&job==null&&current!=null&&current.Parent!=null){
                Navigate(current.Parent);e.Handled=true;
            }
        }
        internal static string Dropped(DragEventArgs e){
            if(!e.Data.GetDataPresent(DataFormats.FileDrop))return null;
            var files=e.Data.GetData(DataFormats.FileDrop) as string[];
            return files!=null&&files.Length==1?files[0]:null;
        }
        void OnDrag(object sender,DragEventArgs e){
            e.Effects=job==null&&Dropped(e)!=null&&(e.AllowedEffects&DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        }
        void OnDrop(object sender,DragEventArgs e){
            OnDrag(sender,e);
            if(e.Effects==DragDropEffects.None)return;
            string path=Dropped(e);
            owner.Dispatcher.BeginInvoke(new Action(()=>{if(host.IsVisible&&job==null)Start(path);}));
        }
        void SelectFolder(){
            try{
                var path=Pick.Folder(L.S("Папка для анализа","Folder to scan","选择要分析的文件夹"),new WindowInteropHelper(owner).Handle);
                if(path!=null)Start(path);
            }catch(Exception e){problem=e.GetBaseException().Message;locations=true;Draw();}
        }
        internal bool Running {get{return job!=null;}}
        internal void Stop(){if(job!=null)job.Cancel();CancelFilter();}
        void Cancel(){Stop();if(counts!=null)counts.Text=L.S("Останавливаем…","Stopping…","正在停止…");}
        internal void RefreshScan(){
            if(job!=null)return;
            if(!locations&&result!=null)Start(result.Root.Name);else Draw();
        }
        void Progress(SpaceProgress p){
            recent=p;
            if(location!=null){location.Text=p.Location;location.ToolTip=p.Location;}
            if(counts!=null)counts.Text=Format(p.Bytes)+"    ·    "+Totals(p.Files,p.Folders);
        }
        internal async void Start(string path){
            if(job!=null)return;
            var ticket=new CancellationTokenSource();job=ticket;
            CancelFilter();gate=new ManualResetEventSlim(true);
            editing=false;request=path;operation=null;problem=null;recent=null;locations=false;Draw();
            var progress=new Progress<SpaceProgress>(p=>{if(job==ticket&&!ticket.IsCancellationRequested)Progress(p);});
            try{
                var old=result;
                bool refresh=old!=null&&old.Root.Name==path;
                string restore=refresh?current.Location:null;
                SpaceSnapshot baseline=null;
                SpaceFolder selected=null;
                var data=await Task.Run(()=>{
                    if(refresh)baseline=SpaceSnapshot.Capture(old,ticket.Token);
                    var next=SpaceScan.Run(path,ticket.Token,((IProgress<SpaceProgress>)progress).Report,gate);
                    if(refresh&&restore!=path){
                        selected=next.Root;
                        foreach(var name in restore.Substring(path.Length).TrimStart('\\').Split('\\')){
                            var child=selected.Children==null?null:selected.Children.FirstOrDefault(c=>c.Name==name);
                            if(child==null)break;
                            selected=child;
                        }
                    }
                    return next;
                });
                ticket.Token.ThrowIfCancellationRequested();
                back.Clear();forward.Clear();result=data;previous=baseline;current=selected??result.Root;
                if(!refresh||tab==4){tab=0;sort=0;ascending=false;ResetFilters();}
                disk=refresh&&disk&&result.AllocationKnown;copies=null;
                ResetList();
            }catch(OperationCanceledException){locations=result==null;}
            catch(Exception e){problem=e.GetBaseException().Message;locations=true;}
            finally{
                job=null;gate.Dispose();gate=null;ticket.Dispose();recent=null;
                if(owner.IsLoaded)Draw();
            }
        }
        static Border Usage(double share,Brush colour,int height){
            var bar=new Grid{Height=height,VerticalAlignment=VerticalAlignment.Center};
            double value=Math.Max(0,Math.Min(share,1));
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(value,GridUnitType.Star)});
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1-value,GridUnitType.Star)});
            if(value>0)V.At(bar,new Border{Background=colour,CornerRadius=new CornerRadius(height*.5)});
            var bg=new Border{Child=bar,CornerRadius=new CornerRadius(height*.5),VerticalAlignment=VerticalAlignment.Center};
            bg.SetResourceReference(Border.BackgroundProperty,"Line");return bg;
        }
        void Draw(){
            if(host==null)return;
            CancelFilter();filter=null;list=null;address=null;
            var area=V.Grid(-1);V.Rows(area,0,-1);
            var header=V.Grid(-1,0,0,0,0);header.Margin=V.M(0,12);
            var heading=Short(locations?L.S("Диски и папки","Drives and folders","磁盘和文件夹"):L.T("Анализ диска"),19,"Ink",true);
            heading.ToolTip=heading.Text;V.At(header,heading);
            if(job==null){
                if(!locations){
                    var options=Glyph("space-more","\uE712",L.S("Отчёты и действия","Reports and actions","报告与操作"),()=>{});
                    options.Click+=(s,e)=>More(options);options.Margin=new Thickness(0,0,6,0);V.At(header,options,2);
                    var drives=Button("space-drives",L.S("Диски","Drives","驱动器"),()=>{editing=false;locations=true;Draw();});drives.Margin=new Thickness(0,0,8,0);
                    V.At(header,drives,3);
                }
                V.At(header,Button("space-pick",L.T("Выбрать папку"),SelectFolder,locations),4);
            }else{
                if(gate!=null){
                    var pause=Button("space-pause",Paused?L.S("Продолжить","Resume","继续"):L.S("Пауза","Pause","暂停"),()=>{
                        if(Paused)gate.Set();else gate.Reset();
                        Draw();
                    });
                    pause.Margin=new Thickness(0,0,8,0);V.At(header,pause,2);
                }
                V.At(header,Button("space-stop",L.T("Остановить"),Cancel),3);
            }
            V.At(area,header);location=null;counts=null;
            if(job!=null){
                var panel=new StackPanel{Margin=new Thickness(20,19,20,20)};
                panel.Children.Add(V.Text(operation??(Paused?L.S("Приостановлено","Paused","已暂停"):L.S("Подсчёт размеров","Calculating sizes","正在计算大小")),19,"Ink",true));
                counts=Short(request,14);counts.ToolTip=request;counts.Margin=V.M(12,10);panel.Children.Add(counts);
                panel.Children.Add(V.Meter(5,!Paused));
                location=Short(request,12,"Muted");location.Margin=V.M(11,12);panel.Children.Add(location);
                panel.Children.Add(V.Text(L.S("Можно перейти в другой раздел. Анализ продолжится в фоне.","You can use another section while the scan runs.","扫描期间可继续使用其他功能。"),13,"Muted"));
                if(recent!=null)Progress(recent);
                var card=V.Box(panel);card.VerticalAlignment=VerticalAlignment.Top;V.At(area,V.Scroll(card),0,1);
            }else if(locations||result==null)V.At(area,Home(),0,1);
            else V.At(area,Results(),0,1);
            host.Child=area;
        }
        UIElement Home(){
            var panel=new StackPanel{Margin=new Thickness(0,0,4,0)};
            if(problem!=null){var warning=V.Text(problem,13,"Alert");warning.Margin=V.M(0,12);panel.Children.Add(warning);}
            if(result!=null){
                var previous=Button("space-last",L.S("Вернуться к результатам","Return to results","返回结果")+"  ·  "+Format(result.Bytes),()=>{locations=false;Draw();});
                previous.ToolTip=result.Root.Name;previous.HorizontalAlignment=HorizontalAlignment.Left;previous.Margin=V.M(0,14);panel.Children.Add(previous);
            }
            var drives=new StackPanel();
            panel.Children.Add(drives);LoadDrives(drives);
            var quick=new WrapPanel();
            var places=new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.MyDocuments,Environment.SpecialFolder.MyPictures,Environment.SpecialFolder.MyVideos};
            string[] names={L.S("Рабочий стол","Desktop","桌面"),L.S("Документы","Documents","文档"),L.S("Изображения","Pictures","图片"),L.S("Видео","Videos","视频")};
            for(int i=-1;i<places.Length;i++){
                string place=i<0?Platform.Known(CacheSweep.DownloadId):Environment.GetFolderPath(places[i],Environment.SpecialFolderOption.DoNotVerify);
                if(String.IsNullOrEmpty(place)||place.StartsWith(@"\\"))continue;
                var quickButton=Button("space-place-"+(i+1),i<0?L.T("Загрузки"):names[i],()=>Start(place));quickButton.ToolTip=place;
                quickButton.Margin=new Thickness(0,5,7,5);quick.Children.Add(quickButton);
            }
            panel.Children.Add(quick);
            var path=PathEdit("") as FrameworkElement;path.Margin=V.M(14,0);panel.Children.Add(path);
            return V.Scroll(panel);
        }
        sealed class Volume {
            internal string Path,Name;
            internal long Total,Free;
        }
        static List<Volume> Volumes(){
            var volumes=new List<Volume>();
            foreach(var d in DriveInfo.GetDrives()){
                try{
                    if((d.DriveType!=DriveType.Fixed&&d.DriveType!=DriveType.Removable)||!d.IsReady)continue;
                    string path=d.Name,name=d.VolumeLabel;
                    long total=d.TotalSize,free=d.TotalFreeSpace;
                    if(total<=0)continue;
                    volumes.Add(new Volume{Path=path,Name=name,Total=total,Free=free});
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return volumes;
        }
        async void LoadDrives(StackPanel panel){
            panel.Children.Add(V.Text(L.S("Проверяем диски…","Checking drives…","正在检查驱动器…"),13,"Muted"));
            try{
                var drives=await Task.Run(()=>Volumes());
                panel.Children.Clear();
                if(drives.Count==0)panel.Children.Add(V.Text(L.S("Нет готовых локальных дисков","No local drives ready","没有就绪的本地驱动器"),13,"Muted"));
                if(drives.Count>0){
                    long totalSpace=drives.Sum(d=>d.Total),available=drives.Sum(d=>d.Free);
                    var summary=V.Grid(-1,0);summary.Margin=V.M(0,12);
                    V.At(summary,V.Text(L.S("Нажмите на диск или перетащите папку для анализа.","Click a drive or drop a folder to scan it.","点击磁盘或拖入文件夹进行分析。"),13,"Muted"));
                    var bytes=Short(Format(available)+L.S(" свободно"," free"," 可用")+L.T(" из ")+Format(totalSpace),14,"Ink",true);
                    bytes.Margin=new Thickness(10,0,0,0);V.At(summary,bytes,1);
                    panel.Children.Add(summary);
                }
                foreach(var d in drives){
                    string path=d.Path,name=d.Name;
                    long total=d.Total,free=d.Free;
                    string label=(String.IsNullOrWhiteSpace(name)?L.S("Локальный диск","Local disk","本地磁盘"):name)+"  ("+path.TrimEnd('\\')+")";
                    var row=V.Grid(80,-1,40);row.Margin=new Thickness(6,12,5,12);
                    double ratio=Math.Max(0,Math.Min(1,1-(double)free/total));
                    const double circumference=52*Math.PI/6;
                    var ring=V.Grid(-1);ring.Width=ring.Height=58;
                    V.At(ring,new System.Windows.Shapes.Ellipse{Stroke=V.B("Line"),StrokeThickness=6});
                    var arc=new System.Windows.Shapes.Ellipse{Stroke=V.B(ratio>.9?"Alert":"Accent"),StrokeThickness=6,
                        StrokeDashArray=new DoubleCollection{ratio*circumference,circumference},
                        RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(-90)};
                    V.At(ring,arc);
                    var percent=Short(Math.Round(ratio*100)+"%",12,"Ink",true);percent.TextAlignment=TextAlignment.Center;
                    V.At(ring,percent);V.At(row,ring);
                    var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                    var line=V.Grid(-1,0);V.At(line,Short(label,16,"Ink",true));
                    V.At(line,V.Text(Format(free)+L.S(" свободно"," free"," 可用"),13,"Muted"),1);body.Children.Add(line);
                    var usage=Short(Format(total-free)+L.T(" из ")+Format(total),13,"Muted");usage.Margin=V.M(4,0);body.Children.Add(usage);
                    V.At(row,body,1);V.At(row,V.Icon("\uE9D9",15),2);
                    var button=V.Flat(row,()=>Start(path),label);
                    button.ToolTip=L.S("Анализировать ","Scan ","扫描 ")+path;V.Name(button,"space-drive-"+path[0],button.ToolTip.ToString());
                    var card=V.Box(button);card.Margin=V.M(0,10);panel.Children.Add(card);
                }
            }catch(Exception e){
                panel.Children.Clear();panel.Children.Add(V.Text(e.GetBaseException().Message,13,"Alert"));
            }
        }
        static string SizeHint {get{return L.S("Суммируются размеры файлов. Из-за сжатия, жёстких ссылок и недоступных папок итог может отличаться от занятого места на диске.",
            "Totals use logical file sizes. Compression, hard links and inaccessible folders can make them differ from disk usage.",
            "按文件逻辑大小统计。压缩、硬链接及无法访问的文件夹可能导致总数与实际占用空间不同。");}}
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Clicknwin {
    internal sealed partial class SpaceView {
        int tab,sort;
        bool ascending;
        readonly HashSet<SpaceFolder> expanded=new HashSet<SpaceFolder>();
        readonly Dictionary<SpaceFolder,SpaceEntry[]> levels=new Dictionary<SpaceFolder,SpaceEntry[]>();
        ListBox list;
        void ResetList(){expanded.Clear();levels.Clear();list=null;}
        void Navigate(SpaceFolder folder){
            if(folder==null)return;
            current=folder;if(tab==4)tab=0;
            copies=null;ResetList();Draw();
        }
        void Locate(SpaceEntry item){
            try{
                if(item.Folder==null&&!File.Exists(item.Location)||item.Folder!=null&&!Directory.Exists(item.Location))
                    throw new IOException(L.S("Объект недоступен. Обновите результаты клавишей F5.","Item unavailable. Press F5 to rescan.","无法访问此项。按 F5 重新扫描。"));
                Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(item.Location));
            }catch(Exception e){Sheet.Report(owner,L.T("Анализ диска"),e.GetBaseException().Message);}
        }
        void Choose(SpaceEntry item){
            if(item.Group!=null){ResetFilters();extension=item.Group;SelectTab(2);return;}
            if(item.Folder==null)Locate(item);
            else Navigate(item.Folder);
        }
        void CopyPath(string path){
            try{Clipboard.SetText(path);}catch(Exception e){Sheet.Report(owner,L.T("Анализ диска"),e.GetBaseException().Message);}
        }
        static string Explore {get{return L.S("Показать в Проводнике","Show in File Explorer","在文件资源管理器中显示");}}
        static string Copy {get{return L.S("Копировать путь","Copy path","复制路径");}}
        static string SkipLabel {get{return L.S("Пропущено","Skipped","已跳过");}}
        static string FilesLabel {get{return L.S("Файлы","Files","文件");}}
        static string FolderHint {get{return L.S("Открыть в анализаторе","Browse in disk usage","在磁盘分析中打开");}}
        static string Percent(long bytes,long total){
            if(bytes<=0||total<=0)return "0%";
            var n=100d*bytes/total;
            return n<.1?"<0.1%":n.ToString(n<10?"0.#":"0")+"%";
        }
        void ShowSkipped(){
            var lines=new List<string>();
            if(result.Reparse>0)lines.Add(L.S("Ссылки и точки повторной обработки","Links and reparse points","链接和重分析点")+"   ·   "+result.Reparse.ToString("N0"));
            if(result.Offline>0)lines.Add(L.S("Требуют загрузки","Require a download","需要下载")+"   ·   "+result.Offline.ToString("N0"));
            if(result.Denied>0)lines.Add(L.S("Отказано в доступе","Access denied","拒绝访问")+"   ·   "+result.Denied.ToString("N0"));
            if(result.Missing>0)lines.Add(L.S("Путь не найден при сканировании","Path not found during scan","扫描时未找到路径")+"   ·   "+result.Missing.ToString("N0"));
            long other=result.Inaccessible-result.Denied-result.Missing;
            if(other>0)lines.Add(L.S("Не удалось прочитать","Could not read","无法读取")+"   ·   "+other.ToString("N0"));
            lines.Add("");
            lines.Add(L.S("Примеры путей за весь анализ, до 60 записей","Sample paths from the whole scan, up to 60 entries","整个扫描中最多 60 个示例路径"));
            lines.AddRange(result.Omitted);
            Sheet.Report(owner,SkipLabel+" · "+result.Skipped.ToString("N0"),String.Join("\r\n",lines));
        }
        Grid Results(){
            var root=V.Grid(-1);V.Rows(root,0,0,-1);
            var view=current;
            var summary=V.Grid(42,-1,0,38);summary.Margin=new Thickness(10,11,10,11);
            var up=Glyph("space-up","\uE74A",L.S("На уровень выше","Up one level","上一级"),()=>Navigate(current.Parent));
            up.IsEnabled=view.Parent!=null;V.At(summary,up);
            string path=view.Location;
            string caption=path;
            if(path.Length>36){
                string tail=System.IO.Path.GetFileName(path);
                caption=path.Substring(0,3)+"…\\"+tail;
            }
            var label=Short(caption,15,"Ink",true);label.ToolTip=path;
            var totals=Short(Totals(view.Files,view.Folders),12,"Muted");totals.Margin=V.M(4,0);totals.ToolTip=totals.Text;
            var wrap=V.Stack(label,totals);wrap.Margin=new Thickness(4,0,8,0);
            V.At(summary,wrap,1);
            bool canChange=result.AllocationKnown&&tab!=4;
            var size=V.Text(Format(view.Measure(disk)),18,"Accent",true);size.HorizontalAlignment=HorizontalAlignment.Right;
            var kind=Short(DiskText+(canChange?"  ⌄":""),12,"Muted");kind.HorizontalAlignment=HorizontalAlignment.Right;
            var metric=V.Flat(V.Stack(size,kind),()=>{if(canChange){disk=!disk;levels.Clear();Draw();}},DiskText);
            metric.Margin=new Thickness(0,0,9,0);metric.Padding=new Thickness(5,0,5,0);
            metric.ToolTip=(disk?DiskHint:SizeHint)+(canChange?"\n"+(disk?Logical:OnDisk)+"   "+Format(view.Measure(!disk)):"");
            V.Name(metric,"space-metric",DiskText);V.At(summary,metric,2);
            V.At(summary,Glyph("space-copy","\uE8C8",Copy,()=>CopyPath(path)),3);
            V.At(root,V.Box(summary));
            var nav=V.Grid(-1,0);nav.Margin=V.M(11,10);
            var tabs=new WrapPanel();
            string[] labels={L.S("Дерево","Tree","树状图"),L.S("Карта","Map","空间图"),FilesLabel,L.S("Типы","Types","类型"),DupLabel};
            string[] tips={
                L.S("Раскройте папку стрелкой или нажмите на имя, чтобы перейти в неё.",
                    "Use the arrow to expand a folder or select its name to drill down.","点击箭头展开文件夹，或点击名称进入文件夹。"),
                L.S("Чем больше прямоугольник, тем больше места занимает объект.","Larger rectangles represent larger items.","矩形越大，项目占用的空间就越大。"),
                L.S("Крупнейшие файлы в этой папке и вложенных. Поиск по Ctrl+F.","Largest files in this folder and subfolders. Search with Ctrl+F.","此文件夹及子文件夹中最大的文件。Ctrl+F 搜索。"),
                L.S("Группировка по расширению","Group files by extension","按扩展名分组"),DupLabel};
            for(int i=0;i<(copies==null?4:5);i++){
                int k=i;
                var b=Button("space-tab-"+k,labels[k],()=>SelectTab(k),tab==k);
                b.Margin=new Thickness(0,0,5,2);b.ToolTip=tips[i];
                tabs.Children.Add(b);
            }
            if(tab==1&&view.Measure(disk)>0){
                string title=rings?L.S("Плитки","Tiles","矩形"):L.S("Кольца","Rings","圆环");
                var toggle=Button("space-map-style",title,()=>{rings=!rings;Draw();});
                toggle.ToolTip=rings?L.S("Показать прямоугольную карту","Show treemap","显示矩形树图"):
                    L.S("Внешние кольца показывают вложенные папки и файлы","Outer rings show nested folders and files","外环显示子文件夹及文件");
                toggle.Margin=new Thickness(5,0,0,2);tabs.Children.Add(toggle);
            }
            V.At(nav,tabs);
            if(result.Skipped>0){
                string text=SkipLabel+" · "+result.Skipped.ToString("N0");
                var skip=V.Flat(V.Text(text,12,"Alert",true),ShowSkipped,text);
                skip.Padding=new Thickness(7,4,7,4);skip.ToolTip=L.S("Почему пропущены объекты?","Why were items skipped?","为何跳过这些项目？");
                V.Name(skip,"space-skipped",text);V.At(nav,skip,1);
            }
            V.At(root,nav,0,1);
            if(tab>=2)V.At(root,ReportList(),0,2);
            else if(view.Children==null&&view.Leaves==null||tab==1&&view.Measure(disk)==0){
                string message=view.Skipped!=0?L.S("Нет доступных данных. Проверьте пропущенные пути.","No data available. Check the skipped paths.","没有可用数据，请检查跳过的路径。"):
                    tab==0?L.S("Папка пуста","This folder is empty","此文件夹为空"):L.S("Нет файлов с ненулевым размером","No files larger than zero bytes","没有大于零字节的文件");
                var info=V.Text(message,14,"Muted");info.HorizontalAlignment=HorizontalAlignment.Center;info.Margin=new Thickness(12);V.At(root,V.Box(info),0,2);
            }else if(tab==1)V.At(root,rings?BuildRings():BuildMap(),0,2);
            else V.At(root,BuildList(),0,2);
            return root;
        }
        SpaceEntry[] Level(SpaceFolder folder){
            SpaceEntry[] entries;
            if(levels.TryGetValue(folder,out entries))return entries;
            var names=StringComparer.CurrentCultureIgnoreCase;
            Func<SpaceEntry,long> number=e=>sort==2?(e.Folder==null?1:e.Folder.Files):e.Measure(disk);
            IEnumerable<SpaceEntry> seq=folder.Items();
            if(sort==1)entries=(ascending?seq.OrderBy(e=>e.Name,names):seq.OrderByDescending(e=>e.Name,names)).ToArray();
            else entries=(ascending?seq.OrderBy(number):seq.OrderByDescending(number)).ThenBy(e=>e.Name,names).ToArray();
            levels.Add(folder,entries);return entries;
        }
        internal sealed class Row {
            internal SpaceView View;
            internal SpaceEntry Entry;
            internal int Depth;
            public override string ToString(){return Entry.Group==null?Entry.Name:TypeName(Entry.Group);}
        }
        List<Row> Rows(){
            var rows=new List<Row>();
            if(tab==0){
                var stack=new Stack<Row>();
                foreach(var e in Level(current).Reverse())stack.Push(new Row{View=this,Entry=e});
                while(stack.Count>0){
                    var line=stack.Pop();rows.Add(line);
                    var folder=line.Entry.Folder;
                    if(folder==null||!expanded.Contains(folder))continue;
                    foreach(var e in Level(folder).Reverse())stack.Push(new Row{View=this,Entry=e,Depth=line.Depth+1});
                }
            }
            return rows;
        }
        void Toggle(SpaceEntry item){
            if(item.Folder==null)return;
            if(!expanded.Add(item.Folder))expanded.Remove(item.Folder);
            bool focus=list.IsKeyboardFocusWithin;
            var scroller=FindScroll(list);
            double offset=scroller==null?0:scroller.VerticalOffset;
            var rows=Rows();
            list.ItemsSource=rows;list.SelectedIndex=rows.FindIndex(r=>r.Entry==item);
            if(scroller!=null)scroller.ScrollToVerticalOffset(offset);
            if(focus){
                list.UpdateLayout();
                var node=list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem;
                if(node!=null)node.Focus();
            }
        }
        static ScrollViewer FindScroll(DependencyObject node){
            if(node is ScrollViewer)return (ScrollViewer)node;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
                var child=FindScroll(VisualTreeHelper.GetChild(node,i));
                if(child!=null)return child;
            }
            return null;
        }
        void ListKey(object sender,KeyEventArgs e){
            var selected=list.SelectedItem as Row;
            if(selected==null||e.OriginalSource is Button)return;
            var item=selected.Entry;
            if(e.Key==Key.Enter)Choose(item);
            else if(item.Group==null&&e.Key==Key.C&&Keyboard.Modifiers==ModifierKeys.Control)CopyPath(item.Location);
            else if(tab==0&&item.Folder!=null&&(e.Key==Key.Space||e.Key==Key.Right&&!expanded.Contains(item.Folder)||e.Key==Key.Left&&expanded.Contains(item.Folder)))Toggle(item);
            else if(e.Key==Key.Left&&selected.Depth>0){
                for(int i=list.SelectedIndex-1;i>=0;i--){
                    var parent=(Row)list.Items[i];
                    if(parent.Depth<selected.Depth){list.SelectedIndex=i;list.ScrollIntoView(parent);break;}
                }
            }else return;
            e.Handled=true;
        }
        Grid Columns(){
            var grid=V.Grid(-1,-.48,92,76,38);grid.ClipToBounds=true;
            grid.SizeChanged+=(s,e)=>{
                bool small=e.NewSize.Width<610||tab==2||tab==4;
                grid.ColumnDefinitions[3].Width=new GridLength(small?0:76);
                foreach(UIElement child in grid.Children)if(Grid.GetColumn(child)==3)child.Visibility=small?Visibility.Collapsed:Visibility.Visible;
            };
            return grid;
        }
        UIElement BuildList(){
            var table=V.Grid(-1);V.Rows(table,0,1,-1);
            var columns=Columns();columns.Margin=new Thickness(8,3,23,3);
            string[] labels={tab==3?L.S("Расширение","Extension","扩展名"):L.S("Имя","Name","名称"),L.S("Доля","Share","占比"),DiskText,FilesLabel};
            for(int i=0;i<4;i++){
                int key=i==0?1:i==3?2:0;
                var text=Short(labels[i]+((i==2||tab==0&&i!=1)&&(tab>=2?i==2:sort==key)?(tab>=2||!ascending?" ↓":" ↑"):""),12,"Muted",true);
                text.HorizontalAlignment=i>1?HorizontalAlignment.Right:HorizontalAlignment.Left;
                if(i==1||tab>=2){
                    if(i==1)text.ToolTip=tab>=2?L.S("Доля от текущей папки","Share of current folder","当前文件夹中的占比"):L.S("Доля от размера родительской папки","Share of parent folder","占父文件夹的比例");
                    if(tab==2&&i==3)text.Text="";
                    text.Margin=new Thickness(7,0,7,0);V.At(columns,text,i);
                }else{
                    var sortBtn=V.Flat(text,()=>{ascending=sort==key?!ascending:key==1;sort=key;levels.Clear();Draw();},labels[i]);
                    sortBtn.ClipToBounds=true;sortBtn.Padding=new Thickness(7,3,7,3);
                    sortBtn.ToolTip=L.S("Сортировка · ","Sort by ","排序 · ")+labels[i];
                    V.Name(sortBtn,"space-sort-"+key,sortBtn.ToolTip.ToString());V.At(columns,sortBtn,i);
                }
            }
            V.At(table,columns);V.At(table,V.Rule(),0,1);
            list=new ListBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
            V.Name(list,"space-list",tab==2?FilesLabel:L.T("Анализ диска"));
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Visible);
            ScrollViewer.SetCanContentScroll(list,true);
            VirtualizingPanel.SetIsVirtualizing(list,true);VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
            var style=new Style(typeof(ListBoxItem));
            // Constrain recycled containers to the actual viewport when a wide window is resized.
            var width=new System.Windows.Data.Binding("ActualWidth"){
                RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(ScrollContentPresenter),1)};
            style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty,width));
            style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty,(Style)Application.Current.FindResource("ControlFocus")));
            var template=new ControlTemplate(typeof(ListBoxItem));
            var border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            template.VisualTree=border;
            var selected=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};
            selected.Setters.Add(new Setter(Control.BackgroundProperty,V.B("Selected")));
            template.Triggers.Add(selected);
            style.Setters.Add(new Setter(Control.TemplateProperty,template));list.ItemContainerStyle=style;
            list.ItemTemplate=new DataTemplate(typeof(Row)){VisualTree=new FrameworkElementFactory(typeof(Line))};
            list.PreviewKeyDown+=ListKey;
            list.ItemsSource=Rows();
            V.At(table,list,0,2);
            return V.Box(table);
        }
        public sealed class Line:Decorator {
            public Line(){
                DataContextChanged+=(s,e)=>{
                    var row=e.NewValue as Row;
                    Child=row==null?null:row.View.Cell(row);
                };
            }
        }
        UIElement Cell(Row line){
            var e=line.Entry;var folder=e.Folder;
            var grid=Columns();grid.Margin=new Thickness(8,2,6,2);grid.Height=tab==2||tab==4?54:39;
            double indent=Math.Min(5,line.Depth)*14;
            var name=V.Grid(indent,tab>=2?0:29,-1);name.ClipToBounds=true;
            name.SizeChanged+=(s,args)=>{
                double available=Math.Max(0,args.NewSize.Width-105);
                name.ColumnDefinitions[0].Width=new GridLength(Math.Min(indent,available));
            };
            if(tab==0&&folder!=null&&(folder.Children!=null||folder.Leaves!=null)){
                bool open=expanded.Contains(folder);
                var expand=Glyph("space-toggle",open?"\uE70D":"\uE76C",open?L.S("Свернуть","Collapse","折叠"):L.S("Развернуть","Expand","展开"),()=>Toggle(e));
                expand.Width=28;((TextBlock)expand.Content).FontSize=12;
                V.At(name,expand,1);
            }
            var body=V.Grid(30,-1);
            var icon=V.Icon(folder==null?"\uE8A5":"\uE8B7",17,folder==null?"Muted":"Accent");V.At(body,icon);
            if(e.Group!=null){
                string title=TypeName(e.Group);
                var group=Button("space-type",title,()=>Choose(e));
                group.Content=Short(title,13,"Accent",true);
                group.ToolTip=FilesLabel+" · "+e.Count;
                group.HorizontalAlignment=HorizontalAlignment.Left;group.MaxWidth=145;group.ClipToBounds=true;
                V.At(name,group,2);
            }else{
            var label=Short(e.Name,13,"Ink",folder!=null);
            if(tab==2||tab==4){
                var detail=e.Parent.Location;
                string prefix=current.Location.TrimEnd('\\')+"\\";
                if(detail.StartsWith(prefix,StringComparison.Ordinal))detail=detail.Substring(prefix.Length);
                if(detail.Length>34)detail="…\\"+System.IO.Path.GetFileName(detail);
                if(e.Written>0)detail+="    ·    "+SpaceReport.Stamp(e.Written);
                V.At(body,V.Stack(label,Short(detail,11,"Muted")),1);
            }
            else V.At(body,label,1);
            var view=V.Flat(body,()=>Choose(e),e.Name);view.Focusable=false;
            view.ToolTip=e.Location+"\n"+(e.Note==null?"":L.S("Оригинал","Original","原件")+"  "+e.Note+"\n")+
                (e.Written>0?SpaceReport.Stamp(e.Written)+"\n":"")+(folder==null?Explore:FolderHint);
            V.Name(view,"space-item",e.Name);V.At(name,view,2);
            }
            V.At(grid,name);
            long total=(tab>=2?current:e.Parent).Measure(disk),value=e.Measure(disk);
            var share=V.Grid(-1,48);share.Margin=new Thickness(7,0,1,0);
            var bar=Usage(total==0?0:(double)value/total,V.B("Accent"),6);V.At(share,bar);
            var pct=Short(Percent(value,total),12,"Muted");pct.HorizontalAlignment=HorizontalAlignment.Right;V.At(share,pct,1);
            V.At(grid,share,1);
            bool partial=folder!=null&&folder.Skipped>0;
            var bytes=Short(folder!=null&&folder.Unreadable&&e.Bytes==0?"—":Format(value),13,partial?"Alert":"Ink",true);
            bytes.Margin=new Thickness(0,0,7,0);bytes.HorizontalAlignment=HorizontalAlignment.Right;
            bytes.ToolTip=partial?SkipLabel+" · "+folder.Skipped:Logical+"  "+e.Bytes.ToString("N0")+" "+L.T("Б")+
                (result.AllocationKnown?"\n"+OnDisk+"  "+e.Allocated.ToString("N0")+" "+L.T("Б"):"")+(e.Linked?"\n"+DiskHint:"");V.At(grid,bytes,2);
            if(folder!=null||e.Group!=null){
                var count=Short((e.Group!=null?e.Count:folder.Files).ToString("N0"),12,"Muted");count.HorizontalAlignment=HorizontalAlignment.Right;
                count.Margin=new Thickness(0,0,7,0);count.ClipToBounds=true;V.At(grid,count,3);
            }
            if(e.Group!=null){
                V.At(grid,Glyph("space-show-type","\uE76C",FilesLabel+"  "+TypeName(e.Group),()=>Choose(e)),4);
                return grid;
            }
            var reveal=Glyph("space-locate","\uE838",Explore,()=>Locate(e));reveal.Focusable=false;V.At(grid,reveal,4);
            var menu=new System.Windows.Controls.ContextMenu{Style=(Style)Application.Current.FindResource("TrayPopup")};
            Command(menu,"space-show",Explore,()=>Locate(e));
            Command(menu,"space-path",Copy,()=>CopyPath(e.Location));
            if(folder==null){
                if(e.Original!=null)Command(menu,"space-original",L.S("Показать оригинал","Show original","显示原件"),()=>Locate(e.Original));
                Command(menu,"space-parent",L.S("К папке в FreeSpace","Show folder in FreeSpace","在 FreeSpace 中显示文件夹"),()=>{tab=0;Navigate(e.Parent);});
                Command(menu,"space-recycle",L.T("В корзину")+"…",()=>Recycle(e));
            }
            grid.ContextMenu=menu;
            return grid;
        }
    }
}

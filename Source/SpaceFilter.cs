using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Clicknwin {
    internal sealed partial class SpaceView {
        TextBox filter;
        TextBlock found;
        string searchTerm="",extension;
        long minimum,older;
        bool emptyOnly;
        static string EmptyLabel {get{return L.S("Пустые папки","Empty folders","空文件夹");}}
        CancellationTokenSource filtering;
        void ResetFilters(){emptyOnly=false;extension=null;searchTerm="";minimum=older=0;}
        void CancelFilter(){if(filtering!=null){filtering.Cancel();filtering=null;}}
        static string TypeName(string suffix){
            return suffix==""?L.S("Без расширения","No extension","无扩展名"):suffix;
        }
        void SelectTab(int value){
            if(value==4)disk=false;
            tab=value;Draw();
        }
        void FilterOptions(Button button){
            var menu=Menu(button);
            Command(menu,"space-unfilter",L.S("Все файлы","All files","所有文件"),()=>{ResetFilters();Draw();});
            Command(menu,"space-empty",(emptyOnly?"✓  ":"")+EmptyLabel,()=>{ResetFilters();emptyOnly=true;Draw();});
            foreach(long size in new long[]{0,1024*1024,100*1024*1024,1024*1024*1024}){
                long n=size;
                Command(menu,"space-min-"+n,(n==minimum?"✓  ":"")+(n==0?L.S("Любой размер","Any size","任意大小"):"≥ "+Format(n)),()=>{emptyOnly=false;minimum=n;Draw();});
            }
            foreach(int days in new[]{0,30,180,365}){
                int n=days;
                Command(menu,"space-age-"+n,(n==older?"✓  ":"")+(n==0?L.S("Любая дата","Any date","任意日期"):
                    L.S("Старше "+n+" дн.","Older than "+n+" days","早于 "+n+" 天")),()=>{emptyOnly=false;older=n;Draw();});
            }
            menu.IsOpen=true;
        }
        UIElement Filters(){
            var body=V.Grid(-1,0,0);body.Margin=V.M(0,8);
            string hint=emptyOnly?L.S("Имя папки или часть пути","Folder name or path","文件夹名称或路径"):L.S("Имя файла или часть пути","File name or part of path","文件名或部分路径");
            filter=new TextBox{Text=searchTerm,Padding=new Thickness(10,6,9,6),ToolTip=hint,MaxLength=512};
            V.Name(filter,"space-filter",hint);V.At(body,filter);
            var prompt=Short(hint,13,"Muted");prompt.Margin=new Thickness(11,0,6,0);prompt.IsHitTestVisible=false;
            prompt.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Collapsed;V.At(body,prompt);
            filter.TextChanged+=(s,e)=>{
                if(filter!=s)return;
                searchTerm=filter.Text;prompt.Visibility=searchTerm.Length==0?Visibility.Visible:Visibility.Collapsed;
                Query(true);
            };
            var active=emptyOnly?EmptyLabel:(minimum>0?"≥ "+Format(minimum)+"  ":"")+(older>0?older+L.S(" дн.","d","天")+"  ":"")+(extension==null?"":TypeName(extension));
            Button button=null;
            string title=active.Length==0?L.S("Фильтры","Filters","筛选"):active.Trim();
            button=Button("space-filters",title,()=>FilterOptions(button),active.Length>0);
            button.Content=Short(title,13,active.Length>0?"OnAccent":"Ink");
            button.ToolTip=title;button.MaxWidth=159;button.Margin=new Thickness(7,0,1,0);V.At(body,button,1);
            V.At(body,Glyph("space-reset","\uE711",L.S("Сбросить фильтры","Clear filters","清除筛选"),()=>{ResetFilters();Draw();}),2);
            return body;
        }
        async void Query(bool wait){
            CancelFilter();
            var ticket=new CancellationTokenSource();filtering=ticket;
            var token=ticket.Token;
            var folder=current;var scan=result;bool physical=disk,types=tab==3,empty=emptyOnly;
            var query=searchTerm;var suffix=extension;long min=minimum;
            long time=older==0?0:DateTime.UtcNow.AddDays(-older).ToFileTimeUtc();
            found.Text=L.S("Поиск…","Searching…","搜索中…");list.ItemsSource=null;
            try{
                if(wait)await Task.Delay(180,token);
                var report=await Task.Run(()=>types?SpaceReport.Types(scan,folder,physical,token):
                    empty?SpaceReport.EmptyFolders(scan,folder,query,token):SpaceReport.Files(scan,folder,physical,query,suffix,min,time,token));
                if(filtering!=ticket)return;
                BindReport(report);
            }catch(OperationCanceledException){}
            catch(Exception e){if(filtering==ticket)found.Text=e.GetBaseException().Message;}
            finally{if(filtering==ticket)filtering=null;ticket.Dispose();}
        }
        void BindReport(SpaceReport report){
            var rows=new System.Collections.Generic.List<Row>(report.Items.Count);
            foreach(var entry in report.Items)rows.Add(new Row{View=this,Entry=entry});
            list.ItemsSource=rows;
            var label=tab==4?DupLabel:tab==3?L.S("Типы","Types","类型"):emptyOnly?EmptyLabel:FilesLabel;
            found.Text=label+"  "+report.Matches.ToString("N0")+"    ·    "+Format(report.Bytes);
            if(report.Matches>report.Items.Count)found.Text+=emptyOnly?L.S("    ·    Показаны первые 1 000","    ·    First 1,000 shown","    ·    显示前 1,000 项"):L.S("   ·   Показаны 1 000 крупнейших","   ·   Showing largest 1,000","   ·   显示最大的 1,000 个");
            if(report.Errors>0)found.Text+="    ·    "+SkipLabel+"  "+report.Errors;
            if(tab==3)found.Text+=L.S("    ·    Нажмите на тип, чтобы увидеть файлы","    ·    Select a type to see its files","    ·    点击类型查看文件");
            if(tab==4)found.Text+=L.S("    ·    Оригиналы исключены из списка","    ·    One original per group excluded","    ·    每组不列出一份原件");
            found.ToolTip=found.Text;
        }
        UIElement ReportList(){
            var box=V.Grid(-1);V.Rows(box,0,-1,0);
            if(tab==2)V.At(box,Filters());
            V.At(box,BuildList(),0,1);
            found=Short("",12,"Muted");found.Margin=V.M(7,0);V.At(box,found,0,2);
            if(tab==4)BindReport(copies);else Query(false);
            return box;
        }
    }
}

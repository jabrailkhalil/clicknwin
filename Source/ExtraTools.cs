using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Clicknwin {
    internal partial class Shell {
        // Execution state belongs to the calling thread. Both changes run on the window dispatcher.
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        const uint Continuous=0x80000000, SystemRequired=1, DisplayRequired=2;
        DispatcherTimer awakeTimer;
        Stopwatch awakeWatch;
        int awakeMinutes;
        bool awakeDisplay;
        string AwakeStatus(){
            if(awakeTimer==null)return Item("awake").Detail;
            return (awakeMinutes==0?L.S("До выхода из Click'n'Win","Until Click'n'Win exits","直到退出 Click'n'Win"):
                L.S("Осталось минут: ","Minutes left: ","剩余分钟数：")+Math.Max(1,awakeMinutes-(int)awakeWatch.Elapsed.TotalMinutes))+
                (awakeDisplay?L.S(" · Экран включён"," · Display stays on"," · 屏幕常亮"):"");
        }
        void StartAwake(int minutes,bool display){
            Dispatcher.VerifyAccess();
            if(awakeTimer!=null || minutes<0)throw new InvalidOperationException();
            if(SetThreadExecutionState(Continuous|SystemRequired|(display?DisplayRequired:0))==0)
                throw new IOException(L.S("Windows отклонила запрос.","Windows declined the request.","Windows 拒绝了请求。"));
            awakeMinutes=minutes;awakeDisplay=display;awakeWatch=Stopwatch.StartNew();
            awakeTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            int lastMinute=0;
            awakeTimer.Tick+=(s,e)=>{
                if(awakeTimer==null||awakeMinutes==0)return;
                int elapsed=(int)awakeWatch.Elapsed.TotalMinutes;
                if(elapsed<awakeMinutes){
                    if(lastMinute!=elapsed && !busy && page=="tools" && IsActive)ScheduleRender();
                    lastMinute=elapsed;return;
                }
                if(!StopAwake()){awakeTimer.Interval=TimeSpan.FromSeconds(15);return;}
                SetStatus(L.S("Таймер завершён. Обычный режим сна восстановлен.","Timer finished. Normal sleep settings restored.","计时结束，已恢复正常睡眠设置。"));
                if(!busy)ScheduleRender();
            };
            if(minutes!=0)awakeTimer.Start();
        }
        bool StopAwake(){
            Dispatcher.VerifyAccess();
            if(awakeTimer==null)return true;
            if(SetThreadExecutionState(Continuous)==0){
                SetStatus(L.S("Не удалось снять запрет сна. Закройте Click'n'Win.","Could not release the sleep request. Close Click'n'Win.","无法解除睡眠限制，请退出 Click'n'Win。"),"Alert");
                return false;
            }
            awakeTimer.Stop();awakeTimer=null;awakeWatch=null;
            return true;
        }
        void AwakeDialog(){
            var f=Item("awake");
            if(awakeTimer!=null){
                if(Sheet.Confirm(this,f.Title,AwakeStatus(),L.S("Остановить","Stop","停止")) && StopAwake())Render(true);
                return;
            }
            var w=new Sheet(this,f.Title,L.S("Запрет действует только пока открыт Click'n'Win. Компьютер по-прежнему можно перевести в сон вручную.",
                "Keep Click'n'Win open. You can still put the computer to sleep manually.","请保持 Click'n'Win 运行。你仍可手动让电脑进入睡眠状态。"));
            var group=new StackPanel();
            var minutes=new[]{15,30,60,120,0};
            int selected=30;
            foreach(int n in minutes){
                string title=n==0?L.S("До выхода из Click'n'Win","Until Click'n'Win exits","直到退出 Click'n'Win"):n+L.S(" мин"," min"," 分钟");
                var choice=new RadioButton{Content=V.Text(title),IsChecked=n==selected,Margin=V.M(3,6)};
                V.Name(choice,"awake-"+n,title);
                choice.Checked+=(s,e)=>selected=n;group.Children.Add(choice);
            }
            w.Body.Children.Add(group);
            string label=L.S("Оставить экран включённым","Keep the display on","保持屏幕常亮");
            var display=new CheckBox{Content=V.Text(label),Margin=V.M(12,0)};
            V.Name(display,"awake-display",label);
            w.Body.Children.Add(display);
            w.ActionButton(L.S("Отмена","Cancel","取消"),false,false).IsCancel=true;
            w.ActionButton(L.S("Включить","Start","开启"),true,true);
            if(w.ShowDialog()!=true)return;
            try{StartAwake(selected,display.IsChecked==true);Render(true);SetStatus(AwakeStatus());}
            catch(Exception e){Error(f.Title,e);}
        }

        RenamePlan previousRename;
        void ApplyRename(RenamePlan plan,bool undo){
            try{
                plan.Execute();
                previousRename=undo?null:plan.Reverse();
                string msg=(undo?L.S("Восстановлено имён: ","Names restored: ","已恢复的名称数："):
                    L.S("Переименовано файлов: ","Files renamed: ","已重命名的文件数："))+plan.Count;
                SetStatus(msg);Record(Item("batch-rename").Title,L.T("Готово"),msg);
            }catch(Exception e){Error(Item("batch-rename").Title,e);}
        }
        void RenameDialog(){
            var w=new Sheet(this,Item("batch-rename").Title,L.S(
                "Замените текст в именах выбранных файлов. Регистр важен. Расширения не изменятся. Последнюю операцию можно отменить до выхода из Click'n'Win.",
                "Replace text in file names. Matching is case-sensitive. Extensions stay unchanged. You can undo the last batch until you exit Click'n'Win.",
                "替换文件名中的文字，区分大小写，保留扩展名。退出 Click'n'Win 前可撤销上次重命名。"),true);
            string[] paths=new string[0];
            RenamePlan plan=null;
            var select=V.Btn(L.S("Выбрать файлы","Choose files","选择文件"),()=>{});
            var count=V.Text("",13,"Muted");count.Margin=new Thickness(12,0,0,0);
            var toolbar=V.Grid(0,-1,0);V.At(toolbar,select);V.At(toolbar,count,1);
            if(previousRename!=null){
                var undo=V.Btn(L.S("Отменить последнее","Undo last batch","撤销上次操作"),()=>{
                    if(!Sheet.Confirm(w,L.S("Вернуть прежние имена?","Restore original names?","恢复原文件名？"),previousRename.Preview(),L.S("Вернуть","Restore","恢复")))return;
                    w.Close();ApplyRename(previousRename,true);
                });
                V.At(toolbar,undo,2);
            }
            w.Body.Children.Add(toolbar);
            var labels=new[]{L.S("Найти","Find","查找"),L.S("Заменить на","Replace with","替换为")};
            var inputs=new[]{new TextBox(),new TextBox()};
            var fields=V.Grid(-1,12,-1);fields.Margin=V.M(14,12);
            for(int i=0;i<2;i++){
                var input=inputs[i];input.Margin=V.M(5,3);input.MaxLength=255;
                input.MinHeight=36;input.Padding=new Thickness(9,5,9,5);
                V.Name(input,i==0?"rename-find":"rename-replace",labels[i]);
                V.At(fields,V.Stack(V.Text(labels[i],13,"Muted"),input),2*i);
            }
            w.Body.Children.Add(fields);
            var state=V.Text("",13);w.Body.Children.Add(state);
            var preview=new TextBox{Visibility=Visibility.Collapsed,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=165,Margin=V.M(7,0),Padding=new Thickness(10)};
            V.Name(select,"rename-select",select.Content.ToString());
            V.Name(preview,"rename-preview",L.S("Предпросмотр","Preview","预览"));
            w.Body.Children.Add(preview);
            w.ActionButton(L.S("Отмена","Cancel","取消"),false,false).IsCancel=true;
            var apply=w.ActionButton(L.S("Переименовать","Rename","重命名"),true,true);
            V.Name(apply,"rename-apply",apply.Content.ToString());
            Action refresh=()=>{
                apply.IsEnabled=false;plan=null;preview.Clear();
                preview.Visibility=paths.Length>0?Visibility.Visible:Visibility.Collapsed;
                state.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
                if(paths.Length==0){state.Text=L.S("Выберите файлы или перетащите их сюда.","Choose files or drop them here.","选择文件或将文件拖到此处。");return;}
                count.Text=L.S("Выбрано: ","Selected: ","已选择：")+paths.Length;
                if(inputs[0].Text.Length==0){preview.Text=String.Join(Environment.NewLine,paths.Select(Path.GetFileName));state.Text=L.S("Введите текст для поиска.","Enter the text to find.","请输入要查找的文字。");return;}
                try{
                    plan=RenamePlan.Create(paths,inputs[0].Text,inputs[1].Text);
                    state.Text=L.S("Будут изменены: ","Files to rename: ","将重命名的文件数：")+plan.Count;
                    preview.Text=plan.Preview();apply.IsEnabled=plan.Count>0;
                }catch(Exception e){state.Text=e.Message;state.SetResourceReference(TextBlock.ForegroundProperty,"Alert");}
            };
            w.AllowDrop=true;
            w.PreviewDragOver+=(s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Effects=DragDropEffects.Copy;e.Handled=true;
            };
            w.PreviewDrop+=(s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Handled=true;
                var drop=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(drop==null||drop.Length==0)return;
                if(drop.Any(path=>!File.Exists(path))){
                    Sheet.Report(w,Item("batch-rename").Title,L.S("Выберите только файлы, без папок.","Choose files only, without folders.","请选择文件，不要选择文件夹。"));
                    return;
                }
                paths=drop;refresh();inputs[0].Focus();
            };
            select.Click+=(s,e)=>{
                var dlg=new OpenFileDialog{Multiselect=true,CheckFileExists=true,DereferenceLinks=false,Title=select.Content.ToString()};
                if(dlg.ShowDialog(w)!=true)return;
                paths=dlg.FileNames;refresh();inputs[0].Focus();
            };
            foreach(var input in inputs)input.TextChanged+=(s,e)=>refresh();
            refresh();
            if(w.ShowDialog()==true && plan!=null)ApplyRename(plan,false);
        }
    }

    internal sealed class RenamePlan {
        sealed class Entry {
            internal string Source,Target;
            internal long Bytes,Stamp,Created;
            internal Entry Inverse(){return new Entry{Source=Target,Target=Source,Bytes=Bytes,Stamp=Stamp,Created=Created};}
            internal void Check(){
                var info=new FileInfo(Source);
                if(!info.Exists||info.Length!=Bytes||info.CreationTimeUtc.Ticks!=Created||info.LastWriteTimeUtc.Ticks!=Stamp||(info.Attributes&FileAttributes.ReparsePoint)!=0)
                    throw new IOException(L.S("Файл изменился или недоступен: ","File changed or unavailable: ","文件已更改或不可用：")+Source);
                if(File.Exists(Target)||Directory.Exists(Target))
                    throw new IOException(L.S("Имя уже занято: ","Name already in use: ","名称已被占用：")+Target);
            }
        }
        readonly List<Entry> entries=new List<Entry>();
        internal int Count {get{return entries.Count;}}
        static readonly Regex Reserved=new Regex(@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³]) *(\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static RenamePlan Create(string[] files,string find,string replace){
            if(String.IsNullOrEmpty(find))throw new ArgumentException("find");
            var plan=new RenamePlan();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in files){
                var f=new FileInfo(path);
                string stem=Path.GetFileNameWithoutExtension(f.Name);
                string changed=stem.Replace(find,replace);
                if(stem==changed)continue;
                string leaf=changed+f.Extension;
                if(String.IsNullOrWhiteSpace(changed)||leaf.Length>255||leaf.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                    leaf.EndsWith(" ",StringComparison.Ordinal)||leaf.EndsWith(".",StringComparison.Ordinal)||Reserved.IsMatch(leaf))
                    throw new IOException(L.S("Недопустимое имя: ","Invalid name: ","名称无效：")+leaf);
                string dest=Path.Combine(f.DirectoryName,leaf);
                if(!names.Add(dest))throw new IOException(L.S("Повтор имени: ","Duplicate name: ","名称重复：")+leaf);
                var entry=new Entry{Source=f.FullName,Target=dest,Bytes=f.Length,Stamp=f.LastWriteTimeUtc.Ticks,Created=f.CreationTimeUtc.Ticks};
                entry.Check();plan.entries.Add(entry);
            }
            return plan;
        }
        internal RenamePlan Reverse(){
            var plan=new RenamePlan();plan.entries.AddRange(entries.Select(e=>e.Inverse()));return plan;
        }
        internal string Preview(){
            return String.Join(Environment.NewLine,entries.Select(e=>Path.GetFileName(e.Source)+"   →   "+Path.GetFileName(e.Target)));
        }
        internal void Execute(){
            foreach(var entry in entries)entry.Check();
            var done=new Stack<Entry>();
            try{
                foreach(var e in entries){e.Check();File.Move(e.Source,e.Target);done.Push(e);}
            }catch(Exception error){
                var failed=new List<string>();
                foreach(var e in done){
                    try{e.Inverse().Check();File.Move(e.Target,e.Source);}
                    catch{failed.Add(e.Target);}
                }
                if(failed.Count>0)throw new IOException(error.Message+Environment.NewLine+L.S("Не удалось вернуть имена: ","Could not restore: ","无法恢复：")+String.Join(Environment.NewLine,failed),error);
                throw;
            }
        }
    }
}

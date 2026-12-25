using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualBasic.FileIO;

namespace Clicknwin {
    internal static class FileMaintenance {
        internal sealed class Pair {
            internal string Keep,Extra,Hash;
            internal long Bytes;
        }
        internal static void Local(string file){
            string path=Path.GetFullPath(file);Platform.EnsureNormal(path);
            if(path.StartsWith(@"\\") || path.Length<4 || new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)
                throw new IOException("Выберите локальный файл или папку внутри диска.");
            foreach(var root in new[]{Platform.Win,Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}){
                if(String.IsNullOrEmpty(root))continue;
                if(String.Equals(path.TrimEnd('\\'),root,StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(root,Platform.Win,StringComparison.OrdinalIgnoreCase) && path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Выберите отдельную рабочую папку или файл вне Windows.");
            }
        }
        static string Hash(string file,CancellationToken cancel){
            using(var src=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var alg=SHA256.Create()){
                var buffer=new byte[128*1024];int n;
                while((n=src.Read(buffer,0,buffer.Length))>0){cancel.ThrowIfCancellationRequested();alg.TransformBlock(buffer,0,n,null,0);}
                alg.TransformFinalBlock(buffer,0,0);return BitConverter.ToString(alg.Hash);
            }
        }
        internal static List<Pair> Find(string dir,CancellationToken cancel){
            Local(dir);
            var results=new List<Pair>();
            var files=new DirectoryInfo(dir).EnumerateFiles().Where(f=>(f.Attributes & (FileAttributes.Hidden|FileAttributes.System|FileAttributes.Offline|FileAttributes.ReparsePoint))==0 && f.Length>0);
            foreach(var group in files.GroupBy(f=>f.Length).Where(g=>g.Count()>1)){
                var seen=new Dictionary<string,string>();
                foreach(var f in group.OrderBy(f=>f.Name,StringComparer.OrdinalIgnoreCase)){
                    cancel.ThrowIfCancellationRequested();
                    string digest=Hash(f.FullName,cancel),keep;
                    if(!seen.TryGetValue(digest,out keep))seen.Add(digest,f.FullName);
                    else results.Add(new Pair{Keep=keep,Extra=f.FullName,Hash=digest,Bytes=f.Length});
                }
            }
            return results;
        }
        internal static void Check(Pair pair){ValidatePair(pair,CancellationToken.None);}
        internal static void ValidatePair(Pair pair,CancellationToken ct){
            Local(pair.Keep);Local(pair.Extra);
            if(String.Equals(pair.Keep,pair.Extra,StringComparison.OrdinalIgnoreCase) ||
                Hash(pair.Keep,ct)!=pair.Hash || Hash(pair.Extra,ct)!=pair.Hash)
                throw new IOException("Содержимое изменилось после проверки. Выполните поиск ещё раз.");
        }
        internal static void Recycle(string file){
            Local(file);
            if((File.GetAttributes(file)&(FileAttributes.System|FileAttributes.Hidden|FileAttributes.Directory))!=0)throw new IOException("Выберите обычный файл.");
            FileSystem.DeleteFile(file,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
            if(File.Exists(file))throw new IOException("Файл остался в папке.");
        }
        [DllImport("wofutil.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int WofIsExternalFile(string path,[MarshalAs(UnmanagedType.Bool)]out bool backed,out uint provider,IntPtr info,IntPtr length);
        internal static bool Compressed(string path){
            bool backed;uint provider;
            int hr=WofIsExternalFile(path,out backed,out provider,IntPtr.Zero,IntPtr.Zero);
            if(hr<0)Marshal.ThrowExceptionForHR(hr);
            return backed && provider==2;
        }
        internal static string Compact(string path,int action,CancellationToken ct){
            Local(path);
            bool dir=Directory.Exists(path);
            if(!dir && !File.Exists(path))throw new FileNotFoundException(path);
            if(path.Contains("*") || path.Contains("?"))throw new IOException("Нельзя использовать подстановочные знаки.");
            string[] modes={"/c /f /exe:XPRESS4K","/c /f /exe:XPRESS8K","/c /f /exe:LZX","/u /exe",""};
            if(action<0 || action>=modes.Length)throw new ArgumentException();
            var files=dir?new DirectoryInfo(path).EnumerateFiles().Where(f=>(f.Attributes&(FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.Offline))==0).Select(f=>f.FullName).ToArray():new[]{path};
            if(files.Length==0)throw new IOException("В папке нет обычных файлов.");
            var log=new List<string>();
            foreach(string file in files){
                ct.ThrowIfCancellationRequested();Local(file);
                string report=Platform.Command("compact.exe",modes[action]+" "+Platform.Quote(file)).Checked();
                bool applied=Compressed(file);
                if(action==3 && applied)throw new IOException("Windows не подтвердила распаковку "+file+".");
                log.Add(file+"  ·  "+(applied?"сжат":action<3?"Windows оставила файл без сжатия":"без сжатия")+(action==4?"\r\n"+report:""));
            }
            return String.Join("\r\n",log);
        }
    }
    internal partial class Shell {
        Outcome DuplicatesPage(string path){
            var pairs=WithCancel("Поиск дубликатов","Сравнение файлов по размеру и SHA-256. Только текущая папка.",ct=>FileMaintenance.Find(path,ct));
            if(pairs.Count==0)return new Outcome("Одинаковых непустых файлов в этой папке нет.",null,true);
            var w=new Sheet(this,"Дубликаты в папке","Выберите копии для перемещения в корзину. Первый файл каждой группы остаётся на месте.",true);
            var checks=new List<CheckBox>();
            foreach(var item in pairs){
                var row=Choice(Path.GetFileName(item.Extra)+"   ·   "+Platform.Size(item.Bytes),false);
                var hint=V.Text("Оставить   "+Path.GetFileName(item.Keep),12,"Muted");hint.Margin=new Thickness(25,1,1,10);
                w.Body.Children.Add(row);w.Body.Children.Add(hint);checks.Add(row);
            }
            w.ActionButton("Отмена",false,false).IsCancel=true;
            var yes=w.ActionButton("В корзину",true,true);yes.IsEnabled=false;
            foreach(var check in checks)V.OnCheck(check,()=>yes.IsEnabled=checks.Any(v=>v.IsChecked==true));
            if(w.ShowDialog()!=true)return null;
            var selected=pairs.Where((p,i)=>checks[i].IsChecked==true).ToArray();
            if(selected.Length==0 || !Sheet.Confirm(this,"Переместить копии в корзину?",path+"\r\nВыбрано файлов: "+selected.Length+".","Переместить"))return null;
            WithCancel("Повторная проверка","Сравнение выбранных файлов.",ct=>{foreach(var p in selected){ct.ThrowIfCancellationRequested();FileMaintenance.ValidatePair(p,ct);}return true;});
            int count=0;
            try{
                WithCancel("Перемещение в корзину","Проверка файлов перед переносом. При отмене обработанные копии останутся в корзине.",ct=>{
                    foreach(var p in selected){
                        ct.ThrowIfCancellationRequested();
                        using(var keep=File.Open(p.Keep,FileMode.Open,FileAccess.Read,FileShare.Read)){
                            FileMaintenance.ValidatePair(p,ct);ct.ThrowIfCancellationRequested();
                            FileMaintenance.Recycle(p.Extra);count++;
                        }
                    }
                    return true;
                },true);
            }catch(OperationCanceledException){return new Outcome("Остановлено. Перемещено в корзину: "+count+".");}
            catch(Exception e){throw new IOException("Перемещено в корзину: "+count+". "+e.Message);}
            return new Outcome("Перемещено в корзину: "+count+".");
        }
        Outcome CompactPath(string path){
            string[] options={"XPRESS4K · быстро","XPRESS8K · среднее сжатие","LZX · максимальное сжатие","Отменить сжатие","Проверить состояние"};
            int selected=PickOne("Сжатие файлов и папок",path+"\r\nШтатное сжатие Windows на NTFS. Для папки обрабатываются файлы первого уровня.",options,"Далее",4);
            if(selected<0 || selected!=4 && !Sheet.Confirm(this,options[selected],path+"\r\nОперация может занять несколько минут.","Выполнить"))return null;
            return new Outcome(WithCancel("Сжатие файлов и папок","Проверка и обработка файлов Windows.",ct=>FileMaintenance.Compact(path,selected,ct)), "Обработка завершена.",true,true);
        }
        Outcome LockedFile(string file){
            var owners=LockOwners.Windows(file);
            var options=owners.Select(p=>"Попросить закрыться · "+p.Item1).Concat(new[]{"Переместить файл в корзину"}).ToArray();
            int action=PickOne("Кто использует файл",Path.GetFileName(file)+"\r\n"+LockOwners.Find(file),options,"Далее",-1);
            if(action<0)return null;
            if(action<owners.Count){
                var item=owners[action];
                if(!Sheet.Confirm(this,"Закрыть окно программы?",item.Item1+"\r\nПриложение может попросить сохранить документы.","Закрыть окно"))return null;
                using(var p=Process.GetProcessById(item.Item2)){
                    if(p.StartTime.ToUniversalTime().ToFileTimeUtc()!=item.Item3 || !p.CloseMainWindow())throw new IOException("Окно уже изменилось или не принимает запрос закрытия.");
                }
                return new Outcome("Отправлен запрос закрытия окна. Повторите проверку после сохранения документов.");
            }
            if(!Sheet.Confirm(this,"Отправить в корзину?",file,"В корзину"))return null;
            FileMaintenance.Recycle(file);return new Outcome("Файл перемещён в корзину.");
        }
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class WindowsCleanup {
        const string Key=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";
        // Only these built-in handlers can be included in the transient cleanmgr profile.
        internal static readonly string[] Names={"Temporary Files","Temporary Setup Files","Active Setup Temp Folders","D3D Shader Cache",
            "Thumbnail Cache","Internet Cache Files","Delivery Optimization Files","Windows Error Reporting Files",
            "System error minidump files","System error memory dump files","Update Cleanup"};
        internal static readonly string[] Labels={"Временные файлы Windows","Остатки установки Windows","Временные папки установщиков","Шейдеры Direct3D",
            "Эскизы Проводника","Кэш интернет-компонентов Windows","Файлы оптимизации доставки","Отчёты об ошибках Windows",
            "Минидампы системы","Дампы памяти системы","Устаревшие версии обновлений Windows"};
        internal static readonly string[] Help={"Правила хранения определяет Windows.","Временные файлы завершённых установок.","Остатки работы Active Setup.","Игры повторно соберут шейдеры при запуске.",
            "При следующем открытии превью создадутся заново.","Данные, которые могут понадобиться для просмотра страниц без сети.","Локальные копии пакетов доставки обновлений.",
            "Могут потребоваться для диагностики сбоев.","Могут потребоваться для диагностики синего экрана.","Могут понадобиться при анализе системных сбоев.",
            "Возможна потеря возможности отката старых обновлений. Иногда требуется перезагрузка."};
        internal static int[] Available(){
            if(!File.Exists(Platform.SystemExe("cleanmgr.exe")))return new int[0];
            try{
                using(var root=Registry.LocalMachine.OpenSubKey(Key)){
                    if(root==null)return new int[0];
                    var installed=root.GetSubKeyNames();
                    return Enumerable.Range(0,Names.Length).Where(i=>installed.Contains(Names[i],StringComparer.OrdinalIgnoreCase)).ToArray();
                }
            }catch(UnauthorizedAccessException){return new int[0];}catch(IOException){return new int[0];}
        }
        // Existence checks include unknown handlers. A user profile is never reused.
        static bool Empty(RegistryKey root,string flag,IEnumerable<string> all){
            foreach(var name in all)using(var k=root.OpenSubKey(name)){
                if(k==null)throw new IOException("Список категорий Windows изменился.");
                if(k.GetValueNames().Contains(flag,StringComparer.OrdinalIgnoreCase))return false;
            }
            return true;
        }
        internal static string WithProfile(RegistryKey root,int mask,Func<int,int> run){
            if(mask<=0 || mask>=(1<<Names.Length))throw new ArgumentException("Неверный выбор категорий.");
            var chosen=Enumerable.Range(0,Names.Length).Where(i=>(mask&(1<<i))!=0).ToArray();
            var all=root.GetSubKeyNames();
            if(chosen.Any(i=>!all.Contains(Names[i],StringComparer.OrdinalIgnoreCase)))throw new IOException(L.T("Обновите список доступных категорий."));
            int profile=0;string flag=null;
            for(int i=0;i<20;i++){
                profile=2000+Math.Abs(Guid.NewGuid().GetHashCode()%7000);flag="StateFlags"+profile;
                if(Empty(root,flag,all))break;
                flag=null;
            }
            if(flag==null)throw new IOException(L.T("Не найден свободный профиль."));
            var created=new List<string>();
            try{
                foreach(var i in chosen){
                    using(var k=root.OpenSubKey(Names[i],true)){
                        if(k==null||k.GetValue(flag)!=null)throw new IOException("Профиль занят.");
                        k.SetValue(flag,2,RegistryValueKind.DWord);created.Add(Names[i]);
                    }
                }
                foreach(string name in root.GetSubKeyNames())using(var k=root.OpenSubKey(name)){
                    object value=k.GetValue(flag);
                    if(created.Contains(name,StringComparer.OrdinalIgnoreCase)?!Object.Equals(value,2):value!=null)
                        throw new IOException(L.T("Набор очистки изменён. Выполнение отменено."));
                }
                if(run(profile)!=0)throw new IOException(L.T("Очистка диска не подтвердила завершение."));
                return L.T("Windows завершила обработку выбранных категорий. Объём по отдельным пунктам cleanmgr не сообщает.\r\n\r\n")+String.Join("\r\n",chosen.Select(i=>L.T(Labels[i])));
            }finally{
                var failures=new List<string>();
                foreach(string name in created)try{
                    using(var k=root.OpenSubKey(name,true)){
                        if(k!=null&&Object.Equals(k.GetValue(flag),2))k.DeleteValue(flag,false);
                    }
                }catch(Exception){failures.Add(name);}
                if(failures.Count>0)throw new IOException(L.T("Не удалось убрать временный параметр ")+flag+L.T(" в ")+String.Join(", ",failures));
            }
        }
        internal static string Run(string code){
            int mask;
            if(!Int32.TryParse(code,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out mask))throw new ArgumentException();
            using(var guard=new Mutex(false,@"Global\clicknwin-cleanmgr")){
                try{if(!guard.WaitOne(0))throw new IOException("Другой экземпляр уже выполняет очистку Windows.");}catch(AbandonedMutexException){}
                try{
                    using(var root=Registry.LocalMachine.OpenSubKey(Key)){
                        if(root==null)throw new IOException("Мастер Windows недоступен.");
                        return WithProfile(root,mask,profile=>{
                            using(var p=Process.Start(new ProcessStartInfo(Platform.SystemExe("cleanmgr.exe"),"/sagerun:"+profile){UseShellExecute=true,WorkingDirectory=Platform.SystemDir})){
                                if(p==null)throw new IOException("Не удалось открыть «Очистку диска».");
                                p.WaitForExit();return p.ExitCode;
                            }
                        });
                    }
                }finally{guard.ReleaseMutex();}
            }
        }
    }

    internal partial class Shell {
        void SystemClean(){
            int[] available=WindowsCleanup.Available();if(available.Length==0)return;
            var grid=V.Grid(43,-1,0);grid.Margin=new Thickness(13,11,14,11);V.At(grid,V.IconTile("\uE74D","#5ABF97",34));
            V.At(grid,V.Stack(V.Text(L.T("Системные файлы"),14,"Ink",true),V.Text(L.T("Эскизы, остатки установок, доставка обновлений и отчёты Windows."),12,"Muted")),1);
            V.At(grid,V.Icon("\uE76C",14),2);
            var button=V.Flat(grid,ChooseSystemClean,L.T("Выбрать системные файлы"));
            V.Name(button,"clean-system",L.T("Системные файлы"));var card=V.Box(button);card.Margin=V.M(0,10);body.Children.Add(card);
        }
        void ChooseSystemClean(){
                int[] available=WindowsCleanup.Available();
                if(available.Length==0){SetStatus("Категории «Очистки диска» недоступны на этом ПК.","Alert");return;}
                var w=new Sheet(this,L.T("Системные файлы"),L.T("«Очистить» удалит выбранные файлы на всех дисках без корзины. Windows может запросить права администратора. Объём этих файлов не входит в подсчёт кэша."),true);
                var checks=new Dictionary<int,CheckBox>();Action update=null;
                w.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
                var go=w.ActionButton(L.T("Очистить"),true,true);go.IsEnabled=false;V.Name(go,"native-clean",L.T("Очистить выбранные системные файлы"));
                bool selecting=false;
                var master=Master("native-all",on=>{
                    selecting=true;
                    try{foreach(var pair in checks)if(pair.Key<7)pair.Value.IsChecked=on;}
                    finally{selecting=false;update();}
                });
                master.Content=V.Text(L.T("Весь кэш и временные файлы"),14);
                V.Name(master,"native-all",L.T("Весь кэш и временные файлы"));
                if(!available.Any(i=>i<7))master.Visibility=Visibility.Collapsed;
                master.ToolTip=L.T("Выбирает кэш и временные файлы. Отчёты, дампы и старые обновления отмечаются отдельно.");
                w.Body.Children.Add(master);
                update=()=>{SetMaster(master,checks.Where(e=>e.Key<7).Select(e=>e.Value));int n=checks.Values.Count(Marked);go.IsEnabled=n>0;go.Content=n>0?L.T("Очистить · ")+n:L.T("Очистить");};
                bool manual=false;
                foreach(int i in available){
                    if(i>=7&&!manual){var text=V.Text("Выбираются отдельно",14,"Ink",true);text.Margin=V.M(15,8);w.Body.Children.Add(text);manual=true;}
                    var c=Choice("",false);var label=V.Stack(V.Text(L.T(WindowsCleanup.Labels[i]),14),V.Text(L.T(WindowsCleanup.Help[i]),12,"Muted"));
                    c.Margin=new Thickness(0);c.Padding=new Thickness(6,9,6,9);
                    c.Content=label;V.OnCheck(c,()=>{if(!selecting)update();});
                    V.Name(c,"native-"+i,L.T(WindowsCleanup.Labels[i]));checks[i]=c;w.Body.Children.Add(V.Rule());w.Body.Children.Add(c);
                }
                update();if(w.ShowDialog()!=true)return;
                int[] selected=checks.Where(x=>Marked(x.Value)).Select(x=>x.Key).ToArray();
                if(selected.Length==0)return;
                int mask=selected.Sum(x=>1<<x);
                RunAction(L.T("Системные файлы"),async()=>{
                    string report=await Task.Run(()=>Worker.Elevated("win-sweep-"+mask));
                    ResetPage();return new Outcome(report,L.T("Мастер Windows завершил работу. Подробности в журнале."));
                });

        }
    }
}

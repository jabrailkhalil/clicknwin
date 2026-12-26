using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Clicknwin {
    internal sealed class DesktopWatch : IDisposable {
        static readonly object Gate=new object();
        static DesktopWatch running;
        readonly FileSystemWatcher watch;
        readonly Timer delay;
        readonly object sync=new object();
        bool disposed;
        internal int Sent;
        internal static bool Enabled{get{lock(Gate)return running!=null && running.watch.EnableRaisingEvents;}}
        internal static void Change(bool enable){
            lock(Gate){
                if(running!=null){running.Dispose();running=null;}
                if(enable)running=new DesktopWatch(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            }
        }
        internal DesktopWatch(string path){
            if(String.IsNullOrWhiteSpace(path)||!Directory.Exists(path))throw new DirectoryNotFoundException("Папка рабочего стола недоступна.");
            watch=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
            delay=new Timer(Update,null,Timeout.Infinite,Timeout.Infinite);
            watch.Changed+=Queue;watch.Created+=Queue;watch.Deleted+=Queue;watch.Renamed+=Queue;
            watch.Error+=(s,e)=>Queue(this,null);
            try{watch.EnableRaisingEvents=true;}catch{Dispose();throw;}
        }
        void Queue(object sender,FileSystemEventArgs e){
            if(e!=null && new[]{".crdownload",".partial",".part",".tmp"}.Contains(Path.GetExtension(e.Name),StringComparer.OrdinalIgnoreCase))return;
            lock(sync)if(!disposed)delay.Change(500,Timeout.Infinite);
        }
        void Update(object ignored){
            lock(sync){
                if(disposed)return;
                Platform.SHChangeNotify(0x1000,5,watch.Path,IntPtr.Zero);
                Interlocked.Increment(ref Sent);
            }
        }
        public void Dispose(){
            lock(sync){if(disposed)return;disposed=true;delay.Dispose();}
            watch.Dispose();
        }
    }

    internal sealed class PowerPlanTimer {
        internal readonly DateTime Deadline;
        internal readonly bool Restart;
        internal string Description{get{return (Restart?"Перезагрузка":"Выключение")+" в "+Deadline.ToLocalTime().ToString("HH:mm, dd.MM");}}
        internal PowerPlanTimer(int minutes,bool restart){
            if(minutes<1||minutes>1440)throw new ArgumentOutOfRangeException("minutes","Задайте от 1 до 1440 минут.");
            Deadline=DateTime.UtcNow.AddMinutes(minutes);Restart=restart;
        }
        internal string Due(DateTime now,bool occupied){
            if(now<Deadline)return null;
            // Do not fire a missed timer when waking up or during maintenance.
            if(occupied||now-Deadline>TimeSpan.FromSeconds(15))return "";
            return Restart?"/r /t 0":"/s /t 0";
        }
    }
    internal partial class Shell {
        DispatcherTimer clockTimer;
        PowerPlanTimer planned;
        void StopTimer(){
            if(clockTimer!=null){clockTimer.Stop();clockTimer=null;}
            planned=null;
        }
        void CancelTimer(){
            if(planned==null)return;
            var old=planned.Description;
            StopTimer();SetStatus("Таймер отменён.");Record("Таймер","Отменено",old);
            if(!busy)Render(true);
        }
        void PowerTick(object sender,EventArgs e){
            if(planned==null||clockTimer!=sender)return;
            var args=planned.Due(DateTime.UtcNow,busy||!IsEnabled||OwnedWindows.Count!=0);if(args==null)return;
            var name=planned.Description;StopTimer();
            if(args==""){
                const string reason="Таймер пропущен после сна или во время другой операции.";
                Record(name,"Отменено",reason);SetStatus(reason,"Accent");return;
            }
            RunAction(name,async()=>{
                await Task.Run(()=>Platform.Command("shutdown.exe",args).Checked());
                return new Outcome("Запрос передан Windows.");
            });
        }
        void TimerPage(Feature f){
            if(planned!=null){
                var old=planned;
                if(Sheet.Confirm(this,"Остановить таймер?",old.Description+".","Остановить") && old==planned)CancelTimer();
                return;
            }
            var w=new Sheet(this,f.Title,"Оставьте Click'n'Win открытым или сверните в трей. При выходе из программы таймер отменяется.");
            var choice=new RadioButton{Content=V.Text("Выключить компьютер",14),IsChecked=true,Margin=V.M(0,4)};
            var restart=new RadioButton{Content=V.Text("Перезагрузить компьютер",14),Margin=V.M(0,14)};
            V.Name(choice,"timer-off","Выключить компьютер");V.Name(restart,"timer-restart","Перезагрузить компьютер");
            w.Body.Children.Add(choice);w.Body.Children.Add(restart);
            const string label="Через сколько минут · от 1 до 1440";
            w.Body.Children.Add(V.Text(label,13,"Muted"));
            var input=new TextBox{Text="30",MaxLength=4,Padding=new Thickness(10,8,10,8),Margin=V.M(6,0),ToolTip=label};
            V.Name(input,"timer-minutes",label);w.Body.Children.Add(input);
            w.ActionButton("Отмена",false,false).IsCancel=true;
            var next=w.ActionButton("Далее",true,true);V.Name(next,"timer-next","Далее");
            int minutes=30;
            input.TextChanged+=(s,e)=>next.IsEnabled=Int32.TryParse(input.Text,out minutes) && minutes>=1 && minutes<=1440;
            w.Loaded+=(s,e)=>{input.Focus();input.SelectAll();};
            if(w.ShowDialog()!=true)return;
            bool reboot=restart.IsChecked==true;
            if(!Sheet.Confirm(this,"Запустить таймер?",(reboot?"Перезагрузка":"Выключение")+" через "+minutes+" мин. Сохраните работу. Незакрытые приложения могут остановить завершение сеанса.","Запустить"))return;
            planned=new PowerPlanTimer(minutes,reboot);
            clockTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            clockTimer.Tick+=PowerTick;clockTimer.Start();
            SetStatus(planned.Description+". Отмена доступна здесь и в трее.","Accent");
            Record(f.Title,"Запущено",planned.Description);Render(true);
        }
    }
}

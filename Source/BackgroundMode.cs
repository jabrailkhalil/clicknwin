using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Clicknwin {
    internal partial class Shell {
        internal const string TrayCommand="--background";
        static string TrayFlag{get{return Path.Combine(Platform.UserStore,"keep-in-tray.txt");}}
        internal static Shell Resident;
        internal static void HostError(string service,Exception ex){
            try{Journal.Add(service,L.T("Ошибка"),ex.GetBaseException().Message);}catch{}
        }
        static void BackgroundRun(string title,Action work){
            var thread=new Thread(new ThreadStart(()=>{try{work();}catch(Exception e){HostError(title,e);}})){IsBackground=true};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
        }
        static void StartSelected(bool includeApps){
            var ids=ServiceLogin.Read();
            if(ids.Contains("index")&&Resident!=null)Resident.SetResidentIndex(true);
            if(!ServiceLogin.Enabled)return;
            if(ids.Contains("music"))BackgroundRun("Music",MusicHost.Resume);
            if(ids.Contains("soft")||ids.Contains("glass"))BackgroundRun("Taskbar",()=>TaskbarEngine.Resume(ids.Contains("glass")));
            if(includeApps&&TrayApp.All.Any(x=>ids.Contains(x.Id)))BackgroundRun("Programs",()=>{
                foreach(var p in TrayStartup.Read().Where(x=>ids.Contains(x.App.Id)&&x.Installed&&x.Automatic&&!TrayStartup.External(x)&&!x.Running)){
                    try{
                        if(p.Builtin)BackgroundRun(p.App.Name,()=>TrayBin.Run());
                        else p.App.Start(p,true);
                    }catch(Exception e){HostError(p.App.Name,e);}
                }
            });
        }
        bool exitTray,standaloneTool;
        static bool StayInTray(){
            try{
                if(!File.Exists(TrayFlag))return true;
                Platform.EnsureNormal(TrayFlag);
                return new FileInfo(TrayFlag).Length==1&&File.ReadAllText(TrayFlag)=="1";
            }catch(Exception){return false;}
        }
        void QuitTray(){if(busy)return;exitTray=true;Close();}
        bool searchResident;
        DispatcherTimer searchTakeover;
        void CancelSearchTakeover(){
            if(searchTakeover==null)return;
            searchTakeover.Stop();
            searchTakeover.Tick-=TrySearchTakeover;
            searchTakeover=null;
        }
        void TrySearchTakeover(object sender,EventArgs e){
            if(sender!=searchTakeover)return;
            if(!searchResident||Dispatcher.HasShutdownStarted){CancelSearchTakeover();return;}
            try{SetResidentIndex(true);}
            catch(Exception error){
                ReleaseSearch();
                HostError(Brand.SearchName,error);
            }
        }
        void SetResidentIndex(bool on){
            searchResident=on;
            // A desktop shortcut can now reach a warm index even before the
            // first search window opens. Never wake another window at sign-in.
            if(on){
                if(!ClaimSearch(false,false)){
                    // A standalone Search already owns the channel. Retry only
                    // while it is occupied, without opening a window or running
                    // a duplicate index. This also handles a crashed owner.
                    if(searchTakeover==null){
                        searchTakeover=new DispatcherTimer(DispatcherPriority.Background,Dispatcher);
                        searchTakeover.Interval=TimeSpan.FromSeconds(8);
                        searchTakeover.Tick+=TrySearchTakeover;
                        searchTakeover.Start();
                    }
                    return;
                }
                EnsureFindView();
            }else CancelSearchTakeover();
            if(fileSearch==null)return;
            fileSearch.KeepIndex(on);
            if(!on&&quickWindow==null)ReleaseSearch();
        }
        bool showLoginOptions;
        FrameworkElement LoginRow(){
            var panel=new StackPanel();
            var row=V.Grid(42,-1,0,38);row.Margin=new Thickness(14,7,7,7);
            var art=Brand.Mark(28);art.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,art);
            bool enabled=false;string error=null;
            try{enabled=ServiceLogin.Enabled;}catch(Exception e){error=e.Message;}
            string login=L.S("Запускать cliknwin вместе с Windows","Start cliknwin at sign-in","随 Windows 启动 cliknwin");
            string state=enabled?L.S("Включено","Enabled","已启用"):L.S("Выключено","Disabled","已禁用");
            string why=L.S("Рекомендуем для поиска, плеера и оформления панели.","Recommended for search, playback controls and the taskbar.","建议开启以支持搜索、播放控件和任务栏。");
            var help=OneLine(state+" · "+why,12,"Muted");help.ToolTip=error??why;
            var text=V.Stack(OneLine(Brand.DisplayName,14,"Ink",true),help);
            text.VerticalAlignment=VerticalAlignment.Center;text.Margin=new Thickness(0,0,10,0);V.At(row,text,1);
            var toggle=Toggle("background-login",login,error??login,enabled,on=>{
                try{
                    if(!on&&!Sheet.Confirm(this,login,why+"\n\n"+ServiceLogin.Consequences(false),L.S("Отключить","Turn off","关闭"))){Render(true);return;}
                    ServiceLogin.Configure(on);startups=null;
                }catch(Exception e){Error(login,e);}
                Render(true);
            });
            toggle.IsEnabled=error==null;toggle.Margin=new Thickness(6,0,8,0);V.At(row,toggle,2);
            string options=L.S("Трей и фоновый поиск","Tray and background search","托盘和后台搜索");
            var gear=V.IconButton(showLoginOptions?"\uE70E":"\uE713",options,()=>{showLoginOptions=!showLoginOptions;Render(true);});
            V.Name(gear,"login-options",options);V.At(row,gear,3);
            var card=V.Box(row);card.Margin=V.M(0,showLoginOptions?3:12);panel.Children.Add(card);
            if(showLoginOptions)panel.Children.Add(TrayOptions());
            return panel;
        }
        void BackgroundSettings(){
            body.Children.Add(LoginRow());
            if(!showLoginOptions)body.Children.Add(TrayOptions());
        }
        FrameworkElement IndexToggle(){
            bool index=false;string loginError=null;
            try{index=ServiceLogin.Has("index");}catch(Exception e){loginError=e.Message;}
            string indexTitle=ServiceLogin.IndexTitle;
            string detail=L.S("Имена файлов останутся в памяти. Поиск будет готов при открытии окна.","Keeps file names in memory so search is ready when you open it.","在内存中保留文件名，打开搜索即可使用。");
            var indexRow=V.Grid(-1,0);indexRow.Margin=new Thickness(14,8,15,9);
            var label=V.Stack(V.Text(indexTitle,14,"Ink",true),V.Text(detail,12,"Muted"));label.Margin=new Thickness(0,0,12,0);
            V.At(indexRow,label);
            var keep=Toggle("background-index",indexTitle,detail,index,on=>{
                try{ServiceLogin.Change("index",on);SetResidentIndex(on);}
                catch(Exception e){Error(indexTitle,e);}
                Render(true);
            });
            keep.IsEnabled=loginError==null;V.At(indexRow,keep,1);return indexRow;
        }
        FrameworkElement TrayOptions(){
            var panel=new StackPanel();
            string title=L.S("Сворачивать cliknwin в трей","Keep cliknwin in the tray","将 cliknwin 最小化到托盘");
            string hint=L.S("Крестик свернёт окно в трей. Правый клик по значку открывает быстрые действия и «Выход».",
                "Closing the window hides it in the tray. Right-click for shortcuts and Exit.","关闭窗口时最小化到托盘。右键访问快捷操作和退出。");
            var row=V.Grid(44,-1,0);row.Margin=new Thickness(13,8,15,8);
            var icon=V.IconTile("\uE9D9","#39C49C",34);icon.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,icon);
            var description=V.Stack(V.Text(title,14,"Ink",true),V.Text(hint,12,"Muted"));description.Margin=new Thickness(0,0,12,0);V.At(row,description,1);
            var toggle=Toggle("background-stay",title,hint,StayInTray(),on=>{
                try{
                    if(!on&&!Sheet.Confirm(this,title,ServiceLogin.Consequences(true),L.S("Отключить","Turn off","关闭"))){Render(true);return;}
                    Platform.AtomicWrite(TrayFlag,Encoding.ASCII.GetBytes(on?"1":"0"));if(StayInTray()!=on)throw new IOException(title);
                    if(Resident==this){if(on)EnsureTray();else ReleaseTray();}
                    Render(true);
                }
                catch(Exception e){Error(title,e);Render(true);}
            });V.At(row,toggle,2);panel.Children.Add(row);
            panel.Children.Add(V.Rule());
            panel.Children.Add(IndexToggle());
            var card=V.Box(panel);card.Margin=V.M(0,8);return card;
        }
        internal static int RunMain(Application app,bool hidden){
            // A second launch of this copy restores its existing tray window.
            string channel=@"Local\ClicknWin.Main."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value+"."+Platform.Exe.ToUpperInvariant().GetHashCode().ToString("X");
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,channel,out first)){
                if(!first){if(!hidden)signal.Set();return 0;}
                BackgroundRun("Folder icons",FolderIcons.RepairPersonal);
                string startupError=null;
                try{ServiceLogin.UpgradeLogin();}catch(Exception e){startupError=e.Message;HostError(Brand.DisplayName,e);}
                if(!hidden&&!Platform.Portable)try{ServiceLogin.InitializeDefaults();}catch(Exception e){startupError=e.Message;HostError(Brand.DisplayName,e);}
                var win=new Shell(null);
                app.MainWindow=win;Resident=win;
                win.Closed+=(s,e)=>{MusicHost.EndHosted();TaskbarEngine.EndHosted();Resident=null;};
                app.DispatcherUnhandledException+=(s,e)=>{e.Handled=true;win.InterfaceError(e.Exception);};
                var callback=ThreadPool.RegisterWaitForSingleObject(signal,(state,timeout)=>{
                    if(!win.Dispatcher.HasShutdownStarted)win.Dispatcher.BeginInvoke(new Action(win.RestoreTray));
                },null,Timeout.Infinite,false);
                try{
                    win.Dispatcher.BeginInvoke(new Action(()=>{try{win.DesktopBindings();StartSelected(hidden);}catch(Exception e){HostError(Brand.DisplayName,e);win.SetStatus(e.Message);}}));
                    win.Dispatcher.BeginInvoke(new Action(win.StartUpdates));
                    if(!hidden){
                        if(StayInTray())win.EnsureTray();
                        if(startupError!=null)win.SetStatus(startupError);
                        return app.Run(win);
                    }
                    win.MinimizeToTray();return app.Run();
                }finally{callback.Unregister(null);}
            }
        }
    }
}

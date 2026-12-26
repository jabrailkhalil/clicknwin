using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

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
                if(!File.Exists(TrayFlag))return !Platform.Portable;
                Platform.EnsureNormal(TrayFlag);
                return new FileInfo(TrayFlag).Length==1&&File.ReadAllText(TrayFlag)=="1";
            }catch(Exception){return false;}
        }
        void QuitTray(){if(busy)return;exitTray=true;Close();}
        bool searchResident;
        void SetResidentIndex(bool on){
            searchResident=on;
            if(on&&fileSearch==null)fileHost.Child=fileSearch=new FindView(null,true);
            if(fileSearch==null)return;
            fileSearch.KeepIndex(on);
            if(!on&&!SearchingFiles){fileSearch.Stop();fileHost.Child=null;fileSearch=null;}
        }
        void BackgroundSettings(){
            var panel=new StackPanel();
            string title=L.S("Сворачивать Click’n’Win в трей","Keep Click’n’Win in the tray","将 Click’n’Win 最小化到托盘");
            string hint=L.S("Крестик свернёт окно в трей. Правый клик по значку открывает быстрые действия и «Выход».",
                "Closing the window hides it in the tray. Right-click for shortcuts and Exit.","关闭窗口时最小化到托盘。右键访问快捷操作和退出。");
            string login=L.S("Запускать вместе с Windows","Start at sign-in","随 Windows 启动");
            bool auto=false,index=false;
            string loginError=null;
            string[] old=new string[0];string modules="";
            try{
                auto=ServiceLogin.Enabled;index=ServiceLogin.Has("index");old=ServiceLogin.Pending();
                modules=ServiceLogin.Describe(ServiceLogin.Read().Concat(old).Distinct());
            }catch(Exception e){loginError=e.Message;}
            if(old.Length>0)login=L.S("Объединить автозапуск","Unify startup entries","合并启动项");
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
            var line=V.Grid(-1,0);line.Margin=new Thickness(14,5,12,5);
            var start=Choice(login,auto);start.ToolTip=loginError??login;
            V.Name(start,"background-login",login);
            if(loginError!=null)start.IsEnabled=false;
            V.OnCheck(start,()=>{
                try{
                    bool on=Marked(start);
                    if(!on&&!Sheet.Confirm(this,login,ServiceLogin.Consequences(false),L.S("Отключить","Turn off","关闭"))){Render(true);return;}
                    ServiceLogin.Configure(on);startups=null;
                    SetStatus(on?L.S("В автозагрузке одна запись Click’n’Win.","One Click’n’Win entry at sign-in.","已合并为一个 Click’n’Win 启动项。"):
                        L.S("Автозапуск выключен. Выбор компонентов сохранён.","Startup disabled. Component choices saved.","已关闭自动启动并保留组件选择。"));
                }catch(Exception e){Error(login,e);}
                Render(true);
            });
            V.At(line,start);
            var now=V.Btn(L.S("Свернуть в трей","Hide in tray","隐藏到托盘"),MinimizeToTray);
            V.Name(now,"background-now",now.Content.ToString());V.At(line,now,1);
            panel.Children.Add(line);
            string note=auto?L.S("При входе","At sign-in","登录时")+ " · "+Brand.DisplayName:
                L.S("Рекомендуем включить, чтобы выбранные функции работали сразу после входа.","Recommended so selected features work as soon as you sign in.","建议启用，以便登录后自动运行所选功能。");
            if(old.Length>0)note+=L.S(" Заменим отдельные ярлыки одним."," Separate shortcuts will be merged."," 将合并为一个启动快捷方式。");
            if(modules!="")note+=(auto?"  ·  ":"\n")+modules;
            var tip=V.Text(loginError??note,12,auto?"Muted":"Accent",!auto);tip.Margin=new Thickness(15,0,14,9);panel.Children.Add(tip);
            panel.Children.Add(V.Rule());
            string indexTitle=ServiceLogin.IndexTitle;
            string detail=L.S("Имена файлов останутся в памяти. Поиск будет готов при открытии вкладки.","Keeps file names in memory so search is ready when you open it.","在内存中保留文件名，打开搜索即可使用。");
            var indexRow=V.Grid(-1,0);indexRow.Margin=new Thickness(14,8,15,9);
            var label=V.Stack(V.Text(indexTitle,14,"Ink",true),V.Text(detail,12,"Muted"));label.Margin=new Thickness(0,0,12,0);
            V.At(indexRow,label);
            var keep=Toggle("background-index",indexTitle,detail,index,on=>{
                try{ServiceLogin.Change("index",on);SetResidentIndex(on);}
                catch(Exception e){Error(indexTitle,e);}
                Render(true);
            });
            keep.IsEnabled=loginError==null;V.At(indexRow,keep,1);panel.Children.Add(indexRow);
            var card=V.Box(panel);card.Margin=V.M(0,8);body.Children.Add(card);
        }
        internal static int RunMain(Application app,bool hidden){
            // A second launch of this copy restores its existing tray window.
            string channel=@"Local\ClicknWin.Main."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value+"."+Platform.Exe.ToUpperInvariant().GetHashCode().ToString("X");
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,channel,out first)){
                if(!first){if(!hidden)signal.Set();return 0;}
                string startupError=null;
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
                    if(!hidden){
                        win.Loaded+=(sender,args)=>win.CheckForNewVersion();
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
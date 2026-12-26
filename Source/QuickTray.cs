using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;

namespace Clicknwin {
    internal partial class Shell {
        Forms.NotifyIcon quickIcon;
        System.Drawing.Icon quickImage;
        System.Windows.Controls.ContextMenu popup;
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);

        void ReleaseTray(){
            if(popup!=null){popup.IsOpen=false;popup=null;}
            if(quickIcon!=null){quickIcon.Visible=false;quickIcon.Dispose();quickIcon=null;}
            if(quickImage!=null){quickImage.Dispose();quickImage=null;}
        }
        void MinimizeToTray(){
            if(busy)return;
            EnsureTray();Hide();
        }
        void ExplainTrayOnce(){
            if(quickIcon==null||visited.Contains("off")||!visited.Add("tray-hint"))return;
            SaveGuideState();
            try{
                quickIcon.ShowBalloonTip(6000,L.S("Click’n’Win работает в трее","Click’n’Win is in the tray","Click’n’Win 已最小化到托盘"),
                    L.S("Откройте «Программы» через значок в трее. При установке поддерживаемых приложений мы запомним их новые записи в реестре для проверки при удалении.",
                    "Open Programs from the tray icon. For supported installs, we remember new registry entries so you can check them at uninstall.",
                    "点击托盘图标打开应用页。安装受支持的应用时，我们会记录新增注册表项，方便卸载时核对。"),Forms.ToolTipIcon.Info);
            }catch(System.ComponentModel.Win32Exception){}
        }
        void EnsureTray(){
            if(quickIcon==null){
                quickImage=Brand.Tray();
                quickIcon=new Forms.NotifyIcon{Text=L.T("Click’n’Win · Правый клик — меню"),Icon=quickImage};
                quickIcon.BalloonTipClicked+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(quickIcon!=null){RestoreTray();Go("tray");}
                }));
                quickIcon.MouseClick+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(quickIcon==null)return;
                    if(e.Button==Forms.MouseButtons.Left)RestoreTray();
                    else if(e.Button==Forms.MouseButtons.Right)ShowTrayMenu();
                }));
            }
            quickIcon.Visible=true;
        }
        void RestoreTray(){
            if(StayInTray())EnsureTray();else ReleaseTray();Show();
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            Activate();
        }
        void AddTrayItem(System.Windows.Controls.ContextMenu menu,string label,string glyph,Action action){
            var line=V.Grid(24,-1);V.At(line,V.Icon(glyph,16,"Ink"));
            var text=V.Text(label,14);text.Margin=new Thickness(9,0,8,0);V.At(line,text,1);
            var item=new MenuItem{Header=line,Style=(Style)FindResource("TrayCommand")};
            V.Name(item,"quick-"+menu.Items.Count,label);
            item.Click+=(s,e)=>{menu.IsOpen=false;Dispatcher.BeginInvoke(new Action(()=>{
                try{action();}catch(Exception ex){RestoreTray();Error(label,ex);}
            }));};
            menu.Items.Add(item);
        }
        async void QuickProgram(string id){
            try{
                var app=TrayApp.ById(id);
                if((id=="ear" || id=="monitor" || id=="rgb") && await Task.Run(()=>InvokeTray(app)))return;
                var info=TrayStartup.Read().First(t=>t.App.Id==id);
                if(NeedsInstall(info)){RestoreTray();InstallProgram(info);return;}
                if(info.Running && (id=="ear"||id=="monitor"||id=="rgb")){
                    RestoreTray();ProgramOptions(info);return;
                }
                if(id=="beam")await Sta(()=>SoftbeamAdapter.Command(info.Path,"show"));
                else app.Start(info,false);
            }catch(Exception e){RestoreTray();Error(L.T("Программы"),e);}
        }
        void ShowTrayMenu(){
            if(popup!=null)popup.IsOpen=false;
            var menu=new System.Windows.Controls.ContextMenu{Placement=PlacementMode.MousePoint,Style=(Style)FindResource("TrayPopup"),
                FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            popup=menu;
            if(Resident==this){
                string[] active={MusicHost.Active?L.S("Плеер","Player","播放器"):null,TaskbarEngine.Active?L.S("Панель задач","Taskbar","任务栏"):null};
                string text=String.Join(" · ",active.Where(n=>n!=null));
                if(text.Length>0)AddTrayItem(menu,"✓  "+text,"\uE9D9",()=>{RestoreTray();ShowTaskbarSettings();});
            }
            AddTrayItem(menu,L.T("Открыть Click’n’Win"),"\uE713",RestoreTray);
            menu.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});
            if(MusicHost.Hosted&&Resident==this)AddTrayItem(menu,L.S("Управление плеером","Playback controls","播放控制"),"\uE768",MusicHost.OpenMenu);
            AddTrayItem(menu,L.T("Микшер громкости"),"\uE767",()=>QuickProgram("ear"));
            AddTrayItem(menu,L.T("Музыка на панели задач"),"\uE8D6",()=>{RestoreTray();ShowTaskbarSettings();});
            AddTrayItem(menu,L.T("Яркость мониторов"),"\uE706",()=>QuickProgram("monitor"));
            AddTrayItem(menu,L.T("Открыть Softbeam"),"\uE714",()=>QuickProgram("beam"));
            AddTrayItem(menu,L.T("Корзина"),"\uE74D",()=>Platform.Open("shell:RecycleBinFolder"));
            AddTrayItem(menu,L.T("Автозагрузка"),"\uE7AD",()=>{RestoreTray();Go("startup");});
            AddTrayItem(menu,SpaceView.FindTitle,"\uE721",()=>{RestoreTray();OpenSearch();});
            AddTrayItem(menu,Brand.Translator,"\uE8C1",()=>QuickProgram("translate"));
            AddTrayItem(menu,L.T("Подсветка OpenRGB"),"\uE790",()=>QuickProgram("rgb"));
            AddTrayItem(menu,L.T("Программы"),"\uE719",()=>{RestoreTray();Go("tray");});
            menu.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});
            if(planned!=null)AddTrayItem(menu,L.T("Остановить таймер"),"\uE823",CancelTimer);
            AddTrayItem(menu,L.T("Выход"),"\uE711",QuitTray);
            menu.Opened+=(s,e)=>{
                var src=PresentationSource.FromVisual(menu) as HwndSource;
                if(src!=null)SetForegroundWindow(src.Handle);
            };
            menu.Closed+=(s,e)=>{if(popup==menu)popup=null;};
            menu.IsOpen=true;
        }
    }
}

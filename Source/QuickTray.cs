using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Runtime.InteropServices;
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
                updateBalloon=false;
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
                    if(quickIcon!=null){RestoreTray();if(updateBalloon){updateBalloon=false;Go("app-updates");}else Go("tray");}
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
        void ShowTrayMenu(){
            if(popup!=null)popup.IsOpen=false;
            var menu=new System.Windows.Controls.ContextMenu{Placement=PlacementMode.MousePoint,Style=(Style)FindResource("TrayPopup"),
                FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            popup=menu;
            menu.MinWidth=188;menu.MaxWidth=300;
            AddTrayItem(menu,Brand.DisplayName,"\uE8A7",RestoreTray);
            AddTrayItem(menu,SpaceView.FindTitle,"\uE721",OpenSearch);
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

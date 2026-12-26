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
            if(quickIcon==null){
                quickImage=Brand.Tray();
                quickIcon=new Forms.NotifyIcon{Text="Click'n'Win · Правый клик — меню",Icon=quickImage};
                quickIcon.MouseClick+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(quickIcon==null)return;
                    if(e.Button==Forms.MouseButtons.Left)RestoreTray();
                    else if(e.Button==Forms.MouseButtons.Right)ShowTrayMenu();
                }));
            }
            quickIcon.Visible=true;Hide();
        }
        void RestoreTray(){
            ReleaseTray();Show();
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            Activate();Go("tray");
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
            }catch(Exception e){RestoreTray();Error("Программы",e);}
        }
        void ShowTrayMenu(){
            if(popup!=null)popup.IsOpen=false;
            var menu=new System.Windows.Controls.ContextMenu{Placement=PlacementMode.MousePoint,Style=(Style)FindResource("TrayPopup"),
                FlowDirection=FlowDirection,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
            popup=menu;
            AddTrayItem(menu,"Открыть Click'n'Win","\uE713",RestoreTray);
            menu.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});
            AddTrayItem(menu,"Микшер громкости","\uE767",()=>QuickProgram("ear"));
            AddTrayItem(menu,"Музыка на панели задач","\uE8D6",()=>{RestoreTray();appearanceFilter="Панель задач";Go("appearance");});
            AddTrayItem(menu,"Яркость мониторов","\uE706",()=>QuickProgram("monitor"));
            AddTrayItem(menu,"Открыть Softbeam","\uE714",()=>QuickProgram("beam"));
            AddTrayItem(menu,"Корзина","\uE74D",()=>Platform.Open("shell:RecycleBinFolder"));
            AddTrayItem(menu,"Поиск Everything","\uE721",()=>QuickProgram("everything"));
            AddTrayItem(menu,Brand.Translator,"\uE8C1",()=>QuickProgram("translate"));
            AddTrayItem(menu,"Подсветка OpenRGB","\uE790",()=>QuickProgram("rgb"));
            menu.Items.Add(new Separator{Style=(Style)FindResource("TrayLine")});
            if(planned!=null)AddTrayItem(menu,"Остановить таймер","\uE823",CancelTimer);
            AddTrayItem(menu,"Выход","\uE711",Close);
            menu.Opened+=(s,e)=>{
                var src=PresentationSource.FromVisual(menu) as HwndSource;
                if(src!=null)SetForegroundWindow(src.Handle);
            };
            menu.Closed+=(s,e)=>{if(popup==menu)popup=null;};
            menu.IsOpen=true;
        }
    }
}

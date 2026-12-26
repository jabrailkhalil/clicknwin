using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        internal const string MusicKeywords="музыка музыкальный плеер проигрыватель спотифай spotify media player треки переключение пауза воспроизведение панель задач taskbarplayer прозрачность фона плеера положение плеера переместить плеер music taskbar playback song music controls 音乐 播放器 任务栏 播放控制";
        FrameworkElement PlayerChoice(){
            bool spotify=MusicLaunch.Preferred();
            bool haveSpotify=MusicLaunch.Target(true)!=null,haveWindows=MusicLaunch.Target(false)!=null;
            var grid=V.Grid(-1,0,0);
            grid.Margin=new Thickness(0,12,0,1);
            V.At(grid,V.Text(L.S("Если ничего не играет","When idle","空闲时打开"),13,"Ink",true));
            string label=L.S("Выбрать плеер","Choose player","选择播放器");
            Button select=null,open=null;
            Action update=()=>{
                select.Content=(spotify?"Spotify":L.S("Плеер Windows","Windows player","Windows 播放器"))+"  \u2304";
                select.ToolTip=label;V.Name(select,"music-default",label+" · "+MusicLaunch.Name(spotify));
                open.IsEnabled=spotify?haveSpotify:haveWindows;
                open.ToolTip=open.IsEnabled?MusicLaunch.ActionText(spotify):L.S("Плеер не найден","Player not found","找不到播放器");
                ToolTipService.SetShowOnDisabled(open,true);V.Name(open,"music-launch",open.ToolTip.ToString());
            };
            select=V.Btn("",()=>{
                var menu=SpaceView.Menu(select);
                foreach(bool flag in new[]{true,false}){
                    bool can=flag?haveSpotify:haveWindows;
                    var text=(spotify==flag?"\u2713  ":"")+MusicLaunch.Name(flag);
                    if(!can)text+=L.S(" · не установлен"," · not installed"," · 未安装");
                    SpaceView.Command(menu,"choose-"+(flag?"spotify":"windows"),text,()=>{
                        try{MusicLaunch.Save(flag);spotify=flag;update();}
                        catch(Exception ex){Error(label,ex);}
                    });
                    ((MenuItem)menu.Items[menu.Items.Count-1]).IsEnabled=can;
                }
                menu.IsOpen=true;
            });
            open=V.Btn(L.T("Открыть"),()=>{
                try{
                    var path=MusicLaunch.Target(spotify);
                    if(path==null)throw new System.IO.FileNotFoundException(MusicLaunch.Name(spotify));
                    Platform.Open(path);
                }catch(Exception ex){Error(label,ex);}
            });
            select.Margin=new Thickness(8,0,8,0);
            V.At(grid,select,1);V.At(grid,open,2);update();return grid;
        }
        void MusicSetting(){
            bool active=false,auto=false,older=false;string state=null;
            try{active=MusicHost.Active;auto=MusicHost.Login();older=MusicHost.OlderCopy;}
            catch(Exception e){state=e.GetBaseException().Message;}
            string hint=older?L.S("Сейчас работает плеер из другой сборки.","A different build is running the widget.","当前运行的是其他版本的播放器。"):active&&MusicHost.InTray?L.T("Панель занята. Нажмите значок Click’n’Win в трее."):
                !active&&auto?L.T("Сейчас плеер закрыт. Он запустится при входе в Windows."):
                active&&!auto?L.T("Плеер работает до выхода из Windows."):
                L.T("При включении плеер запускается вместе с Windows.");
            var head=V.Grid(-1,0,0,0);
            var info=V.Stack(V.Text(L.T("Музыка на панели задач"),15,"Ink",true),V.Text(state??hint,12,"Muted"));
            info.Margin=new Thickness(0,0,10,0);V.At(head,info);
            var license=V.IconButton("\uE946",L.T("О плеере и лицензии"),()=>
                Sheet.Report(this,"TaskbarPlayer · MIT",L.T("Управление через медиасеансы Windows. Если места мало, плеер свернётся в трей. Полноэкранные приложения скрывают панель.\r\n\r\nВ Click’n’Win использованы части проекта github.com/RDirven/TaskbarPlayer.\r\n\r\n")+Encoding.UTF8.GetString(Platform.Resource("TaskbarPlayer-LICENSE.txt"))));
            license.Margin=new Thickness(0,0,9,0);V.Name(license,"music-about",L.T("О плеере и лицензии"));V.At(head,license,1);
            var toggle=Toggle("taskbar-music",L.T("Музыка на панели задач"),L.T("Показывать плеер сейчас и при входе в Windows. Выключение уберёт плеер и его ярлык из автозагрузки."),active||auto,
                on=>{
                    RunAction(L.T("Музыка на панели задач"),async()=>new Outcome(await Sta(()=>MusicHost.Change(on))));
                });
            var reset=V.IconButton("\uE7A7",L.T("Вернуть плеер влево и сбросить прозрачность"),MusicLook.Reset);
            V.Name(reset,"music-reset",L.T("Сбросить вид плеера"));reset.Margin=new Thickness(0,0,10,0);license.Margin=new Thickness(0);
            V.At(head,reset,2);
            if(state!=null){toggle.IsEnabled=false;toggle.ToolTip=state;}V.At(head,toggle,3);
            var caption=V.Text(L.S("Нажмите на обложку для перемотки, повтора и перемешивания. Доступные кнопки зависят от плеера. Правый клик открывает выбор источника.","Click the cover for seek, repeat and shuffle when supported. Right-click for sources and settings.","点击封面可调整进度、循环和随机播放，取决于播放器支持。右键选择音源和设置。"),12,"Muted");
            caption.Margin=V.M(3,0);
            var stack=V.Stack(head,PlayerChoice(),MusicTuning.Preview(),new MusicTuning(false),caption);
            if(older){
                var upgrade=V.Btn(L.S("Обновить плеер","Update player","更新播放器"),()=>
                    RunAction(L.T("Музыка на панели задач"),async()=>new Outcome(await Sta(()=>MusicHost.Upgrade()))));
                upgrade.ToolTip=L.S("Перезапустить виджет из этой сборки и обновить ярлык автозапуска","Restart this build’s widget and update the startup shortcut","从此版本重新启动小组件并更新启动快捷方式");
                V.Name(upgrade,"music-upgrade",upgrade.ToolTip.ToString());
                upgrade.Margin=new Thickness(0,0,9,0);
                var actions=V.Grid(0,0);Grid.SetColumn(actions,1);head.Children.Remove(license);
                V.At(actions,upgrade);V.At(actions,license,1);V.At(head,actions,1);
            }
            var card=V.Box(stack,"Card",10,16);
            Action<string> warn=detail=>SetStatus(detail,"Alert");
            card.Loaded+=(s,e)=>MusicLook.SaveError+=warn;card.Unloaded+=(s,e)=>MusicLook.SaveError-=warn;
            card.Margin=V.M(0,10);body.Children.Add(card);
        }
    }
}

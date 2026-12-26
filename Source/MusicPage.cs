using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        internal const string MusicKeywords="музыка музыкальный плеер проигрыватель спотифай spotify media player треки переключение пауза воспроизведение панель задач taskbarplayer прозрачность фона плеера положение плеера переместить плеер music taskbar playback song music controls 音乐 播放器 任务栏 播放控制";
        void MusicSetting(){
            bool active=false,auto=false;string state=null;
            try{active=MusicHost.Active;auto=MusicHost.Login();}
            catch(Exception e){state=e.GetBaseException().Message;}
            string hint=active&&MusicHost.InTray?L.T("Панель занята. Нажмите значок Click'n'Win в трее."):
                !active&&auto?L.T("Сейчас плеер закрыт. Он запустится при входе в Windows."):
                active&&!auto?L.T("Плеер работает до выхода из Windows."):
                L.T("При включении плеер запускается вместе с Windows.");
            var head=V.Grid(-1,0,0,0);
            var info=V.Stack(V.Text(L.T("Музыка на панели задач"),15,"Ink",true),V.Text(state??hint,12,"Muted"));
            info.Margin=new Thickness(0,0,10,0);V.At(head,info);
            var license=V.IconButton("\uE946",L.T("О плеере и лицензии"),()=>
                Sheet.Report(this,"TaskbarPlayer · MIT",L.T("Управление через медиасеансы Windows. Если места мало, плеер свернётся в трей. Полноэкранные приложения скрывают панель.\r\n\r\nВ Click'n'Win использованы части проекта github.com/RDirven/TaskbarPlayer.\r\n\r\n")+Encoding.UTF8.GetString(Platform.Resource("TaskbarPlayer-LICENSE.txt"))));
            license.Margin=new Thickness(0,0,9,0);V.Name(license,"music-about",L.T("О плеере и лицензии"));V.At(head,license,1);
            var toggle=Toggle("taskbar-music",L.T("Музыка на панели задач"),L.T("Показывать плеер сейчас и при входе в Windows. Выключение уберёт плеер и его ярлык из автозагрузки."),active||auto,
                on=>{
                    RunAction(L.T("Музыка на панели задач"),async()=>new Outcome(await Sta(()=>MusicHost.Change(on))));
                });
            var reset=V.IconButton("\uE7A7",L.T("Вернуть плеер влево и сбросить прозрачность"),MusicLook.Reset);
            V.Name(reset,"music-reset",L.T("Сбросить вид плеера"));reset.Margin=new Thickness(0,0,10,0);license.Margin=new Thickness(0);
            V.At(head,reset,2);
            if(state!=null){toggle.IsEnabled=false;toggle.ToolTip=state;}V.At(head,toggle,3);
            var caption=V.Text(L.T("На панели задач перетащите плеер за обложку или название. Щелчок по обложке откроет меню."),12,"Muted");
            caption.Margin=V.M(3,0);
            var card=V.Box(V.Stack(head,MusicTuning.Preview(),new MusicTuning(false),caption),"Card",10,16);
            Action<string> warn=detail=>SetStatus(detail,"Alert");
            card.Loaded+=(s,e)=>MusicLook.SaveError+=warn;card.Unloaded+=(s,e)=>MusicLook.SaveError-=warn;
            card.Margin=V.M(0,10);body.Children.Add(card);
        }
    }
}

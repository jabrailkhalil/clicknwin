using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        void Home(){
            crumb.Text=L.T("Главная");
            if(Newer(availableRelease))DrawSelfUpdate();
            var lead=V.Grid(-1,0);lead.Margin=new Thickness(20,16,16,16);
            var title=V.Text(L.T("Базовая настройка"),20,"Ink",true);
            var explain=V.Text(L.S("Настройте Проводник и подсказки Windows, выберите браузер и приложения.","Configure Explorer and Windows tips, choose a browser and apps.","配置资源管理器和 Windows 提示，选择浏览器与应用。"),13,"Muted");
            explain.Margin=new Thickness(0,4,0,13);explain.MaxWidth=440;explain.HorizontalAlignment=HorizontalAlignment.Left;
            var basic=V.Btn(L.S("Выбрать настройки","Review setup","选择设置"),()=>Review(SetupSet.Basic),true);
            basic.ToolTip=L.S("Проверьте список перед применением","Review each change before applying","应用前逐项检查");V.Name(basic,"home-basic",L.T("Базовая настройка"));
            basic.HorizontalAlignment=HorizontalAlignment.Left;
            V.At(lead,V.Stack(title,explain,basic));
            var art=HeaderArt();V.At(lead,art,1);
            lead.SizeChanged+=(s,e)=>art.Visibility=e.NewSize.Width>515?Visibility.Visible:Visibility.Collapsed;
            var start=V.Box(lead,"Selected",14);start.Margin=V.M(0,16);body.Children.Add(start);
            var h=V.Text(L.S("Наборы настроек","Setup profiles","设置方案"),15,"Ink",true);h.Margin=V.M(0,8);body.Children.Add(h);
            var cards=V.Grid(-1,10,-1);V.Rows(cards,0,10,0);
            Action<int,string,string,string,string,string,Action> add=(n,id,label,detail,glyph,color,action)=>{
                var tile=V.Grid(43,-1,18);tile.Margin=new Thickness(12,13,10,13);
                var icon=V.IconTile(glyph,color,33);icon.HorizontalAlignment=HorizontalAlignment.Left;V.At(tile,icon);
                var note=V.Text(detail,12,"Muted");note.Margin=V.M(3,0);
                V.At(tile,V.Stack(V.Text(label,14,"Ink",true),note),1);
                V.At(tile,V.Icon("\uE76C",12),2);
                var click=V.Flat(tile,action,label);click.ToolTip=detail;V.Name(click,"home-"+id,label);
                var card=V.Box(click,"Card",11);card.MinHeight=79;V.At(cards,card,(n%2)*2,(n/2)*2);
            };
            add(0,"work",L.T("Работа с файлами"),L.S("Расширения, пути и QuickLook","Extensions, paths and QuickLook","扩展名、路径和 QuickLook"),"\uE8B7","#FFBA4C",()=>Review(SetupSet.Work));
            add(1,"night",L.T("Тёмное оформление"),L.S("Окна, панель задач и меню «Пуск»","Windows, taskbar and Start","窗口、任务栏和开始菜单"),"\uE708","#BD95FA",()=>Review(SetupSet.Night));
            add(2,"author",L.T("Программы автора"),"Click’n’Translate  ·  Softbeam","\uE735","#41C7AB",()=>Review(SetupSet.Author));
            add(3,"custom",L.T("Мой набор"),File.Exists(SetupSet.Mine)?L.S("Открыть, изменить или экспортировать","Edit or export your setup","编辑或导出方案"):
                L.S("Соберите свой список действий","Choose your own actions","创建自己的操作列表"),"\uE710","#60C4FE",
                ()=>Review(File.Exists(SetupSet.Mine)?SetupSet.Load(SetupSet.Mine):SetupSet.Empty,true));
            cards.Margin=V.M(0,10);body.Children.Add(cards);
            var custom=new StackPanel();
            var import=V.Grid(-1,0,0);import.Margin=new Thickness(16,10,16,10);
            V.At(import,V.Text(L.T("Загрузить набор"),13,"Muted"));
            var file=V.Btn(L.T("Из файла"),()=>{
                string path=FileChoice(L.T("Набор Click’n’Win или список программ"),L.T("Набор JSON|*.json"));
                if(path!=null)Review(SetupSet.Load(path));
            });
            V.Name(file,"home-file",L.T("Загрузить набор из файла JSON"));V.At(import,file,1);
            var github=V.Btn(L.T("С GitHub"),FromGitHub);github.Margin=new Thickness(7,0,0,0);
            V.Name(github,"home-github",L.T("Загрузить набор по ссылке на GitHub"));V.At(import,github,2);
            custom.Children.Add(import);TransferBar(custom);
            var own=V.Box(custom);own.Margin=V.M(0,14);body.Children.Add(own);
            var guide=new StackPanel();
            foreach(var item in new[]{
                new[]{L.T("Программы"),L.T("Установка и запуск приложений. В меню «…» можно сменить путь и посмотреть доступные версии.")},
                new[]{L.T("Очистка"),L.T("Отметьте кэш и временные файлы. Кнопка «Очистить» сразу удалит выбранное без корзины.")},
                new[]{L.T("Оформление"),L.T("Цвета папок, ярлыки, Проводник, рабочий стол и прозрачность панели задач.")},
                new[]{L.T("Контекстное меню"),L.T("Команды по правому щелчку на файлах и папках.")},
                new[]{L.T("Оптимизация"),L.T("Питание, уведомления и параметры Windows.")},
                new[]{L.T("Драйверы"),L.T("Поиск, экспорт и установка драйверов устройств.")},
                new[]{L.T("Компоненты"),L.T("Библиотеки для приложений и игр, встроенные пакеты Windows.")},
                new[]{L.T("Утилиты"),L.T("Проверка дисков и устройств, история сбоев и обновлений, восстановление системы и таймер выключения.")},
                new[]{L.T("Автозагрузка"),L.T("Включайте и отключайте запуск программ при входе в Windows.")},
                new[]{L.T("Журнал действий"),L.T("Результаты операций и объяснения ошибок.")},
                new[]{L.T("Об устройстве"),L.T("Сведения о компьютере, версии Windows и оборудовании.")}
            })InformationRow(guide,item[0],item[1]);
            var pad=V.Box(guide,"Card",8,15,false);
            Fold("help",L.T("Как пользоваться Click’n’Win"),L.T("Галочки отмечают выбор перед применением. Переключатели срабатывают сразу."),pad);
        }
        static FrameworkElement HeaderArt(){
            var canvas=new Canvas{Width=153,Height=101,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center};
            Action<FrameworkElement,int,int> place=(el,x,y)=>{Canvas.SetLeft(el,x);Canvas.SetTop(el,y);canvas.Children.Add(el);};
            var back=V.Box(null,"Card",10,0,false);back.Width=111;back.Height=76;back.Opacity=.52;place(back,32,1);
            var middle=V.Box(null,"Card",10,0,false);middle.Width=111;middle.Height=76;middle.Opacity=.80;place(middle,22,10);
            var stack=new StackPanel{Margin=new Thickness(11,10,11,0)};
            for(int i=0;i<3;i++){
                var row=V.Grid(-1,24);row.Margin=V.M(0,9);
                var line=V.Box(null,i==0?"Accent":"Muted",2,0,false);line.Width=44-i*5;line.Height=4;line.Opacity=.68;line.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,line);
                var knob=V.Box(null,i==1?"Card":"OnAccent",5,0,false);knob.Width=8;knob.Height=8;knob.HorizontalAlignment=i==1?HorizontalAlignment.Left:HorizontalAlignment.Right;
                var rail=V.Box(knob,i==1?"Muted":"Accent",8,3,false);V.At(row,rail,1);stack.Children.Add(row);
            }
            var front=V.Box(stack,"Card",11);front.Height=81;front.Width=111;place(front,11,19);
            return canvas;
        }
    }
}

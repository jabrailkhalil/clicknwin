using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        void Home(){
            crumb.Text=L.T("Главная");
            if(Newer(availableRelease))DrawSelfUpdate();
            var lead=V.Grid(0,-1,0);lead.Margin=new Thickness(12,10,16,10);
            var welcome=ActivityArt.Welcome();welcome.Margin=new Thickness(0,0,12,0);V.At(lead,welcome);
            var title=V.Text(Platform.Windows.IsWindows10?L.T("Настройки для Windows 10"):L.T("Базовая настройка"),17,"Ink",true);
            var explain=V.Text(Platform.Windows.IsWindows10?
                L.T("Показываем только совместимые настройки. Выберите параметры Проводника и программы для установки."):
                L.S("Настройте Проводник и подсказки Windows, выберите браузер и приложения.","Configure Explorer and Windows tips, choose a browser and apps.","配置资源管理器和 Windows 提示，选择浏览器与应用。"),13,"Muted");
            explain.Margin=V.M(4,0);explain.MaxWidth=360;explain.HorizontalAlignment=HorizontalAlignment.Left;
            var basic=V.Btn(L.S("Выбрать настройки","Review setup","选择设置"),()=>Review(SetupSet.Basic),true);
            basic.ToolTip=L.S("Проверьте список перед применением","Review each change before applying","应用前逐项检查");V.Name(basic,"home-basic",L.T("Базовая настройка"));
            basic.VerticalAlignment=VerticalAlignment.Center;basic.Margin=new Thickness(18,0,0,0);
            var intro=V.Stack(title,explain);intro.VerticalAlignment=VerticalAlignment.Center;
            V.At(lead,intro,1);V.At(lead,basic,2);
            var banner=new Grid();
            var glow=V.Box(null,"Selected",9,0,false);glow.IsHitTestVisible=false;
            glow.OpacityMask=new LinearGradientBrush(Color.FromArgb(155,0,0,0),Colors.Transparent,
                new Point(0,.5),new Point(.75,.5));
            banner.Children.Add(glow);banner.Children.Add(lead);
            var start=V.Box(banner);start.Margin=V.M(0,18);body.Children.Add(start);
            var h=V.Text(L.S("Наборы настроек","Setup profiles","设置方案"),15,"Ink",true);h.Margin=V.M(0,8);body.Children.Add(h);
            var cards=V.Grid(-1,10,-1);V.Rows(cards,0,10,0);
            Action<int,string,string,string,string,Action> add=(n,id,label,detail,asset,action)=>{
                var tile=V.Grid(40,-1);tile.Margin=new Thickness(13,11,12,11);
                var icon=V.Fluent(asset,28);icon.HorizontalAlignment=HorizontalAlignment.Left;V.At(tile,icon);
                var note=V.Text(detail,12,"Muted");note.Margin=V.M(2,0);
                var text=V.Stack(V.Text(label,14,"Ink",true),note);text.VerticalAlignment=VerticalAlignment.Center;
                V.At(tile,text,1);
                var click=V.Flat(tile,action,label);V.Name(click,"home-"+id,label);
                System.Windows.Automation.AutomationProperties.SetHelpText(click,detail);
                click.MinHeight=68;click.SetResourceReference(Control.BackgroundProperty,"Card");
                click.BorderThickness=new Thickness(1);click.SetResourceReference(Control.BorderBrushProperty,"Line");
                V.At(cards,click,(n%2)*2,(n/2)*2);
            };
            add(0,"work",L.T("Работа с файлами"),L.S("Расширения, пути и QuickLook","Extensions, paths and QuickLook","扩展名、路径和 QuickLook"),"file",()=>Review(SetupSet.Work));
            add(1,"night",L.T("Тёмное оформление"),L.S("Окна, панель задач и меню «Пуск»","Windows, taskbar and Start","窗口、任务栏和开始菜单"),"color",()=>Review(SetupSet.Night));
            add(2,"author",L.T("Программы автора"),"Click’n’Translate · Softbeam","person",()=>Review(SetupSet.Author));
            add(3,"custom",L.T("Мой набор"),File.Exists(SetupSet.Mine)?L.S("Открыть, изменить или экспортировать","Edit or export your setup","编辑或导出方案"):
                L.T("Список настроек и программ для установки"),"list",
                ()=>Review(File.Exists(SetupSet.Mine)?SetupSet.Load(SetupSet.Mine):SetupSet.Empty,true));
            cards.Margin=V.M(0,18);body.Children.Add(cards);
            var custom=new StackPanel();
            var import=V.Grid(-1,0,0);import.Margin=new Thickness(16,10,16,10);
            V.At(import,V.Text(L.T("Загрузить набор"),14,"Ink",true));
            var file=V.Btn(L.T("Из файла"),()=>{
                string path=FileChoice(L.T("Набор Click’n’Win или список программ"),L.T("Набор JSON|*.json"));
                if(path!=null)Review(SetupSet.Load(path));
            });
            V.Name(file,"home-file",L.T("Загрузить набор из файла JSON"));V.At(import,file,1);
            var github=V.Btn(L.T("С GitHub"),FromGitHub);github.Margin=new Thickness(7,0,0,0);
            V.Name(github,"home-github",L.T("Загрузить набор по ссылке на GitHub"));V.At(import,github,2);
            custom.Children.Add(import);TransferBar(custom);
            body.Children.Add(V.Box(custom));
        }
        void HomeGuide(){
            var sheet=new Sheet(this,L.T("Как пользоваться Click’n’Win"),null,true);
            var intro=V.Grid(76,-1);intro.Margin=V.M(0,12);
            V.At(intro,ActivityArt.Create(false));V.At(intro,V.Text(GuideText("home"),14),1);sheet.Body.Children.Add(intro);
            foreach(var item in new[]{
                new[]{"tray",StoreTitle,L.S("Устанавливайте и обновляйте приложения. Чтобы найти файлы, откройте Search в подборке.","Install and update apps. To find files, open Search in Featured.","安装和更新应用。要查找文件，请在精选中打开 Search。")},
                new[]{"uninstall",RemovalTitle,L.S("Удалите приложение, проверьте его папки и записи реестра.","Uninstall an app and review leftover files and registry keys.","卸载应用后检查残留文件和注册表。")},
                new[]{"space","FreeSpace",L.S("Найдите крупные папки на диске. Меню сектора открывается правой кнопкой.","Find large folders. Right-click a sector to see its actions.","查找大文件夹，右键单击扇区查看操作。")},
                new[]{"clean",L.T("Очистка"),L.S("Выберите кэш для очистки. Удаление из «Загрузок» и очистку корзины нужно подтвердить отдельно.","Select the caches to clear. Downloads and the Recycle Bin require separate confirmation.","选择要清理的缓存。清理下载文件夹和回收站时需要另行确认。")},
                new[]{"appearance",L.T("Оформление"),L.T("Цвета папок, ярлыки, Проводник, рабочий стол и прозрачность панели задач.")},
                new[]{"menu",L.T("Контекстное меню"),L.T("Команды по правому щелчку на файлах и папках.")},
                new[]{"system",L.T("Оптимизация"),L.T("Питание, уведомления и параметры Windows.")},
                new[]{"drivers",L.T("Драйверы"),L.T("Поиск, экспорт и установка драйверов устройств.")},
                new[]{"apps",L.T("Компоненты"),L.T("Библиотеки для приложений и игр, встроенные пакеты Windows.")},
                new[]{"tools",L.T("Утилиты"),L.T("Проверка дисков и устройств, история сбоев и обновлений, восстановление системы и таймер выключения.")},
                new[]{"startup",L.T("Автозагрузка"),L.T("Включайте и отключайте запуск программ при входе в Windows.")},
                new[]{"journal",L.T("Журнал действий"),L.T("Результаты операций и объяснения ошибок.")},
                new[]{"device",L.T("Об устройстве"),L.T("Сведения о компьютере, версии Windows и оборудовании.")}
            }){
                string id=item[0],label=item[1],description=item[2];
                var row=V.Grid(-.43,16,-1);row.Margin=new Thickness(5,10,14,10);
                V.At(row,V.Text(label,14,"Accent",true));V.At(row,V.Text(description,13,"Muted"),2);
                var button=V.Flat(row,()=>{sheet.Close();Go(id);},label);
                V.Name(button,"help-"+id,label);System.Windows.Automation.AutomationProperties.SetHelpText(button,description);
                sheet.Body.Children.Add(V.Rule());sheet.Body.Children.Add(button);
            }
            var close=sheet.ActionButton(L.T("Закрыть"),true,true);close.IsDefault=true;
            V.Name(close,"tips-close",L.T("Закрыть"));sheet.ShowDialog();
        }
    }
}

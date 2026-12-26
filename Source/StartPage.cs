using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        void Home(){
            crumb.Text="Главная";
            var panel=V.Grid(-1,-.38);panel.MinHeight=185;
            var background=new RadialGradientBrush{Center=new Point(.84,.5),GradientOrigin=new Point(.84,.5),RadiusX=.69,RadiusY=1.8};
            string[] colors=Skin.Dark?new[]{"#264D87","#18345D","#122441"}:new[]{"#B1DEFF","#DDEFFF","#EEF6FF"};
            for(int i=0;i<colors.Length;i++)background.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(colors[i]),i*.5));
            var banner=V.Box(panel,"Card",12,0,false);banner.Background=background;banner.Margin=V.M(0,14);
            var art=Brand.Mark(128);art.IsHitTestVisible=false;
            V.At(panel,art,1);
            panel.SizeChanged+=(s,e)=>{
                var room=e.NewSize.Width;
                bool wide=room>=560;
                panel.ColumnDefinitions[1].Width=wide?new GridLength(.38,GridUnitType.Star):new GridLength(0);
                art.Visibility=wide?Visibility.Visible:Visibility.Collapsed;
                art.Width=art.Height=Math.Max(88,Math.Min(132,room*.175));
            };
            var title=V.Text("Настройте Windows под себя",24,"Ink",true);
            title.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
            var description=V.Text("Выберите настройки Проводника, оформление и программы. Перед применением вы сможете проверить каждый пункт.",14);
            description.Margin=V.M(7,18);description.MaxWidth=430;description.HorizontalAlignment=HorizontalAlignment.Left;
            var start=V.Btn("Базовая настройка",()=>Review(SetupSet.Basic),true);
            start.HorizontalAlignment=HorizontalAlignment.Left;start.Padding=new Thickness(19,8,19,8);
            start.ToolTip="Выбрать настройки и программы. Изменения начнутся после нажатия «Применить».";
            V.Name(start,"home-basic","Выбрать базовые настройки");
            var content=V.Stack(title,description,start);content.Margin=new Thickness(24,22,18,22);
            content.HorizontalAlignment=HorizontalAlignment.Left;content.MaxWidth=490;content.VerticalAlignment=VerticalAlignment.Center;
            V.At(panel,content);body.Children.Add(banner);
            Subhead("Готовые наборы");
            var list=new StackPanel();
            AddSet(list,"work","Работа с файлами","Расширения, скрытые файлы, копирование пути, Everything и QuickLook.","\uE8B7","#5AC6FF",()=>Review(SetupSet.Work));
            AddSet(list,"night","Тёмное оформление","Тёмные цвета для окон приложений, панели задач и меню «Пуск».","\uE708","#BD95FA",()=>Review(SetupSet.Night));
            AddSet(list,"author","Программы автора","Click'n'Translate для перевода и Softbeam для освещения во время видеозвонков.","\uE735","#F0B039",()=>Review(SetupSet.Author));
            bool saved=File.Exists(SetupSet.Mine);
            AddSet(list,"custom","Мой набор",saved?"Сохранён на этом компьютере. Откройте для изменения или экспорта.":"Соберите свои настройки и программы для этого или другого компьютера.","\uE713","#48CEA4",
                ()=>Review(File.Exists(SetupSet.Mine)?SetupSet.Load(SetupSet.Mine):SetupSet.Empty,true));
            var card=V.Box(list);card.Margin=V.M(0,10);body.Children.Add(card);
            var import=V.Grid(-1,0,0);import.Margin=V.M(0,13);V.At(import,V.Text("Загрузить набор",14,"Ink",true));
            var file=V.Btn("Из файла",()=>{
                string path=FileChoice("Набор Click'n'Win или список программ","Набор JSON|*.json");
                if(path!=null)Review(SetupSet.Load(path));
            });
            V.Name(file,"home-file","Загрузить набор из файла JSON");V.At(import,file,1);
            var github=V.Btn("С GitHub",FromGitHub);github.Margin=new Thickness(7,0,0,0);
            V.Name(github,"home-github","Загрузить набор по ссылке на GitHub");V.At(import,github,2);body.Children.Add(import);
            var guide=new StackPanel();
            foreach(var item in new[]{
                new[]{"Программы","Установка и запуск приложений. В меню «…» можно сменить путь и посмотреть доступные версии."},
                new[]{"Очистка","Отметьте кэш и временные файлы. Кнопка «Очистить» сразу удалит выбранное без корзины."},
                new[]{"Оформление","Цвета папок, ярлыки, Проводник, рабочий стол и прозрачность панели задач."},
                new[]{"Контекстное меню","Команды по правому щелчку на файлах и папках."},
                new[]{"Оптимизация","Питание, уведомления и параметры Windows."},
                new[]{"Драйверы","Поиск, экспорт и установка драйверов устройств."},
                new[]{"Компоненты","Библиотеки для приложений и игр, встроенные пакеты Windows."},
                new[]{"Утилиты","Проверка дисков и устройств, история сбоев и обновлений, восстановление системы и таймер выключения."},
                new[]{"Автозагрузка","Включайте и отключайте запуск программ при входе в Windows."},
                new[]{"Журнал действий","Результаты операций и объяснения ошибок."},
                new[]{"Об устройстве","Сведения о компьютере, версии Windows и оборудовании."}
            })InformationRow(guide,item[0],item[1]);
            var pad=V.Box(guide,"Card",8,15,false);
            Fold("help","Как пользоваться Click'n'Win","Галочки отмечают выбор перед применением. Переключатели срабатывают сразу.",pad);
        }
        void AddSet(StackPanel parent,string id,string title,string hint,string glyph,string color,Action action){
            var row=V.Grid(51,-1,26);row.Margin=new Thickness(15,12,12,12);
            var icon=V.IconTile(glyph,color,37);icon.HorizontalAlignment=HorizontalAlignment.Left;V.At(row,icon);
            var detail=V.Text(hint,13,"Muted");detail.Margin=V.M(3,0);
            V.At(row,V.Stack(V.Text(title,15,"Ink",true),detail),1);V.At(row,V.Icon("\uE76C",14),2);
            var open=V.Flat(row,action,title);V.Name(open,"home-"+id,title);open.ToolTip=hint;
            if(parent.Children.Count!=0)parent.Children.Add(V.Rule());parent.Children.Add(open);
        }
    }
}

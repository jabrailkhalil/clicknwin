using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clicknwin {
    internal partial class Shell {
        // All artwork is drawn at the final WPF size, including at fractional DPI.
        sealed class HomeArt : FrameworkElement {
            readonly int mark;
            static readonly Geometry[] symbols={
                Geometry.Parse("M2.5,8 L2.5,5 Q2.5,3.8 4,3.8 L9,3.8 11.5,6.6 19.5,6.6 Q21.5,6.6 21.5,8.5 L21.5,17.8 Q21.5,20 19.5,20 L4.5,20 Q2.5,20 2.5,18 Z M2.5,10 L21.5,10"),
                Geometry.Parse("M20.7,14.4 A9.2,9.2 0 1 1 9.6,3.3 A8,8 0 0 0 20.7,14.4 Z M17,2.7 L17,8.3 M14.2,5.5 L19.8,5.5"),
                Geometry.Parse("M7.8,8 A4.2,4.2 0 1 0 16.2,8 A4.2,4.2 0 1 0 7.8,8 M4.3,20.2 C4.3,13 19.7,13 19.7,20.2"),
                Geometry.Parse("M3,6 L12.5,6 M17.5,6 L21,6 M12.5,6 A2.5,2.5 0 1 0 17.5,6 A2.5,2.5 0 1 0 12.5,6 M3,17 L6.5,17 M11.5,17 L21,17 M6.5,17 A2.5,2.5 0 1 0 11.5,17 A2.5,2.5 0 1 0 6.5,17")
            };
            static readonly Color[] night={Color.FromRgb(116,204,248),Color.FromRgb(191,169,252),Color.FromRgb(133,228,190),Color.FromRgb(247,188,121)};
            static readonly Color[] day={Color.FromRgb(14,103,156),Color.FromRgb(106,78,176),Color.FromRgb(10,118,92),Color.FromRgb(163,88,21)};

            internal HomeArt(int symbol=-1){
                mark=symbol;IsHitTestVisible=false;SnapsToDevicePixels=false;
                if(mark>=0){Width=Height=36;VerticalAlignment=VerticalAlignment.Center;}
                Loaded+=(s,e)=>{Skin.PaletteChanged+=InvalidateVisual;InvalidateVisual();};
                Unloaded+=(s,e)=>Skin.PaletteChanged-=InvalidateVisual;
            }
            static Color Fade(Color color,byte alpha){color.A=alpha;return color;}
            static void Star(DrawingContext dc,double x,double y,double size,Brush ink){
                var glint=new StreamGeometry();
                using(var p=glint.Open()){
                    p.BeginFigure(new Point(x-size,y),true,true);
                    p.QuadraticBezierTo(new Point(x,y),new Point(x,y-size*1.35),true,false);
                    p.QuadraticBezierTo(new Point(x,y),new Point(x+size,y),true,false);
                    p.QuadraticBezierTo(new Point(x,y),new Point(x,y+size*1.35),true,false);
                    p.QuadraticBezierTo(new Point(x,y),new Point(x-size,y),true,false);
                }
                dc.DrawGeometry(ink,null,glint);
            }
            protected override void OnRender(DrawingContext dc){
                double w=ActualWidth,h=ActualHeight;
                if(w<1||h<1)return;
                bool dark=Skin.Dark;
                if(mark>=0){
                    Color tone=(dark?night:day)[mark];
                    var stroke=new Pen(new SolidColorBrush(tone),1.75){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    dc.DrawRoundedRectangle(new SolidColorBrush(Fade(tone,(byte)(dark?29:22))),null,new Rect(0,0,w,h),10,10);
                    dc.PushTransform(new TranslateTransform((w-24)/2,(h-24)/2));
                    dc.DrawGeometry(null,stroke,symbols[mark]);dc.Pop();return;
                }
                if(SystemParameters.HighContrast)return;
                var bounds=new Rect(0,0,w,h);
                var edge=dark?Color.FromRgb(21,27,34):Color.FromRgb(229,246,249);
                var baseTone=dark?Color.FromRgb(25,28,32):Color.FromRgb(249,252,252);
                var mint=dark?Color.FromRgb(117,250,209):Color.FromRgb(45,180,158);
                var star=dark?Color.FromRgb(192,241,232):Color.FromRgb(44,139,145);
                var sky=new LinearGradientBrush(baseTone,edge,new Point(.18,0),new Point(1,.32));
                dc.PushClip(new RectangleGeometry(bounds,13,13));
                dc.DrawRectangle(sky,null,bounds);
                var glow=new RadialGradientBrush(Fade(mint,(byte)(dark?94:79)),Fade(mint,0)){
                    Center=new Point(.815,.63),GradientOrigin=new Point(.815,.63),RadiusX=.37,RadiusY=.75};
                dc.DrawRectangle(glow,null,bounds);
                // Leave the entire copy column clear on a compact window. Keep
                // the same stars while resizing, only varying the field width.
                double fieldLeft=Math.Min(.685,Math.Max(.515,411/w));
                var seed=new Random(2718);
                for(int i=0;i<53;i++){
                    double u=seed.NextDouble(),y=.045+seed.NextDouble()*.61;
                    if(u<.21875&&y>.25)continue;
                    double x=fieldLeft+u*(.995-fieldLeft);
                    double r=.35+seed.NextDouble()*.65;
                    dc.DrawEllipse(new SolidColorBrush(Fade(star,(byte)seed.Next(55,176))),null,new Point(w*x,h*y),r,r);
                }
                var shine=new SolidColorBrush(Fade(star,206));
                Star(dc,w*Math.Max(.595,fieldLeft+.015),h*.175,3.1,shine);
                Star(dc,w*Math.Max(.687,fieldLeft+.04),h*.42,4,shine);
                Star(dc,w*.943,h*.31,3.3,shine);Star(dc,w*.915,h*.12,1.9,shine);
                var center=new Point(.855*w,1.98*h);
                double rx=w*.55,ry=h*1.36;
                var surface=new LinearGradientBrush(dark?Color.FromRgb(29,63,61):Color.FromRgb(181,232,224),baseTone,
                    new Point(0,.62*h),new Point(0,h)){MappingMode=BrushMappingMode.Absolute};
                var rim=new LinearGradientBrush(Fade(mint,0),Fade(mint,28),new Point(.40*w,0),new Point(1.05*w,0)){MappingMode=BrushMappingMode.Absolute};
                rim.GradientStops.Add(new GradientStop(Fade(mint,210),.52));
                for(int i=3;i>0;i--)
                    dc.DrawEllipse(null,new Pen(new SolidColorBrush(Fade(mint,(byte)(6*i))),i*i*3),center,rx,ry);
                dc.DrawEllipse(surface,new Pen(rim,1.2),center,rx,ry);
                // Keep the text side quiet even with the longest translations.
                var veil=new LinearGradientBrush(baseTone,Fade(baseTone,0),new Point(.35,0),new Point(.685,0));
                dc.DrawRectangle(veil,null,bounds);dc.Pop();
            }
        }

        void Home(){
            crumb.Text=L.T("Главная");
            var home=new StackPanel();
            var banner=new Grid();banner.Children.Add(new HomeArt());
            var lead=V.Grid(-1,-.46);
            var welcome=ActivityArt.Welcome();V.At(lead,welcome,1);
            var title=V.Text(Platform.Windows.IsWindows10?L.T("Настройки для Windows 10"):L.T("Базовая настройка"),25,"Ink",true);
            var explain=V.Text(Platform.Windows.IsWindows10?
                L.T("Показываем только совместимые настройки. Выберите параметры Проводника и программы для установки."):
                L.S("Настройте Проводник и подсказки Windows, выберите браузер и приложения.","Configure Explorer and Windows tips, choose a browser and apps.","配置资源管理器和 Windows 提示，选择浏览器与应用。"),14,"Muted");
            explain.MaxWidth=380;explain.HorizontalAlignment=HorizontalAlignment.Left;
            string startLabel=L.S("Выбрать настройки","Review setup","选择设置");
            var basic=V.Btn(startLabel,()=>Review(SetupSet.Basic),true);
            basic.ToolTip=L.S("Проверьте список перед применением","Review each change before applying","应用前逐项检查");V.Name(basic,"home-basic",L.T("Базовая настройка"));
            var caption=V.Grid(-1,12,16);
            V.At(caption,V.Text(startLabel,13,"OnAccent",true));V.At(caption,V.Icon("\uE72A",14,"OnAccent"),2);
            basic.Content=caption;basic.HorizontalAlignment=HorizontalAlignment.Left;
            var intro=V.Stack(title,explain,basic);intro.VerticalAlignment=VerticalAlignment.Center;
            V.At(lead,intro);banner.Children.Add(lead);
            var start=V.Box(banner,"Card",14);home.Children.Add(start);
            var h=V.Text(L.S("Наборы настроек","Setup profiles","设置方案"),16,"Ink",true);home.Children.Add(h);
            var cards=V.Grid(-1,10,-1);V.Rows(cards,0,10,0);
            var tiles=new Grid[4];var buttons=new Button[4];
            Action<int,string,string,string,Action> add=(n,id,label,detail,action)=>{
                var tile=tiles[n]=V.Grid(48,-1,18);
                var icon=new HomeArt(n){HorizontalAlignment=HorizontalAlignment.Left};V.At(tile,icon);
                var note=V.Text(detail,12,"Muted");note.Margin=V.M(3,0);
                var text=V.Stack(V.Text(label,14,"Ink",true),note);text.VerticalAlignment=VerticalAlignment.Center;
                V.At(tile,text,1);
                V.At(tile,V.Icon("\uE76C",12,"Muted"),2);
                var click=buttons[n]=V.Flat(tile,action,label);V.Name(click,"home-"+id,label);
                System.Windows.Automation.AutomationProperties.SetHelpText(click,detail);
                click.SetResourceReference(Control.BackgroundProperty,"Card");
                click.BorderThickness=new Thickness(1);click.SetResourceReference(Control.BorderBrushProperty,"Line");
                V.At(cards,click,(n%2)*2,(n/2)*2);
            };
            add(0,"work",L.T("Работа с файлами"),L.S("Расширения, пути и QuickLook","Extensions, paths and QuickLook","扩展名、路径和 QuickLook"),()=>Review(SetupSet.Work));
            add(1,"night",L.T("Тёмное оформление"),L.S("Окна, панель задач и меню «Пуск»","Windows, taskbar and Start","窗口、任务栏和开始菜单"),()=>Review(SetupSet.Night));
            add(2,"author",L.T("Программы автора"),"Click’n’Translate · Softbeam",()=>Review(SetupSet.Author));
            add(3,"custom",L.T("Мой набор"),File.Exists(SetupSet.Mine)?L.S("Открыть, изменить или экспортировать","Edit or export your setup","编辑或导出方案"):
                L.T("Список настроек и программ для установки"),
                ()=>Review(File.Exists(SetupSet.Mine)?SetupSet.Load(SetupSet.Mine):SetupSet.Empty,true));
            home.Children.Add(cards);
            var custom=new StackPanel();
            var file=V.Btn(L.T("Из файла"),()=>{
                string path=FileChoice(L.T("Набор cliknwin или список программ"),L.T("Набор JSON|*.json"));
                if(path!=null)Review(SetupSet.Load(path));
            });
            V.Name(file,"home-file",L.T("Загрузить набор из файла JSON"));
            var github=V.Btn(L.T("С GitHub"),FromGitHub);
            V.Name(github,"home-github",L.T("Загрузить набор по ссылке на GitHub"));
            custom.Children.Add(new HomeActions(L.T("Загрузить набор"),file,github));TransferBar(custom);
            var transfer=V.Box(custom,"Card",11);transfer.Padding=new Thickness(15,6,15,7);
            home.Children.Add(transfer);
            // Build can replace the shell's ScrollViewer before Unloaded runs.
            var viewport=scroll;
            Action fit=()=>{
                bool narrow=viewport.ActualWidth>0&&viewport.ActualWidth<660;
                bool small=viewport.ActualHeight>0&&viewport.ActualHeight<550;
                int gap=small?8:15;
                start.Margin=V.M(0,gap);cards.Margin=V.M(0,gap);
                intro.Margin=new Thickness(narrow?16:24,small?11:16,6,small?12:17);
                explain.Margin=V.M(small?3:5,small?9:14);
                explain.FontSize=small?13:14;title.FontSize=narrow||small?21:25;
                basic.Padding=new Thickness(16,small?5:8,14,small?5:8);
                welcome.Width=narrow||small?125:164;welcome.Height=welcome.Width*208/192;
                welcome.Margin=new Thickness(0,-welcome.Height*.18,narrow?4:20,0);
                banner.MinHeight=small?132:166;
                h.Margin=V.M(0,small?5:9);
                for(int i=0;i<tiles.Length;i++){
                    buttons[i].MinHeight=small?60:74;
                    tiles[i].Margin=new Thickness(narrow?9:14,small?6:9,narrow?6:12,small?6:9);
                    tiles[i].ColumnDefinitions[0].Width=new GridLength(narrow?43:48);
                }
            };
            SizeChangedEventHandler resize=(s,e)=>fit();
            home.Loaded+=(s,e)=>{viewport.SizeChanged+=resize;fit();};
            home.Unloaded+=(s,e)=>viewport.SizeChanged-=resize;
            fit();body.Children.Add(home);
        }
        void HomeGuide(){
            var sheet=new Sheet(this,L.T("Как пользоваться cliknwin"),null,true);
            var intro=V.Grid(76,-1);intro.Margin=V.M(0,12);
            V.At(intro,ActivityArt.Create(false));V.At(intro,V.Text(GuideText("home"),14),1);sheet.Body.Children.Add(intro);
            foreach(var item in new[]{
                new[]{"tray",StoreTitle,L.S("Устанавливайте и обновляйте приложения. Чтобы найти файлы, откройте Search в подборке.","Install and update apps. To find files, open Search in Featured.","安装和更新应用。要查找文件，请在精选中打开 Search。")},
                new[]{"uninstall",RemovalTitle,L.S("Удалите приложение, проверьте его папки и записи реестра.","Uninstall an app and review leftover files and registry keys.","卸载应用后检查残留文件和注册表。")},
                new[]{"clean",L.T("Очистка"),L.S("Выберите кэш для очистки. Удаление из «Загрузок» и очистку корзины нужно подтвердить отдельно.","Select the caches to clear. Downloads and the Recycle Bin require separate confirmation.","选择要清理的缓存。清理下载文件夹和回收站时需要另行确认。")},
                new[]{"space","FreeSpace",L.S("Найдите крупные папки на диске. Меню сектора открывается правой кнопкой.","Find large folders. Right-click a sector to see its actions.","查找大文件夹，右键单击扇区查看操作。")},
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

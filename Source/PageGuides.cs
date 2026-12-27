using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal partial class Shell {
        static string GuideFile{get{return Path.Combine(Platform.UserStore,"page-tips.txt");}}
        readonly HashSet<string> visited=ReadGuideState();
        string guidePage;
        bool guideOpen;
        Border guideHost;
        Canvas guideLayer;

        void AddGuideLayer(Grid center){
            // Canvas measures to zero. A tip never moves the toolbar, the list, or the
            // scroll thumb. The purchase and progress bars have their own rows below it.
            guideHost=null;
            guideLayer=new Canvas();
            Panel.SetZIndex(guideLayer,25);
            Grid.SetRowSpan(guideLayer,2);
            V.At(center,guideLayer);
            guideLayer.SizeChanged+=(s,e)=>PlaceGuide();
        }
        void PlaceGuide(){
            if(guideHost==null||guideLayer.ActualWidth<=0)return;
            // Leave room for the checkboxes on the leading edge and the row actions
            // on the trailing edge, also in narrow windows and mirrored layouts.
            double width=guideLayer.ActualWidth;
            // Featured has an action button and a menu; Catalog only has two icons.
            double trailing=guidePage=="tray0"?204:guidePage=="tray1"?120:guidePage=="appearance"?242:170;
            double card=Math.Min(344,Math.Max(268,width-272));
            guideHost.Width=Math.Min(card,Math.Max(0,width-36));
            Canvas.SetLeft(guideHost,Math.Floor(Math.Max(18,width-guideHost.Width-trailing)));
            bool compact=guideLayer.ActualHeight<420;
            ((Grid)guideHost.Child).Margin=compact?new Thickness(12,3,6,8):new Thickness(12,6,6,12);
            Canvas.SetBottom(guideHost,compact?6:14);
        }
        static HashSet<string> ReadGuideState(){
            try{if(File.Exists(GuideFile)&&new FileInfo(GuideFile).Length<4096)return new HashSet<string>(File.ReadAllLines(GuideFile));}catch(IOException){}catch(UnauthorizedAccessException){}
            return new HashSet<string>();
        }
        void SaveGuideState(){
            try{Directory.CreateDirectory(Platform.UserStore);Platform.AtomicWrite(GuideFile,Encoding.UTF8.GetBytes(String.Join("\n",visited)));}
            catch(Exception e){SetStatus(e.Message);}
        }
        void DismissTip(){guideOpen=false;if(guideHost!=null)guideHost.Visibility=Visibility.Collapsed;}
        void ToggleGuide(){
            if(busy)return;
            if(guidePage=="home"){DismissTip();HomeGuide();return;}
            if(guideHost==null)return;
            guideOpen=!guideOpen;guideHost.Visibility=guideOpen?Visibility.Visible:Visibility.Collapsed;
        }
        void ShowGuide(string query){
            string key=query!=""?"query":page=="tray"?"tray"+programSection:page;
            // Asynchronous results can redraw the same page. Keep the existing tip
            // (including focus, its open menu and its transition) in that case.
            if(guidePage==key&&guideHost!=null)return;
            guideLayer.Children.Clear();
            guideHost=null;
            string label=GuideText(key);
            guideButton.Visibility=label==null?Visibility.Hidden:Visibility.Visible;
            string title=key=="home"?L.T("Как пользоваться Click’n’Win"):L.S("Подсказки по разделу","Page tips","页面提示");
            guideButton.ToolTip=title+" · F1";V.Name(guideButton,"page-help",title);

            if(label==null)return;
            if(guidePage!=key){
                guidePage=key;
                // One introduction for Programs. Switching tabs should leave filters and
                // selection controls usable immediately. Each tab still has its own F1 help.
                guideOpen=!visited.Contains("off")&&!visited.Contains(key)&&key!="query"&&key!="journal"
                    &&key!="tray2";
            }
            var line=V.Grid(25,-1,32,32);V.Rows(line,0,0);
            V.At(line,V.Icon("\uE946",15,"Accent"));
            V.At(line,V.Text(L.S("Как пользоваться","How it works","使用提示"),14,"Ink",true),1);
            var tip=V.Text(label,13);tip.Margin=new Thickness(3,0,9,0);V.At(line,tip,0,1);Grid.SetColumnSpan(tip,4);
            if(key=="apps"||key=="system"||key=="tools"){
                line.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                var demo=V.Grid(52,-1);demo.Margin=new Thickness(1,6,8,0);
                V.At(demo,new Viewbox{Height=38,Child=ActivityArt.Create(false)});
                V.At(demo,V.Text(L.S("Наведите на пункт, чтобы узнать, для чего он нужен.","Hover over an item to see what it does.","悬停在项目上查看用途。"),12,"Muted"),1);
                V.At(line,demo,0,2);Grid.SetColumnSpan(demo,4);
            }
            Button settings=null;
            settings=V.IconButton("\uE712",L.S("Настройки подсказок","Tip settings","提示设置"),()=>{
                var menu=SpaceView.Menu(settings);
                SpaceView.Command(menu,"tips-off",L.S("Больше не показывать подсказки","Don't show tips again","不再自动显示提示"),()=>{
                    visited.Add("off");SaveGuideState();DismissTip();
                });
                SpaceView.Command(menu,"tips-reset",L.S("Показывать снова во всех разделах","Show tips again on every page","重新显示所有页面提示"),()=>{
                    visited.Clear();SaveGuideState();guidePage=null;Render(true);
                });
                menu.IsOpen=true;
            });
            settings.Width=settings.Height=32;
            V.Name(settings,"tips-settings",(string)settings.ToolTip);V.At(line,settings,2);
            var close=V.IconButton("\uE711",L.S("Скрыть в этом разделе","Hide on this page","在此页面隐藏"),()=>{
                if(visited.Add(key))SaveGuideState();DismissTip();
            });
            close.Width=close.Height=32;
            V.Name(close,"tips-close",(string)close.ToolTip);V.At(line,close,3);
            var host=V.Box(line,"Card",12);
            host.SetResourceReference(Border.BorderBrushProperty,"Accent");
            if(!SystemParameters.HighContrast)host.Effect=new System.Windows.Media.Effects.DropShadowEffect{
                ShadowDepth=3,BlurRadius=13,Opacity=.22,Direction=270
            };
            host.Visibility=guideOpen?Visibility.Visible:Visibility.Collapsed;
            // Do not consume a first visit when Windows starts the hidden tray host.
            host.IsVisibleChanged+=(s,e)=>{if(host.IsVisible&&visited.Add(key))SaveGuideState();};
            host.IsVisibleChanged+=(s,e)=>{
                if(!host.IsVisible||!SystemParameters.ClientAreaAnimation)return;
                host.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(135)));
            };
            guideHost=host;PlaceGuide();guideLayer.Children.Add(host);
        }
        static string GuideText(string id){
            switch(id){
            case "home":return L.S("Установите программы в Store, освободите место в «Очистке» или настройте вид Windows в «Оформлении».","Get apps in Store, free up space in Cleanup or customize Windows in Appearance.","在 Store 安装应用，使用清理释放空间，或在外观中自定义 Windows。");
            case "tray0":return L.S("Здесь собраны приложения clickn.dev и популярные программы. Уже установленные можно сразу открыть.","Find clickn.dev apps and popular tools here. Open installed apps directly.","这里汇集了 clickn.dev 应用和热门工具。已安装的应用可以直接打开。");
            case "tray1":return L.S("Отметьте несколько программ, чтобы установить их вместе. Звезда сохраняет приложение в избранном.","Select multiple apps to install them together. Use the star to save a favorite.","勾选多个应用即可一起安装。点击星号将应用加入收藏。");
            case "tray2":return L.S("«Обновить» сразу запускает установку новой версии. Сохраните работу, программа может закрыться.","Update starts installing the new version immediately. Save your work first, as the app may close.","点击“更新”会立即开始安装新版本。应用可能会关闭，请先保存工作。");
            case "uninstall":return L.S("После удаления программы проверьте оставшиеся папки и записи реестра. Для очищенных записей сохранится копия.","After uninstalling an app, review leftover folders and registry entries. Removed entries are backed up.","卸载应用后，请检查残留文件夹和注册表项。清除的注册表项将备份。");
            case "clean":return L.S("Освободите место за счёт временных файлов и кэша программ. Загрузки и корзина очищаются только с вашего подтверждения.","Free space by clearing temporary files and app caches. Downloads and the Recycle Bin require your confirmation.","清理临时文件和应用缓存以释放空间。清理下载和回收站需要您的确认。");
            case "space":return L.S("Выберите диск или папку. Нажмите на сектор диаграммы, чтобы перейти глубже, или правой кнопкой, чтобы открыть меню.","Pick a drive or folder. Click a chart segment to explore it or right-click for actions.","选择磁盘或文件夹。点击图表分区深入浏览，右键查看操作。");
            case "appearance":return L.S("Здесь можно изменить значки папок, вид панели задач, цвет выделения и указатель мыши.","Change folder icons, the taskbar, the selection color and the mouse pointer.","更改文件夹图标、任务栏、选区颜色和鼠标指针。");
            case "menu":return L.S("Добавьте нужные команды в меню правой кнопки мыши. Они появятся при щелчке по файлу или папке в Проводнике.","Add commands to the menu that opens when you right-click a file or folder in File Explorer.","将常用命令添加到文件资源管理器中文件或文件夹的右键菜单。");
            case "system":return L.S("Выберите нужные изменения. Перед применением проверьте, как они повлияют на питание и поведение Windows.","Review how your choices affect power and Windows behavior before applying them.","应用前请先查看所选更改对电源和系统行为的影响。");
            case "drivers":return L.S("Посмотрите, какие драйверы установлены. Экспорт сохранит копии драйверов для повторной установки Windows.","See which drivers are installed. Export copies to use when reinstalling Windows.","查看已安装的驱动程序。导出副本以便重装 Windows 后使用。");
            case "apps":return L.S("Выберите компоненты, нужные вашим играм и программам. Установка может потребовать прав администратора.","Choose components required by your games and apps. Installation may need administrator access.","选择游戏和应用需要的组件。安装可能需要管理员权限。");
            case "tools":return L.S("Выберите инструмент. Для переименования сначала проверьте список новых имён. «Найти указатель» включает системную подсветку по нажатию Ctrl.","Choose a tool. Review the new names before renaming files. Locate pointer enables Windows’ pointer highlight when you press Ctrl.","先选择工具。批量重命名前请检查新名称。开启定位指针后，按 Ctrl 可显示指针位置。");
            case "startup":return L.S("Эти программы могут открываться при входе в Windows. Выключите автозапуск, чтобы открывать программу только вручную.","These apps can start when you sign in to Windows. Turn off startup to open an app manually instead.","这些应用可在登录 Windows 时启动。关闭自启动后，您仍可手动打开应用。");
            case "journal":return L.S("Проверьте результаты последних действий. Если операция не удалась, здесь будет сообщение об ошибке.","Review recent actions and see details about any errors.","查看最近操作的结果和错误详情。");
            case "device":return L.S("Сверьте характеристики компьютера и версию Windows. Нажмите F5, чтобы обновить данные.","Check your hardware and Windows version. Press F5 to refresh.","查看硬件和 Windows 版本，按 F5 刷新。");
            case "packages":return L.S("Проверьте список пакетов Windows. Перед удалением убедитесь, что приложение вам больше не нужно.","Review Windows packages. Only remove apps you no longer need.","查看 Windows 软件包，仅移除不再需要的应用。");
            case "query":return L.S("Здесь можно найти настройку или программу. Для поиска документов откройте Search в Store.","Find settings and apps here. For documents, open Search from Store.","在此查找设置和应用。查找文档请从 Store 打开 Search。");
            default:return null;
            }
        }
    }
}

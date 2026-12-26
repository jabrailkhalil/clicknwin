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
        static HashSet<string> ReadGuideState(){
            try{if(File.Exists(GuideFile)&&new FileInfo(GuideFile).Length<4096)return new HashSet<string>(File.ReadAllLines(GuideFile));}catch(IOException){}catch(UnauthorizedAccessException){}
            return new HashSet<string>();
        }
        void SaveGuideState(){
            try{Directory.CreateDirectory(Platform.UserStore);Platform.AtomicWrite(GuideFile,Encoding.UTF8.GetBytes(String.Join("\n",visited)));}
            catch(Exception e){SetStatus(e.Message);}
        }
        void ToggleGuide(){
            if(guideHost==null||busy)return;
            guideOpen=!guideOpen;guideHost.Visibility=guideOpen?Visibility.Visible:Visibility.Collapsed;
        }
        void ShowGuide(string query){
            guideHost=null;
            string key=query!=""?"query":page=="tray"?"tray"+programSection:page;
            string label=GuideText(key);
            guideButton.Visibility=label==null?Visibility.Hidden:Visibility.Visible;
            if(label==null)return;
            if(guidePage!=key){
                guidePage=key;
                guideOpen=!visited.Contains("off")&&!visited.Contains(key)&&key!="query";
            }
            var line=V.Grid(27,-1,36,36);line.Margin=new Thickness(9,6,5,6);
            V.At(line,V.Icon("\uE946",15,"Accent"));
            var tip=V.Text(label,13);tip.Margin=new Thickness(4,1,6,1);V.At(line,tip,1);
            Button settings=null;
            settings=V.IconButton("\uE712",L.S("Настройки подсказок","Tip settings","提示设置"),()=>{
                var menu=SpaceView.Menu(settings);
                SpaceView.Command(menu,"tips-off",L.S("Больше не показывать подсказки","Don't show tips again","不再自动显示提示"),()=>{
                    visited.Add("off");SaveGuideState();if(guideOpen)ToggleGuide();
                });
                SpaceView.Command(menu,"tips-reset",L.S("Показывать снова во всех разделах","Show tips again on every page","重新显示所有页面提示"),()=>{
                    visited.Clear();SaveGuideState();guidePage=null;Render(true);
                });
                menu.IsOpen=true;
            });
            V.Name(settings,"tips-settings",(string)settings.ToolTip);V.At(line,settings,2);
            var close=V.IconButton("\uE711",L.S("Скрыть в этом разделе","Hide on this page","在此页面隐藏"),()=>{
                if(visited.Add(key))SaveGuideState();if(guideOpen)ToggleGuide();
            });
            V.Name(close,"tips-close",(string)close.ToolTip);V.At(line,close,3);
            var host=V.Box(line,"Selected",9,0,false);host.Margin=V.M(0,10);
            host.Visibility=guideOpen?Visibility.Visible:Visibility.Collapsed;
            // Do not consume a first visit when Windows starts the hidden tray host.
            host.IsVisibleChanged+=(s,e)=>{if(host.IsVisible&&key!="uninstall"&&visited.Add(key))SaveGuideState();};
            guideHost=host;shelf.Children.Add(host);
        }
        static string GuideText(string id){
            switch(id){
            case "home":return L.S("Выберите раздел слева или найдите настройку через Ctrl+K. Кнопка «?» вернёт подсказку на любой странице.","Choose a page or use Ctrl+K to find a setting. Use ? to bring back tips.","选择左侧页面或按 Ctrl+K 搜索设置。点击 ? 可重新查看提示。");
            case "tray0":return L.S("Здесь можно открыть программу или выбрать несколько для установки. Больше программ в каталоге.","Open installed apps or tick new ones to install together. Browse the catalog for more.","直接打开已安装的应用，或勾选多个应用一起安装。更多应用请查看目录。");
            case "tray1":return L.S("Отмечайте приложения в разных категориях. Нажмите ⓘ, чтобы узнать тип установки.","Select apps across categories and press Install. Use the info button to check each installer type.","可跨类别勾选应用后点击安装。点击信息按钮查看安装类型。");
            case "tray2":return L.S("Здесь видны обновления, которые нашёл WinGet. Сравните версии и подтвердите обновление нужной программы.","Compare the versions found by WinGet and confirm updates individually.","比较 WinGet 找到的版本，逐个确认更新。");
            case "uninstall":return L.S("Наша цель — чтобы Windows дольше работала без переустановки. Лишние записи автозагрузки могут замедлять вход. После удаления проверим реестр и предложим очистку с резервной копией.","Our goal is to keep Windows running longer between reinstalls. Leftover startup entries can slow sign-in. After removal we check the registry and offer cleanup with a backup.","我们希望减少重装 Windows 的需要。多余的启动项可能拖慢登录。卸载后将检查注册表，并提供备份和清理选项。");
            case "clean":return L.S("Закройте приложения перед очисткой, чтобы освободить занятые файлы кэша.","Close apps before cleaning to release locked cache files.","清理前请关闭应用以释放被占用的缓存文件。");
            case "space":return L.S("Выберите диск или папку. Нажмите на сектор диаграммы, чтобы перейти глубже, или правой кнопкой, чтобы открыть меню.","Pick a drive or folder. Click a chart segment to explore it or right-click for actions.","选择磁盘或文件夹。点击图表分区深入浏览，右键查看操作。");
            case "find":return L.S("Введите часть имени, путь или маску, например *.pdf. Выберите диск, чтобы сузить поиск.","Enter part of a name, path or wildcard like *.pdf. Choose a drive to narrow the search.","输入名称、路径或通配符，如 *.pdf。选择磁盘可缩小范围。");
            case "appearance":return L.S("Выберите, что хотите настроить, от значков до курсора. Для некоторых изменений Windows попросит повторно войти в систему.","Choose an area to customize, from icons to cursors. Some changes take effect after signing in again.","选择要自定义的图标或光标等项目。部分更改需重新登录。");
            case "menu":return L.S("Выберите команды, которые хотите видеть при щелчке правой кнопкой в Проводнике.","Choose commands to show when you right-click in File Explorer.","选择文件资源管理器右键菜单中显示的命令。");
            case "system":return L.S("Выберите нужные изменения. Перед применением проверьте, как они повлияют на питание и поведение Windows.","Review how your choices affect power and Windows behavior before applying them.","应用前请先查看所选更改对电源和系统行为的影响。");
            case "drivers":return L.S("Перед обновлением или удалением драйверов экспортируйте их в отдельную папку.","Export drivers to a separate folder before updating or removing them.","更新或删除驱动前，建议先将其导出到单独的文件夹。");
            case "apps":return L.S("Выберите компоненты, нужные вашим играм и программам. Установка может потребовать прав администратора.","Choose components required by your games and apps. Installation may need administrator access.","选择游戏和应用需要的组件。安装可能需要管理员权限。");
            case "tools":return L.S("Откройте нужную утилиту. Перед системными изменениями здесь можно создать точку восстановления.","Open a tool or create a restore point before making system changes.","打开所需工具。更改系统前可先创建还原点。");
            case "startup":return L.S("Отключите ненужные программы при входе. Их можно будет запускать вручную.","Disable automatic launch for apps you prefer to open manually.","对希望手动打开的应用，请关闭自动启动。");
            case "journal":return L.S("Проверьте результаты последних действий. Если операция не удалась, здесь будет сообщение об ошибке.","Review recent actions and see details about any errors.","查看最近操作的结果和错误详情。");
            case "device":return L.S("Сверьте характеристики компьютера и версию Windows. Нажмите F5, чтобы обновить данные.","Check your hardware and Windows version. Press F5 to refresh.","查看硬件和 Windows 版本，按 F5 刷新。");
            case "packages":return L.S("Проверьте список пакетов Windows. Перед удалением убедитесь, что приложение вам больше не нужно.","Review Windows packages. Only remove apps you no longer need.","查看 Windows 软件包，仅移除不再需要的应用。");
            case "query":return L.S("Ищите по названию программы или настройки. Для документов откройте «Поиск файлов».","Search for apps and settings here. Use File search for documents.","在此查找应用和设置。查找文档请使用文件搜索。");
            default:return null;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Clicknwin {
    internal class Feature {
        public string Id,Section,Group,Target,Args;
        string title,detail,button,question;
        public string Title {get{return L.T(title);} set{title=value;}}
        public string Detail {get{return L.T(detail);} set{detail=value;}}
        public string Button {get{return L.T(button);} set{button=value;}}
        public string Question {get{return question==null?null:L.T(question).Replace("{app}",Title);} set{question=value;}}
        internal string SearchText {
            get {
                var titles=L.Keywords(title);
                string aliases="";
                switch(Id){
                    case "blue":aliases="синие папки синим цветом цветные иконки папок folder colors icons 蓝色文件夹";break;
                    case "hide-arrows":aliases="убрать стрелочки ярлыки убрать стрелку shortcut arrows 快捷方式箭头";break;
                    case "startup-list":aliases="автозапуск запуск со стартом windows перетаскивание перетащить ярлык в автозагрузку EXE LNK startup login drag drop 开机启动 拖放";break;
                    case "disk-space":aliases="freespace free space treesize tree size wiztree windirstat диаграмма chart 环形图 большие файлы размер папок место на диске что занимает место диски storage largest files directory space usage disk analyzer 磁盘空间 文件夹大小 大文件";break;
                    case "awake":aliases="awake sleep сон спящий режим 不休眠 保持唤醒";break;
                    case "batch-rename":aliases="rename PowerRename переименовать переименование 重命名";break;
                    case "clipboard-text":aliases="plain text Advanced Paste вставка буфер обмена форматирование переносы строк 剪贴板 纯文本";break;
                    case "mouse":aliases="find my mouse pointer acceleration курсор мышь точность указателя 鼠标 指针";break;
                }
                return titles+" "+titles.Replace(" ","")+" "+L.Keywords(detail)+" "+L.Keywords(Group)+" "+aliases;
            }
        }
        public Func<bool> Read;
        public Action<bool> Write;
        public bool Admin,Report;
        public int MinBuild;
        internal bool Available {get{return Platform.Windows.Supports(Id,MinBuild);}}
        internal void RequireAvailable(){
            if(!Available)throw new IOException(L.T("Недоступно в этой версии Windows"));
        }
        public bool IsLink {get{return Target!=null;}}
    }
    internal class Section {
        public string Id,Glyph,Color;
        string name,description;
        public string Name {get{return L.T(name);} set{name=value;}}
        public string Description {get{return L.T(description);} set{description=value;}}
        internal string SearchText {get{return L.Keywords(name);}}
        public Section(string id,string name,string glyph,string desc,string color){Id=id;Name=name;Glyph=glyph;Description=desc;Color=color;}
    }
    internal static class Catalog {
        internal static readonly Section[] Sections={
            new Section("appearance","Оформление","\uE771","Папки, панель задач и персонализация Windows.","#70ABFF"),
            new Section("menu","Контекстное меню","\uE8FD","Команды по правому клику и работа с файлами.","#C798ED"),
            new Section("space","FreeSpace","\uEDA2","Размеры папок, карта занятого места и самые большие файлы.","#54BBFF"),
            new Section("clean","Очистка","\uE74D","Временные файлы, системное хранилище и кэш.","#63CCAA"),
            new Section("system","Оптимизация","\uE9D9","Питание, параметры системы и обслуживание.","#FDAC80"),
            new Section("drivers","Драйверы","\uE950","Пакеты устройств, резервные копии и установка.","#E2C266"),
            new Section("apps","Компоненты","\uE71D","Установленные программы и компоненты Windows.","#99A2F8"),
            new Section("tools","Утилиты","\uE90F","Окна, диагностика и инструменты восстановления.","#71C4DD")};
        internal static readonly List<Feature> All=new List<Feature>();
        static string sec,group;
        static Feature Add(string id,string name,string desc,string button){
            var v=new Feature{Id=id,Section=sec,Group=group,Title=name,Detail=desc,Button=button};
            All.Add(v);return v;
        }
        static Feature Link(string id,string name,string desc,string target,string args=null){
            var v=Add(id,name,desc,target.StartsWith("https:")?"На сайт":"Открыть");v.Target=target;v.Args=args;return v;
        }
        static Feature Ms(string id,string name,string desc,string page){return Link(id,name,desc,"ms-settings:"+page);}
        static Feature Tool(string id,string name,string desc,string exe,string args=null){return Link(id,name,desc,Platform.SystemExe(exe),args);}
        static Feature Console(string id,string name,string desc,string btn,bool admin=true,string confirm=null){
            var v=Add(id,name,desc,btn);v.Admin=admin;v.Report=true;v.Question=confirm;return v;
        }
        static Feature Switch(string id,string name,string desc,Func<bool> read,Action<bool> write){
            var v=Add(id,name,desc,null);
            v.Read=()=>{v.RequireAvailable();return read();};
            v.Write=on=>{v.RequireAvailable();write(on);};
            return v;
        }
        static Feature Tweak(string id,string name,string detail,int build=0){
            var f=Switch(id,name,detail,()=>WinCleanSettings.Read(id),b=>WinCleanSettings.Write(id,b));
            f.Admin=WinCleanSettings.Admin(id);f.MinBuild=build;return f;
        }
        static void Install(string id,string name,string package){
            Packages.Online[id]=package;
            string detail;
            switch(id){
                case "driver-store":detail="Показывает версии драйверов и их размер. Удалять старые копии стоит только после проверки новой версии. Они нужны для отката.";break;
                case "webview":detail="Показывает веб-страницы внутри программ. Нужен, если приложение просит установить WebView2.";break;
                case "ffmpeg":detail="Преобразует видео и звук. Нужен для обработки медиафайлов через меню папки.";break;
                case "yt-dlp":detail="Скачивает видео по ссылке из командной строки. Для объединения звука и видео нужен FFmpeg.";break;
                case "powertoys":detail="Инструменты Microsoft для раскладки окон, выбора цвета с экрана и переназначения клавиш.";break;
                case "dns-jumper":detail="Сравнивает скорость DNS-серверов и позволяет сменить сервер для открытия сайтов.";break;
                default:detail=DirectInstall.Browser(id)?"Официальный установщик с проверкой подписи издателя.":"Фоновая установка через WinGet и проверка результата. Нужен интернет.";break;
            }
            Add(id,name,detail,"Установить").Question=
                "Установить {app} по условиям издателя? Уже установленный пакет будет пропущен.";
        }
        static Feature Reg(string id,string name,string desc,string path,string key,int on,int off,int fallback,string topic="ShellState"){
            return Switch(id,name,desc,()=>Platform.Dword(path,key,fallback)==on,enabled=>{
                Platform.SetDword(path,key,enabled?on:off);Platform.Notify(topic);
            });
        }
        static Feature EndTask(string path){
            var feature=Reg("endtask","Команда «Завершить задачу»","Команда в меню приложения на панели задач.",path,"TaskbarEndTask",1,0,0,"TraySettings");
            feature.MinBuild=22621;
            return feature;
        }
        internal static void Init(){
            if(All.Count!=0)return;
            sec="appearance";group="Проводник";
            Add("blue","Цвет значков папок","Выберите папки и цвет. Синий, мятный, сиреневый, розовый, янтарный или серый.","Настроить");
            Add("folder","Значок отдельной папки","Выберите каталог, чтобы сменить его значок или вернуть прежний.","Выбрать");
            Add("blue-view","Проверка значка папки","Показать крупный значок выбранной папки, полученный от Проводника.","Проверить");
            Switch("extensions","Расширения файлов","Полное имя файла, например фото.jpg.",()=>Platform.ShellFlag(2),b=>Platform.SetShellFlag(2,b));
            Switch("hidden","Скрытые файлы","Показывать обычные скрытые файлы и папки.",()=>Platform.ShellFlag(1),b=>Platform.SetShellFlag(1,b));
            Reg("pc","Начинать с «Этот компьютер»","Начальная страница нового окна Проводника.",Platform.Advanced,"LaunchTo",1,2,2);
            Switch("icons-only","Значки вместо эскизов","Показывать значки файлов вместо эскизов изображений и видео во всём Проводнике.",()=>ExplorerOptions.IconsOnly(),ExplorerOptions.SetIconsOnly);
            var arrows=Switch("hide-arrows","Скрыть стрелки ярлыков","Заменить стрелки прозрачным значком и проверить отрисовку ярлыка. Для всех пользователей, нужны права администратора.",ExplorerOptions.Hidden,ExplorerOptions.Arrows);
            arrows.Admin=true;
            Tool("folder-options","Параметры папок","Панель навигации, представления и поиск.","control.exe","folders");
            group="Навигация в Проводнике";
            Tweak("hide-onedrive","Скрыть OneDrive в Проводнике","Личный OneDrive в боковой панели. Файлы и синхронизация сохранятся. Может потребоваться повторный вход.");
            Switch("onedrive-login","Не запускать OneDrive при входе","Для личной записи OneDrive в автозагрузке. Текущий сеанс синхронизации продолжится.",StartupList.OneDriveOff,StartupList.SetOneDriveOff).Question="Синхронизация при следующем входе начнётся только после запуска OneDrive.";
            Tweak("hide-home","Скрыть «Главную»","Убрать пункт из боковой панели. Изменение видно после перезапуска Проводника.",22621);
            Tweak("hide-gallery","Скрыть «Галерею»","Убрать ссылку на галерею из боковой панели. Фотографии сохранятся.",22621);
            Tweak("hide-network","Скрыть «Сеть»","Скрыть пункт в дереве папок. Сетевые подключения сохранятся.");
            Tweak("recent-folders","Скрыть недавние файлы и частые папки","Убрать их с главной Проводника вместе с предложениями из облака. Закреплённые папки останутся.");
            Tweak("classic-bar","Классическая лента Проводника","Настройка WinClean для Windows 11. Новые сборки могут игнорировать её после перезапуска.",22000);
            Tweak("cache-size","Кэш значков Проводника","Задать лимит в 4096 значков. Перезапустите Проводник после применения. Поведение зависит от версии Windows.");
            Tweak("fast-folder","Общий шаблон папок","Отключить определение типа папок по содержимому и скрыть команды воспроизведения каталогов.");
            group="Цвет и рабочий стол";
            Reg("app-theme","Тёмная тема приложений","Цвет приложений Windows с поддержкой системной темы.",Platform.Personalize,"AppsUseLightTheme",0,1,1,"ImmersiveColorSet");
            Reg("shell-theme","Тёмная тема Windows","Цвет меню «Пуск» и панели задач.",Platform.Personalize,"SystemUsesLightTheme",0,1,1,"ImmersiveColorSet");
            Add("wallpaper","Обои рабочего стола","Применить локальное изображение JPG, PNG или BMP.","Выбрать файл");
            Tweak("quality","Полное качество JPEG-обоев","Качество импорта 100 %. После изменения примените обои заново.");
            Reg("shadow","Тени подписей рабочего стола","Изменение может потребовать нового входа в систему.",Platform.Advanced,"ListviewShadow",1,0,1);
            Ms("lockscreen","Экран блокировки","Фон и состояние приложений на экране блокировки.","lockscreen");
            Tweak("hide-lock","Сразу показывать экран входа","Скрыть заставку и камеру на экране блокировки. Пароль остаётся. Нужны права администратора.");
            group="Панель задач и Пуск";
            Switch("taskbar-separate","Отдельная кнопка для каждого окна","Не группировать окна приложений. На основной панели появятся подписи.",
                ()=>TaskbarChoices.Enabled(false),on=>TaskbarChoices.Apply(false,on));
            Switch("taskbar-small","Мелкие значки на панели задач","Всегда показывать маленькие кнопки. Размер значков меняет сама Windows.",
                ()=>TaskbarChoices.Enabled(true),on=>TaskbarChoices.Apply(true,on));
            Reg("seconds","Секунды на часах","Показывать секунды в области уведомлений.",Platform.Advanced,"ShowSecondsInSystemClock",1,0,0,"TraySettings");
            EndTask(Platform.Advanced+@"\TaskbarDeveloperSettings");
            Reg("taskview","Представление задач","Показывать кнопку переключения рабочих столов.",Platform.Advanced,"ShowTaskViewButton",1,0,1,"TraySettings");
            Tweak("taskbar-left","Кнопки панели задач слева","Сдвинуть «Пуск» и значки приложений к левому краю.",22000);
            Tweak("day","День недели в дате","Формат «пн, 21.12.26» для коротких дат Windows. При отключении вернётся исходный формат.");
            Tweak("hide-search","Скрыть поиск","Убрать кнопку поиска на панели задач. Сочетание Win + S продолжит работать.");
            Tweak("hide-widgets","Отключить мини-приложения","Для всех пользователей компьютера после перезапуска Проводника. Нужны права администратора.",22000);
            Tweak("hide-lang","Скрыть индикатор языка","Переключаться между раскладками по-прежнему можно с помощью Win + Пробел.");
            Tweak("settings-icon","Кнопка «Параметры» в «Пуске»","Добавить рядом с кнопкой питания. Сохранить остальные выбранные папки.",22000);
            Tweak("hide-recommended","Скрыть раздел «Рекомендуем»","Применить политику меню «Пуск» для текущего пользователя. Эффект зависит от редакции Windows.",22621);
            Tweak("start-suggestions","Скрыть советы в меню «Пуск»","Убрать предложения приложений и уведомления об учётной записи в «Пуске». Может потребоваться новый вход.",22621);
            Ms("taskbar","Элементы панели задач",Platform.Windows.IsWindows10?"Кнопки панели задач и значки в области уведомлений.":"Поиск, мини-приложения и область уведомлений.","taskbar");
            Ms("clock","Дата и время","Формат отображения и параметры часов.","dateandtime");
            Ms("start",Platform.Windows.IsWindows10?"Меню «Пуск»":"Рекомендации в «Пуске»",
                Platform.Windows.IsWindows10?"Настроить список приложений и плитки.":"Настроить рекомендации, закрепления и список приложений.","personalization-start");
            Ms("start-folders","Папки рядом с кнопкой питания","Значки параметров и личных каталогов в «Пуске».","personalization-start-places");

            sec="menu";group="Команды Проводника";
            Switch("context-folder","Изменить значок папки…","Выберите цвет и эмблему в контекстном меню папки.",()=>ContextMenu.Active(false),b=>ContextMenu.Set(false,b));
            Switch("context-path","Скопировать полный путь",Platform.Windows.IsWindows10?
                "Копировать путь к файлу или папке из меню правой кнопки мыши.":"Команда для файлов и папок в «Показать дополнительные параметры».",()=>ContextMenu.Active(true),b=>ContextMenu.Set(true,b));
            Tweak("classic-menu","Классическое контекстное меню","Запросить полное меню при правом клике. Нужен перезапуск Проводника. Зависит от сборки Windows.",22000);
            foreach(var item in ShellCommands.Titles){
                string verb=item.Key;
                string detail=verb=="picture"?"Для изображений. Сжатие, масштаб, палитра и конвертация через FFmpeg.":
                    verb=="media"?"Для видео и музыки. MP4, MKV, GIF, кадр и извлечение звука.":
                    verb=="youtube"?"Для фона папки. Вставить ссылку и сохранить ролик через yt-dlp и FFmpeg.":
                    verb=="sizes"?"Открыть FreeSpace из контекстного меню выбранной папки и сразу посчитать размеры.":
                    verb=="dupes"?"Для папок. Сравнить содержимое файлов, затем выбрать копии для корзины.":
                    verb=="lens"?"Для изображений. Выделить файл и открыть Google Картинки без автоматической загрузки.":
                    verb=="locked"?"Для файлов. Узнать, кто их использует, запросить закрытие окна или выбрать корзину.":
                    verb=="pack"?"Для папок, EXE и DLL. Сжатие Windows на NTFS с сохранением содержимого.":
                    verb=="jpg"?"Для изображений. Создать рядом новый JPEG с белым фоном.":
                    verb=="ico"?"Для изображений. Сохранить семь размеров значка в одном файле ICO.":
                    verb=="extract"?"Для папок. После подтверждения перенести содержимое на уровень выше без перезаписи файлов.":
                    verb=="restart"?"Для фона папки. Потребуется подтверждение перезапуска и обновления кэша.":
                    verb=="cmd"?"Для фона папки. Открыть cmd.exe в этом каталоге.":
                    verb=="clear"?"Для фона папки. Очистить текущий буфер без удаления истории.":"Для фона папки. Открыть regedit.exe.";
                Switch("menu-"+verb,item.Value,detail,()=>ShellCommands.Active(verb),b=>ShellCommands.Set(verb,b));
            }
            group="Файлы и мультимедиа";
            Add("files-media","Видео и звук","Изменить размер видео, извлечь звук или кадр. Понадобится FFmpeg.","Выбрать файл");
            Add("files-picture","Обработка изображений","Сжатие, изменение размера и формата в новом файле. Понадобится FFmpeg.","Выбрать файл");
            Add("files-youtube","Скачать с YouTube","Сохранить отдельное видео со звуком в MP4 через yt-dlp и FFmpeg.","Вставить ссылку");
            Add("files-lens","Поиск по картинке","Открыть Google Картинки и выделить нужный файл в Проводнике.","Выбрать файл");
            Add("files-locked","Закрыть программу или удалить файл","Запросить закрытие удерживающего окна или переместить файл в корзину.","Выбрать файл");
            Add("locks","Кто использует файл","Найти удерживающее файл приложение через Windows Restart Manager.","Выбрать файл").Report=true;
            group="Работа с окнами";
            Add("pin","Окно поверх других","Ctrl + Пробел оставляет активное окно поверх остальных. Нажмите ещё раз, чтобы снять закрепление.","Включить");
            group="Управление командами";
            Switch("shell-shift","Показывать команды только с Shift","Удерживайте Shift при правом клике. Применяется к командам Click’n’Win в классическом меню.",
                ()=>ShellCommands.Option("ShiftOnly"),b=>ShellCommands.SetOption("ShiftOnly",b));
            Switch("shell-top","Поместить команды вверху","При отключении команды Click’n’Win располагаются внизу классического меню.",
                ()=>ShellCommands.Option("AtTop"),b=>ShellCommands.SetOption("AtTop",b));
            Add("open-with","Меню «Открыть с помощью»","Скрыть или вернуть классические программы в общем списке Windows.","Изменить");
            Install("context-manager","Context Menu Manager","BluePointLilac.ContextMenuManager");
            All.Last().Detail="Редактор команд Проводника. WinGet или переносимая версия с GitHub.";
            All.Last().Question="Получить Context Menu Manager 3.3.3.1 через WinGet или напрямую с GitHub? Click’n’Win проверит файл перед открытием.";

            sec="space";group="FreeSpace";
            Add("disk-space","Анализ диска","Размеры папок, карта занятого места и самые большие файлы.","Открыть");
            sec="clean";group="Очистка по категориям";
            Add("cache-sweep","Кэш и временные файлы","Браузеры, программы, Steam, Epic Games, шейдеры, кэш графики и временные файлы.","Проверить");
            Add("native-clean","Системные файлы","Очистка диска Windows. Эскизы, файлы установки, доставка обновлений, дампы и отчёты.","Выбрать категории").Admin=true;
            Add("ram-clean","Оперативная память","Сократить рабочие наборы выбранных приложений. ОЗУ может заняться снова.","Выбрать приложения");
            group="Файлы и кэш";
            Add("files-dupes","Поиск дубликатов","Сравнить непустые файлы в папке и выбрать лишние копии. Подпапки не затрагиваются.","Выбрать папку");
            Add("files-pack","Сжатие папки программы","XPRESS4K, XPRESS8K или LZX. Проверка и отмена сжатия на NTFS.","Выбрать папку");
            Add("temp","Временные файлы","Найти .tmp и .temp старше семи дней. Перед удалением появятся список и размер.","Просканировать");
            Add("edge-cache","Загрузки обновлений Edge","Показать файлы из EdgeUpdate старше семи дней. Профиль браузера сохраняется.","Просканировать").Admin=true;
            Add("windows-cache","Загрузки Центра обновления","Проверить кэш SoftwareDistribution. Удаление доступно после просмотра списка.","Просканировать").Admin=true;
            Add("clean-settings","Параметры расширенной очистки","Выбрать категории в штатном мастере. Профиль Click’n’Win № 651.","Настроить").Admin=true;
            Add("clean-profile","Запуск расширенной очистки","Использовать сохранённый набор категорий на всех дисках.","Запустить").Admin=true;
            Tool("disk-clean","Очистка диска","Выбор категорий, включая эскизы и предыдущие установки Windows.","cleanmgr.exe");
            Ms("storage","Рекомендации по очистке","Посмотреть, сколько места Windows предлагает освободить.","storagerecommendations").MinBuild=22000;
            Ms("storage-auto","Контроль памяти","Задать график автоматической очистки и сроки хранения файлов.","storagepolicies").MinBuild=15063;
            Add("refresh","Кэш значков Проводника","Перезапустить Проводник и пересоздать кэш значков и эскизов.","Перезапустить").Question=
                "Сначала завершите операции с файлами. Панель задач ненадолго исчезнет, раскладка вкладок может измениться. Перезапустить Проводник?";
            Add("store-cache","Кэш Microsoft Store","Запустить штатный сброс кэша. В конце может открыться Магазин.","Сбросить").Question="Сбросить локальный кэш Microsoft Store?";
            group="Компоненты Windows";
            Console("analyze","Размер хранилища WinSxS","DISM подсчитает фактический размер хранилища и предложит очистку.","Анализ");
            Console("component-clean","Очистка WinSxS","Удалить замещённые версии компонентов штатной командой DISM.","Очистить",true,
                "Удалить замещённые компоненты Windows? Операция может занять несколько минут.");
            Console("compact-query","Состояние CompactOS","Проверить, сжаты ли системные файлы.","Проверить",false);
            Console("compact-on","Сжатие системных файлов","CompactOS уменьшает место, занимаемое Windows.","Сжать",true,"Включить сжатие системных файлов? Операция может занять продолжительное время.");
            Console("compact-off","Распаковка CompactOS","Вернуть обычное хранение системных файлов. Потребуется свободное место.","Распаковать",true,"Распаковать системные файлы Windows?");

            sec="system";group="Питание и хранилище";
            Add("power","Схема электропитания","Выбрать одну из схем, доступных на этом компьютере.","Выбрать");
            Console("ultimate","Максимальная производительность","Создать схему Windows из системного шаблона и сделать её активной.","Применить",true,"Включить максимальную производительность? Может увеличиться расход энергии.");
            Console("power-status","Режимы сна","Показать поддерживаемые состояния и причины ограничений.","Проверить",false);
            Console("hibernate-on","Включить гибернацию","Сохранение сеанса на диск при переходе в гибернацию.","Включить",true,"Разрешить Windows создать файл гибернации на системном диске?");
            Console("hibernate-off","Отключить гибернацию","Освободить место файла гибернации. Быстрый запуск тоже станет недоступен.","Отключить",true,"Отключить гибернацию и быстрый запуск на этом ПК?");
            Console("reserve-query","Зарезервированное хранилище","Узнать, резервирует ли Windows место для обновлений.","Проверить");
            Console("reserve-on","Включить резерв хранилища","Выделить место для обслуживания и обновления Windows.","Включить",true,"Включить зарезервированное хранилище?");
            Console("reserve-off","Отключить резерв хранилища","Изменить состояние резерва через DISM.","Отключить",true,"Отключить зарезервированное хранилище?");
            group="Таймеры при питании от сети";
            Switch("screen-ac","Не выключать экран при простое","Для активной схемы. Снятие галочки вернёт прежний таймер или 10 минут, если копии нет.",()=>IdleTimeout.Disabled(false),on=>IdleTimeout.Change(false,on)).Question="Экран будет работать дольше. Питание от батареи не меняется.";
            Switch("disk-ac","Не отключать диски при простое","Для активной схемы. Снятие галочки вернёт прежний таймер или 20 минут, если копии нет.",()=>IdleTimeout.Disabled(true),on=>IdleTimeout.Change(true,on)).Question="Расход энергии может вырасти. Питание от батареи не меняется.";
            group="Конфиденциальность и поиск";
            Tweak("web-search","Убрать Bing из поиска Windows","Отключить веб-подсказки. В некоторых сборках изменится и история запросов Проводника.",19041);
            Tweak("diagnostics-basic","Только обязательная диагностика","Windows будет отправлять обязательные данные без дополнительных сведений об использовании приложений. Для поддерживаемых редакций Pro и выше.",19041);
            Tweak("ad-id","Отключить рекламный идентификатор","Приложения не смогут использовать рекламный идентификатор этого профиля.");
            Tweak("recall-off","Отключить снимки Recall","Только для поддерживаемых ПК с Recall. Windows удалит прежние снимки.",26100).Question="Windows удалит сохранённые снимки Recall. Отмена политики не восстановит их.";
            Tweak("copilot-legacy","Отключить встроенный Copilot","Для старой боковой панели. Отдельное приложение Copilot можно удалить в «Компонентах».",22621);
            group="Управление системой";
            Tweak("finish-setup","Скрыть предложение завершить настройку Windows","Убрать повторное приглашение при входе в систему. Обновления Windows продолжат работать.",18362);
            Tweak("audio-ducking","Не снижать громкость во время звонка","Windows сохранит громкость других приложений при голосовой связи. Может потребоваться повторный вход.");
            Reg("gamedvr","Запись игрового процесса","Разрешение захвата видео для текущего пользователя.",@"Software\Microsoft\Windows\CurrentVersion\GameDVR","AppCaptureEnabled",1,0,1);
            Ms("gamer","Игровой режим","Режим распределения ресурсов Windows для игр.","gaming-gamemode");
            Tweak("resume-off","Отключить «Возобновить»","Не предлагать продолжить на ПК работу из приложений другого устройства и OneDrive.",26100);
            Tool("pagefile","Виртуальная память","Настроить размер файла подкачки через «Дополнительно → Виртуальная память».","SystemPropertiesPerformance.exe");
            Ms("notifications","Уведомления и рекомендации","Настроить отправителей и дополнительные предложения.","notifications");
            Ms("sticky","Залипание клавиш","Параметры клавиатуры и сочетания специальных возможностей.","easeofaccess-keyboard");
            Tweak("sticky-hotkey","Отключить вызов залипания клавиш","Убрать вызов пятикратным нажатием Shift после входа в систему. Другие флаги сохраняются.");
            Tweak("hide-tips","Отключить подсказки и предложения","Убрать рекомендации приложений и приветственные советы Windows.");
            Tweak("auto-end","Автозакрытие приложений при выходе","Программы могут завершиться без запроса сохранения. Несохранённые данные могут быть потеряны.");
            Tweak("reports-limit","Ограничить число отчётов об ошибках","Хранить до 25 отчётов в архиве и до 25 в очереди Windows Error Reporting. Журналы событий сохраняются.");
            Tweak("service-split","Группировка служб Windows","Изменить порог разделения процессов svchost с учётом объёма ОЗУ. Требуется перезагрузка.").Question="Объединение служб может уменьшить изоляцию сбоев. Изменить порог разделения? При отключении восстановится прежнее значение.";
            Add("delayed","Отложенный запуск служб","Изменить запуск автоматических служб EventSystem и NlaSvc по отдельности.","Выбрать").Admin=true;
            Tool("services","Службы","Просмотр состояния и типов запуска в оснастке Windows.","mmc.exe",Platform.Quote(Platform.SystemExe("services.msc")));
            Tool("scheduler","Планировщик заданий","Расписания и свойства конкретных задач.","mmc.exe",Platform.Quote(Platform.SystemExe("taskschd.msc")));
            Ms("update","Центр обновления","Состояние обновлений, поддерживаемая пауза и сроки.","windowsupdate");
            Ms("update-opt","Параметры обновлений","Период активности, уведомления и получение обновлений.","windowsupdate-options");
            Ms("dns","Сеть и DNS","Выбрать активный адаптер и изменить его DNS-серверы.","network-status");
            Add("ethernet","Подключение Ethernet","Включить или отключить выбранный проводной сетевой адаптер.","Выбрать").Admin=true;
            Add("dns-set","DNS для сетевого адаптера","Cloudflare, Google, Quad9, OpenDNS, свои IPv4-адреса или автоматический выбор.","Настроить").Admin=true;
            Tool("hosts","Открыть файл hosts","Просмотреть локальные сопоставления адресов в Блокноте.","notepad.exe",Platform.Quote(Platform.SystemExe(@"drivers\etc\hosts")));
            Tool("remote","Удалённый помощник","Настроить разрешение подключений на вкладке удалённого доступа.","SystemPropertiesRemote.exe");
            Ms("region","Язык и регион","Формат даты, страна и язык интерфейса.","regionlanguage");

            sec="drivers";group="Хранилище драйверов";
            Console("drivers-list","Установленные драйверы","Пакеты сторонних производителей в локальном хранилище.","Показать",false);
            Console("drivers-export","Экспорт драйверов","Сохранить пакеты в новой папке на выбранном диске.","Экспортировать");
            Console("drivers-install","Установить пакет INF","Выбрать локальный INF. Решение о совместимости принимает Windows.","Выбрать INF");
            Console("drivers-folder","Установка из папки","Просмотреть выбранный каталог и установить совместимые пакеты INF из него и подпапок.","Выбрать папку");
            Add("old-drivers","Устаревшие драйверы","Найти более старые версии OEM без привязки к подключённым устройствам.","Проверить").Admin=true;
            Add("driver-remove","Удаление пакета OEM","Просмотреть сведения и удалить выбранный пакет штатной командой PnPUtil.","Выбрать");
            Console("devices-scan","Поиск оборудования","Повторно просканировать подключённые устройства.","Найти");
            group="Устройства и обновления";
            Tool("devices","Диспетчер устройств","Здесь можно найти устройство с ошибкой, обновить драйвер или вернуть предыдущую версию.","mmc.exe",Platform.Quote(Platform.SystemExe("devmgmt.msc")));
            Install("driver-store","Driver Store Explorer","lostindark.DriverStoreExplorer");
            Tweak("drivers-manual","Ручное обновление драйверов","Исключить драйверы из обычных обновлений и отключить автоматический поиск. Нужны права администратора.");
            Ms("optional-updates","Необязательные обновления","Драйверы и дополнительные пакеты Центра обновления.","windowsupdate-optionalupdates").MinBuild=19041;

            sec="apps";group="Приложения и компоненты";
            Add("startup-list","Автозагрузка программ","Найти запись, посмотреть источник и выбрать, что запускать при входе в Windows.","Открыть");
            Add("packaged-apps","Встроенные приложения Windows","Удалить ненужное приложение крестиком рядом с его названием.","Выбрать");
            Add("inventory","Список установленных программ","Программы Win32, версии и поиск по локальному списку.","Показать").Report=true;
            Add("remove-app","Удаление приложения","Выбрать установленный пакет из каталога WinGet. Результат удаления проверяется в списке пакетов.","Выбрать");
            Ms("apps","Управление приложениями","Удаление или восстановление выбранной программы, включая OneDrive.","appsfeatures");
            Ms("defaults","Приложения по умолчанию","Браузер и сопоставления типов файлов.","defaultapps");
            Add("startup-save","Сохранить профиль автозапуска","Сохранить параметры программ из раздела «Программы» в XML.","Экспорт");
            Add("startup-load","Загрузить профиль автозапуска","Сравнить с текущими настройками трея и выбрать нужные изменения.","Импорт");
            Ms("autorun","Автозагрузка","Включить или отключить автоматический запуск приложений.","startupapps").MinBuild=17134;
            Tool("windows-features","Компоненты Windows","Установка и удаление выбранных системных компонентов.","optionalfeatures.exe");
            Ms("optional","Дополнительные возможности","Управление средствами Windows и языковыми компонентами.","optionalfeatures");
            Add("store-restore","Восстановить Microsoft Store","Проверить наличие пакета и запросить установку, если магазин отсутствует.","Восстановить").Question=
                "Если Microsoft Store отсутствует, Windows попробует установить его через WSReset. Потребуется интернет.";
            group="Среды выполнения";
            Console("vc-install","Microsoft Visual C++ v14","Нужен программам и играм, которые сообщают об отсутствии VCRUNTIME140 или MSVCP140. Установятся недостающие библиотеки.","Установить");
            Console("vc-update","Обновить Visual C++ v14","Применить сборку 14.52.37029 для x86 и x64, если установленная версия старее.","Обновить");
            Add("vc-visibility","Видимость пакетов Visual C++","Скрыть или вернуть записи в разделе «Установленные приложения».","Настроить").Admin=true;
            Add("vc-legacy","Visual C++ 2005–2013","Установить библиотеки x86 и x64 для старых программ через WinGet. Нужен интернет.","Установить").Question=
                "Установить пакеты Visual C++ 2005, 2008, 2010, 2012 и 2013 по условиям Microsoft для обеих архитектур?";
            Console("dx-install","DirectX для старых игр","Тихая установка официального пакета June 2010. Скачанная копия работает офлайн.","Установить",true,
                "Установить компоненты DirectX June 2010 по условиям Microsoft? Click’n’Win выполнит распаковку и установку в фоне.");
            Console("packages-cache","Подготовить офлайн-пакеты","Сохранить проверенные установщики Visual C++ и DirectX на этом компьютере. Первая загрузка около 120 МБ.","Подготовить");
            Add("vs-install","Visual Studio Community","Среда для создания и отладки программ на C#, C++ и других языках. Для установки нужно несколько гигабайт.","Установить").Question=
                "Установить Visual Studio Community по условиям Microsoft? WinGet загрузит среду разработки. Может потребоваться несколько гигабайт.";
            Add("icaros","Эскизы Icaros","Установить расширение для предпросмотра медиафайлов через WinGet. Нужен интернет.","Установить").Question=
                "Установить Icaros через WinGet по условиям издателя Xanashi?";
            Console("net481",".NET Framework 4.8.1","Компонент Windows для запуска программ на .NET Framework. Если приложение требует версию 4.8.1, установите её здесь.","Установить",true,
                "Установить .NET Framework 4.8.1 по условиям Microsoft, если он отсутствует? Для загрузки компонентов нужен интернет.");
            Console("net-repair","Восстановление .NET Framework","Официальный инструмент Microsoft в тихом режиме без отправки отзывов.","Исправить",true,
                "Запустить .NET Framework Repair Tool? Утилита проверит установку и применит доступные исправления. Для получения файлов может потребоваться интернет.");
            Install("webview","Microsoft Edge WebView2 Runtime","Microsoft.EdgeWebView2Runtime");
            group="Браузеры";
            Install("chrome","Google Chrome","Google.Chrome");
            Install("firefox","Mozilla Firefox","Mozilla.Firefox");
            Install("edge","Microsoft Edge","Microsoft.Edge");
            group="Утилиты";
            Install("ffmpeg","FFmpeg","Gyan.FFmpeg");
            Install("yt-dlp","yt-dlp","yt-dlp.yt-dlp");
            Install("powertoys","Microsoft PowerToys","Microsoft.PowerToys");
            Install("dns-jumper","DNS Jumper · выбор DNS-сервера","sordum.DnsJumper");

            sec="tools";group="Быстрые действия";
            Add("awake","Не переходить в спящий режим","Временно оставить компьютер включённым без изменения схемы питания.","Настроить");
            Add("batch-rename","Групповое переименование","Заменить текст в именах файлов с предпросмотром и возможностью отмены.","Выбрать файлы");
            Add("clip-history","История буфера обмена","Искать текст в журнале Windows и копировать выбранную запись.","Открыть").MinBuild=17763;
            Add("clipboard-text","Текст без форматирования","Вставить текст без оформления, объединить строки и скопировать результат или сохранить его в TXT.","Открыть");
            Add("mouse","Настройки мыши","Поиск указателя по Ctrl, скрытие при вводе и ускорение мыши.","Настроить");
            group="Этот компьютер";
            Add("pc-summary","Системная информация","Windows, процессор, видеокарта, драйвер, оперативная память, BIOS и накопители.","Показать");
            group="Рабочий стол и питание";
            Switch("desktop-watch","Автообновление рабочего стола","Обновлять значки после загрузки и переименования файлов, пока открыт Click’n’Win.",()=>DesktopWatch.Enabled,DesktopWatch.Change);
            Add("power-timer","Таймер выключения и перезагрузки","Задать время до завершения работы. Таймер доступен и в трее.","Настроить");
            group="Диагностика";
            Link("security","Безопасность Windows","Откроет центр защиты. В разделе «Защита от вирусов и угроз» можно запустить быструю проверку.","windowsdefender:");
            Console("device-issues","Устройства с ошибками","Показать подключённые устройства, коды ошибок и пояснения Windows.","Проверить",false);
            Tool("reliability","История сбоев","Найти по дате сбои приложений и Windows в мониторе стабильности.","perfmon.exe","/rel");
            Ms("update-history","История обновлений","Посмотреть, какие обновления Windows установлены и когда.","windowsupdate-history");
            Console("image-check","Проверить файлы образа Windows","DISM сообщит, отмечено ли хранилище компонентов как повреждённое. Файлы останутся без изменений.","Проверить");
            Tool("dxdiag","Диагностика DirectX","Сведения о графике, звуке и драйверах.","dxdiag.exe");
            Tool("resmon","Монитор ресурсов","Покажет, какая программа загружает процессор, использует память, диск или сеть.","resmon.exe");
            Tool("taskmgr","Диспетчер задач","Процессы и производительность компьютера.","taskmgr.exe");
            group="Сервис Windows";
            Add("check-disk","Проверить и исправить диски","Выбор локальных дисков, проверка файловой системы и отдельное подтверждение исправления ошибок.","Выбрать");
            Tool("optimize-disks","Оптимизация дисков","Анализ, расписание и оптимизация накопителей.","dfrgui.exe");
            Tool("power-panel","Настройки электропитания","Настроить таймеры сна и дополнительные параметры схем.","control.exe","powercfg.cpl");
            Tool("properties","Свойства системы","Производительность, профили пользователей и защита системы.","control.exe","sysdm.cpl");
            Tool("sounds","Системные звуки","Звуковая схема и сигналы для событий Windows.","control.exe","mmsys.cpl,,2");
            Tool("connections","Сетевые адаптеры","Свойства подключений и сетевых протоколов.","control.exe","ncpa.cpl");
            Tool("desktop-icons","Значки рабочего стола","Этот компьютер, корзина, сеть и папки пользователя.","control.exe","desk.cpl,,0");
            Tool("accounts","Тип учётной записи","Откройте свойства пользователя и вкладку «Членство в группах».","netplwiz.exe");
            group="Восстановление";
            Add("restore-create","Создать точку восстановления","Сохранить параметры Windows перед изменениями и проверить новую точку.","Создать").Admin=true;
            Tool("restorepoint","Точки восстановления","Создание точки и параметры защиты дисков.","SystemPropertiesProtection.exe");
            Add("firmware","Войти в UEFI при перезагрузке","Открыть настройки прошивки на совместимом ПК. Потребуется подтверждение.","Перезагрузить").Admin=true;
            Add("recovery-boot","Безопасный режим","Разовая загрузка меню восстановления с выбором безопасного режима.","Перезагрузить").Admin=true;
            Ms("uefi","Особые варианты загрузки","Доступ к параметрам встроенного ПО UEFI и среде восстановления.","recovery");
            Tool("restore","Восстановление системы","Вернуть драйверы и системные настройки к выбранной дате. Установленные позже программы могут удалиться.","rstrui.exe");
        }
    }
}


namespace Clicknwin {
    // Short, local use descriptions are searchable in the current UI language.
    internal static class StoreCopy {
        internal static string ShifrusHint {get{
            return PortableRelease.Text("Защита от слежки в Windows и Firefox",
                "Tracking protection for Windows and Firefox","Windows 隐私设置和 Firefox 跟踪保护",
                "Tracking-Schutz für Windows und Firefox",
                "Protection anti-pistage pour Windows et Firefox",
                "Protección antirrastreo en Windows y Firefox");
        }}
        internal static string SchoolHint {get{
            switch(L.Code){
                case "es":return "Entorno ligero para aprender a programar con Python integrado";
                case "de":return "Schlanke Lernumgebung mit integriertem Python";
                case "fr":return "Un éditeur léger pour apprendre à coder avec Python intégré";
                default:return L.S("Лёгкая среда для учёбы со встроенным Python","A lightweight coding environment with Python built in","适合学习编程的轻量开发环境，内置 Python");
            }
        }}
        internal static string HostHint {get{
            switch(L.Code){
                case "es":return "Ajustes de Windows y gestión de aplicaciones";
                case "de":return "Windows einrichten und Apps verwalten";
                case "fr":return "Réglages de Windows et gestion des applications";
                default:return L.S("Настройка Windows и управление приложениями","Windows settings and app management","Windows 设置与应用管理");
            }
        }}
        internal static string Description(string id){
            switch(id){
                case "2dust.v2rayN":
                case "chen08209.FlClash":
                    return L.S("Настройка прокси и сетевых профилей","Manage proxies and network profiles","管理代理和网络配置");
                case "zed.rainxch.githubstore":
                    return L.S("Поиск и установка программ с GitHub и Codeberg","Find and install apps from GitHub and Codeberg","查找并安装 GitHub 和 Codeberg 上的应用");
                case "7zip.7zip":
                case "M2Team.NanaZip":
                case "RARLab.WinRAR":
                case "Giorgiotani.Peazip":
                    return L.S("Создание и распаковка архивов","Create and extract archives","创建和解压压缩包");
                case "AgileBits.1Password":
                case "Bitwarden.Bitwarden":
                case "KeePassXCTeam.KeePassXC":
                case "Proton.ProtonPass":
                    return L.S("Менеджер паролей","Password manager","密码管理器");
                case "amir1376.ABDownloadManager":
                case "Tonec.InternetDownloadManager":
                    return L.S("Управление загрузками","Download manager","下载管理器");
                case "KDE.Okular":
                case "Adobe.Acrobat.Reader.64-bit":
                case "Foxit.FoxitReader":
                case "SumatraPDF.SumatraPDF":
                    return L.S("Чтение PDF","Read PDF documents","阅读 PDF 文档");
                case "Parsec.Parsec":
                case "AnyDesk.AnyDesk":
                case "TeamViewer.TeamViewer":
                case "GlavSoft.TightVNC":
                    return L.S("Удалённый доступ к компьютеру","Remote desktop access","远程桌面访问");
                case "Microsoft.DotNet.DesktopRuntime.10":
                case "Microsoft.DotNet.DesktopRuntime.6":
                case "Microsoft.DotNet.DesktopRuntime.8":
                case "Microsoft.DotNet.DesktopRuntime.9":
                    return L.S("Запуск приложений .NET","Run .NET desktop apps","运行 .NET 桌面应用");
                case "AIMP.AIMP":
                case "PeterPawlowski.foobar2000":
                case "Apple.iTunes":
                    return L.S("Музыкальный плеер","Music player","音乐播放器");
                case "Amazon.Corretto.21.JDK":
                case "Amazon.Corretto.25.JDK":
                case "Amazon.Corretto.8.JDK":
                    return L.S("Среда разработки Java","Java development kit","Java 开发工具包");
                case "Audacity.Audacity":
                    return L.S("Запись и монтаж звука","Record and edit audio","录制和编辑音频");
                case "AutoHotkey.AutoHotkey":
                    return L.S("Горячие клавиши и автоматизация","Hotkeys and automation","快捷键与自动化");
                case "Microsoft.Sysinternals.Autoruns":
                    return L.S("Просмотр и настройка автозагрузки","Manage startup entries","管理启动项");
                case "Blizzard.BattleNet":
                case "ElectronicArts.EADesktop":
                case "EpicGames.EpicGamesLauncher":
                case "GOG.Galaxy":
                case "HeroicGamesLauncher.HeroicGamesLauncher":
                case "Valve.Steam":
                case "Ubisoft.Connect":
                case "Playnite.Playnite":
                case "ItchIo.Itch":
                    return L.S("Библиотека и запуск игр","Game library and launcher","管理和启动游戏");
                case "Betterbird.Betterbird":
                case "Mozilla.Thunderbird":
                case "Proton.ProtonMail":
                    return L.S("Электронная почта","Email client","邮件客户端");
                case "BlenderFoundation.Blender":
                    return L.S("3D-моделирование и анимация","3D modeling and animation","三维建模与动画");
                case "MullvadVPN.MullvadBrowser":
                case "Brave.Brave":
                case "Google.Chrome":
                case "Hibbiki.Chromium":
                case "DuckDuckGo.DesktopBrowser":
                case "Microsoft.Edge":
                case "Mozilla.Firefox":
                case "Ablaze.Floorp":
                case "ImputNet.Helium":
                case "LibreWolf.LibreWolf":
                case "TorProject.TorBrowser":
                case "eloston.ungoogled-chromium":
                case "Vivaldi.Vivaldi":
                case "Waterfox.Waterfox":
                case "Zen-Team.Zen-Browser":
                    return L.S("Веб-браузер","Web browser","网页浏览器");
                case "Mozilla.Firefox.ESR":
                    return L.S("Браузер с длительной поддержкой","Extended support browser","长期支持版浏览器");
                case "Klocman.BulkCrapUninstaller":
                case "RevoUninstaller.RevoUninstaller":
                case "WiseCleaner.WiseProgramUninstaller":
                    return L.S("Удаление приложений","Uninstall apps","卸载应用");
                case "calibre.calibre":
                    return L.S("Библиотека электронных книг","E-book library","电子书库");
                case "OpenAI.ChatGPT":
                case "Anthropic.Claude":
                    return L.S("ИИ-помощник","AI assistant","AI 助手");
                case "msstore:9NT1R1C2HH7J":
                    return L.S("Классический клиент ChatGPT","Classic ChatGPT client","经典版 ChatGPT 客户端");
                case "OpenAI.Codex":
                case "Anthropic.ClaudeCode":
                case "Anomaly.OpenCode":
                    return L.S("Помощник для кода в терминале","Coding assistant for the terminal","终端编程助手");
                case "Anomaly.OpenCode.Desktop":
                    return L.S("Помощник для кода в отдельном окне","Desktop coding assistant","桌面编程助手");
                case "CPUID.CPU-Z":
                case "TechPowerUp.GPU-Z":
                case "REALiX.HWiNFO":
                case "CPUID.HWMonitor":
                    return L.S("Характеристики оборудования","Hardware information","硬件信息");
                case "CrystalDewWorld.CrystalDiskInfo":
                    return L.S("Состояние SSD и жёстких дисков","SSD and hard drive health","固态与机械硬盘健康状态");
                case "CrystalDewWorld.CrystalDiskMark":
                    return L.S("Проверка скорости диска","Disk speed test","磁盘测速");
                case "Discord.Discord":
                case "Microsoft.Teams":
                case "TeamSpeakSystems.TeamSpeakClient":
                case "TeamSpeakSystems.TeamSpeakClient.Beta.6":
                case "Zoom.Zoom":
                    return L.S("Звонки и общение","Voice calls and chat","通话和聊天");
                case "Microsoft.OneDrive":
                case "Nextcloud.NextcloudDesktop":
                case "Dropbox.Dropbox":
                case "Google.GoogleDrive":
                case "Proton.ProtonDrive":
                    return L.S("Синхронизация файлов с облаком","Cloud file sync","云端文件同步");
                case "msstore:9NBLGGH516XP":
                    return L.S("Громкость отдельных программ","Per-app volume mixer","单独调节应用音量");
                case "voidtools.Everything":
                    return L.S("Быстрый поиск по имени файла","Search files by name","按文件名搜索");
                case "GIMP.GIMP.3":
                case "dotPDN.PaintDotNet":
                case "KDE.Krita":
                    return L.S("Рисование и редактирование фото","Draw and edit images","绘图与图像编辑");
                case "FilesCommunity.Files":
                case "Ghisler.TotalCommander":
                    return L.S("Файловый менеджер","File manager","文件管理器");
                case "Git.Git":
                case "GitExtensionsTeam.GitExtensions":
                case "GitHub.GitHubDesktop":
                case "JesseDuffield.lazygit":
                    return L.S("Контроль версий Git","Git version control","Git 版本控制");
                case "nomacs.nomacs":
                case "DuongDieuPhap.ImageGlass":
                case "IrfanSkiljan.IrfanView":
                case "sylikc.JPEGView":
                    return L.S("Просмотр изображений","Image viewer","图片查看器");
                case "ONLYOFFICE.DesktopEditors":
                case "TheDocumentFoundation.LibreOffice":
                    return L.S("Документы, таблицы и презентации","Documents, spreadsheets and slides","文档、表格和演示文稿");
                case "VideoLAN.VLC":
                case "clsid2.mpc-hc":
                case "shinchiro.mpv":
                case "mpc-qt.mpc-qt":
                case "Plex.Plex":
                case "XBMCFoundation.Kodi":
                case "Jellyfin.JellyfinMediaPlayer":
                    return L.S("Просмотр видео и прослушивание музыки","Play videos and music","播放视频和音乐");
                case "Neovim.Neovim":
                case "Microsoft.VisualStudioCode":
                case "VSCodium.VSCodium":
                case "Notepad++.Notepad++":
                case "Anysphere.Cursor":
                case "SublimeHQ.SublimeText.4":
                case "ZedIndustries.Zed":
                    return L.S("Редактор текста и кода","Text and code editor","文本与代码编辑器");
                case "OBSProject.OBSStudio":
                    return L.S("Запись экрана и трансляции","Screen recording and streaming","屏幕录制和直播");
                case "Obsidian.Obsidian":
                case "Joplin.Joplin":
                case "Automattic.Simplenote":
                case "pbek.QOwnNotes":
                    return L.S("Заметки и организация знаний","Notes and knowledge management","笔记与知识管理");
                case "OpenRGB.OpenRGB":
                case "WhirlwindFX.SignalRgb":
                    return L.S("Управление RGB-подсветкой","Control RGB lighting","控制 RGB 灯效");
                case "Spotify.Spotify":
                    return L.S("Музыка и подкасты","Music and podcasts","音乐与播客");
                case "Tox.qTox":
                case "Telegram.TelegramDesktop":
                case "Rakuten.Viber":
                case "OpenWhisperSystems.Signal":
                case "msstore:9NKSQGP7F2NH":
                case "SlackTechnologies.Slack":
                case "Element.Element":
                    return L.S("Сообщения и звонки","Messaging and calls","消息和通话");
                case "WinDirStat.WinDirStat":
                case "AntibodySoftware.WizTree":
                case "JAMSoftware.TreeSize.Free":
                    return L.S("Анализ занятого места на диске","Analyze disk space","分析磁盘空间");
                case "ShareX.ShareX":
                    return L.S("Снимки и запись экрана","Screenshots and screen recording","截屏与录屏");
                case "Microsoft.Sysinternals.ProcessExplorer":
                case "WinsiderSS.SystemInformer":
                    return L.S("Запущенные процессы и ресурсы","Processes and resource usage","查看进程与资源占用");
                case "Microsoft.VCRedist.2015+.x86":
                case "Microsoft.VCRedist.2015+.x64":
                    return L.S("Библиотеки для приложений Visual C++","Runtime libraries for Visual C++ apps","Visual C++ 应用运行库");
                case "Nilesoft.Shell":
                case "BluePointLilac.ContextMenuManager":
                    return L.S("Настройка контекстного меню","Customize context menus","管理右键菜单");
                case "Famatech.AdvancedIPScanner":
                case "angryziber.AngryIPScanner":
                case "Insecure.Nmap":
                    return L.S("Поиск устройств в сети","Network device discovery","发现网络设备");
                case "Blur009.BlurAutoClicker":
                case "OPAutoClicker.OPAutoClicker":
                    return L.S("Автоматические щелчки мышью","Automatic mouse clicks","自动点击鼠标");
                case "Bruno.Bruno":
                case "Postman.Postman":
                    return L.S("Разработка и проверка API","Build and test APIs","开发和测试 API");
                case "Cemu.Cemu":
                    return L.S("Эмулятор Wii U","Wii U emulator","Wii U 模拟器");
                case "ChatterinoTeam.Chatterino":
                    return L.S("Чат трансляций Twitch","Twitch chat client","Twitch 聊天客户端");
                case "Maxon.CinebenchR23":
                    return L.S("Тест производительности процессора","CPU benchmark","处理器性能测试");
                case "Cloudflare.Warp":
                    return L.S("Подключение через Cloudflare","Connect via Cloudflare","通过 Cloudflare 连接");
                case "Kitware.CMake":
                    return L.S("Сборка проектов C и C++","Build C and C++ projects","构建 C 和 C++ 项目");
                case "Overwolf.CurseForge":
                case "Modrinth.ModrinthApp":
                    return L.S("Управление модами для игр","Game mod manager","游戏模组管理");
                case "Deskflow.Deskflow":
                    return L.S("Одна мышь и клавиатура для нескольких ПК","Share a mouse and keyboard across PCs","多台电脑共享键鼠");
                case "CodingWondersSoftware.DISMTools.Stable":
                case "Nlitesoft.NTLite":
                    return L.S("Настройка образов Windows","Customize Windows images","自定义 Windows 映像");
                case "Wagnardsoft.DisplayDriverUninstaller":
                    return L.S("Удаление видеодрайверов","Remove graphics drivers","卸载显卡驱动");
                case "Docker.DockerDesktop":
                    return L.S("Запуск и настройка контейнеров","Run and manage containers","运行和管理容器");
                case "SpikeHD.Dorion":
                case "Vencord.Vesktop":
                    return L.S("Альтернативный клиент Discord","Alternative Discord client","第三方 Discord 客户端");
                case "ES-DE.EmulationStation-DE":
                    return L.S("Библиотека игр для эмуляторов","Game library for emulators","模拟器游戏库");
                case "ente-io.auth-desktop":
                case "Proton.ProtonAuthenticator":
                    return L.S("Одноразовые коды входа","Two-factor sign-in codes","双重验证登录码");
                case "flux.flux":
                    return L.S("Цветовая температура экрана","Adjust display color temperature","调整屏幕色温");
                case "Schniz.fnm":
                    return L.S("Переключение версий Node.js","Switch Node.js versions","切换 Node.js 版本");
                case "AdrienAllard.FileConverter":
                    return L.S("Преобразование файлов в Проводнике","Convert files in Explorer","在资源管理器中转换文件");
                case "Nvidia.GeForceNow":
                    return L.S("Облачные игры NVIDIA","NVIDIA cloud gaming","NVIDIA 云游戏");
                case "GitHub.cli":
                    return L.S("GitHub в терминале","GitHub in the terminal","在终端使用 GitHub");
                case "glzr-io.glazewm":
                    return L.S("Размещение окон мозаикой","Tiling window manager","平铺式窗口管理");
                case "GoLang.Go":
                    return L.S("Инструменты разработки на Go","Go development tools","Go 开发工具");
                case "gerardog.gsudo":
                    return L.S("Запуск команд от администратора","Run commands as administrator","以管理员身份运行命令");
                case "HandBrake.HandBrake":
                    return L.S("Конвертация и сжатие видео","Convert and compress videos","转换和压缩视频");
                case "Hugo.Hugo.Extended":
                    return L.S("Создание статических сайтов","Static website generator","静态网站生成器");
                case "MHNexus.HxD":
                case "WerWolv.ImHex":
                    return L.S("Шестнадцатеричный редактор","Hex editor","十六进制编辑器");
                case "Jellyfin.Server":
                case "Plex.PlexMediaServer":
                    return L.S("Домашний медиасервер","Home media server","家庭媒体服务器");
                case "JetBrains.Toolbox":
                    return L.S("Управление средами разработки JetBrains","Manage JetBrains IDEs","管理 JetBrains 开发环境");
                case "CodecGuide.K-LiteCodecPack.Standard":
                    return L.S("Кодеки для аудио и видео","Audio and video codecs","音频和视频编解码器");
                case "LocalSend.LocalSend":
                    return L.S("Передача файлов по локальной сети","Transfer files on your local network","通过局域网传输文件");
                case "rjpcomputing.luaforwindows":
                    return L.S("Среда разработки Lua","Lua development environment","Lua 开发环境");
                case "MiniTool.PartitionWizard.Free":
                    return L.S("Управление разделами диска","Manage disk partitions","管理磁盘分区");
                case "MoonlightGameStreamingProject.Moonlight":
                    return L.S("Приём трансляции игр с другого ПК","Stream games from another PC","从其他电脑串流游戏");
                case "rcmaehl.MSEdgeRedirect":
                    return L.S("Открытие ссылок в выбранном браузере","Route links to your chosen browser","用指定浏览器打开链接");
                case "Guru3D.Afterburner":
                    return L.S("Датчики и настройка видеокарты","GPU monitoring and tuning","监控和调整显卡");
                case "BitSum.ProcessLasso":
                    return L.S("Приоритеты процессов и нагрузка на ЦП","Process priorities and CPU usage","进程优先级和处理器使用率");
                case "CharlesMilette.TranslucentTB":
                    return L.S("Прозрачность панели задач","Taskbar transparency","任务栏透明度");
                case "Cyanfish.NAPS2":
                    return L.S("Сканирование и распознавание документов","Scan documents and recognize text","扫描文档并识别文字");
                case "Devolutions.UniGetUI":
                    return L.S("Управление пакетами Windows","Windows package manager interface","Windows 软件包管理界面");
                case "DigitalScholar.Zotero":
                    return L.S("Библиография и научные статьи","Manage citations and research papers","管理引用和论文");
                case "Fleex255.PolicyPlus":
                    return L.S("Редактор локальных политик","Local policy editor","本地策略编辑器");
                case "GermanCoding.SyncTrayzor":
                case "Syncthing.Syncthing":
                    return L.S("Синхронизация папок между устройствами","Sync folders between devices","跨设备同步文件夹");
                case "GlennDelahoy.SnappyDriverInstallerOrigin":
                    return L.S("Подбор и установка драйверов","Find and install device drivers","查找并安装设备驱动");
                case "Hashicorp.Vagrant":
                    return L.S("Виртуальные среды разработки","Virtual development environments","虚拟开发环境");
                case "Henry++.simplewall":
                    return L.S("Правила сетевого доступа для программ","Control network access for apps","控制应用的网络访问");
                case "JanDeDobbeleer.OhMyPosh":
                case "Starship.Starship":
                    return L.S("Оформление командной строки","Customize your shell prompt","自定义命令提示符");
                case "LizardByte.Sunshine":
                    return L.S("Трансляция игр на другие устройства","Stream games to other devices","向其他设备串流游戏");
                case "Microsoft.NuGet":
                    return L.S("Управление пакетами .NET","Manage .NET packages","管理 .NET 软件包");
                case "Microsoft.PowerShell":
                    return L.S("Командная оболочка и автоматизация","Command shell and automation","命令行和自动化");
                case "Microsoft.Sysinternals.ProcessMonitor":
                    return L.S("События файлов, реестра и процессов","File, registry and process activity","文件、注册表和进程活动");
                case "Microsoft.Sysinternals.PsTools":
                    return L.S("Консольные утилиты администрирования","Command-line administration tools","命令行管理工具");
                case "Microsoft.Sysinternals.RDCMan":
                    return L.S("Управление удалёнными рабочими столами","Remote desktop connection manager","管理远程桌面连接");
                case "Microsoft.Sysinternals.TCPView":
                    return L.S("Сетевые подключения процессов","Network connections by process","按进程查看网络连接");
                case "Microsoft.VisualStudio.2022.Community":
                case "Microsoft.VisualStudio.Community":
                    return L.S("Среда разработки Microsoft","Microsoft development environment","Microsoft 集成开发环境");
                case "Microsoft.WindowsTerminal":
                    return L.S("Вкладки для командной строки и PowerShell","Tabbed terminal for PowerShell and CMD","支持 PowerShell 和 CMD 的多标签终端");
                case "MullvadVPN.MullvadVPN":
                case "OpenVPNTechnologies.OpenVPNConnect":
                case "Proton.ProtonVPN":
                case "WireGuard.WireGuard":
                    return L.S("VPN-клиент","VPN client","VPN 客户端");
                case "Netbird.Netbird":
                case "Tailscale.Tailscale":
                    return L.S("Частная сеть между устройствами","Private network between devices","设备间专用网络");
                case "OpenJS.NodeJS":
                    return L.S("Среда выполнения JavaScript","JavaScript runtime","JavaScript 运行环境");
                case "OpenJS.NodeJS.LTS":
                    return L.S("JavaScript с длительной поддержкой","JavaScript runtime with long-term support","长期支持版 JavaScript 运行环境");
                case "Oracle.VirtualBox":
                    return L.S("Запуск виртуальных машин","Run virtual machines","运行虚拟机");
                case "PDFgear.PDFgear":
                case "TrackerSoftware.PDF-XChangeEditor":
                case "geeksoftwareGmbH.PDF24Creator":
                    return L.S("Редактирование PDF","Edit PDF documents","编辑 PDF 文档");
                case "PDFsam.PDFsam":
                    return L.S("Разделение и объединение PDF","Split and merge PDF files","拆分和合并 PDF 文件");
                case "PrismLauncher.PrismLauncher":
                    return L.S("Управление сборками Minecraft","Manage Minecraft instances","管理 Minecraft 实例");
                case "PuTTY.PuTTY":
                    return L.S("Терминал для подключений по SSH","SSH terminal client","SSH 终端客户端");
                case "Python.Python.3.14":
                    return L.S("Интерпретатор Python","Python interpreter","Python 解释器");
                case "Roblox.Roblox":
                    return L.S("Платформа для сетевых игр","Online gaming platform","在线游戏平台");
                case "RubyInstallerTeam.Ruby.4.0":
                    return L.S("Интерпретатор Ruby","Ruby interpreter","Ruby 解释器");
                case "Rufus.Rufus":
                case "Ventoy.Ventoy":
                    return L.S("Создание загрузочных флешек","Create bootable USB drives","制作可启动 U 盘");
                case "Rustlang.Rust.MSVC":
                    return L.S("Инструменты разработки на Rust","Rust development tools","Rust 开发工具");
                case "StartIsBack.StartAllBack":
                case "winaero.tweaker":
                    return L.S("Настройка интерфейса Windows","Customize the Windows interface","自定义 Windows 界面");
                case "TechPowerUp.NVCleanstall":
                    return L.S("Выбор компонентов драйвера NVIDIA","Choose NVIDIA driver components","选择 NVIDIA 驱动组件");
                case "Unity.UnityHub":
                    return L.S("Проекты и версии редактора Unity","Manage Unity projects and editor versions","管理 Unity 项目和编辑器版本");
                case "VirtualDesktop.Streamer":
                    return L.S("Передача изображения с ПК на VR-гарнитуру","Stream your desktop to a VR headset","将桌面串流到 VR 头显");
                case "WinSCP.WinSCP":
                    return L.S("Передача файлов по SFTP и FTP","Transfer files via SFTP and FTP","通过 SFTP 和 FTP 传输文件");
                case "WiresharkFoundation.Wireshark":
                    return L.S("Анализ сетевого трафика","Network traffic analyzer","网络流量分析");
                case "Xournal++.Xournal++":
                    return L.S("Рукописные заметки и пометки в PDF","Handwritten notes and PDF annotations","手写笔记和 PDF 批注");
                case "Yarn.Yarn":
                case "pnpm.pnpm":
                    return L.S("Управление пакетами JavaScript","Manage JavaScript packages","管理 JavaScript 软件包");
                case "astral-sh.uv":
                    return L.S("Проекты и пакеты Python","Python projects and packages","Python 项目和软件包");
                case "qBittorrent.qBittorrent":
                    return L.S("Клиент BitTorrent","BitTorrent client","BitTorrent 客户端");
                case "xM4ddy.OFGB":
                    return L.S("Настройка рекламных подсказок Windows","Manage promotional tips in Windows","管理 Windows 推广提示");
                default:return null;
            }
        }
    }
}

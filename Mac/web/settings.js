(() => {
  const L = s => tr(...s.split('|'));
  const call = (action, args) => api('settings.' + action, args || {});
  const open = id => call('open', {id});
  const apply = () => L('Apply|Применить|Anwenden|Appliquer|Aplicar|应用');
  const save = () => L('Save|Сохранить|Speichern|Enregistrer|Guardar|保存');
  const undo = () => L('Undo|Отменить изменения|Rückgängig|Annuler|Deshacer|撤销');
  const refresh = () => L('Refresh|Обновить|Aktualisieren|Actualiser|Actualizar|刷新');
  const search = () => L('Filter|Фильтр|Filter|Filtrer|Filtrar|筛选');
  const none = () => L('No results|Ничего не найдено|Keine Treffer|Aucun résultat|Sin resultados|无结果');
  const yes = on => on ? L('On|Вкл|Ein|Oui|Sí|开') : L('Off|Выкл|Aus|Non|No|关');
  const loading = () => L('Reading…|Чтение…|Lesen…|Lecture…|Leyendo…|正在读取…');
  const skipped = () => L('Skipped|Пропущено|Übersprungen|Ignorés|Omitidos|已跳过');
  const style = document.createElement('style');
  style.textContent = [
    '.pref-actions{display:grid;grid-template-columns:repeat(auto-fit,minmax(218px,1fr));gap:8px}',
    '.pref-actions button{text-align:left;white-space:normal;display:flex;align-items:center;justify-content:space-between;gap:8px;min-height:40px}',
    '.pref-switch{appearance:none;flex:none;position:relative;width:35px;height:21px;padding:0;border:0;border-radius:20px;background:#8887;transition:background .12s}',
    '.pref-switch:checked{background:var(--accent)}',
    '.pref-switch::before{content:"";position:absolute;border-radius:50%;width:17px;height:17px;top:2px;left:2px;background:white;box-shadow:0 1px 3px #0003}',
    '.pref-switch:checked::before{left:16px}',
    '.pref-switch:disabled{opacity:.42}',
    '.pref-staged{color:var(--accent);font-weight:600}',
    '.pref-changes{position:sticky;bottom:0;background:var(--card);border:1px solid var(--line);border-radius:12px;padding:12px;box-shadow:0 3px 20px #0001;z-index:2}',
    '.pref-report{max-height:420px;white-space:pre-wrap;overflow:auto;overflow-wrap:anywhere}',
    '.pref-path{overflow-wrap:anywhere;user-select:text}',
    '.pref-dot{display:inline-block;width:14px;height:14px;border:1px solid var(--line);border-radius:50%;flex:none}',
    '.pref-choice select{min-width:145px;max-width:55%}',
    '.pref-tools button[aria-pressed=true]{color:var(--accent);background:var(--soft);border-color:var(--accent)}'
  ].join('\n');
  document.head.append(style);

  const names = {
    finder:'Finder', dock:'Dock', desktop:'Desktop|Рабочий стол|Schreibtisch|Bureau|Escritorio|桌面',
    pointer:'Pointer|Указатель|Zeiger|Pointeur|Puntero|指针',
    typing:'Keyboard|Клавиатура|Tastatur|Clavier|Teclado|键盘',
    documents:'Documents|Документы|Dokumente|Documents|Documentos|文稿',
    network:'Network|Сеть|Netzwerk|Réseau|Red|网络',
    general:'General|Основные|Allgemein|Général|General|通用',
    power:'Power|Питание|Energie|Énergie|Energía|电源',
    hardware:'Hardware|Устройства|Hardware|Matériel|Hardware|硬件',
    drivers:'Drivers|Драйверы|Treiber|Pilotes|Controladores|驱动程序',
    diagnostics:'Diagnostics|Диагностика|Diagnose|Diagnostic|Diagnóstico|诊断',
    recovery:'Recovery|Восстановление|Wiederherstellung|Récupération|Recuperación|恢复'
  };
  const labels = {
    'finder-view':'Вид по умолчанию в Finder|Standardansicht im Finder|Présentation du Finder|Vista del Finder|访达默认显示方式',
    'dock-position':'Положение Dock|Dock-Position|Position du Dock|Posición del Dock|程序坞位置',
    accent:'Акцентный цвет|Akzentfarbe|Couleur d’accentuation|Color de contraste|强调色',
    highlight:'Цвет выделения|Auswahlfarbe|Couleur de surbrillance|Color de resalte|高亮颜色',
    'finder-tabs':'Открывать папки во вкладках вместо окон|Ordner in Tabs öffnen|Ouvrir les dossiers dans des onglets|Abrir carpetas en pestañas|在标签页中打开文件夹',
    'finder-quit':'Добавить команду «Завершить» в Finder|Beenden im Finder-Menü anzeigen|Afficher Quitter dans le Finder|Mostrar Salir en Finder|在访达中显示退出命令',
    'dock-dim':'Затемнять значки скрытых программ|Ausgeblendete Apps abdunkeln|Estomper les apps masquées|Atenuar apps ocultas|淡化隐藏应用',
    'dock-active':'Показывать только запущенные программы|Nur aktive Apps anzeigen|Afficher les apps en cours|Mostrar solo apps abiertas|仅显示运行中的应用',
    extensions:'Расширения файлов|Dateiendungen|Extensions de fichier|Extensiones de archivo|文件扩展名',
    hidden:'Скрытые файлы|Versteckte Dateien|Fichiers masqués|Archivos ocultos|隐藏文件',
    pc:'Новое окно открывает «Компьютер» вместо домашней папки|Computer statt Benutzerordner öffnen|Ordinateur au lieu du dossier de départ|Ordenador en vez de carpeta personal|新窗口打开电脑而非个人文件夹',
    'finder-path':'Строка пути|Pfadleiste|Barre du chemin|Barra de ruta|路径栏',
    'finder-status':'Строка состояния|Statusleiste|Barre d’état|Barra de estado|状态栏',
    'finder-first':'Папки сверху при сортировке по имени|Ordner beim Sortieren zuerst|Dossiers en tête par nom|Carpetas primero por nombre|按名称排序时文件夹置顶',
    'finder-local':'Искать в текущей папке вместо всего Mac|Im aktuellen Ordner suchen|Rechercher dans le dossier actuel|Buscar en la carpeta actual|搜索当前文件夹',
    'finder-title':'Полный путь в заголовке окна|Pfad im Fenstertitel|Chemin dans le titre|Ruta en título|标题栏显示完整路径',
    'app-theme':'Тёмная тема|Dunkles Erscheinungsbild|Mode sombre|Modo oscuro|深色模式',
    'desktop-icons':'Показывать значки на рабочем столе|Schreibtischsymbole|Icônes du bureau|Iconos del escritorio|显示桌面图标',
    'desktop-hd':'Жёсткие диски|Festplatten|Disques durs|Discos duros|硬盘',
    'desktop-external':'Внешние диски|Externe Festplatten|Disques externes|Discos externos|外置硬盘',
    'desktop-media':'CD, DVD и iPod|CDs, DVDs und iPods|CD, DVD et iPod|CD, DVD y iPod|CD、DVD 和 iPod',
    'desktop-shared':'Подключённые серверы|Verbundene Server|Serveurs connectés|Servidores conectados|已连接的服务器',
    'desktop-first':'Папки сверху на рабочем столе|Ordner auf dem Schreibtisch zuerst|Dossiers en tête du bureau|Carpetas primero en escritorio|桌面文件夹置顶',
    'taskbar-small':'Мелкие значки Dock (32 / 48 пт)|Kleine Symbole (32 / 48 pt)|Petites icônes (32 / 48 pt)|Iconos pequeños (32 / 48 pt)|小图标 (32 / 48 点)',
    'dock-hide':'Автоматически скрывать Dock|Dock automatisch ausblenden|Masquer le Dock automatiquement|Ocultar Dock automáticamente|自动隐藏程序坞',
    'dock-magnify':'Увеличение при наведении|Vergrößerung|Agrandissement|Ampliación|放大',
    'dock-recent':'Недавние приложения|Zuletzt verwendete Apps|Apps récentes|Apps recientes|最近使用的应用',
    'dock-lights':'Индикаторы открытых приложений|Offene Apps markieren|Voyants des apps ouvertes|Indicadores de apps abiertas|显示打开指示灯',
    'dock-effects':'Анимация запуска приложений|Startanimation|Animation de lancement|Animación al iniciar|打开应用时使用动画',
    'dock-minimize':'Сворачивать окна в значок приложения|Fenster im App-Symbol ablegen|Réduire dans l’icône de l’app|Minimizar en el icono de la app|将窗口最小化至应用图标',
    'dock-scale':'Эффект «Масштаб» вместо «Джинна»|Skalieren statt Trichter|Échelle au lieu de Génie|Escala en vez de Genio|缩放效果取代神奇效果',
    'spaces-order':'Порядок рабочих столов по частоте использования|Spaces nach Nutzung sortieren|Trier les espaces par utilisation|Orden de espacios según uso|按最近使用情况重排空间',
    'spaces-group':'Группировать окна в Mission Control по приложениям|Fenster nach App gruppieren|Grouper les fenêtres par app|Agrupar ventanas por app|按应用分组窗口',
    'natural-scroll':'Естественная прокрутка|Natürliches Scrollen|Défilement naturel|Desplazamiento natural|自然滚动',
    'scroll-bars':'Всегда показывать полосы прокрутки вместо автовыбора|Rollbalken immer zeigen|Toujours afficher les barres|Mostrar siempre barras|始终显示滚动条',
    spelling:'Автоисправление ошибок|Rechtschreibkorrektur|Correction automatique|Corrección automática|自动纠正拼写',
    uppercase:'Автоматические заглавные буквы|Automatische Großschreibung|Majuscules automatiques|Mayúsculas automáticas|自动大写',
    period:'Точка при двойном пробеле|Punkt mit doppeltem Leerzeichen|Point avec double espace|Punto con doble espacio|连按空格键添加句号',
    quotes:'Типографские кавычки|Intelligente Anführungszeichen|Guillemets intelligents|Comillas tipográficas|智能引号',
    dashes:'Типографские тире|Intelligente Striche|Tirets intelligents|Guiones inteligentes|智能破折号',
    hold:'Удержание клавиши для диакритических знаков|Gedrückt halten für Akzente|Maintenir pour les accents|Mantener para acentos|按住键选择重音符号',
    'save-cloud':'Сохранять новые документы в iCloud по умолчанию|Neue Dokumente in iCloud|Nouveaux documents sur iCloud|Documentos nuevos en iCloud|默认将新文稿存储在 iCloud',
    'save-expand':'Развёрнутое окно сохранения|Großer Speicherdialog|Fenêtre de sauvegarde étendue|Ampliar diálogo de guardado|展开保存对话框',
    'print-expand':'Развёрнутое окно печати|Großer Druckdialog|Fenêtre d’impression étendue|Ampliar diálogo de impresión|展开打印对话框'
  };
  const title = (id, en) => labels[id] ? tr(en, ...labels[id].split('|')) : en;
  window.settingTitle = title;
  const variants = {
    default:'System default|Системный|Systemstandard|Par défaut|Por omisión|系统默认',
    custom:'Custom|Другой|Benutzerdefiniert|Personnalisé|Personalizado|自定',
    icons:'Icons|Значки|Symbole|Icônes|Iconos|图标',
    list:'List|Список|Liste|Liste|Lista|列表',
    columns:'Columns|Колонки|Spalten|Colonnes|Columnas|分栏',
    gallery:'Gallery|Галерея|Galerie|Galerie|Galería|画廊',
    left:'Left|Слева|Links|À gauche|Izquierda|左侧',
    bottom:'Bottom|Снизу|Unten|En bas|Abajo|底部',
    right:'Right|Справа|Rechts|À droite|Derecha|右侧',
    blue:'Blue|Синий|Blau|Bleu|Azul|蓝色', purple:'Purple|Фиолетовый|Lila|Violet|Morado|紫色',
    pink:'Pink|Розовый|Rosa|Rose|Rosa|粉色', red:'Red|Красный|Rot|Rouge|Rojo|红色',
    orange:'Orange|Оранжевый|Orange|Orange|Naranja|橙色', yellow:'Yellow|Жёлтый|Gelb|Jaune|Amarillo|黄色',
    green:'Green|Зелёный|Grün|Vert|Verde|绿色', graphite:'Graphite|Графит|Graphit|Graphite|Grafito|石墨色'
  };
  const colors = {blue:'#087afa', purple:'#9e50cc', pink:'#ed388c', red:'#f84435', orange:'#f99013',
                  yellow:'#f8c335', green:'#45ad54', graphite:'#86868a'};
  const choiceName = window.settingChoice = code => L(variants[code] || variants.custom);
  const act = {
    folders:'Folder icons|Значки папок|Ordnersymbole|Icônes des dossiers|Iconos de carpetas|文件夹图标',
    image:'Set wallpaper…|Выбрать обои…|Hintergrundbild…|Choisir un fond…|Elegir fondo…|选取墙纸…',
    appearance:'Appearance|Оформление|Erscheinungsbild|Apparence|Aspecto|外观',
    dock:'Desktop & Dock|Рабочий стол и Dock|Schreibtisch & Dock|Bureau et Dock|Escritorio y Dock|桌面与程序坞',
    wallpaper:'Wallpaper|Обои|Hintergrundbild|Fond d’écran|Fondo|墙纸',
    display:'Displays|Дисплеи|Displays|Moniteurs|Pantallas|显示器',
    lock:'Lock Screen|Экран блокировки|Sperrbildschirm|Écran verrouillé|Pantalla bloqueada|锁定屏幕',
    pointer:'Pointer size & color|Размер и цвет курсора|Zeigergröße und -farbe|Taille et couleur du pointeur|Tamaño y color del cursor|指针大小和颜色',
    mouse:'Mouse|Мышь|Maus|Souris|Ratón|鼠标', trackpad:'Trackpad|Трекпад|Trackpad|Trackpad|Trackpad|触控板',
    keyboard:names.typing, network:names.network, power:names.power,
    accessibility:'Accessibility|Универсальный доступ|Bedienungshilfen|Accessibilité|Accesibilidad|辅助功能',
    storage:'Storage|Хранилище|Speicher|Stockage|Almacenamiento|储存空间',
    wifi:'Wi-Fi', sharing:'Sharing|Общий доступ|Freigaben|Partage|Compartir|共享',
    bluetooth:'Bluetooth', privacy:'Privacy & Security|Конфиденциальность и защита|Datenschutz & Sicherheit|Confidentialité et sécurité|Privacidad y seguridad|隐私与安全性',
    sound:'Sound|Звук|Ton|Son|Sonido|声音', accounts:'Users & Groups|Пользователи и группы|Benutzer & Gruppen|Utilisateurs et groupes|Usuarios y grupos|用户与群组',
    update:'Software Update|Обновление ПО|Softwareupdate|Mise à jour de logiciels|Actualización de software|软件更新',
    login:'Login Items|Объекты входа|Anmeldeobjekte|Ouverture|Ítems de inicio|登录项',
    backup:'Time Machine', region:'Language & Region|Язык и регион|Sprache & Region|Langue et région|Idioma y región|语言与地区',
    clock:'Date & Time|Дата и время|Datum & Uhrzeit|Date et heure|Fecha y hora|日期与时间',
    notifications:'Notifications|Уведомления|Mitteilungen|Notifications|Notificaciones|通知', spotlight:'Siri',
    printers:'Printers & Scanners|Принтеры и сканеры|Drucker & Scanner|Imprimantes et scanners|Impresoras y escáneres|打印机与扫描仪',
    monitor:'Activity Monitor|Мониторинг системы|Aktivitätsanzeige|Moniteur d’activité|Monitor de Actividad|活动监视器',
    console:'Console|Консоль|Konsole|Console|Consola|控制台',
    disk:'Disk Utility|Дисковая утилита|Festplattendienstprogramm|Utilitaire de disque|Utilidad de Discos|磁盘工具',
    info:'System Information|Информация о системе|Systeminformationen|Informations système|Información del Sistema|系统信息',
    midi:'Audio MIDI', migration:'Migration Assistant|Ассистент миграции|Migrationsassistent|Assistant migration|Asistente de Migración|迁移助理',
    sleep:'Sleep timers|Таймеры сна|Ruhezustand|Veille|Reposo|睡眠计时器',
    assertions:'Sleep blockers|Что мешает переходу в сон|Ruhezustand-Blocker|Blocages de veille|Bloqueos de reposo|阻止睡眠的进程',
    battery:'Battery|Аккумулятор|Batterie|Batterie|Batería|电池',
    memory:'Memory|Оперативная память|Arbeitsspeicher|Mémoire|Memoria|内存', swap:'Swap|Файл подкачки|Auslagerung|Fichier d’échange|Intercambio|交换空间',
    dns:'DNS', interfaces:'Network adapters|Сетевые адаптеры|Netzwerkadapter|Interfaces réseau|Adaptadores de red|网络适配器',
    routes:'Routes|Маршруты|Routen|Routes|Rutas|路由', hosts:'/etc/hosts',
    history:'Update history|История обновлений|Updateverlauf|Historique des mises à jour|Historial de actualizaciones|更新历史',
    drivers:'System extensions|Расширения системы|Systemerweiterungen|Extensions système|Extensiones del sistema|系统扩展',
    kernel:'Loaded kernel extensions|Загруженные расширения ядра|Geladene Kernel-Erweiterungen|Extensions du noyau chargées|Extensiones del kernel cargadas|已加载内核扩展',
    volumes:'Disks & volumes|Диски и тома|Festplatten und Volumes|Disques et volumes|Discos y volúmenes|磁盘与宗卷',
    'root-disk':'Startup disk|Загрузочный диск|Startvolume|Disque de démarrage|Disco de arranque|启动磁盘',
    snapshots:'Local snapshots|Локальные снимки|Lokale Schnappschüsse|Instantanés locaux|Instantáneas locales|本地快照',
    snapshot:'Create local snapshot|Создать локальный снимок|Lokalen Schnappschuss erstellen|Créer un instantané local|Crear instantánea local|创建本地快照',
    backups:'Time Machine status|Статус Time Machine|Time Machine-Status|État de Time Machine|Estado de Time Machine|时间机器状态',
    index:'Spotlight', encryption:'FileVault', services:'User services|Службы пользователя|Benutzerdienste|Services utilisateur|Servicios de usuario|用户服务',
    hardware:'Mac & macOS|Mac и macOS|Mac & macOS|Mac et macOS|Mac y macOS|Mac 和 macOS',
    graphics:'Graphics & audio|Графика и звук|Grafik und Audio|Graphismes et audio|Gráficos y sonido|图形与音频',
    usb:'USB · Thunderbolt', energy:'Power sources|Источники питания|Stromquellen|Sources d’alimentation|Fuentes de energía|电源信息',
    'control-center':'Control Center|Пункт управления|Kontrollzentrum|Centre de contrôle|Centro de control|控制中心',
    'startup-disk':'Startup disk settings|Выбор загрузочного диска|Startvolume ändern|Disque de démarrage|Elegir disco de arranque|启动磁盘设置',
    'printers-report':'Installed printers|Установленные принтеры|Installierte Drucker|Imprimantes installées|Impresoras instaladas|已安装打印机',
    'bluetooth-report':'Bluetooth devices|Устройства Bluetooth|Bluetooth-Geräte|Appareils Bluetooth|Dispositivos Bluetooth|蓝牙设备',
    'network-report':'Network details|Сведения о сети|Netzwerkdetails|Détails du réseau|Detalles de red|网络详情',
    receipts:'Installed packages|Установленные пакеты|Installierte Pakete|Paquets installés|Paquetes instalados|已安装软件包',
    schedule:'Sleep & wake schedule|Расписание сна и пробуждения|Ruhezeitplan|Veille et réveil|Reposo y activación|睡眠与唤醒计划',
    thermal:'Thermal status|Температурный режим|Thermischer Zustand|État thermique|Estado térmico|散热状态',
    crashes:'Recent crash reports|Последние отчёты о сбоях|Absturzberichte|Rapports de plantage récents|Fallos recientes|最近的崩溃报告',
    pkg:'Check installer (.pkg)…|Проверить установщик (.pkg)…|Installationspaket prüfen…|Vérifier le paquet (.pkg)…|Comprobar paquete (.pkg)…|验证安装包 (.pkg)…'
  };
  const groups = {
    appearance: {finder:'folders', desktop:'image wallpaper display appearance lock control-center', dock:'dock', pointer:'pointer mouse trackpad accessibility'},
    system: {general:'update accounts privacy notifications region clock sound accessibility spotlight', network:'network wifi sharing :interfaces :dns :routes :hosts :network-report',
             power:'power lock :sleep :battery :assertions :schedule :thermal', typing:'keyboard', documents:'storage'},
    device: {hardware:':hardware :graphics :usb :energy :storage :bluetooth-report :printers-report info', drivers:':drivers :kernel :history :receipts pkg update bluetooth printers midi login',
             diagnostics:'monitor console :crashes :services :memory :swap :index :encryption :volumes :root-disk',
             recovery:'disk backup migration startup-disk :backups :snapshots snapshot'}
  };

  function summary(data) {
    if(!data)return '';
    const time=data.uptime;
    const uptime=time==null?'':Math.floor(time/3600)+' '+L('h|ч|Std.|h|h|小时')+' '+Math.floor(time%3600/60)+' '+L('min|мин|Min.|min|min|分钟');
    const rows=[
      ['Mac',data.model],['macOS',[data.version,data.build].filter(Boolean).join(' · ')],
      ['CPU',data.cpu],[L('Logical cores|Логические ядра|Logische Kerne|Cœurs logiques|Núcleos lógicos|逻辑核心'),data.cores],
      [L(act.memory),data.memory?fmt(data.memory):''],[L('Uptime|Время работы|Laufzeit|Durée de fonctionnement|Tiempo activo|运行时间'),uptime]
    ];
    return `<div class="grid" style="margin-bottom:16px">${rows.filter(([,v])=>v).map(([label,v])=>
      `<div><div class="muted small">${label}</div><b>${esc(v)}</b></div>`).join('')}</div>`;
  }

  async function dns(root) {
    const auto = L('Automatic|Автоматически|Automatisch|Automatique|Automático|自动');
    const manual = L('Custom|Свои адреса|Eigene|Personnalisé|Personalizado|自定');
    const providers = [['Cloudflare','1.1.1.1 1.0.0.1'], ['Quad9','9.9.9.9 149.112.112.112'],
                       ['Google','8.8.8.8 8.8.4.4'], ['OpenDNS','208.67.222.222 208.67.220.220']];
    const services = await call('services');
    if (!services.length) { root.textContent = none(); return; }
    root.innerHTML = `<div class="stack"><div class="row"><strong>DNS</strong><select class="grow">${
        services.map(s => `<option>${esc(s)}</option>`).join('')}</select><button>${refresh()}</button></div>
        <span class="muted small"></span><div class="row wrap"><select>
        <option value="custom">${manual}</option><option value="">${auto}</option>
        ${providers.map(([name, value]) => `<option value="${value}">${name}</option>`).join('')}</select>
        <input class="grow" placeholder="IPv4, IPv6"><button class="primary">${apply()}</button><button>${undo()}</button></div>
        <div class="small muted">${L('If access is denied, use Network → Details → DNS.|При отказе в доступе откройте «Сеть» → «Подробнее» → DNS.|Bei fehlenden Rechten Netzwerk → Details → DNS öffnen.|En cas de refus, ouvrir Réseau → Détails → DNS.|Si se deniega el acceso, abre Red → Detalles → DNS.|如被拒绝，请打开网络 → 详细信息 → DNS。')}</div></div>`;
    const [service, provider] = root.querySelectorAll('select');
    const [reload, commit, revert] = root.querySelectorAll('button');
    const input = root.querySelector('input'), state = root.querySelector('span');
    const format = arr => arr.join(', ') || auto;
    let data;
    const read = async () => {
      service.disabled = reload.disabled = commit.disabled = revert.disabled = true;
      state.textContent = loading();
      try {
        data = await call('dns',{service:service.value});
        state.textContent = service.value + ' · ' + format(data.current);
        input.value = data.current.join(' ');
        provider.value = data.current.length ? 'custom' : '';
        input.disabled = !data.current.length;
        commit.disabled = false;
        revert.disabled = !data.undo;
      } catch (e) { state.textContent = e.message; }
      finally { service.disabled = reload.disabled = false; }
    };
    service.onchange = reload.onclick = read;
    provider.onchange = () => {
      input.disabled = !provider.value;
      input.value = provider.value === 'custom' ? '' : provider.value;
      if (provider.value === 'custom') input.focus();
    };
    async function set(after) {
      const current = data.current, name = service.value;
      if (!await ask('DNS · ' + name, format(current) + ' → ' + format(after), apply())) return;
      commit.disabled = revert.disabled = service.disabled = reload.disabled = true;
      try { await call('set_dns', {service:name,before:current,after}); }
      finally { await read(); }
    }
    commit.onclick = () => {
      const next = input.value.split(/[\s,]+/).filter(Boolean);
      if (!next.length && provider.value !== '') { input.focus(); return; }
      return set(next);
    };
    revert.onclick = () => set(data.undo);
    await read();
  }

  for (const [section, items] of Object.entries(groups)) {
    page(section, async (root, params = {}) => {
      const pending = new Map(), tabs = Object.keys(items);
      let active = tabs.includes(params.tab) ? params.tab : tabs[0];
      let meta = {values:{},groups:{},labels:{},choices:{},undo:[]};
      let overview;
      root.innerHTML = `<div class="toolbar"><input class="grow" type="search" placeholder="${search()}"><button>${refresh()}</button><button hidden>${undo()}</button></div>
        <div class="toolbar pref-tools"></div><div class="pref-content"></div>
        <div class="pref-changes" hidden><div class="row"><strong class="grow"></strong><button>${L('Reset|Сбросить|Zurücksetzen|Réinitialiser|Restablecer|重置')}</button><button class="primary">${apply()}</button></div></div>`;
      const input = root.querySelector('input'), switches = root.querySelector('.pref-tools');
      const body = root.querySelector('.pref-content'), bar = root.querySelector('.pref-changes');
      const [reload, revert, reset, commit] = root.querySelectorAll('button');
      input.value = params.query || '';
      const name = key => title(key, meta.labels[key] || meta.choices?.[key]?.title || key);
      const staged = () => {
        bar.hidden = !pending.size;
        bar.querySelector('strong').textContent = L('Changes|Изменений|Änderungen|Modifications|Cambios|更改') + ' · ' + pending.size;
      };
      const redraw = () => {
        const q = input.value.trim().toLowerCase(), matches = s => !q || s.toLowerCase().includes(q);
        switches.innerHTML = tabs.map(group => `<button data-tab="${group}" aria-pressed="${!q && group === active}">${L(names[group])}</button>`).join('');
        body.innerHTML = '';
        for (const [group, tools] of Object.entries(items)) {
          if (!q && group !== active) continue;
          const all = matches(L(names[group]));
          const keys = Object.keys(meta.values).filter(k => meta.groups[k] === group && (all || matches(name(k) + ' ' + k + ' ' + meta.labels[k])));
          const choices = Object.keys(meta.choices || {}).filter(k => meta.choices[k].group === group &&
            (all || matches(name(k) + ' ' + k + ' ' + meta.choices[k].title)));
          const actions = tools.split(' ').map(tool => [tool, L(act[tool.replace(':','')])]).filter(([tool, label]) => all || matches(tool + ' ' + label));
          if (!keys.length && !choices.length && !actions.length && !(group === 'network' && matches('DNS'))) continue;
          const card = document.createElement('div');
          card.className = 'card';
          card.innerHTML = `<h3>${L(names[group])}</h3>
            ${group==='hardware'&&!q?summary(overview):''}
            <div class="pref-actions">${actions.map(([tool, label]) =>
              `<button data-tool="${tool}">${label}<span class="muted">${tool.startsWith(':')?'⌄':'↗'}</span></button>`).join('')}</div>
            <div class="pref-output"></div>
            ${choices.map(key => {
              const {value,codes} = meta.choices[key];
              const selected = pending.get(key) ?? value;
              return `<label class="item pref-choice"><span class="grow ${pending.has(key)?'pref-staged':''}">${esc(name(key))}</span>
                <i class="pref-dot" style="background:${colors[selected] || 'transparent'}" ${colors[selected]?'':'hidden'}></i>
                <select data-key="${key}">
                ${value===null?`<option value="" ${!selected?'selected':''}>${choiceName(null)}</option>`:''}
                ${codes.map(v=>`<option value="${esc(v)}" ${v===selected?'selected':''}>${choiceName(v)}</option>`).join('')}
                </select></label>`;
            }).join('')}
            ${keys.map(key => {
              const auto = key === 'app-theme' && !meta.manual;
              return `<label class="item"><span class="grow ${pending.has(key)?'pref-staged':''}">${esc(name(key))}
                ${auto ? '<small> · Auto</small>' : ''}</span><input class="pref-switch" type="checkbox" role="switch" data-key="${key}"
                ${(pending.get(key) ?? meta.values[key]) ? 'checked':''} ${auto?'disabled':''}></label>`;
            }).join('')}
            ${keys.length || choices.length?`<p class="muted small">${L('Some settings take effect the next time you sign in.|Часть настроек вступит в силу после следующего входа.|Einige Änderungen greifen nach erneuter Anmeldung.|Certaines modifications nécessitent une reconnexion.|Algunos ajustes requieren volver a iniciar sesión.|部分设置会在下次登录后生效。')}</p>`:''}`;
          body.append(card);
          if (group === 'network' && (all || matches('DNS'))) {
            const box = document.createElement('div');
            box.style.marginTop = '14px';
            card.append(box);
            dns(box).catch(e => { box.textContent = e.message; });
          }
        }
        if (!body.children.length) body.innerHTML = `<div class="empty">${none()}</div>`;
        staged();
      };
      const load = async () => {
        body.textContent = loading();
        if (section !== 'device') {
          try { meta = await call('options'); }
          catch (e) { toast(e.message); }
        } else {
          try { overview = await call('overview'); }
          catch (e) { toast(e.message); }
        }
        revert.hidden = !meta.undo.length;
        redraw();
      };
      const report = async (container, id) => {
        const el = document.createElement('div');
        container.replaceChildren(el);
        el.innerHTML = `<div class="row wrap" style="margin-top:12px"><strong class="grow">${L(act[id])}</strong>
          <input type="search" disabled placeholder="${search()}">
          <button disabled>${L('Copy|Копировать|Kopieren|Copier|Copiar|复制')}</button>
          <button disabled>${save()}…</button><button>×</button></div><pre class="pref-report">${loading()}</pre>`;
        const [copy, exportBtn, close] = el.querySelectorAll('button'), pre = el.querySelector('pre');
        const filter = el.querySelector('input');
        close.onclick = () => el.remove();
        let text;
        try { text = await call('report',{id}); }
        catch (e) { pre.textContent = e.message; return; }
        filter.disabled = !text;
        filter.oninput = () => {
          const q=filter.value.trim().toLowerCase();
          const result=q?text.split('\n').filter(row=>row.toLowerCase().includes(q)).join('\n'):text;
          pre.textContent=result || none();
          copy.disabled=exportBtn.disabled=!result;
        };
        filter.oninput();
        copy.onclick = async () => { if(await api('native.copy',{text:pre.textContent}))toast(done()); };
        exportBtn.onclick = async () => {
          const text=pre.textContent;
          const path = await pick('save', 'ClickNWin-' + id + '.txt');
          if (path) { await api('tools.saveText',{path,text}); toast(path); }
        };
      };
      body.onclick = async e => {
        const button = e.target.closest('[data-tool]');
        if (!button) return;
        const id = button.dataset.tool;
        if (id.startsWith(':')) return report(button.closest('.card').querySelector('.pref-output'), id.slice(1));
        if (id === 'folders') return go('folders');
        if (id === 'pkg') {
          const path=await pick('file');
          if(!path)return;
          button.disabled=true;
          const label=button.innerHTML;
          button.textContent=loading();
          try {
            const review=await call('pkg_review',{path});
            const note=L('Check the publisher before continuing in Installer.|Проверьте издателя перед продолжением в «Установщике».|Prüfe den Herausgeber vor der Installation.|Vérifiez l’éditeur avant de continuer.|Comprueba el editor antes de continuar.|继续安装前请核实发布者。');
            const next=L('Open Installer|Открыть Установщик|Installer öffnen|Ouvrir Programme d’installation|Abrir Instalador|打开安装器');
            if(await ask(next,[note,review.path,fmt(review.size),review.signature].join('\n\n'),next))
              await call('pkg_open',{token:review.token,confirmed:true});
          } finally {button.disabled=false;button.innerHTML=label;}
          return;
        }
        if (id === 'snapshot') {
          const note = L('Time Machine will use available disk space. macOS can remove local snapshots when space runs low.|Time Machine займёт часть места на диске. При нехватке места macOS может удалить локальные снимки.|Time Machine benötigt freien Speicherplatz. macOS kann lokale Schnappschüsse bei Platzmangel löschen.|Time Machine utilise l’espace libre. macOS peut supprimer les instantanés locaux si cet espace manque.|Time Machine usará espacio del disco. macOS puede eliminar instantáneas locales cuando quede poco espacio.|时间机器会使用磁盘空间。空间不足时 macOS 可删除本地快照。');
          if (!await ask('Time Machine',note,L(act.snapshot))) return;
          button.disabled = true;
          try { toast((await call('time_machine_snapshot')).join('\n')); }
          finally { button.disabled = false; }
          return;
        }
        if (id === 'image') {
          const path = await pick('file');
          if (path && await ask(L(act.image),path,apply())) await call('wallpaper',{path});
          return;
        }
        await open(id);
      };
      body.onchange = e => {
        const key = e.target.dataset.key;
        if (!key) return;
        const choice = meta.choices?.[key];
        const next = choice ? (e.target.value || null) : e.target.checked;
        if ((choice ? choice.value : meta.values[key]) === next) pending.delete(key);
        else pending.set(key,next);
        if (choice) {
          const swatch=e.target.closest('label').querySelector('.pref-dot');
          swatch.hidden=!colors[next];
          swatch.style.background=colors[next]||'transparent';
        }
        e.target.closest('label').querySelector('span').classList.toggle('pref-staged', pending.has(key));
        staged();
      };
      switches.onclick = e => {
        if (e.target.dataset.tab) { active = e.target.dataset.tab; input.value = ''; redraw(); }
      };
      const change = async (action, args) => {
        reset.disabled = commit.disabled = reload.disabled = revert.disabled = true;
        try {
          const res = await call(action,args);
          toast(apply() + ' · ' + res.changed.length);
          pending.clear();
          await load();
        } finally { reset.disabled = commit.disabled = reload.disabled = revert.disabled = false; }
      };
      commit.onclick = async () => {
        const values={}, choices={};
        const text = [...pending].map(([key,v]) => {
          const choice = meta.choices?.[key];
          (choice ? choices : values)[key] = v;
          return name(key) + ' → ' + (choice ? choiceName(v) : yes(v));
        }).join('\n');
        if (await ask(apply(), text, apply())) await change('apply',{values,choices});
      };
      revert.onclick = async () => {
        if (await ask(undo(), meta.undo.map(name).join('\n'),undo())) await change('undo',{expected:meta.undo});
      };
      input.oninput = redraw;
      reset.onclick = () => { pending.clear(); redraw(); };
      reload.onclick = () => { pending.clear(); return load(); };
      await load();
    });
  }

  page('startup', async root => {
    const add = L('Add app…|Добавить приложение…|App hinzufügen…|Ajouter une app…|Añadir app…|添加应用…');
    const all=L('All|Все|Alle|Tous|Todos|全部');
    const jobsTitle=L('Background services|Фоновые службы|Hintergrunddienste|Services d’arrière-plan|Servicios en segundo plano|后台服务');
    const sources={user:'~/Library/LaunchAgents',agent:'/Library/LaunchAgents',daemon:'/Library/LaunchDaemons'};
    root.innerHTML = `<div class="toolbar"><button class="primary">${add}</button><button>${refresh()}</button><button>${L(act.login)} ↗</button>
       <button>${save()} XML</button><button>${L('Import|Импорт|Import|Importer|Importar|导入')} XML</button></div>
       <div class="card"><div class="row wrap"><strong class="grow">${L('Open at Login|Открывать при входе|Bei Anmeldung öffnen|Ouvrir à la connexion|Abrir al iniciar sesión|登录时打开')}</strong>
       <select><option value="">${all}</option><option value="1">${yes(true)}</option><option value="0">${yes(false)}</option></select>
       <input type="search" placeholder="${search()}"></div>
       <p class="muted small">${L('System Events needs Automation permission. Manage background helpers in Login Items.|Для System Events нужен доступ к автоматизации. Фоновые службы доступны в «Объектах входа».|System Events benötigt die Freigabe für Automation. Hintergrunddienste unter Anmeldeobjekte verwalten.|Autorisez l’automatisation pour System Events. Gérez les services dans Ouverture.|Permite automatización a System Events. Gestiona servicios en Ítems de inicio.|请允许 System Events 自动化。在登录项中管理后台服务。')}</p>
       <div class="pref-preview"></div><div class="pref-list"></div></div>
       <details class="card"><summary>${jobsTitle}</summary>
       <div class="toolbar"><input type="search" class="grow" placeholder="${search()}">
       <select><option value="">${all}</option>${Object.entries(sources).map(([k,v])=>`<option value="${k}">${v}</option>`).join('')}</select>
       <button>${refresh()}</button></div><div class="pref-jobs"></div></details>`;
    const [plus, reload, settings, saveBtn, loadBtn] = root.querySelectorAll('button');
    const input = root.querySelector('input'), list = root.querySelector('.pref-list'), preview = root.querySelector('.pref-preview');
    const status=root.querySelector('select'), jobs=root.querySelector('details');
    const query=jobs.querySelector('input'), scope=jobs.querySelector('select'), output=jobs.querySelector('.pref-jobs');
    let items = [], services=[];
    const statusNames={
      loaded:L('Loaded|Загружена|Geladen|Chargé|Cargado|已加载'),
      running:L('Running|Запущена|Aktiv|En cours|En ejecución|运行中'),
      scheduled:L('Scheduled|По расписанию|Geplant|Planifié|Programado|定时')
    };
    const detail = row => `<div class="grow pref-path"><strong>${esc(row.name || row.id || '—')}</strong><div class="muted small">${esc(row.path)}</div></div>`;
    const render = () => {
      const q = input.value.toLowerCase();
      list.innerHTML = items.map((row,i) => (!status.value||Number(status.value)===Number(row.enabled)) &&
          (row.name + ' ' + row.path+' '+(row.id||'')).toLowerCase().includes(q) ?
          `<div class="item">${detail(row)}${row.path?`<button data-reveal="${i}">Finder ↗</button>`:''}<button data-row="${i}" ${!row.id?'disabled':''}>${yes(row.enabled)}</button></div>` : '').join('') || `<div class="empty">${none()}</div>`;
    };
    const drawJobs=()=>{
      const q=query.value.toLowerCase();
      output.innerHTML=services.map((row,i)=>(!scope.value||row.source===scope.value)&&
        (row.name+' '+row.path).toLowerCase().includes(q)?
        `<div class="item">${detail(row)}<small>${[statusNames[row.state],row.scheduled&&statusNames.scheduled].filter(Boolean).join(' · ')}</small>
        <button data-job="${i}">Finder ↗</button></div>`:'').join('')||`<div class="empty">${none()}</div>`;
    };
    const readJobs=async()=>{
      const button=jobs.querySelector('button');
      query.disabled=scope.disabled=button.disabled=true;
      output.textContent=loading();
      try { services=await call('jobs');drawJobs();query.disabled=scope.disabled=false; }
      catch(e){output.textContent=e.message;}
      finally{button.disabled=false;}
    };
    jobs.ontoggle=()=>{if(jobs.open&&!services.length)return readJobs();};
    jobs.querySelector('button').onclick=readJobs;
    output.onclick=e=>{
      if(e.target.dataset.job!==undefined)return api('tools.reveal',{path:services[e.target.dataset.job].path});
    };
    query.oninput=scope.onchange=drawJobs;
    const load = async () => {
      preview.innerHTML = '';
      list.textContent = loading();
      status.disabled = input.disabled = plus.disabled = saveBtn.disabled = loadBtn.disabled = reload.disabled = true;
      try {
        items = await call('list');
        status.disabled = input.disabled = plus.disabled = saveBtn.disabled = loadBtn.disabled = false;
        render();
      } catch (e) {
        list.innerHTML = `<p class="pref-path">${esc(e.message)}</p><button>${L('Automation|Автоматизация|Automation|Automatisation|Automatización|自动化')} ↗</button>`;
        list.querySelector('button').onclick = () => open('automation');
      } finally { reload.disabled = false; }
    };
    status.onchange = input.oninput = render;
    reload.onclick = load;
    settings.onclick = () => open('login');
    plus.onclick = async () => {
      const path = await pick('app');
      if (path && await ask(add,path,apply())) { await call('startup_add',{path}); await load(); }
    };
    list.onclick = async e => {
      if(e.target.dataset.reveal!==undefined)return api('tools.reveal',{path:items[e.target.dataset.reveal].path});
      if (e.target.dataset.row === undefined) return;
      const row = items[Number(e.target.dataset.row)];
      if (await ask(row.name + ' → ' + yes(!row.enabled), row.path,apply())) {
        await call('startup_set',{path:row.path,id:row.id,enabled:!row.enabled});
        await load();
      }
    };
    saveBtn.onclick = async () => {
      const path = await pick('save','clicknwin-startup.xml');
      if (!path) return;
      const r = await call('startup_save',{path});
      toast(save() + ' · ' + r.saved + ' · ' + skipped() + ' · ' + r.skipped);
    };
    loadBtn.onclick = async () => {
      const path = await pick('file');
      if (!path) return;
      const {changes,skipped:missing} = await call('startup_preview',{path});
      preview.innerHTML = `<div class="card"><strong>XML · ${changes.length}</strong>
        ${changes.map((row,i) => `<label class="item"><input type="checkbox" value="${i}">${detail(row)}<span class="badge">${yes(row.enabled)}</span></label>`).join('')}
        <p class="small muted pref-path">${skipped()} · ${esc(missing.join(', ') || '0')}</p><button class="primary" disabled>${apply()}</button></div>`;
      const btn = preview.querySelector('button');
      preview.onchange = () => { btn.disabled = !preview.querySelector(':checked'); };
      btn.onclick = async () => {
        const rows = [...preview.querySelectorAll(':checked')].map(box => changes[box.value]);
        if (!await ask(apply(), rows.map(r => r.path + ' → ' + yes(r.enabled)).join('\n'), apply())) return;
        btn.disabled = true;
        try { for (const {id,path,enabled} of rows) await call('startup_set',{id,path,enabled}); }
        finally { await load(); }
      };
    };
    await load();
  });
})();

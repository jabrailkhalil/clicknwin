(() => {
  "use strict";
  const labels = {
    Browsers: ["Browsers", "Браузеры", "Browser", "Navigateurs", "Navegadores", "浏览器"],
    Communication: ["Communication", "Общение", "Kommunikation", "Communication", "Comunicación", "通讯"],
    Media: ["Multimedia", "Мультимедиа", "Multimedia", "Multimédia", "Multimedia", "多媒体"],
    Files: ["Files & storage", "Файлы и диски", "Dateien & Speicher", "Fichiers et stockage", "Archivos y discos", "文件与存储"],
    Security: ["Security", "Безопасность", "Sicherheit", "Sécurité", "Seguridad", "安全"],
    Utilities: ["Utilities", "Утилиты", "Dienstprogramme", "Utilitaires", "Utilidades", "实用工具"],
    Documents: ["Documents", "Документы", "Dokumente", "Documents", "Documentos", "文档"],
    Design: ["Design", "Дизайн", "Design", "Création", "Diseño", "设计"],
    Games: ["Games", "Игры", "Spiele", "Jeux", "Juegos", "游戏"],
    Development: ["Development", "Разработка", "Entwicklung", "Développement", "Desarrollo", "开发"],
    Terminal: ["Terminal", "Терминал", "Terminal", "Terminal", "Terminal", "终端"],
    Servers: ["Servers", "Серверы", "Server", "Serveurs", "Servidores", "服务器"],
    Diagnostics: ["Diagnostics", "Диагностика", "Diagnose", "Diagnostic", "Diagnóstico", "诊断"],
    search: ["Find an app", "Найти приложение", "App suchen", "Rechercher une app", "Buscar una app", "搜索应用"],
    all: ["All apps", "Все", "Alle Apps", "Toutes", "Todas", "全部应用"],
    macApps: ["Apps for Mac", "Приложения для Mac", "Apps für Mac", "Apps pour Mac", "Apps para Mac", "Mac 应用"],
    cli: ["Command-line tools", "Инструменты CLI", "Terminalwerkzeuge", "Outils en ligne de commande", "Herramientas CLI", "命令行工具"],
    allTypes: ["Entire catalog", "Весь каталог", "Gesamter Katalog", "Tout le catalogue", "Todo el catálogo", "完整目录"],
    manage: ["Manage", "Управление", "Verwalten", "Gérer", "Gestionar", "管理"],
    formula_remove: ["Uninstall", "Удалить", "Deinstallieren", "Désinstaller", "Desinstalar", "卸载"],
    formula_reinstall: ["Reinstall", "Переустановить", "Neu installieren", "Réinstaller", "Reinstalar", "重新安装"],
    dependency: ["Installed as a dependency", "Установлено как зависимость", "Als Abhängigkeit installiert", "Installé comme dépendance", "Instalado como dependencia", "作为依赖项安装"],
    dependents: ["Required by", "Требуется для", "Benötigt von", "Requis par", "Necesario para", "依赖此软件包"],
    pinned: ["Pinned version", "Версия закреплена", "Version fixiert", "Version épinglée", "Versión fijada", "版本已固定"],
    active: ["Currently running", "Сейчас запущено", "In Verwendung", "En cours d’utilisation", "En uso", "使用中"],
    multiple: ["Multiple versions installed", "Установлено несколько версий", "Mehrere Versionen installiert", "Plusieurs versions installées", "Varias versiones instaladas", "已安装多个版本"],
    permanent: [
      "Homebrew permanently removes this formula. It cannot be restored from Trash. Automatic removal of dependencies is disabled.",
      "Homebrew удалит пакет без возможности восстановления из корзины. Автоудаление зависимостей отключено.",
      "Homebrew entfernt das Paket endgültig. Es gelangt nicht in den Papierkorb. Abhängigkeiten bleiben erhalten.",
      "Homebrew supprime définitivement le paquet sans passer par la corbeille. Les dépendances sont conservées.",
      "Homebrew elimina el paquete de forma permanente, sin pasar por la papelera. Las dependencias se conservan.",
      "Homebrew 将永久删除此软件包，无法从废纸篓恢复。已禁用自动移除依赖项。"
    ],
    replace: [
      "Homebrew will replace this formula with its current release. If installation fails, the old version may be unavailable.",
      "Homebrew заменит пакет актуальной версией. Если установка не завершится, прежняя версия может стать недоступна.",
      "Homebrew ersetzt das Paket durch die aktuelle Version. Bei einem Fehler kann die alte Version verloren gehen.",
      "Homebrew réinstallera la version actuelle. En cas d’échec, l’ancienne version peut ne plus être disponible.",
      "Homebrew reinstalará la versión actual. Si falla, es posible que la anterior no esté disponible.",
      "Homebrew 将使用当前版本重新安装。如果安装失败，旧版本可能无法使用。"
    ],
    ignore: ["Ignore updates", "Игнорировать обновления", "Updates ignorieren", "Ignorer les mises à jour", "Ignorar actualizaciones", "忽略更新"],
    ignored: ["Ignored", "Исключения", "Ignoriert", "Exclusions", "Excluidos", "已忽略"],
    restore: ["Restore", "Вернуть", "Wieder aufnehmen", "Rétablir", "Restaurar", "恢复"],
    clearLog: ["Clear package history", "Очистить историю пакетов", "Paketverlauf leeren", "Effacer l’historique des paquets", "Borrar historial de paquetes", "清空软件包历史"],
    partial: ["Partially completed", "Выполнено частично", "Teilweise erledigt", "En partie terminé", "Parcialmente completado", "部分完成"],
    "local-app": ["Local app", "Локальное приложение", "Lokale App", "App locale", "App local", "本地应用"],
    groups: ["All categories", "Все категории", "Alle Kategorien", "Toutes les catégories", "Todas las categorías", "全部类别"],
    available: ["Available", "Доступные", "Verfügbar", "Disponibles", "Disponibles", "可用"],
    installed: ["Installed", "Установлены", "Installiert", "Installées", "Instaladas", "已安装"],
    stars: ["Favorites", "Избранное", "Favoriten", "Favoris", "Favoritas", "收藏"],
    chosen: ["Selected", "Выбрано", "Ausgewählt", "Sélection", "Selección", "已选择"],
    install: ["Install", "Установить", "Installieren", "Installer", "Instalar", "安装"],
    download: ["Download ZIP", "Скачать ZIP", "ZIP laden", "Télécharger le ZIP", "Descargar ZIP", "下载 ZIP"],
    bundled: ["Save ZIP", "Сохранить ZIP", "ZIP sichern", "Enregistrer le ZIP", "Guardar ZIP", "保存 ZIP"],
    preview: ["Test build", "Тестовая версия", "Testversion", "Version de test", "Versión de prueba", "测试版"],
    privacy: ["Privacy controls for Mac and Firefox", "Настройки приватности Mac и Firefox", "Datenschutz für Mac und Firefox", "Confidentialité sur Mac et Firefox", "Privacidad para Mac y Firefox", "Mac 和 Firefox 隐私设置"],
    localZip: [
      "cliknwin will verify the bundled test build and save a ZIP in Downloads. Open the ZIP and move Shifrus to Applications if you want to install it.",
      "cliknwin проверит тестовую версию из комплекта и сохранит ZIP в «Загрузки». Для установки откройте архив и перенесите Shifrus в «Программы».",
      "cliknwin prüft die enthaltene Testversion und sichert sie als ZIP in Downloads. Zum Installieren das Archiv öffnen und Shifrus in Programme verschieben.",
      "cliknwin vérifiera la version de test incluse et enregistrera le ZIP dans Téléchargements. Pour installer Shifrus, ouvrez le ZIP et déplacez l’app dans Applications.",
      "cliknwin verificará la versión de prueba incluida y guardará el ZIP en Descargas. Para instalar Shifrus, abre el ZIP y mueve la app a Aplicaciones.",
      "cliknwin 将验证内置的测试版并将 ZIP 保存到下载目录。如需安装，请打开 ZIP 并将 Shifrus 移入应用程序文件夹。"
    ],
    downloaded: ["ZIP saved", "ZIP сохранён", "ZIP gespeichert", "ZIP enregistré", "ZIP guardado", "ZIP 已保存"],
    author: ["Author’s picks", "Программы автора", "Apps des Autors", "Apps de l’auteur", "Apps del autor", "作者推荐"],
    github: ["Requires GitHub CLI (gh)", "Нужен GitHub CLI (gh)", "GitHub CLI (gh) erforderlich", "GitHub CLI (gh) requis", "Requiere GitHub CLI (gh)", "需要 GitHub CLI (gh)"],
    archive: [
      "GitHub CLI will save the ZIP to Downloads and reveal it in Finder after checking SHA-256. To install, open the ZIP and move the app to Applications. Follow the macOS security prompts.",
      "GitHub CLI скачает ZIP в «Загрузки». После проверки SHA-256 Finder покажет архив. Для установки откройте его и перенесите приложение в «Программы». Следуйте указаниям безопасности macOS.",
      "GitHub CLI speichert die ZIP in Downloads. Nach der SHA-256-Prüfung zeigt der Finder das Archiv. Öffnen Sie es und verschieben Sie die App in Programme. Beachten Sie die Sicherheitshinweise von macOS.",
      "GitHub CLI enregistre le ZIP dans Téléchargements. Le Finder le montre après vérification SHA-256. Ouvrez le ZIP et déplacez l’app dans Applications. Suivez les consignes de sécurité de macOS.",
      "GitHub CLI guardará el ZIP en Descargas y lo mostrará en Finder tras verificar SHA-256. Abre el ZIP y mueve la app a Aplicaciones. Sigue las instrucciones de seguridad de macOS.",
      "GitHub CLI 会将 ZIP 保存至下载目录并在 SHA-256 验证后在访达中显示。请打开 ZIP，将应用移至应用程序文件夹，并遵循 macOS 安全提示。"
    ],
    reinstall: ["Reinstall", "Переустановить", "Neu installieren", "Réinstaller", "Reinstalar", "重新安装"],
    receipt: ["Receipt only", "Только запись", "Nur Beleg", "Reçu seul", "Solo registro", "仅有安装记录"],
    conflict: ["Ambiguous app", "Совпадение неоднозначно", "App nicht eindeutig", "App ambiguë", "Identidad ambigua", "应用标识不明确"],
    repair: [
      "Homebrew has a receipt, but the app was not found in either Applications folder. Reinstalling removes the previous version, including any copy installed by Homebrew elsewhere. Check its location first.",
      "В Homebrew есть запись, но в обеих папках Applications программа не найдена. При переустановке Homebrew удалит прежнюю версию, даже если она установлена в другой папке. Проверьте её расположение.",
      "Nur ein Homebrew-Beleg wurde gefunden. Die Neuinstallation entfernt die vorige Version, auch an anderen Installationsorten. Prüfen Sie zuerst den Speicherort.",
      "Seul le reçu Homebrew a été trouvé. La réinstallation supprime la version précédente, même installée ailleurs. Vérifiez son emplacement.",
      "Solo se encontró el registro de Homebrew. La reinstalación elimina la versión anterior, aunque esté en otra carpeta. Comprueba su ubicación.",
      "Homebrew 有安装记录，但在两个应用程序目录中都找不到此应用。重新安装会删除旧版本，即便它安装在其他位置。请先核对位置。"
    ],
    fetch: ["Cache downloads", "Скачать в кэш", "Downloads speichern", "Mettre en cache", "Descargar a caché", "下载到缓存"],
    upgrade: ["Update", "Обновить", "Aktualisieren", "Mettre à jour", "Actualizar", "更新"],
    check: ["Check for updates", "Проверить обновления", "Updates suchen", "Vérifier les mises à jour", "Buscar actualizaciones", "检查更新"],
    refresh: ["Refresh", "Обновить список", "Neu laden", "Actualiser", "Recargar", "刷新"],
    clear: ["Clear selection", "Снять выбор", "Auswahl aufheben", "Désélectionner", "Desmarcar", "清空选择"],
    deselect: ["Deselect visible", "Снять с видимых", "Sichtbare abwählen", "Désélectionner la liste", "Desmarcar visibles", "取消可见项"],
    select: ["Select visible", "Выбрать видимые", "Sichtbare auswählen", "Sélectionner la liste", "Seleccionar visibles", "选择可见项"],
    log: ["Package history", "История операций", "Paketverlauf", "Historique des paquets", "Historial de paquetes", "软件包历史"],
    open: ["Open", "Открыть", "Öffnen", "Ouvrir", "Abrir", "打开"],
    ok: ["Done", "Готово", "Fertig", "Terminé", "Listo", "完成"],
    skipped: ["Skipped", "Пропущено", "Übersprungen", "Ignoré", "Omitido", "已跳过"],
    failed: ["Failed", "Ошибка", "Fehler", "Échec", "Error", "失败"],
    stop: ["Stop after this package", "Остановить после пакета", "Nach diesem Paket stoppen", "Arrêter après ce paquet", "Detener tras este paquete", "当前包完成后停止"],
    stopped: ["Queue stopped", "Очередь остановлена", "Warteschlange angehalten", "File arrêtée", "Cola detenida", "队列已停止"],
    empty: ["No matching apps", "Совпадений нет", "Keine passenden Apps", "Aucune app trouvée", "Sin resultados", "没有匹配项"],
    loading: ["Reading applications…", "Считываю список программ…", "Apps werden gelesen…", "Lecture des apps…", "Leyendo apps…", "正在读取应用…"],
    brew: [
      "Homebrew manages packages. ZIP archives can be saved separately.",
      "Для пакетов нужен Homebrew. ZIP с программами автора можно сохранить отдельно.",
      "Homebrew wird für die Paketverwaltung benötigt. Katalog und Favoriten sind verfügbar.",
      "Installez Homebrew pour gérer les paquets. Le catalogue et les favoris restent disponibles.",
      "Necesitas Homebrew para gestionar paquetes. El catálogo y los favoritos siguen disponibles.",
      "管理软件包需要 Homebrew。仍可浏览目录和收藏应用。"
    ],
    caution: [
      "Homebrew may install dependencies and run the publishers’ installers. Some packages require administrator approval.",
      "Homebrew может добавить зависимости и запустить установщики издателей. Для некоторых пакетов нужны права администратора.",
      "Homebrew kann Abhängigkeiten installieren und Herstellerprogramme ausführen. Manche Pakete benötigen Administratorrechte.",
      "Homebrew peut ajouter des dépendances et lancer les installateurs des éditeurs. Des droits administrateur peuvent être requis.",
      "Homebrew puede instalar dependencias y ejecutar instaladores. Algunos paquetes requieren permisos de administrador.",
      "Homebrew 可能会安装依赖项并运行发布者的安装程序。部分软件包需要管理员权限。"
    ],
    cache: [
      "Homebrew will cache the selected packages without installing them. Later installation may still need internet access.",
      "Homebrew скачает пакеты в кэш без установки. При установке всё ещё может понадобиться интернет.",
      "Homebrew speichert die Pakete ohne Installation. Später wird eventuell Internet benötigt.",
      "Homebrew télécharge les paquets sans les installer. Une connexion peut rester nécessaire.",
      "Homebrew descargará los paquetes sin instalarlos. La instalación posterior puede requerir Internet.",
      "Homebrew 将缓存所选软件包但不安装。稍后安装时仍可能需要联网。"
    ],
    source: [
      "Checks catalog packages managed by Homebrew. Apps with their own updater may be omitted.",
      "Проверяются пакеты каталога под управлением Homebrew. Приложения со своим механизмом обновлений могут не попасть в список.",
      "Prüft Katalogpakete von Homebrew. Selbst aktualisierende Apps können fehlen.",
      "Vérifie les paquets du catalogue gérés par Homebrew. Les apps à mise à jour autonome peuvent être exclues.",
      "Comprueba los paquetes del catálogo de Homebrew. Las apps con actualización propia pueden quedar excluidas.",
      "检查 Homebrew 管理的目录软件包。自动更新的应用可能不会列出。"
    ],
    current: ["No updates found", "Обновлений не найдено", "Keine Updates gefunden", "Aucune mise à jour", "Sin actualizaciones", "未找到更新"],
    remove: ["Move to Trash", "В корзину", "In den Papierkorb", "Mettre à la corbeille", "Mover a la papelera", "移到废纸篓"],
    review: ["Review", "Проверить", "Prüfen", "Examiner", "Revisar", "检查"],
    cancel: ["Cancel", "Отмена", "Abbrechen", "Annuler", "Cancelar", "取消"],
    extras: ["Optional app data", "Данные приложения на выбор", "Optionale App-Daten", "Données facultatives", "Datos opcionales", "可选的应用数据"],
    shared: [
      "Other apps may use this bundle ID. Shared data will be kept.",
      "Этот идентификатор могут использовать другие приложения. Общие данные сохранятся.",
      "Andere Apps können dieselbe ID nutzen. Gemeinsame Daten bleiben erhalten.",
      "Cet identifiant peut être partagé. Les données communes sont conservées.",
      "Otras apps pueden usar este identificador. Se conservarán los datos compartidos.",
      "其他应用可能使用相同的标识符。共享数据将保留。"
    ],
    warning: [
      "Quit the app first. Only the bundle and data you choose will go to Trash. Homebrew receipts, system services and subscriptions stay in place.",
      "Сначала закройте программу. В корзину попадут приложение и выбранные данные. Записи Homebrew, системные службы и подписки сохранятся.",
      "Beenden Sie die App. Nur die App und ausgewählte Daten landen im Papierkorb. Homebrew-Einträge, Dienste und Abos bleiben.",
      "Quittez l’app. Seules l’app et les données choisies vont à la corbeille. Les reçus Homebrew, services et abonnements restent.",
      "Cierra la app. Solo la app y los datos elegidos irán a la papelera. Se conservan los registros de Homebrew, servicios y suscripciones.",
      "请先退出应用。仅将应用和所选数据移到废纸篓。Homebrew 记录、系统服务和订阅将保留。"
    ],
    moved: ["Moved to Trash", "Перемещено в корзину", "Im Papierkorb", "Mis à la corbeille", "En la papelera", "已移到废纸篓"],
    safe: ["Protected", "Защищено", "Geschützt", "Protégée", "Protegida", "已保护"]
  };
  const t = key => labels[key] ? tr(...labels[key]) : key;
  const call = (action, data = {}) => api("store." + action, data);
  const own = (map, key) => Object.prototype.hasOwnProperty.call(map, key);
  const selected = new Set();
  // Some Homebrew casks contain a command, SDK or runtime instead of a GUI app.
  const toolCasks = new Set(["codex","claude-code","android-platform-tools","dotnet-sdk","mactex-no-gui",
                             "vagrant","powershell","corretto@8","corretto@21","corretto@25","temurin"]);
  const isTool = x => x.kind === "formula" || toolCasks.has(x.id);
  // Local search metadata is deliberately independent of package resolution.
  const aliases = {
    shifrus:"шифрус шифр защита конфиденциальность приватность безопасность файрфокс privacy firefox shield macos universal test zip",
    translate: "перевод переводчик переводить translate translator clickntranslate",
    beam: "софтбим передача файлов transfer share",
    "google-chrome":"гугл хром googlechrome chromium", firefox:"фаерфокс файрфокс мозилла",
    "firefox@esr":"фаерфокс файрфокс мозилла", "microsoft-edge":"эдж майкрософт",
    "brave-browser":"брейв браве", "visual-studio-code":"vs code vscode редактор",
    "telegram-desktop":"телеграм телега tg", discord:"дискорд", whatsapp:"вотсап ватсап вацап",
    vlc:"видео плеер проигрыватель аудио mp3 mp4 player", iina:"видео плеер проигрыватель player",
    foobar2000:"mp3 музыка плеер аудиоплеер проигрыватель", spotify:"музыка спотифай спотик",
    obs:"обс стрим стриминг screencast", steam:"стим", "epic-games":"эпик геймс epicgames",
    anydesk:"анидеск энидеск удаленный доступ remote desktop", teamviewer:"тимвьювер удаленный доступ remote desktop",
    shottr:"скриншот снимок экрана screenshot", cleanshot:"скриншот снимок экрана screenshot",
    libreoffice:"офис либреофис таблицы презентации office spreadsheets", blender:"блендер",
    chatgpt:"чатгпт чат гпт chat gpt", gh:"github cli гитхаб", github:"гитхаб desktop",
    keka:"zip rar архивы архиватор распаковка archiver", "the-unarchiver":"zip rar архивы архиватор распаковка",
    sevenzip:"7zip 7зип zip rar архивы архиватор распаковка", transmission:"торрент magnet bittorrent",
    iterm2:"терминал консоль terminal", stats:"датчики температура sensors hardware",
    daisydisk:"размер папок занято место disk space", grandperspective:"размер папок занято место disk space"
  };
  const normalized = value => value.toLocaleLowerCase().normalize("NFKD").replace(/\p{M}/gu, "");
  const compact = s => normalized(s).replace(/[^\p{L}\p{N}]+/gu,"");
  const indexed = x => normalized([x.name, x.id, x.group, x.kind, x.windows, x.bundle, x.repo, x.app, x.pkg_app, x.version,
                                    compact(x.name),compact(x.id),x.kind==="bundled"?t("preview"):"",t(x.group), aliases[x.id],
                                    isTool(x) ? "cli " + t("cli") : t("macApps")].join(" "));
  function searchTokens(value) {
    const ru = "йцукенгшщзхъфывапролджэячсмитьбю", en = "qwertyuiop[]asdfghjkl;'zxcvbnm,.";
    return value.trim().toLocaleLowerCase().split(/\s+/).filter(Boolean).map(term => {
      const corrected = term.replace(/[а-яё]/g, c => en[ru.indexOf(c)] || c);
      const reverse = term.replace(/[a-z]/g, c => ru[en.indexOf(c)] || c);
      const mixed = /[a-z]/.test(term) ? term.replace(/[авекмнорстух]/g, c => "abekmhopctyx"["авекмнорстух".indexOf(c)]) : term;
      return [...new Set([term, corrected, mixed, term.length>=3 ? reverse : term].map(normalized))];
    });
  }
  function relevance(x, text, words) {
    if(!words.length)return 0;
    const names=[x.name,x.id,compact(x.name),compact(x.id)].map(normalized);
    let score=0;
    for (const variants of words) {
      let best=Infinity;
      for (const word of variants) {
        if(!text.includes(word))continue;
        const rank=names.includes(word)?0:names.some(n=>n.startsWith(word))?1:
          names.some(n=>n.includes(word))?2:(aliases[x.id]||"").split(" ").includes(word)?3:4;
        best=Math.min(best,rank+(word===variants[0]?0:0.25));
      }
      if(best===Infinity)return Infinity;
      score+=best;
    }
    return score;
  }
  const search = () => `<label class="store-search grow">
    <svg aria-hidden="true" width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="10" cy="10" r="7"/><path d="M15 15L21 21"/></svg>
    <input type="search" maxlength="256" placeholder="${t('search')}" aria-label="${t('search')}" autocomplete="off" spellcheck="false"></label>`;
  const options = keys => keys.map(k => `<option value="${esc(k)}">${esc(t(k))}</option>`).join("");
  const loading = root => root.innerHTML = `<div class="empty">${t("loading")}</div>`;
  const styles = document.createElement("style");
  styles.textContent = `
    .store-title {font-weight:600; overflow-wrap:anywhere}
    .store-path {overflow-wrap:anywhere; unicode-bidi:plaintext}
    .store-icon {display:grid;place-items:center;min-width:34px;height:34px;border-radius:10px;font-size:13px;font-weight:650}
    .store-star {font-size:20px;line-height:1;padding:4px 6px;min-width:30px}
    .store-star[aria-pressed=true] {color:#dc9111}
    .store-item {padding-left:0;padding-right:0}
    .store-search.grow {position:relative;display:flex;align-items:center;min-width:min(100%,225px);flex:1 1 255px}
    .store-search svg {position:absolute;left:12px;color:var(--muted);pointer-events:none}
    .store-search input[type=search] {width:100%;height:37px;padding-left:37px;font-size:15px}
    .store-search:focus-within svg {color:var(--accent)}
    .store-dock .toolbar:has(.store-search) {gap:8px;margin-bottom:10px}
    @media(max-width:1120px){.store-dock .store-search.grow{flex-basis:100%}}
    .store-preview {padding:15px;display:flex;align-items:center;gap:14px;flex-wrap:wrap;border-radius:12px;
      border:1px solid var(--line);background:linear-gradient(120deg,var(--soft),var(--card));margin-bottom:16px}
    .store-preview .grow {flex-basis:190px}
    .store-preview img {width:48px;height:48px}
    .store-preview .badge {color:var(--accent);background:var(--card)}
    .store-preview .store-title {font-size:17px}
    .store-preview p {margin:4px 0}
    .store-item label {cursor:pointer}
    .store-choice {align-self:center;cursor:pointer}
    .store-dock {position:sticky;top:0;z-index:2;background:var(--card);box-shadow:0 3px 12px #0000000a}
    .store-dock .toolbar:last-child {margin:0}
    .store-log {max-height:230px; overflow:auto}
    .store-log summary {cursor:pointer}
    .store-kind {font-weight:600}
    .store-platform {padding:0 3px}
    .store-log pre,.store-note {white-space:pre-wrap;overflow-wrap:anywhere}
    .store-strip {margin-top:8px}
    .store-strip:empty,.store-log:empty {display:none}
    .store-strip progress {width:100%;margin-top:7px}
    .store-note {color:var(--red)}
    .store-extra {align-items:start}
  `;
  document.head.append(styles);
  function glyph(item) {
    let asset;
    if(item.id==="shifrus")asset="shifrus.ico";
    else if(item.id==="translate"||item.id==="beam")asset=item.id==="beam"?"softbeam.ico":"translate.ico";
    else if(item.windows&&!["spotify","fnm","lazygit"].includes(item.id)){
      const source=({"chatgpt":"msstore:9NT1R1C2HH7J","opencode-desktop":"Anomaly.OpenCode"})[item.id]||item.windows;
      asset="catalog/"+source.toLowerCase().replace(":","_")+".png";
    }
    if(asset)return `<img alt="" loading="lazy" width="32" height="32" style="object-fit:contain;flex:none" src="assets/${esc(asset)}">`;
    const hue = [...item.id].reduce((n, c) => (n * 17 + c.charCodeAt(0)) % 360, 20);
    const text = item.kind === "formula" ? ">_" : item.name.slice(0, 2);
    return `<span aria-hidden="true" class="store-icon" style="background:hsla(${hue},70%,55%,.16)">${esc(text)}</span>`;
  }
  function report(rows, data) {
    return rows.map(({id, status, action, detail, time, before, after}) => `
      <div class="store-path small">
        ${time ? esc(new Date(time).toLocaleString()) + " · " : ""}
        ${action ? esc(t(action)) + " · " : ""}
        <b>${esc(data.get(id)?.name || t(id))}</b>
        ${esc([before, after].filter(Boolean).join(" → "))} · <span class="${["failed", "partial"].includes(status) ? 'store-note' : ''}">${esc(t(status))}</span>
        ${detail ? `<pre>${esc(detail)}</pre>` : ""}
      </div>`).join("");
  }

  async function queue(root, action, ids, data, refresh, expected) {
    if (!ids.length) return;
    const local=action==="download"&&ids.length===1&&data.get(ids[0])?.kind==="bundled";
    const actionLabel=t(local?"bundled":action);
    const names = ids.map(id => {
      const item = data.get(id);
      if(local)return `${item.name} ${item.version} · ${fmt(item.size)} · Universal\nSHA-256 · ${item.sha256}`;
      if (expected) return `${item.name} · ${expected[id].current} → ${expected[id].latest}`;
      return item.kind === "github" ? item.name + " " + item.version + " · " + item.repo : item.name + " · " + id;
    }).join("\n");
    const source = local ? "cliknwin" : action === "download" ? "GitHub" : "Homebrew";
    const prompt = local ? "localZip" : action === "download" ? "archive" : action === "fetch" ? "cache" : action === "reinstall" ? "repair" : "caution";
    if (!await ask(`${actionLabel} · ${source}` + (local?"":" · "+ids.length), t(prompt) + "\n\n" + names, actionLabel)) return;
    if (!root.isConnected) return;
    const strip = root.querySelector(".store-strip");
    const controls = [...root.querySelectorAll("button:not(:disabled), select:not(:disabled), input:not(:disabled)")];
    controls.forEach(el => el.disabled = true);
    strip.innerHTML = `<div class="row"><b class="grow">${actionLabel}…</b><button ${local?"hidden":""}>${t("stop")}</button></div><progress></progress>`;
    const stop = strip.querySelector("button");
    stop.onclick = async () => { stop.disabled = true; await call("stop"); };
    let waiting = false;
    const timer = setInterval(async () => {
      if (waiting || !strip.isConnected) return;
      waiting = true;
      try {
        const p = await call("progress");
        if (p.total && strip.isConnected && strip.querySelector("progress")) {
          const bar = strip.querySelector("progress");
          bar.max = p.total;
          bar.value = p.completed;
          strip.querySelector("b").textContent = [actionLabel, p.completed + 1 + "/" + p.total, data.get(p.current)?.name].filter(Boolean).join(" · ");
        }
      } finally { waiting = false; }
    }, 850);
    let response;
    try {
      response = await call(action, {ids, confirmed:true, ...(expected ? {expected} : {})});
    } finally {
      clearInterval(timer);
      strip.replaceChildren();
      controls.forEach(el => el.disabled = false);
    }
    const summary = ["ok", "downloaded", "skipped", "failed"].map(k => [k, response.results.filter(r => r.status === k).length])
      .filter(([,n]) => n).map(([k,n]) => t(k) + " " + n);
    if (response.stopped) summary.push(t("stopped"));
    toast(summary.join(" · "));
    if (action === "install") response.results.filter(x => x.status !== "failed").forEach(x => selected.delete(x.id));
    if (root.isConnected) await refresh(response.results);
  }

  page("store", async (root, params = {}) => {
    loading(root);
    let query = params.query || "", group = "groups", filter = "all", reverse = false;
    let mode = query ? "allTypes" : "macApps", explicitMode = false, generation = 0;
    async function refresh(results = []) {
      const version = ++generation;
      const {catalog, favorites, history, github, brew, macOS, architecture} = await call("catalog");
      if (!root.isConnected || version !== generation) return;
      const data = new Map(catalog.map(x => [x.id, x]));
      const index = new Map(catalog.map(x => [x.id, indexed(x)]));
      const stars = new Set(favorites);
      let blocked = new Set(), installed = {}, launchers = {}, missing = {}, pending = true, issue = "";
      const cpu = architecture === "arm64" ? "Apple Silicon" : "Intel";
      const badge = x => [
        x.minMac ? "macOS " + x.minMac + "+" : "",
        Number.parseInt(macOS) >= x.armFrom ? "Apple Silicon" : "",
        architecture === "arm64" && (x.rosetta || Number.parseInt(macOS) <= x.rosettaThrough) ? "Rosetta 2" : ""
      ].filter(Boolean).map(s => " · " + esc(s)).join("");
      root.innerHTML = `
        <div class="card store-dock">
          <div class="toolbar">
            ${search()}
            <select class="store-kind" aria-label="${t('allTypes')}">${options(["macApps","cli","allTypes"])}</select>
            <select class="store-groups" aria-label="${t('groups')}">${options(["groups", ...new Set(catalog.map(x => x.group))])}</select>
            <select class="store-filter" aria-label="${t('all')}">${options(["all","available","installed","stars","chosen"])}</select>
            <button class="store-sort"></button>
          </div>
          <div class="toolbar">
            <span class="badge store-count"></span><button class="link store-select"></button>
            <span class="grow small store-selected"></span>
            <button class="store-clear">${t("clear")}</button>
            <button class="store-cache">${t("fetch")}</button>
            <button class="primary store-install">${t("install")}</button>
          </div>
          <div class="store-strip"></div>
        </div>
        ${brew ? "" : `<p class="muted small">${t("brew")}</p>`}
        <div class="store-note store-issue"></div>
        <div class="store-log">${report(results, data)}</div>
        <div class="toolbar">
          <button class="link store-refresh">${t("refresh")}</button>
          <span class="grow small muted store-loading" role="status">${t("loading")}</span>
          <span class="small muted store-platform">macOS ${esc(macOS)} · ${cpu} · ${t("allTypes")} ${catalog.length}</span>
        </div>
        ${history.length ? `<details class="store-log card"><summary>${t("log")} · ${history.length}</summary>
          <button class="link store-erase">${t("clearLog")}</button>${report(history, data)}</details>` : ""}
        <div class="card store-list"></div>`;
      const $ = sel => root.querySelector(sel);
      const input = $("input[type=search]"), cat = $(".store-groups"), scope = $(".store-filter");
      const kind = $(".store-kind");
      const list = $(".store-list"), order = $(".store-sort"), install = $(".store-install"), cache = $(".store-cache");
      const bulk = $(".store-select"), clear = $(".store-clear");
      let visible = [];
      const actionable = () => pending || issue || !brew ? [] : visible.filter(x => ["formula","cask"].includes(x.kind) && !own(installed, x.id) && !own(missing, x.id) && !blocked.has(x.id));
      const allSelected = () => actionable().every(x => selected.has(x.id));
      function sync() {
        $(".store-selected").textContent = t("chosen") + " · " + selected.size;
        clear.hidden = !selected.size;
        install.disabled = cache.disabled = pending || !selected.size || !brew || !!issue;
        $(".store-refresh").disabled = pending;
        bulk.hidden = actionable().length === 0;
        bulk.textContent = t(allSelected() ? "deselect" : "select");
      }
      function draw() {
        const words = searchTokens(query);
        const scores = new Map();
        const priority=x=>x.kind==="bundled"?2:x.kind==="github"?1:0;
        visible = catalog.filter(x => {
          if (mode === "cli" && !isTool(x) || mode === "macApps" && isTool(x)) return false;
          if (group !== "groups" && x.group !== group) return false;
          if (filter === "stars" && !stars.has(x.id) || filter === "chosen" && !selected.has(x.id) ||
              filter === "installed" && !own(installed, x.id) || filter === "available" && own(installed, x.id)) return false;
          const score=relevance(x,index.get(x.id),words);
          scores.set(x.id,score);
          return Number.isFinite(score);
        }).sort((a,b) => scores.get(a.id)-scores.get(b.id)||priority(b)-priority(a)||a.name.localeCompare(b.name) * (reverse ? -1 : 1));
        order.textContent = reverse ? "Z ↓ A" : "A ↓ Z";
        $(".store-count").textContent = visible.length;
        const firstGitHub=visible.findIndex(x=>x.kind==="github");
        list.innerHTML = visible.map((x, i) => {
          const present = own(installed, x.id), repair = own(missing, x.id), star = stars.has(x.id), checked = selected.has(x.id);
          if (x.kind==="bundled") {
            return `<article class="store-preview" data-id="${esc(x.id)}">
              ${glyph(x)}
              <div class="grow">
                <div class="row wrap"><span class="store-title">${esc(x.name)} ${esc(x.version)}</span><span class="badge">${t("preview")}</span></div>
                <p>${t("privacy")}</p>
                <span class="muted small">cliknwin · Universal · macOS 13+ · ${fmt(x.size)}</span>
                ${present?`<div class="muted small">${t("installed")} · ${esc(installed[x.id])}</div>`:""}
              </div>
              <div class="row"><button class="primary store-download" ${pending?"disabled":""}>${t("bundled")}</button>
              <button class="link store-star" aria-label="${t("stars")} · ${esc(x.name)}" aria-pressed="${star}">${star?"★":"☆"}</button></div>
            </article>`;
          }
          if (x.kind === "github") {
            const platform = x.id === "beam" ? "Universal" : "macOS 13.4+ · Intel / Apple Silicon";
            return `${i === firstGitHub ? `<div class="row wrap"><b class="grow">${t("author")} · clickn.dev</b>
                ${github ? "" : `<button class="link store-gh">${t("github")}</button>`}</div>` : ""}
              <div class="item store-item" data-id="${esc(x.id)}">
                ${glyph(x)}
                <div class="grow"><b>${esc(x.name)} ${esc(x.version)}</b>
                  <div class="small muted store-path">GitHub · ${esc(x.repo)} · ${platform}</div></div>
                ${present ? `<span class="small muted">${esc(installed[x.id] || t("installed"))}</span>` : ""}
                ${launchers[x.id] ? `<button class="link store-open">${t("open")}</button>` : ""}
                <button class="store-download" ${github && !pending ? "" : "disabled"}>${t("download")}</button>
                <button class="link store-star" aria-label="${t("stars")} · ${esc(x.name)}" aria-pressed="${star}">${star ? "★" : "☆"}</button>
              </div>`;
          }
          return `<div class="item store-item" data-id="${esc(x.id)}">
            <label class="row grow">
              <input class="store-choice" type="checkbox" ${checked ? "checked" : ""} ${pending || issue || !brew || present || repair || blocked.has(x.id) ? "disabled" : ""}>
              ${glyph(x)}
              <span class="grow">
                <span class="store-title">${esc(x.name)}</span><br>
                <span class="small muted store-path">${t(x.group)} · Homebrew ${x.kind} · ${esc(x.id)}${badge(x)}</span>
              </span>
            </label>
            ${present ? `<span class="small muted">${esc(installed[x.id] || t("installed"))}</span>` : ""}
            ${blocked.has(x.id) ? `<span class="small muted">${t("conflict")}</span>` : ""}
            ${repair ? `<span class="small muted">${t("receipt")}</span><button class="link store-repair">${t("reinstall")}</button>` : ""}
            ${present && x.kind === "formula" ? `<button class="link store-manage">${t("manage")}</button>` : ""}
            ${launchers[x.id] ? `<button class="link store-open">${t("open")}</button>` : ""}
            <button class="link store-star" aria-label="${t("stars")} · ${esc(x.name)}" aria-pressed="${star}">${star ? "★" : "☆"}</button>
          </div>`;
        }).join("") || `<div class="empty">${t("empty")}</div>`;
        sync();
      }
      list.onchange = event => {
        if (!event.target.matches("input")) return;
        const id = event.target.closest("[data-id]").dataset.id;
        if (event.target.checked) selected.add(id); else selected.delete(id);
        if (filter === "chosen") draw(); else sync();
      };
      list.onclick = async event => {
        const button = event.target.closest("button");
        if (!button) return;
        if (button.matches(".store-gh")) {
          query = input.value = "GitHub CLI";
          mode = kind.value = "cli";
          group = cat.value = "groups";
          filter = scope.value = "all";
          draw();
          return;
        }
        const id = button.closest("[data-id]").dataset.id;
        if (button.matches(".store-download")) return queue(root, "download", [id], data, refresh);
        if (button.matches(".store-open")) return call("open", {id:launchers[id]});
        if (button.matches(".store-manage")) return go("uninstall", {tab:"formula", id});
        if (button.matches(".store-repair")) return queue(root, "reinstall", [id], data, refresh);
        button.disabled = true;
        try {
          const fresh = await call("favorite", {id, enabled: !stars.has(id)});
          stars.clear();
          fresh.forEach(k => stars.add(k));
          if (filter === "stars") draw();
          else {
            button.textContent = stars.has(id) ? "★" : "☆";
            button.setAttribute("aria-pressed", String(stars.has(id)));
          }
        } finally { button.disabled = false; }
      };
      input.value = query;
      input.oninput = () => {
        query = input.value;
        if (!explicitMode) mode = kind.value = query.trim() || group !== "groups" || filter !== "all" ? "allTypes" : "macApps";
        draw();
      };
      kind.value = mode;
      kind.onchange = () => { explicitMode = true; mode = kind.value; draw(); };
      cat.value = group;
      cat.onchange = () => { group = cat.value; input.oninput(); };
      scope.value = filter;
      scope.onchange = () => { filter = scope.value; input.oninput(); };
      order.onclick = () => { reverse = !reverse; draw(); };
      bulk.onclick = () => {
        const remove = allSelected();
        for (const item of actionable()) {
          if (remove) selected.delete(item.id); else selected.add(item.id);
        }
        draw();
      };
      clear.onclick = () => { selected.clear(); draw(); };
      $(".store-refresh").onclick = () => refresh();
      if (history.length) $(".store-erase").onclick = async () => {
        if (!await ask(t("clearLog"), t("log") + " · " + history.length, t("clearLog")) || !root.isConnected) return;
        await call("clear_history", {confirmed:true});
        if (root.isConnected) await refresh();
      };
      cache.onclick = () => queue(root, "fetch", [...selected], data, refresh);
      install.onclick = () => queue(root, "install", [...selected], data, refresh);
      draw();
      try {
        const snapshot = await call("snapshot");
        if (!list.isConnected || version !== generation) return;
        ({installed, launchers, missing, issue} = snapshot);
        blocked = new Set(snapshot.conflicts);
        for (const id of selected) {
          if (!data.has(id) || own(installed, id) || own(missing, id) || blocked.has(id)) selected.delete(id);
        }
      } catch (error) {
        issue = String(error.message || error);
      }
      if (!list.isConnected || version !== generation) return;
      pending = false;
      $(".store-loading").textContent = "";
      $(".store-issue").textContent = issue;
      draw();
    }
    await refresh();
  });

  page("updates", async root => {
    loading(root);
    const {catalog, brew, ignored} = await call("catalog");
    const data = new Map(catalog.map(x => [x.id,x]));
    root.innerHTML = `<div class="card store-dock">
      <div class="toolbar"><b class="grow">Homebrew</b>
      <button class="store-check">${t("check")}</button>
      <button class="primary store-upgrade" disabled>${t("upgrade")}</button></div>
      <div class="small muted">${t(brew ? "source" : "brew")}</div>
      <div class="store-strip"></div>
      </div>
      <div class="store-log"></div><div class="store-ignored"></div><div class="store-updates"></div>`;
    const check = root.querySelector(".store-check"), upgrade = root.querySelector(".store-upgrade");
    const box = root.querySelector(".store-updates");
    const excluded = root.querySelector(".store-ignored");
    let selection = new Set(), updates = {};
    function showIgnored(keys) {
      excluded.innerHTML = !keys.length ? "" : `<details class="card"><summary>${t("ignored")} · ${keys.length}</summary>${
        keys.map(id => `<div class="item"><span class="grow">${esc(data.get(id).name)}</span>
          <button data-restore="${esc(id)}">${t("restore")}</button></div>`).join("")}</details>`;
    }
    async function setIgnored(id, enabled) {
      if (check.disabled) return;
      check.disabled = upgrade.disabled = true;
      let updated;
      try {
        updated = await call("ignore", {id, enabled});
      } finally {
        check.disabled = false;
        upgrade.disabled = !selection.size;
      }
      if (!root.isConnected) return;
      showIgnored(updated);
      selection.delete(id);
      if (enabled) {
        delete updates[id];
        draw();
      } else await refresh();
    }
    excluded.onclick = event => {
      const restore = event.target.closest("[data-restore]");
      if (restore) return setIgnored(restore.dataset.restore, false);
    };
    box.onclick = event => {
      const ignore = event.target.closest("[data-ignore]");
      if (ignore) return setIgnored(ignore.dataset.ignore, true);
    };
    if (!brew) { check.disabled = true; return; }
    showIgnored(ignored);
    async function refresh(results = []) {
      check.disabled = upgrade.disabled = true;
      selection.clear();
      upgrade.textContent = t("upgrade");
      box.innerHTML = "<progress></progress>";
      root.querySelector(".store-log").innerHTML = report(results, data);
      try {
        updates = await call("updates");
      } catch (error) {
        box.replaceChildren();
        throw error;
      } finally { check.disabled = false; }
      draw();
    }
    function draw() {
      const ids = Object.keys(updates);
      upgrade.disabled = !selection.size;
      upgrade.textContent = t("upgrade") + " · " + selection.size;
      box.innerHTML = ids.length ? `<div class="card">
        <button class="link">${t("select")}</button>
        ${ids.map(id => `<div class="item"><label class="row grow">
          <input type="checkbox" value="${esc(id)}" ${selection.has(id) ? "checked" : ""}>
          ${glyph(data.get(id))}<b class="grow">${esc(data.get(id).name)}</b>
          <span class="small muted">${esc(updates[id].current)} → ${esc(updates[id].latest)}</span>
        </label><button class="link" data-ignore="${esc(id)}">${t("ignore")}</button></div>`).join("")}</div>` : `<div class="empty">${t("current")}</div>`;
      if (!ids.length) return;
      const pick = box.querySelector("button");
      function sync() {
        selection = new Set([...box.querySelectorAll("input:checked")].map(x => x.value));
        upgrade.disabled = check.disabled || selection.size === 0;
        upgrade.textContent = t("upgrade") + " · " + selection.size;
        pick.textContent = t(selection.size === ids.length ? "clear" : "select");
      }
      pick.onclick = () => {
        box.querySelectorAll("input").forEach(i => i.checked = selection.size !== ids.length);
        sync();
      };
      box.onchange = sync;
      sync();
    }
    check.onclick = () => refresh();
    upgrade.onclick = () => queue(root, "upgrade", [...selection], data, refresh,
                                  Object.fromEntries([...selection].map(id => [id,updates[id]])));
  });

  async function formulaManager(root, params) {
    let query = params.query || "", initial = params.id;
    async function refresh() {
      loading(root);
      const {catalog, managed, brew, issue} = await call("list");
      if (!root.isConnected) return;
      const formulas = catalog.filter(x => x.kind === "formula" && own(managed, x.id));
      root.innerHTML = `<div class="toolbar">
        <button class="store-apps">${t("macApps")}</button>
        ${search()}<span class="badge"></span><button class="store-refresh">${t("refresh")}</button>
        </div><p class="small muted">Homebrew · ${t("cli")}</p>
        <div class="store-note">${brew ? esc(issue) : t("brew")}</div><div class="card store-list"></div>`;
      const input = root.querySelector("input"), list = root.querySelector(".store-list");
      root.querySelector(".store-apps").onclick = () => go("uninstall");
      root.querySelector(".store-refresh").onclick = () => refresh();
      input.value = query;
      function draw() {
        const words = searchTokens(query);
        const show = formulas.filter(x => words.every(variants => variants.some(w => indexed(x).includes(w))));
        root.querySelector(".badge").textContent = show.length;
        list.innerHTML = show.map(x => `<div class="item store-item" data-id="${esc(x.id)}">
          ${glyph(x)}<div class="grow"><b>${esc(x.name)}</b>
          <div class="small muted">${esc(x.id)} · ${esc(managed[x.id])}</div></div>
          <button>${t("review")}</button></div>`).join("") || `<div class="empty">${t("empty")}</div>`;
      }
      async function review(id) {
        const item = formulas.find(x => x.id === id);
        if (!item || input.disabled) return;
        root.querySelectorAll("button,input").forEach(el => el.disabled = true);
        root.querySelector(".store-note").textContent = t("loading");
        let info;
        try {
          info = await call("formula_review", {id});
        } finally {
          if (list.isConnected) {
            root.querySelectorAll("button,input").forEach(el => el.disabled = false);
            root.querySelector(".store-note").textContent = "";
          }
        }
        if (!list.isConnected) return;
        const blocked = [
          info.pinned ? t("pinned") : "",
          info.active ? t("active") : "",
          info.versions.length > 1 ? t("multiple") : "",
          info.dependents.length ? t("dependents") + " · " + info.dependents.join(", ") : ""
        ].filter(Boolean);
        root.innerHTML = `<div class="card">
          <h3>${esc(item.name)} · ${esc(info.versions.join(", "))}</h3>
          <p class="small store-path">Homebrew · ${esc(info.location)}</p>
          ${info.dependency ? `<p>${t("dependency")}</p>` : ""}
          ${info.review ? `<p>${t("permanent")}</p>` : `<p class="store-note">${esc(blocked.join("\n"))}</p>`}
          <div class="store-loading small" role="status"></div>
          </div><div class="toolbar">
          <button class="store-back">${t("cancel")}</button><span class="grow"></span>
          ${info.review ? `<button data-action="formula_reinstall">${t("formula_reinstall")}</button>
            <button data-action="formula_remove" class="danger">${t("formula_remove")}</button>` : ""}
          </div>`;
        root.querySelector(".store-back").onclick = () => refresh();
        root.querySelectorAll("[data-action]").forEach(button => button.onclick = async () => {
          const action = button.dataset.action;
          const body = [t(action === "formula_remove" ? "permanent" : "replace"), info.location, info.version].join("\n\n");
          if (!await ask(t(action) + " · " + item.name, body, t(action)) || !button.isConnected) return;
          root.querySelectorAll("button").forEach(el => el.disabled = true);
          root.querySelector(".store-loading").textContent = t(action) + "…";
          try {
            const result = await call(action, {review:info.review, confirmed:true});
            toast([t(result.status), item.name, result.detail].join(" · "));
          } finally {
            if (root.isConnected) await refresh();
          }
        });
      }
      input.oninput = () => { query = input.value; draw(); };
      list.onclick = event => {
        const button = event.target.closest("button");
        if (button) return review(button.closest("[data-id]").dataset.id);
      };
      draw();
      if (initial) {
        const id = initial;
        initial = null;
        await review(id);
      }
    }
    await refresh();
  }

  page("uninstall", async (root, params = {}) => {
    loading(root);
    if (params.tab === "formula") return formulaManager(root, params);
    let query = params.query || "";
    async function refresh(result) {
      const apps = await call("apps");
      root.innerHTML = `<div class="toolbar">
        <button class="store-formulas">Homebrew CLI</button>
        ${search()}<span class="badge"></span><button class="store-refresh">${t("refresh")}</button>
        </div><p class="small muted">/Applications · ~/Applications</p>
        <div class="store-note"></div><div class="card store-list"></div>`;
      if (result) {
        toast(t("moved") + " · " + result.moved);
        root.querySelector(".store-note").textContent = result.errors.join("\n");
      }
      const input = root.querySelector("input"), list = root.querySelector(".store-list");
      root.querySelector(".store-formulas").onclick = () => go("uninstall", {tab:"formula"});
      root.querySelector(".store-refresh").onclick = () => refresh();
      input.value = query;
      function draw() {
        const show = apps.filter(x => (x.path + " " + x.bundle).toLocaleLowerCase().includes(query.trim().toLocaleLowerCase()));
        root.querySelector(".badge").textContent = show.length;
        list.innerHTML = show.map(x => `<div class="item store-item" data-id="${esc(x.id)}">
          <div class="grow">
            <div class="store-title">${esc(x.name)} <span class="small muted">${esc(x.version)}</span></div>
            <div class="small muted store-path">${esc(x.path)}</div>
          </div>
          <button class="link">Finder</button>
          ${x.protected ? `<span class="small muted">${t("safe")}</span>` : `<button>${t("review")}</button>`}
        </div>`).join("") || `<div class="empty">${t("empty")}</div>`;
      }
      input.oninput = () => { query = input.value; draw(); };
      list.onclick = async event => {
        const button = event.target.closest("button");
        if (!button) return;
        const id = button.closest("[data-id]").dataset.id;
        if (button.matches(".link")) return call("reveal", {id});
        button.disabled = true;
        try {
          const preview = await call("inspect", {id});
          if (button.isConnected) showReview(preview);
        } finally { button.disabled = false; }
      };
      draw();
    }
    function showReview({app, review, shared, leftovers}) {
      root.innerHTML = `<div class="card">
        <h3 class="store-path">${esc(app.name)} · ${esc(app.version)}</h3>
        <p class="small muted store-path">${esc(app.bundle)}</p>
        <p class="store-path"><b>${esc(app.path)}</b></p>
        <p>${t("warning")}</p>
        ${shared ? `<p>${t("shared")}</p>` : ""}
        ${leftovers.length ? `<h3>${t("extras")}</h3>` : ""}
        ${leftovers.map((path,i) => `<label class="item store-extra">
          <input type="checkbox" value="${i}"><span class="grow small store-path">${esc(path)}</span>
        </label>`).join("")}
        </div>
        <div class="toolbar">
          <button class="store-back">${t("cancel")}</button>
          <button class="link">Finder</button>
          <span class="grow"></span>
          <button class="danger">${t("remove")}</button>
        </div>`;
      root.querySelector(".store-back").onclick = () => refresh();
      root.querySelector(".link").onclick = () => call("reveal", {id:app.id});
      root.querySelector(".danger").onclick = async () => {
        const selected = [...root.querySelectorAll("input:checked")].map(x => Number(x.value));
        const paths = [app.path, ...selected.map(i => leftovers[i])];
        if (!await ask(t("remove") + " · " + paths.length, paths.join("\n\n"), t("remove"))) return;
        if (!root.isConnected) return;
        root.querySelectorAll("button,input").forEach(el => el.disabled = true);
        let result;
        try {
          result = await call("remove", {review, selected, confirmed:true});
        } finally {
          if (root.isConnected) await refresh(result);
        }
      };
    }
    await refresh();
  });
})();

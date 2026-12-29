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
    groups: ["All categories", "Все категории", "Alle Kategorien", "Toutes les catégories", "Todas las categorías", "全部类别"],
    available: ["Available", "Доступные", "Verfügbar", "Disponibles", "Disponibles", "可用"],
    installed: ["Installed", "Установлены", "Installiert", "Installées", "Instaladas", "已安装"],
    stars: ["Favorites", "Избранное", "Favoriten", "Favoris", "Favoritas", "收藏"],
    chosen: ["Selected", "Выбрано", "Ausgewählt", "Sélection", "Selección", "已选择"],
    install: ["Install", "Установить", "Installieren", "Installer", "Instalar", "安装"],
    download: ["Download ZIP", "Скачать ZIP", "ZIP laden", "Télécharger le ZIP", "Descargar ZIP", "下载 ZIP"],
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
      "Homebrew manages packages. The author’s ZIP downloads use GitHub CLI independently.",
      "Для пакетов нужен Homebrew. ZIP с программами автора загружаются отдельно через GitHub CLI.",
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
  const search = () => `<input class="grow" type="search" maxlength="256" placeholder="${t('search')}" aria-label="${t('search')}">`;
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
    .store-item label {cursor:pointer}
    .store-choice {align-self:center;cursor:pointer}
    .store-dock {position:sticky;top:0;z-index:2;background:var(--card);box-shadow:0 3px 12px #0000000a}
    .store-dock .toolbar:last-child {margin:0}
    .store-log {max-height:230px; overflow:auto}
    .store-log summary {cursor:pointer}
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
    if(item.id==="translate"||item.id==="beam")asset=item.id==="beam"?"softbeam.ico":"translate.ico";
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
    return rows.map(({id, status, action, detail, time}) => `
      <div class="store-path small">
        ${time ? esc(new Date(time).toLocaleString()) + " · " : ""}
        ${action ? esc(t(action)) + " · " : ""}
        <b>${esc(data.get(id)?.name || id)}</b> · <span class="${status === 'failed' ? 'store-note' : ''}">${esc(t(status))}</span>
        ${detail ? `<pre>${esc(detail)}</pre>` : ""}
      </div>`).join("");
  }

  async function queue(root, action, ids, data, refresh) {
    if (!ids.length) return;
    const names = ids.map(id => {
      const item = data.get(id);
      return item.kind === "github" ? item.name + " " + item.version + " · " + item.repo : item.name + " · " + id;
    }).join("\n");
    const source = action === "download" ? "GitHub" : "Homebrew";
    const prompt = action === "download" ? "archive" : action === "fetch" ? "cache" : action === "reinstall" ? "repair" : "caution";
    if (!await ask(`${t(action)} · ${source} · ${ids.length}`, t(prompt) + "\n\n" + names, t(action))) return;
    if (!root.isConnected) return;
    const strip = root.querySelector(".store-strip");
    const controls = [...root.querySelectorAll("button:not(:disabled), select:not(:disabled), input:not(:disabled)")];
    controls.forEach(el => el.disabled = true);
    strip.innerHTML = `<div class="row"><b class="grow">${t(action)}…</b><button>${t("stop")}</button></div><progress></progress>`;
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
          strip.querySelector("b").textContent = [t(p.action), p.completed + 1 + "/" + p.total, data.get(p.current)?.name].filter(Boolean).join(" · ");
        }
      } finally { waiting = false; }
    }, 850);
    let response;
    try {
      response = await call(action, {ids, confirmed:true});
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
    async function refresh(results = []) {
      const inventory = await call("list");
      const {catalog, favorites, installed, launchers, history, brew, issue, github, missing = {}} = inventory;
      const data = new Map(catalog.map(x => [x.id, x]));
      const stars = new Set(favorites);
      const blocked = new Set(inventory.conflicts);
      for (const id of selected) if (own(installed, id) || own(missing, id) || blocked.has(id)) selected.delete(id);
      root.innerHTML = `
        <div class="card store-dock">
          <div class="toolbar">
            ${search()}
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
        ${issue ? `<p class="store-note">${esc(issue)}</p>` : ""}
        <div class="store-log">${report(results, data)}</div>
        <div class="toolbar">
          <button class="link store-refresh">${t("refresh")}</button>
          <span class="grow"></span><span class="small muted">Homebrew · ${catalog.filter(x=>x.kind!=="github").length} &nbsp; GitHub · ${catalog.filter(x=>x.kind==="github").length}</span>
        </div>
        ${history.length ? `<details class="store-log card"><summary>${t("log")}</summary>${report(history, data)}</details>` : ""}
        <div class="card store-list"></div>`;
      const $ = sel => root.querySelector(sel);
      const input = $("input[type=search]"), cat = $(".store-groups"), scope = $(".store-filter");
      const list = $(".store-list"), order = $(".store-sort"), install = $(".store-install"), cache = $(".store-cache");
      const bulk = $(".store-select"), clear = $(".store-clear");
      let visible = [];
      const actionable = () => visible.filter(x => x.kind !== "github" && !own(installed, x.id) && !own(missing, x.id) && !blocked.has(x.id));
      const allSelected = () => actionable().every(x => selected.has(x.id));
      function sync() {
        $(".store-selected").textContent = t("chosen") + " · " + selected.size;
        clear.hidden = !selected.size;
        install.disabled = cache.disabled = !selected.size || !brew || !!issue;
        bulk.hidden = actionable().length === 0;
        bulk.textContent = t(allSelected() ? "deselect" : "select");
      }
      function draw() {
        const words = query.trim().toLocaleLowerCase().split(/\s+/);
        visible = catalog.filter(x => {
          if (group !== "groups" && x.group !== group) return false;
          if (filter === "stars" && !stars.has(x.id) || filter === "chosen" && !selected.has(x.id) ||
              filter === "installed" && !own(installed, x.id) || filter === "available" && own(installed, x.id)) return false;
          const text = [x.name, x.id, x.group, x.kind, x.windows, x.bundle, x.repo, x.app, t(x.group)].join(" ").toLocaleLowerCase();
          return words.every(w => text.includes(w));
        }).sort((a,b) => Number(b.kind === "github") - Number(a.kind === "github") || a.name.localeCompare(b.name) * (reverse ? -1 : 1));
        order.textContent = reverse ? "Z ↓ A" : "A ↓ Z";
        $(".store-count").textContent = visible.length;
        list.innerHTML = visible.map((x, i) => {
          const present = own(installed, x.id), repair = own(missing, x.id), star = stars.has(x.id), checked = selected.has(x.id);
          if (x.kind === "github") {
            const platform = x.id === "beam" ? "Universal" : "macOS 13.4+ · Intel / Apple Silicon";
            return `${i === 0 ? `<div class="row wrap"><b class="grow">${t("author")} · clickn.dev</b>
                ${github ? "" : `<button class="link store-gh">${t("github")}</button>`}</div>` : ""}
              <div class="item store-item" data-id="${esc(x.id)}">
                ${glyph(x)}
                <div class="grow"><b>${esc(x.name)} ${esc(x.version)}</b>
                  <div class="small muted store-path">GitHub · ${esc(x.repo)} · ${platform}</div></div>
                ${present ? `<span class="small muted">${esc(installed[x.id] || t("installed"))}</span>` : ""}
                <button class="store-download" ${github ? "" : "disabled"}>${t("download")}</button>
                <button class="link store-star" aria-label="${t("stars")} · ${esc(x.name)}" aria-pressed="${star}">${star ? "★" : "☆"}</button>
              </div>`;
          }
          return `<div class="item store-item" data-id="${esc(x.id)}">
            <label class="row grow">
              <input class="store-choice" type="checkbox" ${checked ? "checked" : ""} ${present || repair || blocked.has(x.id) ? "disabled" : ""}>
              ${glyph(x)}
              <span class="grow">
                <span class="store-title">${esc(x.name)}</span><br>
                <span class="small muted store-path">${t(x.group)} · ${x.kind} · ${esc(x.id)}</span>
              </span>
            </label>
            ${present ? `<span class="small muted">${esc(installed[x.id] || t("installed"))}</span>` : ""}
            ${blocked.has(x.id) ? `<span class="small muted">${t("conflict")}</span>` : ""}
            ${repair ? `<span class="small muted">${t("receipt")}</span><button class="link store-repair">${t("reinstall")}</button>` : ""}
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
          group = cat.value = "groups";
          filter = scope.value = "all";
          draw();
          return;
        }
        const id = button.closest("[data-id]").dataset.id;
        if (button.matches(".store-download")) return queue(root, "download", [id], data, refresh);
        if (button.matches(".store-open")) return call("open", {id:launchers[id]});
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
      input.oninput = () => { query = input.value; draw(); };
      cat.value = group;
      cat.onchange = () => { group = cat.value; draw(); };
      scope.value = filter;
      scope.onchange = () => { filter = scope.value; draw(); };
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
      cache.onclick = () => queue(root, "fetch", [...selected], data, refresh);
      install.onclick = () => queue(root, "install", [...selected], data, refresh);
      draw();
    }
    await refresh();
  });

  page("updates", async root => {
    loading(root);
    const {catalog, brew, managed} = await call("list");
    const data = new Map(catalog.map(x => [x.id,x]));
    root.innerHTML = `<div class="card store-dock">
      <div class="toolbar"><b class="grow">Homebrew · ${Object.keys(managed).length}</b>
      <button class="store-check">${t("check")}</button>
      <button class="primary store-upgrade" disabled>${t("upgrade")}</button></div>
      <div class="small muted">${t(brew ? "source" : "brew")}</div>
      <div class="store-strip"></div>
      </div>
      <div class="store-log"></div><div class="store-updates"></div>`;
    const check = root.querySelector(".store-check"), upgrade = root.querySelector(".store-upgrade");
    const box = root.querySelector(".store-updates");
    let selection;
    if (!brew) { check.disabled = true; return; }
    async function refresh(results = []) {
      check.disabled = upgrade.disabled = true;
      box.innerHTML = "<progress></progress>";
      root.querySelector(".store-log").innerHTML = report(results, data);
      let updates;
      try {
        updates = await call("updates");
      } catch (error) {
        box.replaceChildren();
        throw error;
      } finally { check.disabled = false; }
      const ids = Object.keys(updates);
      selection = new Set();
      box.innerHTML = ids.length ? `<div class="card">
        <button class="link">${t("select")}</button>
        ${ids.map(id => `<label class="item">
          <input type="checkbox" value="${esc(id)}">
          ${glyph(data.get(id))}<b class="grow">${esc(data.get(id).name)}</b>
          <span class="small muted">${esc(updates[id].current)} → ${esc(updates[id].latest)}</span>
        </label>`).join("")}</div>` : `<div class="empty">${t("current")}</div>`;
      if (!ids.length) return;
      const pick = box.querySelector("button");
      function sync() {
        selection = new Set([...box.querySelectorAll("input:checked")].map(x => x.value));
        upgrade.disabled = selection.size === 0;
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
    upgrade.onclick = () => queue(root, "upgrade", [...selection], data, refresh);
  });

  page("uninstall", async (root, params = {}) => {
    loading(root);
    let query = params.query || "";
    async function refresh(result) {
      const apps = await call("apps");
      root.innerHTML = `<div class="toolbar">
        ${search()}<span class="badge"></span><button>${t("refresh")}</button>
        </div><p class="small muted">/Applications · ~/Applications</p>
        <div class="store-note"></div><div class="card store-list"></div>`;
      if (result) {
        toast(t("moved") + " · " + result.moved);
        root.querySelector(".store-note").textContent = result.errors.join("\n");
      }
      const input = root.querySelector("input"), list = root.querySelector(".store-list");
      root.querySelector("button").onclick = () => refresh();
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

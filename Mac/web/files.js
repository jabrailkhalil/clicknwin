(() => {
  "use strict";
  const call = (action, args) => api("files." + action, args);
  const number = n => Number(n).toLocaleString(lang());
  const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
  const openLabel = () => tr("Open","Открыть","Öffnen","Ouvrir","Abrir","打开");
  const revealLabel = () => tr("Show in Finder","Показать в Finder","Im Finder zeigen","Afficher dans le Finder","Mostrar en Finder","在访达中显示");
  const copyLabel = () => tr("Copy path","Копировать путь","Pfad kopieren","Copier le chemin","Copiar ruta","复制路径");
  const cancel = () => tr("Cancel","Отмена","Abbrechen","Annuler","Cancelar","取消");
  const refresh = () => tr("Refresh","Обновить","Aktualisieren","Actualiser","Actualizar","刷新");
  const choose = () => tr("Choose folder","Выбрать папку","Ordner wählen","Choisir un dossier","Elegir carpeta","选择文件夹");
  const broadScope = (path,home) => !path || path===home || path==="/Users" || path==="/";
  const privateScope = () => `<div class="cf-private">
    <label><input id="cf-private" type="checkbox" aria-describedby="cf-private-tip">${tr(
      "Include private folders","Включить личные папки","Private Ordner einbeziehen",
      "Inclure les dossiers privés","Incluir carpetas privadas","包含个人文件夹")}</label>
    <small id="cf-private-tip">${tr(
      "Choose one folder to limit access. A full scan of Home or the disk may prompt for each folder.",
      "Для точного доступа выберите одну папку. При полном обходе домашней папки или диска macOS может запрашивать разрешения по отдельности.",
      "Ein Ordner begrenzt den Zugriff. Bei einem vollständigen Scan von Benutzerordner oder Laufwerk kann macOS einzeln nachfragen.",
      "Choisissez un seul dossier pour limiter l’accès. Une analyse complète du dossier de départ ou du disque peut demander plusieurs autorisations.",
      "Elige una sola carpeta para limitar el acceso. Al analizar toda la carpeta personal o el disco, macOS puede pedir varios permisos.",
      "选择一个文件夹可限制访问范围。完整扫描个人目录或磁盘时，macOS 可能会分别请求授权。")}</small></div>`;
  const all = () => tr("All","Всё","Alle","Tout","Todo","全部");
  const files = () => tr("Files","Файлы","Dateien","Fichiers","Archivos","文件");
  const folders = () => tr("Folders","Папки","Ordner","Dossiers","Carpetas","文件夹");
  const apps = () => tr("Apps","Программы","Apps","Apps","Apps","应用");
  const copies = () => tr("Duplicates","Дубликаты","Duplikate","Doublons","Duplicados","重复文件");
  const noHits = () => tr("No matches","Ничего не найдено","Keine Treffer","Aucun résultat","Sin resultados","没有结果");
  const scanLabel = () => tr("Scanning","Сканирование","Scan läuft","Analyse","Analizando","正在扫描");
  const skipped = () => tr("Skipped","Пропущено","Übersprungen","Ignorés","Omitidos","已跳过");
  const masks = ["*.pdf","*.docx","*.zip","ext:jpg;png","*.mp4","*.txt !draft"];
  const paths = {
    lens:"M16 16l5 5 M18 10.5a7.5 7.5 0 1 1-15 0 7.5 7.5 0 0 1 15 0Z",
    folder:"M3 19V5h7l2 3h9v11H3Z M3 11h18",
    file:"M6 3h8l5 5v13H6Z M14 3v6h5 M9 13h7 M9 17h4",
    app:"M4 4h6v6H4Z M14 4h6v6h-6Z M4 14h6v6H4Z M14 14h6v6h-6Z",
    copy:"M8 8h12v13H8Z M4 16V4h12",
    open:"M20 4 9 15 M12 4h8v8 M8 5H4v15h15v-4",
    reveal:"M3 18V5h7l2 3h9v3 M11 18H3 M20 16a3.5 3.5 0 1 1-7 0 3.5 3.5 0 0 1 7 0Z M19 19l3 3",
    x:"M6 6l12 12M6 18 18 6",
    refresh:"M20 10a8 8 0 1 0-1 7M20 4v6h-6",
    filters:"M4 7h6m4 0h6M4 17h3m4 0h9M10 5h4v4h-4zM7 15h4v4H7z",
    down:"M12 3v12 M7 10l5 5 5-5 M4 17v4h16v-4",
    desktop:"M3 4h18v13H3Z M12 17v3M8 21h8",
    arrow:"M8 5l7 7-7 7",
    up:"M6 11l6-6 6 6 M12 5v15"
  };
  const icon = (id, n=18) => `<svg width="${n}" height="${n}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${paths[id]}"/></svg>`;
  const ib = (action, label, name=action, key="") => `<button type="button" class="cf-icon" data-action="${action}" title="${esc(label + (key ? '  ' + key : ''))}" aria-label="${esc(label)}">${icon(name)}</button>`;
  const style = document.createElement("style");
  style.textContent = `
    .cf-icon,.cf-badge {display:inline-flex;align-items:center;justify-content:center;flex:none}
    button.cf-icon {width:30px;height:30px;padding:0;border:none;background:none;box-shadow:none;color:var(--muted);border-radius:8px}
    button.cf-icon:hover,button.cf-icon:focus-visible {background:var(--soft);color:var(--ink)}
    .cf-search {display:flex;flex-direction:column;min-width:0;background:var(--card);border:1px solid var(--line);border-radius:16px;box-shadow:0 6px 24px #121e3210;overflow:hidden}
    .cf-search.cf-quick {border:0;border-radius:0;box-shadow:none;max-height:510px}
    .cf-ask {padding:15px 16px 13px 20px;gap:12px;display:flex;align-items:center;color:var(--accent)}
    .cf-ask input {flex:1;min-width:0;padding:0;height:36px;font-size:21px;font-weight:450;background:transparent;border:0;border-radius:0;outline:none!important;box-shadow:none!important;letter-spacing:-.25px}
    .cf-ask input::placeholder {font-weight:400;color:var(--muted)}
    .cf-chips {padding:0 14px 11px;border-bottom:1px solid var(--line);display:flex;align-items:center;gap:4px}
    .cf-chips button,.cf-examples button {display:inline-flex;align-items:center;gap:6px;border-radius:18px;border:1px solid transparent;box-shadow:none;padding:5px 10px;font-size:12px;background:none;color:var(--muted);white-space:nowrap}
    .cf-chips button:hover,.cf-examples button {background:var(--soft);color:var(--ink)}
    .cf-chips button[aria-pressed=true],.cf-examples button:hover {background:var(--accent);color:var(--card)}
    .cf-chips .cf-location {margin-left:auto;min-width:0;max-width:35%;padding-right:3px}
    .cf-cut {overflow:hidden;white-space:nowrap;text-overflow:ellipsis;min-width:0}
    .cf-results {padding:6px 8px;min-height:0;max-height:58vh;overflow-y:auto;overscroll-behavior:contain}
    .cf-quick .cf-results {max-height:343px}
    .cf-private {display:flex;align-items:center;gap:6px 14px;flex-wrap:wrap;margin-bottom:12px}
    .cf-search .cf-private {padding:8px 16px;margin:0;border-bottom:1px solid var(--line);flex:none}
    .cf-private label {display:inline-flex;align-items:center;gap:6px;cursor:pointer;font-size:12px;font-weight:500;color:var(--ink)}
    .cf-private small {flex:1 1 270px;line-height:1.35;font-size:11.5px}
    .cf-private input {flex:none}
    .cf-hit {position:relative;display:flex;align-items:center;padding:9px 10px 9px 14px;gap:12px;border-radius:9px;min-height:57px;cursor:pointer}
    .cf-hit:hover {background:var(--soft)}
    .cf-hit[aria-selected=true] {background:var(--soft);background:color-mix(in srgb,var(--accent) 10%,var(--card))}
    .cf-hit[aria-selected=true]:before {content:"";position:absolute;left:1px;width:3px;border-radius:8px;background:var(--accent);height:28px}
    .cf-hit strong {display:block;font-size:14px;font-weight:560}
    .cf-sub {color:var(--muted);margin-top:3px;font-size:12px}
    .cf-badge {width:34px;height:34px;color:var(--accent);border-radius:9px;background:var(--soft)}
    .cf-badge img {width:32px;height:32px;object-fit:contain}
    .cf-actions {display:flex;gap:3px;visibility:hidden}
    .cf-hit:hover .cf-actions,.cf-hit[aria-selected=true] .cf-actions,.cf-hit:focus-within .cf-actions {visibility:visible}
    .cf-foot,.cf-examples {display:flex;align-items:center;gap:8px;padding:10px 16px;font-size:11px;color:var(--muted)}
    .cf-foot {border-top:1px solid var(--line);white-space:nowrap;min-height:37px}
    .cf-foot kbd {font:inherit;background:var(--soft);border:1px solid var(--line);padding:1px 5px;border-radius:4px;margin-right:3px}
    .cf-examples {padding:7px;flex-wrap:wrap}
    .cf-examples button {font:12px ui-monospace,monospace}
    .cf-more {display:flex;gap:12px;align-items:center;justify-content:center;padding:8px 0}
    .cf-more button {min-width:32px}
    .cf-path {font-size:12px;color:var(--muted);overflow-wrap:anywhere}
    .cf-name {font-size:14px;font-weight:550;overflow-wrap:anywhere}
    .cf-size {font-size:13px;font-variant-numeric:tabular-nums;white-space:nowrap}
    .cf-chart {display:grid;grid-template-columns:minmax(180px, 42%) 1fr;align-items:center;gap:18px}
    .cf-chart svg {width:100%;max-height:285px}
    .cf-chart svg circle[role=button] {cursor:pointer;transition:opacity .15s}
    .cf-chart svg circle[role=button]:hover {opacity:.68}
    .cf-chart svg text {fill:var(--ink)}
    .cf-legend {display:flex;flex-direction:column;gap:2px;min-width:0}
    .cf-legend button,.cf-name-btn {display:flex;align-items:center;text-align:left;background:none;border:none;box-shadow:none;padding:6px;gap:8px}
    .cf-legend button:hover,.cf-name-btn:hover {background:var(--soft);color:var(--accent)}
    .cf-spot {width:9px;height:9px;border-radius:3px;flex:none}
    .cf-map {height:235px;position:relative}
    .cf-map button {position:absolute;border:1px solid var(--card);border-radius:6px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;text-align:left;color:white;box-shadow:none;padding:4px}
    .cf-map button:hover {filter:brightness(1.12)}
    .cf-panel button[aria-pressed=true] {color:var(--card);background:var(--accent);border-color:var(--accent)}
    .cf-panel .item {padding:10px 2px}
    .cf-panel label {display:inline-flex;align-items:center;gap:6px;font-size:13px}
    .cf-panel .toolbar {gap:7px}
    .cf-panel select {max-width:100%}
    .cf-volume {display:flex;align-items:center;text-align:left;gap:12px;width:100%;margin-bottom:10px;padding:14px}
    .cf-volume strong {display:block}
    .cf-volume progress {display:block;margin:7px 0}
    .cf-name-btn svg {flex:none}
    .cf-ask:focus-within>svg {stroke-width:2}
    .cf-advanced {padding:8px 14px;display:flex;flex-wrap:wrap;gap:6px;border-bottom:1px solid var(--line)}
    .cf-advanced select,.cf-advanced button {font-size:12px;padding:4px 7px;max-width:31%}
    .cf-ask [aria-pressed=true] {color:var(--accent);background:var(--soft)}
    .cf-review-anchor {position:sticky;bottom:0;z-index:2}
    .cf-review {background:var(--card);padding:10px;border:1px solid var(--line);border-radius:12px;box-shadow:0 -4px 16px #1324370d}
    .cf-panel details summary {cursor:pointer;color:var(--muted);padding:5px 0}
    .cf-panel details pre {max-height:170px;overflow:auto;white-space:pre-wrap;overflow-wrap:anywhere}
    @media(max-width:685px){.cf-help {display:none}.cf-chips {gap:2px}.cf-chips button {padding:5px 8px}}
  `;
  document.head.append(style);

  const paging = (offset, page, total) => total <= page ? "" : `<div class="cf-more">
    <button data-offset="${offset-page}" ${offset ? "" : "disabled"}>‹</button>
    <span class="muted small">${number(offset+1)}–${number(Math.min(offset+page,total))} / ${number(total)}</span>
    <button data-offset="${offset+page}" ${offset+page >= total ? "disabled" : ""}>›</button></div>`;

  async function perform(action, item, scan) {
    const target = item.shortcut ? {shortcut:item.shortcut} : item.app ? {app:item.path} : {...scan,id:item.id};
    const result = await call(action, target);
    if (action === "copy" && await api("native.copy",{text:result})) {
      toast(tr("Path copied","Путь скопирован","Pfad kopiert","Chemin copié","Ruta copiada","已复制路径"));
    }
  }

  page("search", async (root, params={}) => {
    const quick = Boolean(params.quick);
    const origin = {mode:"search",quick};
    const closed = () => !root.isConnected || (quick && document.hidden);
    let homePath = "";
    let path = params.path || "", kind = "all", selected = 0, items = [], offset = 0;
    let token = "", revision = 0, indexing = false, hint = "", timer, lastScan = 0, epoch = 0, omitted = 0;
    let watching = "", polling = false;
    const $ = sel => root.querySelector(sel);
    const placeholder = tr("Find files, folders and apps","Файлы, папки и программы","Dateien, Ordner und Apps suchen","Fichiers, dossiers et apps","Archivos, carpetas y apps","搜索文件、文件夹和应用");
    const filters = [["all",all()],["app",apps()],["file",files()],["folder",folders()]];
    const filterLabel = tr("Filters","Фильтры","Filter","Filtres","Filtros","筛选");
    root.innerHTML = `<div class="cf-search ${quick?"cf-quick":""}">
      <div class="cf-ask">${icon("lens",25)}
        <input aria-label="${placeholder}" placeholder="${placeholder}" role="combobox" aria-controls="cf-list" aria-expanded="true" spellcheck="false" autocomplete="off" maxlength="1024">
        ${ib("clear",tr("Clear","Очистить","Leeren","Effacer","Borrar","清空"),"x","Esc")}
        ${ib("filters",filterLabel,"filters","⌘⇧F")}
        ${ib("refresh",refresh(),"refresh","⌘R")}
      </div>
      <div class="cf-chips">${filters.map(([id,text])=>`<button data-kind="${id}" aria-pressed="${kind===id}">${id==="all"?"":icon(id,14)}${text}</button>`).join("")}
        <button class="cf-location" data-action="choose" title="${choose()}">${icon("folder",15)}<span class="cf-cut"></span>⌄</button></div>
      ${privateScope()}
      <div class="cf-advanced" hidden>
        <select data-criterion="minimum" aria-label="${sizeLabel()}">${opts([[0,tr("Any size","Любой размер","Alle Größen","Toute taille","Cualquier tamaño","任意大小")],...[1048576,104857600,1073741824].map(n=>[n,"≥ "+fmt(n)])])}</select>
        <select data-criterion="older" aria-label="${ageLabel()}">${pickAge([0,7,30,180,365])}</select>
        <select data-criterion="sort" aria-label="${filterLabel}">${opts([["rank",tr("Relevance","По совпадению","Relevanz","Pertinence","Relevancia","相关性")],["name","A–Z"],["date",tr("Newest","Новые","Neueste","Récents","Recientes","最新")],["size","↓ "+sizeLabel()]])}</select>
        ${ib("reset",tr("Reset","Сбросить","Zurücksetzen","Réinitialiser","Restablecer","重置"),"x")}
      </div>
      <div id="cf-list" class="cf-results" role="listbox"></div>
      <div class="cf-foot"><span class="grow cf-cut"></span><span><kbd>↑↓</kbd></span><span><kbd>↩</kbd>${openLabel()}</span><span><kbd>⌘↩</kbd>Finder</span><span class="cf-help"><kbd>⌘C</kbd>${copyLabel()}</span></div>
    </div>`;
    const input = $(".cf-ask input"), results = $(".cf-results"), foot = $(".cf-foot .grow");
    const includePrivate = $("#cf-private");
    const home = tr("Home","Домашняя папка","Benutzerordner","Dossier de départ","Inicio","个人目录");
    const advanced=$(".cf-advanced"), toggle=$("[data-action=filters]");
    const criteria=()=>Object.fromEntries([...advanced.querySelectorAll("select")].map(s=>[s.dataset.criterion,s.dataset.criterion==="sort"?s.value:Number(s.value)]));
    const filtered=()=>Object.values(criteria()).some(value=>value!==0 && value!=="rank");
    const showFilters=()=>{
      advanced.hidden=!advanced.hidden;
      toggle.setAttribute("aria-expanded",String(!advanced.hidden));
    };
    const shortcuts = [
      ["Desktop",tr("Desktop","Рабочий стол","Schreibtisch","Bureau","Escritorio","桌面"),"desktop"],
      ["Documents",tr("Documents","Документы","Dokumente","Documents","Documentos","文稿"),"folder"],
      ["Pictures",tr("Pictures","Изображения","Bilder","Images","Imágenes","图片"),"folder"],
      ["Downloads",tr("Downloads","Загрузки","Downloads","Téléchargements","Descargas","下载"),"down"]
    ];
    input.value = params.query || "";
    input.focus();
    function scope() {
      $(".cf-location span").textContent = path ? path.split("/").pop() || "/" : home;
      $(".cf-location").title = choose() + (path ? "\n" + path : "");
    }
    function select(index,scroll=true) {
      selected = Math.max(0, Math.min(index,items.length-1));
      results.querySelectorAll(".cf-hit").forEach((el,i)=>el.setAttribute("aria-selected",String(i===selected)));
      const hit = results.querySelector("#cf-hit-" + selected);
      if (hit) {
        input.setAttribute("aria-activedescendant",hit.id);
        if (scroll) hit.scrollIntoView({block:"nearest"});
      } else input.removeAttribute("aria-activedescendant");
    }
    async function icons(version) {
      const bounds=results.getBoundingClientRect();
      const slots = [...results.querySelectorAll(".cf-badge[data-path]")].filter(el=>{
        const area=el.getBoundingClientRect();
        return area.bottom>bounds.top-80 && area.top<bounds.bottom+80;
      }).slice(0,12);
      if (!slots.length) return;
      try {
        const paths=slots.map(el=>el.dataset.path);
        slots.forEach(el=>delete el.dataset.path);
        const urls = await api("native.icons",{paths});
        if (version !== revision) return;
        urls.forEach((url,i)=>{
          if (!/^data:image\/png;base64,/.test(url) || !slots[i]) return;
          const img = document.createElement("img");
          img.alt = "";
          img.src = url;
          slots[i].replaceChildren(img);
        });
      } catch (_) { /* SVG fallback stays visible. */ }
    }
    let scrolling;
    results.onscroll=()=>{
      clearTimeout(scrolling);
      scrolling=setTimeout(()=>icons(revision),80);
    };
    function draw(list, total, version, examples=false, pageSize=100) {
      const previous = items[selected]?.path;
      const scroll = results.scrollTop;
      items = list;
      const examplesHtml = examples ? `<div class="cf-examples">${masks.map(mask=>`<button data-mask="${mask}">${mask}</button>`).join("")}</div>` : "";
      results.innerHTML = examplesHtml + items.map((item,i)=>{
        const type = item.symbol || (item.app || /\.app$/i.test(item.name) ? "app" : item.folder ? "folder" : "file");
        const detail = !item.folder ? fmt(item.size) : type==="app" ? apps() : folders();
        const segments = item.path.split("/");
        const shortPath = segments.length>6 ? segments.slice(0,3).join("/")+"/…/"+segments.slice(-2).join("/") : item.path;
        return `<div class="cf-hit" data-hit="${i}" id="cf-hit-${i}" role="option" aria-selected="false" title="${esc(item.path)}">
          <span class="cf-badge" ${item.shortcut?"":`data-path="${esc(item.path)}"`}>${icon(type,23)}</span>
          <div class="grow"><strong class="cf-cut">${esc(item.name)}</strong><div class="cf-sub cf-cut" dir="auto">${esc(shortPath)}</div></div>
          <span class="muted small">${detail}</span>
          <div class="cf-actions">${ib("copy",copyLabel(),"copy","⌘C")}${ib("reveal",revealLabel(),"reveal","⌘↩")}${ib("open",openLabel(),"open","↩")}</div>
        </div>`;
      }).join("") + (items.length ? paging(offset,pageSize,total) : `<div class="empty">${indexing ? scanLabel() + "…" : noHits()}</div>`);
      const active=items.findIndex(i=>i.path===previous);
      results.scrollTop = active<0?0:scroll;
      foot.textContent = hint || (examples ? tr("Quick access","Быстрый доступ","Schnellzugriff","Accès rapide","Acceso rápido","快速访问") : tr("Results","Результаты","Ergebnisse","Résultats","Resultados","结果") + " · " + number(total));
      if (!hint && !examples && omitted && kind!=="app") foot.textContent+=" · "+skipped()+" "+number(omitted);
      foot.title=foot.textContent;
      select(active,false);
      icons(version);
    }
    async function search() {
      if (closed()) return;
      const version = ++revision, query = input.value.trim();
      const filtersActive=filtered() && kind!=="app";
      toggle.setAttribute("aria-pressed",String(filtersActive));
      toggle.disabled=kind==="app";
      $(".cf-private").hidden=kind==="app" || !broadScope(path,homePath);
      if (kind==="app") advanced.hidden=true;
      $(".cf-ask [data-action=clear]").style.display = query ? "" : "none";
      if (!query && kind !== "app" && !filtersActive) {
        draw(shortcuts.map(([shortcut,name,symbol])=>({shortcut,name,symbol,path:"~/"+shortcut,folder:true})),shortcuts.length,version,true);
        return;
      }
      if (!token && !indexing && kind!=="app") index(true);
      const matches = kind==="app" || (kind==="all" && !filtersActive) ? await call("search",{query}) : [];
      const applications = kind==="all" ? matches.slice(0,5) : matches;
      if (version!==revision || !root.isConnected) return;
      const snapshot=token;
      const report = kind!=="app" && snapshot ? await call("list",{...origin,token:snapshot,view:"search",kind,query,...criteria(),
          offset:Math.max(0,offset-applications.length)}) : null;
      if (version!==revision || !root.isConnected) return;
      const listed = new Set(applications.map(a=>a.path));
      const rows = (report?.items || []).filter(r=>!listed.has(r.path)).map(r=>({...r,snapshot}));
      const showApps = applications.slice(offset,offset+100);
      const visible = [...showApps,...rows].slice(0,100);
      draw(visible, (report?.total || 0) + applications.length, version);
    }
    async function index(reuse) {
      if (closed() || (indexing && reuse) || kind==="app") return;
      const task=++epoch;
      indexing = true;
      hint = scanLabel()+"…";
      foot.textContent = hint;
      let status;
      try {
        status = await call("start",{...origin,path,reuse,includePrivate:includePrivate.checked});
        if (task!==epoch || closed()) return;
        if (status.root && watching!==status.root) {
          const enabled=await api("native.watchFiles",{path:status.root}).catch(()=>false);
          if (task!==epoch || closed()) return;
          watching=enabled?status.root:"";
        }
        let lastPartial=0;
        while (status.phase==="scan") {
          if (closed() || task!==epoch) return;
          hint = scanLabel()+" · "+number(status.checked);
          foot.textContent = hint;
          if (status.available && (!token || token===status.token) && Date.now()-lastPartial>1500) {
            token=status.token;
            lastPartial=Date.now();
            if ((input.value.trim() || filtered()) && kind!=="app") await search();
          }
          await sleep(350);
          if (task!==epoch || closed()) return;
          status = await call("status",{...origin,token:status.token});
        }
        if (task!==epoch || closed()) return;
        if (status.phase==="error") throw Error(status.error);
        if (status.phase==="ready") {
          token = status.token;
          lastScan = Date.now();
          omitted = status.skipped;
          indexing = false;
          hint = "";
          await search();
        }
      } catch (error) {
        if (task===epoch) {hint=error.message;foot.textContent=hint;token="";}
      } finally {
        if (task===epoch) indexing=false;
        if (status?.phase==="scan" && (closed() || task!==epoch))
          await call("cancel",{...origin,token:status.token}).catch(()=>{});
      }
    }
    includePrivate.onchange=async()=>{
      ++epoch; ++revision; clearTimeout(timer);
      indexing=false; token=""; items=[]; offset=0; hint=""; omitted=0;
      results.replaceChildren();
      await search();
    };
    async function activate(action="open") {
      const item = items[selected];
      if (!item) return;
      // Row IDs are local to the index that displayed them. During a refresh
      // the new index may already have reused the same ID for another path.
      await perform(action, item, {...origin,token:item.snapshot});
      if (quick && action!=="copy") await api("native.hide");
    }
    input.oninput = () => {
      revision++;
      items = [];
      offset = 0;
      clearTimeout(timer);
      timer = setTimeout(search,75);
    };
    advanced.onchange=()=>{offset=0;search()};
    root.onkeydown = async event => {
      const key = event.key, mod = event.metaKey || event.ctrlKey;
      if (event.isComposing || event.target.tagName==="SELECT") return;
      if (key==="ArrowDown" || key==="ArrowUp") {
        event.preventDefault();
        select(selected+(key==="ArrowDown"?1:-1));
      } else if (key==="Enter" && event.target===input) {
        event.preventDefault();
        await activate(mod?"reveal":"open");
      } else if (mod && key.toLowerCase()==="c" && input.selectionStart===input.selectionEnd) {
        event.preventDefault(); await activate("copy");
      } else if (mod && key.toLowerCase()==="r") {
        event.preventDefault(); await index(false);
      } else if (mod && event.shiftKey && key.toLowerCase()==="f" && !toggle.disabled) {
        event.preventDefault();showFilters();
      } else if (key==="Escape") {
        event.preventDefault();
        if (quick) await api("native.hide");
        else {input.value="";input.focus();offset=0;await search()}
      }
    };
    root.onclick = async event => {
      if (event.target.closest(".cf-private")) return;
      const target = event.target.closest("button"), hit = event.target.closest(".cf-hit");
      if (hit) {
        select(Number(hit.dataset.hit),false);
        await activate(target?.dataset.action);
      } else if (target) {
        const data = target.dataset;
        if ("offset" in data) { offset=Number(data.offset);await search(); }
        else if (data.kind) {
          kind = data.kind; offset=0;
          if (kind==="app" && indexing) {++epoch;indexing=false;token="";hint=""}
          root.querySelectorAll("[data-kind]").forEach(b=>b.setAttribute("aria-pressed",String(b.dataset.kind===kind)));
          await search();
        } else if (data.mask || data.action==="clear") {
          input.value=data.mask || "";offset=0;await search();
        } else if (data.action==="filters") showFilters();
        else if (data.action==="reset") {
          advanced.querySelectorAll("select").forEach(s=>s.selectedIndex=0);
          offset=0;await search();
        } else if (data.action==="refresh") await index(false);
        else if (data.action==="choose") {
          const picked = await pick("folder");
          if (picked && !closed()) {
            revision++;items=[];results.replaceChildren();clearTimeout(timer);
            includePrivate.checked=false;
            homePath=(await api("tools.summary")).home;
            path=picked;token="";offset=0;scope();
            $(".cf-private").hidden=kind==="app" || !broadScope(path,homePath);
            await index(false);
          }
        }
      }
      input.focus();
    };
    if (path) homePath=(await api("tools.summary")).home;
    scope();
    await search();
    // Refresh only an index being actively used. The previous snapshot remains
    // searchable while the new scan is in flight.
    const live = setInterval(async ()=>{
      if (!root.isConnected) {clearInterval(live);return}
      if (indexing || polling || kind==="app" || !token || !document.hasFocus() || (!input.value.trim() && !filtered())) return;
      const previous=epoch;
      polling=true;
      try {
        if (!watching) {
          if (Date.now()-lastScan>180000) await index(false);
          return;
        }
        const changes=await api("native.fileChanges",{path:watching});
        if (previous!==epoch || !root.isConnected) return;
        if (changes.rescan) {await index(false);return}
        if (!changes.paths.length) return;
        const update=await call("poll",{...origin,token,paths:changes.paths});
        if (previous!==epoch || !root.isConnected) return;
        if (update.rescan) await index(false);
        else if (update.changed) await search();
      } catch (_) {
        if (previous===epoch) watching="";
      } finally {polling=false}
    },2200);
  });


  const palette = ["#3974d4","#0e9282","#a264c2","#c36b3b","#547b99","#b64678","#697bc8","#667c36","#858d99"];
  const other = () => tr("Other","Остальное","Sonstige","Autres","Otros","其他");
  const sizeLabel = () => tr("Size","Размер","Größe","Taille","Tamaño","大小");
  const ageLabel = () => tr("Older than","Старше","Älter als","Plus de","Más de","超过");
  const daysLabel = () => tr("days","дн.","Tage","jours","días","天");
  const selectedLabel = () => tr("Selected","Выбрано","Ausgewählt","Sélectionnés","Seleccionados","已选择");
  const binLabel = () => tr("Move to Trash","В корзину","In den Papierkorb","Mettre à la corbeille","Mover a la papelera","移到废纸篓");
  const scanNow = () => tr("Analyze","Анализировать","Analysieren","Analyser","Analizar","分析");
  const save = () => tr("Save snapshot","Сохранить снимок","Schnappschuss speichern","Enregistrer un instantané","Guardar captura","保存快照");
  const compare = () => tr("Compare","Сравнить","Vergleichen","Comparer","Comparar","比较");
  const exclude = () => tr("Exclude folder","Исключить папку","Ordner ausschließen","Exclure le dossier","Excluir carpeta","排除文件夹");
  const filterHint = () => tr("Filter by name or path","Фильтр по имени или пути","Nach Name oder Pfad filtern","Filtrer le nom ou le chemin","Filtrar por nombre o ruta","按名称或路径筛选");
  const opts = entries => entries.map(([value,text])=>`<option value="${esc(String(value))}">${esc(text)}</option>`).join("");
  const pickAge = (values) => opts(values.map(day=>[day,day ? ageLabel()+" "+day+" "+daysLabel() : tr("Any date","Любая дата","Beliebiges Datum","Toute date","Cualquier fecha","任何日期")]));
  const badge = (text,n) => `<span class="badge">${text} · ${number(n)}</span>`;
  const btn = (id,text,css="") => `<button data-action="${id}" class="${css}">${text}</button>`;

  function chart(report,disk,map) {
    if (!report.volume || !report.items.length) return "";
    const sum = report.volume;
    const slices = report.items.slice(0,8).map((item,i)=>({name:item.name || "—",value:disk?item.disk:item.size,i})).filter(s=>s.value);
    const rest = sum - slices.reduce((a,b)=>a+b.value,0);
    if (rest>0) slices.push({name:other(),value:rest,i:-1});
    const label = s => esc(s.name+" · "+fmt(s.value)+" · "+(100*s.value/sum).toFixed(1)+"%");
    const attrs = s => s.i<0 ? "disabled" : `data-item="${s.i}"`;
    if (map) {
      // Recursively bisect the available rectangle near the median weight.
      function layout(parts,left,top,width,height) {
        if (parts.length===1) {
          const s=parts[0];
          return `<button ${attrs(s)} title="${label(s)}" style="left:${left}%;top:${top}%;width:${width}%;height:${height}%;background:${palette[s.i<0?8:s.i]}">${esc(s.name)}<br>${fmt(s.value)}</button>`;
        }
        const total = parts.reduce((v,s)=>v+s.value,0);
        let n=1,used=parts[0].value;
        while (used<total/2 && n+1<parts.length) used+=parts[n++].value;
        const w=width*used/total,h=height*used/total;
        return width*2>height ?
          layout(parts.slice(0,n),left,top,w,height)+layout(parts.slice(n),left+w,top,width-w,height) :
          layout(parts.slice(0,n),left,top,width,h)+layout(parts.slice(n),left,top+h,width,height-h);
      }
      return `<div class="cf-map">${layout(slices,0,0,100,100)}</div>`;
    }
    let start=0;
    const arcs=slices.map(s=>{
      const arc=s.value/sum*100, trim=Math.min(.35,arc/10);
      const elem=`<circle cx="100" cy="100" r="77" fill="none" stroke="${palette[s.i<0?8:s.i]}" stroke-width="31" pathLength="100" stroke-dasharray="${arc-trim} ${100-arc+trim}" stroke-dashoffset="${-start}" transform="rotate(-90 100 100)" ${s.i<0?"":`data-item="${s.i}" role="button"`}><title>${label(s)}</title></circle>`;
      start+=arc;
      return elem;
    }).join("");
    return `<div class="cf-chart"><svg viewBox="0 0 200 200" role="group" aria-label="FreeSpace">
        ${arcs}<text x="100" y="98" font-size="16" font-weight="600" text-anchor="middle">${fmt(sum)}</text>
        <text x="100" y="116" font-size="10" text-anchor="middle">${number(report.total)}</text></svg>
      <div class="cf-legend">${slices.map(s=>`<button ${attrs(s)} title="${label(s)}">
        <span class="cf-spot" style="background:${palette[s.i<0?8:s.i]}"></span>
        <span class="grow cf-cut">${esc(s.name)}</span><span class="cf-size">${fmt(s.value)}</span>
        </button>`).join("")}</div></div>`;
  }

  for (const mode of ["space","duplicates","clean"]) page(mode,async (root,params={})=>{
    const clean = mode==="clean", dup = mode==="duplicates", space = mode==="space";
    const $ = sel=>root.querySelector(sel);
    let path = params.path || "", token = "", folder = 1, revision = 0, offset = 0;
    let homePath = "";
    const setScope = () => {
      const wide = broadScope(path,homePath);
      $(".cf-private").hidden = !wide;
      if (!wide) $("#cf-private").checked=false;
    };
    let view = space?"tree":dup?"duplicates":"files", extension = null, report, delay;
    let cacheRoots = [], busy = false, excluded = [];
    let cachePick = null, cacheReady = false;
    const allCaches = tr("Select all caches","Выбрать все кэши","Alle Caches auswählen","Sélectionner tous les caches","Seleccionar todas las cachés","选择全部缓存");
    const cacheHint = tr("All pages and categories, regardless of filters. Downloads and logs are excluded.",
      "Все страницы и категории, независимо от фильтров. Загрузки и журналы не входят в выбор.",
      "Alle Seiten und Kategorien, unabhängig von Filtern. Ohne Downloads und Protokolle.",
      "Toutes les pages et catégories, quels que soient les filtres. Téléchargements et journaux exclus.",
      "Todas las páginas y categorías, sin filtros. Se excluyen descargas y registros.",
      "包含所有页面和类别，不受筛选条件限制。下载和日志除外。");
    const scope = () => ({mode,token});
    const volumesLabel = tr("Show other volumes","Показать другие тома","Weitere Volumes anzeigen",
      "Afficher les autres volumes","Mostrar otros volúmenes","显示其他宗卷");
    const volumeOpt = p=>[p.path,p.path+(p.total?"  ·  "+fmt(p.free)+" / "+fmt(p.total):"")];
    function showVolumes(places) {
      const free=tr("free","свободно","frei","libres","libres","可用");
      progress.innerHTML=places.filter(p=>p.total && (p.path==="/" || p.path.startsWith("/Volumes/"))).map(p=>`<button class="cf-volume" data-volume="${esc(p.path)}">
        <span class="cf-badge">${icon("desktop",24)}</span><div class="grow">
          <strong class="cf-cut">${esc(p.path==="/"?tr("Startup disk","Загрузочный диск","Startvolume","Disque de démarrage","Disco de arranque","启动磁盘")+" · /":p.path)}</strong>
          <progress max="${p.total}" value="${p.total-p.free}"></progress>
          <span class="muted small">${fmt(p.free)} ${free} · ${fmt(p.total)}</span>
        </div>${icon("arrow")}</button>`).join("");
    }
    const empty = tr("Empty folders","Пустые папки","Leere Ordner","Dossiers vides","Carpetas vacías","空文件夹");
    const views = [["tree",folders()],["map",tr("Map","Карта","Karte","Carte","Mapa","地图")],["files",files()],["types",tr("Types","Типы","Typen","Types","Tipos","类型")],["empty",empty]];
    const subtitle = clean ?
      tr("Review old caches and logs. Close the apps first. Downloads are opt-in and include recent files.",
         "Проверьте старые кэши и журналы. Сначала закройте программы. Загрузки включаются отдельно, в том числе свежие.",
         "Alte Caches und Protokolle prüfen. Apps vorher schließen. Downloads enthalten auch neue Dateien.",
         "Vérifiez les caches et journaux. Fermez les apps. Les téléchargements incluent les fichiers récents.",
         "Revisa cachés y registros. Cierra las apps primero. Descargas incluye archivos recientes.",
         "先关闭应用，再检查旧缓存和日志。下载文件需单独选择，包含最近的文件。") :
      dup ? tr("Only exact SHA-256 matches. The oldest copy stays in place. Linked files are skipped.",
               "Только совпадения SHA-256. Самый старый файл остаётся на месте. Ссылки пропускаются.",
               "Nur identische SHA-256-Prüfsummen. Die älteste Kopie bleibt. Verknüpfungen werden übersprungen.",
               "SHA-256 identique. L’original le plus ancien est conservé. Les liens sont ignorés.",
               "SHA-256 idéntico. Se conserva el archivo más antiguo. Se omiten los enlaces.",
               "只显示 SHA-256 相同的文件。保留最早的文件，跳过链接。") :
      tr("Explore a disk or folder. APFS clones and unavailable files can affect totals.",
         "Выберите диск или папку. Клоны APFS и недоступные файлы могут влиять на итог.",
         "Laufwerk oder Ordner wählen. APFS-Klone und fehlende Zugriffsrechte beeinflussen die Summe.",
         "Choisissez un disque ou un dossier. Les clones APFS et fichiers inaccessibles influent sur le total.",
         "Elige un disco o carpeta. Los clones APFS y archivos inaccesibles pueden afectar al total.",
         "选择磁盘或文件夹。APFS 克隆和无法访问的文件会影响总计。");
    root.innerHTML=`<div class="cf-panel">
      <div class="card">
        <p class="muted small">${subtitle}</p>
        <div class="toolbar">
          ${clean?"":`<select id="cf-roots" class="grow" aria-label="${choose()}"></select>${btn("browse",choose())}${btn("volumes",volumesLabel,"link")}`}
          ${btn("scan",scanNow(),"primary")}${btn("cancel",cancel())}
          ${clean?`<button id="cf-clean-all" data-action="clean-all" disabled title="${cacheHint}">${allCaches}</button>`:""}
        </div>
        ${clean?`<details id="cf-clean-more"><summary>${tr("Advanced","Дополнительно","Erweitert","Options avancées","Opciones avanzadas","高级选项")}</summary>
          <div class="toolbar">
            <label>${tr("Caches and logs","Кэши и журналы","Caches und Protokolle","Caches et journaux","Cachés y registros","缓存和日志")}
              <select id="cf-days">${pickAge([7,14,30,90,180])}</select></label>
            <label><input id="cf-extra" type="checkbox">${tr("Extra caches","Дополнительные кэши","Weitere Caches","Caches supplémentaires","Cachés adicionales","更多缓存")}</label>
            <label><input id="cf-downloads" type="checkbox">${tr("Downloads","Загрузки","Downloads","Téléchargements","Descargas","下载")}</label>
          </div>
          <p class="small">${tr("Keep recent files to avoid disrupting apps. Downloads are selected individually.",
            "Свежие файлы могут понадобиться программам. В «Загрузках» файлы выбираются по одному.",
            "Aktuelle Dateien werden von Apps benötigt. Downloads einzeln auswählen.",
            "Les apps peuvent avoir besoin des fichiers récents. Sélectionnez les téléchargements un à un.",
            "Las apps pueden necesitar archivos recientes. Selecciona las descargas individualmente.",
            "应用可能仍需最近使用的文件。下载文件需逐个选择。")}</p></details>`:""}
        ${clean?`<details><summary>${tr("Exclusions","Исключения","Ausnahmen","Exclusions","Exclusiones","排除项")}</summary><div id="cf-exclusions"></div>${btn("exclude",exclude())}</details>`:""}
        ${clean?"":privateScope()}
        <div id="cf-progress" aria-live="polite"></div>
        ${clean?'<div id="cf-clean-selection" aria-live="polite" hidden></div>':""}
      </div>
      <div id="cf-notice"></div>
      <div id="cf-body" hidden>
        <div class="toolbar">
          ${space?`${ib("up",tr("Parent folder","На уровень выше","Überordner","Dossier parent","Carpeta superior","上级目录"),"up")}
              <span class="grow cf-path" id="cf-current"></span>${btn("dupes",copies())}`:""}
          ${clean?'<select class="grow" id="cf-category"></select>':""}
          ${btn("csv","CSV")}${space?btn("save",save())+btn("compare",compare()):""}
        </div>
        ${space?`<div class="toolbar">${views.map(([key,label])=>`<button data-view="${key}">${label}</button>`).join("")}
          <label><input id="cf-disk" type="checkbox">${tr("On disk","На диске","Auf Disk","Sur disque","En disco","磁盘占用")}</label></div>`:""}
        <div class="toolbar" id="cf-filters">
          <input type="search" class="grow" maxlength="256" placeholder="${filterHint()}" id="cf-filter">
          <select id="cf-min">${opts([[0,tr("Any size","Любой размер","Alle Größen","Toute taille","Cualquier tamaño","任意大小")],...[1048576,104857600,1073741824].map(n=>[n,"≥ "+fmt(n)])])}</select>
          ${clean?'<input id="cf-older" type="hidden" value="0">':`<select id="cf-older">${pickAge([0,30,180,365])}</select>`}
          <select id="cf-sort">${opts([["size","↓ "+sizeLabel()],["name","A–Z"],["date",tr("Newest","Новые","Neueste","Récents","Recientes","最新")],["count",files()]])}</select>
          <span id="cf-ext"></span>
        </div>
        <div id="cf-report" class="card"></div>
        <div id="cf-actions"></div>
      </div>
    </div>`;
    const progress=$("#cf-progress"), body=$("#cf-body"), list=$("#cf-report"), notice=$("#cf-notice"), actions=$("#cf-actions");
    const visible=(el,yes)=>{el.hidden=!yes;el.style.display=yes?"":"none"};
    const showMessage = lines => {notice.innerHTML = lines ? `<div class="card"><pre>${esc(lines)}</pre></div>` : ""};
    const explain = error => String(error.message || error).replace("Could not verify running apps. Try analyzing again.",tr(
      "Could not verify running apps. Try analyzing again.",
      "Не удалось проверить запущенные программы. Повторите анализ.",
      "Laufende Apps konnten nicht geprüft werden. Analyse erneut starten.",
      "Impossible de vérifier les apps ouvertes. Relancez l’analyse.",
      "No se pudieron comprobar las apps abiertas. Repite el análisis.",
      "无法检查正在运行的应用。请重新分析。"));
    const setBusy = yes => {
      busy=yes;
      visible($('[data-action="cancel"]'),yes);
      root.querySelectorAll('.card:first-child input,.card:first-child select,[data-action=scan],[data-action=browse],[data-action=volumes]').forEach(el=>el.disabled=yes);
      if(clean) $("#cf-clean-all").disabled=yes || !cacheReady || !!cachePick;
    };
    setBusy(false);
    function clearCaches(resetScan=false) {
      if (!clean) return;
      cachePick=null;
      if(resetScan) cacheReady=false;
      $("#cf-clean-selection").hidden=true;
      $("#cf-clean-all").disabled=busy || !cacheReady;
      visible(body,!resetScan);
    }
    async function selectCaches() {
      if(!cacheReady || busy || cachePick) return;
      setBusy(true);visible($('[data-action="cancel"]'),false);
      try {
        const preview=await call("cleanPreview",scope());
        if(!root.isConnected) return;
        if(!preview.count){showMessage(noHits());return}
        cachePick=preview;
        list.querySelectorAll("input[type=checkbox]").forEach(el=>{el.checked=false;el.indeterminate=false});
        actions.innerHTML="";
        visible(body,false);
        const box=$("#cf-clean-selection");
        box.innerHTML=`<p><b>${selectedLabel()} · ${number(preview.count)} · ${fmt(preview.size)}</b></p>
          <p class="small">${cacheHint}</p>
          ${Object.entries(preview.groups).map(([name,size])=>`<p class="cf-path">~/${esc(name)} · ${fmt(size)}</p>`).join("")}
          <div class="row wrap"><button id="cf-clean-clear" data-action="clean-clear">${tr("Clear selection","Снять выбор","Auswahl aufheben","Désélectionner","Quitar selección","取消选择")}</button>
          ${btn("clean-trash",binLabel(),"danger")}</div>`;
        box.hidden=false;
        $("#cf-clean-clear").focus();
      } catch(error) {showMessage(explain(error))}
      finally {setBusy(false)}
    }
    async function trashCaches() {
      const pick=cachePick;
      if (!pick || busy) return;
      const title=binLabel()+" · "+number(pick.count)+" · "+fmt(pick.size);
      const text=cacheHint+"\n\n"+Object.entries(pick.groups).map(([name,size])=>"~/"+name+" · "+fmt(size)).join("\n");
      if(!await ask(title,text,binLabel()) || !root.isConnected || pick!==cachePick) return;
      const request={...scope(),ticket:pick.ticket,confirmed:true};
      clearCaches(true);setBusy(true);visible($('[data-action="cancel"]'),false);
      progress.textContent=binLabel()+"…";
      try {
        const result=await call("cleanTrash",request);
        showMessage([binLabel()+" · "+number(result.moved),skipped()+" · "+number(result.failed),...result.errors.map(explain)].join("\n"));
      } finally {setBusy(false);progress.textContent=""}
      await start();
    }
    function exclusions() {
      $("#cf-exclusions").innerHTML=excluded.map((p,i)=>`<div class="item"><span class="grow cf-path">${esc(p)}</span><button data-unexclude="${i}">×</button></div>`).join("");
    }
    function reset() {
      offset=0;extension=null;
      $("#cf-filter").value="";$("#cf-min").value="0";$("#cf-older").value="0";
    }
    function selected() {
      return [...list.querySelectorAll("input[data-check]:checked")].map(el=>report.items[Number(el.dataset.check)]);
    }
    function selection() {
      const chosen=selected();
      actions.innerHTML=chosen.length ? `<div class="cf-review row"><span class="grow">${selectedLabel()} · ${chosen.length} · ${fmt(chosen.reduce((s,x)=>s+x.size,0))}</span>${btn("trash",binLabel(),"danger")}</div>`:"";
      actions.classList.toggle("cf-review-anchor",chosen.length>0);
    }
    async function render() {
      const version=++revision, disk=Boolean($("#cf-disk")?.checked);
      actions.innerHTML="";
      list.style.opacity=".55";list.style.pointerEvents="none";
      const query=$("#cf-filter").value.trim();
      const options={...scope(),view:view==="map"?"tree":view,folder,offset,disk,extension,query,
        sort:$("#cf-sort").value,minimum:+$("#cf-min").value,older:+$("#cf-older").value};
      let response;
      try { response=await call("list",options) }
      catch(error) {
        if (version===revision) {list.style.opacity="";list.style.pointerEvents="";list.textContent=error.message}
        return;
      }
      if (version!==revision || !root.isConnected) return;
      report=response;
      if (space) {
        $("#cf-current").textContent=report.path;
        $('[data-action="up"]').disabled=!report.parent;
        root.querySelectorAll("[data-view]").forEach(el=>el.setAttribute("aria-pressed",String(el.dataset.view===view)));
      }
      $("#cf-ext").innerHTML=extension===null ? "" : btn("reset",esc(extension || "—")+" ×");
      const entries=report.items;
      const pageSelection=dup || (clean && !cacheRoots.find(r=>r.id===folder)?.personal);
      const stats=`<div class="toolbar"><strong>${fmt(report.volume)}</strong><span class="muted small">${tr("Results","Результаты","Ergebnisse","Résultats","Resultados","结果")} · ${number(report.total)} &nbsp; ${files()} · ${number(report.count)}</span>
        <span class="grow"></span>
        ${pageSelection && entries.some(i=>i.removable)?`<label><input type="checkbox" id="cf-all">${tr("Select this page","Выбрать страницу","Seite auswählen","Sélectionner cette page","Seleccionar página","选择本页")}</label>`:""}</div>`;
      const graphic = space && ["tree","types","map"].includes(view) && offset===0 ? chart(report,disk,view==="map") : "";
      const rows=entries.map((item,i)=>{
        const types=view==="types";
        const detail=types ? number(item.count)+" · "+files() : item.path;
        const original=item.original ? `<div class="cf-path">${tr("Keep","Оставить","Behalten","Garder","Conservar","保留")} · ${esc(item.original)}</div>`:"";
        return `<div class="item">
          ${item.removable?`<input type="checkbox" data-check="${i}" aria-label="${esc(item.name)}">`:""}
          <div class="grow">
            <button class="cf-name-btn cf-name" data-item="${i}">${icon(item.folder?"folder":"file",16)}${esc(item.name || "—")}</button>
            <div class="cf-path">${esc(detail)}</div>${original}
          </div>
          <div class="cf-size">${fmt(disk?item.disk:item.size)}
            <div class="muted small">${item.folder ? number(item.count)+" · "+files() : new Date(item.modified*1000).toLocaleDateString(lang())}</div></div>
          ${types?"":`<div class="row" data-id="${i}">${ib("copy",copyLabel())}${ib("reveal",revealLabel())}</div>`}
        </div>`;
      }).join("");
      list.innerHTML=stats+graphic+(rows||`<div class="empty">${noHits()}</div>`)+paging(offset,report.page,report.total);
      list.style.opacity="";list.style.pointerEvents="";
    }
    async function start(prepared=null) {
      if (busy || !root.isConnected) return;
      clearCaches(true);
      setBusy(true);token="";visible(body,false);actions.innerHTML="";revision++;reset();
      progress.textContent=scanLabel()+"…";
      try {
        let status=prepared || await call("start",{mode,path,includePrivate:$("#cf-private")?.checked===true,
          days:+($("#cf-days")?.value||7),extra:$("#cf-extra")?.checked,downloads:$("#cf-downloads")?.checked});
        token=status.token;
        while (["scan","hash"].includes(status.phase)) {
          if (!root.isConnected) {if(!prepared) await call("cancel",scope());return}
          progress.innerHTML=`<progress></progress> ${scanLabel()} · ${number(status.checked)} ${status.phase==="hash"?" · SHA-256 · "+number(status.hashed):""}`;
          await sleep(350);
          status=await call("status",scope());
        }
        if (status.phase==="error") {progress.textContent=explain(status.error); return}
        if (status.phase==="cancelled") {progress.textContent="";return}
        progress.innerHTML=`<div class="row wrap">${badge(tr("Checked","Проверено","Geprüft","Vérifiés","Revisados","已检查"),status.checked)}${badge(skipped(),status.skipped)}
          ${clean?badge(tr("Recent","Свежие","Neu","Récents","Recientes","最近"),status.recent)+badge(tr("Running","Запущены","Aktiv","Actives","En uso","运行中"),status.busy):""}</div>
          ${status.samples.length?`<details><summary>${skipped()}</summary><pre>${esc(status.samples.map(pair=>pair.join(" · ")).join("\n"))}</pre></details>`:""}`;
        folder=1;
        if (clean) {
          cacheRoots=await call("roots",scope());
          cacheReady=cacheRoots.some(r=>!r.personal && !r.child && !r.path.endsWith("/Library/Logs"));
          if (!cacheRoots.length) {progress.insertAdjacentHTML("beforeend",`<div class="empty">${noHits()}</div>`);return}
          $("#cf-category").innerHTML=opts(cacheRoots.map(r=>[r.id,(r.child?"↳ "+r.path.split("/").pop():r.path)+" · "+fmt(r.size)]));
          folder=cacheRoots[0].id;
        }
        visible(body,true);
        await render();
      } finally {setBusy(false)}
    }
    root.onkeydown=event=>{
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase()==="f" && !body.hidden) {
        event.preventDefault();$("#cf-filter").focus();$("#cf-filter").select();
      } else if (event.key==="F5" && !busy) {
        event.preventDefault();start();
      }
    };
    root.oninput=event=>{
      if (event.target.id!=="cf-filter") return;
      clearTimeout(delay);offset=0;
      delay=setTimeout(render,180);
    };
    root.onchange=async event=>{
      const el=event.target;
      if (el.id==="cf-roots") {path=el.value;$("#cf-private").checked=false;setScope();visible(body,false);return}
      if (el.id==="cf-private") {visible(body,false);return}
      if (["cf-days","cf-extra","cf-downloads"].includes(el.id)) {clearCaches(true);return}
      if (el.id==="cf-all") list.querySelectorAll("[data-check]").forEach(x=>x.checked=el.checked);
      if (el.id==="cf-all" || el.hasAttribute("data-check")) {
        const toggle=$("#cf-all");
        if (toggle && el!==toggle) {
          const count=selected().length;
          toggle.checked=count===list.querySelectorAll("[data-check]").length;
          toggle.indeterminate=count>0 && !toggle.checked;
        }
        selection();return;
      }
      if (el.id==="cf-category") {folder=+el.value;reset()}
      offset=0;await render();
    };
    root.onclick=async event=>{
      const target=event.target.closest("[data-item],button");
      if (!target || target.disabled) return;
      const data=target.dataset, action=data.action;
      if ("volume" in data) {
        path=data.volume;$("#cf-roots").value=path;setScope();await start();
      } else if (action==="volumes" && !clean && !busy) {
        target.disabled=true;
        try {
          const places=await call("locations",{volumes:true});
          if (!root.isConnected) return;
          const drives=places.filter(p=>p.path.startsWith("/Volumes/"));
          const dropdown=$("#cf-roots");
          if (!places.some(p=>p.path===path)) places.unshift({path});
          dropdown.innerHTML=opts(places.map(volumeOpt));
          dropdown.value=path;
          dropdown.focus();
          if (space && body.hidden) showVolumes(places);
          if (!drives.length) toast(noHits());
        } finally {target.disabled=busy}
      } else if (action==="browse") {
        const picked=await pick("folder");
        if (!picked || !root.isConnected) return;
        $("#cf-private").checked=false;
        path=picked;
        setScope();
        if (![...$("#cf-roots").options].some(o=>o.value===path)) $("#cf-roots").add(new Option(path,path));
        $("#cf-roots").value=path;
        await start();
      } else if (action==="scan") {showMessage("");await start()}
      else if (clean && action==="clean-all") await selectCaches();
      else if (clean && action==="clean-clear") {clearCaches();$("#cf-clean-all").focus()}
      else if (clean && action==="clean-trash") await trashCaches();
      else if (action==="cancel" && token) await call("cancel",scope());
      else if (action==="exclude" || "unexclude" in data) {
        const opts=action==="exclude"?{add:await pick("folder")}:{remove:excluded[+data.unexclude]};
        if (!opts.add && !opts.remove) return;
        excluded=await call("exclusions",opts);exclusions();clearCaches(true);
      } else if ("view" in data) {view=data.view;reset();await render()}
      else if ("offset" in data) {offset=+data.offset;await render();list.scrollIntoView({block:"start"})}
      else if (action==="up") {folder=report.parent;view="tree";reset();await render()}
      else if (action==="reset") {reset();await render()}
      else if ("item" in data) {
        const item=report.items[+data.item];
        if (view==="types") {reset();extension=item.name;view="files";await render()}
        else if (item.folder) {folder=item.id;view=view==="map"?"map":"tree";reset();await render()}
        else await perform("reveal",item,scope());
      } else if (action==="reveal" || action==="copy") {
        await perform(action,report.items[+target.closest("[data-id]").dataset.id],scope());
      } else if (action==="dupes") go("duplicates",{path:report.path});
      else if (action==="csv" || action==="save") {
        const destination=await pick("save","FreeSpace-"+Date.now()+(action==="csv"?".csv":".json"));
        if (destination) toast(await call("export",{...scope(),path:destination,folder:action==="csv"?folder:0}));
      } else if (action==="compare") {
        const source=await pick("file");
        if (!source) return;
        const changes=await call("compare",{...scope(),path:source});
        showMessage(changes.map(([p,d])=>(d<0?"−":"+")+fmt(Math.abs(d))+"  "+p).join("\n")||noHits());
      } else if (action==="trash") {
        const chosen=selected();
        if (!chosen.length) return;
        const request={...scope(),confirmed:true,ids:chosen.map(i=>i.id)};
        if (!await ask(binLabel()+" · "+chosen.length+" · "+fmt(chosen.reduce((s,i)=>s+i.size,0)),chosen.map(i=>i.path).join("\n"),binLabel())) return;
        target.disabled=true;
        try {
          const result=await call("trash",request);
          showMessage([binLabel()+" · "+result.moved.length,...result.errors.map(explain)].join("\n"));
          await start();
        } finally {target.disabled=false}
      }
    };
    if (clean) {
      excluded=await call("exclusions",{});exclusions();
    } else {
      const places=await call("locations",{});
      homePath=places[0]?.path;
      if (path && !places.some(p=>p.path===path)) places.unshift({path});
      $("#cf-roots").innerHTML=opts(places.map(volumeOpt));
      $("#cf-roots").value=path || places[0]?.path || "/";
      path=$("#cf-roots").value;
      setScope();
      if (params.path) await start();
      else if (space) {
        const warm = await call("prepared",{});
        if (!root.isConnected) return;
        if (warm && warm.root === path) {
          await start(warm);
          return;
        }
        showVolumes(places);
      }
    }
  });
})();

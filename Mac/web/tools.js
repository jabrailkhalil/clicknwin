(() => {
  const button=(key,label,style="")=>`<button data-action="${key}" class="${style}">${label}</button>`;
  const call=(name,args)=>api("tools."+name,args);
  const eventActions=(root,actions)=>root.onclick=e=>{
    const btn=e.target.closest("[data-action]");
    if(!btn)return;
    const run=actions[btn.dataset.action];
    if(run)working(btn,run);
  };
  const names={
    rename:"Batch rename|Групповое переименование|Umbenennen|Renommer en lot|Renombrar en lote|批量重命名",
    undo:"Undo last move|Отменить перенос|Rückgängig|Annuler|Deshacer|撤销上次移动",
    preview:"Preview|Предпросмотр|Vorschau|Aperçu|Vista previa|预览",
    merge:"Move contents up one level|Перенести содержимое на уровень выше|Inhalt eine Ebene nach oben|Remonter le contenu|Subir el contenido un nivel|将内容移到上一级",
    text:"Plain text|Текст без форматирования|Nur Text|Texte brut|Texto sin formato|纯文本",
    copy:"Copy|Копировать|Kopieren|Copier|Copiar|复制",
    paste:"Paste|Вставить|Einfügen|Coller|Pegar|粘贴",
    clear:"Clear clipboard|Очистить буфер обмена|Zwischenablage leeren|Vider le presse-papiers|Vaciar portapapeles|清空剪贴板",
    file:"Choose file|Выбрать файл|Datei wählen|Choisir un fichier|Elegir archivo|选取文件",
    folder:"Choose folder|Выбрать папку|Ordner wählen|Choisir un dossier|Elegir carpeta|选取文件夹",
    reveal:"Show in Finder|Показать в Finder|Im Finder anzeigen|Afficher dans le Finder|Mostrar en Finder|在访达中显示",
    locks:"Who is using this file?|Кто использует файл?|Wer nutzt die Datei?|Qui utilise le fichier ?|¿Quién usa el archivo?|谁在使用此文件？",
    convert:"Convert a copy|Преобразовать копию|Kopie konvertieren|Convertir une copie|Convertir copia|转换副本",
    search:"Search by image|Поиск по картинке|Bildersuche|Rechercher par image|Buscar por imagen|以图搜图",
    timer:"Timers|Таймеры|Timer|Minuteries|Temporizadores|计时器",
    awake:"Keep awake|Не переходить в сон|Wach halten|Garder actif|Mantener activo|保持唤醒",
    sleep:"Sleep|Сон|Ruhezustand|Suspendre|Reposo|睡眠",
    restart:"Restart|Перезагрузка|Neustart|Redémarrer|Reiniciar|重新启动",
    shutdown:"Shut down|Выключение|Ausschalten|Éteindre|Apagar|关机",
    stop:"Stop|Остановить|Stoppen|Arrêter|Detener|停止",
    reset:"Reset icon|Вернуть стандартный значок|Zurücksetzen|Réinitialiser|Restablecer|恢复默认图标",
    set:"Set icon|Применить значок|Symbol anwenden|Appliquer|Aplicar|应用图标",
    volume:"Volume|Громкость|Lautstärke|Volume|Volumen|音量"
  };
  const t=k=>L(names[k]);
  const resultBox=(element,text)=>{element.hidden=false;element.textContent=text};
  const copy=async text=>{if(await api("native.copy",{text}))toast(done())};
  const optionNames={
    index:"Index your home folder for Quick Search on launch|При запуске индексировать домашнюю папку для быстрого поиска|Benutzerordner beim Start indizieren|Indexer le dossier personnel au lancement|Indexar la carpeta personal al abrir|启动时为个人文件夹建立索引",
    warmSpace:"Prepare FreeSpace at startup without scanning personal folders|Готовить FreeSpace при запуске без личных папок|FreeSpace beim Start ohne persönliche Ordner vorbereiten|Préparer FreeSpace au démarrage sans analyser les dossiers personnels|Preparar FreeSpace al iniciar sin analizar carpetas personales|启动时准备 FreeSpace，跳过个人文件夹",
    hotkey:"Global Quick Search shortcut · ⌃⌥Space|Быстрый поиск из любого приложения · ⌃⌥Пробел|Globale Suche · ⌃⌥Space|Recherche globale · ⌃⌥Espace|Búsqueda global · ⌃⌥Espacio|全局搜索 · ⌃⌥空格",
    keep:"Keep Quick Search open when switching apps|Оставлять поиск открытым при смене окна|Suche offen lassen|Garder la recherche ouverte|Mantener la búsqueda abierta|切换应用时保留搜索窗口",
    login:"Open cliknwin at login|Запускать cliknwin при входе|Beim Anmelden öffnen|Ouvrir à la connexion|Abrir al iniciar sesión|登录时打开",
    pinned:"Keep the main window on top|Главное окно поверх других окон|Fenster im Vordergrund|Toujours au premier plan|Siempre encima|置顶主窗口"
  };
  page("options",async root=>{
    const data=await api("native.options");
    root.innerHTML=`<div class="card">${Object.keys(optionNames).map(key=>`<label class="item"><span class="grow">${L(optionNames[key])}</span>
      <input type="checkbox" class="pref-switch" data-option="${key}" ${data[key]?"checked":""}></label>`).join("")}</div>
      <div class="card row wrap"><b class="grow">${sectionName("search")}</b>
        ${button("shortcut",L("Save search shortcut…|Создать ярлык поиска…|Suchverknüpfung sichern…|Créer un raccourci de recherche…|Crear acceso a la búsqueda…|创建搜索快捷方式…"))}</div>
      <div class="card" id="releaseCard">${loadingText()}</div>`;
    root.onchange=async e=>{
      const el=e.target;
      if (!el.dataset.option) return;
      el.disabled=true;
      try{await api("native.option",{key:el.dataset.option,on:el.checked})}
      catch(err){el.checked=!el.checked;throw err}finally{el.disabled=false}
    };
    eventActions(root,{
      shortcut:async()=>{const file=await api("native.shortcut");if(file)toast(file)}
    });
    await releaseUpdates.mount();
  });
  page("folders",async(root,params)=>{
    let paths=params.paths||[];
    const colors={blue:"#1789e5",mint:"#2cb9a5",violet:"#8b62db",pink:"#ee6791",gold:"#efa632",gray:"#949ca6"};
    const colorLabels=["Blue|Синий|Blau|Bleu|Azul|蓝","Mint|Мятный|Minze|Menthe|Menta|薄荷","Violet|Сиреневый|Violett|Violet|Violeta|紫","Pink|Розовый|Rosa|Rose|Rosa|粉","Gold|Янтарный|Gold|Ambre|Ámbar|琥珀","Gray|Серый|Grau|Gris|Gris|灰"];
    root.innerHTML=`<div class="card"><div class="toolbar">${button("choose",chooseText(),"primary")}<b class="grow"></b></div>
      <div class="row wrap icons"></div><pre></pre></div>
      <div class="card"><h2>${sectionName("folders")}</h2><div class="toolbar">
      ${Object.entries(colors).map(([k,c],i)=>`<button data-action="${k}"><span class="row"><i style="width:16px;height:16px;background:${c};border-radius:50%"></i>${L(colorLabels[i])}</span></button>`).join("")}</div>
      <div class="row wrap">${button("custom",L("Use an image…|Выбрать изображение…|Bild verwenden…|Utiliser une image…|Usar imagen…|使用图像…"))}${button("reset",t("reset"))}</div></div>`;
    const draw=async()=>{
      root.querySelector("b").textContent=paths.length?String(paths.length):t("folder");
      root.querySelector("pre").textContent=paths.join("\n");
      const urls=paths.length?await api("native.icons",{paths:paths.slice(0,12),large:true}):[];
      const box=root.querySelector(".icons");box.replaceChildren();
      for(const src of urls){if(src){const img=new Image(72,72);img.src=src;box.append(img)}}
    };
    const choose=async()=>{const result=await pick("folders");if(result){paths=result;await draw()}};
    const set=async mode=>{
      if(!paths.length)await choose();
      if(!paths.length)return;
      const image=mode==="custom"?await pick("file"):"";
      if(mode==="custom"&&!image)return;
      const body=L("Existing custom icons will be replaced.|Текущие пользовательские значки будут заменены.|Vorhandene Symbole werden ersetzt.|Les icônes actuelles seront remplacées.|Se reemplazarán los iconos actuales.|将替换当前自定义图标。");
      if(!await ask(mode==="reset"?t("reset"):t("set"),body+"\n\n"+paths.join("\n"),applyText()))return;
      const failed=await api("native.folder",{mode,paths,image});
      toast(failed.length?failed.join("\n"):done());await draw();
    };
    const actions={choose};
    for(const mode of [...Object.keys(colors),"custom","reset"])actions[mode]=()=>set(mode);
    eventActions(root,actions);await draw();
  });

  async function review(args,root) {
    const plan=await call("plan",args);
    if(!plan.changes.length){toast(L("No changes|Нет изменений|Keine Änderungen|Aucune modification|Sin cambios|无更改"));return}
    const text=plan.changes.map(([a,b])=>a+" → "+b).join("\n");
    if(await ask(t("preview")+" · "+plan.changes.length,text,applyText())){
      const count=await call("move",{token:plan.token});
      toast(done()+" · "+count);
      if(root.querySelector("[data-action=undo]"))root.querySelector("[data-action=undo]").hidden=false;
    }
  }
  async function undo(){
    if(await ask(t("undo"),t("undo")+"?",applyText()))toast(done()+" · "+await call("undo"));
  }
  page("menu",async (root,params)=>{
    let paths=params.paths||[];
    const use=(id,key)=>button(id,t(key||id));
    root.innerHTML=`<div class="card"><div class="row wrap">${use("file")}${use("folder")}${button("many",t("rename"))}</div>
      <pre class="selected"></pre>
      <p class="muted small">Finder → ${L("Services|Службы|Dienste|Services|Servicios|服务")} → cliknwin</p></div>
      <div class="card"><div class="toolbar">${button("copy",L("Copy path|Копировать путь|Pfad kopieren|Copier le chemin|Copiar ruta|复制路径"))}${use("reveal")}${button("terminal","Terminal")}${use("locks")}${use("search")}</div>
      <div class="row wrap">${button("space","FreeSpace")}${button("duplicates",sectionName("duplicates"))}${button("folders",sectionName("folders"))}${use("merge")}${use("undo")}</div>
      <pre class="report" hidden></pre></div>
      <div class="card"><h2>${t("convert")}</h2><div class="toolbar">
        <select aria-label="Format">${["jpg","png","heic","tiff","ico","mp4","mkv","mp3","m4a","gif","frame","zip"].map(x=>`<option value="${x}">${x==="frame"?L("Frame|Кадр|Bild|Image|Fotograma|视频帧"):x.toUpperCase()}</option>`).join("")}</select>
        <input type="number" min="0" max="16384" step="2" placeholder="px" style="width:100px" aria-label="px">
        ${button("convert",t("convert"),"primary")}</div>
        <p class="small">JPG, PNG, HEIC, TIFF · sips &nbsp; / &nbsp; MP4, MKV, MP3, M4A, GIF, ICO · FFmpeg</p></div>
      <div class="card"><h3>YouTube · yt-dlp + FFmpeg</h3><div class="row"><input class="grow" type="url" aria-label="YouTube URL" placeholder="https://youtu.be/…">
      ${button("video",L("Save MP4|Сохранить MP4|MP4 sichern|Enregistrer MP4|Guardar MP4|保存 MP4"))}</div></div>`;
    const get=s=>root.querySelector(s),report=text=>resultBox(get(".report"),text);
    const show=()=>get(".selected").textContent=paths.join("\n");
    const choose=async kind=>{const p=await pick(kind);if(p){paths=[p];show()}return p};
    const need=async(kind="file")=>paths[0]||await choose(kind);
    async function output(file) {
      report(file);
      await call("reveal",{path:file});
    }
    const actions={
      file:()=>choose("file"),folder:()=>choose("folder"),many:()=>go("tools",{paths}),
      copy:async()=>{if(await need())await copy(paths.join("\n"))},
      reveal:async()=>{const path=await need();if(path)await call("reveal",{path})},
      terminal:async()=>{const path=await need("folder");if(path)await call("terminal",{path})},
      locks:async()=>{const path=await need();if(path)report(await call("locks",{path})||L("No open handles found|Открытые дескрипторы не найдены|Keine Treffer|Aucun résultat|Sin resultados|未找到"))},
      search:async()=>{const path=await need();if(path){await call("reveal",{path});await api("native.lens")}},
      merge:async()=>{const path=await need("folder");if(path)await review({path,extract:true},root)},
      undo,
      convert:async()=>{
        const format=get("select").value,path=await need(format==="zip"?"folder":"file");
        if(path)await output(await call("convert",{path,format,size:Number(get("[type=number]").value)}));
      },
      video:async()=>{
        const url=get("[type=url]").value,folder=await pick("folder");
        if(folder&&await ask("YouTube",url+"\n→ "+folder,"MP4"))await output(await call("download",{url,folder}));
      }
    };
    for(const id of ["space","duplicates","folders"])actions[id]=async()=>{
      const path=await need("folder");if(path)go(id,{path,paths});
    };
    eventActions(root,actions);show();
  });
  page("tools",async(root,params)=>{
    let paths=params.paths||[],status=await call("status");
    const get=s=>root.querySelector(s);
    root.innerHTML=`<div class="card"><h2>${t("timer")}</h2>
      <div class="row wrap"><select class="grow">${["awake","sleep","restart","shutdown"].map(k=>`<option value="${k}">${t(k)}</option>`).join("")}</select>
      <input type="number" value="30" min="1" max="1440" style="width:88px">${L("min|мин|Min.|min|min|分钟")}
      ${button("start",L("Start|Запустить|Start|Démarrer|Iniciar|开始"),"primary")}</div>
      <div class="timer-status"></div>
      <p class="small">${L("Quitting cliknwin cancels both timers.|При выходе из cliknwin оба таймера отменяются.|Beenden löscht beide Timer.|Quitter annule les deux minuteries.|Salir cancela ambos temporizadores.|退出会取消两个计时器。")}</p></div>
      <div class="card"><h2>${t("rename")}</h2><div class="toolbar">${button("choose",chooseText())}
        <input class="grow find" placeholder="${L("Find|Найти|Suchen|Rechercher|Buscar|查找")}">
        <input class="grow replace" placeholder="${L("Replace with|Заменить на|Ersetzen|Remplacer|Sustituir|替换")}">
        ${button("rename",t("preview"))}${button("undo",t("undo"))}</div><pre></pre></div>
      <div class="card"><h2>${t("text")}</h2>
        <textarea rows="5" spellcheck="false"></textarea><div class="row wrap">
        ${button("paste",t("paste"))}${button("line",L("Join lines|В одну строку|Eine Zeile|Joindre|Una línea|合并行"))}
        ${button("copy",t("copy"))}${button("save","TXT")}${button("clear",t("clear"),"link")}</div></div>`;
    const text=get("textarea");
    const update=()=>{
      get(".timer-status").innerHTML=["awake","power"].filter(k=>status[k]).map(k=>{
        const left=Math.max(0,Math.ceil(status[k]-Date.now()/1000));
        return `<div class="item"><span class="grow">${t(k==="power"?status.mode:k)} · ${Math.floor(left/60)}:${String(left%60).padStart(2,"0")}</span>${button(k,t("stop"))}</div>`;
      }).join("")+esc(status.message);
    };
    const tick=async()=>{
      if(!root.isConnected)return;
      if(["awake","power"].some(k=>status[k]&&status[k]<=Date.now()/1000))status=await call("status");
      update();setTimeout(tick,1000);
    };
    const show=()=>get("pre").textContent=paths.join("\n");
    const choose=async()=>{paths=await pick("files")||paths;show()};
    eventActions(root,{
      choose,undo,rename:async()=>{
        if(!paths.length)await choose();
        if(paths.length)await review({paths,old:get(".find").value,new:get(".replace").value},root);
      },
      start:async()=>{
        const mode=get("select").value,key=mode==="awake"?"awake":"power",minutes=Number(get("input[type=number]").value);
        if(!Number.isInteger(minutes)||minutes<1||minutes>1440)throw Error("1–1440 min");
        if(key==="power"&&!await ask(t(mode),t(mode)+" · "+minutes+" min\n"+L("Save open work before the timer ends.|Сохраните открытые документы до срабатывания таймера.|Speichern Sie offene Arbeit.|Enregistrez votre travail.|Guarda el trabajo abierto.|请提前保存工作。"),applyText()))return;
        status=await call("timer",{mode,key,minutes});update();
      },
      awake:async()=>{status=await call("timer",{key:"awake",minutes:0});update()},
      power:async()=>{status=await call("timer",{key:"power",minutes:0});update()},
      paste:async()=>text.setRangeText(await api("native.paste"),text.selectionStart,text.selectionEnd,"end"),
      copy:()=>copy(text.value),
      clear:async()=>{if(await ask(t("clear"),t("clear")+"?",t("clear")))await copy("")},
      line:()=>{text.focus();text.select();document.execCommand("insertText",false,text.value.trim().replace(/[ \t]*[\r\n\u2028\u2029]+[ \t]*/g," "))},
      save:async()=>{const path=await pick("save","text.txt");if(path){await call("saveText",{path,text:text.value});toast(done())}}
    });
    show();tick();
  });
  const players = ["Music","Spotify"];
  const savedPlayer = localStorage.getItem("playbackApp");
  let player = players.includes(savedPlayer) ? savedPlayer : "", busy = false, snapshot = null;
  const header = document.querySelector("#player-controls");
  const musicText = key => L({
    choose:"Choose a player|Выбрать плеер|Player auswählen|Choisir un lecteur|Elegir reproductor|选择播放器",
    play:"Play or pause|Воспроизвести или приостановить|Wiedergabe oder Pause|Lecture ou pause|Reproducir o pausar|播放或暂停",
    previous:"Previous track|Предыдущий трек|Vorheriger Titel|Piste précédente|Pista anterior|上一首",
    next:"Next track|Следующий трек|Nächster Titel|Piste suivante|Pista siguiente|下一首",
    status:"Check current track|Проверить текущий трек|Aktuellen Titel abrufen|Afficher le titre actuel|Consultar pista actual|查看当前曲目",
    idle:"No track playing|Нет воспроизведения|Keine Wiedergabe|Aucune lecture|Sin reproducción|未在播放",
    hint:"Choose an app to use the controls at the top of the window.|Выберите приложение для кнопок вверху окна.|App für die Steuerung oben im Fenster auswählen.|Choisissez une app à contrôler en haut de la fenêtre.|Elige una app para los controles de la parte superior.|选择要用窗口顶部按钮控制的应用。",
    permission:"macOS may request Automation access when you send a command.|При отправке команды macOS может запросить разрешение на автоматизацию.|Bei einem Befehl kann macOS eine Erlaubnis zur Automation anfordern.|macOS peut demander une autorisation d’automatisation lors d’une commande.|macOS puede solicitar permiso de automatización al enviar un comando.|发送命令时，macOS 可能会请求自动化权限。",
    menu:"Player in the macOS menu bar|Плеер в строке меню macOS|Player in der macOS-Menüleiste|Lecteur dans la barre des menus de macOS|Reproductor en la barra de menús de macOS|macOS 菜单栏播放器"
  }[key]);
  const playbackIcon = (command,size) => {
    const path = {
      previous:"M3 5h3v14H3z M19 5 7 12l12 7z",
      play:"M3 4v16l10-8z M15 5h2.5v14H15z M19.5 5H22v14h-2.5z",
      next:"M18 5h3v14h-3z M5 5v14l12-7z",
      choose:"M9 5v11.2A5 5 0 0 0 7.5 16C5 16 3 17.4 3 19s1.5 3 3.5 3S11 20.7 11 18V9l8-2v7.2a5 5 0 0 0-1.5-.2C15 14 13 15.4 13 17s1.5 3 3.5 3S21 18.7 21 16V2z",
      status:"M19 11a7 7 0 1 0-1 5 M19 5v6h-6"
    }[command];
    return `<svg width="${size}" height="${size}" viewBox="0 0 24 24" aria-hidden="true" ${command==="status"?'fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="2"':'fill="currentColor"'}><path d="${path}"/></svg>`;
  };
  const controls = compact => ["previous","play","next",compact?"choose":"status"].map(command =>
    `<button data-player-command="${command}">${playbackIcon(command,compact?16:21)}${command==="choose"?"<span></span>":""}</button>`).join("");
  function syncPlayer() {
    if (quickModeOn) return;
    header.setAttribute("aria-label",sectionName("music"));
    header.querySelector("span").textContent=player;
    for (const btn of document.querySelectorAll("[data-player-command]")) {
      const command=btn.dataset.playerCommand, choose=command==="choose", top=header.contains(btn);
      const label=musicText(command)+(player?" · "+player:choose?"":" · "+musicText("choose"));
      btn.title=label;
      btn.setAttribute("aria-label",label);
      btn.disabled=!choose && (busy || (!player && !top));
    }
    const panel=document.querySelector(".player-panel");
    if (!panel) return;
    panel.querySelectorAll("[data-player]").forEach(btn=>{
      btn.setAttribute("aria-pressed",String(btn.dataset.player===player));
      btn.disabled=busy;
    });
    panel.querySelector("input").disabled=busy || !player;
    const track=panel.querySelector("#track");
    track.textContent=busy?loadingText():!player?musicText("hint"):snapshot===null?musicText("permission"):snapshot||musicText("idle");
    track.classList.toggle("muted",!snapshot || busy);
  }
  async function send(command,volume) {
    if (command==="choose" || !player) return go("music");
    if (busy) return;
    busy=true;
    syncPlayer();
    try {
      snapshot=await call("player",command==="volume"?{player,command,volume}:{player,command});
    } catch (error) {
      snapshot=null;
      toast(error);
    } finally {busy=false;syncPlayer()}
  }
  function playbackClick(event) {
    const btn=event.target.closest("[data-player-command]");
    if (btn && !btn.disabled) return send(btn.dataset.playerCommand);
  }
  if (!quickModeOn) {
    header.innerHTML=controls(true);
    header.onclick=playbackClick;
    header.hidden=false;
    syncPlayer();
    new MutationObserver(syncPlayer).observe(document.documentElement,{attributes:true,attributeFilter:["lang"]});
  }
  page("music",async root=>{
    const options=await api("native.options");
    if(!root.isConnected)return;
    root.innerHTML=`<div class="card player-panel">
      <div class="player-top"><h2>${musicText("choose")}</h2><div class="player-choices">
      ${players.map(name=>`<button data-player="${name}">${name}</button>`).join("")}</div></div>
      <div class="player-status"><span class="player-symbol">${playbackIcon("choose",26)}</span>
        <div class="grow"><div id="track" role="status"></div></div></div>
      <div class="player-footer">
        <div class="player-transport">${controls(false)}</div>
        <label class="player-volume">${t("volume")}<input type="range" min="0" max="100" value="50"></label>
      </div></div>
      <label class="card row player-settings"><span>${musicText("menu")}</span>
        <select class="menu-player"><option value="">${L("Off|Выкл|Aus|Désactivé|Desactivado|关闭")}</option><option>Music</option><option>Spotify</option></select>
      </label>`;
    const menuPlayer=root.querySelector(".menu-player");
    let previous=options.player||"";
    menuPlayer.value=previous;
    menuPlayer.onchange=async()=>{
      menuPlayer.disabled=true;
      try {
        await api("native.option",{key:"player",value:menuPlayer.value});
        previous=menuPlayer.value;
      } catch(error) {
        menuPlayer.value=previous;
        toast(error);
      } finally {menuPlayer.disabled=false}
    };
    root.querySelector(".player-transport").onclick=playbackClick;
    const volume=root.querySelector("input");
    volume.onchange=()=>send("volume",Number(volume.value));
    root.querySelectorAll("[data-player]").forEach(btn=>btn.onclick=()=>{
      if (busy || player===btn.dataset.player) return;
      player=btn.dataset.player;
      localStorage.setItem("playbackApp",player);
      snapshot=null;
      syncPlayer();
    });
    syncPlayer();
  });
})();

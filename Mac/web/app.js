(() => {
  "use strict";
  const icons = {
    search:"M16 16l5 5M18 10.5a7.5 7.5 0 1 1-15 0 7.5 7.5 0 0 1 15 0Z",
    quick:"M4 5h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2ZM6 10h1m3 0h1m3 0h1m3 0h.1M7 14h10",
    refresh:"M20 5v6h-6M20 11a8 8 0 1 0-1 6",
    theme:"M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20M12 2v20M14 4v16M16 5v14M18 6v12M20 9v6"
  };
  const icon = id => `<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${icons[id]}"/></svg>`;
  const searchLabel=()=>L("Find a setting|Поиск настроек|Suchen|Rechercher|Buscar|搜索设置");
  const palette=$("#palette"),input=$("#palette input"),matches=$(".matches");
  const themes = ["system","light","dark"], media=matchMedia("(prefers-color-scheme: dark)");
  const appearance=()=>localStorage.getItem("theme")||"system";
  const updateTheme=()=>{
    document.documentElement.classList.toggle("dark",appearance()==="dark"||appearance()==="system"&&media.matches);
    const labels=["System|Системная|System|Système|Sistema|系统","Light|Светлая|Hell|Clair|Claro|浅色","Dark|Тёмная|Dunkel|Sombre|Oscuro|深色"];
    $("#theme").title=L(labels[themes.indexOf(appearance())]||labels[0]);
  };
  media.addEventListener("change",updateTheme);
  window.addEventListener("storage",updateTheme);
  updateTheme();
  if(quickModeOn){
    document.body.classList.add("quick");
    const observer=new ResizeObserver(([entry])=>{
      if(entry.contentRect.height>0) api("native.height",{height:entry.contentRect.height});
    });
    observer.observe($("#view"));
    return;
  }

  function build() {
    const nav=$("nav"),footer=$("footer");
    nav.replaceChildren();footer.replaceChildren();
    for(const [id,[image]] of Object.entries(sections)){
      if(id==="folders" || id==="updates")continue;
      if(id==="appearance") nav.append(document.createElement("hr"));
      const button=document.createElement("button");
      button.title=sectionName(id);
      button.setAttribute("aria-label",button.title);
      const short=id==="uninstall"?L("Uninstaller|Удаление|Deinstallation|Désinstallation|Desinstalar|卸载程序"):button.title;
      const bottom=["options","journal","device"].includes(id);
      button.innerHTML=(id==="search"?icon("search"):asset(image))+(bottom?"":`<span>${esc(short)}</span>`);
      button.dataset.id=id;
      button.onclick=()=>go(id);
      (bottom?footer:nav).append(button);
    }
    $("#find span").innerHTML=icon("search")+searchLabel();
    const locale=$("#lang");
    locale.innerHTML=`<option value="">${L("System|Система|System|Système|Sistema|系统")}</option>`+
      Object.entries(languages).map(([k,v])=>`<option value="${k}">${v}</option>`).join("");
    locale.value=language();
    locale.onchange=()=>{localStorage.setItem("language",locale.value);build();go(current,lastParams)};
    for(const [key,text] of [["quick",sectionName("search")+" · ⌘2"],["refresh",L("Refresh|Обновить|Neu laden|Actualiser|Actualizar|刷新")],["theme",""]]){
      const btn=$("#"+key);
      btn.innerHTML=icon(key);
      btn.title=text;
    }
    $("#quick").innerHTML=icon("search")+"<kbd>⌘2</kbd>";
    updateTheme();
    releaseUpdates.render();
  }
  $("#quick").onclick=()=>api("native.quick");
  $("#refresh").onclick=()=>go(current,lastParams);
  $("#theme").onclick=()=>{
    localStorage.setItem("theme",themes[(themes.indexOf(appearance())+1)%3]);
    updateTheme();toast($("#theme").title);
  };
  let index=[],chosen=0;
  function select(row) {
    chosen=Math.max(0,Math.min(row,matches.childElementCount-1));
    [...matches.children].forEach((el,i)=>el.setAttribute("aria-selected",i===chosen));
    matches.children[chosen]?.scrollIntoView({block:"nearest"});
  }
  function draw(){
    const q=input.value.trim().toLowerCase(),terms=q.split(/\s+/);
    const found=index.filter(x=>terms.every(t=>(x.title+" "+x.hint+" "+x.tags).toLowerCase().includes(t))).slice(0,24);
    if(q) found.push({id:"search",title:sectionName("search")+" · "+q,hint:"Finder",params:{query:q}});
    matches.replaceChildren();
    for(const x of found) {
      const row=document.createElement("button");
      row.innerHTML=asset(sections[x.id][0],28)+`<span class="grow">${esc(x.title)}<small>${esc(x.hint)}</small></span><kbd>↩</kbd>`;
      row.onclick=()=>{palette.close();go(x.id,x.params||{})};
      matches.append(row);
    }
    select(0);
  }
  $("#find").onclick=async()=>{
    input.value="";input.placeholder=searchLabel();
    index=Object.entries(sections).map(([id,[,tags]])=>({id,title:sectionName(id),hint:"cliknwin",tags}));
    palette.showModal();input.focus();draw();
    const data=await api("profile.options");
    if(!palette.open)return;
    for(const [key,label] of Object.entries(data.labels)){
      const id=["typing","documents"].includes(data.groups[key])?"system":"appearance";
      index.push({id,title:settingTitle(key,label),hint:sectionName(id),tags:key+" "+label,params:{query:key}});
    }
    for(const [key,title] of Object.entries(data.apps)) index.push({id:"store",title,hint:sectionName("store"),tags:key,params:{query:title}});
    draw();
  };
  input.oninput=draw;
  palette.addEventListener("keydown",event=>{
    if(event.isComposing)return;
    if(event.key==="ArrowDown") select(chosen+1);
    else if(event.key==="ArrowUp") select(chosen-1);
    else if(event.key==="Enter"&&event.target===input) matches.children[chosen]?.click();
    else return;
    event.preventDefault();
  });
  document.addEventListener("keydown",event=>{
    if(event.metaKey && event.key.toLowerCase()==="k"&&!$("dialog[open]")){
      event.preventDefault();$("#find").click();
    }
  });

  page("home",async root=>{
    const tiles=[
      ["work","file",L("File management|Работа с файлами|Dateiverwaltung|Fichiers|Archivos|文件管理"),L("File extensions, hidden items, Finder|Расширения, скрытые файлы, Finder|Erweiterungen, versteckte Dateien|Extensions et fichiers masqués|Extensiones y archivos ocultos|扩展名和隐藏文件")],
      ["night","color",L("Dark appearance|Тёмное оформление|Dunkles Design|Mode sombre|Modo oscuro|深色模式"),L("macOS apps and menus|Программы и меню macOS|Apps und Menüs|Apps et menus|Apps y menús|应用和菜单")],
      ["search","list",sectionName("search"),"*.pdf   ·   *.png   ·   *.docx"],
      ["profiles","person",L("My setup|Мой набор|Mein Profil|Mon profil|Mi perfil|我的配置"),L("Settings and applications|Настройки и программы|Optionen und Apps|Réglages et apps|Ajustes y apps|设置和应用")]
    ];
    root.innerHTML=`<div class="card hero"><img src="assets/welcome.png" alt="">
      <div class="grow"><h2>${L("Basic setup|Базовая настройка|Grundeinstellungen|Configuration de base|Configuración inicial|基本设置")}</h2>
      <p>${L("Set up Finder and choose apps for this Mac.|Настройте Finder и выберите программы для этого Mac.|Finder einrichten und Apps wählen.|Configurez le Finder et choisissez vos apps.|Configura Finder y elige tus apps.|设置访达并选择应用。")}</p></div>
      <button data-nav="basic" class="primary">${L("Choose settings|Выбрать настройки|Auswählen|Configurer|Configurar|选择设置")}</button></div>
      <h2>${L("Quick access|Быстрый доступ|Schnellzugriff|Accès rapide|Acceso rápido|快速访问")}</h2>
      <div class="grid">${tiles.map(([id,img,title,hint])=>`<button class="card home-tile" data-nav="${id}">${asset(img,31)}<span class="grow"><b>${title}</b><small>${hint}</small></span><i>›</i></button>`).join("")}</div>
      <div class="card home-profile">
        <div class="item"><b class="grow">${L("Load a profile|Загрузить набор|Profil laden|Charger un profil|Cargar perfil|加载配置")}</b>
        <button data-nav="open">${L("From file|Из файла|Aus Datei|Fichier|Archivo|从文件")}</button><button data-nav="github">GitHub</button></div>
        <div class="item wrap"><div class="grow"><b>${L("Set up another Mac|Перенос на другой Mac|Auf einen anderen Mac übertragen|Transférer sur un autre Mac|Transferir a otro Mac|迁移到其他 Mac")}</b><p class="muted small">cliknwin · JSON</p></div>
        <button data-nav="save">${L("Save settings|Сохранить настройки|Sichern|Enregistrer|Guardar|保存设置")}</button>
        <button data-nav="full">${L("Full profile…|Полный профиль…|Komplettes Profil…|Profil complet…|Perfil completo…|完整配置…")}</button></div>
      </div>
      <div class="card stats" hidden></div>`;
    root.onclick=e=>{
      const id=e.target.closest("[data-nav]")?.dataset.nav;
      if(!id)return;
      if(id==="search")api("native.quick");
      else if(id==="space")go("space");
      else go("profiles",{mode:id});
    };
    const info=await api("tools.summary");
    const stats=root.querySelector(".stats");
    stats.hidden=false;
    stats.innerHTML=`<div class="row"><b class="grow">macOS ${esc(info.platform)} · ${esc(info.chip)}</b><span class="muted">${fmt(info.free)} ${L("free of|свободно из|frei von|libres sur|libres de|可用，共")} ${fmt(info.total)}</span><button class="link" data-nav="space">FreeSpace ›</button></div><div class="disk"><div style="width:${100*(1-info.free/info.total)}%"></div></div>`;
  });
  page("journal",async root=>{
    const records=await api("journal.list");
    root.innerHTML=`<div class="toolbar"><input type="search" class="grow" placeholder="${searchLabel()}"><button>${L("Clear history|Очистить журнал|Verlauf löschen|Effacer|Borrar|清空")}</button></div><div class="card"></div>`;
    const field=root.querySelector("input");
    const render=()=>{
      root.querySelector(".card").innerHTML=records.filter(x=>x.name.toLowerCase().includes(field.value.toLowerCase())).map(x=>`<div class="item"><span style="color:var(${x.success?'--green':'--red'})">${x.success?'✓':'×'}</span><span class="grow">${esc(x.name)}</span><span class="muted small">${new Date(x.time).toLocaleString(lang())}</span></div>`).join("")||`<div class="empty">${L("No activity|Записей нет|Keine Einträge|Aucune entrée|Sin actividad|暂无记录")}</div>`;
    };
    field.oninput=render;render();
    root.querySelector("button").onclick=async e=>{
      if(await ask(sectionName("journal"),e.target.textContent+"?",e.target.textContent)){
        await api("journal.clear");go("journal");
      }
    };
  });
  build();go("home");
  if(!window.smokeMode) releaseUpdates.start();
})();

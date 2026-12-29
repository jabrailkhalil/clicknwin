(() => {
  const title=()=>sectionName("profiles");
  const presetNames={
    basic:"Basic setup|Базовая настройка|Grundeinstellungen|Configuration de base|Configuración inicial|基本设置",
    work:"Files|Работа с файлами|Dateien|Fichiers|Archivos|文件",
    night:"Dark theme|Тёмная тема|Dunkles Design|Mode sombre|Modo oscuro|深色模式",
    author:"Author’s apps|Программы автора|Apps des Autors|Apps de l’auteur|Apps del autor|作者应用",
    mine:"My setup|Мой набор|Mein Profil|Mon profil|Mi perfil|我的配置",
    undo:"Restore settings|Вернуть настройки|Wiederherstellen|Restaurer|Restaurar|还原设置"
  };
  const msg={
    export:"Save JSON|Сохранить JSON|JSON sichern|Exporter JSON|Exportar JSON|保存 JSON",
    load:"Import JSON|Импорт JSON|JSON laden|Importer JSON|Importar JSON|导入 JSON",
    skip:"Unsupported or unavailable on this Mac|Пропущено на этом Mac|Auf diesem Mac nicht verfügbar|Ignoré sur ce Mac|Omitido en este Mac|此 Mac 不支持",
    install:"Apps and downloads|Программы и загрузки|Apps und Downloads|Apps et téléchargements|Apps y descargas|应用和下载",
    add:"Include installed apps|Добавить установленные|Installierte hinzufügen|Ajouter les apps installées|Añadir instaladas|添加已安装应用",
    selected:"Selected|Выбрано|Ausgewählt|Sélection|Elegidos|已选",
    settings:"Preferences|Настройки|Einstellungen|Préférences|Ajustes|设置",
    filter:"Filter apps|Фильтр программ|Apps filtern|Filtrer les apps|Filtrar apps|筛选应用",
    off:"Off|Выкл|Aus|Non|No|关",on:"On|Вкл|Ein|Oui|Sí|开"
  };
  const w=k=>L(msg[k]);
  function source(id){
    return ["translate","beam"].includes(id)
      ? L("GitHub ZIP · install manually|ZIP с GitHub · установка вручную|GitHub ZIP · manuell installieren|ZIP GitHub · installation manuelle|ZIP GitHub · instalación manual|GitHub ZIP · 手动安装")
      : "Homebrew";
  }
  page("profiles",async(root,params)=>{
    let enable=new Map(),apps=new Set();
    root.innerHTML=`<div class="empty">${loadingText()}</div>`;
    const meta=await api("profile.options");
    const storeOnly=new Set(meta.storeOnly||[]);
    const selectable=id=>Object.prototype.hasOwnProperty.call(meta.apps,id)&&!storeOnly.has(id);
    const keys=Object.keys(meta.values);
    const label=k=>settingTitle(k,meta.labels[k]);
    const showValue=(k,v)=>meta.codes[k]?settingChoice(v):w(v?"on":"off");
    const readValue=(k,v)=>meta.codes[k]?v:v==="1";
    const presetButtons=Object.keys(presetNames).filter(k=>k==="undo"?meta.undo.length:k!=="mine"||meta.mine);
    root.innerHTML=`<div class="toolbar"><button data-act="open">${w("load")}</button><button data-act="github">GitHub</button>
      ${presetButtons.map(k=>`<button data-act="${k}">${L(presetNames[k])}</button>`).join("")}</div>
      <div class="card row" hidden id="github"><input class="grow" placeholder="https://github.com/…/blob/main/profile.json"><button data-act="fetch">${w("load")}</button></div>
      <div id="skips" class="card" hidden></div>
      <div class="card">
        <div class="row wrap"><b id="count" class="grow"></b>
          <button data-act="remember">${saveText()} · ${L(presetNames.mine)}</button>
          <button data-act="export">${w("export")}</button>
          <button data-act="apply" class="primary">${applyText()}</button></div>
        <div id="outcome" hidden></div>
      </div>
      <details class="card" open><summary>${w("settings")}</summary><div id="prefs"></div></details>
      <details class="card"><summary>${w("install")}</summary>
        <div class="toolbar"><input id="filter" type="search" class="grow" placeholder="${w("filter")}">
        <button data-act="installed">${w("add")}</button></div>
        <div id="apps"></div></details>`;
    const get=sel=>root.querySelector(sel);
    const [settingsBlock,appsBlock]=root.querySelectorAll("details");
    const count=()=>{
      get("#count").textContent=w("selected")+" · "+(enable.size+apps.size);
      for(const button of root.querySelectorAll("[data-act=apply],[data-act=remember],[data-act=export]")) button.disabled=!(enable.size+apps.size);
    };
    const drawApps=()=>{
      const q=get("#filter").value.trim().toLowerCase();
      const list=Object.keys(meta.apps).filter(id=>(meta.apps[id]+" "+id).toLowerCase().includes(q));
      list.sort((a,b)=>Number(apps.has(b))-Number(apps.has(a))||meta.apps[a].localeCompare(meta.apps[b]));
      get("#apps").innerHTML=list.map(id=>storeOnly.has(id)
        ? `<div class="item"><span class="grow">${esc(meta.apps[id])}</span><small>${L("Save the test ZIP separately in Store|ZIP тестовой версии сохраняется отдельно в Магазине|Test-ZIP separat im Store sichern|ZIP de test à enregistrer depuis la boutique|Guarda el ZIP de prueba desde la tienda|请在商店单独保存测试版 ZIP")}</small></div>`
        : `<label class="item"><input type="checkbox" data-app="${esc(id)}" ${apps.has(id)?"checked":""}>
        <span class="grow">${esc(meta.apps[id])}</span><small>${source(id)} · ${esc(id)}</small></label>`).join("");
    };
    const draw=()=>{
      const ordered=keys.slice().sort((a,b)=>Number(enable.has(b))-Number(enable.has(a)));
      get("#prefs").innerHTML=ordered.map(k=>{
        const current=meta.values[k],v=enable.get(k)??current;
        const disabled=k==="app-theme"&&!meta.manual;
        const options=meta.codes[k]
          ? (v===null?`<option value="" selected disabled>${esc(settingChoice(null))}</option>`:"")+
            meta.codes[k].map(code=>`<option value="${code}" ${v===code?"selected":""}>${esc(settingChoice(code))}</option>`).join("")
          : `<option value="1" ${v?"selected":""}>${w("on")}</option><option value="0" ${v?"":"selected"}>${w("off")}</option>`;
        return `<div class="item"><label class="row grow"><input type="checkbox" data-pref="${k}" ${enable.has(k)?"checked":""} ${disabled||v===null?"disabled":""}>
          <span>${esc(label(k))}</span></label><small>${disabled?"Auto":esc(showValue(k,current))} →</small>
          <select aria-label="${esc(label(k))}" data-value="${k}" ${disabled?"disabled":""}>${options}</select></div>`;
      }).join("");
      drawApps();count();
    };
    function load(data) {
      enable=new Map(Object.entries(data.values));
      for(const [key,value] of enable)if(value===null){
        enable.delete(key);data.skipped.push(label(key)+" · "+settingChoice(null));
      }
      if(!meta.manual && enable.delete("app-theme"))data.skipped.push("app-theme · Auto");
      // Local presets also have to follow the catalog for this OS and CPU.
      // An unavailable, invisible app would invalidate the entire profile.
      apps=new Set();
      for(const id of data.ids){
        if(selectable(id))apps.add(id);
        else data.skipped.push(id);
      }
      get("#filter").value="";
      get("#skips").hidden=!data.skipped.length;
      get("#skips").innerHTML=`<b>${w("skip")} · ${data.skipped.length}</b><pre>${esc(data.skipped.join("\n"))}</pre>`;
      settingsBlock.open=enable.size>0||apps.size===0;
      appsBlock.open=apps.size>0;
      get("#outcome").hidden=true;
      draw();
    }
    get("#filter").oninput=drawApps;
    root.onchange=e=>{
      const el=e.target,{app,pref,value}=el.dataset;
      if(app&&selectable(app))el.checked?apps.add(app):apps.delete(app);
      if(pref)el.checked?enable.set(pref,readValue(pref,get(`[data-value="${pref}"]`).value)):enable.delete(pref);
      if(value){
        enable.set(value,readValue(value,el.value));
        const check=get(`[data-pref="${value}"]`);
        check.disabled=false;check.checked=true;
      }
      count();
    };
    async function perform(mode) {
      if(mode==="basic"||mode==="work"){
        const values=mode==="work"
          ? {extensions:true,hidden:true,"finder-path":true,"finder-first":true,"finder-status":true}
          : {extensions:true,"finder-path":true,"finder-first":true};
        load({values,ids:mode==="basic"?["translate","beam","firefox"]:[],skipped:[]});
        return;
      }
      if(mode==="undo"){
        if(await ask(L(presetNames.undo),meta.undo.map(label).join("\n"),applyText())){
          await api("profile.undo",{expected:meta.undo});toast(done());go("profiles");
        }
        return;
      }
      if(mode==="github"){get("#github").hidden=false;get("#github input").focus();return}
      if(mode==="installed"){
        const inventory=await api("store.list");
        for(const id of Object.keys(inventory.installed)) if(selectable(id))apps.add(id);
        appsBlock.open=true;drawApps();count();return;
      }
      if(mode==="save"||mode==="full"){
        load({values:{...meta.values},ids:[],skipped:[]});
        if(mode==="full")return perform("installed");
        return perform("export");
      }
      if(mode==="open"||mode==="fetch"||presetNames[mode]){
        let source={preset:mode};
        if(mode==="open"){
          const path=await pick("file");if(!path)return;
          source={path};
        }
        if(mode==="fetch")source={url:get("#github input").value};
        load(await api("profile.read",source));return;
      }
      const payload={values:Object.fromEntries(enable),ids:[...apps]};
      if(mode==="export"||mode==="remember"){
        const mine=mode==="remember";
        const path=mine?"":await pick("save","cliknwin.json");if(!mine&&!path)return;
        if(mine&&meta.mine&&!await ask(title(),L(presetNames.mine),saveText()))return;
        toast(await api("profile.save",{...payload,mine,path}));
        if(mine)go("profiles",{mode:"mine"});
      } else if(mode==="apply"){
        const details=[...enable].map(([k,v])=>label(k)+" → "+showValue(k,v));
        if(apps.size)details.push("\n"+w("install"),...[...apps].map(id=>meta.apps[id]+" · "+source(id)));
        if(!await ask(title(),details.join("\n"),applyText()))return;
        const result=await api("profile.apply",payload);
        const out=get("#outcome");
        out.hidden=false;
        out.innerHTML=`<p>${w("settings")} · ${result.settings?.changed?.length||0}</p>`;
        if(result.appError)out.innerHTML+=`<p style="color:var(--red)">${esc(result.appError)}</p>`;
        if(result.settings?.restart?.length)out.innerHTML+=`<p class="muted small">${L("Some changes require signing out.|Для части настроек нужно выйти из системы и войти снова.|Abmeldung erforderlich.|Déconnexion requise.|Reinicia la sesión.|部分设置需重新登录。")}</p>`;
        for(const r of result.apps?.results||[])out.innerHTML+=`<p>${esc(meta.apps[r.id])} · ${esc(r.status)} ${esc(r.detail)}</p>`;
        if(result.settings?.changed?.length){
          meta.undo=result.settings.changed;
          out.innerHTML+=`<button data-act="undo">${L(presetNames.undo)}</button>`;
          Object.assign(meta.values,payload.values);draw();
        }
      }
    }
    root.onclick=e=>{
      const button=e.target.closest("[data-act]");
      if(button)working(button,()=>perform(button.dataset.act));
    };
    draw();
    if(params.mode && params.mode!=="profiles")await perform(params.mode);
  });
})();

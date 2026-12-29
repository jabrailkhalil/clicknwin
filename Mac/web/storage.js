(() => {
  "use strict";
  const text = s => tr(...s.split("|"));
  const call = (action, args={}) => api("storage."+action,args);
  const memoryLabel = () => text("Memory|Память|Speicher|Mémoire|Memoria|内存");
  const volumesLabel = () => text("Volumes|Тома|Volumes|Volumes|Volúmenes|宗卷");
  const checkLabel = () => text("Verify volume|Проверить том|Volume prüfen|Vérifier le volume|Verificar volumen|验证宗卷");
  const quitLabel = () => text("Request quit|Предложить закрыть|Beenden anfragen|Demander à quitter|Solicitar salida|请求退出");
  const monitorLabel = () => text("Activity Monitor|Мониторинг системы|Aktivitätsanzeige|Moniteur d’activité|Monitor de Actividad|活动监视器");
  const tag = value => value ? `<span class="badge">${esc(value)}</span>` : "";
  const button = (action,label,cls="") => `<button data-action="${action}" class="${cls}">${label}</button>`;

  function volumeCard(row, index) {
    const type = row.internal === true ? text("Internal|Внутренний|Intern|Interne|Interno|内置")
      : row.internal === false ? text("External|Внешний|Extern|Externe|Externo|外置") : "";
    const readOnly = text("Read-only|Только чтение|Nur Lesen|Lecture seule|Solo lectura|只读");
    const encrypted = text("Encrypted|Зашифрован|Verschlüsselt|Chiffré|Cifrado|已加密");
    const used = text("Used|Занято|Belegt|Utilisé|Usado|已使用");
    const free = text("Free|Свободно|Frei|Libre|Libre|可用");
    return `<section class="card" data-volume="${index}">
      <div class="row wrap">
        <div class="grow"><h3>${esc(row.name)}</h3><span class="small">${esc(row.path)}</span></div>
        ${tag(type)}${tag(row.format)}${tag(row.readOnly && readOnly)}${tag(row.encrypted && encrypted)}
      </div>
      <div class="row small" style="margin-top:14px"><span class="grow">${used} · ${fmt(row.used)}</span><strong>${free} · ${fmt(row.free)}</strong></div>
      <progress max="${row.total || 1}" value="${row.used}" aria-label="${used}"></progress>
      <div class="row wrap" style="margin-top:12px">
        <span class="grow muted small">${esc([row.device,fmt(row.total),row.smart && "S.M.A.R.T. · "+row.smart].filter(Boolean).join("  ·  "))}</span>
        ${button("browse","FreeSpace ↗","link")}${row.key?button("verify",checkLabel()):""}
      </div>
      <div class="volume-result" aria-live="polite"></div>
    </section>`;
  }

  async function renderMemory(body, data) {
    const note = text("Resident memory of each app’s main process. Helper processes are excluded. System apps are protected.|Показана память основного процесса каждой программы без вспомогательных процессов. Системные приложения здесь закрыть нельзя.|Residenter Speicher des Hauptprozesses ohne Hilfsprozesse. System-Apps sind geschützt.|Mémoire résidente du processus principal, hors processus auxiliaires. Les apps système sont protégées.|Memoria residente del proceso principal sin procesos auxiliares. Las apps del sistema están protegidas.|仅统计各应用主进程的驻留内存，不包含辅助进程。无法在此退出系统应用。");
    body.innerHTML=`<section class="card">
      <div class="row wrap"><strong class="grow">${memoryLabel()}${data.physical?" · "+fmt(data.physical):""}</strong>
        ${button("monitor",monitorLabel()+" ↗")}</div>
      <p class="small">${note}</p>
      ${data.warning?`<p class="muted small">${esc(data.warning)}</p>`:""}
      ${data.apps.map((app,i)=>`<div class="item" data-app="${i}">
        <span class="storage-icon"></span><div class="grow"><strong>${esc(app.name)}</strong>
        <div class="small" title="${esc(app.path)}">PID ${app.pid}</div></div>
        <div style="width:24%;font-variant-numeric:tabular-nums">${fmt(app.bytes)}
          <div class="disk" style="margin-top:4px"><div style="width:${100*app.bytes/Math.max(1,data.apps[0].bytes)}%"></div></div></div>
        <div style="min-width:132px;text-align:right">${app.key ? button("quit",quitLabel()) : tag(text("Protected|Защищено|Geschützt|Protégé|Protegido|受保护"))}</div>
      </div>`).join("") || `<div class="empty">${text("No apps available|Нет доступных приложений|Keine Apps verfügbar|Aucune app disponible|Sin apps disponibles|暂无可用应用")}</div>`}
    </section>`;
    const slots = body.querySelectorAll(".storage-icon");
    for (let i=0; i<slots.length && body.isConnected; i+=12) {
      try {
        const icons=await api("native.icons",{paths:data.apps.slice(i,i+12).map(app=>app.path)});
        icons.forEach((url,j)=>{
          if (!String(url).startsWith("data:image/png;base64,") || !slots[i+j]) return;
          const img=new Image(30,30);
          img.alt="";img.src=url;slots[i+j].append(img);
        });
      } catch (_) { break; }
    }
  }

  page("storage", async (root,params={})=>{
    let active=params.tab==="memory"?"memory":"list";
    let volumes=[], apps=[], pending=false;
    root.innerHTML=`<div class="toolbar">
        ${button("list",volumesLabel())}${button("memory",memoryLabel())}<span class="grow"></span>
        ${button("refresh",text("Refresh|Обновить|Aktualisieren|Actualiser|Actualizar|刷新"))}
      </div><div class="storage-status" aria-live="polite"></div><div class="storage-content"></div>`;
    const body=root.querySelector(".storage-content"), status=root.querySelector(".storage-status");
    const buttons=()=>root.querySelectorAll("button");
    const busy=on=>{pending=on;buttons().forEach(b=>b.disabled=on)};
    async function refresh() {
      root.querySelectorAll(".toolbar button").forEach(b=>{
        b.classList.toggle("primary",b.dataset.action===active);
        b.setAttribute("aria-pressed",String(b.dataset.action===active));
      });
      busy(true);
      body.innerHTML="<progress></progress>";
      try {
        const data=await call(active);
        if (!root.isConnected) return;
        if (active==="memory") {
          apps=data.apps;
          await renderMemory(body,data);
        } else {
          volumes=data;
          const note=text("APFS volumes may share free space. Verification checks the file system without repair.|Тома APFS могут делить свободное место. Проверка файловой системы выполняется без ремонта.|APFS-Volumes teilen sich unter Umständen freien Platz. Es wird nur geprüft.|Les volumes APFS peuvent partager leur espace libre. Vérification sans réparation.|Los volúmenes APFS pueden compartir espacio libre. Se verifica sin reparar.|APFS 宗卷可能共享可用空间。仅检查文件系统，不进行修复。");
          body.innerHTML=`<p class="muted small">${note}</p>`+volumes.map(volumeCard).join("");
        }
      } catch (error) {
        body.textContent=error.message;
        if (active==="memory") body.insertAdjacentHTML("beforeend",button("monitor",monitorLabel()));
      } finally {busy(false)}
    }
    root.onclick=async event=>{
      const target=event.target.closest("[data-action]");
      if (!target || pending) return;
      const action=target.dataset.action, card=target.closest("[data-volume]");
      status.textContent="";
      if (["list","memory","refresh"].includes(action)) {
        if (action!=="refresh") active=action;
        await refresh();
      } else if (action==="monitor") await call("monitor");
      else if (action==="browse") go("space",{path:volumes[+card.dataset.volume].path});
      else if (action==="verify") {
        const volume=volumes[+card.dataset.volume];
        const note=text("This may take several minutes. The volume may be temporarily unavailable. No repairs will run.|Проверка может занять несколько минут. Том может стать временно недоступен. Исправление ошибок не запускается.|Das Volume ist eventuell kurzzeitig nicht verfügbar. Keine Reparatur.|Le volume peut être indisponible pendant quelques minutes. Aucune réparation.|El volumen puede no estar disponible durante unos minutos. No se reparará.|检查可能需要几分钟，宗卷可能暂时不可用。不会执行修复。");
        if (!await ask(checkLabel(),[volume.name,volume.path,volume.device,"",note].join("\n"),checkLabel())) return;
        const result=card.querySelector(".volume-result");
        busy(true);
        result.innerHTML="<progress></progress>";
        const log=document.createElement("pre");
        try {
          log.textContent=await call("verify",{key:volume.key, confirmed:true}) || text("Verified|Проверено|Geprüft|Vérifié|Verificado|已验证");
        } catch (error) {log.textContent=error.message}
        finally {
          result.replaceChildren(log);
          busy(false);
          target.remove();
        }
      } else if (action==="quit") {
        const app=apps[+target.closest("[data-app]").dataset.app];
        const note=text("Save your work. The app can ask you to confirm or decline to quit.|Сохраните работу. Программа может запросить подтверждение или отказаться от выхода.|Speichern Sie Ihre Arbeit. Die App kann nachfragen oder ablehnen.|Enregistrez votre travail. L’app peut demander confirmation ou refuser.|Guarda el trabajo. La app puede pedir confirmación o negarse a salir.|请先保存工作。应用可以请求确认或拒绝退出。");
        if (!await ask(quitLabel()+" · "+app.name,[app.path,"PID "+app.pid,"",note].join("\n"),quitLabel())) return;
        busy(true);
        try {
          const sent=await call("quit",{key:app.key,confirmed:true});
          status.textContent=app.name+" · "+(sent?text("Quit requested|Запрос на выход отправлен|Beenden angefragt|Demande envoyée|Solicitud enviada|已请求退出"):text("Request declined|Запрос отклонён|Anfrage abgelehnt|Demande refusée|Solicitud rechazada|已拒绝请求"));
          await new Promise(resolve=>setTimeout(resolve,700));
          if (root.isConnected) await refresh();
        } catch (error) {
          status.textContent=error.message;
          target.remove();
        } finally {busy(false)}
      }
    };
    await refresh();
  });
})();

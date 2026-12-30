// cliknwin itself is independent of Store and Homebrew updates.
const releaseUpdates = (() => {
  "use strict";
  const labels = {
    automatic:"Check at startup, at most once a day|Проверять при запуске не чаще раза в сутки|Beim Start höchstens einmal täglich prüfen|Vérifier au démarrage, au plus une fois par jour|Comprobar al iniciar, como máximo una vez al día|启动时检查，每天最多一次",
    privacy:"Checks contact GitHub for public release information. You download and install updates yourself.|При проверке cliknwin запрашивает у GitHub список публичных релизов. Скачивание и установка вручную.|Die Prüfung ruft öffentliche Versionsdaten von GitHub ab. Download und Installation erfolgen manuell.|La vérification consulte les versions publiques sur GitHub. Le téléchargement et l’installation sont manuels.|La comprobación consulta las versiones públicas en GitHub. La descarga e instalación son manuales.|检查时会向 GitHub 查询公开版本。更新需要手动下载并安装。",
    check:"Check for updates|Проверить обновления|Nach Updates suchen|Rechercher des mises à jour|Buscar actualizaciones|检查更新",
    checking:"Checking GitHub…|Проверяем GitHub…|GitHub wird abgefragt…|Vérification sur GitHub…|Consultando GitHub…|正在查询 GitHub…",
    current:"You’re up to date.|Установлена актуальная версия.|Die App ist aktuell.|L’app est à jour.|La app está actualizada.|已是最新版本。",
    empty:"No stable release for this Mac yet.|Стабильных выпусков для этого Mac пока нет.|Noch keine stabile Version für diesen Mac.|Aucune version stable pour ce Mac.|Aún no hay versión estable para este Mac.|尚无适用于此 Mac 的稳定版本。",
    available:"Update available|Доступно обновление|Update verfügbar|Mise à jour disponible|Actualización disponible|有可用更新",
    cached:"Previously found on|Найдено при проверке|Zuvor gefunden am|Trouvée lors de la vérification du|Encontrada en la comprobación del|上次发现更新的时间",
    error:"Couldn’t check GitHub. Try again later.|Не удалось проверить GitHub. Попробуйте позже.|GitHub ist nicht erreichbar. Bitte später erneut versuchen.|Impossible de consulter GitHub. Réessayez plus tard.|No se pudo consultar GitHub. Inténtalo más tarde.|无法查询 GitHub，请稍后重试。",
    failed:"Couldn’t complete the action. Try again.|Не удалось выполнить действие. Повторите попытку.|Aktion fehlgeschlagen. Bitte erneut versuchen.|Échec de l’action. Réessayez.|La acción falló. Inténtalo de nuevo.|操作失败，请重试。",
    open:"Open release on GitHub|Открыть выпуск на GitHub|Version auf GitHub öffnen|Ouvrir la version sur GitHub|Abrir versión en GitHub|在 GitHub 上查看版本",
    later:"Remind me later|Напомнить позже|Später erinnern|Me le rappeler plus tard|Recordar más tarde|稍后提醒",
    skip:"Skip this version|Пропустить версию|Version überspringen|Ignorer cette version|Omitir esta versión|跳过此版本",
    skipped:"Version skipped|Версия пропущена|Version übersprungen|Version ignorée|Versión omitida|已跳过此版本",
    snoozed:"Reminders paused for 24 hours|Напоминания отложены на сутки|Erinnerungen für 24 Stunden pausiert|Rappels suspendus pendant 24 h|Avisos pausados durante 24 horas|已暂停提醒 24 小时",
    restore:"Resume reminders|Вернуть напоминания|Wieder erinnern|Réactiver les rappels|Reanudar avisos|恢复提醒"
  };
  const t = key => L(labels[key]);
  let state, initial, checking = false, saving = false, notice = false;
  const chip = () => state.arch === "arm64" ? "Apple Silicon" : "Intel";
  function button(action, primary=false) {
    const text = action === "open" ? "GitHub ↗" : t(action);
    return `<button data-release="${action}" title="${t(action)}" class="${primary?"primary":""}" ${saving||checking?"disabled":""}>${text}</button>`;
  }
  function offer() {
    const paused = state.skipped || state.later;
    const actions = paused ? button("restore") : button("later")+button("skip");
    return `<div class="grow"><b>${t("available")}</b>
      <small>cliknwin ${esc(state.version)} · ${chip()}</small></div>
      ${button("open",true)}${state.automatic?actions:""}`;
  }
  function render() {
    if (!state) return;
    const banner = $("#releaseNotice"), card = $("#releaseCard");
    banner.hidden = !notice;
    if (notice) {
      banner.innerHTML = offer();
      banner.onclick = click;
    }
    if (!card) return;
    const available = !checking && state.status === "available";
    const status = checking ? t("checking") : available ?
      (!state.automatic?"":state.skipped?t("skipped"):state.later?t("snoozed"):"") :
      (state.status==="idle"?"":t(state.status));
    const date = state.last && !checking ? new Date(state.last*1000).toLocaleString(lang()) : "";
    card.innerHTML = `<h2>cliknwin ${esc(state.current)} · macOS · ${chip()}</h2>
      <label class="item"><span class="grow">${t("automatic")}<small>${t("privacy")}</small></span>
        <input role="switch" class="pref-switch" type="checkbox" ${state.automatic?"checked":""} ${saving?"disabled":""}></label>
      <div class="row wrap">${button("check")}<span role="status" class="grow">${status}<small>${esc(date)}</small></span></div>
      ${available?`<div class="row wrap">${offer()}</div>`:""}
      ${!checking && state.status==="error" && state.cached ? `<div class="row wrap">
        <div class="grow">cliknwin ${esc(state.version)} · ${chip()}
          <small>${t("cached")} ${esc(new Date(state.cached*1000).toLocaleString(lang()))}</small>
        </div>${button("open")}</div>`:""}`;
    card.querySelector("input").onchange = e => change("automatic",{enabled:e.target.checked});
    card.onclick = click;
  }
  async function change(action,args) {
    if (saving) return;
    saving = true;
    render();
    try {
      const result = await api("release."+action,args);
      if (action !== "open") {
        state = result;
        if (action !== "automatic" || !state.automatic) notice = false;
        if (action === "later" || action === "skip") toast(t(action==="later"?"snoozed":"skipped"));
      }
    } catch { toast(t("failed")); }
    finally { saving = false; render(); }
  }
  function click(event) {
    const action = event.target.closest("[data-release]")?.dataset.release;
    if (!action || saving || checking) return;
    return action === "check" ? check(false) : change(action,{tag:state.tag});
  }
  async function check(automatic) {
    if (checking) return;
    checking = true;
    notice = false;
    render();
    try {
      state = automatic ? await api("release.startup") : await api("release.check",{confirmed:true});
      notice = !!state.notify && state.automatic && state.status === "available";
    } catch {
      state = {...state,status:"error",cached:0};
    } finally { checking = false; render(); }
  }
  async function mount() {
    try {
      if (!state) {
        if (!initial) initial = api("release.status");
        state = await initial;
      }
      render();
    } catch {
      initial = null;
      const card = $("#releaseCard");
      if (card) card.textContent = t("failed");
    }
  }
  async function start() {
    await mount();
    if (state?.due) await check(true);
  }
  return {start,mount,render};
})();

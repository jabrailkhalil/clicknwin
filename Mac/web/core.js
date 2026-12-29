"use strict";
const pages = new Map();
const page = (id, render) => pages.set(id, render);
const $ = selector => document.querySelector(selector);
const languages = {en:"English", ru:"Русский", de:"Deutsch", fr:"Français", es:"Español", zh:"简体中文"};
const quickModeOn = Boolean(window.quickMode);
const language = () => localStorage.getItem("language") || "";
const lang = () => {
  const preferred = language() || navigator.language.split("-")[0];
  return Object.hasOwn(languages,preferred) ? preferred : "en";
};
const tr = (...labels) => labels[Object.keys(languages).indexOf(lang())] || labels[0];
const L = text => tr(...text.split("|"));
const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"})[c]);
function fmt(bytes) {
  const amount = Math.max(0,Number(bytes)||0);
  const unit = Math.min(5,Math.floor(Math.log(Math.max(1,amount))/Math.log(1000)));
  return (amount/1000**unit).toLocaleString(lang(),{maximumFractionDigits:1})+" "+["B","KB","MB","GB","TB","PB"][unit];
}
const api = async (name,args={}) => window.webkit.messageHandlers.bridge.postMessage({name,args});
const pick = async (mode,name="") => (await api("native.pick",{mode,name})) ?? null;
const done = () => L("Done|Готово|Fertig|Terminé|Listo|完成");
const loadingText = () => L("Loading…|Загрузка…|Wird geladen…|Chargement…|Cargando…|加载中…");
const cancelText = () => L("Cancel|Отмена|Abbrechen|Annuler|Cancelar|取消");
const saveText = () => L("Save|Сохранить|Speichern|Enregistrer|Guardar|保存");
const applyText = () => L("Apply|Применить|Anwenden|Appliquer|Aplicar|应用");
const chooseText = () => L("Choose…|Выбрать…|Auswählen…|Choisir…|Elegir…|选择…");
const asset = (id, size=21) => `<img src="assets/Fluent/${id}.png" width="${size}" height="${size}" alt="">`;
let timerMessage;
function toast(message) {
  const output = $("#message");
  output.textContent = String(message?.message || message);
  output.hidden = false;
  clearTimeout(timerMessage);
  output.onclick = () => output.hidden = true;
  timerMessage = setTimeout(output.onclick,Math.min(18000,3000+output.textContent.length*55));
}
window.addEventListener("unhandledrejection",e=>toast(e.reason));
window.addEventListener("error",e=>toast(e.message));
function ask(title,body,confirmLabel) {
  const dialog = $("#confirm");
  if (dialog.open) return Promise.resolve(false);
  dialog.querySelector("h2").textContent=title;
  dialog.querySelector("p").textContent=body;
  const [cancel,ok]=dialog.querySelectorAll("button");
  cancel.textContent=cancelText();
  ok.textContent=confirmLabel||applyText();
  cancel.onclick=()=>dialog.close("no");
  ok.onclick=()=>dialog.close("yes");
  return new Promise(resolve=>{
    dialog.returnValue="no";
    dialog.onclose=()=>resolve(dialog.returnValue==="yes");
    dialog.showModal();
    cancel.focus();
  });
}
async function working(button,fn) {
  if (button.disabled) return;
  const text=button.textContent;
  button.disabled=true;
  button.textContent=loadingText();
  try {return await fn()} finally {button.textContent=text;button.disabled=false}
}
const sections = {
  home:["home","Home|Главная|Start|Accueil|Inicio|主页"],
  search:["list","Search|Поиск файлов|Suche|Recherche|Buscar|搜索"],
  store:["store","Store|Магазин|Store|Boutique|Tienda|商店"],
  updates:["update","App updates|Обновления|Updates|Mises à jour|Actualizaciones|应用更新"],
  uninstall:["apps","Uninstaller|Удаление программ|Deinstallation|Désinstallation|Desinstalar|卸载程序"],
  clean:["clean","Cleanup|Очистка|Bereinigung|Nettoyage|Limpieza|清理"],
  space:["board","FreeSpace"],
  duplicates:["file","Duplicates|Дубликаты|Duplikate|Doublons|Duplicados|重复文件"],
  storage:["bright","Disks & memory|Диски и память|Laufwerke & RAM|Disques et mémoire|Discos y memoria|磁盘和内存"],
  appearance:["appearance","Appearance|Оформление|Darstellung|Apparence|Apariencia|外观"],
  folders:["color","Folder icons|Значки папок|Ordnersymbole|Icônes des dossiers|Iconos de carpetas|文件夹图标"],
  menu:["menu","Finder actions|Действия Finder|Finder-Aktionen|Actions du Finder|Acciones del Finder|访达操作"],
  system:["system","System|Система|System|Système|Sistema|系统"],
  startup:["timer","Login items|Автозагрузка|Anmeldeobjekte|Ouverture|Inicio de sesión|登录项"],
  music:["media","Player|Плеер|Player|Lecteur|Reproductor|播放器"],
  tools:["tools","Utilities|Утилиты|Werkzeuge|Utilitaires|Utilidades|工具"],
  profiles:["person","Profiles|Профили|Profile|Profils|Perfiles|配置文件"],
  journal:["journal","Activity log|Журнал действий|Protokoll|Journal|Registro|活动记录"],
  device:["drivers","About this Mac|Об устройстве|Über diesen Mac|À propos du Mac|Acerca del Mac|关于本机"],
  options:["config","Preferences|Настройки|Einstellungen|Préférences|Preferencias|偏好设置"]
};
const sectionName = id => L(sections[id][1]);
let current="home", lastParams={};
async function go(id,params={}) {
  if (!pages.has(id)) throw new Error("Missing view "+id);
  current=id; lastParams=params;
  document.documentElement.lang=lang();
  $("h1").textContent=sectionName(id==="updates"?"store":id);
  const active = id==="folders"?"appearance":id==="updates"?"store":id;
  for(const item of document.querySelectorAll("aside [data-id]")){
    item.setAttribute("aria-current",item.dataset.id===active?"page":"false");
    if(item.dataset.id===active)item.scrollIntoView({block:"nearest"});
  }
  const host=$("#view"),root=document.createElement("div");
  host.replaceChildren(root); host.scrollTop=0;
  try {
    await pages.get(id)(root,params);
  } catch(e) {
    if(!root.isConnected) return;
    const message=document.createElement("div");
    message.className="card";
    message.textContent=e.message||String(e);
    root.prepend(message);
  }
}

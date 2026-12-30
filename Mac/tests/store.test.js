// Real Classic Store handlers against a local DOM and a recording bridge.
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const source = fs.readFileSync(path.join(__dirname, "../web/store.js"), "utf8");

async function view(page, config={}, locale=0) {
  const calls=[], pages={}, nodes=new Map(), listeners={};
  function get(key) {
    if(key===".store-strip progress") return null;
    if (!nodes.has(key)) nodes.set(key,{
      isConnected:true, hidden:key===".store-recheck", querySelector:get, querySelectorAll:()=>[],
      addEventListener:(name,fn)=>listeners[name]=fn, dispatchEvent:event=>listeners[event.type](),
      replaceChildren(){this.innerHTML="";}
    });
    return nodes.get(key);
  }
  const catalog=[
    {id:"tree",name:"Tree",kind:"formula",group:"Terminal"},
    {id:"firefox",name:"Firefox",kind:"cask",group:"Browsers"}
  ];
  async function api(name,args) {
    calls.push({name,args:structuredClone(args)});
    switch (name) {
      case "store.catalog":
        return {catalog,brew:config.brew!==false,setup:config.setup||"installer",ignored:["tree"],
                favorites:[],history:[],macOS:"15.0",architecture:"arm64",ignoredIssue:!!config.broken};
      case "store.snapshot": return {installed:{},launchers:{},missing:{},conflicts:[],issue:""};
      case "store.ignore": return [];
      case "store.setup":
      case "store.tools":
      case "store.reset_ignored": return true;
      case "store.ready": return false;
      case "store.updates":
        if(config.offline) throw new Error("offline");
        return {tree:{current:"1.2",latest:"1.3"}};
      default: throw Error(name);
    }
  }
  const document={head:{append(){}},createElement:()=>({}),querySelector:get};
  const window={addEventListener:(name,fn)=>listeners[name]=fn};
  const root=get("root");
  vm.runInNewContext(source,{
    window,document,api,Event:class {constructor(type){this.type=type;}},
    page:(key,handler)=>pages[key]=handler,sectionName:String,tr:(...labels)=>labels[locale],esc:String,
    go:name=>calls.push({name}),toast(){},loadingText:()=>"…",
    ask:async(title,detail)=>{calls.push({name:"confirm",title,detail});return config.confirm===true;}
  });
  await pages[page](root);
  return {calls,get,root,listeners,names:()=>calls.map(c=>c.name)};
}

test("restarting cancelled Homebrew setup always requires another explicit confirmation",async()=>{
  for (const setup of ["installer","tools"]) {
    const config={brew:false,confirm:true,setup};
    const {get,names,listeners}=await view("updates",config);
    const start=get("button"), restart=get(".store-restart");
    const action=setup==="tools"?"store.tools":"store.setup";
    assert.ok(restart.hidden);
    await start.onclick();
    assert.equal(restart.hidden,false);
    assert.deepEqual(names(),["store.catalog","confirm",action]);
    listeners.focus();
    await new Promise(resolve=>setImmediate(resolve));
    await start.onclick();
    assert.equal(names().filter(x=>x===action).length,1);
    assert.deepEqual(names().slice(-2),Array(2).fill(setup==="tools"?"updates":"store.ready"));
    config.confirm=false;
    await restart.onclick();
    assert.equal(names().at(-1),"confirm");
    config.confirm=true;
    await restart.onclick();
    assert.deepEqual(names().slice(-2),["confirm",action]);
  }
});

test("restoring exclusions is local and update failures leave a retry button",async()=>{
  const config={offline:true};
  const {get,names}=await view("updates",config);
  const check=get(".store-check"), results=get(".store-updates"), hint=get(".store-recheck");
  await get(".store-ignored").onclick({target:{closest:()=>({dataset:{restore:"tree"}})}});
  assert.deepEqual(names(),["store.catalog","store.ignore"]);
  assert.equal(hint.hidden,false);
  await check.onclick();
  assert.match(results.innerHTML,/role="alert">offline/);
  assert.equal(check.disabled,false);
  assert.ok(get(".store-upgrade").disabled);
  config.offline=false;
  await check.onclick();
  assert.equal(hint.hidden,true);
  assert.match(results.innerHTML,/Tree/);
  assert.match(results.innerHTML,/1\.2 → 1\.3/);
});

test("damaged exclusions block checking until explicit reset in every locale",async()=>{
  for(let locale=0;locale<6;locale++) {
    const config={broken:true};
    const {get,names}=await view("updates",config,locale);
    assert.ok(get(".store-check").disabled);
    assert.doesNotMatch(get(".store-ignored").innerHTML,/undefined|ignoredIssue|resetIgnored/);
    await get("button").onclick();
    assert.deepEqual(names(),["store.catalog","confirm"]);
    config.confirm=true;
    await get("button").onclick();
    assert.deepEqual(names().slice(-3),["confirm","store.reset_ignored","updates"]);
  }
});

test("hidden selections are counted and can be reviewed together without installing",async()=>{
  for(let locale=0;locale<6;locale++) {
    const {get,names}=await view("store",{},locale);
    const chosen=get(".store-selected"), list=get(".store-list");
    const search=get("input[type=search]");
    assert.ok(chosen.disabled);
    get(".store-select").onclick();
    search.value="tree";
    search.oninput();
    assert.doesNotMatch(list.innerHTML,/Firefox/);
    if(locale===1) assert.match(chosen.textContent,/Скрыто фильтрами 1/);
    get(".store-select").onclick();
    chosen.onclick();
    assert.match(list.innerHTML,/Firefox/);
    assert.match(list.innerHTML,/Tree/);
    assert.doesNotMatch(list.innerHTML+chosen.textContent,/undefined/);
    assert.equal(search.value,"");
    assert.equal(get(".store-filter").value,"chosen");
    assert.deepEqual(names(),["store.catalog","store.snapshot"]);
    get(".store-clear").onclick();
    assert.ok(chosen.disabled);
  }
});

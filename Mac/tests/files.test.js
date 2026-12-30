const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const path = require("node:path");
const source = fs.readFileSync(path.join(__dirname,"../web/files.js"),"utf8");

async function view(mode,params={},locale=0) {
  const pages={}, nodes=new Map(), calls=[];
  const root={isConnected:true, querySelector:get, querySelectorAll:()=>[]};
  function get(key) {
    if (!nodes.has(key)) nodes.set(key,{
      value:"",checked:false,style:{},setAttribute(){},removeAttribute(){},focus(){},
      querySelectorAll:()=>[], querySelector:()=>null, getBoundingClientRect:()=>({}),
      replaceChildren(){},options:[],add(){}
    });
    return nodes.get(key);
  }
  const document={head:{append(){}},createElement:()=>({}),hidden:false};
  async function api(name,args){
    calls.push({name,args:structuredClone(args)});
    if(name==="tools.summary")return {home:"/Users/me"};
    if(name==="files.prepared")return params.warm ? {root:"/Users/me",phase:"ready",token:"fixture",checked:212,skipped:0,samples:[]} : null;
    if(name==="files.locations")return [{path:"/Users/me"},{path:"/",total:100,free:60},
      ...(args.volumes ? [{path:"/Volumes/Other",total:30,free:20}]:[])];
    if(name==="files.exclusions" || name==="files.search")return [];
    if(name==="files.start"){
      if(params.noApps)return {phase:"error",error:"Could not verify running apps. Try analyzing again."};
      if(params.cacheDemo)return {phase:"ready",token:"fixture",checked:212,skipped:0,recent:4,busy:0,samples:[]};
      if(params.detachOnStart){root.isConnected=false;return {phase:"scan",token:"fixture"};}
      return {phase:"cancelled",token:"fixture"};
    }
    if(name==="files.cancel")return {phase:"cancelled"};
    if(name==="files.roots")return [{id:1,path:"/Users/me/Library/Caches",size:624}];
    if(name==="files.list")return {items:[],total:208,count:208,volume:624,page:100};
    if(name==="files.cleanPreview")return {ticket:"selection",count:208,size:624,groups:{"Library/Caches":624}};
    if(name==="files.cleanTrash")return {moved:208,failed:0,errors:[]};
    throw Error(name);
  }
  vm.runInNewContext(source,{document,api,page:(key,handler)=>pages[key]=handler,
    pick:async()=>"/Users/me/Documents",tr:(...labels)=>labels[locale],
    esc:String,lang:()=>"en",fmt:String,Option:class{},setInterval:()=>0,clearTimeout(){},
    ask:async(title,detail)=>{calls.push({name:"confirm",title,detail});return params.confirm===true;}});
  await pages[mode](root,params);
  const click=action=>root.onclick({target:{closest:key=>key.includes("button")?{dataset:{action}}:null}});
  const starts=()=>calls.filter(c=>c.name==="files.start").map(c=>c.args);
  return {root,click,get,starts,document,calls};
}

test("cleanup waits for Analyze and explicit FreeSpace paths still run",async()=>{
  const cleanup=await view("clean");
  assert.equal(cleanup.starts().length,0);
  assert.doesNotMatch(cleanup.root.innerHTML,/id="cf-private"/);
  await cleanup.click("scan");
  assert.equal(cleanup.starts().length,1);
  const debug=await view("space",{path:"/tmp/Example"});
  assert.equal(debug.starts()[0].path,"/tmp/Example");
  assert.equal(debug.get(".cf-private").hidden,true);
});

test("cache cleanup requires review and confirmation in every language",async()=>{
  for(let i=0;i<6;i++) {
    const config={cacheDemo:true};
    const p=await view("clean",config,i);
    assert.ok(p.get("#cf-clean-all").disabled);
    assert.match(p.root.innerHTML,/<details id="cf-clean-more">[^]*id="cf-days"[^]*value="7"/);
    await p.click("scan");
    assert.equal(p.get("#cf-clean-all").disabled,false);
    await p.click("clean-all");
    const review=p.get("#cf-clean-selection");
    assert.match(review.innerHTML,/208 · 624/);
    assert.doesNotMatch(review.innerHTML,/undefined/);
    assert.equal(review.hidden,false);
    await p.click("clean-clear");
    assert.equal(review.hidden,true);
    await p.click("clean-all");
    await p.click("clean-trash");
    assert.equal(p.calls.at(-1).name,"confirm");
    assert.match(p.calls.at(-1).title,/208 · 624/);
    assert.match(p.calls.at(-1).detail,/Library\/Caches/);
    assert.ok(!p.calls.some(c=>c.name==="files.cleanTrash"));
    config.confirm=true;
    await p.click("clean-trash");
    assert.deepEqual(p.calls.filter(c=>c.name==="files.cleanTrash").map(c=>c.args),
      [{mode:"clean",token:"fixture",confirmed:true,ticket:"selection"}]);
  }
});

test("search, FreeSpace and duplicates default to limited scope in all languages",async()=>{
  for(const mode of ["search","space","duplicates"])for(let i=0;i<6;i++) {
    const p=await view(mode,{},i);
    assert.match(p.root.innerHTML,/id="cf-private" type="checkbox"/);
    assert.doesNotMatch(p.root.innerHTML,/id="cf-private"[^>]*checked|undefined/);
    assert.equal(p.starts().length,0);
    const action=mode==="search"?"refresh":"scan";
    await p.click(action);
    assert.equal(p.starts().at(-1).includePrivate,false);
    p.get("#cf-private").checked=true;
    await p.click(action);
    assert.equal(p.starts().at(-1).includePrivate,true);
    await p.click(mode==="search"?"choose":"browse");
    assert.equal(p.starts().at(-1).path,"/Users/me/Documents");
    assert.equal(p.starts().at(-1).includePrivate,false);
    assert.equal(p.get(".cf-private").hidden,true);
  }
});

test("a hidden launcher or detached view cannot start another scan",async()=>{
  const panel=await view("search",{quick:true});
  panel.document.hidden=true;
  await panel.click("refresh");
  assert.equal(panel.starts().length,0);
  const page=await view("space");
  page.root.isConnected=false;
  await page.click("scan");
  assert.equal(page.starts().length,0);
  const active=await view("search",{quick:true,detachOnStart:true});
  await active.click("refresh");
  assert.deepEqual(active.calls.at(-1),{name:"files.cancel",args:{mode:"search",quick:true,token:"fixture"}});
});

test("FreeSpace reuses the background home snapshot",async()=>{
  const {calls}=await view("space",{warm:true});
  assert.ok(calls.some(x=>x.name==="files.list" && x.args.token==="fixture"));
  assert.ok(!calls.some(x=>x.name==="files.start"));
});

test("external volume metadata is requested only after explicit selection",async()=>{
  for(const mode of ["space","duplicates"])for(let i=0;i<6;i++) {
    const p=await view(mode,{},i);
    const probes=()=>p.calls.filter(x=>x.name==="files.locations" && x.args.volumes);
    assert.equal(probes().length,0);
    assert.doesNotMatch(p.get("#cf-roots").innerHTML,/Volumes\/Other/);
    await p.click("volumes");
    assert.equal(probes().length,1);
    assert.match(p.get("#cf-roots").innerHTML,/Volumes\/Other/);
    assert.equal(p.get("#cf-roots").value,"/Users/me");
    assert.equal(p.starts().length,0);
  }
});

test("a failed check of running apps keeps cleanup disabled",async()=>{
  const p=await view("clean",{noApps:true},1);
  await p.click("scan");
  assert.match(p.get("#cf-progress").textContent,/Не удалось проверить запущенные программы/);
  assert.ok(p.get("#cf-clean-all").disabled);
  assert.ok(!p.calls.some(c=>c.name==="files.cleanPreview"));
});

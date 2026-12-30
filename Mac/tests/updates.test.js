// The real preferences and notification rendering with an in-memory native bridge.
const {test} = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const source = fs.readFileSync(path.join(__dirname, "../web/updates.js"), "utf8");

function fixture(automatic, language = "en") {
  const calls = [], toasts = [];
  const banner = {hidden:true}, toggle = {}, card = {querySelector:()=>toggle};
  const controls = {"#releaseCard":card, "#releaseNotice":banner};
  const state = {current:"0.23.0", arch:"arm64", automatic, due:automatic, status:"idle"};
  const context = {
    $:key=>controls[key], esc:String, toast:msg=>toasts.push(msg), lang:()=>language,
    L:line=>line.split("|")[["en","ru","de","fr","es","zh"].indexOf(language)],
    async api(name, args) {
      calls.push({name, args:structuredClone(args)});
      switch(name) {
        case "release.status": break;
        case "release.startup":
        case "release.check":
          Object.assign(state,{version:"0.24.0", tag:"v0.24.0", due:false, status:"available",
            last:1800000000, notify:name==="release.startup"});
          break;
        case "release.automatic": state.automatic = args.enabled; break;
        case "release.skip": state.skipped = true; break;
        case "release.later": state.later = true; break;
        case "release.restore": state.later = state.skipped = false; break;
        case "release.open": return true;
        default: throw Error(name);
      }
      return {...state};
    }
  };
  const page = vm.runInNewContext(source + "\nreleaseUpdates", context);
  const click = async(el, release)=>{
    assert.ok(!el.hidden);
    assert.ok(el.innerHTML.includes('data-release="'+release+'"'));
    await el.onclick({target:{closest:()=>({dataset:{release}})}});
  };
  return {page, calls, banner, card, toggle, click, state, toasts};
}

test("first run and preferences are local, manual checks do not opt in", async()=>{
  const {page, calls, banner, card, toggle, click} = fixture(false);
  await page.start();
  await page.mount();
  assert.deepEqual(calls.map(c=>c.name),["release.status"]);
  assert.match(card.innerHTML,/cliknwin 0\.23\.0 · macOS/);
  assert.doesNotMatch(card.innerHTML,/checked/);
  assert.ok(banner.hidden);
  await click(card,"check");
  assert.deepEqual(calls.at(-1),{name:"release.check",args:{confirmed:true}});
  assert.match(card.innerHTML,/0\.24\.0/);
  assert.doesNotMatch(card.innerHTML,/checked|data-release="later"/);
  assert.ok(banner.hidden);
  await click(card,"open");
  assert.deepEqual(calls.at(-1),{name:"release.open",args:{tag:"v0.24.0"}});
  await toggle.onchange({target:{checked:true}});
  assert.deepEqual(calls.at(-1),{name:"release.automatic",args:{enabled:true}});
  assert.equal(calls.length,4);
});

test("automatic banner, snooze, skip and resume work in every supported locale", async()=>{
  for (const language of ["en","ru","de","fr","es","zh"]) {
    const {page, calls, banner, card, click, toasts} = fixture(true, language);
    await page.start();
    assert.deepEqual(calls.map(c=>c.name),["release.status","release.startup"]);
    assert.equal(banner.hidden,false);
    assert.match(banner.innerHTML,/0\.24\.0 · Apple Silicon/);
    assert.doesNotMatch(banner.innerHTML+card.innerHTML,/undefined/);
    if (language==="ru") assert.match(banner.innerHTML,/Напомнить позже/);
    await click(banner,"later");
    assert.equal(banner.hidden,true);
    assert.deepEqual(calls.at(-1),{name:"release.later",args:{tag:"v0.24.0"}});
    await click(card,"restore");
    await click(card,"skip");
    assert.deepEqual(calls.at(-1),{name:"release.skip",args:{tag:"v0.24.0"}});
    assert.equal(toasts.length,2);
    assert.ok(toasts.every(Boolean));
    assert.match(card.innerHTML,/data-release="restore"/);
    assert.match(card.innerHTML,/data-release="open"/);
  }
});

test("no banner within cooldown, on connection failure or after consent is withdrawn", async()=>{
  const f = fixture(true);
  f.state.due = false;
  f.state.status = "error";
  f.state.arch = "x86_64";
  await f.page.start();
  assert.deepEqual(f.calls.map(c=>c.name),["release.status"]);
  assert.ok(f.banner.hidden);
  assert.match(f.card.innerHTML,/Intel/);
  assert.match(f.card.innerHTML,/Couldn’t check GitHub/);
  assert.equal(f.toasts.length,0);
  const active = fixture(true);
  await active.page.start();
  await active.toggle.onchange({target:{checked:false}});
  assert.ok(active.banner.hidden);
  assert.doesNotMatch(active.card.innerHTML,/checked|data-release="later"/);
});

test("a cached release is dated, never a new notice, and opens only on request", async()=>{
  for (const language of ["en","ru","de","fr","es","zh"]) {
    const f = fixture(true,language);
    Object.assign(f.state,{due:false,status:"error",tag:"v0.24.0",version:"0.24.0",
      cached:1800000000,last:1800086400});
    await f.page.start();
    assert.ok(f.banner.hidden);
    assert.deepEqual(f.calls.map(c=>c.name),["release.status"]);
    assert.match(f.card.innerHTML,/cliknwin 0\.24\.0/);
    assert.ok(f.card.innerHTML.includes(new Date(1800000000000).toLocaleString(language)));
    assert.doesNotMatch(f.card.innerHTML,/undefined|data-release="skip"|data-release="later"/);
    if(language==="ru") assert.match(f.card.innerHTML,/Не удалось проверить GitHub/);
    await f.click(f.card,"open");
    assert.deepEqual(f.calls.at(-1),{name:"release.open",args:{tag:"v0.24.0"}});
  }
});

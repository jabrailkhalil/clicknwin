// Run the actual profile page with a tiny DOM and an in-memory bridge.
const {test} = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");
const path = require("node:path");
const source = fs.readFileSync(path.join(__dirname, "../web/profiles.js"), "utf8");

async function basic(catalog) {
  const elements = new Map();
  function get(selector) {
    if (!elements.has(selector)) elements.set(selector, {value:""});
    return elements.get(selector);
  }
  const root = {querySelector:get, querySelectorAll:() => [{},{}]};
  const values = {extensions:false,"finder-path":false,"finder-first":false};
  let saved, render, pending;
  async function api(op, data) {
    if (op === "profile.options") return {values, labels:{}, codes:{}, undo:[], manual:true,
      apps:catalog, storeOnly:["shifrus"]};
    if (op === "store.list") return {installed:{shifrus:true, translate:true, beam:true}};
    if (op === "profile.save") { saved = data; return "ok"; }
    assert.fail(op);
  }
  vm.runInNewContext(source, {
    page:(_, fn) => { render = fn; }, api,
    working:(_, run) => { pending = run(); }, L:s=>s.split("|")[0], esc:String,
    loadingText:()=>"", settingTitle:k=>k, saveText:()=>"", applyText:()=>"", toast:()=>{}, go:()=>{}
  });
  await render(root, {mode:"basic"});
  async function click(act) {
    root.onclick({target:{closest:()=>({dataset:{act}})}});
    await pending;
  }
  await click("installed");
  await click("remember");
  return {ids:Array.from(saved.ids), values:saved.values, skipped:get("#skips"), count:get("#count").textContent};
}

const catalog = {firefox:"Firefox", beam:"Softbeam", shifrus:"Shifrus"};
test("Mac 13.0–13.3 skips unavailable Translate and keeps the remaining choices", async () => {
  const p = await basic(catalog);
  assert.deepEqual(p.ids, ["beam","firefox"]);
  assert.equal(p.values["finder-path"], true);
  assert.equal(p.count, "Selected · 5");
  assert.equal(p.skipped.hidden, false);
  assert.match(p.skipped.innerHTML, /translate/);
});
test("supported Mac keeps Translate but never adds the bundled ZIP to an installation", async () => {
  const p = await basic({...catalog, translate:"Translate"});
  assert.deepEqual(p.ids, ["translate","beam","firefox"]);
  assert.equal(p.count, "Selected · 6");
  assert.equal(p.skipped.hidden, true);
});

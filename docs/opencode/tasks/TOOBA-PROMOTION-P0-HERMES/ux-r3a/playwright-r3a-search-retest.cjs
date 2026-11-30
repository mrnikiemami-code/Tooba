// Architect correction of the R3A search interaction oracle. No server starts or writes.
const assert = require("node:assert/strict");
const {execFileSync}=require("node:child_process");
let pw;try{pw=require("playwright")}catch{pw=require("C:/Users/User/.local/npm-global/node_modules/playwright")}
(async()=>{
 const browser=await pw.chromium.launch({headless:true});
 try{
  const page=await browser.newPage({viewport:{width:1440,height:900}});
  const errors=[];page.on("pageerror",e=>errors.push(e.message));page.on("console",m=>{if(m.type()==="error")errors.push(m.text())});
  await page.goto("http://localhost:3000/admin/promotions/design-preview",{waitUntil:"domcontentloaded"});
  const list=page.getByTestId("promotion-preview-campaigns");
  const grid=list.locator('[role="grid"]');
  const first=grid.locator('[data-testid^="promotion-preview-view-"]').first();
  await first.waitFor();
  const search=list.locator("[data-app-grid-search]");
  const rows=grid.locator('[data-testid^="promotion-preview-view-"]');
  const before=await rows.count();assert.ok(before>0);
  await search.fill("zzzqqq");
  // Canonical search is explicit Enter-commit, not live debounce.
  assert.equal(await rows.count(),before);
  await search.press("Enter");
  await page.waitForFunction(()=>document.querySelectorAll('[data-testid^="promotion-preview-view-"]').length===0);
  const chip=list.locator('[data-app-grid-chip]').filter({hasText:"zzzqqq"});
  await chip.waitFor();assert.equal(await rows.count(),0);
  await chip.click();
  await first.waitFor();assert.equal(await rows.count(),before);
  await search.fill("zzzqqq");await search.press("Escape");assert.equal(await search.inputValue(),"");assert.equal(await rows.count(),before);
  assert.deepEqual(errors,[]);
  console.log(JSON.stringify({candidate:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),case:"UX01-A-search-retest",status:"PASS",before,after:0,restored:await rows.count(),errors,scope:"search only; sorting/filter/paging still require separate proof"},null,2));
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});

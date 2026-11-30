// R3A design-only browser check. Existing port 3000 only; never starts a server.
// Run from the existing workspace. No screenshot, forced click, DB write, or new environment.
const assert = require("node:assert/strict");
const {execFileSync}=require("node:child_process");
const fs=require("node:fs");
let pw; try {pw=require("playwright");} catch {pw=require("C:/Users/User/.local/npm-global/node_modules/playwright");}
const base="http://localhost:3000/admin/promotions/design-preview";
const results=[];
const sha=execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim();
(async()=>{
 const browser=await pw.chromium.launch({headless:true});
 const errors=[];
 try {
  const page=await browser.newPage({viewport:{width:1440,height:900}});
  page.on("pageerror",e=>errors.push(e.message));
  page.on("console",m=>{if(m.type()==="error")errors.push(m.text());});
  const root=page.getByTestId("promotion-design-preview");
  const workspace=page.getByTestId("promotion-preview-workspace");
  const list=page.getByTestId("promotion-preview-campaigns");
  const check=async(id,fn)=>{try{await fn();results.push({id,status:"PASS"});}catch(e){results.push({id,status:"FAIL",message:String(e)});}};
  const open=async()=>{await page.goto(base,{waitUntil:"domcontentloaded"});await root.waitFor();await list.waitFor();await list.locator('[role="grid"]').waitFor();};
  await check("UX01-A-grid",async()=>{await open();assert.equal(await root.getAttribute("dir"),"rtl");assert.equal(await workspace.count(),0);await list.locator('[data-testid^="promotion-preview-view-"]').first().waitFor();});
  await check("UX02-A-view",async()=>{await list.locator('[data-testid^="promotion-preview-view-"]').first().click();await page.getByTestId("promotion-preview-readonly").waitFor();assert.equal(await workspace.locator("input,select,textarea").count(),0);await workspace.getByRole("button",{name:"بازگشت",exact:true}).click();await list.waitFor();});
  await check("UX02-A-new",async()=>{await page.getByTestId("promotion-preview-new").click();await workspace.waitFor();const name=workspace.locator("input").first();assert.equal(await name.inputValue(),"");await name.fill("R3A local preview");await page.getByTestId("promotion-preview-nav-rule-builder").click();await page.getByTestId("promotion-preview-nav-basic").click();assert.equal(await workspace.locator("input").first().inputValue(),"R3A local preview");await page.getByTestId("promotion-preview-save-draft").click();await list.waitFor();await page.getByTestId("promotion-preview-new").click();assert.equal(await workspace.locator("input").first().inputValue(),"");});
  await check("UX06-A-readonly-usage",async()=>{await page.getByTestId("promotion-preview-nav-funding").click();for(const id of ["limit-consumed","limit-used","limit-customer-used"]){const item=page.getByTestId(id);await item.waitFor();assert.equal(await item.locator("input").count(),0);}});
  await check("UX10-A-en-mobile",async()=>{await page.getByTestId("promotion-preview-iface-en").click();assert.equal(await root.getAttribute("dir"),"ltr");await page.setViewportSize({width:390,height:844});const dimensions=await page.evaluate(()=>({width:document.documentElement.scrollWidth,viewport:document.documentElement.clientWidth}));assert.ok(dimensions.width<=dimensions.viewport+1,JSON.stringify(dimensions));});
  results.push({id:"UX11-A-console",status:errors.length?"FAIL":"PASS",errors});
  // These are only a focused smoke subset. Full matrix obligations remain NOT_RUN until separately proven.
  const report={sha,base,results,uncovered:["UX01-A full query/pager/filters","UX03-A search/add/remove/keyboard","UX04-A tri-state limitation","UX10-A full viewport matrix","UX11-A full tsc/model/OpenSpec/served build identity"]};
  console.log(JSON.stringify(report,null,2));
  if(process.env.R3A_EVIDENCE_PATH)fs.writeFileSync(process.env.R3A_EVIDENCE_PATH,JSON.stringify(report,null,2)+"\n");
  if(results.some(r=>r.status==="FAIL"))process.exitCode=1;
 } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});

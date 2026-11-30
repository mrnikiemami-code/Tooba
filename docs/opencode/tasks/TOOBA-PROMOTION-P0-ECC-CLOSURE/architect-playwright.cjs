// Architect executable retest. Historical ECC smoke/logs remain unchanged.
// Strict preview-only assertions; no claim of complete FD matrix or backend proof.
"use strict";
const assert=require("node:assert/strict");
const fs=require("node:fs");
const path=require("node:path");
const {execFileSync}=require("node:child_process");
const ROOT=execFileSync("git",["rev-parse","--show-toplevel"],{encoding:"utf8"}).trim();
const checks=[];
function verify(id,observed,expected){checks.push({id,observed,expected});assert.deepEqual(observed,expected,id);}
if(process.argv.includes("--self-test")){
  verify("positive",true,true);
  assert.throws(()=>verify("wrong observed",false,true));
  assert.throws(()=>verify("missing rows",0,1));
  console.log("PASS: verifier rejects wrong and missing facts");process.exit(0);
}
let pw;
try{pw=require("playwright");}catch{pw=require(path.join(ROOT,"docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright"));}
(async()=>{
 const response=await fetch("http://127.0.0.1:5088/v1/admin/dev-context");assert.ok(response.ok,"DEV identity response");
 const dev=await response.json();assert.ok(typeof dev.actorUserId==="string"&&dev.actorUserId.length>0,"DEV actor");
 const buildId=fs.readFileSync(path.join(ROOT,"src/frontend/.next/BUILD_ID"),"utf8").trim();assert.ok(buildId);
 const candidate=execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim();
 const browser=await pw.chromium.launch({headless:true});
 const context=await browser.newContext({viewport:{width:1440,height:900},locale:"fa-IR"});
 await context.addInitScript(actor=>localStorage.setItem("tooba.adminActorUserId",actor),dev.actorUserId);
 const page=await context.newPage();
 const errors=[];page.on("pageerror",e=>errors.push(e.message));page.on("console",m=>{if(m.type()==="error")errors.push(m.text())});
 let status="FAIL";
 try{
  await page.goto("http://127.0.0.1:3000/fa/admin/promotions/design-preview",{waitUntil:"domcontentloaded"});
  const root=page.getByTestId("promotion-design-preview");await root.waitFor();
  verify("fa-direction",await root.getAttribute("dir"),"rtl");
  await page.getByTestId("promotion-preview-iface-en").click();verify("en-direction",await root.getAttribute("dir"),"ltr");
  await page.getByTestId("promotion-preview-iface-fa").click();
  await page.getByTestId("promotion-preview-new").click();
  const workspace=page.getByTestId("promotion-preview-workspace");await workspace.waitFor();
  verify("owner-tab-labels",await workspace.getByRole("tab").allTextContents(),["اطلاعات پایه","کالاها و مشتریان","شرایط دریافت","مزایای تخفیف","تأمین مالی","محدودیت‌ها","آزمایش تخفیف"]);
  const rules=workspace.locator('input[id^="rule-name-"]');verify("one-new-rule",await rules.count(),1);
  await rules.first().fill("قانون اول");await page.getByTestId("promotion-preview-add-rule").click();verify("two-rules",await rules.count(),2);
  await rules.nth(1).fill("قانون دوم");
  await page.getByTestId("promotion-preview-nav-scope").click();
  const q=page.getByTestId("promotion-preview-scope-qualifying");
  await q.getByTestId("promotion-preview-scope-qualifying-mode-direct").click();
  const select="promotion-preview-scope-qualifying-direct-select";
  await page.getByTestId(select).click();await page.getByTestId(select+"-search").fill("آرمان");
  const opts=page.getByTestId(select+"-option");await opts.first().waitFor();verify("search-one",await opts.count(),1);
  await opts.first().click();
  verify("selected-name",await q.getByRole("button",{name:/کفش ورزشی آرمان.*×/}).count(),1);
  await q.getByRole("button",{name:/کفش ورزشی آرمان.*×/}).click();
  verify("removed-selection",await q.getByRole("button",{name:/کفش ورزشی آرمان.*×/}).count(),0);
  await q.getByTestId("promotion-preview-scope-qualifying-mode-filter").click();
  const filter=q.getByTestId("promotion-preview-scope-qualifying-filter");
  await filter.getByRole("button").first().click();
  verify("new-filter-row-survives",await filter.locator('select[id$="-field"]').count(),1);
  verify("no-protection-in-scope",await page.getByTestId("promotion-preview-scope-protection").count(),0);
  await page.getByTestId("promotion-preview-nav-limits").click();verify("protection-policy-visible",await page.getByTestId("promotion-preview-scope-protection").count(),1);
  await page.getByTestId("promotion-preview-nav-basic").click();verify("rule-names-preserved",await rules.evaluateAll(els=>els.map(e=>e.value)),["قانون اول","قانون دوم"]);
  for(const viewport of [{width:1024,height:800},{width:390,height:844}]){
   await page.setViewportSize(viewport);
   for(const tab of ["basic","scope","rule-builder","rewards","funding","limits","simulator"]){
    await page.getByTestId("promotion-preview-nav-"+tab).click();
    verify("overflow-"+viewport.width+"-"+tab,await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1),true);
   }
  }
  verify("no-console-errors",errors,[]);
  status="PASS";
 }finally{
  const result={candidate,localBuildId:buildId,scope:"strict preview retest only; verify served build binding separately",status,checks,errors};
  const output=path.join(ROOT,"docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/architect-evidence/strict-preview-result.json");fs.mkdirSync(path.dirname(output),{recursive:true});fs.writeFileSync(output,JSON.stringify(result,null,2)+"\n");
  console.log(JSON.stringify(result,null,2));await context.close();await browser.close();
 }
})().catch(e=>{console.error(e);process.exitCode=1;});

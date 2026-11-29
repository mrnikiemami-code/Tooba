// Real Chromium, HTTP and PostgreSQL. No screenshots; tests only own fixtures.
const assert=require("node:assert/strict");
const path=require("node:path");
const F=require("./final-fixtures.cjs");
const playwright=require(process.env.TB296_PLAYWRIGHT || path.resolve(__dirname,"../../../../ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright"));
const BASE="http://127.0.0.1:3000";
(async()=>{
  const actor=await F.start(); let browser;
  try {
    const bare=await F.create("Draft","bare"), protectedOffer=await F.create("Active","protected");
    assert.equal((await F.price(protectedOffer)).status,200);
    browser=await playwright.chromium.launch({headless:true});
    const ctx=await browser.newContext({viewport:{width:1440,height:900},locale:"fa-IR"});
    await ctx.addInitScript(value=>localStorage.setItem("tooba.adminActorUserId",value),actor);
    const page=await ctx.newPage();
    const save=page.getByTestId("admin-offer-save");
    const toast=page.locator(".Toastify__toast--success");
    const writeRequests=[];
    page.on("request", req=>{ if (["PATCH","PUT","DELETE"].includes(req.method())||req.method()==="POST"&&/\/offers\/[^/]+\/(delete|price|inventory|allocation|offered-quantity)/.test(req.url())) writeRequests.push(req.url()); });
    await page.goto(BASE+"/fa/admin/offers/"+bare.offerId+"?view=1");
    await page.getByTestId("offer-workspace").waitFor();
    for(const tab of ["identity","pricing","discounts","inventory","shipping","conditions","history"]){
      await page.getByTestId("offer-tab-button-"+tab).click();
      const panel=page.getByTestId("offer-tab-panel-"+tab); await panel.waitFor();
      assert.equal(await panel.locator("input,select,textarea,[contenteditable=true],[role=combobox]").count(),0,"write controls in "+tab);
      assert.equal(await save.count(),0);
    }
    assert.equal(writeRequests.length,0,"view attempted mutation");
    await page.goto(BASE+"/fa/admin/offers/"+bare.offerId);
    await page.getByTestId("offer-workspace").waitFor(); await save.waitFor();
    for(const suffix of ["save1","save2"]){
      const sku=F.prefix+"-"+suffix;
      await page.getByTestId("offer-seller-sku").fill(sku);
      const response=page.waitForResponse(res=>res.request().method()==="PATCH"&&res.url().includes("/v1/admin/offers/"+bare.offerId));
      await save.click(); assert.equal((await response).status(),200);
      await toast.filter({hasText:"تغییرات ذخیره شد"}).waitFor({timeout:15000});
      assert.equal(await toast.count(),1);
      assert.equal(F.psql(`SELECT seller_sku FROM offer.offers WHERE offer_id=${F.id(bare.offerId)}`),sku);
      await toast.waitFor({state:"hidden",timeout:6000});
    }
    const writesBefore=writeRequests.length;
    if(await save.isEnabled()) await save.click();
    assert.equal(await toast.count(),0,"no-op emitted success");
    assert.equal(writeRequests.length,writesBefore,"no-op wrote data");
    console.log(JSON.stringify({test:"D13-real-save",status:"PASS",writes:writeRequests.length}));
    await page.goto(BASE+"/fa/admin/offers");
    await page.getByTestId("admin-offers").waitFor();
    const search=page.locator("input[data-app-grid-search]"); await search.fill(F.prefix); await search.press("Enter");
    for(const item of [bare,protectedOffer]){
      await page.getByTestId("admin-offer-delete-"+item.offerId).waitFor({timeout:20000});
      await page.locator('[row-id="'+item.offerId+'"] .ag-selection-checkbox').first().click();
    }
    const bulk=page.getByTestId("app-grid-bulk-delete"); assert.equal(await bulk.count(),1);
    const dialog=page.getByTestId("admin-offer-delete-confirm");
    let bulkWrites=0;
    page.on("request", req=>{if(req.method()==="POST"&&req.url().endsWith("/v1/admin/offers/delete-bulk")) bulkWrites++;});
    await bulk.click(); await dialog.waitFor(); await dialog.locator("button").first().click(); await dialog.waitFor({state:"hidden"});
    assert.equal(bulkWrites,0,"cancel must not mutate");
    await bulk.click(); await dialog.waitFor();
    assert.match(await dialog.innerText(),/[2۲]/,"confirmation count");
    const response=page.waitForResponse(res=>res.request().method()==="POST"&&res.url().endsWith("/v1/admin/offers/delete-bulk"));
    await dialog.locator("button").last().click();
    const res=await response; assert.equal(res.status(),200); const body=await res.json();
    assert.equal(body.items.length,2);
    assert.equal(body.items.find(row=>row.offerId===bare.offerId).status,"deleted");
    assert.equal(body.items.find(row=>row.offerId===protectedOffer.offerId).errorCode,"offer.delete.protected");
    const feedback=page.getByTestId("admin-offer-delete-feedback"); await feedback.waitFor();
    assert.match(await feedback.innerText(),/وابستگی/);
    await feedback.locator("button").last().click(); await feedback.waitFor({state:"hidden"});
    await page.getByTestId("admin-offer-delete-"+bare.offerId).waitFor({state:"detached"});
    await page.getByTestId("admin-offer-delete-"+protectedOffer.offerId).waitFor();
    assert.equal(F.state(bare).offer,0); assert.equal(F.state(protectedOffer).offer,1);
    await page.locator('[row-id="'+protectedOffer.offerId+'"][aria-selected="true"]').first().waitFor({timeout:10000});
    assert.equal(bulkWrites,1,"exactly one bulk mutation");
    assert.match(await page.getByTestId("app-grid-selected-count").innerText(),/[1۱]/);
    assert.equal(await bulk.count(),1,"failed row remains actionable");
    console.log(JSON.stringify({test:"D11-real-mixed-bulk",status:"PASS",results:body.items}));
    await page.setViewportSize({width:390,height:844});
    const layout=await page.evaluate(()=>({viewport:innerWidth,documentWidth:document.documentElement.scrollWidth}));
    assert.ok(layout.documentWidth<=layout.viewport+1,JSON.stringify(layout));
    console.log(JSON.stringify({test:"D12-mobile-bounds",status:"PASS",layout}));
  } finally { if(browser) await browser.close(); F.cleanup(); }
})().catch(e=>{console.error(e);process.exitCode=1});

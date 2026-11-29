// Independent D10 seller proof on an existing authorized DEV actor, never grant permissions.
const assert=require("node:assert/strict");
const path=require("node:path");
const F=require("./final-fixtures.cjs");
const playwright=require(process.env.TB296_PLAYWRIGHT || path.resolve(__dirname,"../../../../ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright"));
const BASE="http://127.0.0.1:3000", HOST="http://127.0.0.1:5088";
(async()=>{
  await F.start(); let browser;
  try {
    const contexts=await F.call("/v1/seller/dev-contexts");
    assert.equal(contexts.status,200);
    const actors=(contexts.json.actors??[]).filter(x=>x.sellerPartyId===F.SELLER);
    assert.ok(actors.length,"No existing authorized DEV seller actor");
    const offer=await F.create("Draft","seller-view");
    const linked=[];
    for(const actor of actors){
      const headers={"X-Tooba-Seller-Party-Id":F.SELLER,"X-Tooba-Dev-Actor-User-Id":actor.actorUserId};
      const response=await fetch(HOST+"/v1/seller/offers/"+offer.offerId,{headers});
      if(!response.ok)continue;
      const capabilities=await fetch(HOST+"/v1/seller/access-control/me/capabilities",{headers});
      const body=capabilities.ok?await capabilities.json():null;
      const canEdit=body?.userId===actor.actorUserId&&(body.permissions??[]).some(p=>p.permissionId==="product.edit"&&!p.deniedByCeiling&&[1,"1","GlobalWithinOwner"].includes(p.scopeKind));
      linked.push({...actor,canEdit:!!canEdit});
    }
    const chosen=linked.find(a=>a.canEdit)??linked[0];
    assert.ok(chosen,"No linked seller actor has read permission; do not grant");
    browser=await playwright.chromium.launch({headless:true});
    const context=await browser.newContext({viewport:{width:1440,height:900},locale:"fa-IR"});
    await context.addInitScript(({seller,actor})=>{
      localStorage.setItem("tooba.sellerPartyId",seller);
      localStorage.setItem("tooba.sellerActorUserId",actor);
    },{seller:F.SELLER,actor:chosen.actorUserId});
    const page=await context.newPage(), writes=[];
    page.on("request",req=>{if(["PATCH","PUT","DELETE"].includes(req.method())||req.method()==="POST"&&req.url().includes("/v1/seller/offers/"+offer.offerId+"/")) writes.push(req.url());});
    const before=F.state(offer);
    await page.goto(BASE+"/fa/vendor-panel/products");
    const search=page.locator("input[data-app-grid-search]"); await search.waitFor(); await search.fill(F.prefix); await search.press("Enter");
    await page.getByTestId("seller-offer-view-"+offer.offerId).waitFor({timeout:15000});
    if(chosen.canEdit) await page.getByTestId("seller-offer-edit-"+offer.offerId).waitFor({timeout:15000});
    const reservationResponse=page.waitForResponse(r=>r.request().method()==="GET"&&r.url().includes("/v1/seller/settings/reservation-policy/offers/"+offer.offerId));
    await page.getByTestId("seller-offer-view-"+offer.offerId).click();
    await page.locator('[data-testid="offer-workspace"][data-offer-readonly="true"]').waitFor();
    const reservation=await reservationResponse;
    assert.equal(reservation.status(),200,"reservation policy read required");
    for(const tab of ["identity","pricing","discounts","inventory","shipping","conditions","history"]){
      await page.getByTestId("offer-tab-button-"+tab).click();
      const panel=page.getByTestId("offer-tab-panel-"+tab); await panel.waitFor();
      if(tab==="conditions") await panel.getByTestId("seller-reservation-policy-readonly").waitFor();
      const inputs=panel.locator("input,select,textarea,[contenteditable=true],[role=combobox]");
      const details=await inputs.evaluateAll(nodes=>nodes.map(n=>({tag:n.tagName,testId:n.getAttribute("data-testid"),type:n.getAttribute("type"),disabled:n.hasAttribute("disabled")})));
      assert.deepEqual(details,[],"write controls in "+tab);
      assert.equal(await page.locator('[data-offer-save],[data-testid="offer-save"],[data-testid="offer-save-retry"],[data-testid="offer-confirm-price-remove"]').count(),0,"save actions in "+tab);
      if(tab!=="history") assert.equal(await panel.locator("button").count(),0,"edit actions in "+tab);
      console.log(JSON.stringify({tab,inputs:details,saveControls:0}));
    }
    assert.equal(writes.length,0);
    assert.deepEqual(F.state(offer),before);
    console.log(JSON.stringify({test:"D10-seller-view",status:"PASS",actor:chosen.actorUserId}));
    if(!chosen.canEdit){
      await page.goto(BASE+"/fa/vendor-panel/products/"+offer.offerId);
      await page.locator('[data-testid="offer-workspace"][data-offer-readonly="true"]').waitFor();
      assert.equal(await page.locator("[data-offer-save]").count(),0,"view-only actor must not get editor by direct URL");
      console.log(JSON.stringify({test:"D10-seller-edit",status:"NOT_RUN",reason:"No existing linked seller actor with global product.edit; no grant created"}));
      process.exitCode=1;
      return;
    }
    await page.goto(BASE+"/fa/vendor-panel/products/"+offer.offerId);
    await page.locator('[data-testid="offer-workspace"]:not([data-offer-readonly])').waitFor();
    await page.getByTestId("offer-save").waitFor();
    assert.ok(await page.getByTestId("offer-seller-sku").isEditable());
    const sku=F.prefix+"-seller-saved";
    await page.getByTestId("offer-seller-sku").fill(sku);
    const response=page.waitForResponse(r=>r.request().method()==="PATCH"&&r.url().includes("/v1/seller/offers/"+offer.offerId));
    await page.getByTestId("offer-save").click();
    assert.equal((await response).status(),200);
    assert.equal(F.psql("SELECT seller_sku FROM offer.offers WHERE offer_id="+F.id(offer.offerId)),sku);
    console.log(JSON.stringify({test:"D10-seller-view-edit",status:"PASS",actor:chosen.actorUserId,offerId:offer.offerId}));
  } finally {if(browser) await browser.close();F.cleanup();}
})().catch(e=>{console.error(e);process.exitCode=1});

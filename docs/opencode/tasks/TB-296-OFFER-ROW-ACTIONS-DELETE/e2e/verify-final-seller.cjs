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
    let chosen;
    for(const actor of actors){
      const response=await fetch(HOST+"/v1/seller/offers/"+offer.offerId,{headers:{"X-Tooba-Seller-Party-Id":F.SELLER,"X-Tooba-Dev-Actor-User-Id":actor.actorUserId}});
      if(response.ok){chosen=actor;break;}
    }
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
    const canEdit=await page.getByTestId("seller-offer-edit-"+offer.offerId).count()>0;
    await page.getByTestId("seller-offer-view-"+offer.offerId).click();
    await page.locator('[data-testid="offer-workspace"][data-offer-readonly="true"]').waitFor();
    for(const tab of ["identity","pricing","discounts","inventory","shipping","conditions","history"]){
      await page.getByTestId("offer-tab-button-"+tab).click();
      const panel=page.getByTestId("offer-tab-panel-"+tab); await panel.waitFor();
      assert.equal(await panel.locator("input,select,textarea,[contenteditable=true],[role=combobox]").count(),0,"write controls in "+tab);
      assert.equal(await page.getByTestId("offer-save").count(),0);
    }
    assert.equal(writes.length,0);
    assert.deepEqual(F.state(offer),before);
    if(!canEdit){ console.log(JSON.stringify({test:"D10-seller-view",status:"PASS",edit:"NOT_RUN",reason:"existing linked seller actor has no product.edit grant; no grant created",actor:chosen.actorUserId})); return; }
    await page.goto(BASE+"/fa/vendor-panel/products/"+offer.offerId);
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

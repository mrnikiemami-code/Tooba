// Follow-up to historical A48; do not overwrite existing evidence.
const assert = require("node:assert/strict");
const { chromium } = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const additional = ["de-DE","ar-SA","tr-TR","fr-FR","it-IT","es-ES","ja-JP","pt-PT","nl-NL","pl-PL"];
(async()=>{
  const browser=await chromium.launch();
  try {
    const page=await browser.newPage({viewport:{width:1440,height:1000}});
    const ids=[];
    await page.route("**/v1/languages*",async route=>{
      const response=await route.fetch();
      const rows=await response.json();
      assert.ok(Array.isArray(rows));
      for(const culture of additional){
        if(rows.filter(row=>row.isActive).length>=10)break;
        const prefix=culture.slice(0,2);
        if(rows.some(row=>row.urlPrefix===prefix))continue;
        const languageId="01a00000-0000-7000-8000-"+String(ids.length+1).padStart(12,"0");
        ids.push(languageId);
        rows.push({languageId,code:culture,urlPrefix:prefix,culture,direction:prefix==="ar"?"rtl":"ltr",calendarDisplay:"gregorian",isActive:true,isDefault:false,nativeName:culture});
      }
      await route.fulfill({response,json:rows});
    });
    await page.goto("http://127.0.0.1:3000/fa/admin/promotions/design-preview",{waitUntil:"networkidle"});
    await page.getByTestId("promotion-preview-new").click();
    const selector=page.getByTestId("promotion-preview-content-language");
    await selector.waitFor();
    const input=page.locator('input[data-testid^="promotion-preview-name-"]');
    const options=await selector.locator("option").evaluateAll(nodes=>nodes.map(n=>n.value));
    assert.ok(options.length>=10);
    assert.equal(await input.count(),1);
    for(const [index,id] of options.entries()){
      await selector.selectOption(id);
      assert.equal(await input.count(),1);
      assert.equal(await input.inputValue(),"");
      await input.fill("translation-"+index);
    }
    for(const [index,id] of options.entries()){
      await selector.selectOption(id);
      assert.equal(await input.inputValue(),"translation-"+index);
    }
    assert.equal(await page.evaluate(()=>document.documentElement.dir),"rtl");
    console.log(JSON.stringify({status:"PASS",languages:options.length,visibleNameInputs:await input.count(),uiDirection:"rtl"}));
  } finally { await browser.close(); }
})().catch(error=>{console.error(error);process.exitCode=1;});

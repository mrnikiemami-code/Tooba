// TB-296 row-actions delete — D10-D12 real Chromium (admin grid/view/edit/bulk), no screenshots.
const playwright = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const { execFileSync } = require("node:child_process");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const BASE = "http://127.0.0.1:3000";
const HOST = "http://127.0.0.1:5088";
const ADMIN = "01a036c2-970e-7000-8eb7-94bf5cc2d8db";
const SELLER = "01a030d1-40db-7000-b90c-a0705133f0eb";
const VARIANT = "004dd892-61cc-486b-ba2f-1f245039835a";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId:id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
function psql(q){ return execFileSync("docker",["exec","postgres-db","psql","-U","admin","-d","tooba_alpha","-tA","-v","ON_ERROR_STOP=1","-c",q],{encoding:"utf8",timeout:30000}).trim(); }
const quote = s => "'" + String(s).replaceAll("'","''") + "'";
async function api(route, method="GET", body) {
  const r = await fetch(HOST+route,{method,headers:{"X-Tooba-Dev-Actor-User-Id":ADMIN,"Accept-Language":"fa",...(body?{"Content-Type":"application/json"}:{})},body:body?JSON.stringify(body):undefined});
  const raw = await r.text(); let json=null; try { json=raw?JSON.parse(raw):null; } catch {}
  return { status:r.status, json, text:raw };
}
(async()=>{
  const sku = "TB296-UI-DEL-" + crypto.randomUUID().slice(0,8);
  const created = await api("/v1/admin/offers","POST",{sellerPartyId:SELLER,catalogVariantId:VARIANT,channel:"Marketplace",sellerSku:sku,status:"Draft",requestId:"TB296-UI-"+crypto.randomUUID()});
  if (created.status !== 201) throw new Error("create "+created.status+" "+created.text);
  const offerId = created.json.offerId;
  const browser = await playwright.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  const page = await ctx.newPage();
  try {
    await page.goto(`${BASE}/fa/admin/offers`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="admin-offers"]', { timeout: 60000 });
    await page.waitForSelector('[data-testid^="admin-offer-view-"]', { timeout: 60000 });
    await page.waitForTimeout(1500);

    const viewId = (await page.locator('[data-testid^="admin-offer-view-"]').first().getAttribute("data-testid")).replace("admin-offer-view-","");
    const actionCounts = {
      view: await page.locator('[data-testid^="admin-offer-view-"]').count(),
      edit: await page.locator('[data-testid^="admin-offer-edit-"]').count(),
      delete: await page.locator('[data-testid^="admin-offer-delete-"]').count(),
    };
    // D10 read-only view
    await page.locator(`[data-testid="admin-offer-view-${viewId}"]`).click();
    await page.waitForURL(/view=1/, { timeout: 30000 });
    await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 });
    await page.waitForTimeout(1500);
    const view = await page.evaluate(() => ({
      save: document.querySelectorAll('[data-testid="admin-offer-save"]').length,
      submit: document.querySelectorAll('[data-testid="admin-offer-submit"]').length,
      tabs: document.querySelectorAll('[data-testid^="offer-tab-button-"]').length,
      viewFields: document.querySelectorAll('[data-testid="offer-view-fields"]').length,
    }));
    // D10 edit
    await page.goto(`${BASE}/fa/admin/offers/${viewId}`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 });
    await page.waitForTimeout(1200);
    const editSave = await page.locator('[data-testid="admin-offer-save"]').count();
    rec("D10", actionCounts.view > 0 && actionCounts.edit > 0 && actionCounts.delete > 0 && view.save===0 && view.submit===0 && view.tabs>=7 && view.viewFields>0 && editSave>0 ? "PASS":"FAIL",
      { viewId, actionCounts, view, editSave });

    // D12 row height / variant / RTL-LTR / mobile
    await page.goto(`${BASE}/fa/admin/offers`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="admin-offers"]', { timeout: 60000 });
    await page.waitForTimeout(1500);
    const grid = await page.evaluate(() => ({
      dir: document.querySelector('[data-testid="admin-offers"]')?.getAttribute("dir") ?? null,
      rowHeight: document.querySelector('.ag-row')?.getBoundingClientRect().height ?? null,
      headers: Array.from(document.querySelectorAll('.ag-header-cell-text')).map(x => x.textContent?.trim()).filter(Boolean),
    }));
    await page.goto(`${BASE}/en/admin/offers`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="admin-offers"]', { timeout: 60000 });
    const enDir = await page.evaluate(() => document.querySelector('[data-testid="admin-offers"]')?.getAttribute("dir") ?? null);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.reload({ waitUntil: "domcontentloaded" });
    await page.waitForSelector('[data-testid="admin-offers"]', { timeout: 60000 });
    const mobile = await page.evaluate(() => {
      const gridRoot = document.querySelector('.ag-root-wrapper');
      return { scrollWidth: gridRoot?.scrollWidth ?? null, clientWidth: gridRoot?.clientWidth ?? null };
    });
    rec("D12", grid.dir==="rtl" && enDir==="ltr" && Math.round(grid.rowHeight)===64 && (grid.headers.includes("تنوع") || grid.headers.includes("واریانت")) && mobile.scrollWidth!==null && mobile.scrollWidth>=mobile.clientWidth ? "PASS":"FAIL",
      { grid, enDir, mobile });

    // D11 toolbar-only bulk button + MessageBox (cancel; no delete)
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`${BASE}/fa/admin/offers`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="admin-offers"]', { timeout: 60000 });
    await page.waitForTimeout(1500);
    const rowCheck = page.locator('.ag-row .ag-selection-checkbox').first();
    if (await rowCheck.count()) await rowCheck.click();
    else await page.locator('.ag-header-select-all').first().click();
    await page.waitForTimeout(600);
    const bulkCount = await page.locator('[data-testid="app-grid-bulk-delete"]').count();
    let confirmOpen = false;
    if (bulkCount > 0) { await page.locator('[data-testid="app-grid-bulk-delete"]').click(); await page.waitForTimeout(600); confirmOpen = await page.locator('[data-testid="admin-offer-delete-confirm"]').count() > 0; if (confirmOpen) await page.locator('[data-testid="admin-offer-delete-confirm"] button').last().click(); }
    rec("D11", bulkCount===1 && confirmOpen ? "PARTIAL":"FAIL", { bulkCount, confirmOpen, note:"bulk execution behavior verified via D09 HTTP; UI confirm exercised and cancelled" });
  } catch (e) {
    rec("D10-D12", "FAIL", { error:String(e), url: page.url(), body:(await page.locator("body").innerText().catch(()=>"")).slice(0,600) });
  } finally {
    // D10 UI single delete on the dedicated fixture (after view/edit checks)
    try {
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.goto(`${BASE}/fa/admin/offers`, { waitUntil: "domcontentloaded", timeout: 60000 });
      await page.waitForSelector('[data-testid="admin-offers"]', { timeout: 60000 });
      await page.waitForTimeout(1200);
      const search = page.locator('input[type="search"], [data-testid="app-grid-search"]').first();
      if (await search.count()) { await search.fill(sku); await search.press("Enter"); await page.waitForTimeout(1500); }
      const delBtn = page.locator(`[data-testid="admin-offer-delete-${offerId}"]`);
      await delBtn.waitFor({ timeout: 30000 });
      await delBtn.click();
      await page.waitForSelector('[data-testid="admin-offer-delete-confirm"]', { timeout: 15000 });
      await page.locator('[data-testid="admin-offer-delete-confirm"] button').last().click();
      await page.waitForTimeout(2500);
      const feedback = await page.locator('[data-testid="admin-offer-delete-feedback"]').innerText().catch(()=>"");
      const exists = psql(`select count(*) from offer.offers where offer_id=${quote(offerId)}`);
      rec("D10-ui-single-delete", exists==="0" ? "PASS":"FAIL", { offerId, feedback, exists, url: page.url() });
    } catch (e) {
      rec("D10-ui-single-delete", "FAIL", { offerId, error:String(e), url: page.url() });
    }
    // cleanup if still present
    psql(`BEGIN; delete from inventory.offer_inventory_changes where offer_id=${quote(offerId)}; delete from inventory.offer_allocations where offer_id=${quote(offerId)}; delete from inventory.stock_positions where offer_id=${quote(offerId)}; delete from pricing.offer_price_changes where offer_id=${quote(offerId)}; delete from pricing.prices where offer_id=${quote(offerId)}; delete from offer.offer_shipping_methods where offer_id=${quote(offerId)}; delete from offer.offer_history where offer_id=${quote(offerId)}; delete from offer.outbox_messages where payload::text like ${quote("%"+offerId+"%")}; delete from offer.offers where offer_id=${quote(offerId)}; delete from offer.reference_fences where offer_id=${quote(offerId)}; COMMIT;`);
    rec("UI-cleanup", psql(`select count(*) from offer.offers where seller_sku=${quote(sku)}`)==="0" ? "PASS":"FAIL", {sku});
    fs.writeFileSync(path.join(__dirname,"ui-deletion-ledger.json"),JSON.stringify({ledger},null,2));
    await ctx.close(); await browser.close();
  }
})().catch(e=>{console.error("FATAL",e);process.exitCode=1;});

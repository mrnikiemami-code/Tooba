// TB-296 R2 — real authenticated Chromium C01 Draft/Active and C02 activation/failure. No screenshots.
const playwright = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const { execFileSync } = require("node:child_process");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const BASE = "http://127.0.0.1:3000";
const HOST = "http://127.0.0.1:5088";
const SELLER = "01a030d1-40db-7000-b90c-a0705133f0eb";
const SELLER_NAME = "دیجی‌استایل نمونه";
const VARIANT = "01a05387-fe75-7000-886e-00fa7e00bbfb";
const PRODUCT_TITLE = "اپل گوشی هوشمند مدل 2";
const VARIANT_CODE = "DEMO-demo-prod-mobile-tablet-phones-smartphones-2-4";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
function psql(q) { return execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-tA", "-v", "ON_ERROR_STOP=1", "-c", q], { encoding: "utf8", timeout: 30000 }).trim(); }
const quote = (s) => "'" + String(s).replaceAll("'", "''") + "'";
let actor = null;
async function call(route, method = "GET", body) {
  const r = await fetch(HOST + route, { method, headers: { "X-Tooba-Dev-Actor-User-Id": actor, "Accept-Language": "fa", ...(body ? { "Content-Type": "application/json" } : {}) }, body: body ? JSON.stringify(body) : undefined });
  const raw = await r.text(); let json = null; try { json = raw ? JSON.parse(raw) : null; } catch {}
  return { status: r.status, json, text: raw };
}
async function choose(page, toggle, dialog, optionTestId, searchText, matchText) {
  await page.click(toggle);
  await page.waitForSelector(`[data-testid="${dialog}"]`, { timeout: 20000 });
  if (searchText) {
    await page.fill(`[data-testid="${dialog}-search"]`, searchText);
    await page.press(`[data-testid="${dialog}-search"]`, "Enter");
    await page.waitForTimeout(1000);
  }
  const options = page.locator(`[data-testid="${optionTestId}"]`);
  const count = await options.count();
  if (count === 0) throw new Error(`no options in ${dialog} for ${searchText}`);
  const target = matchText ? options.filter({ hasText: matchText }).first() : options.first();
  if (await target.count() === 0) throw new Error(`no matching option ${matchText} in ${dialog}`);
  await target.click();
  await page.waitForTimeout(600);
}
async function openNew(page) {
  await page.goto(`${BASE}/fa/admin/offers/new`, { waitUntil: "domcontentloaded", timeout: 60000 });
  await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 });
  await page.waitForTimeout(1200);
}
async function fillIdentity(page, sku) {
  await choose(page, '[data-testid="offer-seller-picker-toggle"]', "offer-seller-dialog", "offer-seller-dialog-option", SELLER_NAME, SELLER_NAME);
  await choose(page, '[data-testid="offer-product-picker-toggle"]', "offer-product-dialog", "offer-product-dialog-option", PRODUCT_TITLE, PRODUCT_TITLE);
  await choose(page, '[data-testid="offer-variant-picker-toggle"]', "offer-variant-dialog", "offer-variant-option", null, VARIANT_CODE);
  await page.fill('[data-testid="offer-seller-sku"]', sku);
}
async function fillPrice(page, amount) {
  await page.click('[data-testid="offer-tab-button-pricing"]');
  await page.waitForSelector('[data-testid="offer-price-input"]', { timeout: 15000 });
  const select = page.locator('[data-testid="offer-price-currency-select"]');
  const options = await select.locator("option").evaluateAll(nodes => nodes.map(n => n.value).filter(Boolean));
  const currency = options.includes("IRR") ? "IRR" : options.find(x => x && x !== "") || "IRR";
  await select.selectOption(currency);
  await page.fill('[data-testid="offer-price-input"]', amount);
  await page.waitForTimeout(400);
}
async function fillInventory(page, qty) {
  await page.click('[data-testid="offer-tab-button-inventory"]');
  await page.waitForSelector('[data-testid="offer-tab-inventory"]', { timeout: 15000 });
  const toggle = page.locator('[data-testid="offer-inventory-location-select"]');
  await toggle.click();
  await page.waitForTimeout(400);
  const option = page.locator('[role="option"], [data-testid*="option"]').first();
  await option.click();
  await page.click('[data-testid="offer-inventory-add-position"]');
  await page.waitForTimeout(800);
  const input = page.locator('[data-testid="offer-inventory-input"]').first();
  await input.fill(qty);
  await page.waitForTimeout(400);
}
async function setStatus(page, status) {
  await page.click('[data-testid="offer-tab-button-conditions"]');
  await page.waitForSelector('[data-testid="offer-lifecycle"]', { timeout: 15000 });
  await page.selectOption('[data-testid="offer-lifecycle"]', status);
}
function row(sku) { return JSON.parse(psql(`select json_build_object('offer',o.offer_id,'status',o.status,'seller',o.seller_party_id,'variant',o.catalog_variant_id,'history',(select count(*) from offer.offer_history h where h.offer_id=o.offer_id),'created',(select h.change_kind from offer.offer_history h where h.offer_id=o.offer_id order by h.occurred_at limit 1)) from offer.offers o where o.seller_sku=${quote(sku)}`)); }
function cleanup(sku) {
  const id = psql(`select offer_id from offer.offers where seller_sku=${quote(sku)} limit 1`); if (!id) return "0|0|0";
  psql(`BEGIN; delete from inventory.reservations where stock_item_id in (select stock_item_id from inventory.stock_positions where offer_id=${quote(id)}); delete from inventory.offer_inventory_changes where offer_id=${quote(id)}; delete from inventory.offer_allocations where offer_id=${quote(id)}; delete from inventory.stock_positions where offer_id=${quote(id)}; delete from pricing.offer_price_changes where offer_id=${quote(id)}; delete from pricing.prices where offer_id=${quote(id)}; delete from offer.offer_shipping_methods where offer_id=${quote(id)}; delete from offer.offer_history where offer_id=${quote(id)}; delete from offer.outbox_messages where payload::text like ${quote("%" + id + "%")}; delete from offer.offers where offer_id=${quote(id)}; COMMIT;`);
  return psql(`select (select count(*) from offer.offers where offer_id=${quote(id)})||'|'||(select count(*) from offer.offer_history where offer_id=${quote(id)})||'|'||(select count(*) from pricing.prices where offer_id=${quote(id)})`);
}
(async () => {
  actor = (await fetch(HOST + "/v1/admin/dev-context").then(r => r.json())).actorUserId;
  const browser = await playwright.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  const page = await ctx.newPage();
  const draftSku = "TB296-R2-DRAFT-" + crypto.randomUUID().slice(0, 8);
  const activeSku = "TB296-R2-ACTIVE-" + crypto.randomUUID().slice(0, 8);
  const rejectSku = "TB296-R2-REJECT-" + crypto.randomUUID().slice(0, 8);
  try {
    // C01 Draft
    await openNew(page);
    await fillIdentity(page, draftSku);
    await page.click('[data-testid="admin-offer-submit"]');
    await page.waitForTimeout(4500);
    const draft = row(draftSku);
    rec("C01-draft", draft.offer && draft.status === "Draft" && draft.seller === SELLER && draft.variant === VARIANT && draft.history >= 1 && draft.created === "Created" ? "PASS" : "FAIL",
      { sku: draftSku, url: page.url(), draft });

    // C01 Active with price + inventory staged before activation
    await openNew(page);
    await fillIdentity(page, activeSku);
    await fillPrice(page, "100000");
    await fillInventory(page, "5");
    await setStatus(page, "Active");
    await page.click('[data-testid="admin-offer-submit"]');
    await page.waitForTimeout(5000);
    const active = row(activeSku);
    const facts = JSON.parse(psql(`select json_build_object('price',(select amount from pricing.prices where offer_id=p.offer_id and status='Active' limit 1),'onHand',(select coalesce(sum(on_hand),0) from inventory.stock_positions where offer_id=p.offer_id),'activation',(select count(*) from offer.offer_history h where h.offer_id=p.offer_id and h.change_kind='StatusChanged' and h.new_value like '%Active%')) from offer.offers p where p.seller_sku=${quote(activeSku)}`));
    rec("C01-active", active.offer && active.status === "Active" && Number(facts.price) === 100000 && Number(facts.onHand) === 5 && facts.activation >= 1 ? "PASS" : "FAIL",
      { sku: activeSku, url: page.url(), active, facts });

    // C02 edit activation on a Draft created via supported admin command (fixture)
    const created = await call("/v1/admin/offers", "POST", { sellerPartyId: SELLER, catalogVariantId: VARIANT, channel: "Marketplace", sellerSku: rejectSku, status: "Draft", requestId: "TB296-R2-" + crypto.randomUUID() });
    const rejectId = created.json?.offerId;
    await page.goto(`${BASE}/fa/admin/offers/${rejectId}?tab=pricing`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 });
    await page.waitForTimeout(1200);
    await setStatus(page, "Active");
    await page.click('[data-testid="admin-offer-save"]');
    await page.waitForTimeout(3000);
    const afterReject = row(rejectSku);
    const rejectActivation = psql(`select count(*) from offer.offer_history h join offer.offers o on o.offer_id=h.offer_id where o.seller_sku=${quote(rejectSku)} and h.change_kind='StatusChanged' and h.new_value like '%Active%'`);
    rec("C02-reject-no-activation", afterReject.status === "Draft" && rejectActivation === "0" ? "PASS" : "FAIL",
      { offerId: rejectId, statusAfter: afterReject.status, activationRows: rejectActivation, url: page.url(), body: (await page.locator("body").innerText().catch(() => "")).slice(0, 500) });
  } catch (e) {
    rec("C01-C02", "FAIL", { error: String(e), url: page.url(), body: (await page.locator("body").innerText().catch(() => "")).slice(0, 800) });
  } finally {
    const res = [cleanup(draftSku), cleanup(activeSku), cleanup(rejectSku)];
    rec("C01-C02-cleanup", res.every(r => r === "0|0|0") ? "PASS" : "FAIL", { res });
    fs.writeFileSync(path.join(__dirname, "c01-c02-ledger.json"), JSON.stringify({ ledger }, null, 2));
    await ctx.close();
    await browser.close();
  }
})().catch(e => { console.error("FATAL", e); process.exitCode = 1; });

// TB-296 R2 — real Chromium C01 Draft/Active + C02 edit activation/failure. No screenshots.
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
  if (searchText) { await page.fill(`[data-testid="${dialog}-search"]`, searchText); await page.press(`[data-testid="${dialog}-search"]`, "Enter"); await page.waitForTimeout(1200); }
  const options = page.locator(`[data-testid="${optionTestId}"]`);
  if (await options.count() === 0) throw new Error(`no options in ${dialog}`);
  const target = matchText ? options.filter({ hasText: matchText }).first() : options.first();
  if (await target.count() === 0) throw new Error(`no matching ${matchText} in ${dialog}`);
  await target.click();
  await page.waitForTimeout(700);
}
async function openNew(page) {
  await page.goto(`${BASE}/fa/admin/offers/new`, { waitUntil: "domcontentloaded", timeout: 60000 });
  await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 });
  await page.waitForTimeout(1200);
}
async function openEdit(page, id, tab = "pricing") {
  await page.goto(`${BASE}/fa/admin/offers/${id}?tab=${tab}`, { waitUntil: "domcontentloaded", timeout: 60000 });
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
  const values = await select.locator("option").evaluateAll(nodes => nodes.map(n => n.value).filter(Boolean));
  await select.selectOption(values.includes("IRR") ? "IRR" : (values[0] || "IRR"));
  await page.fill('[data-testid="offer-price-input"]', amount);
  await page.waitForTimeout(400);
}
async function fillInventory(page, qty) {
  await page.click('[data-testid="offer-tab-button-inventory"]');
  await page.waitForSelector('[data-testid="offer-tab-inventory"]', { timeout: 15000 });
  const toggle = page.locator('[data-testid="offer-inventory-location-select"]');
  if (await toggle.count() === 0) return;
  await toggle.click();
  await page.waitForTimeout(400);
  const option = page.locator('[role="option"], [data-testid*="-option"]').first();
  if (await option.count() > 0) await option.click();
  await page.click('[data-testid="offer-inventory-add-position"]');
  await page.waitForTimeout(800);
  const input = page.locator('[data-testid="offer-inventory-input"]').first();
  if (await input.count() > 0) await input.fill(qty);
  await page.waitForTimeout(400);
}
async function setStatus(page, status) {
  await page.click('[data-testid="offer-tab-button-conditions"]');
  await page.waitForSelector('[data-testid="offer-lifecycle"]', { timeout: 15000 });
  await page.selectOption('[data-testid="offer-lifecycle"]', status);
}
function rowById(id) { return JSON.parse(psql(`select json_build_object('offer',o.offer_id,'sku',o.seller_sku,'status',o.status,'seller',o.seller_party_id,'variant',o.catalog_variant_id,'history',(select count(*) from offer.offer_history h where h.offer_id=o.offer_id),'created',(select h.change_kind from offer.offer_history h where h.offer_id=o.offer_id order by h.occurred_at limit 1)) from offer.offers o where o.offer_id=${quote(id)}`)); }
function factsById(id) { return JSON.parse(psql(`select json_build_object('price',(select amount from pricing.prices where offer_id=p.offer_id and status='Active' limit 1),'onHand',(select coalesce(sum(on_hand),0) from inventory.stock_positions where offer_id=p.offer_id),'activation',(select count(*) from offer.offer_history h where h.offer_id=p.offer_id and h.new_value like '%status=Active%'),'hist',(select coalesce(json_agg(json_build_object('kind',h.change_kind,'old',h.old_value,'new',h.new_value) order by h.occurred_at),'[]'::json) from offer.offer_history h where h.offer_id=p.offer_id)) from offer.offers p where p.offer_id=${quote(id)}`)); }
function cleanupId(id) {
  psql(`BEGIN; delete from inventory.reservations where stock_item_id in (select stock_item_id from inventory.stock_positions where offer_id=${quote(id)}); delete from inventory.offer_inventory_changes where offer_id=${quote(id)}; delete from inventory.offer_allocations where offer_id=${quote(id)}; delete from inventory.stock_positions where offer_id=${quote(id)}; delete from pricing.offer_price_changes where offer_id=${quote(id)}; delete from pricing.prices where offer_id=${quote(id)}; delete from offer.offer_shipping_methods where offer_id=${quote(id)}; delete from offer.offer_history where offer_id=${quote(id)}; delete from offer.outbox_messages where payload::text like ${quote("%" + id + "%")}; delete from offer.offers where offer_id=${quote(id)}; COMMIT;`);
  return psql(`select (select count(*) from offer.offers where offer_id=${quote(id)})||'|'||(select count(*) from offer.offer_history where offer_id=${quote(id)})||'|'||(select count(*) from pricing.prices where offer_id=${quote(id)})||'|'||(select count(*) from inventory.stock_positions where offer_id=${quote(id)})`);
}
function idBySku(sku) { return psql(`select offer_id from offer.offers where seller_sku=${quote(sku)} limit 1`); }
async function createDraft(sku) {
  const r = await call("/v1/admin/offers", "POST", { sellerPartyId: SELLER, catalogVariantId: VARIANT, channel: "Marketplace", sellerSku: sku, status: "Draft", requestId: "TB296-R2-" + crypto.randomUUID() });
  if (r.status !== 201) throw new Error("draft fixture " + r.status + " " + r.text);
  return r.json.offerId;
}
(async () => {
  actor = (await fetch(HOST + "/v1/admin/dev-context").then(r => r.json())).actorUserId;
  const browser = await playwright.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  const page = await ctx.newPage();
  const ids = [];
  const skus = { draft: "TB296-R2-DRAFT-" + crypto.randomUUID().slice(0, 8), active: "TB296-R2-ACTIVE-" + crypto.randomUUID().slice(0, 8), edit: "TB296-R2-EDIT-" + crypto.randomUUID().slice(0, 8), reject: "TB296-R2-REJECT-" + crypto.randomUUID().slice(0, 8) };
  try {
    // C01 Draft
    await openNew(page);
    await fillIdentity(page, skus.draft);
    await page.click('[data-testid="admin-offer-submit"]');
    await page.waitForTimeout(4500);
    const draftId = idBySku(skus.draft); ids.push(draftId);
    const draft = rowById(draftId);
    rec("C01-draft", draft.offer && draft.status === "Draft" && draft.seller === SELLER && draft.variant === VARIANT && draft.history >= 1 && draft.created === "Created" ? "PASS" : "FAIL", { sku: skus.draft, url: page.url(), draft });
    cleanupId(draftId);

    // C01 Active with price + inventory
    await openNew(page);
    await fillIdentity(page, skus.active);
    await fillPrice(page, "100000");
    await fillInventory(page, "5");
    await setStatus(page, "Active");
    await page.click('[data-testid="admin-offer-submit"]');
    await page.waitForTimeout(5000);
    const activeId = idBySku(skus.active); ids.push(activeId);
    const active = rowById(activeId); const af = factsById(activeId);
    rec("C01-active", active.offer && active.status === "Active" && Number(af.price) === 100000 && Number(af.onHand) === 5 && af.activation >= 1 ? "PASS" : "FAIL", { sku: skus.active, url: page.url(), active, facts: af, body: (await page.locator("body").innerText().catch(() => "")).slice(0, 400) });
    cleanupId(activeId);

    // C02 edit activation after intended writes
    const editId = await createDraft(skus.edit); ids.push(editId);
    await openEdit(page, editId);
    await fillPrice(page, "120000");
    await fillInventory(page, "3");
    await setStatus(page, "Active");
    await page.click('[data-testid="admin-offer-save"]');
    await page.waitForTimeout(4500);
    const edit = rowById(editId); const ef = factsById(editId);
    rec("C02-edit-activation", edit.status === "Active" && Number(ef.price) === 120000 && Number(ef.onHand) === 3 && ef.activation >= 1 ? "PASS" : "FAIL", { offerId: editId, edit, facts: ef, url: page.url() });
    cleanupId(editId);

    // C02 failure before activation: external revision advance after staging
    const rejId = await createDraft(skus.reject); ids.push(rejId);
    await openEdit(page, rejId);
    await fillPrice(page, "130000");
    await setStatus(page, "Active");
    const cur = (await call(`/v1/admin/offers/${rejId}`)).json;
    const bump = await call(`/v1/admin/offers/${rejId}`, "PATCH", { sellerSku: skus.reject + "-X", expectedVersion: cur.offerRevision });
    await page.click('[data-testid="admin-offer-save"]');
    await page.waitForTimeout(3000);
    const rej = rowById(rejId); const rf = factsById(rejId);
    rec("C02-reject-no-activation", bump.status === 200 && rej.status !== "Active" && rf.activation === 0 ? "PASS" : "FAIL", { offerId: rejId, externalPatch: bump.status, statusAfter: rej.status, activationRows: rf.activation, url: page.url(), body: (await page.locator("body").innerText().catch(() => "")).slice(0, 500) });
    cleanupId(rejId);
  } catch (e) {
    rec("C01-C02", "FAIL", { error: String(e), url: page.url(), body: (await page.locator("body").innerText().catch(() => "")).slice(0, 800) });
  } finally {
    const residuals = ids.filter(Boolean).map(cleanupId);
    rec("C01-C02-cleanup", residuals.every(r => r === "0|0|0|0") ? "PASS" : "FAIL", { residuals });
    fs.writeFileSync(path.join(__dirname, "c01-c02-ledger.json"), JSON.stringify({ ledger }, null, 2));
    await ctx.close(); await browser.close();
  }
})().catch(e => { console.error("FATAL", e); process.exitCode = 1; });

// TB-296 R2 — C07 dirty create language switch/reload preservation. No screenshots; no offer write.
const playwright = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const BASE = "http://127.0.0.1:3000";
const SELLER_NAME = "دیجی‌استایل نمونه";
const PRODUCT_TITLE = "اپل گوشی هوشمند مدل 2";
const VARIANT_CODE = "DEMO-demo-prod-mobile-tablet-phones-smartphones-2-4";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
async function choose(page, toggle, dialog, optionTestId, searchText, matchText) {
  await page.click(toggle); await page.waitForSelector(`[data-testid="${dialog}"]`, { timeout: 20000 });
  if (searchText) { await page.fill(`[data-testid="${dialog}-search"]`, searchText); await page.press(`[data-testid="${dialog}-search"]`, "Enter"); await page.waitForTimeout(1200); }
  const options = page.locator(`[data-testid="${optionTestId}"]`);
  const target = matchText ? options.filter({ hasText: matchText }).first() : options.first();
  await target.click(); await page.waitForTimeout(700);
}
(async () => {
  const browser = await playwright.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  const page = await ctx.newPage();
  const sku = "TB296-R2-LOCALE-" + crypto.randomUUID().slice(0, 8);
  try {
    await page.goto(`${BASE}/fa/admin/offers/new`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 }); await page.waitForTimeout(1200);
    await choose(page, '[data-testid="offer-seller-picker-toggle"]', "offer-seller-dialog", "offer-seller-dialog-option", SELLER_NAME, SELLER_NAME);
    await choose(page, '[data-testid="offer-product-picker-toggle"]', "offer-product-dialog", "offer-product-dialog-option", PRODUCT_TITLE, PRODUCT_TITLE);
    await choose(page, '[data-testid="offer-variant-picker-toggle"]', "offer-variant-dialog", "offer-variant-option", null, VARIANT_CODE);
    await page.fill('[data-testid="offer-seller-sku"]', sku);
    const before = await page.evaluate(() => ({
      sku: document.querySelector('[data-testid="offer-seller-sku"]').value,
      variant: document.querySelector('[data-testid="offer-variant-picker-toggle"]')?.textContent?.trim() ?? "",
      dirty: Boolean(document.querySelector('[data-testid="offer-workspace-dirty"]')),
    }));
    await page.goto(`${BASE}/en/admin/offers/new`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 }); await page.waitForTimeout(1500);
    const after = await page.evaluate(() => ({
      sku: document.querySelector('[data-testid="offer-seller-sku"]')?.value ?? "",
      variant: document.querySelector('[data-testid="offer-variant-picker-toggle"]')?.textContent?.trim() ?? "",
      dir: document.querySelector('[data-testid="offer-workspace"]')?.getAttribute("dir") ?? null,
      lang: document.querySelector('[data-testid="offer-workspace"]')?.getAttribute("lang") ?? null,
      dirty: Boolean(document.querySelector('[data-testid="offer-workspace-dirty"]')),
    }));
    rec("C07-locale-dirty", before.sku === sku && after.sku === sku && before.variant.length > 0 && after.variant === before.variant && after.dir === "ltr" && (after.lang || "").toLowerCase().startsWith("en") ? "PASS" : "FAIL",
      { before, after });
  } catch (e) {
    rec("C07-locale-dirty", "FAIL", { error: String(e), url: page.url(), body: (await page.locator("body").innerText().catch(() => "")).slice(0, 500) });
  } finally {
    await page.evaluate(() => { try { localStorage.clear(); } catch {} });
    fs.writeFileSync(path.join(__dirname, "c07-locale-ledger.json"), JSON.stringify({ sku, ledger }, null, 2));
    await ctx.close(); await browser.close();
  }
})().catch(e => { console.error("FATAL", e); process.exitCode = 1; });

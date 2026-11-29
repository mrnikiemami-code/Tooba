// TB-296 R1 — real authenticated Chromium Draft create (C01). No screenshots.
const playwright = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const { execFileSync } = require("node:child_process");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const BASE = "http://127.0.0.1:3000";
function psql(q) {
  return execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-tA", "-v", "ON_ERROR_STOP=1", "-c", q], { encoding: "utf8", timeout: 30000 }).trim();
}
const quote = (s) => "'" + String(s).replaceAll("'", "''") + "'";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
(async () => {
  const browser = await playwright.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  const page = await ctx.newPage();
  const sku = "TB296-R1-UI-" + crypto.randomUUID().slice(0, 8);
  let created = null;
  try {
    await page.goto(`${BASE}/fa/admin/offers/new`, { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="offer-workspace"]', { timeout: 60000 });
    await page.waitForTimeout(1500);

    await page.click('[data-testid="offer-seller-picker-toggle"]');
    await page.waitForSelector('[data-testid="offer-seller-dialog"]', { timeout: 20000 });
    await page.locator('[data-testid="offer-seller-dialog-option"]').first().click();
    await page.keyboard.press("Escape");
    await page.waitForTimeout(800);

    await page.click('[data-testid="offer-product-picker-toggle"]');
    await page.waitForSelector('[data-testid="offer-product-dialog"]', { timeout: 20000 });
    await page.locator('[data-testid="offer-product-dialog-option"]').first().click();
    await page.keyboard.press("Escape");
    await page.waitForTimeout(800);

    await page.click('[data-testid="offer-variant-picker-toggle"]');
    await page.waitForSelector('[data-testid="offer-variant-dialog"]', { timeout: 20000 });
    await page.locator('[data-testid="offer-variant-option"]').first().click();
    await page.keyboard.press("Escape");
    await page.waitForTimeout(500);

    await page.fill('[data-testid="offer-seller-sku"]', sku);

    const dirty = await page.locator('[data-testid="offer-workspace-dirty"]').count();
    await page.click('[data-testid="admin-offer-submit"]');
    await page.waitForTimeout(4000);

    const row = JSON.parse(psql(`select json_build_object('offer',o.offer_id,'status',o.status,'seller',o.seller_party_id,'variant',o.catalog_variant_id,'history',(select count(*) from offer.offer_history h where h.offer_id=o.offer_id),'createdKind',(select h.change_kind from offer.offer_history h where h.offer_id=o.offer_id order by h.occurred_at limit 1)) from offer.offers o where o.seller_sku=${quote(sku)}`));
    created = row.offer;
    rec("C01-ui-draft", row.offer && row.status === "Draft" && row.history >= 1 && row.createdKind === "Created" ? "PASS" : "FAIL",
      { sku, dirtyBeforeSave: dirty > 0, url: page.url(), row });
  } catch (e) {
    rec("C01-ui-draft", "FAIL", { sku, error: String(e), url: page.url(), body: (await page.locator("body").innerText().catch(() => "")).slice(0, 800) });
  } finally {
    if (created) {
      psql(`BEGIN; delete from inventory.offer_inventory_changes where offer_id=${quote(created)}; delete from inventory.offer_allocations where offer_id=${quote(created)}; delete from offer.offer_shipping_methods where offer_id=${quote(created)}; delete from offer.offer_history where offer_id=${quote(created)}; delete from offer.outbox_messages where payload::text like ${quote("%" + created + "%")}; delete from offer.offers where offer_id=${quote(created)}; COMMIT;`);
    }
    const residual = psql(`select count(*) from offer.offers where seller_sku=${quote(sku)}`);
    rec("C01-cleanup", residual === "0" ? "PASS" : "FAIL", { residual });
    fs.writeFileSync(path.join(__dirname, "c01-ui-ledger.json"), JSON.stringify({ sku, ledger }, null, 2));
    await ctx.close();
    await browser.close();
  }
})().catch((e) => { console.error("FATAL", e); process.exitCode = 1; });

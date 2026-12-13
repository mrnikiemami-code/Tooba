// SP03 reproduction — set-price offer selection rejection, real browser against Next :3000.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const out = "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-SET-PRICE-FINAL-CLOSURE";
const base = "http://127.0.0.1:3000";
const evidence = { steps: [], network: [] };

async function run(browser, { selectCurrency }) {
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
  const page = await ctx.newPage();
  page.on("dialog", (d) => void d.accept());
  page.on("response", async (response) => {
    const url = response.url();
    if (/\/v1\/admin\/offers\/(query|references)/.test(url)) {
      let sample = null;
      try {
        const body = await response.json();
        const item = body?.items?.[0] ?? body?.page?.items?.[0] ?? body?.data?.items?.[0];
        sample = item ? Object.keys(item).sort() : null;
      } catch { /* ignore */ }
      evidence.network.push({ url: url.replace(base, ""), status: response.status(), itemKeys: sample });
    }
  });
  await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
  await page.click('[data-testid="promotion-preview-new"]');
  if (selectCurrency) {
    await page.click('[data-testid="promotion-preview-currency"]');
    await page.waitForSelector('[data-testid="promotion-preview-currency-popup"]');
    const irr = page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
    await ((await irr.count()) ? irr : page.locator('[data-testid="promotion-preview-currency-option"]').first()).click();
    await page.waitForTimeout(300);
  }
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.click('[data-testid="benefit-add"]');
  await page.click('[data-testid="benefit-catalog-set-price"]');
  await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
  await page.locator('[data-testid="benefit-editor-set-price"] button', { hasText: "مدیریت انتخاب" }).first().click();
  await page.waitForSelector('[data-testid="promotion-reference-offer-grid"]');
  await page.waitForFunction(() => document.querySelectorAll('[data-testid="promotion-reference-offer-grid"] .ag-row').length > 0, null, { timeout: 30000 });
  const row = page.locator('[data-testid="promotion-reference-offer-grid"] .ag-row').first();
  await row.locator(".ag-selection-checkbox").click();
  await page.waitForTimeout(300);
  const countBefore = await page.locator('[data-testid="promotion-reference-offer-count"]').innerText();
  await page.click('[data-testid="promotion-reference-offer-confirm"]');
  await page.waitForTimeout(800);
  const feedback = await page.locator('[data-testid="promotion-reference-offer-feedback"]').innerText().catch(() => "");
  const dialogStillOpen = await page.locator('[data-testid="promotion-reference-offer"]').count();
  const editorError = await page.locator('[data-testid="benefit-editor-set-price"] [role="alert"]').allInnerTexts().catch(() => []);
  evidence.steps.push({ selectCurrency, countBefore, feedback: feedback.replace(/\n/g, " ").trim(), dialogStillOpen, editorError });
  await page.screenshot({ path: path.join(out, selectCurrency ? "repro-with-currency.png" : "repro-no-currency.png"), fullPage: true });
  await ctx.close();
}

(async () => {
  const browser = await chromium.launch();
  try {
    await run(browser, { selectCurrency: false });
    await run(browser, { selectCurrency: true });
  } finally {
    fs.writeFileSync(path.join(out, "repro-evidence.json"), JSON.stringify(evidence, null, 2));
    await browser.close();
    console.log(JSON.stringify(evidence, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

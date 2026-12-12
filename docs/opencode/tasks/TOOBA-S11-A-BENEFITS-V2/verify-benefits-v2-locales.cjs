// BENEFITS-V2 — B03 legacy kinds, B13 locales/responsive/ownership, B16 screenshots.
const fs = require("fs");
const { chromium } = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const out = "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-BENEFITS-V2";
const base = "http://127.0.0.1:3000";
const checks = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

async function openDraft(page, locale = "fa", owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? "?previewOwner=" + owner : ""}`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-rewards"]');
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
}

(async () => {
  const browser = await chromium.launch();
  try {
    // B03 legacy kinds: P15 template creates a draft with an nth-item legacy reward.
    const legacyCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const legacy = await legacyCtx.newPage();
    legacy.on("dialog", (dialog) => void dialog.accept());
    await legacy.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle" });
    await legacy.getByRole("button", { name: "از الگو" }).click();
    await legacy.waitForSelector('[data-testid="promotion-preview-templates"]');
    const templateSearch = legacy.getByPlaceholder("شناسه یا نام الگو");
    await templateSearch.fill("P15");
    await legacy.waitForTimeout(500);
    await legacy.getByRole("button", { name: "ساخت پیش‌نویس از این الگو" }).first().click();
    await legacy.waitForSelector('[data-testid="promotion-preview-workspace"]');
    await legacy.click('[data-testid="promotion-preview-nav-rewards"]');
    await legacy.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    const legacyRow = legacy.locator('[data-testid^="benefit-row-"]').first();
    const legacyText = await legacyRow.innerText();
    const rawKindVisible = await legacyRow.getByText("nth-item").count();
    await legacyRow.locator('[data-testid^="benefit-edit-"]').click();
    await legacy.waitForSelector('[data-testid="benefit-editor-legacy"]');
    const legacyNote = await legacy.locator('[data-testid="benefit-editor-legacy"]').innerText();
    const legacySave = await legacy.locator('[data-testid="benefit-editor-save"]').count();
    await legacy.click('[data-testid="benefit-editor-cancel"]');
    await legacy.waitForTimeout(300);
    ok("B03-3", /مزیت قدیمی/.test(legacyText) && rawKindVisible === 0 && /فقط برای سازگاری/.test(legacyNote) && legacySave === 0, `row=${legacyText.replace(/\n/g, " ").slice(0, 60)}; save=${legacySave}`);
    await shot(legacy, "legacy-benefit-row");
    await legacyCtx.close();

    // B13 — locales, widths and ownership contexts.
    for (const [locale, width] of [["fa", 1440], ["fa", 768], ["fa", 390], ["en", 1440], ["ru", 1440]]) {
      const ctx = await browser.newContext({ viewport: { width, height: 900 }, locale: locale === "fa" ? "fa-IR" : locale === "ru" ? "ru-RU" : "en-US" });
      const page = await ctx.newPage();
      await openDraft(page, locale);
      const rows = await page.locator('[data-testid^="benefit-row-"]').count();
      const horizontal = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
      const addVisible = await page.locator('[data-testid="benefit-add"]').isVisible().catch(() => false);
      await page.click('[data-testid="benefit-add"]');
      await page.waitForSelector('[data-testid="benefit-catalog"]');
      const catalogEntries = await page.locator('[data-testid^="benefit-catalog-"]').count();
      const dialogBox = await page.locator('[data-testid="benefit-dialog"]').boundingBox();
      const dialogFits = Boolean(dialogBox && dialogBox.width <= width && dialogBox.height <= 900);
      await page.keyboard.press("Escape");
      await page.waitForTimeout(300);
      const expectedTitle = locale === "fa" ? "مزایای تخفیف" : locale === "ru" ? "Скидки и выгоды" : "Discount benefits";
      const titleSeen = await page.getByText(expectedTitle, { exact: true }).count();
      ok(`B13-${locale}-${width}`, rows > 0 && !horizontal && addVisible && catalogEntries === 10 && dialogFits && titleSeen > 0, `rows=${rows}; hscroll=${horizontal}; catalog=${catalogEntries}; dialogFits=${dialogFits}; title=${titleSeen}`);
      if (width === 390 || locale !== "fa") await shot(page, `benefits-${locale}-${width}`);
      await ctx.close();
    }
    for (const owner of ["single-store", "marketplace-seller"]) {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      await openDraft(page, "fa", owner);
      const rows = await page.locator('[data-testid^="benefit-row-"]').count();
      const workspace = await page.locator('[data-testid="promotion-benefits-workspace"]').count();
      await page.click('[data-testid="promotion-preview-nav-funding"]');
      const modes = await page.locator('[data-testid="promotion-preview-funding-default-mode"] option').evaluateAll((nodes) => nodes.map((node) => node.value));
      ok(`B13-owner-${owner}`, rows > 0 && workspace === 1 && modes.includes("seller") === (owner === "marketplace-seller"), `rows=${rows}; modes=${modes.join(",")}`);
      await ctx.close();
    }
  } catch (error) {
    checks.push({ id: "exception", pass: false, detail: String((error && error.stack) || error) });
  } finally {
    fs.writeFileSync(`${out}/benefits-v2-locale-evidence.json`, JSON.stringify({ checks }, null, 2));
    await browser.close();
    console.log(JSON.stringify({ total: checks.length, failed: checks.filter((c) => !c.pass) }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

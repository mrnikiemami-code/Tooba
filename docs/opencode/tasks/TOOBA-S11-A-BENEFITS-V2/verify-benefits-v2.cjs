// TOOBA-S11-A BENEFITS-V2 — core browser acceptance (B01–B12). Real clicks, existing Next :3000.
const fs = require("fs");
const { chromium } = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const out = "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-BENEFITS-V2";
const base = "http://127.0.0.1:3000";
const checks = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

async function openNewCampaign(page) {
  await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-rewards"]');
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
}

const rows = (page) => page.locator('[data-testid^="benefit-row-"]');
const rowIds = async (page) => rows(page).evaluateAll((nodes) => nodes.map((node) => node.getAttribute("data-testid").replace("benefit-row-", "")));
const lastRowId = async (page) => (await rowIds(page)).at(-1);
async function rowByType(page, label) {
  return rows(page).filter({ hasText: label }).first();
}
async function rowIdOf(locator) {
  return (await locator.getAttribute("data-testid")).replace("benefit-row-", "");
}

async function openCatalog(page) {
  if (await page.locator('dialog[open]').count() > 0) { await page.keyboard.press('Escape'); await page.waitForTimeout(300); }
  if (await page.locator('[data-testid="benefit-catalog"]').count() === 0) {
    try { await page.locator('[data-testid="benefit-add"]').click({ timeout: 2000 }); } catch { /* click may race with the modal it opens */ }
  }
  await page.waitForSelector('[data-testid="benefit-catalog"]');
}

async function save(page) {
  const before = await rows(page).count();
  await page.click('[data-testid="benefit-editor-save"]');
  await page.waitForTimeout(500);
  return { blocked: await page.locator('[data-testid="benefit-save-blocked"]').count() > 0, count: await rows(page).count(), before };
}

async function fillEditor(page, type) {
  if (type === "percentage") { await page.fill('[data-testid="benefit-percent-input"]', "15"); return; }
  if (type === "fixed") { await page.locator('[data-testid="benefit-editor-fixed"] input[type="number"]').first().fill("50000"); return; }
  if (type === "set-price") { await page.fill('[data-testid="sp-price-offer-1-input"]', "3920000"); return; }
  if (type === "tiered") {
    await page.fill('[data-testid="tier-from-0"]', "30");
    await page.fill('[data-testid="tier-to-0"]', "40");
    await page.fill('[data-testid="tier-component-value-0-0"]', "20");
    return;
  }
  if (type === "gift-product") { await page.locator('[data-testid="benefit-editor-gift-product"] select').first().selectOption("offer-1"); return; }
  if (type === "gift-bundle") { await page.selectOption('[data-testid="benefit-gift-bundle-select"]', "bundle-combo-shared-1"); return; }
  if (type === "gift-choice") { await page.click('[data-testid="promotion-preview-gift-choice-add"]'); await page.waitForTimeout(200); return; }
  if (type === "shipping") return;
  if (type === "cashback") { await page.locator('[data-testid="benefit-editor-cashback"] input[type="number"]').first().fill("5"); return; }
  if (type === "loyalty") { await page.locator('[data-testid="benefit-editor-loyalty"] input[type="number"]').first().fill("100"); return; }
}

async function addType(page, type) {
  await openCatalog(page);
  await page.click(`[data-testid="benefit-catalog-${type}"]`);
  await page.waitForSelector(`[data-testid="benefit-editor-${type}"]`);
  await fillEditor(page, type);
  await shot(page, `editor-${type}`);
  const result = await save(page);
  const toast = (await page.locator(`[aria-live="polite"]`).allInnerTexts().catch(() => [])).join(" ");
  return { ...result, toast };
}

async function dismissBlocked(page) {
  const modal = page.locator('[data-testid="benefit-save-blocked"]');
  if (await modal.count()) await modal.getByRole("button").last().click();
  await page.waitForTimeout(300);
}

(async () => {
  const browser = await chromium.launch();
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
  const page = await context.newPage();
  page.on("dialog", (dialog) => void dialog.accept());
  try {
    await openNewCampaign(page);

    // B01 — clean empty state.
    const emptyText = await page.locator('[data-testid="benefit-empty"]').innerText();
    const addButtons = await page.locator('[data-testid="benefit-add"]').count();
    const samples = await page.locator('[data-testid="promotion-preview-benefit-status"], [data-testid^="promotion-preview-example"], [data-testid="tier-help"]').count();
    ok("B01-1", /هنوز مزیتی اضافه نشده/.test(emptyText) && addButtons === 1 && samples === 0, `add=${addButtons}; samples=${samples}`);
    await shot(page, "empty-benefits");

    // B12 (catalog/dialog) — one dialog and one scroll region.
    await openCatalog(page);
    const catalogEntries = await page.locator('[data-testid^="benefit-catalog-"]').count();
    const groups = await page.locator('[data-testid="benefit-catalog"]').getByText(/تخفیف‌های قیمتی|هدایا|سایر مزایا/).count();
    const scrollers = await page.locator('[data-testid="benefit-catalog"]').evaluate((node) => {
      let count = 0;
      for (const el of [node, ...node.querySelectorAll("*")]) {
        const y = getComputedStyle(el).overflowY;
        if ((y === "auto" || y === "scroll") && el.scrollHeight > el.clientHeight + 1) count += 1;
      }
      return count;
    });
    const focusedInside = await page.evaluate(() => Boolean(document.querySelector('[data-testid="benefit-catalog"]')?.contains(document.activeElement)));
    ok("B03-1", catalogEntries === 10, `entries=${catalogEntries}`);
    ok("B03-2", groups >= 3, `groupHeadings=${groups}`);
    ok("B12-1", scrollers <= 1 && focusedInside, `scrollers=${scrollers}; focusInside=${focusedInside}`);
    await shot(page, "benefit-catalog");
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]', { state: 'detached', timeout: 10000 });

    // B02/B04 — add all ten types through their dedicated editors.
    const added = {};
    for (const type of ["percentage", "fixed", "set-price", "tiered", "gift-product", "gift-bundle", "gift-choice", "shipping", "cashback", "loyalty"]) {
      const result = await addType(page, type);
      added[type] = result;
      if (result.blocked) await dismissBlocked(page);
    }
    const allSaved = Object.values(added).every((entry) => !entry.blocked);
    const finalCount = await rows(page).count();
    ok("B04-1", allSaved && finalCount === 10, `blocked=${Object.entries(added).filter(([, v]) => v.blocked).map(([k]) => k).join(",")}; rows=${finalCount}`);
    const listText = await page.locator('[data-testid="benefit-list"]').innerText();
    const expectsLabels = ["تخفیف درصدی", "تخفیف مبلغی", "قیمت ویژه", "تخفیف پله‌ای", "هدیه", "ارسال", "اعتبار خرید بعدی", "امتیاز"];
    ok("B02-1", expectsLabels.filter((label) => !listText.includes(label)).length === 0, listText.replace(/\n/g, " ").slice(0, 180));
    const permanentEditors = await page.locator('[data-testid^="benefit-editor-"]').count();
    ok("B02-2", permanentEditors === 0, `permanentEditors=${permanentEditors}`);
    await shot(page, "populated-benefits");

    // B05 — percentage/fixed targets and inherited currency labels.
    const percentRow = await rowByType(page, "تخفیف درصدی");
    await percentRow.locator('[data-testid^="benefit-edit-"]').click();
    await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
    const targetOptions = await page.locator('[data-testid^="-target-select"] option, select[data-testid$="-target-select"] option').allInnerTexts().catch(() => []);
    const matchedDisabled = await page.locator('select[data-testid$="-target-select"] option[value="matched"]').isDisabled().catch(() => false);
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    const fixedRow = await rowByType(page, "تخفیف مبلغی");
    await fixedRow.locator('[data-testid^="benefit-edit-"]').click();
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    const basisOptions = await page.locator('[data-testid$="-basis-select"] option').allInnerTexts();
    const currencyBadge = await page.locator('[data-testid="benefit-editor-fixed"]').getByText(/IRR|ریال ایران/).count();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    ok("B05-1", targetOptions.length === 3 && matchedDisabled && basisOptions.length === 2 && currencyBadge > 0, `targets=${targetOptions.length}; matchedDisabled=${matchedDisabled}; bases=${basisOptions.length}; currency=${currencyBadge}`);

    // B06 — special price invalid-above-current blocked, valid saved; no broad target.
    const priceRow = await rowByType(page, "قیمت ویژه");
    const priceId = await rowIdOf(priceRow);
    await page.click(`[data-testid="benefit-edit-${priceId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    const targetSelectInPrice = await page.locator('[data-testid="benefit-editor-set-price"] select[data-testid$="-target-select"]').count();
    await page.fill('[data-testid="sp-price-offer-1-input"]', "9000000");
    const invalidSave = await save(page);
    await dismissBlocked(page);
    await page.fill('[data-testid="sp-price-offer-1-input"]', "3920000");
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(400);
    ok("B06-1", invalidSave.blocked && targetSelectInPrice === 0 && await page.locator('[data-testid="benefit-editor-set-price"]').count() === 0, `blocked=${invalidSave.blocked}; broadTarget=${targetSelectInPrice}`);

    // B07 — gift identities and duplicate-choice guard.
    const choiceRow = await rowByType(page, "انتخاب هدیه");
    const choiceId = await rowIdOf(choiceRow);
    await page.click(`[data-testid="benefit-edit-${choiceId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-gift-choice"]');
    await page.click('[data-testid="promotion-preview-gift-choice-add"]');
    await page.waitForTimeout(200);
    const duplicateBlocked = await save(page);
    await dismissBlocked(page);
    await page.locator('[data-testid="benefit-editor-gift-choice"] select').nth(2).selectOption("offer-2").catch(() => {});
    await page.locator('[data-testid="benefit-editor-gift-choice"] select').nth(3).selectOption("variant-2").catch(() => {});
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(400);
    const giftRows = await rows(page).filter({ hasText: "هدیه" }).count();
    ok("B07-1", duplicateBlocked.blocked && giftRows >= 3, `duplicateBlocked=${duplicateBlocked.blocked}; giftRows=${giftRows}`);

    // B08 — tiers: combined component, second tier, overlap guard; no separate main tier section.
    const tierRow = await rowByType(page, "تخفیف پله‌ای");
    const tierId = await rowIdOf(tierRow);
    await page.click(`[data-testid="benefit-edit-${tierId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-tiered"]');
    await page.click('[data-testid="tier-add-component-0"]');
    await page.locator('[data-testid="tier-component-kind-0-1"]').selectOption("gift-pack");
    await page.locator('[data-testid="tier-gift-offer-0-1"]').selectOption("offer-2");
    await page.click('[data-testid="tier-add"]');
    await page.fill('[data-testid="tier-from-1"]', "35");
    await page.fill('[data-testid="tier-to-1"]', "50");
    await page.fill('[data-testid="tier-component-value-1-0"]', "10");
    const overlapBlocked = await save(page);
    await dismissBlocked(page);
    await page.fill('[data-testid="tier-from-1"]', "41");
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(400);
    const separateTierSection = await page.locator('[data-testid="promotion-tier-editor"], [data-testid="promotion-preview-tier"]').count();
    await shot(page, "combined-tiers");
    ok("B08-1", overlapBlocked.blocked && separateTierSection === 0, `overlapBlocked=${overlapBlocked.blocked}; separateSection=${separateTierSection}`);

    // B09 — shipping/cashback/loyalty scopes and deferred copy.
    const shippingRow = await rowByType(page, "ارسال");
    const shippingText = await shippingRow.innerText();
    const cashbackRow = await rowByType(page, "اعتبار خرید بعدی");
    const cashbackText = await cashbackRow.innerText();
    const loyaltyRow = await rowByType(page, "امتیاز");
    const loyaltyText = await loyaltyRow.innerText();
    ok("B09-1", /رایگان/.test(shippingText) && /اعتبار خرید بعدی/.test(cashbackText) && /امتیاز/.test(loyaltyText), `${shippingText.slice(0, 30)} | ${cashbackText.slice(0, 40)} | ${loyaltyText.slice(0, 30)}`);

    // edit-cancel preserves the saved rate.
    const beforeEdit = await percentRow.innerText();
    await percentRow.locator('[data-testid^="benefit-edit-"]').click();
    await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
    await page.fill('[data-testid="benefit-percent-input"]', "25");
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    const afterCancel = await (await rowByType(page, "تخفیف درصدی")).innerText();
    ok("B04-2", beforeEdit === afterCancel && /۱۵/.test(afterCancel), afterCancel.replace(/\n/g, " ").slice(0, 60));

    // delete removes only the target benefit (loyalty).
    const loyaltyId = await rowIdOf(await rowByType(page, "امتیاز"));
    await page.click(`[data-testid="benefit-delete-${loyaltyId}"]`);
    await page.waitForSelector('[data-testid="benefit-delete-confirmation"]');
    await page.click('[data-testid="benefit-delete-confirm"]');
    await page.waitForTimeout(400);
    const afterDeleteCount = await rows(page).count();
    const loyaltyGone = await rows(page).filter({ hasText: "امتیاز" }).count() === 0;
    ok("B04-3", afterDeleteCount === 9 && loyaltyGone, `rows=${afterDeleteCount}; loyaltyGone=${loyaltyGone}`);

    // B10/B11 — save campaign, funding override, duplication remap, read-only and limits.
    await page.click('[data-testid="promotion-preview-nav-basic"]');
    await page.locator('input[data-testid^="promotion-preview-name-"]').first().fill("کمپین مزایای V2");
    await page.click('[data-testid="promotion-preview-save-draft"]');
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
    const search = page.locator('[data-app-grid-search]');
    await search.fill("کمپین مزایای V2");
    await search.press("Enter");
    await page.waitForTimeout(900);
    const campaignRow = page.getByRole("row").filter({ hasText: "کمپین مزایای V2" }).first();
    await campaignRow.locator('[data-testid^="promotion-preview-select-"]').first().click();
    await page.waitForSelector('[data-testid="promotion-preview-nav-funding"]');
    await page.click('[data-testid="promotion-preview-nav-funding"]');
    const fundingRows = await page.locator('[data-testid^="promotion-preview-funding-benefit-"]').count();
    const overrideButton = page.locator('[data-testid^="promotion-preview-funding-override-"]').first();
    await overrideButton.click();
    await page.waitForTimeout(400);
    const originalOverrideId = await page.locator('[data-testid^="promotion-preview-funding-restore-"]').first().getAttribute("data-testid").then((value) => value.replace("promotion-preview-funding-restore-", ""));
    await page.click('[data-testid="promotion-preview-save-draft"]');
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
    await search.fill("کمپین مزایای V2");
    await search.press("Enter");
    await page.waitForTimeout(900);
    const row2 = page.getByRole("row").filter({ hasText: "کمپین مزایای V2" }).first();
    await row2.locator('[data-testid="app-grid-action-duplicate"]').click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    const copyIds = await rowIds(page);
    await page.click('[data-testid="promotion-preview-nav-funding"]');
    const copyOverrideIds = await page.locator('[data-testid^="promotion-preview-funding-restore-"]').evaluateAll((nodes) => nodes.map((node) => node.getAttribute("data-testid").replace("promotion-preview-funding-restore-", "")));
    const remapped = copyOverrideIds.length === 1 && copyIds.includes(copyOverrideIds[0]) && copyOverrideIds[0] !== originalOverrideId;
    ok("B10-1", fundingRows === 9 && remapped, `fundingRows=${fundingRows}; original=${originalOverrideId}; copy=${copyOverrideIds.join(",")}`);
    const totalBadge = await page.locator('[data-testid="promotion-preview-funding-default"]').innerText();
    ok("B11-1", /۱۰۰/.test(totalBadge), "funding total remains exactly 100%");
    // Deleting the overridden benefit in the copy clears only its override.
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    await page.click(`[data-testid="benefit-delete-${copyOverrideIds[0]}"]`);
    await page.waitForSelector('[data-testid="benefit-delete-confirmation"]');
    await page.click('[data-testid="benefit-delete-confirm"]');
    await page.waitForTimeout(400);
    await page.click('[data-testid="promotion-preview-nav-funding"]');
    const overridesAfterDelete = await page.locator('[data-testid^="promotion-preview-funding-restore-"]').count();
    const rowsAfterDelete = await page.locator('[data-testid^="promotion-preview-funding-benefit-"]').count();
    ok("B10-2", overridesAfterDelete === 0 && rowsAfterDelete === 8, `overrides=${overridesAfterDelete}; rows=${rowsAfterDelete}`);
    // Limits tab integration.
    await page.click('[data-testid="promotion-preview-nav-limits"]');
    const limitsPresent = await page.locator('[data-testid="promotion-preview-limits"]').count();
    ok("B11-2", limitsPresent === 1, "limits tab bound to campaign");
    // Read-only view of the saved campaign.
    await page.getByRole("button", { name: "بازگشت" }).click();
    await page.waitForTimeout(400);
    await search.fill("کمپین مزایای V2");
    await search.press("Enter");
    await page.waitForTimeout(900);
    const viewRow = page.getByRole("row").filter({ hasText: "کمپین مزایای V2" }).first();
    await viewRow.locator('[data-testid^="promotion-preview-view-"]').first().click();
    await page.waitForSelector('[data-testid="promotion-preview-readonly"]');
    const readonlyText = await page.locator('[data-testid="promotion-preview-readonly"]').innerText();
    ok("B11-3", /مزایای تخفیف/.test(readonlyText) && /تخفیف درصدی/.test(readonlyText) && !/قوانین کمپین|Rule/.test(readonlyText), readonlyText.replace(/\n/g, " ").slice(0, 120));
    await shot(page, "readonly-benefits");

    // B12 — central success toast was observed after a committed benefit.
    const toastSeen = Object.values(added).some((entry) => /ذخیره شد/.test(entry.toast ?? ""));
    ok("B12-2", toastSeen, "central toast visible after benefit save");
  } catch (error) {
    checks.push({ id: "exception", pass: false, detail: String((error && error.stack) || error) });
  } finally {
    fs.writeFileSync(`${out}/benefits-v2-evidence.json`, JSON.stringify({ checks }, null, 2));
    await browser.close();
    console.log(JSON.stringify({ total: checks.length, failed: checks.filter((c) => !c.pass) }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

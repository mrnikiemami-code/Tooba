// TOOBA S11-A — tiered benefit compact editor + gift Offer pending adapter browser acceptance.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const taskDir = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const outDir = path.join(taskDir, "evidence", "tiered-gift");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => { checks.push({ id, pass: Boolean(pass), detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(detail).slice(0, 420)); };
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = t => String(t ?? "").replace(/\r/g, "").replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d))).replace(/[٬,]/g, "").replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const nav = async (page, id) => { await page.click(`[data-testid="promotion-preview-nav-${id}"]`); await page.waitForTimeout(350); };
async function openNew(page, locale = "fa") {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
}
async function openTierEditor(page) {
  await nav(page, "rewards");
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  await page.click('[data-testid="benefit-add"]');
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.click('[data-testid="benefit-catalog-tiered"]');
  await page.waitForSelector('[data-testid="benefit-tier-editor"]');
  await page.waitForTimeout(400);
}
function activeEditor(page) { return page.locator('[data-testid="tier-editor-row"]'); }
async function fillActiveTier(page, { from, to, percent, fixed }) {
  if (from !== undefined) await page.locator('[data-testid="tier-from-input"]').fill(String(from));
  if (to !== undefined) await page.locator('[data-testid="tier-to-input"]').fill(String(to));
  if (percent !== undefined) await page.locator('[data-testid="tier-percent-input"]').fill(String(percent));
  if (fixed !== undefined) await page.locator('[data-testid="tier-fixed-input"]').fill(String(fixed));
  await page.waitForTimeout(250);
}
async function addTier(page) { await page.click('[data-testid="tier-add"]'); await page.waitForTimeout(350); }
async function finishTier(page) { await page.click('[data-testid="tier-finish-edit"]'); await page.waitForTimeout(350); }
async function summaryRows(page) { return page.locator('[data-testid^="tier-summary-row-"]').count(); }
async function pasteInto(page, locator, text) {
  await locator.evaluate((el, value) => {
    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value").set;
    setter.call(el, value);
    el.dispatchEvent(new InputEvent("input", { bubbles: true, inputType: "insertFromPaste", data: value }));
  }, text);
  await page.waitForTimeout(300);
}

(async () => {
  const browser = await chromium.launch();
  const evidence = { buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim(), checks, consoleErrors };
  try {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    page.on("dialog", d => void d.accept());
    page.on("pageerror", e => consoleErrors.push("pageerror:" + e.message));
    page.on("console", m => { if (m.type() === "error") consoleErrors.push(m.text().slice(0, 180)); });
    await openNew(page);
    await openTierEditor(page);

    // T01: exact visual spec controls and no redundant controls.
    const basisRadios = await page.locator('[data-testid="tier-basis-radios"] input[type="radio"]').count();
    const modeRadios = await page.locator('[data-testid="tier-mode-radios"] input[type="radio"]').count();
    const selects = await page.locator('[data-testid="benefit-tier-editor"] select').count();
    const includeUpper = await page.locator('[data-testid="benefit-tier-editor"] input[type="checkbox"]').count();
    const repeatInputs = await page.locator('[data-testid="tier-repeat-every"], [data-testid="tier-repeat-cap"]').count();
    const addComponent = await page.locator('[data-testid^="tier-add-component-"]').count();
    const defaultBasis = await page.locator('[data-testid="tier-basis-quantity"]').isChecked();
    const defaultMode = await page.locator('[data-testid="tier-mode-final"]').isChecked();
    const columns = (await page.locator('[data-testid="tier-summary-table"] thead th').allInnerTexts()).map(norm);
    const initialRows = await summaryRows(page);
    const initialEditors = await activeEditor(page).count();
    const initialSummaryText = norm(await page.locator('[data-testid="tier-summary-table"]').innerText());
    ok("T01-top-controls-summary-table-clean", basisRadios === 2 && modeRadios === 2 && selects === 0 && includeUpper === 0 && repeatInputs === 0 && addComponent === 0
      && defaultBasis && defaultMode && columns.join("|") === "پله|بازه خرید|مزایا|عملیات" && initialRows === 1 && initialEditors === 1 && initialSummaryText.includes("—"),
      `basis=${basisRadios}; mode=${modeRadios}; selects=${selects}; includeUpper=${includeUpper}; repeat=${repeatInputs}; addComponent=${addComponent}; default=${defaultBasis}/${defaultMode}; columns=${columns.join("|")}; rows=${initialRows}; editors=${initialEditors}`);

    // Configure mandatory tiers 1..10, 11..20, 21..30 with percentage+fixed (gift pending separately).
    await fillActiveTier(page, { from: 1, to: 10, percent: 5, fixed: 100000 });
    await finishTier(page);
    await addTier(page);
    await fillActiveTier(page, { from: 11, to: 20, percent: 10, fixed: 200000 });
    await finishTier(page);
    await addTier(page);
    await fillActiveTier(page, { from: 21, to: 30, percent: 20, fixed: 300000 });
    await finishTier(page);
    const after3 = norm(await page.locator('[data-testid="tier-summary-table"]').innerText());
    ok("T01-configure-three-tiers-summary", (await summaryRows(page)) === 3 && await activeEditor(page).count() === 0
      && /1 تا 10/.test(after3) && /5٪|5%/.test(after3) && /100000/.test(after3) && /11 تا 20/.test(after3) && /21 تا 30/.test(after3),
      `rows=${await summaryRows(page)}; text="${after3.slice(0, 160)}"`);
    await shot(page, "tier-three-summary-fa-1440");

    // Ten tiers with only one expanded editor at a time.
    for (let i = 0; i < 7; i += 1) {
      await addTier(page);
      const openCount = await activeEditor(page).count();
      if (openCount !== 1) throw new Error("expected one expanded editor, got " + openCount);
      const f = 31 + i * 5;
      await fillActiveTier(page, { from: f, to: f + 4, percent: 1 });
      await finishTier(page);
    }
    const rows10 = await summaryRows(page);
    await page.click('[data-testid="tier-edit-3"]');
    await page.waitForTimeout(300);
    const oneExpanded = await activeEditor(page).count();
    ok("T01-ten-tiers-one-expanded-editor", rows10 === 10 && oneExpanded === 1, `rows=${rows10}; expanded=${oneExpanded}`);
    await shot(page, "tier-ten-summary-fa-1440");

    // Cancel restores previous tier state.
    const beforeCancel = await page.locator('[data-testid="tier-from-input"]').inputValue();
    await page.locator('[data-testid="tier-from-input"]').fill("32");
    await page.waitForTimeout(200);
    await page.click('[data-testid="tier-cancel-edit"]');
    await page.waitForTimeout(300);
    await page.click('[data-testid="tier-edit-3"]');
    await page.waitForTimeout(300);
    const afterCancel = await page.locator('[data-testid="tier-from-input"]').inputValue();
    ok("T01-cancel-restores-tier", norm(beforeCancel) === "31" && norm(afterCancel) === "31", `before=${beforeCancel}; after=${afterCancel}`);
    // Edit and commit.
    await page.locator('[data-testid="tier-percent-input"]').fill("2");
    await finishTier(page);
    const editedText = norm(await page.locator('[data-testid="tier-summary-table"]').innerText());
    ok("T01-edit-commits-summary", /31 تا 35/.test(editedText) && /2٪|2%/.test(editedText), `summary="${editedText.slice(0, 140)}"`);

    // Delete with confirmation, then add uses a fresh stable id.
    await page.click('[data-testid="tier-edit-9"]');
    await page.waitForTimeout(300);
    const deletedId = await page.locator('[data-testid="tier-summary-row-9"]').getAttribute("data-tier-id");
    await page.click('[data-testid="tier-delete"]');
    await page.waitForSelector('[data-testid="tier-delete-confirmation"]');
    await page.click('[data-testid="tier-delete-confirm"]');
    await page.waitForTimeout(400);
    const rowsAfterDelete = await summaryRows(page);
    await addTier(page);
    const addedId = await page.locator('[data-testid="tier-summary-row-9"]').getAttribute("data-tier-id");
    await fillActiveTier(page, { from: 66, to: 70, percent: 1 });
    await finishTier(page);
    const rowsAfterAdd = await summaryRows(page);
    ok("T01-delete-and-add-stable-id", rowsAfterDelete === 9 && rowsAfterAdd === 10 && addedId !== deletedId, `afterDelete=${rowsAfterDelete}; afterAdd=${rowsAfterAdd}; oldId=${deletedId}; newId=${addedId}`);

    // Validation: overlap rejection, reversed bounds, invalid money blocks finish until repaired.
    await page.click('[data-testid="tier-edit-1"]');
    await page.waitForTimeout(300);
    await page.locator('[data-testid="tier-from-input"]').fill("10");
    await page.waitForTimeout(200);
    await page.click('[data-testid="tier-finish-edit"]');
    await page.waitForTimeout(300);
    const overlapError = await page.locator('[data-testid="tier-local-error"]').count();
    const stillOpen = await activeEditor(page).count();
    await page.click('[data-testid="tier-cancel-edit"]');
    await page.waitForTimeout(300);
    await shot(page, "tier-validation-overlap-fa-1440");
    ok("T04-overlap-blocks-finish", overlapError === 1 && stillOpen === 1, `error=${overlapError}; stillOpen=${stillOpen}`);

    // Invalid money input on previously valid fixed value blocks finish and save; repair resumes.
    await page.click('[data-testid="tier-edit-2"]');
    await page.waitForTimeout(300);
    const fixedInput = page.locator('[data-testid="tier-fixed-input"]');
    const validFixed = await fixedInput.inputValue();
    await pasteInto(page, fixedInput, "12,34");
    const invalidFixedValue = await fixedInput.inputValue();
    await page.click('[data-testid="tier-finish-edit"]');
    await page.waitForTimeout(300);
    const moneyError = await page.locator('[data-testid="tier-local-error"]').count();
    await fixedInput.fill("250000");
    await page.waitForTimeout(300);
    await page.click('[data-testid="tier-finish-edit"]');
    await page.waitForTimeout(300);
    const collapsedAfterRepair = await activeEditor(page).count();
    ok("T04-invalid-money-blocks-and-repair", norm(validFixed) === "300000" && invalidFixedValue === "12,34" && moneyError === 1 && collapsedAfterRepair === 0,
      `valid="${validFixed}"; invalid="${invalidFixedValue}"; blocked=${moneyError}; collapsed=${collapsedAfterRepair}`);

    // Gift Offer selector: central modal opens with pending contract empty state, no fabricated offers.
    await page.click('[data-testid="tier-edit-0"]');
    await page.waitForTimeout(300);
    await page.click('[data-testid="tier-add-gift"]');
    await page.waitForSelector('[data-testid="tier-gift-picker"]', { timeout: 15000 });
    await page.waitForTimeout(800);
    const giftModal = page.locator('[data-testid="tier-gift-picker"]');
    const giftText = norm(await giftModal.innerText());
    const giftRows = await giftModal.locator('[data-testid="tier-gift-picker-grid"] .ag-row').count();
    const giftHeaders = norm(await giftModal.locator('[data-testid="tier-gift-picker-grid"]').innerText());
    const hasSearch = await giftModal.locator("[data-app-grid-search]").count();
    await shot(page, "tier-gift-picker-pending-fa-1440");
    await page.click('[data-testid="tier-gift-picker-cancel"]');
    await page.waitForTimeout(400);
    ok("T03-gift-picker-central-pending-no-fabrication", giftRows === 0 && hasSearch === 1 && /BLOCKED_GIFT_OFFER_CONTRACT/.test(giftText) && /کالا|واریانت|فروشنده|قابلیت هدیه/.test(giftHeaders),
      `rows=${giftRows}; search=${hasSearch}; text="${giftText.slice(0, 160)}"; headers="${giftHeaders.slice(0, 100)}"`);
    await page.click('[data-testid="tier-cancel-edit"]');
    await page.waitForTimeout(300);

    // Save tier benefit into dialog and workspace.
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(900);
    const saveBlocked = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (saveBlocked) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    const benefitRows = await page.locator('[data-testid^="benefit-row-"]').count();
    const tierSavedText = norm(await page.locator('[data-testid="promotion-benefits-workspace"]').innerText());
    await shot(page, "tier-saved-fa-1440");
    ok("T01-save-tier-benefit", saveBlocked === 0 && benefitRows === 1 && /تعداد خرید|پله/.test(tierSavedText), `blocked=${saveBlocked}; rows=${benefitRows}; text="${tierSavedText.slice(0, 140)}"`);

    // Mode and basis remain visible and switchable; basis switch requires confirmation and resets explicitly.
    await page.locator('[data-testid^="benefit-edit-"]').first().click();
    await page.waitForSelector('[data-testid="benefit-tier-editor"]');
    await page.waitForTimeout(400);
    const modeRadiosVisible = await page.locator('[data-testid="tier-mode-radios"] input[type="radio"]').count();
    await page.click('[data-testid="tier-edit-0"]');
    await page.waitForTimeout(300);
    await page.click('[data-testid="tier-basis-amount"]');
    await page.waitForSelector('[data-testid="tier-basis-confirmation"]', { timeout: 8000 });
    await page.click('[data-testid="tier-basis-cancel"]');
    await page.waitForTimeout(300);
    const basisUntouched = await page.locator('[data-testid="tier-basis-quantity"]').isChecked();
    const rowsStill10 = await summaryRows(page);
    await page.click('[data-testid="tier-basis-amount"]');
    await page.waitForSelector('[data-testid="tier-basis-confirmation"]');
    await page.click('[data-testid="tier-basis-confirm"]');
    await page.waitForTimeout(500);
    const afterBasisReset = await summaryRows(page);
    const editorResetOpen = await activeEditor(page).count();
    const amountChecked = await page.locator('[data-testid="tier-basis-amount"]').isChecked();
    const fromVal = await page.locator('[data-testid="tier-from-input"]').inputValue();
    await shot(page, "tier-basis-amount-reset-fa-1440");
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(400);
    ok("T04-basis-switch-confirm-cancel-and-reset", modeRadiosVisible === 2 && basisUntouched && rowsStill10 === 10 && afterBasisReset === 1 && editorResetOpen === 1 && amountChecked && fromVal === "",
      `modeRadios=${modeRadiosVisible}; cancelPreserved=${basisUntouched}/${rowsStill10}; confirmResetRows=${afterBasisReset}; editorOpen=${editorResetOpen}; amountChecked=${amountChecked}; from="${fromVal}"`);

    // Cancel-based incomplete tier switch blocks save (no silent discard / hidden invalid).
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    await page.click('[data-testid="benefit-catalog-tiered"]');
    await page.waitForSelector('[data-testid="benefit-tier-editor"]');
    await page.waitForTimeout(400);
    await fillActiveTier(page, { from: 1, to: 10, percent: 15 });
    await finishTier(page);
    await addTier(page);
    // leave tier 2 incomplete (no bounds/benefits) and switch to tier 1 without finishing
    await page.click('[data-testid="tier-edit-0"]');
    await page.waitForTimeout(300);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(800);
    const incompleteBlocked = await page.locator('[data-testid="benefit-save-blocked"]').count();
    const incompleteText = incompleteBlocked ? norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText()) : "";
    if (incompleteBlocked) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    const rowsBeforeCancel = await page.locator('[data-testid^="benefit-row-"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(400);
    const rowsAfterCancel = await page.locator('[data-testid^="benefit-row-"]').count();
    ok("T04-collapsed-invalid-tier-blocks-save", incompleteBlocked === 1 && /بازه|مزیت|پله/.test(incompleteText) && rowsBeforeCancel === 0 && rowsAfterCancel === 1,
      `blocked=${incompleteBlocked} "${incompleteText.slice(0, 100)}"; rows=${rowsBeforeCancel}->${rowsAfterCancel}`);
    await ctx.close();

    // Locales + responsive screenshots.
    for (const loc of [{ locale: "en", culture: "en-US", dir: "ltr" }, { locale: "ru", culture: "ru-RU", dir: "ltr" }, { locale: "fa", culture: "fa-IR", dir: "rtl" }]) {
      for (const vp of [{ width: 1440, height: 900, tag: "1440" }, { width: 390, height: 844, tag: "390" }]) {
        const c = await browser.newContext({ viewport: { width: vp.width, height: vp.height }, locale: loc.culture });
        const p = await c.newPage();
        p.on("pageerror", e => consoleErrors.push(`${loc.locale}${vp.tag}:pageerror:` + e.message));
        p.on("console", m => { if (m.type() === "error") consoleErrors.push(`${loc.locale}${vp.tag}:${m.text().slice(0, 140)}`); });
        await openNew(p, loc.locale);
        await openTierEditor(p);
        await fillActiveTier(p, { from: 1, to: 10, percent: 5, fixed: 100000 });
        await finishTier(p);
        const dir = await p.locator('[data-testid="promotion-design-preview"]').getAttribute("dir");
        const overflow = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, iw: innerWidth }));
        const editorOpen = await activeEditor(p).count();
        await addTier(p);
        const tableRows = await summaryRows(p);
        await shot(p, `tier-editor-${loc.locale}-${vp.tag}`);
        ok(`T01-locale-${loc.locale}-${vp.tag}`, dir === loc.dir && overflow.sw <= overflow.iw + 2 && tableRows === 2 && editorOpen === 0,
          `dir=${dir}; overflow=${overflow.sw}/${overflow.iw}; rows=${tableRows}`);
        await c.close();
      }
    }
  } catch (error) {
    console.error("SCRIPT ERROR", error && error.stack || error);
    evidence.scriptError = String(error && error.stack || error);
  }
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.failed = checks.filter(c => !c.pass).map(c => c.id);
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log("SUMMARY passed=" + checks.filter(c => c.pass).length + " failed=" + checks.filter(c => !c.pass).length + " consoleErrors=" + consoleErrors.length);
  console.log("FAILED", JSON.stringify(evidence.failed));
  await browser.close();
})();

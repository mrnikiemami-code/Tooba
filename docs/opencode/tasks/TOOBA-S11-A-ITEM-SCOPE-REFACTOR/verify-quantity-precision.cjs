// TOOBA — owner final tier precision correction: authoritative fractional quantity bounds browser acceptance.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const taskDir = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const outDir = path.join(taskDir, "evidence", "quantity-precision");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const resolutions = [];
const ok = (id, pass, detail) => { checks.push({ id, pass: Boolean(pass), detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(detail).slice(0, 420)); };
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/٫/g, ".")
  .replace(/[٬,]/g, "").replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const normTier = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/٫/g, ".").replace(/٬/g, "")
  .replace(/[    ‌‎‏⁦-⁩]/g, " ").replace(/\s+/g, " ").trim();
const num = (t) => { const m = norm(t).replace(/\s/g, "").match(/\d+/); return m ? Number(m[0]) : null; };
const nav = async (page, id) => { await page.click(`[data-testid="promotion-preview-nav-${id}"]`); await page.waitForTimeout(350); };
const countOf = async (page, id) => { const l = page.locator(`[data-testid="${id}"]`).first(); return (await l.count()) ? num(await l.innerText()) : null; };
async function waitScope(page, expect, timeout = 30000) {
  const started = Date.now();
  while (Date.now() - started < timeout) {
    const got = [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
    if (expect.every((v, i) => v === null || got[i] === v)) return got;
    await page.waitForTimeout(200);
  }
  return [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
}
async function openNew(page, locale = "fa") {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
}
function watch(page, label) {
  page.on("dialog", d => void d.accept());
  page.on("pageerror", e => consoleErrors.push(label + ":pageerror:" + e.message));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push(label + ":console:" + m.text().slice(0, 200)); });
  page.on("response", async (response) => {
    if (!response.url().includes("/promotion-item-scopes/resolve")) return;
    try { const body = await response.json(); resolutions.push({ label, status: body.status, productCount: body.productCount, quantityDecimalPlaces: body.quantityDecimalPlaces, hasField: "quantityDecimalPlaces" in body }); } catch { /* ignore */ }
  });
}
async function setAllScope(page) {
  await nav(page, "items");
  await page.waitForSelector('[data-testid="promotion-items-tab"]');
  await page.click('[data-testid="items-mode-all"]');
  await waitScope(page, [567, 3123, null]);
  await page.waitForTimeout(700);
}
async function setDynamicBrand(page, brandName) {
  await page.click('[data-testid="items-mode-dynamic"]');
  await page.waitForSelector('[data-testid="items-dynamic"]');
  const hasOperator = await page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').count();
  if (!hasOperator) {
    await page.locator('[data-testid="promotion-offer-add-filter"]').selectOption("brand");
    await page.waitForTimeout(500);
  }
  const opSelect = page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').first();
  if ((await opSelect.inputValue()) !== "eq") { await opSelect.selectOption("eq"); await page.waitForTimeout(400); }
  await page.locator('[data-testid="items-dynamic"] [data-testid^="promotion-offer-filter-s-"] button').first().click();
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { timeout: 15000 });
  await page.waitForTimeout(500);
  const dialog = page.locator('[data-testid="promotion-reference-brand"]');
  await dialog.locator('[data-testid="promotion-reference-brand-tab-selected"]').click();
  await page.waitForTimeout(400);
  for (let i = 0; i < 8; i += 1) {
    const rows = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
    if ((await rows.count()) === 0) break;
    await rows.first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(300);
  }
  await dialog.locator('[data-testid="promotion-reference-brand-tab-all"]').click();
  await page.waitForTimeout(300);
  const search = dialog.locator("[data-app-grid-search]").first();
  await search.fill(brandName);
  await search.press("Enter");
  await page.waitForTimeout(900);
  const rows = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
  let picked = false;
  for (let i = 0; i < await rows.count(); i += 1) {
    if (norm(await rows.nth(i).innerText()).toLowerCase().includes(norm(brandName).toLowerCase())) {
      await rows.nth(i).locator(".ag-selection-checkbox").click();
      picked = true;
      break;
    }
  }
  if (!picked) throw new Error("brand not found " + brandName);
  await page.waitForTimeout(200);
  await page.click('[data-testid="promotion-reference-brand-confirm"]');
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { state: "detached", timeout: 20000 });
  await page.waitForTimeout(500);
}
async function openTierEditor(page) {
  await nav(page, "rewards");
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  await page.click('[data-testid="benefit-add"]');
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.click('[data-testid="benefit-catalog-tiered"]');
  await page.waitForSelector('[data-testid="benefit-tier-editor"]');
  await page.waitForTimeout(500);
}
async function finishTier(page) { await page.click('[data-testid="tier-finish-edit"]'); await page.waitForTimeout(400); }
async function addTier(page) { await page.click('[data-testid="tier-add"]'); await page.waitForTimeout(400); }
const fromInput = (page) => page.locator('[data-testid="tier-from-input"]');
const toInput = (page) => page.locator('[data-testid="tier-to-input"]');
const percentInput = (page) => page.locator('[data-testid="tier-percent-input"]');
async function segmentedChecks(page, label) {
  const basisRadios = await page.locator('[data-testid="tier-basis-radios"] input[type="radio"]').count();
  const modeRadios = await page.locator('[data-testid="tier-mode-radios"] input[type="radio"]').count();
  const basisHidden = await page.locator('[data-testid="tier-basis-radios"] input[type="radio"]').evaluateAll(els => els.every(el => getComputedStyle(el).position === "absolute" && el.getBoundingClientRect().width <= 1));
  const modeHidden = await page.locator('[data-testid="tier-mode-radios"] input[type="radio"]').evaluateAll(els => els.every(el => getComputedStyle(el).position === "absolute" && el.getBoundingClientRect().width <= 1));
  const basisBorder = await page.locator('[data-testid="tier-basis-radios"] [role="radiogroup"]').evaluate(el => getComputedStyle(el).borderTopWidth);
  const fieldsetBorders = await page.locator('[data-testid="tier-basis-radios"], [data-testid="tier-mode-radios"]').evaluateAll(els => els.map(el => getComputedStyle(el).borderTopWidth + "/" + getComputedStyle(el).borderLeftWidth));
  // Keyboard: mode radios toggle with arrow keys without a dialog.
  const finalRadio = page.locator('[data-testid="tier-mode-final"]');
  await finalRadio.focus();
  await page.keyboard.press("ArrowRight");
  await page.waitForTimeout(250);
  const cumulativeChecked = await page.locator('[data-testid="tier-mode-cumulative"]').isChecked();
  await page.keyboard.press("ArrowLeft");
  await page.waitForTimeout(250);
  const finalRestored = await finalRadio.isChecked();
  ok(`PREC-segmented-${label}`,
    basisRadios === 2 && modeRadios === 2 && basisHidden && modeHidden && basisBorder === "1px"
      && fieldsetBorders.every(v => v === "0px/0px") && cumulativeChecked && finalRestored,
    `basis=${basisRadios}; mode=${modeRadios}; hidden=${basisHidden}/${modeHidden}; border=${basisBorder}; fieldsets=${fieldsetBorders.join(",")}; arrows=${cumulativeChecked}/${finalRestored}`);
}

(async () => {
  const browser = await chromium.launch();
  const evidence = { buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim(), checks, consoleErrors, resolutions };
  try {
    // ————— FA: all-scope (567 products incl. 1 fractional beyond 50) enables decimals, Persian typing —————
    {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      watch(page, "fa-all");
      await openNew(page, "fa");
      await setAllScope(page);
      const allResolution = [...resolutions].reverse().find(r => r.label === "fa-all" && r.status === "valid" && r.productCount === 567);
      ok("PREC-api-all-scope-authoritative-2", Boolean(allResolution) && allResolution.quantityDecimalPlaces === 2 && allResolution.hasField,
        JSON.stringify(allResolution));
      await openTierEditor(page);
      await segmentedChecks(page, "fa");
      const fromMode = await fromInput(page).getAttribute("inputmode");
      const toMode = await toInput(page).getAttribute("inputmode");
      ok("PREC-inputmode-decimal-fa", fromMode === "decimal" && toMode === "decimal", `from=${fromMode}; to=${toMode}`);
      // Raw Persian keystrokes preserved while typing ۲٫۵.
      await toInput(page).click();
      await page.keyboard.type("۲", { delay: 80 });
      await page.keyboard.type("٫", { delay: 80 });
      const partialRaw = await toInput(page).inputValue();
      await page.keyboard.type("۵", { delay: 80 });
      const fullRaw = await toInput(page).inputValue();
      ok("PREC-persian-raw-editing-preserved", partialRaw === "۲٫" && fullRaw === "۲٫۵", `partial="${partialRaw}"; full="${fullRaw}"`);
      await fromInput(page).fill("۱");
      await percentInput(page).fill("10");
      await page.waitForTimeout(250);
      await shot(page, "tier-precision-fa-fractional-editor-1440");
      await finishTier(page);
      const rowText = norm(await page.locator('[data-testid="tier-summary-row-0"]').innerText());
      ok("PREC-fa-fractional-tier-saved", rowText.includes("1") && rowText.includes("2.5"), `row="${rowText}"`);
      await addTier(page);
      await fromInput(page).fill("2.51");
      await toInput(page).fill("۵");
      await percentInput(page).fill("20");
      await page.waitForTimeout(250);
      await finishTier(page);
      const rows = await page.locator('[data-testid^="tier-summary-row-"]').count();
      ok("PREC-fa-decimal-second-tier-no-overlap", rows === 2, `rows=${rows}`);
      await shot(page, "tier-precision-fa-summary-1440");
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-list"]', { timeout: 15000 });
      await page.waitForTimeout(400);

      // ————— Whole-only scope change: prior decimal tier blocked, value retained —————
      await nav(page, "items");
      await page.waitForSelector('[data-testid="promotion-items-tab"]');
      await setDynamicBrand(page, "نستله");
      await waitScope(page, [52, null, null]);
      await page.waitForTimeout(800);
      const wholeResolution = [...resolutions].reverse().find(r => r.label === "fa-all" && r.status === "valid" && r.productCount === 52);
      ok("PREC-api-whole-only-authoritative-0", Boolean(wholeResolution) && wholeResolution.quantityDecimalPlaces === 0,
        JSON.stringify(wholeResolution));
      await nav(page, "rewards");
      await page.waitForSelector('[data-testid="benefit-list"]');
      await page.locator('[data-testid^="benefit-edit-"]').first().click();
      await page.waitForSelector('[data-testid="benefit-tier-editor"]');
      await page.waitForSelector('[data-testid="tier-summary-row-0"]');
      const retainedSummary = norm(await page.locator('[data-testid="tier-summary-row-0"]').innerText());
      await page.click('[data-testid="tier-edit-0"]');
      await page.waitForSelector('[data-testid="tier-to-input"]');
      await page.waitForTimeout(400);
      const retainedValue = await toInput(page).inputValue();
      const numericMode = await toInput(page).getAttribute("inputmode");
      const invalidMarked = await toInput(page).getAttribute("aria-invalid");
      const invalidTextVisible = await page.locator('[data-testid="tier-to-input-invalid"]').count();
      await finishTier(page);
      const stillOpen = await page.locator('[data-testid="tier-editor-row"]').count();
      const localError = await page.locator('[data-testid="tier-local-error"]').count();
      ok("PREC-whole-scope-blocks-decimal-retains-value",
        retainedSummary.includes("2.5") && norm(retainedValue).includes("2.5") && numericMode === "numeric"
          && invalidMarked === "true" && invalidTextVisible > 0 && stillOpen === 1 && localError > 0,
        `summary="${retainedSummary}"; value="${retainedValue}"; mode=${numericMode}; invalid=${invalidMarked}; invalidText=${invalidTextVisible}; open=${stillOpen}; error=${localError}`);
      await shot(page, "tier-precision-fa-whole-only-blocked-1440");
      // Fresh whole-only typing 2.5 rejected.
      await page.click('[data-testid="tier-cancel-edit"]');
      await page.waitForTimeout(300);
      await page.click('[data-testid="tier-edit-0"]');
      await page.waitForTimeout(300);
      await toInput(page).fill("2.5");
      await page.waitForTimeout(250);
      const rejectInvalid = await page.locator('[data-testid="tier-to-input-invalid"]').count();
      await finishTier(page);
      const rejectOpen = await page.locator('[data-testid="tier-editor-row"]').count();
      ok("PREC-whole-scope-rejects-2.5", rejectInvalid > 0 && rejectOpen === 1, `invalid=${rejectInvalid}; open=${rejectOpen}`);
      await ctx.close();
    }

    // ————— Unknown precision: server response missing metadata → pending message, save blocked —————
    {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "en-US" });
      const page = await ctx.newPage();
      watch(page, "en-unknown");
      await page.route("**/promotion-item-scopes/resolve", async (route) => {
        const response = await route.fetch();
        let body;
        try { body = await response.json(); } catch { return route.fulfill({ response }); }
        if (body && typeof body === "object") delete body.quantityDecimalPlaces;
        await route.fulfill({ response, json: body });
      });
      await openNew(page, "en");
      await nav(page, "items");
      await page.waitForSelector('[data-testid="promotion-items-tab"]');
      await page.click('[data-testid="items-mode-all"]');
      await page.waitForTimeout(1500);
      await openTierEditor(page);
      await segmentedChecks(page, "en");
      const pendingNote = await page.locator('[data-testid="tier-quantity-pending"]').count();
      const modeUnknown = await fromInput(page).getAttribute("inputmode");
      await fromInput(page).fill("1");
      await toInput(page).fill("5");
      await percentInput(page).fill("5");
      await page.waitForTimeout(250);
      await finishTier(page);
      const blockedOpen = await page.locator('[data-testid="tier-editor-row"]').count();
      const errorText = await page.locator('[data-testid="tier-local-error"]').count();
      ok("PREC-unknown-precision-pending-blocks-save",
        pendingNote > 0 && modeUnknown === "numeric" && blockedOpen === 1 && errorText > 0,
        `note=${pendingNote}; mode=${modeUnknown}; open=${blockedOpen}; error=${errorText}`);
      await shot(page, "tier-precision-en-unknown-pending-1440");
      await ctx.close();
    }

    // ————— EN and RU locale decimal typing + segmented groups/screenshots —————
    for (const spec of [
      { locale: "en", value: "2.5", shotName: "tier-precision-en-1440" },
      { locale: "ru", value: "2,5", shotName: "tier-precision-ru-1440" },
    ]) {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: `${spec.locale}-${spec.locale.toUpperCase()}` });
      const page = await ctx.newPage();
      watch(page, spec.locale + "-all");
      await openNew(page, spec.locale);
      await setAllScope(page);
      await openTierEditor(page);
      await segmentedChecks(page, spec.locale);
      const modes = [await fromInput(page).getAttribute("inputmode"), await toInput(page).getAttribute("inputmode")];
      await fromInput(page).fill("1");
      await toInput(page).fill(spec.value);
      await percentInput(page).fill("10");
      await page.waitForTimeout(250);
      await finishTier(page);
      const rowText = normTier(await page.locator('[data-testid="tier-summary-row-0"]').innerText());
      const rowExpected = spec.locale === "ru" ? rowText.includes("2,5") : rowText.includes("2.5");
      ok(`PREC-${spec.locale}-decimal-typing-saves`,
        modes[0] === "decimal" && modes[1] === "decimal" && rowExpected && (await page.locator('[data-testid="tier-editor-row"]').count()) === 0,
        `modes=${modes.join("/")}; row="${rowText}"`);
      await shot(page, spec.shotName);
      await ctx.close();
    }
  } catch (error) {
    consoleErrors.push("script:" + (error && error.stack ? error.stack : String(error)));
  } finally {
    await browser.close();
  }
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.passed = checks.filter(c => c.pass).length;
  evidence.failed = checks.filter(c => !c.pass).length;
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log(`SUMMARY ${evidence.passed}/${checks.length} passed; consoleErrors=${consoleErrors.length}`);
  if (evidence.failed > 0) process.exitCode = 1;
})();

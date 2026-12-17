// TOOBA-S11-A — final gift polish (weighted precision, Trash2 delete, choice mixed selection)
// and shipping benefit editor browser acceptance in real Chromium (FA/EN/RU desktop + FA mobile).
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const taskDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR");
const outDir = path.join(taskDir, "evidence/gift-shipping-final");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const notes = [];
const ok = (id, pass, detail) => { checks.push({ id, pass: Boolean(pass), detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(detail).slice(0, 900)); };
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/[ً-ٟ]/g, "")
  .replace(/٫/g, ".").replace(/[٬,]/g, "")
  .replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();

function watch(page, label) {
  page.on("dialog", d => void d.accept());
  page.on("pageerror", e => consoleErrors.push(label + ":pageerror:" + e.message));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push(label + ":console:" + m.text().slice(0, 200)); });
}

async function openNew(page, locale = "fa") {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
  const cur = page.locator('[data-testid="promotion-preview-currency"]');
  if (await cur.count()) {
    await cur.click();
    await page.waitForSelector('[data-testid="promotion-preview-currency-popup"]');
    const irr = page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
    await ((await irr.count()) ? irr : page.locator('[data-testid="promotion-preview-currency-option"]').first()).click();
    await page.waitForTimeout(250);
  }
}
async function openCatalog(page) {
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  if (!(await page.locator('[data-testid="benefit-catalog"]').count())) {
    const add = page.locator('[data-testid="benefit-add"], [data-testid="benefit-empty"] [data-testid="benefit-add"]').first();
    await add.click();
  }
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.waitForTimeout(250);
}
async function openGiftCatalog(page) {
  await openCatalog(page);
  if (await page.locator('[data-testid="promotion-unified-gift"]').count()) return;
  if (!(await page.locator('[data-testid="benefit-add"]').count())) {
    const cancel = page.locator('[data-testid="benefit-editor-cancel"]');
    if (await cancel.count()) { await cancel.click(); await page.waitForTimeout(300); }
    const add = page.locator('[data-testid="benefit-add"], [data-testid="benefit-empty"] [data-testid="benefit-add"]').first();
    if (await add.count()) await add.click();
    await page.waitForSelector('[data-testid="benefit-catalog"]');
  }
}
async function openShippingCatalog(page) {
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  if (!(await page.locator('[data-testid="benefit-catalog"]').count())) {
    const add = page.locator('[data-testid="benefit-add"], [data-testid="benefit-empty"] [data-testid="benefit-add"]').first();
    await add.click();
  }
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.click('[data-testid="benefit-catalog-shipping"]');
  await page.waitForSelector('[data-testid="benefit-editor-shipping"]');
  await page.waitForSelector('[data-testid="promotion-preview-shipping"]');
  await page.waitForTimeout(250);
}

const dialog = (page) => page.locator('[data-testid="promotion-gift-selection-dialog"]');
const grid = (page) => page.locator('[data-testid="promotion-gift-selection-dialog-grid"]');
async function openDialog(page) {
  await page.click('[data-testid="gift-select-open"]');
  await dialog(page).waitFor({ state: "visible", timeout: 10000 });
  await page.waitForTimeout(1300);
}
async function gridCheckboxes(page) { return grid(page).locator('.ag-row .ag-selection-checkbox input[type="checkbox"]'); }
const footerNumber = (text) => Number((norm(text).match(/\d+/) || ["0"])[0]);
async function dialogFooter(page) { return norm(await page.locator('[data-testid="promotion-gift-selection-dialog-count"]').innerText()); }
async function clickFirstUnchecked(page) {
  const cbs = await gridCheckboxes(page);
  const n = await cbs.count();
  for (let i = 0; i < n; i += 1) {
    if (!(await cbs.nth(i).isChecked())) {
      await cbs.nth(i).click();
      await page.waitForTimeout(260);
      return true;
    }
  }
  return false;
}
async function selectGridRows(page, count) {
  for (let attempt = 0; attempt < count + 10; attempt += 1) {
    const current = footerNumber(await dialogFooter(page));
    if (current >= count) break;
    if (!(await clickFirstUnchecked(page))) break;
  }
  await page.waitForTimeout(400);
}
async function selectRowContaining(page, text, opts = {}) {
  const rows = grid(page).locator('.ag-row');
  const n = await rows.count();
  for (let i = 0; i < n; i += 1) {
    const t = norm(await rows.nth(i).innerText());
    const match = opts.not ? !t.includes(text) : t.includes(text);
    if (!match) continue;
    const cb = rows.nth(i).locator('input[type="checkbox"]');
    if (!(await cb.count())) continue;
    if (!(await cb.isChecked())) { await cb.click(); await page.waitForTimeout(300); }
    return t;
  }
  return null;
}
async function confirmDialog(page) {
  await page.click('[data-testid="promotion-gift-selection-dialog-confirm"]');
  await page.waitForTimeout(950);
}
async function chooseSource(page, source) {
  await page.locator(`label:has([data-testid="gift-source-${source}"])`).click();
  await page.waitForTimeout(220);
}
async function closeBlocked(page) {
  await page.keyboard.press("Escape");
  await page.waitForTimeout(300);
  if (await page.locator('[data-testid="benefit-save-blocked"]').count()) {
    const btn = page.locator('[data-testid="benefit-save-blocked"] button').first();
    if (await btn.count()) await btn.click();
    await page.waitForTimeout(250);
  }
}
async function qtyState(page, index) {
  const inp = page.locator(`[data-testid="gift-quantity-${index}"]`);
  if (!(await inp.count())) return null;
  const value = await inp.inputValue();
  return { value, norm: norm(value), invalid: (await inp.getAttribute("aria-invalid")) === "true", inputmode: await inp.getAttribute("inputmode") };
}
async function fillQty(page, index, text) {
  const inp = page.locator(`[data-testid="gift-quantity-${index}"]`);
  await inp.click();
  await inp.fill(text);
  await page.waitForTimeout(280);
  return qtyState(page, index);
}
async function pageStatus(page) {
  return (await page.locator('[data-testid="gift-selected-pager"]').count()) ? norm(await page.locator('[data-testid="gift-page-status"]').innerText()) : "";
}
async function gotoFirstPage(page) {
  for (let i = 0; i < 8; i += 1) {
    const prev = page.locator('[data-testid="gift-page-prev"]');
    if (!(await prev.count()) || await prev.isDisabled()) break;
    await prev.click();
    await page.waitForTimeout(250);
  }
}
async function gotoLastPage(page) {
  for (let i = 0; i < 8; i += 1) {
    const next = page.locator('[data-testid="gift-page-next"]');
    if (!(await next.count()) || await next.isDisabled()) break;
    await next.click();
    await page.waitForTimeout(280);
  }
}
async function readVisibleRows(page) {
  return page.locator('[data-testid^="gift-selected-row-"]').evaluateAll(els => els.map(el => {
    const qty = el.querySelector('[data-testid^="gift-quantity-"]');
    return {
      tid: el.getAttribute("data-testid"), kind: el.getAttribute("data-gift-kind"), key: el.getAttribute("data-gift-key"),
      text: el.innerText, qty: qty ? qty.value : null,
    };
  }));
}
async function collectAllPages(page) {
  await gotoFirstPage(page);
  const pages = [];
  for (let i = 0; i < 6; i += 1) {
    pages.push({ status: await pageStatus(page), rows: await readVisibleRows(page) });
    const next = page.locator('[data-testid="gift-page-next"]');
    if (!(await next.count()) || await next.isDisabled()) break;
    await next.click();
    await page.waitForTimeout(300);
  }
  await gotoFirstPage(page);
  return pages;
}
async function collectMap(page) {
  const pages = await collectAllPages(page);
  const map = {};
  const order = [];
  for (const p of pages) for (const r of p.rows) {
    map[r.key] = { kind: r.kind, text: norm(r.text), qty: r.qty === null ? null : norm(r.qty) };
    order.push(r.key);
  }
  return { pages, map, order };
}
async function removeButtonFacts(page, testId) {
  const btn = page.locator(`[data-testid="${testId}"]`);
  const tag = await btn.evaluate(el => el.tagName);
  const text = (await btn.innerText()).trim();
  const svg = await btn.locator("svg").count();
  const svgHidden = await btn.locator("svg").first().getAttribute("aria-hidden");
  const ariaLabel = await btn.getAttribute("aria-label");
  const title = await btn.getAttribute("title");
  const cls = await btn.getAttribute("class");
  const tabIndex = await btn.evaluate(el => el.tabIndex);
  const before = await btn.evaluate(el => getComputedStyle(el).color);
  await btn.hover();
  await page.waitForTimeout(220);
  const after = await btn.evaluate(el => getComputedStyle(el).color);
  return { tag, text, svg, svgHidden, ariaLabel, title, cls, tabIndex, before, after };
}
async function section(label, fn) {
  try { await fn(); } catch (error) {
    consoleErrors.push(`script:${label}:` + (error && error.stack ? error.stack : String(error)));
  }
}

(async () => {
  const browser = await chromium.launch();
  const evidence = {
    buildId: fs.readFileSync(path.join(root, "src/frontend/.next/BUILD_ID"), "utf8").trim(),
    sha: "33bb77bad311cdbed5831871188b0e2334aeeffe",
    startedAt: new Date().toISOString(),
    checks, consoleErrors, notes,
  };
  try {
    // ================= FA desktop: GIFT final =================
    await section("fa-gift", async () => {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      watch(page, "fa-gift");
      await openNew(page, "fa");
      await openGiftCatalog(page);
      await page.click('[data-testid="benefit-catalog-gift-product"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-product"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(300);
      const sampleNote = norm(await page.locator('[data-testid="gift-pending-note"]').innerText());

      // Weighted tea sample (precision 2) selection.
      await openDialog(page);
      const teaRow = await selectRowContaining(page, "چای");
      const teaFooter = await dialogFooter(page);
      await confirmDialog(page);
      const teaRow0 = norm(await page.locator('[data-testid="gift-selected-row-0"]').innerText());
      const teaCount = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      ok("GIFT-FA-tea-sample-selected", Boolean(teaRow) && teaFooter.includes("1") && teaRow0.includes("چای") && teaCount === "1 / 20",
        `teaRow="${(teaRow || "").slice(0, 80)}"; footer="${teaFooter}"; row0="${teaRow0.slice(0, 90)}"; count="${teaCount}"`);

      const init = await qtyState(page, 0);
      const fa025 = await fillQty(page, 0, "۰٫۲۵");
      const fa25 = await fillQty(page, 0, "۲٫۵");
      const fa2555 = await fillQty(page, 0, "2.555");
      const faZero = await fillQty(page, 0, "0");
      const faNeg = await fillQty(page, 0, "-1");
      const faMalformed = await fillQty(page, 0, "abc");
      ok("GIFT-FA-weighted-precision2-localized-inputs",
        init && init.inputmode === "decimal" && !init.invalid
          && fa025 && fa025.value === "۰٫۲۵" && !fa025.invalid
          && fa25 && fa25.value === "۲٫۵" && !fa25.invalid
          && fa2555 && fa2555.value === "2.555" && fa2555.invalid
          && faZero && faZero.invalid && faNeg && faNeg.invalid && faMalformed && faMalformed.invalid,
        `init=${JSON.stringify(init)}; 0.25=${JSON.stringify(fa025)}; 2.5=${JSON.stringify(fa25)}; 2.555=${JSON.stringify(fa2555)}; zero=${JSON.stringify(faZero)}; neg=${JSON.stringify(faNeg)}; malformed=${JSON.stringify(faMalformed)}; note="${sampleNote.slice(0, 70)}"`);
      await shot(page, "gift-final-fa-tea-weighted-1440");

      // Whole offer rejects fractions, accepts integer.
      const restored = await fillQty(page, 0, "۲٫۵");
      await openDialog(page);
      const wholeRow = await selectRowContaining(page, "چای", { not: true });
      await confirmDialog(page);
      const row1Text = norm(await page.locator('[data-testid="gift-selected-row-1"]').innerText());
      const wholeInit = await qtyState(page, 1);
      const wholeFrac = await fillQty(page, 1, "1.5");
      const wholeInt = await fillQty(page, 1, "2");
      ok("GIFT-FA-whole-offer-rejects-fraction",
        Boolean(wholeRow) && row1Text.length > 0 && wholeInit && wholeInit.inputmode === "numeric" && !wholeInit.invalid
          && wholeFrac && wholeFrac.value === "1.5" && wholeFrac.invalid && wholeInt && wholeInt.value === "2" && !wholeInt.invalid,
        `row1="${row1Text.slice(0, 80)}"; init=${JSON.stringify(wholeInit)}; frac=${JSON.stringify(wholeFrac)}; int=${JSON.stringify(wholeInt)}; teaRestored=${JSON.stringify(restored)}`);

      // Complete bundle rejects fractions, accepts integer.
      await chooseSource(page, "bundle");
      await openDialog(page);
      await clickFirstUnchecked(page);
      await page.waitForTimeout(300);
      const bundleFooter = await dialogFooter(page);
      await confirmDialog(page);
      const row2 = page.locator('[data-testid="gift-selected-row-2"]');
      const row2Text = norm(await row2.innerText());
      const row2Kind = await row2.getAttribute("data-gift-kind");
      const bundleInit = await qtyState(page, 2);
      const bundleFrac = await fillQty(page, 2, "1.5");
      const bundleInt = await fillQty(page, 2, "3");
      ok("GIFT-FA-complete-bundle-rejects-fraction",
        bundleFooter.includes("1") && row2Kind === "bundle" && bundleInit && bundleInit.inputmode === "numeric" && !bundleInit.invalid
          && bundleFrac && bundleFrac.invalid && bundleFrac.value === "1.5" && bundleInt && bundleInt.value === "3" && !bundleInt.invalid,
        `footer="${bundleFooter}"; row2="${row2Text.slice(0, 90)}"; kind=${row2Kind}; init=${JSON.stringify(bundleInit)}; frac=${JSON.stringify(bundleFrac)}; int=${JSON.stringify(bundleInt)}`);

      // Add more offers to 12 total offers and bundles to 8 total -> combined 20, 8/8/4 pagination.
      await chooseSource(page, "offer");
      await openDialog(page);
      await selectGridRows(page, 12);
      await confirmDialog(page);
      await chooseSource(page, "bundle");
      await openDialog(page);
      await selectGridRows(page, 8);
      await confirmDialog(page);
      const after20 = await collectAllPages(page);
      const pageCounts = after20.map(p => p.rows.length);
      const allKinds = after20.flatMap(p => p.rows.map(r => r.kind));
      const counts20 = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      const offerTotal = allKinds.filter(k => k === "offer").length;
      const bundleTotal = allKinds.filter(k => k === "bundle").length;
      ok("GIFT-FA-combined-20-pagination-8-8-4-mixed",
        counts20 === "20 / 20" && pageCounts.join(",") === "8,8,4"
          && after20.map(p => p.status).join("|") === "صفحه 1 از 3|صفحه 2 از 3|صفحه 3 از 3"
          && offerTotal === 12 && bundleTotal === 8 && new Set(allKinds).size === 2,
        `count="${counts20}"; rows=${pageCounts.join("/")}; statuses=${after20.map(p => p.status).join("|")}; offers=${offerTotal}; bundles=${bundleTotal}`);
      await shot(page, "gift-final-fa-selected-20-mixed-1440");

      // Invalid raw retained across pages and blocked save cannot hide last valid quantity.
      await gotoFirstPage(page);
      const beforeInvalid = await qtyState(page, 0);
      await fillQty(page, 0, "2.555");
      await page.click('[data-testid="gift-page-next"]');
      await page.waitForTimeout(350);
      await page.click('[data-testid="gift-page-prev"]');
      await page.waitForTimeout(350);
      const afterPages = await qtyState(page, 0);
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const giftBlockedText = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await shot(page, "gift-final-fa-invalid-quantity-blocked-1440");
      await closeBlocked(page);
      const afterBlocked = await qtyState(page, 0);
      const editorStillOpen = await page.locator('[data-testid="promotion-unified-gift"]').count();
      ok("GIFT-FA-invalid-raw-retained-pages-and-blocked-save",
        beforeInvalid && !beforeInvalid.invalid && afterPages && afterPages.value === "2.555" && afterPages.invalid
          && giftBlockedText.includes("این موارد فقط برای تست طراحی هستند و قابل ذخیره به عنوان مزیت واقعی نیستند")
          && afterBlocked && afterBlocked.value === "2.555" && afterBlocked.invalid && editorStillOpen === 1,
        `before=${JSON.stringify(beforeInvalid)}; afterPages=${JSON.stringify(afterPages)}; blocked="${giftBlockedText.slice(0, 110)}"; afterBlocked=${JSON.stringify(afterBlocked)}; editorOpen=${editorStillOpen}`);

      const restored2 = await fillQty(page, 0, "۲٫۵");
      ok("GIFT-FA-invalid-quantity-recoverable", restored2 && restored2.value === "۲٫۵" && !restored2.invalid, JSON.stringify(restored2));

      // Trash2 delete: compact accessible icon, no text, red hover, keyboard removal, preserves rows/quantities.
      const delBefore = await collectMap(page);
      await gotoFirstPage(page);
      const trash = await removeButtonFacts(page, "gift-remove-0");
      const row1Before = norm(await page.locator('[data-testid="gift-selected-row-1"]').innerText());
      const row1Key = await page.locator('[data-testid="gift-selected-row-1"]').getAttribute("data-gift-key");
      await page.locator('[data-testid="gift-remove-1"]').focus();
      await page.keyboard.press("Enter");
      await page.waitForTimeout(400);
      const delAfter = await collectMap(page);
      const removedKeyGone = !(row1Key in delAfter.map);
      const retainedQuantities = Object.keys(delAfter.map).filter(k => k !== row1Key).every(k => delBefore.map[k] && delAfter.map[k].qty === delBefore.map[k].qty);
      const count19 = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      const rows19 = delAfter.pages.map(p => p.rows.length).join("/");
      ok("GIFT-FA-trash2-icon-accessible-red-hover-keyboard-delete",
        trash.tag === "BUTTON" && trash.text === "" && trash.svg >= 1 && trash.svgHidden === "true"
          && String(trash.ariaLabel || "").startsWith("حذف ") && trash.title === "حذف"
          && String(trash.cls || "").includes("hover:!text-danger") && trash.tabIndex >= 0
          && trash.before !== trash.after
          && removedKeyGone && count19 === "19 / 20" && rows19 === "8/8/3" && retainedQuantities && row1Before.length > 0,
        `trash=${JSON.stringify(trash)}; removedKeyGone=${removedKeyGone}; count="${count19}"; rows=${rows19}; retainedQuantities=${retainedQuantities}; deletedKey=${row1Key}`);
      await shot(page, "gift-final-fa-trash-delete-1440");

      // Page clamp after deleting rows on the last page.
      const clampDeleted = [];
      for (let i = 0; i < 3; i += 1) {
        await gotoLastPage(page);
        const row = page.locator('[data-testid="gift-remove-16"]');
        if (i === 0) clampDeleted.push(await page.locator('[data-testid="gift-selected-row-16"]').getAttribute("data-gift-key"));
        await row.click();
        await page.waitForTimeout(350);
      }
      const statusClamp = await pageStatus(page);
      const rowsClamp = await readVisibleRows(page);
      const countClamp = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      const nextDisabled = await page.locator('[data-testid="gift-page-next"]').isDisabled();
      ok("GIFT-FA-delete-clamps-page-and-count",
        countClamp === "16 / 20" && statusClamp === "صفحه 2 از 2" && rowsClamp.length === 8 && nextDisabled === true,
        `count="${countClamp}"; status="${statusClamp}"; rows=${rowsClamp.length}; nextDisabled=${nextDisabled}; deleted=${clampDeleted.join(",")}`);

      // Cancel/reopen modal preserves selection, rows and quantities.
      const preModal = await collectMap(page);
      await gotoFirstPage(page);
      const row0BeforeModal = norm(await page.locator('[data-testid="gift-selected-row-0"]').innerText());
      const qty0BeforeModal = norm(await page.locator('[data-testid="gift-quantity-0"]').inputValue());
      await chooseSource(page, "offer");
      await openDialog(page);
      const checkedOffers = await (await gridCheckboxes(page)).evaluateAll(els => els.filter(e => e.checked).length);
      const expectedOffers = Object.values(preModal.map).filter(v => v.kind === "offer").length;
      await page.click('[data-testid="promotion-gift-selection-dialog-cancel"]');
      await page.waitForTimeout(700);
      const cancelClosed = await dialog(page).count();
      const afterCancel = await collectMap(page);
      await openDialog(page);
      const checkedOffers2 = await (await gridCheckboxes(page)).evaluateAll(els => els.filter(e => e.checked).length);
      await confirmDialog(page);
      const confirmClosed = await dialog(page).count();
      const afterReopen = await collectMap(page);
      await gotoFirstPage(page);
      const row0AfterModal = norm(await page.locator('[data-testid="gift-selected-row-0"]').innerText());
      const qty0AfterModal = norm(await page.locator('[data-testid="gift-quantity-0"]').inputValue());
      const sameOrder = preModal.order.join(",") === afterCancel.order.join(",") && preModal.order.join(",") === afterReopen.order.join(",");
      const sameQty = preModal.order.every(k => preModal.map[k].qty === afterCancel.map[k]?.qty && preModal.map[k].qty === afterReopen.map[k]?.qty);
      ok("GIFT-FA-modal-cancel-reopen-preserves-selection-rows-quantities",
        cancelClosed === 0 && confirmClosed === 0 && checkedOffers === expectedOffers && checkedOffers2 === expectedOffers
          && sameOrder && sameQty && row0BeforeModal === row0AfterModal && qty0BeforeModal === qty0AfterModal,
        `checked=${checkedOffers}/${checkedOffers2} expected=${expectedOffers}; closed=${cancelClosed}/${confirmClosed}; sameOrder=${sameOrder}; sameQty=${sameQty}; q0=${qty0BeforeModal}/${qty0AfterModal}`);

      // Sample isolation: save blocked, cancel = no persisted benefit.
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const blockedChoice = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await closeBlocked(page);
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(400);
      const persisted = await page.locator('[data-testid^="benefit-edit-"]').count();
      ok("GIFT-FA-sample-save-blocked-no-persist",
        blockedChoice.includes("این موارد فقط برای تست طراحی هستند و قابل ذخیره به عنوان مزیت واقعی نیستند") && persisted === 0,
        `blocked="${blockedChoice.slice(0, 110)}"; persisted=${persisted}`);

      // Customer-choice editor: mixed product+bundle in labelled sample mode, 5 columns, no qty input, Trash2.
      await openGiftCatalog(page);
      await page.click('[data-testid="benefit-catalog-gift-choice"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-choice"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(300);
      const choiceCols = (await page.locator('[data-testid="gift-selected-table"] thead th').allInnerTexts()).map(norm);
      const choiceFixedNote = await page.locator('[data-testid="gift-choice-fixed-note"]').count();
      const choiceRepeat = await page.locator('[data-testid="gift-repeat-section"]').count();
      await openDialog(page);
      const choiceOfferRow = await selectRowContaining(page, "شامپو");
      await confirmDialog(page);
      await chooseSource(page, "bundle");
      await openDialog(page);
      await selectGridRows(page, 2);
      await confirmDialog(page);
      const choiceKinds = await page.locator('[data-testid^="gift-selected-row-"]').evaluateAll(els => els.map(e => e.getAttribute("data-gift-kind")));
      const choiceCount3 = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      const choiceQtyInputs3 = await page.locator('[data-testid^="gift-quantity-"]').count();
      ok("GIFT-FA-choice-mixed-product-bundle-sample",
        Boolean(choiceOfferRow) && choiceCols.length === 5 && !choiceCols.includes("مقدار هدیه") && choiceFixedNote === 1 && choiceRepeat === 0
          && choiceKinds.join(",") === "offer,bundle,bundle" && choiceCount3 === "3 / 20" && choiceQtyInputs3 === 0,
        `cols=${choiceCols.join("|")}; fixedNote=${choiceFixedNote}; repeat=${choiceRepeat}; kinds=${choiceKinds.join(",")}; count="${choiceCount3}"; qtyInputs=${choiceQtyInputs3}`);
      await shot(page, "gift-final-fa-choice-mixed-1440");

      const choiceTrash = await removeButtonFacts(page, "gift-remove-1");
      const choiceRow2Text = norm(await page.locator('[data-testid="gift-selected-row-2"]').innerText());
      await page.locator('[data-testid="gift-remove-1"]').focus();
      await page.keyboard.press("Space");
      await page.waitForTimeout(400);
      const choiceKindsAfter = await page.locator('[data-testid^="gift-selected-row-"]').evaluateAll(els => els.map(e => e.getAttribute("data-gift-kind")));
      const choiceCountAfter = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      const newRow1Text = norm(await page.locator('[data-testid="gift-selected-row-1"]').innerText());
      ok("GIFT-FA-choice-trash2-keyboard-delete",
        choiceTrash.tag === "BUTTON" && choiceTrash.text === "" && choiceTrash.svg >= 1 && choiceTrash.svgHidden === "true"
          && String(choiceTrash.ariaLabel || "").startsWith("حذف ") && choiceTrash.title === "حذف"
          && String(choiceTrash.cls || "").includes("hover:!text-danger") && choiceTrash.before !== choiceTrash.after
          && choiceKindsAfter.join(",") === "offer,bundle" && choiceCountAfter === "2 / 20" && newRow1Text === choiceRow2Text,
        `trash=${JSON.stringify(choiceTrash)}; kindsAfter=${choiceKindsAfter.join(",")}; count="${choiceCountAfter}"; retainedText=${newRow1Text === choiceRow2Text}; row2="${choiceRow2Text.slice(0, 80)}"`);

      // Choice modal cancel preserves selection.
      await chooseSource(page, "offer");
      await openDialog(page);
      const choiceChecked = await (await gridCheckboxes(page)).evaluateAll(els => els.filter(e => e.checked).length);
      await page.click('[data-testid="promotion-gift-selection-dialog-cancel"]');
      await page.waitForTimeout(700);
      const choiceCountAfterCancel = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      ok("GIFT-FA-choice-cancel-preserves-selection", choiceChecked === 1 && choiceCountAfterCancel === "2 / 20",
        `checkedOffers=${choiceChecked}; countAfterCancel="${choiceCountAfterCancel}"`);

      // Choice sample save blocked.
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const choiceBlocked = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await closeBlocked(page);
      ok("GIFT-FA-choice-sample-save-blocked", choiceBlocked.includes("ذخیره به عنوان مزیت واقعی نیستند"), `blocked="${choiceBlocked.slice(0, 110)}"`);
      await shot(page, "gift-final-fa-choice-after-delete-1440");
      await ctx.close();
    });

    // ================= EN desktop: gift weighted + shipping =================
    await section("en-desktop", async () => {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "en-US" });
      const page = await ctx.newPage();
      watch(page, "en-desktop");
      await openNew(page, "en");
      await openGiftCatalog(page);
      await page.click('[data-testid="benefit-catalog-gift-product"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-product"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(300);
      await openDialog(page);
      const enTea = await selectRowContaining(page, "Tea");
      await confirmDialog(page);
      const enInit = await qtyState(page, 0);
      const en025 = await fillQty(page, 0, "0.25");
      const en25 = await fillQty(page, 0, "2.5");
      const en2555 = await fillQty(page, 0, "2.555");
      ok("GIFT-EN-weighted-precision2-localized-inputs",
        Boolean(enTea) && enInit && enInit.inputmode === "decimal" && !enInit.invalid
          && en025 && en025.value === "0.25" && !en025.invalid
          && en25 && en25.value === "2.5" && !en25.invalid
          && en2555 && en2555.value === "2.555" && en2555.invalid,
        `init=${JSON.stringify(enInit)}; 0.25=${JSON.stringify(en025)}; 2.5=${JSON.stringify(en25)}; 2.555=${JSON.stringify(en2555)}`);
      await shot(page, "gift-final-en-tea-weighted-1440");
      // Whole offer + bundle fractional rejection in EN.
      await openDialog(page);
      await selectRowContaining(page, "Tea", { not: true });
      await confirmDialog(page);
      const enWhole = await fillQty(page, 1, "1.5");
      await chooseSource(page, "bundle");
      await openDialog(page);
      await clickFirstUnchecked(page);
      await page.waitForTimeout(300);
      await confirmDialog(page);
      const enBundle = await fillQty(page, 2, "1.5");
      ok("GIFT-EN-whole-and-bundle-reject-fractions",
        enWhole && enWhole.invalid && enBundle && enBundle.invalid,
        `whole=${JSON.stringify(enWhole)}; bundle=${JSON.stringify(enBundle)}`);
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(350);

      // EN shipping editor.
      await openShippingCatalog(page);
      const wrap = page.locator('[data-testid="promotion-preview-shipping"]');
      const enRadios = await wrap.locator('[role="radiogroup"]').count();
      const enSelects = await wrap.locator('select').count();
      const enInitial = {
        free: await wrap.locator('input[data-testid$="-ship-mode-free"]').isChecked(),
        all: await wrap.locator('input[data-testid$="-ship-method-all"]').isChecked(),
        pctInputs: await wrap.locator('input[data-testid$="-ship-pct"]').count(),
        amtInputs: await wrap.locator('input[data-testid$="-ship-amount"]').count(),
        options: await wrap.locator('[data-testid="shipping-method-options"]').count(),
      };
      await wrap.locator('label:has([data-testid$="-ship-mode-percentage"])').click();
      await page.waitForTimeout(250);
      const enPct = wrap.locator('input[data-testid$="-ship-pct"]');
      const enPctSuffix = await enPct.locator('xpath=following-sibling::span').innerText();
      await enPct.fill("12.5");
      await page.waitForTimeout(250);
      const enPctValid = { value: await enPct.inputValue(), invalid: (await enPct.getAttribute("aria-invalid")) === "true" };
      await enPct.fill("12.345");
      await page.waitForTimeout(250);
      const enPctInvalid = { value: await enPct.inputValue(), invalid: (await enPct.getAttribute("aria-invalid")) === "true" };
      await wrap.locator('label:has([data-testid$="-ship-mode-fixed"])').click();
      await page.waitForTimeout(250);
      const enAmt = wrap.locator('input[data-testid$="-ship-amount"]');
      const enAmtSuffix = await enAmt.locator('xpath=following-sibling::span').innerText();
      await enAmt.fill("200000");
      await page.waitForTimeout(250);
      const enAmtValid = { value: norm(await enAmt.inputValue()), invalid: (await enAmt.getAttribute("aria-invalid")) === "true" };
      await wrap.locator('label:has([data-testid$="-ship-method-selected"])').click();
      await page.waitForTimeout(300);
      const enMethodLabels = (await wrap.locator('[data-testid="shipping-method-options"] label').allInnerTexts()).map(norm);
      const enMethodNote = norm(await wrap.locator('[data-testid="shipping-method-options"] p').innerText());
      const enNonCheckboxInputs = await wrap.locator('[data-testid="shipping-method-options"] input:not([type="checkbox"])').count();
      await wrap.locator('[data-testid="shipping-method-options"] input[type="checkbox"]').nth(2).check();
      await page.waitForTimeout(200);
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForTimeout(500);
      const enBlocked = await page.locator('[data-testid="benefit-save-blocked"]').count();
      const enSaved = await page.locator('[data-testid^="benefit-row-"]').count();
      ok("SHIPPING-EN-segmented-controls-modes-methods-localized-save",
        enRadios === 2 && enSelects === 0 && enInitial.free && enInitial.all && enInitial.pctInputs === 0 && enInitial.amtInputs === 0 && enInitial.options === 0
          && norm(enPctSuffix) === "%" && enPctValid.value === "12.5" && !enPctValid.invalid && enPctInvalid.value === "12.345" && enPctInvalid.invalid
          && norm(enAmtSuffix).length > 0 && enMethodLabels.join("|") === "Express post|Standard post|Pickup"
          && enMethodNote === "Sample shipping methods for design preview." && enNonCheckboxInputs === 0
          && enAmtValid.value === "200000" && !enAmtValid.invalid
          && enBlocked === 0 && enSaved === 1,
        `radios=${enRadios}; selects=${enSelects}; init=${JSON.stringify(enInitial)}; pctSuffix="${enPctSuffix}"; pctValid=${JSON.stringify(enPctValid)}; pctInvalid=${JSON.stringify(enPctInvalid)}; amtSuffix="${enAmtSuffix}"; amtValid=${JSON.stringify(enAmtValid)}; labels=${enMethodLabels.join("|")}; note="${enMethodNote}"; nonCheckbox=${enNonCheckboxInputs}; blocked=${enBlocked}; saved=${enSaved}`);
      await shot(page, "shipping-en-fixed-selected-1440");
      await ctx.close();
    });

    // ================= RU desktop: gift weighted + shipping =================
    await section("ru-desktop", async () => {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "ru-RU" });
      const page = await ctx.newPage();
      watch(page, "ru-desktop");
      await openNew(page, "ru");
      await openGiftCatalog(page);
      await page.click('[data-testid="benefit-catalog-gift-product"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-product"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(300);
      await openDialog(page);
      const ruTea = await selectRowContaining(page, "Чай");
      await confirmDialog(page);
      const ruInit = await qtyState(page, 0);
      const ru025 = await fillQty(page, 0, "0,25");
      const ru25 = await fillQty(page, 0, "2,5");
      const ruBad = await fillQty(page, 0, "2,555");
      ok("GIFT-RU-weighted-precision2-localized-inputs",
        Boolean(ruTea) && ruInit && ruInit.inputmode === "decimal" && !ruInit.invalid
          && ru025 && ru025.value === "0,25" && !ru025.invalid
          && ru25 && ru25.value === "2,5" && !ru25.invalid
          && ruBad && ruBad.value === "2,555" && ruBad.invalid,
        `init=${JSON.stringify(ruInit)}; 0,25=${JSON.stringify(ru025)}; 2,5=${JSON.stringify(ru25)}; 2,555=${JSON.stringify(ruBad)}`);
      await shot(page, "gift-final-ru-tea-weighted-1440");
      await openDialog(page);
      await selectRowContaining(page, "Чай", { not: true });
      await confirmDialog(page);
      const ruWhole = await fillQty(page, 1, "1,5");
      await chooseSource(page, "bundle");
      await openDialog(page);
      await clickFirstUnchecked(page);
      await page.waitForTimeout(300);
      await confirmDialog(page);
      const ruBundle = await fillQty(page, 2, "1,5");
      ok("GIFT-RU-whole-and-bundle-reject-fractions", ruWhole && ruWhole.invalid && ruBundle && ruBundle.invalid,
        `whole=${JSON.stringify(ruWhole)}; bundle=${JSON.stringify(ruBundle)}`);
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(350);

      await openShippingCatalog(page);
      const wrap = page.locator('[data-testid="promotion-preview-shipping"]');
      const ruRadios = await wrap.locator('[role="radiogroup"]').count();
      const ruSelects = await wrap.locator('select').count();
      const ruFree = await wrap.locator('input[data-testid$="-ship-mode-free"]').isChecked();
      const ruAll = await wrap.locator('input[data-testid$="-ship-method-all"]').isChecked();
      await wrap.locator('label:has([data-testid$="-ship-mode-percentage"])').click();
      await page.waitForTimeout(250);
      const ruPct = wrap.locator('input[data-testid$="-ship-pct"]');
      const ruPctSuffix = norm(await ruPct.locator('xpath=following-sibling::span').innerText());
      await ruPct.fill("12,5");
      await page.waitForTimeout(250);
      const ruPctValid = { value: await ruPct.inputValue(), invalid: (await ruPct.getAttribute("aria-invalid")) === "true" };
      await ruPct.fill("12,345");
      await page.waitForTimeout(250);
      const ruPctInvalid = { value: await ruPct.inputValue(), invalid: (await ruPct.getAttribute("aria-invalid")) === "true" };
      await wrap.locator('label:has([data-testid$="-ship-mode-fixed"])').click();
      await page.waitForTimeout(250);
      const ruAmtSuffix = norm(await wrap.locator('input[data-testid$="-ship-amount"]').locator('xpath=following-sibling::span').innerText());
      const ruAmt = wrap.locator('input[data-testid$="-ship-amount"]');
      await ruAmt.fill("200000");
      await page.waitForTimeout(250);
      const ruAmtValid = { value: norm(await ruAmt.inputValue()), invalid: (await ruAmt.getAttribute("aria-invalid")) === "true" };
      await wrap.locator('label:has([data-testid$="-ship-method-selected"])').click();
      await page.waitForTimeout(300);
      const ruMethodLabels = (await wrap.locator('[data-testid="shipping-method-options"] label').allInnerTexts()).map(norm);
      const ruMethodNote = norm(await wrap.locator('[data-testid="shipping-method-options"] p').innerText());
      await wrap.locator('[data-testid="shipping-method-options"] input[type="checkbox"]').nth(0).check();
      await page.waitForTimeout(200);
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForTimeout(500);
      const ruBlocked = await page.locator('[data-testid="benefit-save-blocked"]').count();
      const ruSaved = await page.locator('[data-testid^="benefit-row-"]').count();
      ok("SHIPPING-RU-segmented-controls-modes-methods-localized-save",
        ruRadios === 2 && ruSelects === 0 && ruFree && ruAll
          && ruPctSuffix === "%" && ruPctValid.value === "12,5" && !ruPctValid.invalid
          && ruPctInvalid.value === "12,345" && ruPctInvalid.invalid && ruAmtSuffix.length > 0
          && ruMethodLabels.join("|") === "Экспресс-почта|Обычная почта|Самовывоз"
          && ruMethodNote === "Пример способов доставки для предпросмотра."
          && ruAmtValid.value.replace(/\s/g, "") === "200000" && !ruAmtValid.invalid
          && ruBlocked === 0 && ruSaved === 1,
        `radios=${ruRadios}; selects=${ruSelects}; free=${ruFree}; all=${ruAll}; pctSuffix="${ruPctSuffix}"; pctValid=${JSON.stringify(ruPctValid)}; pctInvalid=${JSON.stringify(ruPctInvalid)}; amtSuffix="${ruAmtSuffix}"; amtValid=${JSON.stringify(ruAmtValid)}; labels=${ruMethodLabels.join("|")}; note="${ruMethodNote}"; blocked=${ruBlocked}; saved=${ruSaved}`);
      await shot(page, "shipping-ru-fixed-selected-1440");
      await ctx.close();
    });

    // ================= FA desktop: shipping financial-editor controls, all 3 modes =================
    await section("fa-shipping", async () => {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      watch(page, "fa-shipping");
      await openNew(page, "fa");
      await openShippingCatalog(page);
      const wrap = page.locator('[data-testid="promotion-preview-shipping"]');
      const radios = await wrap.locator('[role="radiogroup"]').count();
      const selects = await wrap.locator('select').count();
      const freeChecked = await wrap.locator('input[data-testid$="-ship-mode-free"]').isChecked();
      const allChecked = await wrap.locator('input[data-testid$="-ship-method-all"]').isChecked();
      const noInputs = (await wrap.locator('input[data-testid$="-ship-pct"]').count()) === 0 && (await wrap.locator('input[data-testid$="-ship-amount"]').count()) === 0;
      const noOptions = (await wrap.locator('[data-testid="shipping-method-options"]').count()) === 0;
      const legendTexts = (await wrap.locator('legend').allInnerTexts()).map(norm);
      const radioLabels = (await wrap.locator('[role="radiogroup"] label').allInnerTexts()).map(norm);
      const bodyBox = await page.locator('[data-testid="benefit-editor-body"]').boundingBox();
      const wrapBox = await wrap.boundingBox();
      const footerBtns = await page.locator('[data-testid="benefit-editor-save"], [data-testid="benefit-editor-cancel"]').count();
      const extraCards = await page.locator('[data-testid="benefit-inline-workspace"] [data-testid="benefit-catalog"]').count();
      ok("SHIPPING-FA-two-segmented-groups-default-free-all-full-width",
        radios === 2 && selects === 0 && freeChecked && allChecked && noInputs && noOptions
          && legendTexts.join("|") === norm("نوع تخفیف|روش‌های ارسال مشمول تخفیف")
          && radioLabels.join("|") === norm("ارسال رایگان|تخفیف درصدی|تخفیف مبلغی|همه روش‌های ارسال مجاز|روش‌های انتخابی")
          && bodyBox && wrapBox && Math.abs(bodyBox.width - wrapBox.width) <= 2 && footerBtns === 2 && extraCards === 0,
        `radios=${radios}; selects=${selects}; free=${freeChecked}; all=${allChecked}; noInputs=${noInputs}; noOptions=${noOptions}; legends=${legendTexts.join("|")}; labels=${radioLabels.join("|")}; widths=${bodyBox?.width}/${wrapBox?.width}; footer=${footerBtns}; extraCards=${extraCards}`);

      // Percentage mode: localized percent input, 2-decimal cap, invalid raw retained, blocked save, mode switch clears error.
      await wrap.locator('label:has([data-testid$="-ship-mode-percentage"])').click();
      await page.waitForTimeout(300);
      const pct = wrap.locator('input[data-testid$="-ship-pct"]');
      const pctSuffix = pct.locator('xpath=following-sibling::span');
      const pctSuffixText = norm(await pctSuffix.innerText());
      const pctSuffixTitle = await pctSuffix.getAttribute("title");
      const amtAbsentInPct = await wrap.locator('input[data-testid$="-ship-amount"]').count();
      await pct.fill("12.345");
      await page.waitForTimeout(300);
      const pctRawInvalid = { value: await pct.inputValue(), invalid: (await pct.getAttribute("aria-invalid")) === "true" };
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const blockedMoney = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await shot(page, "shipping-fa-percentage-invalid-blocked-1440");
      await closeBlocked(page);
      const pctAfterBlocked = { value: await pct.inputValue(), invalid: (await pct.getAttribute("aria-invalid")) === "true" };
      await pct.fill("101");
      await page.waitForTimeout(300);
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const blockedOver100 = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await closeBlocked(page);
      // Switching mode clears irrelevant error; free+all saves.
      await wrap.locator('label:has([data-testid$="-ship-mode-free"])').click();
      await page.waitForTimeout(350);
      const pctGone = await wrap.locator('input[data-testid$="-ship-pct"]').count();
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForTimeout(550);
      const blockedAfterSwitch = await page.locator('[data-testid="benefit-save-blocked"]').count();
      const rows1 = await page.locator('[data-testid^="benefit-row-"]').allInnerTexts();
      ok("SHIPPING-FA-percentage-invalid-blocked-mode-switch-clears-save",
        pctSuffixText === "%" && pctSuffixTitle === "%" && amtAbsentInPct === 0
          && pctRawInvalid.value === "12.345" && pctRawInvalid.invalid
          && blockedMoney.includes("مبلغ واردشده معتبر نیست؛ پیش از ادامه آن را اصلاح کنید.")
          && pctAfterBlocked.value === "12.345" && pctAfterBlocked.invalid
          && blockedOver100.includes("مبلغ واردشده معتبر نیست؛ پیش از ادامه آن را اصلاح کنید.")
          && pctGone === 0 && blockedAfterSwitch === 0 && rows1.length === 1 && norm(rows1[0]).includes("رایگان"),
        `suffix="${pctSuffixText}/${pctSuffixTitle}"; amtAbsent=${amtAbsentInPct}; invalid=${JSON.stringify(pctRawInvalid)}; blockedMoney="${blockedMoney}"; afterBlocked=${JSON.stringify(pctAfterBlocked)}; blockedOver100="${blockedOver100}"; pctGone=${pctGone}; blockedAfterSwitch=${blockedAfterSwitch}; rows=${rows1.length}:${norm(rows1[0] || "").slice(0, 80)}`);

      // Fixed mode: currency suffix, fractional amount invalid, selected-empty blocked, all clears selected, selected saves.
      await openShippingCatalog(page);
      const wrap2 = page.locator('[data-testid="promotion-preview-shipping"]');
      await wrap2.locator('label:has([data-testid$="-ship-mode-fixed"])').click();
      await page.waitForTimeout(300);
      const amt = wrap2.locator('input[data-testid$="-ship-amount"]');
      const amtSuffix = amt.locator('xpath=following-sibling::span');
      const amtSuffixText = norm(await amtSuffix.innerText());
      const amtSuffixTitle = await amtSuffix.getAttribute("title");
      const pctAbsentInFixed = await wrap2.locator('input[data-testid$="-ship-pct"]').count();
      await amt.fill("1.5");
      await page.waitForTimeout(300);
      const amtRawInvalid = { value: await amt.inputValue(), invalid: (await amt.getAttribute("aria-invalid")) === "true" };
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const fixedBlockedMoney = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await closeBlocked(page);
      await amt.fill("۲۰۰۰۰۰");
      await page.waitForTimeout(300);
      const amtValid = { value: await amt.inputValue(), invalid: (await amt.getAttribute("aria-invalid")) === "true" };
      // Selected empty blocks.
      await wrap2.locator('label:has([data-testid$="-ship-method-selected"])').click();
      await page.waitForTimeout(300);
      const methodOptions = wrap2.locator('[data-testid="shipping-method-options"]');
      const methodLabels = (await methodOptions.locator('label').allInnerTexts()).map(norm);
      const methodNote = norm(await methodOptions.locator('p').innerText());
      const extraInputs = await methodOptions.locator('input:not([type="checkbox"])').count();
      const initialChecked = await methodOptions.locator('input[type="checkbox"]').evaluateAll(els => els.filter(e => e.checked).length);
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const emptySelectedBlocked = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await closeBlocked(page);
      // Select methods, switch all clears them, switch back selected shows none checked.
      await methodOptions.locator('input[type="checkbox"]').nth(0).check();
      await methodOptions.locator('input[type="checkbox"]').nth(1).check();
      await page.waitForTimeout(250);
      const checkedTwo = await methodOptions.locator('input[type="checkbox"]').evaluateAll(els => els.filter(e => e.checked).length);
      await wrap2.locator('label:has([data-testid$="-ship-method-all"])').click();
      await page.waitForTimeout(300);
      const optionsGoneInAll = await wrap2.locator('[data-testid="shipping-method-options"]').count();
      await wrap2.locator('label:has([data-testid$="-ship-method-selected"])').click();
      await page.waitForTimeout(300);
      const checkedAfterAll = await wrap2.locator('[data-testid="shipping-method-options"] input[type="checkbox"]').evaluateAll(els => els.filter(e => e.checked).length);
      // Select pickup and save fixed + selected.
      await wrap2.locator('[data-testid="shipping-method-options"] input[type="checkbox"]').nth(2).check();
      await page.waitForTimeout(250);
      await shot(page, "shipping-fa-fixed-selected-1440");
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForTimeout(550);
      const rows2 = await page.locator('[data-testid^="benefit-row-"]').allInnerTexts();
      ok("SHIPPING-FA-fixed-currency-invalid-empty-selected-all-clears-selected-saves",
        amtSuffixText.length > 0 && amtSuffixTitle === amtSuffixText && pctAbsentInFixed === 0
          && amtRawInvalid.value === "1.5" && amtRawInvalid.invalid
          && fixedBlockedMoney.includes("مبلغ واردشده معتبر نیست؛ پیش از ادامه آن را اصلاح کنید.")
          && norm(amtValid.value) === "200000" && !amtValid.invalid
          && methodLabels.join("|") === norm("پست پیشتاز|پست عادی|تحویل حضوری") && methodNote === norm("روش‌های ارسال نمونه برای پیش‌نمایش طراحی.")
          && extraInputs === 0 && initialChecked === 0
          && emptySelectedBlocked.includes("پیش از ذخیره، موارد ناقص همین مزیت را کامل کنید.")
          && checkedTwo === 2 && optionsGoneInAll === 0 && checkedAfterAll === 0
          && rows2.length === 2 && norm(rows2[1]).includes("200000") && norm(rows2[1]).includes("ریال"),
        `amtSuffix="${amtSuffixText}/${amtSuffixTitle}"; pctAbsent=${pctAbsentInFixed}; amtInvalid=${JSON.stringify(amtRawInvalid)}; fixedBlocked="${fixedBlockedMoney}"; amtValid=${JSON.stringify(amtValid)}; labels=${methodLabels.join("|")}; note="${methodNote}"; extraInputs=${extraInputs}; initialChecked=${initialChecked}; emptyBlocked="${emptySelectedBlocked}"; checkedTwo=${checkedTwo}; optionsGoneInAll=${optionsGoneInAll}; checkedAfterAll=${checkedAfterAll}; rows=${rows2.length}:${norm(rows2[1] || "").slice(0, 90)}`);

      // Percentage mode valid localized input saves; zero rate blocked.
      await openShippingCatalog(page);
      const wrap3 = page.locator('[data-testid="promotion-preview-shipping"]');
      await wrap3.locator('label:has([data-testid$="-ship-mode-percentage"])').click();
      await page.waitForTimeout(300);
      const pct3 = wrap3.locator('input[data-testid$="-ship-pct"]');
      await pct3.fill("0");
      await page.waitForTimeout(250);
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const zeroBlocked = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await closeBlocked(page);
      await pct3.fill("۱۲٫۵");
      await page.waitForTimeout(300);
      const pct3Valid = { value: await pct3.inputValue(), invalid: (await pct3.getAttribute("aria-invalid")) === "true" };
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForTimeout(550);
      const rows3 = await page.locator('[data-testid^="benefit-row-"]').allInnerTexts();
      ok("SHIPPING-FA-percentage-localized-valid-zero-blocked-save",
        zeroBlocked.includes("پیش از ذخیره، موارد ناقص همین مزیت را کامل کنید.")
          && pct3Valid.value === "۱۲٫۵" && !pct3Valid.invalid
          && rows3.length === 3 && norm(rows3[2]).includes("12.5%"),
        `zeroBlocked="${zeroBlocked}"; pct=${JSON.stringify(pct3Valid)}; rows=${rows3.length}:${norm(rows3[2] || "").slice(0, 90)}`);
      await shot(page, "shipping-fa-three-modes-saved-1440");
      await ctx.close();
    });

    // ================= FA desktop: existing selected shipping identities on duplicated fixture =================
    await section("fa-shipping-existing", async () => {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      watch(page, "fa-shipping-existing");
      await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
      await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
      const dup = page.locator('.ag-row:has([data-testid="promotion-preview-select-campaign-free-shipping"]) [data-testid="app-grid-action-duplicate"]');
      await dup.click();
      await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 15000 });
      await page.click('[data-testid="promotion-preview-nav-rewards"]');
      await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
      await page.locator('[data-testid^="benefit-edit-"]').first().click();
      await page.waitForSelector('[data-testid="benefit-editor-shipping"]');
      await page.waitForSelector('[data-testid="promotion-preview-shipping"]');
      await page.waitForTimeout(300);
      const wrap = page.locator('[data-testid="promotion-preview-shipping"]');
      const init = {
        selected: await wrap.locator('input[data-testid$="-ship-method-selected"]').isChecked(),
        all: await wrap.locator('input[data-testid$="-ship-method-all"]').isChecked(),
        free: await wrap.locator('input[data-testid$="-ship-mode-free"]').isChecked(),
      };
      const methodState = async () => wrap.locator('[data-testid="shipping-method-options"] label').evaluateAll(els => els.map(el => ({ label: el.innerText.trim(), checked: el.querySelector('input').checked })));
      const m0 = await methodState();
      await wrap.locator('label:has([data-testid$="-ship-mode-percentage"])').click();
      await page.waitForTimeout(250);
      const m1 = await methodState();
      await wrap.locator('label:has([data-testid$="-ship-mode-free"])').click();
      await page.waitForTimeout(250);
      const m2 = await methodState();
      await shot(page, "shipping-fa-existing-selected-identities-1440");
      const expressed = (m) => m.map(x => x.label + (x.checked ? ":1" : ":0")).join("|");
      ok("SHIPPING-FA-existing-selected-identities-preserved",
        init.selected && !init.all && init.free
          && expressed(m0) === "پست پیشتاز:1|پست عادی:1|تحویل حضوری:0"
          && expressed(m1) === expressed(m0) && expressed(m2) === expressed(m0),
        `init=${JSON.stringify(init)}; m0=${expressed(m0)}; m1=${expressed(m1)}; m2=${expressed(m2)}`);
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(300);
      await ctx.close();
    });

    // ================= Mobile 390 FA: shipping editor =================
    await section("fa-mobile-shipping", async () => {
      const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      watch(page, "fa-mobile-shipping");
      await openNew(page, "fa");
      await openShippingCatalog(page);
      const wrap = page.locator('[data-testid="promotion-preview-shipping"]');
      await wrap.locator('label:has([data-testid$="-ship-method-selected"])').click();
      await page.waitForTimeout(350);
      const overflow = await page.evaluate(() => ({ sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth }));
      const wrapBox = await wrap.boundingBox();
      const radiosVisible = await wrap.locator('[role="radiogroup"]').evaluateAll(els => els.every(el => el.getBoundingClientRect().width > 0));
      const checkboxesVisible = await wrap.locator('[data-testid="shipping-method-options"] input[type="checkbox"]').count();
      ok("SHIPPING-FA-mobile-390-no-horizontal-overflow",
        overflow.sw <= overflow.cw + 1 && wrapBox && wrapBox.width <= 390 && radiosVisible && checkboxesVisible === 3,
        `doc=${overflow.sw}/${overflow.cw}; wrap=${JSON.stringify(wrapBox)}; radiosVisible=${radiosVisible}; checkboxes=${checkboxesVisible}`);
      await shot(page, "shipping-fa-mobile-390");
      await ctx.close();
    });
  } catch (error) {
    consoleErrors.push("script:" + (error && error.stack ? error.stack : String(error)));
  } finally {
    await browser.close();
  }
  evidence.finishedAt = new Date().toISOString();
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.notes = notes;
  evidence.passed = checks.filter(c => c.pass).length;
  evidence.failed = checks.filter(c => !c.pass).length;
  fs.writeFileSync(path.join(outDir, "gift-shipping-browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log(`SUMMARY ${evidence.passed}/${checks.length} passed; consoleErrors=${consoleErrors.length}`);
  if (consoleErrors.length) console.log(consoleErrors.join("\n"));
  if (evidence.failed > 0) process.exitCode = 1;
})();

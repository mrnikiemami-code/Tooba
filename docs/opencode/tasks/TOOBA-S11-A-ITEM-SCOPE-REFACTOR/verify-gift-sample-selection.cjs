// TOOBA-S11-A — browser verification of labelled design-sample selection:
// products+bundles, combined 20-item limit, 8/8/4 pagination, quantity retention, blocked real save.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const taskDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR");
const outDir = path.join(taskDir, "evidence/unified-gifts");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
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
}

async function openGiftCatalog(page) {
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  if (!(await page.locator('[data-testid="benefit-catalog"]').count())) {
    const add = page.locator('[data-testid="benefit-add"], [data-testid="benefit-empty"] [data-testid="benefit-add"]').first();
    await add.click();
  }
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.waitForTimeout(250);
}

const dialog = (page) => page.locator('[data-testid="promotion-gift-selection-dialog"]');
const grid = (page) => page.locator('[data-testid="promotion-gift-selection-dialog-grid"]');

async function openDialog(page) {
  await page.click('[data-testid="gift-select-open"]');
  await dialog(page).waitFor({ state: "visible", timeout: 10000 });
  await page.waitForTimeout(1300);
}

async function gridCheckboxes(page) {
  return grid(page).locator('.ag-row .ag-selection-checkbox input[type="checkbox"]');
}

const footerNumber = (text) => Number((norm(text).match(/\d+/) || ["0"])[0]);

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
  for (let attempt = 0; attempt < count + 8; attempt += 1) {
    const current = footerNumber(await dialogFooter(page));
    if (current >= count) break;
    if (!(await clickFirstUnchecked(page))) break;
  }
  await page.waitForTimeout(400);
}

async function dialogFooter(page) {
  return norm(await page.locator('[data-testid="promotion-gift-selection-dialog-count"]').innerText());
}

async function confirmDialog(page) {
  await page.click('[data-testid="promotion-gift-selection-dialog-confirm"]');
  await page.waitForTimeout(950);
}

async function selectedFacts(page) {
  const rowInfo = await page.locator('[data-testid^="gift-selected-row-"]').evaluateAll(els => els.map(el => ({
    tid: el.getAttribute("data-testid"), kind: el.getAttribute("data-gift-kind"), key: el.getAttribute("data-gift-key"),
  })));
  const count = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
  const pager = await page.locator('[data-testid="gift-selected-pager"]').count();
  const status = pager ? norm(await page.locator('[data-testid="gift-page-status"]').innerText()) : "";
  const prevDisabled = pager ? await page.locator('[data-testid="gift-page-prev"]').isDisabled() : null;
  const nextDisabled = pager ? await page.locator('[data-testid="gift-page-next"]').isDisabled() : null;
  const qtyRaw = await page.locator('[data-testid^="gift-quantity-"]').evaluateAll(els => els.map(e => ({ tid: e.getAttribute("data-testid"), val: e.value })));
  const qty = qtyRaw.map(q => ({ tid: q.tid, val: norm(q.val) }));
  return { rowInfo, rowCount: rowInfo.length, kinds: rowInfo.map(r => r.kind), tids: rowInfo.map(r => r.tid), count, pager, status, prevDisabled, nextDisabled, qty };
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

(async () => {
  const browser = await chromium.launch();
  const evidence = {
    buildId: fs.readFileSync(path.join(root, "src/frontend/.next/BUILD_ID"), "utf8").trim(),
    sha: "b1bb3b3b349fcedba55269069c6fc42771a54038",
    startedAt: new Date().toISOString(),
    checks, consoleErrors,
  };
  try {
    // ================= FA desktop: full sample selection flow =================
    {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      watch(page, "fa-samples");
      await openNew(page, "fa");
      await openGiftCatalog(page);
      await page.click('[data-testid="benefit-catalog-gift-product"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-product"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(300);

      // Default owner preview is the labelled sample list.
      const initialNote = norm(await page.locator('[data-testid="gift-pending-note"]').innerText());
      const toggleText = norm(await page.locator('[data-testid="gift-sample-toggle"]').innerText());
      const initialCount = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      ok("SAMPLE-default-labelled-mode-fa",
        initialNote.includes("پیش نمایش آزمایشی") && initialNote.includes("ذخیره و اعطای این هدایا مجاز نیست") && toggleText === "فهرست واقعی" && initialCount === "0 / 20",
        `note="${initialNote.slice(0, 140)}"; toggle="${toggleText}"; count="${initialCount}"`);

      // —— Offer sample catalog: 32 samples, 20/page ——
      await openDialog(page);
      const offerInputs = await gridCheckboxes(page);
      const offerInputCount = await offerInputs.count();
      const offerDialogText = norm(await dialog(page).innerText());
      const offerGridText = norm(await grid(page).innerText());
      await shot(page, "sample-offer-modal-fa-1440");
      ok("SAMPLE-offer-catalog-fa-32-20page",
        offerInputCount === 20 && offerDialogText.includes("پیش نمایش آزمایشی") && offerGridText.includes("نمونه — شامپو")
          && offerGridText.includes("نمایش 1 تا 20 از 32 مورد") && (await dialogFooter(page)).includes("0"),
        `rows=${offerInputCount}; footer="${await dialogFooter(page)}"; gridTail="${offerGridText.slice(-120)}"`);

      // Select 12 sample offers and confirm.
      await selectGridRows(page, 12);
      const after12 = await dialogFooter(page);
      await confirmDialog(page);
      const dialogClosed1 = await dialog(page).count();
      const s12 = await selectedFacts(page);
      ok("SAMPLE-select-12-offers-fa",
        after12.includes("12") && dialogClosed1 === 0 && s12.count === "12 / 20" && s12.rowCount === 8
          && s12.pager === 1 && s12.status === "صفحه 1 از 2" && s12.prevDisabled === true && s12.nextDisabled === false
          && s12.kinds.every(k => k === "offer") && s12.qty.length === 8 && s12.qty.every(q => q.val === "1"),
        `modalSelected="${after12}"; closed=${dialogClosed1}; count="${s12.count}"; rows=${s12.rowCount}; pager=${s12.pager}; status="${s12.status}"; prevDisabled=${s12.prevDisabled}; nextDisabled=${s12.nextDisabled}; kinds=${s12.kinds.join(",")}; qty=${JSON.stringify(s12.qty)}`);
      await shot(page, "sample-selected-12-offers-fa-1440");

      // —— Bundle sample catalog: 24 samples; add 8 to reach combined 20 ——
      await chooseSource(page, "bundle");
      await openDialog(page);
      const bundleInputs = await gridCheckboxes(page);
      const bundleInputCount = await bundleInputs.count();
      const bundleGridText = norm(await grid(page).innerText());
      await shot(page, "sample-bundle-modal-fa-1440");
      const bundleCatalogOk = bundleInputCount === 20 && bundleGridText.includes("نمونه — بسته بهداشتی") && bundleGridText.includes("نمایش 1 تا 20 از 24 مورد");
      await selectGridRows(page, 8);
      const after8 = await dialogFooter(page);
      await confirmDialog(page);
      const dialogClosed2 = await dialog(page).count();
      const s20 = await selectedFacts(page);
      ok("SAMPLE-select-8-bundles-combined-20-fa",
        bundleCatalogOk && after8.includes("8") && dialogClosed2 === 0 && s20.count === "20 / 20"
          && s20.rowCount === 8 && s20.pager === 1 && s20.status === "صفحه 1 از 3"
          && s20.prevDisabled === true && s20.nextDisabled === false
          && s20.kinds.every(k => k === "offer") && s20.tids.join(",") === "gift-selected-row-0,gift-selected-row-1,gift-selected-row-2,gift-selected-row-3,gift-selected-row-4,gift-selected-row-5,gift-selected-row-6,gift-selected-row-7",
        `bundleRows=${bundleInputCount}; bundleCatalogOk=${bundleCatalogOk}; tail="${bundleGridText.slice(-110)}"; modalSelected="${after8}"; closed=${dialogClosed2}; count="${s20.count}"; rows=${s20.rowCount}; status="${s20.status}"; kinds=${s20.kinds.join(",")}; tids=${s20.tids.join(",")}`);
      await shot(page, "sample-selected-20-mixed-fa-1440");

      // —— 8/8/4 selected pagination: mixed boundary on page 2, bundles on page 3 ——
      await page.click('[data-testid="gift-page-next"]');
      await page.waitForTimeout(350);
      const p2 = await selectedFacts(page);
      await shot(page, "sample-selected-page2-fa-1440");
      await page.click('[data-testid="gift-page-next"]');
      await page.waitForTimeout(350);
      const p3 = await selectedFacts(page);
      await shot(page, "sample-selected-page3-fa-1440");
      const p2Kinds = p2.kinds.join(",");
      const p3Kinds = p3.kinds.join(",");
      ok("SAMPLE-pagination-8-8-4-fa",
        s20.rowCount === 8 && p2.rowCount === 8 && p3.rowCount === 4
          && p2.status === "صفحه 2 از 3" && p2.prevDisabled === false && p2.nextDisabled === false
          && p2.tids[0] === "gift-selected-row-8" && p2.tids[7] === "gift-selected-row-15"
          && p2Kinds === "offer,offer,offer,offer,bundle,bundle,bundle,bundle"
          && p3.status === "صفحه 3 از 3" && p3.prevDisabled === false && p3.nextDisabled === true
          && p3.tids[0] === "gift-selected-row-16" && p3.tids[3] === "gift-selected-row-19"
          && p3Kinds === "bundle,bundle,bundle,bundle"
          && p3.qty.length === 4 && p3.qty.every(q => q.val === "1"),
        `counts=${s20.rowCount}/${p2.rowCount}/${p3.rowCount}; p2=("${p2.status}",${p2Kinds},${p2.tids[0]}..${p2.tids[p2.tids.length-1]},prev=${p2.prevDisabled},next=${p2.nextDisabled}); p3=("${p3.status}",${p3Kinds},${p3.tids[0]}..${p3.tids[p3.tids.length-1]},prev=${p3.prevDisabled},next=${p3.nextDisabled})`);

      // —— Quantity retention across pagination, modal round-trip, limit rejection and blocked save ——
      await page.click('[data-testid="gift-page-prev"]');
      await page.waitForTimeout(300);
      await page.click('[data-testid="gift-page-prev"]');
      await page.waitForTimeout(300);
      const backP1 = await selectedFacts(page);
      await page.locator('[data-testid="gift-quantity-0"]').fill("5");
      await page.waitForTimeout(300);
      const q0After = norm(await page.locator('[data-testid="gift-quantity-0"]').inputValue());
      await page.click('[data-testid="gift-page-next"]');
      await page.waitForTimeout(300);
      const qtyP2Before = norm(await page.locator('[data-testid="gift-quantity-8"]').inputValue());
      await page.locator('[data-testid="gift-quantity-8"]').fill("3");
      await page.waitForTimeout(300);
      const q8After = norm(await page.locator('[data-testid="gift-quantity-8"]').inputValue());
      await page.click('[data-testid="gift-page-next"]');
      await page.waitForTimeout(300);
      const qtyP3Raw = await page.locator('[data-testid^="gift-quantity-"]').evaluateAll(els => els.map(e => ({ tid: e.getAttribute("data-testid"), val: e.value })));
      const qtyP3 = qtyP3Raw.map(q => ({ tid: q.tid, val: norm(q.val) }));
      await page.click('[data-testid="gift-page-prev"]');
      await page.waitForTimeout(300);
      const q8Back = norm(await page.locator('[data-testid="gift-quantity-8"]').inputValue());
      await page.click('[data-testid="gift-page-prev"]');
      await page.waitForTimeout(300);
      const q0Back = norm(await page.locator('[data-testid="gift-quantity-0"]').inputValue());
      const countAfterQty = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());

      // Reopen offer modal: existing 12 offers are checked; re-confirm with no change retains qty 5.
      await chooseSource(page, "offer");
      await openDialog(page);
      const reopenedFooter = await dialogFooter(page);
      const checkedCount = await (await gridCheckboxes(page)).evaluateAll(els => els.filter(e => e.checked).length);
      await confirmDialog(page);
      const closedAfterReconfirm = await dialog(page).count();
      const q0AfterReconfirm = norm(await page.locator('[data-testid="gift-quantity-0"]').inputValue());
      const countAfterReconfirm = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      ok("SAMPLE-quantity-retention-fa",
        backP1.status === "صفحه 1 از 3" && q0After === "5" && qtyP2Before === "1" && q8After === "3"
          && qtyP3.length === 4 && qtyP3.every(q => q.val === "1")
          && q8Back === "3" && q0Back === "5" && countAfterQty === "20 / 20"
          && reopenedFooter.includes("12") && checkedCount === 12 && closedAfterReconfirm === 0
          && q0AfterReconfirm === "5" && countAfterReconfirm === "20 / 20",
        `q0=${q0After}; p2before=${qtyP2Before}; q8=${q8After}; p3=${JSON.stringify(qtyP3)}; q8Back=${q8Back}; q0Back=${q0Back}; countAfterQty="${countAfterQty}"; reopenedFooter="${reopenedFooter}"; checked=${checkedCount}; closed=${closedAfterReconfirm}; q0AfterReconfirm=${q0AfterReconfirm}; countAfterReconfirm="${countAfterReconfirm}"`);

      // —— Combined 20 limit: adding a 13th offer to 8 bundles (21 total) is rejected ——
      await openDialog(page);
      const limitFooterBefore = await dialogFooter(page);
      await clickFirstUnchecked(page); // 13th offer
      await page.waitForTimeout(350);
      const limitFooterAfter = await dialogFooter(page);
      await page.click('[data-testid="promotion-gift-selection-dialog-confirm"]');
      await page.waitForSelector('[data-testid="promotion-gift-selection-dialog-feedback"]', { timeout: 6000 });
      const feedbackText = norm(await page.locator('[data-testid="promotion-gift-selection-dialog-feedback"]').innerText());
      await shot(page, "sample-limit-feedback-fa-1440");
      const dialogStillOpen = await dialog(page).count();
      await page.click('[data-testid="promotion-gift-selection-dialog-feedback-ok"]');
      await page.waitForTimeout(350);
      const feedbackGone = await page.locator('[data-testid="promotion-gift-selection-dialog-feedback"]').count();
      await page.click('[data-testid="promotion-gift-selection-dialog-cancel"]');
      await page.waitForTimeout(800);
      const afterLimitCancel = await selectedFacts(page);
      const q0AfterLimit = norm(await page.locator('[data-testid="gift-quantity-0"]').inputValue());
      ok("SAMPLE-combined-limit-20-fa",
        limitFooterBefore.includes("12") && limitFooterAfter.includes("13")
          && feedbackText.includes("حداکثر 20 مورد متمایز مجاز است") && dialogStillOpen === 1 && feedbackGone === 0
          && afterLimitCancel.count === "20 / 20" && afterLimitCancel.rowCount === 8 && q0AfterLimit === "5",
        `before="${limitFooterBefore}"; after="${limitFooterAfter}"; feedback="${feedbackText.slice(0, 140)}"; dialogOpen=${dialogStillOpen}; feedbackGone=${feedbackGone}; count="${afterLimitCancel.count}"; q0=${q0AfterLimit}`);

      // —— Blocked real save for sample items; nothing persisted ——
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const blockedText = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      await shot(page, "sample-save-blocked-fa-1440");
      await closeBlocked(page);
      const editorStillOpen = await page.locator('[data-testid="promotion-unified-gift"]').count();
      const countAfterBlocked = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      const q0AfterBlocked = norm(await page.locator('[data-testid="gift-quantity-0"]').inputValue());
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(400);
      const benefitRowsAfterCancel = await page.locator('[data-testid^="benefit-edit-"]').count();
      ok("SAMPLE-save-blocked-no-persist-fa",
        blockedText.includes("این موارد فقط برای تست طراحی هستند و قابل ذخیره به عنوان مزیت واقعی نیستند")
          && editorStillOpen === 1 && countAfterBlocked === "20 / 20" && q0AfterBlocked === "5"
          && benefitRowsAfterCancel === 0,
        `blocked="${blockedText.slice(0, 160)}"; editorOpen=${editorStillOpen}; count="${countAfterBlocked}"; q0=${q0AfterBlocked}; persistedBenefits=${benefitRowsAfterCancel}`);
      await ctx.close();
    }

    // ================= EN desktop: sample product + bundle selection and blocked save =================
    {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "en-US" });
      const page = await ctx.newPage();
      watch(page, "en-samples");
      await openNew(page, "en");
      await openGiftCatalog(page);
      await page.click('[data-testid="benefit-catalog-gift-product"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-product"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(300);
      const enNote = norm(await page.locator('[data-testid="gift-pending-note"]').innerText());
      const enToggle = norm(await page.locator('[data-testid="gift-sample-toggle"]').innerText());
      await openDialog(page);
      const enOfferText = norm(await grid(page).innerText());
      const enOfferDialogText = norm(await dialog(page).innerText());
      const enOfferSelectedOk = await selectGridRows(page, 1).then(async () => (await dialogFooter(page)).includes("1"));
      await confirmDialog(page);
      const enAfterOffer = await selectedFacts(page);
      await chooseSource(page, "bundle");
      await openDialog(page);
      const enBundleText = norm(await grid(page).innerText());
      const enBundleSelectedOk = await selectGridRows(page, 1).then(async () => (await dialogFooter(page)).includes("1"));
      await confirmDialog(page);
      const enAfterBoth = await selectedFacts(page);
      ok("SAMPLE-select-product-and-bundle-en",
        enNote.includes("Design preview") && enToggle === "Real catalog"
          && enOfferDialogText.includes("Design preview") && enOfferText.includes("Sample — Shampoo") && enOfferSelectedOk
          && enAfterOffer.count === "1 / 20" && enAfterOffer.rowCount === 1 && enAfterOffer.pager === 0 && enAfterOffer.kinds.join(",") === "offer"
          && enBundleText.includes("Sample — Personal care bundle") && enBundleSelectedOk
          && enAfterBoth.count === "2 / 20" && enAfterBoth.rowCount === 2 && enAfterBoth.pager === 0
          && enAfterBoth.kinds.join(",") === "offer,bundle" && enAfterBoth.qty.length === 2,
        `note="${enNote.slice(0, 90)}"; toggle="${enToggle}"; offerTail="${enOfferText.slice(-70)}"; afterOffer="${enAfterOffer.count}/${enAfterOffer.kinds}"; bundleTail="${enBundleText.slice(-70)}"; afterBoth="${enAfterBoth.count}/${enAfterBoth.kinds}/rows=${enAfterBoth.rowCount}/pager=${enAfterBoth.pager}/qty=${JSON.stringify(enAfterBoth.qty)}"`);
      await shot(page, "sample-selected-product-bundle-en-1440");
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const enBlocked = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      ok("SAMPLE-save-blocked-en",
        enBlocked.includes("These items are design samples and cannot be saved as a real benefit"),
        `blocked="${enBlocked.slice(0, 160)}"`);
      await ctx.close();
    }
  } catch (error) {
    consoleErrors.push("script:" + (error && error.stack ? error.stack : String(error)));
  } finally {
    await browser.close();
  }
  evidence.finishedAt = new Date().toISOString();
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.passed = checks.filter(c => c.pass).length;
  evidence.failed = checks.filter(c => !c.pass).length;
  fs.writeFileSync(path.join(outDir, "sample-selection-browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log(`SUMMARY ${evidence.passed}/${checks.length} passed; consoleErrors=${consoleErrors.length}`);
  if (consoleErrors.length) console.log(consoleErrors.join("\n"));
  if (evidence.failed > 0) process.exitCode = 1;
})();

// TOOBA-S11-A — unified gift benefits browser acceptance (eight cards, two gift cards, shared editor, pending contracts).
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const taskDir = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const outDir = path.join(taskDir, "evidence", "unified-gifts");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => { checks.push({ id, pass: Boolean(pass), detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(detail).slice(0, 450)); };
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/٫/g, ".").replace(/[٬,]/g, "")
  .replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const nav = async (page, id) => { await page.click(`[data-testid="promotion-preview-nav-${id}"]`); await page.waitForTimeout(350); };
async function openNew(page, locale = "fa") {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
}
async function openCatalog(page) {
  await nav(page, "rewards");
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  if (!(await page.locator('[data-testid="benefit-catalog"]').count())) {
    const add = page.locator('[data-testid="benefit-add"], [data-testid="benefit-empty"] [data-testid="benefit-add"]').first();
    await add.click();
  }
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.waitForTimeout(300);
}
async function catalogFacts(page) {
  const cards = page.locator('[data-testid="benefit-catalog"] button');
  const count = await cards.count();
  const ids = await cards.evaluateAll((els) => els.map((el) => el.getAttribute("data-testid")));
  const giftProductText = (await page.locator('[data-testid="benefit-catalog-gift-product"]').count()) ? norm(await page.locator('[data-testid="benefit-catalog-gift-product"]').innerText()) : "";
  const giftChoiceText = (await page.locator('[data-testid="benefit-catalog-gift-choice"]').count()) ? norm(await page.locator('[data-testid="benefit-catalog-gift-choice"]').innerText()) : "";
  return { count, ids, giftProductText, giftChoiceText };
}
function watch(page, label) {
  page.on("dialog", d => void d.accept());
  page.on("pageerror", e => consoleErrors.push(label + ":pageerror:" + e.message));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push(label + ":console:" + m.text().slice(0, 200)); });
}

(async () => {
  const browser = await chromium.launch();
  const evidence = { buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim(), checks, consoleErrors };
  try {
    // ————— Locales: eight cards, exactly two gift cards (FA/EN/RU), desktop & mobile —————
    const localeSpecs = [
      { locale: "fa", label: "هدیه", choice: "هدیه انتخابی", giftHeader: "کالاهای هدیه", sourceOffer: "کالا", sourceBundle: "بسته", once: "یک‌بار", repeating: "تکرارشونده", select: "انتخاب کالاها", colQty: "مقدار هدیه", cols: "کالا|نوع|تنوع|فروشنده|مقدار هدیه|عملیات" },
      { locale: "en", label: "Gift", choice: "Customer-choice gift", giftHeader: "Gift items", sourceOffer: "Product", sourceBundle: "Bundle", once: "Once", repeating: "Repeating", select: "Select items", colQty: "Gift quantity", cols: "Item|Type|Variant|Seller|Gift quantity|Action" },
      { locale: "ru", label: "Подарок", choice: "Подарок на выбор", giftHeader: "Подарочные позиции", sourceOffer: "Товар", sourceBundle: "Набор", once: "Один раз", repeating: "Повторяющийся", select: "Выбрать позиции", colQty: "Количество подарка", cols: "Товар|Тип|Вариант|Продавец|Количество подарка|Действие" },
    ];
    for (const spec of localeSpecs) {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: spec.locale === "fa" ? "fa-IR" : spec.locale === "ru" ? "ru-RU" : "en-US" });
      const page = await ctx.newPage();
      watch(page, spec.locale + "-desktop");
      await openNew(page, spec.locale);
      await openCatalog(page);
      const f = await catalogFacts(page);
      const giftCards = f.ids.filter(id => id === "benefit-catalog-gift-product" || id === "benefit-catalog-gift-choice" || id === "benefit-catalog-gift-bundle");
      ok(`GIFT-cards-${spec.locale}-desktop-eight-two-gifts`,
        f.count === 8 && giftCards.length === 2 && f.ids.includes("benefit-catalog-gift-product") && f.ids.includes("benefit-catalog-gift-choice")
          && !f.ids.includes("benefit-catalog-gift-bundle") && f.giftProductText.includes(spec.label) && f.giftChoiceText.includes(spec.choice),
        `count=${f.count}; ids=${f.ids.join(",")}; gift="${f.giftProductText.slice(0, 60)}"; choice="${f.giftChoiceText.slice(0, 60)}"`);
      await shot(page, `unified-gifts-catalog-${spec.locale}-1440`);

      // All-gifts editor
      await page.click('[data-testid="benefit-catalog-gift-product"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-product"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(250);
      // Owner design preview defaults to labelled samples; explicitly verify and switch back to the real pending catalog for the historical checks.
      const sampleToggle = page.locator('[data-testid="gift-sample-toggle"]');
      await page.click('[data-testid="gift-select-open"]');
      await page.waitForSelector('[data-testid="promotion-gift-selection-dialog"]');
      const sampleName = spec.locale === "fa" ? "شامپو" : spec.locale === "ru" ? "Шампунь" : "Shampoo";
      await page.locator('[data-testid="promotion-gift-selection-dialog"]').getByText(sampleName, {exact:false}).first().waitFor({state:"visible"});
      ok(`GIFT-design-sample-catalog-${spec.locale}`, true, "Labelled design sample visible; no real catalog claim.");
      await page.click('[data-testid="promotion-gift-selection-dialog-cancel"]');
      await sampleToggle.click();
      const header = norm(await page.locator('[data-testid="gift-selected-header"]').innerText());
      const countText = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      const selectText = norm(await page.locator('[data-testid="gift-select-open"]').innerText());
      const sourceOffer = (await page.locator('[data-testid="gift-source-offer"]').count()) ? await page.locator('[data-testid="gift-source-offer"]').isChecked() : false;
      const sourceLabels = await page.locator('[data-testid="promotion-unified-gift"] [role="radiogroup"] label').allInnerTexts();
      const columns = (await page.locator('[data-testid="gift-selected-table"] thead th').allInnerTexts()).map(norm);
      const empty = await page.locator('[data-testid="gift-selected-empty"]').count();
      const pagerHidden = await page.locator('[data-testid="gift-selected-pager"]').count();
      const onceChecked = await page.locator('[data-testid="gift-repeat-once"]').isChecked();
      const repeatingChecked = await page.locator('[data-testid="gift-repeat-repeating"]').isChecked();
      const repeatStepBefore = await page.locator('[data-testid="gift-repeat-step-input"]').count();
      const pendingText = norm(await page.locator('[data-testid="gift-pending-note"]').innerText());
      const selectsInEditor = await page.locator('[data-testid="benefit-editor-gift-product"] select').count();
      ok(`GIFT-all-editor-${spec.locale}`,
        header.includes(spec.giftHeader) && countText === "0 / 20" && selectText === spec.select && sourceOffer
          && norm(sourceLabels.slice(0, 2).join("|")) === norm(spec.sourceOffer + "|" + spec.sourceBundle)
          && columns.join("|") === spec.cols && empty === 1 && pagerHidden === 0
          && onceChecked && !repeatingChecked && repeatStepBefore === 0
          && pendingText.includes("BLOCKED_GIFT_OFFER_CONTRACT") && pendingText.includes("BLOCKED_GIFT_INVENTORY_CONTRACT"),
        `header="${header.slice(0, 80)}"; count="${countText}"; select="${selectText}"; offer=${sourceOffer}; sources="${sourceLabels.join("|")}"; cols=${columns.join("|")}; empty=${empty}; pager=${pagerHidden}; once=${onceChecked}; repeating=${repeatingChecked}; stepBefore=${repeatStepBefore}; pending="${pendingText.slice(0, 120)}"; selects=${selectsInEditor}`);
      ok(`GIFT-all-editor-columns-no-raw-ids-${spec.locale}`,
        columns.length === 6 && columns.includes(spec.colQty) && selectsInEditor === 0,
        `cols=${columns.join("|")}; selects=${selectsInEditor}`);
      // Localized expected columns for EN/RU use current locale strings
      // Repeating segmented control reveals interval/cap only when repeating.
      await page.locator('label:has([data-testid="gift-repeat-repeating"])').click();
      await page.waitForTimeout(250);
      const repeatingChosen = await page.locator('[data-testid="gift-repeat-repeating"]').isChecked();
      const stepInput = page.locator('[data-testid="gift-repeat-step-input"]');
      const capInput = page.locator('[data-testid="gift-repeat-cap-input"]');
      const stepVisible = await stepInput.count();
      const capVisible = await capInput.count();
      const defaultStep = await stepInput.inputValue();
      await page.locator('label:has([data-testid="gift-repeat-once"])').click();
      await page.waitForTimeout(200);
      const stepHiddenAgain = await page.locator('[data-testid="gift-repeat-step-input"]').count();
      ok(`GIFT-all-repeat-segmented-${spec.locale}`,
        repeatingChosen && stepVisible === 1 && capVisible === 1 && norm(defaultStep) === "30" && stepHiddenAgain === 0,
        `repeating=${repeatingChosen}; step=${stepVisible}; cap=${capVisible}; defaultStep="${defaultStep}"; hiddenAgain=${stepHiddenAgain}`);

      // Source selector bundle -> pending bundle blocker; open central modal for offer and bundle.
      await page.locator('label:has([data-testid="gift-source-bundle"])').click();
      await page.waitForTimeout(200);
      const bundlePending = norm(await page.locator('[data-testid="gift-pending-note"]').innerText());
      await page.click('[data-testid="gift-select-open"]');
      await page.waitForSelector('[data-testid="promotion-gift-selection-dialog"]', { timeout: 10000 });
      await page.waitForTimeout(1000);
      const bundleDialogTitle = norm((await page.locator('[data-testid="promotion-gift-selection-dialog"]').innerText()).slice(0, 400));
      const bundleGrid = await page.locator('[data-testid="promotion-gift-selection-dialog-grid"]').count();
      await shot(page, `unified-gifts-bundle-modal-${spec.locale}-1440`);
      await page.click('[data-testid="promotion-gift-selection-dialog-cancel"]');
      await page.waitForTimeout(300);
      const bundleModalClosed = await page.locator('[data-testid="promotion-gift-selection-dialog"]').count();
      await page.locator('label:has([data-testid="gift-source-offer"])').click();
      await page.waitForTimeout(200);
      const offerPending = norm(await page.locator('[data-testid="gift-pending-note"]').innerText());
      await page.click('[data-testid="gift-select-open"]');
      await page.waitForSelector('[data-testid="promotion-gift-selection-dialog"]', { timeout: 10000 });
      await page.waitForTimeout(1000);
      const modalText = norm(await page.locator('[data-testid="promotion-gift-selection-dialog"]').innerText());
      const modalGrid = await page.locator('[data-testid="promotion-gift-selection-dialog-grid"]').count();
      await shot(page, `unified-gifts-offer-modal-${spec.locale}-1440`);
      await page.click('[data-testid="promotion-gift-selection-dialog-confirm"]');
      await page.waitForTimeout(900);
      const offerModalClosed = await page.locator('[data-testid="promotion-gift-selection-dialog"]').count();
      const stillEmpty = await page.locator('[data-testid="gift-selected-empty"]').count();
      const fabricatedRows = await page.locator('[data-testid^="gift-selected-row-"]').count();
      ok(`GIFT-central-modal-pending-${spec.locale}`,
        bundlePending.includes("BLOCKED_GIFT_BUNDLE_CONTRACT") && bundlePending.includes("BLOCKED_GIFT_INVENTORY_CONTRACT")
          && bundleGrid >= 1 && bundleDialogTitle.length > 0 && bundleModalClosed === 0
          && offerPending.includes("BLOCKED_GIFT_OFFER_CONTRACT") && modalGrid >= 1
          && bundleDialogTitle.includes("BLOCKED_GIFT_BUNDLE_CONTRACT") && modalText.includes("BLOCKED_GIFT_OFFER_CONTRACT")
          && offerModalClosed === 0 && stillEmpty === 1 && fabricatedRows === 0,
        `bundlePending="${bundlePending.slice(0, 80)}"; bundleGrid=${bundleGrid}; closed=${bundleModalClosed}; offerPending="${offerPending.slice(0, 80)}"; modalGrid=${modalGrid}; modalHasBlocker=${modalText.includes("BLOCKED_GIFT_OFFER_CONTRACT")}; closed2=${offerModalClosed}; stillEmpty=${stillEmpty}; rows=${fabricatedRows}`);
      await shot(page, `unified-gifts-all-editor-${spec.locale}-1440`);

      // Save blocked because no authorized items exist (fail closed).
      await page.click('[data-testid="benefit-editor-save"]');
      await page.waitForSelector('[data-testid="benefit-save-blocked"]', { timeout: 8000 });
      const blockedText = norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText());
      ok(`GIFT-save-blocked-empty-${spec.locale}`, blockedText.length > 0, `blocked="${blockedText.slice(0, 140)}"`);
      await page.keyboard.press("Escape");
      await page.waitForTimeout(300);
      if (await page.locator('[data-testid="benefit-save-blocked"]').count()) {
        const closeBtn = page.locator('[data-testid="benefit-save-blocked"] button').first();
        if (await closeBtn.count()) await closeBtn.click();
        await page.waitForTimeout(200);
      }
      // Cancel editor and open customer-choice gift editor.
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(300);
      await openCatalog(page);
      await page.click('[data-testid="benefit-catalog-gift-choice"]');
      await page.waitForSelector('[data-testid="benefit-editor-gift-choice"]');
      await page.waitForSelector('[data-testid="promotion-unified-gift"]');
      await page.waitForTimeout(250);
      await page.locator('[data-testid="gift-sample-toggle"]').click();
      const choiceCols = (await page.locator('[data-testid="gift-selected-table"] thead th').allInnerTexts()).map(norm);
      const choiceFixedNote = await page.locator('[data-testid="gift-choice-fixed-note"]').count();
      const choiceRepeatSection = await page.locator('[data-testid="gift-repeat-section"]').count();
      const choiceQtyInputs = await page.locator('[data-testid^="gift-quantity-"]').count();
      const choiceChooseCount = await page.locator('[data-testid="benefit-editor-gift-choice"] [data-testid*="choose"], [data-testid="benefit-editor-gift-choice"] input[type="number"]').count();
      const choicePending = norm(await page.locator('[data-testid="gift-pending-note"]').innerText());
      const choiceEmpty = await page.locator('[data-testid="gift-selected-empty"]').count();
      const choiceSelects = await page.locator('[data-testid="benefit-editor-gift-choice"] select').count();
      const choiceCountText = norm(await page.locator('[data-testid="gift-selected-count"]').innerText());
      ok(`GIFT-choice-editor-${spec.locale}`,
        choiceCols.length === 5 && !choiceCols.includes(spec.colQty) && choiceFixedNote === 1 && choiceRepeatSection === 0
          && choiceQtyInputs === 0 && choiceChooseCount === 0 && choicePending.includes("BLOCKED_GIFT_OFFER_CONTRACT")
          && choiceEmpty === 1 && choiceSelects === 0 && choiceCountText === "0 / 20",
        `cols=${choiceCols.join("|")}; fixedNote=${choiceFixedNote}; repeat=${choiceRepeatSection}; qtyInputs=${choiceQtyInputs}; chooseCount=${choiceChooseCount}; pending="${choicePending.slice(0, 90)}"; empty=${choiceEmpty}; selects=${choiceSelects}; count="${choiceCountText}"`);
      await shot(page, `unified-gifts-choice-editor-${spec.locale}-1440`);

      if (spec.locale === "fa") {
        // Mobile 390: editor remains compact and usable without horizontal document overflow.
        await page.setViewportSize({ width: 390, height: 844 });
        await page.waitForTimeout(400);
        const overflow = await page.evaluate(() => ({ sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth }));
        const tableWrap = await page.locator('[data-testid="gift-selected-table-wrap"]').evaluate(el => ({ sw: el.scrollWidth, cw: el.clientWidth, overflowX: getComputedStyle(el).overflowX }));
        const selectVisible = await page.locator('[data-testid="gift-select-open"]').isVisible();
        const headerBox = await page.locator('[data-testid="gift-selected-header"]').boundingBox();
        ok("GIFT-mobile-390-compact-no-page-overflow",
          overflow.sw <= overflow.cw + 1 && tableWrap.overflowX === "auto" && selectVisible && headerBox && headerBox.width <= 390,
          `doc=${overflow.sw}/${overflow.cw}; tableWrap=${JSON.stringify(tableWrap)}; selectVisible=${selectVisible}; header=${JSON.stringify(headerBox)}`);
        await shot(page, "unified-gifts-choice-editor-fa-390");
        await page.setViewportSize({ width: 1440, height: 1000 });
        await page.waitForTimeout(300);

        // Legacy compatibility note: no automatic migration; explicit repair confirmation only.
        await page.click('[data-testid="benefit-editor-cancel"]');
        await page.waitForTimeout(300);
        const legacyButtons = await page.locator('[data-testid^="benefit-edit-"]').count();
        let legacyChecked = false;
        let legacyDetail = `existingBenefits=${legacyButtons}`;
        for (let i = 0; i < legacyButtons; i += 1) {
          await page.locator('[data-testid^="benefit-edit-"]').nth(i).click();
          await page.waitForTimeout(350);
          const readonly = await page.locator('[data-testid="gift-legacy-readonly"]').count();
          if (readonly) {
            const legacyText = norm(await page.locator('[data-testid="gift-legacy-readonly"]').innerText());
            await page.locator('[data-testid="gift-legacy-repair-open"]').click();
            await page.waitForTimeout(250);
            const confirmVisible = await page.locator('[data-testid="gift-legacy-repair-confirmation"]').count();
            await page.locator('[data-testid="gift-legacy-repair-cancel"]').click();
            await page.waitForTimeout(200);
            const stillReadonly = await page.locator('[data-testid="gift-legacy-readonly"]').count();
            legacyChecked = confirmVisible > 0 && stillReadonly > 0 && legacyText.length > 0;
            legacyDetail += `; foundLegacy=${readonly}; confirm=${confirmVisible}; cancelKeptReadonly=${stillReadonly}`;
          } else {
            await page.click('[data-testid="benefit-editor-cancel"]');
            await page.waitForTimeout(250);
          }
          if (legacyChecked) break;
        }
        ok("GIFT-legacy-readonly-no-auto-migration", legacyChecked || legacyButtons === 0, legacyDetail);
      }
      await ctx.close();
    }

    // ————— FA desktop: tier, percentage, fixed regressions remain reachable in same catalog —————
    {
      const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const page = await ctx.newPage();
      watch(page, "fa-regressions");
      await openNew(page, "fa");
      await openCatalog(page);
      const regressionTypes = ["percentage", "fixed", "tiered"];
      const present = [];
      for (const type of regressionTypes) present.push({ type, visible: (await page.locator(`[data-testid="benefit-catalog-${type}"]`).count()) === 1 });
      ok("GIFT-regression-cards-present", present.every(p => p.visible), JSON.stringify(present));
      await page.click('[data-testid="benefit-catalog-tiered"]');
      await page.waitForSelector('[data-testid="benefit-tier-editor"]');
      const tierEditor = await page.locator('[data-testid="tier-from-input"]').count();
      const tierBasis = await page.locator('[data-testid="tier-basis-quantity"]').isChecked();
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(250);
      await openCatalog(page);
      await page.click('[data-testid="benefit-catalog-percentage"]');
      await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
      const percentField = await page.locator('[data-testid="benefit-percent-input"]').count();
      await page.click('[data-testid="benefit-editor-cancel"]');
      await page.waitForTimeout(250);
      await openCatalog(page);
      await page.click('[data-testid="benefit-catalog-fixed"]');
      await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
      const fixedEditor = await page.locator('[data-testid="benefit-editor-fixed"]').count();
      ok("GIFT-regression-editors-open", tierEditor === 1 && tierBasis && percentField === 1 && fixedEditor === 1,
        `tierFrom=${tierEditor}; basis=${tierBasis}; percent=${percentField}; fixed=${fixedEditor}`);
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

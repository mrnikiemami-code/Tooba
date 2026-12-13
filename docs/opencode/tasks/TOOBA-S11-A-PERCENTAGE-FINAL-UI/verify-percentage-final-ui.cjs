// TOOBA-S11-A-PERCENTAGE-FINAL-UI — G01–G15 real-browser acceptance against the refreshed Next :3000 build.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const out = "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-PERCENTAGE-FINAL-UI";
const shots = path.join(out, "screenshots");
const base = "http://127.0.0.1:3000";
const checks = [];
const metrics = {};
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: path.join(shots, `${name}.png`), fullPage: true });
const TITLE_FA = "تخفیف درصدی";

async function openNew(page, locale = "fa") {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-rewards"]');
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
}
async function openCatalog(page) {
  await page.click('[data-testid="benefit-add"]');
  await page.waitForSelector('[data-testid="benefit-catalog"]');
}
async function openPercentage(page) {
  await openCatalog(page);
  await page.click('[data-testid="benefit-catalog-percentage"]');
  await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
}
async function columnsOf(page, selector) {
  return page.locator(selector).evaluate((node) => {
    const value = getComputedStyle(node).gridTemplateColumns;
    return value.split(" ").filter(Boolean).length;
  });
}
async function boxes(page, selector) {
  return page.locator(selector).evaluateAll((nodes) => nodes.map((node) => {
    const box = node.getBoundingClientRect();
    return { x: Math.round(box.x), y: Math.round(box.y), w: Math.round(box.width), h: Math.round(box.height) };
  }));
}
function spread(values) { return values.length ? Math.max(...values) - Math.min(...values) : 0; }

async function selectCurrency(page) {
  const trigger = page.locator('[data-testid="promotion-preview-currency"]');
  await trigger.waitFor();
  await trigger.click();
  const popup = page.locator('[data-testid="promotion-preview-currency-popup"]');
  await popup.waitFor();
  const irr = popup.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
  const chosen = (await irr.count()) ? irr : popup.locator('[data-testid="promotion-preview-currency-option"]').first();
  const optionLabel = (await chosen.innerText()).trim();
  await chosen.click();
  await page.waitForTimeout(300);
  return optionLabel.split("—")[0].trim();
}
const faDigits = (text) => String(text).replace(/[۰-۹]/g, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)));
const num = (text) => { const match = faDigits(text).match(/[\d,]+/); return match ? Number(match[0].replace(/,/g, "")) : 0; };

(async () => {
  const browser = await chromium.launch();
  try {
    // ———————————————— FA desktop main flow ————————————————
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    page.on("dialog", (dialog) => void dialog.accept());
    await openNew(page);

    await page.click('[data-testid="promotion-preview-nav-basic"]');
    const currencyName = await selectCurrency(page);
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');

    // G02/G03 — ten cards, 5 equal columns × 2 rows, no group headings, no technical jargon, no modal.
    await openCatalog(page);
    const cardSel = '[data-testid^="benefit-catalog-"]';
    const entries = await page.locator(cardSel).count();
    const catalogCols = await columnsOf(page, '[data-testid="benefit-catalog"]');
    const cardBoxes = await boxes(page, cardSel);
    const rowTops = [...new Set(cardBoxes.map((b) => b.y))];
    const rowsByTop = rowTops.map((top) => cardBoxes.filter((b) => b.y === top));
    const equalWidths = rowsByTop.every((row) => spread(row.map((b) => b.w)) <= 1);
    const equalHeights = spread(cardBoxes.map((b) => b.h)) <= 1;
    const catalogText = await page.locator('[data-testid="benefit-catalog"]').innerText();
    const groupHeadings = /تخفیف‌های قیمتی|هدایا|سایر مزایا/.test(catalogText);
    const technical = /Offer|P2|Variant|Bundle|rule\b/i.test(catalogText);
    const catalogMaxWidth = await page.locator('[data-testid="benefit-catalog"]').evaluate((node) => getComputedStyle(node).maxWidth);
    ok("G02-10-cards", entries === 10, `entries=${entries}`);
    ok("G02-5x2", catalogCols === 5 && rowTops.length === 2 && rowsByTop.every((row) => row.length === 5), `cols=${catalogCols}; rows=${rowTops.length}; perRow=${rowsByTop.map((r) => r.length).join(",")}`);
    ok("G02-equal", equalWidths && equalHeights, `widthSpread=${rowsByTop.map((r) => spread(r.map((b) => b.w))).join(",")}; heightSpread=${spread(cardBoxes.map((b) => b.h))}`);
    ok("G03-no-headings", !groupHeadings, `headings=${groupHeadings}`);
    ok("G03-no-technical", !technical, `technicalTerm=${technical}`);
    ok("G02-no-max-width", catalogMaxWidth === "none", `maxWidth=${catalogMaxWidth}`);
    await shot(page, "catalog-fa-1440");

    // G01 — full width: inline catalog equals the campaign content width.
    const sectionBox = await page.locator('[data-testid="promotion-preview-workspace"]').boundingBox();
    const workspaceBox = await page.locator('[data-testid="promotion-benefits-workspace"]').boundingBox();
    const ratio = workspaceBox.width / sectionBox.width;
    ok("G01-full-width", ratio >= 0.98, `section=${Math.round(sectionBox.width)}; workspace=${Math.round(workspaceBox.width)}; ratio=${ratio.toFixed(3)}`);

    // G04/G05/G06 — percentage layout, one title, aligned controls, decimal, %, inherited currency.
    await page.click('[data-testid="benefit-catalog-percentage"]');
    await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
    const inlineBox = await page.locator('[data-testid="benefit-inline-workspace"]').boundingBox();
    const inlineMaxWidth = await page.locator('[data-testid="benefit-inline-workspace"]').evaluate((node) => getComputedStyle(node).maxWidth);
    ok("G01-editor-width", inlineBox.width / sectionBox.width >= 0.98 && inlineMaxWidth === "none", `editor=${Math.round(inlineBox.width)}; section=${Math.round(sectionBox.width)}; maxWidth=${inlineMaxWidth}`);
    const titleCount = await page.getByText(TITLE_FA, { exact: true }).count();
    const badgeDup = await page.locator('[data-testid="benefit-inline-workspace"]').getByText(TITLE_FA, { exact: true }).count();
    ok("G04-title-once", titleCount === 1 && badgeDup === 1, `matches=${titleCount}; uniqueWithinEditor=${badgeDup}`);

    const percentInput = page.locator('[data-testid="benefit-percent-input"]');
    const capInput = page.locator('[data-testid="benefit-cap-input"]');
    const percentBox = await percentInput.boundingBox();
    const inputType = await percentInput.getAttribute("type");
    const percentDir = await percentInput.getAttribute("dir");
    const suffixVisible = await page.locator('[data-testid="benefit-editor-percentage"]').evaluate((node) => {
      const suffix = [...node.querySelectorAll("span")].find((span) => span.textContent === "%");
      return Boolean(suffix && getComputedStyle(suffix).display !== "none" && suffix.getBoundingClientRect().width > 0);
    });
    ok("G05-compact-no-cap", Boolean(percentBox) && percentBox.width < inlineBox.width && await capInput.count() === 0, "percentage compact; cap removed from benefit editor");
    ok("G05-no-spinner", inputType === "text", `type=${inputType}`);
    ok("G05-percent-suffix", suffixVisible && percentDir === "rtl", `suffix=${suffixVisible}; dir=${percentDir}`);
    await percentInput.click();
    await percentInput.fill("12.5");
    await page.locator('[data-testid="benefit-editor-percentage"] h3, [data-testid="benefit-dialog"] h3').first().click();
    await page.waitForTimeout(150);
    const decimalValue = await percentInput.inputValue();
    ok("G05-decimal", decimalValue === "12.5", `value=${decimalValue}`);
    const hasCurrencySelector = await page.locator('[data-testid="benefit-editor-percentage"] select').count();
    const oldCurrencyMessage = /انتخاب ارز|Basic|اطلاعات پایه/.test(await page.locator('[data-testid="benefit-editor-percentage"]').innerText());
    ok("G06-no-selector-no-message", hasCurrencySelector === 0 && !oldCurrencyMessage, `selects=${hasCurrencySelector}; oldMessage=${oldCurrencyMessage}`);
    await shot(page, "editor-percentage-fa-1440");

    // G07/G08 — only applicable radios; unavailable matched target is absent.
    const radios = await page.locator('[data-testid="benefit-target-radios"] input[type="radio"]').count();
    const matchedAbsent = (await page.locator('[data-testid="target-radio-matched"]').count()) === 0;
    ok("G07-two-applicable-radios", radios === 2, `radios=${radios}`);
    ok("G08-matched-hidden", matchedAbsent, `matchedAbsent=${matchedAbsent}`);

    await page.locator('[data-testid="target-radio-selected"] input').check();
    await page.waitForSelector('[data-testid="benefit-target-selected"]');
    const refTypes = await page.locator('[data-testid^="reference-type-"]').count();
    const countText0 = (await page.locator('[data-testid="benefit-target-count"]').innerText()).trim();
    const clearDisabled = await page.locator('[data-testid="benefit-target-clear"]').isDisabled();
    const manage = page.locator('[data-testid="benefit-target-selected"] button', { hasText: "مدیریت انتخاب" }).first();
    const manageVisible = await manage.isVisible();
    ok("G07-reference-selector", refTypes === 4 && num(countText0) === 0 && clearDisabled && manageVisible, `types=${refTypes}; count="${countText0}"; clearDisabled=${clearDisabled}; manage=${manageVisible}`);

    // G11 — empty explicit target cannot save.
    await page.click('[data-testid="benefit-editor-save"]');
    const blocked = page.locator('[data-testid="benefit-save-blocked"]');
    await blocked.waitFor({ timeout: 5000 });
    ok("G11-empty-selected-blocked", await blocked.isVisible(), "save blocked for empty explicit target");
    await blocked.getByRole("button").last().click();
    await page.waitForTimeout(250);
    ok("G11-no-inline-validation", await page.locator('[data-testid="benefit-inline-workspace"]').getByText("نیازمند تکمیل", {exact:true}).count() === 0, "central MessageBox only");

    // G12 — inline editor is not a dialog; opening the central grid yields exactly one dialog.
    const inlineInDialog = await page.locator('[data-testid="benefit-inline-workspace"]').evaluate((node) => Boolean(node.closest('[role="dialog"], dialog')));
    const dialogsBefore = await page.locator('dialog[open], [role="dialog"]:visible').count();
    await manage.click();
    await page.waitForSelector('[data-testid="promotion-reference-offer"]');
    const dialogsAfter = await page.locator('dialog[open], [role="dialog"]:visible').count();
    ok("G12-no-nested", !inlineInDialog && dialogsBefore === 0 && dialogsAfter === 1, `inlineInDialog=${inlineInDialog}; before=${dialogsBefore}; after=${dialogsAfter}`);

    // G09/G10 — central selection grid reuse, page size ≤20, filtered bulk count (no ID arrays).
    const grid = page.locator('[data-testid="promotion-reference-offer-grid"]');
    await grid.waitFor();
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="promotion-reference-offer-grid"] .ag-row').length > 0, null, { timeout: 30000 });
    const pageRows = await grid.locator('.ag-row').count();
    const firstRowText = (await grid.locator('.ag-row').first().innerText()).replace(/\s+/g, " ").trim();
    const beforeBulkText = await page.locator('[data-testid="promotion-reference-offer-all-matching-action"]').innerText().catch(() => "");
    ok("G09-grid-reused", pageRows > 0 && pageRows <= 20, `rows=${pageRows} (pageSize=20)`);

    const search = page.locator('[data-app-grid-search]').first();
    // Reference search is server-term based (Latin/SKU); a localized title token is not a server term.
    const token = (firstRowText.match(/[A-Za-z][A-Za-z0-9-]{3,}/) || ["a"])[0];
    await search.fill(token);
    await search.press("Enter");
    await page.waitForTimeout(1200);
    const afterRows = await grid.locator('.ag-row').count();
    const afterBulkText = await page.locator('[data-testid="promotion-reference-offer-all-matching-action"]').innerText().catch(() => "");
    const totalBefore = num(beforeBulkText);
    const totalAfter = num(afterBulkText);
    ok("G10-filter-count", totalAfter > 0 && totalAfter <= totalBefore && afterRows > 0, `token="${token}"; before=${totalBefore}; after=${totalAfter}; rows=${afterRows}`);

    await page.locator('[data-testid="promotion-reference-offer-select-all-matching"]').click();
    const confirm = page.locator('[data-testid="promotion-reference-offer-all-matching-confirmation"]');
    await confirm.waitFor();
    await confirm.getByRole("button").last().click();
    await page.waitForTimeout(400);
    const gridCountText = await page.locator('[data-testid="promotion-reference-offer-count"]').innerText();
    const gridCountNumbers = [...faDigits(gridCountText).matchAll(/[\d,]+/g)].map((match) => Number(match[0].replace(/,/g, "")));
    ok("G10-bulk-count-snapshot", gridCountNumbers.includes(totalAfter) && /انتخاب/.test(gridCountText), `gridCount="${gridCountText.replace(/\n/g, " ")}"; filteredTotal=${totalAfter}`);
    await shot(page, "selection-grid-fa-1440");
    await page.locator('[data-testid="promotion-reference-offer-confirm"]').click();
    await page.waitForTimeout(500);
    const editorCountText = (await page.locator('[data-testid="benefit-target-count"]').innerText()).trim();
    const snapshotNote = await page.getByText("فقط پیش‌نمایش انتخاب انبوه", { exact: false }).count();
    ok("G10-count-summary", num(editorCountText) === totalAfter && snapshotNote > 0, `editorCount="${editorCountText}"; expected=${totalAfter}; previewNote=${snapshotNote}`);
    await shot(page, "editor-percentage-selected-fa-1440");

    // G13 — save, identity, edit and cancel.
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForSelector('[data-testid="benefit-row-"]', { timeout: 5000 }).catch(() => {});
    const rowCount = await page.locator('[data-testid^="benefit-row-"]').count();
    const rowText = rowCount ? await page.locator('[data-testid^="benefit-row-"]').first().innerText() : "";
    ok("G13-saved", rowCount === 1 && /۱۲٫۵%/.test(rowText), `rows=${rowCount}; row="${rowText.replace(/\n/g, " ")}"`);
    const rowId = await page.locator('[data-testid^="benefit-row-"]').first().getAttribute("data-testid").then((value) => value.replace("benefit-row-", ""));
    await page.click(`[data-testid="benefit-edit-${rowId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
    const reopened = await page.locator('[data-testid="benefit-percent-input"]').inputValue();
    const sameId = (await page.locator('[data-testid="benefit-editor-save"]').count()) === 1;
    await page.fill('[data-testid="benefit-percent-input"]', "30");
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    const afterCancel = await page.locator('[data-testid^="benefit-row-"]').first().innerText();
    ok("G13-edit-cancel", reopened === "12.5" && sameId && /۱۲٫۵%/.test(afterCancel), `reopened=${reopened}; rowAfterCancel="${afterCancel.replace(/\n/g, " ")}"`);
    await shot(page, "benefit-saved-fa-1440");
    await page.click('[data-testid="promotion-preview-nav-limits"]');
    const movedCap = page.locator(`[data-testid="benefit-limit-cap-${rowId}"]`);
    await movedCap.waitFor();
    await movedCap.fill("500000");
    const capCurrencyText = await movedCap.locator("..").innerText();
    ok("G06-cap-in-limits", await movedCap.inputValue() === "500000" && currencyName.length > 0 && capCurrencyText.includes(currencyName), "individual cap and inherited currency in Limits");
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    await page.click(`[data-testid="benefit-edit-${rowId}"]`);
    await page.fill('[data-testid="benefit-percent-input"]', "15");
    await page.click('[data-testid="benefit-editor-save"]');
    await page.click('[data-testid="promotion-preview-nav-limits"]');
    const retainedCap = page.locator(`[data-testid="benefit-limit-cap-${rowId}"]`);
    ok("G06-cap-preserved", await retainedCap.inputValue() === "500000", "editing benefit preserves existing cap");

    await ctx.close();

    // ———————————————— G08 positive: item-selecting condition enables matched ————————————————
    const posCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const pos = await posCtx.newPage();
    pos.on("dialog", (dialog) => void dialog.accept());
    await pos.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
    await pos.waitForSelector('[data-testid="promotion-preview-campaigns"]');
    await pos.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
    await pos.waitForSelector('[data-testid="promotion-preview-nav-rewards"]');
    await pos.click('[data-testid="promotion-preview-nav-rewards"]');
    await openPercentage(pos);
    const matchedEnabled = !(await pos.locator('[data-testid="target-radio-matched"] input').isDisabled());
    const matchedChecked = await pos.locator('[data-testid="target-radio-matched"] input').isChecked();
    ok("G08-matched-enabled", matchedEnabled && matchedChecked, `enabled=${matchedEnabled}; checked=${matchedChecked}`);
    await pos.click('[data-testid="benefit-editor-cancel"]');
    await posCtx.close();

    // ———————————————— G14 — responsive + LTR/RTL ————————————————
    const responsive = [
      { locale: "fa", width: 768, height: 900, cols: 3, shot: "catalog-fa-768", editorShot: "editor-percentage-fa-768" },
      { locale: "fa", width: 390, height: 844, cols: 2, shot: "catalog-fa-390", editorShot: "editor-percentage-fa-390" },
      { locale: "en", width: 1440, height: 1000, cols: 5, shot: "catalog-en-1440", editorShot: "editor-percentage-en-1440" },
      { locale: "en", width: 390, height: 844, cols: 2, shot: "catalog-en-390", editorShot: null },
    ];
    for (const item of responsive) {
      const rctx = await browser.newContext({ viewport: { width: item.width, height: item.height }, locale: item.locale === "fa" ? "fa-IR" : "en-US" });
      const rpage = await rctx.newPage();
      rpage.on("dialog", (dialog) => void dialog.accept());
      await openNew(rpage, item.locale);
      const dir = await rpage.evaluate(() => document.documentElement.dir);
      await openCatalog(rpage);
      const cols = await columnsOf(rpage, '[data-testid="benefit-catalog"]');
      const cardBoxes2 = await boxes(rpage, cardSel);
      const equal = spread(cardBoxes2.map((b) => b.w)) <= 1 && spread(cardBoxes2.map((b) => b.h)) <= 1;
      const horizontal = await rpage.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
      await shot(rpage, item.shot);
      let editorOk = true;
      if (item.editorShot) {
        await rpage.click('[data-testid="benefit-catalog-percentage"]');
        await rpage.waitForSelector('[data-testid="benefit-editor-percentage"]');
        const expectDir = item.locale === "fa" ? "rtl" : "ltr";
        const inputDir = await rpage.locator('[data-testid="benefit-percent-input"]').getAttribute("dir");
        const horizontalEditor = await rpage.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
        editorOk = inputDir === expectDir && !horizontalEditor;
        await shot(rpage, item.editorShot);
      }
      ok(`G14-${item.locale}-${item.width}`, cols === item.cols && equal && !horizontal && dir === (item.locale === "fa" ? "rtl" : "ltr") && editorOk, `cols=${cols}; equal=${equal}; hscroll=${horizontal}; dir=${dir}; editorOk=${editorOk}`);
      await rctx.close();
    }

    metrics.currencyName = currencyName;
    metrics.catalogCols1440 = catalogCols;
    metrics.pageRows = pageRows;
    metrics.filterToken = token;
    metrics.filterTotal = totalAfter;
    metrics.snapshotCount = num(editorCountText);
  } catch (error) {
    checks.push({ id: "exception", pass: false, detail: String((error && error.stack) || error) });
    try { await shot(page, "exception-fa-1440"); } catch { /* page may be closed */ }
  } finally {
    fs.writeFileSync(path.join(out, "percentage-final-ui-evidence.json"), JSON.stringify({ checks, metrics }, null, 2));
    await browser.close();
    console.log(JSON.stringify({ total: checks.length, failed: checks.filter((c) => !c.pass) }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

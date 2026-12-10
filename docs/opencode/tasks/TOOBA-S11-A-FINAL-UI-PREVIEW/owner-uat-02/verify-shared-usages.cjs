// OWNER-UAT-02 — G07 shared AppGridSelectionDialog usage regression (offer, product, variant, excluded customers)
// plus page-size / bulk contract observation. Real clicks only.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/owner-uat-02';
const base = 'http://127.0.0.1:3000';
const checks = [];
const queries = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

async function openDraft(page) {
  await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-basic"]', { timeout: 60000 });
}

async function addCondition(page, label) {
  await page.getByText('انتخاب نوع شرط', { exact: true }).last().click();
  await page.waitForTimeout(250);
  await page.getByText(label, { exact: true }).first().click();
  await page.waitForTimeout(500);
}

async function selectFirstRow(page, gridTestId) {
  const row = page.locator(`[data-testid="${gridTestId}"] .ag-row[row-index="0"]`).first();
  await row.locator('.ag-selection-checkbox').first().click();
  await page.waitForTimeout(300);
}

(async () => {
  const browser = await chromium.launch();
  try {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'fa-IR' });
    const page = await context.newPage();
    page.on('request', (request) => {
      if (request.url().includes('/v1/admin/customers/query')) {
        try { queries.push(request.postDataJSON()); } catch { /* non-JSON */ }
      }
    });
    await openDraft(page);
    await page.click('[data-testid="promotion-preview-nav-rule-builder"]');
    await page.waitForTimeout(500);

    // Offer selection.
    await addCondition(page, 'پیشنهاد فروش');
    await page.waitForSelector('[data-testid="promotion-owner-condition-offer"]');
    await page.click('[data-testid="promotion-offer-open-picker"]');
    await page.waitForSelector('[data-testid="promotion-condition-offer-selector-grid"] .ag-row', { timeout: 20000 });
    await page.waitForTimeout(400);
    const offerRows = await page.locator('[data-testid="promotion-condition-offer-selector-grid"] .ag-row').count();
    await selectFirstRow(page, 'promotion-condition-offer-selector-grid');
    await page.click('[data-testid="promotion-condition-offer-selector-confirm"]');
    await page.waitForTimeout(400);
    const offerClosed = await page.locator('[data-testid="promotion-condition-offer-selector"]').count() === 0;
    const offerEditorText = await page.locator('[data-testid="promotion-owner-condition-offer"]').innerText();
    ok('G07-01', offerRows > 0 && offerClosed && /۱/.test(offerEditorText), `rows=${offerRows}; closed=${offerClosed}`);
    await shot(page, 'G07-offer-selection');

    // Product reference selection (qualifying-quantity condition, product item kind).
    await addCondition(page, 'تعداد خرید از کالاهای مشمول قانون');
    await page.waitForSelector('[data-testid="promotion-owner-condition-qualifyingQuantity"]');
    await page.locator('[data-testid="promotion-owner-condition-qualifyingQuantity"] button').last().click();
    await page.waitForSelector('[data-testid="promotion-reference-product-grid"] .ag-row', { timeout: 20000 });
    await page.waitForTimeout(400);
    const productRows = await page.locator('[data-testid="promotion-reference-product-grid"] .ag-row').count();
    await selectFirstRow(page, 'promotion-reference-product-grid');
    await page.click('[data-testid="promotion-reference-product-confirm"]');
    await page.waitForTimeout(400);
    const productClosed = await page.locator('[data-testid="promotion-reference-product"]').count() === 0;
    const productText = await page.locator('[data-testid="promotion-owner-condition-qualifyingQuantity"]').innerText();
    ok('G07-02', productRows > 0 && productClosed && productText.length > 0, `rows=${productRows}; closed=${productClosed}`);
    await shot(page, 'G07-product-selection');

    // Variant reference selection (same condition, variant item kind).
    await page.locator('[data-testid="promotion-owner-condition-qualifyingQuantity"] select').last().selectOption('variant');
    await page.waitForTimeout(400);
    await page.locator('[data-testid="promotion-owner-condition-qualifyingQuantity"] button').last().click();
    await page.waitForSelector('[data-testid="promotion-reference-variant-grid"] .ag-row', { timeout: 20000 });
    await page.waitForTimeout(400);
    const variantRows = await page.locator('[data-testid="promotion-reference-variant-grid"] .ag-row').count();
    await selectFirstRow(page, 'promotion-reference-variant-grid');
    await page.click('[data-testid="promotion-reference-variant-confirm"]');
    await page.waitForTimeout(400);
    const variantClosed = await page.locator('[data-testid="promotion-reference-variant"]').count() === 0;
    ok('G07-03', variantRows > 0 && variantClosed, `rows=${variantRows}; closed=${variantClosed}`);

    // Excluded customers picker.
    await page.click('[data-testid="promotion-preview-nav-customers"]');
    await page.waitForTimeout(300);
    await page.click('[data-testid="promotion-target-mode-exclude"]');
    await page.waitForTimeout(300);
    await page.selectOption('[data-testid="promotion-target-exclude-builder-add-condition"]', { label: 'انتخاب مستقیم مشتری' });
    await page.waitForTimeout(300);
    await page.click('[data-testid="promotion-customer-open-picker"]');
    await page.waitForSelector('[data-testid="promotion-customer-picker-grid"] .ag-row', { timeout: 20000 });
    await page.waitForTimeout(500);
    const excludeRows = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').count();
    await selectFirstRow(page, 'promotion-customer-picker-grid');
    const excludeDialog = page.locator('[data-testid="promotion-customer-picker"]').locator('xpath=ancestor::dialog[1]');
    await page.click('[data-testid="promotion-customer-picker-confirm"]');
    await page.waitForTimeout(500);
    const excludeClosed = await excludeDialog.evaluate((node) => !node.open);
    const excludeText = await page.locator('#promotion-target-panel-exclude').innerText();
    ok('G07-04', excludeRows > 0 && excludeClosed && /۱/.test(excludeText), `rows=${excludeRows}; closed=${excludeClosed}`);
    await shot(page, 'G07-excluded-customers');

    // Contract: picker page size ≤ 20; bulk selection never ships ID arrays.
    const pageSizes = queries.map((query) => query && query.pageSize).filter((value) => typeof value === 'number');
    const hasIdArray = queries.some((query) => Array.isArray(query?.ids) || Array.isArray(query?.selectedIds) || Array.isArray(query?.customerIds));
    ok('G07-05', pageSizes.length > 0 && pageSizes.every((size) => size <= 20) && !hasIdArray,
      `pageSizes=${[...new Set(pageSizes)].join(',')}; idArrays=${hasIdArray}; queries=${queries.length}`);
    await context.close();
  } catch (error) {
    checks.push({ id: 'exception', pass: false, detail: String(error && error.stack || error) });
  } finally {
    fs.writeFileSync(`${out}/shared-usages-evidence.json`, JSON.stringify({ checks, queries }, null, 2));
    await browser.close();
    const failed = checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ total: checks.length, failed }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

// FINAL OWNER UAT — central selection feedback (G02–G07, G09). Real clicks only.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/final-owner-uat';
const base = 'http://127.0.0.1:3000';
const checks = [];
const queries = [];
const responses = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

async function gotoCustomers(page, locale = 'fa') {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.click('[data-testid="promotion-preview-nav-customers"]');
  await page.waitForTimeout(400);
  await page.click('[data-testid="promotion-target-mode-dynamic"]');
  await page.waitForTimeout(300);
}

async function openCustomerPicker(page) {
  await page.selectOption('[data-testid="promotion-target-include-builder-add-condition"]', { label: 'انتخاب مستقیم مشتری' });
  await page.waitForTimeout(300);
  await page.click('[data-testid="promotion-customer-open-picker"]');
  await page.waitForSelector('[data-testid="promotion-customer-picker-grid"] .ag-row', { timeout: 30000 });
  await page.waitForTimeout(600);
}

const pickerDialog = (page) => page.locator('[data-testid="promotion-customer-picker"]').locator('xpath=ancestor::dialog[1]');

async function verifyCustomerFeedback(browser) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'fa-IR' });
  const page = await context.newPage();
  page.on('request', (request) => {
    if (request.url().includes('/v1/admin/customers/query')) { try { queries.push(request.postDataJSON()); } catch { /* ignore */ } }
  });
  page.on('response', async (response) => {
    if (response.url().includes('/v1/admin/customers/query')) {
      try { responses.push((await response.text()).slice(0, 300)); } catch { /* ignore */ }
    }
  });
  await gotoCustomers(page);
  await openCustomerPicker(page);

  // G07 — Persian status label while filter/API value stays Active.
  const statusCell = page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row[row-index="0"] [col-id="status"]').first();
  const statusText = await statusCell.innerText();
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="header-filter-trigger-status"]');
  await page.waitForSelector('[data-testid="status-header-filter-panel"]', { timeout: 15000 });
  const statusPanelText = await page.locator('[data-testid="status-header-filter-panel"]').innerText();
  await page.locator('[data-testid="status-header-filter-panel"] input[type="checkbox"]').first().check();
  await page.locator('[data-testid="status-header-filter-panel"]').getByRole('button', { name: 'اعمال', exact: true }).click();
  await page.waitForTimeout(1200);
  const statusFilterApplied = await page.locator('[data-testid="promotion-customer-picker"] [data-testid="app-grid-filter-chips"]').innerText();
  ok('G07-1', /فعال/.test(statusText) && /فعال/.test(statusPanelText), `cell=${statusText}; panel=${statusPanelText.replace(/\n/g, ' ').slice(0, 40)}`);
  const statusQuery = queries.find((query) => JSON.stringify(query?.filters ?? []).includes('"status"'));
  ok('G07-2', /Active/.test(JSON.stringify(statusQuery?.filters ?? [])) && /فعال/.test(statusFilterApplied), `query=${JSON.stringify(statusQuery?.filters)}; chip=${statusFilterApplied.replace(/\n/g, ' ').slice(0, 40)}`);
  // Clear the status filter again.
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="header-filter-trigger-status"]');
  await page.waitForSelector('[data-testid="status-header-filter-panel"]', { timeout: 15000 });
  await page.locator('[data-testid="status-header-filter-panel"]').getByRole('button', { name: 'پاک کردن', exact: true }).click();
  await page.waitForTimeout(1000);

  // G02 — confirmation modal opens, responds, and Escape closes only it (G09).
  const selectAll = page.locator('[data-testid="promotion-customer-picker-select-all-matching"]');
  const selectAllClass = await selectAll.getAttribute('class');
  ok('G06-1', /bg-primary/.test(selectAllClass ?? ''), selectAllClass);
  await selectAll.click();
  const confirmModal = page.locator('[data-testid="promotion-customer-picker-all-matching-confirmation"]');
  await confirmModal.waitFor({ timeout: 15000 });
  const confirmText = await confirmModal.innerText();
  await page.screenshot({ path: `${out}/feedback-select-all-confirmation.png`, fullPage: true }).catch(() => {});
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);
  const escapeClosedOnlyModal = await page.locator('[data-testid="promotion-customer-picker-all-matching-confirmation"]').count() === 0
    && await pickerDialog(page).evaluate((node) => node.open);
  ok('G09-1', escapeClosedOnlyModal, 'escape closed the confirmation modal only; picker stayed open');
  ok('G02-1', confirmText.length > 0, confirmText.replace(/\n/g, ' ').slice(0, 80));

  // Confirmation cancel returns to the picker with no toast.
  await selectAll.click();
  await confirmModal.waitFor({ timeout: 15000 });
  await confirmModal.getByRole('button').first().click();
  await page.waitForTimeout(400);
  const noToastAfterCancel = await page.getByText('انتخاب شد', { exact: false }).count() === 0;
  ok('G02-2', noToastAfterCancel && await page.locator('[data-testid="promotion-customer-picker-select-all-matching"]').count() === 1, 'cancel closed confirmation without creating a preview');

  // Confirming the all-matching selection shows the central success toast.
  await page.click('[data-testid="promotion-customer-picker-select-all-matching"]');
  await confirmModal.waitFor({ timeout: 15000 });
  await confirmModal.getByRole('button').last().click();
  await page.waitForTimeout(500);
  const toast = page.locator('[aria-live="polite"]', { hasText: 'انتخاب شد' }).first();
  await toast.waitFor({ timeout: 15000 });
  const toastInfo = await toast.evaluate((node) => {
    const bubble = node.firstElementChild;
    const style = bubble ? getComputedStyle(bubble) : getComputedStyle(node);
    const rect = (bubble ?? node).getBoundingClientRect();
    const hit = document.elementFromPoint(rect.left + Math.min(20, rect.width / 2), rect.top + 4);
    return { pointerEvents: getComputedStyle(node).pointerEvents, visible: rect.width > 0 && rect.height > 0, aboveModal: !hit || !bubble || !bubble.contains(hit) };
  });
  await page.screenshot({ path: `${out}/feedback-success-toast.png`, fullPage: true });
  ok('G03-1', toastInfo.visible && toastInfo.pointerEvents === 'none' && toastInfo.aboveModal, toastInfo);
  await page.waitForTimeout(4200);
  const toastDismissed = await page.waitForFunction(() => !(document.querySelector('[aria-live="polite"]')?.textContent ?? '').trim(), null, { timeout: 5000 }).then(() => true).catch(() => false);
  ok('G03-2', toastDismissed, 'toast auto-dismissed after its timer');

  // G05 — select-all and cancel-filtered-selection never coexist.
  const clearAll = page.locator('[data-testid="promotion-customer-picker-clear-all-matching"]');
  const coexist = (await selectAll.count()) + (await clearAll.count());
  const clearClass = await clearAll.getAttribute('class');
  await page.screenshot({ path: `${out}/feedback-filtered-selection-selected.png`, fullPage: true });
  await clearAll.click();
  await page.waitForTimeout(400);
  const afterClear = { selectAll: await selectAll.count(), clear: await clearAll.count(), panel: await page.locator('[data-testid="promotion-customer-picker-all-matching-selected"]').count() };
  await page.screenshot({ path: `${out}/feedback-filtered-selection-cancelled.png`, fullPage: true });
  ok('G05-1', coexist === 1 && afterClear.selectAll === 1 && afterClear.clear === 0 && afterClear.panel === 0, { coexist, afterClear });
  ok('G06-2', /bg-danger|text-danger|border-danger/.test(clearClass ?? ''), clearClass);

  // Disabled state is distinguishable when there are no matches.
  const search = page.locator('[data-testid="promotion-customer-picker"] [data-app-grid-search]').first();
  await search.fill('zzzz-no-match');
  await page.waitForTimeout(1200);
  const disabledSelectAll = await page.locator('[data-testid="promotion-customer-picker-select-all-matching"]').isDisabled();
  ok('G06-3', disabledSelectAll, `disabled=${disabledSelectAll}`);
  await search.fill('');
  await page.waitForTimeout(1000);

  // Manual selection survives filtering; count is preserved.
  const row = page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row[row-index="0"]').first();
  await row.locator('.ag-selection-checkbox').first().click();
  await page.waitForTimeout(300);
  const manualBefore = await page.locator('[data-testid="promotion-customer-picker-count"]').innerText();
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="header-filter-trigger-name"]');
  await page.waitForSelector('[data-testid="header-filter-popover-name"]', { timeout: 15000 });
  await page.locator('[data-testid="header-filter-popover-name"] input').first().fill('آزمون');
  await page.locator('[data-testid="header-filter-popover-name"]').getByRole('button', { name: 'اعمال', exact: true }).click();
  await page.waitForTimeout(1200);
  const manualAfter = await page.locator('[data-testid="promotion-customer-picker-count"]').innerText();
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="header-filter-trigger-name"]');
  await page.waitForSelector('[data-testid="header-filter-popover-name"]', { timeout: 15000 });
  await page.locator('[data-testid="header-filter-popover-name"]').getByRole('button', { name: 'پاک کردن', exact: true }).click();
  await page.waitForTimeout(1000);
  ok('G05-2', manualBefore === manualAfter && /۱/.test(manualBefore), `before=${manualBefore}; after=${manualAfter}`);
  await context.close();
}

// G04 — blocking errors use the central modal (offer picker validation).
async function verifyBlockingError(browser) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'fa-IR' });
  const page = await context.newPage();
  await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: 'networkidle' });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.click('[data-testid="promotion-preview-nav-rule-builder"]');
  await page.waitForTimeout(500);
  await page.getByText('انتخاب نوع شرط', { exact: true }).last().click();
  await page.waitForTimeout(250);
  await page.getByText('پیشنهاد فروش', { exact: true }).first().click();
  await page.waitForTimeout(500);
  await page.click('[data-testid="promotion-offer-open-picker"]');
  await page.waitForSelector('[data-testid="promotion-condition-offer-selector-grid"]', { timeout: 20000 });
  await page.waitForTimeout(400);
  await page.click('[data-testid="promotion-condition-offer-selector-confirm"]');
  const feedback = page.locator('[data-testid="promotion-condition-offer-selector-feedback"]');
  await feedback.waitFor({ timeout: 15000 });
  const feedbackText = await feedback.innerText();
  await page.screenshot({ path: `${out}/feedback-blocking-error-modal.png`, fullPage: true });
  await feedback.getByRole('button').last().click();
  await page.waitForTimeout(400);
  const pickerStillOpen = await page.locator('[data-testid="promotion-condition-offer-selector"]').count() === 1;
  ok('G04-1', feedbackText.length > 0 && pickerStillOpen, `feedback=${feedbackText.replace(/\n/g, ' ').slice(0, 60)}; pickerOpen=${pickerStillOpen}`);
  await context.close();
}

(async () => {
  const browser = await chromium.launch();
  try {
    await verifyCustomerFeedback(browser);
    await verifyBlockingError(browser);
  } catch (error) {
    checks.push({ id: 'exception', pass: false, detail: String(error && error.stack || error) });
  } finally {
    fs.writeFileSync(`${out}/selection-feedback-evidence.json`, JSON.stringify({ checks, queries, responses: responses.slice(0, 3) }, null, 2));
    await browser.close();
    const failed = checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ total: checks.length, failed }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

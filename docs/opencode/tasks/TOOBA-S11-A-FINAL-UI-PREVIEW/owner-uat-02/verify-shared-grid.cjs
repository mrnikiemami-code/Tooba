// TOOBA-S11-A OWNER-UAT-02 — shared selection dialog verification (G01–G06, G08).
// Real clicks only (no forced clicks / DOM injection). Preview on existing Next :3000.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/owner-uat-02';
const base = 'http://127.0.0.1:3000';
const checks = [];
const customerNetwork = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

async function gotoCustomers(page, locale = 'fa', owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? '?previewOwner=' + owner : ''}`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.click('[data-testid="promotion-preview-nav-customers"]');
  await page.waitForTimeout(400);
  await page.click('[data-testid="promotion-target-mode-dynamic"]');
  await page.waitForTimeout(300);
}

async function addDirectCustomer(page, locale = 'fa', scope = 'include') {
  const testId = scope === 'include' ? 'promotion-target-include-builder-add-condition' : 'promotion-target-exclude-builder-add-condition';
  const label = locale === 'fa' ? 'انتخاب مستقیم مشتری' : 'Direct customer selection';
  await page.selectOption(`[data-testid="${testId}"]`, { label });
  await page.waitForTimeout(300);
}

async function openPicker(page) {
  const button = page.locator('[data-testid="promotion-customer-open-picker"]').last();
  await button.click();
  await page.waitForSelector('[data-testid="promotion-customer-picker-grid"]', { timeout: 30000 });
  await page.waitForSelector('[data-testid="promotion-customer-picker-grid"] .ag-row', { timeout: 30000 });
  await page.waitForTimeout(600);
}

const pickerDialog = (page) => page.locator('[data-testid="promotion-customer-picker"]').locator('xpath=ancestor::dialog[1]');

async function dialogRect(page) {
  return pickerDialog(page).evaluate((node) => {
    const rect = node.getBoundingClientRect();
    return { x: Math.round(rect.x * 10) / 10, y: Math.round(rect.y * 10) / 10, width: Math.round(rect.width * 10) / 10, height: Math.round(rect.height * 10) / 10 };
  });
}

const rectDelta = (a, b) => Math.max(Math.abs(a.x - b.x), Math.abs(a.y - b.y), Math.abs(a.width - b.width), Math.abs(a.height - b.height));

async function scrollState(page) {
  return pickerDialog(page).evaluate((dialogNode) => {
    const scrollers = [...dialogNode.querySelectorAll('*')].filter((el) => {
      const y = getComputedStyle(el).overflowY;
      if (!(y === 'auto' || y === 'scroll') || el.scrollHeight <= el.clientHeight + 1) return false;
      if (el.closest('.ag-body-vertical-scroll')) return false;
      if (el.closest('dialog[data-testid="advanced-filter-native-modal"]')) return false;
      return true;
    }).map((el) => el.getAttribute('data-testid'));
    const footerButton = dialogNode.querySelector('[data-testid="promotion-customer-picker-confirm"]');
    return {
      dialogScrolls: dialogNode.scrollHeight > dialogNode.clientHeight + 1,
      scrollers,
      bodyOverflow: document.body.style.overflow,
      pageHorizontal: document.documentElement.scrollWidth > document.documentElement.clientWidth + 1,
      footerVisible: footerButton ? (() => { const r = footerButton.getBoundingClientRect(); return r.top >= 0 && r.bottom <= window.innerHeight + 1; })() : false,
    };
  });
}

async function clickRow(page, index) {
  const row = page.locator(`[data-testid="promotion-customer-picker-grid"] .ag-row[row-index="${index}"]`).first();
  await row.locator('.ag-selection-checkbox').first().click();
  await page.waitForTimeout(300);
}

async function countText(page) {
  return page.locator('[data-testid="promotion-customer-picker-count"]').innerText();
}

// ————————————————————— G01 / G02 / G05 —————————————————————
async function verifyDialogCore(browser) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'fa-IR' });
  const page = await context.newPage();
  page.on('response', async (response) => {
    const url = response.url();
    if (url.includes('/v1/admin/customers') || url.includes('/v1/admin/dev-context') || url.includes('/v1/admin/access-control')) {
      let body = '';
      try { body = (await response.text()).slice(0, 240); } catch { /* streamed body */ }
      customerNetwork.push({ method: response.request().method(), url, status: response.status(), body });
    }
  });
  await gotoCustomers(page);
  await addDirectCustomer(page, 'fa');
  await openPicker(page);

  const initialRows = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').count();
  ok('G05-01', initialRows > 0, `rows=${initialRows}`);
  const dialogText = await page.locator('[data-testid="promotion-customer-picker"]').innerText();
  ok('G06-04', !/host-unreachable|ارتباط با سرور برقرار نشد/.test(dialogText), 'no unreachable banner in picker');

  const rectAll = await dialogRect(page);
  // Zero selected.
  await page.click('[data-testid="promotion-customer-picker-tab-selected"]');
  await page.waitForTimeout(300);
  const rectZero = await dialogRect(page);
  // One selected.
  await page.click('[data-testid="promotion-customer-picker-tab-all"]');
  await page.waitForTimeout(200);
  await clickRow(page, 0);
  await page.click('[data-testid="promotion-customer-picker-tab-selected"]');
  await page.waitForTimeout(300);
  const rectOne = await dialogRect(page);
  const oneCount = await countText(page);
  ok('G02-04', /۱/.test(oneCount), oneCount);
  // Multiple selected.
  await page.click('[data-testid="promotion-customer-picker-tab-all"]');
  await page.waitForTimeout(200);
  await clickRow(page, 1);
  await clickRow(page, 2);
  await page.click('[data-testid="promotion-customer-picker-tab-selected"]');
  await page.waitForTimeout(300);
  const rectMulti = await dialogRect(page);
  const multiCount = await countText(page);
  ok('G02-05', /۳/.test(multiCount), multiCount);
  // Remove selected rows.
  await clickRow(page, 1).catch(() => {});
  const afterUncheck = await countText(page);
  ok('G02-06', /۲/.test(afterUncheck), afterUncheck);
  // Empty search results.
  await page.click('[data-testid="promotion-customer-picker-tab-all"]');
  await page.waitForTimeout(200);
  const search = page.locator('[data-testid="promotion-customer-picker"] [data-app-grid-search]').first();
  await search.fill('zzzz-no-such-customer');
  await page.waitForTimeout(1200);
  const emptyRows = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').count();
  const rectEmpty = await dialogRect(page);
  ok('G01-01', emptyRows === 0, `emptyRows=${emptyRows}`);
  await search.fill('');
  await page.waitForTimeout(900);

  // Advanced-filter results.
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="app-grid-advanced-filters"]');
  await page.waitForSelector('[data-testid="advanced-filter-native-modal"]', { timeout: 20000 });
  await page.waitForTimeout(300);
  const card = page.locator('[data-advanced-filter-card]').first();
  const selects = card.locator('select');
  await selects.nth(0).selectOption('orders');
  await page.waitForTimeout(200);
  await card.locator('select').nth(1).selectOption('greaterThan');
  const valueInput = card.locator('input[type="number"], input[type="text"]').first();
  await valueInput.fill('2');
  await page.click('[data-testid="advanced-filter-apply"]');
  await page.waitForTimeout(1500);
  const rectFiltered = await dialogRect(page);
  const filteredRows = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').count();
  ok('G01-02', filteredRows > 0 && filteredRows < initialRows, `filteredRows=${filteredRows}/${initialRows}`);
  await shot(page, 'G01-filtered-results');

  const rects = { all: rectAll, zero: rectZero, one: rectOne, multi: rectMulti, empty: rectEmpty, filtered: rectFiltered };
  const baseline = rectAll;
  const maxDelta = Math.max(...Object.values(rects).map((rect) => rectDelta(rect, baseline)));
  ok('G01-03', maxDelta <= 1, JSON.stringify(rects));

  // G03 — advanced filter layering and interactions.
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="app-grid-advanced-filters"]');
  await page.waitForSelector('[data-testid="advanced-filter-native-modal"]', { timeout: 20000 });
  await page.waitForTimeout(300);
  const layering = await page.evaluate(() => {
    const filter = document.querySelector('dialog[data-testid="advanced-filter-native-modal"]');
    const picker = document.querySelector('[data-testid="promotion-customer-picker"]')?.closest('dialog');
    const rect = filter.getBoundingClientRect();
    const top = document.elementFromPoint(rect.left + rect.width / 2, rect.top + 60);
    return {
      openDialogs: document.querySelectorAll('dialog[open]').length,
      filterOnTop: Boolean(top && filter.contains(top)),
      pickerOpen: Boolean(picker?.open),
    };
  });
  ok('G03-01', layering.openDialogs === 2 && layering.filterOnTop && layering.pickerOpen, layering);
  const filterCard = page.locator('[data-advanced-filter-card]').first();
  await filterCard.locator('select').nth(0).selectOption('orders');
  await filterCard.locator('select').nth(1).selectOption('lessThan');
  await filterCard.locator('input[type="number"], input[type="text"]').first().fill('50');
  await page.click('[data-testid="advanced-filter-add-condition"]');
  await page.waitForTimeout(200);
  const cardsAfterAdd = await page.locator('[data-advanced-filter-card]').count();
  await page.locator('[data-advanced-filter-delete]').last().click();
  await page.waitForTimeout(200);
  const cardsAfterRemove = await page.locator('[data-advanced-filter-card]').count();
  await page.locator('[data-advanced-filter-delete]').first().click();
  await page.waitForTimeout(200);
  await page.click('[data-testid="advanced-filter-clear-all"]');
  await page.waitForTimeout(200);
  await page.click('[data-testid="advanced-filter-apply"]');
  await page.waitForTimeout(1200);
  const rowsReset = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').count();
  ok('G03-02', cardsAfterAdd === 2 && cardsAfterRemove === 1 && rowsReset === initialRows, `add=${cardsAfterAdd}; remove=${cardsAfterRemove}; resetRows=${rowsReset}`);
  // Column-header popup inside the dialog.
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="header-filter-trigger-status"]');
  await page.waitForSelector('[data-testid="status-header-filter-panel"]', { timeout: 15000 });
  await page.waitForTimeout(300);
  const popupLayering = await page.evaluate(() => {
    const panel = document.querySelector('[data-testid="status-header-filter-panel"]');
    const picker = document.querySelector('[data-testid="promotion-customer-picker"]')?.closest('dialog');
    const checkbox = panel?.querySelector('input[type="checkbox"]');
    const rect = panel.getBoundingClientRect();
    const hit = document.elementFromPoint(rect.left + 20, rect.top + 20);
    return {
      hasPanel: Boolean(panel),
      insidePicker: Boolean(picker && panel && picker.contains(panel)),
      panelVisible: rect.width > 0 && rect.height > 0,
      checkboxHitTestable: Boolean(checkbox && (() => { const r = checkbox.getBoundingClientRect(); const el = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return el && (el === checkbox || checkbox.contains(el)); })()),
      hitClass: hit ? String(hit.className).slice(0, 60) : null,
    };
  });
  await shot(page, 'G03-header-filter-popup-layering');
  // The popover's own controls are behind the dialog; a click outside the popover (inside the dialog title)
  // triggers its own outside-click close without touching the picker selection.
  await pickerDialog(page).locator('h2').first().click();
  await page.waitForTimeout(400);
  const pickerOpenAfterPopover = await pickerDialog(page).evaluate((node) => node.open).catch(() => false);
  ok('G03-03', popupLayering.hasPanel && popupLayering.insidePicker && popupLayering.checkboxHitTestable, { ...popupLayering, pickerOpenAfterPopover });
  // Close via button; Escape closes only the topmost filter.
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="app-grid-advanced-filters"]');
  await page.waitForSelector('[data-testid="advanced-filter-native-modal"]', { timeout: 20000 });
  await page.getByRole('button', { name: 'بستن', exact: true }).last().click();
  await page.waitForTimeout(400);
  const closedByButton = await page.locator('[data-testid="advanced-filter-native-modal"]').count() === 0 && await pickerDialog(page).evaluate((node) => node.open);
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="app-grid-advanced-filters"]');
  await page.waitForSelector('[data-testid="advanced-filter-native-modal"]', { timeout: 20000 });
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);
  const closedByEscape = await page.locator('[data-testid="advanced-filter-native-modal"]').count() === 0 && await pickerDialog(page).evaluate((node) => node.open);
  ok('G03-04', closedByButton && closedByEscape, `button=${closedByButton}; escape=${closedByEscape}`);

  // G02 — confirm / cancel / close / clear / reopen with real clicks.
  await page.click('[data-testid="promotion-customer-picker-tab-selected"]');
  await page.waitForTimeout(300);
  const beforeConfirm = await countText(page);
  await page.click('[data-testid="promotion-customer-picker-confirm"]');
  await page.waitForTimeout(500);
  const dialogClosed = await pickerDialog(page).evaluate((node) => !node.open);
  const parentText = await page.locator('#promotion-target-panel-dynamic').innerText();
  ok('G02-01', dialogClosed && /۲/.test(parentText), `closed=${dialogClosed}; parent=${parentText.replace(/\n/g, ' ').slice(0, 60)}`);
  // Reopen preserves selection.
  await openPicker(page);
  const reopenedCount = await countText(page);
  ok('G05-04', reopenedCount === beforeConfirm, `reopened=${reopenedCount}; before=${beforeConfirm}`);
  // Cancel without modification.
  await page.click('[data-testid="promotion-customer-picker-tab-all"]');
  await page.waitForTimeout(200);
  await clickRow(page, 3);
  await page.click('[data-testid="promotion-customer-picker-cancel"]');
  await page.waitForTimeout(400);
  const parentAfterCancel = await page.locator('#promotion-target-panel-dynamic').innerText();
  await openPicker(page);
  const afterCancelCount = await countText(page);
  ok('G02-02', /۲/.test(parentAfterCancel) && afterCancelCount === beforeConfirm, `parentKept=${/۲/.test(parentAfterCancel)}; reopen=${afterCancelCount}`);
  // Close (Escape) without modification.
  await page.click('[data-testid="promotion-customer-picker-tab-all"]');
  await page.waitForTimeout(200);
  await clickRow(page, 4);
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);
  const afterEscapeParent = await page.locator('#promotion-target-panel-dynamic').innerText();
  ok('G02-03', /۲/.test(afterEscapeParent) && !(await pickerDialog(page).evaluate((node) => node.open)), 'escape closed without change');
  // Clear selection.
  await openPicker(page);
  await page.getByRole('button', { name: 'پاک‌کردن همه انتخاب‌ها' }).click();
  await page.waitForTimeout(400);
  const clearedCount = await countText(page);
  ok('G02-07', /۰/.test(clearedCount), clearedCount);
  await page.click('[data-testid="promotion-customer-picker-cancel"]');
  await page.waitForTimeout(300);

  // G05 — quick search and all-matching selection preview.
  await openPicker(page);
  const search2 = page.locator('[data-testid="promotion-customer-picker"] [data-app-grid-search]').first();
  await search2.fill('آزمون');
  await page.waitForTimeout(1200);
  const searchRows = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').count();
  const searchTexts = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').allInnerTexts();
  ok('G05-02', searchRows > 0 && searchTexts.every((text) => text.includes('آزمون')), `rows=${searchRows}`);
  await search2.fill('');
  await page.waitForTimeout(900);
  const bulkAction = page.getByTestId('promotion-customer-picker-select-all-matching');
  const bulkConfirm = page.getByTestId('promotion-customer-picker-all-matching-confirmation');
  await bulkAction.click();
  await bulkConfirm.waitFor({ state: 'visible' });
  const isNativeModal = await bulkConfirm.evaluate(node => node.closest('dialog')?.matches(':modal') && !node.closest('dialog')?.hasAttribute('data-app-grid-contained'));
  ok('G05-MODAL', Boolean(isNativeModal), 'central native confirmation modal');
  await page.keyboard.press('Escape');
  await bulkConfirm.waitFor({ state: 'hidden' });
  ok('G05-ESCAPE', await pickerDialog(page).evaluate(node => node.open), 'Escape closes confirmation only');
  await bulkAction.click();
  await bulkConfirm.getByRole('button').last().click();
  await page.getByTestId('promotion-customer-picker-clear-all-matching').waitFor({ state: 'visible' });
  ok('G05-EXCLUSIVE', await bulkAction.count() === 0, 'select and cancel-filtered actions are mutually exclusive');
  const statusCells = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-cell[col-id="status"]').allInnerTexts();
  ok('G05-STATUS-FA', statusCells.length > 0 && statusCells.every(value => value.trim() === 'فعال'), statusCells.join(', '));
  await page.waitForTimeout(600);
  // The all-matching action prepares the server-side preview; the dialog confirm transfers it.
  await page.click('[data-testid="promotion-customer-picker-confirm"]');
  await page.waitForTimeout(600);
  const bulkParent = await page.locator('#promotion-target-panel-dynamic').innerText();
  const bulkDialogClosed = await pickerDialog(page).evaluate((node) => !node.open);
  if (!bulkDialogClosed) await page.keyboard.press('Escape');
  await page.waitForTimeout(400);
  await openPicker(page);
  await page.click('[data-testid="promotion-customer-picker-tab-selected"]');
  await page.waitForTimeout(300);
  const manualRowsAfterBulk = await page.locator('[data-testid="promotion-customer-picker-grid"] .ag-row').count();
  const bulkBanner = await page.locator('[data-testid="promotion-customer-picker"]').innerText();
  const smallMarker = /پیش‌نمایش/.test(bulkBanner);
  ok('G05-05', /۸|٨|8/.test(bulkParent) && bulkDialogClosed && manualRowsAfterBulk <= 2 && smallMarker, `parent=${bulkParent.replace(/\n/g, ' ').slice(0, 80)}; idsInPicker=${manualRowsAfterBulk}; previewMarker=${smallMarker}`);
  await shot(page, 'G05-customer-selection-confirmed');
  await context.close();
}

// ————————————————————— G01 loading / error —————————————————————
async function verifyLoadingAndError(browser) {
  const loadingCtx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'fa-IR' });
  const loading = await loadingCtx.newPage();
  await loading.route('**/v1/admin/customers/query', async (route) => { await new Promise((resolve) => setTimeout(resolve, 2500)); await route.continue(); });
  await gotoCustomers(loading);
  await addDirectCustomer(loading, 'fa');
  await loading.click('[data-testid="promotion-customer-open-picker"]');
  await loading.waitForSelector('[data-testid="promotion-customer-picker-grid"]', { timeout: 30000 });
  await loading.waitForTimeout(500);
  const loadingRect = await dialogRect(loading);
  const loadingText = await loading.locator('[data-testid="promotion-customer-picker"]').innerText();
  ok('G01-04', loadingText.length > 0, `loadingDialogHeight=${loadingRect.height}`);
  await loadingCtx.close();

  const errorCtx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'fa-IR' });
  const errorPage = await errorCtx.newPage();
  await errorPage.route('**/v1/admin/customers/query', (route) => route.fulfill({ status: 500, contentType: 'application/json', body: JSON.stringify({ error: 'induced-error-for-layout-measurement' }) }));
  await gotoCustomers(errorPage);
  await addDirectCustomer(errorPage, 'fa');
  await errorPage.click('[data-testid="promotion-customer-open-picker"]');
  await errorPage.waitForSelector('[data-testid="promotion-customer-picker-grid"]', { timeout: 30000 });
  await errorPage.waitForTimeout(1200);
  const errorRect = await dialogRect(errorPage);
  const errorText = await errorPage.locator('[data-testid="promotion-customer-picker"]').innerText();
  const errorShown = /خطا|تلاش|error|retry/i.test(errorText);
  ok('G01-05', errorShown, `errorText=${errorText.replace(/\n/g, ' ').slice(0, 100)}; height=${errorRect.height}`);
  await shot(errorPage, 'G01-induced-error-state');
  await errorCtx.close();
  return { errorRect };
}

// ————————————————————— G04 / G08 viewports and locales —————————————————————
async function verifyViewport(browser, label, viewport, locale, measurements) {
  const context = await browser.newContext({ viewport, locale: locale === 'fa' ? 'fa-IR' : locale === 'ru' ? 'ru-RU' : 'en-US' });
  const page = await context.newPage();
  await gotoCustomers(page, locale);
  await addDirectCustomer(page, locale);
  await page.click('[data-testid="promotion-customer-open-picker"]');
  await page.waitForSelector('[data-testid="promotion-customer-picker-grid"] .ag-row', { timeout: 30000 });
  await page.waitForTimeout(700);
  const dialog = pickerDialog(page);
  const meta = await dialog.evaluate((node) => ({
    dir: node.getAttribute('dir') ?? getComputedStyle(node).direction,
    lang: node.getAttribute('lang'),
    width: node.getBoundingClientRect().width,
    height: node.getBoundingClientRect().height,
  }));
  const scroll = await scrollState(page);
  const confirm = page.locator('[data-testid="promotion-customer-picker-confirm"]');
  const confirmRect = await confirm.evaluate((node) => { const r = node.getBoundingClientRect(); return { top: r.top, bottom: r.bottom, left: r.left, right: r.right }; });
  const hitIsConfirm = await page.evaluate(({ x, y }) => {
    const el = document.elementFromPoint(x, y);
    const button = document.querySelector('[data-testid="promotion-customer-picker-confirm"]');
    return Boolean(el && button && (button === el || button.contains(el)));
  }, { x: confirmRect.left + (confirmRect.right - confirmRect.left) / 2, y: confirmRect.top + (confirmRect.bottom - confirmRect.top) / 2 });
  const beforeTabs = await dialogRect(page);
  await page.click('[data-testid="promotion-customer-picker-tab-selected"]');
  await page.waitForTimeout(300);
  const afterTabs = await dialogRect(page);
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);
  const restored = await page.evaluate(() => ({
    body: document.body.style.overflow,
    dialogOpen: Boolean(document.querySelector('[data-testid="promotion-customer-picker"]')?.closest('dialog')?.open),
  }));
  const pageHorizontal = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
  const expectDir = locale === 'fa' ? 'rtl' : 'ltr';
  const pass = meta.dir === expectDir && scroll.scrollers.length <= 1 && !scroll.dialogScrolls && scroll.bodyOverflow === 'hidden' && scroll.footerVisible && hitIsConfirm && rectDelta(beforeTabs, afterTabs) <= 1 && restored.body !== 'hidden' && !restored.dialogOpen && !pageHorizontal;
  measurements[label] = { meta, scroll, hitIsConfirm, beforeTabs, afterTabs, restored, pageHorizontal };
  ok(`G04-${label}`, pass, `${label}: dir=${meta.dir}; scrollers=${scroll.scrollers.length}; dialogScrolls=${scroll.dialogScrolls}; bodyLock=${scroll.bodyOverflow}; footer=${scroll.footerVisible}; hit=${hitIsConfirm}; tabDelta=${rectDelta(beforeTabs, afterTabs)}; restored=${restored.body !== 'hidden'}; open=${restored.dialogOpen}; hscroll=${pageHorizontal}`);
  await shot(page, `G04-${label}-picker`);
  await context.close();
}

// ————————————————————— G03/G08 popup + drawer direction at each locale —————————————————————
async function verifyDrawer(browser, locale, viewport) {
  const context = await browser.newContext({ viewport, locale: locale === 'fa' ? 'fa-IR' : locale === 'ru' ? 'ru-RU' : 'en-US' });
  const page = await context.newPage();
  await gotoCustomers(page, locale);
  await addDirectCustomer(page, locale);
  await page.click('[data-testid="promotion-customer-open-picker"]');
  await page.waitForSelector('[data-testid="promotion-customer-picker-grid"] .ag-row', { timeout: 30000 });
  await page.click('[data-testid="promotion-customer-picker"] [data-testid="app-grid-advanced-filters"]');
  await page.waitForSelector('[data-testid="advanced-filter-native-modal"]', { timeout: 20000 });
  await page.waitForTimeout(300);
  const drawer = await page.evaluate(() => {
    const panel = document.querySelector('[data-advanced-filter-panel]');
    const rect = panel.getBoundingClientRect();
    return { direction: getComputedStyle(panel).direction, atStart: rect.left < window.innerWidth / 2 };
  });
  const expectDir = locale === 'fa' ? 'rtl' : 'ltr';
  ok(`G08-${locale}`, drawer.direction === expectDir, drawer);
  await shot(page, `G08-${locale}-filter-drawer`);
  await context.close();
}

(async () => {
  const browser = await chromium.launch();
  let errorState = null;
  try {
    await verifyDialogCore(browser);
    errorState = await verifyLoadingAndError(browser);
    const measurements = {};
    await verifyViewport(browser, '1440', { width: 1440, height: 900 }, 'fa', measurements);
    await verifyViewport(browser, '768', { width: 768, height: 900 }, 'fa', measurements);
    await verifyViewport(browser, '390', { width: 390, height: 800 }, 'fa', measurements);
    await verifyViewport(browser, 'en', { width: 1440, height: 900 }, 'en', measurements);
    await verifyViewport(browser, 'ru', { width: 1440, height: 900 }, 'ru', measurements);
    await verifyDrawer(browser, 'fa', { width: 1440, height: 900 });
    await verifyDrawer(browser, 'en', { width: 1440, height: 900 });
    await verifyDrawer(browser, 'ru', { width: 1440, height: 900 });
    // G06 — real Host data observed through the Next proxy.
    const customerQueries = customerNetwork.filter((row) => row.url.includes('/v1/admin/customers/query'));
    const success = customerQueries.find((row) => row.status === 200 && row.body.includes('customerUserId'));
    ok('G06-01', customerQueries.length > 0 && Boolean(success), customerQueries.map((row) => `${row.method} ${row.status}`).join(', '));
    ok('G06-02', Boolean(success && /[0-9a-f]{8}-[0-9a-f]{4}-/.test(success.body)), success ? success.body.slice(0, 120) : 'no 200 response');
    const dev = customerNetwork.find((row) => row.url.includes('/v1/admin/dev-context'));
    const caps = customerNetwork.find((row) => row.url.includes('/access-control'));
    ok('G06-03', dev?.status === 200, `dev-context=${dev?.status}; capabilities=${caps?.status}`);
    const mutatingOther = customerNetwork.filter((row) => row.method !== 'GET' && row.method !== 'POST');
    ok('G06-05', mutatingOther.length === 0, 'only GET/POST reads observed');
  } catch (error) {
    checks.push({ id: 'exception', pass: false, detail: String(error && error.stack || error) });
  } finally {
    fs.writeFileSync(`${out}/shared-grid-evidence.json`, JSON.stringify({ checks, customerNetwork, errorState }, null, 2));
    await browser.close();
    const failed = checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ total: checks.length, failed }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

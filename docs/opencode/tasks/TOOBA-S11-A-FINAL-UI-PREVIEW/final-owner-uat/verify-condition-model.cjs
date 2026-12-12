// FINAL OWNER UAT — immutable condition type and compact headers (G10–G21). Real clicks only.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/final-owner-uat';
const base = 'http://127.0.0.1:3000';
const checks = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });
const toLatin = (text) => (text ?? '').replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)));

async function openRuleBuilder(page, locale = 'fa') {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.click('[data-testid="promotion-preview-nav-conditions"]');
  await page.waitForTimeout(500);
}

async function addCondition(page, faLabel, enLabel) {
  const fa = await page.getByText('انتخاب نوع شرط', { exact: true }).count() > 0;
  await page.getByText(fa ? 'انتخاب نوع شرط' : 'Select condition type', { exact: true }).last().click();
  await page.waitForTimeout(250);
  await page.getByText(fa ? faLabel : enLabel, { exact: true }).first().click();
  await page.waitForTimeout(500);
}

const cards = (page) => page.locator('[data-testid^="promotion-preview-campaign-condition-tree-condition-"]');

async function verifyConditions(browser) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const page = await context.newPage();
  await openRuleBuilder(page);

  // G21 — legacy condition preserved: fixed type header, editable values, no conversion UI.
  const legacyCard = cards(page).first();
  const legacyHeader = await legacyCard.locator('[data-condition-header]').innerText();
  const legacyText = await legacyCard.innerText();
  const legacyChips = await legacyCard.locator('button', { hasText: '×' }).count();
  ok('G21-1', /پیشنهاد/.test(legacyHeader) && legacyChips > 0 && !/تبدیل شرط/.test(await page.locator('body').innerText()), `header=${legacyHeader.replace(/\n/g, ' ')}; chips=${legacyChips}`);
  if (legacyChips > 0) {
    await legacyCard.locator('button', { hasText: '×' }).first().click();
    await page.waitForTimeout(300);
    ok('G21-2', await legacyCard.locator('button', { hasText: '×' }).count() === legacyChips - 1, 'legacy value editable without type conversion');
  }

  // G10/G11 — type selector exists only in the add workflow.
  const typeTriggersInCards = await cards(page).evaluateAll((nodes) => nodes.reduce((sum, node) =>
    sum + [...node.querySelectorAll('button')].filter((button) => /نوع شرط/.test(button.textContent ?? '')).length, 0));
  const addTriggers = await page.getByText('انتخاب نوع شرط', { exact: true }).count();
  ok('G10-1', typeTriggersInCards === 0 && addTriggers >= 1, `cardTypeTriggers=${typeTriggersInCards}; addTriggers=${addTriggers}`);

  await addCondition(page, 'مبلغ سبد خرید', 'Cart amount');
  const numericCard = cards(page).last();
  const numericHeader = await numericCard.locator('[data-condition-header]').innerText();
  const locked = await numericCard.getAttribute('data-condition-type-locked');
  const typeSelectorsInCard = await numericCard.locator('select, [role="combobox"]').evaluateAll((nodes) =>
    nodes.filter((node) => /نوع شرط|Condition type/.test(node.getAttribute('aria-label') ?? '')).length);
  ok('G11-1', /مبلغ سبد خرید/.test(numericHeader) && locked === '' && typeSelectorsInCard === 0, `header=${numericHeader.replace(/\n/g, ' ')}; locked=${locked}`);
  await shot(page, 'condition-numeric');

  // G13 — operator shown once, in the shared header.
  const operatorControls = await numericCard.locator('[data-condition-operator] select, [data-condition-operator] [data-condition-operator-value], [aria-label="عملگر"]').count();
  ok('G13-1', operatorControls === 1, `operatorControls=${operatorControls}`);

  // G19/G14 — numeric bounds and between, values preserved across operator change.
  const inputs = numericCard.locator('input[inputmode]');
  await inputs.first().fill('1000');
  await page.waitForTimeout(200);
  const operatorSelect = numericCard.locator('[data-condition-operator] select').first();
  await operatorSelect.selectOption('between');
  await page.waitForTimeout(300);
  const bounds = numericCard.locator('input[inputmode]');
  const fromAfterBetween = toLatin(await bounds.first().inputValue());
  await bounds.nth(1).fill('2000');
  await page.waitForTimeout(200);
  await numericCard.locator('[data-condition-operator] select').first().selectOption('gt');
  await page.waitForTimeout(300);
  const afterChange = numericCard.locator('input[inputmode]');
  const fromAfterGt = toLatin(await afterChange.first().inputValue());
  const toCount = await afterChange.count();
  ok('G19-1', fromAfterBetween === '1000' && fromAfterGt === '1000' && toCount === 1, `betweenFrom=${fromAfterBetween}; gtFrom=${fromAfterGt}; inputs=${toCount}`);
  await shot(page, 'condition-numeric-bounds');

  // G15 — delete then re-add a different type.
  await numericCard.locator('[data-condition-header]').getByRole('button', { name: 'حذف شرط' }).click();
  await page.waitForTimeout(400);
  const countAfterDelete = await cards(page).count();
  await addCondition(page, 'برند', 'Brand');
  const brandCard = cards(page).last();
  const brandHeader = await brandCard.locator('[data-condition-header]').innerText();
  ok('G15-1', /برند/.test(brandHeader) && countAfterDelete >= 1, `header=${brandHeader.replace(/\n/g, ' ')}`);

  // G16/G12 — offer direct/dynamic; dynamic leaves have fixed field types.
  await addCondition(page, 'پیشنهاد فروش', 'Offer');
  const offerCard = cards(page).last();
  await offerCard.getByRole('button', { name: 'مدیریت انتخاب‌ها' }).click();
  await page.waitForSelector('[data-testid="promotion-condition-offer-selector-grid"] .ag-row', { timeout: 20000 });
  await page.waitForTimeout(400);
  const offerRow = page.locator('[data-testid="promotion-condition-offer-selector-grid"] .ag-row[row-index="0"]');
  await offerRow.locator('.ag-selection-checkbox').first().click();
  await page.click('[data-testid="promotion-condition-offer-selector-confirm"]');
  await page.waitForTimeout(400);
  const offerEditorText = await offerCard.innerText();
  await offerCard.getByTestId('promotion-offer-mode-dynamic').click();
  await page.waitForTimeout(400);
  await offerCard.locator('[data-testid="promotion-offer-add-filter"]').selectOption('salePrice');
  await page.waitForTimeout(500);
  const leaves = offerCard.locator('[data-testid^="promotion-offer-filter-"]').filter({ hasNot: page.locator('[data-testid="promotion-offer-add-filter"]') });
  const salePriceLeaf = offerCard.locator('[data-testid^="promotion-offer-filter-s-"]').last();
  const leafSelects = await salePriceLeaf.locator('select').count();
  const leafHeaderText = (await offerCard.locator('[data-testid^="promotion-offer-filter-condition-"] [data-condition-header]').allInnerTexts()).join(' | ');
  const headerLabelCount = (leafHeaderText.match(/قیمت فروش/g) ?? []).length;
  ok('G16-1', /۱/.test(offerEditorText) && /قیمت فروش/.test(leafHeaderText), `directSelected=${/۱/.test(offerEditorText)}; leafHeader=${leafHeaderText.replace(/\n/g, ' ')}`);
  ok('G12-1', leafSelects === 0 && headerLabelCount >= 1, `leafSelects=${leafSelects}; headerLabels=${headerLabelCount}`);
  const salePriceText = await salePriceLeaf.innerText();
  const filterOptionValues = await offerCard.locator('[data-testid="promotion-offer-add-filter"] option').evaluateAll((nodes) => nodes.map((node) => node.value));
  ok('G22-1', /IRR|ریال ایران/.test(salePriceText) && /ارز کمپین/.test(salePriceText) && !filterOptionValues.includes('currency'), 'currency inheritance visible; no independent currency filter');
  await shot(page, 'condition-offer-dynamic-nested');

  // G20 — nested groups, ALL/ANY/NOT and limits remain functional.
  const addSet = page.getByRole('button', { name: 'افزودن مجموعه' }).last();
  await addSet.click();
  await page.waitForTimeout(500);
  const groupsAfterAdd = await page.locator('[data-testid^="promotion-preview-campaign-condition-tree-group-"]').count();
  const anyButton = page.getByRole('button', { name: 'حداقل یکی' }).first();
  await anyButton.click();
  await page.waitForTimeout(300);
  const anyPressed = await page.getByRole('button', { name: 'حداقل یکی' }).first().getAttribute('aria-pressed');
  const invert = page.getByText('نتیجه برعکس شود', { exact: true }).first();
  const invertVisible = await invert.count();
  ok('G20-1', groupsAfterAdd >= 2 && anyPressed === 'true' && invertVisible >= 1, `groups=${groupsAfterAdd}; any=${anyPressed}; invert=${invertVisible}`);

  // G17/G18 — customer direct/membership/group and excluded criteria (same campaign, customers tab).
  await page.click('[data-testid="promotion-preview-nav-customers"]');
  await page.waitForTimeout(400);
  await page.click('[data-testid="promotion-target-mode-dynamic"]');
  await page.waitForTimeout(300);
  await page.selectOption('[data-testid="promotion-target-include-builder-add-condition"]', { label: 'سطح عضویت' });
  await page.waitForTimeout(400);
  const membershipTrigger = page.locator('[data-testid="promotion-customer-value-membershipTier"]');
  await membershipTrigger.click();
  const membershipDropdown = page.locator('[data-testid="promotion-customer-value-membershipTier-dropdown"]');
  await membershipDropdown.waitFor();
  await membershipDropdown.locator('label').first().locator('input[type="checkbox"]').check();
  await membershipTrigger.click();
  await page.selectOption('[data-testid="promotion-target-include-builder-add-condition"]', { label: 'گروه مشتریان' });
  await page.waitForTimeout(400);
  const groupTrigger = page.locator('[data-testid="promotion-customer-value-customerSegment"]');
  await groupTrigger.click();
  const groupDropdown = page.locator('[data-testid="promotion-customer-value-customerSegment-dropdown"]');
  await groupDropdown.waitFor();
  await groupDropdown.locator('label').first().locator('input[type="checkbox"]').check();
  await groupTrigger.click();
  const includeText = await page.locator('#promotion-target-panel-dynamic').innerText();
  const headerOperatorsCustomer = await page.locator('[data-testid^="promotion-target-include-builder-condition-"] [data-condition-operator]').count();
  ok('G17-1', /۱/.test(includeText) && headerOperatorsCustomer >= 2, `selected=${/۱/.test(includeText)}; headerOperators=${headerOperatorsCustomer}`);
  await shot(page, 'condition-membership-group');
  await page.click('[data-testid="promotion-target-mode-exclude"]');
  await page.waitForTimeout(300);
  await page.selectOption('[data-testid="promotion-target-exclude-builder-add-condition"]', { label: 'گروه مشتریان' });
  await page.waitForTimeout(400);
  const excludeTrigger = page.locator('[data-testid="promotion-customer-value-customerSegment"]').last();
  await excludeTrigger.click();
  const excludeDropdown = page.locator('[data-testid="promotion-customer-value-customerSegment-dropdown"]').last();
  await excludeDropdown.waitFor();
  const excludeRows = excludeDropdown.locator('label');
  const excludeRowCount = await excludeRows.count();
  if (excludeRowCount > 0) await excludeRows.last().locator('input[type="checkbox"]').check();
  await excludeTrigger.click();
  const excludePanel = await page.locator('#promotion-target-panel-exclude').innerText();
  ok('G18-1', /۱/.test(excludePanel), excludePanel.replace(/\n/g, ' ').slice(0, 60));
  await shot(page, 'condition-excluded-customer');
  await context.close();
}

async function verifyLocales(browser) {
  for (const [locale, label] of [['en', 'LTR'], ['ru', 'RU']]) {
    const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: locale === 'en' ? 'en-US' : 'ru-RU' });
    const page = await context.newPage();
    await openRuleBuilder(page, locale);
    await addCondition(page, 'مبلغ سبد خرید', 'Cart amount');
    const card = cards(page).last();
    const header = await card.locator('[data-condition-header]').innerText();
    const typeTriggers = await card.evaluate((node) => [...node.querySelectorAll('button')]. filter((button) => /Condition type/.test(button.textContent ?? '')).length);
    const dir = await page.evaluate(() => document.documentElement.dir);
    ok(`G22-${locale}`, /Cart amount/i.test(header) && typeTriggers === 0 && dir === 'ltr', `header=${header.replace(/\n/g, ' ')}; typeTriggers=${typeTriggers}; dir=${dir}`);
    await shot(page, `condition-${locale}-${label.toLowerCase()}`);
    await context.close();
  }
  const context = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: 'fa-IR' });
  const page = await context.newPage();
  await openRuleBuilder(page);
  await addCondition(page, 'مبلغ سبد خرید', 'Cart amount');
  const card = cards(page).last();
  const headerVisible = await card.locator('[data-condition-header]').isVisible();
  const horizontal = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
  const operatorVisible = await card.locator('[data-condition-operator]').isVisible();
  ok('G22-mobile', headerVisible && operatorVisible && !horizontal, `header=${headerVisible}; operator=${operatorVisible}; hscroll=${horizontal}`);
  await shot(page, 'condition-mobile-390-rtl');
  await context.close();
}

(async () => {
  const browser = await chromium.launch();
  try {
    await verifyConditions(browser);
    await verifyLocales(browser);
  } catch (error) {
    checks.push({ id: 'exception', pass: false, detail: String(error && error.stack || error) });
  } finally {
    fs.writeFileSync(`${out}/condition-model-evidence.json`, JSON.stringify({ checks }, null, 2));
    await browser.close();
    const failed = checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ total: checks.length, failed }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

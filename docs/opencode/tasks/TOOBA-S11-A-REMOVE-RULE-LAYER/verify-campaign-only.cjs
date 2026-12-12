// TOOBA-S11-A REMOVE-RULE-LAYER — browser acceptance (real clicks, existing Next :3000).
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-REMOVE-RULE-LAYER';
const base = 'http://127.0.0.1:3000';
const checks = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

const RULE_PHRASES = ['افزودن قانون', 'حذف قانون', 'تکثیر قانون', 'انتخاب قانون', 'قانون فعال', 'نام قانون', 'قوانین کمپین', 'قانون مستقل', 'Standalone rule', 'Add rule', 'Remove rule', 'Duplicate rule', 'Select rule', 'Active rule', 'Rule name', 'Campaign rules'];

async function openDraft(page, locale = 'fa', owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? '?previewOwner=' + owner : ''}`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-basic"]', { timeout: 60000 });
}

const nav = async (page, tab) => { await page.click(`[data-testid="promotion-preview-nav-${tab}"]`); await page.waitForTimeout(400); };

async function searchGrid(page, text) {
  const search = page.locator('[data-app-grid-search]').first();
  await search.fill(text);
  await search.press('Enter');
  await page.waitForTimeout(900);
}

async function addCondition(page, label) {
  await page.getByText('انتخاب نوع شرط', { exact: true }).last().click();
  await page.waitForTimeout(250);
  await page.getByText(label, { exact: true }).first().click();
  await page.waitForTimeout(500);
}

async function addBenefit(page, type) {
  const before = await page.locator('[data-testid^="benefit-row-"]').count();
  await page.click('[data-testid="benefit-add"]');
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.click('[data-testid="benefit-catalog-' + type + '"]');
  await page.waitForTimeout(400);
  if (type === "percentage") await page.fill('[data-testid="benefit-percent-input"]', "10");
  if (type === "fixed") await page.locator('[data-testid="benefit-editor-fixed"] input[type="number"]').first().fill("10000");
  await page.click('[data-testid="benefit-editor-save"]');
  await page.waitForTimeout(500);
  const after = await page.locator('[data-testid^="benefit-row-"]').count();
  return after > before;
}

async function verifyCore(browser) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const page = await context.newPage();
  page.on('dialog', (dialog) => void dialog.accept());
  await openDraft(page);

  // G01 — no visible Rule authoring controls; final tab order.
  const tabTexts = await page.locator('[data-testid^="promotion-preview-nav-"]').allInnerTexts();
  const workspaceText = await page.locator('[data-testid="promotion-preview-workspace"]').innerText();
  const visibleRulePhrases = RULE_PHRASES.filter((phrase) => workspaceText.includes(phrase));
  const ruleTestids = await page.locator('[data-testid*="rule"]').count();
  const standalone = await page.locator('[data-testid="promotion-preview-standalone"]').count();
  const expected = ['اطلاعات پایه', 'شرایط دریافت', 'مشتریان هدف', 'مزایای تخفیف', 'تأمین مالی', 'محدودیت‌ها', 'آزمایش تخفیف'];
  ok('G01-1', visibleRulePhrases.length === 0 && standalone === 0 && tabTexts.length === 7, `phrases=${visibleRulePhrases.join(',')}; standalone=${standalone}; tabs=${tabTexts.length}`);
  ok('G01-2', JSON.stringify(tabTexts) === JSON.stringify(expected), tabTexts.join(' | '));

  // G02 — conditions bind to the campaign and persist across tabs.
  await nav(page, 'conditions');
  await page.waitForSelector('[data-testid="promotion-preview-condition-builder"]');
  await addCondition(page, 'مبلغ سبد خرید');
  const conditionCardsBefore = await page.locator('[data-testid^="promotion-preview-campaign-condition-tree-condition-"]').count();
  await nav(page, 'rewards');
  await nav(page, 'conditions');
  const conditionCardsAfter = await page.locator('[data-testid^="promotion-preview-campaign-condition-tree-condition-"]').count();
  ok('G02-1', conditionCardsBefore >= 2 && conditionCardsAfter === conditionCardsBefore, `before=${conditionCardsBefore}; after=${conditionCardsAfter}`);
  await shot(page, 'conditions-campaign-level');

  // G03 — multiple benefits inside one campaign.
  await nav(page, 'rewards');
  const addedPercent = await addBenefit(page, 'percentage');
  const addedFixed = await addBenefit(page, 'fixed');
  const benefitCount = await page.locator('[data-testid^="benefit-row-"]').count();
  ok('G03-1', addedPercent && addedFixed && benefitCount >= 3, `benefits=${benefitCount}`);
  const ruleBenefitStatus = await page.locator('[data-testid="promotion-preview-benefit-rule"]').count();
  ok('G03-2', ruleBenefitStatus === 0, 'no rule reference in benefits status');
  await shot(page, 'benefits-campaign-level');

  // G04 — per-benefit funding and overrides.
  await nav(page, 'funding');
  const fundingRows = page.locator('[data-testid^="promotion-preview-funding-benefit-"]');
  const fundingRowCount = await fundingRows.count();
  const firstOverride = page.locator('[data-testid^="promotion-preview-funding-override-"]').first();
  await firstOverride.click();
  await page.waitForTimeout(400);
  const overrideEditors = await page.evaluate(() => [...document.querySelectorAll('[data-testid^="promotion-preview-funding-editor-"]')].filter((node) => !node.parentElement?.closest('[data-testid^="promotion-preview-funding-editor-"]')).length);
  const ruleFundingHeaders = await page.locator('[data-testid^="promotion-preview-funding-rule-"]').count();
  ok('G04-1', fundingRowCount >= 3 && overrideEditors === 1 && ruleFundingHeaders === 0, `rows=${fundingRowCount}; editors=${overrideEditors}; ruleHeaders=${ruleFundingHeaders}`);
  (await page.locator('[data-testid^="promotion-preview-funding-restore-"]').count()) && await page.locator('[data-testid^="promotion-preview-funding-restore-"]').first().click();
  await page.waitForTimeout(300);
  await shot(page, 'funding-campaign-level');

  // G05 — limits bind to the campaign, no rule selection.
  await nav(page, 'limits');
  await page.waitForSelector('[data-testid="promotion-preview-limits"]');
  const limitsRuleSelectors = await (await page.locator('[data-testid="promotion-preview-limits"]')).locator('[data-testid*="rule"]').count();
  const budgetInput = await page.locator('[data-testid="promotion-preview-limits-budget-input"]').count();
  ok('G05-1', limitsRuleSelectors === 0 && budgetInput === 1, `ruleSelectors=${limitsRuleSelectors}; budget=${budgetInput}`);
  await shot(page, 'limits-campaign-level');

  // G06 — simulator consumes campaign-level configuration (combination toggle).
  await nav(page, 'basic');
  const combo = page.locator('[data-testid="preview-combination"] input[type="checkbox"]');
  const comboBefore = await combo.isChecked();
  await combo.setChecked(!comboBefore);
  await nav(page, 'simulator');
  const simText = await page.locator('[data-testid="promotion-preview-simulator"]').innerText();
  const comboWord = comboBefore ? 'خاموش' : 'روشن';
  ok('G06-1', simText.includes(comboWord), `simulator badge reflects campaign combination (${comboWord})`);
  await nav(page, 'basic');
  await combo.setChecked(comboBefore);

  // G07 — save + duplicate + read-only.
  const nameInput = page.locator('input[data-testid^="promotion-preview-name-"]').first();
  await nameInput.fill('کمپین یکپارچه آزمون');
  await page.click('[data-testid="promotion-preview-save-draft"]');
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
  await searchGrid(page, 'کمپین یکپارچه آزمون');
  const row = page.getByRole('row').filter({ hasText: 'کمپین یکپارچه آزمون' }).first();
  const rowExists = await row.count();
  const duplicate = row.locator('[data-testid="app-grid-action-duplicate"]');
  await duplicate.click();
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
  const dupNotice = await page.locator('[data-testid="promotion-preview-notice"]').innerText().catch(() => '');
  await nav(page, 'conditions');
  const dupConditions = await page.locator('[data-testid^="promotion-preview-campaign-condition-tree-condition-"]').count();
  await nav(page, 'rewards');
  const dupBenefits = await page.locator('[data-testid^="benefit-row-"]').count();
  ok('G07-1', rowExists === 1 && /کپی/.test(dupNotice) && dupConditions >= 1 && dupBenefits >= 1, `row=${rowExists}; notice=${dupNotice}; conditions=${dupConditions}; benefits=${dupBenefits}`);
  await page.click('[data-testid="promotion-preview-nav-basic"]');
  await page.getByRole('button', { name: 'بازگشت' }).click();
  await page.waitForTimeout(300);

  // Read-only flow on the same saved campaign (search filter is still active).
  const viewRow = page.getByRole('row').filter({ hasText: 'کمپین یکپارچه آزمون' }).first();
  await viewRow.locator('[data-testid^="promotion-preview-view-"]').first().click();
  await page.waitForSelector('[data-testid="promotion-preview-readonly"]');
  const readOnlyText = await page.locator('[data-testid="promotion-preview-readonly"]').innerText();
  ok('G07-2', /شرایط دریافت/.test(readOnlyText) && /مزایای تخفیف/.test(readOnlyText) && !/قوانین کمپین|Rule/.test(readOnlyText), readOnlyText.replace(/\n/g, ' ').slice(0, 80));
  await shot(page, 'readonly-campaign-level');
  await context.close();
}

async function verifyContexts(browser) {
  for (const [owner, expectSellerMode] of [['single-store', false], ['marketplace-seller', true]]) {
    const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
    const page = await context.newPage();
    await openDraft(page, 'fa', owner);
    const tabs = await page.locator('[data-testid^="promotion-preview-nav-"]').count();
    await page.click('[data-testid="promotion-preview-nav-funding"]');
    const modes = await page.locator('[data-testid="promotion-preview-funding-default-mode"] option').evaluateAll((nodes) => nodes.map((node) => node.value));
    const conditionTab = await page.locator('[data-testid="promotion-preview-nav-conditions"]').count();
    ok(`G12-${owner}`, tabs === 7 && conditionTab === 1 && modes.includes('seller') === expectSellerMode, `tabs=${tabs}; modes=${modes.join(',')}`);
    await context.close();
  }
}

async function verifyLayouts(browser) {
  for (const [locale, width] of [['fa', 1440], ['fa', 768], ['fa', 390], ['en', 1440], ['en', 768], ['en', 390]]) {
    const context = await browser.newContext({ viewport: { width, height: 900 }, locale: locale === 'fa' ? 'fa-IR' : 'en-US' });
    const page = await context.newPage();
    await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: 'networkidle' });
    await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
    await page.click('[data-testid="promotion-preview-nav-conditions"]');
    await page.waitForTimeout(500);
    const metrics = await page.evaluate(() => ({
      dir: document.documentElement.dir,
      hscroll: document.documentElement.scrollWidth > document.documentElement.clientWidth + 1,
      tabs: document.querySelectorAll('[data-testid^="promotion-preview-nav-"]').length,
      builder: Boolean(document.querySelector('[data-testid="promotion-preview-condition-builder"]')),
      ruleText: /Add rule|Active rule|Rule name|افزودن قانون|قانون فعال|نام قانون/.test(document.body.innerText),
    }));
    const expectDir = locale === 'fa' ? 'rtl' : 'ltr';
    ok(`G11-${locale}-${width}`, metrics.dir === expectDir && !metrics.hscroll && metrics.tabs === 7 && metrics.builder && !metrics.ruleText, metrics);
    await context.close();
  }
}

(async () => {
  const browser = await chromium.launch();
  try {
    await verifyCore(browser);
    await verifyContexts(browser);
    await verifyLayouts(browser);
  } catch (error) {
    checks.push({ id: 'exception', pass: false, detail: String(error && error.stack || error) });
  } finally {
    fs.writeFileSync(`${out}/campaign-only-evidence.json`, JSON.stringify({ checks }, null, 2));
    await browser.close();
    const failed = checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ total: checks.length, failed }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

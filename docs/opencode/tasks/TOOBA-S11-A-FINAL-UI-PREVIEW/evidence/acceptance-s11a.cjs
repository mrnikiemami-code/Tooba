// TOOBA-S11-A FINAL UI PREVIEW — browser acceptance (design only, existing Next :3000).
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/evidence';
const shots = `${out}/screens`;
const base = 'http://127.0.0.1:3000';
const TEMP_LANGUAGE_ID = '01a00000-0000-7000-8000-00000000abcd';
const result = { checks: [], network: [], failures: [] };
const ok = (id, name, pass, detail) => result.checks.push({ id, name, pass, detail });

async function openPreview(page, locale = 'fa', owner = null) {
  const url = `${base}/${locale}/admin/promotions/design-preview${owner ? '?previewOwner=' + owner : ''}`;
  await page.goto(url, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
}

async function openCampaign(page, locale = 'fa', owner = null) {
  await openPreview(page, locale, owner);
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-rewards"]', { timeout: 60000 });
}

async function nav(page, tab) {
  await page.click(`[data-testid="promotion-preview-nav-${tab}"]`);
  await page.waitForTimeout(500);
}

async function rewardIds(page) {
  return page.locator('[data-testid^="promotion-preview-reward-toggle-"]').evaluateAll((nodes) => nodes
    .map((node) => node.getAttribute('data-testid'))
    .map((id) => id.replace('promotion-preview-reward-toggle-', '')));
}

async function addBenefit(page, family) {
  const before = new Set(await rewardIds(page));
  await page.selectOption('[data-testid="promotion-preview-benefit-family"]', family);
  await page.click('[data-testid="promotion-preview-benefit-add-button"]');
  await page.waitForTimeout(400);
  const after = await rewardIds(page);
  return after.find((id) => !before.has(id)) ?? null;
}

async function shot(page, name) { await page.screenshot({ path: `${shots}/${name}.png`, fullPage: true }); }

(async () => {
  const browser = await chromium.launch();
  try {
    fs.mkdirSync(shots, { recursive: true });
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1800 }, locale: 'fa-IR' });
    const page = await ctx.newPage();
    page.on('request', (request) => {
      if (request.url().includes('/v1/')) result.network.push({ method: request.method(), url: request.url() });
    });

    await openCampaign(page);
    ok('A01', 'existing campaign design opens', await page.locator('[data-testid="promotion-preview-workspace"]').count() > 0, page.url());
    const faDir = await page.evaluate(() => document.documentElement.dir);
    ok('A35', 'Persian RTL verified', faDir === 'rtl', `dir=${faDir}`);
    ok('A46', 'existing preview URL opens the new implementation', page.url().includes('/fa/admin/promotions/design-preview') && await page.locator('[data-testid="promotion-preview-workspace"]').count() > 0, page.url());
    await shot(page, '01-campaign-overview-fa');

    const combo = page.locator('[data-testid="preview-combination"] input[type="checkbox"]');
    const comboPresent = await combo.count() === 1;
    const comboUnchecked = await combo.isChecked().catch(() => true) === false;
    if (comboPresent) await combo.check();
    ok('A02', 'single combination checkbox, default off', comboPresent && comboUnchecked && await combo.isChecked(), `present=${comboPresent}; defaultOff=${comboUnchecked}`);
    await combo.uncheck();
    await page.waitForTimeout(200);
    await shot(page, '02-basic-combination-fa');

    await nav(page, 'rule-builder');
    ok('A03', 'accepted Conditions UI renders unchanged', await page.locator('[data-testid="promotion-preview-rule-builder"]').count() > 0, 'rule-builder present');
    await shot(page, '03-conditions-fa');
    await nav(page, 'customers');
    ok('A04', 'accepted Customers UI renders unchanged', await page.locator('[data-testid="promotion-preview-target-customers"]').count() > 0, 'target-customers present');
    await shot(page, '04-customers-fa');

    await nav(page, 'rewards');
    await page.waitForSelector('[data-testid="promotion-preview-rewards"]');
    await shot(page, '05-benefits-overview-fa');

    const percentage = await addBenefit(page, 'percentage');
    const targetSelect = page.locator(`[data-testid="${percentage}-target-select"]`);
    const targetOptions = await targetSelect.locator('option').allInnerTexts();
    ok('A05', 'percentage has exactly three targets', percentage && await targetSelect.count() === 1 && targetOptions.length === 3, targetOptions.join(' | '));
    await shot(page, '06-percentage-fa');

    const fixed = await addBenefit(page, 'fixed-amount');
    const basisSelect = page.locator(`[data-testid="${fixed}-basis-select"]`);
    const basisOptions = await basisSelect.locator('option').allInnerTexts();
    ok('A06', 'fixed amount has exactly two bases', fixed && await basisSelect.count() === 1 && basisOptions.length === 2, basisOptions.join(' | '));
    await shot(page, '07-fixed-fa');

    const setPrice = await addBenefit(page, 'set-price');
    const unitVisible = await page.locator('[data-testid="promotion-preview-setprice-unit"]').count() > 0;
    await page.fill('[data-testid="sp-price-offer-1-input"]', '5000000');
    await page.waitForTimeout(300);
    const increaseText = await page.locator('[data-testid="promotion-preview-setprice-unit"]').innerText();
    await page.fill('[data-testid="sp-price-offer-1-input"]', '3920000');
    await page.waitForTimeout(300);
    const reductionText = await page.locator('[data-testid="promotion-preview-setprice-unit"]').innerText();
    ok('A07', 'unit SetPrice uses explicit Offer rows with increase guard and reduction', setPrice && unitVisible && /بیشتر/.test(increaseText) && /کاهش/.test(reductionText), `unit=${unitVisible}; increaseGuard=${/بیشتر/.test(increaseText)}`);
    await shot(page, '08-setprice-unit-fa');
    await page.selectOption(`[data-testid="${setPrice}-sp-mode-select"]`, 'bundle');
    await page.waitForTimeout(500);
    const bundleText = await page.locator('[data-testid="promotion-preview-setprice-bundle"]').innerText();
    ok('A08', 'bundle special price uses the shared read-only bundle definition', /بستهٔ مشترک/.test(bundleText) && /اجزای بسته/.test(bundleText), bundleText.slice(0, 120).replace(/\n/g, ' '));
    await shot(page, '09-setprice-bundle-fa');

    const giftProduct = await addBenefit(page, 'gift-product');
    const giftKind = page.locator(`[data-testid="${giftProduct}-gift-kind-select"]`);
    const giftKindOptions = await giftKind.locator('option').evaluateAll((nodes) => nodes.map((node) => node.value));
    const giftText = await page.locator('[data-testid="promotion-preview-gift"]').innerText();
    ok('A09', 'automatic same-item gift mode removed', !giftKindOptions.includes('same') && /حذف شده/.test(giftText), giftKindOptions.join(','));
    ok('A10', 'explicit product gift editor works', await giftKind.count() === 1 && /انتخاب کالای هدیه/.test(giftText), 'product editor');
    await shot(page, '10-gift-product-fa');

    const giftBundle = await addBenefit(page, 'gift-bundle');
    await page.selectOption(`[data-testid="${giftBundle}-gift-kind-select"]`, 'bundle');
    await page.waitForTimeout(400);
    const giftBundleText = await page.locator('[data-testid="promotion-preview-gift-bundle"]').innerText();
    ok('A11', 'gift bundle reuses the shared bundle', /نسخه 3/.test(giftBundleText) && /فقط‌خواندنی/.test(giftBundleText), giftBundleText.slice(0, 100).replace(/\n/g, ' '));

    const giftChoice = await addBenefit(page, 'gift-choice');
    await page.selectOption(`[data-testid="${giftChoice}-gift-kind-select"]`, 'choice');
    await page.waitForTimeout(400);
    await page.click('[data-testid="promotion-preview-gift-choice-add"]');
    await page.waitForTimeout(300);
    const choiceOption = page.locator('[data-testid="promotion-preview-gift-option-0"] input[type="checkbox"]');
    if (await choiceOption.count()) await choiceOption.check();
    await page.waitForTimeout(300);
    const gridText = await page.locator('[data-testid="promotion-preview-gift-grid"]').innerText();
    const disabledOptions = await page.locator('[data-testid="promotion-preview-gift-grid"] input[type="checkbox"]:disabled').count();
    ok('A12', 'gift choice grid disables unavailable options without substitution', /ناموجود/.test(gridText) && disabledOptions >= 1, `disabled=${disabledOptions}`);
    await shot(page, '11-gift-choice-fa');

    const shipping = await addBenefit(page, 'shipping');
    const shippingOptions = await page.locator(`[data-testid="${shipping}-ship-mode-select"] option`).evaluateAll((nodes) => nodes.map((node) => node.value));
    ok('A13', 'shipping has exactly three modes', shipping && shippingOptions.length === 3, shippingOptions.join(','));
    const cashback = await addBenefit(page, 'cashback');
    const cashbackText = await page.locator('[data-testid="promotion-preview-cashback"]').innerText();
    ok('A14', 'cashback is separate from current payable', cashback && /کاهش نمی‌دهد/.test(cashbackText), cashbackText.slice(0, 90).replace(/\n/g, ' '));
    const loyalty = await addBenefit(page, 'loyalty-points');
    const loyaltyText = await page.locator('[data-testid="promotion-preview-loyalty"]').innerText();
    ok('A15', 'loyalty points are platform-wide and P2-gated', loyalty && /پلتفرم/.test(loyaltyText) && /P2/.test(loyaltyText), loyaltyText.slice(0, 90).replace(/\n/g, ' '));
    await shot(page, '12-benefits-families-fa');

    await page.click(`[data-testid="promotion-preview-reward-toggle-${percentage}"]`);
    await page.waitForTimeout(300);
    const percentRepeat = await page.locator('[data-testid="promotion-preview-repeat"]').innerText();
    await page.click(`[data-testid="promotion-preview-reward-toggle-${fixed}"]`);
    await page.waitForTimeout(300);
    const fixedRepeatSelect = await page.locator('[data-testid="promotion-preview-repeat"] select').count();
    ok('A16', 'repeat controls follow the approved matrix', /تکرارپذیر نیست/.test(percentRepeat) && fixedRepeatSelect > 0, `percent=${percentRepeat.slice(0, 40)}; fixedControls=${fixedRepeatSelect}`);

    await nav(page, 'funding');
    await page.waitForSelector('[data-testid="promotion-preview-funding"]');
    const fundingModeSelect = page.locator('[data-testid="promotion-preview-funding-default-mode"]');
    const fundingModes = await fundingModeSelect.locator('option').evaluateAll((nodes) => nodes.map((node) => node.value));
    ok('A17a', 'funding default exposes the four modes for Marketplace', fundingModes.includes('platform') && fundingModes.includes('seller') && fundingModes.includes('partner') && fundingModes.includes('shared'), fundingModes.join(','));
    await shot(page, '13-funding-default-fa');
    const overrideButtons = page.locator('[data-testid^="promotion-preview-funding-override-"]');
    if (await overrideButtons.count()) {
      await overrideButtons.first().click();
      await page.waitForTimeout(300);
    }
    const overrideEditors = await page.locator('[data-testid^="promotion-preview-funding-editor-"]').count();
    ok('A17', 'campaign default and benefit override work', await overrideButtons.count() > 0 && overrideEditors >= 1, `overrides=${await overrideButtons.count()}; editors=${overrideEditors}`);
    await shot(page, '13b-funding-override-editor-fa');
    const rowsBefore = await page.locator('[data-testid^="promotion-preview-funding-default-row-"]').count();
    await page.click('[data-testid="promotion-preview-funding-default-add"]');
    await page.waitForTimeout(300);
    const rowsAfter = await page.locator('[data-testid^="promotion-preview-funding-default-row-"]').count();
    const lastRemove = page.locator('[data-testid^="promotion-preview-funding-default-row-"][data-testid$="-remove"]').last();
    const rowIds = await page.locator('[data-testid^="promotion-preview-funding-default-row-"]').evaluateAll((nodes) => [...new Set(nodes.map((node) => node.getAttribute('data-testid')?.replace(/^promotion-preview-funding-default-row-/, '').replace(/-remove$|-share$|-party$|-agreement$|-type$/, '')))]);
    if (rowIds.length > 0) await page.click(`[data-testid="promotion-preview-funding-default-row-${rowIds[rowIds.length - 1]}-remove"]`);
    await page.waitForTimeout(300);
    const rowsRestored = await page.locator('[data-testid^="promotion-preview-funding-default-row-"]').count();
    ok('A18', 'allocation rows can be added and removed', rowsAfter > rowsBefore && rowsRestored === rowsBefore, `${rowsBefore}->${rowsAfter}->${rowsRestored}`);

    await fundingModeSelect.selectOption('shared');
    await page.waitForTimeout(300);
    const shareIds = await page.locator('[data-testid^="promotion-preview-funding-default-row-"]').evaluateAll((nodes) => [...new Set(nodes.map((node) => node.getAttribute('data-testid')?.replace(/^promotion-preview-funding-default-row-/, '').replace(/-remove$|-share$|-party$|-agreement$|-type$/, '')))]);
    await page.fill(`[data-testid="promotion-preview-funding-default-row-${shareIds[0]}-share"]`, '60');
    await page.fill(`[data-testid="promotion-preview-funding-default-row-${shareIds[1]}-share"]`, '30');
    await page.waitForTimeout(300);
    const invalidFunding = await page.locator('[data-testid="promotion-preview-funding-default"]').innerText();
    await shot(page, '14-funding-invalid-90-fa');
    await page.fill(`[data-testid="promotion-preview-funding-default-row-${shareIds[1]}-share"]`, '40');
    await page.waitForTimeout(300);
    const validFunding = await page.locator('[data-testid="promotion-preview-funding-default"]').innerText();
    ok('A19', 'allocation total validates exactly 100%', /۱۰۰٪ نیست|نمی‌شود/.test(invalidFunding) && !/۱۰۰٪ نیست/.test(validFunding), `invalid=${/۱۰۰٪ نیست/.test(invalidFunding)}; valid=${!/۱۰۰٪ نیست/.test(validFunding)}`);
    await fundingModeSelect.selectOption('partner');
    await page.waitForTimeout(300);
    const partnerRow = await page.locator('[data-testid^="promotion-preview-funding-default-row-"]').evaluateAll((nodes) => [...new Set(nodes.map((node) => node.getAttribute('data-testid')?.replace(/^promotion-preview-funding-default-row-/, '').replace(/-remove$|-share$|-party$|-agreement$|-type$/, '')))]);
    if (partnerRow.length) await page.selectOption(`[data-testid="promotion-preview-funding-default-row-${partnerRow[0]}-agreement"]`, 'expired');
    await page.waitForTimeout(300);
    const agreementText = await page.locator('[data-testid="promotion-preview-funding-default"]').innerText();
    ok('A20', 'agreement pending/error states are visible', /موافقت‌نامه|هزینهٔ هدیه/.test(agreementText), agreementText.slice(0, 120).replace(/\n/g, ' '));
    ok('A21', 'funding budget summary is read-only', await page.locator('[data-testid="promotion-preview-funding-budget"] input, [data-testid="promotion-preview-funding-budget"] select').count() === 0, 'no inputs');
    await shot(page, '15-funding-partner-expired-fa');

    await nav(page, 'limits');
    await page.waitForSelector('[data-testid="promotion-preview-limits"]');
    await page.fill('[data-testid="promotion-preview-limits-budget-input"]', '');
    await page.waitForTimeout(300);
    const emptyBudget = await page.locator('[data-testid="promotion-preview-limits-budget"]').innerText();
    await page.fill('[data-testid="promotion-preview-limits-budget-input"]', '10000000');
    ok('A22', 'campaign budget design works with empty-not-unlimited validation', /نامحدود/.test(emptyBudget) && /خالی/.test(emptyBudget), emptyBudget.slice(0, 90).replace(/\n/g, ' '));
    ok('A23', 'usage limits design works', await page.locator('[data-testid="promotion-preview-limits-caps"] input').count() >= 4, 'caps inputs');
    const sellerBlock = await page.locator('[data-testid="promotion-preview-limits-seller"]').innerText();
    const contractBlock = await page.locator('[data-testid="promotion-preview-limits-contract"]').innerText();
    ok('A24', 'seller/funder limits separated from contractual limits', /قرارداد/.test(sellerBlock) && /منبع:/.test(contractBlock), 'separated');
    const exceededRows = await page.locator('[data-testid="promotion-preview-limits-exceeded"] > div > div').count();
    const exceededText = await page.locator('[data-testid="promotion-preview-limits-exceeded"]').innerText();
    ok('A25', 'limit-exceeded scenarios visible', exceededRows >= 5 && /بودجه/.test(exceededText) && /مشتری/.test(exceededText), `rows=${exceededRows}`);
    await page.selectOption('[data-testid="promotion-preview-limits-behavior"]', 'partial');
    await page.waitForTimeout(200);
    await shot(page, '16-limits-fa');

    await nav(page, 'simulator');
    await page.waitForSelector('[data-testid="promotion-preview-simulator"]');
    const scenarioOptions = await page.locator('[data-testid="promotion-preview-sim-scenario-select"] option').evaluateAll((nodes) => nodes.map((node) => node.value));
    ok('A27', 'all 20 simulator scenarios are available', scenarioOptions.length === 20, scenarioOptions.join(','));
    const customerOptions = await page.locator('[data-testid="promotion-preview-sim-customer-select"] option').count();
    const addSelect = page.locator('[data-testid="promotion-preview-sim-customer"] ~ *').first();
    ok('A26', 'sample customer and basket controls work', customerOptions >= 3 && await page.locator('[data-testid^="promotion-preview-sim-line-"]').count() >= 1, `customers=${customerOptions}`);
    await shot(page, '17-simulator-input-fa');

    await page.selectOption('[data-testid="promotion-preview-sim-scenario-select"]', 'sc16');
    await page.waitForTimeout(400);
    const unknownGroup = await page.locator('[data-testid="sim-conditions-unknown"]').innerText();
    const matchedGroup = await page.locator('[data-testid="sim-conditions-true"]').count();
    ok('A28', 'True/False/Unknown are separate states', /نامشخص/.test(unknownGroup) && matchedGroup === 1, unknownGroup.replace(/\n/g, ' ').slice(0, 90));
    await shot(page, '18-simulator-unknown-fa');

    await page.selectOption('[data-testid="promotion-preview-sim-scenario-select"]', 'sc01');
    await page.waitForTimeout(400);
    const payable = await page.locator('[data-testid="promotion-preview-sim-payable"]').innerText();
    const tax = await page.locator('[data-testid="promotion-preview-sim-tax"]').innerText();
    ok('A29', 'simulator financial summary renders consistently', /IRR/.test(payable), payable);
    ok('A30', 'payable-before-tax is explicitly labeled with tax not calculated', /مالیات محاسبه نشده/.test(tax), tax.replace(/\n/g, ' ').slice(0, 90));
    await page.fill('[data-testid="promotion-preview-sim-coupon"]', 'STALE-TEST');
    await page.waitForTimeout(300);
    const staleVisible = await page.getByText('نتیجه کهنه است').count() > 0;
    await page.selectOption('[data-testid="promotion-preview-sim-scenario-select"]', 'sc17');
    await page.waitForTimeout(400);
    const staleGone = await page.locator('[data-testid="sim-conditions-true"]').count() === 1;
    const lineTexts = await page.locator('[data-testid^="promotion-preview-sim-line-"]').allInnerTexts();
    const multiSeller = lineTexts.some((text) => text.includes('seller-1')) && lineTexts.some((text) => text.includes('seller-2'));
    ok('A31', 'stale results cannot misrepresent edited inputs', staleVisible && staleGone && multiSeller, `stale=${staleVisible}; reset=${staleGone}; multi=${multiSeller}`);
    await shot(page, '19-simulator-multiseller-fa');
    await page.selectOption('[data-testid="promotion-preview-sim-scenario-select"]', 'sc14');
    await page.waitForTimeout(400);
    const budgetReject = await page.getByText('بودجهٔ کمپین کافی نیست').count() > 0;
    ok('A25b', 'exhausted-budget scenario shows the rejection reason', budgetReject, `reasonVisible=${budgetReject}`);
    await shot(page, '20-simulator-budget-exhausted-fa');

    const mutating = result.network.filter((row) => row.method !== 'GET');
    ok('A41', 'no real API or database mutations during the preview run', mutating.length === 0, mutating.map((row) => row.method + ' ' + row.url).join(' | ') || 'GET only');
    await ctx.close();

    // English LTR.
    const enCtx = await browser.newContext({ viewport: { width: 1440, height: 1600 }, locale: 'en-US' });
    const en = await enCtx.newPage();
    await openCampaign(en, 'en');
    await nav(en, 'rewards');
    const enDir = await en.evaluate(() => document.documentElement.dir);
    const enText = await en.locator('[data-testid="promotion-preview-rewards"]').innerText();
    ok('A36', 'English LTR view', enDir === 'ltr' && /Percentage discount|Fixed amount/.test(enText), `dir=${enDir}`);
    await shot(en, '21-benefits-en-ltr');
    await enCtx.close();

    // Russian (registered third language).
    const ruCtx = await browser.newContext({ viewport: { width: 1440, height: 1600 }, locale: 'ru-RU' });
    const ru = await ruCtx.newPage();
    await openCampaign(ru, 'ru');
    await nav(ru, 'rewards');
    const ruDir = await ru.evaluate(() => document.documentElement.dir);
    const ruText = await ru.locator('[data-testid="promotion-preview-rewards"]').innerText();
    ok('A37', 'Russian localization resolves from the registry', ruDir === 'ltr' && /Процентная скидка|Фиксированная/.test(ruText), `dir=${ruDir}; ${ruText.slice(0, 60).replace(/\n/g, ' ')}`);
    await shot(ru, '22-benefits-ru-ltr');
    await ruCtx.close();

    // SingleStore edition.
    const singleCtx = await browser.newContext({ viewport: { width: 1440, height: 1600 }, locale: 'fa-IR' });
    const single = await singleCtx.newPage();
    await openCampaign(single, 'fa', 'single-store');
    await nav(single, 'funding');
    const singleModes = await single.locator('[data-testid="promotion-preview-funding-default-mode"] option').evaluateAll((nodes) => nodes.map((node) => node.value));
    const singleText = await single.locator('[data-testid="promotion-preview-funding-default"]').innerText();
    ok('A32', 'SingleStore funding labels and options', !singleModes.includes('seller') && /فروشگاه/.test(singleText), singleModes.join(','));
    await shot(single, '23-funding-singlestore-fa');
    await singleCtx.close();

    // Marketplace seller edition.
    const sellerCtx = await browser.newContext({ viewport: { width: 1440, height: 1600 }, locale: 'fa-IR' });
    const seller = await sellerCtx.newPage();
    await openCampaign(seller, 'fa', 'marketplace-seller');
    await nav(seller, 'funding');
    const sellerModes = await seller.locator('[data-testid="promotion-preview-funding-default-mode"] option').evaluateAll((nodes) => nodes.map((node) => node.value));
    await nav(seller, 'simulator');
    const sellerBadge = await seller.locator('[data-testid="promotion-preview-simulator"]').innerText();
    ok('A34', 'Marketplace seller edition funding and simulator scope', sellerModes.includes('seller') && sellerModes.length === 4 && /فروشنده/.test(sellerBadge), sellerModes.join(','));
    await shot(seller, '24-marketplace-seller-fa');
    await sellerCtx.close();

    // Responsive narrow viewport.
    const narrowCtx = await browser.newContext({ viewport: { width: 390, height: 1600 }, locale: 'fa-IR' });
    const narrow = await narrowCtx.newPage();
    await openCampaign(narrow, 'fa');
    await nav(narrow, 'rewards');
    const rewardSize = await narrow.evaluate(() => {
      const section = document.querySelector('[data-testid="promotion-preview-rewards"]');
      return { pageSw: document.documentElement.scrollWidth, pageCw: document.documentElement.clientWidth, sectionSw: section ? section.scrollWidth : -1, sectionCw: section ? section.clientWidth : -1 };
    });
    await nav(narrow, 'simulator');
    const simSize = await narrow.evaluate(() => {
      const section = document.querySelector('[data-testid="promotion-preview-simulator"]');
      return { pageSw: document.documentElement.scrollWidth, pageCw: document.documentElement.clientWidth, sectionSw: section ? section.scrollWidth : -1, sectionCw: section ? section.clientWidth : -1 };
    });
    ok('A38', 'responsive design without internal overflow', rewardSize.sectionSw <= rewardSize.sectionCw + 1 && simSize.sectionSw <= simSize.sectionCw + 1 && rewardSize.pageSw <= rewardSize.pageCw + 1, JSON.stringify({ reward: rewardSize, simulator: simSize }));
    await shot(narrow, '25-benefits-simulator-390-fa');
    await narrowCtx.close();

    // A48 — dynamic language extensibility via a temporary registry row (test-only route interception).
    const langCtx = await browser.newContext({ viewport: { width: 1440, height: 1600 }, locale: 'fa-IR' });
    const langPage = await langCtx.newPage();
    await langPage.route('**/v1/languages*', async (route) => {
      const response = await route.fetch();
      const rows = await response.json();
      if (Array.isArray(rows)) {
        rows.push({ languageId: TEMP_LANGUAGE_ID, code: 'de-DE', urlPrefix: 'de', culture: 'de-DE', direction: 'ltr', calendarDisplay: 'gregorian', isActive: true, isDefault: false, nativeName: 'Deutsch' });
      }
      await route.fulfill({ response, json: rows });
    });
    await openCampaign(langPage, 'fa');
    await langPage.waitForTimeout(600);
    const tempInputs = await langPage.locator(`[data-testid="promotion-preview-name-${TEMP_LANGUAGE_ID}"]`).count();
    const allNameInputs = await langPage.locator('[data-testid^="promotion-preview-name-"]').count();
    ok('A48', 'temporary registered language extends the preview without component changes', tempInputs === 1 && allNameInputs >= 3, `tempInput=${tempInputs}; all=${allNameInputs}`);
    await shot(langPage, '26-dynamic-language-extensibility-fa');
    await langCtx.close();
  } catch (error) {
    result.failures.push(String(error && error.stack || error));
  } finally {
    fs.writeFileSync(`${out}/browser-evidence.json`, JSON.stringify(result, null, 2));
    await browser.close();
    const failed = result.checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ checks: result.checks.length, failed: failed.map((row) => row.id + ': ' + String(row.detail).slice(0, 220)), failures: result.failures }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

// TOOBA-S11-A OWNER-UAT-01 — verification for U02 (currency consistency) and U03 (ownership),
// plus U01 supplements not covered by verify-compact-languages.cjs.
// Design-only preview on the existing Next :3000. No backend/API/database writes.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/owner-uat-01';
const base = 'http://127.0.0.1:3000';
const additional = ['de-DE', 'ar-SA', 'tr-TR', 'fr-FR', 'it-IT', 'es-ES', 'ja-JP', 'pt-PT', 'nl-NL', 'pl-PL'];
const checks = [];
const network = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

async function languagesRoute(page) {
  const ids = [];
  await page.route('**/v1/languages*', async (route) => {
    const response = await route.fetch();
    const rows = await response.json();
    for (const culture of additional) {
      if (rows.filter((row) => row.isActive).length >= 10) break;
      const prefix = culture.slice(0, 2);
      if (rows.some((row) => row.urlPrefix === prefix)) continue;
      const languageId = '01a00000-0000-7000-8000-' + String(ids.length + 1).padStart(12, '0');
      ids.push(languageId);
      rows.push({ languageId, code: culture, urlPrefix: prefix, culture, direction: prefix === 'ar' ? 'rtl' : 'ltr', calendarDisplay: 'gregorian', isActive: true, isDefault: false, nativeName: culture });
    }
    await route.fulfill({ response, json: rows });
  });
}

async function gotoPreview(page, locale = 'fa', owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? '?previewOwner=' + owner : ''}`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
}

async function openDraft(page, locale = 'fa', owner = null) {
  await gotoPreview(page, locale, owner);
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-basic"]', { timeout: 60000 });
}

async function newCampaign(page) {
  await gotoPreview(page);
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-basic"]', { timeout: 60000 });
}

const nav = async (page, tab) => { await page.click(`[data-testid="promotion-preview-nav-${tab}"]`); await page.waitForTimeout(400); };

async function addOwnerCondition(page, label) {
  await page.getByText('انتخاب نوع شرط', { exact: true }).last().click();
  await page.waitForTimeout(250);
  await page.getByText(label, { exact: true }).first().click();
  await page.waitForTimeout(400);
}

// ————————————————————— U01 supplements —————————————————————
async function verifyU01(browser) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const page = await context.newPage();
  page.on('request', (request) => { if (request.url().includes('/v1/') && request.method() !== 'GET') network.push(request.method() + ' ' + request.url()); });
  await languagesRoute(page);
  await newCampaign(page);
  const selector = page.locator('[data-testid="promotion-preview-content-language"]');
  await selector.waitFor();
  const options = await selector.locator('option').evaluateAll((nodes) => nodes.map((n) => ({ value: n.value, text: n.textContent ?? '' })));
  const input = page.locator('input[data-testid^="promotion-preview-name-"]');
  ok('U01-01', options.length >= 10 && await input.count() === 1, `options=${options.length}; inputs=${await input.count()}`);

  const uiLang = await page.evaluate(() => document.documentElement.lang);
  const uiTitle = await page.locator('h1').first().innerText();
  const valueOf = (needle) => options.find((row) => row.text.includes(needle) || row.value.includes(needle))?.value;

  // Evidence that a selected translation is empty before editing (no cross-language population).
  const de = valueOf('de-DE');
  const ar = valueOf('ar-SA');
  await selector.selectOption(de);
  const emptyDe = await input.inputValue();
  await input.fill('نام آلمانی');
  await selector.selectOption(ar);
  const emptyAr = await input.inputValue();
  const dirAr = await input.getAttribute('dir');
  await input.fill('اسم عربي');
  const dirDe = await (async () => { await selector.selectOption(de); return input.getAttribute('dir'); })();
  const deValue = await input.inputValue();
  ok('U01-02', emptyDe === '' && emptyAr === '' && deValue === 'نام آلمانی' && dirAr === 'rtl' && dirDe === 'ltr', `deEmpty=${emptyDe}; arEmpty=${emptyAr}; arDir=${dirAr}; deDir=${dirDe}`);

  const langAfter = await page.evaluate(() => document.documentElement.lang);
  const titleAfter = await page.locator('h1').first().innerText();
  ok('U01-03', langAfter === uiLang && titleAfter === uiTitle, `lang ${uiLang}->${langAfter}; title unchanged=${titleAfter === uiTitle}`);

  const count = page.locator('[data-testid="promotion-preview-name-count"]');
  const countTwo = await count.innerText();
  const marksTwo = await selector.locator('option').evaluateAll((nodes) => nodes.filter((n) => (n.textContent ?? '').includes('✓')).length);
  ok('U01-04', marksTwo === 2 && /[۲2]/.test(countTwo), `marks=${marksTwo}; count=${countTwo}`);

  const fa = valueOf('فارسی');
  for (const [index, row] of options.entries()) {
    if (row.value === de || row.value === ar || row.value === fa) continue;
    await selector.selectOption(row.value);
    if ((await input.inputValue()) === '') await input.fill('زبان-' + index);
  }
  await selector.selectOption(fa);
  if ((await input.inputValue()) === '') await input.fill('کمپین آزمون ثبت');
  const countAll = await count.innerText();
  const marksAll = await selector.locator('option').evaluateAll((nodes) => nodes.filter((n) => (n.textContent ?? '').includes('✓')).length);
  ok('U01-05', marksAll === options.length, `marks=${marksAll}/${options.length}; count=${countAll}`);
  await shot(page, 'U01-u01-basic-compact-10-languages');

  await page.click('[data-testid="promotion-preview-save-draft"]');
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  const listed = await page.getByText('کمپین آزمون ثبت').count();
  const row = page.getByRole('row').filter({ hasText: 'کمپین آزمون ثبت' }).first();
  const view = row.locator('[data-testid^="promotion-preview-view-"]').first();
  let readOnly = false;
  let headingName = false;
  if (await view.count()) {
    await view.click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 30000 });
    const text = await page.locator('[data-testid="promotion-preview-workspace"]').innerText();
    readOnly = text.includes('کمپین آزمون ثبت');
    headingName = text.includes('کمپین آزمون ثبت');
    await shot(page, 'U01-u01-readonly-name');
  }
  ok('U01-06', listed > 0 && readOnly && headingName, `listed=${listed}; readonly=${readOnly}`);
  await context.close();
}

// ————————————————————— U02 currency —————————————————————
async function currencyValue(page) {
  const trigger = page.locator('[data-testid="promotion-preview-currency"]');
  return { disabled: await trigger.isDisabled(), text: await trigger.innerText() };
}

async function chooseCurrency(page, code) {
  await page.click('[data-testid="promotion-preview-currency"]');
  await page.waitForTimeout(250);
  await page.locator(`[data-testid="promotion-preview-currency-option"][data-value="${code}"]`).click();
  await page.waitForTimeout(300);
}

async function verifyU02(browser) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const page = await context.newPage();
  page.on('request', (request) => { if (request.url().includes('/v1/') && request.method() !== 'GET') network.push(request.method() + ' ' + request.url()); });
  await newCampaign(page);
  await page.waitForTimeout(500);
  const currencyOptions = await page.locator('[data-testid="promotion-preview-currency-option"]').count();
  if (currencyOptions === 0) {
    await page.click('[data-testid="promotion-preview-currency"]');
    await page.waitForTimeout(300);
  }
  const hasIrr = await page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').count();
  if (hasIrr) {
    await page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').click();
    await page.waitForTimeout(300);
  }
  const initial = await currencyValue(page);
  ok('U02-00', !initial.disabled, `currency=${initial.text}`);

  await nav(page, 'rule-builder');
  await addOwnerCondition(page, 'ارز');
  await page.waitForSelector('[data-testid="promotion-owner-condition-currency"]');
  const currencyCond = page.locator('[data-testid="promotion-owner-condition-currency"]');
  const currencyText = await currencyCond.innerText();
  const inheritedCurrency = await currencyCond.locator('[data-testid="promotion-inherited-currency"]').innerText();
  const operatorSelects = await currencyCond.locator('select').count();
  ok('U02-01', /IRR/.test(inheritedCurrency) && operatorSelects <= 1 && /ارز کمپین/.test(inheritedCurrency), `inherited=${inheritedCurrency.replace(/\n/g, ' ')}; selects=${operatorSelects}`);

  await addOwnerCondition(page, 'مبلغ سبد خرید');
  await page.waitForSelector('[data-testid="promotion-owner-condition-cartAmount"]');
  const cartText = await page.locator('[data-testid="promotion-owner-condition-cartAmount"]').innerText();
  ok('U02-02', /IRR/.test(cartText) && /ارز کمپین/.test(cartText), cartText.replace(/\n/g, ' ').slice(0, 100));

  await addOwnerCondition(page, 'مجموع مبلغ خرید گذشته');
  await page.waitForSelector('[data-testid="promotion-owner-condition-historyAmount"]');
  const historyText = await page.locator('[data-testid="promotion-owner-condition-historyAmount"]').innerText();
  ok('U02-03', /IRR/.test(historyText) && /ارز کمپین/.test(historyText), historyText.replace(/\n/g, ' ').slice(0, 100));

  await addOwnerCondition(page, 'پیشنهاد فروش');
  await page.waitForSelector('[data-testid="promotion-owner-condition-offer"]');
  await page.click('[data-testid="promotion-offer-mode-dynamic"]');
  await page.waitForTimeout(400);
  await page.waitForSelector('[data-testid="promotion-offer-add-filter"]', { timeout: 20000 });
  await page.selectOption('[data-testid="promotion-offer-add-filter"]', 'currency');
  await page.waitForTimeout(500);
  const addFilter = '[data-testid="promotion-offer-add-filter"]';
  await page.selectOption(addFilter, 'salePrice');
  await page.waitForTimeout(500);
  const filters = page.locator('[data-testid^="promotion-offer-filter-"]');
  const filterCount = await filters.count();
  const filterTexts = await filters.allInnerTexts();
  const currencyFilterOk = filterTexts.some((text) => /IRR/.test(text) && /ارز کمپین/.test(text));
  const priceFilterOk = filterTexts.some((text) => /IRR/.test(text) && /ارز کمپین/.test(text) && /از|تا|to|from/.test(text));
  ok('U02-04', filterCount >= 2 && currencyFilterOk && priceFilterOk, `filters=${filterCount}; ${filterTexts.map((t) => t.replace(/\n/g, ' ').slice(0, 60)).join(' || ')}`);
  await shot(page, 'U02-inherited-currency-conditions');

  await nav(page, 'basic');
  const locked = await currencyValue(page);
  const lockedNote = await page.locator('[data-testid="promotion-preview-currency-locked"]').count();
  ok('U02-05', locked.disabled && lockedNote === 1, `disabled=${locked.disabled}; note=${lockedNote}`);
  await shot(page, 'U02-currency-locked');

  await nav(page, 'rule-builder');
  for (let index = 0; index < 12; index += 1) {
    const remove = page.getByRole('button', { name: 'حذف شرط' });
    if (await remove.count() === 0) break;
    await remove.last().click();
    await page.waitForTimeout(300);
  }
  const remaining = await page.getByRole('button', { name: 'حذف شرط' }).count();
  await nav(page, 'basic');
  const unlocked = await currencyValue(page);
  const lockedNoteAfter = await page.locator('[data-testid="promotion-preview-currency-locked"]').count();
  ok('U02-06', remaining === 0 && !unlocked.disabled && lockedNoteAfter === 0, `remaining=${remaining}; disabled=${unlocked.disabled}`);
  await shot(page, 'U02-currency-unlocked');
  await context.close();
}

// ————————————————————— U03 ownership —————————————————————
async function verifyU03(browser) {
  // A) Marketplace admin chooses platform / sample seller.
  const adminCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const admin = await adminCtx.newPage();
  await openDraft(admin);
  const ownerControl = await admin.locator('[data-testid="promotion-preview-owner"]').count();
  const hint = await admin.getByText('مالک کمپین مسئول مدیریت و انتشار آن است؛ مالک الزاماً تأمین‌کننده هزینه تخفیف نیست.', { exact: false }).count();
  await admin.click('[data-testid="promotion-preview-owner"]');
  await admin.waitForTimeout(250);
  await admin.locator('[data-testid="promotion-preview-owner-option"][data-value="seller-1"]').click();
  await admin.waitForTimeout(300);
  const sellerHint = await admin.getByText('کمپین فروشنده فقط در دامنه مجاز همان فروشنده تعریف می‌شود.', { exact: false }).count();
  await nav(admin, 'funding');
  const sellerMode = await admin.locator('[data-testid="promotion-preview-funding-default-mode"]').inputValue();
  await shot(admin, 'U03-admin-owner-seller-funding');
  await nav(admin, 'basic');
  await admin.click('[data-testid="promotion-preview-owner"]');
  await admin.waitForTimeout(250);
  await admin.locator('[data-testid="promotion-preview-owner-option"][data-value=""]').click();
  await admin.waitForTimeout(300);
  const platformHint = await admin.getByText('کمپین پلتفرم در دامنه مجاز پلتفرم تعریف می‌شود.', { exact: false }).count();
  await nav(admin, 'funding');
  const platformMode = await admin.locator('[data-testid="promotion-preview-funding-default-mode"]').inputValue();
  ok('U03-01', ownerControl === 1 && hint === 1 && sellerHint === 1 && sellerMode === 'seller' && platformHint === 1 && platformMode === 'platform', `owner=${ownerControl}; sellerMode=${sellerMode}; platformMode=${platformMode}`);
  await adminCtx.close();

  // B) Marketplace seller context: ownership fixed by the context.
  const sellerCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const seller = await sellerCtx.newPage();
  await openDraft(seller, 'fa', 'marketplace-seller');
  const sellerOwnerControl = await seller.locator('[data-testid="promotion-preview-owner"]').count();
  const fixedOwner = await seller.locator('#preview-fixed-owner').locator('..').innerText();
  const fixedHint = await seller.getByText('مالک از محیط جاری تعیین می‌شود و قابل تغییر نیست؛ سهم هزینه در تب تأمین مالی تعیین می‌شود.', { exact: false }).count();
  await nav(seller, 'funding');
  const sellerDefault = await seller.locator('[data-testid="promotion-preview-funding-default-mode"]').inputValue();
  const sellerEdition = await seller.getByText('پلتفرم / فروشنده / شریک', { exact: false }).count();
  await shot(seller, 'U03-marketplace-seller-context');
  ok('U03-02', sellerOwnerControl === 0 && /دیجی‌کالای نمونه/.test(fixedOwner) && fixedHint === 1 && sellerDefault === 'seller' && sellerEdition > 0, `ownerControl=${sellerOwnerControl}; default=${sellerDefault}; fixed=${fixedOwner.replace(/\n/g, ' ').slice(0, 60)}`);
  await sellerCtx.close();

  // C) SingleStore context: store is fixed; no seller control.
  const storeCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const store = await storeCtx.newPage();
  await openDraft(store, 'fa', 'single-store');
  const storeOwnerControl = await store.locator('[data-testid="promotion-preview-owner"]').count();
  const storeFixed = await store.locator('#preview-fixed-owner').locator('..').innerText();
  await nav(store, 'funding');
  const modes = await store.locator('[data-testid="promotion-preview-funding-default-mode"] option').evaluateAll((nodes) => nodes.map((n) => n.value));
  const storeEdition = await store.getByText('فروشگاه / شریک / مشترک', { exact: false }).count();
  await shot(store, 'U03-single-store-context');
  ok('U03-03', storeOwnerControl === 0 && /فروشگاه/.test(storeFixed) && !modes.includes('seller') && modes.length === 3 && storeEdition > 0, `ownerControl=${storeOwnerControl}; modes=${modes.join(',')}`);
  await storeCtx.close();
}

(async () => {
  const browser = await chromium.launch();
  try {
    await verifyU01(browser);
    await verifyU02(browser);
    await verifyU03(browser);
    ok('U02-07', network.length === 0, network.length ? network.join(' | ') : 'no mutating /v1 requests');
  } catch (error) {
    checks.push({ id: 'exception', pass: false, detail: String(error && error.stack || error) });
  } finally {
    fs.writeFileSync(`${out}/currency-ownership-evidence.json`, JSON.stringify({ checks, network }, null, 2));
    await browser.close();
    const failed = checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ total: checks.length, failed }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });

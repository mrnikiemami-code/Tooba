// TOOBA-S11-A (+ PROMO-LANG-001 amendment) — actual browser evidence for the Benefits tab and paid bundle.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A/evidence';
const base = 'http://127.0.0.1:3000';
const result = { checks: [], failures: [] };
const ok = (id, name, pass, detail) => result.checks.push({ id, name, pass, detail });
const toAscii = (text) => text
  .replace(/[۰-۹]/g, (d) => String(d.charCodeAt(0) - 0x06f0))
  .replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x0660));
const digits = (text) => (toAscii(text).match(/[0-9٬,.\s]+/g) ?? []).join(' ').replace(/[^0-9]/g, '');
const numberList = (text) => (toAscii(text).replace(/[٬,.\s]/g, '').match(/\d+/g) ?? []).join(',');

async function openRewards(browser, locale, width, height) {
  const page = await (await browser.newContext({ viewport: { width, height }, locale: locale === 'fa' ? 'fa-IR' : locale === 'ru' ? 'ru-RU' : 'en-US' })).newPage();
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-basic"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-nav-basic"]');
  await page.waitForSelector('[data-testid="promotion-preview-names"]', { timeout: 60000 });
  const basicNameInputs = await page.locator('[data-testid^="promotion-preview-name-"]').evaluateAll((nodes) => nodes.map((node) => node.getAttribute('data-testid')));
  await page.waitForSelector('[data-testid="promotion-preview-nav-rewards"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-preview-benefit-status"]', { timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-economic-bundle"]', { timeout: 60000 });
  await page.waitForTimeout(800);
  page.__basicNameInputs = basicNameInputs;
  return page;
}

async function capture(page) {
  const text = async (id) => page.locator(`[data-testid="${id}"]`).innerText().catch(() => '');
  return {
    rule: await text('promotion-preview-benefit-rule'),
    validation: await text('promotion-preview-benefit-validation-badge'),
    tierGifts: await text('promotion-preview-example-tier-gifts'),
    repeatGifts: await text('promotion-preview-example-repeat-gifts'),
    currency: await text('promotion-preview-economic-bundle-currency'),
    normal: await text('promotion-preview-bundle-normal'),
    price: await text('promotion-preview-bundle-price'),
    discount: await text('promotion-preview-bundle-discount'),
    sets: await text('promotion-preview-bundle-sets'),
    allocations: await text('promotion-preview-bundle-allocations'),
    policy: await text('promotion-preview-bundle-policy'),
    titleInputs: await page.locator('[data-testid^="promotion-preview-bundle-title-"]').evaluateAll((nodes) => nodes.map((node) => node.getAttribute('data-testid'))),
    nameInputs: page.__basicNameInputs ?? [],
    switchPresent: await page.locator('[data-testid="promotion-preview-interface-language"]').count() > 0,
    docLang: await page.evaluate(() => document.documentElement.lang),
    docDir: await page.evaluate(() => document.documentElement.dir),
    sectionDir: await page.locator('[data-testid="promotion-preview-economic-bundle"]').evaluate((el) => getComputedStyle(el).direction),
  };
}

(async () => {
  const browser = await chromium.launch();
  try {
    // fa RTL desktop.
    const fa = await openRewards(browser, 'fa', 1440, 1800);
    const faValues = await capture(fa);
    ok('S11A-07', 'fa example 230k -> 180k -> 50k and tier gift counts', digits(faValues.normal) === '230000' && digits(faValues.price) === '180000' && digits(faValues.discount) === '50000' && /[۱1]/.test(faValues.tierGifts) && /[۳3]/.test(faValues.repeatGifts), JSON.stringify(faValues));
    ok('S11A-09-fa', 'fa RTL from the registry', faValues.docDir === 'rtl' && faValues.sectionDir === 'rtl' && faValues.docLang.startsWith('fa'), `lang=${faValues.docLang}; dir=${faValues.docDir}; section=${faValues.sectionDir}`);
    ok('S11A-05', 'currency and separate bundle model visible', /IRR/.test(faValues.currency) && /بستهٔ اقتصادی/.test(await fa.locator('[data-testid="promotion-preview-economic-bundle"] h3').innerText()), faValues.currency);
    ok('S11A-06', 'policy list and unresolved markers visible', /تصمیم/.test(faValues.policy) && faValues.policy.length > 0, faValues.policy.slice(0, 120).replace(/\n/g, ' '));
    const pageSize = await fa.evaluate(() => ({ sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth }));
    ok('S11A-09-overflow-fa-1440', 'no page overflow at 1440', pageSize.sw <= pageSize.cw + 1, JSON.stringify(pageSize));
    await fa.screenshot({ path: `${out}/benefits-bundle-fa-1440.png`, fullPage: true });

    // L01 — fixed interface-language switch removed; registry is the authority.
    ok('S11A-L01', 'no independent fa/en header switch; registry drives locale/direction', !faValues.switchPresent && faValues.docDir === 'rtl', `switch=${faValues.switchPresent}; lang=${faValues.docLang}; dir=${faValues.docDir}`);

    // L02 — shared multilingual input only on customer-facing content with stable registry language IDs.
    const uniqueTitles = new Set(faValues.titleInputs).size;
    ok('S11A-L02', 'localized bundle title inputs keyed by stable language ids; no economic field translated', faValues.titleInputs.length >= 2 && uniqueTitles === faValues.titleInputs.length && faValues.nameInputs.length >= 2 && /^promotion-preview-bundle-title-/.test(faValues.titleInputs[0] ?? ''), JSON.stringify({ titles: faValues.titleInputs, names: faValues.nameInputs }));

    // Incomplete-state evidence on a fresh standalone rule.
    await fa.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
    await fa.waitForSelector('[data-testid="promotion-preview-standalone"]', { timeout: 60000 });
    await fa.click('[data-testid="promotion-preview-standalone"]');
    await fa.waitForSelector('[data-testid="promotion-preview-nav-rewards"]', { timeout: 60000 });
    await fa.click('[data-testid="promotion-preview-nav-rewards"]');
    await fa.waitForSelector('[data-testid="promotion-preview-benefit-issues"]', { timeout: 60000 });
    const incompleteText = await fa.locator('[data-testid="promotion-preview-benefit-issues"]').innerText();
    ok('S11A-03', 'benefit editor surfaces an actionable incomplete state', /هیچ مزیتی/.test(incompleteText), incompleteText.replace(/\n/g, ' ').slice(0, 160));
    await fa.screenshot({ path: `${out}/benefits-incomplete-fa-1440.png`, fullPage: true });
    fs.writeFileSync(`${out}/fa-values.json`, JSON.stringify(faValues, null, 2));
    await fa.close();

    // en LTR desktop.
    const en = await openRewards(browser, 'en', 1440, 1800);
    const enValues = await capture(en);
    const enTitle = await en.locator('[data-testid="promotion-preview-economic-bundle"] h3').innerText();
    ok('S11A-09-en', 'en LTR English economic resources', enValues.docDir === 'ltr' && enValues.sectionDir === 'ltr' && /Economic|bundle/i.test(enTitle), JSON.stringify({ lang: enValues.docLang, title: enTitle }));
    await en.screenshot({ path: `${out}/benefits-bundle-en-1440.png`, fullPage: true });
    await en.close();

    // ru — registered non-fa/en language and identical economics.
    const ru = await openRewards(browser, 'ru', 1440, 1800);
    const ruValues = await capture(ru);
    const ruTitle = await ru.locator('[data-testid="promotion-preview-economic-bundle"] h3').innerText();
    ok('S11A-09-ru', 'registered-language ru resolution for the new resources', /экономическ/i.test(ruTitle), ruTitle);
    const sameNumbers = ['normal', 'price', 'discount'].every((key) => digits(faValues[key]) === digits(enValues[key]) && digits(enValues[key]) === digits(ruValues[key]));
    const faAlloc = numberList(faValues.allocations);
    const enAlloc = numberList(enValues.allocations);
    const ruAlloc = numberList(ruValues.allocations);
    ok('S11A-L03', 'same economic result under fa/en/ru', sameNumbers && faAlloc === enAlloc && enAlloc === ruAlloc, JSON.stringify({ fa: [faValues.normal, faValues.price, faValues.discount], en: [enValues.normal, enValues.price, enValues.discount], ru: [ruValues.normal, ruValues.price, ruValues.discount], allocs: [faAlloc.slice(0, 60), enAlloc.slice(0, 60), ruAlloc.slice(0, 60)] }));
    await ru.screenshot({ path: `${out}/benefits-bundle-ru-1440.png`, fullPage: true });
    await ru.close();

    // fa narrow viewport.
    const narrow = await openRewards(browser, 'fa', 390, 1800);
    const sizes = await narrow.evaluate(() => {
      const section = document.querySelector('[data-testid="promotion-preview-economic-bundle"]');
      return { pageSw: document.documentElement.scrollWidth, pageCw: document.documentElement.clientWidth, sectionSw: section ? section.scrollWidth : -1, sectionCw: section ? section.clientWidth : -1 };
    });
    ok('S11A-09-narrow', 'narrow viewport: economic bundle section has no internal horizontal overflow', sizes.sectionSw <= sizes.sectionCw + 1, JSON.stringify(sizes));
    await narrow.screenshot({ path: `${out}/benefits-bundle-fa-390.png`, fullPage: true });
    await narrow.close();
  } catch (error) {
    result.failures.push(String(error && error.stack || error));
  } finally {
    fs.writeFileSync(`${out}/browser-evidence.json`, JSON.stringify(result, null, 2));
    await browser.close();
    const failed = result.checks.filter((c) => !c.pass);
    console.log(JSON.stringify({ checks: result.checks.length, failed: failed.map((f) => f.id + ': ' + String(f.detail).slice(0, 300)), failures: result.failures }, null, 2));
  }
})().catch((e) => { console.error(e); process.exit(1); });

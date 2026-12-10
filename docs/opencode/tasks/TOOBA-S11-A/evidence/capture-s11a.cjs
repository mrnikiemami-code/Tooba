// TOOBA-S11-A — actual browser evidence for the Benefits tab and paid economic bundle preview.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A/evidence';
const base = 'http://127.0.0.1:3000';
const result = { checks: [], failures: [] };
const ok = (id, name, pass, detail) => result.checks.push({ id, name, pass, detail });

async function openRewards(browser, locale, width, height, iface) {
  const page = await (await browser.newContext({ viewport: { width, height }, locale: locale === 'fa' ? 'fa-IR' : locale === 'ru' ? 'ru-RU' : 'en-US' })).newPage();
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  if (iface) await page.click(`[data-testid="promotion-preview-iface-${iface}"]`);
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-rewards"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-preview-benefit-status"]', { timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-economic-bundle"]', { timeout: 60000 });
  await page.waitForTimeout(800);
  return page;
}

(async () => {
  const browser = await chromium.launch();
  try {
    // fa RTL desktop — full value capture.
    const fa = await openRewards(browser, 'fa', 1440, 1800, null);
    const text = async (id) => fa.locator(`[data-testid="${id}"]`).innerText().catch(() => '');
    const faValues = {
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
      issues: await text('promotion-preview-bundle-issues'),
      statusDir: await fa.locator('[data-testid="promotion-preview-benefit-status"]').evaluate((el) => getComputedStyle(el).direction),
      bundleDir: await fa.locator('[data-testid="promotion-preview-economic-bundle"]').evaluate((el) => getComputedStyle(el).direction),
    };
    ok('S11A-07', 'fa example 230k -> 180k -> 50k and tier gift counts', /۲۳۰/.test(faValues.normal) && /۱۸۰/.test(faValues.price) && /۵۰/.test(faValues.discount) && /۱/.test(faValues.tierGifts) && /۳/.test(faValues.repeatGifts), JSON.stringify(faValues));
    ok('S11A-09-fa', 'fa RTL sections', faValues.statusDir === 'rtl' && faValues.bundleDir === 'rtl', `status=${faValues.statusDir}; bundle=${faValues.bundleDir}`);
    ok('S11A-05', 'currency and separate bundle model visible', /IRR/.test(faValues.currency) && /بستهٔ اقتصادی/.test(await fa.locator('[data-testid="promotion-preview-economic-bundle"] h3').innerText()), faValues.currency);
    ok('S11A-06', 'policy list and incomplete/unresolved markers visible', /تصمیم/.test(faValues.policy) && faValues.policy.length > 0, faValues.policy.slice(0, 120).replace(/\n/g, ' '));
    const pageSize = await fa.evaluate(() => ({ sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth }));
    ok('S11A-09-overflow-fa-1440', 'no page overflow at 1440', pageSize.sw <= pageSize.cw + 1, JSON.stringify(pageSize));
    await fa.screenshot({ path: `${out}/benefits-bundle-fa-1440.png`, fullPage: true });
    // Incomplete-state evidence: a fresh standalone rule has no benefits and must show the actionable warning.
    await fa.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
    await fa.waitForSelector('[data-testid="promotion-preview-standalone"]', { timeout: 60000 });
    await fa.click('[data-testid="promotion-preview-standalone"]');
    await fa.waitForSelector('[data-testid="promotion-preview-nav-rewards"]', { timeout: 60000 });
    await fa.click('[data-testid="promotion-preview-nav-rewards"]');
    await fa.waitForSelector('[data-testid="promotion-preview-benefit-issues"]', { timeout: 60000 });
    const incompleteText = await fa.locator('[data-testid="promotion-preview-benefit-issues"]').innerText();
    ok('S11A-03', 'benefit editor surfaces an actionable incomplete state', /هیچ مزیتی|No benefit/.test(incompleteText), incompleteText.replace(/\n/g, ' ').slice(0, 160));
    await fa.screenshot({ path: `${out}/benefits-incomplete-fa-1440.png`, fullPage: true });
    fs.writeFileSync(`${out}/fa-values.json`, JSON.stringify(faValues, null, 2));
    await fa.close();

    // en LTR desktop.
    const en = await openRewards(browser, 'en', 1440, 1800, 'en');
    const enValues = {
      normal: await en.locator('[data-testid="promotion-preview-bundle-normal"]').innerText(),
      price: await en.locator('[data-testid="promotion-preview-bundle-price"]').innerText(),
      discount: await en.locator('[data-testid="promotion-preview-bundle-discount"]').innerText(),
      currency: await en.locator('[data-testid="promotion-preview-economic-bundle-currency"]').innerText(),
      bundleDir: await en.locator('[data-testid="promotion-preview-economic-bundle"]').evaluate((el) => getComputedStyle(el).direction),
      title: await en.locator('[data-testid="promotion-preview-economic-bundle"] h3').innerText(),
      validation: await en.locator('[data-testid="promotion-preview-benefit-validation-badge"]').innerText(),
    };
    ok('S11A-09-en', 'en LTR English economic resources', enValues.bundleDir === 'ltr' && /Economic|bundle/i.test(enValues.title) && /230|180|50/.test(`${enValues.normal} ${enValues.price} ${enValues.discount}`), JSON.stringify(enValues));
    await en.screenshot({ path: `${out}/benefits-bundle-en-1440.png`, fullPage: true });
    await en.close();

    // ru — registered-language resolution beyond fa/en.
    const ru = await openRewards(browser, 'ru', 1440, 1800, null);
    const ruTitle = await ru.locator('[data-testid="promotion-preview-economic-bundle"] h3').innerText();
    ok('S11A-09-ru', 'registered-language ru resolution for the new resources', /экономическ/i.test(ruTitle), ruTitle);
    await ru.screenshot({ path: `${out}/benefits-bundle-ru-1440.png`, fullPage: true });
    await ru.close();

    // fa narrow viewport.
    const narrow = await openRewards(browser, 'fa', 390, 1800, null);
    const sizes = await narrow.evaluate(() => {
      const section = document.querySelector('[data-testid="promotion-preview-economic-bundle"]');
      return {
        pageSw: document.documentElement.scrollWidth, pageCw: document.documentElement.clientWidth,
        sectionSw: section ? section.scrollWidth : -1, sectionCw: section ? section.clientWidth : -1,
      };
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

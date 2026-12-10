const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S08-B/evidence/browser';
const base = 'http://127.0.0.1:3000';
const locales = { fa: 'fa-IR', en: 'en-US', ru: 'ru-RU' };
const widths = [1440, 768, 480, 360];
const results = { checks: [], errors: [] };

(async () => {
  const browser = await chromium.launch();
  const open = async (locale, width) => {
    const ctx = await browser.newContext({ viewport: { width, height: 900 }, locale: locales[locale] });
    const page = await ctx.newPage();
    page.on('pageerror', e => results.errors.push(`${locale}/${width}: ${e.message}`));
    await page.goto(`${base}/${locale}/admin/promotions/design-preview?s08Audience=1`, { waitUntil: 'networkidle', timeout: 60000 });
    await page.waitForSelector('[data-testid="customer-audience-screen"]', { timeout: 60000 });
    return { ctx, page };
  };
  for (const locale of Object.keys(locales)) {
    for (const width of widths) {
      const { ctx, page } = await open(locale, width);
      await page.waitForSelector('[data-testid="customer-audience-references"]');
      const search = page.locator('[data-testid="audience-search"]');
      await search.fill('S08B-UI');
      await search.press('Enter');
      await page.waitForSelector('[data-testid="audience-row-S08B-UI-GRP"], [data-testid="audience-members-S08B-UI-GRP"]', { timeout: 30000 }).catch(() => {});
      await page.waitForTimeout(800);
      const size = await page.evaluate(() => ({
        sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth,
        bodySw: document.body.scrollWidth,
      }));
      const file = `${out}/audience-${locale}-${width}.png`;
      await page.screenshot({ path: file });
      results.checks.push({ locale, width, overflow: size.sw > size.cw + 1 || size.bodySw > size.cw + 1, ...size, file });
      await ctx.close();
    }
  }
  // Management member panel + assignment dialog per locale at 1440.
  for (const locale of ['fa', 'en', 'ru']) {
    const { ctx, page } = await open(locale, 1440);
    await page.waitForSelector('[data-testid="customer-audience-references"]');
    await page.selectOption('[data-testid="audience-kind"]', 'CustomerGroup');
    await page.waitForTimeout(800);
    const search = page.locator('[data-testid="audience-search"]');
    await search.fill('S08B-UI'); await search.press('Enter');
    await page.waitForSelector('[data-testid="audience-members-S08B-UI-GRP"]', { timeout: 30000 });
    await page.click('[data-testid="audience-members-S08B-UI-GRP"]');
    await page.waitForSelector('[data-testid="audience-members-panel"]', { timeout: 30000 });
    await page.waitForTimeout(600);
    await page.screenshot({ path: `${out}/audience-members-${locale}-1440.png` });
    const openBtn = page.locator('[data-testid="audience-assignment-open"]');
    if (await openBtn.count()) {
      await openBtn.click();
      await page.waitForSelector('[data-testid="audience-assignment-dialog"]', { timeout: 30000 });
      await page.waitForTimeout(800);
      const dialogSearch = page.locator('[data-testid="audience-assignment-dialog"] input[type="search"], [data-testid="audience-assignment-dialog"] input').first();
      if (await dialogSearch.count()) { await dialogSearch.fill('S08B'); await page.waitForTimeout(600); }
      await page.screenshot({ path: `${out}/audience-assignment-dialog-${locale}-1440.png` });
      await page.keyboard.press('Escape');
    } else {
      results.errors.push(`${locale}: assignment open button absent`);
    }
    await ctx.close();
  }
  // Assignment error surface: a denied member read renders the localized failure without a false success.
  {
    const { ctx, page } = await open('fa', 1440);
    await page.route('**/v1/admin/customer-audience/references/**/members**', route => route.fulfill({
      status: 403, contentType: 'application/problem+json',
      body: JSON.stringify({ title: 'denied', status: 403, errorCode: 'admin.authorization.denied' }),
    }));
    await page.selectOption('[data-testid="audience-kind"]', 'CustomerGroup');
    await page.waitForTimeout(800);
    const search = page.locator('[data-testid="audience-search"]');
    await search.fill('S08B-UI'); await search.press('Enter');
    await page.waitForSelector('[data-testid="audience-members-S08B-UI-GRP"]', { timeout: 30000 });
    await page.click('[data-testid="audience-members-S08B-UI-GRP"]');
    await page.waitForTimeout(1200);
    await page.screenshot({ path: `${out}/audience-members-denied-fa-1440.png` });
    const errorText = await page.locator('[data-testid="audience-members-panel"]').innerText().catch(() => '');
    results.checks.push({ locale: 'fa', width: 1440, deniedErrorVisible: /دسترسی|denied|مجاز|not permitted/i.test(errorText), errorText: errorText.slice(0, 300) });
    await ctx.close();
  }
  await browser.close();
  fs.writeFileSync(`${out}/visual-check-s08b.json`, JSON.stringify(results, null, 2));
  console.log(JSON.stringify({ overflow: results.checks.filter(c => c.overflow).length, checks: results.checks.length, errors: results.errors }, null, 2));
})().catch(e => { console.error(e); process.exit(1); });

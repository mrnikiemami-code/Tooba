// S10 missing acceptance: >20 reference options force the paginated AppGridSelectionDialog and a
// nonempty server-side search narrows the results (exact request/response captured).
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S08-B/evidence/correction-closure';
const CAMPAIGN = fs.readFileSync(`${out}/s10-large-picker-campaign.txt`, 'utf8').trim();
const url = `http://127.0.0.1:3000/fa/admin/promotions/design-preview?s08Campaign=${CAMPAIGN}`;
const result = { checks: [], searches: [], failures: [] };
const ok = (id, name, pass, detail) => result.checks.push({ id, name, pass, detail });

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await (await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' })).newPage();
    page.on('response', async r => {
      if (r.request().method() === 'GET' && /references\/(CustomerGroup|MembershipLevel)\?/.test(r.url()))
        result.searches.push({ url: r.url(), status: r.status(), body: await r.text() });
    });
    await page.goto(url, { waitUntil: 'networkidle', timeout: 60000 });
    await page.waitForSelector('[data-testid="s08-customer-tree-editor"]', { timeout: 60000 });
    await page.waitForTimeout(1000);
    await page.click('[data-testid="s08-mode-selected"]');
    await page.waitForSelector('[data-testid="s08-add-include"]', { timeout: 30000 });
    await page.selectOption('[data-testid="s08-add-include"]', 'customer_group');
    // total active groups is 21 (>20): the picker must switch to the paginated grid dialog.
    await page.waitForSelector('[data-testid="s08-audience-grid"]', { timeout: 30000 });
    await page.waitForTimeout(1200);
    const gridVisible = await page.locator('[data-testid="s08-audience-grid"]').count() > 0;
    const localPickerPresent = await page.locator('[data-testid="s08-audience-small"]').count() > 0;
    ok('S10-P1', 'more than 20 reference options select the paginated grid', gridVisible && !localPickerPresent,
      `grid=${gridVisible}; localPicker=${localPickerPresent}`);
    const search = page.locator('[data-testid="s08-audience-grid"] input[type="search"]').first();
    await search.fill('S10P-2');
    await page.waitForTimeout(1500);
    const rows = await page.locator('[data-testid="s08-audience-grid"] [role="row"]').count();
    const narrowed = result.searches.filter(s => /search=S10P-2(&|$)/.test(s.url.replace(/%20/g, ' ')) || s.url.includes('search=S10P-2'));
    const narrowBody = narrowed.length ? JSON.parse(narrowed.at(-1).body) : null;
    ok('S10-P2', 'nonempty server-side search narrows the large picker',
      narrowed.length > 0 && narrowBody && narrowBody.totalCount >= 1 && narrowBody.totalCount < 21
        && narrowBody.rows.every(r => (r.code ?? '').includes('S10P-2')),
      narrowed.length
        ? `search=${narrowed.at(-1).url.split('?')[1]}; totalCount=${narrowBody.totalCount}; codes=${narrowBody.rows.map(r => r.code).join(',')}; visibleRows=${rows}`
        : 'no nonempty search request captured');
    await page.screenshot({ path: `${out}/s10-large-picker-search-fa.png` });
    await page.keyboard.press('Escape');
  } catch (error) {
    result.failures.push(String(error && error.stack || error));
    await page.screenshot({ path: `${out}/s10-large-picker-failure.png` }).catch(() => {});
  } finally {
    fs.writeFileSync(`${out}/large-picker-acceptance.json`, JSON.stringify(result, null, 2));
    await browser.close();
    const failed = result.checks.filter(c => !c.pass);
    console.log(JSON.stringify({ checks: result.checks.length, failed: failed.map(f => f.id + ': ' + f.detail), failures: result.failures }, null, 2));
  }
})().catch(e => { console.error(e); process.exit(1); });

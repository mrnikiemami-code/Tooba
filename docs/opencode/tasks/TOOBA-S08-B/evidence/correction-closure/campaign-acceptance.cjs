// F13/F14 — real mixed include+exclude campaign save and independent reopen in the browser.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const base = 'http://127.0.0.1:3000';
const host = 'http://127.0.0.1:5088';
const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S08-B/evidence/correction-closure';
const CAMPAIGN = '89f4a6ec-1a59-4ccf-b7ea-f97e6ccf1ba5';
const TAG = 'S08F1796880653';
const LVL_ID = '01a25e6f-46b7-7000-a67b-e2320ec06b5c';
const GRP_ID = '01a25e6f-4849-7000-ba1a-d27bb52674b7';
const ADMIN = '01a036c2-970e-7000-8eb7-94bf5cc2d8db';
const url = `${base}/fa/admin/promotions/design-preview?s08Campaign=${CAMPAIGN}`;
const result = { checks: [], requests: { referenceSearches: [], saves: [] }, failures: [] };
const ok = (id, name, pass, detail) => result.checks.push({ id, name, pass, detail });
const api = (path) => fetch(host + path, { headers: { 'X-Tooba-Dev-Actor-User-Id': ADMIN, Accept: 'application/json' } }).then(async r => ({ status: r.status, text: await r.text() }));

(async () => {
  const browser = await chromium.launch();
  try {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
    const page = await ctx.newPage();
    page.on('response', async r => {
      if (r.request().method() === 'GET' && /customer-audience\/references\//.test(r.url()) && r.url().includes('search='))
        result.requests.referenceSearches.push({ url: r.url(), status: r.status(), body: await r.text() });
      if (r.request().method() === 'PUT' && /customer-targeting\/tree$/.test(r.url()))
        result.requests.saves.push({ url: r.url(), status: r.status(), body: r.request().postData(), response: await r.text() });
    });
    const pick = async (side, kind, label) => {
      await page.selectOption(`[data-testid="s08-add-${side}"]`, kind);
      await page.waitForSelector('[data-testid="s08-audience-small"]', { timeout: 30000 });
      await page.click('[data-testid="s08-audience-small"]');
      await page.waitForSelector('[data-testid="s08-audience-small-search"]', { timeout: 30000 });
      const search = page.locator('[data-testid="s08-audience-small-search"]');
      await search.fill(TAG);
      await page.waitForTimeout(1200);
      await page.locator('[data-testid="s08-audience-small-options"] label')
        .filter({ hasText: label }).first().locator('input[type="checkbox"]').click();
      await page.waitForTimeout(400);
      await page.click('[data-testid="s08-audience-small"]');
      await page.waitForTimeout(300);
      await page.click('[data-testid="s08-audience-confirm"]');
      await page.waitForTimeout(800);
    };
    await page.goto(url, { waitUntil: 'networkidle', timeout: 60000 });
    await page.waitForSelector('[data-testid="s08-customer-tree-editor"]', { timeout: 60000 });
    await page.waitForTimeout(1200);
    await page.click('[data-testid="s08-mode-selected"]');
    await page.waitForSelector('[data-testid="s08-add-include"]', { timeout: 30000 });
    await pick('include', 'membership_level', 'S08F1796880653');
    await page.click('[data-testid="s08-excluded"]');
    await page.waitForTimeout(600);
    await pick('exclude', 'customer_group', 'S08F1796880653');
    await page.click('[data-testid="s08-save"]');
    await page.waitForSelector('[data-testid="s08-save"]', { state: 'visible' });
    await page.waitForTimeout(2000);
    const save = result.requests.saves.at(-1);
    ok('F13-save', 'mixed include+exclude saved 200', save && save.status === 200,
      save ? `status=${save.status}; body=${save.body}` : 'no save request captured');
    await page.screenshot({ path: `${out}/f13-mixed-tree-fa.png` });
    // Independent reopen in a fresh context; read the persisted tree from the owner API.
    await ctx.close();
    const reopenCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'en-US' });
    const reopen = await reopenCtx.newPage();
    await reopen.goto(`${base}/en/admin/promotions/design-preview?s08Campaign=${CAMPAIGN}`, { waitUntil: 'networkidle', timeout: 60000 });
    await reopen.waitForSelector('[data-testid="s08-customer-tree-editor"]', { timeout: 60000 });
    await reopen.waitForTimeout(1500);
    await reopen.screenshot({ path: `${out}/f13-reopen-en.png` });
    const tree = JSON.parse((await api(`/v1/admin/promotion-campaigns/${CAMPAIGN}/customer-targeting/tree`)).text);
    const nodes = tree.definition.nodes;
    const includeLevel = nodes.some(n => n.id === LVL_ID && n.side === 'include' && n.kind === 'membership_level');
    const excludeGroup = nodes.some(n => n.id === GRP_ID && n.side === 'exclude' && n.kind === 'customer_group');
    const excludeRoot = nodes.find(n => n.side === 'exclude' && n.parentId === null) ?? nodes.find(n => n.side === 'exclude' && !n.parentId);
    const excludeLeafParented = nodes.some(n => n.id === GRP_ID && (n.parentId === excludeRoot?.id || n.parentId === excludeRoot?.Id));
    ok('F13', 'persisted tree has exact include/exclude identities and sides',
      includeLevel && excludeGroup && excludeLeafParented && tree.campaignRevision >= 2,
      `campaignRevision=${tree.campaignRevision}; includeLevel=${includeLevel}; excludeGroup=${excludeGroup}; parented=${excludeLeafParented}; nodes=${JSON.stringify(nodes)}`);
    ok('F14', 'nonempty group search returns a narrowed result',
      result.requests.referenceSearches.length > 0 && result.requests.referenceSearches.some(s => { try { return JSON.parse(s.body).totalCount >= 1; } catch { return false; } }),
      result.requests.referenceSearches.map(s => s.url.split('?')[1] + ' -> ' + s.body.slice(0, 140)).join(' || '));
    await reopenCtx.close();
  } catch (error) {
    result.failures.push(String(error && error.stack || error));
  } finally {
    fs.writeFileSync(`${out}/campaign-acceptance.json`, JSON.stringify(result, null, 2));
    await browser.close();
    const failed = result.checks.filter(c => !c.pass);
    console.log(JSON.stringify({ checks: result.checks.length, failed: failed.map(f => f.id + ': ' + String(f.detail).slice(0, 400)), failures: result.failures }, null, 2));
  }
})().catch(e => { console.error(e); process.exit(1); });

// S10 focused browser verification of the corrected shared selection panels:
// candidate search, explicit selection, all-matching confirm/count, clear/cancel, commit+reopen, RTL/LTR.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S10-FINAL-DELIVERY-CLOSURE/validation';
const fx = JSON.parse(fs.readFileSync(`${out}/browser-fixtures.json`, 'utf8'));
const TAG = fx.tag, GRP = fx.group, GRP_ID = fx.groupId, C1 = fx.customers[0];
const base = 'http://127.0.0.1:3000';
const host = 'http://127.0.0.1:5088';
const ADMIN = '01a036c2-970e-7000-8eb7-94bf5cc2d8db';
const result = { checks: [], requests: { hydrate: [], query: [], assignments: [], bulk: [] }, failures: [] };
const ok = (id, name, pass, detail) => result.checks.push({ id, name, pass, detail });
const api = (p, init = {}) => fetch(host + p, { ...init, headers: { 'X-Tooba-Dev-Actor-User-Id': ADMIN, Accept: 'application/json', ...(init.body ? { 'Content-Type': 'application/json' } : {}) } }).then(async r => ({ status: r.status, text: await r.text() }));
const members = async () => JSON.parse((await api(`/v1/admin/customer-audience/references/CustomerGroup/${GRP_ID}/members?page=1&pageSize=20&search=${TAG}`)).text);
const dialog = '[data-testid="audience-assignment-dialog"]';
const rowCheckbox = (n) => `?`; // replaced below

(async () => {
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const page = await ctx.newPage();
  page.on('response', async r => {
    const url = r.url();
    if (/assignment-candidates\/hydrate$/.test(url)) result.requests.hydrate.push({ body: r.request().postData(), status: r.status() });
    if (/assignment-candidates\/query$/.test(url)) result.requests.query.push({ body: r.request().postData(), status: r.status() });
    if (r.request().method() === 'POST' && /\/assignments$/.test(url)) result.requests.assignments.push({ status: r.status(), body: r.request().postData(), response: await r.text() });
    if (/\/assignments\/bulk\/(preview|prepare|commit|cancel)$/.test(url)) result.requests.bulk.push({ url, status: r.status(), body: r.request().postData(), response: await r.text() });
  });
  const openPanel = async () => {
    await page.goto(`${base}/fa/admin/customer-audience`, { waitUntil: 'networkidle', timeout: 60000 });
    await page.waitForSelector('[data-testid="customer-audience-screen"]', { timeout: 60000 });
    await page.selectOption('[data-testid="audience-kind"]', 'CustomerGroup');
    await page.waitForTimeout(600);
    const search = page.locator('[data-testid="audience-search"]');
    await search.fill(GRP); await search.press('Enter');
    await page.waitForSelector(`[data-testid="audience-members-${GRP}"]`, { timeout: 30000 });
    await page.click(`[data-testid="audience-members-${GRP}"]`);
    await page.waitForSelector('[data-testid="audience-members-panel"]');
    await page.waitForTimeout(600);
  };
  const openDialog = async (action = 'AddGroup') => {
    await page.selectOption('[data-testid="audience-assignment-action"]', action);
    await page.click('[data-testid="audience-assignment-open"]');
    await page.waitForSelector(dialog, { timeout: 30000 });
    await page.waitForTimeout(500);
    const input = page.locator(`${dialog} input`).first();
    await input.fill(''); await input.fill(TAG);
    await page.waitForTimeout(1200);
    await page.waitForSelector(`${dialog} [role="row"]:has-text("${TAG}-1")`, { timeout: 30000 });
  };
  const checkRow = (n) => page.locator(`${dialog} [role="row"]:has-text("${TAG}-${n}") input[type="checkbox"]`).first().click();

  try {
    await openPanel();
    // 1. Candidate search + explicit selection.
    await openDialog('AddGroup');
    const visible = await page.locator('[data-testid="audience-assignment-dialog"] [role="row"]').count();
    ok('B1', 'candidate search shows the disposable population', visible >= 2 && visible <= 21, `rows=${visible}`);
    await checkRow('1');
    await page.waitForTimeout(1000);
    const explicitWait = page.waitForResponse(r => r.request().method() === 'POST' && /\/assignments$/.test(r.url()) && !r.url().includes('/bulk/'), { timeout: 30000 });
    await page.click('[data-testid="audience-assignment-dialog-confirm"]');
    const explicit = await explicitWait;
    await page.waitForTimeout(1000);
    const afterExplicit = await members();
    ok('B2', 'explicit selection commits one identity with a receipt',
      explicit.status() === 200 && JSON.parse(await explicit.text()).changedCount === 1 && afterExplicit.totalCount === 1,
      `post=${explicit.request().postData()}; members=${afterExplicit.totalCount}`);

    // 2. All-matching: confirmation panels, count, prepare, commit.
    await openDialog('AddGroup');
    await page.click('[data-testid="audience-assignment-dialog-server-select-all-matching"]');
    await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"]', { timeout: 30000 });
    const confirmText = await page.locator('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"]').innerText();
    await page.locator('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"] button').last().click();
    await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-completed"]', { timeout: 30000 });
    const completedText = await page.locator('[data-testid="audience-assignment-dialog-server-all-matching-completed"]').innerText();
    ok('B3', 'all-matching confirmation and selection count render',
      confirmText.length > 0 && completedText.length > 0 && /2|۲/.test(completedText),
      `confirmation="${confirmText.replace(/\n/g, ' ').slice(0, 80)}"; completed="${completedText.replace(/\n/g, ' ').slice(0, 80)}"`);
    // 3. Clear before commit: no mutation.
    await page.locator('[data-testid="audience-assignment-dialog-server-all-matching-completed"] button').first().click();
    await page.waitForTimeout(800);
    const afterClear = await members();
    ok('B4', 'clear resets the prepared selection without a write', afterClear.totalCount === 1, `members=${afterClear.totalCount}`);
    // 4. Re-prepare, cancel at the footer: no mutation.
    await page.click('[data-testid="audience-assignment-dialog-server-select-all-matching"]');
    await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"]', { timeout: 30000 });
    await page.locator('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"] button').last().click();
    await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-completed"]', { timeout: 30000 });
    await page.click('[data-testid="audience-assignment-dialog-cancel"]');
    await page.waitForTimeout(1200);
    const afterCancel = await members();
    ok('B5', 'cancel after prepare performs no write', afterCancel.totalCount === 1, `members=${afterCancel.totalCount}`);
    // 5. Prepare, commit, then reopen the panel and verify persisted membership.
    await openDialog('AddGroup');
    await page.click('[data-testid="audience-assignment-dialog-server-select-all-matching"]');
    await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"]', { timeout: 30000 });
    await page.locator('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"] button').last().click();
    await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-completed"]', { timeout: 30000 });
    await page.click('[data-testid="audience-assignment-dialog-confirm"]');
    await page.waitForTimeout(2000);
    const afterCommit = await members();
    const commit = result.requests.bulk.filter(x => x.url.endsWith('/commit')).at(-1);
    ok('B6', 'bulk commit persists the remaining identity and reports the authoritative receipt',
      afterCommit.totalCount === 2 && commit && commit.status === 200
        && JSON.parse(commit.response).matchedCount === 2 && JSON.parse(commit.response).changedCount === 1,
      `members=${afterCommit.totalCount}; commit=${commit && commit.response.slice(0, 160)}`);
    await page.screenshot({ path: `${out}/browser-commit-fa-1440.png` });
    // Reopen from a fresh page load.
    await openPanel();
    const reopenedTotal = await page.locator('[data-testid="audience-members-total"]').innerText();
    ok('B7', 'reopening the panel after commit shows persisted membership', /2|۲/.test(reopenedTotal), reopenedTotal);
    // 6. RTL/LTR presentation.
    const faDir = await page.evaluate(() => getComputedStyle(document.querySelector('[data-testid="customer-audience-screen"]')).direction);
    const en = await ctx.newPage();
    await en.goto(`${base}/en/admin/customer-audience`, { waitUntil: 'networkidle', timeout: 60000 });
    await en.waitForSelector('[data-testid="customer-audience-screen"]', { timeout: 60000 });
    const enDir = await en.evaluate(() => getComputedStyle(document.querySelector('[data-testid="customer-audience-screen"]')).direction);
    await en.screenshot({ path: `${out}/browser-ltr-en-1440.png` });
    await en.close();
    ok('B8', 'RTL/LTR presentation preserved', faDir === 'rtl' && enDir === 'ltr', `fa=${faDir}; en=${enDir}`);
    // Bounded network.
    const hydrateSizes = result.requests.hydrate.map(h => { try { return JSON.parse(h.body).customerUserIds.length; } catch { return -1; } });
    const queryPages = result.requests.query.map(q => { try { const b = JSON.parse(q.body); return [b.query.page, b.query.pageSize]; } catch { return [-1, -1]; } });
    ok('B9', 'candidate traffic stays bounded', hydrateSizes.every(n => n >= 1 && n <= 20) && queryPages.every(([p, s]) => p === 1 && s === 20),
      `hydrates=${JSON.stringify(hydrateSizes)}; queries=${JSON.stringify(queryPages)}`);
  } catch (error) {
    result.failures.push(String(error && error.stack || error));
    await page.screenshot({ path: `${out}/browser-verify-failure.png` }).catch(() => {});
  } finally {
    fs.writeFileSync(`${out}/browser-verify-s10.json`, JSON.stringify(result, null, 2));
    await browser.close();
    const failed = result.checks.filter(c => !c.pass);
    console.log(JSON.stringify({ checks: result.checks.length, failed: failed.map(f => f.id + ': ' + f.detail), failures: result.failures }, null, 2));
  }
})().catch(e => { console.error(e); process.exit(1); });

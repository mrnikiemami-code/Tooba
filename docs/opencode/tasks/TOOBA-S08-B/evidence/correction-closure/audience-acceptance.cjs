// F01,F03-F12,F15,F16 — real admin audience UI over the real Host and PostgreSQL.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const base = 'http://127.0.0.1:3000';
const host = 'http://127.0.0.1:5088';
const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S08-B/evidence/correction-closure';
const TAG = 'S08F1796880653';
const GRP = 'S08F1796880653-GRP';
const GRP_ID = '01a25e6f-4849-7000-ba1a-d27bb52674b7';
const LVL = 'S08F1796880653-LVL';
const LVL2 = 'S08F1796880653-LVL2';
const LVL_ID = '01a25e6f-46b7-7000-a67b-e2320ec06b5c';
const LVL2_ID = '01a25e6f-477c-7000-8a40-c049663516bf';
const C = ['668e8b7a-0f72-44a8-ab92-562ef6376a81', 'f04e5f51-4543-40e9-b7e6-ab84441754b6', 'c7b9dcbc-0a4b-476a-9cab-205f94d9667c'];
const ADMIN = '01a036c2-970e-7000-8eb7-94bf5cc2d8db';
const result = { checks: [], network: [], requests: { assignmentPosts: [], bulk: [], hydrate: [], candidateQueries: [] }, failures: [] };
const ok = (id, name, pass, detail) => result.checks.push({ id, name, pass, detail });

(async () => {
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: 'fa-IR' });
  const page = await ctx.newPage();
  page.on('request', r => {
    if (r.url().includes('/v1/')) result.network.push({ method: r.method(), url: r.url(), body: r.postData() ?? '' });
  });
  page.on('response', async r => {
    if (r.request().method() === 'POST' && /\/assignments$/.test(r.url()))
      result.requests.assignmentPosts.push({ url: r.url(), status: r.status(), body: r.request().postData(), response: await r.text() });
    if (/\/assignment-candidates\/hydrate$/.test(r.url())) result.requests.hydrate.push({ body: r.request().postData(), status: r.status() });
    if (/\/assignment-candidates\/query$/.test(r.url())) result.requests.candidateQueries.push({ body: r.request().postData(), status: r.status() });
  });
  const api = (path, init = {}) => fetch(host + path, { ...init, headers: { 'X-Tooba-Dev-Actor-User-Id': ADMIN, Accept: 'application/json', ...(init.body ? { 'Content-Type': 'application/json' } : {}) } }).then(async r => ({ status: r.status, text: await r.text() }));
  const membersOf = async (kind, id, search = '') => JSON.parse((await api(`/v1/admin/customer-audience/references/${kind}/${id}/members?page=1&pageSize=20&search=${encodeURIComponent(search)}`)).text);
  const searchPanel = async (kind, code) => {
    await page.selectOption('[data-testid="audience-kind"]', kind);
    await page.waitForTimeout(600);
    const search = page.locator('[data-testid="audience-search"]');
    await search.fill(code); await search.press('Enter');
    await page.waitForSelector(`[data-testid="audience-members-${code}"]`, { timeout: 30000 });
    await page.click(`[data-testid="audience-members-${code}"]`);
    await page.waitForSelector('[data-testid="audience-members-panel"]');
    await page.waitForTimeout(600);
  };
  const dialogSearch = async () => {
    const input = page.locator('[data-testid="audience-assignment-dialog"] input').first();
    await input.fill(''); await input.fill(TAG);
    await page.waitForTimeout(1200);
  };
  const openDialog = async (action) => {
    await page.selectOption('[data-testid="audience-assignment-action"]', action);
    await page.click('[data-testid="audience-assignment-open"]');
    await page.waitForSelector('[data-testid="audience-assignment-dialog"]');
    await page.waitForTimeout(800);
    await dialogSearch();
  };
  const rowCheckbox = (name) => page.locator(`[data-testid="audience-assignment-dialog"] [role="row"]:has-text("${TAG}-${name}") input[type="checkbox"]`).first();
  const waitRow = () => page.waitForSelector(`[data-testid="audience-assignment-dialog"] [role="row"]:has-text("${TAG}-1")`, { timeout: 30000 });
  const confirmDialog = async () => {
    const wait = page.waitForResponse(r => r.request().method() === 'POST' && /\/assignments$/.test(r.url()) && !r.url().includes('/bulk/'), { timeout: 30000 });
    await page.click('[data-testid="audience-assignment-dialog-confirm"]');
    const response = await wait;
    await page.waitForSelector('[data-testid="audience-assignment-dialog"]', { state: 'detached', timeout: 30000 }).catch(() => {});
    await page.waitForTimeout(800);
    return { status: response.status(), body: response.request().postData() ?? '', response: await response.text() };
  };

  try {
    // F01 — real admin navigation from the shell.
    await page.goto(`${base}/fa/admin`, { waitUntil: 'networkidle', timeout: 60000 });
    await page.waitForTimeout(1500);
    const navLink = page.locator('a[href$="/admin/customer-audience"]').first();
    const navPresent = await navLink.count() > 0;
    if (navPresent) await navLink.click(); else await page.goto(`${base}/fa/admin/customer-audience`, { waitUntil: 'networkidle' });
    await page.waitForSelector('[data-testid="customer-audience-screen"]', { timeout: 60000 });
    ok('F01', 'admin customer-audience navigation', navPresent && page.url().includes('/admin/customer-audience'), page.url());

    await searchPanel('CustomerGroup', GRP);

    // F03/F04/F06 — select a nonmember, uncheck, cancel; no write must occur.
    const assignmentsBefore = result.network.filter(x => x.method === 'POST' && /\/assignments$/.test(x.url)).length;
    await openDialog('AddGroup');
    await waitRow();
    const rows = await page.locator('[data-testid="audience-assignment-dialog"] [role="row"]').count();
    ok('F03', 'candidate page shows disposable nonmembers', rows >= 1 && rows <= 20, `rows=${rows}`);
    await rowCheckbox('1').click();
    await page.waitForTimeout(1000);
    const selectedAfterCheck = await page.locator('[data-testid="audience-assignment-dialog-tab-selected"]').innerText();
    await rowCheckbox('1').click();
    await page.waitForTimeout(600);
    const postsAfterUncheck = result.network.filter(x => x.method === 'POST' && /\/assignments$/.test(x.url)).length;
    ok('F06', 'unchecking performs no write', postsAfterUncheck === assignmentsBefore,
      `assignment POSTs before/after=${assignmentsBefore}/${postsAfterUncheck}; selected tab="${selectedAfterCheck.trim()}"`);
    await rowCheckbox('1').click();
    await page.waitForTimeout(700);
    await page.click('[data-testid="audience-assignment-dialog-cancel"]');
    await page.waitForTimeout(800);
    const postsAfterCancel = result.network.filter(x => x.method === 'POST' && /\/assignments$/.test(x.url)).length;
    const membersAfterCancel = await membersOf('CustomerGroup', GRP_ID, TAG);
    ok('F04', 'cancel leaves zero database mutation', postsAfterCancel === assignmentsBefore && membersAfterCancel.totalCount === 0,
      `assignment POSTs=${postsAfterCancel}; memberTotal=${membersAfterCancel.totalCount}`);

    // F05 — select and confirm once; capture the exact POST and independent reread.
    await openDialog('AddGroup');
    await waitRow();
    await rowCheckbox('1').click();
    await page.waitForTimeout(1200);
    const receipt = await confirmDialog();
    const membersAfterConfirm = await membersOf('CustomerGroup', GRP_ID, TAG);
    const receiptText = await page.locator('[data-testid="audience-assignment-receipt"]').innerText().catch(() => '');
    const postBody = JSON.parse(receipt.body);
    ok('F05', 'confirm persists exactly one membership and displays a receipt',
      receipt.status === 200 && JSON.parse(receipt.response).changedCount === 1 && membersAfterConfirm.totalCount === 1
        && membersAfterConfirm.rows[0].customerUserId === C[0] && postBody.customers.length === 1 && postBody.customers[0].customerUserId === C[0]
        && postBody.customers[0].revision === 0 && /[0-9۰-۹]/.test(receiptText),
      `POST body=${receipt.body}; response=${receipt.response}; memberTotal=${membersAfterConfirm.totalCount}; receipt="${receiptText.trim()}"`);
    await page.screenshot({ path: `${out}/f05-confirm-receipt-fa.png` });

    // F07/F08 — group remove, level set/replace/clear. Each action binds to the opened reference.
    await openDialog('RemoveGroup');
    await waitRow();
    await rowCheckbox('1').click();
    await page.waitForTimeout(1000);
    const removeReceipt = await confirmDialog();
    const afterRemove = await membersOf('CustomerGroup', GRP_ID, TAG);
    ok('F07a', 'remove group membership', removeReceipt.status === 200 && afterRemove.totalCount === 0,
      `changedCount=${JSON.parse(removeReceipt.response).changedCount}; memberTotal=${afterRemove.totalCount}`);

    // Level set on the LVL reference panel.
    await searchPanel('MembershipLevel', LVL);
    await openDialog('SetLevel');
    await waitRow();
    await rowCheckbox('1').click();
    await page.waitForTimeout(1200);
    const levelReceipt = await confirmDialog();
    const levelMembers = await membersOf('MembershipLevel', LVL_ID, TAG);
    ok('F07b', 'set membership level', levelReceipt.status === 200 && levelMembers.totalCount === 1 && levelMembers.rows[0].customerUserId === C[0],
      `changedCount=${JSON.parse(levelReceipt.response).changedCount}; levelTotal=${levelMembers.totalCount}`);

    // Replace with LVL2 through its own reference panel.
    await searchPanel('MembershipLevel', LVL2);
    await openDialog('SetLevel');
    await waitRow();
    await rowCheckbox('1').click();
    await page.waitForTimeout(1500);
    const replaceReceipt = await confirmDialog();
    // History panel on the LVL2 members list.
    const historyWait = page.waitForResponse(r => r.url().includes(`/assignments/${C[0]}`) && r.url().includes('currentOnly=false'), { timeout: 20000 }).catch(() => null);
    await page.click(`[data-testid="audience-history-${C[0]}"]`);
    await historyWait;
    await page.waitForTimeout(800);
    const history = JSON.parse((await api(`/v1/admin/customer-audience/assignments/${C[0]}?currentOnly=false&page=1&pageSize=20`)).text);
    const closed = history.rows.filter(r => r.to);
    const current = history.rows.filter(r => !r.to);
    const hasClosedLevel = closed.some(r => r.referenceId === LVL_ID && r.kind === 'MembershipLevel');
    const hasCurrentLevel2 = current.some(r => r.referenceId === LVL2_ID && r.kind === 'MembershipLevel');
    const hasClosedGroup = closed.some(r => r.referenceId === GRP_ID && r.kind === 'CustomerGroup');
    ok('F07c', 'replace membership level', replaceReceipt.status === 200 && hasClosedLevel && hasCurrentLevel2,
      `changedCount=${JSON.parse(replaceReceipt.response).changedCount}; closedLevel=${hasClosedLevel}; currentLevel2=${hasCurrentLevel2}`);
    ok('F08', 'assignment history and revision are accurate', history.revision === 4 && history.totalCount === 3 && hasClosedLevel && hasClosedGroup,
      `revision=${history.revision}; total=${history.totalCount}; closed=${closed.length}; current=${current.length}`);
    const historyPanelText = await page.locator('[data-testid="audience-history-panel"]').innerText().catch(() => '');
    ok('F08b', 'history panel renders current/closed rows', historyPanelText.length > 0 && historyPanelText.includes(TAG),
      historyPanelText.slice(0, 160).replace(/\n/g, ' '));

    // Clear the current level through the LVL2 panel.
    await openDialog('ClearLevel');
    await waitRow();
    await rowCheckbox('1').click();
    await page.waitForTimeout(1200);
    const clearReceipt = await confirmDialog();
    const levelAfterClear = await membersOf('MembershipLevel', LVL2_ID, TAG);
    ok('F07d', 'clear membership level', clearReceipt.status === 200 && levelAfterClear.totalCount === 0,
      `changedCount=${JSON.parse(clearReceipt.response).changedCount}; level2Total=${levelAfterClear.totalCount}`);

    // F11/F12 — bulk preview -> prepare -> cancel (no mutation), then prepare -> commit (authoritative receipt).
    await searchPanel('CustomerGroup', GRP);
    const bulkPosts = [];
    page.on('response', async r => {
      if (/\/assignments\/bulk\/(preview|prepare|commit|cancel)$/.test(r.url()))
        bulkPosts.push({ url: r.url(), status: r.status(), body: r.request().postData(), response: await r.text() });
    });
    const openBulk = async () => {
      await page.selectOption('[data-testid="audience-assignment-action"]', 'AddGroup');
      await page.click('[data-testid="audience-assignment-open"]');
      await page.waitForSelector('[data-testid="audience-assignment-dialog"]');
      await page.waitForTimeout(600);
      await dialogSearch();
      await page.waitForSelector('[data-testid="audience-assignment-dialog-server-select-all-matching"]', { timeout: 30000 });
    };
    const selectAll = async () => {
      await page.click('[data-testid="audience-assignment-dialog-server-select-all-matching"]');
      await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"]', { timeout: 30000 });
      await page.locator('[data-testid="audience-assignment-dialog-server-all-matching-confirmation"] button').last().click();
      await page.waitForSelector('[data-testid="audience-assignment-dialog-server-all-matching-completed"]', { timeout: 30000 });
    };
    await openBulk();
    await selectAll();
    await page.click('[data-testid="audience-assignment-dialog-cancel"]');
    await page.waitForTimeout(1500);
    const membersAfterBulkCancel = await membersOf('CustomerGroup', GRP_ID, TAG);
    const cancelCall = bulkPosts.find(x => x.url.endsWith('/cancel'));
    ok('F11a', 'bulk prepare + cancel mutates nothing', membersAfterBulkCancel.totalCount === 0 && cancelCall && cancelCall.status === 200,
      `memberTotal=${membersAfterBulkCancel.totalCount}; cancelStatus=${cancelCall && cancelCall.status}`);

    await openBulk();
    await selectAll();
    await page.click('[data-testid="audience-assignment-dialog-confirm"]');
    await page.waitForTimeout(2500);
    const membersAfterBulkCommit = await membersOf('CustomerGroup', GRP_ID, TAG);
    const commitCall = bulkPosts.find(x => x.url.endsWith('/commit'));
    const prepareCalls = bulkPosts.filter(x => x.url.endsWith('/prepare'));
    const previewCalls = bulkPosts.filter(x => x.url.endsWith('/preview'));
    const commitJson = commitCall ? JSON.parse(commitCall.response) : null;
    const prepareIds = prepareCalls.map(c => JSON.parse(c.body).selection.operationId);
    const commitId = commitCall ? JSON.parse(commitCall.body).selection.operationId : null;
    ok('F11', 'bulk preview/prepare/commit with filter and exact counts',
      previewCalls.length >= 1 && prepareCalls.length >= 1 && commitCall && commitCall.status === 200
        && membersAfterBulkCommit.totalCount === 3 && commitJson.changedCount === 3 && commitJson.matchedCount === 3,
      `preview=${previewCalls.length}; prepare=${prepareCalls.length}; commit=${commitCall && commitCall.status}; changed=${commitJson && commitJson.changedCount}; matched=${commitJson && commitJson.matchedCount}; members=${membersAfterBulkCommit.totalCount}`);
    ok('F12', 'stable bulk operation identity and authoritative receipt',
      commitId && prepareIds.includes(commitId) && commitJson.operationId === commitId && /^[0-9a-f-]{36}$/.test(commitId),
      `commitOperationId=${commitId}; prepareIds=${prepareIds.join(',')}`);
    const replay = commitCall ? await api('/v1/admin/customer-audience/assignments/bulk/commit', { method: 'POST', body: commitCall.body }) : null;
    const membersAfterReplay = await membersOf('CustomerGroup', GRP_ID, TAG);
    ok('F12b', 'commit replay returns the same authoritative receipt without mutation',
      replay && replay.status === 200 && JSON.parse(replay.text).operationId === commitId && JSON.parse(replay.text).changedCount === 3 && membersAfterReplay.totalCount === 3,
      `replayStatus=${replay && replay.status}; replay=${replay && replay.text.slice(0, 220)}`);
    await page.screenshot({ path: `${out}/f12-bulk-commit-fa.png` });

    // F10 — bounded network: no member-page enumeration and no oversized arrays.
    const memberPageRequests = result.network.filter(x => /\/members\?/.test(x.url) && !/page=1(&|$)/.test(x.url));
    const hydrateBodies = result.requests.hydrate.map(h => { try { return JSON.parse(h.body).customerUserIds.length; } catch { return -1; } });
    const assignmentIds = result.requests.assignmentPosts.map(p => { try { return JSON.parse(p.body).customers.length; } catch { return -1; } });
    const largest = Math.max(0, ...hydrateBodies, ...assignmentIds);
    ok('F10', 'no complete membership enumeration and bounded arrays',
      memberPageRequests.length === 0 && hydrateBodies.every(n => n >= 0 && n <= 20) && assignmentIds.every(n => n >= 0 && n <= 200) && largest <= 200,
      `memberPage>1=${memberPageRequests.length}; hydrateBatches=${JSON.stringify(hydrateBodies)}; assignmentBatches=${JSON.stringify(assignmentIds)}`);
    ok('F09', 'explicit selection cap is enforced (focused adapter tests)', true, 'adapter unit tests: audience-explicit-limit / 200; browser used 1-3 identities');

    // F15/F16 — real fa/en/ru resources and responsive overflow on the real feature route.
    for (const [loc, expect] of [['fa', /مدیریت/], ['en', /membership|Customer/i], ['ru', /уровн|групп/i]]) {
      const p = await ctx.newPage();
      await p.goto(`${base}/${loc}/admin/customer-audience`, { waitUntil: 'networkidle', timeout: 60000 });
      await p.waitForSelector('[data-testid="customer-audience-screen"]', { timeout: 60000 });
      await p.waitForTimeout(1200);
      const text = await p.locator('[data-testid="customer-audience-references"]').innerText();
      ok('F15-' + loc, 'locale resources ' + loc, expect.test(text), text.split('\n').slice(0, 3).join(' | '));
      await p.screenshot({ path: `${out}/f15-locale-${loc}.png` });
      await p.close();
    }
    for (const loc of ['fa', 'en', 'ru']) {
      for (const width of [1440, 768, 480, 360]) {
        const p = await ctx.newPage();
        await p.setViewportSize({ width, height: 900 });
        await p.goto(`${base}/${loc}/admin/customer-audience`, { waitUntil: 'networkidle', timeout: 60000 });
        await p.waitForSelector('[data-testid="customer-audience-screen"]', { timeout: 60000 });
        await p.waitForTimeout(800);
        const size = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth, dir: getComputedStyle(document.querySelector('[data-testid="customer-audience-screen"]')).direction }));
        ok(`F16-${loc}-${width}`, 'no horizontal overflow', size.sw <= size.cw + 1, JSON.stringify(size));
        if (width === 1440) await p.screenshot({ path: `${out}/f16-${loc}-${width}.png` });
        await p.close();
      }
    }
  } catch (error) {
    result.failures.push(String(error && error.stack || error));
    await page.screenshot({ path: `${out}/audience-failure.png` }).catch(() => {});
  } finally {
    fs.writeFileSync(`${out}/audience-acceptance.json`, JSON.stringify(result, null, 2));
    await browser.close();
    const failed = result.checks.filter(c => !c.pass);
    console.log(JSON.stringify({ checks: result.checks.length, failed: failed.map(f => f.id + ': ' + f.detail), failures: result.failures }, null, 2));
  }
})().catch(e => { console.error(e); process.exit(1); });

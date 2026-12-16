// TOOBA-S11-A OWNER-UAT-03 — browser acceptance: stable dialog, paginated special prices, money input, three fixed modes.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const taskDir = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const outDir = path.join(taskDir, "evidence", "uat-03");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
let phase = "setup";
const consoleErrors = [];
const net = { requests: [], maxArray: 0, maxRequestBytes: 0 };
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(typeof detail === "string" ? detail : JSON.stringify(detail)).slice(0, 420));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, `${name}.png`), fullPage: true });
const norm = (text) => String(text ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/[٬,]/g, "").replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const num = (text) => { const m = norm(text).replace(/\s/g, "").match(/\d+/); return m ? Number(m[0]) : null; };
const countOf = async (page, id) => { const l = page.locator(`[data-testid="${id}"]`).first(); return (await l.count()) ? num(await l.innerText()) : null; };
const reqs = (kind, p = null) => net.requests.filter(r => r.url.includes(kind) && (p === null || r.phase === p));

function watch(page, label) {
  page.on("pageerror", e => consoleErrors.push({ label, phase, text: "pageerror:" + e.message }));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push({ label, phase, text: m.text().slice(0, 200) }); });
  page.on("request", request => {
    const url = request.url();
    if (!url.includes("/promotion-item-scopes")) return;
    const body = request.postData();
    let maxArray = 0;
    try { const parsed = body ? JSON.parse(body) : null; const walk = v => { if (Array.isArray(v)) { maxArray = Math.max(maxArray, v.length); v.forEach(walk); } else if (v && typeof v === "object") Object.values(v).forEach(walk); }; walk(parsed); } catch { /* ignore */ }
    net.maxArray = Math.max(net.maxArray, maxArray);
    if (body) net.maxRequestBytes = Math.max(net.maxRequestBytes, Buffer.byteLength(body));
    net.requests.push({ phase, method: request.method(), url: url.replace(/^https?:\/\/[^/]+/, ""), maxArray });
  });
}

async function openNew(page, locale = "fa") {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
  const cur = page.locator('[data-testid="promotion-preview-currency"]');
  if (await cur.count()) {
    await cur.click();
    await page.waitForSelector('[data-testid="promotion-preview-currency-popup"]');
    const irr = page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
    await ((await irr.count()) ? irr : page.locator('[data-testid="promotion-preview-currency-option"]').first()).click();
    await page.waitForTimeout(250);
  }
}
const nav = async (page, id) => { await page.click(`[data-testid="promotion-preview-nav-${id}"]`); await page.waitForTimeout(350); };
const review = async (page) => { await page.click('[data-testid="promotion-preview-review"]'); await page.waitForTimeout(800); };

const picker = (page, kind) => page.locator(`[data-testid="item-scope-picker-${kind}"]`);
const pickerCount = (page) => countOf(page, "item-scope-picker-offer-count");
async function searchPicker(page, kind, term) {
  const search = page.locator(`[data-testid="item-scope-picker-${kind}"] [data-app-grid-search]`).first();
  await search.fill(term);
  await search.press("Enter");
  await page.waitForTimeout(1000);
}
const rowsOf = (page, kind) => page.locator(`[data-testid="item-scope-picker-${kind}-grid"] .ag-row`);
async function waitPickerCount(page, kind, expected, timeout = 30000) {
  const started = Date.now();
  while (Date.now() - started < timeout) {
    const got = await countOf(page, `item-scope-picker-${kind}-count`);
    if (got === expected) return got;
    await page.waitForTimeout(120);
  }
  return countOf(page, `item-scope-picker-${kind}-count`);
}
async function openPicker(page, kind) {
  await page.click(`[data-testid="items-select-${kind}"]`);
  await page.waitForSelector(`[data-testid="item-scope-picker-${kind}"]`, { timeout: 15000 });
  await page.waitForFunction(([k]) => document.querySelectorAll(`[data-testid="item-scope-picker-${k}-grid"] .ag-row`).length >= 1, [kind], { timeout: 30000 });
  await page.waitForTimeout(1500);
}
async function burstToggle(page, kind, indexes) {
  const rows = rowsOf(page, kind);
  for (const index of indexes) await rows.nth(index).locator(".ag-selection-checkbox").click({ timeout: 5000 });
}
async function pickerNext(page, kind) {
  await picker(page, kind).getByRole("button", { name: /بعدی|Next/ }).first().click();
  await page.waitForTimeout(850);
}
async function pickerPrev(page, kind) {
  await picker(page, kind).getByRole("button", { name: /قبلی|Previous/ }).first().click();
  await page.waitForTimeout(850);
}
async function confirmPicker(page, kind) {
  await page.click(`[data-testid="item-scope-picker-${kind}-confirm"]`);
  try {
    await page.waitForSelector(`[data-testid="item-scope-picker-${kind}"]`, { state: "detached", timeout: 20000 });
  } catch (error) {
    const root = page.locator(`[data-testid="item-scope-picker-${kind}"]`);
    console.log("CONFIRM-DEBUG", kind, "countText:", await root.locator(`[data-testid="item-scope-picker-${kind}-count"]`).innerText().catch(() => "?"), "feedback:", await root.locator(`[data-testid="item-scope-picker-${kind}-feedback"]`).innerText().catch(() => "none"), "confirmDisabled:", await root.locator(`[data-testid="item-scope-picker-${kind}-confirm"]`).isDisabled().catch(() => "?"));
    throw error;
  }
  await page.waitForTimeout(1000);
}
async function cancelPicker(page, kind) {
  await page.click(`[data-testid="item-scope-picker-${kind}-cancel"]`);
  await page.waitForSelector(`[data-testid="item-scope-picker-${kind}"]`, { state: "detached", timeout: 20000 });
  await page.waitForTimeout(600);
}
async function waitScope(page, expect) {
  const started = Date.now();
  while (Date.now() - started < 30000) {
    const got = [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
    if (expect.every((v, i) => v === null || got[i] === v)) return got;
    await page.waitForTimeout(200);
  }
  return [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
}
async function setDynamicBrand(page, brandName) {
  await page.click('[data-testid="items-mode-dynamic"]');
  await page.waitForSelector('[data-testid="items-dynamic"]');
  const hasOperator = await page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').count();
  if (!hasOperator) { await page.locator('[data-testid="promotion-offer-add-filter"]').selectOption("brand"); await page.waitForTimeout(500); }
  const opSelect = page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').first();
  if ((await opSelect.inputValue()) !== "eq") { await opSelect.selectOption("eq"); await page.waitForTimeout(350); }
  await page.locator('[data-testid="items-dynamic"] [data-testid^="promotion-offer-filter-s-"] button').first().click();
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { timeout: 15000 });
  await page.waitForTimeout(500);
  const dialog = page.locator('[data-testid="promotion-reference-brand"]');
  await dialog.locator('[data-testid="promotion-reference-brand-tab-selected"]').click();
  await page.waitForTimeout(350);
  for (let i = 0; i < 8; i += 1) {
    const rr = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
    if ((await rr.count()) === 0) break;
    await rr.first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(280);
  }
  await dialog.locator('[data-testid="promotion-reference-brand-tab-all"]').click();
  await page.waitForTimeout(300);
  const search = dialog.locator("[data-app-grid-search]").first();
  await search.fill(brandName);
  await search.press("Enter");
  await page.waitForTimeout(900);
  const rr = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
  let picked = false;
  for (let i = 0; i < await rr.count(); i += 1) {
    if (norm(await rr.nth(i).innerText()).toLowerCase().includes(brandName.toLowerCase())) {
      await rr.nth(i).locator(".ag-selection-checkbox").click();
      picked = true;
      break;
    }
  }
  if (!picked) throw new Error("brand not found " + brandName);
  await page.waitForTimeout(200);
  await page.click('[data-testid="promotion-reference-brand-confirm"]');
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { state: "detached", timeout: 20000 });
  await page.waitForTimeout(300);
}

(async () => {
  const browser = await chromium.launch();
  const evidence = { buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim(), checks, consoleErrors, network: net };
  try {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    page.on("dialog", d => void d.accept());
    watch(page, "fa1440");
    await openNew(page);
    await nav(page, "items");
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForSelector('[data-testid="items-select-offer"]');

    // ——— U01: stable dialog, burst, retry, clear/confirm/cancel, bulk ———
    phase = "u01-open";
    await openPicker(page, "offer");
    const initialQueries = reqs("/candidates/query").length;
    await page.evaluate(() => {
      const root = document.querySelector('[data-testid="item-scope-picker-offer"]');
      window.__btnMutations = [];
      window.__btnObs = new MutationObserver(list => {
        for (const m of list) {
          if (m.type === "attributes" && m.target && m.target.tagName === "BUTTON") window.__btnMutations.push({ id: m.target.getAttribute("data-testid") || "", attr: m.attributeName });
        }
      });
      window.__btnObs.observe(root, { subtree: true, attributes: true, attributeFilter: ["disabled", "class", "style"] });
    });
    const styleSnap = () => page.evaluate(() => {
      const root = document.querySelector('[data-testid="item-scope-picker-offer"]');
      const pick = id => { const el = root.querySelector(`[data-testid="item-scope-picker-offer-${id}"]`); if (!el) return null; const r = el.getBoundingClientRect(); const s = getComputedStyle(el); return { x: Math.round(r.x), y: Math.round(r.y), w: Math.round(r.width), h: Math.round(r.height), color: s.color, bg: s.backgroundColor }; };
      const row = root.querySelector(".ag-row");
      return { confirm: pick("confirm"), cancel: pick("cancel"), clear: pick("clear"), tabAll: pick("tab-all"), offset: row ? row.offsetTop : -1, scroll: root.querySelector('[class*="ag-body-viewport"]')?.scrollTop ?? -1 };
    });
    const before = await styleSnap();
    phase = "u01-burst";
    const burstStartReqs = net.requests.length;
    await burstToggle(page, "offer", Array.from({ length: 10 }, (_, i) => i));
    const count10 = await waitPickerCount(page, "offer", 10);
    await page.waitForTimeout(400);
    const afterBurst = await styleSnap();
    const mutations = await page.evaluate(() => { window.__btnObs.disconnect(); return window.__btnMutations; });
    const flicker = mutations.filter(m => !m.id.includes("-clear"));
    const clearMutations = mutations.filter(m => m.id.includes("-clear"));
    const burstDeltas = reqs("/delta", "u01-burst").length;
    const burstQueries = reqs("/candidates/query", "u01-burst").length;
    ok("U01-burst-stable-no-flicker", count10 === 10 && flicker.length === 0 && burstQueries === 0 && burstDeltas >= 1 && burstDeltas <= 12
      && JSON.stringify(before.confirm) === JSON.stringify(afterBurst.confirm) && JSON.stringify(before.cancel) === JSON.stringify(afterBurst.cancel)
      && JSON.stringify(before.clear) === JSON.stringify(afterBurst.clear) && before.offset === afterBurst.offset && before.scroll === afterBurst.scroll,
      `count=${count10}; flickerMutations=${JSON.stringify(flicker.slice(0, 4))}; clearTransitions=${clearMutations.length}; deltaWrites=${burstDeltas}; candidateQueries=${burstQueries}; confirmStable=${JSON.stringify(before.confirm) === JSON.stringify(afterBurst.confirm)}; clearRectStable=${JSON.stringify(before.clear) === JSON.stringify(afterBurst.clear)}`);

    // 20 sequential toggles off then on quickly; candidate page and pager remain, no lost input.
    phase = "u01-toggle20";
    // rows 0..9 are currently selected: 10 toggles clear them, 10 more select rows 10..19 (20 sequential changes).
    await burstToggle(page, "offer", Array.from({ length: 10 }, (_, i) => i));
    const down0 = await waitPickerCount(page, "offer", 0);
    await burstToggle(page, "offer", Array.from({ length: 10 }, (_, i) => 10 + i));
    const up10 = await waitPickerCount(page, "offer", 10);
    // same-row rapid double toggle returns to the same membership
    const r0 = rowsOf(page, "offer").nth(0).locator(".ag-selection-checkbox");
    await r0.click(); await r0.click();
    const afterDouble = await waitPickerCount(page, "offer", 10);
    const toggle20Queries = reqs("/candidates/query", "u01-toggle20").length;
    const toggle20Deltas = reqs("/delta", "u01-toggle20").length;
    const afterToggles = await styleSnap();
    ok("U01-sequential-toggles-and-same-row", down0 === 0 && up10 === 10 && afterDouble === 10 && toggle20Queries === 0 && toggle20Deltas >= 2 && toggle20Deltas <= 45
      && afterToggles.offset === before.offset && afterToggles.scroll === before.scroll,
      `down=${down0}; up=${up10}; sameRowDouble=${afterDouble}; candidateQueries=${toggle20Queries}; deltaWrites=${toggle20Deltas}; totalDeltaWrites=${burstDeltas + toggle20Deltas} (UAT-02 baseline 42 serialized); offset=${afterToggles.offset}; scroll=${afterToggles.scroll}`);

    // selected-only view and selected count
    const dlg = picker(page, "offer");
    await dlg.locator('[data-testid="item-scope-picker-offer-tab-selected"]').click();
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="item-scope-picker-offer-grid"] .ag-row').length > 0, null, { timeout: 12000 }).catch(() => undefined);
    await page.waitForTimeout(600);
    const selectedRows = await rowsOf(page, "offer").count();
    await dlg.locator('[data-testid="item-scope-picker-offer-tab-all"]').click();
    await page.waitForTimeout(1500);
    ok("U01-selected-only-view", selectedRows === 10, `selectedRows=${selectedRows}`);

    // clear during pending writes: burst deselect then clear immediately
    phase = "u01-clear-pending";
    await burstToggle(page, "offer", [0, 1, 2, 3, 4]);
    await page.click('[data-testid="item-scope-picker-offer-clear"]');
    const afterClear = await waitPickerCount(page, "offer", 0, 40000);
    await page.waitForTimeout(1500);
    ok("U01-clear-during-pending", afterClear === 0, `countAfterClear=${afterClear}; delta=${reqs("/delta", "u01-clear-pending").length}; clear=${reqs("/clear", "u01-clear-pending").length}`);

    // confirm during pending writes: burst 5 then confirm immediately
    phase = "u01-confirm-pending";
    await burstToggle(page, "offer", [0, 1, 2, 3, 4]);
    await page.click('[data-testid="item-scope-picker-offer-confirm"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { state: "detached", timeout: 60000 });
    await page.waitForTimeout(1200);
    const confirmedCounts = await waitScope(page, [null, 5, null]);
    ok("U01-confirm-awaits-pending", confirmedCounts[1] === 5, `scopeOffers=${confirmedCounts.join("/")}; delta=${reqs("/delta", "u01-confirm-pending").length}; commit=${reqs("/confirm", "u01-confirm-pending").length}`);

    // reopen: base has 5; burst deselect 3 then cancel -> base preserved
    phase = "u01-cancel-pending";
    await openPicker(page, "offer");
    const reopenedCount = await pickerCount(page);
    await burstToggle(page, "offer", [0, 1, 2]);
    await page.click('[data-testid="item-scope-picker-offer-cancel"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { state: "detached", timeout: 20000 });
    await page.waitForTimeout(700);
    await openPicker(page, "offer");
    const afterCancelCount = await pickerCount(page);
    ok("U01-cancel-safe-ordering", reopenedCount === 5 && afterCancelCount === 5, `reopened=${reopenedCount}; afterCancelReopen=${afterCancelCount}; delta=${reqs("/delta", "u01-cancel-pending").length}`);

    // error + explicit retry keeps intent
    phase = "u01-retry";
    let failedOnce = false;
    await page.route("**/delta", async route => {
      if (!failedOnce) { failedOnce = true; await route.fulfill({ status: 500, contentType: "application/json", body: JSON.stringify({ errorCode: "platform.unexpected", title: "error" }) }); return; }
      await route.continue();
    });
    await rowsOf(page, "offer").nth(0).locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(1200);
    const retryButton = page.locator('[data-testid="item-scope-picker-offer"] button').filter({ hasText: /تلاش مجدد|Retry|Повторить/ }).first();
    const retryVisible = await retryButton.count();
    const feedback = page.locator('[data-testid="item-scope-picker-offer-feedback"]');
    if (await feedback.count()) await feedback.getByRole("button").last().click();
    await page.waitForTimeout(300);
    if (retryVisible) await retryButton.click();
    await waitPickerCount(page, "offer", 4, 15000);
    const afterRetry = await pickerCount(page);
    await page.unroute("**/delta");
    ok("U01-error-retry", failedOnce && retryVisible >= 1 && afterRetry === 4, `retryVisible=${retryVisible}; afterRetry=${afterRetry}; deltaWrites=${reqs("/delta", "u01-retry").length}`);

    // bulk select-all preview + confirm + clear, then cancel keeps base (5)
    phase = "u01-bulk";
    await page.click('[data-testid="item-scope-picker-offer-server-select-all-matching"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]', { timeout: 20000 });
    const bulkConfirmText = norm(await page.locator('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]').innerText());
    await page.locator('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]').getByRole("button").last().click();
    await page.waitForSelector('[data-testid="item-scope-picker-offer-server-all-matching-completed"]', { timeout: 90000 });
    const bulkCount = await waitPickerCount(page, "offer", 3123, 30000);
    await page.click('[data-testid="item-scope-picker-offer-server-clear-all-matching"]');
    const clearedBulk = await waitPickerCount(page, "offer", 0, 30000);
    await cancelPicker(page, "offer");
    const baseAfterBulk = await waitScope(page, [null, 5, null]);
    ok("U01-bulk-and-cancel-base", bulkConfirmText.includes("3123") && bulkCount === 3123 && clearedBulk === 0 && baseAfterBulk[1] === 5,
      `confirmText="${bulkConfirmText.slice(0, 60)}"; bulkCount=${bulkCount}; cleared=${clearedBulk}; baseOffers=${baseAfterBulk[1]}`);
    await shot(page, "u01-items-base-fa-1440");

    // ——— U02: 60 real rows, 3 pages, columns, money display, cross-page edits, off-page invalid ———
    phase = "u02-select-sixty";
    await openPicker(page, "offer");
    await page.click('[data-testid="item-scope-picker-offer-clear"]');
    await waitPickerCount(page, "offer", 0, 30000);
    await page.waitForTimeout(1500);
    await burstToggle(page, "offer", Array.from({ length: 20 }, (_, i) => i));
    await waitPickerCount(page, "offer", 20);
    await pickerNext(page, "offer");
    await burstToggle(page, "offer", Array.from({ length: 20 }, (_, i) => i));
    await waitPickerCount(page, "offer", 40);
    await pickerNext(page, "offer");
    await burstToggle(page, "offer", Array.from({ length: 20 }, (_, i) => i));
    const sixtyStaged = await waitPickerCount(page, "offer", 60);
    await confirmPicker(page, "offer");
    const sixtyCounts = await waitScope(page, [null, 60, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    const spEntry = await page.locator('[data-testid="benefit-catalog-set-price"]').count();
    if (spEntry) await page.click('[data-testid="benefit-catalog-set-price"]');
    await page.waitForSelector('[data-testid="scoped-setprice-table"]', { timeout: 60000 });
    await page.waitForTimeout(600);
    const page1Rows = await page.locator('[data-testid="sp-price-row-offer"]').count();
    const totalText = norm(await page.locator('[data-testid="sp-total-count"]').innerText());
    const pager1 = norm(await page.locator('[data-testid="sp-pager-page"]').innerText());
    const tableText = norm(await page.locator('[data-testid="scoped-setprice-table"]').innerText());
    const columnsOk = ["کالا", "واریانت", "فروشنده", "قیمت فعلی", "قیمت ویژه"].every(col => tableText.includes(col));
    const prePriceReqs = reqs("/matched").length + reqs("/resolve").length;
    // money grouping while editing
    await page.fill('[data-testid="sp-group-price"]', "1200000");
    await page.waitForTimeout(300);
    const groupDisplay = await page.locator('[data-testid="sp-group-price"]').inputValue();
    await page.fill('[data-testid="sp-group-price"]', "1");
    await page.waitForTimeout(200);
    await page.click('[data-testid="sp-group-apply"]');
    await page.waitForTimeout(500);
    const row0Group = await page.locator('[data-testid="sp-row-price-0"]').inputValue();
    await shot(page, "u02-sixty-page1-fa-1440");
    ok("U02-sixty-pagination-columns-money", sixtyStaged === 60 && sixtyCounts[1] === 60 && spEntry === 1 && page1Rows === 20 && totalText.includes("60")
      && pager1 === "صفحهٔ 1 از 3" && columnsOk && groupDisplay === "۱٬۲۰۰٬۰۰۰" && norm(row0Group) === "1",
      `staged=${sixtyStaged}; scope=${sixtyCounts[1]}; pageRows=${page1Rows}; total="${totalText}"; pager="${pager1}"; columns=${columnsOk}; groupDisplay="${groupDisplay}"; row0="${row0Group}"`);
    // page 3 edit + return persistence
    await page.click('[data-testid="sp-pager-next"]'); await page.waitForTimeout(400);
    await page.click('[data-testid="sp-pager-next"]'); await page.waitForTimeout(500);
    const pager3 = norm(await page.locator('[data-testid="sp-pager-page"]').innerText());
    const page3Rows = await page.locator('[data-testid="sp-price-row-offer"]').count();
    const row40Group = await page.locator('[data-testid="sp-row-price-40"]').inputValue();
    await page.fill('[data-testid="sp-row-price-40"]', "2");
    await page.waitForTimeout(250);
    await page.click('[data-testid="sp-pager-prev"]'); await page.waitForTimeout(400);
    await page.click('[data-testid="sp-pager-prev"]'); await page.waitForTimeout(500);
    const row0Back = await page.locator('[data-testid="sp-row-price-0"]').inputValue();
    await page.click('[data-testid="sp-pager-next"]'); await page.waitForTimeout(400);
    await page.click('[data-testid="sp-pager-next"]'); await page.waitForTimeout(500);
    const row40Back = await page.locator('[data-testid="sp-row-price-40"]').inputValue();
    const priceRefetch = reqs("/matched").length + reqs("/resolve").length - prePriceReqs;
    ok("U02-cross-page-edits-preserved", pager3 === "صفحهٔ 3 از 3" && page3Rows === 20 && norm(row40Group) === "1" && norm(row0Back) === "1" && norm(row40Back) === "2" && priceRefetch === 0,
      `pager3="${pager3}"; rows=${page3Rows}; row40Group=${row40Group}; row0Back=${row0Back}; row40Back=${row40Back}; priceRefetch=${priceRefetch}`);
    // off-page invalid blocks save
    phase = "u02-offpage-invalid";
    await page.fill('[data-testid="sp-row-price-40"]', "999999999999999");
    await page.waitForTimeout(300);
    await page.click('[data-testid="sp-pager-prev"]'); await page.waitForTimeout(350);
    await page.click('[data-testid="sp-pager-prev"]'); await page.waitForTimeout(350);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1000);
    const blockedOffPage = await page.locator('[data-testid="benefit-save-blocked"]').count();
    const blockedOffText = blockedOffPage ? norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText()) : "";
    if (blockedOffPage) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.waitForTimeout(300);
    await page.click('[data-testid="sp-pager-next"]'); await page.waitForTimeout(350);
    await page.click('[data-testid="sp-pager-next"]'); await page.waitForTimeout(350);
    await page.fill('[data-testid="sp-row-price-40"]', "2");
    await page.waitForTimeout(300);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1200);
    const blockedFixed = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (blockedFixed) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    const savedRows = await page.locator('[data-testid^="benefit-row-"]').count();
    ok("U02-off-page-invalid-blocks-save", blockedOffPage === 1 && /قیمت|کمتر|بیشتر/.test(blockedOffText) && blockedFixed === 0 && savedRows === 1,
      `blockedOff=${blockedOffPage} "${blockedOffText.slice(0, 70)}"; afterFixBlocked=${blockedFixed}; savedRows=${savedRows}`);
    await shot(page, "u02-saved-fa-1440");

    // stale scope: deselect one Offer (59 targets) -> editing the 60-row draft loads new rows and save is blocked as stale
    phase = "u02-stale-scope";
    await nav(page, "items");
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForTimeout(400);
    await openPicker(page, "offer");
    await burstToggle(page, "offer", [0]);
    await page.waitForTimeout(900);
    await confirmPicker(page, "offer");
    await waitScope(page, [null, 59, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.locator('[data-testid^="benefit-edit-"]').first().click();
    await page.waitForSelector('[data-testid="scoped-setprice-table"]', { timeout: 60000 });
    await page.waitForTimeout(700);
    const staleRows = await page.locator('[data-testid="sp-price-row-offer"]').count();
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1000);
    const blockedStale = await page.locator('[data-testid="benefit-save-blocked"]').count();
    const blockedStaleText = blockedStale ? norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText()) : "";
    if (blockedStale) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
    ok("U02-scope-change-blocks-stale-save", staleRows === 20 && blockedStale === 1 && /تغییر|بررسی/.test(blockedStaleText),
      `editorRows=${staleRows}; blocked=${blockedStale} "${blockedStaleText.slice(0, 70)}"`);

    // restore 60 then add the 61st -> hidden + blocked + preserved
    phase = "u02-sixty-one";
    await nav(page, "items");
    await openPicker(page, "offer");
    await burstToggle(page, "offer", [0]);
    await page.waitForTimeout(900);
    await waitPickerCount(page, "offer", 60);
    await confirmPicker(page, "offer");
    await waitScope(page, [null, 60, null]);
    await openPicker(page, "offer");
    await pickerNext(page, "offer"); await pickerNext(page, "offer"); await pickerNext(page, "offer");
    await burstToggle(page, "offer", [0]);
    const staged61 = await waitPickerCount(page, "offer", 61);
    await confirmPicker(page, "offer");
    const counts61 = await waitScope(page, [null, 61, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    const hidden61 = await page.locator('[data-testid="benefit-catalog-set-price"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
    await page.waitForTimeout(400);
    const rowsBefore61 = await page.locator('[data-testid^="benefit-row-"]').count();
    await page.locator('[data-testid^="benefit-edit-"]').first().click();
    await page.waitForTimeout(700);
    const editorOpen61 = await page.locator('[data-testid="benefit-editor-set-price"]').count();
    const block61 = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (block61) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    const rowsAfter61 = await page.locator('[data-testid^="benefit-row-"]').count();
    await review(page);
    const review61 = norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
    ok("U02-61-hidden-blocked-preserved", staged61 === 61 && counts61[1] === 61 && hidden61 === 0 && editorOpen61 === 0 && block61 >= 1 && rowsBefore61 === 1 && rowsAfter61 === 1 && /قیمت ویژه/.test(review61),
      `staged=${staged61}; scope=${counts61[1]}; catalog=${hidden61}; editorOpen=${editorOpen61}; block=${block61}; rows=${rowsBefore61}->${rowsAfter61}`);

    // ——— U04: three direct fixed modes on direct product scope (2 products) ———
    phase = "u04-setup";
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-rule-bar"]');
    await page.click('[data-testid="rule-add"]');
    await page.waitForTimeout(500);
    const ruleOptions = await page.locator('[data-testid="rule-active-select"] option').evaluateAll(n => n.map(o => ({ value: o.value })));
    const ruleB = ruleOptions[ruleOptions.length - 1].value;
    await page.fill('[data-testid="rule-name-input"]', "RULE-B");
    await page.waitForTimeout(200);
    await nav(page, "items");
    await page.waitForSelector('[data-testid="items-mode-direct"]');
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForSelector('[data-testid="items-select-product"]');
    await openPicker(page, "product");
    await searchPicker(page, "product", "ایسوس");
    await burstToggle(page, "product", [0, 1]);
    const stagedProducts = await waitPickerCount(page, "product", 2);
    await confirmPicker(page, "product");
    const productCounts = await waitScope(page, [2, null, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    await page.click('[data-testid="benefit-catalog-fixed"]');
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    const amountInput = page.locator('[data-testid$="-amount-input"]').first();
    await amountInput.fill("500000");
    await page.waitForTimeout(300);
    const amountDisplay = await amountInput.inputValue();
    const modeButtons = await page.locator('[data-testid="fixed-mode-radios"] label').allInnerTexts();
    const modeOptions = modeButtons.map(t => norm(t));
    ok("U04-three-direct-modes-and-money", stagedProducts === 2 && productCounts[0] === 2 && modeOptions.length === 3
      && modeOptions.some(t => t.includes("مبلغ ثابت روی مجموع کالاهای مشمول")) && modeOptions.some(t => t.includes("به ازای هر واحد کالا")) && modeOptions.some(t => t.includes("تکرارشونده") && t.includes("ترکیب کامل"))
      && amountDisplay === "۵۰۰٬۰۰۰" && await page.locator('[data-testid="fixed-repeat-step"]').count() === 0,
      `products=${productCounts.join("/")}; modes=${modeOptions.join(" | ")}; amountDisplay="${amountDisplay}"; legacyScalarInputs=${await page.locator('[data-testid="fixed-repeat-step"]').count()}`);
    // switch to combination and enter quantities
    await page.locator('[data-testid="fixed-mode-radios"] input[value="combination"]').check();
    await page.waitForTimeout(500);
    const comboRows = page.locator('[data-testid^="fixed-combo-row-"]');
    const comboRowCount = await comboRows.count();
    const qtyInputs = page.locator('[data-testid^="fixed-combo-qty-"]');
    await qtyInputs.nth(0).fill("2");
    await qtyInputs.nth(1).fill("3");
    await page.waitForTimeout(300);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1000);
    const blockedCombo = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (blockedCombo) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
    const comboRewardRows = await page.locator('[data-testid^="benefit-row-"]').count();
    ok("U04-combination-authoring-two-products", comboRowCount === 2 && blockedCombo === 0 && comboRewardRows >= 1,
      `comboRows=${comboRowCount}; qty=${await qtyInputs.count()}; blocked=${blockedCombo}; benefitRows=${comboRewardRows}`);
    await shot(page, "u04-combination-two-fa-1440");

    // scope change -> preserves existing quantities, requires new, blocks save
    phase = "u04-scope-change";
    await nav(page, "items");
    await openPicker(page, "product");
    await searchPicker(page, "product", "ایسوس");
    await burstToggle(page, "product", [2]);
    await waitPickerCount(page, "product", 3);
    await confirmPicker(page, "product");
    const products3 = await waitScope(page, [3, null, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.locator('[data-testid^="benefit-edit-"]').last().click();
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    await page.waitForTimeout(600);
    const editMode = await page.locator('[data-testid="fixed-mode-radios"] input[value="combination"]').isChecked();
    const rows3 = await page.locator('[data-testid^="fixed-combo-row-"]').count();
    const qtyValues = await page.locator('[data-testid^="fixed-combo-qty-"]').evaluateAll(nodes => nodes.map(n => n.value));
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(800);
    const blockedMissing = await page.locator('[data-testid="benefit-save-blocked"]').count();
    const missingText = blockedMissing ? norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText()) : "";
    if (blockedMissing) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(400);
    const rewardStillThere = await page.locator('[data-testid^="benefit-row-"]').count();
    ok("U04-scope-change-preserves-blocks-new", products3[0] === 3 && editMode && rows3 === 3 && JSON.stringify([...qtyValues].sort()) === JSON.stringify(["", "2", "3"]) && blockedMissing === 1 && /تعداد|مثبت/.test(missingText) && rewardStillThere >= 1,
      `products=${products3[0]}; modeCombination=${editMode}; rows=${rows3}; quantities=${JSON.stringify(qtyValues)}; blocked="${missingText.slice(0, 60)}"; rewardPreserved=${rewardStillThere}`);

    // 52 products (Nestle) hides repeating mode and blocks existing combination without dropping it
    phase = "u04-over-fifty";
    await nav(page, "items");
    await setDynamicBrand(page, "Nestle");
    const nestleCounts = await waitScope(page, [52, null, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.locator('[data-testid^="benefit-edit-"]').last().click();
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    await page.waitForTimeout(500);
    const overModeOptions = (await page.locator('[data-testid="fixed-mode-radios"] label').allInnerTexts()).map(norm);
    const blockedOver = await page.locator('[data-testid="fixed-combination-blocked"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(400);
    const overRewardRows = await page.locator('[data-testid^="benefit-row-"]').count();
    await review(page);
    const reviewOver = norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
    await shot(page, "u04-over-fifty-fa-1440");
    ok("U04-over-fifty-hides-blocks-preserves", nestleCounts[0] === 52 && overModeOptions.length === 2 && !overModeOptions.some(t => t.includes("تکرارشونده")) && blockedOver === 1 && overRewardRows >= 1 && /تکرارشونده|قیمت ویژه|ترکیب/.test(reviewOver),
      `products=${nestleCounts[0]}; modes=${overModeOptions.join(" | ")}; blockedVisible=${blockedOver}; rewardRows=${overRewardRows}; reviewError=${/تکرارشونده|قیمت ویژه|ترکیب/.test(reviewOver)}`);

    // actual 41-product paginated editor (Adidas): 3 pages 20/20/1, cross-page quantity preservation
    phase = "u04-forty-one";
    await nav(page, "items");
    await setDynamicBrand(page, "Adidas");
    const adidasCounts = await waitScope(page, [41, null, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.locator('[data-testid^="benefit-edit-"]').last().click();
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    await page.waitForTimeout(900);
    const p1Rows = await page.locator('[data-testid^="fixed-combo-row-"]').count();
    const pageText1 = norm(await page.locator('[data-testid="fixed-combo-page"]').innerText());
    await page.locator('[data-testid^="fixed-combo-qty-"]').first().fill("4");
    await page.waitForTimeout(250);
    await page.click('[data-testid="fixed-combo-next"]'); await page.waitForTimeout(350);
    const p2Rows = await page.locator('[data-testid^="fixed-combo-row-"]').count();
    await page.click('[data-testid="fixed-combo-next"]'); await page.waitForTimeout(350);
    const p3Rows = await page.locator('[data-testid^="fixed-combo-row-"]').count();
    const pageText3 = norm(await page.locator('[data-testid="fixed-combo-page"]').innerText());
    await page.click('[data-testid="fixed-combo-prev"]'); await page.waitForTimeout(300);
    await page.click('[data-testid="fixed-combo-prev"]'); await page.waitForTimeout(350);
    const qtyBack = await page.locator('[data-testid^="fixed-combo-qty-"]').first().inputValue();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await shot(page, "u04-forty-one-pages-fa-1440").catch(() => undefined);
    ok("U04-forty-one-product-pages-preserve", adidasCounts[0] === 41 && p1Rows === 20 && p2Rows === 20 && p3Rows === 1 && pageText1.includes("1 از 3") && pageText3.includes("3 از 3") && qtyBack === "4",
      `products=${adidasCounts[0]}; rows=${p1Rows}/${p2Rows}/${p3Rows}; pager1="${pageText1}"; pager3="${pageText3}"; page1QtyBack=${qtyBack}`);

    // 0 and 9 actual scopes: hidden at 0, available at 9
    phase = "u04-zero-nine";
    await nav(page, "items");
    await setDynamicBrand(page, "Canon");
    const canonCounts = await waitScope(page, [0, 0, 0]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    await page.click('[data-testid="benefit-catalog-fixed"]');
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    const zeroModes = (await page.locator('[data-testid="fixed-mode-radios"] label').allInnerTexts()).map(norm);
    await page.click('[data-testid="benefit-editor-cancel"]');
    await nav(page, "items");
    await setDynamicBrand(page, "ASUS");
    const asusCounts = await waitScope(page, [9, 144, 4]);
    await nav(page, "rewards");
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    await page.click('[data-testid="benefit-catalog-fixed"]');
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    await page.locator('[data-testid="fixed-mode-radios"] input[value="combination"]').check();
    await page.waitForTimeout(500);
    const rows9 = await page.locator('[data-testid^="fixed-combo-row-"]').count();
    const total9 = norm(await page.locator('[data-testid="fixed-combination-total"]').innerText());
    await page.click('[data-testid="benefit-editor-cancel"]');
    ok("U04-zero-hidden-nine-available", canonCounts[0] === 0 && zeroModes.length === 2 && !zeroModes.some(t => t.includes("تکرارشونده"))
      && asusCounts[0] === 9 && rows9 === 9 && total9.includes("9"),
      `canon=${canonCounts[0]}; zeroModes=${zeroModes.length}; asus=${asusCounts[0]}; comboRows=${rows9}; total="${total9}"`);

    // Limits cap money input (existing fixed reward on RULE-B? active rule is RULE-B; limits renders campaign rewards? active rule? check)
    await nav(page, "limits");
    await page.waitForSelector('[data-testid="promotion-preview-limits"]');
    const capInputs = page.locator('[data-testid^="benefit-limit-cap-"]');
    const capCount = await capInputs.count();
    let capDisplay = "";
    if (capCount) {
      await capInputs.first().fill("1200000");
      await page.waitForTimeout(300);
      capDisplay = await capInputs.first().inputValue();
      await capInputs.first().fill("");
      await page.waitForTimeout(200);
    }
    ok("U03-limits-money-input-central", capCount >= 1 && capDisplay === "۱٬۲۰۰٬۰۰۰", `capInputs=${capCount}; display="${capDisplay}"`);

    await ctx.close();

    // ——— U03 locale contexts: FA/EN/RU money display, paste normalization, invalid refusal ———
    for (const loc of [{ locale: "en", culture: "en-US", expected: "1,200,000" }, { locale: "ru", culture: "ru-RU", expected: "1 200 000" }, { locale: "fa", culture: "fa-IR", expected: "۱٬۲۰۰٬۰۰۰" }]) {
      const c = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: loc.culture });
      const p = await c.newPage();
      p.on("dialog", d => void d.accept());
      watch(p, loc.locale + "1440");
      await openNew(p, loc.locale);
      await nav(p, "rewards");
      await p.waitForSelector('[data-testid="promotion-benefits-workspace"]');
      await p.click('[data-testid="benefit-add"]');
      await p.waitForSelector('[data-testid="benefit-catalog"]');
      await p.click('[data-testid="benefit-catalog-fixed"]');
      await p.waitForSelector('[data-testid="benefit-editor-fixed"]');
      const input = p.locator('[data-testid$="-amount-input"]').first();
      await input.fill("1200000");
      await p.waitForTimeout(300);
      const shown = await input.inputValue();
      const normalizedShown = norm(shown);
      // paste Persian grouped text via native paste event
      await input.evaluate(el => {
        const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value").set;
        setter.call(el, "۱٬۲۰۰٬۰۰۰");
        el.dispatchEvent(new InputEvent("input", { bubbles: true, inputType: "insertFromPaste", data: "۱٬۲۰۰٬۰۰۰" }));
      });
      await p.waitForTimeout(300);
      const pasted = await input.inputValue();
      // paste malformed text stays visibly invalid and never becomes another amount
      await input.evaluate(el => {
        const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value").set;
        setter.call(el, "12,34");
        el.dispatchEvent(new InputEvent("input", { bubbles: true, inputType: "insertFromPaste", data: "12,34" }));
      });
      await p.waitForTimeout(300);
      const invalidValue = await input.inputValue();
      const ariaInvalid = await input.getAttribute("aria-invalid");
      const matches = loc.locale === "ru" ? /^1[\s\u00a0\u202f]200[\s\u00a0\u202f]000$/.test(shown) : shown === loc.expected;
      const pasteMatches = loc.locale === "ru" ? /^1[\s\u00a0\u202f]200[\s\u00a0\u202f]000$/.test(pasted) : pasted === loc.expected;
      ok(`U03-money-${loc.locale}`, matches && pasteMatches && invalidValue === "12,34" && ariaInvalid === "true",
        `shown="${shown}" (normalized "${normalizedShown}"); pasted="${pasted}"; invalidKept="${invalidValue}" aria-invalid=${ariaInvalid}`);
      await shot(p, `u03-money-${loc.locale}-1440`);
      await c.close();
    }

    // ——— U07 locales + responsive quick pass ———
    const locales = [
      { locale: "en", dir: "ltr", tabs: ["Basic", "Items", "Conditions", "Customers", "Benefits", "Participation & Funding", "Limits", "Simulator"] },
      { locale: "ru", dir: "ltr", tabs: ["Основные сведения", "Товары", "Условия", "Клиенты", "Выгоды", "Участие и финансирование", "Лимиты", "Симулятор"] },
      { locale: "fa", dir: "rtl", tabs: ["اطلاعات پایه", "کالاها", "شرایط", "مشتریان", "مزایا", "مشارکت و تأمین مالی", "محدودیت‌ها", "شبیه‌ساز"] },
    ];
    for (const loc of locales) {
      for (const vp of [{ width: 1440, height: 1000, tag: "1440" }, { width: 390, height: 844, tag: "390" }]) {
        const c = await browser.newContext({ viewport: { width: vp.width, height: vp.height }, locale: loc.locale === "fa" ? "fa-IR" : loc.locale === "ru" ? "ru-RU" : "en-US" });
        const p = await c.newPage();
        p.on("dialog", d => void d.accept());
        watch(p, `${loc.locale}${vp.tag}`);
        await openNew(p, loc.locale);
        const tabs = (await p.locator('[role="tab"]').allInnerTexts()).map(x => x.trim());
        const dir = await p.locator('[data-testid="promotion-design-preview"]').getAttribute("dir");
        await nav(p, "items");
        const modeCount = await p.locator('[data-testid^="items-mode-"]').count();
        const overflow = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, iw: window.innerWidth }));
        await shot(p, `u07-items-${loc.locale}-${vp.tag}`);
        ok(`U07-${loc.locale}-${vp.tag}`, JSON.stringify(tabs) === JSON.stringify(loc.tabs) && dir === loc.dir && modeCount === 3 && overflow.sw <= overflow.iw + 2,
          `dir=${dir}; tabs=${tabs.join("|")}; modes=${modeCount}; overflow=${overflow.sw}/${overflow.iw}`);
        await c.close();
      }
    }
  } catch (error) {
    console.error("SCRIPT ERROR", error && error.stack || error);
    evidence.scriptError = String(error && error.stack || error);
  }
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.failed = checks.filter(c => !c.pass).map(c => c.id);
  evidence.unexpectedConsoleErrors = consoleErrors.filter(e => e.phase !== "u01-retry");
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log("SUMMARY passed=" + checks.filter(c => c.pass).length + " failed=" + checks.filter(c => !c.pass).length + " unexpectedConsoleErrors=" + evidence.unexpectedConsoleErrors.length + " expectedRetryConsoleErrors=" + (consoleErrors.length - evidence.unexpectedConsoleErrors.length));
  console.log("FAILED", JSON.stringify(evidence.failed));
  await browser.close();
})();

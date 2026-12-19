// TOOBA-S11-A OWNER-UAT-02 — browser acceptance for scoped SetPrice, stable selection grid, fixed repeat.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const taskDir = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const outDir = path.join(taskDir, "evidence", "uat-02");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const net = { requests: [], phase: "setup", maxArray: 0, maxRequestBytes: 0 };
let phase = "setup";
let measuredToggleQueries = -1;
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(typeof detail === "string" ? detail : JSON.stringify(detail)).slice(0, 320));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, `${name}.png`), fullPage: true });
const norm = (text) => String(text ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/[٬,]/g, "").replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066\u2067\u2068\u2069]/g, " ").replace(/\s+/g, " ").trim();
const num = (text) => { const m = norm(text).replace(/\s/g, "").match(/\d+/); return m ? Number(m[0]) : null; };
const countOf = async (page, id) => { const l = page.locator(`[data-testid="${id}"]`).first(); return (await l.count()) ? num(await l.innerText()) : null; };
const netOf = (kind) => net.requests.filter(r => r.url.includes(kind));
const actions = () => net.requests.filter(r => /\/promotion-item-scopes/.test(r.url) && r.method === "POST");

function watch(page, label) {
  page.on("pageerror", e => consoleErrors.push(`${label}:pageerror:${e.message}`));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push(`${label}:console:${m.text().slice(0, 240)}`); });
  page.on("request", request => {
    const url = request.url();
    if (!url.includes("/promotion-item-scopes")) return;
    const body = request.postData();
    let maxArray = 0;
    try { const parsed = body ? JSON.parse(body) : null; const walk = v => { if (Array.isArray(v)) { maxArray = Math.max(maxArray, v.length); v.forEach(walk); } else if (v && typeof v === "object") Object.values(v).forEach(walk); }; walk(parsed); } catch { /* ignore */ }
    net.maxArray = Math.max(net.maxArray, maxArray);
    if (body) net.maxRequestBytes = Math.max(net.maxRequestBytes, Buffer.byteLength(body));
    net.requests.push({ phase, method: request.method(), url: url.replace(/^https?:\/\/[^/]+/, ""), bytes: body ? Buffer.byteLength(body) : 0, maxArray });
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

async function openOfferPicker(page) {
  await page.click('[data-testid="items-select-offer"]');
  await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { timeout: 15000 });
  await page.waitForFunction(() => document.querySelectorAll('[data-testid="item-scope-picker-offer-grid"] .ag-row').length >= 20, null, { timeout: 30000 });
  await page.waitForTimeout(1600);
}
const gridRows = page => page.locator('[data-testid="item-scope-picker-offer-grid"] .ag-row');
async function toggleRows(page, indexes) {
  const rows = gridRows(page);
  for (const index of indexes) {
    const box = rows.nth(index).locator(".ag-selection-checkbox");
    await box.click();
    await page.waitForTimeout(170);
  }
}
async function pickerCount(page) { return countOf(page, "item-scope-picker-offer-count"); }
async function gridScroll(page) {
  const info = await page.evaluate(() => {
    const host = document.querySelector('[data-testid="item-scope-picker-offer-grid"]');
    const row = host ? host.querySelector('.ag-row') : null;
    let el = host, scroll = -1;
    while (el) { if (el.scrollHeight > el.clientHeight + 4) { scroll = el.scrollTop; break; } el = el.parentElement; }
    return { first: row ? row.textContent : "", offset: row ? row.offsetTop : -1, scroll };
  });
  const dialogText = await page.locator('[data-testid="item-scope-picker-offer"]').innerText();
  const pager = (dialogText.replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).match(/(\d+)\s*\/\s*(\d+)/) || []).slice(1).join("/");
  return { ...info, pager };
}
async function nextPage(page) {
  const dialog = page.locator('[data-testid="item-scope-picker-offer"]');
  await dialog.getByRole("button", { name: /بعدی|Next/ }).first().click();
  await page.waitForTimeout(900);
}

async function selectExactOffers(page, total) {
  await openOfferPicker(page);
  const picker = page.locator('[data-testid="item-scope-picker-offer"]');
  if ((await pickerCount(page)) > 0) {
    await picker.locator("button").filter({ hasText: /پاک|Clear/ }).first().click();
    await page.waitForTimeout(1200);
  }
  let selected = 0;
  const pages = Math.ceil(total / 20);
  for (let p = 0; p < pages; p += 1) {
    const take = Math.min(20, total - selected);
    await toggleRows(page, Array.from({ length: take }, (_, i) => i));
    selected += take;
    if (selected < total) await nextPage(page);
  }
  const shown = await pickerCount(page);
  await page.click('[data-testid="item-scope-picker-offer-confirm"]');
  await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { state: "detached", timeout: 60000 });
  await page.waitForTimeout(1200);
  return shown;
}

async function waitScope(page, expect) {
  const started = Date.now();
  while (Date.now() - started < 30000) {
    const got = [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
    if (expect.every((value, i) => value === null || got[i] === value)) return got;
    await page.waitForTimeout(250);
  }
  return [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
}

async function setDynamicBrand(page, brandName) {
  await page.click('[data-testid="items-mode-dynamic"]');
  await page.waitForSelector('[data-testid="items-dynamic"]');
  const hasOperator = await page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').count();
  if (!hasOperator) {
    await page.locator('[data-testid="promotion-offer-add-filter"]').selectOption("brand");
    await page.waitForTimeout(500);
  }
  const opSelect = page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').first();
  if ((await opSelect.inputValue()) !== "eq") { await opSelect.selectOption("eq"); await page.waitForTimeout(400); }
  await page.locator('[data-testid="items-dynamic"] [data-testid^="promotion-offer-filter-s-"] button').first().click();
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { timeout: 15000 });
  await page.waitForTimeout(500);
  const dialog = page.locator('[data-testid="promotion-reference-brand"]');
  await dialog.locator('[data-testid="promotion-reference-brand-tab-selected"]').click();
  await page.waitForTimeout(400);
  for (let i = 0; i < 8; i += 1) {
    const rows = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
    if ((await rows.count()) === 0) break;
    await rows.first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(300);
  }
  await dialog.locator('[data-testid="promotion-reference-brand-tab-all"]').click();
  await page.waitForTimeout(300);
  const search = dialog.locator("[data-app-grid-search]").first();
  await search.fill(brandName);
  await search.press("Enter");
  await page.waitForTimeout(900);
  const rows = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
  let picked = false;
  for (let i = 0; i < await rows.count(); i += 1) {
    if (norm(await rows.nth(i).innerText()).toLowerCase().includes(brandName.toLowerCase())) {
      await rows.nth(i).locator(".ag-selection-checkbox").click();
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

async function openSetPrice(page) {
  await nav(page, "rewards");
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  await page.click('[data-testid="benefit-add"]');
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.click('[data-testid="benefit-catalog-set-price"]');
  await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
  await page.waitForSelector('[data-testid="scoped-setprice-table"]', { timeout: 60000 });
  await page.waitForTimeout(800);
}
async function priceRowCount(page) { return page.locator('[data-testid="sp-price-row-offer"]').count(); }

(async () => {
  const browser = await chromium.launch();
  const evidence = { buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim(), checks, consoleErrors, network: net };
  try {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    page.on("dialog", d => void d.accept());
    watch(page, "fa1440");
    await openNew(page);

    // ——— G02: Items buttons + stable selection grid ———
    await nav(page, "items");
    await page.waitForSelector('[data-testid="promotion-items-tab"]');
    await page.click('[data-testid="items-mode-all"]');
    await page.waitForTimeout(700);
    const pressed = await page.locator('[data-testid="items-mode-all"]').evaluate(el => ({ text: getComputedStyle(el).color, bg: getComputedStyle(el).backgroundColor, border: getComputedStyle(el).borderColor }));
    const idle = await page.locator('[data-testid="items-mode-direct"]').evaluate(el => ({ text: getComputedStyle(el).color, bg: getComputedStyle(el).backgroundColor, border: getComputedStyle(el).borderColor }));
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForSelector('[data-testid="items-select-offer"]');
    await page.waitForTimeout(400);
    const selectBtn = await page.locator('[data-testid="items-select-offer"]').evaluate(el => ({ border: getComputedStyle(el).borderColor, font: getComputedStyle(el).fontWeight }));
    const emptyCounts = [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
    ok("G02-mode-contrast-and-empty-direct-zero", pressed.bg !== idle.bg && pressed.text !== idle.text && pressed.border !== idle.border && selectBtn.font === "600" && emptyCounts.join("/") === "0/0/0",
      `pressed=${JSON.stringify(pressed)}; idle=${JSON.stringify(idle)}; select=${JSON.stringify(selectBtn)}; empty=${emptyCounts.join("/")}`);

    await openOfferPicker(page);
    phase = "grid-toggle";
    const initialQueries = netOf("/candidates/query").length;
    const before = await gridScroll(page);
    const beforeCount = await pickerCount(page);
    await toggleRows(page, [0]);
    const afterSingle = await gridScroll(page);
    await toggleRows(page, [0]);
    await toggleRows(page, Array.from({ length: 20 }, (_, i) => i));
    const afterSelect = await gridScroll(page);
    const selected20 = await pickerCount(page);
    await toggleRows(page, Array.from({ length: 20 }, (_, i) => i));
    const afterDeselect = await gridScroll(page);
    const deselected = await pickerCount(page);
    const toggleQueries = netOf("/candidates/query").length - initialQueries;
    measuredToggleQueries = toggleQueries;
    const deltas = netOf("/delta").filter(r => r.phase === "grid-toggle").length;
    ok("G02-checkbox-toggles-stable", toggleQueries === 0 && afterSingle.scroll === before.scroll && afterSingle.offset === before.offset
      && afterSelect.offset === before.offset && afterDeselect.offset === before.offset
      && afterSelect.pager === before.pager && afterDeselect.pager === before.pager
      && afterSelect.first === before.first && afterDeselect.first === before.first && selected20 === 20 && deselected === 0 && deltas >= 20,
      `candidateRequery=${toggleQueries}; scrollSingleToggle=${before.scroll}->${afterSingle.scroll}; offset=${before.offset}->${afterSelect.offset}->${afterDeselect.offset}; pager=${before.pager}->${afterSelect.pager}->${afterDeselect.pager}; firstRowStable=${afterSelect.first === before.first}; selected=${selected20}; afterDeselect=${deselected}; deltaRequests=${deltas}; beforeCount=${beforeCount}`);

    // search + pagination + selected-only + bulk + clear + cancel
    phase = "grid-aux";
    const dialog = page.locator('[data-testid="item-scope-picker-offer"]');
    const qBeforeSearch = netOf("/candidates/query").length;
    const allFirst = (await gridScroll(page)).first;
    const search = page.locator('[data-testid="item-scope-picker-offer"] [data-app-grid-search]').first();
    await search.fill("VAR-");
    await search.press("Enter");
    await page.waitForTimeout(1200);
    const qAfterSearch = netOf("/candidates/query").length;
    const searchFirst = (await gridScroll(page)).first;
    const pagerText = norm(await dialog.innerText());
    const searchPageCount = Number((pagerText.match(/1 \/ (\d+)/) || [])[1] ?? 0);
    await search.fill("");
    await search.press("Enter");
    await page.waitForTimeout(1000);
    const page1First = (await gridScroll(page)).first;
    await nextPage(page);
    const page2First = (await gridScroll(page)).first;
    const qAfterPage = netOf("/candidates/query").length;
    await dialog.getByRole("button", { name: /قبلی|Previous/ }).first().click();
    await page.waitForTimeout(900);
    await toggleRows(page, [0, 1]);
    await dialog.locator('[data-testid="item-scope-picker-offer-tab-selected"]').click();
    await page.waitForTimeout(900);
    const selectedTabRows = await gridRows(page).count();
    await dialog.locator('[data-testid="item-scope-picker-offer-tab-all"]').click();
    await page.waitForTimeout(800);
    await page.click('[data-testid="item-scope-picker-offer-server-select-all-matching"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]', { timeout: 20000 });
    const bulkText = norm(await page.locator('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]').innerText());
    await page.locator('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]').getByRole("button").last().click();
    await page.waitForSelector('[data-testid="item-scope-picker-offer-server-all-matching-completed"]', { timeout: 90000 });
    await page.waitForTimeout(800);
    const bulkCount = await pickerCount(page);
    const clearVisible = await page.locator('[data-testid="item-scope-picker-offer-server-clear-all-matching"]').count();
    await page.click('[data-testid="item-scope-picker-offer-server-clear-all-matching"]');
    await page.waitForTimeout(1500);
    const afterClear = await pickerCount(page);
    await toggleRows(page, [0, 1, 2]);
    const staged = await pickerCount(page);
    await page.click('[data-testid="item-scope-picker-offer-cancel"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { state: "detached", timeout: 15000 });
    await page.waitForTimeout(900);
    const afterCancelCounts = [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
    ok("G02-search-page-selected-bulk-clear-cancel", qAfterSearch > qBeforeSearch && searchFirst !== allFirst && page2First !== page1First
      && qAfterPage > qAfterSearch && selectedTabRows === 2 && bulkText.includes("3123") && bulkCount !== null && bulkCount > 1000
      && clearVisible === 1 && afterClear === 0 && staged === 3 && afterCancelCounts.join("/") === "0/0/0",
      `queries search=${qAfterSearch - qBeforeSearch} page=${qAfterPage - qAfterSearch}; searchRowsChanged=${searchFirst !== allFirst}; searchPages=${searchPageCount}; pagesDiffer=${page2First !== page1First}; selectedTab=${selectedTabRows}; bulk=${bulkCount} confirmText="${bulkText.slice(0, 60)}"; clear=${clearVisible}; afterClear=${afterClear}; staged=${staged}; afterCancel=${afterCancelCounts.join("/")}`);
    await shot(page, "g02-picker-states-fa-1440");

    // ——— G03/G04 boundary 1: one real Offer, price editor ———
    phase = "price-one";
    const one = await selectExactOffers(page, 1);
    const oneCounts = await waitScope(page, [1, 1, 1]);
    await openSetPrice(page);
    const oneRows = await priceRowCount(page);
    const entryVisible = await page.locator('[data-testid="benefit-editor-set-price"]').count();
    const pickerControls = await page.locator('[data-testid="benefit-editor-set-price"] [data-testid="sp-manage-offers"], [data-testid="benefit-editor-set-price"] .ag-row, [data-testid="benefit-editor-set-price"] [data-testid^="item-scope-picker"]').count();
    const currentText = await page.locator('[data-testid="sp-price-row-offer"]').first().innerText();
    await shot(page, "g03-one-row-fa-1440");
    ok("G03-G04-one-target-editor-no-pickers", entryVisible === 1 && oneRows === 1 && pickerControls === 0 && one === 1 && oneCounts.join("/") === "1/1/1",
      `pickCount=${one}; counts=${oneCounts.join("/")}; rows=${oneRows}; pickerControls=${pickerControls}; row="${norm(currentText).slice(0, 90)}"`);

    // individual + group pricing, no catalog reload on keystrokes
    phase = "price-edit";
    await page.waitForTimeout(400);
    const matchedBefore = netOf("/matched").length + netOf("/resolve").length;
    const rowInput = page.locator('[data-testid="sp-row-price-0"]');
    await rowInput.fill("2");
    await page.waitForTimeout(500);
    const matchedAfterType = netOf("/matched").length + netOf("/resolve").length;
    await page.fill('[data-testid="sp-group-price"]', "1");
    await page.click('[data-testid="sp-group-apply"]');
    await page.waitForTimeout(400);
    // The price inputs localize digits to the active registry culture (MoneyInput), so a value of 1
    // renders as "۱" in FA. Compare canonicalized values instead of assuming ASCII (post-UAT-02
    // localization change; the underlying model value is unchanged). Reload-freedom stays strict.
    const groupValue = norm(await rowInput.inputValue());
    await page.fill('[data-testid="sp-group-price"]', "999999999999");
    await page.click('[data-testid="sp-group-apply"]');
    await page.waitForTimeout(500);
    const afterSkip = norm(await rowInput.inputValue());
    const feedback = await page.locator('[data-testid="sp-group-feedback"]').count();
    if (feedback) await page.locator('[data-testid="sp-group-feedback"]').getByRole("button").last().click();
    await rowInput.fill("2");
    await page.waitForTimeout(200);
    const matchedAfterAll = netOf("/matched").length + netOf("/resolve").length;
    ok("G04-group-individual-no-reload", matchedAfterType === matchedBefore && matchedAfterAll === matchedBefore && groupValue === "1" && afterSkip === "1" && feedback >= 1,
      `reloads while typing=${matchedAfterAll - matchedBefore}; group=${groupValue}; afterInvalidGroup=${afterSkip}; skipFeedback=${feedback}; during="${net.requests.filter(r => r.phase === "price-edit").map(r => r.url).join(",")}"`);
    phase = "price-save";
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1200);
    const blockedOne = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (blockedOne) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    const savedRows1 = await page.locator('[data-testid^="benefit-row-"]').count();
    ok("G04-valid-save-one-row", blockedOne === 0 && savedRows1 === 1, `blocked=${blockedOne}; benefitRows=${savedRows1}`);
    await shot(page, "g04-one-saved-fa-1440");

    // ——— G03/G04 60 actual rows ———
    phase = "price-sixty";
    await nav(page, "items");
    const sixty = await selectExactOffers(page, 60);
    const sixtyCounts = await waitScope(page, [null, 60, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    const sixtyEntry = await page.locator('[data-testid="benefit-catalog-set-price"]').count();
    if (sixtyEntry) await page.click('[data-testid="benefit-catalog-set-price"]');
    await page.waitForTimeout(600);
    await page.waitForSelector('[data-testid="scoped-setprice-table"]', { timeout: 60000 });
    // The scoped price editor paginates at PAGE_SIZE=20 (accepted UAT-03 change b65c58a24, after this
    // evidence was first recorded). Assert the accepted paginated behaviour more strongly than the
    // obsolete one-page count: page 1 renders 20 rows, the table reports 3 pages, and walking pager
    // next accumulates all 60 distinct offer rows. Row keying stays sp-price-row-<kind>.
    const page1Rows = await priceRowCount(page);
    const pageMeta = await page.locator('[data-testid="scoped-setprice-table"]').evaluate(el => ({ page: el.getAttribute("data-page"), pages: el.getAttribute("data-pages") }));
    await page.fill('[data-testid="sp-group-price"]', "1");
    await page.click('[data-testid="sp-group-apply"]');
    await page.waitForTimeout(600);
    await page.locator('[data-testid="sp-row-price-7"]').fill("2");
    await page.waitForTimeout(300);
    // Walk every page and accumulate distinct row keys to prove all 60 rows exist across pagination.
    const seenKeys = new Set();
    let pagesWalked = Number(pageMeta.page ?? 1);
    for (let guard = 0; guard < 10; guard++) {
      const keys = await page.locator('[data-testid="sp-price-row-offer"]').evaluateAll(rows => rows.map(r => r.getAttribute("data-row-key")));
      for (const k of keys) if (k) seenKeys.add(k);
      const next = page.locator('[data-testid="sp-pager-next"]');
      if (!(await next.count()) || await next.isDisabled()) break;
      await next.click(); await page.waitForTimeout(400);
      pagesWalked += 1;
    }
    const sixtyRows = seenKeys.size;
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1500);
    const blockedSixty = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (blockedSixty) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
    await page.waitForTimeout(400);
    await shot(page, "g04-sixty-rows-fa-1440");
    ok("G03-G04-sixty-actual-rows", sixty === 60 && sixtyCounts[1] === 60 && sixtyEntry === 1 && page1Rows === 20 &&
      pageMeta.pages === "3" && pagesWalked === 3 && sixtyRows === 60 && blockedSixty === 0,
      `picker=${sixty}; scopeOffers=${sixtyCounts[1]}; entry=${sixtyEntry}; page1Rows=${page1Rows}; pages=${pageMeta.pages}; walked=${pagesWalked}; distinctRows=${sixtyRows}; blocked=${blockedSixty}`);

    // ——— G03 stale scope: 61 targets hide + block + preserve ———
    phase = "price-sixty-one";
    await nav(page, "items");
    await openOfferPicker(page);
    // page 1 fully selected; navigate to page 4 and select one more
    await nextPage(page); await nextPage(page); await nextPage(page);
    await toggleRows(page, [0]);
    const staged61 = await pickerCount(page);
    await page.click('[data-testid="item-scope-picker-offer-confirm"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { state: "detached", timeout: 60000 });
    await page.waitForTimeout(1200);
    const sixtyOneCounts = await waitScope(page, [null, 61, null]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    const hiddenEntry = await page.locator('[data-testid="benefit-catalog-set-price"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
    await page.waitForTimeout(300);
    const rowsBeforeEdit = await page.locator('[data-testid^="benefit-row-"]').count();
    const editButton = page.locator('[data-testid^="benefit-edit-"]').first();
    await editButton.click();
    await page.waitForTimeout(800);
    const editorOpenAt61 = await page.locator('[data-testid="benefit-editor-set-price"]').count();
    const block61 = await page.locator('[data-testid="benefit-save-blocked"]').count();
    const blockText = block61 ? norm(await page.locator('[data-testid="benefit-save-blocked"]').innerText()) : "";
    if (block61) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.waitForTimeout(400);
    await shot(page, "debug-61-benefits-return-fa-1440");
    const debugRewardsText = norm(await page.locator('[data-testid="promotion-benefits-workspace"]').innerText()).slice(0, 180);
    const rowsAfterEdit = await page.locator('[data-testid^="benefit-row-"]').count();
    await page.click('[data-testid="promotion-preview-review"]'); await page.waitForTimeout(900);
    const reviewText = norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
    await shot(page, "g03-sixty-one-blocked-fa-1440");
    ok("G03-61-hidden-and-blocked-and-preserved", staged61 === 61 && sixtyOneCounts[1] === 61 && hiddenEntry === 0 && editorOpenAt61 === 0
      && block61 >= 1 && rowsBeforeEdit === 2 && rowsAfterEdit === 2 && /قیمت ویژه|۱ تا ۶۰|1 تا 60|۶۰/.test(reviewText),
      `staged=${staged61}; scope=${sixtyOneCounts[1]}; catalogEntry=${hiddenEntry}; editorOpen=${editorOpenAt61}; block=${blockText.slice(0, 80)}; rows=${rowsBeforeEdit}->${rowsAfterEdit}; workspace="${debugRewardsText}"; review="${reviewText.slice(0, 140)}"`);

    // ——— G03 boundary 0 via dynamic Canon, then ASUS quantity regression ———
    phase = "boundary-zero";
    await nav(page, "items");
    await setDynamicBrand(page, "Canon");
    await waitScope(page, [0, 0, 0]);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    const zeroEntry = await page.locator('[data-testid="benefit-catalog-set-price"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
    await page.click('[data-testid="promotion-preview-review"]'); await page.waitForTimeout(700);
    await page.waitForTimeout(700);
    const zeroReview = norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
    ok("G03-zero-targets-hidden", zeroEntry === 0 && /قیمت ویژه/.test(zeroReview), `entry=${zeroEntry}; review="${zeroReview.slice(0, 120)}"`);
    await nav(page, "items");
    await setDynamicBrand(page, "ASUS");
    const asus = await waitScope(page, [9, 144, 4]);
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-condition-builder"]');
    await page.click('button[aria-label="نوع شرط"]');
    await page.waitForSelector('[role="option"]');
    const quantityOption = (await page.locator('[role="option"]').allInnerTexts()).some(t => t.includes("تعداد خرید از کالاهای مشمول"));
    await page.keyboard.press("Escape");
    await nav(page, "items");
    await setDynamicBrand(page, "Adidas");
    const adidas = await waitScope(page, [41, 196, 4]);
    ok("G07-quantity-regression-and-dynamic-counts", quantityOption && asus.join("/") === "9/144/4" && adidas.join("/") === "41/196/4",
      `quantityOption=${quantityOption}; asus=${asus.join("/")}; adidas=${adidas.join("/")}`);

    // ——— G05 bundle selection in Items + special-price table ———
    phase = "bundles";
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForTimeout(300);
    // clear ordinary offers via picker clear + confirm
    await openOfferPicker(page);
    const clearAll = page.locator('[data-testid="item-scope-picker-offer"] button').filter({ hasText: /پاک|Clear/ }).first();
    if (await clearAll.count()) { await clearAll.click(); await page.waitForTimeout(1000); }
    await page.click('[data-testid="item-scope-picker-offer-confirm"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { state: "detached", timeout: 60000 }).catch(() => undefined);
    await page.waitForTimeout(800);
    await page.click('[data-testid="items-select-bundle"]');
    await page.waitForSelector('[data-testid="item-scope-picker-bundle"]', { timeout: 15000 });
    await page.waitForTimeout(700);
    const bundleRows = await page.locator('[data-testid="item-scope-picker-bundle-grid"] .ag-row').count();
    await page.locator('[data-testid="item-scope-picker-bundle-grid"] .ag-row').first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(300);
    await page.click('[data-testid="item-scope-picker-bundle-confirm"]');
    await page.waitForSelector('[data-testid="item-scope-picker-bundle"]', { state: "detached", timeout: 15000 });
    await page.waitForTimeout(800);
    const bundleButtonText = norm(await page.locator('[data-testid="items-select-bundle"]').innerText());
    const bundleScopeCounts = [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    const bundleEntry = await page.locator('[data-testid="benefit-catalog-set-price"]').count();
    if (bundleEntry) await page.click('[data-testid="benefit-catalog-set-price"]');
    await page.waitForSelector('[data-testid="scoped-setprice-table"]', { timeout: 30000 });
    await page.waitForTimeout(500);
    const bundlePriceRows = await page.locator('[data-testid="sp-price-row-bundle"]').count();
    const previewLabel = await page.locator('[data-testid="benefit-editor-set-price"]').innerText();
    await page.locator('[data-testid="sp-row-price-0"]').fill("1000");
    await page.waitForTimeout(300);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1000);
    const blockedBundle = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (blockedBundle) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
    await page.click('[data-testid="promotion-preview-review"]'); await page.waitForTimeout(700);
    await page.waitForTimeout(700);
    const bundleReview = norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
    await shot(page, "g05-bundle-preview-fa-1440");
    ok("G05-bundle-items-and-price-row-preview-only", bundleRows >= 1 && /1/.test(bundleButtonText) && bundleScopeCounts.join("/") === "0/0/0"
      && bundleEntry === 1 && bundlePriceRows === 1 && /پیش‌نمایش|پیش نمایش/.test(previewLabel) && /بسته|پیش‌نمایش|پیش نمایش/.test(bundleReview),
      `pickerRows=${bundleRows}; button="${bundleButtonText}"; counts=${bundleScopeCounts.join("/")}; entry=${bundleEntry}; bundleRowsInTable=${bundlePriceRows}; labelPreview=${/پیش‌نمایش|پیش نمایش/.test(previewLabel)}; review="${bundleReview.slice(0, 120)}"`);

    // gift-bundle behavior stayed separate
    await nav(page, "rewards");
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    await page.click('[data-testid="benefit-catalog-gift-bundle"]');
    await page.waitForSelector('[data-testid="benefit-editor-gift-bundle"]');
    const giftBundleSelect = await page.locator('[data-testid="benefit-gift-bundle-select"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]');
    ok("G05-gift-bundle-unaffected", giftBundleSelect === 1, `giftBundleSelect=${giftBundleSelect}`);

    // ——— G06 fixed amount authoring semantics in UI ———
    phase = "fixed";
    const rowsBeforeFixed = await page.locator('[data-testid^="benefit-row-"]').count();
    await page.click('[data-testid="benefit-add"]');
    await page.waitForSelector('[data-testid="benefit-catalog"]');
    await page.click('[data-testid="benefit-catalog-fixed"]');
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    await page.locator('[data-testid$="-amount-input"]').first().fill("50000");
    await page.waitForTimeout(200);
    const basisRadios = page.locator('[data-testid="fixed-basis-radios"]');
    await basisRadios.locator('input[value="total"]').check();
    await page.waitForTimeout(200);
    const repeatRadios = page.locator('[data-testid="fixed-repeat-radios"]');
    await repeatRadios.locator('input[value="repeat"]').check();
    await page.waitForTimeout(300);
    const fixedEditorText = norm(await page.locator('[data-testid="benefit-editor-fixed"]').innerText());
    const stepLabel = /به ازای هر چند عدد کالای مشمول/.test(fixedEditorText) ? "به ازای هر چند عدد کالای مشمول" : "";
    await page.fill('[data-testid="fixed-repeat-step"]', "3");
    await page.waitForTimeout(200);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(900);
    const fixedBlocked = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (fixedBlocked) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.waitForTimeout(300);
    const fixedRows = await page.locator('[data-testid^="benefit-row-"]').count();
    // edit and switch to per-unit -> repeat controls gone; switch back -> cleared once
    const fixedRow = page.locator('[data-testid^="benefit-row-"]').last();
    const fixedId = (await fixedRow.getAttribute("data-testid")).replace("benefit-row-", "");
    await page.click(`[data-testid="benefit-edit-${fixedId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    await basisRadios.locator('input[value="per-unit"]').check();
    await page.waitForTimeout(400);
    const repeatAtPerUnit = await page.locator('[data-testid="fixed-repeat-radios"]').count();
    await basisRadios.locator('input[value="total"]').check();
    await page.waitForTimeout(400);
    const onceChecked = await page.locator('[data-testid="fixed-repeat-radios"] input[value="once"]').isChecked();
    const stepCleared = (await page.locator('[data-testid="fixed-repeat-step"]').count()) === 0;
    await shot(page, "g06-fixed-repeat-fa-1440");
    await page.click('[data-testid="benefit-editor-cancel"]');
    ok("G06-fixed-ui-once-repeat-per-unit", stepLabel.includes("به ازای هر چند عدد کالای مشمول") && fixedBlocked === 0 && fixedRows === rowsBeforeFixed + 1
      && repeatAtPerUnit === 0 && onceChecked && stepCleared,
      `stepLabel="${stepLabel}"; blocked=${fixedBlocked}; rows=${rowsBeforeFixed}->${fixedRows}; repeatAtPerUnit=${repeatAtPerUnit}; backToTotalOnce=${onceChecked}; stepCleared=${stepCleared}`);

    // ——— G07 payload + noise summary ———
    phase = "summary";
    const candidateToggles = measuredToggleQueries;
    const resolveCount = net.requests.filter(r => r.phase === "price-sixty" || r.phase === "price-sixty-one").filter(r => r.url.includes("/resolve")).length;
    const priceTypingReqs = net.requests.filter(r => r.phase === "price-edit" && /\/matched$|\/resolve$/.test(r.url.split("?")[0])).length;
    ok("G07-bounded-payloads-and-no-reload", candidateToggles === 0 && net.maxArray <= 200 && priceTypingReqs === 0 && net.maxRequestBytes < 20000,
      `toggleCandidateQueries=${candidateToggles}; maxArray=${net.maxArray}; maxRequestBytes=${net.maxRequestBytes}; priceTypingRequests=${priceTypingReqs}; resolveDuringPricing=${resolveCount}`);

    // ——— G07 locales + responsive ———
    await ctx.close();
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
        await shot(p, `g07-items-${loc.locale}-${vp.tag}`);
        ok(`G07-${loc.locale}-${vp.tag}`, JSON.stringify(tabs) === JSON.stringify(loc.tabs) && dir === loc.dir && modeCount === 3 && overflow.sw <= overflow.iw + 2,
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
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log("SUMMARY passed=" + checks.filter(c => c.pass).length + " failed=" + checks.filter(c => !c.pass).length + " consoleErrors=" + consoleErrors.length);
  console.log("FAILED", JSON.stringify(evidence.failed));
  if (consoleErrors.length) console.log("CONSOLE", JSON.stringify(consoleErrors.slice(0, 5)));
  await browser.close();
})();

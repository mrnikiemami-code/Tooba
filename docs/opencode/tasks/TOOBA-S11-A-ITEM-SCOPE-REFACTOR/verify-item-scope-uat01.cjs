// TOOBA-S11-A-ITEM-SCOPE-UAT-01 — actual browser + independent readback closure.
const fs = require("fs");
const path = require("path");
const { execFileSync } = require("child_process");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const taskDir = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const outDir = path.join(taskDir, "evidence", "uat-01");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const apiBase = "http://localhost:5088";
const checks = [];
const consoleErrors = [];
const network = { selectionRequests: [], viewerRequests: [], maxArray: 0, maxRequestBytes: 0, maxResponseBytes: 0 };
let viewerActive = false;
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(typeof detail === "string" ? detail : JSON.stringify(detail)).slice(0, 300));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, `${name}.png`), fullPage: true });
const norm = (text) => String(text ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/[٬,]/g, "").replace(/[\u00a0\u202f\u2009\u2007\u200c]/g, " ").replace(/\s+/g, " ").trim();
const toNumber = (text) => { const m = norm(text).replace(/\s/g, "").match(/\d+/); return m ? Number(m[0]) : null; };
const sql = (statement) => execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-t", "-A", "-F", "|", "-c", statement], { encoding: "utf8" }).trim();

const ELIGIBLE_CTE = `base AS (
  SELECT o.offer_id, o.seller_party_id, o.catalog_variant_id, o.seller_sku, v.product_id, p.brand_id
  FROM offer.offers o
  JOIN catalog.variants v ON v.variant_id = o.catalog_variant_id
  JOIN catalog.products p ON p.product_id = v.product_id
  WHERE o.status = 'Active' AND o.channel = 'Marketplace'
    AND EXISTS (SELECT 1 FROM pricing.prices pr WHERE pr.offer_id = o.offer_id AND pr.market = 'IR'
      AND pr.channel = o.channel AND pr.currency = 'IRR' AND pr.qualifier_kind = 'Base' AND pr.status = 'Active'
      AND pr.valid_from <= now() AND (pr.valid_to IS NULL OR pr.valid_to > now()))
)`;
function sqlScopeCounts({ brandSlugs = null, offerIds = null, sellerId = null } = {}) {
  let where = "true";
  if (brandSlugs && brandSlugs.length > 0) where += ` AND b.brand_id IN (SELECT brand_id FROM catalog.brands WHERE slug_seam IN (${brandSlugs.map(s => `'${s}'`).join(",")}))`;
  if (offerIds && offerIds.length > 0) where += ` AND b.offer_id IN (${offerIds.map(id => `'${id}'`).join(",")})`;
  if (sellerId) where += ` AND b.seller_party_id = '${sellerId}'`;
  const row = sql(`WITH ${ELIGIBLE_CTE} SELECT count(distinct b.product_id), count(distinct b.offer_id), count(distinct b.seller_party_id) FROM base b WHERE ${where}`);
  return row.split("|").map(Number);
}
function sqlSearchCount(term) {
  const t = term.toLowerCase().replace(/'/g, "''");
  const row = sql(`WITH ${ELIGIBLE_CTE},
    sv AS (SELECT v.variant_id FROM catalog.variants v LEFT JOIN catalog.localized_texts t ON t.owner_kind='Product' AND t.owner_id=v.product_id AND t.field_key='name'
       WHERE lower(coalesce(t.value,'')) LIKE '%${t}%' OR lower(coalesce(v.catalog_code_seam,'')) LIKE '%${t}%' LIMIT 2000),
    ss AS (SELECT party_id FROM party.parties WHERE lower(display_name) LIKE '%${t}%' LIMIT 500)
    SELECT count(distinct b.offer_id) FROM base b
    WHERE lower(coalesce(b.seller_sku,'')) LIKE '%${t}%' OR b.catalog_variant_id IN (SELECT variant_id FROM sv) OR b.seller_party_id IN (SELECT party_id FROM ss)`);
  return Number(row);
}
function sqlLatestSet(kind) {
  const row = sql(`SELECT selection_set_id, member_count, revision FROM promotion.promotion_item_scope_selection_sets WHERE kind='${kind}' AND owner_seller_id IS NULL ORDER BY updated_at DESC, created_at DESC LIMIT 1`);
  const [id, count, revision] = row.split("|");
  return { id, count: Number(count), revision: Number(revision) };
}
function sqlSetCounts(setId, kind = "offer") {
  const row = sql(`WITH members AS (SELECT member_id FROM promotion.promotion_item_scope_selection_members WHERE selection_set_id='${setId}'), ${ELIGIBLE_CTE}
    SELECT count(distinct member_id) FROM promotion.promotion_item_scope_selection_members WHERE selection_set_id='${setId}';
    `);
  void row;
  const joinColumn = kind === "product" ? "b.product_id" : kind === "variant" ? "b.catalog_variant_id" : "b.offer_id";
  const scoped = sql(`WITH members AS (SELECT member_id FROM promotion.promotion_item_scope_selection_members WHERE selection_set_id='${setId}'), ${ELIGIBLE_CTE} SELECT count(distinct b.product_id), count(distinct b.offer_id), count(distinct b.seller_party_id) FROM base b JOIN members m ON m.member_id = ${joinColumn}`);
  return scoped.split("|").map(Number);
}

async function adminHeaders() {
  const ctx = await fetch(apiBase + "/v1/admin/dev-context").then(r => r.json());
  return { "Content-Type": "application/json", Accept: "application/json", "X-Tooba-Dev-Actor-User-Id": ctx.actorUserId };
}
async function resolveApi(scopeBody, extra = {}) {
  const headers = await adminHeaders();
  const r = await fetch(apiBase + "/v1/admin/promotion-item-scopes/resolve", { method: "POST", headers, body: JSON.stringify({ currency: "IRR", locale: "fa-IR", scope: scopeBody, ...extra }) });
  return r.json();
}
async function brandIdByName(name) {
  const headers = await adminHeaders();
  const r = await fetch(apiBase + "/v1/admin/catalog/references/brand?page=1&pageSize=20&search=" + encodeURIComponent(name), { headers });
  const j = await r.json();
  const row = (j.items || []).find(item => String(item.label).toLowerCase().includes(name.toLowerCase()));
  if (!row) throw new Error("brand not found " + name);
  return row.id;
}

function watch(page, label) {
  page.on("pageerror", e => consoleErrors.push(`${label}:pageerror:${e.message}`));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push(`${label}:console:${m.text().slice(0, 240)}`); });
  page.on("request", request => {
    const url = request.url();
    if (!url.includes("/promotion-item-scopes")) return;
    const body = request.postData();
    let maxArray = 0;
    try {
      const parsed = body ? JSON.parse(body) : null;
      const walk = v => { if (Array.isArray(v)) { maxArray = Math.max(maxArray, v.length); v.forEach(walk); } else if (v && typeof v === "object") Object.values(v).forEach(walk); };
      walk(parsed);
    } catch { /* ignore */ }
    network.maxArray = Math.max(network.maxArray, maxArray);
    network.maxRequestBytes = Math.max(network.maxRequestBytes, body ? Buffer.byteLength(body) : 0);
    const entry = { url: url.replace(apiBase, "").replace(base, ""), method: request.method(), bytes: body ? Buffer.byteLength(body) : 0, maxArray, viewerActive };
    network.selectionRequests.push(entry);
    if (viewerActive) network.viewerRequests.push(entry);
  });
  page.on("response", async response => {
    const url = response.url();
    if (!url.includes("/promotion-item-scopes")) return;
    let bytes = 0;
    try { bytes = (await response.body()).length; } catch { /* ignore */ }
    network.maxResponseBytes = Math.max(network.maxResponseBytes, bytes);
    const entry = { url: url.replace(apiBase, "").replace(base, ""), status: response.status(), bytes, viewerActive };
    network.selectionRequests.push(entry);
    if (viewerActive) network.viewerRequests.push(entry);
  });
}

async function openNew(page, locale = "fa", owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? "?previewOwner=" + owner : ""}`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
  const cur = page.locator('[data-testid="promotion-preview-currency"]');
  if (await cur.count()) {
    await cur.click();
    await page.waitForSelector('[data-testid="promotion-preview-currency-popup"]');
    const irr = page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
    await ((await irr.count()) ? irr : page.locator('[data-testid="promotion-preview-currency-option"]').first()).click();
    await page.waitForTimeout(300);
  }
}
async function nav(page, id) { await page.click(`[data-testid="promotion-preview-nav-${id}"]`); await page.waitForTimeout(400); }
async function readCounts(page) {
  return Promise.all(["products", "offers", "sellers"].map(async k => toNumber(await page.locator(`[data-testid="items-count-${k}"]`).first().innerText())));
}
async function waitCounts(page, expected, timeout = 30000) {
  const started = Date.now();
  while (Date.now() - started < timeout) {
    const got = await readCounts(page);
    if (got[0] === expected[0] && got[1] === expected[1] && got[2] === expected[2]) return got;
    await page.waitForTimeout(250);
  }
  return readCounts(page);
}
async function ruleOptions(page) {
  return page.locator('[data-testid="rule-active-select"] option').evaluateAll(nodes => nodes.map(n => ({ value: n.value, text: n.textContent })));
}
async function ensureDynamicBrandLeaf(page) {
  await page.waitForSelector('[data-testid="items-dynamic"]');
  const hasOperator = await page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').count();
  if (hasOperator === 0) {
    await page.locator('[data-testid="promotion-offer-add-filter"]').selectOption("brand");
    await page.waitForTimeout(500);
  }
}
async function setDynamicOperator(page, op) {
  const selects = page.locator('[data-testid="items-dynamic"] select');
  const n = await selects.count();
  for (let i = 0; i < n; i += 1) {
    const values = await selects.nth(i).locator("option").evaluateAll(opts => opts.map(o => o.value));
    if (values.includes("any") && values.includes("eq")) {
      if ((await selects.nth(i).inputValue()) !== op) { await selects.nth(i).selectOption(op); await page.waitForTimeout(500); }
      return;
    }
  }
  throw new Error("operator select not found");
}
async function openDynamicBrandPicker(page) {
  const pickerButton = page.locator('[data-testid="items-dynamic"] [data-testid^="promotion-offer-filter-s-"] button').first();
  await pickerButton.click();
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { timeout: 15000 });
  await page.waitForTimeout(600);
}
async function clearDynamicBrandSelection(page) {
  const dialog = page.locator('[data-testid="promotion-reference-brand"]');
  await dialog.locator('[data-testid="promotion-reference-brand-tab-selected"]').click();
  await page.waitForTimeout(500);
  for (let i = 0; i < 12; i += 1) {
    const rows = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
    if ((await rows.count()) === 0) break;
    await rows.first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(350);
  }
  await dialog.locator('[data-testid="promotion-reference-brand-tab-all"]').click();
  await page.waitForTimeout(400);
}
async function pickBrandInDialog(page, brandName) {
  const dialog = page.locator('[data-testid="promotion-reference-brand"]');
  const search = dialog.locator("[data-app-grid-search]").first();
  await search.fill(brandName);
  await search.press("Enter");
  await page.waitForTimeout(900);
  const rows = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
  const count = await rows.count();
  for (let i = 0; i < count; i += 1) {
    const text = norm(await rows.nth(i).innerText());
    if (text.toLowerCase().includes(brandName.toLowerCase())) {
      await rows.nth(i).locator(".ag-selection-checkbox").click();
      await page.waitForTimeout(250);
      return true;
    }
  }
  return false;
}
async function setDynamicBrands(page, brandNames) {
  await ensureDynamicBrandLeaf(page);
  await setDynamicOperator(page, brandNames.length > 1 ? "any" : "eq");
  await openDynamicBrandPicker(page);
  await clearDynamicBrandSelection(page);
  for (const name of brandNames) {
    const picked = await pickBrandInDialog(page, name);
    if (!picked) throw new Error("brand row not found " + name);
  }
  await page.click('[data-testid="promotion-reference-brand-confirm"]');
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { state: "detached", timeout: 20000 });
  await page.waitForTimeout(300);
}
async function switchRule(page, ruleId) {
  await nav(page, "conditions");
  await page.waitForSelector('[data-testid="rule-active-select"]');
  await page.selectOption('[data-testid="rule-active-select"]', ruleId);
  await page.waitForTimeout(400);
}
async function openViewer(page) {
  await page.click('[data-testid="items-view"]');
  await page.waitForSelector('[data-testid="item-scope-matched-view"]', { timeout: 15000 });
  await page.waitForFunction(() => document.querySelectorAll('[data-testid="item-scope-matched-view-grid"] .ag-row').length > 0 || document.querySelector('[data-testid="item-scope-matched-view"]').innerText.includes("یافت نشد"), null, { timeout: 15000 }).catch(() => undefined);
  await page.waitForTimeout(600);
}
async function closeViewer(page) {
  await page.click('[data-testid="item-scope-matched-view-close"]');
  await page.waitForSelector('[data-testid="item-scope-matched-view"]', { state: "detached", timeout: 10000 });
}
async function viewerSummary(page) {
  const dialog = page.locator('[data-testid="item-scope-matched-view"]');
  const totalText = await dialog.locator('[data-testid="item-scope-matched-view-total-count"]').innerText();
  const rows = await dialog.locator('[data-testid="item-scope-matched-view-grid"] .ag-row').count();
  const checkboxes = await dialog.locator('.ag-selection-checkbox, input[type="checkbox"]').count();
  const selectedTab = await dialog.locator('[data-testid="item-scope-matched-view-tab-selected"]').count();
  const confirm = await dialog.locator('[data-testid="item-scope-matched-view-confirm"]').count();
  const close = await dialog.locator('[data-testid="item-scope-matched-view-close"]').count();
  return { total: toNumber(totalText), rows, checkboxes, selectedTab, confirm, close, text: norm(await dialog.innerText()).slice(0, 200) };
}

(async () => {
  const browser = await chromium.launch();
  const evidence = { buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim(), checks, consoleErrors, network };
  try {
    const brandNames = { adidas: ["Adidas", "demo-brand-adidas"], apple: ["Apple", "demo-brand-apple"], asus: ["ASUS", "demo-brand-asus"], bosch: ["Bosch", "demo-brand-bosch"], canon: ["Canon", "demo-brand-canon"], samsung: ["Samsung", "demo-brand-samsung"] };
    const brands = {};
    for (const [key, [name]] of Object.entries(brandNames)) brands[key] = await brandIdByName(name);
    const allSql = sqlScopeCounts({});
    const asusSql = sqlScopeCounts({ brandSlugs: ["demo-brand-asus"] });
    const canonSql = sqlScopeCounts({ brandSlugs: ["demo-brand-canon"] });
    const appleBoschSql = sqlScopeCounts({ brandSlugs: ["demo-brand-apple", "demo-brand-bosch"] });
    const adidasAppleSql = sqlScopeCounts({ brandSlugs: ["demo-brand-adidas", "demo-brand-apple"] });
    evidence.independentReadback = { allSql, asusSql, canonSql, appleBoschSql, adidasAppleSql };

    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    page.on("dialog", d => void d.accept());
    watch(page, "fa1440");
    await openNew(page);

    // ——— U01: Items simplification ———
    await nav(page, "items");
    await page.waitForSelector('[data-testid="promotion-items-tab"]');
    const modes = (await page.locator('[data-testid^="items-mode-"]').evaluateAll(nodes => nodes.map(n => ({ id: n.getAttribute("data-testid"), text: n.textContent || "" })))).map(n => ({ id: n.id, text: norm(n.text) }));
    const itemsInitialText = norm(await page.locator('[data-testid="promotion-items-tab"]').innerText());
    ok("U01-three-modes-only", modes.length === 3 && modes.map(m => m.id).join(",") === "items-mode-all,items-mode-direct,items-mode-dynamic"
      && !itemsInitialText.includes("تعیین نشده") && !/campaign-new-\d+-r\d+/.test(itemsInitialText)
      && await page.locator('[data-testid="items-summary"]').count() === 0
      && await page.locator('[data-testid="items-active-rule-id"]').count() === 0,
      `modes=${modes.map(m => m.text).join(" | ")}; summaryBefore=${await page.locator('[data-testid="items-summary"]').count()}`);
    await page.click('[data-testid="items-mode-all"]');
    const allCounts = await waitCounts(page, allSql);
    const allStateText = norm(await page.locator('[data-testid="items-state"]').innerText());
    const itemsTextAfterAll = norm(await page.locator('[data-testid="promotion-items-tab"]').innerText());
    await shot(page, "items-all-fa-1440");
    ok("U01-all-real-counts", allCounts.join("/") === allSql.join("/") && allStateText === "" && /مشاهده کالاهای مشمول/.test(itemsTextAfterAll)
      && await page.locator('[data-testid="items-resolved"]').count() === 0 && await page.locator('[data-testid="items-source"]').count() === 0,
      `browser=${allCounts.join("/")} sql=${allSql.join("/")} state="${allStateText}"`);

    // ——— U04: read-only matched viewer all ———
    viewerActive = true;
    await openViewer(page);
    const viewerAll = await viewerSummary(page);
    const rowsBefore = await page.locator('[data-testid="item-scope-matched-view-grid"] .ag-row').first().innerText();
    await page.locator('[data-testid="item-scope-matched-view"]').getByRole("button", { name: /بعدی/ }).click().catch(async () => {
      await page.locator('[data-testid="item-scope-matched-view"] button').filter({ hasText: /بعدی/ }).first().click();
    });
    await page.waitForTimeout(900);
    const rowsAfter = await page.locator('[data-testid="item-scope-matched-view-grid"] .ag-row').first().innerText();
    await shot(page, "viewer-all-page2-fa-1440");
    const search = page.locator('[data-testid="item-scope-matched-view"] [data-app-grid-search]').first();
    await search.fill("VAR-");
    await search.press("Enter");
    await page.waitForTimeout(1200);
    const viewerSearch = await viewerSummary(page);
    const viewerSearchSql = sqlSearchCount("VAR-");
    await shot(page, "viewer-all-search-fa-1440");
    await closeViewer(page);
    viewerActive = false;
    const viewerMutation = network.viewerRequests.filter(r => r.url && /\/(selections|edit-sessions|delta|select-all|clear|confirm|cancel)/.test(r.url));
    ok("U04-readonly-viewer-all", viewerAll.total === allSql[1] && viewerAll.rows === 20 && viewerAll.checkboxes === 0 && viewerAll.selectedTab === 0
      && viewerAll.confirm === 0 && viewerAll.close === 1 && rowsBefore !== rowsAfter && viewerSearch.total === viewerSearchSql && viewerSearch.total < allSql[1] && viewerMutation.length === 0,
      `total=${viewerAll.total}/${allSql[1]}; rows=${viewerAll.rows}; checkboxes=${viewerAll.checkboxes}; search=${viewerSearch.total}/${viewerSearchSql}; mutations=${viewerMutation.length}; p1!=p2=${rowsBefore !== rowsAfter}`);

    // ——— U03/U02: dynamic two real brands + replace/add/remove + cancel + race ———
    await page.click('[data-testid="items-mode-dynamic"]');
    await page.waitForSelector('[data-testid="items-dynamic"]');
    await setDynamicBrands(page, ["Adidas", "Apple"]);
    const adidasApple = await waitCounts(page, adidasAppleSql);
    const dynText = norm(await page.locator('[data-testid="promotion-items-tab"]').innerText());
    const alertTexts = (await page.locator('[role="alert"]').allInnerTexts()).map(norm).filter(Boolean);
    await shot(page, "items-dynamic-two-brands-fa-1440");
    ok("U02-two-real-brands", adidasApple.join("/") === adidasAppleSql.join("/") && !/نامعتبر/.test(dynText) && !/⌄/.test(dynText)
      && alertTexts.every(t => !/نامعتبر|خطا|ناموفق/.test(t)),
      `browser=${adidasApple.join("/")} sql=${adidasAppleSql.join("/")}; invalidWord=${/نامعتبر/.test(dynText)}; chevron=${/⌄/.test(dynText)}; alerts=${JSON.stringify(alertTexts)}; text=${dynText.slice(0,160)}`);
    // replace/add/remove: replace selection with Apple+Bosch
    await setDynamicBrands(page, ["Apple", "Bosch"]);
    const appleBosch = await waitCounts(page, appleBoschSql);
    // cancel semantics: open picker, change local selection, cancel -> counts unchanged
    await openDynamicBrandPicker(page);
    const beforeCancelText = await page.locator('[data-testid="promotion-reference-brand"]').innerText().catch(() => "");
    await page.locator('[data-testid="promotion-reference-brand-tab-selected"]').click();
    await page.waitForTimeout(400);
    const cancelRows = page.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
    if (await cancelRows.count()) await cancelRows.first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(300);
    await page.click('[data-testid="promotion-reference-brand-cancel"]');
    await page.waitForSelector('[data-testid="promotion-reference-brand"]', { state: "detached", timeout: 10000 });
    await page.waitForTimeout(700);
    const afterCancel = await readCounts(page);
    ok("U03-U02-replace-add-remove-and-cancel", appleBosch.join("/") === appleBoschSql.join("/") && appleBosch.join("/") !== adidasApple.join("/")
      && afterCancel.join("/") === appleBosch.join("/") && beforeCancelText.length > 0,
      `adidas+apple=${adidasApple.join("/")} -> apple+bosch=${appleBosch.join("/")} sql=${appleBoschSql.join("/")} afterCancel=${afterCancel.join("/")}`);

    // ——— U04 viewer dynamic ———
    viewerActive = true;
    await openViewer(page);
    const viewerDynamic = await viewerSummary(page);
    await shot(page, "viewer-dynamic-fa-1440");
    await closeViewer(page);
    viewerActive = false;
    ok("U04-readonly-viewer-dynamic", viewerDynamic.total === appleBoschSql[1] && viewerDynamic.rows <= 20 && viewerDynamic.checkboxes === 0 && viewerDynamic.confirm === 0 && viewerDynamic.close === 1
      && network.viewerRequests.filter(r => r.url && /\/(selections|edit-sessions|delta)/.test(r.url)).length === 0,
      `total=${viewerDynamic.total}/${appleBoschSql[1]} rows=${viewerDynamic.rows}`);

    // ——— Rules: add rule B for zero-count and U09 ———
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-rule-bar"]');
    await page.fill('[data-testid="rule-name-input"]', "RULE-A");
    await page.click('[data-testid="rule-add"]');
    await page.waitForTimeout(500);
    const opts = await ruleOptions(page);
    const ruleA = opts[0].value;
    const ruleB = opts[opts.length - 1].value;
    await page.fill('[data-testid="rule-name-input"]', "RULE-B");
    await page.waitForTimeout(250);
    await nav(page, "items");
    await page.waitForTimeout(400);
    const betaInitial = norm(await page.locator('[data-testid="promotion-items-tab"]').innerText());
    ok("U01-new-rule-unconfigured-not-all", await page.locator('[data-testid="items-summary"]').count() === 0 && betaInitial.includes("RULE-B"), `text="${betaInitial.slice(0, 80)}"`);
    // zero-count scope: dynamic brand eq Canon
    await page.click('[data-testid="items-mode-dynamic"]');
    await ensureDynamicBrandLeaf(page);
    await setDynamicBrands(page, ["Canon"]);
    const zeroCounts = await waitCounts(page, canonSql);
    const zeroState = norm(await page.locator('[data-testid="items-state"]').innerText());
    await shot(page, "items-zero-fa-1440");
    ok("U03-zero-vs-unavailable", canonSql.join("/") === "0/0/0" && zeroCounts.join("/") === "0/0/0" && zeroState === "",
      `browser=${zeroCounts.join("/")} sql=${canonSql.join("/")} state="${zeroState}"`);
    // rule switch back to A preserves independent counts
    await switchRule(page, ruleA);
    await nav(page, "items");
    const restoredA = await waitCounts(page, appleBoschSql);
    ok("U03-rule-switch-isolation", restoredA.join("/") === appleBoschSql.join("/"), `restored=${restoredA.join("/")}`);

    // ——— U09: ASUS 9 products -> quantity condition rows; Samsung 22 hides/blocks; back to ASUS preserves ———
    await switchRule(page, ruleB);
    await nav(page, "items");
    await page.waitForSelector('[data-testid="items-dynamic"]');
    await setDynamicBrands(page, ["ASUS"]);
    const asusCounts = await waitCounts(page, asusSql);
    await shot(page, "items-asus-9-fa-1440");
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-condition-builder"]');
    await page.click('button[aria-label="نوع شرط"]');
    await page.waitForSelector('[role="option"]');
    const condOptions = await page.locator('[role="option"]').allInnerTexts();
    const hasQuantityOption = condOptions.some(t => t.includes("تعداد خرید از کالاهای مشمول"));
    await page.locator('[role="option"]').filter({ hasText: /تعداد خرید از کالاهای مشمول/ }).first().click();
    await page.waitForSelector('[data-testid="owner-quantity-products"]', { timeout: 10000 });
    const quantityRows = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    const quantityText = norm(await page.locator('[data-testid="owner-quantity-products"]').innerText());
    const firstInput = page.locator('[data-testid^="owner-quantity-input-"]').first();
    await firstInput.fill("2");
    await page.waitForTimeout(400);
    await shot(page, "conditions-quantity-asus-fa-1440");
    ok("U09-quantity-available-9-products", hasQuantityOption && asusCounts.join("/") === asusSql.join("/") && quantityRows === 9
      && quantityText.split(" ").length > 5 && await page.locator('[data-testid="owner-quantity-repair"]').count() === 0
      && await page.locator('[data-testid="owner-quantity-scope"] [role="combobox"]').count() === 0,
      `options include quantity=${hasQuantityOption}; counts=${asusCounts.join("/")} rows=${quantityRows} text="${quantityText.slice(0, 90)}"`);
    // change Items to Samsung (22 products)
    await nav(page, "items");
    await setDynamicBrands(page, ["Samsung"]);
    const samsungSql = sqlScopeCounts({ brandSlugs: ["demo-brand-samsung"] });
    const samsungCounts = await waitCounts(page, samsungSql);
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-condition-builder"]');
    const blockedVisible = await page.locator('[data-testid="owner-quantity-blocked"]').count();
    const rowsHidden = await page.locator('[data-testid="owner-quantity-products"]').count();
    await page.click('button[aria-label="نوع شرط"]');
    await page.waitForSelector('[role="option"]');
    const blockedOptions = await page.locator('[role="option"]').allInnerTexts();
    await page.keyboard.press("Escape");
    await page.click('[data-testid="promotion-preview-review"]');
    await page.waitForTimeout(700);
    const reviewNotice = norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
    await shot(page, "conditions-quantity-blocked-22-fa-1440");
    ok("U09-22-products-hides-and-blocks", samsungCounts.join("/") === samsungSql.join("/") && samsungCounts[0] > 20 && blockedVisible === 1 && rowsHidden === 0
      && !blockedOptions.some(t => t.includes("تعداد خرید از کالاهای مشمول")) && /قابل استفاده نیست|نامعتبر|نیازمند/.test(reviewNotice),
      `counts=${samsungCounts.join("/")}; blocked=${blockedVisible}; rowsHidden=${rowsHidden}; optionHidden=${!blockedOptions.some(t => t.includes("تعداد خرید از کالاهای مشمول"))}; review="${reviewNotice.slice(0, 120)}"`);
    // back to ASUS: rows reappear with preserved value 2
    await nav(page, "items");
    await setDynamicBrands(page, ["ASUS"]);
    await waitCounts(page, asusSql);
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="owner-quantity-products"]', { timeout: 10000 });
    const preservedValue = await page.locator('[data-testid^="owner-quantity-input-"]').first().inputValue();
    const restoredRows = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    ok("U09-sync-preserves-values-after-return", restoredRows === 9 && preservedValue === "2", `rows=${restoredRows}; value="${preservedValue}"`);

    // ——— U06: SetPrice simplification + price eligibility + participation real candidates + customer targeting invalidation ———
    await switchRule(page, ruleA);
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await page.click('[data-testid="benefit-add"]');
    await page.click('[data-testid="benefit-catalog-set-price"]');
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    const setPriceManageCount = await page.locator('[data-testid="sp-manage-offers"]').count();
    await page.fill('[data-testid="sp-common-price-input"]', "1000000");
    await page.waitForTimeout(1200);
    const eligibilityPositive = norm(await page.locator('[data-testid="sp-price-eligibility"]').innerText());
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1000);
    const blockedFirst = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (blockedFirst) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.waitForTimeout(300);
    ok("U06-setprice-value-only-and-eligible", setPriceManageCount === 0 && /پیشنهاد/.test(eligibilityPositive) && blockedFirst === 0,
      `manageOffers=${setPriceManageCount}; eligibility="${eligibilityPositive}"; blocked=${blockedFirst}`);
    const spRow = page.locator('[data-testid^="benefit-row-"]').filter({ hasText: /قیمت ویژه/ }).first();
    const spRowId = (await spRow.getAttribute("data-testid")).replace("benefit-row-", "");
    await page.click(`[data-testid="benefit-edit-${spRowId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    await page.fill('[data-testid="sp-common-price-input"]', "999999999");
    await page.waitForTimeout(1200);
    const eligibilityZero = norm(await page.locator('[data-testid="sp-price-eligibility"]').innerText());
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(700);
    const blockedBox = page.locator('[data-testid="benefit-save-blocked"]');
    const blockedZero = await blockedBox.count();
    const blockedText = blockedZero ? norm(await blockedBox.innerText()) : "";
    await shot(page, "setprice-blocked-no-eligible-fa-1440");
    if (blockedZero) await blockedBox.getByRole("button").last().click();
    await page.waitForTimeout(300);
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    // add percentage + fixed regression benefits
    await page.click('[data-testid="benefit-add"]');
    await page.click('[data-testid="benefit-catalog-percentage"]');
    await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
    await page.fill('[data-testid="benefit-percent-input"]', "10");
    await page.waitForTimeout(200);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(600);
    const afterPercentBlocked = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (afterPercentBlocked) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    await page.click('[data-testid="benefit-add"]');
    await page.click('[data-testid="benefit-catalog-fixed"]');
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    await page.locator('[data-testid$="-amount-input"]').first().fill("50000");
    await page.waitForTimeout(200);
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(700);
    const afterFixedBlocked = await page.locator('[data-testid="benefit-save-blocked"]').count();
    if (afterFixedBlocked) await page.locator('[data-testid="benefit-save-blocked"]').getByRole("button").last().click();
    const benefitRows = await page.locator('[data-testid^="benefit-row-"]').count();
    ok("U06-percentage-fixed-regression", afterPercentBlocked === 0 && afterFixedBlocked === 0 && benefitRows === 3 && /یافت نشد|واجد/.test(eligibilityZero) && blockedZero === 1 && /واجد|قیمت/.test(blockedText),
      `rows=${benefitRows}; eligibilityZero="${eligibilityZero}"; blockedText="${blockedText.slice(0, 80)}"`);
    await nav(page, "items");
    const itemsScopeAfterPrice = await waitCounts(page, appleBoschSql);
    ok("U06-price-edit-does-not-mutate-common-scope", itemsScopeAfterPrice.join("/") === appleBoschSql.join("/"), `counts=${itemsScopeAfterPrice.join("/")}`);

    // participation: real seller candidates, responses, customer targeting invalidation
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-participation"]');
    await page.waitForTimeout(1200);
    const candidateIds = await page.locator('[data-testid^="participation-candidate-"]').evaluateAll(nodes => nodes.map(n => n.getAttribute("data-testid").replace("participation-candidate-", "")));
    const resolvedAd = await resolveApi({ mode: "dynamic", dynamic: { kind: "group", operator: "all", children: [{ kind: "leaf", field: "brand", leafOperator: "any", refIds: [brands.adidas] }] } });
    const participationText = norm(await page.locator('[data-testid="promotion-preview-participation"]').innerText());
    const deadline = page.locator('[data-testid="participation-deadline"]');
    if (await deadline.count()) { await deadline.fill("2026-12-19T10:00"); await deadline.dispatchEvent("change"); await page.waitForTimeout(400); }
    if (candidateIds.length >= 2) {
      await page.locator(`[data-testid="participation-response-${candidateIds[0]}"]`).selectOption("accepted");
      await page.waitForTimeout(200);
      await page.locator(`[data-testid="participation-response-${candidateIds[1]}"]`).selectOption("declined");
      await page.waitForTimeout(300);
    }
    const acceptedBefore = norm(await page.locator('[data-testid="participation-accepted"]').innerText());
    await shot(page, "participation-real-candidates-fa-1440");
    ok("U06-participation-real-sellers", candidateIds.length >= 1 && candidateIds.every(id => /^[0-9a-f-]{36}$/i.test(id)) && !participationText.includes("sample-seller")
      && acceptedBefore.includes("1") && resolvedAd.sellerCount >= 1 && candidateIds.length <= appleBoschSql[2],
      `candidates=${candidateIds.length}; accepted="${acceptedBefore.slice(0, 60)}"; resolverSellers=${appleBoschSql[2]} (api adidas=${resolvedAd.sellerCount}); text="${participationText.slice(0, 90)}"`);
    // change customer targeting -> invalidation
    await nav(page, "customers");
    await page.waitForSelector('[data-testid="promotion-preview-target-customers"]');
    await page.click('[data-testid="promotion-target-mode-dynamic"]');
    await page.waitForTimeout(500);
    const targetAdd = page.locator('[data-testid="promotion-target-include-builder-add-condition"]');
    const targetAddCount = await targetAdd.count();
    if (targetAddCount) {
      const optsTarget = await targetAdd.locator("option").evaluateAll(o => o.map(x => x.value).filter(Boolean));
      if (optsTarget.length) { await targetAdd.selectOption(optsTarget[0]); await page.waitForTimeout(600); }
    }
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-participation"]');
    await page.waitForTimeout(600);
    const changedCount = await page.locator('[data-testid^="participation-changed-"]').count();
    const acceptedAfterTarget = norm(await page.locator('[data-testid="participation-accepted"]').innerText());
    await shot(page, "participation-terms-changed-targeting-fa-1440");
    ok("U06-customer-targeting-invalidates", targetAddCount > 0 && changedCount >= 1 && acceptedAfterTarget.includes("0"),
      `targetAdd=${targetAddCount}; changed=${changedCount}; accepted="${acceptedAfterTarget.slice(0, 60)}"`);

    // ——— U04 dynamic viewer + direct selection + U05 >1000 real ———
    await nav(page, "items");
    await waitCounts(page, appleBoschSql);
    viewerActive = true;
    await openViewer(page);
    const viewerDynamic2 = await viewerSummary(page);
    await closeViewer(page);
    viewerActive = false;
    ok("U04-viewer-dynamic-after-participation", viewerDynamic2.total === appleBoschSql[1] && viewerDynamic2.checkboxes === 0,
      `total=${viewerDynamic2.total}/${appleBoschSql[1]}`);

    // new rule C for direct selection
    await nav(page, "conditions");
    await page.click('[data-testid="rule-add"]');
    await page.waitForTimeout(500);
    const opts2 = await ruleOptions(page);
    const ruleC = opts2[opts2.length - 1].value;
    await page.fill('[data-testid="rule-name-input"]', "RULE-C");
    await page.waitForTimeout(250);
    await nav(page, "items");
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForTimeout(400);
    // product picker: select one real product
    await page.click('[data-testid="items-select-product"]');
    await page.waitForSelector('[data-testid="item-scope-picker-product"]', { timeout: 15000 });
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="item-scope-picker-product-grid"] .ag-row').length > 0, null, { timeout: 20000 });
    const productRow = page.locator('[data-testid="item-scope-picker-product-grid"] .ag-row').first();
    await productRow.locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(400);
    await page.click('[data-testid="item-scope-picker-product-confirm"]');
    await page.waitForSelector('[data-testid="item-scope-picker-product"]', { state: "detached", timeout: 20000 });
    await page.waitForTimeout(1500);
    const productSet = sqlLatestSet("product");
    const productSetCounts = sqlSetCounts(productSet.id, "product");
    const directProductCounts = await waitCounts(page, productSetCounts);
    ok("U05-direct-product-real-counts", productSet.count === 1 && productSetCounts[1] >= 1 && directProductCounts.join("/") === productSetCounts.join("/")
      && norm(await page.locator('[data-testid="items-select-product"]').innerText()).includes("1"),
      `setMembers=${productSet.count}; browser=${directProductCounts.join("/")} sql=${productSetCounts.join("/")}`);
    await shot(page, "items-direct-product-fa-1440");
    // variant picker cancel leaves counts unchanged
    await page.click('[data-testid="items-select-variant"]');
    await page.waitForSelector('[data-testid="item-scope-picker-variant"]', { timeout: 15000 });
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="item-scope-picker-variant-grid"] .ag-row').length > 0, null, { timeout: 20000 });
    await page.locator('[data-testid="item-scope-picker-variant-grid"] .ag-row').first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(500);
    await page.click('[data-testid="item-scope-picker-variant-cancel"]');
    await page.waitForSelector('[data-testid="item-scope-picker-variant"]', { state: "detached", timeout: 10000 });
    await page.waitForTimeout(500);
    const afterVariantCancel = await readCounts(page);
    ok("U03-direct-cancel-preserves-count", afterVariantCancel.join("/") === directProductCounts.join("/"), `before=${directProductCounts.join("/")} after=${afterVariantCancel.join("/")}`);
    // offers picker: select-all real >1000
    await page.click('[data-testid="items-select-offer"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { timeout: 15000 });
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="item-scope-picker-offer-grid"] .ag-row').length > 0, null, { timeout: 30000 });
    await page.waitForTimeout(700);
    const offerPickerText = norm(await page.locator('[data-testid="item-scope-picker-offer"]').innerText());
    ok("U05-offer-picker-total-matches-all", offerPickerText.includes(norm(String(allSql[1]))) || offerPickerText.includes(String(allSql[1])), `pickerHasTotal=${offerPickerText.includes(String(allSql[1]))} total=${allSql[1]}`);
    await page.click('[data-testid="item-scope-picker-offer-server-select-all-matching"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]', { timeout: 20000 });
    await shot(page, "direct-offer-select-all-confirm-fa-1440");
    await page.locator('[data-testid="item-scope-picker-offer-server-all-matching-confirmation"]').getByRole("button").last().click();
    await page.waitForSelector('[data-testid="item-scope-picker-offer-server-all-matching-completed"]', { timeout: 60000 });
    await page.waitForFunction(() => { const b = document.querySelector('[data-testid="item-scope-picker-offer-confirm"]'); return b && !b.disabled; }, null, { timeout: 30000 });
    await page.click('[data-testid="item-scope-picker-offer-confirm"]');
    await page.waitForSelector('[data-testid="item-scope-picker-offer"]', { state: "detached", timeout: 60000 });
    const allDirectSql = sqlScopeCounts({});
    const unionDirectSql = sqlScopeCounts({});
    const directAllCounts = await waitCounts(page, unionDirectSql, 40000);
    const offerSet = sqlLatestSet("offer");
    const offerSetCounts = sqlSetCounts(offerSet.id, "offer");
    await shot(page, "items-direct-all-offers-fa-1440");
    ok("U05-large-direct-server-owned", offerSet.count === allSql[1] && allSql[1] > 1000 && directAllCounts.join("/") === offerSetCounts.join("/")
      && directAllCounts.join("/") === allDirectSql.join("/") && network.maxArray <= 200,
      `selected=${offerSet.count}; browser=${directAllCounts.join("/")} sql=${offerSetCounts.join("/")} allSql=${allDirectSql.join("/")} maxArray=${network.maxArray} maxReqBytes=${network.maxRequestBytes}`);
    // viewer direct total = summary
    viewerActive = true;
    await openViewer(page);
    const viewerDirect = await viewerSummary(page);
    await closeViewer(page);
    viewerActive = false;
    ok("U04-viewer-direct-readonly", viewerDirect.total === allSql[1] && viewerDirect.checkboxes === 0 && viewerDirect.confirm === 0,
      `total=${viewerDirect.total}/${allSql[1]}`);

    // ——— seller-specific resolver readback + invalid selection negative API test ———
    const headers = await adminHeaders();
    const sellerRow = sql(`SELECT seller_party_id FROM (${`WITH ${ELIGIBLE_CTE} SELECT seller_party_id, count(*) c FROM base GROUP BY 1 ORDER BY c DESC LIMIT 1`}) s`).split("|")[0];
    const sellerExpected = sqlScopeCounts({ sellerId: sellerRow });
    const sellerResolve = await fetch(`${apiBase}/v1/admin/promotion-item-scopes/seller/${sellerRow}/resolve`, { method: "POST", headers, body: JSON.stringify({ currency: "IRR", locale: "fa-IR", scope: { mode: "all" } }) }).then(r => r.json());
    ok("U05-seller-isolation-real", sellerResolve.status === "valid" && String(sellerResolve.productCount) === String(sellerExpected[0]) && String(sellerResolve.offerCount) === String(sellerExpected[1]) && String(sellerResolve.sellerCount) === String(sellerExpected[2]) && sellerExpected[0] < allSql[1],
      `seller=${sellerRow}; api=${sellerResolve.productCount}/${sellerResolve.offerCount}/${sellerResolve.sellerCount}; sql=${sellerExpected[0]}/${sellerExpected[1]}/${sellerExpected[2]}`);
    // negative API test: invalid selection rejected
    const begin = await fetch(`${apiBase}/v1/admin/promotion-item-scopes/selections/edit-sessions`, { method: "POST", headers, body: JSON.stringify({ requestId: crypto.randomUUID(), kind: "offer", currency: "IRR" }) }).then(r => r.json());
    const badDeltaRes = await fetch(`${apiBase}/v1/admin/promotion-item-scopes/selections/edit-sessions/${begin.sessionId}/delta`, { method: "POST", headers, body: JSON.stringify({ expectedRevision: begin.revision, operationId: crypto.randomUUID(), add: [crypto.randomUUID()], remove: [] }) });
    const badDeltaBody = await badDeltaRes.json().catch(() => ({}));
    const overDeltaRes = await fetch(`${apiBase}/v1/admin/promotion-item-scopes/selections/edit-sessions/${begin.sessionId}/delta`, { method: "POST", headers, body: JSON.stringify({ expectedRevision: begin.revision, operationId: crypto.randomUUID(), add: Array.from({ length: 201 }, () => crypto.randomUUID()), remove: [] }) });
    ok("U02-invalid-selection-rejected-and-delta-bound", badDeltaRes.status === 400 && badDeltaBody.errorCode === "promotion.benefit_selection.offer_ineligible" && overDeltaRes.status === 400,
      `invalidStatus=${badDeltaRes.status} code=${badDeltaBody.errorCode}; over200=${overDeltaRes.status}`);

    await ctx.close();

    // ——— U07: locales/responsive/legacy ———
    const locales = [
      { locale: "en", dir: "ltr", expectedTabs: ["Basic", "Items", "Conditions", "Customers", "Benefits", "Participation & Funding", "Limits", "Simulator"], modeLabel: "All authorized goods", viewLabel: "View eligible items" },
      { locale: "ru", dir: "ltr", expectedTabs: ["Основные сведения", "Товары", "Условия", "Клиенты", "Выгоды", "Участие и финансирование", "Лимиты", "Симулятор"], modeLabel: "Все разрешённые товары", viewLabel: "Просмотр подходящих товаров" },
      { locale: "fa", dir: "rtl", expectedTabs: ["اطلاعات پایه", "کالاها", "شرایط", "مشتریان", "مزایا", "مشارکت و تأمین مالی", "محدودیت‌ها", "شبیه‌ساز"], modeLabel: "همهٔ کالاهای مجاز", viewLabel: "مشاهده کالاهای مشمول" },
    ];
    for (const loc of locales) {
      for (const vp of [{ width: 1440, height: 1000, tag: "1440" }, ...(loc.locale === "fa" ? [{ width: 768, height: 1000, tag: "768" }] : []), { width: 390, height: 844, tag: "390" }]) {
        const c = await browser.newContext({ viewport: { width: vp.width, height: vp.height }, locale: loc.locale === "fa" ? "fa-IR" : loc.locale === "ru" ? "ru-RU" : "en-US" });
        const p = await c.newPage();
        p.on("dialog", d => void d.accept());
        watch(p, `${loc.locale}${vp.tag}`);
        await openNew(p, loc.locale);
        const tabs = (await p.locator('[role="tab"]').allInnerTexts()).map(x => x.trim());
        const dir = await p.locator('[data-testid="promotion-design-preview"]').getAttribute("dir");
        await nav(p, "items");
        await p.waitForSelector('[data-testid="promotion-items-tab"]');
        const modeText = norm(await p.locator('[data-testid="items-mode-all"]').innerText()).replace(/\u200c/g, "");
        const modeCount = await p.locator('[data-testid^="items-mode-"]').count();
        await p.click('[data-testid="items-mode-all"]');
        const lc = await waitCounts(p, allSql, 30000);
        const viewText = norm(await p.locator('[data-testid="items-view"]').innerText()).replace(/\u200c/g, "");
        const overflow = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, iw: window.innerWidth }));
        await shot(p, `items-${loc.locale}-${vp.tag}`);
        const pass = JSON.stringify(tabs) === JSON.stringify(loc.expectedTabs) && dir === loc.dir && modeCount === 3 && lc.join("/") === allSql.join("/")
          && overflow.sw <= overflow.iw + 2 && (loc.locale !== "fa" || viewText.includes("مشاهده کالاهای مشمول"));
        ok(`U07-${loc.locale}-${vp.tag}`, pass, `dir=${dir}; tabs=${tabs.join("|")}; counts=${lc.join("/")}; mode="${modeText}"; view="${viewText}"; overflow=${overflow.sw}/${overflow.iw}`);
        await c.close();
      }
    }
    // legacy campaign read-only note
    const c = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const p = await c.newPage();
    p.on("dialog", d => void d.accept());
    watch(p, "legacy");
    await p.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
    await p.waitForSelector('[data-testid="promotion-preview-campaigns"]');
    await p.getByRole("button", { name: /از الگو/ }).first().click();
    await p.waitForSelector('[data-testid="promotion-preview-templates"]');
    await p.locator('[data-testid="promotion-preview-templates"] li').first().locator("button").last().click();
    await p.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 15000 });
    await nav(p, "items");
    await p.waitForSelector('[data-testid="promotion-items-tab"]');
    const legacyFlag = await p.locator('[data-testid="promotion-items-tab"]').getAttribute("data-legacy");
    const legacyNote = await p.locator('[data-testid="items-legacy-note"]').count();
    const legacyModeButtons = await p.locator('[data-testid^="items-mode-"]').count();
    await shot(p, "legacy-items-note-fa-1440");
    ok("U07-legacy-readonly-compact", legacyFlag === "true" && legacyNote === 1 && legacyModeButtons === 0, `legacy=${legacyFlag}; note=${legacyNote}; modes=${legacyModeButtons}`);
    await c.close();
  } catch (error) {
    console.error("SCRIPT ERROR", error && error.stack || error);
    evidence.scriptError = String(error && error.stack || error);
  }
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.network = network;
  evidence.failed = checks.filter(c => !c.pass).map(c => c.id);
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log("SUMMARY passed=" + checks.filter(c => c.pass).length + " failed=" + checks.filter(c => !c.pass).length + " consoleErrors=" + consoleErrors.length);
  console.log("FAILED", JSON.stringify(evidence.failed));
  if (consoleErrors.length) console.log("CONSOLE", JSON.stringify(consoleErrors.slice(0, 5)));
  await browser.close();
})();

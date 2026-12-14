// TOOBA-S11-A-SET-PRICE-SIMPLIFICATION-FINAL — browser acceptance (UI + real server selection + payload sizes).
const fs = require("fs");
const path = require("path");
const { execFileSync } = require("child_process");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const out = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-SET-PRICE-FINAL-CLOSURE";
const shots = path.join(out, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const payloads = { selectionRequests: [], referencesRequests: [] };
const ok = (id, pass, detail) => { checks.push({ id, pass, detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(typeof detail === "string" ? detail : JSON.stringify(detail)).slice(0, 220)); };
const shot = (page, name) => page.screenshot({ path: path.join(shots, `${name}.png`), fullPage: true });
const sql = (statement) => execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-t", "-A", "-c", statement], { encoding: "utf8" }).trim();
const faToEn = (text) => String(text).replace(/[۰-۹]/g, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٬,]/g, "");

function watchPayloads(page) {
  page.on("request", (request) => {
    const url = request.url();
    const body = request.postData();
    const entry = { url: url.replace(base, ""), bodyBytes: body ? Buffer.byteLength(body) : 0, body };
    if (/benefit-offer-offer-selections|promotion-benefit-offer-selections/.test(url)) payloads.selectionRequests.push({ ...entry, method: request.method(), body });
    else if (/\/v1\/admin\/offers\/references/.test(url)) payloads.referencesRequests.push(entry);
  });
  page.on("response", async (response) => {
    const url = response.url();
    if (!/promotion-benefit-offer-selections/.test(url)) return;
    let bytes = 0;
    try { bytes = (await response.body()).length; } catch { /* ignore */ }
    payloads.selectionRequests.push({ url: url.replace(base, ""), responseStatus: response.status(), responseBytes: bytes });
  });
}

async function openNew(page, locale = "fa", owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? "?previewOwner=" + owner : ""}`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
  await page.click('[data-testid="promotion-preview-new"]');
  await page.click('[data-testid="promotion-preview-currency"]');
  await page.waitForSelector('[data-testid="promotion-preview-currency-popup"]');
  const irr = page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
  await ((await irr.count()) ? irr : page.locator('[data-testid="promotion-preview-currency-option"]').first()).click();
  await page.waitForTimeout(250);
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
}
async function addSetPrice(page) {
  await page.click('[data-testid="benefit-add"]');
  await page.click('[data-testid="benefit-catalog-set-price"]');
  await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
}
async function waitText(page, selector, expected, timeout = 30000) {
  await page.waitForFunction(({ selector, expected }) => {
    const node = document.querySelector(selector);
    if (!node) return false;
    const text = (node.innerText || node.textContent || "").replace(/[۰-۹]/g, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٬,]/g, "");
    return text.includes(expected);
  }, { selector, expected }, { timeout });
}
async function selectAllInGrid(page, searchTerm, expectedCount) {
  const testId = "promotion-reference-offer";
  const started = Date.now();
  await page.waitForSelector(`[data-testid="${testId}"]`);
  const search = page.locator(`[data-testid="${testId}"] [data-app-grid-search]`).first();
  await search.fill(searchTerm);
  await search.press("Enter");
  await waitText(page, `[data-testid="${testId}-server-all-matching-action"]`, String(expectedCount));
  const previewMs = Date.now() - started;
  await page.click(`[data-testid="${testId}-server-select-all-matching"]`);
  await page.waitForSelector(`[data-testid="${testId}-server-all-matching-confirmation"]`);
  const selectStarted = Date.now();
  await page.locator(`[data-testid="${testId}-server-all-matching-confirmation"]`).getByRole("button").last().click();
  await page.waitForSelector(`[data-testid="${testId}-server-all-matching-completed"]`, { timeout: 60000 });
  const selectMs = Date.now() - selectStarted;
  await page.waitForFunction((id) => {
    const button = document.querySelector(`[data-testid="${id}-confirm"]`);
    return button && !button.disabled;
  }, testId, { timeout: 30000 });
  const confirmStarted = Date.now();
  await page.click(`[data-testid="${testId}-confirm"]`);
  await page.waitForSelector(`[data-testid="${testId}"]`, { state: "detached", timeout: 60000 });
  const commitMs = Date.now() - confirmStarted;
  return { previewMs, selectMs, commitMs };
}
async function saveBenefit(page) {
  await page.click('[data-testid="benefit-editor-save"]');
  await page.waitForTimeout(600);
  const blocked = page.locator('[data-testid="benefit-save-blocked"]');
  if (await blocked.count()) { const text = (await blocked.innerText()).replace(/\n/g, " "); await blocked.getByRole("button").last().click(); return { blocked: true, text }; }
  return { blocked: false };
}

(async () => {
  const browser = await chromium.launch();
  let page;
  try {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    page = await ctx.newPage();
    page.on("dialog", (d) => void d.accept());
    watchPayloads(page);
    await openNew(page);

    // G01/G02 — one common special-price input; no individual price table.
    await addSetPrice(page);
    const priceInputs = await page.locator('[data-testid="sp-common-price-input"]').count();
    const legacyTables = await page.locator('[data-testid="sp-offer-table"], [data-testid^="sp-offer-row-"], [data-testid^="sp-price-"]').count();
    const manageBefore = await page.locator('[data-testid="sp-manage-offers"]').count();
    await page.fill('[data-testid="sp-common-price-input"]', "1000000");
    await page.waitForTimeout(300);
    const manageAfter = await page.locator('[data-testid="sp-manage-offers"]').count();
    ok("G01-common-price-input", priceInputs === 1 && manageBefore === 0 && manageAfter === 1, `inputs=${priceInputs}; manageBeforePrice=${manageBefore}; manageAfterPrice=${manageAfter}`);
    ok("G02-no-individual-price-table", legacyTables === 0, `legacyTables=${legacyTables}`);
    await shot(page, "set-price-common-fa-1440");

    // G03/G12/G07 — central grid reused; real select-all on 1,000 eligible offers; save + reopen.
    await page.click('[data-testid="sp-manage-offers"]');
    await page.waitForSelector('[data-testid="promotion-reference-offer"]');
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="promotion-reference-offer-grid"] .ag-row').length > 0, null, { timeout: 20000 });
    const gridReused = await page.locator('[data-testid="promotion-reference-offer-grid"] .ag-row').count();
    await shot(page, "offer-selection-grid-fa-1440");
    const t1k = await selectAllInGrid(page, "S11K-", 1000);
    await page.waitForTimeout(400);
    const count1k = await page.locator('[data-testid="sp-selected-count"]').innerText();
    await shot(page, "set-price-selected-1000-fa-1440");
    const saved1k = await saveBenefit(page);
    const toast = /ذخیره شد/.test(await page.locator("body").innerText());
    const row1kId = await page.locator('[data-testid^="benefit-row-"]').first().getAttribute("data-testid").then((v) => v.replace("benefit-row-", ""));
    const row1kText = await page.locator(`[data-testid="benefit-row-${row1kId}"]`).innerText();
    await page.click(`[data-testid="benefit-edit-${row1kId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    await page.waitForTimeout(700);
    const reopened1k = await page.locator('[data-testid="sp-selected-count"]').innerText();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    ok("G03-central-grid-reused", gridReused > 0 && gridReused <= 20, `rows=${gridReused}`);
    ok("G07-1000-browser", faToEn(count1k).includes("1000") && !saved1k.blocked && faToEn(row1kText).includes("1000")
      && faToEn(reopened1k).includes("1000") && toast,
      `count="${count1k}"; reopened="${reopened1k}"; saved=${!saved1k.blocked}; toast=${toast}; timings=${JSON.stringify(t1k)}`);

    // G08 — 15,000 selected offers in the browser, saved and reopened.
    await addSetPrice(page);
    await page.fill('[data-testid="sp-common-price-input"]', "1000000");
    await page.waitForTimeout(250);
    await page.click('[data-testid="sp-manage-offers"]');
    await page.waitForSelector('[data-testid="promotion-reference-offer"]');
    const t15k = await selectAllInGrid(page, "S11M15-", 15000);
    await page.waitForTimeout(400);
    const count15k = await page.locator('[data-testid="sp-selected-count"]').innerText();
    const saved15k = await saveBenefit(page);
    const row15kId = (await page.locator('[data-testid^="benefit-row-"]').evaluateAll((nodes) => nodes.map((n) => n.getAttribute("data-testid").replace("benefit-row-", "")))).at(-1);
    const row15kText = await page.locator(`[data-testid="benefit-row-${row15kId}"]`).innerText();
    await page.click(`[data-testid="benefit-edit-${row15kId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    await page.waitForTimeout(700);
    const reopened15k = await page.locator('[data-testid="sp-selected-count"]').innerText();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    ok("G08-15000-browser", faToEn(count15k).includes("15000") && !saved15k.blocked && faToEn(row15kText).includes("15000")
      && faToEn(reopened15k).includes("15000"),
      `count="${count15k}"; reopened="${reopened15k}"; timings=${JSON.stringify(t15k)}`);
    payloads.scale = { k1: t1k, k15: t15k };

    // G14 browser — stale revalidation with explicit remove-invalid resolution.
    sql(`UPDATE pricing.prices SET amount = 1300000 WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku BETWEEN 'S11K-000001' AND 'S11K-000025')`);
    await page.click(`[data-testid="benefit-edit-${row1kId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    await page.fill('[data-testid="sp-common-price-input"]', "1400000");
    await page.waitForTimeout(300);
    await page.click('[data-testid="benefit-editor-save"]');
    const stale = page.locator('[data-testid="benefit-selection-stale"]');
    await stale.waitFor({ timeout: 10000 });
    const staleText = (await stale.innerText()).replace(/\n/g, " ");
    await shot(page, "stale-resolution-fa-1440");
    await page.click('[data-testid="benefit-selection-remove-invalid"]');
    await stale.waitFor({ state: "detached", timeout: 30000 });
    await page.waitForTimeout(700);
    const rowAfterResolve = await page.locator(`[data-testid="benefit-row-${row1kId}"]`).innerText();
    await page.click(`[data-testid="benefit-edit-${row1kId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    const priceAfterResolve = await page.locator('[data-testid="sp-common-price-input"]').inputValue();
    const countAfterResolve = await page.locator('[data-testid="sp-selected-count"]').innerText();
    const beforeCancelRow = await (async () => { await page.fill('[data-testid="sp-common-price-input"]', "1390000"); await page.click('[data-testid="benefit-editor-cancel"]'); await page.waitForTimeout(400); return page.locator(`[data-testid="benefit-row-${row1kId}"]`).innerText(); })();
    sql(`UPDATE pricing.prices SET amount = 1500000 WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku LIKE 'S11K-%')`);
    ok("G14-browser-stale-resolution", /25/.test(faToEn(staleText)) && faToEn(rowAfterResolve).includes("975")
      && faToEn(countAfterResolve).includes("975") && priceAfterResolve === "1400000" && beforeCancelRow === rowAfterResolve,
      `stale="${faToEn(staleText).slice(0, 90)}"; row="975?"; price="${priceAfterResolve}"; count="${countAfterResolve}"; cancelPreserved=${beforeCancelRow === rowAfterResolve}`);
    ok("G22-messagebox-toast", toast && /25/.test(faToEn(staleText)), `toast=${toast}; staleModal=true`);

    // G16 — bundle editor unchanged architecture (grid selection, no ComboBox, read-only structure).
    await addSetPrice(page);
    await page.locator('[data-testid="promotion-preview-setprice"] input[type="radio"][value="bundle"]').check();
    await page.waitForTimeout(200);
    const bundleSelects = await page.locator('[data-testid="promotion-preview-setprice-bundle"] select').count();
    const bundleNone = await page.locator('[data-testid="sp-bundle-name"]').innerText();
    await page.click('[data-testid="sp-manage-bundle"]');
    await page.waitForSelector('[data-testid="promotion-reference-bundle"]');
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="promotion-reference-bundle-grid"] .ag-row').length > 0, null, { timeout: 15000 });
    await page.locator('[data-testid="promotion-reference-bundle-grid"] .ag-row').first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(200);
    await page.click('[data-testid="promotion-reference-bundle-confirm"]');
    await page.waitForTimeout(400);
    const readonlyInputs = await page.locator('[data-testid="sp-bundle-readonly"] input, [data-testid="sp-bundle-readonly"] select').count();
    await page.locator('[data-testid$="-bundle-price-input"]').last().fill("200000");
    await shot(page, "set-price-bundle-fa-1440");
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(300);
    ok("G16-bundle-editor", bundleSelects === 0 && /بسته‌ای انتخاب نشده/.test(bundleNone) && readonlyInputs === 0, `selects=${bundleSelects}; readonlyInputs=${readonlyInputs}`);

    // G17 — limits remain exclusive to Limits tab.
    const capsInEditor = await page.locator('[data-testid="promotion-benefits-workspace"] [data-testid^="benefit-qty-cap-"]').count();
    await page.click('[data-testid="promotion-preview-nav-limits"]');
    await page.waitForSelector('[data-testid="promotion-preview-benefit-limits"]');
    const limitsFields = await page.locator('[data-testid^="benefit-qty-cap-"]').count();
    await page.locator('[data-testid^="benefit-qty-cap-"]').first().fill("2");
    await page.waitForTimeout(250);
    await shot(page, "limits-setprice-fa-1440");
    ok("G17-limits-exclusive", capsInEditor === 0 && limitsFields === 2, `capsInEditor=${capsInEditor}; limitsFields=${limitsFields}`);

    // G24 — approved percentage/fixed editors unchanged.
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    await page.click('[data-testid="benefit-add"]');
    await page.click('[data-testid="benefit-catalog-percentage"]');
    await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
    const percentOk = await page.locator('[data-testid="benefit-percent-input"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(250);
    await page.click('[data-testid="benefit-add"]');
    await page.click('[data-testid="benefit-catalog-fixed"]');
    await page.waitForSelector('[data-testid="benefit-editor-fixed"]');
    const fixedOk = await page.locator('[data-testid$="-amount-input"]').count();
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(250);
    ok("G24-percentage-fixed-unchanged", percentOk === 1 && fixedOk === 1, `percent=${percentOk}; fixed=${fixedOk}`);

    // G20 — duplicate preserves the server selection reference and benefit identity; save campaign first.
    await page.click('[data-testid="promotion-preview-nav-basic"]');
    await page.locator('input[data-testid^="promotion-preview-name-"]').first().fill("ست قیمت ویژه");
    await page.click('[data-testid="promotion-preview-save-draft"]');
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]');
    const campaignSearch = page.locator('[data-app-grid-search]').first();
    await campaignSearch.fill("ست قیمت ویژه");
    await campaignSearch.press("Enter");
    await page.waitForTimeout(900);
    await page.getByRole("row").filter({ hasText: "ست قیمت ویژه" }).first().locator('[data-testid="app-grid-action-duplicate"]').first().click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    const copyRows = await page.locator('[data-testid^="benefit-row-"]').count();
    const copyTexts = await page.locator('[data-testid^="benefit-row-"]').allInnerTexts();
    const copyHas975 = copyTexts.some((text) => faToEn(text).includes("975"));
    const copyHas15000 = copyTexts.some((text) => faToEn(text).includes("15000"));
    const copyIds = await page.locator('[data-testid^="benefit-row-"]').evaluateAll((nodes) => nodes.map((n) => n.getAttribute("data-testid").replace("benefit-row-", "")));
    await page.click('[data-testid="promotion-preview-nav-limits"]');
    await page.waitForSelector('[data-testid="promotion-preview-benefit-limits"]');
    const copyCapFields = await page.locator('[data-testid^="benefit-qty-cap-"]').count();
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    await shot(page, "benefit-list-saved-fa-1440");
    ok("G20-duplicate-identity", copyRows === 2 && copyHas975 && copyHas15000 && copyIds.every((id) => ![""] .includes(id)) && copyCapFields === 2,
      `rows=${copyRows}; has975=${copyHas975}; has15000=${copyHas15000}; capFields=${copyCapFields}; ids=${copyIds.length}`);

    // G19 — historical per-offer configuration stays readable and unchanged (template P03).
    await page.getByRole("button", { name: "بازگشت" }).click();
    await page.waitForTimeout(500);
    await page.getByRole("button", { name: "از الگو" }).click();
    await page.waitForSelector('[data-testid="promotion-preview-templates"]');
    await page.getByPlaceholder("شناسه یا نام الگو").fill("P03");
    await page.waitForTimeout(500);
    await page.getByRole("button", { name: "ساخت پیش‌نویس از این الگو" }).first().click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
    await page.click('[data-testid="promotion-preview-nav-rewards"]');
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    const legacyRow = page.locator('[data-testid^="benefit-row-"]').first();
    const legacyRowText = await legacyRow.innerText();
    await legacyRow.locator('[data-testid^="benefit-edit-"]').click();
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    const legacyNote = await page.locator('[data-testid="benefit-editor-setprice-legacy"]').count();
    const legacyPriceInput = await page.locator('[data-testid="sp-common-price-input"]').count();
    const legacyTable = await page.locator('[data-testid="sp-offer-table"], [data-testid^="sp-offer-row-"]').count();
    await shot(page, "legacy-setprice-fa-1440");
    await page.click('[data-testid="benefit-editor-cancel"]');
    ok("G19-historical-preserved", legacyNote === 1 && legacyPriceInput === 0 && legacyTable === 0 && /قیمت ویژه/.test(legacyRowText),
      `note=${legacyNote}; priceInput=${legacyPriceInput}; table=${legacyTable}; row="${legacyRowText.replace(/\n/g, " ").slice(0, 80)}"`);

    // Owner context smoke (G21 UI): marketplace-seller uses a real seller scope; single-store renders.
    for (const owner of ["single-store", "marketplace-seller"]) {
      const octx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const opage = await octx.newPage();
      opage.on("dialog", (d) => void d.accept());
      await openNew(opage, "fa", owner);
      await addSetPrice(opage);
      await opage.fill('[data-testid="sp-common-price-input"]', "1000000");
      await opage.waitForTimeout(700);
      const manageCount = await opage.locator('[data-testid="sp-manage-offers"]').count();
      ok(`G21-context-${owner}`, manageCount === 1, `manage=${manageCount}`);
      await octx.close();
    }

    // Payload budget: bounded request/response bodies; no unbounded arrays.
    const selection = payloads.selectionRequests;
    const requestSides = selection.filter((entry) => entry.method);
    const maxRequestBody = Math.max(0, ...requestSides.map((entry) => entry.bodyBytes));
    let maxArray = 0;
    for (const entry of requestSides) {
      try {
        const parsed = JSON.parse(entry.body ?? "null");
        const walk = (value) => {
          if (Array.isArray(value)) { if (value.every((x) => typeof x === "string")) maxArray = Math.max(maxArray, value.length); value.forEach(walk); }
          else if (value && typeof value === "object") Object.values(value).forEach(walk);
        };
        walk(parsed);
      } catch { /* ignore */ }
    }
    const responseSides = selection.filter((entry) => entry.responseBytes !== undefined);
    const maxResponseBytes = Math.max(0, ...responseSides.map((entry) => entry.responseBytes));
    const selectionPageResponses = selection.filter((entry) => /candidates\/query|selected\/query/.test(entry.url ?? ""));
    ok("G10-bounded-browser-payloads", requestSides.length > 0 && maxRequestBody < 4096 && maxArray <= 200 && maxResponseBytes < 4096,
      `selectionCalls=${selection.length}; maxRequestBody=${maxRequestBody}B; maxIdArray=${maxArray}; maxResponseBytes=${maxResponseBytes}B; pageResponses=${selectionPageResponses.length}`);
    payloads.summary = { selectionCalls: selection.length, maxRequestBodyBytes: maxRequestBody, maxIdArrayInRequests: maxArray,
      maxResponseBytes, selectionRequestBodies: requestSides.map((e) => ({ url: e.url, bytes: e.bodyBytes })),
      referencesRequests: payloads.referencesRequests.length };

    await ctx.close();

    // G23 — responsive RTL/LTR screenshots.
    const responsive = [
      { locale: "fa", width: 768, height: 900, shot: "set-price-fa-768" },
      { locale: "fa", width: 390, height: 844, shot: "set-price-fa-390" },
      { locale: "en", width: 1440, height: 1000, shot: "set-price-en-1440" },
      { locale: "en", width: 390, height: 844, shot: "set-price-en-390" },
    ];
    for (const item of responsive) {
      const rctx = await browser.newContext({ viewport: { width: item.width, height: item.height }, locale: item.locale === "fa" ? "fa-IR" : "en-US" });
      const rpage = await rctx.newPage();
      rpage.on("dialog", (d) => void d.accept());
      await openNew(rpage, item.locale);
      await addSetPrice(rpage);
      await rpage.fill('[data-testid="sp-common-price-input"]', "1000000");
      await rpage.waitForTimeout(400);
      const dir = await rpage.evaluate(() => document.documentElement.dir);
      const horizontal = await rpage.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1);
      await shot(rpage, item.shot);
      ok(`G23-${item.locale}-${item.width}`, !horizontal && dir === (item.locale === "fa" ? "rtl" : "ltr"), `dir=${dir}; hscroll=${horizontal}`);
      await rctx.close();
    }

    fs.writeFileSync(path.join(out, "browser-evidence.json"), JSON.stringify({ checks, payloads }, null, 2));
    console.log(JSON.stringify({ total: checks.length, failed: checks.filter((c) => !c.pass) }, null, 2));
  } catch (error) {
    checks.push({ id: "exception", pass: false, detail: String(error && error.stack || error) });
    try { await shot(page, "exception"); } catch { /* ignore */ }
    fs.writeFileSync(path.join(out, "browser-evidence.json"), JSON.stringify({ checks, payloads }, null, 2));
    console.log(JSON.stringify({ total: checks.length, failed: checks.filter((c) => !c.pass) }, null, 2));
  } finally {
    await browser.close();
  }
})();

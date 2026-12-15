// TOOBA-S11-A ITEM-SCOPE-REFACTOR — actual browser acceptance against refreshed Next :3000 + Host :5088.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const out = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const shots = path.join(out, "evidence", "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const payloads = { selectionRequests: [], confirmBodies: [] };
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(typeof detail === "string" ? detail : JSON.stringify(detail)).slice(0, 260));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, `${name}.png`), fullPage: true });
const norm = (text) => String(text ?? "").replace(/\r/g, "").replace(/[۰-۹]/g, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g, (d) => String("٠١٢٣٤٥٦٧٨٩".indexOf(d))).replace(/[٬,]/g, "").replace(/\s+/g, " ").trim();

function watch(page, label) {
  page.on("pageerror", (e) => consoleErrors.push(`${label}:pageerror:${e.message}`));
  page.on("console", (m) => { if (m.type() === "error") consoleErrors.push(`${label}:console:${m.text().slice(0, 220)}`); });
  page.on("request", (request) => {
    const url = request.url();
    if (/promotion-benefit-offer-selections|benefit-offer-selections/.test(url)) {
      const body = request.postData();
      let maxArray = 0;
      try {
        const parsed = body ? JSON.parse(body) : null;
        const walk = (value) => {
          if (Array.isArray(value)) { maxArray = Math.max(maxArray, value.length); value.forEach(walk); }
          else if (value && typeof value === "object") Object.values(value).forEach(walk);
        };
        walk(parsed);
      } catch { /* ignore */ }
      payloads.selectionRequests.push({ url: url.replace(base, ""), method: request.method(), bytes: body ? Buffer.byteLength(body) : 0, maxArray });
    }
  });
  page.on("response", async (response) => {
    const url = response.url();
    if (/promotion-benefit-offer-selections/.test(url)) {
      let bytes = 0;
      try { bytes = (await response.body()).length; } catch { /* ignore */ }
      payloads.selectionRequests.push({ url: url.replace(base, ""), status: response.status(), responseBytes: bytes });
    }
  });
}

async function openNew(page, locale = "fa", owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? "?previewOwner=" + owner : ""}`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]');
  const currencyTrigger = page.locator('[data-testid="promotion-preview-currency"]');
  if (await currencyTrigger.count()) {
    await currencyTrigger.click();
    await page.waitForSelector('[data-testid="promotion-preview-currency-popup"]');
    const irr = page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
    await ((await irr.count()) ? irr : page.locator('[data-testid="promotion-preview-currency-option"]').first()).click();
    await page.waitForTimeout(300);
  }
}
async function nav(page, id) {
  await page.click(`[data-testid="promotion-preview-nav-${id}"]`);
  await page.waitForTimeout(350);
}
async function text(page, selector) { return norm(await page.locator(selector).first().innerText()); }
async function count(page, selector) { return page.locator(selector).count(); }
async function addBenefit(page, type) {
  await page.click('[data-testid="benefit-add"]');
  await page.waitForTimeout(150);
  await page.click(`[data-testid="benefit-catalog-${type}"]`);
  await page.waitForSelector(`[data-testid="benefit-editor-${type === "set-price" ? "set-price" : type}"]`, { timeout: 8000 });
  await page.waitForTimeout(250);
}
async function saveBenefit(page) {
  await page.click('[data-testid="benefit-editor-save"]');
  await page.waitForTimeout(900);
  const blocked = page.locator('[data-testid="benefit-save-blocked"]');
  if (await blocked.count()) {
    const msg = norm(await blocked.innerText());
    await blocked.getByRole("button").last().click();
    await page.waitForTimeout(250);
    return { blocked: true, msg };
  }
  const stale = page.locator('[data-testid="benefit-selection-stale"]');
  if (await stale.count()) return { blocked: true, stale: true, msg: norm(await stale.innerText()) };
  return { blocked: false };
}

(async () => {
  const browser = await chromium.launch();
  const evidence = { checks, consoleErrors, payloads, buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim() };
  try {
    /* ————— Phase A: fa 1440 owner flow (G01–G07, G10) ————— */
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    page.on("dialog", (d) => void d.accept());
    watch(page, "fa1440");
    await openNew(page);
    const tabData = await page.locator('[role="tab"]').evaluateAll((nodes) => nodes.map((n) => ({ id: n.getAttribute("data-testid"), text: n.textContent })));
    const expectedOrder = ["basic", "items", "conditions", "customers", "rewards", "funding", "limits", "simulator"].map((id) => "promotion-preview-nav-" + id);
    ok("G01-tabs-order-fa", JSON.stringify(tabData.map((row) => row.id)) === JSON.stringify(expectedOrder) && tabData.length === 8,
      tabData.map((row) => row.text).join(" | "));
    evidence.faTabs = tabData;

    // G01 — rule management and per-rule item scope
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-rule-bar"]');
    const ruleOptions = async () => page.locator('[data-testid="rule-active-select"] option').evaluateAll((nodes) => nodes.map((n) => ({ value: n.value, text: n.textContent })));
    let options = await ruleOptions();
    const ruleAlphaId = options[0].value;
    await page.fill('[data-testid="rule-name-input"]', "RULE-ALPHA");
    await page.waitForTimeout(150);
    await nav(page, "items");
    await page.waitForSelector('[data-testid="promotion-items-tab"]');
    const alphaActiveId = await text(page, '[data-testid="items-active-rule-id"]');
    await page.click('[data-testid="items-mode-all"]');
    await page.waitForTimeout(350);
    const allCounts = [await text(page, '[data-testid="items-count-products"]'), await text(page, '[data-testid="items-count-offers"]'), await text(page, '[data-testid="items-count-sellers"]')];
    const allStatus = await text(page, '[data-testid="items-status"]');
    await shot(page, "items-all-fa-1440");
    await nav(page, "conditions");
    await page.click('[data-testid="rule-add"]');
    await page.waitForTimeout(300);
    options = await ruleOptions();
    const ruleBetaId = options.find((row) => row.value !== ruleAlphaId)?.value;
    await page.fill('[data-testid="rule-name-input"]', "RULE-BETA");
    await page.waitForTimeout(150);
    await nav(page, "items");
    const betaActiveId = await text(page, '[data-testid="items-active-rule-id"]');
    const betaStatus = await text(page, '[data-testid="items-status"]');
    const betaCounts = [await text(page, '[data-testid="items-count-products"]'), await text(page, '[data-testid="items-count-offers"]'), await text(page, '[data-testid="items-count-sellers"]')];
    await nav(page, "conditions");
    await page.click('[data-testid="rule-duplicate"]');
    await page.waitForTimeout(300);
    const dupOptions = await ruleOptions();
    await page.click('[data-testid="rule-delete"]');
    await page.waitForSelector('[data-testid="rule-delete-confirmation"]');
    await shot(page, "rule-delete-confirmation-fa-1440");
    await page.click('[data-testid="rule-delete-confirm"]');
    await page.waitForTimeout(400);
    const afterDelete = await ruleOptions();
    await page.selectOption('[data-testid="rule-active-select"]', ruleAlphaId);
    await page.waitForTimeout(250);
    await nav(page, "items");
    const alphaRestored = [await text(page, '[data-testid="items-active-rule-id"]'), await text(page, '[data-testid="items-count-products"]'), await text(page, '[data-testid="items-count-offers"]'), await text(page, '[data-testid="items-count-sellers"]')];
    ok("G01-rules-isolated", options.length === 2 && alphaActiveId === ruleAlphaId && betaActiveId === ruleBetaId && betaActiveId !== alphaActiveId
      && allCounts.join("/") === "4/10/3" && betaCounts.join("/") === "0/0/0"
      && dupOptions.length === 3 && new Set(dupOptions.map((row) => row.value)).size === 3 && afterDelete.length === 2
      && alphaRestored.join("/") === `${ruleAlphaId}/4/10/3`,
      `alpha=${alphaActiveId}; beta=${betaActiveId}; counts=${allCounts.join("/")}; betaCounts=${betaCounts.join("/")}; dup=${dupOptions.length}; afterDelete=${afterDelete.length}; restored=${alphaRestored.join("/")}; statusAll="${allStatus}"; statusBeta="${betaStatus}"`);
    ok("G03-all-explicit-counts", allCounts.join("/") === "4/10/3" && /معتبر/.test(allStatus), `counts=${allCounts.join("/")}; status=${allStatus}; source=${await text(page, '[data-testid="items-source"]')}`);

    // G02 — Conditions eligibility-only and qualifyingQuantity references Items scope
    await nav(page, "conditions");
    const conditionNote = await text(page, '[data-testid="conditions-item-scope-note"]');
    await page.click('button[aria-label="نوع شرط"]');
    await page.waitForSelector('[role="option"]');
    const conditionOptions = await page.locator('[role="option"]').allInnerTexts();
    const itemLabels = ["پیشنهاد فروش", "وارینت", "برند", "دسته‌بندی", "فروشنده", "Offer", "Variant", "Brand", "Category", "Seller"];
    const itemOffered = conditionOptions.filter((label) => itemLabels.some((bad) => label.trim() === bad || label.trim() === "دسته‌بندی" && bad === "دسته‌بندی"));
    const qualifyingOption = page.locator('[role="option"]').filter({ hasText: /تعداد خرید/ }).first();
    await qualifyingOption.click();
    await page.waitForSelector('[data-testid="owner-quantity-from-items"]');
    const qualFromItems = await text(page, '[data-testid="owner-quantity-from-items"]');
    const qualButtons = await count(page, '[data-testid="owner-quantity-scope"] button');
    await shot(page, "conditions-qualifying-fa-1440");
    ok("G02-conditions-non-item", conditionNote.length > 0 && itemOffered.length === 0 && qualFromItems.length > 0 && qualButtons === 0,
      `note="${conditionNote.slice(0, 60)}"; options=${conditionOptions.length}; itemOffered=${JSON.stringify(itemOffered)}; qual="${qualFromItems.slice(0, 60)}"; qualButtons=${qualButtons}`);

    // Benefits — no target pickers anywhere (G02), scope-managed note, save percentage + set-price
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    const targetsBefore = await count(page, '[data-testid="promotion-preview-benefit-target"]');
    await addBenefit(page, "percentage");
    const targetsPercent = await count(page, '[data-testid="benefit-editor-percentage"] [data-testid="promotion-preview-benefit-target"]');
    const percentScopeNote = await count(page, '[data-testid="benefit-scope-managed"]');
    await page.fill('[data-testid="benefit-percent-input"]', "30");
    await page.waitForTimeout(200);
    const savePercent = await saveBenefit(page);
    const row1Count = await count(page, '[data-testid^="benefit-row-"]');
    const rowPercentText = await page.locator('[data-testid^="benefit-row-"]').first().innerText();
    await shot(page, "benefit-percentage-fa-1440");
    await addBenefit(page, "set-price");
    const targetsSetPrice = await count(page, '[data-testid="benefit-editor-set-price"] [data-testid="promotion-preview-benefit-target"]');
    const benefitsManage = await count(page, '[data-testid="sp-manage-offers"]');
    const setPriceScopeNote = await count(page, '[data-testid="sp-scope-managed"]');
    await page.fill('[data-testid="sp-common-price-input"]', "1000000");
    await page.waitForTimeout(200);
    const saveSetPrice = await saveBenefit(page);
    const row2Count = await count(page, '[data-testid^="benefit-row-"]');
    await shot(page, "setprice-benefits-fa-1440");
    ok("G02-no-targets-in-benefits", targetsBefore === 0 && targetsPercent === 0 && targetsSetPrice === 0 && benefitsManage === 0 && percentScopeNote > 0 && setPriceScopeNote > 0 && row1Count === 1 && row2Count === 2 && !savePercent.blocked && !saveSetPrice.blocked,
      `targetsBefore=${targetsBefore}; targets%=${targetsPercent}; targetsSP=${targetsSetPrice}; benefitsManage=${benefitsManage}; saved%=${JSON.stringify(savePercent)}; savedSP=${JSON.stringify(saveSetPrice)}; rows=${row2Count}`);

    // G07/G03 — Items tab owns eligible Offer selection for SetPrice via server-owned grid
    await nav(page, "items");
    const spIssueBefore = await count(page, '[data-testid="items-issues"]');
    const spIssueText = spIssueBefore ? await text(page, '[data-testid="items-issues"]') : "";
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForSelector('[data-testid="items-setprice-selection"]');
    await page.waitForSelector('[data-testid="items-sp-manage-offers"]');
    const itemsManageVisible = await count(page, '[data-testid="items-sp-manage-offers"]');
    await shot(page, "items-setprice-fa-1440");
    await page.click('[data-testid="items-sp-manage-offers"]');
    await page.waitForSelector('[data-testid="promotion-reference-offer"]', { timeout: 20000 });
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="promotion-reference-offer-grid"] .ag-row').length > 0, null, { timeout: 30000 });
    const gridRows = await count(page, '[data-testid="promotion-reference-offer-grid"] .ag-row');
    await shot(page, "items-offer-grid-fa-1440");
    const offeredFirstRow = page.locator('[data-testid="promotion-reference-offer-grid"] .ag-row').first();
    const gridTextSample = norm(await page.locator('[data-testid="promotion-reference-offer-grid"]').innerText()).slice(0, 160);
    let selectedCountGrid = 0;
    for (let index = 0; index < 2; index += 1) {
      const row = page.locator('[data-testid="promotion-reference-offer-grid"] .ag-row').nth(index);
      const box = row.locator('.ag-selection-checkbox').first();
      if (await box.count()) { await box.click(); selectedCountGrid += 1; await page.waitForTimeout(150); }
    }
    await page.waitForFunction(() => { const b = document.querySelector('[data-testid="promotion-reference-offer-confirm"]'); return b && !b.disabled; }, null, { timeout: 15000 });
    await page.click('[data-testid="promotion-reference-offer-confirm"]');
    await page.waitForSelector('[data-testid="promotion-reference-offer"]', { state: "detached", timeout: 30000 });
    await page.waitForTimeout(900);
    const selectedText = await text(page, '[data-testid="items-sp-selected-count"]');
    const itemsSource = await text(page, '[data-testid="items-source"]');
    const itemsStatusAfter = await text(page, '[data-testid="items-status"]');
    const itemsOffersCount = await text(page, '[data-testid="items-count-offers"]');
    const itemsProductsCount = await text(page, '[data-testid="items-count-products"]');
    const itemsSellersCount = await text(page, '[data-testid="items-count-sellers"]');
    const spIssuesAfter = await count(page, '[data-testid="items-issues"]');
    await shot(page, "items-setprice-selected-fa-1440");
    ok("G07-setprice-selection-in-items", spIssueBefore > 0 && itemsManageVisible > 0 && gridRows > 0 && gridRows <= 20 && selectedText.includes(String(selectedCountGrid)) && /سرورمحور/.test(itemsSource) && itemsOffersCount === String(selectedCountGrid) && itemsProductsCount === "—" && itemsSellersCount === "—" && spIssuesAfter === 0,
      `issueBefore="${spIssueText.slice(0, 60)}"; manage=${itemsManageVisible}; gridRows=${gridRows}; selected="${selectedText}"; source="${itemsSource}"; status="${itemsStatusAfter}"; counts=${itemsProductsCount}/${itemsOffersCount}/${itemsSellersCount}; issuesAfter=${spIssuesAfter}; sample="${gridTextSample}"`);

    // Adjust SetPrice price in Benefits → server revalidation keeps selection coherent, no fake base price
    await nav(page, "rewards");
    const spRow = page.locator('[data-testid^="benefit-row-"]').filter({ hasText: /قیمت ویژه/ }).first();
    const spRowId = (await spRow.getAttribute("data-testid")).replace("benefit-row-", "");
    await page.click(`[data-testid="benefit-edit-${spRowId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-set-price"]');
    await page.waitForTimeout(400);
    await page.fill('[data-testid="sp-common-price-input"]', "900000");
    await page.waitForTimeout(250);
    const revalidateStarted = payloads.selectionRequests.length;
    await page.click('[data-testid="benefit-editor-save"]');
    await page.waitForTimeout(1800);
    const blockedAfterPrice = await count(page, '[data-testid="benefit-save-blocked"]');
    const staleAfterPrice = await count(page, '[data-testid="benefit-selection-stale"]');
    const spRowAfter = await page.locator(`[data-testid="benefit-row-${spRowId}"]`).innerText();
    ok("G07-price-revalidate-through-scope", blockedAfterPrice === 0 && staleAfterPrice === 0 && norm(spRowAfter).includes("900000") && payloads.selectionRequests.length > revalidateStarted,
      `blocked=${blockedAfterPrice}; stale=${staleAfterPrice}; row="${norm(spRowAfter).slice(0, 120)}"; serverCalls=${payloads.selectionRequests.length - revalidateStarted}`);
    await shot(page, "setprice-updated-fa-1440");

    // G10 — save campaign, duplicate (fresh RuleId + fresh benefit ids), reopen original preserving scope reference
    await nav(page, "basic");
    await page.locator('input[data-testid^="promotion-preview-name-"]').first().fill("کمپین دامنه کالا");
    await page.waitForTimeout(200);
    await page.click('[data-testid="promotion-preview-save-draft"]');
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 15000 });
    const campaignSearch = page.locator('[data-app-grid-search]').first();
    await campaignSearch.fill("کمپین دامنه کالا");
    await campaignSearch.press("Enter");
    await page.waitForTimeout(900);
    const campaignRow = page.getByRole("row").filter({ hasText: "کمپین دامنه کالا" }).first();
    await campaignRow.locator('[data-testid="app-grid-action-duplicate"]').first().click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 15000 });
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-rule-bar"]');
    const copyRuleOptions = await page.locator('[data-testid="rule-active-select"] option').evaluateAll((nodes) => nodes.map((n) => n.value));
    await nav(page, "items");
    await page.waitForSelector('[data-testid="items-setprice-selection"]');
    await page.waitForTimeout(500);
    const copySelected = await text(page, '[data-testid="items-sp-selected-count"]');
    const copyActiveId = await text(page, '[data-testid="items-active-rule-id"]');
    await shot(page, "duplicate-campaign-fa-1440");
    // back to campaign list (discard copy) and reopen original via edit action
    await page.locator('[data-testid="promotion-preview-workspace"] button').filter({ hasText: /بازگشت/ }).first().click();
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 15000 });
    const search2 = page.locator('[data-app-grid-search]').first();
    await search2.fill("کمپین دامنه کالا");
    await search2.press("Enter");
    await page.waitForTimeout(900);
    await page.getByRole("row").filter({ hasText: "کمپین دامنه کالا" }).first().locator('[data-testid^="promotion-preview-select-"]').first().click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 15000 });
    await nav(page, "rewards");
    await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    const reopenedRows = await count(page, '[data-testid^="benefit-row-"]');
    await nav(page, "items");
    await page.waitForTimeout(500);
    const reopenedActiveId = await text(page, '[data-testid="items-active-rule-id"]');
    const reopenedSelected = await text(page, '[data-testid="items-sp-selected-count"]');
    const reopenedSource = await text(page, '[data-testid="items-source"]');
    await shot(page, "reopened-campaign-fa-1440");
    ok("G10-save-duplicate-reopen", copyRuleOptions.length === 2 && copyRuleOptions.every((id) => id.startsWith("campaign-copy-")) && copySelected.includes(String(selectedCountGrid)) && reopenedRows === 2 && reopenedSelected.includes(String(selectedCountGrid)) && /سرورمحور/.test(reopenedSource) && reopenedActiveId === ruleAlphaId && copyActiveId.startsWith("campaign-copy-"),
      `copyRules=${JSON.stringify(copyRuleOptions)}; copySelected="${copySelected}"; reopenedRows=${reopenedRows}; reopenedActive="${reopenedActiveId}"; reopenedSelected="${reopenedSelected}"; source="${reopenedSource}"; copyActive="${copyActiveId}"`);

    // Cancel preserves draft edits
    await nav(page, "rewards");
    const cancelRowId = await page.locator('[data-testid^="benefit-row-"]').first().getAttribute("data-testid");
    const listBefore = norm(await page.locator('[data-testid="benefit-list"]').innerText());
    await page.click(`[data-testid="benefit-edit-${cancelRowId.replace("benefit-row-", "")}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-body"]');
    const percentFieldCancel = page.locator('[data-testid="benefit-percent-input"]');
    if (await percentFieldCancel.count()) { await percentFieldCancel.fill("77"); }
    await page.click('[data-testid="benefit-editor-cancel"]');
    await page.waitForTimeout(400);
    const listAfterCancel = norm(await page.locator('[data-testid="benefit-list"]').innerText());
    ok("G10-cancel-preserves", listBefore === listAfterCancel, `same=${listBefore === listAfterCancel}`);

    /* ————— Phase B: G09/G08 participation, funding, gift valuation, simulator ————— */
    // Remove the SetPrice rule (keeps participation derivation clean) and author participation rule.
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-rule-bar"]');
    await page.selectOption('[data-testid="rule-active-select"]', ruleAlphaId);
    await page.waitForTimeout(250);
    await page.click('[data-testid="rule-delete"]');
    await page.waitForSelector('[data-testid="rule-delete-confirmation"]');
    await page.click('[data-testid="rule-delete-confirm"]');
    await page.waitForTimeout(400);
    const remainingRules = await page.locator('[data-testid="rule-active-select"] option').evaluateAll((nodes) => nodes.map((n) => ({ value: n.value, text: n.textContent })));
    // Ensure RULE-BETA active and scoped to all authorized goods
    const betaOption = remainingRules.find((row) => (row.text || "").includes("RULE-BETA")) ?? remainingRules[0];
    await page.selectOption('[data-testid="rule-active-select"]', betaOption.value);
    await page.waitForTimeout(250);
    await nav(page, "items");
    await page.click('[data-testid="items-mode-all"]');
    await page.waitForTimeout(350);
    await nav(page, "conditions");
    await page.click('button[aria-label="نوع شرط"]');
    await page.waitForSelector('[role="option"]');
    await page.locator('[role="option"]').filter({ hasText: /تعداد خرید/ }).first().click();
    await page.waitForSelector('[data-testid="owner-quantity-from-items"]');
    await nav(page, "rewards");
    await addBenefit(page, "percentage");
    await page.fill('[data-testid="benefit-percent-input"]', "25");
    await page.waitForTimeout(200);
    const savedParticipationPercent = await saveBenefit(page);
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-participation"]');
    await page.waitForTimeout(400);
    const modeBadge = norm(await page.locator('[data-testid="participation-candidates"]').innerText());
    const candidateIds = await page.locator('[data-testid^="participation-candidate-"]').evaluateAll((nodes) => nodes.map((n) => n.getAttribute("data-testid").replace("participation-candidate-", "")));
    const deadlineInput = page.locator('[data-testid="participation-deadline"]');
    await deadlineInput.fill("2026-12-19T10:00");
    await deadlineInput.dispatchEvent("change");
    await page.waitForTimeout(350);
    const setResponse = async (sellerId, value) => {
      await page.locator(`[data-testid="participation-response-${sellerId}"]`).selectOption(value);
      await page.waitForTimeout(200);
    };
    const [candGreen, candHealth, candSport] = candidateIds;
    if (candGreen) await setResponse(candGreen, "declined");
    if (candHealth) await setResponse(candHealth, "accepted");
    if (candSport) await setResponse(candSport, "no-response");
    await page.waitForTimeout(350);
    const acceptedText = await text(page, '[data-testid="participation-accepted"]');
    const excludedText = await text(page, '[data-testid="participation-excluded"]');
    const excludedCount = excludedText;
    const fixtureNoteCount = await count(page, '[data-testid="promotion-preview-participation"] .rounded-full');
    const fingerprintText = await text(page, '[data-testid="participation-terms-fingerprint"]');
    await shot(page, "participation-fa-1440");
    ok("G09-derived-participation", candidateIds.length === 3 && candidateIds.every((id) => id.startsWith("sample-seller-")) && acceptedText.includes("1") && excludedText.includes("2") && fingerprintText.length > 10 && /دادهٔ نمونه|پاسخ فروشندگان/.test(norm(await page.locator('[data-testid="promotion-preview-participation"]').innerText())),
      `mode="${modeBadge.slice(0, 60)}"; candidates=${JSON.stringify(candidateIds)}; accepted="${acceptedText.slice(0, 70)}"; excluded="${excludedText.slice(0, 70)}"; fingerprint="${fingerprintText.slice(-20)}"; fixtureBadge=${fixtureNoteCount}`);

    // Material change invalidates acceptance
    await nav(page, "rewards");
    const pctRow = page.locator('[data-testid^="benefit-row-"]').filter({ hasText: /تخفیف درصدی/ }).first();
    const pctRowId = (await pctRow.getAttribute("data-testid")).replace("benefit-row-", "");
    await page.click(`[data-testid="benefit-edit-${pctRowId}"]`);
    await page.waitForSelector('[data-testid="benefit-editor-percentage"]');
    await page.fill('[data-testid="benefit-percent-input"]', "20");
    await page.waitForTimeout(200);
    const savedChanged = await saveBenefit(page);
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-participation"]');
    await page.waitForTimeout(400);
    const acceptedAfterChange = await text(page, '[data-testid="participation-accepted"]');
    const changedMarker = await count(page, '[data-testid^="participation-changed-"]');
    const fundingTextAfterChange = norm(await page.locator('[data-testid="participation-lists"]').innerText());
    await shot(page, "participation-terms-changed-fa-1440");
    // re-accept with fresh terms fingerprint
    if (candHealth) { await setResponse(candHealth, "pending"); await setResponse(candHealth, "accepted"); }
    await page.waitForTimeout(350);
    const acceptedRestored = await text(page, '[data-testid="participation-accepted"]');
    const changedMarkerAfter = await count(page, '[data-testid^="participation-changed-"]');
    ok("G09-material-change-invalidates", !savedChanged.blocked && changedMarker >= 1 && acceptedAfterChange.includes("0") && acceptedRestored.includes("1") && changedMarkerAfter === 0 && fundingTextAfterChange.length > 0,
      `saved=${JSON.stringify(savedChanged)}; changedMarker=${changedMarker}; acceptedAfterChange="${acceptedAfterChange.slice(0, 50)}"; acceptedRestored="${acceptedRestored.slice(0, 50)}"; markerAfter=${changedMarkerAfter}`);

    // G08 — gift valuation authority: marketplace when platform funds gift, supplier pending when seller-funded
    await nav(page, "rewards");
    await addBenefit(page, "gift-bundle");
    const giftBundleSelect = page.locator('[data-testid="benefit-gift-bundle-select"]');
    const giftBundleOptions = await giftBundleSelect.locator("option").evaluateAll((nodes) => nodes.map((n) => n.value).filter(Boolean));
    await giftBundleSelect.selectOption(giftBundleOptions[0]);
    await page.waitForTimeout(250);
    const savedGift = await saveBenefit(page);
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-gift-valuation"]');
    const giftRows = await page.locator('[data-testid^="gift-valuation-"]').evaluateAll((nodes) => nodes.map((n) => n.getAttribute("data-testid")).filter((id) => !id.includes("input") && !id.includes("issues") && !id.includes("supplier") && !id.includes("ambiguous")));
    const giftRowId = giftRows[0] || "";
    const authorityPlatform = norm(await page.locator(`[data-testid="${giftRowId}"]`).innerText());
    const giftInput = page.locator('[data-testid^="gift-valuation-input-"]').first();
    const giftInputVisible = (await giftInput.count()) > 0;
    if (giftInputVisible) { await giftInput.fill("50000"); await page.waitForTimeout(250); }
    await shot(page, "gift-valuation-marketplace-fa-1440");
    await page.locator('[data-testid="promotion-preview-funding-default-mode"]').selectOption("seller");
    await page.waitForTimeout(500);
    const authoritySeller = norm(await page.locator(`[data-testid="${giftRowId}"]`).innerText());
    const supplierNoteVisible = (await page.locator('[data-testid^="gift-valuation-supplier-"]').count()) > 0;
    await shot(page, "gift-valuation-supplier-fa-1440");
    await page.locator('[data-testid="promotion-preview-funding-default-mode"]').selectOption("platform");
    await page.waitForTimeout(350);
    if (candHealth) { await setResponse(candHealth, "pending"); await setResponse(candHealth, "accepted"); }
    await page.waitForTimeout(300);
    ok("G08-gift-valuation-authority", !savedGift.blocked && giftRows.length >= 1 && /بازار/.test(authorityPlatform) && giftInputVisible && /تأمین‌کننده/.test(authoritySeller) && supplierNoteVisible,
      `savedGift=${JSON.stringify(savedGift)}; giftRows=${JSON.stringify(giftRows)}; platform="${authorityPlatform.slice(0, 90)}"; seller="${authoritySeller.slice(0, 90)}"; supplierNote=${supplierNoteVisible}`);

    // G09 simulator consequence + scope status card, existing 20 scenarios preserved
    await nav(page, "simulator");
    await page.waitForSelector('[data-testid="promotion-preview-sim-participation"]');
    await page.waitForTimeout(400);
    const simIncluded = await text(page, '[data-testid="sim-participation-included"]');
    const simExcluded = await text(page, '[data-testid="sim-participation-excluded"]');
    const simScope = await text(page, '[data-testid="sim-scope-status"]');
    const scenarioCount = await page.locator('[data-testid="promotion-preview-sim-scenario-select"] option').count();
    await shot(page, "simulator-consequence-fa-1440");
    ok("G09-simulator-consequence", simIncluded.includes("سلامت‌کالا") && simExcluded.includes("بازار سبز") && simExcluded.includes("اسپرت‌لند") && /4/.test(simScope) && /10/.test(simScope) && /3/.test(simScope) && scenarioCount === 20,
      `included="${simIncluded.slice(0, 60)}"; excluded="${simExcluded.slice(0, 60)}"; scope="${simScope.slice(0, 100)}"; scenarios=${scenarioCount}`);

    // save final campaign state in preview memory
    await nav(page, "basic");
    await page.click('[data-testid="promotion-preview-save-draft"]');
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 15000 });
    await ctx.close();

    /* ————— Phase C: legacy read-only pending (G02/G06/G10) ————— */
    {
      const c = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
      const p = await c.newPage();
      p.on("dialog", (d) => void d.accept());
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
      const legacyPredicates = await count(p, '[data-testid="items-legacy-predicates"]');
      const legacyModeButtons = await count(p, '[data-testid="items-mode-all"]');
      await shot(p, "legacy-items-readonly-fa-1440");
      await nav(p, "conditions");
      const legacyRuleNote = await count(p, '[data-testid="promotion-preview-rule-bar"][data-legacy="true"]');
      const legacyItemPredicateNote = await count(p, '[data-testid^="legacy-item-predicate-"]');
      await shot(p, "legacy-conditions-fa-1440");
      await nav(p, "rewards");
      await p.waitForSelector('[data-testid="promotion-benefits-workspace"]');
      const legacyRows = await count(p, '[data-testid^="benefit-row-"]');
      let legacyTargetNote = 0;
      if (legacyRows > 0) {
        const firstId = (await p.locator('[data-testid^="benefit-row-"]').first().getAttribute("data-testid")).replace("benefit-row-", "");
        const editBtn = p.locator(`[data-testid="benefit-edit-${firstId}"]`);
        if (await editBtn.count()) {
          await editBtn.click();
          await p.waitForTimeout(500);
          const targetRadios = await count(p, '[data-testid="promotion-preview-benefit-target"]');
          legacyTargetNote = targetRadios === 0 ? 1 : 0;
          await p.click('[data-testid="benefit-editor-cancel"]').catch(() => undefined);
        }
      }
      ok("G02-legacy-readonly-pending", legacyFlag === "true" && legacyPredicates === 1 && legacyModeButtons === 0 && legacyRuleNote === 1 && legacyItemPredicateNote >= 1 && legacyRows > 0 && legacyTargetNote === 1,
        `legacyFlag=${legacyFlag}; predicates=${legacyPredicates}; modeButtons=${legacyModeButtons}; ruleNote=${legacyRuleNote}; itemPredicateNotes=${legacyItemPredicateNote}; rows=${legacyRows}; noTargetRadios=${legacyTargetNote}`);
      await c.close();
    }

    /* ————— Phase D: locales + responsive + overflow (G11) ————— */
    const locales = [
      { locale: "en", culture: "en-US", dir: "ltr", expected: ["Basic", "Items", "Conditions", "Customers", "Benefits", "Participation & Funding", "Limits", "Simulator"], itemsTitle: "Rule item scope" },
      { locale: "ru", culture: "ru-RU", dir: "ltr", expected: ["Основные сведения", "Товары", "Условия", "Клиенты", "Выгоды", "Участие и финансирование", "Лимиты", "Симулятор"], itemsTitle: "Область товаров правила" },
      { locale: "fa", culture: "fa-IR", dir: "rtl", expected: ["اطلاعات پایه", "کالاها", "شرایط", "مشتریان", "مزایا", "مشارکت و تأمین مالی", "محدودیت‌ها", "شبیه‌ساز"], itemsTitle: "دامنهٔ کالاهای قانون" },
    ];
    const viewports = [{ width: 1440, height: 1000, tag: "1440" }, { width: 768, height: 1000, tag: "768" }, { width: 390, height: 844, tag: "390" }];
    for (const item of locales) {
      for (const vp of viewports) {
        if (item.locale !== "fa" && vp.tag === "768") continue; // full trio on fa; 1440 + 390 on en/ru
        const c = await browser.newContext({ viewport: { width: vp.width, height: vp.height }, locale: item.culture });
        const p = await c.newPage();
        p.on("dialog", (d) => void d.accept());
        watch(p, `${item.locale}${vp.tag}`);
        await openNew(p, item.locale);
        const tabs = await p.locator('[role="tab"]').allInnerTexts();
        const rootDir = await p.locator('[data-testid="promotion-design-preview"]').getAttribute("dir");
        await nav(p, "items");
        await p.waitForSelector('[data-testid="promotion-items-tab"]');
        const titleText = norm(await p.locator('[data-testid="promotion-items-tab"] h2').first().innerText());
        await p.click('[data-testid="items-mode-all"]');
        await p.waitForTimeout(300);
        const counts = [await text(p, '[data-testid="items-count-products"]'), await text(p, '[data-testid="items-count-offers"]'), await text(p, '[data-testid="items-count-sellers"]')].join("/");
        const overflowItems = await p.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, inner: window.innerWidth }));
        await shot(p, `items-${item.locale}-${vp.tag}`);
        let overflowFunding = { scrollWidth: 0, inner: 1 };
        if (vp.tag !== "768") {
          await nav(p, "funding");
          await p.waitForSelector('[data-testid="promotion-preview-participation"]');
          await p.waitForTimeout(300);
          overflowFunding = await p.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, inner: window.innerWidth }));
          await shot(p, `participation-${item.locale}-${vp.tag}`);
        }
        const tabsNormalized = tabs.map((t) => t.trim());
        const pass = JSON.stringify(tabsNormalized) === JSON.stringify(item.expected) && titleText.includes(item.itemsTitle) && rootDir === item.dir && counts === "4/10/3"
          && overflowItems.scrollWidth <= overflowItems.inner + 2 && overflowFunding.scrollWidth <= overflowFunding.inner + 2;
        ok(`G11-${item.locale}-${vp.tag}`, pass,
          `dir=${rootDir}; tabs=${tabsNormalized.join(" | ")}; title="${titleText}"; counts=${counts}; overflowItems=${overflowItems.scrollWidth}/${overflowItems.inner}; overflowFunding=${overflowFunding.scrollWidth}/${overflowFunding.inner}`);
        await c.close();
      }
    }

    /* ————— Phase E: single-store / seller-owned participation modes + owner contexts ————— */
    {
      const c = await browser.newContext({ viewport: { width: 1280, height: 900 }, locale: "en-US" });
      const p = await c.newPage();
      p.on("dialog", (d) => void d.accept());
      watch(p, "single-store");
      await openNew(p, "en", "single-store");
      await nav(p, "funding");
      await p.waitForSelector('[data-testid="promotion-preview-participation"]');
      const implicitText = await text(p, '[data-testid="participation-implicit-status"]');
      await shot(p, "participantsingle-store-en-1440");
      ok("G09-single-store-implicit", /single store/i.test(implicitText) && (await count(p, '[data-testid="participation-deadline"]')) === 0, `text="${implicitText.slice(0, 100)}"`);
      await c.close();
    }
  } catch (error) {
    console.error("SCRIPT ERROR", error && error.stack || error);
    evidence.scriptError = String(error && error.stack || error);
  }
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.payloads = payloads;
  evidence.failed = checks.filter((c) => !c.pass).map((c) => c.id);
  fs.writeFileSync(path.join(out, "evidence", "browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log("SUMMARY passed=" + checks.filter((c) => c.pass).length + " failed=" + checks.filter((c) => !c.pass).length + " consoleErrors=" + consoleErrors.length);
  console.log("FAILED", JSON.stringify(evidence.failed));
  if (consoleErrors.length) console.log("CONSOLE", JSON.stringify(consoleErrors.slice(0, 5)));
  await browser.close();
})();

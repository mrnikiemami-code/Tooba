// TOOBA OWNER-LIMITS-FORM-CLOSURE — one focused owner walkthrough, real Chromium.
// FA desktop main flow + EN/localization sanity + FA mobile layout + RU runtime limitation.
// Design-preview only: asserts real states, no canonical network writes, no production claims.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const outDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/evidence/owner-limits-form-closure");
fs.mkdirSync(outDir, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const requestsLog = [];
const buildId = fs.readFileSync(path.join(root, "src/frontend/.next/BUILD_ID"), "utf8").trim();

const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(JSON.stringify(detail)).slice(0, 1200));
};
const norm = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, (d) => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/[٬,،]/g, "")
  .replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ")
  .replace(/\s+/g, " ").trim();
const text = async (page, sel) => {
  const loc = page.locator(sel);
  if (!(await loc.count())) return "";
  try { return norm(await loc.first().innerText({ timeout: 3000 })); } catch { return ""; }
};
const val = async (page, sel) => {
  const loc = page.locator(sel);
  if (!(await loc.count())) return null;
  return loc.first().inputValue();
};
const visible = async (page, sel) => (await page.locator(sel).count()) > 0 && await page.locator(sel).first().isVisible().catch(() => false);
const count = async (page, sel) => page.locator(sel).count();
const waitSel = (page, sel, timeout = 15000) => page.waitForSelector(sel, { timeout });
const sleep = (page, ms) => page.waitForTimeout(ms);
const hasPersian = (t) => /[\u0600-\u06FF]/.test(String(t ?? ""));
const rawCodeLeak = (t) => /\b(budget-blank|budget-negative|orders-invalid|uses-invalid|order-money-invalid|funder-invalid|countInvalid|invalidLimits|limit-tier|missing|undefined|null)\b/.test(String(t ?? ""));

const SIM_MSG = {
  fa: {
    invalid: "مقادیر نامعتبر محدودیت‌ها را اصلاح کنید.",
    invalidNote: "تا زمانی که مقادیر نامعتبر محدودیت‌ها اصلاح نشوند، شبیه‌سازی اجرا نمی‌شود.",
    moneyTitle: "پول شبیه‌سازی‌شده به تفکیک طرف",
  },
  en: {
    invalid: "Correct the invalid limit values.",
    invalidNote: "Simulation does not run until the invalid limit values are corrected.",
    moneyTitle: "Simulated money by party",
  },
};

/** Simulator Card testids are dropped by the shared Card primitive; identify result cards by rendered localized content. */
async function findSimCard(page, needles) {
  return page.locator('[data-testid="promotion-preview-simulator"] section').evaluateAll(
    (els, needles) => els
      .filter((el) => el.getAttribute("data-testid") !== "promotion-preview-simulator")
      .map((el) => (el.innerText || "").replace(/\r/g, ""))
      .filter((t) => needles.every((needle) => t.includes(needle))),
    needles,
  );
}

function watch(page, label) {
  page.on("dialog", (d) => void d.accept());
  page.on("pageerror", (e) => consoleErrors.push(label + ":pageerror:" + e.message));
  page.on("console", (m) => { if (m.type() === "error") consoleErrors.push(label + ":console:" + m.text().slice(0, 240)); });
  page.on("request", (req) => {
    if (req.method() !== "GET") requestsLog.push({ page: label, method: req.method(), url: req.url() });
  });
}

async function openNew(page, locale = "fa") {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 15000 });
}

async function nav(page, id) {
  await page.click(`[data-testid="promotion-preview-nav-${id}"]`);
  await sleep(page, 300);
}

/** Radios are sr-only; DOM click fires the native React change deterministically. */
async function pickRadio(page, testId) {
  const loc = page.locator(`[data-testid="${testId}"]`);
  await loc.waitFor({ state: "attached", timeout: 10000 });
  await loc.evaluate((el) => el.click());
  await sleep(page, 250);
  return loc.evaluate((el) => el.checked);
}

async function fill(page, sel, value) {
  const loc = page.locator(sel).first();
  await loc.waitFor({ state: "visible", timeout: 10000 });
  await loc.fill(value);
  await sleep(page, 200);
  return loc;
}

async function selectCurrency(page, code = "IRR") {
  await page.waitForFunction(() => {
    const el = document.querySelector('[data-testid="promotion-preview-currency"]');
    return el && !el.disabled && el.getAttribute("aria-busy") !== "true";
  }, null, { timeout: 20000 });
  await page.click('[data-testid="promotion-preview-currency"]');
  await waitSel(page, '[data-testid="promotion-preview-currency-popup"]', 8000);
  const search = page.locator('[data-testid="promotion-preview-currency-search"]');
  if (await search.count()) { await search.fill(code); await sleep(page, 400); }
  const option = page.locator(`[data-testid="promotion-preview-currency-option"][data-value="${code}"]`);
  if (await option.count()) await option.first().click();
  else await page.locator('[data-testid="promotion-preview-currency-option"]').first().click();
  await sleep(page, 300);
  return text(page, '[data-testid="promotion-preview-currency"]');
}

async function setJalali(page, containerId, jalaliText) {
  const input = page.locator(`[data-testid="${containerId}"] input`).first();
  await input.waitFor({ state: "visible", timeout: 10000 });
  await input.fill(jalaliText);
  await input.press("Enter");
  await sleep(page, 400);
  return input.inputValue();
}

async function configureItemsAll(page) {
  await nav(page, "items");
  await waitSel(page, '[data-testid="promotion-items-tab"]', 20000);
  await page.click('[data-testid="items-mode-all"]');
  await sleep(page, 1000);
  return { status: await text(page, '[data-testid="items-status"]'), sellers: await text(page, '[data-testid="items-count-sellers"]') };
}

/** Conditions tab: add the owner cart-lines condition (eq 1) so the draft has a valid non-empty condition group. */
async function configureCartLinesCondition(page) {
  await nav(page, "conditions");
  await waitSel(page, '[data-testid="promotion-preview-condition-builder"]', 15000);
  await sleep(page, 300);
  const trigger = page.locator('[data-testid="promotion-preview-condition-builder"] button[aria-label="نوع شرط"]').first();
  await trigger.waitFor({ state: "visible", timeout: 10000 });
  await trigger.click();
  await sleep(page, 300);
  const option = page.locator('[role="option"]', { hasText: "تعداد ردیف سبد خرید" }).first();
  await option.waitFor({ state: "visible", timeout: 8000 });
  await option.click();
  await waitSel(page, '[data-testid="promotion-owner-condition-cartLines"]', 10000);
  const input = page.locator('[data-testid="promotion-owner-condition-cartLines"] input').first();
  await input.waitFor({ state: "visible", timeout: 8000 });
  await input.fill("1");
  await sleep(page, 300);
  return {
    added: (await count(page, '[data-testid="promotion-owner-condition-cartLines"]')) > 0,
    value: norm(await input.inputValue()),
  };
}

async function rowIds(page, planTestId = "funding-campaign") {
  return page.locator(`[data-testid^="${planTestId}-row-"][data-testid$="-share"]`).evaluateAll(
    (rows, prefix) => rows.map((r) => r.getAttribute("data-testid").replace(new RegExp(`^${prefix}-row-`), "").replace(/-share$/, "")),
    planTestId,
  );
}

async function switchMode(page, mode) {
  const sel = page.locator('[data-testid="funding-campaign-mode"]');
  await sel.waitFor({ state: "visible", timeout: 15000 });
  await sel.selectOption(mode);
  await sleep(page, 250);
  if (await visible(page, '[data-testid="funding-campaign-mode-apply"]')) {
    await page.click('[data-testid="funding-campaign-mode-apply"]');
    await sleep(page, 400);
  }
  return sel.inputValue();
}

const fundingRowOfType = (page, type) => page.locator(`[data-testid^="funding-campaign-row-"][data-testid$="-${type}-share"]`);

async function ensureSharedValid(page) {
  await nav(page, "funding");
  await waitSel(page, '[data-testid="funding-campaign"]', 15000);
  await switchMode(page, "shared");
  let ids = await rowIds(page);
  if (!(await fundingRowOfType(page, "platform").count()) && await visible(page, '[data-testid="funding-campaign-add-platform"]')) {
    await page.click('[data-testid="funding-campaign-add-platform"]'); await sleep(page, 250); ids = await rowIds(page);
  }
  if (!(await fundingRowOfType(page, "seller").count()) && await visible(page, '[data-testid="funding-campaign-add-seller"]')) {
    await page.click('[data-testid="funding-campaign-add-seller"]'); await sleep(page, 250); ids = await rowIds(page);
  }
  const platShare = page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-platform-share"]').first();
  const sellerShare = page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-seller-share"]').first();
  await platShare.fill("50"); await sleep(page, 200);
  await sellerShare.fill("50"); await sleep(page, 300);
  return { ids, total: await text(page, '[data-testid="funding-campaign-total-status"]'), issue: await visible(page, '[data-testid="funding-campaign-total-issue"]') };
}

/** Configures partner-only mode with two named partners 60/40. */
async function configurePartner6040(page) {
  await nav(page, "funding");
  await waitSel(page, '[data-testid="funding-campaign"]', 15000);
  await switchMode(page, "partner");
  let ids = await rowIds(page);
  const first = ids[0];
  if (!first) return { error: "no partner row after switch", ids };
  await page.locator(`[data-testid="funding-campaign-row-${first}-party"]`).selectOption("partner-alpha");
  await page.locator(`[data-testid="funding-campaign-row-${first}-share"]`).fill("60");
  await sleep(page, 250);
  await page.click('[data-testid="funding-campaign-add"]');
  await sleep(page, 300);
  ids = await rowIds(page);
  const second = ids.find((id) => id !== first);
  if (!second) return { error: "no second partner row", ids };
  await page.locator(`[data-testid="funding-campaign-row-${second}-party"]`).selectOption("partner-beta");
  await page.locator(`[data-testid="funding-campaign-row-${second}-share"]`).fill("40");
  await sleep(page, 350);
  return {
    ids,
    total: await text(page, '[data-testid="funding-campaign-total-status"]'),
    issueVisible: await visible(page, '[data-testid="funding-campaign-total-issue"]'),
    roles: await page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-role"]').evaluateAll((els) => els.map((e) => e.textContent.trim())),
  };
}

/** Simulator: accept the sc01 seller response (preview-only) and read actual simulated money. */
async function acceptSellerAndReadMoney(page, sellerId = "seller-1", locale = "fa") {
  const msg = SIM_MSG[locale];
  await nav(page, "simulator");
  await waitSel(page, '[data-testid="promotion-preview-simulator"]', 15000);
  await sleep(page, 500);
  let accepted = "not-attempted";
  const action = page.locator(`[data-testid="sim-response-${sellerId}"]`);
  if (await action.count()) {
    await action.first().click();
    await waitSel(page, '[data-testid="sim-response-accepted"]', 8000);
    await page.click('[data-testid="sim-response-accepted"]');
    await sleep(page, 500);
    accepted = await text(page, '[data-testid="sim-participation-included"]');
  }
  const invalidCards = await findSimCard(page, [msg.invalid, msg.invalidNote]);
  const moneyCards = await findSimCard(page, [msg.moneyTitle]);
  return {
    accepted,
    invalidCard: invalidCards.length > 0,
    invalidText: norm(invalidCards[0] ?? ""),
    actualCard: moneyCards.length > 0,
    actualText: norm(moneyCards[0] ?? ""),
    unavailable: await visible(page, '[data-testid="sim-money-unavailable"]'),
    unreconciled: await visible(page, '[data-testid="sim-money-unreconciled"]'),
    partnerAlpha: await text(page, '[data-testid="sim-money-partner-partner-alpha"]'),
    partnerBeta: await text(page, '[data-testid="sim-money-partner-partner-beta"]'),
    platformRow: await visible(page, '[data-testid="sim-money-platform"]'),
    sellerRow: await visible(page, '[data-testid="sim-money-seller"]'),
  };
}

async function main() {
  const browser = await chromium.launch();
  const report = { buildId, base, startedAt: new Date().toISOString(), checks: [], nonGetRequests: requestsLog };

  /* ——————————————— A. FA desktop 1440 — full owner walkthrough ——————————————— */
  const faCtx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  const page = await faCtx.newPage();
  watch(page, "fa-1440");
  try {
    await openNew(page, "fa");
    const nameFa = "کمپین بستن محدودیت‌ها";

    // Basic: name, validity spanning PREVIEW_NOW_ISO (2026-11-30), currency.
    await fill(page, '[data-testid="promotion-preview-names"] input', nameFa);
    const startVal = await setJalali(page, "preview-start", "1405/09/01");
    const endVal = await setJalali(page, "preview-end", "1405/12/29");
    ok("fa basic: validity dates set via Jalali inputs", Boolean(startVal && endVal), { startVal, endVal });
    const currencyText = await selectCurrency(page, "IRR");
    ok("fa basic: currency IRR selected", /IRR/.test(currencyText), currencyText);

    // Items: real all-scope resolution.
    const items = await configureItemsAll(page);
    ok("fa items: all-scope resolves (status/sellers read)", Boolean(items.status) || Boolean(items.sellers), items);

    // Rewards: amount-basis tiered benefit 10% for 1..100,000,000.
    await nav(page, "rewards");
    await waitSel(page, '[data-testid="promotion-benefits-workspace"]', 15000);
    await page.click('[data-testid="benefit-add"]');
    await waitSel(page, '[data-testid="benefit-catalog"]', 15000);
    await page.click('[data-testid="benefit-catalog-tiered"]');
    await waitSel(page, '[data-testid="benefit-editor-body"]', 15000);
    await waitSel(page, '[data-testid="tier-basis-amount"]', 10000);
    await pickRadio(page, "tier-basis-amount");
    await waitSel(page, '[data-testid="tier-basis-confirm"]', 8000);
    await page.click('[data-testid="tier-basis-confirm"]');
    await waitSel(page, '[data-testid="tier-from-input"]', 10000);
    await fill(page, '[data-testid="tier-from-input"]', "1");
    await fill(page, '[data-testid="tier-to-input"]', "100000000");
    await fill(page, '[data-testid="tier-percent-input"]', "10");
    await page.click('[data-testid="tier-finish-edit"]');
    await sleep(page, 400);
    const tierLocalError = await text(page, '[data-testid="tier-local-error"]');
    ok("fa rewards: tier editor accepted amount-basis tier", !tierLocalError, tierLocalError || "no local error");
    await page.click('[data-testid="benefit-editor-save"]');
    await sleep(page, 500);
    const blockedText = await text(page, '[data-testid="benefit-save-blocked"]');
    ok("fa rewards: tiered benefit saved into the reward list", (await count(page, '[data-testid^="benefit-row-"]')) > 0, blockedText || "benefit row present");

    // Conditions: cart-lines eq 1 so the draft condition group is valid and publishable.
    const condition = await configureCartLinesCondition(page);
    ok("fa conditions: cart-lines condition eq 1 added", condition.added && condition.value === "1", condition);

    // Funding: shared platform 50 / seller 50.
    const shared = await ensureSharedValid(page);
    ok("fa funding: shared platform 50 / seller 50 valid at 100%", shared.total.includes("100") && !shared.issue, shared);

    // Limits: fresh draft blocks save with localized message; simulator blocks.
    await nav(page, "limits");
    await waitSel(page, '[data-testid="promotion-preview-limits"]', 15000);
    const freshBudgetLimited = await page.locator('[data-testid="promotion-preview-limits-budget-mode-limited"]').evaluate((el) => el.checked);
    const freshBudgetVal = await val(page, '[data-testid="promotion-preview-limits-budget-input"]');
    const freshRemaining = await text(page, '[data-testid="promotion-preview-limits-budget-remaining"]');
    ok("fa limits: blank limited budget shown as blank (not zero)", freshBudgetLimited && freshBudgetVal === "" && freshRemaining.includes("بودجه"), { freshBudgetLimited, freshBudgetVal, freshRemaining });
    await page.click('[data-testid="promotion-preview-save-draft"]');
    await sleep(page, 250);
    const freshSaveNotice = await text(page, '[data-testid="promotion-preview-notice"]');
    const freshSaveBlocked = (await visible(page, '[data-testid="promotion-preview-workspace"]')) && /بودجه/.test(freshSaveNotice) && hasPersian(freshSaveNotice) && !rawCodeLeak(freshSaveNotice);
    ok("fa limits: blank limited budget blocks save with localized actionable text", freshSaveBlocked, freshSaveNotice);

    // Unlimited budget clears the blank-budget issue.
    const unlimitedChecked = await pickRadio(page, "promotion-preview-limits-budget-mode-unlimited");
    const budgetInputGone = !(await visible(page, '[data-testid="promotion-preview-limits-budget-input"]'));
    ok("fa limits: unlimited budget hides amount and clears banner", unlimitedChecked && budgetInputGone && !(await visible(page, '[data-testid="promotion-preview-limits-errors"]')), { unlimitedChecked, budgetInputGone });

    // Invalid count: visible field error + banner; persists across tab switch and blocks simulator/save/review.
    await fill(page, '[data-testid="promotion-preview-limits-max-orders"]', "abc");
    const maxOrdersInvalid = await page.locator('[data-testid="promotion-preview-limits-max-orders"]').getAttribute("aria-invalid");
    const countError = await text(page, '[data-testid="promotion-preview-limits-max-orders"] ~ p');
    const bannerInvalid = await text(page, '[data-testid="promotion-preview-limits-errors"]');
    ok("fa limits: malformed count shows field error + localized banner", maxOrdersInvalid === "true" && countError.includes("عدد صحیح نامنفی") && bannerInvalid.includes(norm(SIM_MSG.fa.invalid)), { maxOrdersInvalid, countError, bannerInvalid });

    const simBlocked = await (async () => {
      await nav(page, "simulator");
      await waitSel(page, '[data-testid="promotion-preview-simulator"]', 15000);
      await sleep(page, 400);
      const invalidCards = await findSimCard(page, [SIM_MSG.fa.invalid, SIM_MSG.fa.invalidNote]);
      const moneyCards = await findSimCard(page, [SIM_MSG.fa.moneyTitle]);
      return {
        invalidCard: invalidCards.length > 0,
        invalidText: norm(invalidCards[0] ?? ""),
        actualCard: moneyCards.length > 0,
      };
    })();
    ok("fa simulator: invalid limits block live simulation (no actual money)", simBlocked.invalidCard && simBlocked.invalidText.includes("مقادیر نامعتبر") && !simBlocked.actualCard, simBlocked);

    await nav(page, "limits");
    const persistedVal = await val(page, '[data-testid="promotion-preview-limits-max-orders"]');
    const persistedBanner = await visible(page, '[data-testid="promotion-preview-limits-errors"]');
    ok("fa limits: invalid count persists after tab switch", persistedVal === "abc" && persistedBanner, { persistedVal, persistedBanner });

    await page.click('[data-testid="promotion-preview-save-draft"]');
    await sleep(page, 250);
    const blockedSaveNotice = await text(page, '[data-testid="promotion-preview-notice"]');
    const saveStillWorkspace = await visible(page, '[data-testid="promotion-preview-workspace"]');
    ok("fa limits: save blocked while count invalid", saveStillWorkspace && blockedSaveNotice.includes(norm(SIM_MSG.fa.invalid)) && !rawCodeLeak(blockedSaveNotice), blockedSaveNotice);

    await page.click('[data-testid="promotion-preview-review"]');
    await sleep(page, 300);
    const blockedReviewNotice = await text(page, '[data-testid="promotion-preview-notice"]');
    ok("fa limits: review blocked while count invalid", blockedReviewNotice.includes(norm(SIM_MSG.fa.invalid)) && !rawCodeLeak(blockedReviewNotice), blockedReviewNotice);
    await nav(page, "limits");
    ok("fa limits: review switch did not drop invalid state", (await val(page, '[data-testid="promotion-preview-limits-max-orders"]')) === "abc" && (await visible(page, '[data-testid="promotion-preview-limits-errors"]')), await val(page, '[data-testid="promotion-preview-limits-max-orders"]'));

    // Order money cap: malformed blocks, valid clears; count accepts Persian digits.
    await fill(page, '[data-testid="promotion-preview-limits-order-money"]', "abc");
    const orderMoneyInvalid = await page.locator('[data-testid="promotion-preview-limits-order-money"]').getAttribute("aria-invalid");
    ok("fa limits: malformed order-money cap blocks with banner", orderMoneyInvalid === "true" && (await visible(page, '[data-testid="promotion-preview-limits-errors"]')), { orderMoneyInvalid });
    await fill(page, '[data-testid="promotion-preview-limits-order-money"]', "50000");
    const orderMoneyFixed = await page.locator('[data-testid="promotion-preview-limits-order-money"]').getAttribute("aria-invalid");
    const bannerStillDueCount = await visible(page, '[data-testid="promotion-preview-limits-errors"]');
    ok("fa limits: correcting order-money clears its field error; count error remains", orderMoneyFixed !== "true" && bannerStillDueCount, { orderMoneyFixed, bannerStillDueCount });

    await fill(page, '[data-testid="promotion-preview-limits-max-orders"]', "۲");
    await sleep(page, 250);
    const maxOrdersFixed = await page.locator('[data-testid="promotion-preview-limits-max-orders"]').getAttribute("aria-invalid");
    const maxOrdersNorm = norm(await val(page, '[data-testid="promotion-preview-limits-max-orders"]'));
    ok("fa limits: Persian digit count accepted and clears all banners", maxOrdersFixed !== "true" && maxOrdersNorm === "2" && !(await visible(page, '[data-testid="promotion-preview-limits-errors"]')), { maxOrdersFixed, maxOrdersNorm });

    // Customer period: max-uses reveals period selector; daily shows 2-day example; fails closed without facts.
    const periodBefore = await visible(page, '[data-testid="promotion-preview-limits-customer-period"]');
    await fill(page, '[data-testid="promotion-preview-limits-max-uses"]', "3");
    const periodShown = await visible(page, '[data-testid="promotion-preview-limits-customer-period"]');
    const dayChecked = await pickRadio(page, "promotion-preview-limits-customer-period-day");
    const periodHelp = await text(page, '[data-testid="promotion-preview-limits-period-help"]');
    ok("fa limits: daily period shows the day-2 example in help", !periodBefore && periodShown && dayChecked && periodHelp.includes("روز دوم"), { periodBefore, periodShown, dayChecked, periodHelp });

    const daySim = await acceptSellerAndReadMoney(page, "seller-1");
    ok("fa simulator: period-bucketed limit fails closed with accepted seller (no fabricated period fact)",
      daySim.accepted !== "not-attempted" && daySim.accepted.length > 0 && !/—\s*$/.test(daySim.accepted) && daySim.actualCard && daySim.unavailable && norm(daySim.actualText).includes("0") && !daySim.invalidCard,
      daySim);

    // Clear max-uses: period controls disappear.
    await nav(page, "limits");
    await fill(page, '[data-testid="promotion-preview-limits-max-uses"]', "");
    await sleep(page, 250);
    ok("fa limits: clearing max-uses removes period selector/help", !(await visible(page, '[data-testid="promotion-preview-limits-customer-period"]')) && !(await visible(page, '[data-testid="promotion-preview-limits-period-help"]')), {
      maxUsesVal: await val(page, '[data-testid="promotion-preview-limits-max-uses"]'),
    });

    // Tier cap: malformed blocks, 50,000 clears.
    const tierCapSel = 'input[data-testid^="limit-tier-"]';
    const tierCapCount = await count(page, tierCapSel);
    await fill(page, tierCapSel, "abc");
    const tierCapInvalid = await page.locator(tierCapSel).first().getAttribute("aria-invalid");
    ok("fa limits: malformed tier cap blocks with banner", tierCapCount > 0 && tierCapInvalid === "true" && (await visible(page, '[data-testid="promotion-preview-limits-errors"]')), { tierCapCount, tierCapInvalid });
    await fill(page, tierCapSel, "50000");
    await sleep(page, 250);
    const tierCapValid = await page.locator(tierCapSel).first().getAttribute("aria-invalid");
    ok("fa limits: tier cap 50,000 accepted and clears banner", tierCapValid !== "true" && !(await visible(page, '[data-testid="promotion-preview-limits-errors"]')), { tierCapValid, tierCapValue: await val(page, tierCapSel) });

    // Seller exception modal: malformed value persists after close; correction clears.
    await page.click('[data-testid="promotion-preview-limits-seller-exceptions"]');
    await waitSel(page, '[data-testid="limit-seller-exceptions"]', 10000);
    const setCapBtn = page.locator('[data-testid="limit-seller-exceptions"] button', { hasText: "تعیین سقف" });
    let rosterReady = true;
    try { await setCapBtn.first().waitFor({ state: "visible", timeout: 20000 }); } catch { rosterReady = false; }
    ok("fa funder modal: real seller roster renders set-cap action", rosterReady, { setCapButtons: rosterReady ? await setCapBtn.count() : 0 });
    if (rosterReady) {
      await setCapBtn.first().click();
      await waitSel(page, '[data-testid^="limit-exception-"]', 8000);
      const excSel = '[data-testid^="limit-exception-"]';
      const excTestId = await page.locator(excSel).first().evaluate((el) => el.getAttribute("data-testid"));
      await fill(page, excSel, "abc");
      const excInvalid = await page.locator(excSel).first().getAttribute("aria-invalid");
      await page.click('[data-testid="limit-seller-exceptions-close"]');
      await sleep(page, 300);
      const modalClosed = !(await visible(page, '[data-testid="limit-seller-exceptions"]'));
      const bannerAfterClose = await visible(page, '[data-testid="promotion-preview-limits-errors"]');
      ok("fa funder modal: invalid seller exception persists as blocking banner after close", excInvalid === "true" && modalClosed && bannerAfterClose, { excTestId, excInvalid, modalClosed, bannerAfterClose });

      // Reopen and click the same row's set-cap button: raw "abc" stays visible, then fix to 100000.
      await page.click('[data-testid="promotion-preview-limits-seller-exceptions"]');
      await waitSel(page, '[data-testid="limit-seller-exceptions"]', 10000);
      await setCapBtn.first().waitFor({ state: "visible", timeout: 20000 });
      let reopenedRaw = null;
      for (let i = 0; i < Math.min(5, await setCapBtn.count()); i += 1) {
        await setCapBtn.nth(i).click();
        await sleep(page, 300);
        if (await page.locator(excSel).count()) {
          const v = await page.locator(excSel).first().inputValue();
          if (v === "abc") { reopenedRaw = v; break; }
          // Wrong row: leave editing via reset if present, otherwise continue next row.
          const reset = page.locator('[data-testid="limit-seller-exceptions"] button', { hasText: "بازگشت به پیش‌فرض" });
          if (await reset.count()) { await reset.first().click(); await sleep(page, 200); }
        }
      }
      ok("fa funder modal: reopening keeps raw invalid text visible for correction", reopenedRaw === "abc", { reopenedRaw });
      await fill(page, excSel, "100000");
      await sleep(page, 300);
      const excFixed = await page.locator(excSel).first().getAttribute("aria-invalid");
      await page.click('[data-testid="limit-seller-exceptions-close"]');
      await sleep(page, 300);
      const bannerAfterFix = await visible(page, '[data-testid="promotion-preview-limits-errors"]');
      ok("fa funder modal: valid seller exception 100,000 clears blocking banner", excFixed !== "true" && !bannerAfterFix, { excFixed, bannerAfterFix, value: await val(page, excSel) });
    }

    // Partner-only funding 60/40: two unique partners, 100%, no platform/seller rows; Limits funder rows follow.
    const partner = await configurePartner6040(page);
    ok("fa funding: partner-only 60/40 valid, unique partners, exact 100%", !partner.error && partner.total.includes("100") && !partner.issueVisible && partner.roles.length === 2, partner);
    await nav(page, "limits");
    await waitSel(page, '[data-testid="promotion-preview-limits"]', 15000);
    const funderRows = await count(page, '[data-testid="promotion-preview-limits-funders"] tbody tr');
    const funderText = await text(page, '[data-testid="promotion-preview-limits-funders"]');
    ok("fa limits: funder section shows the two named partner funders 60/40 (no seller/platform rows)",
      funderRows === 2 && /شریک آلفا/.test(funderText) && /شریک بتا/.test(funderText) && !/فروشنده|پلتفرم/.test(funderText),
      { funderRows, funderText: funderText.slice(0, 300) });

    // Final simulator: re-accept seller after material changes; live actual money is capped 50,000 split 60/40.
    const finalSim = await acceptSellerAndReadMoney(page, "seller-1");
    const actual = norm(finalSim.actualText);
    ok("fa simulator: live canonical money capped at 50,000 IRR (not the static 400,000 sample)",
      finalSim.actualCard && !finalSim.invalidCard && !finalSim.unavailable && actual.includes("50000") && !actual.includes("400000"), finalSim);
    ok("fa simulator: partner attribution 60/40 shows 30,000 and 20,000 with no platform/seller rows",
      norm(finalSim.partnerAlpha).includes("30000") && norm(finalSim.partnerAlpha).includes("60") && norm(finalSim.partnerBeta).includes("20000") && norm(finalSim.partnerBeta).includes("40") && !finalSim.platformRow && !finalSim.sellerRow,
      { alpha: finalSim.partnerAlpha, beta: finalSim.partnerBeta, platformRow: finalSim.platformRow, sellerRow: finalSim.sellerRow });

    // Save draft -> notice -> reopen from campaign list -> values persist.
    await page.click('[data-testid="promotion-preview-save-draft"]');
    await sleep(page, 500);
    const saveNotice = await text(page, '[data-testid="promotion-preview-notice"]');
    const listVisible = await visible(page, '[data-testid="promotion-preview-campaigns"]');
    ok("fa save: valid draft saved to preview memory with notice", listVisible && saveNotice.includes("حافظه") && !rawCodeLeak(saveNotice), saveNotice);
    if (listVisible) {
      const search = page.locator('[data-app-grid-search]').first();
      await search.fill(nameFa);
      await search.press("Enter");
      await sleep(page, 600);
      const editBtn = page.locator('[data-testid^="promotion-preview-select-"]:not([disabled])').first();
      const editCount = await page.locator('[data-testid^="promotion-preview-select-"]:not([disabled])').count();
      if (editCount > 0) {
        const editId = await editBtn.getAttribute("data-testid");
        await editBtn.click();
        await waitSel(page, '[data-testid="promotion-preview-workspace"]', 15000);
        await nav(page, "limits");
        await waitSel(page, '[data-testid="promotion-preview-limits"]', 15000);
        const reopenedUnlimited = await page.locator('[data-testid="promotion-preview-limits-budget-mode-unlimited"]').evaluate((el) => el.checked);
        const reopenedMaxOrders = norm(await val(page, '[data-testid="promotion-preview-limits-max-orders"]'));
        const reopenedOrderMoney = norm(await val(page, '[data-testid="promotion-preview-limits-order-money"]'));
        const reopenedTierCap = norm(await val(page, tierCapSel));
        const reopenedMaxUses = await val(page, '[data-testid="promotion-preview-limits-max-uses"]');
        ok("fa reopen: limits values persisted (unlimited budget, max-orders 2, order-money 50000, tier cap 50000, no max-uses)",
          reopenedUnlimited && reopenedMaxOrders === "2" && reopenedOrderMoney === "50000" && reopenedTierCap === "50000" && reopenedMaxUses === "",
          { editId, reopenedUnlimited, reopenedMaxOrders, reopenedOrderMoney, reopenedTierCap, reopenedMaxUses });
        await nav(page, "funding");
        await waitSel(page, '[data-testid="funding-campaign"]', 15000);
        const reopenedMode = await page.locator('[data-testid="funding-campaign-mode"]').inputValue();
        const reopenedIds = await rowIds(page);
        const reopenedShares = [];
        for (const id of reopenedIds) {
          reopenedShares.push({
            id,
            party: await page.locator(`[data-testid="funding-campaign-row-${id}-party"]`).inputValue().catch(() => null),
            share: norm(await val(page, `[data-testid="funding-campaign-row-${id}-share"]`)),
          });
        }
        const hasAlpha = reopenedShares.some((r) => r.party === "partner-alpha" && r.share === "60");
        const hasBeta = reopenedShares.some((r) => r.party === "partner-beta" && r.share === "40");
        ok("fa reopen: partner-only 60/40 funding persisted", reopenedMode === "partner" && reopenedShares.length === 2 && hasAlpha && hasBeta, { reopenedMode, reopenedShares });
      } else {
        ok("fa reopen: saved draft found on filtered campaign list", false, { editCount });
      }
    }
  } catch (error) {
    ok("fa-1440 walkthrough completed without exception", false, String(error && error.stack || error).slice(0, 1200));
  }
  await faCtx.close();

  /* ——————————————— B. EN localization sanity 1280 ——————————————— */
  const enCtx = await browser.newContext({ viewport: { width: 1280, height: 800 }, locale: "en-US" });
  const enPage = await enCtx.newPage();
  watch(enPage, "en-1280");
  try {
    await openNew(enPage, "en");
    await nav(enPage, "limits");
    await waitSel(enPage, '[data-testid="promotion-preview-limits"]', 15000);
    const enLimitsText = await text(enPage, '[data-testid="promotion-preview-limits"]');
    ok("en limits: English surface without Persian leakage", enLimitsText.includes("Budget") && !hasPersian(enLimitsText), enLimitsText.slice(0, 300));
    const enRemaining = await text(enPage, '[data-testid="promotion-preview-limits-budget-remaining"]');
    ok("en limits: blank limited budget is not zero", enRemaining.includes("valid amount"), enRemaining);
    await pickRadio(enPage, "promotion-preview-limits-budget-mode-unlimited");
    await fill(enPage, '[data-testid="promotion-preview-limits-max-orders"]', "abc");
    const enFieldError = await text(enPage, '[data-testid="promotion-preview-limits-max-orders"] ~ p');
    const enBanner = await text(enPage, '[data-testid="promotion-preview-limits-errors"]');
    ok("en limits: malformed count shows localized English field error + banner", enFieldError.includes("non-negative whole number") && enBanner.includes("Correct the invalid limit values") && !rawCodeLeak(enFieldError + " " + enBanner), { enFieldError, enBanner });
    await fill(enPage, '[data-testid="promotion-preview-limits-max-uses"]', "2");
    await pickRadio(enPage, "promotion-preview-limits-customer-period-day");
    const enHelp = await text(enPage, '[data-testid="promotion-preview-limits-period-help"]');
    ok("en limits: day-period help shows the day-2 example", enHelp.includes("day 2"), enHelp);
    await nav(enPage, "simulator");
    await waitSel(enPage, '[data-testid="promotion-preview-simulator"]', 15000);
    await sleep(enPage, 400);
    const enInvalidCards = await findSimCard(enPage, [SIM_MSG.en.invalid, SIM_MSG.en.invalidNote]);
    const enInvalidCard = norm(enInvalidCards[0] ?? "");
    const enMoneyCards = await findSimCard(enPage, [SIM_MSG.en.moneyTitle]);
    ok("en simulator: invalid limits card English, no raw issue codes, no actual money",
      enInvalidCards.length > 0 && enInvalidCard.includes("Correct the invalid limit values") && !rawCodeLeak(enInvalidCard) && enMoneyCards.length === 0,
      { card: enInvalidCard, moneyCards: enMoneyCards.length });
    const enOverflow = await enPage.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
    ok("en layout: no horizontal overflow at 1280", enOverflow <= 1, { overflowPx: enOverflow });
  } catch (error) {
    ok("en-1280 sanity completed without exception", false, String(error && error.stack || error).slice(0, 1200));
  }
  await enCtx.close();

  /* ——————————————— C. FA mobile 390 ——————————————— */
  const mobCtx = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: "fa-IR", isMobile: true, hasTouch: true });
  const mobPage = await mobCtx.newPage();
  watch(mobPage, "fa-390");
  try {
    await openNew(mobPage, "fa");
    await nav(mobPage, "limits");
    await waitSel(mobPage, '[data-testid="promotion-preview-limits"]', 15000);
    const mobOverflow = async () => mobPage.evaluate(() => ({
      doc: document.documentElement.scrollWidth - window.innerWidth,
      limits: (() => { const el = document.querySelector('[data-testid="promotion-preview-limits"]'); return el ? el.scrollWidth - el.clientWidth : null; })(),
    }));
    const m0 = await mobOverflow();
    const sections = {
      budget: await visible(mobPage, '[data-testid="promotion-preview-limits-budget-section"]'),
      general: await visible(mobPage, '[data-testid="promotion-preview-limits-general-section"]'),
      benefit: await visible(mobPage, '[data-testid="promotion-preview-limits-benefit-section"]'),
      funder: await visible(mobPage, '[data-testid="promotion-preview-limits-funder-section"]'),
    };
    ok("fa mobile: four sections render with no horizontal overflow", Object.values(sections).every(Boolean) && m0.doc <= 1 && (m0.limits === null || m0.limits <= 1), { sections, ...m0 });
    await pickRadio(mobPage, "promotion-preview-limits-budget-mode-unlimited");
    await fill(mobPage, '[data-testid="promotion-preview-limits-max-orders"]', "abc");
    await sleep(mobPage, 250);
    const m1 = await mobOverflow();
    ok("fa mobile: invalid count error/banner visible without overflow", (await visible(mobPage, '[data-testid="promotion-preview-limits-errors"]')) && m1.doc <= 1 && (m1.limits === null || m1.limits <= 1), m1);
    await nav(mobPage, "simulator");
    await waitSel(mobPage, '[data-testid="promotion-preview-simulator"]', 15000);
    await sleep(mobPage, 400);
    const m2 = await mobOverflow();
    const mobInvalidCards = await findSimCard(mobPage, [SIM_MSG.fa.invalid, SIM_MSG.fa.invalidNote]);
    const mobMoneyCards = await findSimCard(mobPage, [SIM_MSG.fa.moneyTitle]);
    ok("fa mobile: simulator shows limits-invalid block without overflow", mobInvalidCards.length > 0 && mobMoneyCards.length === 0 && m2.doc <= 1, { ...m2, invalidCard: mobInvalidCards.length > 0, moneyCard: mobMoneyCards.length > 0 });
  } catch (error) {
    ok("fa-390 mobile completed without exception", false, String(error && error.stack || error).slice(0, 1200));
  }
  await mobCtx.close();

  /* ——————————————— D. RU runtime limitation (read-only, no registry mutation) ——————————————— */
  const ruCtx = await browser.newContext({ viewport: { width: 1280, height: 800 }, locale: "ru-RU" });
  const ruPage = await ruCtx.newPage();
  watch(ruPage, "ru-limitation");
  try {
    await ruPage.goto(`${base}/ru/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
    await sleep(ruPage, 500);
    const finalUrl = ruPage.url();
    ok("ru runtime limitation: /ru route redirects to fa (registry only fa-IR/en-US); recorded, no registry mutation",
      /\/fa\/admin\/promotions\/design-preview/.test(finalUrl), { finalUrl });
  } catch (error) {
    ok("ru runtime limitation check completed without exception", false, String(error && error.stack || error).slice(0, 800));
  }
  await ruCtx.close();

  await browser.close();

  /* ——————————————— E. Network write audit ——————————————— */
  const mutationLike = requestsLog.filter((r) => /\/(commands?|mutate|mutation|save|create|update|delete|activate|publish|send|respond|accept|decline|apply|convert)\b/i.test(new URL(r.url).pathname));
  ok("network: no canonical write requests observed during the walkthrough", mutationLike.length === 0, { nonGetCount: requestsLog.length, mutationLike });
  const unexpectedNonGet = requestsLog.filter((r) => !["POST"].includes(r.method));
  ok("network: only read-only POST query endpoints (if any) or GET requests", unexpectedNonGet.length === 0, { unexpectedNonGet, distinct: [...new Set(requestsLog.map((r) => r.method + " " + new URL(r.url).pathname))] });

  const failed = checks.filter((c) => !c.pass);
  report.checks = checks;
  report.nonGetRequests = requestsLog;
  report.consoleErrors = consoleErrors;
  report.finishedAt = new Date().toISOString();
  report.summary = { total: checks.length, passed: checks.length - failed.length, failed: failed.length, consoleErrors: consoleErrors.length };
  report.pass = failed.length === 0 && consoleErrors.length === 0;
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(report, null, 2));
  fs.writeFileSync(path.join(outDir, "browser-run.log"), checks.map((c) => `${c.pass ? "PASS" : "FAIL"} ${c.id} — ${JSON.stringify(c.detail)}`).join("\n") + "\n");
  console.log(`SUMMARY total=${report.summary.total} passed=${report.summary.passed} failed=${report.summary.failed} consoleErrors=${consoleErrors.length}`);
  if (consoleErrors.length) console.log("CONSOLE ERRORS:\\n" + consoleErrors.join("\\n"));
  process.exit(report.pass ? 0 : 1);
}

main().catch((error) => { console.error("FATAL", error); process.exit(2); });

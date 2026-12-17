// TOOBA-S11-A — next purchase (future purchase) credit final browser acceptance.
// Real Chromium against the rebuilt Next server: FA/EN/RU desktop 1440 + FA mobile 390,
// invalid input rejection, mode switching, save/reopen, legacy preservation/repair, prior benefit regressions.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const taskDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR");
const outDir = path.join(taskDir, "evidence/next-purchase-credit-final");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => { checks.push({ id, pass: Boolean(pass), detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(detail).slice(0, 1000)); };
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/[ً-ٟ]/g, "")
  .replace(/٫/g, ".").replace(/[٬,]/g, "")
  .replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const rawText = async (loc) => String(await loc.innerText()).replace(/\u00a0/g, " ").trim();

function watch(page, label) {
  page.on("dialog", d => void d.accept());
  page.on("pageerror", e => consoleErrors.push(label + ":pageerror:" + e.message));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push(label + ":console:" + m.text().slice(0, 200)); });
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
async function selectIrr(page) {
  const cur = page.locator('[data-testid="promotion-preview-currency"]');
  if (await cur.count()) {
    await cur.click();
    await page.waitForSelector('[data-testid="promotion-preview-currency-popup"]');
    const irr = page.locator('[data-testid="promotion-preview-currency-option"][data-value="IRR"]').first();
    await ((await irr.count()) ? irr : page.locator('[data-testid="promotion-preview-currency-option"]').first()).click();
    await page.waitForTimeout(250);
  }
}
async function openCatalog(page) {
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  if (!(await page.locator('[data-testid="benefit-catalog"]').count())) {
    const cancel = page.locator('[data-testid="benefit-editor-cancel"]');
    if (await cancel.count()) { await cancel.click(); await page.waitForTimeout(250); }
    const add = page.locator('[data-testid="benefit-add"], [data-testid="benefit-empty"] [data-testid="benefit-add"]').first();
    await add.click();
  }
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.waitForTimeout(200);
}
async function openCashback(page) {
  await openCatalog(page);
  await page.click('[data-testid="benefit-catalog-cashback"]');
  await page.waitForSelector('[data-testid="benefit-editor-cashback"]');
  await page.waitForSelector('[data-testid="promotion-preview-cashback"]');
  await page.waitForTimeout(220);
}
async function clickSave(page) { await page.click('[data-testid="benefit-editor-save"]'); await page.waitForTimeout(300); }
async function blocked(page) {
  const el = page.locator('[data-testid="benefit-save-blocked"]');
  await el.waitFor({ state: "visible", timeout: 8000 });
  return norm(await el.innerText());
}
async function closeBlocked(page) {
  await page.keyboard.press("Escape");
  await page.waitForTimeout(250);
  if (await page.locator('[data-testid="benefit-save-blocked"]').count()) {
    const btn = page.locator('[data-testid="benefit-save-blocked"] button').first();
    if (await btn.count()) await btn.click();
    await page.waitForTimeout(220);
  }
}
const wrap = (page) => page.locator('[data-testid="promotion-preview-cashback"]');
const input = (page, suffix) => page.locator(`input[data-testid$="${suffix}"]`);
async function inputState(page, suffix) {
  const el = input(page, suffix);
  return {
    count: await el.count(),
    value: (await el.count()) ? await el.inputValue() : null,
    normalized: (await el.count()) ? norm(await el.inputValue()) : null,
    ariaInvalid: (await el.count()) ? (await el.getAttribute("aria-invalid")) === "true" : null,
    inputmode: (await el.count()) ? await el.getAttribute("inputmode") : null,
  };
}
async function fillInput(page, suffix, text) {
  const el = input(page, suffix);
  await el.click();
  await el.fill(text);
  await page.waitForTimeout(260);
}
async function clickSegment(page, suffix) {
  await page.locator(`label:has(input[data-testid$="${suffix}"])`).click();
  await page.waitForTimeout(260);
}

(async () => {
  const browser = await chromium.launch({ headless: true });
  try {
    // ================= FA desktop 1440 — full editor / invalid / save / reopen =================
    const faCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const fa = await faCtx.newPage(); watch(fa, "fa");
    await openNew(fa, "fa");
    await openCashback(fa);
    const w = wrap(fa);
    await shot(fa, "fa-01-cashback-default");

    const radGroups = await w.locator('[role="radiogroup"]').count();
    const selectsInitial = await w.locator("select").count();
    const modePct = await input(fa, "-cb-mode-percentage").isChecked();
    const modeAmt = await input(fa, "-cb-mode-amount").isChecked();
    const expThirty = await input(fa, "-cb-expiry-thirty").isChecked();
    const expUnlimited = await input(fa, "-cb-expiry-unlimited").isChecked();
    const expCustom = await input(fa, "-cb-expiry-custom").isChecked();
    const initialPct = await inputState(fa, "-cb-pct");
    const initialCap = await inputState(fa, "-cb-cap");
    const initialAmount = await inputState(fa, "-cb-amount");
    const initialDays = await inputState(fa, "-cb-days");
    const suffixPct = w.locator('input[data-testid$="-cb-pct"] + span');
    const suffixCap = w.locator('input[data-testid$="-cb-cap"] + span');
    const pctSuffixText = (await suffixPct.count()) ? (await suffixPct.innerText()).trim() : "";
    const pctSuffixTitle = (await suffixPct.count()) ? await suffixPct.getAttribute("title") : null;
    const capSuffixText = (await suffixCap.count()) ? (await suffixCap.innerText()).trim() : "";
    const policyNotes = w.locator('p[role="note"]');
    const policyText = await rawText(policyNotes);
    const legends = (await w.locator("legend").allInnerTexts()).map(t => t.trim());
    const dialogTitle = await rawText(fa.locator('[data-testid="benefit-dialog"] h3'));
    const repeatCount = await fa.locator('[data-testid="promotion-preview-repeat"]').count();
    const extraCatalogCards = await fa.locator('[data-testid="benefit-inline-workspace"] [data-testid="benefit-catalog"]').count();
    ok("fa.default.two_radiogroups_no_selects", radGroups === 2 && selectsInitial === 0,
      { radGroups, selectsInitial });
    ok("fa.default.percentage_thirty_preselect", modePct && !modeAmt && expThirty && !expUnlimited && !expCustom,
      { modePct, modeAmt, expThirty, expUnlimited, expCustom });
    ok("fa.default.percentage_fields_only_cap_optional", initialPct.count === 1 && initialPct.normalized === "0" && !initialPct.ariaInvalid
      && initialCap.count === 1 && !initialCap.ariaInvalid && initialAmount.count === 0 && initialDays.count === 0,
      { initialPct, initialCap, initialAmount, initialDays });
    ok("fa.default.separate_currency_suffix", pctSuffixText === "%" && pctSuffixTitle === "%" && capSuffixText.length > 0,
      { pctSuffixText, pctSuffixTitle, capSuffixText });
    ok("fa.default.labels_legends_title", norm(dialogTitle) === norm("اعتبار خرید بعدی")
      && norm(legends[0]) === norm("نوع اعتبار") && norm(legends[1]) === norm("مدت اعتبار پس از آزادسازی"),
      { dialogTitle, legends });
    ok("fa.default.single_policy_note", await policyNotes.count() === 1
      && norm(policyText) === norm("اعتبار پس از تحویل سفارش و پایان مهلت مرجوعی قابل استفاده می‌شود. این فرم فقط پیش‌نمایش طراحی است."),
      { count: await policyNotes.count(), policyText });
    ok("fa.default.no_repeat_no_status_no_destination_no_extra_cards",
      repeatCount === 0 && extraCatalogCards === 0 && selectsInitial === 0,
      { repeatCount, extraCatalogCards, selectsInitial });

    // Initial zero rate blocks save and close does not save.
    await clickSave(fa);
    const zeroBlocked = await blocked(fa);
    ok("fa.invalid.zero_rate_save_blocked", norm(zeroBlocked).includes(norm("درصد اعتبار")) && norm(zeroBlocked).includes(norm("بیشتر از صفر")), zeroBlocked);
    await closeBlocked(fa);
    ok("fa.invalid.zero_rate_no_row_persisted", await fa.locator('[data-testid="benefit-editor-cashback"]').count() === 1
      && await fa.locator('[data-testid^="benefit-row-"]').count() === 0 || await fa.locator('[data-testid="benefit-empty"]').count() === 1,
      { rows: await fa.locator('[data-testid^="benefit-row-"]').count() });
    // Review is blocked while editor invalid (zero rate).
    await fa.click('[data-testid="promotion-preview-review"]');
    await fa.waitForSelector('[data-testid="promotion-preview-notice"]');
    await fa.waitForTimeout(300);
    const reviewZero = norm(await fa.locator('[data-testid="promotion-preview-notice"]').innerText());
    ok("fa.review.zero_rate_blocked", reviewZero.includes(norm("درصد اعتبار")) || reviewZero.includes(norm("مبلغ واردشده معتبر نیست")), reviewZero);
    await shot(fa, "fa-02-review-blocked");

    // Fresh editor for invalid-input matrix.
    await fa.click('[data-testid="promotion-preview-nav-rewards"]');
    await fa.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await openCashback(fa);

    // Malformed raw rate.
    await fillInput(fa, "-cb-pct", "abc");
    const rawPct = await inputState(fa, "-cb-pct");
    await clickSave(fa);
    const rawBlocked = await blocked(fa);
    ok("fa.invalid.raw_rate_blocked", rawPct.value === "abc" && rawPct.ariaInvalid === true
      && norm(rawBlocked).includes(norm("مبلغ واردشده معتبر نیست؛ پیش از ادامه آن را اصلاح کنید.")),
      { rawPct, rawBlocked });
    await closeBlocked(fa);
    const rawPctAfter = await inputState(fa, "-cb-pct");
    ok("fa.invalid.raw_rate_retained_after_close", rawPctAfter.value === "abc" && rawPctAfter.ariaInvalid === true, rawPctAfter);
    // Review blocked with raw malformed input.
    await fa.click('[data-testid="promotion-preview-review"]');
    await fa.waitForSelector('[data-testid="promotion-preview-notice"]');
    await fa.waitForTimeout(300);
    const reviewRaw = norm(await fa.locator('[data-testid="promotion-preview-notice"]').innerText());
    ok("fa.review.raw_rate_blocked", reviewRaw.includes(norm("مبلغ واردشده معتبر نیست")), reviewRaw);
    await fa.click('[data-testid="promotion-preview-nav-rewards"]');
    await fa.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await openCashback(fa);

    // Rate > 100%, zero, negative, excess precision.
    const moneyErr = norm("مبلغ واردشده معتبر نیست؛ پیش از ادامه آن را اصلاح کنید.");
    const valueErr = norm("درصد اعتبار");
    for (const [label, val, expectAria] of [
      ["rate_over_100", "123.45", false],
      ["rate_zero", "0", false],
      ["rate_negative", "-5", true],
      ["rate_excess_precision", "1.234", true],
      ["rate_101", "101", false],
    ]) {
      await fillInput(fa, "-cb-pct", val);
      const st = await inputState(fa, "-cb-pct");
      await clickSave(fa);
      const txt = norm(await blocked(fa));
      ok(`fa.invalid.${label}_blocked`, (txt.includes(moneyErr) || txt.includes(valueErr)) && st.ariaInvalid === expectAria,
        { st, txt });
      await closeBlocked(fa);
    }
    // Valid 10% then cap invalid variants.
    await fillInput(fa, "-cb-pct", "10");
    const pctValid = await inputState(fa, "-cb-pct");
    ok("fa.valid.rate_10_accepted", pctValid.normalized === "10" && pctValid.ariaInvalid === false, pctValid);
    for (const [label, val, expectContains, ariaInvalid] of [
      ["cap_zero", "0", "مبلغ واردشده معتبر نیست", false],
      ["cap_negative_raw", "-5", "مبلغ واردشده معتبر نیست", true],
      ["cap_excess_precision", "0.5", "مبلغ واردشده معتبر نیست", true],
      ["cap_malformed", "xyz", "مبلغ واردشده معتبر نیست", true],
    ]) {
      await fillInput(fa, "-cb-cap", val);
      const st = await inputState(fa, "-cb-cap");
      await clickSave(fa);
      const txt = await blocked(fa);
      ok(`fa.invalid.${label}_blocked`, norm(txt).includes(norm(expectContains)) && st.ariaInvalid === ariaInvalid, { st, txt });
      await closeBlocked(fa);
    }
    // Empty cap is unlimited (valid).
    await fillInput(fa, "-cb-cap", "");
    const capEmpty = await inputState(fa, "-cb-cap");
    ok("fa.valid.empty_cap_unlimited_no_error", capEmpty.value === "" && capEmpty.ariaInvalid === false, capEmpty);
    await fillInput(fa, "-cb-cap", "500000");
    const capValid = await inputState(fa, "-cb-cap");
    ok("fa.valid.cap_500000_formatted", capValid.normalized === "500000" && capValid.ariaInvalid === false, capValid);

    // Custom expiry invalid inputs and valid 45 days.
    await clickSegment(fa, "-cb-expiry-custom");
    const daysEmpty = await inputState(fa, "-cb-days");
    ok("fa.expiry.custom_empty_fields", daysEmpty.count === 1 && daysEmpty.value === "" && daysEmpty.ariaInvalid === false, daysEmpty);
    await clickSave(fa);
    const customEmptyBlocked = await blocked(fa);
    ok("fa.invalid.custom_days_empty_blocked", norm(customEmptyBlocked).includes(norm("مدت اعتبار باید عدد صحیح مثبت باشد")), customEmptyBlocked);
    await closeBlocked(fa);
    for (const [label, val, expectContains, ariaInvalid] of [
      ["days_zero", "0", "مبلغ واردشده معتبر نیست", false],
      ["days_fraction", "1.5", "مبلغ واردشده معتبر نیست", true],
      ["days_negative", "-2", "مبلغ واردشده معتبر نیست", true],
      ["days_malformed", "1a", "مبلغ واردشده معتبر نیست", true],
    ]) {
      await fillInput(fa, "-cb-days", val);
      const st = await inputState(fa, "-cb-days");
      await clickSave(fa);
      const txt = await blocked(fa);
      ok(`fa.invalid.${label}_blocked`, norm(txt).includes(norm(expectContains)) && st.ariaInvalid === ariaInvalid, { st, txt });
      await closeBlocked(fa);
    }
    await fillInput(fa, "-cb-days", "45");
    const days45 = await inputState(fa, "-cb-days");
    ok("fa.expiry.custom_45_accepted", days45.normalized === "45" && days45.ariaInvalid === false, days45);

    // Mode switching preserves values and clears irrelevant errors.
    await clickSegment(fa, "-cb-mode-amount");
    const amtMode = await inputState(fa, "-cb-amount");
    const pctGone = await inputState(fa, "-cb-pct");
    const capGone = await inputState(fa, "-cb-cap");
    const daysKept = await inputState(fa, "-cb-days");
    ok("fa.switch.amount_mode_fields_custom_expiry_kept",
      (await input(fa, "-cb-mode-amount").isChecked()) && !(await input(fa, "-cb-mode-percentage").isChecked())
      && amtMode.count === 1 && amtMode.value === "" && !amtMode.ariaInvalid && pctGone.count === 0 && capGone.count === 0
      && daysKept.normalized === "45" && (await w.locator("select").count()) === 0,
      { amtMode, pctGone, capGone, daysKept });
    await fillInput(fa, "-cb-amount", "2000000");
    const amtValid = await inputState(fa, "-cb-amount");
    ok("fa.valid.amount_2000000_formatted", amtValid.normalized === "2000000" && amtValid.ariaInvalid === false, amtValid);
    await clickSegment(fa, "-cb-mode-percentage");
    const restored = {
      pct: await inputState(fa, "-cb-pct"),
      cap: await inputState(fa, "-cb-cap"),
      days: await inputState(fa, "-cb-days"),
      amtCount: (await inputState(fa, "-cb-amount")).count,
    };
    ok("fa.switch.percentage_restores_rate_cap_custom_days",
      restored.pct.normalized === "10" && !restored.pct.ariaInvalid
      && restored.cap.normalized === "500000" && !restored.cap.ariaInvalid
      && restored.days.normalized === "45" && !restored.days.ariaInvalid && restored.amtCount === 0, restored);
    // Mode switch clears stale errors: force invalid rate then switch to amount and back.
    await fillInput(fa, "-cb-pct", "0");
    await clickSegment(fa, "-cb-mode-amount");
    await clickSegment(fa, "-cb-mode-percentage");
    const stalePct = await inputState(fa, "-cb-pct");
    await clickSave(fa);
    await fa.waitForTimeout(350);
    ok("fa.switch.mode_clears_irrelevant_error", stalePct.ariaInvalid === false && await fa.locator('[data-testid="benefit-editor-cashback"]').count() === 0,
      { stalePct, editorStillOpen: await fa.locator('[data-testid="benefit-editor-cashback"]').count() });
    // Note: switching back to percentage restored percentageBps=1000 (10%) in model, so save persisted 10%.
    const row1 = fa.locator('[data-testid="benefit-list"] li').first();
    const row1Text = norm(await rawText(row1));
    ok("fa.save.percentage_cap_custom_summary", row1Text.includes(norm("اعتبار خرید بعدی"))
      && row1Text.includes(norm("10%")) && row1Text.includes(norm("حداکثر 500000 ریال"))
      && row1Text.includes(norm("45 روز")) && !row1Text.includes("creditVersion") && !row1Text.includes("wallet"),
      row1Text);
    await shot(fa, "fa-03-saved-percentage-cap-custom");

    // Save/reopen percentage with cap + custom.
    await fa.locator('[data-testid^="benefit-edit-"]').first().click();
    await fa.waitForSelector('[data-testid="benefit-editor-cashback"]');
    await fa.waitForTimeout(250);
    const reopened = {
      pct: await inputState(fa, "-cb-pct"),
      cap: await inputState(fa, "-cb-cap"),
      days: await inputState(fa, "-cb-days"),
      modePct: await input(fa, "-cb-mode-percentage").isChecked(),
      expiryCustom: await input(fa, "-cb-expiry-custom").isChecked(),
    };
    ok("fa.reopen.percentage_cap_custom_values_localized", reopened.pct.normalized === "10" && reopened.cap.normalized === "500000"
      && reopened.days.normalized === "45" && reopened.modePct && reopened.expiryCustom
      && reopened.pct.value.includes("۱۰") && reopened.cap.value.includes("۵۰۰"),
      { reopened, rawValues: { pct: reopened.pct.value, cap: reopened.cap.value, days: reopened.days.value } });
    await shot(fa, "fa-04-reopen-editor");
    // Edit expiry to unlimited and save.
    await clickSegment(fa, "-cb-expiry-unlimited");
    const unlimitedDays = await inputState(fa, "-cb-days");
    ok("fa.expiry.unlimited_hides_days", unlimitedDays.count === 0 && (await input(fa, "-cb-expiry-unlimited").isChecked()), unlimitedDays);
    await clickSave(fa);
    await fa.waitForTimeout(250);
    const row1Unlimited = norm(await rawText(fa.locator('[data-testid="benefit-list"] li').first()));
    ok("fa.save.unlimited_expiry_summary", row1Unlimited.includes(norm("بدون انقضا")) && !row1Unlimited.includes(norm("روز")), row1Unlimited);
    await shot(fa, "fa-05-saved-unlimited");

    // Fixed amount mode with default 30 days.
    await page_add(fa);
    await openCashback(fa);
    await clickSegment(fa, "-cb-mode-amount");
    const fixedDefault30 = await input(fa, "-cb-expiry-thirty").isChecked();
    const fixedFields = { amt: await inputState(fa, "-cb-amount"), pct: await inputState(fa, "-cb-pct"), cap: await inputState(fa, "-cb-cap"), days: await inputState(fa, "-cb-days") };
    const amtSuffix = w.locator('input[data-testid$="-cb-amount"] + span');
    const amtSuffixText = (await amtSuffix.count()) ? (await amtSuffix.innerText()).trim() : "";
    ok("fa.fixed.default_thirty_amount_only_currency_suffix",
      fixedDefault30 && fixedFields.amt.count === 1 && fixedFields.pct.count === 0 && fixedFields.cap.count === 0
      && fixedFields.days.count === 0 && amtSuffixText.length > 0,
      { fixedDefault30, fixedFields, amtSuffixText });
    await fillInput(fa, "-cb-amount", "2000000");
    await clickSave(fa);
    await fa.waitForTimeout(300);
    const fixedRow = norm(await rawText(fa.locator('[data-testid="benefit-list"] li').nth(1)));
    ok("fa.save.fixed_30days_summary", fixedRow.includes(norm("اعتبار خرید بعدی")) && fixedRow.includes(norm("2000000 ریال"))
      && fixedRow.includes(norm("30 روز")) && !fixedRow.includes(norm("حداکثر")), fixedRow);
    // Reopen fixed.
    await fa.locator('[data-testid^="benefit-edit-"]').nth(1).click();
    await fa.waitForSelector('[data-testid="benefit-editor-cashback"]');
    await fa.waitForTimeout(250);
    const fixedReopen = {
      amt: await inputState(fa, "-cb-amount"), amtChecked: await input(fa, "-cb-mode-amount").isChecked(),
      thirty: await input(fa, "-cb-expiry-thirty").isChecked(), pctCount: (await inputState(fa, "-cb-pct")).count,
    };
    ok("fa.reopen.fixed_values", fixedReopen.amt.normalized === "2000000" && fixedReopen.amtChecked && fixedReopen.thirty && fixedReopen.pctCount === 0, fixedReopen);
    await shot(fa, "fa-06-fixed-editor-reopen");
    await fa.click('[data-testid="benefit-editor-cancel"]');
    await fa.waitForTimeout(250);
    ok("fa.cancel.no_row_mutation", await fa.locator('[data-testid="benefit-list"] li').count() === 2, await fa.locator('[data-testid="benefit-list"] li').count());
    await shot(fa, "fa-07-two-benefits-summary");

    // ================= FA legacy preservation / repair cancel / repair confirm =================
    const leg = await faCtx.newPage(); watch(leg, "fa-legacy");
    await leg.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
    await leg.waitForSelector('[data-testid="promotion-preview-campaigns"]');
    await leg.locator('button', { hasText: "از الگو" }).first().click();
    await leg.waitForSelector('[data-testid="promotion-preview-templates"]');
    const p32Card = leg.locator("li", { has: leg.locator("span.font-mono", { hasText: /^P32$/ }) });
    await p32Card.waitFor({ state: "visible", timeout: 10000 });
    await p32Card.locator("button", { hasText: "ساخت پیش‌نویس از این الگو" }).click();
    await leg.waitForSelector('[data-testid="promotion-preview-workspace"]');
    await leg.click('[data-testid="promotion-preview-nav-rewards"]');
    await leg.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await leg.waitForSelector('[data-testid="benefit-edit-r-1"]');
    const legacyRowBefore = norm(await rawText(leg.locator('[data-testid="benefit-row-r-1"]')));
    await leg.click('[data-testid="benefit-edit-r-1"]');
    await leg.waitForSelector('[data-testid="benefit-editor-cashback"]');
    await leg.waitForSelector('[data-testid="cashback-legacy-readonly"]');
    await leg.waitForTimeout(200);
    const legacyVal = norm(await rawText(leg.locator('[data-testid="cashback-legacy-value"]')));
    const legacyPolicy = norm(await rawText(leg.locator('[data-testid="cashback-legacy-readonly"] p[role="note"]')));
    const legacyV2Fields = {
      mode: await leg.locator('input[data-testid$="-cb-mode-percentage"]').count(),
      expiry: await leg.locator('input[data-testid$="-cb-expiry-thirty"]').count(),
      selects: await leg.locator('[data-testid="promotion-preview-cashback"] select').count(),
      pct: await leg.locator('input[data-testid$="-cb-pct"]').count(),
      amt: await leg.locator('input[data-testid$="-cb-amount"]').count(),
    };
    ok("fa.legacy.read_only_summary_no_v2_form", legacyVal.includes("200000")
      && legacyPolicy.includes(norm("قرارداد قبلی")) && legacyV2Fields.mode === 0 && legacyV2Fields.expiry === 0
      && legacyV2Fields.selects === 0 && legacyV2Fields.pct === 0 && legacyV2Fields.amt === 0
      && !legacyRowBefore.includes(norm("روز")),
      { legacyVal, legacyPolicy, legacyV2Fields, legacyRowBefore });
    await shot(leg, "fa-08-legacy-readonly");
    await leg.click('[data-testid="cashback-legacy-repair-open"]');
    await leg.waitForSelector('[data-testid="cashback-legacy-repair-confirmation"]');
    const confirmText = norm(await rawText(leg.locator('[data-testid="cashback-legacy-repair-confirmation"]')));
    ok("fa.legacy.repair_confirmation_explicit", confirmText.includes(norm("تبدیل")) && confirmText.includes(norm("۳۰ روز").replace(/ /g, " ")) || confirmText.includes(norm("30 روز")),
      confirmText);
    await shot(leg, "fa-09-legacy-repair-confirm");
    await leg.click('[data-testid="cashback-legacy-repair-cancel"]');
    await leg.waitForTimeout(300);
    const afterCancel = {
      confirmOpen: await leg.locator('[data-testid="cashback-legacy-repair-confirmation"]').count(),
      readonly: await leg.locator('[data-testid="cashback-legacy-readonly"]').count(),
      val: norm(await rawText(leg.locator('[data-testid="cashback-legacy-value"]'))),
      v2: await leg.locator('input[data-testid$="-cb-mode-percentage"]').count(),
    };
    ok("fa.legacy.repair_cancel_preserves_legacy", afterCancel.readonly === 1 && afterCancel.val === legacyVal && afterCancel.v2 === 0, afterCancel);
    // Reopen and confirm repair.
    await leg.click('[data-testid="cashback-legacy-repair-open"]');
    await leg.waitForSelector('[data-testid="cashback-legacy-repair-confirm"]');
    await leg.click('[data-testid="cashback-legacy-repair-confirm"]');
    await leg.waitForTimeout(350);
    const repaired = {
      readonly: await leg.locator('[data-testid="cashback-legacy-readonly"]').count(),
      amtChecked: await leg.locator('input[data-testid$="-cb-mode-amount"]').isChecked(),
      amt: await inputState(leg, "-cb-amount"),
      thirty: await leg.locator('input[data-testid$="-cb-expiry-thirty"]').isChecked(),
      thirtyCount: await leg.locator('input[data-testid$="-cb-expiry-thirty"]').count(),
      capCount: (await inputState(leg, "-cb-cap")).count,
      daysCount: (await inputState(leg, "-cb-days")).count,
    };
    ok("fa.legacy.repair_confirm_converts_fixed_200000_30days", repaired.readonly === 0 && repaired.amtChecked
      && repaired.amt.normalized === "200000" && repaired.amt.value.includes("۲۰۰") && repaired.thirty && repaired.capCount === 0 && repaired.daysCount === 0,
      repaired);
    await shot(leg, "fa-10-legacy-repaired-editor");
    // Cancel editor: persisted row must remain legacy unchanged (no silent conversion saved).
    await leg.click('[data-testid="benefit-editor-cancel"]');
    await leg.waitForTimeout(300);
    const legacyRowAfter = norm(await rawText(leg.locator('[data-testid="benefit-row-r-1"]')));
    ok("fa.legacy.cancel_after_repair_keeps_row_legacy", legacyRowAfter === legacyRowBefore && !legacyRowAfter.includes(norm("روز")),
      { before: legacyRowBefore, after: legacyRowAfter });
    await shot(leg, "fa-11-legacy-row-unchanged");
    await leg.close();

    // ================= EN desktop 1440 =================
    const enCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "en-US" });
    const en = await enCtx.newPage(); watch(en, "en");
    await openNew(en, "en");
    await openCashback(en);
    const enW = wrap(en);
    const enCheck = {
      title: norm(await rawText(en.locator('[data-testid="benefit-dialog"] h3'))),
      legends: (await enW.locator("legend").allInnerTexts()).map(t => t.trim()),
      labels: (await enW.locator("label").allInnerTexts()).map(t => t.trim()),
      policy: norm(await rawText(enW.locator('p[role="note"]'))),
      pctSuffix: (await enW.locator('input[data-testid$="-cb-pct"] + span').innerText()).trim(),
      capSuffix: (await enW.locator('input[data-testid$="-cb-cap"] + span').innerText()).trim(),
    };
    ok("en.labels_localized", enCheck.title === "Future purchase credit"
      && enCheck.legends[0] === "Credit type" && enCheck.legends[1] === "Validity after release"
      && enCheck.labels.includes("Percentage") && enCheck.labels.includes("Fixed amount")
      && enCheck.labels.includes("No expiration") && enCheck.labels.includes("30 days") && enCheck.labels.includes("Custom duration")
      && enCheck.policy === "Credit becomes usable after delivery and the return window. This form is a design preview only."
      && enCheck.pctSuffix === "%" && enCheck.capSuffix.length > 0,
      enCheck);
    await fillInput(en, "-cb-pct", "12.5");
    await fillInput(en, "-cb-cap", "500000");
    await clickSegment(en, "-cb-expiry-custom");
    await fillInput(en, "-cb-days", "45");
    const enPctState = await inputState(en, "-cb-pct");
    await clickSave(en);
    await en.waitForTimeout(300);
    const enRow = norm(await rawText(en.locator('[data-testid="benefit-list"] li').first()));
    ok("en.save.percentage_cap_custom_localized_summary", enPctState.normalized === "12.5"
      && enRow.includes("Future purchase credit") && enRow.includes("12.5%")
      && enRow.includes("Max 500000") && enRow.includes("45 days"), { enPctState, enRow });
    await shot(en, "en-01-saved-percentage");
    await en.locator('[data-testid^="benefit-edit-"]').first().click();
    await en.waitForSelector('[data-testid="benefit-editor-cashback"]');
    await en.waitForTimeout(220);
    const enReopen = { pct: await inputState(en, "-cb-pct"), cap: await inputState(en, "-cb-cap"), days: await inputState(en, "-cb-days") };
    ok("en.reopen.localized_values", enReopen.pct.normalized === "12.5" && enReopen.cap.normalized === "500000" && enReopen.days.normalized === "45",
      enReopen);
    await en.click('[data-testid="benefit-editor-cancel"]');
    await en.waitForTimeout(220);
    // EN fixed with default 30 days.
    await page_add(en);
    await openCashback(en);
    await clickSegment(en, "-cb-mode-amount");
    await fillInput(en, "-cb-amount", "2000000");
    const enAmtSuffix = (await enW.locator('input[data-testid$="-cb-amount"] + span').innerText()).trim();
    await clickSave(en);
    await en.waitForTimeout(300);
    const enRow2 = norm(await rawText(en.locator('[data-testid="benefit-list"] li').nth(1)));
    ok("en.save.fixed_30days", enAmtSuffix.length > 0 && enRow2.includes("Future purchase credit")
      && enRow2.includes("2000000") && enRow2.includes("30 days"), { enAmtSuffix, enRow2 });
    await shot(en, "en-02-two-benefits");
    await en.close();

    // ================= RU desktop 1440 =================
    const ruCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "ru-RU" });
    const ru = await ruCtx.newPage(); watch(ru, "ru");
    await openNew(ru, "ru");
    await openCashback(ru);
    const ruW = wrap(ru);
    const ruCheck = {
      title: norm(await rawText(ru.locator('[data-testid="benefit-dialog"] h3'))),
      legends: (await ruW.locator("legend").allInnerTexts()).map(t => t.trim()),
      labels: (await ruW.locator("label").allInnerTexts()).map(t => t.trim()),
      policy: norm(await rawText(ruW.locator('p[role="note"]'))),
      capSuffix: (await ruW.locator('input[data-testid$="-cb-cap"] + span').innerText()).trim(),
    };
    ok("ru.labels_localized", ruCheck.title === "Кредит на будущую покупку"
      && ruCheck.legends[0] === "Тип кредита" && ruCheck.legends[1] === "Срок после разблокировки"
      && ruCheck.labels.includes("Процент") && ruCheck.labels.includes("Фиксированная сумма")
      && ruCheck.labels.includes("Без срока") && ruCheck.labels.includes("30 дней") && ruCheck.labels.includes("Другой срок")
      && ruCheck.policy === "Кредит доступен после доставки и окончания срока возврата. Это только предпросмотр дизайна."
      && ruCheck.capSuffix.length > 0, ruCheck);
    await fillInput(ru, "-cb-pct", "12,5");
    const ruPct = await inputState(ru, "-cb-pct");
    await clickSegment(ru, "-cb-expiry-unlimited");
    const ruDaysGone = await inputState(ru, "-cb-days");
    await clickSave(ru);
    await ru.waitForTimeout(300);
    const ruRowRaw = await rawText(ru.locator('[data-testid="benefit-list"] li').first());
    const ruRow = norm(ruRowRaw);
    ok("ru.save.percentage_unlimited_localized_summary", ruPct.value === "12,5" && ruDaysGone.count === 0
      && ruRowRaw.includes("12,5%") && ruRow.includes("Кредит на будущую покупку") && ruRow.includes("Без срока"),
      { ruPct, ruRowRaw });
    await shot(ru, "ru-01-saved-unlimited");
    await ru.locator('[data-testid^="benefit-edit-"]').first().click();
    await ru.waitForSelector('[data-testid="benefit-editor-cashback"]');
    await ru.waitForTimeout(220);
    const ruReopen = { pct: await inputState(ru, "-cb-pct"), unlimited: await input(ru, "-cb-expiry-unlimited").isChecked(), daysCount: (await inputState(ru, "-cb-days")).count };
    ok("ru.reopen.localized_unlimited_values", ruReopen.pct.value.includes("12,5") && ruReopen.unlimited && ruReopen.daysCount === 0,
      ruReopen);
    await ru.click('[data-testid="benefit-editor-cancel"]');
    await ru.waitForTimeout(220);
    // RU fixed with custom days.
    await page_add(ru);
    await openCashback(ru);
    await clickSegment(ru, "-cb-mode-amount");
    await fillInput(ru, "-cb-amount", "200000");
    await clickSegment(ru, "-cb-expiry-custom");
    await fillInput(ru, "-cb-days", "15");
    await clickSave(ru);
    await ru.waitForTimeout(300);
    const ruRow2Raw = await rawText(ru.locator('[data-testid="benefit-list"] li').nth(1));
    ok("ru.save.fixed_custom_days_summary", ruRow2Raw.includes("15 дн.") && /200[\s ]*000/.test(ruRow2Raw) && ruRow2Raw.includes("Кредит на будущую покупку"), ruRow2Raw);
    await shot(ru, "ru-02-two-benefits");
    await ru.close();

    // ================= FA mobile 390 =================
    const mobCtx = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: "fa-IR", isMobile: true, hasTouch: true });
    const mob = await mobCtx.newPage(); watch(mob, "mobile");
    await openNew(mob, "fa");
    await openCashback(mob);
    const mw = wrap(mob);
    const overflow1 = await mob.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth }));
    const wrapBox = await mw.boundingBox();
    const pctBox = await input(mob, "-cb-pct").boundingBox();
    const suffixBox = await mob.locator('input[data-testid$="-cb-pct"] + span').boundingBox();
    const radBoxes = await mw.locator('[role="radiogroup"]').evaluateAll(els => els.map(e => ({ w: e.getBoundingClientRect().width, h: e.getBoundingClientRect().height })));
    ok("mobile.390.no_horizontal_overflow_fields_visible", overflow1.scrollWidth <= overflow1.clientWidth + 1
      && wrapBox && wrapBox.width <= 390 && pctBox && pctBox.x >= 0 && pctBox.x + pctBox.width <= 390
      && suffixBox && suffixBox.x + suffixBox.width <= 390 && radBoxes.length === 2 && radBoxes.every(r => r.w > 100 && r.h > 20),
      { overflow1, wrapBox, pctBox, suffixBox, radBoxes });
    await clickSegment(mob, "-cb-expiry-custom");
    const overflow2 = await mob.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth }));
    const daysBox = await input(mob, "-cb-days").boundingBox();
    ok("mobile.390.custom_days_no_overflow", overflow2.scrollWidth <= overflow2.clientWidth + 1 && daysBox && daysBox.x >= 0 && daysBox.x + daysBox.width <= 390,
      { overflow2, daysBox });
    await fillInput(mob, "-cb-pct", "10");
    await fillInput(mob, "-cb-days", "7");
    await shot(mob, "mobile-fa-01-editor");
    await clickSave(mob);
    await mob.waitForTimeout(300);
    const mRow = await mob.locator('[data-testid="benefit-list"] li').count();
    const mOverflowAfter = await mob.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth }));
    ok("mobile.390.save_row_no_overflow", mRow === 1 && mOverflowAfter.scrollWidth <= mOverflowAfter.clientWidth + 1,
      { mRow, mOverflowAfter });
    await mob.locator('[data-testid^="benefit-edit-"]').first().click();
    await mob.waitForSelector('[data-testid="benefit-editor-cashback"]');
    await mob.waitForTimeout(220);
    const mReopen = { pct: await inputState(mob, "-cb-pct"), days: await inputState(mob, "-cb-days") };
    ok("mobile.390.reopen_values", mReopen.pct.normalized === "10" && mReopen.days.normalized === "7", mReopen);
    await shot(mob, "mobile-fa-02-reopen");
    await mob.close();

    // ================= Previous benefit regressions (FA desktop) =================
    const regCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const reg = await regCtx.newPage(); watch(reg, "regression");
    await openNew(reg, "fa");
    // percentage
    await openCatalog(reg);
    await reg.click('[data-testid="benefit-catalog-percentage"]');
    await reg.waitForSelector('[data-testid="benefit-editor-percentage"]');
    const pctInput = reg.locator('[data-testid="benefit-editor-percentage"] input').first();
    await pctInput.click(); await pctInput.fill("10"); await reg.waitForTimeout(250);
    await clickSave(reg); await reg.waitForTimeout(300);
    const regRowPct = norm(await rawText(reg.locator('[data-testid="benefit-list"] li').last()));
    ok("reg.percentage_benefit_save", regRowPct.includes("10%"), regRowPct);
    // fixed
    await page_add(reg);
    await reg.click('[data-testid="benefit-catalog-fixed"]');
    await reg.waitForSelector('[data-testid="benefit-editor-fixed"]');
    const fxInput = reg.locator('[data-testid="benefit-editor-fixed"] input').first();
    await fxInput.click(); await fxInput.fill("100000"); await reg.waitForTimeout(250);
    await clickSave(reg); await reg.waitForTimeout(300);
    const regRowFixed = norm(await rawText(reg.locator('[data-testid="benefit-list"] li').last()));
    ok("reg.fixed_benefit_save", regRowFixed.includes("100000"), regRowFixed);
    // shipping
    await page_add(reg);
    await reg.click('[data-testid="benefit-catalog-shipping"]');
    await reg.waitForSelector('[data-testid="benefit-editor-shipping"]');
    await reg.waitForSelector('[data-testid="promotion-preview-shipping"]');
    const shipState = await reg.locator('[data-testid="promotion-preview-shipping"]').evaluate(el => ({
      radios: el.querySelectorAll('[role="radiogroup"]').length,
      selects: el.querySelectorAll("select").length,
      checked: [...el.querySelectorAll('input[type="radio"]')].filter(i => i.checked).map(i => i.getAttribute("data-testid") || i.getAttribute("name")),
    }));
    const shipModePct = reg.locator('label:has(input[data-testid$="-ship-mode-percentage"])');
    await shipModePct.click();
    await reg.waitForTimeout(250);
    const shipPct = reg.locator('input[data-testid$="-ship-pct"]');
    let shipSaved = false;
    if (await shipPct.count()) {
      await shipPct.click(); await shipPct.fill("12.5"); await reg.waitForTimeout(250);
      await clickSave(reg); await reg.waitForTimeout(300);
      shipSaved = await reg.locator('[data-testid="benefit-list"] li').count() === 3;
    }
    ok("reg.shipping_editor_two_groups_no_selects", shipState.radios === 2 && shipState.selects === 0 && shipSaved,
      { shipState, shipSaved, shipPctCount: await shipPct.count() });
    // gift + tiered editors open and cancel cleanly
    await page_add(reg);
    await reg.click('[data-testid="benefit-catalog-gift-product"]');
    await reg.waitForSelector('[data-testid="benefit-editor-gift-product"]');
    await reg.waitForTimeout(300);
    const giftEditorOpen = await reg.locator('[data-testid="benefit-editor-gift-product"]').count();
    await reg.click('[data-testid="benefit-editor-cancel"]');
    await reg.waitForTimeout(300);
    await page_add(reg);
    await reg.click('[data-testid="benefit-catalog-tiered"]');
    await reg.waitForSelector('[data-testid="benefit-editor-tiered"]');
    await reg.waitForTimeout(300);
    const tierEditorOpen = await reg.locator('[data-testid="benefit-editor-tiered"]').count();
    await reg.click('[data-testid="benefit-editor-cancel"]');
    await reg.waitForTimeout(300);
    ok("reg.gift_and_tier_editors_open", giftEditorOpen === 1 && tierEditorOpen === 1, { giftEditorOpen, tierEditorOpen });
    await shot(reg, "fa-regression-benefits");
    await reg.close(); await enCtx.close(); await ruCtx.close(); await faCtx.close(); await mobCtx.close(); await regCtx.close();

    async function page_add(page) {
      await page.locator('[data-testid="benefit-add"]').first().click();
      await page.waitForSelector('[data-testid="benefit-catalog"]');
      await page.waitForTimeout(200);
    }
  } catch (e) {
    checks.push({ id: "SCRIPT_ERROR", pass: false, detail: String(e && e.stack || e) });
    console.error("SCRIPT_ERROR", e);
  } finally {
    await browser.close();
  }
  const failed = checks.filter(c => !c.pass);
  const summary = { total: checks.length, passed: checks.length - failed.length, failed: failed.length, consoleErrors };
  fs.writeFileSync(path.join(outDir, "browser-checks.json"), JSON.stringify({ summary, checks, consoleErrors }, null, 2));
  console.log("SUMMARY", JSON.stringify(summary));
  if (failed.length) { console.log("FAILED", JSON.stringify(failed.map(f => f.id))); process.exitCode = 1; }
})();

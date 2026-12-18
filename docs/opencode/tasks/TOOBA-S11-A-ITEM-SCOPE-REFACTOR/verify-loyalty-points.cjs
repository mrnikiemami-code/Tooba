// TOOBA-S11-A — final loyalty points benefit browser acceptance.
// Real Chromium against rebuilt Next server: FA/EN/RU desktop 1440 + FA mobile 390,
// editor invariants, invalid/raw-hidden blocking, mode switching, save/reopen/cancel,
// legacy read-only + explicit repair, summary localization, prior benefit regressions.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const taskDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR");
const outDir = path.join(taskDir, "evidence/loyalty-points-final");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => { checks.push({ id, pass: Boolean(pass), detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(JSON.stringify(detail)).slice(0, 1400)); };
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
async function openLoyalty(page) {
  await openCatalog(page);
  await page.click('[data-testid="benefit-catalog-loyalty"]');
  await page.waitForSelector('[data-testid="benefit-editor-loyalty"]');
  await page.waitForSelector('[data-testid="promotion-preview-loyalty"]');
  await page.waitForTimeout(220);
}
async function page_add(page) {
  await page.locator('[data-testid="benefit-add"]').first().click();
  await page.waitForSelector('[data-testid="benefit-catalog"]');
  await page.waitForTimeout(200);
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
const wrap = (page) => page.locator('[data-testid="promotion-preview-loyalty"]');
const input = (page, suffix) => page.locator(`input[data-testid$="${suffix}"]`);
async function inputState(page, suffix) {
  const el = input(page, suffix);
  return {
    count: await el.count(),
    value: (await el.count()) ? await el.inputValue() : null,
    normalized: (await el.count()) ? norm(await el.inputValue()) : null,
    ariaInvalid: (await el.count()) ? (await el.getAttribute("aria-invalid")) === "true" : null,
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
async function reviewNotice(page) {
  await page.click('[data-testid="promotion-preview-review"]');
  await page.waitForSelector('[data-testid="promotion-preview-notice"]');
  await page.waitForTimeout(300);
  return norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
}
async function backToRewards(page) {
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
}

(async () => {
  const browser = await chromium.launch({ headless: true });
  try {
    const moneyErr = norm("مبلغ واردشده معتبر نیست؛ پیش از ادامه آن را اصلاح کنید.");
    const lpErr = norm("مبلغ خرید و تعداد امتیاز باید مقادیر مثبت معتبر باشند؛ امتیاز اعشاری مجاز نیست.");
    const faCur = norm("ریال");

    // ================= FA desktop 1440 — loyalty editor =================
    const faCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const fa = await faCtx.newPage(); watch(fa, "fa");
    await openNew(fa, "fa");
    await openLoyalty(fa);
    const w = wrap(fa);
    await shot(fa, "fa-01-loyalty-fixed-default");

    const radGroups = await w.locator('[role="radiogroup"]').count();
    const selectsInitial = await w.locator("select").count();
    const fixedChecked = await input(fa, "-lp-mode-fixed").isChecked();
    const multiplierChecked = await input(fa, "-lp-mode-multiplier").isChecked();
    const pointsInit = await inputState(fa, "-lp-points");
    const incrementInit = await inputState(fa, "-lp-increment");
    const policyNotes = w.locator('p[role="note"]');
    const policyText = norm(await rawText(policyNotes));
    const legends = (await w.locator("legend").allInnerTexts()).map(t => norm(t));
    const dialogTitle = norm(await rawText(fa.locator('[data-testid="benefit-dialog"] h3')));
    const labels = (await w.locator("label").allInnerTexts()).map(t => norm(t));
    const repeatCount = await fa.locator('[data-testid="promotion-preview-repeat"]').count();
    const extraCards = await fa.locator('[data-testid="benefit-inline-workspace"] [data-testid="benefit-catalog"]').count();
    ok("fa.default.one_segmented_group_no_selects_default_fixed", radGroups === 1 && selectsInitial === 0 && fixedChecked && !multiplierChecked,
      { radGroups, selectsInitial, fixedChecked, multiplierChecked });
    ok("fa.default.fixed_only_points_no_increment", pointsInit.count === 1 && incrementInit.count === 0 && pointsInit.value === "",
      { pointsInit, incrementInit });
    ok("fa.default.heading_legends_labels_localized", dialogTitle === norm("امتیاز وفاداری")
      && legends[0] === norm("نحوه محاسبه امتیاز")
      && labels.includes(norm("امتیاز ثابت")) && labels.includes(norm("به ازای مبلغ خرید")),
      { dialogTitle, legends, labels });
    ok("fa.default.single_policy_note", await policyNotes.count() === 1
      && policyText === norm("امتیاز براساس کالاهای مشمول محاسبه می‌شود؛ ثبت و مصرف آن تابع برنامه وفاداری پلتفرم است."),
      { count: await policyNotes.count(), policyText });
    ok("fa.default.no_repeat_no_extra_cards_no_selector", repeatCount === 0 && extraCards === 0 && selectsInitial === 0,
      { repeatCount, extraCards, selectsInitial });

    // Empty default is invalid for save and review.
    await clickSave(fa);
    const emptyBlocked = await blocked(fa);
    ok("fa.invalid.empty_points_save_blocked", emptyBlocked.includes(lpErr), emptyBlocked);
    await closeBlocked(fa);
    ok("fa.invalid.empty_no_row_persisted", (await fa.locator('[data-testid="benefit-editor-loyalty"]').count()) === 1
      && ((await fa.locator('[data-testid^="benefit-row-"]').count()) === 0 || (await fa.locator('[data-testid="benefit-empty"]').count()) === 1));
    const reviewEmpty = await reviewNotice(fa);
    ok("fa.review.empty_points_blocked", reviewEmpty.includes(lpErr) || reviewEmpty.includes(moneyErr), reviewEmpty);
    await shot(fa, "fa-02-review-blocked-empty");
    await backToRewards(fa);

    // Fresh editor: review navigation unmounts the workspace editor session.
    await openLoyalty(fa);
    // Malformed raw points retained and blocks save.
    await fillInput(fa, "-lp-points", "abc");
    const rawPts = await inputState(fa, "-lp-points");
    await clickSave(fa);
    const rawBlocked = await blocked(fa);
    ok("fa.invalid.raw_points_blocked", rawPts.value === "abc" && rawPts.ariaInvalid === true && rawBlocked.includes(moneyErr), { rawPts, rawBlocked });
    await closeBlocked(fa);
    const rawPtsAfter = await inputState(fa, "-lp-points");
    ok("fa.invalid.raw_points_retained", rawPtsAfter.value === "abc" && rawPtsAfter.ariaInvalid === true, rawPtsAfter);

    // Raw malformed while fixed, switch to spend: hidden raw still blocks save.
    await clickSegment(fa, "-lp-mode-multiplier");
    const spendShown = { points: await inputState(fa, "-lp-points"), increment: await inputState(fa, "-lp-increment") };
    ok("fa.switch.spend_fields_shown_no_fake_defaults", spendShown.points.count === 1 && spendShown.points.value === ""
      && spendShown.increment.count === 1 && spendShown.increment.value === "", spendShown);
    await clickSave(fa);
    const hiddenBlocked = await blocked(fa);
    ok("fa.invalid.hidden_raw_points_still_blocks_save", hiddenBlocked.includes(moneyErr), hiddenBlocked);
    await closeBlocked(fa);
    // Switch back fixed: raw restored (never silently replaced by last valid value).
    await clickSegment(fa, "-lp-mode-fixed");
    const rawRestored = await inputState(fa, "-lp-points");
    ok("fa.switch.raw_points_restored_when_visible", rawRestored.value === "abc" && rawRestored.ariaInvalid === true, rawRestored);
    // Switch to spend again: hidden raw still blocks campaign review.
    await clickSegment(fa, "-lp-mode-multiplier");
    await clickSave(fa);
    await closeBlocked(fa);
    const reviewHidden = await reviewNotice(fa);
    ok("fa.review.hidden_raw_points_still_blocks", reviewHidden.includes(moneyErr), reviewHidden);
    await backToRewards(fa);

    // Fresh editor for numeric invalids.
    await openLoyalty(fa);
    // Numeric invalid matrix on points.
    for (const [label, val, expectAria] of [
      ["zero", "0", false],
      ["fraction", "1.5", true],
      ["negative", "-5", true],
      ["malformed", "12x", true],
      ["overflow", "9007199254740992", true],
    ]) {
      await fillInput(fa, "-lp-points", val);
      const st = await inputState(fa, "-lp-points");
      await clickSave(fa);
      const txt = norm(await blocked(fa));
      ok(`fa.invalid.points_${label}_blocked`, (txt.includes(moneyErr) || txt.includes(lpErr)) && st.ariaInvalid === expectAria,
        { st, txt });
      await closeBlocked(fa);
    }

    // Valid fixed 50 saves and summarizes; reopen/cancel.
    await fillInput(fa, "-lp-points", "50");
    const fixed50 = await inputState(fa, "-lp-points");
    ok("fa.valid.fixed_50_accepted", fixed50.normalized === "50" && fixed50.ariaInvalid === false, fixed50);
    await clickSave(fa);
    await fa.waitForTimeout(300);
    const rowFixed = norm(await rawText(fa.locator('[data-testid="benefit-list"] li').first()));
    ok("fa.save.fixed_summary_localized", rowFixed.includes(norm("امتیاز وفاداری")) && rowFixed.includes(norm("50 امتیاز")), rowFixed);
    await shot(fa, "fa-03-saved-fixed-50");

    await fa.locator('[data-testid^="benefit-edit-"]').first().click();
    await fa.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await fa.waitForTimeout(250);
    const reopenFixed = {
      fixedChecked: await input(fa, "-lp-mode-fixed").isChecked(),
      points: await inputState(fa, "-lp-points"),
      incrementCount: (await inputState(fa, "-lp-increment")).count,
    };
    ok("fa.reopen.fixed_values_localized", reopenFixed.fixedChecked && reopenFixed.points.normalized === "50"
      && reopenFixed.points.value !== "50" && reopenFixed.incrementCount === 0, reopenFixed);
    await shot(fa, "fa-04-reopen-fixed");
    await fa.click('[data-testid="benefit-editor-cancel"]');
    await fa.waitForTimeout(250);
    ok("fa.cancel.no_mutation_after_reopen", (await fa.locator('[data-testid="benefit-list"] li').count()) === 1, await fa.locator('[data-testid="benefit-list"] li').count());

    // Edit fixed row: switch to spend preserves 50; enter 1000000/10; switch back/forth; save spend summary.
    await fa.locator('[data-testid^="benefit-edit-"]').first().click();
    await fa.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await fa.waitForTimeout(220);
    await clickSegment(fa, "-lp-mode-multiplier");
    const spendFields = {
      increment: await inputState(fa, "-lp-increment"),
      points: await inputState(fa, "-lp-points"),
      suffix: norm(await w.locator('input[data-testid$="-lp-increment"] + span').innerText()),
    };
    ok("fa.spend.fields_empty_currency_suffix", spendFields.increment.count === 1 && spendFields.increment.value === ""
      && spendFields.points.count === 1 && spendFields.points.value === "" && spendFields.suffix.includes("ریال"),
      spendFields);
    const faSuffix = spendFields.suffix;
    await clickSegment(fa, "-lp-mode-fixed");
    const fixedPreserved = await inputState(fa, "-lp-points");
    ok("fa.switch.fixed_value_preserved_valid", fixedPreserved.normalized === "50" && !fixedPreserved.ariaInvalid, fixedPreserved);
    await clickSegment(fa, "-lp-mode-multiplier");
    await fillInput(fa, "-lp-increment", "1000000");
    await fillInput(fa, "-lp-points", "10");
    const spendValid = { increment: await inputState(fa, "-lp-increment"), points: await inputState(fa, "-lp-points") };
    ok("fa.valid.spend_values_accepted", spendValid.increment.normalized === "1000000" && !spendValid.increment.ariaInvalid
      && spendValid.points.normalized === "10" && !spendValid.points.ariaInvalid, spendValid);
    await shot(fa, "fa-05-spend-filled");
    await clickSegment(fa, "-lp-mode-fixed");
    const fixedStill = await inputState(fa, "-lp-points");
    await clickSegment(fa, "-lp-mode-multiplier");
    const spendRestored = { increment: await inputState(fa, "-lp-increment"), points: await inputState(fa, "-lp-points") };
    ok("fa.switch.spend_values_preserved_across_modes", fixedStill.normalized === "50"
      && spendRestored.increment.normalized === "1000000" && spendRestored.points.normalized === "10", { fixedStill, spendRestored });
    await clickSave(fa);
    await fa.waitForTimeout(320);
    const faSpendSummary = norm(`10 امتیاز به ازای هر 1000000 ${faSuffix}`);
    const rowSpend = norm(await rawText(fa.locator('[data-testid="benefit-list"] li').first()));
    ok("fa.save.spend_summary_localized", rowSpend.includes(faSpendSummary), { rowSpend, faSpendSummary });
    await shot(fa, "fa-06-saved-spend-summary");

    // Reopen spend localized; change increment and cancel does not mutate.
    await fa.locator('[data-testid^="benefit-edit-"]').first().click();
    await fa.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await fa.waitForTimeout(220);
    const reopenSpend = {
      multiplierChecked: await input(fa, "-lp-mode-multiplier").isChecked(),
      increment: await inputState(fa, "-lp-increment"),
      points: await inputState(fa, "-lp-points"),
      incrementSuffix: norm(await w.locator('input[data-testid$="-lp-increment"] + span').innerText()),
    };
    ok("fa.reopen.spend_values_localized", reopenSpend.multiplierChecked
      && reopenSpend.increment.normalized === "1000000" && reopenSpend.points.normalized === "10"
      && reopenSpend.increment.value !== "1000000" && reopenSpend.points.value !== "10"
      && reopenSpend.incrementSuffix === faSuffix, reopenSpend);
    await shot(fa, "fa-07-reopen-spend");
    await fillInput(fa, "-lp-increment", "2000000");
    await fa.click('[data-testid="benefit-editor-cancel"]');
    await fa.waitForTimeout(250);
    const rowAfterCancel = norm(await rawText(fa.locator('[data-testid="benefit-list"] li').first()));
    ok("fa.cancel.spend_no_mutation", rowAfterCancel.includes(faSpendSummary), rowAfterCancel);

    // Add second loyalty benefit fixed 50 -> both summaries exist.
    await page_add(fa);
    await fa.click('[data-testid="benefit-catalog-loyalty"]');
    await fa.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await fa.waitForTimeout(220);
    await fillInput(fa, "-lp-points", "50");
    const suffixBox = await w.locator('input[data-testid$="-lp-increment"] + span').count();
    await clickSegment(fa, "-lp-mode-multiplier");
    const incBox = await input(fa, "-lp-increment").boundingBox();
    const incSuffixBox = await w.locator('input[data-testid$="-lp-increment"] + span').boundingBox();
    const boxesDisjoint = (a, b) => a && b && (a.x + a.width <= b.x + 1 || b.x + b.width <= a.x + 1);
    ok("fa.layout.currency_suffix_nonoverlap", suffixBox === 0 && incBox && incSuffixBox
      && boxesDisjoint(incBox, incSuffixBox)
      && incBox.x >= 0 && incBox.x + incBox.width <= 1440
      && incSuffixBox.x >= 0 && incSuffixBox.x + incSuffixBox.width <= 1440, { incBox, incSuffixBox });
    await clickSegment(fa, "-lp-mode-fixed");
    await clickSave(fa);
    await fa.waitForTimeout(320);
    const rows = fa.locator('[data-testid="benefit-list"] li');
    ok("fa.save.two_loyalty_summaries_fixed_and_spend", (await rows.count()) === 2
      && norm(await rawText(rows.nth(0))).includes(faSpendSummary)
      && norm(await rawText(rows.nth(1))).includes(norm("50 امتیاز")),
      { count: await rows.count(), first: norm(await rawText(rows.nth(0))), second: norm(await rawText(rows.nth(1))) });
    await shot(fa, "fa-08-two-loyalty-benefits");

    // ================= FA legacy preservation / repair cancel / repair confirm =================
    const leg = await faCtx.newPage(); watch(leg, "fa-legacy");
    await leg.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
    await leg.waitForSelector('[data-testid="promotion-preview-campaigns"]');
    await leg.locator('button', { hasText: "از الگو" }).first().click();
    await leg.waitForSelector('[data-testid="promotion-preview-templates"]');
    const p33Card = leg.locator("li", { has: leg.locator("span.font-mono", { hasText: /^P33$/ }) });
    await p33Card.waitFor({ state: "visible", timeout: 10000 });
    await p33Card.locator("button", { hasText: "ساخت پیش‌نویس از این الگو" }).click();
    await leg.waitForSelector('[data-testid="promotion-preview-workspace"]');
    await leg.click('[data-testid="promotion-preview-nav-rewards"]');
    await leg.waitForSelector('[data-testid="promotion-benefits-workspace"]');
    await leg.waitForSelector('[data-testid="benefit-edit-r-1"]');
    const legacyRowBefore = norm(await rawText(leg.locator('[data-testid="benefit-row-r-1"]')));
    await leg.click('[data-testid="benefit-edit-r-1"]');
    await leg.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await leg.waitForSelector('[data-testid="promotion-preview-loyalty"]');
    await leg.waitForTimeout(220);
    const legacyView = {
      noteCount: await leg.locator('[data-testid="promotion-preview-loyalty"] p[role="note"]').count(),
      note: norm(await rawText(leg.locator('[data-testid="promotion-preview-loyalty"] p[role="note"]'))),
      summary: norm(await rawText(leg.locator('[data-testid="promotion-preview-loyalty"] p.text-sm'))),
      repairOpen: await leg.locator('[data-testid="loyalty-legacy-repair-open"]').count(),
      radios: await leg.locator('[data-testid="promotion-preview-loyalty"] input[type="radio"]').count(),
      selects: await leg.locator('[data-testid="promotion-preview-loyalty"] select').count(),
      points: (await inputState(leg, "-lp-points")).count,
      increment: (await inputState(leg, "-lp-increment")).count,
    };
    ok("fa.legacy.read_only_summary_no_v2_form", legacyRowBefore.includes("2 ×")
      && legacyView.noteCount === 1 && legacyView.note.includes(norm("تنظیمات قدیمی"))
      && legacyView.repairOpen === 1 && legacyView.radios === 0 && legacyView.selects === 0
      && legacyView.points === 0 && legacyView.increment === 0 && legacyView.summary.includes("2 ×"),
      { legacyRowBefore, legacyView });
    await shot(leg, "fa-09-legacy-readonly");
    await leg.click('[data-testid="loyalty-legacy-repair-open"]');
    await leg.waitForSelector('[data-testid="loyalty-legacy-repair-confirmation"]');
    const confirmText = norm(await rawText(leg.locator('[data-testid="loyalty-legacy-repair-confirmation"]')));
    ok("fa.legacy.repair_confirmation_explicit", confirmText.includes(norm("روش جدید")) && confirmText.includes(norm("خالص")), confirmText);
    await shot(leg, "fa-10-legacy-repair-confirm");
    await leg.locator('[data-testid="loyalty-legacy-repair-confirmation"] button', { hasText: "انصراف" }).last().click();
    await leg.waitForTimeout(300);
    const afterCancel = {
      confirmOpen: await leg.locator('[data-testid="loyalty-legacy-repair-confirmation"]').count(),
      openBtn: await leg.locator('[data-testid="loyalty-legacy-repair-open"]').count(),
      summary: norm(await rawText(leg.locator('[data-testid="promotion-preview-loyalty"] p.text-sm'))),
      radios: await leg.locator('[data-testid="promotion-preview-loyalty"] input[type="radio"]').count(),
    };
    ok("fa.legacy.repair_cancel_preserves_legacy", afterCancel.openBtn === 1 && afterCancel.radios === 0 && afterCancel.summary.includes("2 ×"), afterCancel);
    // Confirm repair: converts to v2 spend editor with empty spend values (requires re-entry).
    await leg.click('[data-testid="loyalty-legacy-repair-open"]');
    await leg.waitForSelector('[data-testid="loyalty-legacy-repair-confirmation"]');
    await leg.locator('[data-testid="loyalty-legacy-repair-confirmation"] button', { hasText: "تأیید تبدیل" }).click();
    await leg.waitForTimeout(350);
    const repaired = {
      openBtn: await leg.locator('[data-testid="loyalty-legacy-repair-open"]').count(),
      multiplierChecked: await input(leg, "-lp-mode-multiplier").isChecked(),
      increment: await inputState(leg, "-lp-increment"),
      points: await inputState(leg, "-lp-points"),
    };
    ok("fa.legacy.repair_confirm_v2_spend_requires_reentry", repaired.openBtn === 0 && repaired.multiplierChecked
      && repaired.increment.value === "" && repaired.points.value === "", repaired);
    await shot(leg, "fa-11-legacy-repaired-editor");
    await clickSave(leg);
    const repairedBlocked = await blocked(leg);
    ok("fa.legacy.repaired_empty_spend_blocks_save", repairedBlocked.includes(lpErr), repairedBlocked);
    await closeBlocked(leg);
    await leg.click('[data-testid="benefit-editor-cancel"]');
    await leg.waitForTimeout(300);
    const legacyRowAfter = norm(await rawText(leg.locator('[data-testid="benefit-row-r-1"]')));
    ok("fa.legacy.cancel_after_repair_keeps_row_legacy", legacyRowAfter === legacyRowBefore, { before: legacyRowBefore, after: legacyRowAfter });
    await shot(leg, "fa-12-legacy-row-unchanged");
    // Reopen, confirm, re-enter spend values, save.
    await leg.click('[data-testid="benefit-edit-r-1"]');
    await leg.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await leg.waitForTimeout(220);
    await leg.click('[data-testid="loyalty-legacy-repair-open"]');
    await leg.waitForSelector('[data-testid="loyalty-legacy-repair-confirmation"]');
    await leg.locator('[data-testid="loyalty-legacy-repair-confirmation"] button', { hasText: "تأیید تبدیل" }).click();
    await leg.waitForTimeout(350);
    await fillInput(leg, "-lp-increment", "1000000");
    await fillInput(leg, "-lp-points", "10");
    await clickSave(leg);
    await leg.waitForTimeout(300);
    const legacyRowSaved = norm(await rawText(leg.locator('[data-testid="benefit-row-r-1"]')));
    ok("fa.legacy.repaired_spend_save_summary", legacyRowSaved.includes(norm("10 امتیاز به ازای هر 1000000")),
      { legacyRowSaved, currencySuffixInLegacyTemplate: legacyRowSaved.includes(faSuffix) });
    await shot(leg, "fa-13-legacy-repaired-saved");
    await leg.close();

    // ================= EN desktop 1440 =================
    const enCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "en-US" });
    const en = await enCtx.newPage(); watch(en, "en");
    await openNew(en, "en");
    await openLoyalty(en);
    const enW = wrap(en);
    const enCheck = {
      title: norm(await rawText(en.locator('[data-testid="benefit-dialog"] h3'))),
      legends: (await enW.locator("legend").allInnerTexts()).map(t => norm(t)),
      labels: (await enW.locator("label").allInnerTexts()).map(t => norm(t)),
      policy: norm(await rawText(enW.locator('p[role="note"]'))),
    };
    ok("en.labels_localized", enCheck.title === "Loyalty points"
      && enCheck.legends[0] === "Points calculation"
      && enCheck.labels.includes("Fixed points") && enCheck.labels.includes("Per purchase amount")
      && enCheck.policy === "Points are calculated on eligible items; posting and redemption follow the platform loyalty program."
      && await en.locator('[data-testid="promotion-preview-loyalty"] select').count() === 0, enCheck);
    await fillInput(en, "-lp-points", "50");
    await clickSave(en);
    await en.waitForTimeout(300);
    const enRowFixed = norm(await rawText(en.locator('[data-testid="benefit-list"] li').first()));
    ok("en.save.fixed_summary", enRowFixed.includes("Loyalty points") && enRowFixed.includes("50 points"), enRowFixed);
    await page_add(en);
    await en.click('[data-testid="benefit-catalog-loyalty"]');
    await en.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await en.waitForTimeout(220);
    await clickSegment(en, "-lp-mode-multiplier");
    const enLabels = (await wrap(en).locator("label").allInnerTexts()).map(t => norm(t));
    const enSuffix = norm(await wrap(en).locator('input[data-testid$="-lp-increment"] + span').innerText());
    await fillInput(en, "-lp-increment", "1000000");
    await fillInput(en, "-lp-points", "10");
    await clickSave(en);
    await en.waitForTimeout(300);
    const enRowSpend = norm(await rawText(en.locator('[data-testid="benefit-list"] li').nth(1)));
    const enExpected = norm(`10 points per 1000000 ${enSuffix}`);
    ok("en.save.spend_summary_localized", enLabels.includes("For each purchase amount") && enLabels.includes("Points awarded")
      && enSuffix.length > 0 && enRowSpend.includes(enExpected), { enLabels, enSuffix, enRowSpend, enExpected });
    await shot(en, "en-01-two-loyalty-benefits");
    await en.locator('[data-testid^="benefit-edit-"]').nth(1).click();
    await en.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await en.waitForTimeout(220);
    const enReopen = { increment: await inputState(en, "-lp-increment"), points: await inputState(en, "-lp-points"), mode: await input(en, "-lp-mode-multiplier").isChecked() };
    ok("en.reopen.spend_localized_values", enReopen.mode && enReopen.increment.normalized === "1000000" && enReopen.points.normalized === "10", enReopen);
    await en.click('[data-testid="benefit-editor-cancel"]');
    await en.waitForTimeout(220);
    await en.close();

    // ================= RU desktop 1440 =================
    const ruCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "ru-RU" });
    const ru = await ruCtx.newPage(); watch(ru, "ru");
    await openNew(ru, "ru");
    await openLoyalty(ru);
    const ruW = wrap(ru);
    const ruCheck = {
      title: norm(await rawText(ru.locator('[data-testid="benefit-dialog"] h3'))),
      legends: (await ruW.locator("legend").allInnerTexts()).map(t => norm(t)),
      labels: (await ruW.locator("label").allInnerTexts()).map(t => norm(t)),
      policy: norm(await rawText(ruW.locator('p[role="note"]'))),
    };
    ok("ru.labels_localized", ruCheck.title === "Бонусные баллы"
      && ruCheck.legends[0] === "Расчёт баллов"
      && ruCheck.labels.includes("Фиксированные баллы") && ruCheck.labels.includes("За сумму покупки")
      && ruCheck.policy === "Баллы рассчитываются по подходящим товарам; начисление и использование регулируются программой лояльности платформы."
      && await ru.locator('[data-testid="promotion-preview-loyalty"] select').count() === 0, ruCheck);
    await fillInput(ru, "-lp-points", "50");
    await clickSave(ru);
    await ru.waitForTimeout(300);
    const ruRowFixed = norm(await rawText(ru.locator('[data-testid="benefit-list"] li').first()));
    ok("ru.save.fixed_summary", ruRowFixed.includes("Бонусные баллы") && ruRowFixed.includes("50 баллов"), ruRowFixed);
    await page_add(ru);
    await ru.click('[data-testid="benefit-catalog-loyalty"]');
    await ru.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await ru.waitForTimeout(220);
    await clickSegment(ru, "-lp-mode-multiplier");
    const ruSpendLabels = (await wrap(ru).locator("label").allInnerTexts()).map(t => norm(t));
    const ruSuffix = norm(await wrap(ru).locator('input[data-testid$="-lp-increment"] + span').innerText());
    await fillInput(ru, "-lp-increment", "1000000");
    await fillInput(ru, "-lp-points", "10");
    await clickSave(ru);
    await ru.waitForTimeout(300);
    const ruRowSpendRaw = await rawText(ru.locator('[data-testid="benefit-list"] li').nth(1));
    const ruRowSpend = norm(ruRowSpendRaw);
    ok("ru.save.spend_summary_localized", ruSpendLabels.includes("За каждые") && ruSpendLabels.includes("Начисляемые баллы")
      && ruSuffix.length > 0 && ruRowSpend.includes("10 баллов за") && /(?:1[\s ]?000[\s ]?000|1000000)/.test(ruRowSpend),
      { ruSpendLabels, ruSuffix, ruRowSpendRaw });
    await shot(ru, "ru-01-two-loyalty-benefits");
    await ru.locator('[data-testid^="benefit-edit-"]').nth(1).click();
    await ru.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await ru.waitForTimeout(220);
    const ruReopen = { increment: await inputState(ru, "-lp-increment"), points: await inputState(ru, "-lp-points"), mode: await input(ru, "-lp-mode-multiplier").isChecked() };
    ok("ru.reopen.spend_localized_values", ruReopen.mode && String(ruReopen.increment.normalized).replace(/\s/g, "") === "1000000" && ruReopen.points.normalized === "10", ruReopen);
    await ru.click('[data-testid="benefit-editor-cancel"]');
    await ru.waitForTimeout(220);
    await ru.close();

    // ================= FA mobile 390 =================
    const mobCtx = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: "fa-IR", isMobile: true, hasTouch: true });
    const mob = await mobCtx.newPage(); watch(mob, "mobile");
    await openNew(mob, "fa");
    await openLoyalty(mob);
    const mw = wrap(mob);
    const overflow1 = await mob.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth }));
    const wrapBox = await mw.boundingBox();
    const ptsBox = await input(mob, "-lp-points").boundingBox();
    const radBoxes = await mw.locator('[role="radiogroup"]').evaluateAll(els => els.map(e => ({ w: e.getBoundingClientRect().width, h: e.getBoundingClientRect().height })));
    ok("mobile.390.fixed_no_horizontal_overflow", overflow1.scrollWidth <= overflow1.clientWidth + 1
      && wrapBox && wrapBox.width <= 390 && ptsBox && ptsBox.x >= 0 && ptsBox.x + ptsBox.width <= 390
      && radBoxes.length === 1 && radBoxes[0].w > 100 && radBoxes[0].h > 20, { overflow1, wrapBox, ptsBox, radBoxes });
    await clickSegment(mob, "-lp-mode-multiplier");
    const overflow2 = await mob.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth }));
    const incBox2 = await input(mob, "-lp-increment").boundingBox();
    const suffixBox2 = await mw.locator('input[data-testid$="-lp-increment"] + span').boundingBox();
    const boxesDisjointM = (a, b) => a && b && (a.x + a.width <= b.x + 1 || b.x + b.width <= a.x + 1);
    ok("mobile.390.spend_no_overflow_suffix_visible", overflow2.scrollWidth <= overflow2.clientWidth + 1
      && incBox2 && incBox2.x >= 0 && incBox2.x + incBox2.width <= 390
      && suffixBox2 && suffixBox2.x >= 0 && suffixBox2.x + suffixBox2.width <= 390
      && boxesDisjointM(incBox2, suffixBox2),
      { overflow2, incBox2, suffixBox2 });
    await fillInput(mob, "-lp-increment", "1000000");
    await fillInput(mob, "-lp-points", "10");
    await shot(mob, "mobile-fa-01-spend-editor");
    await clickSave(mob);
    await mob.waitForTimeout(300);
    const mRow = norm(await rawText(mob.locator('[data-testid="benefit-list"] li').first()));
    const mOverflowAfter = await mob.evaluate(() => ({ scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth }));
    ok("mobile.390.save_row_no_overflow", mRow.includes(faSpendSummary)
      && mOverflowAfter.scrollWidth <= mOverflowAfter.clientWidth + 1, { mRow, faSpendSummary, mOverflowAfter });
    await mob.locator('[data-testid^="benefit-edit-"]').first().click();
    await mob.waitForSelector('[data-testid="benefit-editor-loyalty"]');
    await mob.waitForTimeout(220);
    const mReopen = { increment: await inputState(mob, "-lp-increment"), points: await inputState(mob, "-lp-points") };
    ok("mobile.390.reopen_values", mReopen.increment.normalized === "1000000" && mReopen.points.normalized === "10", mReopen);
    await shot(mob, "mobile-fa-02-reopen");
    await mob.close();

    // ================= Previous benefit regressions (FA desktop) =================
    const regCtx = await browser.newContext({ viewport: { width: 1440, height: 1000 }, locale: "fa-IR" });
    const reg = await regCtx.newPage(); watch(reg, "regression");
    await openNew(reg, "fa");
    // credit editor preserved
    await openCatalog(reg);
    await reg.click('[data-testid="benefit-catalog-cashback"]');
    await reg.waitForSelector('[data-testid="promotion-preview-cashback"]');
    await reg.waitForTimeout(220);
    const creditState = await reg.locator('[data-testid="promotion-preview-cashback"]').evaluate(el => ({
      radios: el.querySelectorAll('[role="radiogroup"]').length, selects: el.querySelectorAll("select").length,
    }));
    await reg.click('[data-testid="benefit-editor-cancel"]');
    await reg.waitForTimeout(220);
    ok("reg.credit_editor_preserved_two_groups_no_selects", creditState.radios === 2 && creditState.selects === 0, creditState);
    // percentage
    await page_add(reg);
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
      radios: el.querySelectorAll('[role="radiogroup"]').length, selects: el.querySelectorAll("select").length,
    }));
    await reg.locator('label:has(input[data-testid$="-ship-mode-percentage"])').click();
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
    // gift, tiered, set-price editors open and cancel cleanly
    const openAndCancel = async (catalogType, editorType) => {
      await page_add(reg);
      const card = reg.locator(`[data-testid="benefit-catalog-${catalogType}"]`);
      if (!(await card.count())) return "unavailable";
      await card.click();
      await reg.waitForSelector(`[data-testid="benefit-editor-${editorType}"]`);
      await reg.waitForTimeout(260);
      const open = await reg.locator(`[data-testid="benefit-editor-${editorType}"]`).count();
      await reg.click('[data-testid="benefit-editor-cancel"]');
      await reg.waitForTimeout(260);
      return open;
    };
    const giftOpen = await openAndCancel("gift-product", "gift-product");
    const tierOpen = await openAndCancel("tiered", "tiered");
    const priceOpen = await openAndCancel("set-price", "set-price");
    ok("reg.gift_tier_price_editors_open", giftOpen === 1 && tierOpen === 1 && (priceOpen === 1 || priceOpen === "unavailable"),
      { giftOpen, tierOpen, priceOpen });
    await shot(reg, "fa-regression-benefits");
    await reg.close(); await enCtx.close(); await ruCtx.close(); await faCtx.close(); await mobCtx.close(); await regCtx.close();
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

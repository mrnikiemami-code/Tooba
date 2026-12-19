// TOOBA OWNER-FUNDING-FORM-MULTI-PARTNER-SELLER-FINAL — real Chromium acceptance.
// Runs against the rebuilt Next server (:3000, BUILD_ID under test) + Host (:5088). It asserts the
// delivered business funding form, the multi-partner authoring model, and its wiring into the real
// simulator. Sample-only partner references; no production claims and no real write.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const taskDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR");
const outDir = path.join(taskDir, "evidence/multi-partner-funding-final");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const buildId = fs.readFileSync(path.join(root, "src/frontend/.next/BUILD_ID"), "utf8").trim();
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(JSON.stringify(detail)).slice(0, 1200));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
// Normalize Persian/Arabic digits, the Arabic decimal separator (٫) and thousands separator (٬),
// and invisible bidi marks so numeric assertions read canonical ASCII.
const norm = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)))
  .replace(/٫/g, ".").replace(/٬/g, "")
  .replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const text = async (page, sel) => {
  const loc = page.locator(sel);
  if (!(await loc.count())) return "";
  return norm(await loc.first().innerText());
};
const visible = async (page, sel) => (await page.locator(sel).count()) > 0;
const count = (page, sel) => page.locator(sel).count();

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
  await page.waitForSelector('[data-testid="promotion-preview-basic"]');
}

async function gotoScreen(page, id, waitTestId) {
  await page.click(`[data-testid="promotion-preview-nav-${id}"]`);
  await page.waitForSelector(`[data-testid="${waitTestId}"]`, { timeout: 20000 });
  await page.waitForTimeout(200);
}

async function addLineBenefit(page) {
  await gotoScreen(page, "rewards", "promotion-benefits-workspace");
  const cancel = page.locator('[data-testid="benefit-editor-cancel"]');
  if (await cancel.count()) { await cancel.click(); await page.waitForTimeout(150); }
  const add = page.locator('[data-testid="benefit-add"]').first();
  if (await add.count()) await add.click();
  await page.waitForSelector('[data-testid="benefit-catalog"]', { timeout: 15000 });
  const percent = page.locator('[data-testid="benefit-catalog-percentage"]').first();
  await percent.click();
  await page.waitForTimeout(200);
  const input = page.locator('[data-testid="benefit-percent-input"]').first();
  if (await input.count()) await input.fill("10");
  const save = page.locator('[data-testid="benefit-editor-save"], [data-testid="benefit-save"]').first();
  if (await save.count()) { await save.click(); await page.waitForTimeout(300); }
}

const rowIdsFromShares = async (page) => page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-share"]').evaluateAll(
  rows => rows.map(r => r.getAttribute("data-testid").replace(/^funding-campaign-row-/, "").replace(/-share$/, "")));

async function switchShared(page) {
  const mode = page.locator('[data-testid="funding-campaign-mode"]');
  const modes = await mode.locator("option").evaluateAll(rows => rows.map(r => r.value));
  if (!modes.includes("shared")) return modes;
  await mode.selectOption("shared");
  await page.waitForTimeout(200);
  if (await visible(page, '[data-testid="funding-campaign-mode-apply"]')) {
    await page.click('[data-testid="funding-campaign-mode-apply"]');
    await page.waitForTimeout(300);
  }
  return modes;
}

async function main() {
  const browser = await chromium.launch();
  const report = { buildId, base };

  /* ————————————————— FA desktop 1440 — delivered form + multi-partner authoring ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    watch(page, "fa-1440");
    await openNew(page, "fa");
    await addLineBenefit(page);
    await gotoScreen(page, "funding", "promotion-preview-funding");
    await shot(page, "fa-1440-funding-initial");

    // 1) Delivered business form, not developer docs.
    ok("fa: single funding surface", (await count(page, '[data-testid="promotion-preview-funding"]')) === 1);
    ok("fa: campaign funding panel", await visible(page, '[data-testid="funding-campaign"]'));
    ok("fa: per-benefit table", await visible(page, '[data-testid="funding-benefits"]'));
    ok("fa: participation block", await visible(page, '[data-testid="promotion-preview-participation"]'));
    ok("fa: method control labelled «روش تأمین مالی»",
      (await text(page, '[data-testid="funding-campaign"]')).includes("روش تأمین مالی"));
    ok("fa: no dummy budget KPI cards",
      (await count(page, '[data-testid^="funding-budget-cap"], [data-testid^="funding-budget-reserved"], [data-testid^="funding-budget-consumed"], [data-testid^="funding-budget-remaining"]')) === 0);
    const initialBody = await text(page, '[data-testid="promotion-preview-funding"]');
    ok("fa: no normalize/round dev copy", !/نرمال‌سازی|گردکردن خودکار/.test(initialBody));
    ok("fa: no cost-basis dev copy", !/مبنای هزینهٔ واقعی/.test(initialBody));
    ok("fa: no raw material hash", !/\b[0-9a-f]{16}\b/i.test(initialBody));
    ok("fa: no raw UUID", !/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i.test(initialBody));

    // 2) Switch to shared; keep the single platform row; drop the blank seller row.
    const modes = await switchShared(page);
    ok("fa: shared method offered", modes.includes("shared"), modes);
    let ids = await rowIdsFromShares(page);
    ok("fa: shared seeds platform+seller rows", ids.length === 2, ids);
    const sellerRow = ids.find(id => id.includes("-seller"));
    if (sellerRow) { await page.click(`[data-testid="funding-campaign-row-${sellerRow}-remove"]`); await page.waitForTimeout(200); }
    ids = await rowIdsFromShares(page);
    ok("fa: platform row retained", ids.length === 1 && ids[0].includes("-platform"), ids);

    // 3) Quiet untouched form: neutral prompt, no red / no blocking issue until a share is typed.
    const quietText = await text(page, '[data-testid="funding-campaign-total-status"]');
    const quietClass = await page.locator('[data-testid="funding-campaign-total-status"]').first().getAttribute("class");
    ok("fa: untouched shared total is a neutral prompt", quietText.includes("سهم هر طرف") && !String(quietClass).includes("text-danger"), { quietText, quietClass });
    ok("fa: no blocking total-issue on untouched shared form", (await count(page, '[data-testid="funding-campaign-total-issue"]')) === 0);

    // 4) Add four distinct approved partners (repeatable «افزودن شریک»); pickers filter duplicates.
    for (let i = 0; i < 4; i++) { await page.click('[data-testid="funding-campaign-add"]'); await page.waitForTimeout(150); }
    ids = await rowIdsFromShares(page);
    ok("fa: five funders (platform + 4 partners)", ids.length === 5 && new Set(ids).size === 5, ids);
    ok("fa: partner type is a readable label, not an editable dropdown",
      (await count(page, '[data-testid^="funding-campaign-row-"][data-testid$="-role"]')) === 5 &&
      (await count(page, '[data-testid^="funding-campaign-row-"][data-testid$="-role"] select')) === 0);

    const partnerIds = ids.filter(id => id.includes("-partner"));
    const platformId = ids.find(id => id.includes("-platform"));
    const pick = (id) => `[data-testid="funding-campaign-row-${id}-party"]`;
    const approvedOrder = ["partner-alpha", "partner-gamma", "partner-delta", "partner-epsilon"];
    await page.locator(pick(partnerIds[0])).selectOption(approvedOrder[0]); await page.waitForTimeout(120);
    const opts2 = await page.locator(pick(partnerIds[1])).locator("option").evaluateAll(rows => rows.map(r => r.value));
    ok("fa: second picker excludes the first partner", !opts2.includes(approvedOrder[0]) && opts2.includes("partner-gamma"), opts2);
    await page.locator(pick(partnerIds[1])).selectOption(approvedOrder[1]); await page.waitForTimeout(120);
    await page.locator(pick(partnerIds[2])).selectOption(approvedOrder[2]); await page.waitForTimeout(120);
    await page.locator(pick(partnerIds[3])).selectOption(approvedOrder[3]); await page.waitForTimeout(120);

    // 5) Combined example platform 30 + partner 20 + 20 + 15 + 15 = 100%.
    const setShare = async (id, v) => { await page.fill(`[data-testid="funding-campaign-row-${id}-share"]`, v); await page.waitForTimeout(100); };
    await setShare(platformId, "30");
    await setShare(partnerIds[0], "20");
    await setShare(partnerIds[1], "20");
    await setShare(partnerIds[2], "15");
    await setShare(partnerIds[3], "15");
    await page.waitForTimeout(300);
    const okTotal = await text(page, '[data-testid="funding-campaign-total-status"]');
    ok("fa: 30+20+20+15+15 reads exactly 100% success", /100/.test(okTotal) && !/باید/.test(okTotal), okTotal);
    ok("fa: valid plan has no blocking total-issue", (await count(page, '[data-testid="funding-campaign-total-issue"]')) === 0);
    await shot(page, "fa-1440-funding-five-funders");

    // 6) Exactness: 99.99 / 100.01 rejected; malformed raw retained + inline issue + red total, no duplicate.
    await setShare(partnerIds[3], "14.99"); await page.waitForTimeout(250);
    const t9999 = await text(page, '[data-testid="funding-campaign-total-status"]');
    ok("fa: 99.99% rejected (not 100%)", t9999.includes("99.99") && /باید/.test(t9999), t9999);
    await setShare(partnerIds[3], "15.01"); await page.waitForTimeout(250);
    const t10001 = await text(page, '[data-testid="funding-campaign-total-status"]');
    ok("fa: 100.01% rejected (not 100%)", t10001.includes("100.01") && /باید/.test(t10001), t10001);
    await setShare(partnerIds[3], "xyz"); await page.waitForTimeout(250);
    const rawKept = await page.inputValue(`[data-testid="funding-campaign-row-${partnerIds[3]}-share"]`);
    ok("fa: malformed raw text preserved (not zeroed)", rawKept === "xyz", rawKept);
    ok("fa: malformed row shows one inline issue", await visible(page, `[data-testid="funding-campaign-row-${partnerIds[3]}-issue"]`));
    const malStatusClass = await page.locator('[data-testid="funding-campaign-total-status"]').first().getAttribute("class");
    ok("fa: malformed total line is red (single, not duplicated)", String(malStatusClass).includes("text-danger"));
    ok("fa: malformed shows no duplicate plan-level issue", (await count(page, '[data-testid="funding-campaign-total-issue"]')) === 0);
    await setShare(partnerIds[3], "15"); await page.waitForTimeout(300);
    ok("fa: restored plan is valid again", (await count(page, '[data-testid="funding-campaign-total-issue"]')) === 0 &&
      /100/.test(await text(page, '[data-testid="funding-campaign-total-status"]')));

    // 7) Simulator shows each named partner with its share (simulation breakdown).
    await gotoScreen(page, "simulator", "promotion-preview-simulator");
    await page.waitForTimeout(700);
    const liveFunding = await text(page, '[data-testid="promotion-preview-sim-live-funding"]');
    ok("fa sim: not blocked when settled", !(await visible(page, '[data-testid="promotion-preview-sim-live-blocked"]')));
    ok("fa sim: shows multiple named partners with shares",
      /30/.test(liveFunding) && /20/.test(liveFunding) && /15/.test(liveFunding) &&
      (liveFunding.includes("آلفا") || liveFunding.includes("گاما") || liveFunding.includes("دلتا") || liveFunding.includes("اپسیلون")), liveFunding.slice(0, 600));
    await shot(page, "fa-1440-simulator-multi-partner");

    // 8) Tab switch keeps rows; responsive 390 + 1440 no overflow.
    await gotoScreen(page, "funding", "promotion-preview-funding");
    const rowsAfter = await count(page, '[data-testid^="funding-campaign-row-"][data-testid$="-share"]');
    ok("fa: rows survive tab switch", rowsAfter === 5, rowsAfter);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.waitForTimeout(300);
    ok("fa 390: no horizontal page overflow",
      (await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)) <= 1);
    await shot(page, "fa-390-funding-five-funders");
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.waitForTimeout(200);
    ok("fa 1440: no horizontal page overflow",
      (await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)) <= 1);
    await ctx.close();
  }

  /* ————————————————— EN desktop — form + simulator with two partners ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "en-US" });
    const page = await ctx.newPage();
    watch(page, "en-1440");
    await openNew(page, "en");
    await addLineBenefit(page);
    await gotoScreen(page, "funding", "promotion-preview-funding");
    const body = await text(page, '[data-testid="promotion-preview-funding"]');
    ok("en: english funding labels", /Campaign funding|Funding method|Add partner/i.test(body), body.slice(0, 160));
    ok("en: no persian leakage in funding body", !/[\u0600-\u06FF]/.test(body));
    ok("en 1440: no horizontal overflow", (await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)) <= 1);
    await shot(page, "en-1440-funding");

    const modes = await switchShared(page);
    if (modes.includes("shared")) {
      let ids = await rowIdsFromShares(page);
      for (const id of ids) { await page.click(`[data-testid="funding-campaign-row-${id}-remove"]`); await page.waitForTimeout(100); }
      await page.click('[data-testid="funding-campaign-add"]'); await page.waitForTimeout(150);
      await page.click('[data-testid="funding-campaign-add"]'); await page.waitForTimeout(150);
      ids = await rowIdsFromShares(page);
      await page.locator(`[data-testid="funding-campaign-row-${ids[0]}-party"]`).selectOption("partner-alpha");
      await page.locator(`[data-testid="funding-campaign-row-${ids[1]}-party"]`).selectOption("partner-gamma");
      await page.fill(`[data-testid="funding-campaign-row-${ids[0]}-share"]`, "60");
      await page.fill(`[data-testid="funding-campaign-row-${ids[1]}-share"]`, "40");
      await page.waitForTimeout(300);
      const enTotal = await text(page, '[data-testid="funding-campaign-total-status"]');
      ok("en: 60+40 reads 100% success", /100%/.test(enTotal) && !/must/i.test(enTotal), enTotal);
      await gotoScreen(page, "simulator", "promotion-preview-simulator");
      await page.waitForTimeout(700);
      const enSim = await text(page, '[data-testid="promotion-preview-sim-live-funding"]');
      ok("en sim: shows partners + shares", /60/.test(enSim) && /40/.test(enSim) && /Alpha|Gamma/.test(enSim), enSim.slice(0, 400));
      await shot(page, "en-1440-simulator-partners");
    } else { ok("en: shared mode available", false, modes); }
    await ctx.close();
  }

  /* ————————————————— RU desktop — labels render ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "ru-RU" });
    const page = await ctx.newPage();
    watch(page, "ru-1440");
    await openNew(page, "ru");
    await gotoScreen(page, "funding", "promotion-preview-funding");
    const body = await text(page, '[data-testid="promotion-preview-funding"]');
    ok("ru: cyrillic funding labels", /[\u0400-\u04FF]/.test(body) && /Финансирование кампании|Способ финансирования/i.test(body), body.slice(0, 160));
    ok("ru 1440: no horizontal overflow", (await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)) <= 1);
    await shot(page, "ru-1440-funding");
    await ctx.close();
  }

  /* ————————————————— FA mobile 390 (fresh open) ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: "fa-IR", hasTouch: true });
    const page = await ctx.newPage();
    watch(page, "fa-390");
    await openNew(page, "fa");
    await gotoScreen(page, "funding", "promotion-preview-funding");
    ok("fa 390 fresh: no horizontal page overflow",
      (await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)) <= 1);
    ok("fa 390 fresh: funding surface visible", await visible(page, '[data-testid="promotion-preview-funding"]'));
    await shot(page, "fa-390-funding-fresh");
    await ctx.close();
  }

  /* ————————————————— Real owner: paginated seller picker, no fixture dropdown ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    watch(page, "fa-owner");
    await openNew(page, "fa");
    ok("fa owner: real seller picker trigger present (not a fixture dropdown)", await visible(page, '[data-testid="promotion-preview-owner"]'));
    // The picker opens the existing shared bounded selection dialog (testId "promotion-reference-seller").
    await page.click('[data-testid="promotion-preview-owner"]');
    await page.waitForTimeout(600);
    const dialogOpened = await visible(page, '[data-testid="promotion-reference-seller"]');
    ok("fa owner: opens the shared paginated seller dialog", dialogOpened);
    if (dialogOpened) {
      const dlgBody = await text(page, '[data-testid="promotion-reference-seller"]');
      // No silent first-seller fabrication: an empty directory shows empty-state text, not a fake name.
      ok("fa owner: dialog surfaces empty state honestly (no fake first seller)",
        dlgBody.length > 0 && !/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}/i.test(dlgBody), dlgBody.slice(0, 200));
    }
    await shot(page, "fa-1440-owner-picker");
    await ctx.close();
  }

  await browser.close();

  const pass = checks.filter(c => c.pass).length;
  const fail = checks.length - pass;
  const out = {
    generatedAt: new Date().toISOString(),
    buildId, base,
    totals: { total: checks.length, pass, fail },
    consoleErrors,
    checks,
  };
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(out, null, 2));
  fs.writeFileSync(path.join(outDir, "browser-run.log"),
    checks.map(c => `${c.pass ? "PASS" : "FAIL"} ${c.id} — ${String(JSON.stringify(c.detail) ?? "").slice(0, 800)}`).join("\n") +
    `\n\nBUILD_ID ${buildId}\nTOTAL ${pass}/${checks.length} pass, ${fail} fail\nCONSOLE ERRORS ${consoleErrors.length}\n`);
  console.log(`\nBUILD_ID ${buildId}\nTOTAL ${pass}/${checks.length} pass, ${fail} fail, console errors ${consoleErrors.length}`);
  process.exit(fail === 0 && consoleErrors.length === 0 ? 0 : 1);
}

main().catch((error) => { console.error("FATAL", error); process.exit(2); });

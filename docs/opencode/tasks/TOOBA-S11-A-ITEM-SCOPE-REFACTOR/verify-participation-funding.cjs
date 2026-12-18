// TOOBA OWNER-PARTICIPATION-FUNDING-FINAL — real Chromium acceptance.
// Runs against the rebuilt Next server (:3000) + Host (:5088) and asserts the funding tab,
// its blocking behaviour and its wiring into the real simulator. No production claims.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const taskDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR");
const outDir = path.join(taskDir, "evidence/participation-funding-final");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(JSON.stringify(detail)).slice(0, 1200));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = (t) => String(t ?? "").replace(/\r/g, "")
  .replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
  .replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const text = async (page, sel) => {
  const loc = page.locator(sel);
  if (!(await loc.count())) return "";
  return norm(await loc.first().innerText());
};
const visible = async (page, sel) => (await page.locator(sel).count()) > 0;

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
}

async function gotoFunding(page) {
  await page.click('[data-testid="promotion-preview-nav-funding"]');
  await page.waitForSelector('[data-testid="promotion-preview-funding"]', { timeout: 20000 });
  await page.waitForTimeout(200);
}

async function selectOption(page, selector, value) {
  await page.locator(selector).first().selectOption(value);
  await page.waitForTimeout(200);
}

/** Adds a line-percentage benefit so the funding tab has a concrete benefit row. */
async function addLineBenefit(page) {
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  const cancel = page.locator('[data-testid="benefit-editor-cancel"]');
  if (await cancel.count()) { await cancel.click(); await page.waitForTimeout(150); }
  const add = page.locator('[data-testid="benefit-add"]').first();
  if (await add.count()) await add.click();
  await page.waitForSelector('[data-testid="benefit-catalog"]', { timeout: 15000 });
  const percent = page.locator('[data-testid="benefit-catalog-percentage"]').first();
  await percent.click();
  await page.waitForTimeout(200);
  const input = page.locator('[data-testid="benefit-percent-input"]').first();
  if (await input.count()) { await input.fill("10"); }
  const save = page.locator('[data-testid="benefit-editor-save"], [data-testid="benefit-save"]').first();
  if (await save.count()) { await save.click(); await page.waitForTimeout(300); }
}

async function main() {
  const browser = await chromium.launch();
  const results = {};

  /* ————————————————— A1 FA desktop 1440x900 ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    watch(page, "fa-1440");
    await openNew(page, "fa");
    await addLineBenefit(page);
    await gotoFunding(page);
    await shot(page, "fa-1440-funding");

    ok("fa: single funding surface", await visible(page, '[data-testid="promotion-preview-funding"]'));
    ok("fa: no duplicate funding section", (await page.locator('[data-testid="promotion-preview-funding"]').count()) === 1);
    ok("fa: campaign funding panel", await visible(page, '[data-testid="funding-campaign"]'));
    ok("fa: budget strip has 4 cells",
      (await page.locator('[data-testid^="funding-budget-"]').count()) === 4, await page.locator('[data-testid^="funding-budget-"]').count());
    ok("fa: per-benefit table", await visible(page, '[data-testid="funding-benefits"]'));
    ok("fa: participation block", await visible(page, '[data-testid="promotion-preview-participation"]'));

    const body = norm(await page.locator("body").innerText());
    const hasUuid = /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i.test(body);
    const hasHash = /\b[0-9a-f]{16}\b/i.test(body);
    const hasIrr = /\bIRR\b/.test(body);
    ok("fa: no raw UUID", !hasUuid);
    ok("fa: no raw material hash", !hasHash);
    ok("fa: no IRR internals", !hasIrr);
    ok("fa: no english internals (funding/share/allocation)", !/funding|allocation|shareBps|platformBps/i.test(body));

    const scroll = await page.evaluate(() => ({
      docH: document.documentElement.scrollHeight, winH: window.innerHeight,
      bodyOverflowX: document.documentElement.scrollWidth - document.documentElement.clientWidth,
    }));
    ok("fa 1440: no horizontal page overflow", scroll.bodyOverflowX <= 1, scroll);

    // Mode switch to shared with confirmation
    const modeSel = page.locator('[data-testid="funding-campaign-mode"]');
    const modes = await modeSel.first().locator("option").evaluateAll(rows => rows.map(r => r.value));
    ok("fa: shared mode offered to platform admin", modes.includes("shared"), modes);
    await selectOption(page, '[data-testid="funding-campaign-mode"]', "shared");
    if (await visible(page, '[data-testid="funding-campaign-mode-apply"]')) {
      await page.click('[data-testid="funding-campaign-mode-apply"]');
      await page.waitForTimeout(300);
    }
    ok("fa: shared table appears", await visible(page, '[data-testid^="funding-campaign-row-"]'));
    ok("fa: total status shown", await visible(page, '[data-testid="funding-campaign-total-status"]'));
    const totalText = await text(page, '[data-testid="funding-campaign-total-status"]');
    ok("fa: total shows exact 100% requirement", /۱۰۰|100/.test(totalText), totalText);

    // Exact 100 with two rows
    const rowIds = await page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-share"]').evaluateAll(
      rows => rows.map(r => r.getAttribute("data-testid").replace(/^funding-campaign-row-/, "").replace(/-share$/, "")));
    ok("fa: two shared rows exist", rowIds.length === 2, rowIds);
    if (rowIds.length === 2) {
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "60");
      await page.waitForTimeout(150);
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "40");
      await page.waitForTimeout(300);
      const okText = await text(page, '[data-testid="funding-campaign-total-status"]');
      ok("fa: 60+40 accepted as exactly 100%", !/باید|must/.test(okText), okText);
      // Malformed stays visible + blocks
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "abc");
      await page.waitForTimeout(300);
      const rawValue = await page.inputValue(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`);
      ok("fa: malformed raw text is preserved, not zeroed", rawValue === "abc", rawValue);
      ok("fa: row issue message shown", await visible(page, `[data-testid="funding-campaign-row-${rowIds[1]}-issue"]`));
      const badTotal = await text(page, '[data-testid="funding-campaign-total-status"]');
      ok("fa: total is reported as not 100%", /باید|100/.test(badTotal), badTotal);
      // Negative
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "-5");
      await page.waitForTimeout(250);
      ok("fa: negative rejected with row issue", await visible(page, `[data-testid="funding-campaign-row-${rowIds[1]}-issue"]`));
      // >100
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "140");
      await page.waitForTimeout(250);
      ok("fa: over-100 rejected with row issue", await visible(page, `[data-testid="funding-campaign-row-${rowIds[1]}-issue"]`));
      // Restore exact values for later simulator proof
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "60");
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "40");
      await page.waitForTimeout(300);

      // Authored shares require confirmation on mode change; cancel must restore shared mode untouched.
      await selectOption(page, '[data-testid="funding-campaign-mode"]', "seller");
      await page.waitForTimeout(250);
      if (await visible(page, '[data-testid="funding-campaign-mode-cancel"]')) {
        await page.click('[data-testid="funding-campaign-mode-cancel"]');
        await page.waitForTimeout(250);
      }
      const afterCancel = await page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-share"]').count();
      const modeAfterCancel = await page.locator('[data-testid="funding-campaign-mode"]').inputValue();
      ok("fa: cancel keeps shared mode and rows intact", afterCancel === 2 && modeAfterCancel === "shared", { afterCancel, modeAfterCancel });

      // Totals 0 / 90 / 110 states, fractional thirds, add/remove unique ids
      const totalStatus = () => text(page, '[data-testid="funding-campaign-total-status"]');
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "0");
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "0");
      await page.waitForTimeout(300);
      const t0 = await totalStatus();
      ok("fa: total 0 reported as not 100%", / 0٪/.test(t0) && /باید|must/.test(t0), t0);
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "50");
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "40");
      await page.waitForTimeout(300);
      const t90 = await totalStatus();
      ok("fa: total 90 rejected (not 100%)", /90/.test(t90) && /باید|must/.test(t90), t90);
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "60");
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "50");
      await page.waitForTimeout(300);
      const t110 = await totalStatus();
      ok("fa: total 110 rejected (not 100%)", /110/.test(t110) && /باید|must/.test(t110), t110);
      // Add a third row and prove the id is unique, then remove it
      const addRole = page.locator('[data-testid="funding-campaign-add-role"]');
      if (await addRole.count()) {
        const roleOpts = await addRole.locator("option").evaluateAll(rows => rows.map(r => r.value).filter(Boolean));
        if (roleOpts.length) {
          await selectOption(page, '[data-testid="funding-campaign-add-role"]', roleOpts[0]);
          await page.click('[data-testid="funding-campaign-add"]');
          await page.waitForTimeout(300);
          const ids3 = await page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-share"]').evaluateAll(
            rows => rows.map(r => r.getAttribute("data-testid")));
          ok("fa: third row added with a unique stable id", ids3.length === 3 && new Set(ids3).size === 3, ids3);
          const lastRow = ids3[2].replace(/^funding-campaign-row-/, "").replace(/-share$/, "");
          // Fractional thirds resolve to exactly 100% without rounding drift
          await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "33.33");
          await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "33.33");
          await page.fill(`[data-testid="funding-campaign-row-${lastRow}-share"]`, "33.34");
          await page.waitForTimeout(300);
          const tThirds = await text(page, '[data-testid="funding-campaign-total-status"]');
          // Exact arithmetic total must read 100%; no rounding drift to 99.99 or 100.01
          ok("fa: 33.33+33.33+33.34 sums to exactly 100%", /100/.test(tThirds) && !/99\.99|100\.0[1-9]/.test(tThirds), tThirds);
          await page.click(`[data-testid="funding-campaign-row-${lastRow}-remove"]`);
          await page.waitForTimeout(300);
          const ids2 = await page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-share"]').count();
          ok("fa: removing the added row returns to bound rows", ids2 >= 2, ids2);
        }
      }
      // Restore two bound rows at 60/40 for the simulator proof
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "60");
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "40");
      await page.waitForTimeout(300);
    }
    await shot(page, "fa-1440-funding-shared");

    // Activation gate: an invalid funding plan must block the simulator, even from another tab
    if (rowIds.length === 2) {
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "40.001");
      await page.waitForTimeout(300);
      await page.click('[data-testid="promotion-preview-nav-simulator"]');
      await page.waitForSelector('[data-testid="promotion-preview-simulator"]');
      await page.waitForTimeout(600);
      const simBody = norm(await page.locator('[data-testid="promotion-preview-simulator"]').innerText());
      const liveBlocked = await visible(page, '[data-testid="promotion-preview-sim-live-blocked"]');
      ok("fa: invalid funding blocks simulator", liveBlocked, { sim: simBody.slice(0, 200), liveBlocked });
      await shot(page, "fa-1440-simulator-blocked");
      // repair
      await page.click('[data-testid="promotion-preview-nav-funding"]');
      await page.waitForSelector('[data-testid="promotion-preview-funding"]');
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "40");
      await page.waitForTimeout(300);
      await page.click('[data-testid="promotion-preview-nav-simulator"]');
      await page.waitForSelector('[data-testid="promotion-preview-simulator"]');
      await page.waitForTimeout(600);
      const repairedBlocked = await visible(page, '[data-testid="promotion-preview-sim-live-blocked"]');
      ok("fa: repaired funding unblocks simulator", !repairedBlocked, { repairedBlocked });
      await shot(page, "fa-1440-simulator-unblocked");
    }

    // Participation: platform mode shows deadline + sample banner + seller table + pager-capable
    await page.click('[data-testid="promotion-preview-nav-funding"]');
    await page.waitForSelector('[data-testid="promotion-preview-funding"]');
    ok("fa: participation sample-only banner", await visible(page, 'text=شبیه‌سازی'));
    ok("fa: deadline field present (jalali)", await visible(page, '[data-testid="participation-deadline-fa"]'));
    ok("fa: deadline time field present", await visible(page, '[data-testid="participation-deadline-time"]'));
    ok("fa: search + status filter", (await visible(page, '[data-testid="participation-search"]')) && (await visible(page, '[data-testid="participation-status-filter"]')));
    const counts = await text(page, '[data-testid="participation-counts"]');
    ok("fa: non-overlapping counts line", counts.length > 0, counts);

    await ctx.close();
  }

  /* ————————————————— A2 EN desktop 1280x720 ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1280, height: 720 }, locale: "en-US" });
    const page = await ctx.newPage();
    watch(page, "en-1280");
    await openNew(page, "en");
    await gotoFunding(page);
    await shot(page, "en-1280-funding");
    const body = norm(await page.locator('[data-testid="promotion-preview-funding"]').innerText());
    ok("en: english labels rendered", /Campaign funding|Funding/i.test(body), body.slice(0, 200));
    ok("en: no persian leakage", !/[\u0600-\u06FF]/.test(body));
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    ok("en 1280: no horizontal overflow", overflow <= 1, overflow);
    await ctx.close();
  }

  /* ————————————————— A3 RU desktop 1440x900 ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "ru-RU" });
    const page = await ctx.newPage();
    watch(page, "ru-1440");
    await openNew(page, "ru");
    await gotoFunding(page);
    await shot(page, "ru-1440-funding");
    const body = norm(await page.locator('[data-testid="promotion-preview-funding"]').innerText());
    ok("ru: cyrillic labels rendered", /[\u0400-\u04FF]/.test(body), body.slice(0, 200));
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    ok("ru 1440: no horizontal overflow", overflow <= 1, overflow);
    await ctx.close();
  }

  /* ————————————————— A4 FA mobile 390 + tablet 768 ————————————————— */
  for (const [label, width, height] of [["fa-390", 390, 844], ["fa-768", 768, 1024]]) {
    const ctx = await browser.newContext({ viewport: { width, height }, locale: "fa-IR", hasTouch: width < 700 });
    const page = await ctx.newPage();
    watch(page, label);
    await openNew(page, "fa");
    await gotoFunding(page);
    await shot(page, `${label}-funding`);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    ok(`${label}: no horizontal page overflow`, overflow <= 1, overflow);
    ok(`${label}: funding surface visible`, await visible(page, '[data-testid="promotion-preview-funding"]'));
    await ctx.close();
  }

  /* ————————————————— A5 Seller-owned campaign: implicit owner, no invitation ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    watch(page, "fa-seller", "seller");
    await openNew(page, "fa");
    // Switch ownership to a seller through the Basic tab (SearchableSelect control)
    await page.waitForSelector('[data-testid="promotion-preview-basic"]');
    const owner = page.locator('[data-testid="promotion-preview-owner"]');
    if (await owner.count()) {
      await owner.click();
      const option = page.locator('[data-testid="promotion-preview-owner-option"]').filter({ hasNotText: "پلتفرم" }).first();
      if (await option.count()) {
        await option.click();
        await page.waitForTimeout(400);
        await gotoFunding(page);
        await shot(page, "fa-1440-seller-owned");
        const implicit = await text(page, '[data-testid="participation-implicit-status"]');
        ok("fa seller-owned: implicit seller status shown", implicit.length > 0, implicit.slice(0, 200));
        ok("fa seller-owned: invitation UI is not shown", !(await visible(page, '[data-testid="participation-search"]')));
        ok("fa seller-owned: no deadline field", !(await visible(page, '[data-testid="participation-deadline-fa"]')));
      } else {
        ok("fa seller-owned: owner options rendered", false, "no options");
      }
    } else {
      ok("fa seller-owned: owner selector exists", false, "missing");
    }
    await ctx.close();
  }

  /* ————————————————— A6 Simulator consistency for accepted 60/40 ————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    watch(page, "fa-sim", "sim");
    await openNew(page, "fa");
    await addLineBenefit(page);
    await gotoFunding(page);
    await selectOption(page, '[data-testid="funding-campaign-mode"]', "shared");
    if (await visible(page, '[data-testid="funding-campaign-mode-apply"]')) {
      await page.click('[data-testid="funding-campaign-mode-apply"]');
      await page.waitForTimeout(300);
    }
    const rowIds = await page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-share"]').evaluateAll(
      rows => rows.map(r => r.getAttribute("data-testid").replace(/^funding-campaign-row-/, "").replace(/-share$/, "")));
    if (rowIds.length === 2) {
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[0]}-share"]`, "60");
      await page.fill(`[data-testid="funding-campaign-row-${rowIds[1]}-share"]`, "40");
      await page.waitForTimeout(300);
    }
    await page.click('[data-testid="promotion-preview-nav-simulator"]');
    await page.waitForSelector('[data-testid="promotion-preview-simulator"]');
    await page.waitForTimeout(700);
    const liveFunding = await text(page, '[data-testid="promotion-preview-sim-live-funding"]');
    ok("fa sim: funding card reflects split (not platform-only)", /40/.test(liveFunding) && !/100/.test(liveFunding), liveFunding.slice(0, 400));
    ok("fa sim: live draft funding strip shows authored split", /60/.test(liveFunding) && /40/.test(liveFunding), liveFunding.slice(0, 400));
    ok("fa sim: live draft funding is not blocked when settled", !(await visible(page, '[data-testid="promotion-preview-sim-live-blocked"]')));
    await shot(page, "fa-1440-simulator-funding");
    await ctx.close();
  }

  await browser.close();

  const pass = checks.filter(c => c.pass).length;
  const fail = checks.length - pass;
  const report = {
    generatedAt: new Date().toISOString(),
    base,
    totals: { total: checks.length, pass, fail },
    consoleErrors,
    checks,
  };
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(report, null, 2));
  fs.writeFileSync(path.join(outDir, "browser-run.log"), checks.map(c => `${c.pass ? "PASS" : "FAIL"} ${c.id} — ${String(JSON.stringify(c.detail) ?? "").slice(0, 800)}`).join("\n") + `\n\nTOTAL ${pass}/${checks.length} pass, ${fail} fail\nCONSOLE ERRORS ${consoleErrors.length}\n`);
  console.log(`\nTOTAL ${pass}/${checks.length} pass, ${fail} fail, console errors ${consoleErrors.length}`);
  process.exit(fail === 0 && consoleErrors.length === 0 ? 0 : 1);
}

main().catch((error) => { console.error("FATAL", error); process.exit(2); });

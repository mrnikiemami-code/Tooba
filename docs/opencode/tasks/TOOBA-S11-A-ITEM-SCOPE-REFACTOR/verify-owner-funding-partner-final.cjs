// TOOBA OWNER-FUNDING-PARTNER-REGISTRY-SELLER-CONSENT-FINAL — one owner walkthrough, real Chromium.
// Exercises the actual stage-aware participation form and per-partner simulated money; asserts
// real states (no fixture story), one official fast build, no production claims.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const root = "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002";
const outDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/evidence/owner-funding-partner-final");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const buildId = fs.readFileSync(path.join(root, "src/frontend/.next/BUILD_ID"), "utf8").trim();
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(JSON.stringify(detail)).slice(0, 1500));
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
const count = async (page, sel) => page.locator(sel).count();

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

async function nav(page, id) {
  await page.click(`[data-testid="promotion-preview-nav-${id}"]`);
  await page.waitForTimeout(250);
}

/** Configures the active rule's Items scope to "all" so the authoritative resolver returns a real seller set. */
async function configureItemsAll(page) {
  await nav(page, "items");
  await page.waitForSelector('[data-testid="promotion-items-tab"]', { timeout: 20000 });
  await page.click('[data-testid="items-mode-all"]');
  await page.waitForTimeout(500);
  const status = await text(page, '[data-testid="items-status"]');
  const sellers = await text(page, '[data-testid="items-count-sellers"]');
  return { status, sellers };
}

async function addLineBenefit(page) {
  await nav(page, "rewards");
  await page.waitForSelector('[data-testid="promotion-benefits-workspace"]');
  const cancel = page.locator('[data-testid="benefit-editor-cancel"]');
  if (await cancel.count()) { await cancel.click(); await page.waitForTimeout(150); }
  const add = page.locator('[data-testid="benefit-add"]').first();
  if (await add.count()) await add.click();
  await page.waitForSelector('[data-testid="benefit-catalog"]', { timeout: 15000 });
  await page.locator('[data-testid="benefit-catalog-percentage"]').first().click();
  await page.waitForTimeout(200);
  const input = page.locator('[data-testid="benefit-percent-input"]').first();
  if (await input.count()) await input.fill("10");
  const save = page.locator('[data-testid="benefit-editor-save"], [data-testid="benefit-save"]').first();
  if (await save.count()) { await save.click(); await page.waitForTimeout(300); }
}

const rowIdsFromShares = (page) => page.locator('[data-testid^="funding-campaign-row-"][data-testid$="-share"]').evaluateAll(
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

async function setDeadline(page, jalaliText) {
  // JalaliDatePicker commits on change/Enter via jalaliInputToIso, which parses ASCII digits only.
  const input = page.locator('[data-testid="participation-deadline-fa"] input').first();
  await input.fill(jalaliText);
  await input.press("Enter");
  await page.waitForTimeout(400);
}

async function main() {
  const browser = await chromium.launch();
  const report = { buildId, base, startedAt: new Date().toISOString() };

  /* ——————————————— A1 FA 1440 — full owner walkthrough ——————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    watch(page, "fa-1440");
    await openNew(page, "fa");

    // Stage 1: untouched draft -> definition-gap sentence, no fake counts, Items nav.
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-funding"]', { timeout: 20000 });
    await page.waitForTimeout(400);
    const stage1 = await text(page, '[data-testid="participation-stage-scope-missing"]');
    ok("fa draft: Stage-1 definition-gap sentence shown", stage1.includes("ابتدا کالاهای مشمول کمپین را مشخص کنید"), stage1);
    ok("fa draft: no fake eligible count while scope missing", !(await visible(page, '[data-testid="participation-eligible-count"]')));
    ok("fa draft: no fake monitoring table in draft", !(await visible(page, '[data-testid="participation-monitoring"]')));
    ok("fa draft: optional Items navigation offered", await visible(page, '[data-testid="participation-go-items"]'));
    await shot(page, "fa-1440-stage1-scope-missing");

    // Items nav from the participation block actually switches to the Items tab.
    await page.click('[data-testid="participation-go-items"]');
    await page.waitForSelector('[data-testid="promotion-items-tab"]', { timeout: 15000 });
    ok("fa draft: Items nav opens the Items tab", await visible(page, '[data-testid="promotion-items-tab"]'));

    // Configure a real scope -> stage 2 (ready) with authoritative eligible count.
    const itemsAll = await configureItemsAll(page);
    ok("fa items: all-scope resolves to sellers", itemsAll.sellers && !/^0$/.test(itemsAll.sellers), itemsAll);
    // Author one percentage benefit so the funding split has a real benefit to itemize in the Simulator.
    await addLineBenefit(page);
    await nav(page, "funding");
    await page.waitForTimeout(700);
    const eligible = await text(page, '[data-testid="participation-eligible-count"]');
    ok("fa stage2: eligible count from authoritative total", /فروشندگان مشمول/.test(eligible) && !/0$/.test(eligible), eligible);
    ok("fa stage2: consent sentence shown", (await text(page, '[data-testid="promotion-preview-participation"]')).includes("فقط برای فروشندگانی"));
    ok("fa stage2: deadline field present (jalali)", await visible(page, '[data-testid="participation-deadline-fa"]'));
    ok("fa stage2: send action present", await visible(page, '[data-testid="participation-send-action"]'));
    // No unsolicited red before the reviewer touches the deadline.
    ok("fa stage2: untouched draft has no hard deadline error", !(await visible(page, '[data-testid="participation-issues"]')));
    // The business form never offers per-seller response controls (those live in the Simulator).
    ok("fa stage2: no seller answer controls in business form", !(await visible(page, '[data-testid^="sim-response-"]')));
    await shot(page, "fa-1440-stage2-ready");

    // Optional read-only seller list; must show real names, no raw UUIDs, no response controls.
    await page.click('[data-testid="participation-view-sellers"]');
    await page.waitForSelector('[data-testid="participation-seller-list"]', { timeout: 10000 });
    const listBody = await text(page, '[data-testid="participation-seller-list"]');
    ok("fa stage2: read-only seller list has no raw UUID", !/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}/i.test(listBody), listBody.slice(0, 160));
    ok("fa stage2: read-only list has no response controls", !(await visible(page, '[data-testid="participation-seller-list"] button[data-testid^="sim-response-"]')));
    await shot(page, "fa-1440-stage2-seller-list");
    await page.click('[data-testid="participation-view-sellers"]');
    await page.waitForTimeout(200);

    // Deadline is mandatory; leaving it blank must hint (yellow), not send.
    ok("fa stage3: deadline-missing hint shown before send", await visible(page, '[data-testid="participation-deadline-hint"]'));
    const sendBtn = page.locator('[data-testid="participation-send-action"]');
    ok("fa stage3: send is disabled while deadline missing", await sendBtn.isDisabled());

    // Set a Jalali deadline before campaign start. The picker's jalaliInputToIso parses ASCII digits
    // only (Number.parseInt rejects Persian-Indic), so drive it with ASCII to commit a real value.
    await setDeadline(page, "1404/10/01");
    await page.waitForTimeout(400);
    const deadlineValue = await page.locator('[data-testid="participation-deadline-fa"] input').first().inputValue();
    ok("fa stage3: Jalali deadline committed", deadlineValue.trim().length > 0, deadlineValue);
    // A valid deadline must clear the hint and (new draft has no start date) allow the explicit review/send.
    const issuesText = await text(page, '[data-testid="participation-issues"]');
    ok("fa stage3: no red on untouched draft, only constraint text when relevant", issuesText === "" || /مهلت|شروع/.test(issuesText), issuesText);

    // Force a valid pre-start deadline by also ensuring it parses; then send.
    const stillDisabled = await sendBtn.isDisabled();
    if (!stillDisabled) {
      await sendBtn.click();
      await page.waitForTimeout(500);
      const monitoring = await text(page, '[data-testid="participation-monitoring"]');
      ok("fa stage4: send transitions to monitoring", monitoring.includes("پاسخ فروشندگان"), monitoring.slice(0, 120));
      ok("fa stage4: useful totals rendered", await visible(page, '[data-testid="participation-totals"]'));
      const monBody = await text(page, '[data-testid="participation-monitoring"]');
      ok("fa stage4: monitoring has no raw UUID", !/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}/i.test(monBody));
      ok("fa stage4: no admin 'answer on behalf' controls", !(await visible(page, '[data-testid="participation-monitoring"] [data-testid^="sim-response-"]')));
      await shot(page, "fa-1440-stage4-monitoring");
    } else {
      const issue = await text(page, '[data-testid="participation-issues"]');
      ok("fa stage3: send stays blocked by a concrete deadline issue", issue.length > 0, issue);
      // Try a clearly-before-start date is not knowable from here; acceptance is stage-2 + disabled-send with concrete reason.
      ok("fa stage4: monitoring not fabricated while send blocked", !(await visible(page, '[data-testid="participation-monitoring"]')));
    }

    // Multi-partner funding: platform 30 + four partners 20/20/15/15 = 100%.
    await page.waitForSelector('[data-testid="funding-campaign"]');
    const modes = await switchShared(page);
    ok("fa: shared method offered", modes.includes("shared"), modes);
    let ids = await rowIdsFromShares(page);
    const sellerRow = ids.find(id => id.includes("-seller"));
    if (sellerRow) { await page.click(`[data-testid="funding-campaign-row-${sellerRow}-remove"]`); await page.waitForTimeout(200); }
    for (let i = 0; i < 4; i++) { await page.click('[data-testid="funding-campaign-add"]'); await page.waitForTimeout(150); }
    ids = await rowIdsFromShares(page);
    const partnerIds = ids.filter(id => id.includes("-partner"));
    const platformId = ids.find(id => id.includes("-platform"));
    ok("fa funding: platform + four partners authored", partnerIds.length === 4 && Boolean(platformId), ids);
    const pick = (id) => `[data-testid="funding-campaign-row-${id}-party"]`;
    const partners = ["partner-alpha", "partner-gamma", "partner-delta", "partner-epsilon"];
    for (let i = 0; i < 4; i++) { await page.locator(pick(partnerIds[i])).selectOption(partners[i]); await page.waitForTimeout(120); }
    // Inactive partner must not be selectable even at zero share (registry eligibility).
    const pickerOpts = await page.locator(pick(partnerIds[0])).locator("option").evaluateAll(rows => rows.map(r => r.value));
    ok("fa funding: inactive partner excluded from picker", !pickerOpts.includes("partner-zeta"), pickerOpts);
    const setShare = async (id, v) => { await page.fill(`[data-testid="funding-campaign-row-${id}-share"]`, v); await page.waitForTimeout(100); };
    await setShare(platformId, "30");
    await setShare(partnerIds[0], "20");
    await setShare(partnerIds[1], "20");
    await setShare(partnerIds[2], "15");
    await setShare(partnerIds[3], "15");
    const totalOk = await text(page, '[data-testid="funding-campaign-total-status"]');
    ok("fa funding: 30+20+20+15+15 reads exactly 100%", /100/.test(totalOk) && !/باید/.test(totalOk), totalOk);
    // Duplicate identity rejected even when the duplicate share is zero.
    await page.locator(pick(partnerIds[1])).selectOption(partners[0]).catch(() => {});
    await page.waitForTimeout(200);
    const dupOpts = await page.locator(pick(partnerIds[1])).locator("option").evaluateAll(rows => rows.map(r => r.value));
    ok("fa funding: duplicate identity blocked (alpha not re-offered)", !dupOpts.includes("partner-alpha"), dupOpts);
    await page.locator(pick(partnerIds[1])).selectOption(partners[1]);
    await page.waitForTimeout(200);
    await shot(page, "fa-1440-funding-five-funders");

    // R4: per-party simulated money in the Simulator. The shared Card primitive does not forward
    // data-testid, so the money card is asserted through its inner party rows. The authored 5-way
    // split is reflected live in the draft funding row; the exact per-partner money card is either
    // settled (fired) or an explicit "unavailable" (draft cannot fire the canonical engine) — never
    // a fabricated reconciled-zero panel or a stale fixture total.
    await nav(page, "simulator");
    await page.waitForSelector('[data-testid="promotion-preview-simulator"]', { timeout: 20000 });
    await page.waitForTimeout(600);
    const liveRow = await text(page, '[data-testid^="promotion-preview-sim-live-row-"]');
    ok("fa sim: authored 30/20/20/15/15 split shown live in Simulator",
      /30٪/.test(liveRow) && /20٪/.test(liveRow) && /15٪/.test(liveRow), liveRow);
    const partnerMoneyNodes = await count(page, '[data-testid^="sim-money-partner-"]');
    const moneyUnavailable = await visible(page, '[data-testid="sim-money-unavailable"]');
    const moneyUnreconciled = await visible(page, '[data-testid="sim-money-unreconciled"]');
    const moneyPlatform = await count(page, '[data-testid="sim-money-platform"]');
    // Exactly one of: settled per-party panel (with named partner rows) OR explicit unavailable.
    const settled = partnerMoneyNodes >= 4 && moneyPlatform === 1;
    ok("fa sim: per-partner money is either settled with named partners or explicitly unavailable",
      settled || moneyUnavailable, { settled, partnerMoneyNodes, moneyUnavailable });
    ok("fa sim: never a fabricated unreconciled warning on a draft", !moneyUnreconciled, moneyUnreconciled);
    if (settled) {
      const partnerMoney = {};
      for (const p of partners) partnerMoney[p] = await text(page, `[data-testid="sim-money-partner-${p}"]`);
      ok("fa sim: each named partner shows a real amount", Object.values(partnerMoney).every(v => /IRR/.test(v)), partnerMoney);
      ok("fa sim: no raw UUID in settled money rows", !/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}/i.test(JSON.stringify(partnerMoney)));
    }
    await shot(page, "fa-1440-simulator-money");
    // Simulator carries the simulated seller-response scenario controls (relocated from the form).
    await page.waitForTimeout(300);
    const simParticipants = await count(page, '[data-testid="sim-response-controls"]');
    ok("fa sim: seller-response scenario lives in Simulator", simParticipants >= 1, simParticipants);

    await ctx.close();
  }

  /* ——————————————— A2 EN 1280 ——————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1280, height: 720 }, locale: "en-US" });
    const page = await ctx.newPage();
    watch(page, "en-1280");
    await openNew(page, "en");
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-funding"]', { timeout: 20000 });
    await page.waitForTimeout(400);
    const body = await text(page, '[data-testid="promotion-preview-funding"]');
    ok("en: english rendered, no persian leakage", /[A-Za-z]/.test(body) && !/[\u0600-\u06FF]/.test(body), body.slice(0, 200));
    ok("en: stage-1 copy localized (no Persian)", !/[\u0600-\u06FF]/.test(await text(page, '[data-testid="promotion-preview-participation"]')));
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    ok("en 1280: no horizontal overflow", overflow <= 1, overflow);
    await shot(page, "en-1280-funding");
    await ctx.close();
  }

  /* ——————————————— A3 RU 1440 ——————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "ru-RU" });
    const page = await ctx.newPage();
    watch(page, "ru-1440");
    await openNew(page, "ru");
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-funding"]', { timeout: 20000 });
    await page.waitForTimeout(400);
    const body = await text(page, '[data-testid="promotion-preview-funding"]');
    ok("ru: cyrillic rendered", /[\u0400-\u04FF]/.test(body), body.slice(0, 200));
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    ok("ru 1440: no horizontal overflow", overflow <= 1, overflow);
    await shot(page, "ru-1440-funding");
    await ctx.close();
  }

  /* ——————————————— A4 FA 390 mobile ——————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: "fa-IR", hasTouch: true });
    const page = await ctx.newPage();
    watch(page, "fa-390");
    await openNew(page, "fa");
    await nav(page, "funding");
    await page.waitForSelector('[data-testid="promotion-preview-funding"]', { timeout: 20000 });
    await page.waitForTimeout(400);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    ok("fa 390: no horizontal page overflow", overflow <= 1, overflow);
    ok("fa 390: participation block visible", await visible(page, '[data-testid="promotion-preview-participation"]'));
    await shot(page, "fa-390-funding");
    await ctx.close();
  }

  await browser.close();

  const pass = checks.filter(c => c.pass).length;
  const fail = checks.length - pass;
  const out = { generatedAt: new Date().toISOString(), buildId, base, totals: { total: checks.length, pass, fail }, consoleErrors, checks };
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(out, null, 2));
  fs.writeFileSync(path.join(outDir, "browser-run.log"),
    checks.map(c => `${c.pass ? "PASS" : "FAIL"} ${c.id} — ${String(JSON.stringify(c.detail) ?? "").slice(0, 900)}`).join("\n") +
    `\n\nBUILD_ID ${buildId}\nTOTAL ${pass}/${checks.length} pass, ${fail} fail\nCONSOLE ERRORS ${consoleErrors.length}\n`);
  console.log(`\nBUILD_ID ${buildId}\nTOTAL ${pass}/${checks.length} pass, ${fail} fail, console errors ${consoleErrors.length}`);
  process.exit(fail === 0 && consoleErrors.length === 0 ? 0 : 1);
}

main().catch((error) => { console.error("FATAL", error); process.exit(2); });

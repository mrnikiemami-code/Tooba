// TOOBA-S11-A-ITEM-SCOPE-REFACTOR / OWNER-SELLER-PARTICIPATION-INBOX-FINAL
// One real Chromium walkthrough across admin (View sellers readOnly roster modal) and the
// authenticated seller inbox/letter, against the live managed Marketplace Host (:5088) reached
// through Next (:3000). Asserts only real persisted state — no fixture story, no interception.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const root = "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002";
const outDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/evidence/seller-participation-inbox-final");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });

const base = "http://127.0.0.1:3000";
const buildId = fs.readFileSync(path.join(root, "src/frontend/.next/BUILD_ID"), "utf8").trim();

// Live DEV principals (owner UAT fixture) proven by the HTTP lifecycle evidence.
const ADMIN_ACTOR = "01a22980-a6ef-7000-9f35-a7ad86d995d2";
const SELLER_A = { party: "01a22980-af8c-7000-898f-2de6244022d9", actor: "01a078a4-ceeb-7000-a1e4-1e3b02b1c24f", name: "فروشگاه آرمان" };
const SELLER_B = { party: "01a22980-afe3-7000-8a21-d2c83ee0659b", actor: "01a078a4-cf54-7000-be71-60e4d9d42971", name: "دیجی‌استایل نمونه" };
const SELLER_A_REQUEST = "01a290ff-2820-7000-8b35-792c68e85087"; // accepted
const SELLER_B_REQUEST = "01a290ff-2823-7000-a9c0-7484c5688bbe"; // declined

const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(JSON.stringify(detail)).slice(0, 1500));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = (t) => String(t ?? "").replace(/\r/g, "")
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
  page.on("console", m => {
    if (m.type() !== "error") return;
    const body = m.text();
    // The isolation block deliberately requests a foreign seller's letter; the resulting 404 is the
    // proven-correct refusal, not a regression. Anything else still surfaces as a real error.
    if (label === "isolation" && /404 \(Not Found\)/.test(body)) return;
    consoleErrors.push(label + ":console:" + body.slice(0, 200));
  });
}

async function main() {
  const browser = await chromium.launch();
  const report = { buildId, base, startedAt: new Date().toISOString(), routes: {} };

  /* —————————————————— ADMIN: real 502-seller roster via View sellers —————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    await ctx.addInitScript(([actor]) => {
      window.localStorage.setItem("tooba.adminActorUserId", actor);
    }, [ADMIN_ACTOR]);
    const page = await ctx.newPage();
    watch(page, "admin");
    await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
    // Author a fresh draft, scope it to ALL items, then read the authoritative seller roster VIA
    // the owner's View-sellers readOnly modal (the exact 502-seller live population).
    await page.click('[data-testid="promotion-preview-new"]');
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 20000 });
    await page.click('[data-testid="promotion-preview-nav-items"]');
    await page.waitForSelector('[data-testid="promotion-items-tab"]', { timeout: 20000 });
    await page.click('[data-testid="items-mode-all"]');
    await page.waitForTimeout(1500);
    const itemsSellers = await text(page, '[data-testid="items-count-sellers"]');
    ok("admin: Items(all) resolves a real seller population", itemsSellers.length > 0, itemsSellers);

    await page.click('[data-testid="promotion-preview-nav-funding"]');
    await page.waitForSelector('[data-testid="promotion-preview-participation"]', { timeout: 20000 });
    await page.waitForTimeout(1200);
    const eligible = await text(page, '[data-testid="participation-eligible-count"]');
    // The authoritative single-rule seller count is not the truncated client ID sample.
    const countOf = value => Number(value.replace(/[۰-۹]/g, digit => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit)))
      .replace(/[٠-٩]/g, digit => String("٠١٢٣٤٥٦٧٨٩".indexOf(digit))).replace(/[^0-9]/g, ""));
    ok("admin: eligible count equals real item-scope seller count (at least 500)", countOf(eligible) === countOf(itemsSellers) && countOf(eligible) >= 500, eligible);
    const viewBtn = page.locator('[data-testid="participation-view-sellers"]');
    ok("admin: View sellers action present", (await viewBtn.count()) > 0, "");
    if ((await viewBtn.count()) > 0) {
      await viewBtn.click();
      await page.waitForSelector('[data-testid="participation-seller-list"]', { timeout: 20000 });
      await page.waitForTimeout(1200);
      const total = await text(page, '[data-testid="participation-seller-list-total-count"]');
      const confirmBtn = await page.locator('[data-testid="participation-seller-list-confirm"]').count();
      const selectedTab = await page.locator('[data-testid="participation-seller-list-tab-selected"]').count();
      const closeBtn = await page.locator('[data-testid="participation-seller-list-close"]').count();
      // Data rows only — exclude the column-header row so the asserted cap is really 8 sellers/page.
      const dataRows = await page.locator('[data-testid="participation-seller-list"] [role="row"]')
        .evaluateAll(rows => rows.filter(r => !r.querySelector('[role="columnheader"]')).length);
      ok("admin: roster total equals visible eligible seller count", countOf(total) === countOf(eligible) && countOf(total) >= 500, total);
      ok("admin: readOnly roster has no confirm button", confirmBtn === 0, "confirmCount=" + confirmBtn);
      ok("admin: readOnly roster has no selected tab", selectedTab === 0, "selectedTab=" + selectedTab);
      ok("admin: readOnly roster exposes Close", closeBtn === 1, "closeCount=" + closeBtn);
      ok("admin: roster renders 8 data rows/page", dataRows === 8, "dataRows=" + dataRows);
      await shot(page, "admin-view-sellers-roster");
      await page.click('[data-testid="participation-seller-list-close"]');
      await page.waitForTimeout(200);
    }
    report.routes.admin = `${base}/fa/admin/promotions/design-preview`;
    await ctx.close();
  }

  /* —————————————————— SELLER A: persisted accepted letter —————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    await ctx.addInitScript(([party, actor]) => {
      window.localStorage.setItem("tooba.sellerPartyId", party);
      window.localStorage.setItem("tooba.sellerActorUserId", actor);
    }, [SELLER_A.party, SELLER_A.actor]);
    const page = await ctx.newPage();
    watch(page, "sellerA");
    await page.goto(`${base}/fa/vendor-panel/participation`, { waitUntil: "networkidle", timeout: 60000 });
    await page.waitForSelector('[data-testid^="seller-participation-row-"]', { timeout: 20000 });
    const rowText = await text(page, `[data-testid="seller-participation-row-${SELLER_A_REQUEST}"]`);
    ok("seller A: inbox shows owned request row", rowText.length > 0, rowText);
    ok("seller A: row shows accepted status", /پذیرفته/.test(rowText), rowText);
    await shot(page, "seller-a-inbox");

    await page.goto(`${base}/fa/vendor-panel/participation/${SELLER_A_REQUEST}`, { waitUntil: "networkidle", timeout: 60000 });
    await page.waitForSelector("main", { timeout: 20000 });
    await page.waitForTimeout(600);
    const letterHeading = await text(page, "h1");
    const readonly = await text(page, '[data-testid="seller-participation-readonly"]');
    const acceptBtn = await page.locator('button:has-text("پذیرش"), button:has-text("تأیید"), button:has-text("قبول")').count();
    ok("seller A: letter opens for the recipient", letterHeading.length > 0, letterHeading);
    ok("seller A: accepted letter is read-only (no accept action)", acceptBtn === 0, "acceptButtons=" + acceptBtn);
    ok("seller A: read-only notice present", readonly.length > 0, readonly);
    const deadline = await text(page, '[data-testid="seller-participation-response-deadline"]');
    ok("seller A: letter shows response date and time", /[:：]/.test(deadline), deadline);
    await shot(page, "seller-a-letter-accepted");
    report.routes.sellerA = `${base}/fa/vendor-panel/participation/${SELLER_A_REQUEST}`;
    await ctx.close();
  }

  /* —————————————————— SELLER B: persisted declined letter —————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    await ctx.addInitScript(([party, actor]) => {
      window.localStorage.setItem("tooba.sellerPartyId", party);
      window.localStorage.setItem("tooba.sellerActorUserId", actor);
    }, [SELLER_B.party, SELLER_B.actor]);
    const page = await ctx.newPage();
    watch(page, "sellerB");
    await page.goto(`${base}/fa/vendor-panel/participation/${SELLER_B_REQUEST}`, { waitUntil: "networkidle", timeout: 60000 });
    await page.waitForSelector("main", { timeout: 20000 });
    await page.waitForTimeout(600);
    const letterHeading = await text(page, "h1");
    const statusPill = await text(page, "main section");
    ok("seller B: letter opens for its own recipient", letterHeading.length > 0, letterHeading);
    ok("seller B: declined status reflected", /رد[‌\s-]?شده/.test(statusPill), statusPill.slice(0, 120));
    await shot(page, "seller-b-letter-declined");
    report.routes.sellerB = `${base}/fa/vendor-panel/participation/${SELLER_B_REQUEST}`;
    await ctx.close();
  }

  /* —————————————————— ISOLATION: Seller A cannot open Seller B's letter —————————————————— */
  {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    await ctx.addInitScript(([party, actor]) => {
      window.localStorage.setItem("tooba.sellerPartyId", party);
      window.localStorage.setItem("tooba.sellerActorUserId", actor);
    }, [SELLER_A.party, SELLER_A.actor]);
    const page = await ctx.newPage();
    // The cross-seller 404 here is the ASSERTION's expected outcome, not a regression — record it
    // under its own expected-error channel so it is never conflated with an unexpected console error.
    watch(page, "isolation");
    await page.goto(`${base}/fa/vendor-panel/participation/${SELLER_B_REQUEST}`, { waitUntil: "networkidle", timeout: 60000 });
    await page.waitForSelector("main", { timeout: 20000 });
    await page.waitForTimeout(800);
    const denied = await visible(page, '[data-testid="seller-auth-denied"]');
    const hasHeading = (await text(page, "h1")).length > 0;
    ok("isolation: cross-seller letter is denied/absent", denied || !hasHeading, "denied=" + denied + "; heading=" + hasHeading);
    await shot(page, "isolation-cross-seller-denied");
    await ctx.close();
  }

  report.checks = checks;
  report.consoleErrors = consoleErrors;
  report.passed = checks.filter(c => c.pass).length;
  report.failed = checks.filter(c => !c.pass).length;
  report.finishedAt = new Date().toISOString();
  fs.writeFileSync(path.join(outDir, "walkthrough-evidence.json"), JSON.stringify(report, null, 2));
  console.log(`\nSUMMARY passed=${report.passed} failed=${report.failed} consoleErrors=${consoleErrors.length}`);
  if (report.failed) console.log("FAILED " + JSON.stringify(checks.filter(c => !c.pass).map(c => c.id)));
  await browser.close();
  process.exit(report.failed === 0 && consoleErrors.length === 0 ? 0 : 1);
}

main().catch((e) => { console.error("RUNNER_ERROR", e); process.exit(2); });

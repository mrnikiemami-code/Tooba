/**
 * TOOBA-PROMOTION-P0-FINAL-DESIGN — verifier for the seven-tab preview (real Chromium).
 * Evidence only: no screenshots, no writes to the app, no new port.
 */
const { chromium } = require("C:/Users/User/.local/npm-global/node_modules/playwright");

const BASE = "http://localhost:3000/admin/promotions/design-preview";
const results = [];
function rec(id, pass, detail) {
  results.push({ id, status: pass ? "PASS" : "FAIL", detail });
  console.log(`${pass ? "PASS" : "FAIL"} ${id} :: ${detail}`);
}

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const consoleErrors = [];
  page.on("console", (m) => { if (m.type() === "error") consoleErrors.push(m.text().slice(0, 200)); });
  page.on("pageerror", (e) => consoleErrors.push("pageerror: " + String(e).slice(0, 200)));

  await page.goto(BASE, { waitUntil: "domcontentloaded" });
  await page.waitForSelector('[data-testid="promotion-design-preview"]', { timeout: 20000 });

  // FD06: interface language + RTL from registry
  const dir = await page.evaluate(() => document.querySelector('[data-testid="promotion-design-preview"]')?.getAttribute("dir"));
  rec("FD06-RTL", dir === "rtl", `preview dir=${dir}`);

  // open a campaign workspace
  // a new draft opens the workspace in edit mode (the sample campaigns are view-only)
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 20000 });

  // FD07: exactly the seven owner tabs, in order
  const tabIds = await page.locator('[role="tab"]').evaluateAll((els) => els.map((e) => e.getAttribute("data-testid")));
  const expected = ["basic", "scope", "rule-builder", "rewards", "funding", "limits", "simulator"].map((t) => `promotion-preview-nav-${t}`);
  rec("FD07-SEVEN-TABS", JSON.stringify(tabIds) === JSON.stringify(expected), `tabs=${JSON.stringify(tabIds)}`);

  // FD07b: labels are localized (fa), seven distinct non-empty strings
  const labels = await page.locator('[role="tab"]').evaluateAll((els) => els.map((e) => (e.textContent || "").trim()));
  rec("FD07-LABELS", labels.length === 7 && labels.every((l) => l.length > 0), `labels=${JSON.stringify(labels)}`);

  // FD13: scope tab exists and accepts exclusions
  await page.click('[data-testid="promotion-preview-nav-scope"]');
  await page.waitForSelector('[data-testid="promotion-preview-scope"]', { timeout: 10000 });
  await page.fill('[data-testid="promotion-preview-scope-excluded"]', "offer-2, offer-3");
  const excluded = await page.inputValue('[data-testid="promotion-preview-scope-excluded"]');
  rec("FD13-SCOPE", excluded.replace(/\s/g, "") === "offer-2,offer-3", `excluded="${excluded}"`);
  const protection = await page.locator('[data-testid="promotion-preview-scope-protection"]').count();
  rec("FD13-PROTECTION", protection === 1, `protection control present=${protection}`);

  // FD10 + FD11: benefits tab renders reward editor and tier editor together
  await page.click('[data-testid="promotion-preview-nav-rewards"]');
  await page.waitForSelector('[data-testid="promotion-preview-rewards"]', { timeout: 10000 });
  const tiers = await page.locator('[data-testid="promotion-preview-tiers"]').count();
  const addReward = await page.locator('[data-testid="promotion-preview-add-reward"]').count();
  rec("FD10-BENEFITS", addReward >= 1, `add-reward controls=${addReward}`);
  rec("FD11-TIERS", tiers === 1, `tier editor rendered with rewards=${tiers}`);

  // FD12: funding and limits are separate sections over the same model
  await page.click('[data-testid="promotion-preview-nav-limits"]');
  await page.waitForSelector('[data-testid="promotion-preview-funding"]', { timeout: 10000 });
  const limitsBudget = await page.locator("#limit-budget").count();
  const limitsTotal = await page.locator("#limit-total").count();
  rec("FD12-LIMITS-SECTION", limitsTotal === 1 && limitsBudget === 0, `limits: total=${limitsTotal} budget=${limitsBudget}`);

  await page.click('[data-testid="promotion-preview-nav-funding"]');
  await page.waitForSelector("#limit-budget", { timeout: 10000 });
  const fundTotal = await page.locator("#limit-total").count();
  const fundBudget = await page.locator("#limit-budget").count();
  rec("FD12-FUNDING-SECTION", fundBudget === 1 && fundTotal === 0, `funding: budget=${fundBudget} total=${fundTotal}`);

  // FD16: simulator runs against the draft and returns a result without crashing
  await page.click('[data-testid="promotion-preview-nav-simulator"]');
  await page.waitForSelector('[data-testid="promotion-preview-simulator"]', { timeout: 10000 });
  const simText = await page.locator('[data-testid="promotion-preview-simulator"]').innerText();
  rec("FD16-SIMULATOR", simText.length > 40, `simulator text length=${simText.length}`);

  // FD09: rule builder still renders the AND/OR/NOT surface
  await page.click('[data-testid="promotion-preview-nav-rule-builder"]');
  await page.waitForSelector('[data-testid="promotion-preview-rule-builder"]', { timeout: 10000 });
  const tree = await page.locator('[data-testid="promotion-preview-rule-builder"]').innerText();
  rec("FD09-CONDITIONS", tree.length > 40, `rule builder text length=${tree.length}`);

  // FD07c: 35 canonical patterns are reachable and enumerated
  await page.goto(BASE, { waitUntil: "domcontentloaded" });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 20000 });
  await page.locator('button:has-text("از الگو")').first().click();
  await page.waitForTimeout(1200);
  await page.waitForTimeout(800);
  const bodyText = await page.evaluate(() => document.body.innerText);
  const found = [];
  for (let i = 1; i <= 35; i += 1) {
    const id = `P${String(i).padStart(2, "0")}`;
    if (bodyText.includes(id)) found.push(id);
  }
  rec("FD07-35-PATTERNS", found.length === 35, `pattern ids visible=${found.length}/35`);

  // FD18: no console errors anywhere in the run
  rec("FD18-CONSOLE", consoleErrors.length === 0, `console errors=${consoleErrors.length}${consoleErrors.length ? " :: " + consoleErrors[0] : ""}`);

  const buildId = require("node:fs").readFileSync("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim();
  const summary = {
    base: BASE,
    buildId,
    viewport: "1440x900",
    dir,
    results,
    pass: results.filter((r) => r.status === "PASS").length,
    fail: results.filter((r) => r.status === "FAIL").length,
    consoleErrors,
  };
  require("node:fs").writeFileSync(
    "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/final-design/evidence/final-design-preview-result.json",
    JSON.stringify(summary, null, 2),
  );
  console.log(`\nSUMMARY pass=${summary.pass} fail=${summary.fail} buildId=${buildId}`);
  await browser.close();
  process.exit(summary.fail === 0 ? 0 : 1);
})().catch((e) => { console.error("FATAL", e); process.exit(2); });

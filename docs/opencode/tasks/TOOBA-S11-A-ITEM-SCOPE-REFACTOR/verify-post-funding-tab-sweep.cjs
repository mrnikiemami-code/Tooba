// TOOBA-AQ-POST-FUNDING — read-only eight-tab sweep on the final integrated build.
// Opens a NEW campaign, visits every accepted tab in FA/EN/RU at desktop 1440 and mobile 390,
// and asserts each tab panel mounts, lays out without horizontal page overflow, and renders
// no console/page errors. Never edits values, never saves, never leaves the design preview.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");

const root = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002";
const taskDir = path.join(root, "docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR");
const outDir = path.join(taskDir, "evidence/post-funding-aq/tab-sweep");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => {
  checks.push({ id, pass: Boolean(pass), detail });
  console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(JSON.stringify(detail)).slice(0, 900));
};
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });

// Each accepted tab: nav testid -> the panel testid that proves it mounted.
const TABS = [
  { id: "basic", panel: '[data-testid="promotion-preview-basic"]' },
  { id: "items", panel: '[data-testid="promotion-items-tab"]' },
  { id: "conditions", panel: '[data-testid="promotion-preview-condition-builder"]' },
  { id: "customers", panel: '[data-testid="promotion-preview-target-customers"]' },
  { id: "rewards", panel: '[data-testid="promotion-benefits-workspace"]' },
  { id: "funding", panel: '[data-testid="promotion-preview-funding"]' },
  { id: "limits", panel: '[data-testid="promotion-preview-limits"]' },
  { id: "simulator", panel: '[data-testid="promotion-preview-simulator"]' },
];

const LOCALES = [
  { id: "fa", tag: "fa-IR", dir: "rtl" },
  { id: "en", tag: "en-US", dir: "ltr" },
  { id: "ru", tag: "ru-RU", dir: "ltr" },
];
const VIEWPORTS = [
  { id: "1440", width: 1440, height: 900 },
  { id: "390", width: 390, height: 844 },
];

function watch(page, label) {
  page.on("dialog", d => void d.accept());
  page.on("pageerror", e => consoleErrors.push(label + ":pageerror:" + e.message));
  page.on("console", m => { if (m.type() === "error") consoleErrors.push(label + ":console:" + m.text().slice(0, 200)); });
}

async function openNew(page, locale) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
  await page.click('[data-testid="promotion-preview-new"]');
  await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 30000 });
}

async function main() {
  const browser = await chromium.launch();
  let pass = 0;
  let total = 0;

  for (const vp of VIEWPORTS) {
    for (const loc of LOCALES) {
      const ctx = await browser.newContext({ viewport: { width: vp.width, height: vp.height }, locale: loc.tag });
      const page = await ctx.newPage();
      const label = `${loc.id}-${vp.id}`;
      watch(page, label);
      await openNew(page, loc.id);

      const htmlDir = await page.evaluate(() => document.documentElement.getAttribute("dir"));
      ok(`${label}: document dir is ${loc.dir}`, htmlDir === loc.dir, htmlDir);

      for (const tab of TABS) {
        total++;
        await page.click(`[data-testid="promotion-preview-nav-${tab.id}"]`);
        let mounted = true;
        try {
          await page.waitForSelector(tab.panel, { timeout: 20000 });
        } catch {
          mounted = false;
        }
        const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        await shot(page, `${label}-${tab.id}`);
        const good = mounted && overflow <= 1;
        if (good) pass++;
        ok(`${label}: ${tab.id} mounts without horizontal overflow`, good, { mounted, overflow });
      }

      await ctx.close();
    }
  }

  await browser.close();

  const fail = checks.length - pass;
  // Panel checks are the counted matrix; dir assertions are extra checks.
  const panelChecks = checks.filter(c => c.id.includes(" mounts without horizontal overflow"));
  const panelPass = panelChecks.filter(c => c.pass).length;
  const report = {
    generatedAt: new Date().toISOString(),
    base,
    matrix: { expected: VIEWPORTS.length * LOCALES.length * TABS.length, run: panelChecks.length, pass: panelPass, fail: panelChecks.length - panelPass },
    totalChecks: checks.length,
    consoleErrors,
    checks,
  };
  fs.writeFileSync(path.join(outDir, "tab-sweep-evidence.json"), JSON.stringify(report, null, 2));
  fs.writeFileSync(
    path.join(outDir, "tab-sweep-run.log"),
    checks.map(c => `${c.pass ? "PASS" : "FAIL"} ${c.id} — ${String(JSON.stringify(c.detail) ?? "").slice(0, 600)}`).join("\n")
      + `\n\nMATRIX ${panelPass}/${panelChecks.length} tab renders pass\nTOTAL CHECKS ${checks.length - fail}/${checks.length}\nCONSOLE ERRORS ${consoleErrors.length}\n`,
  );
  console.log(`\nMATRIX ${panelPass}/${panelChecks.length} pass, console errors ${consoleErrors.length}`);
  process.exit(panelPass === panelChecks.length && consoleErrors.length === 0 ? 0 : 1);
}

main().catch((error) => { console.error("FATAL", error); process.exit(2); });

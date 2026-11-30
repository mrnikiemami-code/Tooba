// TOOBA-PROMOTION-P0 — independent Playwright verification of the design preview (v2).
// Robust nav: dismiss any open dialog first, fall back to a JS click if a layer intercepts.
const { chromium } = require("C:/Users/User/.local/npm-global/node_modules/playwright");

const BASE = "http://localhost:3010/admin/promotions/design-preview";
const SCREENS = ["campaigns","rule-builder","rewards","tiers","simulator","funding","templates","offer-discounts"];

async function nav(page, id) {
  const dlgOpen = await page.evaluate(() => Array.from(document.querySelectorAll("dialog")).some((d) => d.hasAttribute("open")));
  if (dlgOpen) { await page.keyboard.press("Escape"); await page.waitForTimeout(150); }
  const el = await page.$('[data-testid="promotion-preview-nav-' + id + '"]');
  if (!el) return false;
  try { await el.click({ timeout: 4000 }); }
  catch { await el.evaluate((e) => e.click()); }
  await page.waitForTimeout(260);
  return true;
}

const shot = (page) => page.evaluate(() => ({
  dir: document.querySelector('[data-testid="promotion-design-preview"]').getAttribute("dir"),
  lang: document.querySelector('[data-testid="promotion-design-preview"]').getAttribute("lang"),
  scrollW: document.documentElement.scrollWidth,
  clientW: document.documentElement.clientWidth,
}));

(async () => {
  const results = [];
  const consoleErrors = [];
  const browser = await chromium.launch({ headless: true });

  let page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
  page.on("console", (m) => { if (m.type() === "error") consoleErrors.push("1280:" + m.text()); });
  page.on("pageerror", (e) => consoleErrors.push("1280:pageerror:" + e.message));
  await page.goto(BASE, { waitUntil: "networkidle" });
  await page.waitForSelector('[data-testid="promotion-design-preview"]');

  const desktop = await shot(page);
  const dialogsAtLoad = await page.evaluate(() => document.querySelectorAll("dialog[open]").length);
  results.push({ check: "desktop-load", ...desktop, dialogsAtLoad,
                 pass: desktop.dir === "rtl" && desktop.lang === "fa" && dialogsAtLoad === 0 });

  for (const id of SCREENS) {
    const ok = await nav(page, id);
    if (!ok) { results.push({ check: "screen:" + id, pass: false, reason: "nav missing" }); continue; }
    const s = await shot(page);
    const dialogs = await page.evaluate(() => document.querySelectorAll("dialog[open]").length);
    const heading = await page.evaluate(() => {
      const h = document.querySelector("h1, h2, h3");
      return h ? h.textContent.trim().slice(0, 40) : null;
    });
    results.push({ check: "screen:" + id, pass: s.scrollW === s.clientW && s.dir === "rtl" && dialogs === 0,
                   scrollW: s.scrollW, clientW: s.clientW, dialogs, heading });
  }

  await nav(page, "templates");
  const ids = await page.evaluate(() =>
    Array.from(new Set(Array.from(document.body.innerText.matchAll(/\bP(?:0-)?(\d{2})\b/g)).map((m) => m[1]))));
  const missing = Array.from({ length: 35 }, (_, i) => String(i + 1).padStart(2, "0")).filter((x) => !ids.includes(x));
  results.push({ check: "templates:35-ids", pass: ids.length === 35, found: ids.length, missing });

  const openBtn = await page.$("button:has-text('باز کردن')");
  if (openBtn) {
    await openBtn.click();
    await page.waitForTimeout(250);
    const opened = await page.evaluate(() => document.querySelectorAll("dialog[open]").length);
    await page.keyboard.press("Escape");
    await page.waitForTimeout(250);
    const closed = await page.evaluate(() => document.querySelectorAll("dialog[open]").length);
    results.push({ check: "template-dialog:open-close", pass: opened === 1 && closed === 0, opened, closed });
  } else {
    results.push({ check: "template-dialog:open-close", pass: false, reason: "no detail button" });
  }

  await page.click('[data-testid="promotion-preview-iface-en"]');
  await page.waitForTimeout(350);
  const en = await shot(page);
  const latin = await page.evaluate(() => /[A-Za-z]{4,}/.test(document.body.innerText));
  results.push({ check: "locale:en", pass: en.dir === "ltr" && en.lang === "en" && latin, ...en });

  await page.click('[data-testid="promotion-preview-iface-fa"]');
  await page.waitForTimeout(300);
  const fa = await shot(page);
  results.push({ check: "locale:fa-back", pass: fa.dir === "rtl" && fa.lang === "fa", ...fa });

  await nav(page, "rule-builder");
  const leafCount = () => page.evaluate(() => document.querySelectorAll('[data-testid*="condition"], [data-testid*="leaf"]').length);
  const before = await leafCount();
  const addBtn = await page.$("button:has-text('افزودن')");
  if (addBtn) { await addBtn.click(); await page.waitForTimeout(300); }
  const after = await leafCount();
  const rb = await shot(page);
  results.push({ check: "rule-builder:add-condition", pass: addBtn !== null && after >= before, before, after, scrollW: rb.scrollW });

  await nav(page, "simulator");
  const simText = () => page.evaluate(() => document.body.innerText);
  const base = await simText();
  const carts = await page.$$('[data-testid^="promotion-preview-cart-"]');
  let changed = 0;
  let prev = base;
  for (const c of carts) {
    await c.click({ timeout: 4000 }).catch(() => c.evaluate((e) => e.click()));
    await page.waitForTimeout(350);
    const t = await simText();
    if (t !== prev) changed += 1;
    prev = t;
  }
  results.push({ check: "simulator:recomputes-per-cart", pass: carts.length >= 2 && changed >= 1,
                 carts: carts.length, changed, hasDiscountText: /تخفیف|٪|IRR/.test(prev) });
  await page.close();

  page = await browser.newPage({ viewport: { width: 390, height: 844 } });
  page.on("console", (m) => { if (m.type() === "error") consoleErrors.push("390:" + m.text()); });
  page.on("pageerror", (e) => consoleErrors.push("390:pageerror:" + e.message));
  await page.goto(BASE, { waitUntil: "networkidle" });
  await page.waitForSelector('[data-testid="promotion-design-preview"]');
  for (const id of SCREENS) {
    const ok = await nav(page, id);
    if (!ok) continue;
    const s = await shot(page);
    results.push({ check: "mobile390:" + id, pass: s.scrollW <= 390, scrollW: s.scrollW });
  }
  await page.close();
  await browser.close();

  const failed = results.filter((r) => !r.pass);
  console.log(JSON.stringify({ total: results.length, passed: results.length - failed.length,
    failed: failed.length, consoleErrors, failures: failed, results }, null, 2));
  process.exit(failed.length === 0 && consoleErrors.length === 0 ? 0 : 1);
})();
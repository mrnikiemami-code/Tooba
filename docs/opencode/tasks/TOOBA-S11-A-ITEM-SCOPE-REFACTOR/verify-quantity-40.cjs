// TOOBA — quantity condition 40 products / 10-row pagination / full width browser verification.
const fs = require("fs");
const path = require("path");
const { chromium } = require("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const taskDir = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR";
const outDir = path.join(taskDir, "evidence", "quantity-40");
const shots = path.join(outDir, "screenshots");
fs.mkdirSync(shots, { recursive: true });
const base = "http://127.0.0.1:3000";
const checks = [];
const consoleErrors = [];
const ok = (id, pass, detail) => { checks.push({ id, pass: Boolean(pass), detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(detail).slice(0, 420)); };
const shot = (page, name) => page.screenshot({ path: path.join(shots, name + ".png"), fullPage: true });
const norm = t => String(t ?? "").replace(/\r/g, "").replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d))).replace(/[٬,]/g, "").replace(/[\u00a0\u202f\u2009\u2007\u200c\u200e\u200f\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim();
const num = t => { const m = norm(t).replace(/\s/g, "").match(/\d+/); return m ? Number(m[0]) : null; };
const countOf = async (page, id) => { const l = page.locator(`[data-testid="${id}"]`).first(); return (await l.count()) ? num(await l.innerText()) : null; };
const nav = async (page, id) => { await page.click(`[data-testid="promotion-preview-nav-${id}"]`); await page.waitForTimeout(350); };
const rowsOf = (page, kind) => page.locator(`[data-testid="item-scope-picker-${kind}-grid"] .ag-row`);
async function pickerCount(page, kind) { return countOf(page, `item-scope-picker-${kind}-count`); }
async function waitPickerCount(page, kind, expected, timeout = 40000) {
  const started = Date.now();
  while (Date.now() - started < timeout) { if ((await pickerCount(page, kind)) === expected) return expected; await page.waitForTimeout(120); }
  return pickerCount(page, kind);
}
async function waitScope(page, expect) {
  const started = Date.now();
  while (Date.now() - started < 30000) {
    const got = [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
    if (expect.every((v, i) => v === null || got[i] === v)) return got;
    await page.waitForTimeout(200);
  }
  return [await countOf(page, "items-count-products"), await countOf(page, "items-count-offers"), await countOf(page, "items-count-sellers")];
}
async function burstToggle(page, kind, indexes) { const rows = rowsOf(page, kind); for (const i of indexes) await rows.nth(i).locator(".ag-selection-checkbox").click({ timeout: 5000 }); await page.waitForTimeout(900); }
async function pickerNext(page, kind) { await page.locator(`[data-testid="item-scope-picker-${kind}"]`).getByRole("button", { name: /بعدی|Next/ }).first().click(); await page.waitForTimeout(900); }
async function confirmProductPicker(page) { await page.click('[data-testid="item-scope-picker-product-confirm"]'); await page.waitForSelector('[data-testid="item-scope-picker-product"]', { state: "detached", timeout: 60000 }); await page.waitForTimeout(1000); }
async function openProductPicker(page) {
  await page.click('[data-testid="items-select-product"]');
  await page.waitForSelector('[data-testid="item-scope-picker-product"]', { timeout: 15000 });
  await page.waitForFunction(() => document.querySelectorAll('[data-testid="item-scope-picker-product-grid"] .ag-row').length >= 20, null, { timeout: 30000 });
  await page.waitForTimeout(1500);
}
async function setDynamicBrand(page, brandName) {
  await page.click('[data-testid="items-mode-dynamic"]');
  await page.waitForSelector('[data-testid="items-dynamic"]');
  const hasOperator = await page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').count();
  if (!hasOperator) { await page.locator('[data-testid="promotion-offer-add-filter"]').selectOption("brand"); await page.waitForTimeout(500); }
  const opSelect = page.locator('[data-testid="items-dynamic"] select[aria-label="عملگر"]').first();
  if ((await opSelect.inputValue()) !== "eq") { await opSelect.selectOption("eq"); await page.waitForTimeout(350); }
  await page.locator('[data-testid="items-dynamic"] [data-testid^="promotion-offer-filter-s-"] button').first().click();
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { timeout: 15000 });
  await page.waitForTimeout(500);
  const dialog = page.locator('[data-testid="promotion-reference-brand"]');
  await dialog.locator('[data-testid="promotion-reference-brand-tab-selected"]').click();
  await page.waitForTimeout(350);
  for (let i = 0; i < 8; i += 1) {
    const rr = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
    if ((await rr.count()) === 0) break;
    await rr.first().locator(".ag-selection-checkbox").click();
    await page.waitForTimeout(280);
  }
  await dialog.locator('[data-testid="promotion-reference-brand-tab-all"]').click();
  await page.waitForTimeout(300);
  const search = dialog.locator("[data-app-grid-search]").first();
  await search.fill(brandName); await search.press("Enter"); await page.waitForTimeout(900);
  const rr = dialog.locator('[data-testid="promotion-reference-brand-grid"] .ag-row');
  let picked = false;
  for (let i = 0; i < await rr.count(); i += 1) {
    if (norm(await rr.nth(i).innerText()).toLowerCase().includes(brandName.toLowerCase())) { await rr.nth(i).locator(".ag-selection-checkbox").click(); picked = true; break; }
  }
  if (!picked) throw new Error("brand not found " + brandName);
  await page.waitForTimeout(200);
  await page.click('[data-testid="promotion-reference-brand-confirm"]');
  await page.waitForSelector('[data-testid="promotion-reference-brand"]', { state: "detached", timeout: 20000 });
  await page.waitForTimeout(400);
}

(async () => {
  const browser = await chromium.launch();
  const evidence = { buildId: fs.readFileSync("D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/src/frontend/.next/BUILD_ID", "utf8").trim(), checks, consoleErrors };
  try {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const page = await ctx.newPage();
    page.on("dialog", d => void d.accept());
    page.on("pageerror", e => consoleErrors.push("pageerror:" + e.message));
    page.on("console", m => { if (m.type() === "error") consoleErrors.push(m.text().slice(0, 160)); });
    await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: "networkidle", timeout: 60000 });
    await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 30000 });
    await page.click('[data-testid="promotion-preview-new"]');
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]');

    // 21 products via product picker (20 page1 + 1 page2)
    await nav(page, "items");
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForSelector('[data-testid="items-select-product"]');
    await openProductPicker(page);
    await burstToggle(page, "product", Array.from({ length: 20 }, (_, i) => i));
    await waitPickerCount(page, "product", 20);
    await pickerNext(page, "product");
    await burstToggle(page, "product", [0]);
    const staged21 = await waitPickerCount(page, "product", 21);
    await confirmProductPicker(page);
    const scope21 = await waitScope(page, [21, null, null]);

    // add qualifying quantity condition
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-condition-builder"]');
    await page.click('button[aria-label="نوع شرط"]');
    await page.waitForSelector('[role="option"]', { timeout: 10000 });
    await page.locator('[role="option"]').filter({ hasText: /تعداد خرید از کالاهای مشمول/ }).first().click();
    await page.waitForSelector('[data-testid="owner-quantity-products"]', { timeout: 10000 });
    const table = page.locator('[data-testid="owner-quantity-products"]');
    const rowsPage1 = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    const page1Text = norm(await page.locator('[data-testid="owner-quantity-page"]').innerText());
    const tableWidthInfo = await table.evaluate(el => { const parent = el.parentElement; const r = el.getBoundingClientRect(); const pr = parent.getBoundingClientRect(); return { table: Math.round(r.width), parent: Math.round(pr.width), ratio: Math.round((r.width / pr.width) * 100) / 100, hasFullClass: el.className.includes("w-full") }; });
    const firstInput = page.locator('[data-testid^="owner-quantity-input-"]').first();
    const firstRowId = (await page.locator('[data-testid^="owner-quantity-row-"]').first().getAttribute("data-testid")).replace("owner-quantity-row-", "");
    await firstInput.fill("2");
    await page.waitForTimeout(300);
    const p1Value = await firstInput.inputValue();
    await shot(page, "qty-21-page1-fa-1440");
    await page.click('[data-testid="owner-quantity-next"]');
    await page.waitForTimeout(400);
    const rowsPage2 = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    const page2Text = norm(await page.locator('[data-testid="owner-quantity-page"]').innerText());
    await page.locator('[data-testid^="owner-quantity-input-"]').first().fill("3");
    await page.waitForTimeout(300);
    await page.click('[data-testid="owner-quantity-next"]');
    await page.waitForTimeout(400);
    const rowsPage3 = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    const page3Text = norm(await page.locator('[data-testid="owner-quantity-page"]').innerText());
    await page.locator('[data-testid^="owner-quantity-input-"]').first().fill("4");
    await page.waitForTimeout(300);
    await shot(page, "qty-21-page3-fa-1440");
    await page.click('[data-testid="owner-quantity-prev"]');
    await page.waitForTimeout(350);
    await page.click('[data-testid="owner-quantity-prev"]');
    await page.waitForTimeout(400);
    const p1Back = await page.locator(`[data-testid="owner-quantity-input-${firstRowId}"]`).inputValue();
    await page.click('[data-testid="owner-quantity-next"]');
    await page.waitForTimeout(400);
    const p2Back = await page.locator('[data-testid^="owner-quantity-input-"]').first().inputValue();
    ok("Q40-21-products-10-row-pagination-fullwidth", staged21 === 21 && scope21[0] === 21 && rowsPage1 === 10 && rowsPage2 === 10 && rowsPage3 === 1
      && page1Text.includes("1 از 3") && page2Text.includes("2 از 3") && page3Text.includes("3 از 3") && p1Value === "۲" && p1Back === "۲" && p2Back === "۳"
      && tableWidthInfo.hasFullClass && tableWidthInfo.ratio >= 0.95,
      `products=${scope21[0]}; rows=${rowsPage1}/${rowsPage2}/${rowsPage3}; pages="${page1Text}"|"${page2Text}"|"${page3Text}"; values p1=${p1Value}/${p1Back} p2=${p2Back}; width=${tableWidthInfo.table}/${tableWidthInfo.parent} ratio=${tableWidthInfo.ratio} fullClass=${tableWidthInfo.hasFullClass}`);

    // 40 products via product picker (select all published 40 across 2 pages)
    await nav(page, "items");
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForSelector('[data-testid="items-select-product"]');
    await openProductPicker(page);
    await page.click('[data-testid="item-scope-picker-product-clear"]').catch(() => undefined);
    await waitPickerCount(page, "product", 0, 20000);
    await page.waitForTimeout(1200);
    await burstToggle(page, "product", Array.from({ length: 20 }, (_, i) => i));
    await waitPickerCount(page, "product", 20);
    await pickerNext(page, "product");
    await burstToggle(page, "product", Array.from({ length: 20 }, (_, i) => i));
    const staged40 = await waitPickerCount(page, "product", 40);
    await confirmProductPicker(page);
    const scope40 = await waitScope(page, [40, null, null]);
    await nav(page, "conditions");
    await page.waitForTimeout(900);
    const table40 = page.locator('[data-testid="owner-quantity-products"]');
    const rows40Page1 = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    const p40Page1Text = norm(await page.locator('[data-testid="owner-quantity-page"]').innerText());
    const preservedFirst = await page.locator(`[data-testid="owner-quantity-input-${firstRowId}"]`).inputValue().catch(() => "missing");
    const width40 = await table40.evaluate(el => { const parent = el.parentElement; return { table: Math.round(el.getBoundingClientRect().width), parent: Math.round(parent.getBoundingClientRect().width), ratio: Math.round((el.getBoundingClientRect().width / parent.getBoundingClientRect().width) * 100) / 100 }; });
    await shot(page, "qty-40-page1-fa-1440");
    for (let i = 0; i < 3; i += 1) { await page.click('[data-testid="owner-quantity-next"]'); await page.waitForTimeout(350); }
    const rows40Page4 = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    const p40Page4Text = norm(await page.locator('[data-testid="owner-quantity-page"]').innerText());
    await page.locator('[data-testid^="owner-quantity-input-"]').last().fill("9");
    await page.waitForTimeout(300);
    await shot(page, "qty-40-page4-fa-1440");
    await page.click('[data-testid="owner-quantity-prev"]');
    await page.waitForTimeout(300);
    await page.click('[data-testid="owner-quantity-prev"]');
    await page.waitForTimeout(300);
    await page.click('[data-testid="owner-quantity-prev"]');
    await page.waitForTimeout(400);
    const preservedAfter40 = await page.locator(`[data-testid="owner-quantity-input-${firstRowId}"]`).inputValue().catch(() => "missing");
    ok("Q40-40-products-4-pages-preserved", staged40 === 40 && scope40[0] === 40 && rows40Page1 === 10 && rows40Page4 === 10 && p40Page1Text.includes("1 از 4") && p40Page4Text.includes("4 از 4")
      && preservedFirst === "۲" && preservedAfter40 === "۲" && width40.ratio >= 0.95,
      `products=${scope40[0]}; rows page1=${rows40Page1} page4=${rows40Page4}; pages="${p40Page1Text}"|"${p40Page4Text}"; preservedBefore=${preservedFirst} after=${preservedAfter40}; width=${width40.table}/${width40.parent} ratio=${width40.ratio}`);
    // total across pages sum sanity: 40 rows, 4 pages of 10
    const paginationExists = await page.locator('[data-testid="owner-quantity-pagination"]').count();
    ok("Q40-pagination-visible-4-pages", paginationExists === 1, `pagination=${paginationExists}`);

    // 41 products via dynamic Adidas -> condition unavailable, option hidden, existing preserved; return direct restores 40
    await nav(page, "items");
    await setDynamicBrand(page, "Adidas");
    const scope41 = await waitScope(page, [41, null, null]);
    await nav(page, "conditions");
    await page.waitForSelector('[data-testid="promotion-preview-condition-builder"]');
    await page.waitForTimeout(500);
    const blocked41 = await page.locator('[data-testid="owner-quantity-blocked"]').count();
    const rowsHidden41 = await page.locator('[data-testid="owner-quantity-products"]').count();
    await page.click('button[aria-label="نوع شرط"]');
    await page.waitForSelector('[role="option"]', { timeout: 10000 });
    const opts41 = await page.locator('[role="option"]').allInnerTexts();
    await page.keyboard.press("Escape");
    await page.click('[data-testid="promotion-preview-review"]');
    await page.waitForTimeout(700);
    const review41 = norm(await page.locator('[data-testid="promotion-preview-notice"]').innerText());
    await shot(page, "qty-41-blocked-fa-1440");
    // back to direct 40 -> restored
    await nav(page, "items");
    await page.click('[data-testid="items-mode-direct"]');
    await page.waitForTimeout(500);
    await waitScope(page, [40, null, null]);
    await nav(page, "conditions");
    await page.waitForTimeout(700);
    const restoredRows40 = await page.locator('[data-testid^="owner-quantity-row-"]').count();
    const restoredVal = await page.locator(`[data-testid="owner-quantity-input-${firstRowId}"]`).inputValue().catch(() => "missing");
    ok("Q40-41-products-unavailable-blocked", scope41[0] === 41 && blocked41 === 1 && rowsHidden41 === 0 && !opts41.some(t => t.includes("تعداد خرید از کالاهای مشمول")) && /قابل استفاده نیست|نامعتبر|نیازمند/.test(review41) && restoredRows40 === 10 && restoredVal === "۲",
      `products=${scope41[0]}; blocked=${blocked41}; rowsHidden=${rowsHidden41}; optionHidden=${!opts41.some(t => t.includes("تعداد خرید از کالاهای مشمول"))}; review="${review41.slice(0, 90)}"; restoredRows=${restoredRows40}; restoredValue=${restoredVal}`);
    await ctx.close();
  } catch (error) {
    console.error("SCRIPT ERROR", error && error.stack || error);
    evidence.scriptError = String(error && error.stack || error);
  }
  evidence.checks = checks;
  evidence.consoleErrors = consoleErrors;
  evidence.failed = checks.filter(c => !c.pass).map(c => c.id);
  fs.writeFileSync(path.join(outDir, "browser-evidence.json"), JSON.stringify(evidence, null, 2));
  console.log("SUMMARY passed=" + checks.filter(c => c.pass).length + " failed=" + checks.filter(c => !c.pass).length + " consoleErrors=" + consoleErrors.length);
  console.log("FAILED", JSON.stringify(evidence.failed));
  await browser.close();
})();

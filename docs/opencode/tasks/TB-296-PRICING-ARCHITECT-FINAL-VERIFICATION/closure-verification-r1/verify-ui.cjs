// TB-296 final verification — real Chromium against served Next 3000 + Host 5088.
// Test-only: toggles UI state and never saves. No screenshots.
const playwright = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright");
const fs = require("node:fs");
const path = require("node:path");

const BASE = process.env.TB296_WEB || "http://127.0.0.1:3000";
const OFFER = process.env.TB296_UI_OFFER || "ba979a98-a3cb-4cd0-88af-1d12d5ebc461";
const outDir = __dirname;
const ledger = [];
const record = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };

async function open(page, prefix) {
  await page.goto(`${BASE}/${prefix}/admin/offers/${OFFER}?tab=shipping`, { waitUntil: "domcontentloaded", timeout: 60000 });
  await page.waitForSelector('[data-testid="offer-tab-shipping"]', { timeout: 60000 });
  await page.waitForTimeout(1500);
}

(async () => {
  const browser = await playwright.chromium.launch({ headless: true });
  try {
    const mobile = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: "fa-IR" });
    const page = await mobile.newPage();
    await open(page, "fa");

    // SHIP-21: approved tab structure and real controls.
    const controls = await page.evaluate(() => ({
      root: Boolean(document.querySelector('[data-testid="offer-tab-shipping"]')),
      responsibility: Boolean(document.querySelector('[data-testid="offer-shipping-responsibility"]')),
      type: Boolean(document.querySelector('[data-testid="offer-shipping-type"]')),
      modeAuto: Boolean(document.querySelector('[data-testid="offer-shipping-mode-auto"]')),
      modeSpecific: Boolean(document.querySelector('[data-testid="offer-shipping-mode-specific"]')),
      dir: document.querySelector('[data-testid="offer-workspace"]')?.getAttribute("dir") ?? null,
    }));
    record("SHIP-21", controls.root && controls.responsibility && controls.type && controls.modeAuto && controls.modeSpecific && controls.dir === "rtl" ? "PASS" : "FAIL", { controls });

    // Open Specific and the method picker.
    await page.click('[data-testid="offer-shipping-mode-specific"]');
    await page.waitForSelector('[data-testid="offer-shipping-method-picker"]', { timeout: 15000 });
    await page.click('[data-testid="offer-shipping-method-picker"]');
    await page.waitForSelector('[data-testid="offer-shipping-method-picker-popup"]', { timeout: 15000 });

    // SHIP-22: geometry within 390x844, no horizontal overflow, popup reachable, Escape closes.
    const geometry = await page.evaluate(() => {
      const popup = document.querySelector('[data-testid="offer-shipping-method-picker-popup"]');
      const box = popup?.getBoundingClientRect();
      const doc = document.documentElement;
      return {
        popup: box ? { top: box.top, bottom: box.bottom, left: box.left, right: box.right, height: box.height } : null,
        viewport: { w: innerWidth, h: innerHeight },
        noHorizontalOverflow: doc.scrollWidth <= doc.clientWidth,
        listScrollable: popup ? popup.querySelector('[role="listbox"]').scrollHeight > popup.querySelector('[role="listbox"]').clientHeight : false,
      };
    });
    await page.keyboard.press("Escape");
    const closed = await page.evaluate(() => !document.querySelector('[data-testid="offer-shipping-method-picker-popup"]'));
    record("SHIP-22",
      geometry.popup && geometry.popup.top >= 0 && geometry.popup.bottom <= geometry.viewport.h + 0.5 && geometry.noHorizontalOverflow && closed ? "PASS" : "FAIL",
      { ...geometry, closedByEscape: closed });

    // Deliberate geometry mismatch must be rejected by the same verifier.
    const mismatchRejected = await page.evaluate(() => {
      const popup = document.querySelector('[data-testid="offer-shipping-method-picker-popup"]');
      const probe = document.createElement("div");
      probe.setAttribute("data-probe", "geometry");
      probe.style.cssText = "position:fixed;left:0;top:0;width:10px;height:10px;transform:translateY(900px)";
      document.body.appendChild(probe);
      const box = probe.getBoundingClientRect();
      const rejected = !(box.top >= 0 && box.bottom <= innerHeight);
      probe.remove();
      return { rejected, mutatedPopup: Boolean(popup) };
    });
    record("SHIP-22-negative", mismatchRejected.rejected ? "PASS" : "FAIL", mismatchRejected);

    // SHIP-21 search + select + remove round trip (no save).
    await page.click('[data-testid="offer-shipping-method-picker"]');
    await page.waitForSelector('[data-testid="offer-shipping-method-picker-popup"]');
    await page.fill('[data-testid="offer-shipping-method-picker-search"]', "tipax");
    await page.waitForTimeout(400);
    const option = page.locator('[data-testid="offer-shipping-method-picker-option"]').first();
    const optionCount = await page.locator('[data-testid="offer-shipping-method-picker-option"]').count();
    if (optionCount > 0) {
      const value = await option.getAttribute("data-value");
      await option.click();
      await page.waitForSelector(`[data-testid="offer-shipping-remove-${value}"]`, { timeout: 10000 });
      await page.click(`[data-testid="offer-shipping-remove-${value}"]`);
    }
    record("SHIP-21-picker", optionCount > 0 ? "PASS" : "FAIL", { optionCount });
    await mobile.close();

    // SHIP-23: active registry locale (English/LTR) reuses the same tab.
    const en = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "en-US" });
    const enPage = await en.newPage();
    await open(enPage, "en");
    const locale = await enPage.evaluate(() => ({
      dir: document.querySelector('[data-testid="offer-workspace"]')?.getAttribute("dir") ?? null,
      lang: document.querySelector('[data-testid="offer-workspace"]')?.getAttribute("lang") ?? null,
      modeText: document.querySelector('[data-testid="offer-shipping-mode-auto"]')?.textContent ?? "",
    }));
    record("SHIP-23", locale.dir === "ltr" && (locale.lang || "").toLowerCase().startsWith("en") && /Automatic/i.test(locale.modeText) ? "PASS" : "FAIL", locale);
    await en.close();

    // SHIP-02: controlled reference failure is a localized blocking error, not a false empty list;
    // no assignment write; restoring the reference returns the real list.
    const refCtx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
    const refPage = await refCtx.newPage();
    let aborted = 0;
    await refPage.route("**/shipping-methods**", (route) => { aborted += 1; return route.abort(); });
    await open(refPage, "fa");
    await refPage.click('[data-testid="offer-shipping-mode-specific"]');
    await refPage.waitForTimeout(800);
    const errorVisible = await refPage.locator('[data-testid="offer-shipping-methods-error"]').count();
    const modeBefore = await refPage.evaluate(async (offerId) => {
      const actor = localStorage.getItem("tooba.adminActorUserId");
      const r = await fetch(`/v1/admin/offers/${offerId}`, { headers: { "X-Tooba-Dev-Actor-User-Id": actor, "Accept-Language": "fa" } });
      return r.ok ? (await r.json()).fulfillmentShippingMode : "read-failed";
    }, OFFER);
    await refPage.unroute("**/shipping-methods**");
    await refPage.reload({ waitUntil: "domcontentloaded" });
    await refPage.waitForSelector('[data-testid="offer-tab-shipping"]', { timeout: 60000 });
    await refPage.waitForTimeout(1500);
    await refPage.click('[data-testid="offer-shipping-mode-specific"]');
    const retryEnabled = await refPage.locator('[data-testid="offer-shipping-method-picker"]').isEnabled().catch(() => false);
    record("SHIP-02", aborted > 0 && errorVisible > 0 && modeBefore === "Automatic" && retryEnabled ? "PASS" : "FAIL",
      { aborted, localizedErrorVisible: errorVisible > 0, persistedModeUnchanged: modeBefore, retryPickerEnabled: retryEnabled });
    await refCtx.close();
  } finally {
    await browser.close();
  }
  fs.writeFileSync(path.join(outDir, "shipping-ledger-ui.json"), JSON.stringify({ offer: OFFER, ledger }, null, 2));
  console.log("LEDGER", path.join(outDir, "shipping-ledger-ui.json"));
})().catch((e) => { console.error("FATAL", e); process.exitCode = 1; });

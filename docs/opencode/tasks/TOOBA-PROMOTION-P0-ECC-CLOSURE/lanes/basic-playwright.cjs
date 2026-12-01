"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { execFileSync } = require("node:child_process");
const ROOT = execFileSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8" }).trim();
const checks = [];
const verify = (id, observed, expected) => { checks.push({ id, observed, expected }); assert.deepEqual(observed, expected, id); };
const pw = require(path.join(ROOT, "docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright"));

(async () => {
  const dev = await fetch("http://127.0.0.1:5088/v1/admin/dev-context").then(r => r.json());
  assert.ok(dev.actorUserId);
  const buildId = fs.readFileSync(path.join(ROOT, "src/frontend/.next/BUILD_ID"), "utf8").trim();
  const candidate = execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim();
  const browser = await pw.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  await ctx.addInitScript(a => localStorage.setItem("tooba.adminActorUserId", a), dev.actorUserId);
  const page = await ctx.newPage();
  let status = "FAIL";
  const open = async q => {
    await page.goto("http://127.0.0.1:3000/fa/admin/promotions/design-preview" + (q || ""), { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="promotion-design-preview"]', { timeout: 60000 });
    await page.waitForTimeout(500);
  };
  const newCampaign = async () => {
    await page.getByTestId("promotion-preview-new").click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 20000 });
  };
  try {
    await open("");
    const root = page.getByTestId("promotion-design-preview");
    verify("fa-direction", await root.getAttribute("dir"), "rtl");
    await newCampaign();
    const basic = page.getByTestId("promotion-preview-basic");
    verify("basic-visible", await basic.count(), 1);
    verify("name-field", await page.locator("#preview-name").count(), 1);
    await page.locator("#preview-name").fill("کمپین آزمایشی");
    verify("status-v1", (await basic.innerText()).includes("v1"), true);
    verify("currency-picker", await page.getByTestId("promotion-preview-currency").count(), 1);
    verify("currency-ready", await page.getByTestId("promotion-preview-currency").isDisabled(), false);
    await page.getByTestId("promotion-preview-currency").click();
    await page.waitForTimeout(300);
    const options = page.locator('[data-testid="promotion-preview-currency-option"]');
    verify("currency-options>0", (await options.count()) > 0, true);
    verify("currency-irr", (await options.allTextContents()).some(t => /IRR/.test(t)), true);
    await page.keyboard.press("Escape");
    verify("owner-visible-admin", await page.getByTestId("promotion-preview-owner").count(), 1);
    verify("owner-hint-independent", (await basic.innerText()).includes("مستقل از دامنه"), true);
    verify("no-rules-basic", await page.locator('input[id^="rule-name-"]').count(), 0);
    verify("no-add-rule-basic", await page.getByTestId("promotion-preview-add-rule").count(), 0);
    verify("no-coupon-basic", await page.locator("#preview-coupon").count(), 0);
    verify("jalali-no-native-datetime", await basic.locator('input[type="datetime-local"]').count(), 0);
    verify("date-start", await page.getByTestId("preview-start").count(), 1);
    verify("date-end", await page.getByTestId("preview-end").count(), 1);
    verify("activation-absent-basic", await page.locator("#preview-activation").count(), 0);
    verify("description", await page.locator("#preview-description").count(), 1);
    await page.getByTestId("promotion-preview-owner").click();
    await page.waitForTimeout(250);
    await page.locator('[data-testid="promotion-preview-owner-option"]').filter({ hasText: "دیجی‌کالای نمونه" }).first().click();
    await page.waitForTimeout(250);
    verify("removed-scope-tab", await page.getByTestId("promotion-preview-nav-scope").count(), 0);
    await page.getByTestId("promotion-preview-nav-rule-builder").click();
    await page.waitForTimeout(300);
    verify("rules-present-condition", await page.locator('input[id^="rule-name-"]').count(), 1);
    await page.getByTestId("promotion-preview-add-rule").click();
    verify("two-rules", await page.locator('input[id^="rule-name-"]').count(), 2);
    const names = page.locator('input[id^="rule-name-"]');
    await names.nth(0).fill("قانون اول");
    await names.nth(1).fill("قانون دوم");
    await page.getByTestId("promotion-preview-nav-basic").click();
    verify("rules-absent-basic", await page.locator('input[id^="rule-name-"]').count(), 0);
    verify("coupon-absent-basic", await page.locator("#preview-coupon").count(), 0);
    await page.getByTestId("promotion-preview-nav-rule-builder").click();
    verify("rules-preserved", await page.locator('input[id^="rule-name-"]').count(), 2);
    await page.getByTestId("promotion-preview-nav-basic").click();
    verify("draft-version-v1-before-save", (await basic.innerText()).includes("v1"), true);
    await page.getByTestId("promotion-preview-review").click();
    verify("publish-gated-notice", await page.getByTestId("promotion-preview-notice").count(), 1);
    verify("review-keeps-v1", (await basic.innerText()).includes("v1"), true);
    await page.getByTestId("promotion-preview-iface-en").click();
    await page.waitForTimeout(250);
    verify("en-direction", await page.getByTestId("promotion-design-preview").getAttribute("dir"), "ltr");
    verify("en-datetime-native", await basic.locator('input[type="datetime-local"]').count(), 2);
    await page.locator("#preview-start").fill("2026-12-10T10:30");
    await page.locator("#preview-end").fill("2026-12-20T18:00");
    await page.waitForTimeout(200);
    await page.getByTestId("promotion-preview-iface-fa").click();
    await page.waitForTimeout(250);
    verify("fa-jalali-no-native", await basic.locator('input[type="datetime-local"]').count(), 0);
    await page.getByTestId("promotion-preview-iface-en").click();
    await page.waitForTimeout(250);
    verify("date-roundtrip-start", await page.locator("#preview-start").inputValue(), "2026-12-10T10:30");
    await page.getByTestId("promotion-preview-iface-fa").click();
    for (const vp of [{ width: 1024, height: 800 }, { width: 390, height: 844 }]) {
      await page.setViewportSize(vp);
      verify("no-overflow-" + vp.width, await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), true);
    }
    await page.setViewportSize({ width: 390, height: 844 });
    const cols = await page.evaluate(() => getComputedStyle(document.querySelector('[data-testid="promotion-preview-basic"] .grid')).gridTemplateColumns.split(" ").length);
    verify("mobile-single-column", cols, 1);
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByTestId("promotion-preview-save-draft").click();
    await page.waitForTimeout(500);
    verify("save-list", await page.getByTestId("promotion-preview-campaigns").count(), 1);
    verify("save-notice", await page.getByTestId("promotion-preview-notice").count(), 1);
    verify("saved-name", (await page.getByTestId("promotion-preview-campaigns").innerText()).includes("کمپین آزمایشی"), true);
    const view = page.locator('[data-testid^="promotion-preview-view-"]').first();
    verify("view-action", await view.count(), 1);
    await view.click();
    await page.waitForTimeout(400);
    verify("readonly-view", await page.getByTestId("promotion-preview-readonly").count(), 1);
    for (const ctxName of ["single-store", "marketplace-seller"]) {
      await open("?previewOwner=" + ctxName);
      await newCampaign();
      verify("owner-hidden-" + ctxName, await page.getByTestId("promotion-preview-owner").count(), 0);
      verify("currency-" + ctxName, await page.getByTestId("promotion-preview-currency").count(), 1);
    }
    status = "PASS";
  } catch (e) {
    checks.push({ id: "fatal", observed: String(e), expected: null });
  } finally {
    const result = { candidate, localBuildId: buildId, status, checks, url: "http://127.0.0.1:3000/fa/admin/promotions/design-preview" };
    fs.writeFileSync(path.join(ROOT, "docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/lanes/basic-playwright-result.json"), JSON.stringify(result, null, 2) + "\n");
    console.log(JSON.stringify(result, null, 2));
    await ctx.close();
    await browser.close();
    if (status !== "PASS") process.exitCode = 1;
  }
})();


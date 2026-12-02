"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { execFileSync } = require("node:child_process");
const ROOT = execFileSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8" }).trim();
const BASE = process.env.TOOBA_UI_BASE || "http://127.0.0.1:3000";
const checks = [];
const verify = (id, observed, expected) => { checks.push({ id, observed, expected }); assert.deepEqual(observed, expected, id); };
const pw = require(path.join(ROOT, "docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright"));

(async () => {
  const dev = await fetch("http://127.0.0.1:5088/v1/admin/dev-context").then(r => r.json());
  const buildId = fs.readFileSync(path.join(ROOT, "src/frontend/.next/BUILD_ID"), "utf8").trim();
  const candidate = execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim();
  const browser = await pw.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  await ctx.addInitScript(a => localStorage.setItem("tooba.adminActorUserId", a), dev.actorUserId);
  const page = await ctx.newPage();
  const errors = [];
  page.on("pageerror", e => errors.push(e.message));
  let status = "FAIL";
  try {
    await page.goto(BASE + "/fa/admin/settings", { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="admin-settings-tab-paymentMethods"]', { timeout: 60000 });
    await page.getByTestId("admin-settings-tab-paymentMethods").click();
    await page.waitForSelector('[data-testid="admin-payment-methods-settings"]', { timeout: 30000 });
    await page.waitForTimeout(1200);
    const grid = page.getByTestId("admin-payment-methods-grid");
    verify("grid-visible", await grid.count(), 1);
    verify("seed-rows", (await grid.innerText()).includes("gateway") && (await grid.innerText()).includes("manual") && (await grid.innerText()).includes("wallet"), true);
    const code = "ui-pm-" + Date.now();
    await page.getByTestId("payment-method-create").click();
    await page.waitForSelector('[data-testid="payment-method-form"]');
    await page.getByTestId("payment-method-code").fill(code);
    await page.getByTestId("payment-method-name").fill("روش تست رابط");
    await page.getByTestId("payment-method-accounting").fill("");
    await page.getByTestId("payment-method-type").selectOption("Manual");
    await page.getByTestId("payment-method-sort").fill("77");
    await page.getByTestId("payment-method-active").check();
    await page.getByTestId("payment-method-save").click();
    await page.waitForTimeout(900);
    verify("create-success", await page.getByTestId("payment-method-success").count(), 1);
    verify("created-row", (await grid.innerText()).includes(code), true);
    await page.getByTestId("payment-method-edit-" + code).click();
    await page.waitForSelector('[data-testid="payment-method-form"]');
    await page.getByTestId("payment-method-name").fill("روش تست ویرایش");
    await page.getByTestId("payment-method-sort").fill("88");
    await page.getByTestId("payment-method-save").click();
    await page.waitForTimeout(900);
    verify("update-general", (await grid.innerText()).includes("روش تست ویرایش"), true);
    page.once("dialog", d => d.accept());
    await page.getByTestId("payment-method-delete-" + code).click();
    await page.waitForTimeout(1000);
    verify("delete-success", (await grid.innerText()).includes(code), false);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.waitForTimeout(300);
    verify("mobile-no-overflow", await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), true);
    verify("no-page-errors", errors, []);
    status = "PASS";
  } catch (e) {
    checks.push({ id: "fatal", observed: String(e), expected: null });
  } finally {
    const result = { candidate, localBuildId: buildId, status, checks, url: BASE + "/fa/admin/settings" };
    const dir = path.join(ROOT, "docs/opencode/tasks/TOOBA-PAYMENT-METHOD-MASTER-CRUD");
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, "payment-methods-playwright-result.json"), JSON.stringify(result, null, 2) + "\n");
    console.log(JSON.stringify(result, null, 2));
    await ctx.close();
    await browser.close();
    if (status !== "PASS") process.exitCode = 1;
  }
})();


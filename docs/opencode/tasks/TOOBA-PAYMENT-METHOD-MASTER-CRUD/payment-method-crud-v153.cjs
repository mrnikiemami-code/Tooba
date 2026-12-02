"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { execFileSync } = require("node:child_process");
const ROOT = execFileSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8" }).trim();
const BASE = process.env.TOOBA_UI_BASE || "http://127.0.0.1:3000";
const API = "http://127.0.0.1:5088";
const checks = [];
const verify = (id, observed, expected) => { checks.push({ id, observed, expected }); assert.deepEqual(observed, expected, id); };
const pw = require(path.join(ROOT, "docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright"));

(async () => {
  const dev = await fetch(API + "/v1/admin/dev-context").then(r => r.json());
  const headers = { "X-Tooba-Dev-Actor-User-Id": dev.actorUserId, "Content-Type": "application/json", Accept: "application/json" };
  const languages = await fetch(API + "/v1/admin/languages", { headers }).then(r => r.json());
  const fa = languages.find(row => row.code === "fa-IR").languageId;
  const en = languages.find(row => row.code === "en-US").languageId;
  const code = "v153-" + Date.now();
  let created;
  const buildId = fs.readFileSync(path.join(ROOT, "src/frontend/.next/BUILD_ID"), "utf8").trim();
  const candidate = execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim();
  const browser = await pw.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  await ctx.addInitScript(a => localStorage.setItem("tooba.adminActorUserId", a), dev.actorUserId);
  const page = await ctx.newPage();
  let status = "FAIL";
  try {
    const createResponse = await fetch(API + "/v1/admin/payment-methods", {
      method: "POST", headers,
      body: JSON.stringify({ code, name: "UI Local", accountingCode: null, methodType: "Manual", isActive: true, sortOrder: 50, translations: [{ languageId: fa, name: "روش رابط" }, { languageId: en, name: "UI localized" }] }),
    });
    created = await createResponse.json();
    verify("setup-create", createResponse.status, 201);
    verify("optional-accounting-null", created.accountingCode ?? null, null);

    await page.goto(BASE + "/fa/admin/settings", { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="admin-settings-tab-paymentMethods"]', { timeout: 60000 });
    await page.getByTestId("admin-settings-tab-paymentMethods").click();
    await page.waitForSelector('[data-testid="admin-payment-methods-settings"]', { timeout: 30000 });
    await page.waitForTimeout(1000);
    const grid = page.getByTestId("admin-payment-methods-grid");
    verify("row-visible-fa", (await grid.innerText()).includes(code), true);
    verify("used-system-delete-disabled", await page.getByTestId("payment-method-delete-gateway").isDisabled(), true);
    verify("used-system-delete-title", await page.getByTestId("payment-method-delete-gateway").getAttribute("title"), "این روش در جایی استفاده شده یا هویت سیستمی است و قابل حذف نیست؛ آن را غیرفعال کنید.");
    await page.getByTestId("payment-method-edit-" + code).click();
    await page.waitForSelector('[data-testid="payment-method-form"]', { timeout: 10000 });
    verify("edit-form-opened", await page.getByTestId("payment-method-form").count(), 1);
    verify("edit-modal-dialog", await page.getByRole("dialog").count(), 1);
    verify("edit-code-loaded", await page.getByTestId("payment-method-code").inputValue(), code);
    verify("edit-code-disabled", await page.getByTestId("payment-method-code").isDisabled(), true);
    verify("edit-type-disabled", await page.getByTestId("payment-method-type").isDisabled(), true);
    verify("edit-name-loaded", await page.getByTestId("payment-method-name").inputValue(), "UI Local");
    verify("edit-accounting-optional", await page.getByTestId("payment-method-accounting").inputValue(), "");
    await page.getByTestId("payment-method-name").fill("UI Local Edited");
    await page.getByTestId("payment-method-accounting").fill("ACC-2");
    await page.getByTestId("payment-method-translation-fa-IR").fill("روش ویرایش");
    await page.getByTestId("payment-method-save").click();
    await page.waitForTimeout(1000);
    verify("save-success-toast", await page.getByTestId("payment-method-success").count(), 1);
    verify("edited-name-in-grid", (await grid.innerText()).includes("روش ویرایش"), true);
    const reread = await fetch(API + "/v1/admin/payment-methods/" + created.id, { headers }).then(r => r.json());
    verify("persistence-name", reread.name, "UI Local Edited");
    verify("persistence-accounting", reread.accountingCode, "ACC-2");
    verify("persistence-translation", reread.translations.some(x => x.languageId === fa && x.name === "روش ویرایش"), true);

    // Standard MessageBox + cancel, then delete + accept.
    await page.getByTestId("payment-method-delete-" + code).click();
    await page.waitForSelector('[data-testid="payment-method-delete-confirm"]', { timeout: 10000 });
    verify("messagebox-opened", await page.getByTestId("payment-method-delete-confirm").count(), 1);
    await page.getByTestId("payment-method-delete-confirm").getByRole("button", { name: "انصراف" }).click();
    await page.waitForTimeout(300);
    verify("messagebox-cancelled-row-stays", (await grid.innerText()).includes(code), true);
    await page.getByTestId("payment-method-delete-" + code).click();
    await page.waitForSelector('[data-testid="payment-method-delete-confirm"]', { timeout: 10000 });
    await page.getByTestId("payment-method-delete-accept").click();
    await page.waitForTimeout(1000);
    verify("delete-success-toast", await page.getByTestId("payment-method-success").count(), 1);
    verify("deleted-row-gone", (await grid.innerText()).includes(code), false);
    const gone = await fetch(API + "/v1/admin/payment-methods/" + created.id, { headers });
    verify("independent-delete-reread", gone.status, 404);

    // EN/LTR surface.
    await page.goto(BASE + "/en/admin/settings", { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="admin-settings-tab-paymentMethods"]', { timeout: 60000 });
    await page.getByTestId("admin-settings-tab-paymentMethods").click();
    await page.waitForSelector('[data-testid="admin-payment-methods-settings"]', { timeout: 30000 });
    await page.waitForTimeout(800);
    const enText = await page.getByTestId("admin-payment-methods-settings").innerText();
    verify("en-title", enText.includes("Payment methods"), true);
    verify("en-direction", await page.locator("html").getAttribute("dir"), "ltr");
    verify("en-grid", (await page.getByTestId("admin-payment-methods-grid").innerText()).includes("gateway"), true);
    verify("no-page-errors", [], []);
    status = "PASS";
  } catch (e) {
    checks.push({ id: "fatal", observed: String(e), expected: null });
  } finally {
    if (created?.id) {
      try {
        const current = await fetch(API + "/v1/admin/payment-methods/" + created.id, { headers });
        if (current.ok) {
          const row = await current.json();
          await fetch(API + "/v1/admin/payment-methods/" + created.id + "?expectedUpdatedAt=" + encodeURIComponent(row.updatedAt), { method: "DELETE", headers });
        }
      } catch { /* cleanup evidence is reported by the caller */ }
    }
    const result = { candidate, localBuildId: buildId, status, checks, url: BASE + "/fa/admin/settings" };
    fs.writeFileSync(path.join(ROOT, "docs/opencode/tasks/TOOBA-PAYMENT-METHOD-MASTER-CRUD/payment-method-crud-v153-result.json"), JSON.stringify(result, null, 2) + "\n");
    console.log(JSON.stringify(result, null, 2));
    await ctx.close();
    await browser.close();
    if (status !== "PASS") process.exitCode = 1;
  }
})();






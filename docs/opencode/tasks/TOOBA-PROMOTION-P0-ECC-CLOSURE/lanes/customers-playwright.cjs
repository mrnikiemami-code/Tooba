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
  const buildId = fs.readFileSync(path.join(ROOT, "src/frontend/.next/BUILD_ID"), "utf8").trim();
  const candidate = execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim();
  const browser = await pw.chromium.launch({ headless: true });
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: "fa-IR" });
  await ctx.addInitScript(a => localStorage.setItem("tooba.adminActorUserId", a), dev.actorUserId);
  const page = await ctx.newPage();
  let status = "FAIL";
  const open = async () => {
    await page.goto("http://127.0.0.1:3000/fa/admin/promotions/design-preview", { waitUntil: "domcontentloaded", timeout: 60000 });
    await page.waitForSelector('[data-testid="promotion-design-preview"]', { timeout: 60000 });
    await page.getByTestId("promotion-preview-new").click();
    await page.waitForSelector('[data-testid="promotion-preview-workspace"]', { timeout: 20000 });
    await page.getByTestId("promotion-preview-nav-customers").click();
    await page.waitForTimeout(300);
  };
  try {
    await open();
    verify("fa-target-tab", await page.getByTestId("promotion-preview-target-customers").count(), 1);
    verify("removed-header", (await page.getByTestId("promotion-preview-target-customers").innerText()).includes("مشتریان مشمول کمپین"), false);
    verify("removed-hint", (await page.getByTestId("promotion-preview-target-customers").innerText()).includes("هدف‌گیری مشتری فقط از همین‌جاست"), false);
    verify("removed-header-label", (await page.getByTestId("promotion-preview-target-customers").innerText()).includes("مشتریان هدف"), false);
    verify("customer-panes", await page.getByTestId("promotion-target-pane-choose").count(), 1);
    verify("selected-pane", await page.getByTestId("promotion-target-pane-selected").count(), 1);
    verify("selected-pane-label", (await page.getByTestId("promotion-target-pane-selected").innerText()).includes("انتخاب شده ها"), true);
    verify("all-explicit", await page.getByTestId("promotion-target-mode-all").isChecked(), true);
    verify("no-implicit-builder-in-all", await page.getByTestId("promotion-target-include-builder").count(), 0);
    await page.getByTestId("promotion-target-mode-selected").check();
    const inc = page.getByTestId("promotion-target-include-builder");
    const ex = page.getByTestId("promotion-target-exclude-builder");
    verify("include-builder", await inc.count(), 1);
    verify("exclude-builder", await ex.count(), 1);
    verify("builder-empty", (await inc.innerText()).includes("هنوز شرطی"), true);
    await inc.getByRole("button", { name: "افزودن شرط" }).first().click();
    const fieldSelect = inc.locator("select").nth(1);
    const fieldOptions = await fieldSelect.locator("option").allTextContents();
    verify("only-customer-fields", fieldOptions.length, 3);
    verify("has-membership", fieldOptions.includes("سطح عضویت"), true);
    verify("has-group", fieldOptions.includes("گروه مشتریان"), true);
    verify("has-direct", fieldOptions.includes("انتخاب مستقیم مشتریان"), true);
    verify("no-product-field", fieldOptions.includes("دسته") || fieldOptions.includes("کالا"), false);
    await fieldSelect.selectOption("customerPartyId");
    await page.waitForTimeout(200);
    await inc.getByRole("button", { name: "انتخاب مشتریان" }).click();
    await page.waitForTimeout(1200);
    const picker = page.getByTestId("promotion-customer-picker");
    verify("picker-open", await picker.count(), 1);
    const rows = picker.locator(".ag-row");
    verify("picker-rows", (await rows.count()) > 0, true);
    await picker.locator(".ag-selection-checkbox").nth(0).click();
    await picker.locator(".ag-selection-checkbox").nth(1).click();
    await page.waitForTimeout(300);
    verify("picker-count-2", (await picker.getByTestId("promotion-customer-picker-count").innerText()).includes("۲"), true);
    await picker.getByTestId("promotion-customer-picker-tab-selected").click();
    await page.waitForTimeout(1500);
    verify("selected-tab-retains", await picker.locator(".ag-row").count(), 2);
    await picker.getByTestId("promotion-customer-picker-tab-all").click();
    await page.waitForTimeout(300);
    await picker.locator(".ag-selection-checkbox").nth(2).click();
    await page.waitForTimeout(300);
    verify("picker-count-3", (await picker.getByTestId("promotion-customer-picker-count").innerText()).includes("۳"), true);
    await picker.getByTestId("promotion-customer-picker-tab-selected").click();
    await page.waitForTimeout(1500);
    verify("selected-tab-retains-3", await picker.locator(".ag-row").count(), 3);
    await picker.getByTestId("promotion-customer-picker-confirm").click();
    await page.waitForTimeout(400);
    verify("no-customer-tags", (await inc.innerText()).includes("۳ مشتری انتخاب‌شده"), true);
    verify("no-tag-names", (await inc.innerText()).includes("آزمون چندفروشنده"), false);
    await page.setViewportSize({ width: 1920, height: 1080 });
    const chooseWidth = await page.evaluate(() => document.body.getBoundingClientRect().width);
    await page.getByTestId("promotion-target-pane-selected").click();
    await page.waitForTimeout(800);
    const selectedWidth = await page.evaluate(() => document.body.getBoundingClientRect().width);
    verify("pane-width-stable", Math.abs(chooseWidth - selectedWidth) < 1, true);
    verify("selected-table-rows", await page.getByTestId("promotion-target-selected-table").locator(".ag-row").count(), 3);
    const tableText = await page.getByTestId("promotion-target-selected-table").innerText();
    verify("selected-table-header", tableText.includes("مشتری"), true);
    verify("selected-table-code-column", tableText.includes("کد مشتری"), true);
    verify("selected-table-group-column", tableText.includes("گروه مشتری"), true);
    verify("selected-table-tier-column", tableText.includes("سطح عضویت"), true);
    const tableHeaders = await page.getByTestId("promotion-target-selected-table").getByRole("columnheader").allTextContents();
    verify("selected-table-rtl-first-name", tableHeaders[0], "نام مشتری");
    const nameHeader = page.getByTestId("promotion-target-selected-table").getByRole("columnheader").filter({ hasText: "نام مشتری" }).first();
    const codeHeader = page.getByTestId("promotion-target-selected-table").getByRole("columnheader").filter({ hasText: "کد مشتری" }).first();
    const nameBox = await nameHeader.boundingBox();
    const codeBox = await codeHeader.boundingBox();
    verify("name-header-right-of-code", Boolean(nameBox && codeBox && nameBox.x > codeBox.x), true);
    verify("selected-table-code-value", /C-\d{6}/.test(tableText), true);
    verify("selected-table-group-value", ["خرده‌فروشی", "عمده‌فروشی", "مشتریان ویژه"].some((label) => tableText.includes(label)), true);
    verify("selected-table-tier-value", ["برنز", "نقره‌ای", "طلایی"].some((label) => tableText.includes(label)), true);
    const advancedFilter = page.getByTestId("promotion-target-selected-table").getByRole("button", { name: "فیلتر پیشرفته" });
    verify("selected-table-advanced-filter", await advancedFilter.count(), 1);
    await advancedFilter.click();
    await page.waitForTimeout(300);
    await page.keyboard.press("Escape");
    await page.getByTestId("promotion-target-pane-choose").click();
    await page.waitForTimeout(300);
    await inc.getByRole("button", { name: "افزودن شرط" }).first().click();
    const field2 = inc.locator("select").filter({ has: page.locator('option[value="membershipTier"]') }).last();
    await field2.selectOption("membershipTier");
    const membershipValue = inc.getByRole("button", { name: "سطح عضویت" });
    await membershipValue.click();
    const multiSearch = page.getByTestId("promotion-target-include-builder-membershipTier-search");
    verify("multi-select-search", await multiSearch.count(), 1);
    await multiSearch.fill("طلایی");
    verify("multi-select-filtered", await inc.getByRole("checkbox", { name: "طلایی" }).count(), 1);
    await inc.getByRole("checkbox", { name: "طلایی" }).click();
    await page.waitForTimeout(150);
    if (!(await inc.getByRole("checkbox", { name: "نقره‌ای" }).isVisible())) await membershipValue.click();
    const membershipSearchAgain = page.getByTestId("promotion-target-include-builder-membershipTier-search");
    if (await membershipSearchAgain.count()) await membershipSearchAgain.fill("");
    await inc.getByRole("checkbox", { name: "نقره‌ای" }).click();
    await page.waitForTimeout(200);
    verify("membership-multi-values", (await membershipValue.innerText()).includes("طلایی") && (await membershipValue.innerText()).includes("نقره‌ای"), true);
    const ruleRow = inc.locator(".rule").last();
    const fieldBox = await ruleRow.locator("select").first().boundingBox();
    const operatorBox = await ruleRow.locator("select").nth(1).boundingBox();
    const valueBox = await inc.getByRole("button", { name: "سطح عضویت" }).last().boundingBox();
    verify("aligned-controls", Boolean(fieldBox && operatorBox && valueBox && Math.abs(fieldBox.y - operatorBox.y) <= 2 && Math.abs(fieldBox.y - valueBox.y) <= 2), true);
    verify("red-remove-icon", await inc.getByRole("button", { name: "حذف" }).first().evaluate(el => el.className.includes("text-danger")), true);
    await inc.getByRole("button", { name: "افزودن گروه" }).first().click();
    await page.waitForTimeout(300);
    verify("nested-group", (await inc.getByRole("button", { name: "افزودن شرط" }).count()) >= 2, true);
    verify("group-color", await inc.locator('[data-condition-depth="1"]').count(), 1);
    verify("group-tint", await inc.locator('[data-condition-depth="1"]').first().evaluate(el => el.className.includes("border-s-info") || el.className.includes("border-s-warning")), true);
    await inc.getByRole("checkbox", { name: "نقیض (NOT)" }).first().check();
    verify("not-readable", await inc.getByRole("checkbox", { name: "نقیض (NOT)" }).first().isChecked(), true);
    await ex.getByRole("button", { name: "افزودن شرط" }).first().click();
    const exField = ex.locator("select").nth(1);
    await exField.selectOption("customerSegment");
    await ex.getByRole("button", { name: "گروه مشتریان" }).click();
    await ex.getByRole("checkbox", { name: "عمده‌فروشی" }).click();
    await page.waitForTimeout(200);
    verify("explicit-exclusion", (await ex.getByRole("button", { name: "گروه مشتریان" }).innerText()).includes("عمده‌فروشی"), true);
    // EN + responsive
    await page.getByTestId("promotion-preview-iface-en").click();
    await page.waitForTimeout(300);
    verify("en-direction", await page.getByTestId("promotion-design-preview").getAttribute("dir"), "ltr");
    verify("en-target", (await page.getByTestId("promotion-preview-target-customers").innerText()).includes("Select customers"), true);
    for (const vp of [{ width: 1024, height: 800 }, { width: 390, height: 844 }]) {
      await page.setViewportSize(vp);
      verify("no-overflow-" + vp.width, await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), true);
    }
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByTestId("promotion-preview-iface-fa").click();
    // Conditions must not expose customer targeting fields
    await page.getByTestId("promotion-preview-nav-rule-builder").click();
    await page.waitForTimeout(300);
    const cond = page.getByTestId("promotion-preview-rule-builder");
    verify("condition-builder-present", await cond.count(), 1);
    const condSource = fs.readFileSync(path.join(ROOT, "src/frontend/app/admin/promotions/design-preview/preview-rule-builder.tsx"), "utf8");
    verify("condition-source-customer-filter", condSource.includes("CUSTOMER_TARGETING_FIELDS") && condSource.includes("CONDITION_FACT_FIELDS"), true);
    verify("condition-source-keeps-history", condSource.includes("PREVIEW_FACT_FIELDS.filter"), true);
    // Read-only summary
    await page.getByTestId("promotion-preview-save-draft").click();
    await page.waitForTimeout(500);
    const view = page.locator('[data-testid^="promotion-preview-view-"]').first();
    verify("readonly-action", await view.count(), 1);
    await view.click();
    await page.waitForTimeout(400);
    const readonly = page.getByTestId("promotion-preview-readonly");
    verify("readonly-target", (await readonly.innerText()).includes("مشتریان مشمول کمپین"), true);
    verify("readonly-no-builder", await page.getByTestId("promotion-target-include-builder").count(), 0);
    status = "PASS";
  } catch (e) {
    checks.push({ id: "fatal", observed: String(e), expected: null });
  } finally {
    const result = { candidate, localBuildId: buildId, status, checks, url: "http://127.0.0.1:3000/fa/admin/promotions/design-preview" };
    fs.writeFileSync(path.join(ROOT, "docs/opencode/tasks/TOOBA-PROMOTION-P0-ECC-CLOSURE/lanes/customers-playwright-result.json"), JSON.stringify(result, null, 2) + "\n");
    console.log(JSON.stringify(result, null, 2));
    await ctx.close();
    await browser.close();
    if (status !== "PASS") process.exitCode = 1;
  }
})();










import "../../../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement, useState } from "react";
import test from "node:test";
import {
  click,
  ensureDom,
  mount,
  q,
  qq,
  setInputValue,
  setSelectValue,
} from "../../../../features/order-carrier-execution/test-dom-harness.ts";
import { previewMessages } from "./preview-i18n.ts";
import { PreviewTargetCustomers } from "./preview-target-customers.tsx";
import { previewEmptyCustomerTarget } from "./preview-model-customers.ts";
import type { PreviewCampaign, PreviewLocale } from "./preview-model.ts";

function TargetFixture({ locale }: { locale: PreviewLocale }) {
  const [target, setTarget] = useState(previewEmptyCustomerTarget);
  const campaign = { targetCustomers: target } as PreviewCampaign;
  return createElement(
    "div",
    { dir: locale === "fa" ? "rtl" : "ltr" },
    createElement("output", { "data-testid": "target-mode" }, target.mode),
    createElement(PreviewTargetCustomers, {
      campaign,
      locale,
      messages: previewMessages(locale),
      onChange: setTarget,
    }),
  );
}

ensureDom();

test("customer targeting is one accessible three-tab row and exclusions do not change inclusion mode", async () => {
  const tree = await mount(createElement(TargetFixture, { locale: "fa" }));
  try {
    const tabs = qq(tree.container, '[role="tab"]');
    assert.equal(tabs.length, 3);
    assert.deepEqual(
      tabs.map((tab) => tab.id),
      ["promotion-target-tab-all", "promotion-target-tab-dynamic", "promotion-target-tab-exclude"],
    );
    const tabList = q(tree.container, '[role="tablist"][aria-orientation="horizontal"]');
    assert.match(tabList.className, /grid-cols-3/);
    assert.equal(q(tree.container, '[data-testid="promotion-target-mode-all"]').getAttribute("aria-selected"), "true");

    await click(q(tree.container, '[data-testid="promotion-target-mode-dynamic"]'));
    assert.equal(q(tree.container, '[data-testid="target-mode"]').textContent, "selected");
    assert.ok(tree.container.querySelector('[role="tabpanel"][aria-labelledby="promotion-target-tab-dynamic"]'));
    assert.ok(tree.container.querySelector('[data-testid="promotion-target-include-builder"]'));

    await click(q(tree.container, '[data-testid="promotion-target-mode-exclude"]'));
    assert.equal(q(tree.container, '[data-testid="target-mode"]').textContent, "selected");
    assert.ok(tree.container.querySelector('[role="tabpanel"][aria-labelledby="promotion-target-tab-exclude"]'));
    assert.ok(tree.container.querySelector('[data-testid="promotion-target-exclude-builder"]'));
    assert.equal(tree.container.querySelector('[data-testid="promotion-target-include-builder"]'), null);

    await click(q(tree.container, '[data-testid="promotion-target-mode-all"]'));
    assert.equal(q(tree.container, '[data-testid="target-mode"]').textContent, "all");
    await click(q(tree.container, '[data-testid="promotion-target-mode-exclude"]'));
    assert.equal(q(tree.container, '[data-testid="target-mode"]').textContent, "all");
    await click(q(tree.container, '[data-testid="promotion-target-mode-dynamic"]'));
    assert.equal(q(tree.container, '[data-testid="target-mode"]').textContent, "selected");
  } finally {
    await tree.unmount();
  }
});

test("dynamic selection exposes only direct customers, membership and customer groups through shared controls", async () => {
  const tree = await mount(createElement(TargetFixture, { locale: "en" }));
  try {
    await click(q(tree.container, '[data-testid="promotion-target-mode-dynamic"]'));

    const addCondition = q(tree.container, '[data-testid="promotion-target-include-builder-add-condition"]') as HTMLSelectElement;
    assert.deepEqual(
      Array.from(addCondition.options).slice(1).map((option) => option.value),
      ["customerPartyId", "membershipTier", "customerSegment"],
    );

    await setSelectValue(addCondition, "membershipTier");
    const membershipTrigger = q(tree.container, '[data-testid="promotion-customer-value-membershipTier"]');
    await click(membershipTrigger);
    const membershipDropdown = q(tree.container, '[data-testid="promotion-customer-value-membershipTier-dropdown"]');
    const membershipSearch = q(membershipDropdown, '[data-testid="promotion-customer-value-membershipTier-search"]');
    await setInputValue(membershipSearch, "Gold");
    const membershipRows = qq(membershipDropdown, "label");
    assert.equal(membershipRows.length, 1);
    assert.match(membershipRows[0]?.textContent ?? "", /Gold/);
    assert.ok(membershipRows[0]?.className.includes("min-h-11"));
    await click(q(membershipRows[0]!, 'input[type="checkbox"]'));
    assert.match(
      q(tree.container, '[data-testid="promotion-customer-value-membershipTier"]').textContent ?? "",
      /1 selected/,
    );

    await click(membershipTrigger);
    const addGroupCondition = q(tree.container, '[data-testid="promotion-target-include-builder-add-condition"]') as HTMLSelectElement;
    await setSelectValue(addGroupCondition, "customerSegment");
    const groupTrigger = q(tree.container, '[data-testid="promotion-customer-value-customerSegment"]');
    await click(groupTrigger);
    const groupDropdown = q(tree.container, '[data-testid="promotion-customer-value-customerSegment-dropdown"]');
    const groupSearch = q(groupDropdown, '[data-testid="promotion-customer-value-customerSegment-search"]');
    await setInputValue(groupSearch, "Wholesale");
    const groupRows = qq(groupDropdown, "label");
    assert.equal(groupRows.length, 1);
    await click(q(groupRows[0]!, 'input[type="checkbox"]'));
    assert.match(
      q(tree.container, '[data-testid="promotion-customer-value-customerSegment"]').textContent ?? "",
      /1 selected/,
    );

    await click(q(tree.container, '[data-testid="promotion-target-mode-exclude"]'));
    assert.equal(tree.container.querySelector('[data-testid="promotion-target-include-builder"]'), null);
    await click(q(tree.container, '[data-testid="promotion-target-mode-dynamic"]'));
    assert.match(
      q(tree.container, '[data-testid="promotion-customer-value-membershipTier"]').textContent ?? "",
      /1 selected/,
    );
    assert.match(
      q(tree.container, '[data-testid="promotion-customer-value-customerSegment"]').textContent ?? "",
      /1 selected/,
    );
    assert.equal(tree.container.querySelector('[data-testid$="-selected-summary"]'), null);
    await click(q(tree.container, '[data-testid="promotion-customer-value-membershipTier"]'));
    const reopened = q(tree.container, '[data-testid="promotion-customer-value-membershipTier-dropdown"]');
    await click(q(reopened, '[data-testid="promotion-customer-value-membershipTier-filter-selected"]'));
    assert.equal(qq(reopened, "label").length, 1);
    assert.match(qq(reopened, "label")[0]?.textContent ?? "", /Gold/);
    assert.equal((q(reopened, 'input[type="checkbox"]') as HTMLInputElement).checked, true);
    await click(q(tree.container, '[data-testid="promotion-customer-value-membershipTier"]'));
    await click(q(tree.container, '[data-testid="promotion-customer-value-customerSegment"]'));
    const reopenedGroup = q(tree.container, '[data-testid="promotion-customer-value-customerSegment-dropdown"]');
    await click(q(reopenedGroup, '[data-testid="promotion-customer-value-customerSegment-filter-selected"]'));
    assert.equal(qq(reopenedGroup, "label").length, 1);
    assert.match(qq(reopenedGroup, "label")[0]?.textContent ?? "", /Wholesale/);
    assert.equal((q(reopenedGroup, 'input[type="checkbox"]') as HTMLInputElement).checked, true);
  } finally {
    await tree.unmount();
  }
});

test("excluded tab warns on incomplete criteria, counts selected values and keeps the exclusion editor separate", async () => {
  const tree = await mount(createElement(TargetFixture, { locale: "fa" }));
  try {
    await click(q(tree.container, '[data-testid="promotion-target-mode-exclude"]'));
    const addCondition = q(tree.container, '[data-testid="promotion-target-exclude-builder-add-condition"]') as HTMLSelectElement;
    await setSelectValue(addCondition, "customerSegment");

    const excludeTab = q(tree.container, '[data-testid="promotion-target-mode-exclude"]');
    assert.match(excludeTab.className, /bg-warning|border-warning/);
    assert.equal(excludeTab.querySelector("span:last-child")?.textContent, "۰");
    assert.match(q(tree.container, '[data-testid="promotion-target-exclude-builder"]').textContent ?? "", /نوع مورد استثنا/);
    assert.equal(tree.container.querySelector('[data-testid="promotion-target-include-builder"]'), null);
    assert.match(tree.container.textContent ?? "", /استثنای ناقص ثبت شده است/);

    const groupTrigger = q(tree.container, '[data-testid="promotion-customer-value-customerSegment"]');
    await click(groupTrigger);
    const dropdown = q(tree.container, '[data-testid="promotion-customer-value-customerSegment-dropdown"]');
    const search = q(dropdown, '[data-testid="promotion-customer-value-customerSegment-search"]');
    await setInputValue(search, "VIP");
    const rows = qq(dropdown, "label");
    assert.equal(rows.length, 1);
    await click(q(rows[0]!, 'input[type="checkbox"]'));

    const selectedExcludeTab = q(tree.container, '[data-testid="promotion-target-mode-exclude"]');
    assert.equal(selectedExcludeTab.querySelector("span:last-child")?.textContent, "۱");
    assert.match(selectedExcludeTab.className, /bg-warning|border-warning/);
    await click(q(tree.container, '[data-testid="promotion-target-mode-all"]'));
    await click(q(tree.container, '[data-testid="promotion-target-mode-exclude"]'));
    assert.equal(q(tree.container, '[data-testid="promotion-target-mode-exclude"]').querySelector("span:last-child")?.textContent, "۱");
  } finally {
    await tree.unmount();
  }
});

test("matching controls are in shared headers and toggle without a second select", async () => {
  for (const locale of ["fa", "en"] as const) {
    const tree = await mount(createElement(TargetFixture, { locale }));
    try {
      await click(q(tree.container, '[data-testid="promotion-target-mode-dynamic"]'));
      await setSelectValue(q(tree.container, '[data-testid="promotion-target-include-builder-add-condition"]') as HTMLSelectElement, "customerPartyId");
      const header = q(tree.container, '[data-condition-header]');
      const include = q(header, '[data-condition-operator-value="in"]');
      const exclude = q(header, '[data-condition-operator-value="notIn"]');
      assert.equal(include.getAttribute("aria-pressed"), "true");
      assert.equal(exclude.getAttribute("aria-pressed"), "false");
      assert.equal(include.textContent, locale === "fa" ? "شامل باشد" : "Include");
      assert.equal(exclude.textContent, locale === "fa" ? "شامل نباشد" : "Exclude");
      await click(exclude);
      assert.equal(q(header, '[data-condition-operator-value="notIn"]').getAttribute("aria-pressed"), "true");
      assert.equal(q(header, '[data-condition-operator-value="in"]').getAttribute("aria-pressed"), "false");
      assert.ok(tree.container.querySelector('[data-testid="promotion-customer-open-picker"]'));
      assert.equal(tree.container.querySelector('select[aria-label="' + (locale === "fa" ? "نحوه تطبیق" : "Matching operator") + '"]'), null);
      await click(q(header, '[data-condition-operator-value="in"]'));
      assert.equal(q(header, '[data-condition-operator-value="in"]').getAttribute("aria-pressed"), "true");
    } finally { await tree.unmount(); }
  }
});

import "../../../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement, useState } from "react";
import test from "node:test";
import { click, ensureDom, mount, q, qq, setInputValue } from "../../../../features/order-carrier-execution/test-dom-harness.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PlanEditor } from "./preview-funding-plans.tsx";
import {
  previewNewFundingPlanV2, previewValidateFundingPlan,
  type PreviewFundingAllocationV2, type PreviewFundingContext, type PreviewFundingMode, type PreviewFundingPlanV2,
} from "./preview-funding-model.ts";

const context: PreviewFundingContext = { edition: "marketplace-platform", ownerSellerId: null, sellerAuthorized: false, settlementSupportsMultiplePartners: false, storePartyId: "store" };
const messages = promotionPreviewMessagesFor("fa-IR");
const culture = "fa-IR";
const percentText = (bps: number) => `${bps / 100}%`;

function PlanFixture() {
  const [plan, setPlan] = useState<PreviewFundingPlanV2 | null>(() => previewNewFundingPlanV2("shared", context, 1));
  const [mode] = useState<PreviewFundingMode>("shared");
  const [serial, setSerial] = useState(3);
  return createElement(PlanEditor, {
    plan, mode, modeSource: "authored", context,
    allowedModes: ["platform", "seller", "partner", "shared"],
    messages, culture, sellerOptions: [], serial, testId: "fund",
    validation: plan ? previewValidateFundingPlan(plan, context) : null,
    percentText,
    onCreate: (next: PreviewFundingMode, preserve?: readonly PreviewFundingAllocationV2[]) => void previewNewFundingPlanV2(next, context, serial + 1, preserve),
    onChange: (next) => setPlan(next),
    onSerial: setSerial,
    compact: true,
  });
}

ensureDom();

test("funding plan editor: quiet untouched form, distinct partners with filtered pickers, exact-total success and one actionable invalid line", async () => {
  const tree = await mount(createElement(PlanFixture));
  try {
    // 1) Quiet initial form: neutral total prompt, never a red/blocking message before input.
    const initialStatus = q(tree.container, '[data-testid="fund-total-status"]');
    assert.equal(initialStatus.className.includes("text-danger"), false, "untouched total line is not red");
    assert.equal(tree.container.querySelector('[data-testid="fund-total-issue"]'), null, "no blocking issue on untouched form");

    // 2) Remove the seeded platform + seller rows so this is a partner-only shared plan.
    await click(q(tree.container, '[data-testid="fund-row-fund-1-platform-remove"]'));
    await click(q(tree.container, '[data-testid="fund-row-fund-2-seller-remove"]'));

    // 3) Add two distinct commercial partners: one compact repeatable «افزودن شریک» action.
    await click(q(tree.container, '[data-testid="fund-add"]'));
    await click(q(tree.container, '[data-testid="fund-add"]'));

    const partner1 = q(tree.container, '[data-testid="fund-row-fund-3-partner-party"]');
    const partner2 = q(tree.container, '[data-testid="fund-row-fund-4-partner-party"]');
    assert.ok(partner1 && partner2, "two partner rows exist");

    await click(partner1);
    await click(q(tree.container, '[data-testid="fund-row-fund-3-partner-party-option"][data-value="partner-gamma"]'));

    // 4) The second picker filters the first row's selection out (no duplicate partner identity).
    await click(partner2);
    const row2PartnerValues = qq(tree.container, '[data-testid="fund-row-fund-4-partner-party-option"]')
      .map((option) => option.getAttribute("data-value") ?? "");
    assert.equal(row2PartnerValues.includes("partner-gamma"), false, "second picker excludes the already-chosen partner");
    assert.equal(row2PartnerValues.includes("partner-delta"), true, "second picker still offers other approved partners");
    await click(q(tree.container, '[data-testid="fund-row-fund-4-partner-party-option"][data-value="partner-delta"]'));

    // 5) Partner-only shared 60/40 (allowed without a settlement contract in this preview) sums to 100%.
    await setInputValue(q(tree.container, '[data-testid="fund-row-fund-3-partner-share"]') as HTMLInputElement, "60");
    await setInputValue(q(tree.container, '[data-testid="fund-row-fund-4-partner-share"]') as HTMLInputElement, "40");
    const okStatus = q(tree.container, '[data-testid="fund-total-status"]');
    assert.equal(okStatus.className.includes("text-success"), true, "exact 100% total is shown as success");
    assert.equal(tree.container.querySelector('[data-testid="fund-total-issue"]'), null, "no blocking issue when the total is valid");

    // 6) A wrong total (60/30) shows red with exactly one actionable issue line — never contradictory stacks.
    await setInputValue(q(tree.container, '[data-testid="fund-row-fund-4-partner-share"]') as HTMLInputElement, "30");
    const badStatus = q(tree.container, '[data-testid="fund-total-status"]');
    assert.equal(badStatus.className.includes("text-danger"), true, "invalid total is red");
    const issues = qq(tree.container, '[data-testid="fund-total-issue"]');
    assert.equal(issues.length, 1, "exactly one actionable total line");
  } finally {
    await tree.unmount();
  }
});

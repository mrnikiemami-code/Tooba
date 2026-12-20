import assert from "node:assert/strict";
import { test } from "node:test";
import { PREVIEW_CAMPAIGNS } from "./preview-fixtures-campaigns.ts";
import { PREVIEW_SCENARIOS, previewScenarioInputs } from "./preview-model-scenarios.ts";
import { previewSimulatorEvaluate } from "./preview-simulator-model.ts";
import { previewEmptyCustomerTarget } from "./preview-model-customers.ts";
import { previewEmptyItemScope } from "./preview-model-item-scope.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";

const draft: PreviewCampaign = { ...PREVIEW_CAMPAIGNS[0]!, status: "draft" };
const inputs = { ...previewScenarioInputs(PREVIEW_SCENARIOS[0]!), paymentMethod: "wallet" };
test("owner simulator evaluates the current draft instead of the fixture output", () => {
  const initial = previewSimulatorEvaluate(draft, inputs, "marketplace-platform");
  assert.equal(initial.status, "evaluated");
  if (initial.status !== "evaluated") return;
  assert.equal(initial.result.order.subtotalMinor, 2_000_000);
  assert.equal(initial.result.order.lineDiscountMinor, 400_000);
  assert.equal(initial.result.order.payableMinor, 1_600_000);
  assert.equal(initial.summary.benefitMinor, 400_000);
  const edited = previewSimulatorEvaluate(draft, { ...inputs, basket: inputs.basket.map(line => ({ ...line, quantity: 3 })) }, "marketplace-platform");
  assert.equal(edited.status, "evaluated");
  if (edited.status !== "evaluated") return;
  assert.equal(edited.result.order.lineDiscountMinor, 600_000);
  assert.equal(edited.result.order.payableMinor, 2_400_000);
  assert.equal(edited.summary.benefitMinor, 600_000);
  assert.equal(draft.status, "draft");
});
test("invalid limits, missing shipping, foreign currency and empty basket never return money", () => {
  assert.deepEqual(previewSimulatorEvaluate(draft, inputs, "marketplace-platform", true), { status: "blocked", reason: "invalid-limits" });
  assert.deepEqual(previewSimulatorEvaluate(draft, { ...inputs, shipping: { ...inputs.shipping, quote: "unknown" } }, "marketplace-platform"), { status: "blocked", reason: "shipping" });
  assert.deepEqual(previewSimulatorEvaluate({ ...draft, currencyCode: "AED" }, inputs, "marketplace-platform"), { status: "blocked", reason: "currency" });
  assert.deepEqual(previewSimulatorEvaluate(draft, { ...inputs, basket: [] }, "marketplace-platform"), { status: "blocked", reason: "basket" });
});
test("live customer and item selection membership is never inferred from sample IDs", () => {
  const targetCustomers = { ...previewEmptyCustomerTarget(), mode: "selected" as const };
  assert.deepEqual(previewSimulatorEvaluate({ ...draft, targetCustomers }, inputs, "marketplace-platform"), { status: "blocked", reason: "customer-target" });
  const itemScope = previewEmptyItemScope();
  itemScope.mode = "direct";
  itemScope.direct.productSet = { selectionSetId: "real-set", setRevision: 1, memberCount: 500 };
  const scoped = { ...draft, rules: [{ id: "rule-1", condition: draft.condition, rewards: draft.rewards, itemScope }] };
  assert.deepEqual(previewSimulatorEvaluate(scoped, inputs, "marketplace-platform"), { status: "blocked", reason: "item-selection" });
});

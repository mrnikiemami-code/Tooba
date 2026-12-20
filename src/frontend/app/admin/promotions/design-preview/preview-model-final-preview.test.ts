/** TOOBA-S11-A final UI preview — pure model tests (design only). */

import assert from "node:assert/strict";
import test from "node:test";

import {
  PREVIEW_LIMIT_EXCESS_CASES, PREVIEW_PARTNERS, PREVIEW_SHARED_BUNDLE,
  previewBudgetAvailable, previewBundleNormalTotal, previewBundleState, previewDefaultFinalLimits,
  previewFinalLimitIssues, previewFixedBasis, previewFixedExample, previewFundingPlanFor,
  previewFundingPlanIssues, previewFundingSplitByPlan, previewResolveFundingPlan,
  previewRewardRepeatable, previewRewardTargetMode, previewRuleSelectsItems, previewUnitPriceRows, previewUnitPriceStatus,
  previewGiftChoiceIssues, previewLegacySameGift, type PreviewFundingPlan,
} from "./preview-model-final-preview.ts";
import { ownerNewPredicate, type OwnerConditionType } from "./preview-owner-conditions.ts";
import { PREVIEW_FULL_PLATFORM_FUNDING, previewNewReward, type PreviewReward } from "./preview-model-rewards.ts";
import { PREVIEW_SCENARIOS, PREVIEW_SCENARIO_CUSTOMERS, previewScenarioById, previewScenarioInputs, previewScenarioSignature } from "./preview-model-scenarios.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { promotionSimulatorMessagesFor } from "../../../../lib/i18n/promotion-simulator-messages.ts";

const reward = (over: Record<string, unknown>): PreviewReward => ({ ...previewNewReward("line-fixed", "r-1"), funding: PREVIEW_FULL_PLATFORM_FUNDING, ...over } as PreviewReward);

test("shared bundle: fixed, choose-N, incomplete and extra-item states", () => {
  assert.equal(previewBundleNormalTotal(PREVIEW_SHARED_BUNDLE), 280_000);
  const cart = PREVIEW_SHARED_BUNDLE.components.map((item) => ({ ...item }));
  const fixed = previewBundleState(PREVIEW_SHARED_BUNDLE, "fixed", [], cart, 180_000);
  assert.equal(fixed.complete, true);
  assert.equal(fixed.savingMinor, 100_000);
  const incomplete = previewBundleState(PREVIEW_SHARED_BUNDLE, "fixed", [], cart.slice(0, 2), 180_000);
  assert.equal(incomplete.complete, false);
  assert.equal(incomplete.savingMinor, 0);
  const choose = previewBundleState(PREVIEW_SHARED_BUNDLE, "choose-n", ["offer-1", "offer-3"], cart, 200_000);
  assert.equal(choose.complete, true);
  const extras = previewBundleState(PREVIEW_SHARED_BUNDLE, "fixed", [], [...cart, { offerId: "offer-2", variantId: "v", sellerId: "seller-2", quantity: 1, unit: "piece", unitPriceMinor: 1_000_000 }], 180_000);
  assert.equal(extras.extraItemMinor, 1_000_000);
  // Cart lines provide their own sample prices to the extra-item calculation.
  const extrasByLinePrice = previewBundleState(PREVIEW_SHARED_BUNDLE, "fixed", [], [...cart, { offerId: "offer-2", variantId: "v", sellerId: "seller-2", quantity: 1, unit: "piece", unitPriceMinor: 2_500_000 }], 180_000);
  assert.equal(extrasByLinePrice.extraItemMinor, 2_500_000);
});

test("targets, fixed bases, repetition matrix and legacy same gift", () => {
  assert.equal(previewRewardTargetMode(reward({ kind: "line-fixed" })), "selected");
  assert.equal(previewRewardTargetMode(reward({ kind: "cart-fixed" })), "cart");
  assert.equal(previewRewardTargetMode(reward({ kind: "line-percentage", design: { targetMode: "matched" } })), "matched");
  assert.equal(previewFixedBasis(reward({ kind: "line-fixed", design: { amountBasis: "per-unit" } })), "per-unit");
  assert.equal(previewFixedBasis(reward({ kind: "line-fixed" })), "total");
  assert.deepEqual(previewFixedExample("per-unit"), { quantity: 15, amountMinor: 20_000, totalMinor: 300_000 });
  assert.deepEqual(previewFixedExample("total"), { quantity: 15, amountMinor: 20_000, totalMinor: 20_000 });
  assert.equal(previewRewardRepeatable(reward({ kind: "line-percentage" })), false);
  assert.equal(previewRewardRepeatable(reward({ kind: "line-fixed" })), true);
  assert.equal(previewRewardRepeatable(reward({ kind: "line-target-price" })), false);
  assert.equal(previewRewardRepeatable(reward({ kind: "bundle-price" })), true);
  assert.equal(previewRewardRepeatable(reward({ kind: "shipping" })), false);
  assert.equal(previewRewardRepeatable(reward({ kind: "deferred-credit", mode: "percentage" })), false);
  assert.equal(previewRewardRepeatable(reward({ kind: "deferred-credit", mode: "amount" })), true);
  assert.equal(previewLegacySameGift(reward({ kind: "gift-line", giftMode: "same" })), true);
  assert.equal(previewLegacySameGift(reward({ kind: "gift-line", giftMode: "different" })), false);
});

test("unit special price: explicit offers, no increase, reduction computed", () => {
  // Current prices come from the offer read snapshot carried on each authoring row.
  const rows = previewUnitPriceRows(reward({ kind: "line-target-price", design: { offerPrices: [
    { offerId: "offer-1", priceMinor: 3_920_000, currentMinor: 4_900_000 },
    { offerId: "offer-2", priceMinor: 3_500_000, currentMinor: 3_200_000 },
  ] } }));
  assert.equal(rows.length, 2);
  const first = previewUnitPriceStatus(rows[0]!);
  assert.equal(first.increase, false);
  assert.equal(first.reductionBps, 2000);
  assert.equal(previewUnitPriceStatus(rows[1]!).increase, true);
});

test("gift choice: duplicate variant and invalid count are rejected; fixed quantity allowed", () => {
  const options = [
    { id: "o1", offerId: "offer-1", variantId: "variant-1", bundleId: null, quantity: 2, available: true },
    { id: "o2", offerId: "offer-2", variantId: "variant-1", bundleId: null, quantity: 1, available: true },
    { id: "o3", offerId: "offer-3", variantId: "variant-2", bundleId: PREVIEW_SHARED_BUNDLE.id, quantity: 1, available: false },
  ];
  assert.ok(previewGiftChoiceIssues(options, 2).includes("choice-duplicate-variant"));
  assert.ok(previewGiftChoiceIssues(options, 4).includes("choice-count"));
  assert.ok(!previewGiftChoiceIssues(options, 2).includes("choice-quantity"));
});

test("funding plans: four modes, exact 100%, shared split and invalid totals", () => {
  const platform = previewFundingPlanFor("platform", "marketplace-platform");
  assert.deepEqual(previewFundingPlanIssues(platform, "marketplace-platform"), { totalBps: 10_000, issues: [] });
  assert.equal(previewFundingPlanFor("platform", "single-store").allocations[0]!.partyId, "store");
  const shared = previewFundingPlanFor("shared", "marketplace-platform");
  assert.equal(previewFundingPlanIssues(shared, "marketplace-platform").totalBps, 10_000);
  assert.deepEqual(previewFundingSplitByPlan(shared, 200_000).map((row) => row.amountMinor), [50_000, 150_000]);
  assert.deepEqual(previewFundingSplitByPlan(shared, 120_000).map((row) => row.amountMinor), [30_000, 90_000]);
  const total90: PreviewFundingPlan = { mode: "shared", allocations: [
    { id: "a", partyType: "platform", partyId: "platform", shareBps: 9000, agreement: "not-required" },
  ] };
  assert.ok(previewFundingPlanIssues(total90, "marketplace-platform").issues.includes("funding-total"));
  const total110: PreviewFundingPlan = { mode: "shared", allocations: [
    { id: "a", partyType: "platform", partyId: "platform", shareBps: 6000, agreement: "not-required" },
    { id: "b", partyType: "seller", partyId: "seller-1", shareBps: 5000, agreement: "approved" },
  ] };
  assert.ok(previewFundingPlanIssues(total110, "marketplace-platform").issues.includes("funding-total"));
  const negative: PreviewFundingPlan = { mode: "shared", allocations: [
    { id: "a", partyType: "platform", partyId: "platform", shareBps: 11000, agreement: "not-required" },
    { id: "b", partyType: "seller", partyId: "seller-1", shareBps: -1000, agreement: "approved" },
  ] };
  assert.ok(previewFundingPlanIssues(negative, "marketplace-platform").issues.includes("funding-negative"));
  const duplicate: PreviewFundingPlan = { mode: "shared", allocations: [
    { id: "a", partyType: "partner", partyId: "partner-alpha", shareBps: 5000, agreement: "approved" },
    { id: "b", partyType: "partner", partyId: "partner-alpha", shareBps: 5000, agreement: "approved" },
  ] };
  assert.ok(previewFundingPlanIssues(duplicate, "marketplace-platform").issues.includes("funding-duplicate"));
  const zero: PreviewFundingPlan = { mode: "shared", allocations: [
    { id: "a", partyType: "platform", partyId: "platform", shareBps: 0, agreement: "not-required" },
  ] };
  assert.ok(previewFundingPlanIssues(zero, "marketplace-platform").issues.includes("funding-zero"));
  const expired = { ...previewFundingPlanFor("partner", "marketplace-platform", PREVIEW_PARTNERS[1]!.id) };
  expired.allocations[0] = { ...expired.allocations[0]!, agreement: "expired" };
  assert.ok(previewFundingPlanIssues(expired, "marketplace-platform").issues.includes("funding-agreement"));
  const storeSeller = previewFundingPlanFor("seller", "single-store");
  assert.ok(previewFundingPlanIssues(storeSeller, "single-store").issues.includes("funding-identity"));
  assert.equal(previewResolveFundingPlan(platform, {}, "r-1"), platform);
  const override = previewFundingPlanFor("seller", "marketplace-platform");
  assert.equal(previewResolveFundingPlan(platform, { "r-1": override }, "r-1"), override);
});

test("limits: empty seed, budget state, usage caps and exceeded examples", () => {
  const limits = previewDefaultFinalLimits();
  assert.equal(limits.budgetMode, "unlimited");
  assert.equal(limits.budgetMinor, null);
  assert.equal(limits.totalCap, null);
  assert.equal(limits.perCustomerCap, null);
  assert.equal(limits.sellerLimits.length, 0);
  assert.deepEqual(previewFinalLimitIssues(limits), []);
  assert.equal(previewBudgetAvailable(limits), null);
  const funded = { ...limits, budgetMode: "limited" as const, budgetMinor: 10_000_000, reservedMinor: 1_200_000, consumedMinor: 3_400_000 };
  assert.equal(previewBudgetAvailable(funded), 10_000_000 - 1_200_000 - 3_400_000);
  assert.ok(previewFinalLimitIssues({ ...limits, budgetMode: "limited", budgetMinor: null }).includes("budget-empty"));
  assert.ok(previewFinalLimitIssues({ ...limits, budgetMode: "limited", budgetMinor: -1 }).includes("budget-negative"));
  assert.ok(previewFinalLimitIssues({ ...limits, perCustomerCap: -2 }).includes("cap-invalid"));
  assert.ok(previewFinalLimitIssues({ ...limits, behavior: "partial" }).includes("behavior-pending"));
  assert.equal(PREVIEW_LIMIT_EXCESS_CASES.length, 5);
  assert.ok(PREVIEW_LIMIT_EXCESS_CASES.every((row) => row.outcome !== "partial" || row.outcome === "pending"));
});

test("20 labeled scenarios are unique, internally consistent and stale-detecting", () => {
  assert.equal(PREVIEW_SCENARIOS.length, 20);
  assert.equal(new Set(PREVIEW_SCENARIOS.map((scenario) => scenario.id)).size, 20);
  assert.ok(PREVIEW_SCENARIO_CUSTOMERS.length >= 3);
  for (const scenario of PREVIEW_SCENARIOS) {
    const f = scenario.result.financial;
    assert.equal(f.payableBeforeTaxMinor, f.subtotalMinor - f.specialReductionMinor - f.directDiscountMinor + f.shippingBaseMinor - f.shippingDiscountMinor, scenario.id);
    assert.ok(f.payableBeforeTaxMinor >= 0, scenario.id);
    assert.ok((scenario.result.gift?.selected ?? 0) === Math.round(scenario.result.gift?.selected ?? 0), scenario.id);
    assert.ok(scenario.result.conditions.every((condition) => ["true", "false", "unknown"].includes(condition.state)), scenario.id);
  }
  const unknown = previewScenarioById("sc16")!;
  assert.ok(unknown.result.conditions.some((condition) => condition.state === "unknown"));
  assert.ok(unknown.result.conditions.every((condition) => condition.state !== "false"));
  const signature = previewScenarioSignature(previewScenarioInputs(unknown));
  const edited = previewScenarioSignature({ ...previewScenarioInputs(unknown), coupon: "CHANGED" });
  assert.notEqual(signature, edited);
  const multi = previewScenarioById("sc17")!;
  assert.equal(new Set(multi.basket.map((line) => line.sellerId)).size, 2);
  // Cashback/points never reduce the payable in their scenarios.
  for (const id of ["sc11", "sc12"]) {
    const scenario = previewScenarioById(id)!;
    assert.ok(scenario.result.cashback || scenario.result.points);
    assert.equal(scenario.result.applied.every((row) => row.kind !== "payable" && row.amountMinor >= 0), true);
  }
});

test("matched target gating follows the owner condition type", () => {
  const node = (...types: OwnerConditionType[]) => ({
    kind: "group" as const, id: "g-gate", operator: "all" as const,
    children: types.map((type, index) => ownerNewPredicate(type, `p-gate-${index}`)),
  });
  for (const type of ["offer", "variant", "category", "brand", "qualifyingQuantity"] as const)
    assert.equal(previewRuleSelectsItems(node(type)), true, type);
  for (const type of ["cartAmount", "firstPurchase", "seller", "currency"] as const)
    assert.equal(previewRuleSelectsItems(node(type)), false, type);
  // Mixed rules still select items; legacy field-only predicates keep working.
  assert.equal(previewRuleSelectsItems(node("cartAmount", "brand")), true);
  assert.equal(previewRuleSelectsItems({ kind: "predicate", id: "legacy", field: "offerId", operator: "in", value: { kind: "set", values: [] } }), true);
  assert.equal(previewRuleSelectsItems({ kind: "predicate", id: "legacy-cart", field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 1, to: null } }), false);
});

test("central resources expose identical keys across fa/en/ru and fall back to en", () => {
  for (const resolve of [promotionPreviewMessagesFor, promotionSimulatorMessagesFor]) {
    const maps = ["fa-IR", "en-US", "ru-RU"].map((culture) => resolve(culture));
    const keys = Object.keys(maps[0]!).sort();
    for (const map of maps.slice(1)) assert.deepEqual(Object.keys(map).sort(), keys);
    assert.equal((resolve("de-DE") as Record<string, string>).sampleBadge ?? (resolve("de-DE") as Record<string, string>).title,
      (resolve("en-US") as Record<string, string>).sampleBadge ?? (resolve("en-US") as Record<string, string>).title);
  }
});

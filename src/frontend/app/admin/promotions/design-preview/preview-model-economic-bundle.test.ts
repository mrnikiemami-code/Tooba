/** TOOBA-S11-A — بستهٔ اقتصادی پرداختی، وضعیت مزایا و شمارش هدیهٔ پله‌ای (پیش‌نمایش طراحی). */

import assert from "node:assert/strict";
import test from "node:test";

import {
  PREVIEW_BUNDLE_CURRENCY,
  previewDefaultEconomicBundle,
  previewEvaluateEconomicBundle,
  previewNewBundleComponent,
  type PreviewEconomicBundle,
} from "./preview-model-economic-bundle.ts";
import { previewBenefitIssues, previewEveryUnitsGift, previewTierGiftOutcome } from "./preview-model-benefit-status.ts";
import { PREVIEW_FULL_PLATFORM_FUNDING, type PreviewReward } from "./preview-model-rewards.ts";
import { previewNewTierRow, type PreviewTierBenefit, type PreviewTierRow } from "./preview-model-tiers.ts";

const sellers: Record<string, string> = { "offer-1": "seller-1", "offer-3": "seller-1", "offer-5": "seller-1", "offer-2": "seller-2" };

test("BUNDLE: illustrative 230k set prices at 180k with a 50k discount and exact allocation", () => {
  const bundle = previewDefaultEconomicBundle();
  const result = previewEvaluateEconomicBundle(bundle, sellers);
  assert.equal(result.normalTotalMinor, 230_000);
  assert.equal(result.priceMinor, 180_000);
  assert.equal(result.perSetDiscountMinor, 50_000);
  assert.equal(result.complete, true);
  assert.equal(result.appliedSets, 1);
  assert.equal(result.totalDiscountMinor, 50_000);
  assert.equal(result.allocations.reduce((sum, item) => sum + item.amountMinor, 0), 50_000);
  assert.deepEqual(result.allocations.map((item) => item.amountMinor), [21_739, 10_870, 17_391]);
  assert.deepEqual(result.issues, []);
  assert.equal(bundle.currency, PREVIEW_BUNDLE_CURRENCY);
});

test("BUNDLE: repetition applies only to complete sets and honors the cap", () => {
  const base = previewDefaultEconomicBundle();
  const repeated: PreviewEconomicBundle = {
    ...base, repeatMode: "per-set", repeatCap: 2,
    components: base.components.map((item) => ({ ...item, cartQuantity: 5 })),
  };
  const result = previewEvaluateEconomicBundle(repeated, sellers);
  assert.equal(result.appliedSets, 2);
  assert.equal(result.totalDiscountMinor, 100_000);
  const uncapped = previewEvaluateEconomicBundle({ ...repeated, repeatCap: null }, sellers);
  assert.equal(uncapped.appliedSets, 5);
});

test("BUNDLE: incomplete, unavailable, overlap, mixed seller, duplicate and price issues are explicit", () => {
  const base = previewDefaultEconomicBundle();
  const incomplete = { ...base, components: base.components.map((item, index) => index === 2 ? { ...item, cartQuantity: 0 } : item) };
  assert.ok(previewEvaluateEconomicBundle(incomplete, sellers).issues.some((issue) => issue.code === "incomplete"));
  const unavailable = { ...base, components: base.components.map((item, index) => index === 0 ? { ...item, availability: "unavailable" as const } : item) };
  assert.ok(previewEvaluateEconomicBundle(unavailable, sellers).issues.some((issue) => issue.code === "unavailable-component"));
  assert.ok(previewEvaluateEconomicBundle({ ...base, overlappingOfferIds: ["offer-3"] }, sellers).issues.some((issue) => issue.code === "overlap"));
  const mixed = { ...base, components: base.components.map((item, index) => index === 1 ? { ...item, offerId: "offer-2" } : item) };
  assert.ok(previewEvaluateEconomicBundle(mixed, sellers).issues.some((issue) => issue.code === "mixed-seller"));
  const duplicate = { ...base, components: [...base.components, previewNewBundleComponent(4, "offer-1")] };
  assert.ok(previewEvaluateEconomicBundle(duplicate, sellers).issues.some((issue) => issue.code === "duplicate-offer"));
  assert.ok(previewEvaluateEconomicBundle({ ...base, priceMinor: 230_000 }, sellers).issues.some((issue) => issue.code === "price-not-lower"));
  assert.ok(previewEvaluateEconomicBundle({ ...base, components: [] }, sellers).issues.some((issue) => issue.code === "no-components"));
});

test("BUNDLE: choose-N is visible with its unresolved repetition marked, never silently repeated", () => {
  const base = previewDefaultEconomicBundle();
  const choose: PreviewEconomicBundle = {
    ...base, completeness: "choose-n", chooseCount: 2, repeatMode: "per-set", repeatCap: 3,
    components: base.components.map((item) => ({ ...item, cartQuantity: 4 })),
  };
  const result = previewEvaluateEconomicBundle(choose, sellers);
  assert.equal(result.complete, true);
  assert.equal(result.appliedSets, 1);
  assert.ok(result.issues.some((issue) => issue.code === "choose-repeat-unresolved"));
  const invalid = previewEvaluateEconomicBundle({ ...choose, chooseCount: 9 }, sellers);
  assert.equal(invalid.complete, false);
  assert.ok(invalid.issues.some((issue) => issue.code === "choose-invalid"));
});

function tier(id: string, min: number | null, max: number | null, benefits: PreviewTierBenefit[]): PreviewTierRow {
  // Explicit benefits are the source of truth; clear the seed's single-value fallbacks so an empty list stays empty.
  return { ...previewNewTierRow(id, min, null), maxQuantity: max, benefits, percentageBps: null, fixedAmountMinor: null };
}
const percent = (bps: number): PreviewTierBenefit => ({ kind: "percentage", percentageBps: bps, amountMinor: null, giftOfferId: null, giftQty: null });
const gift = (qty: number): PreviewTierBenefit => ({ kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "offer-2", giftQty: qty });

test("TIER: 30–40 qualifying units awards 20% + one gift; gifted units never count toward the trigger", () => {
  const tiers = [tier("t-1", 30, 40, [percent(2000), gift(1)])];
  const outcome = previewTierGiftOutcome(tiers, 35);
  assert.equal(outcome.matchedTierId, "t-1");
  assert.deepEqual(outcome.gifts, [{ offerId: "offer-2", quantity: 1 }]);
  assert.equal(outcome.giftCount, 1);
  // 35 purchased + 1 gifted stays in the same tier; the trigger input is purchased-only, so no extra gift.
  assert.equal(previewTierGiftOutcome(tiers, 35).giftCount, 1);
  assert.equal(previewTierGiftOutcome(tiers, 29).giftCount, 0);
  assert.equal(previewTierGiftOutcome(tiers, 41).giftCount, 0);
});

test("TIER: every 30 purchased units yields floor(q/30) gifts with an explicit cap", () => {
  assert.equal(previewEveryUnitsGift(95, 30, null), 3);
  assert.equal(previewEveryUnitsGift(95, 30, 2), 2);
  assert.equal(previewEveryUnitsGift(29, 30, null), 0);
  assert.equal(previewEveryUnitsGift(30, 30, null), 1);
});

const reward = (over: Partial<PreviewReward> & { kind: PreviewReward["kind"]; id: string }): PreviewReward =>
  ({ funding: PREVIEW_FULL_PLATFORM_FUNDING, ...over } as PreviewReward);

test("STATUS: incomplete benefits produce actionable issue codes for the editor", () => {
  assert.deepEqual(previewBenefitIssues([]), ["no-benefits"]);
  const choice = reward({ kind: "gift-line", id: "g1", triggerQty: 1, giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0,
    inventoryPolicy: "reserve", target: { kind: "all" }, giftMode: "choice", choices: [], chooseCount: 1 } as never);
  assert.ok(previewBenefitIssues([choice]).includes("choice-empty"));
  const pack = reward({ kind: "gift-line", id: "g2", triggerQty: 1, giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0,
    inventoryPolicy: "reserve", target: { kind: "all" }, giftMode: "pack", components: [] } as never);
  assert.ok(previewBenefitIssues([pack]).includes("pack-empty"));
  const bundle = reward({ kind: "bundle-price", id: "g3", bundleOfferIds: [], priceMinor: 1, completeness: "all-of", chooseCount: null });
  assert.ok(previewBenefitIssues([bundle]).includes("bundle-offers"));
  const overlapping = reward({ kind: "quantity-tier", id: "g4", target: { kind: "all" }, tiers: [tier("a", 1, 5, [percent(500)]), tier("b", 3, 9, [percent(500)])] });
  assert.ok(previewBenefitIssues([overlapping]).includes("tier-overlap"));
  const emptyTier = reward({ kind: "quantity-tier", id: "g5", target: { kind: "all" }, tiers: [tier("a", 1, 5, [])] });
  assert.ok(previewBenefitIssues([emptyTier]).includes("tier-empty"));
  const fine = reward({ kind: "line-percentage", id: "g6", percentageBps: 1000, capMinor: null, target: { kind: "all" } });
  assert.deepEqual(previewBenefitIssues([fine]), []);
});

/**
 * OWNER-LIMITS-FORM-CLOSURE — focused closure regressions (design preview only).
 *
 * Promotes the six archived architect adversarial cases and witnesses the closure fixes:
 * per-campaign order cap, capped best-of ranking, gift valuation fail-closed, blank limited
 * budget, stable tier identity/caps, legacy conversion gaps, localized validation messages,
 * and period-keyed customer usage facts. Preview only: no live campaign or ledger is touched.
 */

import assert from "node:assert/strict";
import test from "node:test";

import {
  PREVIEW_FULL_PLATFORM_FUNDING,
  previewEmptyLimits,
  previewNewGroup,
  previewSimulate,
  previewSimulationIsConsistent,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewCartLine,
  type PreviewConditionNode,
  type PreviewReward,
} from "./preview-model.ts";
import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { previewEmptySelectorGroup, type PreviewItemScope } from "./preview-model-item-scope.ts";
import {
  previewCustomerPeriodBucket,
  previewDefaultLimitsV2,
  previewLegacyConversionGaps,
  previewLegacyLimitsProjection,
  previewLegacyTierBenefitKey,
  previewLimitsV2Issues,
  previewMigrateLimitsV2,
  previewMigrateTierSet,
  previewSeedLimitsV2FromLegacy,
  previewSetTierBenefitCap,
  previewTierBenefitCapFor,
  previewTierBenefitCapOf,
  previewTierBenefitKey,
  previewUpsertFunderLimit,
  type PreviewLimitsV2,
  type PreviewTierCapSet,
} from "./preview-limits-model.ts";
import { PREVIEW_TIER_V2_VERSION, previewEvaluateTierV2, previewTierV2Components, previewTierV2Issues } from "./preview-tier-v2.ts";
import { previewTierBenefits, type PreviewTierBenefit, type PreviewTierRow } from "./preview-model-tiers.ts";
import { previewDefaultFinalLimits, type PreviewFinalLimits } from "./preview-model-final-preview.ts";
import type { PreviewCustomerPeriodFacts } from "./preview-simulation-types.ts";
import {
  promotionLegacyGapText,
  promotionLimitIssueText,
  promotionLimitsFormMessagesFor,
} from "../../../../lib/i18n/promotion-limits-form-messages.ts";

/* ————————————————————— shared fixture helpers ————————————————————— */

const unlimitedLimits = (): PreviewLimitsV2 => ({ ...previewDefaultLimitsV2(), budget: { mode: "unlimited", capMinor: null } });

function trueCondition(id: string): PreviewConditionNode {
  return previewNewGroup(`g-${id}`, "all", [
    { kind: "predicate", id: `p-${id}`, field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null } },
  ]);
}

const directScope = (...offerIds: string[]): PreviewItemScope => ({
  mode: "direct",
  direct: { offers: offerIds.map((id) => ({ id, label: id, source: "reference" as const })), products: [], variants: [], serverSelection: null },
  dynamic: previewEmptySelectorGroup(),
});

function campaignWith(
  id: string,
  rewards: PreviewReward[],
  patch: Partial<PreviewCampaign> = {},
  offers: string[] = ["offer-1"],
): PreviewCampaign {
  const base = previewTemplateSeed("P01", id)!;
  const condition = trueCondition(id);
  const rule = { id: `${id}-r1`, name: `${id}-r1`, condition, rewards, itemScope: directScope(...offers) };
  return {
    ...base,
    id,
    version: 1,
    status: "active",
    priority: 100,
    stacking: "stackable",
    exclusiveGroup: null,
    currencyCode: "IRR",
    validFrom: "2026-01-01T00:00:00Z",
    validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto",
    couponCode: null,
    ownerSellerId: "seller-1",
    scope: undefined,
    qualifyingScope: undefined,
    benefitScope: undefined,
    targetCustomers: undefined,
    limitsV2: unlimitedLimits(),
    rules: [rule],
    activeRuleId: rule.id,
    condition,
    rewards,
    ...patch,
  };
}

const line = (id: string, offerId: string, unitPriceMinor: number, quantity = 1, seller = "seller-1"): PreviewCartLine => ({
  id, offerId, variantId: `variant-${id}`, categoryId: "cat-general", brandId: "brand-general",
  sellerPartyId: seller, unitPriceMinor, quantity, titles: { "lang-en": id },
});
const cartOf = (lines: PreviewCartLine[], shippingCostMinor = 0): PreviewCartFixture => ({ ...previewCart("cart-single"), lines, shippingCostMinor });
const run = (campaign: PreviewCampaign, cart: PreviewCartFixture) =>
  previewSimulate({ campaigns: [campaign], cart, couponCode: null, edition: "single-store" });

const pctReward = (id: string, percentageBps: number, capMinor: number | null = null): PreviewReward =>
  ({ id, kind: "line-percentage", percentageBps, capMinor, target: { kind: "all" }, funding: { ...PREVIEW_FULL_PLATFORM_FUNDING } }) as PreviewReward;
const fixedReward = (id: string, amountMinor: number): PreviewReward =>
  ({ id, kind: "line-fixed", amountMinor, capMinor: null, target: { kind: "all" }, funding: { ...PREVIEW_FULL_PLATFORM_FUNDING } }) as PreviewReward;

const tierRow = (id: string, from: number, to: number, percentageBps: number | null, fixed: number | null): PreviewTierRow => ({
  id, minQuantity: from, maxQuantity: to, minSubtotalMinor: null, maxSubtotalMinor: null, includeMax: true, includeMin: true,
  repeatEvery: null, repeatCap: null,
  benefits: [
    ...(percentageBps === null ? [] : [{ kind: "percentage" as const, percentageBps, amountMinor: null, giftOfferId: null, giftQty: null }]),
    ...(fixed === null ? [] : [{ kind: "fixed" as const, percentageBps: null, amountMinor: fixed, giftOfferId: null, giftQty: null }]),
  ],
  percentageBps: null, fixedAmountMinor: null,
});
type TierReward = Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;
const tierReward = (id: string, tiers: PreviewTierRow[], mode: "all-units" | "marginal"): TierReward =>
  ({ id, kind: "quantity-tier", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, target: { kind: "all" }, tiers, mode, repeatEvery: null, repeatCap: null, design: { tierVersion: PREVIEW_TIER_V2_VERSION } }) as TierReward;

type GiftReward = Extract<PreviewReward, { kind: "gift-line" }>;
const giftReward = (id: string): GiftReward =>
  ({
    id, kind: "gift-line", giftMode: "different", triggerQty: 1, giftVariantId: "v1", giftQty: 1, giftUnitPriceMinor: 0,
    inventoryPolicy: "reserve", target: { kind: "all" }, funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
    design: {
      giftVersion: 2, giftValuationVersion: 2,
      giftValuations: [{ key: "offer:g1", amountMinor: 80_000, currency: "IRR" }],
      giftItems: [{
        kind: "offer", key: "offer:g1", offerId: "g1", productTitle: "Gift", variantLabel: "Default",
        sellerId: "seller-1", sellerName: "Supplier", quantity: 1, capability: "gift-only", authorization: "authorized",
      }],
    },
  }) as GiftReward;

/* ————————————————————— architect adversarial cases (promoted from archived repro) ————————————————————— */

test("ARCHITECT: order cap is per campaign, not shared", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const a = campaignWith("a", [pctReward("a-r", 2000)], { limitsV2: { ...unlimitedLimits(), maxMonetaryPerOrderMinor: 1000 } });
  const b = campaignWith("b", [pctReward("b-r", 2000)], { limitsV2: { ...unlimitedLimits(), maxMonetaryPerOrderMinor: 5000 } });
  const result = previewSimulate({ campaigns: [a, b], cart, couponCode: null, edition: "single-store" });
  assert.deepEqual(result.fired.map((r) => [r.campaignId, r.benefitMinor]), [["a", 1000], ["b", 5000]]);
});

test("ARCHITECT: best-of ranks capped outcomes, not raw amount", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const a = campaignWith("a", [pctReward("a-r", 2000)], { stacking: "best-of", limitsV2: { ...unlimitedLimits(), maxMonetaryPerOrderMinor: 1000 } });
  const b = campaignWith("b", [pctReward("b-r", 1500)], { stacking: "best-of", limitsV2: { ...unlimitedLimits(), maxMonetaryPerOrderMinor: 5000 } });
  const result = previewSimulate({ campaigns: [a, b], cart, couponCode: null, edition: "single-store" });
  assert.deepEqual(result.fired.map((r) => [r.campaignId, r.benefitMinor]), [["b", 5000]]);
});

test("ARCHITECT: unknown gift valuation with monetary budget must fail closed", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const reward = giftReward("g");
  reward.design = { ...reward.design, giftValuations: [] };
  const result = run(campaignWith("c", [reward], { limitsV2: { ...unlimitedLimits(), budget: { mode: "limited", capMinor: 50_000 } } }), cart);
  assert.equal(result.fired.length, 0);
  assert.ok(result.rejected.some((row) => row.reason === "conflict-fail-closed" && row.detail === "g:gift-valuation-required"));
  assert.equal(result.order.payableMinor, 100_000);
  assert.equal(previewSimulationIsConsistent(result), true);
});

test("ARCHITECT: known gift fits sufficient provider and budget caps", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const reward = giftReward("g");
  const limits = previewUpsertFunderLimit({ ...unlimitedLimits(), budget: { mode: "limited", capMinor: 80_000 } }, "platform", null, 80_000);
  const result = run(campaignWith("c", [reward], { limitsV2: limits }), cart);
  assert.equal(result.fired.length, 1);
  const row = result.fired[0]!;
  assert.equal(row.benefitMinor, 0, "gift cost is kept separate from cash payable");
  assert.equal(row.giftCostMinor, 80_000);
  assert.deepEqual(row.giftFunding, { platformMinor: 80_000, sellerMinor: 0, partnerMinor: 0 });
  assert.equal(result.budgetRemainingMinor, 0, "the known gift consumes the 80,000 budget exactly once");
  assert.equal(result.order.payableMinor, 100_000);
  assert.equal(previewSimulationIsConsistent(result), true);
});

test("ARCHITECT: tier key must survive editing value", () => {
  const a = { kind: "fixed", percentageBps: null, amountMinor: 120_000 };
  const b = { ...a, amountMinor: 150_000 };
  assert.equal(previewTierBenefitKey("tier", a), previewTierBenefitKey("tier", b));
});

test("ARCHITECT: limited blank budget does not grant", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const result = run(campaignWith("c", [pctReward("r", 1000)], { limitsV2: { ...unlimitedLimits(), budget: { mode: "limited", capMinor: null } } }), cart);
  assert.equal(result.fired.length, 0);
  assert.ok(result.rejected.some((row) => row.reason === "conflict-fail-closed" && row.detail === "invalid-limits"));
  assert.equal(result.order.lineDiscountMinor, 0);
});

/* ————————————————————— gift provider capacity and preview-only boundary ————————————————————— */

test("WITNESS known gift exceeding provider capacity is rejected without consuming budget", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const limits = previewUpsertFunderLimit({ ...unlimitedLimits(), budget: { mode: "limited", capMinor: 80_000 } }, "platform", null, 79_999);
  const result = run(campaignWith("c", [giftReward("g")], { limitsV2: limits }), cart);
  assert.deepEqual(result.fired, []);
  assert.ok(result.rejected.some((row) => row.reason === "no-benefit" && row.detail === "g:gift-funder-cap"));
  assert.equal(result.budgetRemainingMinor, 80_000, "a rejected gift obligation consumes nothing");
  assert.equal(result.order.payableMinor, 100_000);
  assert.equal(previewSimulationIsConsistent(result), true);
});

test("WITNESS two 80,000 gifts against one 80,000 provider cap grant only the first", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const limits = previewUpsertFunderLimit({ ...unlimitedLimits(), budget: { mode: "limited", capMinor: 160_000 } }, "platform", null, 80_000);
  const result = run(campaignWith("c", [giftReward("gift-a"), giftReward("gift-b")], { limitsV2: limits }), cart);
  assert.equal(result.fired.length, 1);
  assert.equal(result.fired[0]!.rewardId, "gift-a");
  assert.equal(result.fired[0]!.giftCostMinor, 80_000);
  assert.deepEqual(result.fired[0]!.giftFunding, { platformMinor: 80_000, sellerMinor: 0, partnerMinor: 0 });
  assert.ok(result.rejected.some((row) => row.reason === "no-benefit" && row.detail === "gift-b:gift-funder-cap"));
  assert.equal(result.budgetRemainingMinor, 80_000);
  assert.equal(result.funding.benefitMinor, 0);
  assert.equal(result.order.payableMinor, 100_000);
  assert.equal(previewSimulationIsConsistent(result), true);
});

test("WITNESS unvalued gift without monetary budget or provider cap keeps preview semantics only", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const reward = giftReward("g");
  const unvalued = { ...reward, design: { ...reward.design, giftValuations: [] } } as GiftReward;
  const result = run(campaignWith("c", [unvalued], { limitsV2: unlimitedLimits() }), cart);
  assert.equal(result.fired.length, 1);
  assert.equal(result.fired[0]!.benefitMinor, 0);
  assert.equal("giftCostMinor" in result.fired[0]!, false, "no invented cost when no monetary valuation is required");
  assert.equal(result.order.payableMinor, 100_000);
  assert.equal(result.budgetRemainingMinor, null, "unlimited budget stays unlimited");
  assert.equal(previewSimulationIsConsistent(result), true);
});

/* ————————————————————— tier v2 gift/money components and stable tier caps ————————————————————— */

const giftPackBenefit = (offerId: string, qty: number): PreviewTierBenefit => ({
  kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: offerId, giftQty: qty,
  giftMeta: { productTitle: "Gift", variantLabel: "Default", sellerName: "Supplier", capability: "gift-only", authorization: "authorized" },
});

const giftTierRow = (id: string, offerId: string, qty: number): PreviewTierRow => ({
  id, minQuantity: 1, maxQuantity: 10, minSubtotalMinor: null, maxSubtotalMinor: null, includeMax: true, includeMin: true,
  repeatEvery: null, repeatCap: null, benefits: [giftPackBenefit(offerId, qty)], percentageBps: null, fixedAmountMinor: null,
});

test("WITNESS tier v2 gift count cap drives the evaluator and preserves stable gift identity", () => {
  const benefit = giftPackBenefit("g1", 3);
  const tier = giftTierRow("t1", "g1", 3);
  const reward = tierReward("tier", [tier], "all-units");
  assert.deepEqual(previewTierV2Issues(reward, true), []);
  assert.equal(previewTierBenefitKey("t1", benefit), "t1:gift-pack:g1");
  const components = previewTierV2Components(tier);
  assert.equal(components.gifts.length, 1);
  assert.equal(components.gifts[0]!.giftOfferId, "g1");
  assert.equal(components.gifts[0]!.giftQty, 3);

  const uncapped = previewEvaluateTierV2(reward, 5, 500_000, 5, { giftContractAvailable: true });
  assert.equal(uncapped.gifts.length, 1);
  assert.equal(uncapped.gifts[0]!.qty, 3);
  assert.equal(uncapped.gifts[0]!.authorization, "authorized");

  const countCaps: Record<string, PreviewTierCapSet> = {
    t1: { benefitCaps: { "t1:gift-pack:g1": { unit: "count", amount: 2 } }, aggregateMinor: null },
  };
  const capped = previewEvaluateTierV2(reward, 5, 500_000, 5, { giftContractAvailable: true, tierCaps: countCaps });
  assert.equal(capped.gifts.length, 1);
  assert.equal(capped.gifts[0]!.qty, 2, "count cap trims the awarded gift quantity");
  assert.ok(capped.evidence.includes("tier-caps-applied"));

  const zeroCaps: Record<string, PreviewTierCapSet> = {
    t1: { benefitCaps: { "t1:gift-pack:g1": { unit: "count", amount: 0 } }, aggregateMinor: null },
  };
  const zero = previewEvaluateTierV2(reward, 5, 500_000, 5, { giftContractAvailable: true, tierCaps: zeroCaps });
  assert.deepEqual(zero.gifts, [], "zero count cap grants no gift");
  assert.equal(zero.benefitMinor, 0);

  const withCap = previewSetTierBenefitCap(unlimitedLimits(), "tier", "t1", "t1:gift-pack:g1", 2, "count");
  assert.deepEqual(withCap.tierCaps["tier"]?.["t1"]?.benefitCaps["t1:gift-pack:g1"], { unit: "count", amount: 2 });
  assert.equal(previewTierBenefitCapOf(withCap, "tier", "t1", "t1:gift-pack:g1"), 2);
});

test("WITNESS one tier reward with gift and money reconciles both against budget and provider cap once", () => {
  const mixedTier: PreviewTierRow = {
    ...giftTierRow("t1", "g1", 2),
    benefits: [
      { kind: "fixed", percentageBps: null, amountMinor: 20_000, giftOfferId: null, giftQty: null },
      giftPackBenefit("g1", 2),
    ],
  };
  const mixedReward = {
    ...tierReward("tier", [mixedTier], "all-units"),
    design: {
      tierVersion: PREVIEW_TIER_V2_VERSION,
      giftValuationVersion: 2 as const,
      giftValuations: [{ key: "t1:g1", amountMinor: 40_000, currency: "IRR" }],
    },
  } as TierReward;
  const limits = previewUpsertFunderLimit(
    { ...unlimitedLimits(), budget: { mode: "limited", capMinor: 100_000 } }, "platform", null, 100_000,
  );
  const cart = cartOf([line("l1", "offer-1", 100_000)]);
  const result = run(campaignWith("c-mixed", [mixedReward], { limitsV2: limits }), cart);
  assert.equal(result.fired.length, 1);
  const row = result.fired[0]!;
  assert.equal(row.benefitMinor, 20_000);
  assert.equal(row.payableBenefitMinor, 20_000);
  assert.equal(row.giftCostMinor, 80_000, "2 × 40,000 gift cost is kept separate from cash");
  assert.deepEqual(row.giftFunding, { platformMinor: 80_000, sellerMinor: 0, partnerMinor: 0 });
  assert.equal(row.gifts!.length, 1);
  assert.equal(row.gifts![0]!.qty, 2);
  assert.deepEqual(result.funding, { platformMinor: 20_000, sellerMinor: 0, partnerMinor: 0, benefitMinor: 20_000 });
  assert.equal(result.budgetRemainingMinor, 0, "cash 20k + gift 80k consume the 100k budget once");
  assert.equal(result.order.payableMinor, 80_000);
  assert.equal(previewSimulationIsConsistent(result), true);
});

test("WITNESS tier cap on a stable key survives value edits and tier reorder", () => {
  const cart = cartOf([line("l1", "offer-1", 40_000, 3)]);
  const caps = (rewardId: string): PreviewLimitsV2 => ({
    ...unlimitedLimits(),
    tierCaps: { [rewardId]: { t1: { benefitCaps: { "t1:fixed": { unit: "money", amount: 90_000 } }, aggregateMinor: null } } },
  });
  const original = campaignWith("c-orig", [tierReward("tier", [tierRow("t1", 1, 5, null, 120_000)], "all-units")], { limitsV2: caps("tier") });
  const fired = run(original, cart).fired[0]!;
  assert.equal(fired.benefitMinor, 90_000, "per-component tier cap bounds the fixed award to 90,000");
  assert.ok(fired.evidence.includes("tier-caps-applied"));

  const edited = campaignWith("c-edit", [tierReward("tier", [tierRow("t1", 1, 5, null, 150_000)], "all-units")], { limitsV2: caps("tier") });
  assert.equal(run(edited, cart).fired[0]!.benefitMinor, 90_000, "cap stays attached after the component amount changes");

  const reordered = campaignWith("c-order", [tierReward("tier", [
    tierRow("t0", 1, 1, null, 10_000),
    tierRow("t1", 2, 5, null, 150_000),
  ], "all-units")], { limitsV2: caps("tier") });
  assert.equal(run(reordered, cart).fired[0]!.benefitMinor, 90_000, "cap follows the tier id, not array position");
});

test("WITNESS legacy value-derived tier keys migrate only when unambiguous and never overwrite conflicts", () => {
  const fixed120 = { kind: "fixed", percentageBps: null, amountMinor: 120_000 };
  assert.equal(previewLegacyTierBenefitKey("t1", fixed120), "t1:fixed::120000");
  const cap = { unit: "money" as const, amount: 90_000 };
  const legacySet: PreviewTierCapSet = { benefitCaps: { "t1:fixed::120000": cap }, aggregateMinor: null };
  const migrated = previewMigrateTierSet("t1", legacySet, [fixed120]);
  assert.equal(migrated.changed, true);
  assert.deepEqual(migrated.set.benefitCaps, { "t1:fixed": cap });
  assert.equal(previewMigrateTierSet("t1", migrated.set, [fixed120]).changed, false, "second pass is a no-op");

  const editedComponent = { kind: "fixed", percentageBps: null, amountMinor: 150_000 };
  assert.deepEqual(previewTierBenefitCapFor(legacySet, "t1", editedComponent), cap, "single legacy alias resolves regardless of value edits");

  const ambiguous: PreviewTierCapSet = {
    benefitCaps: { "t1:fixed::120000": cap, "t1:fixed::150000": { unit: "money", amount: 80_000 } },
    aggregateMinor: null,
  };
  const ambiguousResult = previewMigrateTierSet("t1", ambiguous, [{ kind: "fixed", amountMinor: 150_000 }]);
  assert.equal(ambiguousResult.changed, false);
  assert.equal(ambiguousResult.set, ambiguous);
  assert.equal(previewTierBenefitCapFor(ambiguous, "t1", editedComponent), null, "ambiguous legacy aliases are never guessed");

  const duplicate: PreviewTierCapSet = { benefitCaps: { "t1:fixed": cap, "t1:fixed::120000": cap }, aggregateMinor: null };
  const duplicateResult = previewMigrateTierSet("t1", duplicate, [fixed120]);
  assert.equal(duplicateResult.changed, true);
  assert.deepEqual(duplicateResult.set.benefitCaps, { "t1:fixed": cap }, "lossless duplicate is dropped");

  const conflictCap = { unit: "money" as const, amount: 80_000 };
  const conflict: PreviewTierCapSet = { benefitCaps: { "t1:fixed": cap, "t1:fixed::120000": conflictCap }, aggregateMinor: null };
  const conflictResult = previewMigrateTierSet("t1", conflict, [fixed120]);
  assert.equal(conflictResult.changed, false);
  assert.deepEqual(conflictResult.set.benefitCaps, { "t1:fixed": cap, "t1:fixed::120000": conflictCap }, "conflicting caps are preserved untouched");
  assert.deepEqual(previewTierBenefitCapFor(conflict, "t1", editedComponent), cap, "the stable cap wins the read");

  const orphan: PreviewTierCapSet = { benefitCaps: { "t1:fixed::120000": cap }, aggregateMinor: null };
  const orphanResult = previewMigrateTierSet("t1", orphan, [{ kind: "percentage", percentageBps: 1_000 }]);
  assert.equal(orphanResult.changed, false);
  assert.equal(orphanResult.set, orphan, "orphan caps for absent components are preserved");

  const written = previewSetTierBenefitCap(
    { ...unlimitedLimits(), tierCaps: { tier: { t1: { benefitCaps: { "t1:fixed::80000": { unit: "money", amount: 80_000 } }, aggregateMinor: null } } } },
    "tier", "t1", "t1:fixed", 95_000, "money",
  );
  assert.deepEqual(written.tierCaps["tier"]?.["t1"]?.benefitCaps, { "t1:fixed": { unit: "money", amount: 95_000 } });
  const cleared = previewSetTierBenefitCap(written, "tier", "t1", "t1:fixed", null);
  assert.deepEqual(cleared.tierCaps, {}, "clearing the last cap removes the empty tier entry instead of resurrecting a legacy alias");

  const scalarTier: PreviewTierRow = { ...tierRow("t1", 1, 10, null, null), percentageBps: 1_000, fixedAmountMinor: null };
  assert.deepEqual(previewTierBenefits(scalarTier).map((benefit) => [benefit.kind, benefit.percentageBps]), [["percentage", 1_000]]);

  const legacyReward = { ...tierReward("tier", [scalarTier], "all-units"), design: undefined } as TierReward;
  const legacyLimits: PreviewLimitsV2 = {
    ...unlimitedLimits(),
    tierCaps: { tier: { t1: { benefitCaps: { "t1:percentage:1000:": { unit: "money", amount: 50_000 } }, aggregateMinor: null } } },
  };
  const migratedLimits = previewMigrateLimitsV2(legacyLimits, [legacyReward]);
  assert.notEqual(migratedLimits, legacyLimits);
  assert.deepEqual(migratedLimits.tierCaps["tier"]?.["t1"]?.benefitCaps, { "t1:percentage": { unit: "money", amount: 50_000 } });

  const mixedRow: PreviewTierRow = {
    ...tierRow("m", 1, 5, null, null),
    benefits: [
      { kind: "percentage", percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null },
      { kind: "fixed", percentageBps: null, amountMinor: 1_000, giftOfferId: null, giftQty: null },
    ],
  };
  const rowComponents = previewTierV2Components(mixedRow);
  assert.equal(rowComponents.percentage?.percentageBps, 500);
  assert.equal(rowComponents.fixed?.amountMinor, 1_000);
});

/* ————————————————————— legacy projection/conversion and localized messages ————————————————————— */

test("WITNESS legacy projection retains unrepresentable material fields and conversion gaps are explicit", () => {
  const finalLimits: PreviewFinalLimits = {
    ...previewDefaultFinalLimits(),
    budgetMode: "limited",
    budgetMinor: 400_000,
    budgetPeriod: "month",
    totalCap: 50,
    perCustomerCap: 3,
    perCustomerPeriod: "order",
    benefitAmountCapMinor: 25_000,
    rewardQtyCap: 5,
    behavior: "partial",
    sellerLimits: [{ id: "sl1", target: "seller-1", cap: 1_000, period: "month" }],
  };
  const legacyLimits = {
    ...previewEmptyLimits(),
    budgetMinor: 400_000,
    consumedMinor: 10_000,
    totalRedemptionsCap: 50,
    usedTotal: 4,
    perCustomerCap: 3,
    usedByCustomer: 2,
  };
  const campaign = campaignWith("legacy", [], { limitsV2: undefined, limits: legacyLimits, finalLimits });
  const gaps = ["budget-period:month", "seller-limits:1", "reward-qty-cap:5", "behavior:partial", "customer-period:order"];
  assert.deepEqual(previewLegacyConversionGaps(campaign), gaps);

  const projection = previewLegacyLimitsProjection(campaign);
  assert.equal(projection.source, "legacy");
  assert.equal(projection.budgetMode, "limited");
  assert.equal(projection.budgetCapMinor, 400_000);
  assert.equal(projection.budgetConsumedMinor, 10_000);
  assert.equal(projection.maxOrders, 50);
  assert.equal(projection.usedOrders, 4);
  assert.equal(projection.maxUsesPerCustomer, 3);
  assert.equal(projection.usedByCustomer, 2);
  assert.equal(projection.customerPeriod, "campaign", "legacy order window keeps the campaign lifetime without rewriting history");
  assert.equal(projection.maxMonetaryPerOrderMinor, 25_000);
  assert.equal(projection.legacyBehavior, "partial");
  assert.deepEqual(projection.legacySellerLimits, finalLimits.sellerLimits);
  assert.equal(projection.legacyRewardQtyCap, 5);
  assert.equal(projection.legacyBudgetPeriod, "month");
  assert.deepEqual(projection.legacyGaps, gaps);
  assert.deepEqual(projection.benefits, {});
  assert.deepEqual(projection.tiers, {});
  assert.deepEqual(projection.funderLimits, []);

  const seeded = previewSeedLimitsV2FromLegacy(campaign);
  assert.deepEqual(seeded.budget, { mode: "limited", capMinor: 400_000 });
  assert.equal(seeded.maxOrders, 50);
  assert.equal(seeded.maxUsesPerCustomer, 3);
  assert.equal(seeded.perCustomerPeriod, "campaign");
  assert.equal(seeded.maxMonetaryPerOrderMinor, 25_000);
  assert.deepEqual(seeded.benefitCaps, {});
  assert.deepEqual(seeded.tierCaps, {});
  assert.deepEqual(seeded.funderLimits, []);

  assert.deepEqual(campaign.finalLimits, finalLimits, "reading/projecting/converting never overwrites historical fields");
  assert.deepEqual(campaign.limits, legacyLimits);

  const clean = campaignWith("clean", [], { limitsV2: undefined, finalLimits: previewDefaultFinalLimits() });
  assert.deepEqual(previewLegacyConversionGaps(clean), []);
});

test("WITNESS limits validation and localized messages never expose raw codes", () => {
  const codesOf = (limits: PreviewLimitsV2) => previewLimitsV2Issues(limits).map((issue) => issue.code);
  const base = unlimitedLimits();
  assert.deepEqual(codesOf(base), [], "explicit unlimited is valid");
  assert.deepEqual(codesOf({ ...base, budget: { mode: "limited", capMinor: 0 } }), [], "explicit zero is valid and distinct");
  assert.deepEqual(codesOf({ ...base, budget: { mode: "limited", capMinor: null } }), ["budget-blank"]);
  assert.deepEqual(codesOf({ ...base, budget: { mode: "limited", capMinor: -1 } }), ["budget-negative"]);
  assert.deepEqual(codesOf({ ...base, budget: { mode: "limited", capMinor: 1.5 } }), ["budget-invalid"]);
  assert.deepEqual(codesOf({ ...base, maxOrders: Number.MAX_SAFE_INTEGER + 1 }), ["orders-invalid"]);
  assert.deepEqual(codesOf({ ...base, maxUsesPerCustomer: 1.5 }), ["uses-invalid"]);
  assert.deepEqual(codesOf({ ...base, maxMonetaryPerOrderMinor: -1 }), ["order-money-invalid"]);
  assert.deepEqual(codesOf({ ...base, benefitCaps: { r: { unit: "count", amount: 1.5 } } }), ["benefit-invalid"]);
  assert.deepEqual(codesOf({ ...base, benefitCaps: { r: { unit: "money", amount: -1 } } }), ["benefit-negative"]);
  assert.deepEqual(codesOf({ ...base, tierCaps: { r: { t: { benefitCaps: { "t:fixed": { unit: "money", amount: 1.5 } }, aggregateMinor: null } } } }), ["tier-invalid"]);
  assert.deepEqual(codesOf({ ...base, tierCaps: { r: { t: { benefitCaps: {}, aggregateMinor: -5 } } } }), ["tier-invalid"]);
  assert.deepEqual(codesOf({ ...base, funderLimits: [{ key: "partner:partner-alpha", kind: "partner", identityId: "partner-alpha", capMinor: 1.5 }] }), ["funder-invalid"]);
  assert.deepEqual(codesOf({ ...base, funderLimits: [{ key: "partner:partner-alpha", kind: "partner", identityId: "partner-alpha", capMinor: -1 }] }), ["funder-negative"]);

  const cultures = ["fa-IR", "en-US", "ru-RU"] as const;
  const issueCodes = ["budget-blank", "orders-invalid", "order-money-invalid", "benefit-negative", "tier-invalid", "funder-invalid", "not-a-real-code"];
  const gapKeys = [
    ["budget-period:month", "month"],
    ["seller-limits:2", "2"],
    ["reward-qty-cap:5", "5"],
    ["behavior:partial", "partial"],
    ["customer-period:order", "order"],
  ] as const;
  for (const culture of cultures) {
    const m = promotionLimitsFormMessagesFor(culture);
    assert.equal(promotionLimitIssueText(m, "budget-blank"), m.issueBudgetBlank);
    assert.equal(promotionLimitIssueText(m, "funder-negative"), m.issueFunderNegative);
    assert.equal(promotionLimitIssueText(m, "not-a-real-code"), m.issueGeneric);
    for (const code of issueCodes) {
      const text = promotionLimitIssueText(m, code);
      assert.ok(text.length > 0);
      assert.equal(text.includes(code), false, `${culture} ${code} must not render the raw code`);
    }
    for (const [gap, value] of gapKeys) {
      const text = promotionLegacyGapText(m, gap);
      assert.notEqual(text, gap);
      assert.equal(text.includes(gap), false);
      assert.ok(text.includes(value), `${culture} ${gap} keeps its value`);
    }
    assert.ok(m.periodHelpExample.length > 0);
    assert.ok(m.invalidLimits.length > 0);
  }
});

/* ————————————————————— period-keyed customer usage facts ————————————————————— */

test("WITNESS daily/weekly/monthly customer limits use period-keyed facts within validity and fail closed when unavailable", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000, 1)]);
  const base = campaignWith("c", [fixedReward("r", 1_000)]);
  const withPeriod = (period: "day" | "week" | "month", nowIso: string, facts?: PreviewCustomerPeriodFacts) => previewSimulate({
    campaigns: [{
      ...base,
      validFrom: "2026-06-01T00:00:00Z",
      validTo: "2026-06-30T00:00:00Z",
      // The lifetime counter must not substitute for a bucketed period fact.
      limits: { ...previewEmptyLimits(), usedByCustomer: 999 },
      limitsV2: { ...unlimitedLimits(), maxUsesPerCustomer: 1, perCustomerPeriod: period },
    }],
    cart,
    couponCode: null,
    edition: "single-store",
    nowIso,
    customerPeriodFacts: facts,
  });

  const missingDay = withPeriod("day", "2026-06-01T12:00:00Z");
  assert.deepEqual(missingDay.fired, []);
  assert.equal(missingDay.rejected[0]!.reason, "conflict-fail-closed");
  assert.equal(missingDay.rejected[0]!.detail, "customer-period-fact-unavailable:day");

  const firstDay = withPeriod("day", "2026-06-01T12:00:00Z", { c: { day: { "day:0": 0 } } });
  assert.equal(firstDay.fired.length, 1, "lifetime 999 is ignored when a day bucket governs");

  const usedToday = withPeriod("day", "2026-06-01T12:00:00Z", { c: { day: { "day:0": 1 } } });
  assert.equal(usedToday.fired.length, 0);
  assert.equal(usedToday.rejected[0]!.reason, "customer-limit");

  const dayTwo = withPeriod("day", "2026-06-03T09:00:00Z", { c: { day: { "day:0": 1, "day:2": 0 } } });
  assert.equal(dayTwo.fired.length, 1, "day 2 is a fresh bucket (the 2-day example)");

  const negativeFact = withPeriod("day", "2026-06-01T12:00:00Z", { c: { day: { "day:0": -1 } } });
  assert.equal(negativeFact.rejected[0]!.detail, "customer-period-fact-unavailable:day");
  const fractionalFact = withPeriod("day", "2026-06-01T12:00:00Z", { c: { day: { "day:0": 1.5 } } });
  assert.equal(fractionalFact.rejected[0]!.detail, "customer-period-fact-unavailable:day");

  const missingWeek = withPeriod("week", "2026-06-08T00:00:00Z");
  assert.equal(missingWeek.rejected[0]!.detail, "customer-period-fact-unavailable:week");
  const weekOne = withPeriod("week", "2026-06-08T00:00:00Z", { c: { week: { "week:1": 0 } } });
  assert.equal(weekOne.fired.length, 1);

  const missingMonth = withPeriod("month", "2026-06-15T12:00:00Z");
  assert.equal(missingMonth.rejected[0]!.detail, "customer-period-fact-unavailable:month");
  const monthZero = withPeriod("month", "2026-06-15T12:00:00Z", { c: { month: { "month:0": 0 } } });
  assert.equal(monthZero.fired.length, 1);

  const box = { validFrom: "2026-06-01T00:00:00Z", validTo: "2026-06-30T00:00:00Z" };
  assert.equal(previewCustomerPeriodBucket(box, "day", "2026-06-01T00:00:00Z"), "day:0");
  assert.equal(previewCustomerPeriodBucket(box, "day", "2026-06-03T01:00:00Z"), "day:2");
  assert.equal(previewCustomerPeriodBucket(box, "week", "2026-06-08T00:00:00Z"), "week:1");
  assert.equal(previewCustomerPeriodBucket(box, "month", "2026-06-30T00:00:00Z"), "month:0");
  assert.equal(previewCustomerPeriodBucket(box, "day", "2026-05-31T23:59:59.999Z"), null);
  assert.equal(previewCustomerPeriodBucket(box, "day", "2026-06-30T00:00:00.001Z"), null);
  assert.equal(previewCustomerPeriodBucket({ validFrom: "2026-06-15T00:00:00Z", validTo: "2026-08-15T00:00:00Z" }, "month", "2026-07-01T00:00:00Z"), "month:1");
});

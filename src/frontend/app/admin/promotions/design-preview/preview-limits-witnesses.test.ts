/**
 * OWNER-LIMITS-FORM-FINAL — §7 numerical witnesses at the resolver/simulation level (design preview only).
 *
 * Each block proves one economic promise of the single v2 limit model (model → resolver → simulator)
 * with intentionally chosen numbers, so no gate is "PASS by prose". Preview only: no real counters,
 * ledger, spend, letter or settlement is created.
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
  PREVIEW_LIMITS_VERSION,
  previewBudgetCapacity,
  previewDefaultLimitsV2,
  previewConsumeFunderRemaining,
  previewFunderCapacityCovers,
  previewFunderKey,
  previewInitialFunderRemaining,
  previewIsLimitsV2,
  previewRemoveFunderLimit,
  previewResolveLimits,
  previewSeedLimitsV2FromLegacy,
  previewSetBenefitCap,
  previewSetTierAggregate,
  previewSetTierBenefitCap,
  previewTierBenefitKey,
  previewUpsertFunderLimit,
  type PreviewFunderKind,
  type PreviewLimitsV2,
} from "./preview-limits-model.ts";
import { PREVIEW_TIER_V2_VERSION, previewEvaluateTierV2 } from "./preview-tier-v2.ts";
import {
  previewEffectiveFunding,
  previewFundingAllocation,
  previewFundingContextOf,
  type PreviewFundingAllocationV2,
} from "./preview-funding-model.ts";
import { previewSettleAward } from "./preview-simulation-settle.ts";
import { previewFunderMaxBenefit, previewSettledShares } from "./preview-simulation-funder.ts";
import type { PreviewTierRow } from "./preview-model-tiers.ts";

/* ————————————————————— shared fixture helpers ————————————————————— */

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

/** Seller-owned, stackable, active campaign so funder/seller roles resolve without participation. */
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
    limitsV2: previewDefaultLimitsV2(),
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

/* ————————————————————— money cap ladder: own cap → order cap → budget ————————————————————— */

test("WITNESS money ladder: 20% of 2,000,000=400,000 → own 300k → order 250k → budget 200k; zero budget → no grant", () => {
  const cart = cartOf([line("l1", "offer-1", 1_000_000, 2)]); // subtotal 2,000,000
  const reward = pctReward("pct", 2_000, 300_000); // 20% raw = 400,000, own cap 300,000

  const own = run(campaignWith("c-own", [reward], { limitsV2: previewDefaultLimitsV2() }), cart);
  assert.equal(own.order.lineDiscountMinor, 300_000, "own cap trims 400,000 to 300,000");
  assert.ok(own.fired[0]!.evidence.includes("cap-applied"));

  const order = run(campaignWith("c-order", [reward], { limitsV2: { ...previewDefaultLimitsV2(), maxMonetaryPerOrderMinor: 250_000 } }), cart);
  assert.equal(order.order.lineDiscountMinor, 250_000, "general order cap lowers 300,000 to 250,000");
  assert.ok(order.fired[0]!.evidence.includes("order-monetary-partial"));

  const budget = run(campaignWith("c-budget", [reward], { limitsV2: { ...previewDefaultLimitsV2(), budget: { mode: "limited", capMinor: 200_000 } } }), cart);
  assert.equal(budget.order.lineDiscountMinor, 200_000, "remaining budget lowers 300,000 to 200,000");
  assert.ok(budget.fired[0]!.evidence.includes("budget-partial"));
  assert.equal(budget.budgetRemainingMinor, 0);

  const zero = run(campaignWith("c-zero", [reward], { limitsV2: { ...previewDefaultLimitsV2(), budget: { mode: "limited", capMinor: 0 } } }), cart);
  assert.deepEqual(zero.fired, [], "zero remaining budget grants nothing");
  assert.equal(zero.order.lineDiscountMinor, 0);
  assert.equal(zero.rejected[0]!.reason, "budget-exhausted");
  assert.equal(previewSimulationIsConsistent(zero), true);
});

test("WITNESS per-order monetary cap bounds the total benefit of a single order (120k + 120k → 200k)", () => {
  const cart = cartOf([line("l1", "offer-1", 240_000, 1)]);
  const a = fixedReward("a", 120_000);
  const b = fixedReward("b", 120_000);
  const result = run(campaignWith("c", [a, b], { limitsV2: { ...previewDefaultLimitsV2(), maxMonetaryPerOrderMinor: 200_000 } }), cart);
  assert.equal(result.order.lineDiscountMinor, 200_000, "two 120k benefits share one 200k order authority");
  assert.equal(result.fired.reduce((sum, row) => sum + row.benefitMinor, 0), 200_000);
  assert.equal(result.fired.find((row) => row.rewardId === "b")!.benefitMinor, 80_000, "second benefit trimmed to remaining 80k");
  assert.ok(result.fired.find((row) => row.rewardId === "b")!.evidence.includes("order-monetary-partial"));
  assert.equal(previewSimulationIsConsistent(result), true);
});

/* ————————————————————— fixed points cap ————————————————————— */

test("WITNESS loyalty points: base 20 → cap 15 → 15 integer points, no money; cap 0 → none", () => {
  // net eligible 2,500,000 / 1,000,000 increment × 10 = 20 before the cap.
  const cart = cartOf([line("l1", "offer-1", 2_500_000, 1)]);
  const loyalty = {
    id: "pts", kind: "loyalty-points", mode: "multiplier", multiplier: 1, fixedPoints: 0,
    funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, design: { loyaltyVersion: 2, incrementMinor: 1_000_000, pointsPerIncrement: 10 },
  } as Extract<PreviewReward, { kind: "loyalty-points" }>;
  // A monetary budget/cap cannot value points, so the campaign is explicitly unlimited to pass that guard.
  const baseLimits: PreviewLimitsV2 = { ...previewDefaultLimitsV2(), budget: { mode: "unlimited", capMinor: null } };
  const runWithCap = (amount: number | null) => run(
    campaignWith("c-pts", [loyalty], { limitsV2: amount === null ? baseLimits : previewSetBenefitCap(baseLimits, "pts", "points", amount) }),
    cart,
  );

  const capped = runWithCap(15);
  assert.equal(capped.fired[0]!.points, 15);
  assert.ok(capped.fired[0]!.evidence.includes("points-cap-applied"));
  assert.equal(capped.fired[0]!.benefitMinor, 0, "points carry no monetary benefit");
  assert.equal(capped.fired[0]!.payableBenefitMinor, 0);
  assert.deepEqual(capped.fired[0]!.allocations, []);

  const zero = runWithCap(0);
  assert.deepEqual(zero.fired, [], "cap 0 grants no points");
  assert.equal(zero.order.payableMinor, 2_500_000, "payable is unchanged");
  assert.equal(zero.funding.benefitMinor, 0);
  assert.ok(zero.rejected.some((row) => row.detail === "pts:points-cap-zero"));
  assert.equal(previewSimulationIsConsistent(zero), true);
});

/* ————————————————————— tier: final vs cumulative + aggregate cap ————————————————————— */

test("WITNESS tier final 250k vs cumulative 350k (overall 300k); raw contribution vector [180k,450k]", () => {
  // Fixed raw contributions: lower 180,000 (own cap 100,000), upper 450,000 (own cap 250,000).
  const base = tierReward("tier", [tierRow("t1", 1, 10, null, 180_000), tierRow("t2", 11, 20, null, 450_000)], "all-units");
  const cumulativeReward = { ...base, mode: "marginal" } as TierReward;
  const tierCaps = {
    t1: { benefitCaps: {}, aggregateMinor: 100_000 },
    t2: { benefitCaps: {}, aggregateMinor: 250_000 },
  };

  // Raw vector at the resolver level (no tier caps): 180,000 + 450,000.
  const raw = previewEvaluateTierV2(cumulativeReward, 15, 1_500_000, 15);
  assert.equal(raw.benefitMinor, 630_000, "raw contribution vector [180000, 450000]");
  assert.deepEqual(raw.matchedTierIds, ["t1", "t2"]);

  // Final mode matches only the covering upper tier: 450,000 trimmed to its 250,000 cap.
  const finalEval = previewEvaluateTierV2(base, 15, 1_500_000, 15, { tierCaps });
  assert.equal(finalEval.benefitMinor, 250_000);
  assert.ok(finalEval.evidence.includes("tier-v2:final"));

  // Cumulative sums the individually capped contributions: min(180k,100k) + min(450k,250k) = 350,000.
  const cumEval = previewEvaluateTierV2(cumulativeReward, 15, 1_500_000, 15, { tierCaps });
  assert.equal(cumEval.benefitMinor, 350_000);
  assert.ok(cumEval.evidence.includes("tier-caps-applied"));

  // Same economics through the simulator; an overall benefit money cap 300,000 then bounds 350,000 → 300,000.
  const cart = cartOf([line("l1", "offer-1", 100_000, 15)]);
  const finalRun = run(campaignWith("cf", [base], { limitsV2: { ...previewDefaultLimitsV2(), tierCaps: { tier: tierCaps } } }), cart);
  assert.equal(finalRun.order.lineDiscountMinor, 250_000);
  const cumRun = run(campaignWith("cc", [cumulativeReward], { limitsV2: { ...previewDefaultLimitsV2(), tierCaps: { tier: tierCaps } } }), cart);
  assert.equal(cumRun.order.lineDiscountMinor, 350_000);
  const overallLimits = previewSetBenefitCap({ ...previewDefaultLimitsV2(), tierCaps: { tier: tierCaps } }, "tier", "money", 300_000);
  const overallRun = run(campaignWith("co", [cumulativeReward], { limitsV2: overallLimits }), cart);
  assert.equal(overallRun.order.lineDiscountMinor, 300_000);
  assert.ok(overallRun.fired[0]!.evidence.includes("benefit-cap-applied"));
  assert.equal(previewSimulationIsConsistent(overallRun), true);
});

test("WITNESS tier caps setter stores by stable benefit key and prunes an emptied set", () => {
  const key = previewTierBenefitKey("t1", { kind: "fixed", percentageBps: null, amountMinor: 120_000 });
  let limits = previewSetTierBenefitCap(previewDefaultLimitsV2(), "tier", "t1", key, 90_000);
  limits = previewSetTierAggregate(limits, "tier", "t1", 200_000);
  assert.equal(limits.tierCaps["tier"]?.["t1"]?.benefitCaps[key]?.amount, 90_000);
  assert.equal(limits.tierCaps["tier"]?.["t1"]?.aggregateMinor, 200_000);
  // Clearing both drops the whole reward/tier entry (never a dangling cap).
  let cleared = previewSetTierBenefitCap(limits, "tier", "t1", key, null);
  cleared = previewSetTierAggregate(cleared, "tier", "t1", null);
  assert.equal(cleared.tierCaps["tier"], undefined);
});

/* ————————————————————— gift budget gate ————————————————————— */

test("WITNESS complete gift pack cost 80,000: blocked at 50,000 remaining, granted at 80,000", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000, 1)]);
  const reward = giftReward("gift");

  // Remaining budget 50,000 < known authorized funded cost 80,000 → withheld whole (no misleading object).
  const blocked = run(campaignWith("c-blocked", [reward], { limitsV2: { ...previewDefaultLimitsV2(), budget: { mode: "limited", capMinor: 50_000 } } }), cart);
  assert.deepEqual(blocked.fired, [], "no gift object and no cost when the pack cannot fit");
  assert.ok(blocked.rejected.some((row) => row.detail === "gift:gift-cost" && row.reason === "budget-exhausted"));
  assert.equal(blocked.order.lineDiscountMinor, 0);

  // Remaining budget 80,000 fits the complete pack → granted and correctly funded (gift never adds cash discount).
  const granted = run(campaignWith("c-granted", [reward], { limitsV2: { ...previewDefaultLimitsV2(), budget: { mode: "limited", capMinor: 80_000 } } }), cart);
  assert.equal(granted.fired.length, 1);
  assert.equal(granted.fired[0]!.giftItems!.length, 1);
  assert.equal(granted.fired[0]!.benefitMinor, 0, "gift value is excluded from the cash discount");
  assert.equal(granted.budgetRemainingMinor, 0, "the pack's full funded cost is a real budget obligation");
  assert.equal(previewSimulationIsConsistent(granted), true);
});

/* ————————————————————— funder commitments ————————————————————— */

const alloc = (serial: number, partyType: PreviewFundingAllocationV2["partyType"], partyId: string | null, bps: number) =>
  previewFundingAllocation(serial, partyType, partyId, bps, String(bps / 100));

test("WITNESS provider split 30/20/20/15/15 of 1,000,000 resolves and settles exactly", () => {
  const plan = {
    version: 2 as const,
    mode: "shared" as const,
    allocations: [
      alloc(1, "platform", "platform", 3_000),
      alloc(2, "seller", "seller-1", 2_000),
      alloc(3, "partner", "partner-alpha", 2_000),
      alloc(4, "partner", "partner-beta", 1_500),
      alloc(5, "partner", "partner-gamma", 1_500),
    ],
  };
  const ctx = previewFundingContextOf("marketplace-platform", null, false);
  const effective = previewEffectiveFunding({ fundingPlanV2: plan, benefitId: "r1" }, ctx, { platformBps: 10_000, sellerBps: 0, partnerBps: 0 });
  assert.equal(effective.ok, true);
  assert.deepEqual(effective.split, { platformBps: 3_000, sellerBps: 2_000, partnerBps: 5_000 });
  assert.deepEqual(effective.partners, [
    { partnerId: "partner-alpha", bps: 2_000 },
    { partnerId: "partner-beta", bps: 1_500 },
    { partnerId: "partner-gamma", bps: 1_500 },
  ]);

  // Settle 1,000,000 with the resolved ratio; exact reconciliation 300k / 200k / (200k + 150k + 150k).
  const cartLine = line("l1", "offer-1", 1_000_000, 1);
  const settled = previewSettleAward({
    benefit: 1_000_000,
    allocations: [{ lineId: cartLine.id, amountMinor: 1_000_000 }],
    affectsPayable: true,
    fundingSplit: { platformMinor: 3_000, sellerMinor: 2_000, partnerMinor: 5_000 },
    partners: effective.partners,
    lines: [cartLine],
    lineDiscounts: new Map(),
    minPriceFloorMinor: null,
  });
  assert.deepEqual(settled.funding, { platformMinor: 300_000, sellerMinor: 200_000, partnerMinor: 500_000 });
  assert.deepEqual(settled.partnerSplit!.rows.map((row) => [row.partnerId, row.amountMinor]), [
    ["partner-alpha", 200_000],
    ["partner-beta", 150_000],
    ["partner-gamma", 150_000],
  ]);
  assert.equal(settled.funding.platformMinor + settled.funding.sellerMinor + settled.funding.partnerMinor, 1_000_000);
});

test("WITNESS seller own remaining 100,000 caps a 20%-seller divisible outcome to the maximal valid integer", () => {
  const cartLine = line("l1", "offer-1", 1_000_000, 1);
  // 30% platform / 20% seller / 50% partner ratio expressed as minor ratios for the largest-remainder split.
  const settle = (benefit: number) => previewSettleAward({
    benefit,
    allocations: [{ lineId: cartLine.id, amountMinor: benefit }],
    affectsPayable: true,
    fundingSplit: { platformMinor: 3_000, sellerMinor: 2_000, partnerMinor: 5_000 },
    partners: [],
    lines: [cartLine],
    lineDiscounts: new Map(),
    minPriceFloorMinor: null,
  });

  const remaining = previewInitialFunderRemaining(previewUpsertFunderLimit(previewDefaultLimitsV2(), "seller", "seller-1", 100_000));
  assert.equal(previewFunderCapacityCovers(remaining, settle(500_000).funding, previewSettledShares(settle(500_000)).sellerShares, []), true, "500,000 → seller 100,000 fits");

  const capped = previewFunderMaxBenefit(remaining, 600_000, settle)!;
  assert.ok(capped, "a positive grant fits");
  assert.ok(capped.benefit >= 500_000 && capped.benefit <= 500_005, "maximal integer near 500,000 subject to rounding");
  const shares = previewSettledShares(capped);
  assert.ok(capped.funding.sellerMinor <= 100_000, "seller share never exceeds its 100,000 capacity");
  assert.equal(capped.funding.platformMinor + capped.funding.sellerMinor + capped.funding.partnerMinor, capped.benefit, "shares reconcile exactly");
  assert.ok(Math.abs(capped.funding.platformMinor - capped.benefit * 0.3) <= 1, "no seller deficit transferred to the platform");
  // Maximality: one more integer does not fit the seller capacity.
  const over = settle(capped.benefit + 1);
  assert.equal(previewFunderCapacityCovers(remaining, over.funding, previewSettledShares(over).sellerShares, []), false);
});

test("WITNESS seller default 100,000 is independent per seller; A override 60,000 does not restrict B", () => {
  let limits = previewUpsertFunderLimit(previewDefaultLimitsV2(), "seller", null, 100_000);
  limits = previewUpsertFunderLimit(limits, "seller", "seller-a", 60_000);
  const remaining = previewInitialFunderRemaining(limits);
  const funds = (sellerMinor: number) => ({ platformMinor: 0, sellerMinor, partnerMinor: 0 });
  const share = (sellerId: string, amountMinor: number) => [{ sellerId, amountMinor }];
  const covers = (sellerId: string, amountMinor: number) => previewFunderCapacityCovers(remaining, funds(amountMinor), share(sellerId, amountMinor), []);

  // A is held to its 60k override; B keeps the full shared-default 100k.
  assert.equal(covers("seller-a", 60_000), true);
  assert.equal(covers("seller-a", 60_001), false);
  assert.equal(covers("seller-b", 100_000), true, "A's override never restricts B");
  assert.equal(covers("seller-b", 100_001), false);

  // Consuming A's whole 60k override share leaves B's independent default untouched.
  previewConsumeFunderRemaining(remaining, funds(60_000), share("seller-a", 60_000), []);
  assert.equal(remaining.seller.get("seller-a"), 0, "A's explicit override is drawn down to zero");
  assert.equal(covers("seller-a", 1), false, "A has exhausted its 60k override");
  assert.equal(covers("seller-b", 100_000), true, "A's consumption never reduces B's independent default");

  // Consuming from the shared default is tracked per seller; B exhausting its default never touches A.
  previewConsumeFunderRemaining(remaining, funds(100_000), share("seller-b", 100_000), []);
  assert.equal(remaining.sellerUsed.get("seller-b"), 100_000);
  assert.equal(covers("seller-b", 1), false, "B has exhausted the shared default");
  assert.equal(remaining.seller.get("seller-a"), 0, "A's separate override balance is unchanged by B");

  // Removing A's override falls back to the shared default.
  const reset = previewRemoveFunderLimit(limits, "seller", "seller-a");
  assert.equal(previewFunderKey("seller", "seller-a"), "seller:seller-a");
  assert.equal(reset.funderLimits.some((row) => row.key === "seller:seller-a"), false);
});

test("WITNESS named partner cap applies to the summed partner amount across benefits", () => {
  const limits = previewUpsertFunderLimit(previewDefaultLimitsV2(), "partner", "partner-alpha", 150_000);
  const remaining = previewInitialFunderRemaining(limits);
  const funding = { platformMinor: 0, sellerMinor: 0, partnerMinor: 150_000 };
  const partnerShare = (amountMinor: number) => [{ partnerId: "partner-alpha", amountMinor }];
  assert.equal(previewFunderCapacityCovers(remaining, funding, [], partnerShare(150_000)), true);
  assert.equal(previewFunderCapacityCovers(remaining, funding, [], partnerShare(150_001)), false);
});

/* ————————————————————— resolver: v2 wins, unlimited stays unlimited, seed-from-legacy ————————————————————— */

test("WITNESS resolver prefers v2 over stale legacy; unlimited never coerces to zero", () => {
  const campaign = campaignWith("c", [fixedReward("r", 1)], {
    limits: { ...previewEmptyLimits(), budgetMinor: 900_000, consumedMinor: 0 },
    finalLimits: { budgetMode: "limited", budgetMinor: 900_000 } as PreviewCampaign["finalLimits"],
    limitsV2: { ...previewDefaultLimitsV2(), budget: { mode: "limited", capMinor: 500_000 } },
  });
  const resolved = previewResolveLimits(campaign);
  assert.equal(resolved.source, "v2");
  assert.equal(resolved.budgetCapMinor, 500_000, "v2 500k wins over legacy 900k (never a min)");

  const unlimited = previewResolveLimits(campaignWith("u", [], { limitsV2: { ...previewDefaultLimitsV2(), budget: { mode: "unlimited", capMinor: 900_000 } } }));
  assert.equal(unlimited.budgetCapMinor, null);
  assert.equal(previewBudgetCapacity(unlimited), null, "unlimited is never coerced to zero");
});

test("WITNESS seed-from-legacy copies only representable fields and invents no caps", () => {
  const legacy = campaignWith("c", [], {
    limitsV2: undefined,
    limits: { ...previewEmptyLimits(), budgetMinor: 400_000, consumedMinor: 0, perCustomerCap: 3, totalRedemptionsCap: 50 },
    finalLimits: { budgetMode: "limited", budgetMinor: 400_000, perCustomerCap: 3, totalCap: 50, perCustomerPeriod: "month" } as PreviewCampaign["finalLimits"],
  });
  assert.equal(previewIsLimitsV2(legacy.limitsV2), false);
  const seeded = previewSeedLimitsV2FromLegacy(legacy);
  assert.equal(seeded.version, PREVIEW_LIMITS_VERSION);
  assert.deepEqual(seeded.budget, { mode: "limited", capMinor: 400_000 });
  assert.equal(seeded.maxOrders, 50);
  assert.equal(seeded.maxUsesPerCustomer, 3);
  assert.equal(seeded.perCustomerPeriod, "month");
  assert.deepEqual(seeded.benefitCaps, {}, "no invented per-benefit cap");
  assert.deepEqual(seeded.tierCaps, {});
  assert.deepEqual(seeded.funderLimits, []);
});

test("WITNESS funder-kind keys are stable and identity-derived", () => {
  assert.equal(previewFunderKey("platform", null), "platform");
  assert.equal(previewFunderKey("seller", null), "seller:*");
  assert.equal(previewFunderKey("seller", "s-1"), "seller:s-1");
  assert.equal(previewFunderKey("partner", "partner-alpha"), "partner:partner-alpha");
  const kinds: PreviewFunderKind[] = ["platform", "seller", "partner"];
  assert.deepEqual(kinds.map((kind) => previewFunderKey(kind, null)), ["platform", "seller:*", "partner:"]);
});

/* ————————————————————— counters, periods and timezone boundary ————————————————————— */

test("WITNESS usage counter at N-1 vs N; a no-grant order does not consume", () => {
  const cart = cartOf([line("l1", "offer-1", 100_000, 1)]);
  const reward = fixedReward("r", 1_000);
  const withUsage = (usedTotal: number) => campaignWith("c", [reward], {
    limits: { ...previewEmptyLimits(), usedTotal },
    limitsV2: { ...previewDefaultLimitsV2(), maxOrders: 2 },
  });

  const below = run(withUsage(1), cart);
  assert.equal(below.fired.length, 1, "1 used < 2 allowed fires");

  const atLimit = run(withUsage(2), cart);
  assert.deepEqual(atLimit.fired, [], "used == max rejects");
  assert.equal(atLimit.rejected[0]!.reason, "total-limit");
  assert.equal(atLimit.order.lineDiscountMinor, 0, "a rejected order consumes nothing");

  const customerBlocked = run(campaignWith("cc", [reward], {
    limits: { ...previewEmptyLimits(), usedByCustomer: 1 },
    limitsV2: { ...previewDefaultLimitsV2(), maxUsesPerCustomer: 1 },
  }), cart);
  assert.equal(customerBlocked.rejected[0]!.reason, "customer-limit");
});

test("WITNESS each customer period is a distinct, deterministic fact", () => {
  const periods = ["campaign", "day", "week", "month"] as const;
  for (const period of periods) {
    const resolved = previewResolveLimits(campaignWith("c", [], { limitsV2: { ...previewDefaultLimitsV2(), perCustomerPeriod: period } }));
    assert.equal(resolved.customerPeriod, period);
  }
});

test("WITNESS validity boundary is inclusive and time zone independent (ISO instants)", () => {
  const from = "2026-06-01T00:00:00Z";
  const campaign = campaignWith("c", [fixedReward("r", 1_000)], { validFrom: from, validTo: "2026-06-30T00:00:00Z" });
  const cart = cartOf([line("l1", "offer-1", 100_000, 1)]);
  const atBoundary = previewSimulate({ campaigns: [campaign], cart, couponCode: null, edition: "single-store", nowIso: from });
  assert.equal(atBoundary.fired.length, 1, "now == validFrom is inside validity");
  const justBefore = new Date(Date.parse(from) - 1).toISOString();
  const before = previewSimulate({ campaigns: [campaign], cart, couponCode: null, edition: "single-store", nowIso: justBefore });
  assert.equal(before.rejected[0]!.reason, "outside-validity", "1ms before validFrom is outside");
});

/** Versioned loyalty points v2 financial semantics, exclusions, fail-closed valuation guards (preview model only). */

import assert from "node:assert/strict";
import test from "node:test";

import {
  PREVIEW_FULL_PLATFORM_FUNDING,
  PREVIEW_SHARED_FUNDING,
  previewCartSubtotal,
  previewComputeReward,
  previewEmptyLimits,
  previewNewGroup,
  previewSimulate,
  previewSimulationIsConsistent,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewCartLine,
  type PreviewReward,
  type PreviewRewardContext,
} from "./preview-model.ts";
import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { previewEmptySelectorGroup, type PreviewItemScope } from "./preview-model-item-scope.ts";
import { previewMaterialTermsFingerprint } from "./preview-model-participation.ts";
import { previewBenefitBlockingIssues, previewNewBenefitDraft } from "./preview-model-benefits-v2.ts";
import { previewLoyaltyIsVersioned } from "./preview-model-rewards.ts";
import { previewRewardRepeatable } from "./preview-model-final-preview.ts";

type LoyaltyReward = Extract<PreviewReward, { kind: "loyalty-points" }>;

const line = (id: string, offerId: string, unitPriceMinor: number, quantity = 1, sellerPartyId = "seller-1"): PreviewCartLine => ({
  id, offerId, variantId: "variant-" + id, categoryId: "cat-general", brandId: "brand-general", sellerPartyId,
  unitPriceMinor, quantity, titles: { "lang-en": id },
});

const cartOf = (lines: PreviewCartLine[], shippingCostMinor = 0): PreviewCartFixture => ({
  ...previewCart("cart-single"),
  id: "loyalty-cart",
  lines,
  shippingCostMinor,
});

const trueCondition = (id = "g-loyalty") => previewNewGroup(id, "all", [{
  kind: "predicate", id: "p-loyalty", field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null },
}]);

const directScope = (...offerIds: string[]): PreviewItemScope => ({
  mode: "direct",
  direct: {
    offers: offerIds.map((id) => ({ id, label: id, source: "reference" as const })),
    products: [], variants: [], serverSelection: null,
  },
  dynamic: previewEmptySelectorGroup(),
});

function scopedCampaign(
  id: string,
  rewards: PreviewReward[],
  options: {
    offers?: string[];
    stacking?: PreviewCampaign["stacking"];
    priority?: number;
    exclusiveGroup?: string | null;
    budgetMinor?: number | null;
    finalLimits?: PreviewCampaign["finalLimits"];
    participation?: PreviewCampaign["participation"];
  } = {},
): PreviewCampaign {
  const base = previewTemplateSeed("P01", id)!;
  const condition = trueCondition(`${id}-g`);
  const ruleId = `${id}-r1`;
  return {
    ...base,
    id,
    version: 1,
    status: "active",
    priority: options.priority ?? 100,
    stacking: options.stacking ?? "stackable",
    exclusiveGroup: options.exclusiveGroup ?? null,
    currencyCode: "IRR",
    validFrom: "2026-01-01T00:00:00Z",
    validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto",
    couponCode: null,
    ownerSellerId: null,
    scope: undefined,
    qualifyingScope: undefined,
    benefitScope: undefined,
    targetCustomers: undefined,
    participation: options.participation,
    finalLimits: options.finalLimits,
    limits: { ...previewEmptyLimits(), budgetMinor: options.budgetMinor ?? null, consumedMinor: 0 },
    rules: [{ id: ruleId, name: ruleId, condition, rewards, itemScope: directScope(...(options.offers ?? ["offer-1"])) }],
    activeRuleId: ruleId,
    condition,
    rewards,
  };
}

function loyaltyReward(patch: Partial<LoyaltyReward> = {}): LoyaltyReward {
  const base: LoyaltyReward = {
    id: "r-loyalty",
    kind: "loyalty-points",
    mode: "fixed",
    multiplier: 1,
    fixedPoints: 50,
    funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
    design: { loyaltyVersion: 2, incrementMinor: 0, pointsPerIncrement: 0 },
  };
  return {
    ...base,
    ...patch,
    funding: patch.funding ?? base.funding,
    design: { ...base.design, ...(patch.design ?? {}) },
  };
}

function spendReward(pointsPerIncrement: number, incrementMinor: number, patch: Partial<LoyaltyReward> = {}): LoyaltyReward {
  return loyaltyReward({
    mode: "multiplier",
    ...patch,
    design: { loyaltyVersion: 2, incrementMinor, pointsPerIncrement, ...(patch.design ?? {}) },
  });
}

function directDiscount(id: string, amountMinor: number, offerIds = ["offer-1"]): PreviewReward {
  return {
    id,
    kind: "line-fixed",
    amountMinor,
    capMinor: null,
    target: { kind: "offer", ids: offerIds },
    funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
  };
}

function creditReward(patch: Partial<Extract<PreviewReward, { kind: "deferred-credit" }>> = {}): Extract<PreviewReward, { kind: "deferred-credit" }> {
  const base: Extract<PreviewReward, { kind: "deferred-credit" }> = {
    id: "r-credit",
    kind: "deferred-credit",
    mode: "percentage",
    amountMinor: null,
    percentageBps: 1000,
    destination: "wallet",
    funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
    design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: 30 },
  };
  return { ...base, ...patch, funding: patch.funding ?? base.funding, design: { ...base.design, ...(patch.design ?? {}) } };
}

const simulate = (campaigns: PreviewCampaign[], cart: PreviewCartFixture) =>
  previewSimulate({ campaigns, cart, couponCode: null, edition: "single-store" });

const firedPoints = (result: ReturnType<typeof simulate>, rewardId = "r-loyalty") =>
  result.fired.find((row) => row.rewardId === rewardId);

test("LOYALTY mandatory example: 2,500,000 net eligible / 1,000,000 increment / 10 points = 20 points", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 2_500_000), line("line-other", "offer-2", 4_000_000, 1, "seller-2")], 300_000);
  const campaign = scopedCampaign("loyalty-main", [spendReward(10, 1_000_000)], { offers: ["offer-1"] });
  const result = simulate([campaign], cart);
  const fired = firedPoints(result);
  assert.ok(fired);
  assert.equal(fired.kind, "loyalty-points");
  assert.equal(fired.points, 20);
  assert.notEqual(fired.points, 25);
  assert.notEqual(fired.points, 30);
  assert.equal(fired.benefitMinor, 0);
  assert.equal(fired.payableBenefitMinor, 0);
  assert.deepEqual(fired.allocations, []);
  assert.equal(fired.funding.platformMinor, 0);
  assert.equal(fired.funding.sellerMinor, 0);
  assert.equal(fired.funding.partnerMinor, 0);
  assert.ok(fired.evidence.includes("loyalty-basis:net-merchandise"));
  assert.ok(fired.evidence.includes("loyalty-net:2500000"));
  assert.ok(fired.evidence.includes("points:multiplier"));
  assert.ok(fired.evidence.includes("loyalty-once"));
  assert.ok(fired.evidence.includes("loyalty-estimated"));
  assert.ok(fired.evidence.includes("loyalty-pending-program"));
  assert.ok(fired.evidence.includes("points-separate-from-monetary"));
  assert.ok(fired.evidence.includes("scope-targets"));

  // Points never touch monetary totals, funding, current payable or line discounts.
  assert.equal(result.order.subtotalMinor, 6_500_000);
  assert.equal(result.order.lineDiscountMinor, 0);
  assert.equal(result.order.shippingDiscountMinor, 0);
  assert.equal(result.order.payableMinor, 6_500_000 + 300_000);
  assert.equal(result.funding.benefitMinor, 0);
  assert.equal(result.funding.platformMinor + result.funding.sellerMinor + result.funding.partnerMinor, 0);
  assert.equal(previewSimulationIsConsistent(result), true);
});

test("LOYALTY spend mode awards full increments only with exact boundaries and remainder", () => {
  const cases: Array<[number, number | null, string | null]> = [
    [999_999, null, "loyalty-below-increment"],
    [1_000_000, 10, null],
    [1_999_999, 10, null],
    [2_000_000, 20, null],
    [2_500_000, 20, null],
    [3_000_001, 30, null],
  ];
  for (const [amount, expected, blocker] of cases) {
    const cart = cartOf([line("line-eligible", "offer-1", amount)], 100_000);
    const result = simulate([scopedCampaign(`loyalty-${amount}`, [spendReward(10, 1_000_000)], { offers: ["offer-1"] })], cart);
    const fired = firedPoints(result);
    if (expected === null) {
      assert.equal(fired, undefined, `${amount} must not award points`);
      const rejection = result.rejected.find((row) => row.campaignId === `loyalty-${amount}`);
      assert.ok(rejection);
      assert.equal(rejection.reason, "no-benefit");
      assert.equal(rejection.detail, `r-loyalty:${blocker}`);
    } else {
      assert.ok(fired, `${amount} must award points`);
      assert.equal(fired.points, expected);
      assert.equal(fired.benefitMinor, 0);
      assert.equal(fired.payableBenefitMinor, 0);
    }
    assert.equal(result.order.payableMinor, amount + 100_000);
    assert.equal(result.funding.benefitMinor, 0);
    assert.equal(previewSimulationIsConsistent(result), true);
  }
});

test("LOYALTY fixed mode awards configured points once per qualifying order, not per item", () => {
  const cart = cartOf([line("line-a", "offer-1", 800_000), line("line-b", "offer-2", 1_200_000), line("line-other", "offer-3", 500_000, 1, "seller-2")], 50_000);
  const result = simulate([scopedCampaign("loyalty-fixed", [loyaltyReward({ fixedPoints: 50 })], { offers: ["offer-1", "offer-2"] })], cart);
  const fired = result.fired.filter((row) => row.rewardId === "r-loyalty");
  assert.equal(fired.length, 1);
  assert.equal(fired[0]!.points, 50);
  assert.ok(fired[0]!.evidence.includes("points:fixed"));
  assert.ok(fired[0]!.evidence.includes("loyalty-once"));
  assert.ok(fired[0]!.evidence.includes("loyalty-net:2000000"));
  assert.equal(fired[0]!.benefitMinor, 0);
  assert.equal(fired[0]!.payableBenefitMinor, 0);
  assert.equal(result.order.payableMinor, 2_500_000 + 50_000);
  assert.equal(previewSimulationIsConsistent(result), true);
});

test("LOYALTY uses final net merchandise after direct discounts, independent of campaign/reward order", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 3_000_000), line("line-other", "offer-2", 2_000_000, 1, "seller-2")], 300_000);
  const make = (reverse: boolean) => {
    const loyalty = scopedCampaign("loyalty-main", [spendReward(10, 1_000_000)], { offers: ["offer-1"], priority: reverse ? 100 : 1 });
    const direct = scopedCampaign("discount-direct", [directDiscount("r-direct", 1_000_000, ["offer-1"])], { priority: reverse ? 1 : 100 });
    return reverse ? [loyalty, direct] : [direct, loyalty];
  };
  const first = simulate(make(false), cart);
  const second = simulate(make(true), cart);
  for (const result of [first, second]) {
    assert.equal(result.order.lineDiscountMinor, 1_000_000);
    assert.equal(result.order.payableMinor, 5_000_000 - 1_000_000 + 300_000);
    const fired = firedPoints(result);
    assert.ok(fired);
    // Gross 3,000,000 would be 30; net 2,000,000 after 1,000,000 direct discount is 20.
    assert.equal(fired.points, 20);
    assert.ok(fired.evidence.includes("loyalty-net:2000000"));
    assert.equal(fired.benefitMinor, 0);
    assert.equal(fired.payableBenefitMinor, 0);
    assert.equal(previewSimulationIsConsistent(result), true);
  }
  assert.deepEqual(first.lineResults, second.lineResults);
  assert.equal(firedPoints(first)?.points, firedPoints(second)?.points);

  // Direct discount on an unrelated seller line must not reduce the eligible loyalty basis.
  const mixedCart = cartOf([line("line-eligible", "offer-1", 2_500_000), line("line-other", "offer-2", 4_000_000, 1, "seller-2")], 300_000);
  const unrelatedDirect = scopedCampaign("discount-other", [directDiscount("r-direct", 1_500_000, ["offer-2"])], { offers: ["offer-2"], priority: 200 });
  const mixed = simulate([unrelatedDirect, scopedCampaign("loyalty-main", [spendReward(10, 1_000_000)], { offers: ["offer-1"] })], mixedCart);
  const mixedFired = firedPoints(mixed);
  assert.ok(mixedFired);
  assert.equal(mixedFired.points, 20);
  assert.equal(mixedFired.benefitMinor, 0);
  assert.ok(mixedFired.evidence.includes("loyalty-net:2500000"));
  assert.equal(mixed.order.lineDiscountMinor, 1_500_000);
  assert.equal(mixed.order.payableMinor, 6_500_000 - 1_500_000 + 300_000);
  assert.equal(previewSimulationIsConsistent(mixed), true);
});

test("LOYALTY coexists with credit and cash rewards without deducting deferred or nonpayable benefits", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 2_500_000)], 300_000);
  const direct = scopedCampaign("discount-direct", [directDiscount("r-direct", 500_000)], { priority: 90 });
  const credit = scopedCampaign("credit-main", [creditReward({ percentageBps: 1000 })], { priority: 80 });
  const loyalty = scopedCampaign("loyalty-main", [spendReward(10, 1_000_000)], { priority: 70 });
  const result = simulate([loyalty, credit, direct], cart);
  const points = firedPoints(result);
  const creditFired = result.fired.find((row) => row.rewardId === "r-credit");
  assert.ok(points);
  assert.ok(creditFired);
  // Net 2,000,000 after direct; deferred credit (200,000) and points never reduce each other's basis.
  assert.equal(points.points, 20);
  assert.ok(points.evidence.includes("loyalty-net:2000000"));
  assert.equal(points.benefitMinor, 0);
  assert.equal(points.payableBenefitMinor, 0);
  assert.equal(creditFired.creditBasisMinor, 2_000_000);
  assert.equal(creditFired.benefitMinor, 200_000);
  assert.equal(creditFired.payableBenefitMinor, 0);
  // Only the direct 500,000 reduces current payable; funding counts only monetary benefits.
  assert.equal(result.order.lineDiscountMinor, 500_000);
  assert.equal(result.order.payableMinor, 2_500_000 - 500_000 + 300_000);
  assert.equal(result.funding.benefitMinor, 700_000);
  assert.equal(result.funding.platformMinor + result.funding.sellerMinor + result.funding.partnerMinor, 700_000);
  assert.equal(previewSimulationIsConsistent(result), true);

  // Same cart without the point reward: monetary outcome is identical.
  const withoutLoyalty = simulate([credit, direct], cart);
  assert.deepEqual(withoutLoyalty.order, result.order);
  assert.deepEqual(withoutLoyalty.lineResults, result.lineResults);
  assert.equal(withoutLoyalty.funding.benefitMinor, result.funding.benefitMinor);
});

test("LOYALTY zero or invalid net, missing final discounts, overflow and invalid config award no points", () => {
  // Full direct discount -> zero eligible net.
  const zeroCart = cartOf([line("line-eligible", "offer-1", 2_500_000)], 300_000);
  const zero = simulate([
    scopedCampaign("loyalty-main", [spendReward(10, 1_000_000)]),
    scopedCampaign("discount-all", [directDiscount("r-direct", 2_500_000)]),
  ], zeroCart);
  assert.equal(firedPoints(zero), undefined);
  const zeroRejection = zero.rejected.find((row) => row.campaignId === "loyalty-main");
  assert.ok(zeroRejection);
  assert.equal(zeroRejection.reason, "no-benefit");
  assert.equal(zeroRejection.detail, "r-loyalty:loyalty-zero-net");
  assert.equal(zero.order.payableMinor, 300_000);
  assert.equal(zero.funding.benefitMinor, 2_500_000);
  assert.equal(previewSimulationIsConsistent(zero), true);

  const single = cartOf([line("line-eligible", "offer-1", 2_500_000)]);
  const baseContext = (): PreviewRewardContext => ({
    lines: single.lines,
    cartSubtotalMinor: previewCartSubtotal(single),
    shippingCostMinor: single.shippingCostMinor,
    facts: {
      offerIds: ["offer-1"], variantIds: ["variant-line-eligible"], categoryIds: ["cat-general"], brandIds: ["brand-general"],
      sellerPartyIds: ["seller-1"], organizationPartyIds: [], couponCodes: [], market: "iran", salesChannel: "web", currency: "IRR",
      customerSegment: "new", membershipTier: "basic", firstPurchase: true, lifetimeOrderCount: 0, lifetimeSpendMinor: 0,
      cartSubtotalMinor: 2_500_000, itemCount: 1, quantity: 1, shippingMethod: "express", paymentMethod: "wallet",
      dayOfWeek: "mon", lines: [],
    },
  });

  // Missing final direct discount facts: never fall back to gross value.
  const awaiting = previewComputeReward(spendReward(10, 1_000_000), baseContext());
  assert.equal(awaiting.points, null);
  assert.equal(awaiting.benefitMinor, 0);
  assert.ok(awaiting.evidence.includes("loyalty-awaiting-net-basis"));

  // Negative/unsafe discount facts fail closed.
  for (const badDiscount of [-1, Number.NaN, Number.POSITIVE_INFINITY]) {
    const outcome = previewComputeReward(spendReward(10, 1_000_000), { ...baseContext(), finalLineDiscountsMinor: new Map([["line-eligible", badDiscount]]) });
    assert.equal(outcome.points, null);
    assert.ok(outcome.evidence.includes("loyalty-base-invalid"));
  }

  // Invalid authored policies fail closed.
  const invalidRewards: LoyaltyReward[] = [
    loyaltyReward({ fixedPoints: 0 }),
    loyaltyReward({ fixedPoints: -5 }),
    loyaltyReward({ fixedPoints: 1.5 }),
    loyaltyReward({ fixedPoints: Number.NaN }),
    loyaltyReward({ fixedPoints: Number.POSITIVE_INFINITY }),
    loyaltyReward({ fixedPoints: Number.MAX_SAFE_INTEGER + 1 }),
    spendReward(0, 1_000_000),
    spendReward(-1, 1_000_000),
    spendReward(1.5, 1_000_000),
    spendReward(10, 0),
    spendReward(10, -1_000_000),
    spendReward(10, 1_000_000.5),
    spendReward(10, Number.MAX_SAFE_INTEGER + 1),
    spendReward(10, Number.NaN),
    { ...spendReward(10, 1_000_000), design: { loyaltyVersion: 2, incrementMinor: 1_000_000, pointsPerIncrement: 10, repeatEnabled: true } },
  ];
  for (const reward of invalidRewards) {
    const outcome = previewComputeReward(reward, { ...baseContext(), finalLineDiscountsMinor: new Map([["line-eligible", 0]]) });
    assert.equal(outcome.benefitMinor, 0);
    assert.equal(outcome.points, null);
    assert.ok(outcome.evidence.includes("loyalty-policy-invalid"));
    const sim = simulate([scopedCampaign("loyalty-invalid", [reward])], single);
    assert.equal(sim.fired.some((row) => row.kind === "loyalty-points"), false);
    const rejection = sim.rejected.find((row) => row.campaignId === "loyalty-invalid");
    assert.ok(rejection);
    assert.equal(rejection.reason, "no-benefit");
    assert.equal(rejection.detail, "loyalty-policy-invalid");
    assert.equal(previewSimulationIsConsistent(sim), true);
  }

  // Exact safe integer multiplication overflow fails closed (no silent saturation).
  const hugeCart = cartOf([line("line-huge", "offer-1", Number.MAX_SAFE_INTEGER)]);
  const overflow = simulate([scopedCampaign("loyalty-overflow", [spendReward(2, 1)])], hugeCart);
  assert.equal(firedPoints(overflow), undefined);
  const overflowRejection = overflow.rejected.find((row) => row.campaignId === "loyalty-overflow");
  assert.ok(overflowRejection);
  assert.equal(overflowRejection.detail, "r-loyalty:loyalty-overflow");
  assert.equal(overflow.order.payableMinor, Number.MAX_SAFE_INTEGER);
  assert.equal(overflow.funding.benefitMinor, 0);
  assert.equal(previewSimulationIsConsistent(overflow), true);

  // Unsafe line totals fail closed as invalid basis.
  const unsafeCart = cartOf([line("line-unsafe", "offer-1", Number.MAX_SAFE_INTEGER, 2)]);
  const unsafe = simulate([scopedCampaign("loyalty-unsafe", [loyaltyReward()])], unsafeCart);
  assert.equal(firedPoints(unsafe), undefined);
  const unsafeRejection = unsafe.rejected.find((row) => row.campaignId === "loyalty-unsafe");
  assert.ok(unsafeRejection);
  assert.equal(unsafeRejection.detail, "r-loyalty:loyalty-base-invalid");
});

test("LOYALTY fail-closed on monetary budgets, co-funding and value-based conflicts", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 2_500_000)], 300_000);

  // Monetary budget/caps cannot bound point cost without point valuation.
  const budgeted = simulate([scopedCampaign("loyalty-budget", [spendReward(10, 1_000_000)], { budgetMinor: 1_000_000 })], cart);
  assert.equal(firedPoints(budgeted), undefined);
  assert.deepEqual(budgeted.rejected.find((row) => row.campaignId === "loyalty-budget"), { campaignId: "loyalty-budget", reason: "conflict-fail-closed", detail: "loyalty-budget-valuation" });
  assert.equal(budgeted.order.payableMinor, 2_800_000);
  assert.equal(budgeted.funding.benefitMinor, 0);
  assert.equal(previewSimulationIsConsistent(budgeted), true);

  const finalBudgeted = simulate([scopedCampaign("loyalty-final-budget", [spendReward(10, 1_000_000)], { finalLimits: { budgetMode: "limited", budgetMinor: 500_000 } as PreviewCampaign["finalLimits"] })], cart);
  assert.equal(firedPoints(finalBudgeted), undefined);
  assert.equal(finalBudgeted.rejected.find((row) => row.campaignId === "loyalty-final-budget")?.detail, "loyalty-budget-valuation");

  const finalCapped = simulate([scopedCampaign("loyalty-final-cap", [spendReward(10, 1_000_000)], { finalLimits: { benefitAmountCapMinor: 500_000 } as PreviewCampaign["finalLimits"] })], cart);
  assert.equal(firedPoints(finalCapped), undefined);
  assert.equal(finalCapped.rejected.find((row) => row.campaignId === "loyalty-final-cap")?.detail, "loyalty-budget-valuation");

  // Shared co-funding cannot split unknown point cost.
  const shared = simulate([scopedCampaign("loyalty-shared", [spendReward(10, 1_000_000, { funding: { ...PREVIEW_SHARED_FUNDING } })])], cart);
  assert.equal(firedPoints(shared), undefined);
  const sharedRejection = shared.rejected.find((row) => row.campaignId === "loyalty-shared");
  assert.ok(sharedRejection);
  assert.equal(sharedRejection.reason, "no-benefit");
  assert.equal(sharedRejection.detail, "loyalty-cofunding-valuation");
  assert.equal(shared.funding.benefitMinor, 0);
  assert.equal(previewSimulationIsConsistent(shared), true);

  // Best-of and group-exclusive cannot rank unknown-value points against monetary rewards.
  for (const stacking of ["best-of", "group-exclusive"] as const) {
    const cash = scopedCampaign("cash-main", [directDiscount("r-direct", 500_000)], { stacking, exclusiveGroup: stacking === "group-exclusive" ? "grp" : null, priority: 100 });
    const points = scopedCampaign("loyalty-main", [spendReward(10, 1_000_000)], { stacking, exclusiveGroup: stacking === "group-exclusive" ? "grp" : null, priority: 200 });
    const result = simulate([cash, points], cart);
    assert.deepEqual(result.fired, []);
    assert.equal(result.order.lineDiscountMinor, 0);
    assert.equal(result.order.payableMinor, 2_800_000);
    const detail = stacking === "best-of" ? "best-of:loyalty-points-valuation" : "grp:loyalty-points-valuation";
    for (const id of ["cash-main", "loyalty-main"]) {
      const rejection = result.rejected.find((row) => row.campaignId === id);
      assert.ok(rejection, `${id} must be rejected`);
      assert.equal(rejection.reason, "conflict-fail-closed");
      assert.equal(rejection.detail, detail);
    }
    assert.equal(previewSimulationIsConsistent(result), true);
  }
});

test("LOYALTY consumes existing Items scope and seller consent without duplicating selection", () => {
  const cart = cartOf([
    line("line-health", "sample-offer-1001", 2_500_000, 1, "sample-seller-health"),
    line("line-green", "sample-offer-1003", 4_000_000, 1, "sample-seller-green"),
  ], 300_000);
  const build = (response: "accepted" | "declined" | "no-response") => {
    const base = scopedCampaign("loyalty-platform", [spendReward(10, 1_000_000)], {
      offers: ["sample-offer-1001"],
      participation: {
        responseDeadline: "2025-12-15T00:00:00Z",
        responses: { "sample-seller-health": { response } },
      } as PreviewCampaign["participation"],
    });
    if (response === "accepted") {
      const fingerprint = previewMaterialTermsFingerprint(base);
      return {
        ...base,
        participation: {
          responseDeadline: "2025-12-15T00:00:00Z",
          responses: { "sample-seller-health": { response: "accepted", acceptedTermsFingerprint: fingerprint } },
        } as PreviewCampaign["participation"],
      };
    }
    return base;
  };
  const accepted = previewSimulate({ campaigns: [build("accepted")], cart, couponCode: null, edition: "marketplace-platform" });
  const fired = firedPoints(accepted);
  assert.ok(fired);
  assert.equal(fired.points, 20);
  assert.ok(fired.evidence.includes("loyalty-net:2500000"));
  assert.equal(fired.benefitMinor, 0);
  assert.equal(accepted.order.payableMinor, 6_500_000 + 300_000);
  assert.equal(accepted.funding.benefitMinor, 0);
  assert.equal(previewSimulationIsConsistent(accepted), true);

  for (const response of ["declined", "no-response"] as const) {
    const denied = previewSimulate({ campaigns: [build(response)], cart, couponCode: null, edition: "marketplace-platform" });
    assert.equal(firedPoints(denied), undefined);
    const rejection = denied.rejected.find((row) => row.campaignId === "loyalty-platform");
    assert.ok(rejection);
    assert.equal(rejection.reason, "condition-not-met");
    assert.equal(rejection.detail, "seller-not-admitted");
    assert.equal(denied.funding.benefitMinor, 0);
    assert.equal(previewSimulationIsConsistent(denied), true);
  }
});

test("LOYALTY compatibility: historical fixed and gross multiplier evaluators remain unchanged", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 10_000_000)], 300_000);
  const single = cartOf([line("line-eligible", "offer-1", 10_000_000)]);
  const context: PreviewRewardContext = {
    lines: single.lines,
    cartSubtotalMinor: previewCartSubtotal(single),
    shippingCostMinor: 0,
    facts: {
      offerIds: ["offer-1"], variantIds: ["variant-line-eligible"], categoryIds: ["cat-general"], brandIds: ["brand-general"],
      sellerPartyIds: ["seller-1"], organizationPartyIds: [], couponCodes: [], market: "iran", salesChannel: "web", currency: "IRR",
      customerSegment: "new", membershipTier: "basic", firstPurchase: true, lifetimeOrderCount: 0, lifetimeSpendMinor: 0,
      cartSubtotalMinor: 10_000_000, itemCount: 1, quantity: 1, shippingMethod: "express", paymentMethod: "wallet",
      dayOfWeek: "mon", lines: [],
    },
  };
  const legacyFixed = { ...loyaltyReward({ fixedPoints: 75 }), design: undefined } as LoyaltyReward;
  const legacyMultiplier = { ...loyaltyReward({ mode: "multiplier", multiplier: 1.5, fixedPoints: 0 }), design: { repeatEnabled: true, repeatStep: 3, repeatCap: 4 } } as LoyaltyReward;
  assert.equal(previewLoyaltyIsVersioned(legacyFixed), false);
  assert.equal(previewLoyaltyIsVersioned(legacyMultiplier), false);
  assert.equal(previewRewardRepeatable(legacyFixed), true);
  assert.equal(previewRewardRepeatable(legacyMultiplier), true);

  const fixedOutcome = previewComputeReward(legacyFixed, context);
  assert.equal(fixedOutcome.points, 75);
  assert.ok(fixedOutcome.evidence.includes("points:fixed"));
  const multiplierOutcome = previewComputeReward(legacyMultiplier, context);
  assert.equal(multiplierOutcome.points, Math.round((10_000_000 / 10000) * 1.5));
  assert.equal(multiplierOutcome.points, 1500);
  assert.ok(multiplierOutcome.evidence.includes("points:multiplier"));

  // Legacy records keep historical terms (repeat and monetary budget) without v2 conversion or new guards.
  const legacyCampaign = scopedCampaign("loyalty-legacy", [legacyMultiplier], { budgetMinor: 1_000_000 });
  const before = structuredClone(legacyCampaign);
  const run = simulate([legacyCampaign], cart);
  assert.deepEqual(legacyCampaign, before);
  assert.equal(run.rejected.some((row) => row.detail === "loyalty-budget-valuation"), false);
  assert.equal(previewSimulationIsConsistent(run), true);

  // New versioned reward is always recognized; simulation never mutates campaign input.
  const versionedCampaign = scopedCampaign("loyalty-main", [spendReward(10, 1_000_000)]);
  assert.equal(previewLoyaltyIsVersioned(versionedCampaign.rewards[0]!), true);
  const versionedBefore = structuredClone(versionedCampaign);
  const firstRun = simulate([versionedCampaign], cart);
  const secondRun = simulate([versionedCampaign], cart);
  assert.deepEqual(versionedCampaign, versionedBefore);
  assert.deepEqual(firstRun, secondRun);
});

test("LOYALTY material terms fingerprint invalidates on mode, points and spend increments; validation blocks invalid drafts", () => {
  const campaign = scopedCampaign("loyalty-fp", [loyaltyReward({ fixedPoints: 50 })]);
  const withReward = (reward: LoyaltyReward) => {
    const next = { ...campaign, rewards: [reward], rules: [{ ...campaign.rules![0]!, rewards: [reward] }] };
    return previewMaterialTermsFingerprint(next);
  };
  const variants: LoyaltyReward[] = [
    loyaltyReward({ fixedPoints: 50 }),
    loyaltyReward({ fixedPoints: 51 }),
    spendReward(10, 1_000_000),
    spendReward(10, 2_000_000),
    spendReward(11, 1_000_000),
  ];
  const fingerprints = new Set(variants.map(withReward));
  assert.equal(fingerprints.size, variants.length);

  const draft = previewNewBenefitDraft("loyalty", "benefit-new", false);
  assert.equal(draft.kind, "loyalty-points");
  if (draft.kind !== "loyalty-points") return;
  assert.equal(draft.mode, "fixed");
  assert.equal(draft.design?.loyaltyVersion, 2);
  assert.equal(draft.fixedPoints, 0);
  assert.equal(draft.design?.incrementMinor, 0);
  assert.equal(draft.design?.pointsPerIncrement, 0);
  assert.equal(previewLoyaltyIsVersioned(draft), true);
  assert.equal(previewRewardRepeatable(draft), false);
  assert.ok(previewBenefitBlockingIssues(draft, { currency: "IRR", scopeManaged: true }).includes("loyalty-zero"));

  assert.deepEqual(previewBenefitBlockingIssues(loyaltyReward({ fixedPoints: 50 }), { currency: "IRR", scopeManaged: true }), []);
  assert.deepEqual(previewBenefitBlockingIssues(spendReward(10, 1_000_000), { currency: "IRR", scopeManaged: true }), []);
  assert.ok(previewBenefitBlockingIssues(loyaltyReward({ fixedPoints: 0 }), { scopeManaged: true }).includes("loyalty-zero"));
  assert.ok(previewBenefitBlockingIssues(loyaltyReward({ fixedPoints: 1.5 }), { scopeManaged: true }).includes("loyalty-zero"));
  assert.ok(previewBenefitBlockingIssues(loyaltyReward({ fixedPoints: Number.MAX_SAFE_INTEGER + 1 }), { scopeManaged: true }).includes("loyalty-zero"));
  assert.ok(previewBenefitBlockingIssues(spendReward(10, 0), { scopeManaged: true }).includes("loyalty-zero"));
  assert.ok(previewBenefitBlockingIssues(spendReward(10, 1_000_000.5), { scopeManaged: true }).includes("loyalty-zero"));
  assert.ok(previewBenefitBlockingIssues(spendReward(0, 1_000_000), { scopeManaged: true }).includes("loyalty-zero"));
  assert.ok(previewBenefitBlockingIssues({ ...spendReward(10, 1_000_000), design: { loyaltyVersion: 2, incrementMinor: 1_000_000, pointsPerIncrement: 10, repeatEnabled: true } }, { scopeManaged: true }).includes("loyalty-zero"));
});

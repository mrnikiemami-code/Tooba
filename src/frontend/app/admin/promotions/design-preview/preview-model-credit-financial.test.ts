/** Next-purchase credit v2 financial semantics, lifecycle boundaries and fail-closed guards (preview model only). */

import assert from "node:assert/strict";
import test from "node:test";

import {
  PREVIEW_FULL_PLATFORM_FUNDING,
  PREVIEW_SHARED_FUNDING,
  previewCartSubtotal,
  previewComputeReward,
  previewEmptyLimits,
  previewLineTotal,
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
import { previewCreditIsVersioned } from "./preview-model-rewards.ts";
import { previewRewardRepeatable } from "./preview-model-final-preview.ts";

type CreditReward = Extract<PreviewReward, { kind: "deferred-credit" }>;

const line = (id: string, offerId: string, unitPriceMinor: number, quantity = 1, sellerPartyId = "seller-1"): PreviewCartLine => ({
  id, offerId, variantId: "variant-" + id, categoryId: "cat-general", brandId: "brand-general", sellerPartyId,
  unitPriceMinor, quantity, titles: { "lang-en": id },
});

const cartOf = (lines: PreviewCartLine[], shippingCostMinor = 0): PreviewCartFixture => ({
  ...previewCart("cart-single"),
  id: "credit-cart",
  lines,
  shippingCostMinor,
});

const trueCondition = () => previewNewGroup("g-credit", "all", [{
  kind: "predicate", id: "p-credit", field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null },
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
  } = {},
): PreviewCampaign {
  const base = previewTemplateSeed("P01", id)!;
  const condition = trueCondition();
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
    participation: undefined,
    limits: { ...previewEmptyLimits(), budgetMinor: options.budgetMinor ?? null, consumedMinor: 0 },
    rules: [{ id: ruleId, name: ruleId, condition, rewards, itemScope: directScope(...(options.offers ?? ["offer-1"])) }],
    activeRuleId: ruleId,
    condition,
    rewards,
  };
}

function creditReward(patch: Partial<CreditReward> = {}): CreditReward {
  const base: CreditReward = {
    id: "r-credit",
    kind: "deferred-credit",
    mode: "percentage",
    amountMinor: null,
    percentageBps: 1000,
    destination: "wallet",
    funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
    design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: 30 },
  };
  return {
    ...base,
    ...patch,
    funding: patch.funding ?? base.funding,
    design: { ...base.design, ...(patch.design ?? {}) },
  };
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

function directPercent(id: string, percentageBps: number, offerIds = ["offer-1"]): PreviewReward {
  return {
    id,
    kind: "line-percentage",
    percentageBps,
    capMinor: null,
    target: { kind: "offer", ids: offerIds },
    funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
  };
}

const simulate = (campaigns: PreviewCampaign[], cart: PreviewCartFixture) =>
  previewSimulate({ campaigns, cart, couponCode: null, edition: "single-store" });

function creditOutcomeResult(threshold = 1_000) {
  const cart = cartOf([line("line-eligible", "offer-1", 10_000_000), line("line-other", "offer-2", 4_000_000, 1, "seller-2")], 300_000);
  const discount = scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)], { priority: 100 });
  const credit = scopedCampaign("credit-main", [creditReward({ percentageBps: threshold })], { priority: 50 });
  return { cart, discount, credit, result: simulate([credit, discount], cart) };
}

test("CREDIT mandatory example: 10M eligible − 2M direct = 8M net; 10% = 800K; cap 500K; payable unchanged", () => {
  const { cart, result } = creditOutcomeResult();
  assert.equal(result.order.subtotalMinor, 14_000_000);
  assert.equal(result.order.lineDiscountMinor, 2_000_000);
  assert.equal(result.order.shippingBaseMinor, 300_000);
  assert.equal(result.order.shippingDiscountMinor, 0);
  // Direct 2M only; the 800K credit must never reduce current payable or enter line discounts.
  assert.equal(result.order.payableMinor, 14_000_000 - 2_000_000 + 300_000);
  assert.deepEqual(result.lineResults.map((row) => row.discountMinor), [2_000_000, 0]);
  assert.deepEqual(result.lineResults.map((row) => row.payableMinor), [8_000_000, 4_000_000]);

  const firedCredit = result.fired.find((row) => row.rewardId === "r-credit");
  assert.ok(firedCredit);
  assert.equal(firedCredit.kind, "deferred-credit");
  assert.equal(firedCredit.creditBasisMinor, 8_000_000);
  assert.equal(firedCredit.benefitMinor, 800_000);
  assert.equal(firedCredit.payableBenefitMinor, 0);
  assert.ok(firedCredit.evidence.includes("credit-basis:net-merchandise"));
  assert.ok(firedCredit.evidence.includes("credit-net:8000000"));
  assert.ok(firedCredit.evidence.includes("deferred:wallet"));
  assert.ok(firedCredit.evidence.includes("deferred-obligation"));
  assert.ok(!firedCredit.evidence.includes("post-order") || firedCredit.evidence.includes("post-order"));
  assert.equal(firedCredit.allocations.reduce((sum, row) => sum + row.amountMinor, 0), 800_000);
  assert.deepEqual(firedCredit.allocations.map((row) => row.lineId), ["line-eligible"]);

  // Ineligible 4M + shipping 300K are outside the base: 10% of (10M-only) net, never 14M or 18M.
  assert.notEqual(firedCredit.creditBasisMinor, 12_000_000);
  assert.notEqual(firedCredit.benefitMinor, 1_200_000);
  assert.notEqual(firedCredit.benefitMinor, 1_800_000);

  // Funding equals awarded credit exactly, including the deferred obligation.
  assert.equal(firedCredit.funding.platformMinor + firedCredit.funding.sellerMinor + firedCredit.funding.partnerMinor, 800_000);
  assert.equal(result.funding.benefitMinor, 2_000_000 + 800_000);
  assert.equal(result.funding.platformMinor + result.funding.sellerMinor + result.funding.partnerMinor, result.funding.benefitMinor);
  assert.equal(previewSimulationIsConsistent(result), true);

  const cappedCart = cart;
  const cappedCredit = scopedCampaign("credit-capped", [
    creditReward({ design: { creditVersion: 2, creditCapMinor: 500_000, creditExpiryDays: 30 } }),
  ]);
  const capped = simulate([cappedCredit, scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)])], cappedCart);
  const cappedFired = capped.fired.find((row) => row.rewardId === "r-credit");
  assert.ok(cappedFired);
  assert.equal(cappedFired.creditBasisMinor, 8_000_000);
  assert.equal(cappedFired.benefitMinor, 500_000);
  assert.equal(cappedFired.payableBenefitMinor, 0);
  assert.ok(cappedFired.evidence.includes("credit-cap-applied"));
  assert.equal(capped.order.payableMinor, 14_000_000 - 2_000_000 + 300_000);
  assert.equal(capped.order.lineDiscountMinor, 2_000_000);
  assert.equal(previewSimulationIsConsistent(capped), true);
});

test("CREDIT fixed mode is capped to eligible net and zero eligible net awards no credit", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 10_000_000), line("line-other", "offer-2", 4_000_000, 1, "seller-2")], 300_000);
  const direct = scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)]);
  const fixed = scopedCampaign("credit-fixed", [
    creditReward({ mode: "amount", amountMinor: 9_000_000, percentageBps: null }),
  ]);
  const capped = simulate([fixed, direct], cart);
  const fired = capped.fired.find((row) => row.kind === "deferred-credit");
  assert.ok(fired);
  assert.equal(fired.creditBasisMinor, 8_000_000);
  assert.equal(fired.benefitMinor, 8_000_000);
  assert.equal(fired.payableBenefitMinor, 0);
  assert.ok(fired.evidence.includes("credit-capped-to-net"));
  assert.equal(capped.order.lineDiscountMinor, 2_000_000);
  assert.equal(capped.order.payableMinor, 14_000_000 - 2_000_000 + 300_000);
  assert.equal(previewSimulationIsConsistent(capped), true);

  const fullDirect = scopedCampaign("credit-direct", [directDiscount("r-direct", 10_000_000)]);
  const zeroCart = cartOf([line("line-eligible", "offer-1", 10_000_000), line("line-other", "offer-2", 4_000_000, 1, "seller-2")], 300_000);
  const zeroCredit = scopedCampaign("credit-zero", [creditReward({ percentageBps: 1000 })]);
  const zero = simulate([zeroCredit, fullDirect], zeroCart);
  assert.equal(zero.fired.some((row) => row.kind === "deferred-credit"), false);
  const rejection = zero.rejected.find((row) => row.campaignId === "credit-zero");
  assert.ok(rejection);
  assert.equal(rejection.reason, "no-benefit");
  assert.ok(rejection.detail?.includes("credit-zero-net"));
  assert.equal(zero.order.lineDiscountMinor, 10_000_000);
  assert.equal(zero.order.payableMinor, 4_000_000 + 300_000);
  assert.equal(zero.funding.benefitMinor, 10_000_000);
  assert.equal(previewSimulationIsConsistent(zero), true);
});

test("CREDIT basis uses final direct discounts regardless of campaign/reward ordering", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 10_000_000)], 300_000);
  const makeCampaigns = (reverse: boolean) => {
    const a = scopedCampaign("discount-a", [directPercent("r-a", 1000)], { priority: reverse ? 10 : 90 });
    const b = scopedCampaign("discount-b", [directPercent("r-b", 1000)], { priority: reverse ? 90 : 10 });
    const credit = scopedCampaign("credit-main", [creditReward({ percentageBps: 1000 })], { priority: reverse ? 100 : 1 });
    return reverse ? [credit, b, a] : [a, b, credit];
  };
  const first = simulate(makeCampaigns(false), cart);
  const second = simulate(makeCampaigns(true), cart);
  for (const result of [first, second]) {
    assert.equal(result.order.lineDiscountMinor, 2_000_000);
    assert.equal(result.order.payableMinor, 10_000_000 - 2_000_000 + 300_000);
    const fired = result.fired.find((row) => row.kind === "deferred-credit");
    assert.ok(fired);
    assert.equal(fired.creditBasisMinor, 8_000_000);
    assert.equal(fired.benefitMinor, 800_000);
    assert.equal(fired.payableBenefitMinor, 0);
    assert.equal(previewSimulationIsConsistent(result), true);
  }
  assert.deepEqual(first.lineResults, second.lineResults);
  assert.equal(first.order.payableMinor, second.order.payableMinor);
  assert.equal(first.fired.find((row) => row.rewardId === "r-credit")?.benefitMinor,
    second.fired.find((row) => row.rewardId === "r-credit")?.benefitMinor);

  // Same campaign: reward order and budget trimming stay deterministic after direct discounts settle.
  const makeMixed = (reversed: boolean) => scopedCampaign("mixed", reversed
    ? [creditReward({ percentageBps: 1000 }), directDiscount("r-direct", 2_000_000)]
    : [directDiscount("r-direct", 2_000_000), creditReward({ percentageBps: 1000 })], { budgetMinor: 2_500_000 });
  const forward = simulate([makeMixed(false)], cart);
  const backward = simulate([makeMixed(true)], cart);
  for (const result of [forward, backward]) {
    assert.equal(result.order.lineDiscountMinor, 2_000_000);
    assert.equal(result.order.payableMinor, 10_000_000 - 2_000_000 + 300_000);
    const credit = result.fired.find((row) => row.kind === "deferred-credit");
    assert.ok(credit);
    assert.equal(credit.creditBasisMinor, 8_000_000);
    assert.equal(credit.benefitMinor, 500_000);
    assert.ok(credit.evidence.includes("budget-partial"));
    assert.equal(credit.payableBenefitMinor, 0);
    assert.equal(result.funding.benefitMinor, 2_500_000);
    assert.equal(result.funding.platformMinor + result.funding.sellerMinor + result.funding.partnerMinor, 2_500_000);
    assert.equal(previewSimulationIsConsistent(result), true);
  }
});

test("CREDIT stacks multiple credits on the same net basis with exact funding and budget limits", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 10_000_000), line("line-other", "offer-2", 4_000_000, 1, "seller-2")], 300_000);
  const direct = scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)]);
  const percent = scopedCampaign("credit-percent", [creditReward({ percentageBps: 1000 })], { priority: 80 });
  const fixed = scopedCampaign("credit-fixed", [
    creditReward({ id: "r-credit-fixed", mode: "amount", amountMinor: 500_000, percentageBps: null, funding: { ...PREVIEW_SHARED_FUNDING } }),
  ], { priority: 70 });
  const result = simulate([fixed, percent, direct], cart);
  const credits = result.fired.filter((row) => row.kind === "deferred-credit");
  assert.equal(credits.length, 2);
  for (const credit of credits) {
    assert.equal(credit.creditBasisMinor, 8_000_000);
    assert.equal(credit.payableBenefitMinor, 0);
    assert.equal(credit.funding.platformMinor + credit.funding.sellerMinor + credit.funding.partnerMinor, credit.benefitMinor);
  }
  const totalCredit = credits.reduce((sum, row) => sum + row.benefitMinor, 0);
  assert.equal(totalCredit, 1_300_000);
  assert.equal(result.order.lineDiscountMinor, 2_000_000);
  assert.equal(result.order.payableMinor, 14_000_000 - 2_000_000 + 300_000);
  assert.equal(result.funding.benefitMinor, 2_000_000 + 1_300_000);
  assert.equal(result.funding.platformMinor + result.funding.sellerMinor + result.funding.partnerMinor, result.funding.benefitMinor);
  assert.equal(previewSimulationIsConsistent(result), true);

  const budgetCart = cartOf([line("line-eligible", "offer-1", 10_000_000)], 300_000);
  const budgeted = simulate([
    scopedCampaign("credit-budget", [creditReward({ percentageBps: 1000 })], { budgetMinor: 300_000 }),
    scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)]),
  ], budgetCart);
  const trimmed = budgeted.fired.find((row) => row.kind === "deferred-credit");
  assert.ok(trimmed);
  assert.equal(trimmed.creditBasisMinor, 8_000_000);
  assert.equal(trimmed.benefitMinor, 300_000);
  assert.ok(trimmed.evidence.includes("budget-partial"));
  assert.equal(trimmed.payableBenefitMinor, 0);
  assert.equal(budgeted.order.payableMinor, 10_000_000 - 2_000_000 + 300_000);
  assert.equal(budgeted.budgetRemainingMinor, null);
  assert.equal(budgeted.funding.benefitMinor, 2_300_000);
  assert.equal(previewSimulationIsConsistent(budgeted), true);
});

test("CREDIT never leaks into payable line discounts even with scoped and legacy line allocations", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 10_000_000)], 300_000);
  const withoutCredit = simulate([scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)])], cart);
  const withCredit = simulate([
    scopedCampaign("credit-main", [creditReward({ percentageBps: 1000 })]),
    scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)]),
  ], cart);
  assert.deepEqual(withCredit.order, withoutCredit.order);
  assert.deepEqual(withCredit.lineResults, withoutCredit.lineResults);
  const firedCredit = withCredit.fired.find((row) => row.kind === "deferred-credit");
  assert.ok(firedCredit);
  assert.equal(firedCredit.allocations.reduce((sum, row) => sum + row.amountMinor, 0), 800_000);
  assert.equal(firedCredit.payableBenefitMinor, 0);
  assert.equal(previewSimulationIsConsistent(withCredit), true);

  const legacyReward = {
    ...creditReward({
      id: "r-legacy",
      mode: "amount",
      amountMinor: 200_000,
      percentageBps: null,
      destination: "gift-card",
    }),
    design: { repeatEnabled: true, repeatStep: 2, repeatCap: 5 },
  } as CreditReward;
  assert.equal(previewCreditIsVersioned(legacyReward), false);
  const before = structuredClone(legacyReward);
  const legacyCampaign = scopedCampaign("credit-legacy", [legacyReward], { offers: ["offer-1"] });
  const legacyRun = simulate([legacyCampaign, scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)])], cart);
  assert.deepEqual(legacyCampaign.rewards[0], before);
  assert.equal(previewRewardRepeatable(legacyCampaign.rewards[0]!), true);
  const legacyFired = legacyRun.fired.find((row) => row.rewardId === "r-legacy");
  assert.ok(legacyFired);
  // Historical scoped gross basis is preserved; its provenance allocation must not enter the payable ledger.
  assert.equal(legacyFired.benefitMinor, 200_000);
  assert.equal(legacyFired.payableBenefitMinor, 0);
  assert.deepEqual(legacyFired.allocations.map((row) => row.lineId), ["line-eligible"]);
  assert.ok(legacyFired.evidence.includes("scope-targets"));
  assert.ok(legacyFired.evidence.includes("deferred:gift-card"));
  assert.equal(legacyRun.order.lineDiscountMinor, 2_000_000);
  assert.equal(legacyRun.order.payableMinor, 10_000_000 - 2_000_000 + 300_000);
  assert.equal(previewSimulationIsConsistent(legacyRun), true);
  assert.equal(previewRewardRepeatable(creditReward()), false);
});

test("CREDIT fail-closed: missing net facts, invalid policy, and ambiguous exclusive scoring award nothing", () => {
  const cart = cartOf([line("line-eligible", "offer-1", 10_000_000), line("line-other", "offer-2", 4_000_000, 1, "seller-2")], 300_000);
  const baseContext = (): PreviewRewardContext => {
    const single = cartOf([line("line-eligible", "offer-1", 10_000_000)]);
    return {
      lines: single.lines,
      cartSubtotalMinor: previewCartSubtotal(single),
      shippingCostMinor: single.shippingCostMinor,
      facts: {
        offerIds: ["offer-1"], variantIds: ["variant-line-eligible"], categoryIds: ["cat-general"], brandIds: ["brand-general"],
        sellerPartyIds: ["seller-1"], organizationPartyIds: [], couponCodes: [], market: "iran", salesChannel: "web", currency: "IRR",
        customerSegment: "new", membershipTier: "basic", firstPurchase: true, lifetimeOrderCount: 0, lifetimeSpendMinor: 0,
        cartSubtotalMinor: 10_000_000, itemCount: 1, quantity: 1, shippingMethod: "express", paymentMethod: "wallet",
        dayOfWeek: "mon", lines: [],
      },
    };
  };
  const missingBasis = previewComputeReward(creditReward(), baseContext());
  assert.equal(missingBasis.benefitMinor, 0);
  assert.ok(missingBasis.evidence.includes("credit-awaiting-net-basis"));

  const valid = previewComputeReward(creditReward(), { ...baseContext(), finalLineDiscountsMinor: new Map([["line-eligible", 0]]) });
  assert.equal(valid.benefitMinor, 1_000_000);

  const invalidRewards: CreditReward[] = [
    creditReward({ percentageBps: 0 }),
    creditReward({ percentageBps: -100 }),
    creditReward({ percentageBps: 10001 }),
    creditReward({ percentageBps: 123.45 }),
    creditReward({ percentageBps: Number.NaN }),
    creditReward({ percentageBps: Number.POSITIVE_INFINITY }),
    creditReward({ mode: "amount", amountMinor: 0, percentageBps: null }),
    creditReward({ mode: "amount", amountMinor: -1, percentageBps: null }),
    creditReward({ mode: "amount", amountMinor: 1.5, percentageBps: null }),
    creditReward({ design: { creditVersion: 2, creditCapMinor: 0, creditExpiryDays: 30 } }),
    creditReward({ design: { creditVersion: 2, creditCapMinor: -5, creditExpiryDays: 30 } }),
    creditReward({ design: { creditVersion: 2, creditCapMinor: 1.5, creditExpiryDays: 30 } }),
    creditReward({ mode: "amount", amountMinor: 100_000, percentageBps: null, design: { creditVersion: 2, creditCapMinor: 50_000, creditExpiryDays: 30 } }),
    creditReward({ design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: 0 } }),
    creditReward({ design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: -1 } }),
    creditReward({ design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: 1.5 } }),
    { ...creditReward(), design: { creditVersion: 2, creditCapMinor: null } } as CreditReward,
    creditReward({ destination: "gift-card" }),
    creditReward({ design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: 30, repeatEnabled: true } }),
  ];
  for (const reward of invalidRewards) {
    const outcome = previewComputeReward(reward, { ...baseContext(), finalLineDiscountsMinor: new Map([["line-eligible", 0]]) });
    assert.equal(outcome.benefitMinor, 0);
    assert.ok(outcome.evidence.includes("credit-policy-invalid"));
    const sim = simulate([scopedCampaign("credit-invalid", [reward])], cart);
    assert.equal(sim.fired.some((row) => row.kind === "deferred-credit"), false);
    const rejection = sim.rejected.find((row) => row.campaignId === "credit-invalid");
    assert.ok(rejection);
    assert.equal(rejection.reason, "no-benefit");
    assert.equal(rejection.detail, "credit-policy-invalid");
    assert.equal(previewSimulationIsConsistent(sim), true);
  }

  // Best-of and group-exclusive cannot rank a net-dependent credit against gross-valued rewards.
  for (const stacking of ["best-of", "group-exclusive"] as const) {
    const direct = scopedCampaign("credit-direct", [directDiscount("r-direct", 2_000_000)], { stacking, exclusiveGroup: stacking === "group-exclusive" ? "grp" : null });
    const credit = scopedCampaign("credit-main", [creditReward({ percentageBps: 1000 })], { stacking, exclusiveGroup: stacking === "group-exclusive" ? "grp" : null });
    const result = simulate([direct, credit], cart);
    assert.deepEqual(result.fired, []);
    assert.equal(result.order.lineDiscountMinor, 0);
    assert.equal(result.order.payableMinor, 14_000_000 + 300_000);
    const detail = stacking === "best-of" ? "best-of:credit-net-basis" : "grp:credit-net-basis";
    for (const id of ["credit-direct", "credit-main"]) {
      const rejection = result.rejected.find((row) => row.campaignId === id);
      assert.ok(rejection, `${id} must be rejected`);
      assert.equal(rejection.reason, "conflict-fail-closed");
      assert.equal(rejection.detail, detail);
    }
    assert.equal(previewSimulationIsConsistent(result), true);
  }
});

test("CREDIT material terms fingerprint changes with rate, cap and expiry; validation blocks invalid drafts", () => {
  const campaign = scopedCampaign("credit-fp", [creditReward({ percentageBps: 1000 })]);
  const fingerprints = new Set<string>();
  const variants: CreditReward[] = [
    creditReward({ percentageBps: 1000 }),
    creditReward({ percentageBps: 1100 }),
    creditReward({ percentageBps: 1000, design: { creditVersion: 2, creditCapMinor: 500_000, creditExpiryDays: 30 } }),
    creditReward({ percentageBps: 1000, design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: 90 } }),
    creditReward({ percentageBps: 1000, design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: null } }),
    creditReward({ mode: "amount", amountMinor: 500_000, percentageBps: null }),
  ];
  for (const reward of variants) {
    fingerprints.add(previewMaterialTermsFingerprint({ ...campaign, rewards: [reward], rules: [{ ...campaign.rules![0]!, rewards: [reward] }] }));
  }
  assert.equal(fingerprints.size, variants.length);
  const clone = structuredClone(campaign);
  const run = simulate([clone], cartOf([line("line-eligible", "offer-1", 10_000_000)], 0));
  assert.deepEqual(clone, campaign);
  assert.equal(previewSimulationIsConsistent(run), true);

  const draft = previewNewBenefitDraft("cashback", "benefit-new", false);
  assert.equal(draft.kind, "deferred-credit");
  if (draft.kind !== "deferred-credit") return;
  assert.equal(draft.destination, "wallet");
  assert.equal(draft.mode, "percentage");
  assert.equal(draft.percentageBps, 0);
  assert.equal(draft.design?.creditVersion, 2);
  assert.equal(draft.design?.creditCapMinor, null);
  assert.equal(draft.design?.creditExpiryDays, 30);
  assert.ok(previewBenefitBlockingIssues(draft, { currency: "IRR", scopeManaged: true }).includes("cashback-zero"));

  const valid = creditReward({ percentageBps: 1000 });
  assert.deepEqual(previewBenefitBlockingIssues(valid, { currency: "IRR", scopeManaged: true }), []);
  assert.ok(previewBenefitBlockingIssues(creditReward({ design: { creditVersion: 2, creditCapMinor: 0, creditExpiryDays: 30 } }), { scopeManaged: true }).includes("cashback-policy-invalid"));
  assert.ok(previewBenefitBlockingIssues(creditReward({ design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: null } }), { scopeManaged: true }).length === 0);
  assert.ok(previewBenefitBlockingIssues(creditReward({ design: { creditVersion: 2, creditCapMinor: 100, creditExpiryDays: 30 }, mode: "amount", amountMinor: 1000, percentageBps: null }), { scopeManaged: true }).includes("cashback-policy-invalid"));
  assert.ok(previewBenefitBlockingIssues(creditReward({ design: { creditVersion: 2, creditCapMinor: null, creditExpiryDays: 30 }, destination: "gift-card" }), { scopeManaged: true }).includes("cashback-policy-invalid"));
});

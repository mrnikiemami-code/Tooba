/** TOOBA-PROMOTION-P0 — تست سود، تأمین و شبیه‌سازی مالی. */

import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";

import {
  PREVIEW_CAMPAIGN_STATUSES,
  PREVIEW_FACT_FIELDS,
  PREVIEW_FULL_PLATFORM_FUNDING,
  PREVIEW_FULL_SELLER_FUNDING,
  PREVIEW_FUNDING_FULL_BPS,
  PREVIEW_PATTERNS,
  PREVIEW_SHARED_FUNDING,
  PREVIEW_REJECTION_REASONS,
  PREVIEW_REWARD_KINDS,
  PREVIEW_SCALE,
  PREVIEW_STACKING_POLICIES,
  PREVIEW_TREE_MAX_DEPTH,
  PREVIEW_TREE_MAX_NODES,
  previewAddChild,
  previewAllocate,
  previewApplyRate,
  previewBoundedChoicePage,
  previewCampaignRules,
  previewCampaignScopes,
  previewCampaignTreeIsValid,
  previewCartFacts,
  previewCartSubtotal,
  previewCloneCampaign,
  previewCloneTier,
  previewComputeReward,
  previewDirection,
  previewEvaluatePredicate,
  previewEvaluateTree,
  previewFindNode,
  previewFundingIsValid,
  previewFundingMode,
  previewFundingPolicyGates,
  previewFundingRequiresAllocation,
  previewGiftMode,
  previewLineTotal,
  previewNewGroup,
  previewNewPredicate,
  previewNewTierRow,
  previewRemoveNode,
  previewRepeatMultiplier,
  previewRevisionSnapshot,
  previewRewardBenefit,
  previewRoundMinor,
  previewBenefitFamily,
  PREVIEW_BENEFIT_FAMILIES,
  previewScopeFromSelector,
  previewScopeIsDynamic,
  previewScopeLines,
  previewScopeModeOf,
  previewSelectLines,
  previewSimulate,
  previewSimulationIsConsistent,
  previewSplitFunding,
  previewTierBenefits,
  previewTierContains,
  previewTierForQuantity,
  previewTierMoneyMinor,
  previewMarginalMoneyMinor,
  previewTierOverlaps,
  previewLineFactsOf,
  previewNeutralFacts,
  previewTextFor,
  previewTreeIssues,
  previewTreeStats,
  previewUnwrapNode,
  previewWrapNode,
  type PreviewCampaign,
  type PreviewConditionNode,
  type PreviewFundingSplit,
  type PreviewLineSelector,
  type PreviewReward,
  type PreviewTierRow,
} from "./preview-model.ts";
import {
  PREVIEW_CAMPAIGNS,
  PREVIEW_CARTS,
  PREVIEW_FIELD_OPTIONS,
  PREVIEW_OFFERS,
  PREVIEW_PATTERN_DEPENDENCIES,
  PREVIEW_TEMPLATE_CONFIGS,
  previewCart,
  previewOfferChoicePage,
  previewPatternDependency,
  previewSearchChoicePage,
  previewTemplateSeed,
} from "./preview-fixtures.ts";
import {
  PREVIEW_LABEL_KEYS,
  formatPreviewMoney,
  formatPreviewPercent,
  previewEvidenceLabel,
  previewFactLabel,
  previewMessages,
  previewMessagesEn,
  previewMessagesFa,
  previewOperatorLabel,
  previewRejectionLabel,
  previewRewardKindLabel,
  previewStackingLabel,
} from "./preview-i18n.ts";

import { campaignById, fixedReward, rewardById, rewardContext, setPredicate } from "./preview-model-test-support.ts";

/* ————————————————————— پول و تأمین ————————————————————— */

test("MONEY: rounding is half-away-from-zero and allocation never loses a unit", () => {
  assert.equal(previewRoundMinor(10.5), 11);
  assert.equal(previewRoundMinor(-10.5), -11);
  assert.equal(previewApplyRate(4_900_000, 2000), 980_000);

  const uneven = previewAllocate(100, [1, 1, 1]);
  assert.equal(uneven.reduce((sum, value) => sum + value, 0), 100);
  assert.deepEqual(uneven, [34, 33, 33]);

  const empty = previewAllocate(500, [0, 0]);
  assert.deepEqual(empty, [0, 0]);
});

test("FUNDING: split sums to the benefit and rejects non-100% ratios", () => {
  const split = { platformBps: 6000, sellerBps: 4000, partnerBps: 0 };
  assert.equal(previewFundingIsValid(split), true);
  const funded = previewSplitFunding(1_000_001, split);
  assert.equal(funded.platformMinor + funded.sellerMinor + funded.partnerMinor, 1_000_001);

  assert.equal(previewFundingIsValid({ platformBps: 5000, sellerBps: 4000, partnerBps: 0 }), false);
  assert.equal(previewFundingIsValid({ platformBps: 12000, sellerBps: 0, partnerBps: 0 }), false);
  assert.equal(previewFundingIsValid({ platformBps: 10000, sellerBps: 0, partnerBps: 0 }), true);
  assert.equal(PREVIEW_FUNDING_FULL_BPS, 10000);
});

test("REWARD: capped percentage stops at the cap and allocates over target lines", () => {
  const cart = previewCart("cart-single");
  const campaign = campaignById("campaign-offer-20");
  const outcome = previewComputeReward(rewardById(campaign, "r-1"), {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  });
  assert.equal(outcome.benefitMinor, 980_000);
  assert.equal(outcome.affectsPayable, true);
  assert.equal(outcome.lineAllocations.reduce((sum, row) => sum + row.amountMinor, 0), outcome.benefitMinor);

  // با سقف کوچک‌تر، مزیت روی سقف متوقف می‌شود و همان شاهد ثبت می‌شود.
  const capped = { ...rewardById(campaign, "r-1"), capMinor: 500_000 } as PreviewReward;
  const cappedOutcome = previewComputeReward(capped, {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  });
  assert.equal(cappedOutcome.benefitMinor, 500_000);
  assert.ok(cappedOutcome.evidence.includes("cap-applied"));
  assert.equal(cappedOutcome.funding.platformMinor, 500_000);
});

test("REWARD: spend tiers pick the highest matching tier and gift lines stay non-payable", () => {
  const cart = previewCart("cart-basket");
  const tierCampaign = campaignById("campaign-spend-tier");
  const context = {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  };
  const tierOutcome = previewComputeReward(rewardById(tierCampaign, "r-1"), context);
  // ۸٪ از ۱۳٫۸ میلیون = ۱٫۱۰۴ میلیون (پلهٔ دوم، نه جمع دو پله).
  assert.equal(previewCartSubtotal(cart), 13_800_000);
  assert.equal(tierOutcome.benefitMinor, 1_104_000);
  assert.ok(tierOutcome.evidence.includes("tier:t-2"));

  const flash = campaignById("campaign-flash-bogo");
  const gift = previewComputeReward(rewardById(flash, "r-1"), context);
  assert.equal(gift.kind, "gift-line");
  assert.equal(gift.affectsPayable, false);
  assert.ok(gift.evidence.includes("gift-line"));
});

test("REWARD: shipping free benefit equals the cart shipping cost only for targeted methods", () => {
  const cart = previewCart("cart-single");
  const campaign = campaignById("campaign-free-shipping");
  const reward = rewardById(campaign, "r-1");
  const outcome = previewComputeReward(reward, {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  });
  assert.equal(outcome.benefitMinor, cart.shippingCostMinor);
});

/* ————————————————————— شبیه‌سازی ————————————————————— */

test("SIM: cart-basket fires stacked campaigns and rejects with explicit reasons", () => {
  const cart = previewCart("cart-basket");
  const result = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: null });

  assert.ok(previewSimulationIsConsistent(result));
  assert.equal(result.order.subtotalMinor, previewCartSubtotal(cart));
  assert.equal(result.fired.length, 3, "offer-20, digital-10 and spend-tier must fire");
  const reasons = result.rejected.map((row) => row.reason);
  assert.ok(reasons.includes("exclusive-lost"), "free shipping loses the cart-level group");
  assert.ok(reasons.includes("condition-not-met"), "seller-scoped digital campaign does not match");
  assert.ok(reasons.includes("not-active"), "scheduled/draft/expired campaigns are rejected");
  assert.equal(result.fired.length + result.rejected.length, PREVIEW_CAMPAIGNS.length);

  const spend = result.fired.find((row) => row.campaignId === "campaign-spend-tier");
  assert.ok(spend);
  assert.equal(spend.funding.platformMinor + spend.funding.sellerMinor + spend.funding.partnerMinor, spend.benefitMinor);
});

test("SIM: coupon + nearly exhausted budget trims the benefit and says so", () => {
  const cart = previewCart("cart-basket");
  const result = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: "TOOBA15" });
  const coupon = result.fired.find((row) => row.campaignId === "campaign-coupon-15");
  assert.ok(coupon, "coupon campaign must fire once the code is present");
  // سقف بودجه فقط ۱۰۰٬۰۰۰ ریال باقی گذاشته است.
  assert.equal(coupon.benefitMinor, 100_000);
  assert.ok(coupon.evidence.includes("budget-partial"));
  assert.ok(previewSimulationIsConsistent(result));
});

test("SIM: an exact tie inside an exclusive group fails closed for both candidates", () => {
  const cart = previewCart("cart-b2b");
  const result = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: null });
  const closed = result.rejected.filter((row) => row.reason === "conflict-fail-closed").map((row) => row.campaignId);
  assert.deepEqual(closed.sort(), ["campaign-free-shipping", "campaign-spend-tier"]);
  // در تساوی، هیچ‌کدام اعمال نمی‌شود؛ کمپین‌های دیگر هم شرط یا وضعیت را پاس نمی‌کنند.
  assert.equal(result.fired.length, 0);
  assert.equal(result.order.payableMinor, result.order.subtotalMinor + result.order.shippingBaseMinor);
  assert.ok(previewSimulationIsConsistent(result));
});

test("SIM: exhausted and capped campaigns are rejected before any money moves", () => {
  const cart = previewCart("cart-single");
  const capped = previewCloneCampaign(campaignById("campaign-offer-20"));
  capped.limits.totalRedemptionsCap = 10;
  capped.limits.usedTotal = 10;
  const result = previewSimulate({ campaigns: [capped], cart, couponCode: null });
  assert.deepEqual(result.rejected.map((row) => row.reason), ["total-limit"]);
  assert.equal(result.fired.length, 0);
  assert.ok(previewSimulationIsConsistent(result));

  const outOfWindow = previewCloneCampaign(campaignById("campaign-spend-tier"));
  outOfWindow.validTo = "2026-01-01T00:00:00Z";
  const stale = previewSimulate({ campaigns: [outOfWindow], cart: previewCart("cart-basket"), couponCode: null });
  assert.deepEqual(stale.rejected.map((row) => row.reason), ["outside-validity"]);
});

test("SIM: identical inputs produce an identical reward set (determinism)", () => {
  const cart = previewCart("cart-basket");
  const first = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: "TOOBA15" });
  const second = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: "TOOBA15" });
  assert.deepEqual(first, second);
});

/* ————————————— FD10 — نُه سودِ مالک ————————————— */

test("BENEFIT/FD10: exactly nine owner benefit families, and every reward kind maps deliberately", () => {
  assert.equal(PREVIEW_BENEFIT_FAMILIES.length, 9);
  assert.equal(new Set(PREVIEW_BENEFIT_FAMILIES).size, 9);

  const mapped = PREVIEW_REWARD_KINDS.map((kind) => previewBenefitFamily(kind));
  // هیچ نوعی بی‌تصمیم نمی‌ماند: یا خانواده دارد یا صریحاً «سود نیست».
  assert.equal(mapped.some((family) => family === undefined), false);
  // ارجاع سود نیست و نباید در P1 به‌عنوان سود ارائه شود.
  assert.equal(previewBenefitFamily("referral"), null);
  // هر نُه خانواده دست‌کم یک نوع پاداش دارد.
  const used = new Set(mapped.filter((family) => family !== null));
  for (const family of PREVIEW_BENEFIT_FAMILIES) {
    assert.equal(used.has(family) || family === "gift-choice", true, `family ${family} unmapped`);
  }
});

/* ————————————— FD12 — حساب تأمین روی مثال مستقل ————————————— */

test("MONEY/FD12: 3,500,000 IRR at 20% is 700,000 and the 75/25 split is exact", () => {
  const base = 3_500_000;
  const benefit = previewApplyRate(base, 2000);
  assert.equal(benefit, 700_000);

  const split = previewSplitFunding(benefit, { platformBps: 7500, sellerBps: 2500, partnerBps: 0 });
  assert.equal(split.platformMinor, 525_000);
  assert.equal(split.sellerMinor, 175_000);
  assert.equal(split.partnerMinor, 0);
  // هیچ ریالی گم یا اختراع نمی‌شود.
  assert.equal(split.platformMinor + split.sellerMinor + split.partnerMinor, benefit);
  // پرداختی پس از تخفیف.
  assert.equal(base - benefit, 2_800_000);
});

/* ————————————— FD10 — شکل هدیه، مقادیر تکراری، تأمین هر سود ————————————— */

test("BENEFIT/FD10: same/different/pack/choice gifts are distinct and all nine families are represented", () => {
  const expectedModes: Record<string, string> = { P08: "same", P09: "different", P10: "pack", P11: "choice" };
  for (const [patternId, mode] of Object.entries(expectedModes)) {
    const seed = previewTemplateSeed(patternId, `g-${patternId}`);
    assert.ok(seed, patternId);
    assert.equal(previewGiftMode(seed.rewards[0]!), mode, patternId);
  }
  assert.equal(previewRewardBenefit(previewTemplateSeed("P08", "b1")!.rewards[0]!), "gift-product");
  assert.equal(previewRewardBenefit(previewTemplateSeed("P10", "b2")!.rewards[0]!), "gift-bundle");
  assert.equal(previewRewardBenefit(previewTemplateSeed("P11", "b3")!.rewards[0]!), "gift-choice");

  const represented = new Set<string>();
  for (const config of Object.values(PREVIEW_TEMPLATE_CONFIGS)) {
    for (const reward of config.rewards) {
      const family = previewRewardBenefit(reward);
      if (family) represented.add(family);
    }
  }
  for (const family of PREVIEW_BENEFIT_FAMILIES) {
    assert.ok(represented.has(family), `benefit family ${family} must have a real representative`);
  }
});

test("BENEFIT/FD10: duplicate actual values fire twice and each benefit keeps its own funding", () => {
  const campaign = previewCloneCampaign(campaignById("campaign-offer-20"));
  campaign.rewards = [
    fixedReward("r-a", 100_000, { kind: "offer", ids: ["offer-1"] }, PREVIEW_FULL_PLATFORM_FUNDING),
    fixedReward("r-b", 100_000, { kind: "offer", ids: ["offer-1"] }, PREVIEW_FULL_SELLER_FUNDING),
  ];
  const result = previewSimulate({ campaigns: [campaign], cart: previewCart("cart-single"), couponCode: null });
  assert.equal(result.fired.length, 2);
  assert.equal(result.funding.benefitMinor, 200_000);
  assert.equal(result.funding.platformMinor, 100_000);
  assert.equal(result.funding.sellerMinor, 100_000);
  assert.ok(previewSimulationIsConsistent(result));
});

test("BENEFIT/FD10: invalid choice count or empty pack never fabricates a gift", () => {
  const choice = previewTemplateSeed("P11", "bad-choice")!.rewards[0] as Extract<PreviewReward, { kind: "gift-line" }>;
  const badChoice = previewComputeReward({ ...choice, chooseCount: 9 }, rewardContext("cart-basket"));
  assert.equal(badChoice.benefitMinor, 0);
  assert.ok(badChoice.evidence.includes("invalid-choice-count"));

  const pack = previewTemplateSeed("P10", "bad-pack")!.rewards[0] as Extract<PreviewReward, { kind: "gift-line" }>;
  const emptyPack = previewComputeReward({ ...pack, components: [] }, rewardContext("cart-b2b"));
  assert.equal(emptyPack.benefitMinor, 0);
  assert.ok(emptyPack.evidence.includes("empty-gift-pack"));

  const zeroQty = previewComputeReward({ ...choice, chooseCount: 1, giftQty: 0 }, rewardContext("cart-basket"));
  assert.equal(zeroQty.benefitMinor, 0);
});

/* ————————————— FD12 — حالت تأمین و دروازهٔ شریک ————————————— */

test("FUNDING/FD12: mode distinguishes single payer from shared and gates partner without inventing policy", () => {
  assert.equal(previewFundingMode(PREVIEW_FULL_PLATFORM_FUNDING), "platform");
  assert.equal(previewFundingMode(PREVIEW_FULL_SELLER_FUNDING), "seller");
  assert.equal(previewFundingMode(PREVIEW_SHARED_FUNDING), "shared");
  assert.equal(previewFundingMode({ platformBps: 0, sellerBps: 0, partnerBps: 10000 }), "partner");
  assert.equal(previewFundingMode({ platformBps: 5000, sellerBps: 4000, partnerBps: 0 }), "invalid");
  assert.equal(previewFundingRequiresAllocation(PREVIEW_SHARED_FUNDING), true);
  assert.equal(previewFundingRequiresAllocation(PREVIEW_FULL_PLATFORM_FUNDING), false);
  assert.deepEqual(previewFundingPolicyGates(PREVIEW_FULL_PLATFORM_FUNDING), []);
  assert.deepEqual(previewFundingPolicyGates({ platformBps: 0, sellerBps: 5000, partnerBps: 5000 }), ["partner-agreement-required"]);
});

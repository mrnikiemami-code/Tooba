/** TOOBA-PROMOTION-P0 — تست پله‌ها، کران‌ها، تکرار و کپی. */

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

/* ————————————— FD11 — کران پله، چند پاداش، تجمعی ————————————— */

test("TIER/FD11: [from,to) excludes the upper bound and includeMax admits it", () => {
  const tier = previewNewTierRow("t", 30, null);
  tier.maxQuantity = 40;
  assert.equal(previewTierContains(tier, "quantity", 29), false);
  assert.equal(previewTierContains(tier, "quantity", 30), true);
  assert.equal(previewTierContains(tier, "quantity", 39), true);
  assert.equal(previewTierContains(tier, "quantity", 40), false);
  tier.includeMax = true;
  assert.equal(previewTierContains(tier, "quantity", 40), true);
  assert.equal(previewTierContains(tier, "quantity", 41), false);
});

test("TIER/FD11: multiple benefits in one tier sum their money", () => {
  const tier = previewNewTierRow("t", null, 0);
  tier.benefits = [
    { kind: "percentage", percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null },
    { kind: "fixed", percentageBps: null, amountMinor: 50_000, giftOfferId: null, giftQty: null },
    { kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "offer-2", giftQty: 1 },
  ];
  assert.equal(previewTierMoneyMinor(tier, 10_000_000), 550_000);
});

test("TIER/FD11: marginal applies each tier only to its own span", () => {
  const t1 = previewNewTierRow("t1", null, 0);
  t1.maxSubtotalMinor = 1_000_000;
  t1.includeMax = true;
  t1.benefits = [{ kind: "percentage", percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null }];
  const t2 = previewNewTierRow("t2", null, 1_000_000);
  t2.benefits = [{ kind: "percentage", percentageBps: 1000, amountMinor: null, giftOfferId: null, giftQty: null }];

  assert.equal(previewMarginalMoneyMinor([t1, t2], "subtotal", 2_000_000, 0), 150_000);
  assert.equal(previewTierMoneyMinor(t2, 2_000_000), 200_000);
});

test("TIER/FD11: overlapping tiers on the same basis are detected", () => {
  const a = previewNewTierRow("a", 0, null);
  a.maxQuantity = 10;
  const b = previewNewTierRow("b", 5, null);
  const c = previewNewTierRow("c", 10, null);
  assert.equal(previewTierOverlaps(a, b, "quantity"), true);
  assert.equal(previewTierOverlaps(a, c, "quantity"), false);
});

/* ————————————— FD11 — کران پایین، اعشاری، تکرار و کپی ————————————— */

test("TIER/FD11: lower bound inclusion is explicit and overlap respects both endpoints", () => {
  const exclusiveMin = previewNewTierRow("t", 10, null);
  exclusiveMin.includeMin = false;
  exclusiveMin.maxQuantity = 20;
  exclusiveMin.includeMax = true;
  assert.equal(previewTierContains(exclusiveMin, "quantity", 10), false);
  assert.equal(previewTierContains(exclusiveMin, "quantity", 10.0001), true);
  assert.equal(previewTierContains(exclusiveMin, "quantity", 20), true);

  const a = previewNewTierRow("a", 0, null);
  a.maxQuantity = 10; // [0,10)
  const c = previewNewTierRow("c", 10, null); // [10,∞)
  assert.equal(previewTierOverlaps(a, c, "quantity"), false);
  const d = previewNewTierRow("d", 0, null);
  d.maxQuantity = 10;
  d.includeMax = true; // [0,10]
  assert.equal(previewTierOverlaps(d, c, "quantity"), true);
});

test("TIER/FD11: decimal quantity and spend marginal use continuous spans with no duplicate unit", () => {
  const quantityTiers: PreviewTierRow[] = [
    { id: "q1", minQuantity: 0, maxQuantity: 0.5, minSubtotalMinor: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 1000, fixedAmountMinor: null },
    { id: "q2", minQuantity: 0.5, maxQuantity: 1, minSubtotalMinor: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 2000, fixedAmountMinor: null },
  ];
  assert.equal(previewMarginalMoneyMinor(quantityTiers, "quantity", 0.75, 100_000), 10_000);

  const spendTiers: PreviewTierRow[] = [
    { id: "s1", minQuantity: null, minSubtotalMinor: 0, maxQuantity: null, maxSubtotalMinor: 500_000, includeMax: false, percentageBps: 1000, fixedAmountMinor: null },
    { id: "s2", minQuantity: null, minSubtotalMinor: 500_000, maxQuantity: null, maxSubtotalMinor: 1_000_000, includeMax: false, percentageBps: 2000, fixedAmountMinor: null },
  ];
  assert.equal(previewMarginalMoneyMinor(spendTiers, "subtotal", 750_000, 0), 100_000);
});

test("TIER/FD11: repeat multiplier respects cap, decimal quantity and invalid interval", () => {
  assert.equal(previewRepeatMultiplier(3, null, 15), 5);
  assert.equal(previewRepeatMultiplier(3, 2, 15), 2);
  assert.equal(previewRepeatMultiplier(2.5, 3, 7.5), 3);
  assert.equal(previewRepeatMultiplier(0, 3, 7.5), 1);
  assert.equal(previewRepeatMultiplier(3, 3, 2), 0);
});

test("TIER/FD11: cloning preserves bounds, multiple benefits, repeat and per-benefit funding", () => {
  const tier = previewNewTierRow("t", 10, null);
  tier.maxQuantity = 20;
  tier.includeMax = true;
  tier.includeMin = false;
  tier.repeatEvery = 5;
  tier.repeatCap = 2;
  tier.benefits = [
    { kind: "percentage", percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null, funding: PREVIEW_SHARED_FUNDING },
    { kind: "gift-choice", percentageBps: null, amountMinor: null, giftOfferId: null, giftQty: 1, choices: ["offer-2", "offer-4"] },
  ];
  const clone = previewCloneTier(tier, "clone");
  assert.equal(clone.maxQuantity, 20);
  assert.equal(clone.includeMax, true);
  assert.equal(clone.includeMin, false);
  assert.equal(clone.repeatEvery, 5);
  assert.equal(clone.repeatCap, 2);
  assert.deepEqual(clone.benefits?.[0]?.funding, PREVIEW_SHARED_FUNDING);
  assert.deepEqual(clone.benefits?.[1]?.choices, ["offer-2", "offer-4"]);
  clone.benefits![1]!.choices!.push("offer-3");
  assert.deepEqual(tier.benefits![1]!.choices, ["offer-2", "offer-4"]);
});

test("TIER/FD11: canonical 100,000/unit boundary discounts and pack counts", () => {
  const tiers: PreviewTierRow[] = [
    { id: "t1", minQuantity: 10, maxQuantity: 29, minSubtotalMinor: null, maxSubtotalMinor: null, includeMax: true, percentageBps: 500, fixedAmountMinor: null },
    {
      id: "t2",
      minQuantity: 30,
      maxQuantity: 40,
      minSubtotalMinor: null,
      maxSubtotalMinor: null,
      includeMax: true,
      percentageBps: 2000,
      fixedAmountMinor: null,
      benefits: [
        { kind: "percentage", percentageBps: 2000, amountMinor: null, giftOfferId: null, giftQty: null },
        { kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "offer-4", giftQty: 1 },
      ],
    },
    {
      id: "t3",
      minQuantity: 41,
      maxQuantity: null,
      minSubtotalMinor: null,
      maxSubtotalMinor: null,
      includeMax: false,
      percentageBps: 2500,
      fixedAmountMinor: null,
      benefits: [
        { kind: "percentage", percentageBps: 2500, amountMinor: null, giftOfferId: null, giftQty: null },
        { kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "offer-4", giftQty: 2 },
      ],
    },
  ];
  const expected: Array<[number, number]> = [[29, 145_000], [30, 600_000], [35, 700_000], [40, 800_000], [41, 1_025_000]];
  for (const [quantity, amount] of expected) {
    const tier = previewTierForQuantity(tiers, quantity);
    assert.ok(tier, `tier for ${quantity}`);
    assert.equal(previewTierMoneyMinor(tier, quantity * 100_000), amount, `qty ${quantity}`);
    const pack = previewTierBenefits(tier).find((benefit) => benefit.kind === "gift-pack");
    if (quantity >= 41) assert.equal(pack?.giftQty, 2);
    else if (quantity >= 30) assert.equal(pack?.giftQty, 1);
    else assert.equal(pack, undefined);
  }
  assert.equal(previewTierOverlaps(tiers[0]!, { ...tiers[1]!, minQuantity: 29 }, "quantity"), true);
});

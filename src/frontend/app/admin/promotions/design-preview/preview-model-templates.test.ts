/** TOOBA-PROMOTION-P0 — تست قالب‌های ۳۵گانه و fixture. */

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

/* ————————————————————— الگوها و fixture ————————————————————— */

test("TEMPLATES: all 35 pattern ids are present, unique and carry a start config", () => {
  assert.equal(PREVIEW_PATTERNS.length, 35);
  assert.equal(new Set(PREVIEW_PATTERNS.map((pattern) => pattern.id)).size, 35);
  for (let index = 1; index <= 35; index += 1) {
    const id = `P${String(index).padStart(2, "0")}`;
    const pattern = PREVIEW_PATTERNS.find((row) => row.id === id);
    assert.ok(pattern, `${id} must be in the catalog`);
    assert.ok(pattern.titles["lang-fa"]?.trim() && pattern.titles["lang-en"]?.trim(), `${id} needs both titles`);
    const config = PREVIEW_TEMPLATE_CONFIGS[id];
    assert.ok(config, `${id} needs a starting configuration`);
    assert.ok(config.rewards.length >= 1, `${id} needs at least one reward`);
    assert.deepEqual(previewTreeIssues(config.condition), [], `${id} condition must be publishable`);
    for (const reward of config.rewards) assert.ok(previewFundingIsValid(reward.funding), `${id} funding must sum to 100%`);
  }
});

test("TEMPLATES: seeding a campaign keeps the pattern id and isolates it from the fixture", () => {
  const seeded = previewTemplateSeed("P32", "campaign-from-template");
  assert.ok(seeded);
  assert.equal(seeded.patternId, "P32");
  assert.equal(seeded.status, "draft");
  (seeded.names as Record<string, string>)["lang-fa"] = "changed";
  assert.notEqual(PREVIEW_PATTERNS.find((row) => row.id === "P32")!.titles["lang-fa"], "changed");
});

test("FIXTURES: carts and campaigns reference real offers and patterns", () => {
  const offerIds = new Set(PREVIEW_OFFERS.map((offer) => offer.id));
  for (const cart of PREVIEW_CARTS) {
    assert.ok(cart.lines.length > 0);
    for (const line of cart.lines) {
      assert.ok(offerIds.has(line.offerId), `${cart.id}/${line.id} must point at a fixture offer`);
      assert.ok(line.quantity > 0 && line.unitPriceMinor > 0);
    }
    assert.equal(previewCartSubtotal(cart), cart.lines.reduce((sum, line) => sum + previewLineTotal(line), 0));
  }
  for (const campaign of PREVIEW_CAMPAIGNS) {
    assert.ok(PREVIEW_PATTERNS.some((pattern) => pattern.id === campaign.patternId), `${campaign.id} pattern`);
    assert.deepEqual(previewTreeIssues(campaign.condition), [], `${campaign.id} condition`);
    for (const reward of campaign.rewards) assert.ok(previewFundingIsValid(reward.funding), `${campaign.id} funding`);
  }
});

test("FIXTURES: every selectable value has a localized label in both languages", () => {
  for (const [field, options] of Object.entries(PREVIEW_FIELD_OPTIONS)) {
    assert.ok(options && options.length > 0, `${field} needs options`);
    for (const option of options) {
      assert.ok(option.labels["lang-fa"]?.trim(), `${field}/${option.id} needs fa`);
      assert.ok(option.labels["lang-en"]?.trim(), `${field}/${option.id} needs en`);
    }
  }
});

/* ————————————— FD15 — ۳۵ الگوی کانونی ————————————— */

const PATTERN_POSITIVE: Record<string, { cart: string; coupon?: string | null; now?: string }> = {
  P01: { cart: "cart-single" },
  P02: { cart: "cart-single" },
  P03: { cart: "cart-b2b" },
  P04: { cart: "cart-basket" },
  P05: { cart: "cart-b2b" },
  P06: { cart: "cart-basket" },
  P07: { cart: "cart-basket" },
  P08: { cart: "cart-b2b" },
  P09: { cart: "cart-b2b" },
  P10: { cart: "cart-b2b" },
  P11: { cart: "cart-basket" },
  P12: { cart: "cart-b2b" },
  P13: { cart: "cart-basket" },
  P14: { cart: "cart-basket" },
  P15: { cart: "cart-basket" },
  P16: { cart: "cart-basket" },
  P17: { cart: "cart-single" },
  P18: { cart: "cart-basket" },
  P19: { cart: "cart-b2b" },
  P21: { cart: "cart-basket" },
  P22: { cart: "cart-single" },
  P23: { cart: "cart-basket", coupon: "TOOBA15" },
  P24: { cart: "cart-basket" },
  P25: { cart: "cart-basket" },
  P26: { cart: "cart-basket" },
  P27: { cart: "cart-single" },
  P28: { cart: "cart-single" },
  P29: { cart: "cart-basket" },
  P31: { cart: "cart-b2b" },
  P35: { cart: "cart-basket" },
};

const PATTERN_NEGATIVE: Record<string, { cart: string; coupon?: string | null; now?: string; usedTotal?: number }> = {
  P01: { cart: "cart-b2b" },
  P02: { cart: "cart-b2b" },
  P03: { cart: "cart-single" },
  P04: { cart: "cart-single" },
  P05: { cart: "cart-single" },
  P06: { cart: "cart-single" },
  P07: { cart: "cart-single" },
  P08: { cart: "cart-single" },
  P09: { cart: "cart-basket" },
  P10: { cart: "cart-single" },
  P11: { cart: "cart-single" },
  P12: { cart: "cart-single" },
  P13: { cart: "cart-single" },
  P14: { cart: "cart-single" },
  P15: { cart: "cart-single" },
  P16: { cart: "cart-single" },
  P17: { cart: "cart-basket" },
  P18: { cart: "cart-single" },
  P19: { cart: "cart-single" },
  P21: { cart: "cart-single" },
  P22: { cart: "cart-b2b" },
  P23: { cart: "cart-basket", coupon: null },
  P24: { cart: "cart-single" },
  P25: { cart: "cart-b2b" },
  P26: { cart: "cart-basket", now: "2027-01-15T00:00:00Z" },
  P27: { cart: "cart-single", usedTotal: 300 },
  P28: { cart: "cart-foreign" },
  P29: { cart: "cart-single" },
  P31: { cart: "cart-single" },
  P35: { cart: "cart-single" },
};

const PATTERN_BENEFIT: Record<string, number> = {
  P01: 490_000,
  P02: 100_000,
  P03: 500_000,
  P04: 690_000,
  P05: 1_500_000,
  P06: 1_104_000,
  P07: 780_000,
  P08: 2_400_000,
  P09: 3_200_000,
  P10: 2_700_000,
  P11: 400_000,
  P12: 200_000,
  P13: 200_000,
  P14: 1_000_000,
  P15: 400_000,
  P16: 1_600_000,
  P17: 300_000,
  P18: 1_000_000,
  P19: 1_200_000,
  P21: 690_000,
  P22: 490_000,
  P23: 1_000_000,
  P24: 450_000,
  P25: 225_000,
  P26: 1_380_000,
  P27: 980_000,
  P28: 245_000,
  P29: 690_000,
  P31: 1_500_000,
  P35: 1_080_000,
};

test("TEMPLATES/FD15: every canonical pattern has exact positive/negative semantics or an explicit gate", () => {
  for (let index = 1; index <= 35; index += 1) {
    const id = `P${String(index).padStart(2, "0")}`;
    const seed = previewTemplateSeed(id, `tpl-${id}`);
    assert.ok(seed, `${id} must seed a draft`);
    assert.deepEqual(previewTreeIssues(seed.condition), [], `${id} condition must be publishable`);
    assert.ok(seed.rewards.length >= 1, `${id} must carry a reward`);

    const dependency = previewPatternDependency(id);
    if (dependency) {
      assert.ok(PREVIEW_PATTERN_DEPENDENCIES[id]);
      assert.ok(dependency.labels["lang-fa"]?.trim() && dependency.labels["lang-en"]?.trim());
      continue;
    }

    const positive = PATTERN_POSITIVE[id];
    const negative = PATTERN_NEGATIVE[id];
    assert.ok(positive && negative, `${id} needs frozen scenarios`);
    const active: PreviewCampaign = { ...seed, status: "active" };
    const positiveResult = previewSimulate({
      campaigns: [active],
      cart: previewCart(positive.cart),
      couponCode: positive.coupon ?? null,
      nowIso: positive.now,
    });
    assert.ok(previewSimulationIsConsistent(positiveResult), `${id} simulation must be consistent`);
    assert.equal(
      positiveResult.fired.reduce((sum, row) => sum + row.benefitMinor, 0),
      PATTERN_BENEFIT[id],
      `${id} positive benefit`,
    );

    let negativeCampaign: PreviewCampaign = { ...seed, status: "active" };
    if (negative.usedTotal !== undefined) {
      negativeCampaign = { ...negativeCampaign, limits: { ...negativeCampaign.limits, usedTotal: negative.usedTotal } };
    }
    const negativeResult = previewSimulate({
      campaigns: [negativeCampaign],
      cart: previewCart(negative.cart),
      couponCode: negative.coupon ?? null,
      nowIso: negative.now,
    });
    assert.equal(
      negativeResult.fired.reduce((sum, row) => sum + row.benefitMinor, 0),
      0,
      `${id} negative carries no benefit`,
    );
  }
});

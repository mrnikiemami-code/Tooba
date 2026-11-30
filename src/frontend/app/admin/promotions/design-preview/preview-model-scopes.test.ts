/** TOOBA-PROMOTION-P0 — تست انتخاب خط، دامنه و مقیاس. */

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

/* ————————————— FD13 — انتخاب خط با استثنا و شرط ————————————— */

test("SELECT/FD13: exclusions win over the include list", () => {
  const cart = previewCart("cart-basket");
  const first = cart.lines[0]!;
  const all = previewSelectLines({ kind: "all" }, cart.lines);
  const excluded = previewSelectLines({ kind: "all", excludeIds: [first.offerId] }, cart.lines);
  assert.equal(all.length, cart.lines.length);
  assert.equal(excluded.length, cart.lines.length - 1);
  assert.equal(excluded.some((line) => line.offerId === first.offerId), false);
});

test("SELECT/FD13: a condition target reuses the rule engine per line", () => {
  const cart = previewCart("cart-basket");
  const target = cart.lines[0]!.categoryId;
  const pred = previewNewPredicate("categoryId", "p");
  pred.value = { kind: "set", values: [target] };
  const chosen = previewSelectLines(
    { kind: "condition", tree: { kind: "group", id: "g", operator: "all", children: [pred] } },
    cart.lines,
  );
  assert.ok(chosen.length >= 1);
  assert.equal(chosen.every((line) => line.categoryId === target), true);
  assert.equal(chosen.length < cart.lines.length, true);
});

/* ————————————— FD08 — دامنهٔ شرط/سود، پویا/منجمد ————————————— */

test("SCOPE/FD08: qualifying and benefit scopes are independent with all/filter/direct and dynamic/frozen", () => {
  const cart = previewCart("cart-basket");
  const filter = previewScopeFromSelector({
    kind: "condition",
    tree: previewNewGroup("sg", "all", [setPredicate("sp", "categoryId", ["cat-books"])]),
  });
  assert.equal(previewScopeModeOf(filter.selector), "filter");
  assert.equal(previewScopeIsDynamic(filter.selector), true);
  const filtered = previewScopeLines(filter, cart.lines);
  assert.equal(filtered.length, 1);
  assert.equal(filtered[0]!.categoryId, "cat-books");

  const direct = previewScopeFromSelector({ kind: "offer", ids: ["offer-1", "offer-2"] }, ["offer-2"]);
  assert.equal(previewScopeModeOf(direct.selector), "direct");
  assert.equal(previewScopeIsDynamic(direct.selector), false);
  assert.deepEqual(previewScopeLines(direct, cart.lines).map((line) => line.offerId), ["offer-1"]);

  const all = previewScopeFromSelector({ kind: "all" }, ["offer-1"]);
  assert.equal(previewScopeModeOf(all.selector), "all");
  assert.equal(previewScopeIsDynamic(all.selector), true);
  assert.equal(previewScopeLines(all, cart.lines).length, cart.lines.length - 1);

  const campaign = previewCloneCampaign(campaignById("campaign-offer-20"));
  campaign.qualifyingScope = filter;
  campaign.benefitScope = direct;
  const scopes = previewCampaignScopes(campaign);
  assert.equal(scopes.qualifying?.mode, "filter");
  assert.equal(scopes.benefit?.mode, "direct");
  assert.equal(previewCampaignScopes(campaignById("campaign-offer-20")).qualifying, null);
});

/* ————————————— FD05 — انتخاب‌گر محدود و قلاب مقیاس ————————————— */

test("SCALE/FD05: bounded choice page caps results and reports a logical total without materializing", () => {
  const page = previewOfferChoicePage("", 0, 999);
  assert.equal(page.limit, PREVIEW_SCALE.maxChoiceLimit);
  assert.ok(page.items.length <= PREVIEW_OFFERS.length);
  assert.equal(page.totalLogical, PREVIEW_SCALE.distinctProducts);
  assert.equal(page.truncated, true);

  const shoe = previewOfferChoicePage("shoe", 0, 2);
  assert.equal(shoe.items.length, 1);
  assert.equal(shoe.items[0]!.id, "offer-1");

  const generic = previewBoundedChoicePage([1, 2, 3, 4, 5], 1, 2, PREVIEW_SCALE.campaignTargets);
  assert.deepEqual(generic.items, [2, 3]);
  assert.equal(generic.totalLogical, PREVIEW_SCALE.campaignTargets);
  assert.equal(generic.truncated, true);

  const searched = previewSearchChoicePage(PREVIEW_OFFERS, "", 0, 3);
  assert.ok(searched.items.length <= 3);
});

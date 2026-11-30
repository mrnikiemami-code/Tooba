/** TOOBA-PROMOTION-P0 — تست شرط‌ها، درخت و قوانین. */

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

/* ————————————————————— درخت شرط ————————————————————— */

test("TREE: add, nest, unwrap and remove keep a single typed root", () => {
  const root = previewNewGroup("g-root", "all", [previewNewPredicate("offerId", "p-1")]);
  const nested = previewAddChild(root, "g-root", previewNewGroup("g-2", "any"));
  assert.equal(previewTreeStats(nested).groupCount, 2);

  const wrapped = previewWrapNode(nested, "p-1", "not", "g-not");
  const notGroup = previewFindNode(wrapped, "g-not");
  assert.ok(notGroup && notGroup.kind === "group");
  assert.equal(notGroup.operator, "not");
  assert.equal(notGroup.children.length, 1);

  const unwrapped = previewUnwrapNode(wrapped, "g-not");
  assert.equal(previewFindNode(unwrapped, "g-not"), null);
  assert.ok(previewFindNode(unwrapped, "p-1"));

  const removed = previewRemoveNode(unwrapped, "p-1");
  assert.equal(previewFindNode(removed, "p-1"), null);
  // ریشه هرگز حذف نمی‌شود.
  assert.equal(previewRemoveNode(removed, "g-root").id, "g-root");
});

test("TREE: empty group, NOT arity, depth and node limits are reported as codes", () => {
  const empty = previewNewGroup("g-empty", "all", []);
  assert.deepEqual(previewTreeIssues(empty).map((issue) => issue.code), ["empty-group"]);

  const notTwo = previewNewGroup("g-not", "not", [
    previewNewPredicate("offerId", "a"),
    previewNewPredicate("brandId", "b"),
  ]);
  assert.ok(previewTreeIssues(notTwo).some((issue) => issue.code === "not-arity"));

  let deep: PreviewConditionNode = previewNewPredicate("offerId", "leaf");
  for (let index = 0; index < PREVIEW_TREE_MAX_DEPTH; index += 1) {
    deep = previewNewGroup(`g-${index}`, "all", [deep]);
  }
  assert.ok(previewTreeIssues(deep).some((issue) => issue.code === "depth-exceeded"));
});

test("TREE: evaluation is All / Any / Not over the same facts", () => {
  const cart = previewCart("cart-single");
  const facts = previewCartFacts(cart, null);
  const offer = previewNewPredicate("offerId", "p-offer");
  offer.value = { kind: "set", values: ["offer-1"] };
  const brand = previewNewPredicate("brandId", "p-brand");
  brand.value = { kind: "set", values: ["brand-z"] };

  assert.equal(previewEvaluatePredicate(offer, facts), "true");
  assert.equal(previewEvaluatePredicate(brand, facts), "false");
  assert.equal(previewEvaluateTree(previewNewGroup("g", "all", [offer, brand]), facts).matched, false);
  assert.equal(previewEvaluateTree(previewNewGroup("g", "any", [offer, brand]), facts).matched, true);
  assert.equal(previewEvaluateTree(previewNewGroup("g", "not", [brand]), facts).matched, true);
  // گروه خالی هرگز به‌طور تصادفی تخفیف نمی‌دهد.
  assert.equal(previewEvaluateTree(previewNewGroup("g", "all", []), facts).matched, false);
});

test("TREE: numeric and enum predicates read the composed cart facts", () => {
  const cart = previewCart("cart-basket");
  const facts = previewCartFacts(cart, "tooba15");
  const subtotal = previewNewPredicate("cartSubtotal", "n-1");
  subtotal.value = { kind: "number", from: 10_000_000, to: null };
  assert.equal(previewEvaluatePredicate(subtotal, facts), "true");

  const between = previewNewPredicate("quantity", "n-2");
  between.operator = "between";
  between.value = { kind: "number", from: 100, to: 200 };
  assert.equal(previewEvaluatePredicate(between, facts), "false");

  const channel = previewNewPredicate("salesChannel", "e-1");
  channel.value = { kind: "enum", value: "app" };
  assert.equal(previewEvaluatePredicate(channel, facts), "true");
  assert.deepEqual(facts.couponCodes, ["TOOBA15"]);
});

/* ————————————— FD09 — نامعلوم، نقیض و دامنهٔ سطری ————————————— */

function unknownFacts(field: "lifetimeOrderCount" | "firstPurchase") {
  const facts = previewCartFacts(previewCart("cart-basket"), null);
  return { ...facts, unknownFields: [field] as never };
}

test("TREE/FD09: Not(unknown) stays unknown and never grants eligibility", () => {
  const facts = unknownFacts("lifetimeOrderCount");
  const spend = previewNewPredicate("lifetimeOrderCount", "u-orders");
  spend.value = { kind: "number", from: 0, to: null };
  assert.equal(previewEvaluatePredicate(spend, facts), "unknown");

  const negated = previewEvaluateTree(previewNewGroup("g-not", "not", [spend]), facts);
  assert.equal(negated.truth, "unknown");
  assert.equal(negated.matched, false);
});

test("TREE/FD09: All over {true,unknown} is unknown; Any over {false,unknown} is unknown", () => {
  const facts = unknownFacts("lifetimeOrderCount");
  const offer = previewNewPredicate("offerId", "p-offer");
  offer.value = { kind: "set", values: ["offer-1"] };
  const brand = previewNewPredicate("brandId", "p-brand");
  brand.value = { kind: "set", values: ["brand-z"] };
  const unknown = previewNewPredicate("lifetimeOrderCount", "p-unknown");
  unknown.value = { kind: "number", from: 0, to: null };

  assert.equal(previewEvaluateTree(previewNewGroup("g-all", "all", [offer, unknown]), facts).truth, "unknown");
  assert.equal(previewEvaluateTree(previewNewGroup("g-any", "any", [brand, unknown]), facts).truth, "unknown");
  // تصمیم قطعی هنوز ممکن است: یک false همه را رد می‌کند.
  assert.equal(previewEvaluateTree(previewNewGroup("g-all2", "all", [offer, brand, unknown]), facts).truth, "false");
  assert.equal(previewEvaluateTree(previewNewGroup("g-any2", "any", [offer, unknown]), facts).truth, "true");
});

test("TREE/FD09: line scope quantifies per line and an empty cart fails closed", () => {
  const cart = previewCart("cart-basket");
  const facts = previewCartFacts(cart, null);
  const firstLine = cart.lines[0]!;
  const lines = cart.lines.map(previewLineFactsOf);
  const withLines = { ...facts, lines };

  const cat = previewNewPredicate("categoryId", "p-cat");
  cat.value = { kind: "set", values: [firstLine.categoryId] };

  const lineAny = previewEvaluateTree(previewNewGroup("g-la", "any", [cat]), { ...withLines });
  cat.scope = "lineAny";
  const anyRes = previewEvaluateTree({ kind: "group", id: "g1", operator: "all", children: [cat] }, withLines);
  const allRes = previewEvaluateTree({ kind: "group", id: "g2", operator: "all", children: [{ ...cat, scope: "lineAll" }] }, withLines);
  const emptyRes = previewEvaluateTree({ kind: "group", id: "g3", operator: "all", children: [{ ...cat, scope: "lineAll" }] }, { ...facts, lines: [] });

  assert.ok(lineAny.evidence.length >= 1);
  assert.equal(anyRes.truth, "true");
  assert.equal(allRes.matched, false);
  assert.equal(emptyRes.truth, "false");
});

/* ————————————— FD09 — گروه‌های تودرتو، چند قانون، AST محدود ————————————— */

test("TREE/FD09: nested All/Any/Not keeps parentheses and NOT is strictly unary", () => {
  const cart = previewCart("cart-basket");
  const facts = previewCartFacts(cart, null);
  const offer1 = setPredicate("o1", "offerId", ["offer-1"]);
  const brandZ = setPredicate("bz", "brandId", ["brand-z"]);

  // All( Any(offer-1, brand-z), Not(brand-z) ) => Any=true, Not=true => true
  const tree = previewNewGroup("root", "all", [
    previewNewGroup("any", "any", [offer1, brandZ]),
    previewNewGroup("not", "not", [brandZ]),
  ]);
  const evaluated = previewEvaluateTree(tree, facts);
  assert.equal(evaluated.truth, "true");
  assert.equal(evaluated.matched, true);

  // NOT با دو فرزند نامعتبر است و هرگز درست نمی‌شود.
  const badNot = previewNewGroup("bad-not", "not", [offer1, brandZ]);
  assert.equal(previewEvaluateTree(badNot, facts).matched, false);
  assert.ok(previewTreeIssues(badNot).some((issue) => issue.code === "not-arity"));

  // ساختار واقعی حفظ می‌شود (گروه not دقیقاً یک فرزند دارد).
  const notNode = previewFindNode(tree, "not");
  assert.ok(notNode && notNode.kind === "group");
  assert.equal(notNode.operator, "not");
  assert.equal(notNode.children.length, 1);
});

test("TREE/FD09: a campaign can hold multiple rules with independent condition and rewards", () => {
  const campaign = previewCloneCampaign(campaignById("campaign-offer-20"));
  campaign.rules = [
    {
      id: "rule-offer",
      condition: previewNewGroup("ga", "all", [setPredicate("a", "offerId", ["offer-1"])]),
      rewards: [fixedReward("ra", 100_000, { kind: "offer", ids: ["offer-1"] }, PREVIEW_FULL_PLATFORM_FUNDING)],
    },
    {
      id: "rule-brand-miss",
      condition: previewNewGroup("gb", "all", [setPredicate("b", "brandId", ["brand-z"])]),
      rewards: [fixedReward("rb", 999_999, { kind: "all" }, PREVIEW_FULL_PLATFORM_FUNDING)],
    },
  ];
  assert.equal(previewCampaignRules(campaign).length, 2);
  assert.equal(previewCampaignTreeIsValid(campaign), true);
  // کمپین تک‌قانونی هنوز یک قانون مؤثر دارد.
  assert.equal(previewCampaignRules(campaignById("campaign-offer-20")).length, 1);

  const first = previewSimulate({ campaigns: [campaign], cart: previewCart("cart-single"), couponCode: null });
  assert.equal(first.fired.length, 1);
  assert.equal(first.fired[0]!.rewardId, "ra");
  assert.equal(first.fired.reduce((sum, row) => sum + row.benefitMinor, 0), 100_000);

  campaign.rules.push({
    id: "rule-brand-hit",
    condition: previewNewGroup("gc", "all", [setPredicate("c", "brandId", ["brand-a"])]),
    rewards: [fixedReward("rc", 50_000, { kind: "all" }, PREVIEW_FULL_SELLER_FUNDING)],
  });
  const both = previewSimulate({ campaigns: [campaign], cart: previewCart("cart-single"), couponCode: null });
  assert.equal(both.fired.length, 2);
  assert.equal(both.fired.reduce((sum, row) => sum + row.benefitMinor, 0), 150_000);

  // یک قانون با درخت نامعتبر، کمپین را غیرقابل‌انتشار می‌کند.
  campaign.rules.push({ id: "rule-bad", condition: previewNewGroup("empty", "all", []), rewards: [] });
  assert.equal(previewCampaignTreeIsValid(campaign), false);
});

test("TREE/FD09: node limit fails closed and a full-depth valid tree is still accepted", () => {
  const children = Array.from({ length: PREVIEW_TREE_MAX_NODES }, (_, index) => setPredicate(`p-${index}`, "offerId", ["offer-1"]));
  const tooBig = previewNewGroup("big", "all", children);
  assert.ok(previewTreeIssues(tooBig).some((issue) => issue.code === "node-limit"));

  let tree: PreviewConditionNode = setPredicate("leaf", "offerId", ["offer-1"]);
  for (let depth = 1; depth < PREVIEW_TREE_MAX_DEPTH; depth += 1) tree = previewNewGroup(`d-${depth}`, "all", [tree]);
  assert.equal(previewTreeStats(tree).depth, PREVIEW_TREE_MAX_DEPTH);
  assert.equal(previewTreeIssues(tree).some((issue) => issue.code === "depth-exceeded"), false);
});

test("TREE/FD04: a published revision snapshot is independent of later campaign edits", () => {
  const campaign = previewCloneCampaign(campaignById("campaign-offer-20"));
  const snapshot = previewRevisionSnapshot(campaign);
  const fingerprint = snapshot.fingerprint;
  campaign.rewards[0]!.id = "mutated-after-publish";
  campaign.condition = previewNewGroup("g-new", "all", [setPredicate("p-new", "offerId", ["offer-2"])]);
  assert.equal(snapshot.fingerprint, fingerprint);
  assert.equal(snapshot.rules[0]!.rewards[0]!.id, "r-1");
  assert.equal(previewRevisionSnapshot(campaign).campaignId, "campaign-offer-20");
});

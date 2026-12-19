import assert from "node:assert/strict";
import test from "node:test";
import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import {
  PREVIEW_FULL_PLATFORM_FUNDING, previewNewGroup, previewSimulate, previewSimulationIsConsistent,
  type PreviewCampaign, type PreviewReward,
} from "./preview-model.ts";
import type { PreviewCartFixture, PreviewCartLine } from "./preview-model-cart.ts";
import type { PreviewConditionNode } from "./preview-model-conditions.ts";
import {
  previewEmptyItemScope, previewEmptySelectorGroup, previewItemScopeIssues, previewItemScopeMatchesLine,
  previewItemScopeDynamicValid, previewResolveItemScope, previewSetPriceOfferEligible, previewRewardUsesItemScope,
  type PreviewItemOfferFacts, type PreviewItemScope,
} from "./preview-model-item-scope.ts";
import {
  previewActiveRule, previewAddRule, previewCloneRulesForCampaign, previewConditionIsItemPredicate,
  previewDeleteRule, previewDuplicateRule, previewIsLegacyRuleModel, previewLegacyItemPredicates,
  previewNextRuleId, previewSetActiveRule, previewUpdateActiveRule,
} from "./preview-model-rules.ts";
import {
  previewGiftValuationAuthority, previewGiftValuationIssues, previewMaterialTermsFingerprint,
  previewParticipationConsequence, previewParticipationDeadlineIssues, previewParticipationScope, previewSellerAdmitted,
} from "./preview-model-participation.ts";
import { previewFundingPlanFor, previewFundingPlanIssues, previewRewardTargetMode } from "./preview-model-final-preview.ts";
import { previewBenefitBlockingIssues, previewNewBenefitDraft } from "./preview-model-benefits-v2.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { readFileSync } from "node:fs";
import { scopedPriceAvailable, scopedPriceDraft, scopedPriceDraftMatches, scopedPriceValid, type ScopedPriceRow } from "./preview-scoped-price-model.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";

const ref = (id: string, label = id) => ({ id, label, source: "reference" as const });
const sampleRef = (id: string, label = id) => ({ id, label, source: "sample" as const });

function directScope(offers: string[], extra: Partial<PreviewItemScope["direct"]> = {}): PreviewItemScope {
  return {
    mode: "direct",
    direct: { offers: offers.map((id) => ref(id)), products: [], variants: [], serverSelection: null, ...extra },
    dynamic: previewEmptySelectorGroup(),
  };
}
function allScope(): PreviewItemScope {
  return { mode: "all", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
}
function selectorLeaf(field: string, ids: string[], operator = "eq", extra: Record<string, unknown> = {}) {
  return {
    id: "leaf-1", kind: "leaf" as const, field: field as never, operator: operator as never,
    refs: ids.map((id) => ref(id)), from: "", to: "", currency: null, ...extra,
  };
}
function dynamicScope(leaf: ReturnType<typeof selectorLeaf>): PreviewItemScope {
  return {
    mode: "dynamic",
    direct: { offers: [], products: [], variants: [], serverSelection: null },
    dynamic: { id: "scope-root", kind: "group", operator: "all", children: [leaf] },
  };
}
function trueCondition(id: string): PreviewConditionNode {
  return previewNewGroup(`g-${id}`, "all", [{
    kind: "predicate", id: `p-${id}`, field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null },
  }]);
}
function linePct(id: string, bps: number): PreviewReward {
  return { id, kind: "line-percentage", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, percentageBps: bps, capMinor: null, target: { kind: "all" } };
}
function scopedCampaign(
  rules: Array<{ id: string; rewards: PreviewReward[]; itemScope?: PreviewItemScope; condition?: PreviewConditionNode }>,
  patch: Partial<PreviewCampaign> = {},
): PreviewCampaign {
  const base = previewTemplateSeed("P01", "item-scope-test")!;
  const built = rules.map((rule) => ({
    id: rule.id, name: rule.id, condition: rule.condition ?? trueCondition(rule.id), rewards: rule.rewards,
    itemScope: rule.itemScope ?? previewEmptyItemScope(),
  }));
  return {
    ...base,
    status: "active", stacking: "stackable", currencyCode: "IRR", validFrom: "2026-01-01T00:00:00Z", validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto", couponCode: null, ownerSellerId: null, scope: undefined, qualifyingScope: undefined, benefitScope: undefined,
    rules: built, activeRuleId: built[0]?.id ?? "",
    condition: built[0]?.condition ?? previewNewGroup("g-empty"),
    rewards: built[0]?.rewards ?? [],
    ...patch,
  };
}
type LineSpec = { id?: string; offerId: string; price: number; quantity?: number; brand?: string; category?: string; seller?: string; variant?: string };
function line(spec: LineSpec): PreviewCartLine {
  return {
    id: spec.id ?? `line-${spec.offerId}`, offerId: spec.offerId, variantId: spec.variant ?? `variant-${spec.offerId}`,
    categoryId: spec.category ?? "cat-general", brandId: spec.brand ?? "brand-general", sellerPartyId: spec.seller ?? "seller-a",
    unitPriceMinor: spec.price, quantity: spec.quantity ?? 1, titles: { "lang-en": spec.offerId },
  };
}
function cartOf(lines: PreviewCartLine[], patch: Partial<PreviewCartFixture> = {}): PreviewCartFixture {
  return { ...previewCart("cart-single"), lines, shippingCostMinor: 0, ...patch };
}

/* ————————————————————— G01 ————————————————————— */

test("G01: independent rules keep stable RuleIds, isolated scopes/benefits and safe duplicate/delete", () => {
  const campaign = scopedCampaign([
    { id: "rule-a", rewards: [linePct("rule-a-b1", 1000)], itemScope: directScope(["sample-offer-1001"]) },
    { id: "rule-b", rewards: [linePct("rule-b-b1", 2000)], itemScope: allScope() },
  ]);
  assert.equal(previewActiveRule(campaign)?.id, "rule-a");
  const switched = previewSetActiveRule(campaign, "rule-b");
  assert.equal(previewActiveRule(switched)?.id, "rule-b");
  assert.equal(switched.rewards[0]?.id, "rule-b-b1");
  assert.equal(switched.condition.id, "g-rule-b");
  // editing active rule does not touch the other rule
  const edited = previewUpdateActiveRule(switched, { itemScope: directScope(["sample-offer-1002"]) });
  assert.equal(edited.rules?.[0]?.itemScope?.direct.offers[0]?.id, "sample-offer-1001");
  assert.equal(edited.rules?.[1]?.itemScope?.direct.offers[0]?.id, "sample-offer-1002");
  // duplicate: new RuleId + new benefit ids + funding remap
  const withFunding = { ...campaign, benefitFunding: { "rule-a-b1": previewFundingPlanFor("shared", "marketplace-platform") } };
  const duplicated = previewDuplicateRule(withFunding, "rule-a", "rule-a-copy", "A copy");
  assert.equal(duplicated.rules?.length, 3);
  const copy = duplicated.rules?.find((rule) => rule.id === "rule-a-copy");
  assert.ok(copy);
  assert.notEqual(copy!.rewards[0]!.id, "rule-a-b1");
  assert.ok(duplicated.benefitFunding?.[copy!.rewards[0]!.id]);
  assert.ok(duplicated.benefitFunding?.["rule-a-b1"]);
  // delete removes only its own benefits/funding
  const deleted = previewDeleteRule(withFunding, "rule-a");
  assert.deepEqual(deleted.rules?.map((rule) => rule.id), ["rule-b"]);
  assert.equal(deleted.benefitFunding?.["rule-a-b1"], undefined);
  assert.equal(deleted.rewards[0]?.id, "rule-b-b1");
  // cloned campaign rules get fresh ids and benefit ids
  const { rules, idMap } = previewCloneRulesForCampaign(campaign, "copy-campaign");
  assert.deepEqual(rules.map((rule) => rule.id), ["copy-campaign-r1", "copy-campaign-r2"]);
  assert.notEqual(rules[0]!.rewards[0]!.id, "rule-a-b1");
  assert.equal(idMap["rule-a-b1"], rules[0]!.rewards[0]!.id);
  // empty rule list allowed; new rule id generation unique
  const empty = { ...campaign, rules: [], activeRuleId: "" };
  assert.equal(previewActiveRule(empty), null);
  assert.equal(previewNextRuleId(empty), "item-scope-test-r1");
  assert.equal(previewNextRuleId(campaign), "item-scope-test-r3");
  const added = previewAddRule(empty, "r1", "Rule 1");
  assert.equal(added.rules?.length, 1);
  assert.equal(added.rules?.[0]?.itemScope?.mode, "none");
});

test("G01: legacy campaign-level model is not silently converted", () => {
  const legacy = previewTemplateSeed("P01", "legacy-test")!;
  assert.equal(previewIsLegacyRuleModel(legacy), true);
  assert.equal(previewAddRule(legacy, "new-rule", "x"), legacy);
  const edited = previewUpdateActiveRule(legacy, { condition: trueCondition("x") });
  assert.equal(edited.rules, undefined);
  assert.equal(edited.condition.id, "g-x");
});

/* ————————————————————— G02 ————————————————————— */

test("G02: item-identifying predicates are classified as Items-only; eligibility predicates stay conditions", () => {
  for (const type of ["offer", "variant", "brand", "category", "seller"] as const) {
    assert.equal(previewConditionIsItemPredicate({ kind: "predicate", id: "p", field: "offerId", operator: "in", value: { kind: "set", values: [] }, ownerCondition: { type, operator: "eq", refs: [], mode: "direct", selector: previewEmptySelectorGroup(), includeDescendants: false, scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "", from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "" } }), true);
  }
  for (const field of ["offerId", "variantId", "categoryId", "brandId", "sellerPartyId"] as const) {
    assert.equal(previewConditionIsItemPredicate({ kind: "predicate", id: "p", field, operator: "in", value: { kind: "set", values: [] } }), true);
  }
  for (const field of ["dayOfWeek", "firstPurchase", "cartSubtotal", "itemCount", "quantity", "shippingMethod", "paymentMethod"] as const) {
    assert.equal(previewConditionIsItemPredicate({ kind: "predicate", id: "p", field, operator: "gte", value: { kind: "number", from: 0, to: null } }), false);
  }
  assert.equal(previewRewardUsesItemScope(linePct("r", 1000)), true);
  assert.equal(previewRewardUsesItemScope({ id: "b", kind: "bundle-price", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, bundleOfferIds: [], priceMinor: 0, completeness: "all-of", chooseCount: null }), false);
  const legacy = previewTemplateSeed("P01", "legacy-predicates")!;
  assert.ok(previewLegacyItemPredicates(legacy.condition).length >= 1);
});

/* ————————————————————— G03 ————————————————————— */

test("G03: explicit scope is mandatory and incomplete/empty/unavailable never means all", () => {
  const reward = linePct("r", 1000);
  const issues = (scope: PreviewItemScope) => previewItemScopeIssues(scope, { rewards: [reward] }, { currency: "IRR" });
  assert.deepEqual(issues(previewEmptyItemScope()), ["scope-missing"]);
  assert.deepEqual(issues(directScope([])), ["scope-empty"]);
  const unavailable = { ...directScope([]), direct: { offers: [{ id: "x", label: "X", source: "unavailable" as const }], products: [], variants: [], serverSelection: null } };
  assert.ok(issues(unavailable).includes("scope-invalid-reference"));
  assert.ok(issues(unavailable).includes("scope-empty"));
  // UAT-01: no total membership cap; 200 IDs is a per-request delta bound enforced by the selection API.
  const largeScope = { ...directScope([]), direct: { offers: Array.from({ length: 201 }, (_, i) => ref(`o-${i}`)), products: [], variants: [], serverSelection: null } };
  assert.deepEqual(issues(largeScope), []);
  const dynamicInvalid = { ...dynamicScope(selectorLeaf("brand", [])), dynamic: previewEmptySelectorGroup() };
  assert.equal(previewItemScopeDynamicValid(dynamicInvalid), false);
  assert.ok(issues(dynamicInvalid).includes("scope-dynamic-invalid"));
  // item-free rule needs no scope
  const shipping: PreviewReward = { id: "s", kind: "shipping", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, mode: "free", percentageBps: null, amountMinor: null, targetMethods: [] };
  assert.deepEqual(previewItemScopeIssues(previewEmptyItemScope(), { rewards: [shipping] }, { currency: "IRR" }), []);
  // all authorized goods is explicit and valid
  assert.deepEqual(issues(allScope()), []);
  const resolved = previewResolveItemScope(allScope(), { ctx: { market: "IR", currency: "IRR" }, rule: { rewards: [reward] } });
  assert.equal(resolved.status, "valid");
  assert.deepEqual(resolved.distinct, { products: 4, variants: 4, offers: 10, sellers: 3 });
});

test("G03: dynamic selector counts distinct products/offers/sellers without expanding selections", () => {
  const scope = dynamicScope({ ...selectorLeaf("brand", ["sample-brand-avid"]), refs: [sampleRef("sample-brand-avid", "Avid")] });
  assert.equal(previewItemScopeDynamicValid(scope), true);
  const resolved = previewResolveItemScope(scope, { ctx: { market: "IR", currency: "IRR" }, rule: { rewards: [linePct("r", 1000)] } });
  assert.equal(resolved.status, "valid");
  assert.deepEqual(resolved.distinct, { products: 1, variants: 2, offers: 3, sellers: 2 });
  assert.equal(resolved.matchedOffers.some((offer) => offer.offerId === "sample-offer-1011"), false); // inactive excluded
  // 1,000 products x 50 Offers represented by one selector leaf, never 50,000 ID selections
  const facts: PreviewItemOfferFacts[] = [];
  for (let p = 0; p < 1000; p += 1) {
    for (let s = 0; s < 50; s += 1) {
      facts.push({
        offerId: `p${p}-s${s}`, productId: `prod-${p}`, variantId: `var-${p}`, categoryId: "cat-bulk", brandId: "brand-bulk",
        sellerPartyId: `seller-${s}`, unitPriceMinor: 100_000, currency: "IRR", active: true,
      });
    }
  }
  const bulkScope = dynamicScope({
    id: "leaf-1", kind: "leaf", field: "salePrice", operator: "gte", refs: [], from: "0", to: "",
    currency: ref("IRR", "IRR") as never, attributeDefinition: null, attributeSourceProduct: null,
  } as never);
  assert.equal(previewItemScopeDynamicValid(bulkScope), true);
  assert.ok(JSON.stringify(bulkScope).length < 600); // no 50,000-entry ID array in the browser payload
  const bulk = previewResolveItemScope(bulkScope, { offers: facts, ctx: { market: "IR", currency: "IRR" }, rule: { rewards: [linePct("r", 1000)] } });
  assert.equal(bulk.status, "valid");
  assert.deepEqual(bulk.distinct, { products: 1000, variants: 1000, offers: 50_000, sellers: 50 });
  assert.equal(bulk.matchedOffers.length, 50_000); // model-side counting only (synthetic fixture, not a live scale test)
});

test("G03: server-owned selection reports bounded membership counts without browser expansion", () => {
  const reward: PreviewReward = { id: "sp", kind: "line-target-price", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, priceMinor: 500_000, target: { kind: "offer", ids: [] }, design: { specialPriceQtyCap: null } };
  const scope: PreviewItemScope = {
    mode: "direct",
    direct: { offers: [], products: [], variants: [], offerSet: { selectionSetId: "set-1", setRevision: 2, memberCount: 250_000 }, serverSelection: null },
    dynamic: previewEmptySelectorGroup(),
  };
  assert.deepEqual(previewItemScopeIssues(scope, { rewards: [reward] }, { currency: "IRR" }), []);
  const resolved = previewResolveItemScope(scope, { ctx: { market: "IR", currency: "IRR" }, rule: { rewards: [reward] } });
  assert.equal(resolved.status, "server-owned");
  assert.equal(resolved.serverOwned, true);
  assert.deepEqual(resolved.distinct, { products: null, variants: null, offers: 250_000, sellers: null });
  assert.equal(resolved.matchedOffers.length, 0);
  assert.ok(JSON.stringify(scope).length < 400);
  // server-owned membership is not fabricated in sample cart simulation (fail closed)
  const campaign = scopedCampaign([{ id: "r1", rewards: [reward], itemScope: scope }]);
  const result = previewSimulate({ campaigns: [campaign], cart: cartOf([line({ offerId: "offer-x", price: 1_000_000 })]), couponCode: null, edition: "single-store" });
  assert.equal(result.order.lineDiscountMinor, 0);
  assert.equal(result.fired.length, 0);
});

/* ————————————————————— G04 ————————————————————— */

test("G04: seller scope isolation, inactive/sale-capable filtering and SetPrice Offer guards", () => {
  const health = previewResolveItemScope(allScope(), { ctx: { market: "IR", currency: "IRR", authorizedSellerId: "sample-seller-health" }, rule: { rewards: [linePct("r", 1000)] } });
  assert.deepEqual(health.distinct, { products: 4, variants: 4, offers: 6, sellers: 1 });
  assert.ok(health.matchedOffers.every((offer) => offer.sellerPartyId === "sample-seller-health"));
  // seller isolation in simulation
  const campaign = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 1000)], itemScope: allScope() }], { ownerSellerId: "seller-a" });
  const cross = previewSimulate({ campaigns: [campaign], cart: cartOf([line({ offerId: "o-b", price: 1_000_000, seller: "seller-b" })]), couponCode: null, edition: "single-store" });
  assert.equal(cross.order.lineDiscountMinor, 0);
  const own = previewSimulate({ campaigns: [campaign], cart: cartOf([line({ offerId: "o-a", price: 1_000_000, seller: "seller-a" })]), couponCode: null, edition: "single-store" });
  assert.equal(own.order.lineDiscountMinor, 100_000);
  // inactive sample offer never matches a cart line
  assert.equal(previewItemScopeMatchesLine(directScope(["sample-offer-1011"]), line({ offerId: "sample-offer-1011", price: 255_000, seller: "sample-seller-green", brand: "sample-brand-avid", category: "sample-category-hair", variant: "sample-variant-400" }), { market: "IR", currency: "IRR" }), false);
  // SetPrice safety: strictly below current price, valid currency, seller scope
  const priceRef = (id: string, amount: number | null, currency = "IRR", sellerId = "seller-a") => ({ id, label: id, source: "reference" as const, price: { amount, currency, sellerId } });
  assert.equal(previewSetPriceOfferEligible(priceRef("A", 1_000_000), 1_000_000, { currency: "IRR" }), false);
  assert.equal(previewSetPriceOfferEligible(priceRef("A", 800_000), 1_000_000, { currency: "IRR" }), false);
  assert.equal(previewSetPriceOfferEligible(priceRef("A", null), 1_000_000, { currency: "IRR" }), false);
  assert.equal(previewSetPriceOfferEligible(priceRef("B", 2_000_000), 1_000_000, { currency: "IRR" }), true);
  assert.equal(previewSetPriceOfferEligible(priceRef("B", 2_000_000, "USD"), 1_000_000, { currency: "IRR" }), false);
  assert.equal(previewSetPriceOfferEligible(priceRef("B", 2_000_000, "IRR", "seller-b"), 1_000_000, { currency: "IRR", ownerSellerId: "seller-a" }), false);
  const spReward: PreviewReward = { id: "sp", kind: "line-target-price", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, priceMinor: 1_000_000, target: { kind: "offer", ids: [] }, design: { specialPriceQtyCap: null } };
  // UAT-01: SetPrice value eligibility is separate from the common Items scope (no forced narrowing).
  const badScope = { mode: "direct" as const, direct: { offers: [priceRef("A", 1_000_000), priceRef("C", 800_000)], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
  assert.deepEqual(previewItemScopeIssues(badScope, { rewards: [spReward] }, { currency: "IRR" }), []);
  assert.equal(previewSetPriceOfferEligible(priceRef("A", 1_000_000), spReward.priceMinor, { currency: "IRR" }), false);
  assert.equal(previewSetPriceOfferEligible(priceRef("C", 800_000), spReward.priceMinor, { currency: "IRR" }), false);
  const productOnly = { mode: "direct" as const, direct: { offers: [], products: [ref("sample-product-shampoo")], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
  assert.deepEqual(previewItemScopeIssues(productOnly, { rewards: [spReward] }, { currency: "IRR" }), []);
});

/* ————————————————————— G05 ————————————————————— */

test("G05: Samsung 30% applies only to scoped Offers; per-unit vs total and dedup are explicit", () => {
  const cart = cartOf([
    line({ offerId: "samsung-a", price: 1_000_000, brand: "brand-samsung", seller: "seller-samsung" }),
    line({ offerId: "samsung-b", price: 2_000_000, brand: "brand-samsung", seller: "seller-samsung" }),
    line({ offerId: "other-c", price: 500_000, brand: "brand-other", seller: "seller-other" }),
  ]);
  const scope = dynamicScope(selectorLeaf("brand", ["brand-samsung"]));
  const campaign = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 3000)], itemScope: scope }]);
  const result = previewSimulate({ campaigns: [campaign], cart, couponCode: null, edition: "single-store" });
  assert.equal(result.currency, "IRR");
  const discounts = Object.fromEntries(result.lineResults.map((row) => [row.lineId, row.discountMinor]));
  assert.deepEqual(discounts, { "line-samsung-a": 300_000, "line-samsung-b": 600_000, "line-other-c": 0 });
  assert.equal(result.order.lineDiscountMinor, 900_000);
  assert.ok(previewSimulationIsConsistent(result));
  // excluded seller gets no benefit even when brand matches
  const excluded = previewSimulate({
    campaigns: [campaign],
    cart: cartOf([
      line({ offerId: "samsung-a", price: 1_000_000, brand: "brand-samsung", seller: "seller-samsung" }),
      line({ offerId: "samsung-x", price: 1_000_000, brand: "brand-samsung", seller: "seller-excluded" }),
    ]),
    couponCode: null,
    edition: "single-store",
    // seller-owned campaign scopes to the authorized seller only
    // (use a separate campaign below)
  });
  assert.equal(excluded.order.lineDiscountMinor, 600_000); // platform scope matches brand for both sellers -> 2 x 300k
  const sellerCampaign = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 3000)], itemScope: allScope() }], { ownerSellerId: "seller-samsung" });
  const isolated = previewSimulate({
    campaigns: [sellerCampaign],
    cart: cartOf([
      line({ offerId: "samsung-a", price: 1_000_000, seller: "seller-samsung" }),
      line({ offerId: "samsung-excluded", price: 2_000_000, seller: "seller-excluded" }),
    ]),
    couponCode: null,
    edition: "single-store",
  });
  assert.deepEqual(isolated.lineResults.map((row) => row.discountMinor), [300_000, 0]);
  // all goods explicit
  const all = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 3000)], itemScope: allScope() }]);
  const allResult = previewSimulate({ campaigns: [all], cart, couponCode: null, edition: "single-store" });
  assert.equal(allResult.order.lineDiscountMinor, 1_050_000);
  // none is invalid, never "all"
  const none = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 3000)], itemScope: previewEmptyItemScope() }]);
  assert.equal(previewSimulate({ campaigns: [none], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 0);
  // fixed: per-unit vs total
  const fixedScope = directScope(["samsung-a", "samsung-b"]);
  const fixedCart = cartOf([line({ offerId: "samsung-a", price: 1_000_000, quantity: 2 }), line({ offerId: "samsung-b", price: 2_000_000 })]);
  const perUnit = scopedCampaign([{ id: "r1", rewards: [{ id: "f1", kind: "line-fixed", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, amountMinor: 100_000, capMinor: null, target: { kind: "all" }, design: { amountBasis: "per-unit" } }], itemScope: fixedScope }]);
  const total = scopedCampaign([{ id: "r1", rewards: [{ id: "f1", kind: "line-fixed", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, amountMinor: 100_000, capMinor: null, target: { kind: "all" }, design: { amountBasis: "total" } }], itemScope: fixedScope }]);
  assert.equal(previewSimulate({ campaigns: [perUnit], cart: fixedCart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 300_000);
  assert.equal(previewSimulate({ campaigns: [total], cart: fixedCart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 100_000);
  // duplicate/overlapping explicit refs dedup
  const dupScope: PreviewItemScope = {
    mode: "direct", direct: { offers: [ref("samsung-a"), ref("samsung-a")], products: [], variants: [ref("variant-samsung-a")], serverSelection: null }, dynamic: previewEmptySelectorGroup(),
  };
  const dup = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 3000)], itemScope: dupScope }]);
  assert.equal(previewSimulate({ campaigns: [dup], cart: cartOf([line({ offerId: "samsung-a", price: 1_000_000, quantity: 2 })]), couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 600_000);
});

/* ————————————————————— G06 ————————————————————— */

function ownerCond(type: string, patch: Record<string, unknown> = {}) {
  return {
    type: type as never, operator: "eq" as const, refs: [], mode: "direct" as const, selector: previewEmptySelectorGroup(),
    includeDescendants: false, scope: "store" as const, seller: null, history: "all" as const, days: "", dateFrom: "", dateTo: "",
    from: "", to: "", currency: null, weightUnit: "kg" as const, itemKind: "product" as const, startTime: "", endTime: "",
    ...patch,
  };
}
function condTree(id: string, cond: ReturnType<typeof ownerCond>, field: string): PreviewConditionNode {
  return previewNewGroup(`g-${id}`, "all", [{ kind: "predicate", id: `p-${id}`, field: field as never, operator: "eq", value: { kind: "enum", value: "" }, ownerCondition: cond }]);
}
function giftReward(id: string, patch: Partial<Extract<PreviewReward, { kind: "gift-line" }>> = {}): Extract<PreviewReward, { kind: "gift-line" }> {
  return {
    id, kind: "gift-line", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, giftMode: "different", triggerQty: 1, giftVariantId: "",
    giftQty: 1, giftUnitPriceMinor: 0, inventoryPolicy: "reserve", target: { kind: "all" }, ...patch,
  };
}

test("G06: conditions only gate eligibility; qualifying quantity is distinct from total cart quantity", () => {
  const cart = cartOf([
    line({ offerId: "scoped-a", price: 600_000, quantity: 1 }),
    line({ offerId: "other-c", price: 200_000, quantity: 4 }),
  ]);
  const base = () => scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 1000)], itemScope: directScope(["scoped-a"]) }]);
  // matching weekday condition
  const sat = base();
  sat.rules = [{ ...sat.rules![0]!, condition: condTree("c", ownerCond("weekday", { operator: "eq", refs: [ref("sat", "Saturday")] }), "dayOfWeek") }];
  const satResult = previewSimulate({ campaigns: [sat], cart: cartOf(cart.lines, { dayOfWeek: "sat" }), couponCode: null, edition: "single-store" });
  assert.equal(satResult.order.lineDiscountMinor, 60_000);
  const sunResult = previewSimulate({ campaigns: [sat], cart: cartOf(cart.lines, { dayOfWeek: "sun" }), couponCode: null, edition: "single-store" });
  assert.equal(sunResult.order.lineDiscountMinor, 0);
  // first purchase eligibility
  const first = base();
  first.rules = [{ ...first.rules![0]!, condition: condTree("c", ownerCond("firstPurchase"), "firstPurchase") }];
  assert.equal(previewSimulate({ campaigns: [first], cart: cartOf(cart.lines, { firstPurchase: true }), couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 60_000);
  assert.equal(previewSimulate({ campaigns: [first], cart: cartOf(cart.lines, { firstPurchase: false }), couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 0);
  // cart amount condition evaluates the whole cart, not only the scoped lines
  const cartAmount = base();
  cartAmount.rules = [{ ...cartAmount.rules![0]!, condition: condTree("c", ownerCond("cartAmount", { operator: "gte", from: "1000000", currency: ref("IRR", "IRR") }), "cartSubtotal") }];
  // cart total is 600k + 800k = 1.4M >= 1M, while scoped subtotal is only 600k
  assert.equal(previewSimulate({ campaigns: [cartAmount], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 60_000);
  // qualifying quantity references the Items scope (1), not total cart quantity (5)
  const qualifying = base();
  qualifying.rules = [{ ...qualifying.rules![0]!, condition: condTree("c", ownerCond("qualifyingQuantity", { operator: "gte", productQuantities: [{ productId: "product-scoped-a", productName: "Scoped A", quantity: 2 }] }), "quantity") }];
  assert.equal(previewSimulate({ campaigns: [qualifying], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 0);
  const qualifyingOk = base();
  qualifyingOk.rules = [{ ...qualifyingOk.rules![0]!, condition: condTree("c", ownerCond("qualifyingQuantity", { operator: "gte", productQuantities: [{ productId: "product-scoped-a", productName: "Scoped A", quantity: 1 }] }), "quantity") }];
  assert.equal(previewSimulate({ campaigns: [qualifyingOk], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 60_000);
  const legacyAggregate = base();
  legacyAggregate.rules = [{ ...legacyAggregate.rules![0]!, condition: condTree("c", ownerCond("qualifyingQuantity", { operator: "gte", from: "1", usesItemScope: true }), "quantity") }];
  assert.equal(previewSimulate({ campaigns: [legacyAggregate], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 0);
  // cart quantity condition sees total (5)
  const cartQty = base();
  cartQty.rules = [{ ...cartQty.rules![0]!, condition: condTree("c", ownerCond("cartQuantity", { operator: "gte", from: "5" }), "quantity") }];
  assert.equal(previewSimulate({ campaigns: [cartQty], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 60_000);
  // incomplete item scope gives no benefit even when condition matches
  const incomplete = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 1000)], itemScope: previewEmptyItemScope() }]);
  assert.equal(previewSimulate({ campaigns: [incomplete], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 0);
});

/* ————————————————————— G07 ————————————————————— */

test("G07: SetPrice 1M only discounts eligible scoped Offer B; others unchanged, no fake base price", () => {
  const reward: PreviewReward = { id: "sp", kind: "line-target-price", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, priceMinor: 1_000_000, target: { kind: "offer", ids: [] }, design: { specialPriceQtyCap: null } };
  const offerRef = (id: string, amount: number) => ({ id, label: id, source: "reference" as const, price: { amount, currency: "IRR", sellerId: "seller-a" } });
  const scope: PreviewItemScope = {
    mode: "direct",
    direct: { offers: [offerRef("offer-b", 2_000_000)], products: [], variants: [], serverSelection: null },
    dynamic: previewEmptySelectorGroup(),
  };
  const campaign = scopedCampaign([{ id: "r1", rewards: [reward], itemScope: scope }]);
  const cart = cartOf([
    line({ offerId: "offer-a", price: 1_000_000 }),
    line({ offerId: "offer-b", price: 2_000_000 }),
    line({ offerId: "offer-c", price: 800_000 }),
  ]);
  const result = previewSimulate({ campaigns: [campaign], cart, couponCode: null, edition: "single-store" });
  const discounts = Object.fromEntries(result.lineResults.map((row) => [row.lineId, row.discountMinor]));
  assert.deepEqual(discounts, { "line-offer-a": 0, "line-offer-b": 1_000_000, "line-offer-c": 0 });
  assert.equal(result.order.payableMinor, 1_000_000 + 1_000_000 + 800_000);
  assert.equal(result.fired[0]?.kind, "line-target-price");
  assert.ok(result.fired[0]?.benefitMinor === 1_000_000);
  assert.ok(previewSimulationIsConsistent(result));
  // target must be strictly below current price: scope containing A/C is blocked
  const ineligibleScope: PreviewItemScope = {
    mode: "direct",
    direct: { offers: [offerRef("offer-a", 1_000_000), offerRef("offer-c", 800_000)], products: [], variants: [], serverSelection: null },
    dynamic: previewEmptySelectorGroup(),
  };
  const blocked = scopedCampaign([{ id: "r1", rewards: [reward], itemScope: ineligibleScope }]);
  assert.equal(previewSimulate({ campaigns: [blocked], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor, 0);
  // UAT-01: common selection is not mutated or narrowed by SetPrice price changes.
  const scopeWithSelection: PreviewItemScope = {
    mode: "direct",
    direct: { offers: [], products: [], variants: [], offerSet: { selectionSetId: "s1", setRevision: 1, memberCount: 3 } },
    dynamic: previewEmptySelectorGroup(),
  };
  assert.deepEqual(previewItemScopeIssues(scopeWithSelection, { rewards: [reward] }, { currency: "IRR" }), []);
  // legacy bundle guard remains independent and supported without an item scope
  const bundle: PreviewReward = { id: "b1", kind: "bundle-price", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, bundleOfferIds: ["offer-1", "offer-3", "offer-5"], priceMinor: 100_000, completeness: "all-of", chooseCount: null, design: { bundleId: "bundle-combo-shared-1", specialPriceQtyCap: 1 } };
  const bundleCampaign = scopedCampaign([{ id: "r1", rewards: [bundle], itemScope: previewEmptyItemScope() }]);
  assert.deepEqual(previewItemScopeIssues(previewEmptyItemScope(), { rewards: [bundle] }, { currency: "IRR" }), []);
  const bundleCart = cartOf([
    line({ offerId: "offer-1", price: 100_000 }),
    line({ offerId: "offer-3", price: 50_000, quantity: 2 }),
    line({ offerId: "offer-5", price: 80_000 }),
  ]);
  const bundleResult = previewSimulate({ campaigns: [bundleCampaign], cart: bundleCart, couponCode: null, edition: "single-store" });
  assert.equal(bundleResult.order.lineDiscountMinor, 180_000); // 280k normal - 100k bundle price
});

/* ————————————————————— G08 ————————————————————— */

test("G08: gifts remain explicit supply outputs and valuation authority follows effective marketplace share", () => {
  const packGift = giftReward("gift-pack", { giftMode: "pack", design: { giftBundleId: "bundle-combo-shared-1" } });
  const productGift = giftReward("gift-product", { giftMode: "different", giftVariantId: "sample-offer-1004" });
  const base = scopedCampaign([
    { id: "rule-gift", rewards: [packGift, productGift], itemScope: directScope(["sample-offer-1001", "sample-offer-1002"]) },
  ]);
  // default platform funding = positive marketplace share -> marketplace authority
  const platform = previewGiftValuationAuthority(base, "marketplace-platform", packGift);
  assert.equal(platform.authority, "marketplace");
  assert.deepEqual(previewGiftValuationIssues(base, "marketplace-platform", packGift), ["gift-valuation-missing"]);
  const valued = { ...base, rules: base.rules!.map((rule) => ({ ...rule, rewards: rule.rewards.map((reward) => reward.id === "gift-pack" ? { ...reward, design: { ...reward.design, giftValuationMinor: 50_000 } } : reward) })) };
  const valuedGift = valued.rules![0]!.rewards.find((reward) => reward.id === "gift-pack")!;
  assert.deepEqual(previewGiftValuationIssues(valued, "marketplace-platform", valuedGift), []);
  // seller-funded (0 positive marketplace share) -> supplier authority (gift pack supplier seller-1)
  const sellerPlan = { ...base, fundingPlan: previewFundingPlanFor("seller", "marketplace-platform") };
  const supplier = previewGiftValuationAuthority(sellerPlan, "marketplace-platform", packGift);
  assert.equal(supplier.authority, "supplier");
  assert.deepEqual(supplier.supplierIds, ["seller-1"]);
  assert.deepEqual(previewGiftValuationIssues(sellerPlan, "marketplace-platform", packGift), ["gift-valuation-not-marketplace"]);
  // per-benefit override wins for valuation authority
  const override = { ...sellerPlan, benefitFunding: { "gift-pack": previewFundingPlanFor("platform", "marketplace-platform") } };
  assert.equal(previewGiftValuationAuthority(override, "marketplace-platform", packGift).authority, "marketplace");
  // SingleStore never gives the marketplace valuation authority even with platform plan
  assert.equal(previewGiftValuationAuthority(base, "single-store", packGift).authority, "supplier");
  // gift product supplier resolved from its Offer owner (sample offer 1004 -> sample-seller-health)
  const productScope: PreviewItemScope = { ...allScope() };
  const productCampaign = { ...base, fundingPlan: previewFundingPlanFor("seller", "marketplace-platform") };
  const productAuthority = previewGiftValuationAuthority(productCampaign, "marketplace-platform", productGift);
  assert.equal(productAuthority.authority, "supplier");
  assert.deepEqual(productAuthority.supplierIds, ["sample-seller-health"]);
  // zero platform share row does not grant marketplace authority
  const zeroPlatform = { ...base, fundingPlan: { mode: "shared" as const, allocations: [
    { id: "a1", partyType: "platform" as const, partyId: "platform", shareBps: 0, agreement: "not-required" as const },
    { id: "a2", partyType: "seller" as const, partyId: "seller-1", shareBps: 10_000, agreement: "not-required" as const },
  ] } };
  assert.equal(previewGiftValuationAuthority(zeroPlatform, "marketplace-platform", packGift).authority, "supplier");
  // ambiguous when multiple suppliers and no marketplace share
  const choiceGift = giftReward("gift-choice", {
    giftMode: "choice", chooseCount: 1,
    design: { choiceOptions: [
      { id: "c1", offerId: "sample-offer-1004", variantId: "v1", bundleId: null, quantity: 1, available: true },
      { id: "c2", offerId: "sample-offer-1003", variantId: "v2", bundleId: null, quantity: 1, available: true },
    ] },
  });
  const choiceCampaign = { ...base, rules: base.rules!.map((rule) => ({ ...rule, rewards: [choiceGift] })) };
  const ambiguous = previewGiftValuationAuthority({ ...choiceCampaign, fundingPlan: previewFundingPlanFor("seller", "marketplace-platform") }, "marketplace-platform", choiceGift);
  assert.equal(ambiguous.authority, "ambiguous");
  assert.ok(previewGiftValuationIssues({ ...choiceCampaign, fundingPlan: previewFundingPlanFor("seller", "marketplace-platform") }, "marketplace-platform", choiceGift).includes("gift-valuation-authority-ambiguous"));
  // gift reward remains gift supply output, not item discount
  assert.equal(previewRewardUsesItemScope(productGift), true); // trigger quantity follows scope
  assert.equal(previewGiftValuationAuthority({ ...productCampaign, rules: base.rules!.map((rule) => ({ ...rule, rewards: [productGift] })) }, "marketplace-platform", productGift).authority, "supplier");
});

/* ————————————————————— G09 ————————————————————— */

test("G09: participation derives distinct sellers with roles, deadline rules and accept/decline consequences", () => {
  const packGift = giftReward("gift-pack", { giftMode: "pack", design: { giftBundleId: "bundle-combo-shared-1" } });
  const campaign = scopedCampaign([
    { id: "r1", rewards: [linePct("r1-b1", 1000), packGift], itemScope: directScope(["sample-offer-1001", "sample-offer-1009"]) },
  ], { validFrom: "2026-12-20T00:00:00Z", validTo: "2027-01-20T00:00:00Z" });
  const scope = previewParticipationScope(campaign, "marketplace-platform");
  assert.deepEqual(scope.candidates, ["sample-seller-green", "sample-seller-health", "seller-1"]);
  assert.deepEqual(scope.candidateRoles["sample-seller-health"], ["selling"]);
  assert.deepEqual(scope.candidateRoles["sample-seller-green"], ["selling"]);
  assert.deepEqual(scope.candidateRoles["seller-1"], ["gift-supplier"]);
  // deadline before start required
  assert.deepEqual(previewParticipationDeadlineIssues(campaign, "marketplace-platform"), ["participation-deadline-missing"]);
  assert.deepEqual(previewParticipationDeadlineIssues({ ...campaign, participation: { responseDeadline: "2026-12-21T00:00:00Z" } }, "marketplace-platform"), ["participation-deadline-after-start"]);
  assert.deepEqual(previewParticipationDeadlineIssues({ ...campaign, participation: { responseDeadline: "not-a-date" } }, "marketplace-platform"), ["participation-deadline-invalid"]);
  const withDeadline = { ...campaign, participation: { responseDeadline: "2026-12-19T00:00:00Z" } };
  assert.deepEqual(previewParticipationDeadlineIssues(withDeadline, "marketplace-platform"), []);
  assert.deepEqual(previewParticipationDeadlineIssues(campaign, "single-store"), []);
  // accept/decline; pending/no-response excluded at activation
  const fingerprint = previewMaterialTermsFingerprint(withDeadline);
  const responded = {
    ...withDeadline,
    participation: {
      responseDeadline: "2026-12-19T00:00:00Z",
      responses: {
        "sample-seller-health": { response: "accepted" as const, acceptedTermsFingerprint: fingerprint },
        "sample-seller-green": { response: "declined" as const },
        "seller-1": { response: "no-response" as const },
      },
    },
  };
  const consequence = previewParticipationConsequence(responded, "marketplace-platform");
  assert.deepEqual(consequence.accepted, ["sample-seller-health"]);
  assert.deepEqual(consequence.declined, ["sample-seller-green"]);
  assert.deepEqual(consequence.noResponse, ["seller-1"]);
  assert.deepEqual(consequence.excluded.sort(), ["sample-seller-green", "seller-1"]);
  assert.equal(previewSellerAdmitted(consequence, "sample-seller-health"), true);
  assert.equal(previewSellerAdmitted(consequence, "sample-seller-green"), false);
  // pending is also excluded at activation
  const pendingOnly = { ...withDeadline, participation: { responseDeadline: "2026-12-19T00:00:00Z", responses: {} } };
  const pendingConsequence = previewParticipationConsequence(pendingOnly, "marketplace-platform");
  assert.equal(pendingConsequence.excluded.length, 3);
  assert.equal(previewSellerAdmitted(pendingConsequence, "sample-seller-health"), false);
  assert.ok(pendingConsequence.issues.includes("participation-no-accepted-sellers"));
  // material change invalidates previous acceptance
  const changed = { ...responded, rules: responded.rules!.map((rule) => ({ ...rule, rewards: rule.rewards.map((reward) => reward.id === "r1-b1" ? { ...reward, percentageBps: 1500 } : reward) })) };
  assert.notEqual(previewMaterialTermsFingerprint(changed), fingerprint);
  const changedConsequence = previewParticipationConsequence(changed, "marketplace-platform");
  assert.deepEqual(changedConsequence.termsChanged, ["sample-seller-health"]);
  assert.deepEqual(changedConsequence.accepted, []);
  assert.ok(changedConsequence.issues.includes("participation-no-accepted-sellers"));
  // SingleStore / seller-owned modes
  const single = previewParticipationScope(campaign, "single-store");
  assert.equal(single.mode, "implicit-store");
  assert.equal(previewParticipationConsequence(campaign, "single-store").accepted.length, 0);
  const sellerOwned = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 1000)], itemScope: allScope() }], { ownerSellerId: "seller-1" });
  const sellerConsequence = previewParticipationConsequence(sellerOwned, "marketplace-seller");
  assert.equal(sellerConsequence.mode, "seller-owned");
  assert.deepEqual(sellerConsequence.accepted, ["seller-1"]);
  assert.equal(previewSellerAdmitted(sellerConsequence, "seller-1"), true);
  // simulator admits only accepted sellers on platform campaigns
  const platformCampaign = { ...responded, id: "sim-platform", claimPolicy: "auto" as const };
  const cart = cartOf([
    line({ offerId: "sample-offer-1001", price: 249_000, seller: "sample-seller-health", brand: "sample-brand-avid", category: "sample-category-hair", variant: "sample-variant-400" }),
    line({ offerId: "sample-offer-1009", price: 360_000, seller: "sample-seller-green", brand: "sample-brand-bahar", category: "sample-category-personal", variant: "sample-variant-pack6" }),
  ]);
  const sim = previewSimulate({ campaigns: [platformCampaign], cart, couponCode: null, edition: "marketplace-platform", nowIso: "2026-12-25T00:00:00Z" });
  const byLine = Object.fromEntries(sim.lineResults.map((row) => [row.lineId, row.discountMinor]));
  assert.equal(byLine["line-sample-offer-1001"], 24_900);
  assert.equal(byLine["line-sample-offer-1009"], 0);
  assert.ok(previewSimulationIsConsistent(sim));
});

test("G09/R3: scope resolution states are distinct — unconfigured, loading, failed vs a valid empty result", () => {
  const campaign = scopedCampaign([{ id: "r1", rewards: [linePct("r1-b1", 1000)], itemScope: directScope(["sample-offer-1001"]) }]);
  // No resolution passed: the synchronously-derived path; scopeUnconfigured/Failed/Loading all false.
  const derived = previewParticipationConsequence(campaign, "marketplace-platform");
  assert.equal(derived.scopeUnconfigured, false);
  assert.equal(derived.scopeFailed, false);
  // Unconfigured scope: a draft-definition gap, never an error or a 0/0/0 dashboard.
  const unconfigured = previewParticipationConsequence(campaign, "marketplace-platform", { sellerIds: [], unconfigured: true, scopeFingerprints: {} });
  assert.equal(unconfigured.scopeUnconfigured, true);
  assert.equal(unconfigured.scopeFailed, false);
  // Failed request: retryable, distinct from an empty valid result.
  const failed = previewParticipationConsequence(campaign, "marketplace-platform", { sellerIds: [], failed: true, scopeFingerprints: {} });
  assert.equal(failed.scopeFailed, true);
  assert.equal(failed.scopeUnconfigured, false);
  // Loading: distinct from a real empty result.
  const loading = previewParticipationConsequence(campaign, "marketplace-platform", { sellerIds: [], pending: true, scopeFingerprints: {} });
  assert.equal(loading.scopeLoading, true);
  assert.equal(loading.scopeUnconfigured, false);
  assert.equal(loading.scopeFailed, false);
  // Ready empty: no gap/error/loading flags at all.
  const empty = previewParticipationConsequence(campaign, "marketplace-platform", { sellerIds: [], candidateTotal: 0, scopeFingerprints: {} });
  assert.equal(empty.scopeUnconfigured, false);
  assert.equal(empty.scopeFailed, false);
  assert.equal(empty.scopeLoading, false);
  assert.equal(empty.candidateTotal, 0);
});

test("G09: funding stays exact 100% per actual benefit and rejects invalid splits", () => {
  const valid = previewFundingPlanFor("shared", "marketplace-platform");
  assert.deepEqual(previewFundingPlanIssues(valid, "marketplace-platform").issues, []);
  assert.equal(valid.allocations.reduce((sum, row) => sum + row.shareBps, 0), 10_000);
  const invalid = { mode: "shared" as const, allocations: [
    { id: "a", partyType: "platform" as const, partyId: "platform", shareBps: 9000, agreement: "not-required" as const },
    { id: "b", partyType: "seller" as const, partyId: "seller-1", shareBps: 500, agreement: "not-required" as const },
  ] };
  assert.ok(previewFundingPlanIssues(invalid, "marketplace-platform").issues.includes("funding-total"));
  // duplicate party identity rejected (no unauthorized double charge)
  const duplicate = { mode: "shared" as const, allocations: [
    { id: "a", partyType: "platform" as const, partyId: "platform", shareBps: 5000, agreement: "not-required" as const },
    { id: "b", partyType: "platform" as const, partyId: "platform", shareBps: 5000, agreement: "not-required" as const },
  ] };
  assert.ok(previewFundingPlanIssues(duplicate, "marketplace-platform").issues.includes("funding-duplicate"));
  // SingleStore cannot assign seller cost
  const storeSeller = { mode: "seller" as const, allocations: [{ id: "a", partyType: "seller" as const, partyId: "seller-1", shareBps: 10_000, agreement: "not-required" as const }] };
  assert.ok(previewFundingPlanIssues(storeSeller, "single-store").issues.includes("funding-identity"));
});

/* ————————————————————— G10 / G11 ————————————————————— */

test("G11: new Items/Participation/Funding/Rules copy exists centrally in fa/en/ru and benefits drafts stay neutral", () => {
  const keys = [
    "navItems", "navParticipationFunding", "itemsTitle", "itemsModeAll", "itemsModeDirect", "itemsModeDynamic",
    "scopeMissing", "scopeSetPriceSelectionMissing", "rulesTitle", "rulesAdd", "rulesDuplicate", "rulesDelete",
    "conditionsItemScopeNote", "conditionsQualifiesFromItems", "participationTitle", "participationFixtureNote",
    "participationIssueNoAccepted", "giftValuationTitle", "giftValuationSupplierPending", "simParticipationTitle",
  ] as const;
  for (const culture of ["fa-IR", "en-US", "ru-RU", "de-DE"]) {
    const messages = promotionPreviewMessagesFor(culture) as Record<string, string>;
    for (const key of keys) assert.ok(messages[key] && messages[key]!.length > 0, `${culture}:${key}`);
  }
  // fa/en/ru are genuinely distinct resources
  assert.notEqual(promotionPreviewMessagesFor("fa-IR").itemsTitle, promotionPreviewMessagesFor("en-US").itemsTitle);
  assert.notEqual(promotionPreviewMessagesFor("ru-RU").itemsTitle, promotionPreviewMessagesFor("en-US").itemsTitle);
  // benefit drafts keep explicit neutral values; scope-managed validation no longer requires legacy target mode
  const percent = previewNewBenefitDraft("percentage", "b1", true) as Extract<PreviewReward, { kind: "line-percentage" }>;
  assert.equal(percent.design?.targetMode, "matched");
  const scoped = { ...percent, percentageBps: 1000 };
  assert.deepEqual(previewBenefitBlockingIssues(scoped, { currency: "IRR", scopeManaged: true }), []);
  assert.ok(previewBenefitBlockingIssues(scoped, { currency: "IRR" }).length === 0);
  assert.equal(previewRewardTargetMode(scoped), "matched");
  // SetPrice draft without legacy rows validates via scope, not reward.design.offerSelection
  const setPrice = previewNewBenefitDraft("set-price", "sp", true) as Extract<PreviewReward, { kind: "line-target-price" }>;
  assert.deepEqual(previewBenefitBlockingIssues({ ...setPrice, priceMinor: 500_000 }, { currency: "IRR", scopeManaged: true }), []);
  assert.ok(previewBenefitBlockingIssues({ ...setPrice, priceMinor: 500_000 }, { currency: "IRR" }).includes("selection-missing"));
});

test("G11: new Items/Rules/Participation/Funding sources stay language-neutral and use central copy", () => {
  const fundingFiles = ["preview-funding.tsx", "preview-funding-plans.tsx", "preview-funding-gift-valuation.tsx", "preview-funding-participation.tsx", "preview-funding-labels.ts", "preview-funding-model.ts"];
  const files = ["preview-items-tab.tsx", "preview-rule-bar.tsx", ...fundingFiles, "preview-model-item-scope.ts", "preview-model-rules.ts", "preview-model-participation.ts"];
  for (const file of files) {
    const source = readFileSync(new URL("./" + file, import.meta.url), "utf8");
    assert.doesNotMatch(source, /\.startsWith\(\s*["'](?:fa|en|ru)["']\s*\)/, file + " must not use binary language branches");
    assert.doesNotMatch(source, /\b(?:locale|culture|language)\s*===?\s*["'](?:fa|en|ru)["']/, file + " must not use binary language branches");
    if (file.endsWith(".tsx")) assert.doesNotMatch(source, /["'](?![۰-۹٠-٩])[آ-یءأؤإئ]{4,}/, file + " must not hardcode Persian copy");
  }
  const items = readFileSync(new URL("./preview-items-tab.tsx", import.meta.url), "utf8");
  assert.match(items, /promotionPreviewMessagesFor\(/, "Items tab must read central preview copy");
  assert.doesNotMatch(items, /\blabels\s*(?:\?\.)?\s*\[/, "Items tab must not index translated labels directly");
  for (const file of ["preview-funding-labels.ts", "preview-funding-gift-valuation.tsx"]) {
    const source = readFileSync(new URL("./" + file, import.meta.url), "utf8");
    assert.match(source, /resolveRegistryFixtureLabel\(/, file + " must use the shared label resolver");
  }
  for (const file of fundingFiles) {
    const source = readFileSync(new URL("./" + file, import.meta.url), "utf8");
    assert.doesNotMatch(source, /\blabels\s*(?:\?\.)?\s*\[/, file + " must not index translated labels directly");
  }
});


test("OWNER UAT-02: scoped price visibility counts priceable Offer identities, including bundles, at 1..60", () => {
  const state = (count: number): ItemScopeResolutionState => ({ status: "ready", result: {
    status: "valid", issueCodes: [], fingerprint: "fp", productCount: count, offerCount: count, sellerCount: 1, products: [], sellerIds: [], eligibleOfferCount: null, ineligibleOfferCount: null, quantityDecimalPlaces: 0,
  } });
  assert.equal(scopedPriceAvailable(allScope(), state(0)), false);
  assert.equal(scopedPriceAvailable(allScope(), state(1)), true);
  assert.equal(scopedPriceAvailable(allScope(), state(20)), true);
  assert.equal(scopedPriceAvailable(allScope(), state(60)), true);
  assert.equal(scopedPriceAvailable(allScope(), state(61)), false);
  assert.equal(scopedPriceAvailable(allScope(), { status: "loading" }), false);
  assert.equal(scopedPriceAvailable(previewEmptyItemScope(), state(1)), false);
  const mixed = { ...directScope(["a"]), bundleIds: ["bundle-combo-shared-1"] };
  assert.equal(scopedPriceAvailable(mixed, state(59)), true);
  assert.equal(scopedPriceAvailable(mixed, state(60)), false);
  const bundleOnly = { ...directScope([]), bundleIds: ["bundle-combo-shared-1"] };
  assert.equal(scopedPriceAvailable(bundleOnly, { status: "unconfigured" }), true);
});

test("OWNER UAT-02: price rows must match current scope, strict reduction, identity, currency and seller", () => {
  const draft = previewNewBenefitDraft("set-price", "price", false);
  const rows: ScopedPriceRow[] = [
    { kind: "offer", id: "a", label: "A", detail: "", currentMinor: 1_000_000, currency: "IRR", sellerId: "s1" },
    { kind: "offer", id: "b", label: "B", detail: "", currentMinor: 2_000_000, currency: "IRR", sellerId: "s2" },
  ];
  assert.equal(scopedPriceValid(1_000_000, rows[0]!.currentMinor), false);
  assert.equal(scopedPriceValid(1_000_000, rows[1]!.currentMinor), true);
  const good = scopedPriceDraft(draft, rows, { "offer:a": 900_000, "offer:b": 1_000_000 }, "scope-1");
  assert.deepEqual(previewBenefitBlockingIssues(good, { currency: "IRR", scopeManaged: true }), []);
  assert.equal(scopedPriceDraftMatches(good, rows, "scope-1"), true);
  assert.equal(scopedPriceDraftMatches(good, rows, "scope-2"), false);
  assert.equal(scopedPriceDraftMatches(good, [{ ...rows[0]!, currentMinor: 850_000 }, rows[1]!], "scope-1"), false);
  assert.equal(scopedPriceDraftMatches(good, [{ ...rows[0]!, id: "c" }, rows[1]!], "scope-1"), false);
  const bad = scopedPriceDraft(draft, rows, { "offer:a": 1_000_000, "offer:b": 1_000_000 }, "scope-1");
  assert.ok(previewBenefitBlockingIssues(bad, { currency: "IRR", scopeManaged: true }).includes("price-exceeds-current"));
  assert.equal(scopedPriceDraftMatches(bad, rows, "scope-1"), false);
});

test("OWNER UAT-02: repeat total fixed amount by purchased eligible units, not product types or rows", () => {
  const scope = directScope(["a", "b", "c"]);
  const cart = cartOf([line({ offerId: "a", price: 1_000_000, quantity: 2 }), line({ offerId: "b", price: 1_000_000, quantity: 3 }), line({ offerId: "c", price: 1_000_000, quantity: 4 }), line({ offerId: "other", price: 1_000_000, quantity: 10 })]);
  const base: Extract<PreviewReward, { kind: "line-fixed" }> = { id: "f", kind: "line-fixed", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, amountMinor: 50_000, target: { kind: "all" }, design: { amountBasis: "total", repeatEnabled: true, repeatStep: 3 } };
  const discount = (reward: PreviewReward) => previewSimulate({ campaigns: [scopedCampaign([{ id: "r", rewards: [reward], itemScope: scope }])], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor;
  assert.equal(discount(base), 150_000);
  assert.equal(discount({ ...base, design: { ...base.design, repeatCap: 2 } }), 100_000);
  assert.equal(discount({ ...base, design: { ...base.design, repeatStep: 10 } }), 0);
  assert.equal(discount({ ...base, design: { amountBasis: "total", repeatEnabled: false } }), 50_000);
  assert.equal(discount({ ...base, design: { amountBasis: "per-unit" } }), 450_000);
});

import assert from "node:assert/strict";
import test from "node:test";
import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import {
  PREVIEW_FULL_PLATFORM_FUNDING, previewNewGroup, previewSimulate, previewSimulationIsConsistent,
  type PreviewCampaign, type PreviewReward,
} from "./preview-model.ts";
import type { PreviewCartFixture, PreviewCartLine } from "./preview-model-cart.ts";
import type { PreviewFacts } from "./preview-model-eval.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import { previewEmptyItemScope, previewEmptySelectorGroup } from "./preview-model-item-scope.ts";
import {
  GIFT_BUNDLE_CONTRACT, GIFT_INVENTORY_CONTRACT, GIFT_OFFER_CONTRACT, PREVIEW_GIFT_CANDIDATE_PAGE_SIZE,
  PREVIEW_GIFT_HARNESS_LABEL, PREVIEW_GIFT_ITEMS_VERSION, PREVIEW_GIFT_MAX_ITEMS, PREVIEW_GIFT_SELECTED_PAGE_SIZE,
  UNIFIED_GIFT_CONTRACT, createGiftHarnessSelectionAdapter, createGiftSelectionAdapter,
  previewBundleGiftAvailability, previewCustomerGiftChoice, previewCustomerGiftChoiceAvailableKeys,
  previewGiftCandidateAvailability, previewGiftCandidateFromItem, previewGiftCandidateIssues, previewGiftCandidateKey,
  previewGiftCandidatePageOf, previewGiftBundleKey, previewGiftItemFromCandidate, previewGiftItemHasPriceField,
  previewGiftItemsIssues, previewGiftMergeSelection, previewGiftOfferContractAvailable, previewGiftOfferKey,
  previewGiftQuantityIssues, previewGiftRemoveItem, previewGiftRepeatMultiplier, previewGiftSelectedPageCount,
  previewGiftSelectedPageOf, previewGiftSelectionValidate, previewGiftSetQuantity, previewGiftV2Issues,
  previewGiftBundleContractAvailable, previewGiftInventoryContractAvailable,
  type PreviewGiftBundleCandidate, type PreviewGiftCandidate, type PreviewGiftItem, type PreviewGiftOfferCandidate,
} from "./preview-gift-candidates.ts";
import { previewComputeReward, type PreviewRewardContext } from "./preview-model-rewards.ts";
import {
  previewGiftValuationAuthority, previewGiftValuationIssues, previewMaterialTermsFingerprint,
  previewParticipationScope,
} from "./preview-model-participation.ts";
import { previewBenefitDesignIssues, previewFundingPlanFor } from "./preview-model-final-preview.ts";

/* ————————————————————— fixtures ————————————————————— */

function offerCandidate(id: string, overrides: Partial<PreviewGiftOfferCandidate> = {}): PreviewGiftOfferCandidate {
  return {
    kind: "offer", key: previewGiftOfferKey(id), offerId: id, variantLabel: "Default",
    productTitle: `Product ${id}`, sellerId: "seller-1", sellerName: "Seller 1",
    capability: "gift-only", authorization: "authorized", availability: "available",
    quantityPrecision: 0, ...overrides,
  };
}

function bundleCandidate(id: string, revision = 1, overrides: Partial<PreviewGiftBundleCandidate> = {}): PreviewGiftBundleCandidate {
  return {
    kind: "bundle", key: previewGiftBundleKey(id, revision), bundleId: id, bundleRevision: revision,
    variantLabel: null, productTitle: `Bundle ${id}`, sellerId: "seller-1", sellerName: "Seller 1",
    capability: "gift-only", authorization: "authorized", availability: "available",
    components: [
      { offerId: "comp-1", quantity: 1, availability: "available" },
      { offerId: "comp-2", quantity: 2, availability: "available" },
    ],
    ...overrides,
  };
}

function itemOf(candidate: PreviewGiftCandidate, quantity = 1, fixtureAllowed = false): PreviewGiftItem {
  const item = previewGiftItemFromCandidate(candidate, quantity, fixtureAllowed);
  assert.ok(item, `expected item for ${candidate.key}`);
  return item;
}

function lineOf(offerId: string, quantity: number, unitPriceMinor = 100_000): PreviewCartLine {
  return {
    id: `line-${offerId}`, offerId, variantId: `variant-${offerId}`, categoryId: "cat-general", brandId: "brand-general",
    sellerPartyId: "seller-a", unitPriceMinor, quantity, titles: { fa: offerId },
  };
}

function factsOf(lines: readonly PreviewCartLine[]): PreviewFacts {
  return {
    offerIds: lines.map((line) => line.offerId),
    variantIds: [...new Set(lines.map((line) => line.variantId))],
    categoryIds: ["cat-general"], brandIds: ["brand-general"], sellerPartyIds: ["seller-a"],
    organizationPartyIds: [], couponCodes: [], market: "IR", salesChannel: "online", currency: "IRR",
    customerSegment: "all", membershipTier: "all", firstPurchase: false, lifetimeOrderCount: 0,
    lifetimeSpendMinor: 0, cartSubtotalMinor: lines.reduce((sum, line) => sum + line.unitPriceMinor * line.quantity, 0),
    itemCount: lines.length, quantity: lines.reduce((sum, line) => sum + line.quantity, 0),
    shippingMethod: "standard", paymentMethod: "cash", dayOfWeek: "saturday",
  };
}

function contextOf(lines: readonly PreviewCartLine[], extra: Partial<PreviewRewardContext> = {}): PreviewRewardContext {
  return {
    lines,
    cartSubtotalMinor: lines.reduce((sum, line) => sum + line.unitPriceMinor * line.quantity, 0),
    shippingCostMinor: 0,
    facts: factsOf(lines),
    ...extra,
  };
}

function giftReward(design: NonNullable<Extract<PreviewReward, { kind: "gift-line" }>["design"]>, extra: Partial<Extract<PreviewReward, { kind: "gift-line" }>> = {}): Extract<PreviewReward, { kind: "gift-line" }> {
  return {
    id: "gift-1", kind: "gift-line", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
    giftMode: "different", triggerQty: 1, giftVariantId: "legacy-variant-sample", giftQty: 1,
    giftUnitPriceMinor: 500_000, inventoryPolicy: "reserve", target: { kind: "all" },
    design: { giftVersion: PREVIEW_GIFT_ITEMS_VERSION, ...design },
    ...extra,
  };
}

function trueCondition(id: string) {
  return previewNewGroup(`g-${id}`, "all", [{
    kind: "predicate" as const, id: `p-${id}`, field: "cartSubtotal" as const, operator: "gte" as const,
    value: { kind: "number" as const, from: 0, to: null },
  }]);
}

function allScope(): PreviewItemScope {
  return { mode: "all", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
}

function campaignWith(
  rules: Array<{ id: string; rewards: PreviewReward[]; itemScope?: PreviewItemScope }>,
  patch: Partial<PreviewCampaign> = {},
): PreviewCampaign {
  const base = previewTemplateSeed("P01", "gifts-unified-test")!;
  const built = rules.map((rule) => ({
    id: rule.id, name: rule.id, condition: trueCondition(rule.id), rewards: rule.rewards,
    itemScope: rule.itemScope ?? previewEmptyItemScope(),
  }));
  return {
    ...base,
    status: "active", stacking: "stackable", currencyCode: "IRR",
    validFrom: "2026-01-01T00:00:00Z", validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto", couponCode: null, ownerSellerId: null,
    scope: undefined, qualifyingScope: undefined, benefitScope: undefined,
    rules: built, activeRuleId: built[0]?.id ?? "",
    condition: built[0]?.condition ?? previewNewGroup("g-empty"),
    rewards: built[0]?.rewards ?? [],
    ...patch,
  };
}

function cartOf(lines: PreviewCartLine[]): PreviewCartFixture {
  return { ...previewCart("cart-single"), lines, shippingCostMinor: 0 };
}
/* ————————————————————— all-gifts evaluation ————————————————————— */

test("UNIFIED GIFTS all-gifts evaluation awards every configured gift with no cash discount and pending contract fails closed", () => {
  const offer = itemOf(offerCandidate("o1", { provenance: { supplyRef: "sup-o1", valuationRef: "val-o1", fundingRef: "fund-o1" } }), 2);
  const bundle = itemOf(bundleCandidate("b1", 3), 1);
  const reward = giftReward({ giftItems: [offer, bundle] });
  const lines = [lineOf("cart-offer-1", 4)];

  const pending = previewComputeReward(reward, contextOf(lines));
  assert.equal(pending.benefitMinor, 0);
  assert.deepEqual(pending.lineAllocations, []);
  assert.equal(pending.funding.platformMinor + pending.funding.sellerMinor + pending.funding.partnerMinor, 0);
  assert.equal(pending.giftItems?.length, 2);
  assert.ok(pending.giftItems?.every((award) => award.authorization === "pending"));
  assert.equal(pending.giftRepeatSets, 1);
  assert.ok(pending.evidence.includes("gift-contract-pending"));
  assert.ok(pending.evidence.includes("gift-once"));
  assert.ok(pending.evidence.includes("gift-value-excluded-from-cash-discount"));
  assert.ok(pending.evidence.includes("gift-version:2"));
  assert.ok(pending.evidence.includes("zero-benefit"));

  const authorized = previewComputeReward(reward, contextOf(lines, { giftContractAvailable: true }));
  assert.equal(authorized.benefitMinor, 0);
  assert.ok(authorized.giftItems?.every((award) => award.authorization === "authorized"));
  assert.equal(authorized.evidence.includes("gift-contract-pending"), false);
  assert.deepEqual(authorized.giftItems?.map((award) => award.quantity), [2, 1]);
  assert.equal(authorized.giftItems?.[0]?.provenance?.supplyRef, "sup-o1");
  assert.equal(authorized.giftItems?.[1]?.bundleRevision, 3);
  assert.equal(authorized.giftItems?.[1]?.bundleId, "b1");

  // Legacy scalar price fields never leak into v2 cash discount or benefit.
  const highLegacyPrice = giftReward({ giftItems: [offer] }, { giftUnitPriceMinor: 9_999_999, giftQty: 5 });
  assert.equal(previewComputeReward(highLegacyPrice, contextOf(lines, { giftContractAvailable: true })).benefitMinor, 0);

  // Repeating multiplies every configured row by completed eligible purchase intervals.
  const repeating = giftReward({ giftItems: [offer, bundle], repeatEnabled: true, repeatStep: 3, repeatCap: null });
  const repeated = previewComputeReward(repeating, contextOf([lineOf("cart-offer-1", 7)], { giftContractAvailable: true }));
  assert.equal(repeated.giftRepeatSets, 2);
  assert.deepEqual(repeated.giftItems?.map((award) => award.quantity), [4, 2]);
  assert.ok(repeated.evidence.includes("gift-repeat-sets:2"));

  const capped = previewComputeReward(
    giftReward({ giftItems: [offer, bundle], repeatEnabled: true, repeatStep: 3, repeatCap: 1 }),
    contextOf([lineOf("cart-offer-1", 7)], { giftContractAvailable: true }),
  );
  assert.equal(capped.giftRepeatSets, 1);
  assert.deepEqual(capped.giftItems?.map((award) => award.quantity), [2, 1]);
  assert.ok(capped.evidence.includes("gift-repeat-cap-applied"));

  // Fewer eligible items than one interval => no completed interval and no gifts.
  const noInterval = previewComputeReward(
    giftReward({ giftItems: [offer, bundle], repeatEnabled: true, repeatStep: 3 }),
    contextOf([lineOf("cart-offer-1", 2)], { giftContractAvailable: true }),
  );
  assert.equal(noInterval.giftItems, undefined);
  assert.equal(noInterval.benefitMinor, 0);
  assert.ok(noInterval.evidence.includes("gift-repeat-no-completed-interval"));
  assert.ok(noInterval.evidence.includes("gift-repeat-sets:0"));

  // Trusted precision is honored when repeating (1.25 * 2 = 2.5), never silently rounded.
  const fractionalOffer = itemOf(offerCandidate("o-frac", { quantityPrecision: 2 }), 1.25);
  const fractionalBundle = itemOf(bundleCandidate("b-frac"), 1);
  const fractionReward = giftReward({ giftItems: [fractionalOffer, fractionalBundle], repeatEnabled: true, repeatStep: 3 });
  const fractionalResult = previewComputeReward(fractionReward, contextOf([lineOf("cart-offer-1", 6)], { giftContractAvailable: true }));
  assert.equal(fractionalResult.giftRepeatSets, 2);
  assert.deepEqual(fractionalResult.giftItems?.map((award) => award.quantity), [2.5, 2]);

  // Invalid repeat metadata and unsupported precision metadata fail closed with no awards.
  const invalidStep = previewComputeReward(
    giftReward({ giftItems: [offer], repeatEnabled: true, repeatStep: 0 }),
    contextOf(lines, { giftContractAvailable: true }),
  );
  assert.equal(invalidStep.giftItems, undefined);
  assert.ok(invalidStep.evidence.some((entry) => entry === "gift-invalid:gift-repeat-step-invalid"));
  const badPrecision = previewComputeReward(
    giftReward({ giftItems: [{ ...offer, quantityPrecision: 7 }] }),
    contextOf(lines, { giftContractAvailable: true }),
  );
  assert.equal(badPrecision.giftItems, undefined);
  assert.ok(badPrecision.evidence.includes("gift-invalid:gift-quantity-metadata-unsupported"));

  // Only eligible scope lines count toward completed intervals.
  const scoped = previewComputeReward(
    giftReward({ giftItems: [offer], repeatEnabled: true, repeatStep: 3 }),
    contextOf([lineOf("offer-a", 3), lineOf("offer-b", 9)], { giftContractAvailable: true, scopeOfferIds: new Set(["offer-a"]) }),
  );
  assert.equal(scoped.giftRepeatSets, 1);
  const unscoped = previewComputeReward(
    giftReward({ giftItems: [offer], repeatEnabled: true, repeatStep: 3 }),
    contextOf([lineOf("offer-a", 3), lineOf("offer-b", 9)], { giftContractAvailable: true }),
  );
  assert.equal(unscoped.giftRepeatSets, 4);
});

/* ————————————————————— customer-choice evaluation ————————————————————— */

test("UNIFIED GIFTS customer choice awards exactly one Offer OR one complete Bundle (quantity 1) and revalidates inventory", () => {
  const o1 = offerCandidate("o1", { provenance: { supplyRef: "sup-o1", valuationRef: "val-o1" } });
  const o2 = offerCandidate("o2");
  const b1 = bundleCandidate("b1", 1);
  const authored = [itemOf(o1), itemOf(o2), itemOf(b1)];
  const current = [o1, o2, b1];

  assert.deepEqual(previewCustomerGiftChoiceAvailableKeys(authored, current), ["offer:o1", "offer:o2", "bundle:b1@1"]);
  // Production contract missing => rejected pending contract (never a fabricated award).
  const pendingContract = previewCustomerGiftChoice(authored, current, ["offer:o1"]);
  assert.equal(pendingContract.status, "rejected");
  assert.equal(pendingContract.status === "rejected" && pendingContract.code, "gift-contract-pending");

  const noSelection = previewCustomerGiftChoice(authored, current, [], { contractAvailable: true });
  assert.equal(noSelection.status === "rejected" && noSelection.code, "gift-choice-required");
  assert.deepEqual(noSelection.availableKeys, ["offer:o1", "offer:o2", "bundle:b1@1"]);

  const singleOffer = previewCustomerGiftChoice(authored, current, ["offer:o1"], { contractAvailable: true, fixtureAllowed: true });
  assert.equal(singleOffer.status, "awarded");
  if (singleOffer.status === "awarded") {
    assert.equal(singleOffer.kind, "offer");
    assert.equal(singleOffer.offerId, "o1");
    assert.equal(singleOffer.awardQuantity, 1);
    assert.equal(singleOffer.completeBundle, false);
    assert.equal(singleOffer.item.quantity, 1);
    assert.equal(singleOffer.provenance?.valuationRef, "val-o1");
    assert.ok(singleOffer.evidence.includes("gift-choice-awarded:quantity=1"));
    assert.ok(singleOffer.evidence.includes("gift-choice-single-offer"));
  }

  const completeBundle = previewCustomerGiftChoice(authored, current, ["bundle:b1@1"], { contractAvailable: true });
  assert.equal(completeBundle.status, "awarded");
  if (completeBundle.status === "awarded") {
    assert.equal(completeBundle.kind, "bundle");
    assert.equal(completeBundle.bundleId, "b1");
    assert.equal(completeBundle.bundleRevision, 1);
    assert.equal(completeBundle.awardQuantity, 1);
    assert.equal(completeBundle.completeBundle, true);
    assert.equal(completeBundle.item.quantity, 1);
    assert.equal(completeBundle.item.bundleRevision, 1);
    assert.equal(completeBundle.provenance?.bundleRevisionRef, "b1@1");
    assert.ok(completeBundle.evidence.includes("gift-choice-complete-bundle"));
    assert.ok(completeBundle.evidence.some((entry) => entry.startsWith("gift-choice-awarded")));
  }

  const multiple = previewCustomerGiftChoice(authored, current, ["offer:o1", "offer:o2"], { contractAvailable: true });
  assert.equal(multiple.status === "rejected" && multiple.code, "gift-choice-multiple");
  const notAuthored = previewCustomerGiftChoice(authored, current, ["offer:nope"], { contractAvailable: true });
  assert.equal(notAuthored.status === "rejected" && notAuthored.code, "gift-choice-not-allowed");

  // Out-of-stock current candidate is excluded; no auto-substitution occurs, alternative eligible allowed.
  const outOfStock = [offerCandidate("o1", { availability: "unavailable" }), o2, b1];
  assert.deepEqual(previewCustomerGiftChoiceAvailableKeys(authored, outOfStock), ["offer:o2", "bundle:b1@1"]);
  const rejectedO1 = previewCustomerGiftChoice(authored, outOfStock, ["offer:o1"], { contractAvailable: true });
  assert.equal(rejectedO1.status === "rejected" && rejectedO1.code, "gift-choice-unavailable");
  assert.equal(rejectedO1.status, "rejected"); // never substituted with o2
  const alternate = previewCustomerGiftChoice(authored, outOfStock, ["offer:o2"], { contractAvailable: true });
  assert.equal(alternate.status, "awarded");
  // Authoring retains an authorized candidate that is temporarily out of stock (structural validation still passes).
  assert.deepEqual(previewGiftV2Issues({ giftMode: "choice", items: [itemOf(outOfStock[0]!, 1), itemOf(o2, 1)], chooseCount: 1 }), []);

  // Every candidate unavailable => explicit "no available gift" (with or without a selection).
  const noneAvailable = [offerCandidate("o1", { availability: "unavailable" }), offerCandidate("o2", { availability: "unavailable" })];
  const noneAuthored = [itemOf(o1), itemOf(o2)];
  assert.deepEqual(previewCustomerGiftChoiceAvailableKeys(noneAuthored, noneAvailable), []);
  const noGift = previewCustomerGiftChoice(noneAuthored, noneAvailable, ["offer:o1"], { contractAvailable: true });
  assert.equal(noGift.status === "rejected" && noGift.code, "gift-choice-unavailable");
  const noGiftEmpty = previewCustomerGiftChoice(noneAuthored, noneAvailable, [], { contractAvailable: true });
  assert.equal(noGiftEmpty.status === "rejected" && noGiftEmpty.code, "gift-choice-none-available");

  // Complete bundle composition gate: one unavailable component rejects the whole bundle.
  const incompleteBundle = bundleCandidate("b1", 1, { components: [
    { offerId: "comp-1", quantity: 1, availability: "available" },
    { offerId: "comp-2", quantity: 2, availability: "unavailable" },
  ] });
  const incomplete = previewCustomerGiftChoice([itemOf(b1)], [incompleteBundle], ["bundle:b1@1"], { contractAvailable: true });
  assert.equal(incomplete.status === "rejected" && incomplete.code, "gift-choice-bundle-incomplete");
  assert.equal(incomplete.status, "rejected");
  const unknownComponent = bundleCandidate("b1", 1, { components: [
    { offerId: "comp-1", quantity: 1, availability: "available" },
    { offerId: "comp-2", quantity: 2, availability: "unknown" },
  ] });
  const unknownResult = previewCustomerGiftChoice([itemOf(b1)], [unknownComponent], ["bundle:b1@1"], { contractAvailable: true });
  assert.equal(unknownResult.status === "rejected" && unknownResult.code, "gift-choice-unavailable");
  assert.ok(unknownResult.status === "rejected" && unknownResult.availableKeys.length === 0);
  const unavailableBundle = bundleCandidate("b1", 1, { availability: "unavailable" });
  const bundleOut = previewCustomerGiftChoice([itemOf(b1)], [unavailableBundle], ["bundle:b1@1"], { contractAvailable: true });
  assert.equal(bundleOut.status === "rejected" && bundleOut.code, "gift-choice-unavailable");

  // Stale bundle revision in the current view is rejected explicitly.
  const stale = previewCustomerGiftChoice([itemOf(b1)], [bundleCandidate("b1", 2)], ["bundle:b1@1"], { contractAvailable: true });
  assert.equal(stale.status === "rejected" && stale.code, "gift-choice-stale-revision");

  // Unauthorized current candidate is rejected and excluded.
  const unauthorizedCurrent = [offerCandidate("o1", { authorization: "pending" }), o2];
  assert.deepEqual(previewCustomerGiftChoiceAvailableKeys([itemOf(o1), itemOf(o2)], unauthorizedCurrent), ["offer:o2"]);
  const unauthorized = previewCustomerGiftChoice([itemOf(o1)], unauthorizedCurrent, ["offer:o1"], { contractAvailable: true });
  assert.equal(unauthorized.status === "rejected" && unauthorized.code, "gift-choice-unauthorized");

  // Fixture-gated choice requires the explicit isolated harness switch.
  const fixtureOffer = offerCandidate("f1", { fixtureLabel: PREVIEW_GIFT_HARNESS_LABEL });
  const fixtureItem = itemOf(fixtureOffer, 1, true);
  const fixtureRejected = previewCustomerGiftChoice([fixtureItem], [fixtureOffer], ["offer:f1"], { contractAvailable: true });
  assert.equal(fixtureRejected.status === "rejected" && fixtureRejected.code, "gift-fixture-not-allowed");
  const fixtureAwarded = previewCustomerGiftChoice([fixtureItem], [fixtureOffer], ["offer:f1"], { contractAvailable: true, fixtureAllowed: true });
  assert.equal(fixtureAwarded.status, "awarded");
  assert.equal(fixtureAwarded.status === "awarded" && fixtureAwarded.fixtureLabel, PREVIEW_GIFT_HARNESS_LABEL);
});

test("UNIFIED GIFTS choice reward evaluation fixes selection/award count and rejects invalid definitions", () => {
  const o1 = offerCandidate("o1", { provenance: { supplyRef: "sup-o1" } });
  const b1 = bundleCandidate("b1", 2);
  const authored = [itemOf(o1), itemOf(b1)];
  const current = [o1, b1];
  const reward = giftReward({ giftItems: authored }, { giftMode: "choice", chooseCount: 1 });
  const lines = [lineOf("cart-offer-1", 3)];

  const pending = previewComputeReward(reward, contextOf(lines));
  assert.equal(pending.giftChoice?.status, "pending");
  assert.equal(pending.giftChoice?.code, "BLOCKED_GIFT_OFFER_CONTRACT");
  assert.equal(pending.benefitMinor, 0);
  assert.equal(pending.giftItems, undefined);
  assert.ok(pending.evidence.includes("gift-contract-pending"));
  assert.ok(pending.evidence.includes("gift-value-excluded-from-cash-discount"));

  const offerAward = previewComputeReward(reward, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: ["offer:o1"], giftCurrentCandidates: current,
  }));
  assert.equal(offerAward.giftChoice?.status, "awarded");
  assert.equal(offerAward.giftChoice?.awardQuantity, 1);
  assert.equal(offerAward.giftChoice?.completeBundle, false);
  assert.equal(offerAward.giftChoice?.award?.kind, "offer");
  assert.equal(offerAward.giftChoice?.award?.quantity, 1);
  assert.equal(offerAward.giftChoice?.award?.provenance?.supplyRef, "sup-o1");
  assert.equal(offerAward.benefitMinor, 0);
  assert.equal(offerAward.giftItems, undefined);

  const bundleAward = previewComputeReward(reward, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: ["bundle:b1@2"], giftCurrentCandidates: current,
  }));
  assert.equal(bundleAward.giftChoice?.status, "awarded");
  assert.equal(bundleAward.giftChoice?.completeBundle, true);
  assert.equal(bundleAward.giftChoice?.award?.kind, "bundle");
  assert.equal(bundleAward.giftChoice?.award?.bundleId, "b1");
  assert.equal(bundleAward.giftChoice?.award?.bundleRevision, 2);
  assert.equal(bundleAward.giftChoice?.award?.quantity, 1);

  const twoChoices = previewComputeReward(reward, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: ["offer:o1", "bundle:b1@2"], giftCurrentCandidates: current,
  }));
  assert.equal(twoChoices.giftChoice?.status, "rejected");
  assert.equal(twoChoices.giftChoice?.code, "gift-choice-multiple");

  const missing = previewComputeReward(reward, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: [], giftCurrentCandidates: current,
  }));
  assert.equal(missing.giftChoice?.status, "rejected");
  assert.equal(missing.giftChoice?.code, "gift-choice-required");
  assert.deepEqual(missing.giftChoice?.availableKeys, ["offer:o1", "bundle:b1@2"]);

  // Fixed definition rules fail validation before any award or substitution.
  const wrongQuantity = giftReward({ giftItems: [{ ...itemOf(o1), quantity: 2 }] }, { giftMode: "choice", chooseCount: 1 });
  const wrongQtyOutcome = previewComputeReward(wrongQuantity, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: ["offer:o1"], giftCurrentCandidates: current,
  }));
  assert.equal(wrongQtyOutcome.giftChoice?.status, "rejected");
  assert.equal(wrongQtyOutcome.giftChoice?.code, "gift-choice-quantity-not-one");
  assert.equal(wrongQtyOutcome.giftChoice?.availableKeys.length, 0);

  const wrongChooseCount = giftReward({ giftItems: authored }, { giftMode: "choice", chooseCount: 2 });
  const chooseCountOutcome = previewComputeReward(wrongChooseCount, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: ["offer:o1"], giftCurrentCandidates: current,
  }));
  assert.equal(chooseCountOutcome.giftChoice?.code, "gift-choice-count-invalid");

  const repeatChoice = giftReward({ giftItems: authored, repeatEnabled: true, repeatStep: 2 }, { giftMode: "choice", chooseCount: 1 });
  const repeatOutcome = previewComputeReward(repeatChoice, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: ["offer:o1"], giftCurrentCandidates: current,
  }));
  assert.equal(repeatOutcome.giftChoice?.code, "gift-choice-repeat-not-allowed");

  // Fixture-gated choice fails closed unless the explicit isolated harness flag is present.
  const fixtureOffer = offerCandidate("f1", { fixtureLabel: PREVIEW_GIFT_HARNESS_LABEL });
  const fixtureReward = giftReward({ giftItems: [itemOf(fixtureOffer, 1, true)] }, { giftMode: "choice", chooseCount: 1 });
  const fixtureBlocked = previewComputeReward(fixtureReward, contextOf(lines, {
    giftContractAvailable: true, giftSelectedKeys: ["offer:f1"], giftCurrentCandidates: [fixtureOffer],
  }));
  assert.equal(fixtureBlocked.giftChoice?.status, "rejected");
  assert.equal(fixtureBlocked.giftChoice?.code, "gift-fixture-not-allowed");
  const fixtureAllowed = previewComputeReward(fixtureReward, contextOf(lines, {
    giftContractAvailable: true, giftFixtureAllowed: true, giftSelectedKeys: ["offer:f1"], giftCurrentCandidates: [fixtureOffer],
  }));
  assert.equal(fixtureAllowed.giftChoice?.status, "awarded");
  assert.equal(fixtureAllowed.giftChoice?.award?.fixtureLabel, PREVIEW_GIFT_HARNESS_LABEL);
});

/* ————————————————————— integration: design guards, funding, participation ————————————————————— */

test("UNIFIED GIFTS design guards skip legacy gift checks for v2 and simulation never discounts payable", () => {
  const offer = itemOf(offerCandidate("o1"), 2);
  const v2Same = giftReward({ giftItems: [offer] }, { giftMode: "same" });
  assert.equal(previewBenefitDesignIssues(v2Same).includes("legacy-same-gift"), false);
  const legacySame: PreviewReward = {
    id: "legacy-gift", kind: "gift-line", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING },
    giftMode: "same", triggerQty: 1, giftVariantId: "sample-offer-1001", giftQty: 1, giftUnitPriceMinor: 1000,
    inventoryPolicy: "reserve", target: { kind: "all" },
  };
  assert.ok(previewBenefitDesignIssues(legacySame).includes("legacy-same-gift"));
  const v2Choice = giftReward({ giftItems: [offer] }, { giftMode: "choice", chooseCount: 2 });
  assert.equal(previewBenefitDesignIssues(v2Choice).includes("gift-choice"), false);
  // Legacy choice with incomplete options still flags the legacy guard.
  const legacyChoice: PreviewReward = {
    ...legacySame, giftMode: "choice", giftUnitPriceMinor: 1000, choices: ["sample-offer-1001"], chooseCount: 3,
  };
  assert.ok(previewBenefitDesignIssues(legacyChoice).includes("gift-choice"));

  const reward = giftReward({ giftItems: [offer] });
  const cart = cartOf([lineOf("cart-offer-1", 3, 100_000)]);
  const result = previewSimulate({ campaigns: [campaignWith([{ id: "r-gift", rewards: [reward], itemScope: allScope() }])], cart, couponCode: null, edition: "single-store" });
  assert.equal(result.order.lineDiscountMinor, 0);
  assert.equal(result.order.payableMinor, 300_000);
  assert.equal(result.funding.benefitMinor, 0);
  const fired = result.fired.find((row) => row.rewardId === "gift-1");
  assert.ok(fired);
  assert.equal(fired?.benefitMinor, 0);
  assert.equal(fired?.giftItems?.length, 1);
  assert.equal(fired?.giftItems?.[0]?.authorization, "pending");
  assert.ok(previewSimulationIsConsistent(result));
});

test("UNIFIED GIFTS v2 items drive supplier discovery, material fingerprint and valuation authority", () => {
  const offerSeller1 = itemOf(offerCandidate("o1", { sellerId: "seller-1", sellerName: "Seller 1" }), 2);
  const bundleSeller2 = itemOf(bundleCandidate("b1", 1, { sellerId: "seller-2", sellerName: "Seller 2" }), 1);
  const single = giftReward({ giftItems: [offerSeller1] });
  const mixed = giftReward({ giftItems: [offerSeller1, bundleSeller2] });
  const campaign = campaignWith([{ id: "r-gift", rewards: [mixed], itemScope: allScope() }]);
  const singleCampaign = campaignWith([{ id: "r-gift", rewards: [single], itemScope: allScope() }]);

  // Gift item sellers are discovered with the gift-supplier role (no fabricated offer lookup).
  const directCampaign = campaignWith([{
    id: "r-gift", rewards: [mixed],
    itemScope: { mode: "direct", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() },
  }]);
  const scope = previewParticipationScope(directCampaign, "marketplace-platform");
  assert.deepEqual(scope.candidates, ["seller-1", "seller-2"]);
  assert.deepEqual(scope.candidateRoles["seller-1"], ["gift-supplier"]);
  assert.deepEqual(scope.candidateRoles["seller-2"], ["gift-supplier"]);
  assert.equal(scope.candidatesPending, false);

  // Material terms fingerprint includes v2 gift items, quantities and repeat terms.
  const baseFingerprint = previewMaterialTermsFingerprint(campaign);
  const changedQuantity = campaignWith([{
    id: "r-gift", itemScope: allScope(),
    rewards: [giftReward({ giftItems: [previewGiftSetQuantity([offerSeller1], "offer:o1", 3)[0]!, bundleSeller2] })],
  }]);
  assert.notEqual(previewMaterialTermsFingerprint(changedQuantity), baseFingerprint);
  const changedRepeat = campaignWith([{
    id: "r-gift", itemScope: allScope(),
    rewards: [giftReward({ giftItems: [offerSeller1, bundleSeller2], repeatEnabled: true, repeatStep: 2 })],
  }]);
  assert.notEqual(previewMaterialTermsFingerprint(changedRepeat), baseFingerprint);
  const changedItem = campaignWith([{
    id: "r-gift", itemScope: allScope(),
    rewards: [giftReward({ giftItems: [offerSeller1, itemOf(bundleCandidate("b1", 2, { sellerId: "seller-2", sellerName: "Seller 2" }), 1)] })],
  }]);
  assert.notEqual(previewMaterialTermsFingerprint(changedItem), baseFingerprint);

  // Marketplace valuation authority iff positive effective approved funding share in that gift.
  const platform = previewGiftValuationAuthority(campaign, "marketplace-platform", mixed);
  assert.equal(platform.authority, "marketplace");
  assert.ok(platform.marketplaceShareBps > 0);
  assert.deepEqual(platform.supplierIds, ["seller-1", "seller-2"]);
  assert.deepEqual(previewGiftValuationIssues(campaign, "marketplace-platform", mixed), ["gift-valuation-missing"]);
  const valuedCampaign = campaignWith([{ id: "r-gift", rewards: [giftReward({ giftItems: [offerSeller1, bundleSeller2], giftValuationMinor: 50_000 })], itemScope: allScope() }]);
  assert.deepEqual(previewGiftValuationIssues(valuedCampaign, "marketplace-platform", valuedCampaign.rules![0]!.rewards[0]!), []);

  // Seller-funded gift: single supplier gains valuation authority; multiple suppliers are ambiguous.
  const sellerPlanSingle = { ...singleCampaign, fundingPlan: previewFundingPlanFor("seller", "marketplace-platform") };
  const supplier = previewGiftValuationAuthority(sellerPlanSingle, "marketplace-platform", single);
  assert.equal(supplier.authority, "supplier");
  assert.deepEqual(supplier.supplierIds, ["seller-1"]);
  assert.deepEqual(previewGiftValuationIssues(sellerPlanSingle, "marketplace-platform", single), ["gift-valuation-not-marketplace"]);
  const sellerPlanMixed = { ...campaign, fundingPlan: previewFundingPlanFor("seller", "marketplace-platform") };
  assert.equal(previewGiftValuationAuthority(sellerPlanMixed, "marketplace-platform", mixed).authority, "ambiguous");
  // Per-benefit funding override affects only that specific gift.
  const override = { ...sellerPlanMixed, benefitFunding: { "gift-1": previewFundingPlanFor("platform", "marketplace-platform") } };
  assert.equal(previewGiftValuationAuthority(override, "marketplace-platform", mixed).authority, "marketplace");
  // Single-store never grants marketplace authority; zero-share platform row does not either.
  assert.equal(previewGiftValuationAuthority(singleCampaign, "single-store", single).authority, "supplier");
  const zeroPlatform = {
    ...singleCampaign,
    fundingPlan: {
      mode: "shared" as const,
      allocations: [
        { id: "a1", partyType: "platform" as const, partyId: "platform", shareBps: 0, agreement: "not-required" as const },
        { id: "a2", partyType: "seller" as const, partyId: "seller-1", shareBps: 10_000, agreement: "not-required" as const },
      ],
    },
  };
  assert.equal(previewGiftValuationAuthority(zeroPlatform, "marketplace-platform", single).authority, "supplier");
});

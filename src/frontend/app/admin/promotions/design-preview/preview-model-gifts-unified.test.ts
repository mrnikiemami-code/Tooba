import assert from "node:assert/strict";
import { createGiftDesignSampleAdapter } from "./preview-gift-design-samples.ts";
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

/* ————————————————————— contracts & adapter boundary ————————————————————— */

test("UNIFIED GIFTS contracts fail closed with separate Offer/Bundle/Inventory blockers", async () => {
  assert.equal(GIFT_OFFER_CONTRACT.code, "BLOCKED_GIFT_OFFER_CONTRACT");
  assert.equal(GIFT_BUNDLE_CONTRACT.code, "BLOCKED_GIFT_BUNDLE_CONTRACT");
  assert.equal(GIFT_INVENTORY_CONTRACT.code, "BLOCKED_GIFT_INVENTORY_CONTRACT");
  assert.equal(UNIFIED_GIFT_CONTRACT.code, "BLOCKED_GIFT_OFFER_CONTRACT");
  assert.equal(UNIFIED_GIFT_CONTRACT.status, "blocked");
  assert.equal(previewGiftOfferContractAvailable(), false);
  assert.equal(previewGiftBundleContractAvailable(), false);
  assert.equal(previewGiftInventoryContractAvailable(), false);

  const adapter = createGiftSelectionAdapter();
  assert.equal(adapter.labelledFixture, false);
  const offerPage = await adapter.readPage({ source: "offer", search: "", page: 1, pageSize: PREVIEW_GIFT_CANDIDATE_PAGE_SIZE });
  assert.equal(offerPage.status, "pending");
  assert.equal(offerPage.status === "pending" && offerPage.code, "BLOCKED_GIFT_OFFER_CONTRACT");
  assert.deepEqual(offerPage.rows, []);
  const bundlePage = await adapter.readPage({ source: "bundle", search: "", page: 1, pageSize: PREVIEW_GIFT_CANDIDATE_PAGE_SIZE });
  assert.equal(bundlePage.status, "pending");
  assert.equal(bundlePage.status === "pending" && bundlePage.code, "BLOCKED_GIFT_BUNDLE_CONTRACT");
  assert.deepEqual(await adapter.resolveSelected([previewGiftOfferKey("o1")]), { status: "pending", rows: [], code: "BLOCKED_GIFT_OFFER_CONTRACT" });
  assert.deepEqual(adapter.validateSelection([offerCandidate("o1")]), { ok: false, code: "BLOCKED_GIFT_OFFER_CONTRACT" });
  const many = Array.from({ length: PREVIEW_GIFT_MAX_ITEMS + 1 }, (_, index) => offerCandidate(`o-${index}`));
  assert.deepEqual(adapter.validateSelection(many), { ok: false, code: "gift-items-limit" });
});

test("UNIFIED GIFTS labelled harness filters before paging at 20/page and keeps fixtures explicitly gated", async () => {
  assert.equal(PREVIEW_GIFT_CANDIDATE_PAGE_SIZE, 20);
  const offers = Array.from({ length: 25 }, (_, index) => offerCandidate(`o${String(index + 1).padStart(2, "0")}`, {
    productTitle: index % 5 === 0 ? `Target item ${index}` : `Product ${index}`,
  }));
  const bundles = Array.from({ length: 4 }, (_, index) => bundleCandidate(`b${index + 1}`));
  const harness = createGiftHarnessSelectionAdapter([...offers, ...bundles]);
  assert.equal(harness.labelledFixture, true);

  const first = await harness.readPage({ source: "offer", search: "", page: 1, pageSize: 50 });
  assert.equal(first.status, "ready");
  assert.equal(first.total, 25);
  assert.equal(first.rows.length, 20);
  assert.equal(first.pageSize, 20);
  assert.ok(first.rows.every((row) => row.fixtureLabel === PREVIEW_GIFT_HARNESS_LABEL));
  const second = await harness.readPage({ source: "offer", search: "", page: 2, pageSize: 20 });
  assert.equal(second.rows.length, 5);
  assert.equal(second.rows[0]?.key, "offer:o21");
  const bundlePage = await harness.readPage({ source: "bundle", search: "", page: 1, pageSize: 20 });
  assert.equal(bundlePage.rows.length, 4);
  assert.ok(bundlePage.rows.every((row) => row.kind === "bundle"));
  // Filter applies before paging: 5 target matches fit on one page with total 5.
  const searched = await harness.readPage({ source: "offer", search: "target item", page: 1, pageSize: 20 });
  assert.equal(searched.total, 5);
  assert.equal(searched.rows.length, 5);
  const crossSource = await harness.readPage({ source: "offer", search: "Bundle b", page: 1, pageSize: 20 });
  assert.equal(crossSource.total, 0);

  const selected = await harness.resolveSelected([previewGiftOfferKey("o01")]);
  assert.equal(selected.status, "pending");
  assert.equal(selected.status === "pending" && selected.code, "gift-fixture-not-allowed");
  const resolved = await harness.resolveSelected([previewGiftOfferKey("o01")], { fixtureAllowed: true });
  assert.equal(resolved.status, "ready");
  assert.equal(resolved.status === "ready" && resolved.rows[0]?.fixtureLabel, PREVIEW_GIFT_HARNESS_LABEL);
  const unknown = await harness.resolveSelected([previewGiftOfferKey("missing")], { fixtureAllowed: true });
  assert.equal(unknown.status, "unavailable");

  const labelled = first.rows[0]!;
  assert.deepEqual(harness.validateSelection([labelled]), { ok: false, code: "gift-fixture-not-allowed" });
  assert.deepEqual(harness.validateSelection([labelled], { fixtureAllowed: true }), { ok: true });
  const pending = offerCandidate("pending-1", { authorization: "pending" });
  const pendingHarness = createGiftHarnessSelectionAdapter([pending]);
  const pendingPage = await pendingHarness.readPage({ source: "offer", search: "", page: 1, pageSize: 20 });
  assert.equal(pendingPage.rows[0]?.fixtureLabel, PREVIEW_GIFT_HARNESS_LABEL);
  const pendingResolved = await pendingHarness.resolveSelected([previewGiftOfferKey("pending-1")], { fixtureAllowed: true });
  assert.equal(pendingResolved.status === "pending" && pendingResolved.code, "gift-item-unauthorized");
});

test("UNIFIED GIFTS candidate structure and availability rules", () => {
  assert.deepEqual(previewGiftCandidateIssues(offerCandidate("o1")), []);
  assert.deepEqual(previewGiftCandidateIssues(bundleCandidate("b1")), []);
  assert.ok(previewGiftCandidateIssues(offerCandidate("o1", { key: "offer:wrong" })).includes("gift-candidate-key-mismatch"));
  assert.ok(previewGiftCandidateIssues(offerCandidate("o1", { sellerName: "" })).includes("gift-candidate-seller-missing"));
  assert.ok(previewGiftCandidateIssues(offerCandidate("o1", { capability: "invalid" as never })).includes("gift-candidate-capability-invalid"));
  assert.ok(previewGiftCandidateIssues(offerCandidate("o1", { authorization: "bogus" as never })).includes("gift-candidate-authorization-invalid"));
  assert.ok(previewGiftCandidateIssues(offerCandidate("o1", { quantityPrecision: 7 })).includes("gift-candidate-offer-invalid"));
  assert.ok(previewGiftCandidateIssues(bundleCandidate("b1", 1, { components: [] })).includes("gift-candidate-bundle-invalid"));
  assert.ok(previewGiftCandidateIssues(bundleCandidate("b1", 1, { bundleRevision: 0 })).includes("gift-candidate-bundle-invalid"));
  assert.equal(previewGiftCandidateKey(offerCandidate("bundle:x@1")), "offer:bundle:x@1");
  assert.equal(previewGiftCandidateKey(bundleCandidate("x", 1)), "bundle:x@1");
  // No price fields on candidates or persisted items.
  assert.equal(previewGiftItemHasPriceField(offerCandidate("o1")), false);
  assert.equal(previewGiftItemHasPriceField(itemOf(offerCandidate("o1"))), false);
  assert.equal(previewGiftItemHasPriceField({ ...itemOf(offerCandidate("o1")), priceMinor: 10 }), true);

  // Complete bundle availability requires every required component to be available.
  assert.equal(previewBundleGiftAvailability(bundleCandidate("b1")), "available");
  const partial = bundleCandidate("b1", 1, { components: [
    { offerId: "comp-1", quantity: 1, availability: "available" },
    { offerId: "comp-2", quantity: 1, availability: "unavailable" },
  ] });
  assert.equal(previewBundleGiftAvailability(partial), "unavailable");
  assert.equal(previewGiftCandidateAvailability(partial), "unavailable");
  const unknown = bundleCandidate("b1", 1, { components: [
    { offerId: "comp-1", quantity: 1, availability: "available" },
    { offerId: "comp-2", quantity: 1, availability: "unknown" },
  ] });
  assert.equal(previewBundleGiftAvailability(unknown), "unknown");
  assert.equal(previewGiftCandidateAvailability({ ...unknown, availability: "available" }), "unknown");
  assert.equal(previewBundleGiftAvailability(bundleCandidate("b1", 1, { components: [] })), "unavailable");
});

/* ————————————————————— selection merge, limits, pagination ————————————————————— */

test("UNIFIED GIFTS merge keeps both kinds, quantities, order, provenance; choice fixes quantity 1 and 20 is the combined limit", () => {
  const o1 = offerCandidate("o1", { provenance: { supplyRef: "sup-1", valuationRef: "val-1", fundingRef: "fund-1", authorizationRef: "auth-1" } });
  const b1 = bundleCandidate("b1", 2, { provenance: { supplyRef: "bundle-sup", bundleRevisionRef: "b1-rev-2" } });
  const o2 = offerCandidate("o2");
  const o3 = offerCandidate("o3");

  const initial = previewGiftMergeSelection([], [o1, b1, o2], { mode: "all" });
  assert.ok(initial.ok);
  assert.equal(initial.items.length, 3);
  assert.equal(initial.added, 3);
  assert.deepEqual(initial.items.map((item) => item.key), ["offer:o1", "bundle:b1@2", "offer:o2"]);
  const bundleItem = initial.items[1]!;
  assert.equal(bundleItem.bundleRevision, 2);
  assert.deepEqual(bundleItem.components, b1.components);
  assert.equal(bundleItem.provenance?.bundleRevisionRef, "b1-rev-2");
  assert.deepEqual(bundleItem.components, bundleCandidate("b1", 2).components);

  // Quantity edits persist across a re-confirm; retained order stays committed, new rows append.
  const edited = previewGiftSetQuantity(previewGiftSetQuantity(initial.items, "offer:o1", 3), "bundle:b1@2", 5);
  const reconfirmed = previewGiftMergeSelection(edited, [b1, o3, o1], { mode: "all" });
  assert.ok(reconfirmed.ok);
  assert.deepEqual(reconfirmed.items.map((item) => item.key), ["offer:o1", "bundle:b1@2", "offer:o3"]);
  assert.deepEqual(reconfirmed.items.map((item) => item.quantity), [3, 5, 1]);
  assert.equal(reconfirmed.added, 1);
  assert.equal(reconfirmed.retained, 2);
  assert.equal(reconfirmed.removed, 1);
  assert.equal(reconfirmed.items[0]?.provenance?.supplyRef, "sup-1");
  assert.equal(reconfirmed.items[1]?.provenance?.supplyRef, "bundle-sup");
  const removed = previewGiftRemoveItem(reconfirmed.items, "bundle:b1@2");
  assert.deepEqual(removed.map((item) => item.key), ["offer:o1", "offer:o3"]);

  // Choice mode fixes quantity 1 for every row, even previously edited rows.
  const choice = previewGiftMergeSelection(edited, [o1, b1], { mode: "choice" });
  assert.ok(choice.ok);
  assert.deepEqual(choice.items.map((item) => item.quantity), [1, 1]);

  // Offer IDs that contain bundle-like text cannot collide with real bundle keys.
  const collidingOffer = offerCandidate("bundle:x@1");
  const realBundle = bundleCandidate("x", 1);
  assert.notEqual(collidingOffer.key, realBundle.key);
  const collisionMerge = previewGiftMergeSelection([], [collidingOffer, realBundle], { mode: "all" });
  assert.ok(collisionMerge.ok);
  assert.equal(collisionMerge.items.length, 2);
  // Different bundle revisions are distinct items (stale revision is not silently merged).
  const revisionMerge = previewGiftMergeSelection([], [bundleCandidate("x", 1), bundleCandidate("x", 2)], { mode: "all" });
  assert.ok(revisionMerge.ok);
  assert.deepEqual(revisionMerge.items.map((item) => item.key), ["bundle:x@1", "bundle:x@2"]);

  // Combined products + bundles maximum is exactly 20.
  const mixed = [
    ...Array.from({ length: 15 }, (_, index) => offerCandidate(`m-offer-${index}`)),
    ...Array.from({ length: 5 }, (_, index) => bundleCandidate(`m-bundle-${index}`)),
  ];
  const full = previewGiftMergeSelection([], mixed, { mode: "all" });
  assert.ok(full.ok);
  assert.equal(full.items.length, PREVIEW_GIFT_MAX_ITEMS);
  const overflow = previewGiftMergeSelection(full.items, [...mixed, offerCandidate("extra-1")], { mode: "all" });
  assert.equal(overflow.ok, false);
  assert.equal(!overflow.ok && overflow.code, "gift-items-limit");
  assert.equal(!overflow.ok && overflow.limit, 20);
  // Rejected confirm leaves the committed 20 untouched (pure function).
  assert.equal(full.items.length, 20);

  // Rejections: duplicate, pending, unauthorized, gated fixture.
  assert.equal(!previewGiftMergeSelection([], [o1, offerCandidate("o1")], {}).ok, true);
  const duplicate = previewGiftMergeSelection([], [o1, offerCandidate("o1")], {});
  assert.equal(!duplicate.ok && duplicate.code, "gift-duplicate-item");
  const pending = previewGiftMergeSelection([], [offerCandidate("p1", { authorization: "pending" })], {});
  assert.equal(!pending.ok && pending.code, "gift-candidate-pending");
  const unauthorized = previewGiftMergeSelection([], [offerCandidate("u1", { authorization: "unauthorized" })], {});
  assert.equal(!unauthorized.ok && unauthorized.code, "gift-candidate-unauthorized");
  const fixture = previewGiftMergeSelection([], [offerCandidate("f1", { fixtureLabel: PREVIEW_GIFT_HARNESS_LABEL })], {});
  assert.equal(!fixture.ok && fixture.code, "gift-fixture-not-allowed");
  const fixtureAllowed = previewGiftMergeSelection([], [offerCandidate("f1", { fixtureLabel: PREVIEW_GIFT_HARNESS_LABEL })], { fixtureAllowed: true });
  assert.ok(fixtureAllowed.ok);
  assert.equal(fixtureAllowed.items[0]?.fixtureLabel, PREVIEW_GIFT_HARNESS_LABEL);
  const invalid = previewGiftMergeSelection([], [offerCandidate("bad", { key: "offer:mismatch" })], {});
  assert.equal(!invalid.ok && invalid.code, "gift-candidate-invalid");

  // Persisted item round-trips to a candidate preserving authoritative bundle composition.
  const roundTrip = previewGiftCandidateFromItem(bundleItem);
  assert.equal(roundTrip.kind, "bundle");
  assert.equal(roundTrip.key, "bundle:b1@2");
  assert.deepEqual(roundTrip.kind === "bundle" ? roundTrip.components : [], b1.components);
  assert.deepEqual(previewGiftCandidateIssues(roundTrip), []);
  const offerRoundTrip = previewGiftCandidateFromItem(itemOf(offerCandidate("o1", { quantityPrecision: 2 }), 1.5));
  assert.equal(offerRoundTrip.kind === "offer" && offerRoundTrip.quantityPrecision, 2);
  assert.deepEqual(previewGiftSelectionValidate([offerRoundTrip]), { ok: true });
});

test("UNIFIED GIFTS selected table pagination is exactly 8 rows (8/8/4 at 20) and clamps", () => {
  assert.equal(PREVIEW_GIFT_SELECTED_PAGE_SIZE, 8);
  const rows = (count: number) => Array.from({ length: count }, (_, index) => ({ key: `k-${index}` }));
  assert.equal(previewGiftSelectedPageCount(0), 1);
  assert.equal(previewGiftSelectedPageCount(20), 3);
  const zero = previewGiftSelectedPageOf(rows(0), 1);
  assert.deepEqual({ rows: zero.rows.length, page: zero.page, pageCount: zero.pageCount, showPager: zero.showPager }, { rows: 0, page: 1, pageCount: 1, showPager: false });
  const eight = previewGiftSelectedPageOf(rows(8), 1);
  assert.equal(eight.rows.length, 8);
  assert.equal(eight.showPager, false);
  const nine = previewGiftSelectedPageOf(rows(9), 1);
  assert.equal(nine.showPager, true);
  assert.equal(nine.pageCount, 2);
  assert.equal(nine.rows.length, 8);
  assert.equal(nine.hasNext, true);
  const ninePage2 = previewGiftSelectedPageOf(rows(9), 2);
  assert.equal(ninePage2.rows.length, 1);
  assert.equal(ninePage2.hasPrev, true);
  assert.equal(ninePage2.hasNext, false);
  const sixteen = previewGiftSelectedPageOf(rows(16), 2);
  assert.equal(sixteen.pageCount, 2);
  assert.equal(sixteen.rows.length, 8);
  const seventeen = previewGiftSelectedPageOf(rows(17), 3);
  assert.equal(seventeen.pageCount, 3);
  assert.equal(seventeen.rows.length, 1);
  assert.equal(seventeen.rows[0]?.key, "k-16");
  const twentyP1 = previewGiftSelectedPageOf(rows(20), 1);
  const twentyP2 = previewGiftSelectedPageOf(rows(20), 2);
  const twentyP3 = previewGiftSelectedPageOf(rows(20), 3);
  assert.deepEqual([twentyP1.rows.length, twentyP2.rows.length, twentyP3.rows.length], [8, 8, 4]);
  assert.deepEqual([twentyP1.pageCount, twentyP2.pageCount, twentyP3.pageCount], [3, 3, 3]);
  assert.equal(previewGiftSelectedPageOf(rows(20), 99).page, 3);
  assert.equal(previewGiftSelectedPageOf(rows(20), 0).page, 1);
  assert.equal(previewGiftSelectedPageOf(rows(20), Number.NaN).page, 1);
});

/* ————————————————————— shared validation ————————————————————— */

test("UNIFIED GIFTS shared validation covers drafts, review and evaluation", () => {
  const offer = itemOf(offerCandidate("o1"), 2);
  const bundle = itemOf(bundleCandidate("b1"), 1);
  assert.deepEqual(previewGiftV2Issues({ giftMode: "different", items: [offer, bundle] }), []);
  assert.deepEqual(previewGiftV2Issues({ giftMode: "choice", items: [{ ...offer, quantity: 1 }, bundle], chooseCount: 1 }), []);
  assert.deepEqual(previewGiftV2Issues({ giftMode: "choice", items: [{ ...offer, quantity: 1 }], chooseCount: null }), []);
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [] }).some((issue) => issue.code === "gift-items-empty"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: null }).some((issue) => issue.code === "gift-items-empty"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: undefined }).some((issue) => issue.code === "gift-items-empty"));
  const twentyOne = Array.from({ length: 21 }, (_, index) => itemOf(offerCandidate(`x${index}`)));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: twentyOne }).some((issue) => issue.code === "gift-items-limit"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [offer, { ...offer }] }).some((issue) => issue.code === "gift-duplicate-item"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [{ ...offer, key: "offer:mismatch" }] }).some((issue) => issue.code === "gift-item-key-mismatch"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [{ ...offer, capability: "bogus" as never }] }).some((issue) => issue.code === "gift-item-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [{ ...bundle, components: [] }] }).some((issue) => issue.code === "gift-item-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [{ ...offer, priceMinor: 100 } as never] }).some((issue) => issue.code === "gift-item-price-forbidden"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [{ ...offer, sellerId: "" }] }).some((issue) => issue.code === "gift-item-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [{ ...offer, authorization: "pending" as const }] }).some((issue) => issue.code === "gift-item-pending"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [{ ...offer, authorization: "unauthorized" as const }] }).some((issue) => issue.code === "gift-item-unauthorized"));
  const fixtureItem = itemOf(offerCandidate("f1", { fixtureLabel: PREVIEW_GIFT_HARNESS_LABEL }), 1, true);
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [fixtureItem] }).some((issue) => issue.code === "gift-fixture-not-allowed"));
  assert.deepEqual(previewGiftV2Issues({ giftMode: "different", items: [fixtureItem], fixtureAllowed: true }), []);

  // Quantity + trusted precision metadata fail closed (no silent rounding, no invented precision).
  const fractional = { ...offer, quantity: 1.5, quantityPrecision: 0 };
  assert.ok(previewGiftQuantityIssues(fractional).includes("gift-item-quantity-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [fractional] }).some((issue) => issue.code === "gift-item-quantity-invalid"));
  const fractionalNoPrecision = { ...offer, quantity: 0.5, quantityPrecision: null };
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [fractionalNoPrecision] }).some((issue) => issue.code === "gift-item-quantity-invalid"));
  const precise = { ...offer, quantity: 1.25, quantityPrecision: 2 };
  assert.deepEqual(previewGiftV2Issues({ giftMode: "different", items: [precise] }), []);
  const tooPrecise = { ...offer, quantity: 1.234, quantityPrecision: 2 };
  assert.ok(previewGiftQuantityIssues(tooPrecise).includes("gift-item-quantity-invalid"));
  assert.ok(previewGiftQuantityIssues({ ...offer, quantityPrecision: 7 }).includes("gift-quantity-metadata-unsupported"));
  assert.ok(previewGiftQuantityIssues({ ...offer, quantityPrecision: -1 }).includes("gift-quantity-metadata-unsupported"));
  assert.ok(previewGiftQuantityIssues({ ...offer, quantity: 0 }).includes("gift-item-quantity-invalid"));
  assert.ok(previewGiftQuantityIssues({ ...offer, quantity: -2 }).includes("gift-item-quantity-invalid"));
  assert.ok(previewGiftQuantityIssues({ ...offer, quantity: Number.NaN }).includes("gift-item-quantity-invalid"));

  // Choice-specific rules: quantity exactly 1, chooseCount fixed 1, no repeat mode.
  assert.ok(previewGiftV2Issues({ giftMode: "choice", items: [offer], chooseCount: 1 }).some((issue) => issue.code === "gift-choice-quantity-not-one"));
  assert.ok(previewGiftV2Issues({ giftMode: "choice", items: [{ ...offer, quantity: 1 }], chooseCount: 2 }).some((issue) => issue.code === "gift-choice-count-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "choice", items: [{ ...offer, quantity: 1 }], repeatEnabled: true, repeatStep: 3 }).some((issue) => issue.code === "gift-choice-repeat-not-allowed"));
  assert.ok(previewGiftV2Issues({ giftMode: "unknown", items: [offer] }).some((issue) => issue.code === "gift-invalid-mode"));
  // "same" is accepted only as the all-gifts evaluator alias; invalid repeat metadata fails closed when repeating.
  assert.deepEqual(previewGiftV2Issues({ giftMode: "same", items: [offer], repeatEnabled: false, repeatStep: 0 }), []);
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [offer], repeatEnabled: true, repeatStep: 0 }).some((issue) => issue.code === "gift-repeat-step-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [offer], repeatEnabled: true, repeatStep: null }).some((issue) => issue.code === "gift-repeat-step-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [offer], repeatEnabled: true, repeatStep: 3, repeatCap: 0 }).some((issue) => issue.code === "gift-repeat-cap-invalid"));
  assert.ok(previewGiftV2Issues({ giftMode: "different", items: [offer], repeatEnabled: true, repeatStep: 3, repeatCap: 1.5 }).some((issue) => issue.code === "gift-repeat-cap-invalid"));
  assert.deepEqual(previewGiftV2Issues({ giftMode: "different", items: [offer], repeatEnabled: true, repeatStep: 3, repeatCap: 5 }), []);
  // Items-level issues helper returns the same codes without repeat terms.
  assert.ok(previewGiftItemsIssues([offer], { mode: "all" }).length === 0);
  assert.ok(previewGiftItemsIssues([], { mode: "all" }).some((issue) => issue.code === "gift-items-empty"));
});

test("UNIFIED GIFTS repeat multiplier: once = 1, repeating = completed intervals with optional cap", () => {
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 12, repeatEnabled: false, repeatStep: 3, repeatCap: 2 }), { ok: true, multiplier: 1, sets: 1, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 12 }), { ok: true, multiplier: 1, sets: 1, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 6, repeatEnabled: true, repeatStep: 3, repeatCap: null }), { ok: true, multiplier: 2, sets: 2, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 7, repeatEnabled: true, repeatStep: 3 }), { ok: true, multiplier: 2, sets: 2, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 2, repeatEnabled: true, repeatStep: 3 }), { ok: true, multiplier: 0, sets: 0, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 0, repeatEnabled: true, repeatStep: 3 }), { ok: true, multiplier: 0, sets: 0, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 12, repeatEnabled: true, repeatStep: 3, repeatCap: 2 }), { ok: true, multiplier: 2, sets: 2, capApplied: true });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 4, repeatEnabled: true, repeatStep: 3, repeatCap: 5 }), { ok: true, multiplier: 1, sets: 1, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 2.5, repeatEnabled: true, repeatStep: 1 }), { ok: true, multiplier: 2, sets: 2, capApplied: false });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 5, repeatEnabled: true, repeatStep: 0 }), { ok: false, code: "gift-repeat-step-invalid" });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 5, repeatEnabled: true, repeatStep: null }), { ok: false, code: "gift-repeat-step-invalid" });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 5, repeatEnabled: true, repeatStep: 3, repeatCap: 0 }), { ok: false, code: "gift-repeat-cap-invalid" });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: 5, repeatEnabled: true, repeatStep: 3, repeatCap: 1.5 }), { ok: false, code: "gift-repeat-cap-invalid" });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: -1, repeatEnabled: true, repeatStep: 3 }), { ok: false, code: "gift-repeat-quantity-invalid" });
  assert.deepEqual(previewGiftRepeatMultiplier({ eligibleQuantity: Number.NaN, repeatEnabled: true, repeatStep: 3 }), { ok: false, code: "gift-repeat-quantity-invalid" });
});


test("design samples load both sources, retain the mixed selection and cannot be saved as gifts", async () => {
  const adapter = createGiftDesignSampleAdapter("fa-IR");
  const offers = await adapter.readPage({source:"offer", search:"", page:1, pageSize:20});
  const bundles = await adapter.readPage({source:"bundle", search:"", page:1, pageSize:20});
  assert.equal(offers.total, 32);
  assert.equal(bundles.total, 24);
  assert.equal(offers.rows.length, 20);
  assert.equal(bundles.rows.length, 20);
  assert.ok([...offers.rows, ...bundles.rows].every(row => row.fixtureLabel === PREVIEW_GIFT_HARNESS_LABEL));
  const merged = previewGiftMergeSelection([], [...offers.rows.slice(0, 12), ...bundles.rows.slice(0, 8)], {fixtureAllowed:true});
  assert.equal(merged.ok, true);
  if (!merged.ok) throw new Error("expected sample selection");
  assert.deepEqual([1,2,3].map(page => previewGiftSelectedPageOf(merged.items,page).rows.length), [8,8,4]);
  assert.ok(previewGiftItemsIssues(merged.items).some(issue => issue.code === "gift-fixture-not-allowed"));
  assert.equal(previewGiftMergeSelection(merged.items,[...offers.rows.slice(0,13), ...bundles.rows.slice(0,8)],{fixtureAllowed:true}).ok,false);
  assert.equal((await createGiftSelectionAdapter().readPage({source:"offer",search:"",page:1,pageSize:20})).total,0);
});


test("weighted design gift permits decimals only up to its own quantity precision; bundles and whole items reject fractions", async () => {
  const adapter = createGiftDesignSampleAdapter("fa-IR");
  const offers = await adapter.readPage({source:"offer", search:"", page:1, pageSize:20});
  const bundles = await adapter.readPage({source:"bundle", search:"", page:1, pageSize:20});
  const weighted = offers.rows.find(row => row.kind === "offer" && row.quantityPrecision === 2);
  const whole = offers.rows.find(row => row.kind === "offer" && row.quantityPrecision === 0);
  assert.ok(weighted && whole && bundles.rows[0]);
  const merged = previewGiftMergeSelection([], [weighted, whole, bundles.rows[0]!], {fixtureAllowed:true});
  assert.equal(merged.ok, true);
  if (!merged.ok) throw new Error("expected sample selection");
  const [w, n, b] = merged.items;
  assert.ok(w && n && b);
  assert.deepEqual(previewGiftQuantityIssues({...w, quantity:2.5}), []);
  assert.deepEqual(previewGiftQuantityIssues({...w, quantity:0.25}), []);
  for (const quantity of [2.555, 0, -1, Infinity, Number.MAX_SAFE_INTEGER]) {
    assert.ok(previewGiftQuantityIssues({...w, quantity}).length > 0);
  }
  assert.ok(previewGiftQuantityIssues({...n, quantity:2.5}).length > 0);
  assert.ok(previewGiftQuantityIssues({...b, quantity:1.5}).length > 0);
  assert.equal(previewGiftItemsIssues(previewGiftSetQuantity(merged.items,w.key,0), {fixtureAllowed:true}).some(issue => issue.code === "gift-item-quantity-invalid"), true);
  assert.equal(previewGiftItemsIssues(merged.items).some(issue => issue.code === "gift-fixture-not-allowed"), true);
});

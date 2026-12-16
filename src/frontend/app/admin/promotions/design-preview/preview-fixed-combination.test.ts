import assert from "node:assert/strict";
import test from "node:test";
import {
  PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS,
  PREVIEW_FIXED_COMBINATION_PAGE_SIZE,
  previewCombinationRowsValid,
  previewCombinationScopeAmbiguous,
  previewFixedCombinationAvailability,
  previewFixedCombinationRepetitions,
  previewFixedLegacyAggregate,
  previewSyncCombinationRows,
  type PreviewCombinationRow,
} from "./preview-fixed-combination.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import type { PreviewCampaign, PreviewConditionNode } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { PREVIEW_FULL_PLATFORM_FUNDING } from "./preview-model-rewards.ts";
import { previewEmptyItemScope, previewEmptySelectorGroup, type PreviewItemScope } from "./preview-model-item-scope.ts";
import { previewTemplateSeed, previewCart } from "./preview-fixtures.ts";
import { previewNewGroup } from "./preview-model-conditions.ts";
import type { PreviewCartFixture, PreviewCartLine } from "./preview-model-cart.ts";
import { previewSimulate } from "./preview-model-simulation.ts";
import { previewBenefitBlockingIssues } from "./preview-model-benefits-v2.ts";

function stateWith(products: number): ItemScopeResolutionState {
  return {
    status: "ready",
    result: {
      status: "valid", issueCodes: [], fingerprint: "fp-" + products, productCount: products, offerCount: products * 2, sellerCount: 2,
      products: Array.from({ length: Math.min(products, 50) }, (_, i) => ({ productId: "p-" + i, name: "Product " + i })),
      sellerIds: ["s1", "s2"], eligibleOfferCount: null, ineligibleOfferCount: null, quantityDecimalPlaces: 0,
    },
  };
}
const allScope = (): PreviewItemScope => ({ mode: "all", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() });
const trueCondition = (id: string): PreviewConditionNode => previewNewGroup("g-" + id, "all", [{
  kind: "predicate", id: "p-" + id, field: "cartSubtotal", operator: "gte", value: { kind: "number", from: 0, to: null },
}]);
function scopedCampaign(rewards: PreviewReward[]): PreviewCampaign {
  const base = previewTemplateSeed("P01", "uat03-test")!;
  const condition = trueCondition("r1");
  return {
    ...base, status: "active", stacking: "stackable", currencyCode: "IRR", validFrom: "2026-01-01T00:00:00Z", validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto", couponCode: null, ownerSellerId: null, scope: undefined, qualifyingScope: undefined, benefitScope: undefined,
    rules: [{ id: "r1", name: "r1", condition, rewards, itemScope: { mode: "direct", direct: { offers: ["offer-3", "offer-4", "offer-1", "offer-5"].map((id) => ({ id, label: id, source: "reference" as const })), products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup() } }],
    activeRuleId: "r1", condition, rewards,
  };
}
const line = (spec: { offerId: string; quantity: number; price?: number; seller?: string }): PreviewCartLine => ({
  id: "line-" + spec.offerId + "-" + spec.quantity, offerId: spec.offerId, variantId: "variant-" + spec.offerId,
  categoryId: "cat-general", brandId: "brand-general", sellerPartyId: spec.seller ?? "seller-a",
  unitPriceMinor: spec.price ?? 1_000_000, quantity: spec.quantity, titles: { "lang-en": spec.offerId },
});
const cartOf = (lines: PreviewCartLine[]): PreviewCartFixture => ({ ...previewCart("cart-single"), lines, shippingCostMinor: 0 });
const fixedCombination = (rows: PreviewCombinationRow[], patch: Record<string, unknown> = {}): PreviewReward => ({
  id: "fixed-combo", kind: "line-fixed", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, amountMinor: 500_000, target: { kind: "all" },
  design: { amountBasis: "total", fixedMode: "combination", repeatEnabled: false, repeatStep: null, combinationScopeFingerprint: "fp", combinationQuantities: rows, ...patch },
} as PreviewReward);
const discountOf = (reward: PreviewReward, cart: PreviewCartFixture) => previewSimulate({ campaigns: [scopedCampaign([reward])], cart, couponCode: null, edition: "single-store" }).order.lineDiscountMinor;

test("UAT-03 U04: repeat availability boundaries 0,1,20,21,50,51 and unknown/invalid states", () => {
  assert.equal(PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS, 50);
  for (const [count, expected] of [[0, false], [1, true], [20, true], [21, true], [50, true], [51, false]] as const) {
    const result = previewFixedCombinationAvailability(allScope(), stateWith(count));
    assert.equal(result.status === "available", expected, String(count));
    if (result.status === "available") assert.equal(result.products.length, count);
  }
  assert.equal(previewFixedCombinationAvailability(allScope(), undefined).status, "hidden");
  assert.equal(previewFixedCombinationAvailability(allScope(), { status: "loading" }).status, "hidden");
  assert.equal(previewFixedCombinationAvailability(previewEmptyItemScope(), stateWith(1)).status, "hidden");
  assert.equal(previewFixedCombinationAvailability(allScope(), { status: "ready", result: { ...(stateWith(1) as Extract<ItemScopeResolutionState, { status: "ready" }>).result, status: "invalid" } }).status, "hidden");
  // up to 50 resolver product names are valid; a short list for a larger count fails closed
  const short = stateWith(21);
  if (short.status === "ready") short.result.products = short.result.products.slice(0, 20);
  assert.equal(previewFixedCombinationAvailability(allScope(), short).status, "hidden");
});

test("UAT-03 U04: variant or bundle scopes are ambiguous and fail closed", () => {
  const variantScope: PreviewItemScope = { mode: "direct", direct: { offers: [], products: [], variants: [{ id: "v1", label: "V", source: "reference" }], serverSelection: null }, dynamic: previewEmptySelectorGroup() };
  assert.equal(previewCombinationScopeAmbiguous(variantScope), true);
  assert.equal(previewFixedCombinationAvailability(variantScope, stateWith(1)).reason, "ambiguous");
  const bundleOnly: PreviewItemScope = { mode: "direct", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: previewEmptySelectorGroup(), bundleIds: ["bundle-combo-shared-1"] };
  assert.equal(previewCombinationScopeAmbiguous(bundleOnly), true);
  const dynamicVariant: PreviewItemScope = { mode: "dynamic", direct: { offers: [], products: [], variants: [], serverSelection: null }, dynamic: { id: "g", kind: "group", operator: "all", children: [{ id: "l", kind: "leaf", field: "variant", operator: "any", refs: [], from: "", to: "", currency: null, attributeDefinition: null, attributeSourceProduct: null }] } };
  assert.equal(previewFixedCombinationAvailability(dynamicVariant, stateWith(1)).reason, "ambiguous");
});

test("UAT-03 U04: rows sync preserves unchanged quantities by product id and requires all current products", () => {
  const products = [{ productId: "p1", productName: "One" }, { productId: "p2", productName: "Two" }, { productId: "p3", productName: "Three" }];
  const existing: PreviewCombinationRow[] = [{ productId: "p1", productName: "One", quantity: 2 }, { productId: "stale", productName: "Old", quantity: 9 }];
  const synced = previewSyncCombinationRows(existing, products);
  assert.deepEqual(synced, [
    { productId: "p1", productName: "One", quantity: 2 },
    { productId: "p2", productName: "Two", quantity: null },
    { productId: "p3", productName: "Three", quantity: null },
  ]);
  assert.equal(previewCombinationRowsValid(synced, products), false);
  assert.equal(previewCombinationRowsValid(synced.map((row) => ({ ...row, quantity: row.quantity ?? 1 })), products), true);
  assert.equal(previewCombinationRowsValid([{ productId: "p1", productName: "One", quantity: 1 }], products), false);
  assert.equal(previewCombinationRowsValid(synced.map((row) => ({ ...row, quantity: row.productId === "p2" ? 0 : 1 })), products), false);
});

test("UAT-03 U04: complete-combination formula and mandatory 2/3/1 example", () => {
  const purchased = new Map([["shampoo", 6], ["soap", 7], ["toothbrush", 4]]);
  const rows: PreviewCombinationRow[] = [
    { productId: "shampoo", productName: "Shampoo", quantity: 2 },
    { productId: "soap", productName: "Soap", quantity: 3 },
    { productId: "toothbrush", productName: "Toothbrush", quantity: 1 },
  ];
  assert.equal(previewFixedCombinationRepetitions(rows, purchased), 2);
  assert.equal(previewFixedCombinationRepetitions(rows, new Map([["shampoo", 6], ["toothbrush", 4]])), 0, "missing soap means zero");
  assert.equal(previewFixedCombinationRepetitions(rows, new Map([["shampoo", 100], ["soap", 7], ["toothbrush", 100]])), 2, "extras do not add a repetition");
  assert.equal(previewFixedCombinationRepetitions(rows, new Map([["shampoo", 2], ["soap", 3], ["toothbrush", 1]])), 1);
  // Integration through the reward engine with real cart lines (offer-3 shampoo, offer-4 soap, offer-1 shoe).
  const cart = cartOf([
    line({ offerId: "offer-3", quantity: 6 }),
    line({ offerId: "offer-4", quantity: 7 }),
    line({ offerId: "offer-1", quantity: 4 }),
    line({ offerId: "other", quantity: 10 }),
  ]);
  const rowsByCart = [
    { productId: "sample-product-shampoo", productName: "Shampoo", quantity: 2 },
    { productId: "sample-product-soap", productName: "Soap", quantity: 3 },
    { productId: "sample-product-shoe", productName: "Toothbrush", quantity: 1 },
  ];
  assert.equal(discountOf(fixedCombination(rowsByCart), cart), 1_000_000);
  assert.equal(discountOf(fixedCombination(rowsByCart, { repeatCap: 1 }), cart), 500_000);
  assert.equal(discountOf(fixedCombination([...rowsByCart, { productId: "sample-product-missing", productName: "Missing", quantity: 1 }]), cart), 0);
  // Non-eligible offers never affect the count; duplicate Offers of one product combine across eligible lines.
  const nonEligibleHuge = cartOf([
    line({ offerId: "offer-3", quantity: 6 }), line({ offerId: "offer-4", quantity: 4 }), line({ offerId: "offer-5", quantity: 3 }),
    line({ offerId: "offer-1", quantity: 4 }), line({ offerId: "not-in-scope", quantity: 99 }),
  ]);
  assert.equal(discountOf(fixedCombination(rowsByCart), nonEligibleHuge), 1_000_000, "offer-4 + offer-5 soap units combine");
  const fewer = cartOf([line({ offerId: "offer-3", quantity: 3 }), line({ offerId: "offer-4", quantity: 7 }), line({ offerId: "offer-1", quantity: 4 })]);
  assert.equal(discountOf(fixedCombination(rowsByCart), fewer), 500_000);
});

test("UAT-03 U04: legacy aggregate repeat stays historical, distinguishable and requires repair", () => {
  const legacy: PreviewReward = {
    id: "legacy", kind: "line-fixed", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, amountMinor: 50_000, target: { kind: "all" },
    design: { amountBasis: "total", repeatEnabled: true, repeatStep: 3 },
  };
  assert.equal(previewFixedLegacyAggregate(legacy.design), true);
  assert.ok(previewBenefitBlockingIssues(legacy).includes("repeat-legacy-repair"));
  assert.ok(!previewBenefitBlockingIssues(fixedCombination([{ productId: "sample-product-shampoo", productName: "Shampoo", quantity: 2 }])).includes("repeat-legacy-repair"));
  // Historical aggregate computation is preserved for read behaviour only (2+3+4 = 9 units, step 3).
  const cart = cartOf([line({ offerId: "offer-3", quantity: 2 }), line({ offerId: "offer-4", quantity: 3 }), line({ offerId: "offer-1", quantity: 4 })]);
  assert.equal(discountOf(legacy, cart), 150_000);
  // New authoring never turns the legacy scalar into product rows implicitly.
  assert.equal(previewFixedLegacyAggregate({ fixedMode: "combination", repeatEnabled: false, repeatStep: null }), false);
});

test("OWNER-CORRECTION: complete-combination discount allocates only to consumed eligible units", () => {
  const rows = [
    { productId: "sample-product-shampoo", productName: "Shampoo", quantity: 2 },
    { productId: "sample-product-soap", productName: "Soap", quantity: 3 },
    { productId: "sample-product-shoe", productName: "Toothbrush", quantity: 1 },
  ];
  const cart = cartOf([
    line({ offerId: "offer-3", price: 100, quantity: 6 }),
    line({ offerId: "offer-4", price: 1_000, quantity: 7 }),
    line({ offerId: "offer-1", price: 10, quantity: 4 }),
  ]);
  const run = (reward: PreviewReward, c: PreviewCartFixture) => previewSimulate({ campaigns: [scopedCampaign([reward])], cart: c, couponCode: null, edition: "single-store" });
  const base = run(fixedCombination(rows, { amountMinor: 100_000 }), cart);
  // 2 repetitions consume 4 shampoo (400), 6 soap (6000) and 2 toothbrushes (20): benefit is capped at consumed 6,420.
  assert.equal(base.order.lineDiscountMinor, 6_420);
  assert.equal(base.lineResults.find((row) => row.lineId === "line-offer-3-6")!.discountMinor, 400);
  assert.equal(base.lineResults.find((row) => row.lineId === "line-offer-4-7")!.discountMinor, 6_000);
  assert.equal(base.lineResults.find((row) => row.lineId === "line-offer-1-4")!.discountMinor, 20);
  // High extra subtotal must never pull the benefit above consumed units: cap 1 consumes 2/3/1 units only.
  const highExtras = cartOf([
    line({ offerId: "offer-3", price: 1_000, quantity: 100 }),
    line({ offerId: "offer-4", price: 1_000, quantity: 100 }),
    line({ offerId: "offer-1", price: 1_000, quantity: 100 }),
  ]);
  const capped = run(fixedCombination(rows, { amountMinor: 100, repeatCap: 1 }), highExtras);
  assert.equal(capped.order.lineDiscountMinor, 6_000, "cap 1 consumes 2+3+1 units at 1000 each, extras are not discounted");
  assert.equal(capped.lineResults.find((row) => row.lineId === "line-offer-3-100")!.discountMinor, 2_000);
  assert.equal(capped.lineResults.find((row) => row.lineId === "line-offer-4-100")!.discountMinor, 3_000);
  assert.equal(capped.lineResults.find((row) => row.lineId === "line-offer-1-100")!.discountMinor, 1_000);
  // Fixed amount below consumed subtotal allocates exactly and proportionally over consumed units only.
  const partial = run(fixedCombination(rows, { amountMinor: 3_210 }), cart);
  assert.equal(partial.order.lineDiscountMinor, 6_420);
  const small = run(fixedCombination([{ productId: "sample-product-shampoo", productName: "Shampoo", quantity: 1 }], { amountMinor: 1_000, repeatCap: 1 }), cartOf([line({ offerId: "offer-3", price: 100, quantity: 6 })]));
  assert.equal(small.order.lineDiscountMinor, 100, "only one consumed shampoo unit is discounted");
  assert.equal(small.lineResults[0]!.discountMinor, 100);
});

test("OWNER-CORRECTION: mixed seller and non-integer unit contexts fail closed for combinations", () => {
  const rows = [{ productId: "sample-product-soap", productName: "Soap", quantity: 1 }];
  const mixedSeller = cartOf([
    line({ offerId: "offer-4", price: 1_000, quantity: 2 }),
    line({ offerId: "offer-5", price: 1_000, quantity: 1, seller: "seller-b" }),
  ]);
  assert.equal(discountOf(fixedCombination(rows, { amountMinor: 500_000 }), mixedSeller), 0);
  const fractional = cartOf([line({ offerId: "offer-4", price: 1_000, quantity: 1.5 })]);
  assert.equal(discountOf(fixedCombination([{ productId: "sample-product-soap", productName: "Soap", quantity: 1 }], { amountMinor: 500 }), fractional), 0);
});


test("Owner amendment: repeating fixed discount has eight-row pages without changing its 50-product cap", () => {
  assert.equal(PREVIEW_FIXED_COMBINATION_PAGE_SIZE, 8);
  assert.equal(PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS, 50);
  for (const [count, expected] of [[24, [8, 8, 8]], [50, [8, 8, 8, 8, 8, 8, 2]]] as const) {
    const available = previewFixedCombinationAvailability(allScope(), stateWith(count));
    assert.equal(available.status, "available");
    if (available.status !== "available") throw new Error("expected available products");
    const rows = previewSyncCombinationRows(undefined, available.products);
    const pages = Array.from({length: Math.ceil(rows.length / PREVIEW_FIXED_COMBINATION_PAGE_SIZE)}, (_, i) => rows.slice(i * PREVIEW_FIXED_COMBINATION_PAGE_SIZE, (i + 1) * PREVIEW_FIXED_COMBINATION_PAGE_SIZE));
    assert.deepEqual(pages.map(page => page.length), expected);
    assert.deepEqual(pages.flat(), rows);
  }
});

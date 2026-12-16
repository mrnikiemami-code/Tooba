import assert from "node:assert/strict";
import test from "node:test";
import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { PREVIEW_FULL_PLATFORM_FUNDING, previewNewGroup, previewSimulate, type PreviewCampaign, type PreviewReward } from "./preview-model.ts";
import type { PreviewConditionNode } from "./preview-model-conditions.ts";
import { OWNER_PRODUCT_QUANTITY_LIMIT, OWNER_PRODUCT_QUANTITY_PAGE_SIZE, ownerNewCondition, ownerProductQuantitiesValid, type OwnerCondition, type OwnerProductQuantity } from "./preview-owner-conditions.ts";
import { previewEmptyItemScope, previewEmptySelectorGroup } from "./preview-model-item-scope.ts";
import {
  previewQuantityConditionAvailable, previewQuantityConditionExecutable, previewQuantityConditionIssues,
  previewRepairQuantityCondition, previewSyncConditionQuantities,
} from "./preview-quantity-condition.ts";
import { previewMaterialTermsFingerprint, previewParticipationConsequence } from "./preview-model-participation.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import type { ItemScopeProduct, ItemScopeResolveResult } from "../../../../features/admin-promotions/api/item-scope-api.ts";

function products(count: number): ItemScopeProduct[] {
  return Array.from({ length: Math.min(count, 50) }, (_, index) => ({ productId: `product-${index + 1}`, name: `Product ${index + 1}` }));
}
function state(count: number, list?: ItemScopeProduct[]): ItemScopeResolutionState {
  const items = list ?? (count <= 50 ? products(count) : []);
  const result: ItemScopeResolveResult = {
    status: "valid", issueCodes: [], fingerprint: `fp-${count}`, productCount: count, offerCount: count * 2, sellerCount: 1,
    products: items, sellerIds: ["seller-1"], eligibleOfferCount: null, ineligibleOfferCount: null, quantityDecimalPlaces: 0,
  };
  return { status: "ready", result };
}
function quantityCondition(rows?: OwnerProductQuantity[] | null, patch: Partial<OwnerCondition> = {}): PreviewConditionNode {
  const base = ownerNewCondition("qualifyingQuantity");
  return previewNewGroup("g-q", "all", [{
    kind: "predicate", id: "p-q", field: "quantity", operator: "gte", value: { kind: "number", from: null, to: null },
    ownerCondition: { ...base, ...patch, ...(rows !== undefined ? { productQuantities: rows } : {}) },
  }]);
}

test("U09: quantity condition availability is exactly known 1..40 distinct products", () => {
  assert.equal(previewQuantityConditionAvailable(state(0)), false);
  assert.equal(previewQuantityConditionAvailable(state(1)), true);
  assert.equal(previewQuantityConditionAvailable(state(20)), true);
  assert.equal(previewQuantityConditionAvailable(state(21)), true);
  assert.equal(previewQuantityConditionAvailable(state(40)), true);
  assert.equal(previewQuantityConditionAvailable(state(41)), false);
  assert.equal(previewQuantityConditionAvailable({ status: "loading" }), false);
  assert.equal(previewQuantityConditionAvailable({ status: "unavailable" }), false);
  assert.equal(previewQuantityConditionAvailable({ status: "unconfigured" }), false);
  assert.equal(previewQuantityConditionAvailable({ status: "ready", result: { ...(state(3).result as ItemScopeResolveResult), status: "invalid" } }), false);
  assert.equal(previewQuantityConditionAvailable({ status: "ready", result: { ...(state(3).result as ItemScopeResolveResult), products: products(2) } }), false);
});

test("U09: 2 products with several Offers produce exactly 2 rows and sync preserves unchanged values", () => {
  const two = state(2, [{ productId: "product-1", name: "Shampoo" }, { productId: "product-2", name: "Conditioner" }]);
  const added = previewSyncConditionQuantities(quantityCondition(), two);
  assert.equal(added.changed, true);
  const rows = (added.condition.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities!;
  assert.equal(rows.length, 2);
  assert.deepEqual(rows.map(row => row.productName), ["Shampoo", "Conditioner"]);
  assert.deepEqual(rows.map(row => row.quantity), [null, null]);
  assert.ok(previewQuantityConditionIssues(added.condition, two).includes("quantity-values-missing"));
  assert.equal(previewQuantityConditionExecutable(added.condition, two), false);
  // fill values
  const filled = quantityCondition([{ productId: "product-1", productName: "Shampoo", quantity: 2 }, { productId: "product-2", productName: "Conditioner", quantity: 1 }]);
  assert.equal(previewQuantityConditionExecutable(filled, two), true);
  // Items changes: add product-3 (new row requires a value), keep product-1 value, remove stale product-2
  const three = state(3, [{ productId: "product-1", name: "Shampoo renamed" }, { productId: "product-2", name: "Conditioner" }, { productId: "product-3", name: "Soap" }]);
  const grown = previewSyncConditionQuantities(filled, three);
  const grownRows = (grown.condition.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities!;
  assert.deepEqual(grownRows.map(row => [row.productId, row.productName, row.quantity]), [
    ["product-1", "Shampoo renamed", 2], ["product-2", "Conditioner", 1], ["product-3", "Soap", null],
  ]);
  assert.deepEqual(previewQuantityConditionIssues(grown.condition, three), ["quantity-values-missing"]);
  const reduced = previewSyncConditionQuantities(grown.condition, state(2, [{ productId: "product-1", name: "Shampoo renamed" }, { productId: "product-3", name: "Soap" }]));
  const reducedRows = (reduced.condition.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities!;
  assert.deepEqual(reducedRows.map(row => [row.productId, row.quantity]), [["product-1", 2], ["product-3", null]]);
  assert.deepEqual(previewQuantityConditionIssues(reduced.condition, state(2, [{ productId: "product-1", name: "Shampoo renamed" }, { productId: "product-3", name: "Soap" }])), ["quantity-values-missing"]);
});

test("U09: 40 products supported; 41/unknown/zero blocks existing condition without removing rows", () => {
  const forty = state(40);
  const added = previewSyncConditionQuantities(quantityCondition(), forty);
  const rows = Array.from({ length: 40 }, (_, index) => ({ productId: `product-${index + 1}`, productName: `Product ${index + 1}`, quantity: 1 }));
  const filled = quantityCondition(rows);
  assert.equal(previewQuantityConditionExecutable(filled, forty), true);
  const blocked = state(41);
  assert.equal(previewQuantityConditionAvailable(blocked), false);
  const sync = previewSyncConditionQuantities(filled, blocked);
  assert.equal(sync.changed, false);
  assert.equal((sync.condition.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities!.length, 40);
  assert.deepEqual(previewQuantityConditionIssues(filled, blocked), ["quantity-scope-blocked"]);
  assert.equal(previewQuantityConditionExecutable(filled, blocked), false);
  assert.deepEqual(previewQuantityConditionIssues(filled, state(0)), ["quantity-scope-blocked"]);
  assert.equal(previewQuantityConditionExecutable(filled, { status: "loading" }), false);
  assert.deepEqual(previewQuantityConditionIssues(filled, { status: "loading" }), ["quantity-scope-pending"]);
  assert.deepEqual(previewQuantityConditionIssues(filled, state(40, products(39))), ["quantity-scope-blocked"]);
});

test("U09: legacy aggregate condition is flagged for explicit repair and never silently converted", () => {
  const legacy = quantityCondition(undefined, { usesItemScope: true, from: "2", operator: "gte" });
  const two = state(2, [{ productId: "product-1", name: "Shampoo" }, { productId: "product-2", name: "Conditioner" }]);
  assert.deepEqual(previewQuantityConditionIssues(legacy, two), ["quantity-legacy-repair"]);
  const sync = previewSyncConditionQuantities(legacy, two);
  assert.equal(sync.changed, false);
  assert.equal((legacy.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities, undefined);
  const repaired = previewRepairQuantityCondition(legacy, "p-q", two);
  assert.equal(repaired.changed, true);
  const rows = (repaired.condition.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities!;
  assert.equal(rows.length, 2);
  assert.deepEqual(rows.map(row => row.quantity), [null, null]);
  assert.deepEqual(previewQuantityConditionIssues(repaired.condition, two), ["quantity-values-missing"]);
});

test("U09: per-product quantities execute independently and do not relax into aggregate quantity", () => {
  const condition: PreviewConditionNode = quantityCondition([
    { productId: "sample-product-shoe", productName: "Shoe", quantity: 2 },
    { productId: "sample-product-conditioner", productName: "Conditioner", quantity: 1 },
  ]);
  const base = previewTemplateSeed("P01", "u09-sim")!;
  const reward: PreviewReward = { id: "r1-b1", kind: "line-percentage", funding: { ...PREVIEW_FULL_PLATFORM_FUNDING }, percentageBps: 1000, capMinor: null, target: { kind: "all" } };
  const campaign: PreviewCampaign = {
    ...base, status: "active", stacking: "stackable", currencyCode: "IRR", validFrom: "2026-01-01T00:00:00Z", validTo: "2027-01-01T00:00:00Z",
    claimPolicy: "auto", couponCode: null, ownerSellerId: null, scope: undefined, qualifyingScope: undefined, benefitScope: undefined,
    rules: [{ id: "r1", name: "r1", condition, rewards: [reward], itemScope: { mode: "all", direct: { offers: [], products: [], variants: [], offerSet: null, productSet: null, variantSet: null }, dynamic: previewEmptySelectorGroup() } }], activeRuleId: "r1",
    condition, rewards: [reward],
  };
  const cart = { ...previewCart("cart-single"), shippingCostMinor: 0, lines: [
    { ...previewCart("cart-single").lines[0]!, id: "line-shoe", offerId: "offer-1", unitPriceMinor: 1_000_000, quantity: 2 },
    { ...previewCart("cart-single").lines[0]!, id: "line-conditioner", offerId: "offer-2", unitPriceMinor: 1_000_000, quantity: 1 },
  ] };
  const met = previewSimulate({ campaigns: [campaign], cart, couponCode: null, edition: "single-store" });
  assert.ok(met.order.lineDiscountMinor > 0);
  const short = { ...cart, lines: cart.lines.map(line => line.id === "line-shoe" ? { ...line, quantity: 1 } : line) };
  const unmet = previewSimulate({ campaigns: [campaign], cart: short, couponCode: null, edition: "single-store" });
  assert.equal(unmet.order.lineDiscountMinor, 0);
});

test("U06: customer targeting participates in material-terms invalidation", () => {
  const base = previewTemplateSeed("P01", "targeting-fp")!;
  const campaign: PreviewCampaign = {
    ...base, id: "targeting-campaign", status: "active", stacking: "stackable", currencyCode: "IRR",
    validFrom: "2026-01-01T00:00:00Z", validTo: "2027-01-01T00:00:00Z", claimPolicy: "auto", couponCode: null, ownerSellerId: null,
    scope: undefined, qualifyingScope: undefined, benefitScope: undefined,
    rules: [{ id: "r1", name: "r1", condition: previewNewGroup("g", "all", []), rewards: [], itemScope: { mode: "direct", direct: { offers: [], products: [], variants: [], offerSet: { selectionSetId: "s", setRevision: 1, memberCount: 3 } }, dynamic: previewEmptySelectorGroup() } }],
    activeRuleId: "r1", participation: { responseDeadline: "2026-12-19T00:00:00Z" },
  };
  const resolved = { sellerIds: ["seller-a"], scopeFingerprints: { r1: "scope-fp-1" } };
  const before = previewMaterialTermsFingerprint(campaign, resolved.scopeFingerprints);
  const accepted = { ...campaign, participation: { ...campaign.participation, responses: { "seller-a": { response: "accepted" as const, acceptedTermsFingerprint: before } } } };
  const baseConsequence = previewParticipationConsequence(accepted, "marketplace-platform", resolved);
  assert.deepEqual(baseConsequence.accepted, ["seller-a"]);
  const targetCustomers = { scope: { kind: "all" as const, criteria: [] }, version: 1 } as never;
  const changed = { ...accepted, targetCustomers };
  assert.notEqual(previewMaterialTermsFingerprint(changed, resolved.scopeFingerprints), before);
  const changedConsequence = previewParticipationConsequence(changed, "marketplace-platform", resolved);
  assert.deepEqual(changedConsequence.accepted, []);
  assert.deepEqual(changedConsequence.termsChanged, ["seller-a"]);
  const scopeChanged = previewParticipationConsequence(changed, "marketplace-platform", { sellerIds: ["seller-a"], scopeFingerprints: { r1: "scope-fp-2" } });
  assert.deepEqual(scopeChanged.accepted, []);
  assert.deepEqual(scopeChanged.termsChanged, ["seller-a"]);
});


test("Owner quantity amendment: 40 rows, 10 per page, all rows validated and preserved", () => {
  assert.equal(OWNER_PRODUCT_QUANTITY_LIMIT, 40);
  assert.equal(OWNER_PRODUCT_QUANTITY_PAGE_SIZE, 10);
  const forty = state(40);
  const synced = previewSyncConditionQuantities(quantityCondition(), forty);
  const rows = (synced.condition.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities!;
  assert.equal(rows.length, 40);
  const filled = rows.map((row, i) => ({ ...row, quantity: i + 1 }));
  const pages = Array.from({length: 4}, (_, i) => filled.slice(i * OWNER_PRODUCT_QUANTITY_PAGE_SIZE, (i + 1) * OWNER_PRODUCT_QUANTITY_PAGE_SIZE));
  assert.deepEqual(pages.map(page => page.length), [10, 10, 10, 10]);
  assert.equal(pages[3]![9]!.quantity, 40);
  assert.equal(ownerProductQuantitiesValid(filled), true);
  assert.equal(previewQuantityConditionExecutable(quantityCondition(filled), forty), true);
  const invalid = filled.map((row, i) => i === 39 ? {...row, quantity: null} : row);
  assert.equal(previewQuantityConditionExecutable(quantityCondition(invalid), forty), false);
  assert.equal(ownerProductQuantitiesValid([...filled, {productId: "product-41", productName: "Product 41", quantity: 1}]), false);
  const shrunk = previewSyncConditionQuantities(quantityCondition(filled), state(21));
  const remaining = (shrunk.condition.children[0] as Extract<PreviewConditionNode, { kind: "predicate" }>).ownerCondition!.productQuantities!;
  assert.deepEqual(remaining.map(row => row.quantity), filled.slice(0, 21).map(row => row.quantity));
  assert.equal(previewQuantityConditionExecutable(shrunk.condition, state(21)), true);
});

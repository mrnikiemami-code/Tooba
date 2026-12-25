import assert from "node:assert/strict";
import { test } from "node:test";
import {
  previewGiftBundleKey, previewGiftCandidateFromItem, previewGiftItemFromCandidate,
  previewGiftMergeSelection, previewGiftOfferKey,
  type PreviewGiftBundleCandidate, type PreviewGiftItem, type PreviewGiftOfferCandidate,
} from "./preview-gift-candidates.ts";

const offerId = "10000000-0000-0000-0000-000000000001";
const secondOfferId = "10000000-0000-0000-0000-000000000002";
const bundleId = "20000000-0000-0000-0000-000000000001";
const sellerId = "30000000-0000-0000-0000-000000000001";
const offerRowId = "40000000-0000-0000-0000-000000000001";
const bundleRowId = "40000000-0000-0000-0000-000000000002";
const common = { sellerId, sellerName: "Supplier", capability: "gift-only", authorization: "authorized", availability: "available" } as const;
const offer = (id = offerId): PreviewGiftOfferCandidate => ({
  ...common, kind: "offer", key: previewGiftOfferKey(id), offerId: id, productTitle: "Product", variantLabel: "Standard",
});
const bundle = (revision = 2): PreviewGiftBundleCandidate => ({
  ...common, kind: "bundle", key: previewGiftBundleKey(bundleId, revision), bundleId, bundleRevision: revision,
  productTitle: "Bundle", components: [
    { offerId, quantity: 1, availability: "available" },
    { offerId: secondOfferId, quantity: 2, availability: "unknown" },
  ],
});
function persisted(): PreviewGiftItem[] {
  const a = previewGiftItemFromCandidate(offer(), 3)!;
  const b = previewGiftItemFromCandidate(bundle(), 4)!;
  return [{ ...a, rowId: offerRowId }, { ...b, rowId: bundleRowId, referenceOfferId: secondOfferId }];
}

test("F04: re-confirming a selection keeps exact stored row IDs and chosen bundle reference", () => {
  const previous = persisted();
  const refreshed = { ...bundle(), productTitle: "Renamed bundle", components: [...bundle().components].reverse() };
  const result = previewGiftMergeSelection(previous, [refreshed, offer(secondOfferId), offer()]);
  assert.ok(result.ok);
  assert.deepEqual(result.items.map(item => item.rowId), [offerRowId, bundleRowId, undefined]);
  assert.deepEqual(result.items.map(item => item.quantity), [3, 4, 1]);
  assert.equal(result.items[1]?.referenceOfferId, secondOfferId);
  assert.equal(result.items[1]?.bundleRevision, 2);
  assert.equal(result.items[1]?.productTitle, "Renamed bundle");
  assert.deepEqual(previous.map(item => item.rowId), [offerRowId, bundleRowId]);
});
test("F04: a refreshed candidate cannot replace or invent the owner's reference choice", () => {
  const previous = persisted();
  const result = previewGiftMergeSelection(previous, [{ ...bundle(), referenceOfferId: offerId }]);
  assert.ok(result.ok);
  assert.equal(result.items[0]?.referenceOfferId, secondOfferId);
  const initial = previewGiftItemFromCandidate(bundle(), 1)!;
  const unchosen = previewGiftMergeSelection([initial], [{ ...bundle(), referenceOfferId: offerId }]);
  assert.ok(unchosen.ok);
  assert.equal(unchosen.items[0]?.referenceOfferId, undefined);
});
test("F04: same-revision composition or supplier changes and nonmember references fail closed", () => {
  const previous = persisted();
  for (const candidate of [
    { ...bundle(), components: [bundle().components[0]!] },
    { ...bundle(), components: bundle().components.map(component => ({ ...component, quantity: 1 })) },
    { ...bundle(), sellerId: "different-supplier" },
  ]) assert.equal(previewGiftMergeSelection(previous, [candidate]).ok, false);
  assert.equal(previewGiftMergeSelection([], [{ ...bundle(), referenceOfferId: "not-a-member" }]).ok, false);
  assert.equal(previous[1]?.referenceOfferId, secondOfferId);
});
test("F04: a new bundle revision does not inherit the prior row ID or reference", () => {
  const result = previewGiftMergeSelection(persisted(), [bundle(3)]);
  assert.ok(result.ok);
  assert.equal(result.items[0]?.bundleRevision, 3);
  assert.equal(result.items[0]?.rowId, undefined);
  assert.equal(result.items[0]?.referenceOfferId, undefined);
  assert.equal(result.items[0]?.quantity, 1);
});
test("F04: confirming existing candidates in choice mode keeps identities and forces quantity one", () => {
  const previous = persisted();
  const result = previewGiftMergeSelection(previous, previous.map(item => previewGiftCandidateFromItem(item)), { mode: "choice" });
  assert.ok(result.ok);
  assert.deepEqual(result.items.map(item => item.quantity), [1, 1]);
  assert.deepEqual(result.items.map(item => item.rowId), [offerRowId, bundleRowId]);
  assert.equal(result.items[1]?.referenceOfferId, secondOfferId);
});

import assert from "node:assert/strict";
import test from "node:test";
import { previewNewTierV2 } from "./preview-tier-v2.ts";
import { tierGiftItems, withTierGiftItems } from "./preview-tier-gift-bridge.ts";
import type { PreviewGiftItem } from "./preview-gift-candidates-base.ts";

const bundle = (revision: number, rowId: string): PreviewGiftItem => ({
  key: `bundle:b@${revision}`, kind: "bundle", rowId, bundleId: "b", bundleRevision: revision,
  referenceOfferId: "same-offer", components: [{ offerId: "same-offer", quantity: 1, availability: "available" }],
  productTitle: "Bundle", sellerId: "owner", sellerName: "Owner", quantity: 2,
  capability: "gift-only", authorization: "authorized", quantityPrecision: 0,
});

test("tier editing keeps exact bundle revision and row identity, even with a shared reference Offer", () => {
  const original = withTierGiftItems(previewNewTierV2("tier"), [bundle(1, "row-1"), bundle(2, "row-2")]);
  const items = tierGiftItems(original);
  assert.deepEqual(items.map(row => [row.key, row.rowId, row.referenceOfferId]), [
    ["bundle:b@1", "row-1", "same-offer"], ["bundle:b@2", "row-2", "same-offer"],
  ]);
  const edited = withTierGiftItems(original, [{ ...items[1]!, quantity: 3 }, items[0]!]);
  assert.deepEqual(tierGiftItems(edited).map(row => [row.bundleRevision, row.rowId, row.quantity]), [
    [2, "row-2", 3], [1, "row-1", 2],
  ]);
});

test("tier adapter does not infer the missing reference Offer or discard quantity policy", () => {
  const row = { ...bundle(1, "row-1"), referenceOfferId: null, quantityMetadataPending: true };
  const saved = tierGiftItems(withTierGiftItems(previewNewTierV2("tier"), [row]))[0]!;
  assert.equal(saved.referenceOfferId, null);
  assert.equal(saved.quantityMetadataPending, true);
});

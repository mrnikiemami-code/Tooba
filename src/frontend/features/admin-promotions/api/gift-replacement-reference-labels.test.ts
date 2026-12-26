import assert from "node:assert/strict";
import { test } from "node:test";
import { giftReferenceKey, giftReferenceLabel, readGiftReplacementNames } from "./gift-replacement-reference-labels.ts";

const id = (n: number) => "10000000-0000-4000-8000-" + String(n).padStart(12, "0");
const seller = id(100), foreign = id(101), bundle = id(102);
const offer = (n: number) => ({ rowKind: "offer", referenceOfferId: id(n), bundleId: null, bundleRevision: null });

test("seller gift names use bounded, deduplicated, owner-only exact reference batches", async () => {
  const keys = Array.from({ length: 21 }, (_, i) => giftReferenceKey(offer(i + 1)));
  const calls: number[] = [];
  const names = await readGiftReplacementNames([...keys, keys[0]], async path => {
    assert.ok(path.startsWith("/v1/seller/offers/references?"));
    const ids = new URL(path, "http://test").searchParams.getAll("includeId");
    calls.push(ids.length);
    return Response.json({ items: ids.map(offerId => ({ offerId, sellerPartyId: seller, productTitle: "Product", variantLabel: "Blue" })), totalCount: ids.length });
  }, "seller", seller);
  assert.deepEqual(calls.sort((a,b) => a-b), [1, 20]);
  assert.equal(Object.keys(names).length, 21);
  assert.equal(giftReferenceLabel(offer(21), names, "Unavailable", "en-US", "Version"), "Product · Blue");
  const denied = await readGiftReplacementNames([keys[0]], async () => Response.json({
    items: [{ offerId: id(1), sellerPartyId: foreign, productTitle: "Foreign" }], totalCount: 1,
  }), "seller", seller);
  assert.deepEqual(denied, {});
});

test("bundle names bind exact historical revisions and never show the UUID when missing", async () => {
  const row = { ...offer(1), rowKind: "bundle", bundleId: bundle, bundleRevision: 2 };
  const key = giftReferenceKey(row);
  const request = async (path: string) => {
    assert.ok(path.startsWith("/v1/seller/catalog/bundles/references?"));
    assert.deepEqual(new URL(path, "http://test").searchParams.getAll("includeRevision"), [bundle + "@2"]);
    return Response.json({ items: [{ id: bundle, bundleRevision: 2, sellerPartyId: seller, label: "Gift bundle" }], totalCount: 1 });
  };
  const names = await readGiftReplacementNames([key], request, "seller", seller);
  assert.equal(giftReferenceLabel(row, names, "Unavailable", "en-US", "Version"), "Gift bundle · Version 2");
  assert.equal(giftReferenceLabel({ ...row, bundleRevision: 3 }, names, "Unavailable", "en-US", "Version"), "Unavailable · Version 3");
});

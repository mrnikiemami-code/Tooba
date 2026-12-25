import assert from "node:assert/strict";
import { test } from "node:test";
import { resolvePreviewSelectionScope } from "./benefit-offer-selection-scope.ts";
import { benefitOfferSelectionBase } from "./benefit-offer-selection-api.ts";

const A = "11111111-1111-4111-8111-111111111111";
const B = "22222222-2222-4222-8222-222222222222";

test("OWNER SELLER: an explicit real GUID resolves to that exact seller, never a fallback", async () => {
  assert.deepEqual(await resolvePreviewSelectionScope(A), { kind: "seller", sellerPartyId: A });
  assert.deepEqual(await resolvePreviewSelectionScope(B.toLowerCase()), { kind: "seller", sellerPartyId: B.toLowerCase() });
});

test("OWNER SELLER: no seller means the platform scope", async () => {
  assert.deepEqual(await resolvePreviewSelectionScope(null), { kind: "platform" });
  assert.deepEqual(await resolvePreviewSelectionScope(undefined), { kind: "platform" });
  assert.deepEqual(await resolvePreviewSelectionScope(""), { kind: "platform" });
});

test("OWNER SELLER: a sample/fixture identity fails closed — never rewritten to a live seller", async () => {
  // These are the historical fixture ids the old resolver silently mapped to the first live seller.
  assert.equal(await resolvePreviewSelectionScope("seller-1"), null);
  assert.equal(await resolvePreviewSelectionScope("seller-2"), null);
  assert.equal(await resolvePreviewSelectionScope("sample-seller-health"), null);
});

test("OWNER SELLER: a malformed/nil-all-zero GUID cannot authorize a real read", async () => {
  assert.equal(await resolvePreviewSelectionScope("00000000-0000-0000-0000-000000000000"), null);
  assert.equal(await resolvePreviewSelectionScope("not-a-guid"), null);
});

test("OWNER SELLER: A then B stays B — no global cache leaks A's seller into B", async () => {
  assert.deepEqual(await resolvePreviewSelectionScope(A), { kind: "seller", sellerPartyId: A });
  assert.deepEqual(await resolvePreviewSelectionScope(B), { kind: "seller", sellerPartyId: B });
  assert.deepEqual(await resolvePreviewSelectionScope(null), { kind: "platform" });
  assert.deepEqual(await resolvePreviewSelectionScope(B), { kind: "seller", sellerPartyId: B });
});

test("SELLER LANE: seller scope always resolves to the authenticated seller-self route", async () => {
  assert.deepEqual(await resolvePreviewSelectionScope(null, "seller"), { kind: "seller-self" });
  assert.deepEqual(await resolvePreviewSelectionScope(undefined, "seller"), { kind: "seller-self" });
  assert.deepEqual(await resolvePreviewSelectionScope("", "seller"), { kind: "seller-self" });
  assert.deepEqual(await resolvePreviewSelectionScope(A, "seller"), { kind: "seller-self" });
  assert.equal(await resolvePreviewSelectionScope("seller-1", "seller"), null);
  assert.equal(await resolvePreviewSelectionScope("not-a-guid", "seller"), null);
  assert.equal(await resolvePreviewSelectionScope("00000000-0000-0000-0000-000000000000", "seller"), null);
});

test("SELLER LANE: seller-self selection calls the seller route and never an admin route", () => {
  assert.equal(benefitOfferSelectionBase({ kind: "seller-self" }), "/v1/seller/promotion-benefit-offer-selections");
  assert.equal(benefitOfferSelectionBase({ kind: "seller", sellerPartyId: A }), "/v1/admin/promotion-benefit-offer-selections/seller/" + A);
  assert.equal(benefitOfferSelectionBase({ kind: "platform" }), "/v1/admin/promotion-benefit-offer-selections");
});

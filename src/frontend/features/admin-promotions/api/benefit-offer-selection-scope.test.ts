import assert from "node:assert/strict";
import { test } from "node:test";
import { resolvePreviewSelectionScope } from "./benefit-offer-selection-scope.ts";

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

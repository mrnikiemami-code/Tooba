import assert from "node:assert/strict";
import { test } from "node:test";
import { resolveItemScope } from "./item-scope-api.ts";

test("F06 C: owner-scoped price read requires every exact bundle revision and valid minor units", async () => {
  const bundleId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
  const sellerId = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
  const priceId = "cccccccc-cccc-4ccc-8ccc-cccccccccccc";
  const key = { bundleId, bundleRevision: 2 };
  const body = { currency: "USD", locale: "fa-IR", scope: { mode: "direct", direct: { bundleRevisions: [key] } } };
  const quote = { ...key, sellerId, priceId, basePriceMinor: 1234, currency: "USD", compositionFingerprint: "a".repeat(64) };
  const result = { status: "valid", issueCodes: [], fingerprint: "x", productCount: 0, offerCount: 0, sellerCount: 1,
    products: [], sellerIds: [sellerId], quantityDecimalPlaces: 0, bundlePrices: [quote] };
  const actor = { kind: "seller" as const, sellerPartyId: sellerId };
  const request = (value: unknown) => async (path: string, init: RequestInit) => {
    assert.equal(path, "/v1/admin/promotion-item-scopes/seller/" + sellerId + "/resolve");
    assert.deepEqual(JSON.parse(String(init.body)), body);
    return new Response(JSON.stringify(value), { status: 200 });
  };
  assert.equal((await resolveItemScope(actor, body, { request: request(result) })).bundlePrices?.[0]?.basePriceMinor, 1234);
  for (const invalid of [{ ...result, bundlePrices: null }, { ...result, bundlePrices: [quote, quote] },
    { ...result, bundlePrices: [{ ...quote, bundleRevision: 3 }] },
    { ...result, bundlePrices: [{ ...quote, basePriceMinor: 12.34 }] },
    { ...result, bundlePrices: [{ ...quote, sellerId: priceId }] },
    { ...result, bundlePrices: [{ ...quote, currency: "IRR" }] }]) {
    await assert.rejects(resolveItemScope(actor, body, { request: request(invalid) }), /admin.invalid-response/);
  }
});

import assert from "node:assert/strict";
import test from "node:test";
import { queryItemScopeBundlePrices } from "./item-scope-api.ts";
const seller = "11111111-1111-4111-8111-111111111111";
const key = { bundleId: "22222222-2222-4222-8222-222222222222", bundleRevision: 3 };
const row = { ...key, sellerId: seller, basePriceMinor: 1995, currency: "USD" };
test("R04-02 authenticated exact bundle price read sends keys and preserves authoritative minor amount", async () => {
  for (const scope of [{ kind: "seller-self" } as const, { kind: "seller", sellerPartyId: seller } as const, { kind: "platform" } as const]) {
    const rows = await queryItemScopeBundlePrices(scope, "USD", [key], { request: async (path, init) => {
      assert.equal(path, scope.kind === "seller-self" ? "/v1/seller/promotion-item-scopes/bundle-prices"
        : scope.kind === "seller" ? "/v1/admin/promotion-item-scopes/seller/" + seller + "/bundle-prices" : "/v1/admin/promotion-item-scopes/bundle-prices");
      assert.deepEqual(JSON.parse(String(init.body)), { currency: "USD", bundleRevisions: [key] });
      return Response.json({ complete: true, rows: [row] });
    } });
    assert.deepEqual(rows, [row]);
  }
});
test("R04-02 exact bundle price rejects missing, duplicate, stale, unsafe or wrong-owner responses", async () => {
  for (const body of [
    { complete: false, rows: [] }, { complete: true, rows: [] },
    { complete: true, rows: [row, row] }, { complete: true, rows: [{ ...row, bundleRevision: 4 }] },
    { complete: true, rows: [{ ...row, sellerId: key.bundleId }] },
    { complete: true, rows: [{ ...row, basePriceMinor: Number.MAX_SAFE_INTEGER + 1 }] },
    { complete: true, rows: [{ ...row, currency: "EUR" }] },
  ]) await assert.rejects(queryItemScopeBundlePrices({ kind: "seller", sellerPartyId: seller }, "USD", [key],
    { request: async () => Response.json(body) }));
  await assert.rejects(queryItemScopeBundlePrices({ kind: "seller-self" }, "USD", [key]));
});

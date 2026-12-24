import assert from "node:assert/strict";
import { test } from "node:test";
import {
  ItemScopeRequestError,
  itemScopeBase,
  queryItemScopeSellerRoster,
  type ItemScopeSpecPayload,
} from "./item-scope-api.ts";

const SELLER = "11111111-1111-4111-8111-111111111111";
const spec: ItemScopeSpecPayload = { mode: "all" };

function respond(body: unknown, ok = true, status = 200) {
  return async () => new Response(JSON.stringify(body), { status: ok ? status : status, headers: { "Content-Type": "application/json" } });
}

test("roster adapter maps real rows, exact total and paging", async () => {
  let seenPath = "";
  let seenBody: any = null;
  const request = async (path: string, init: RequestInit) => {
    seenPath = path;
    seenBody = JSON.parse(String(init.body));
    return new Response(JSON.stringify({
      status: "valid",
      issueCodes: [],
      totalCount: 500,
      page: 2,
      pageSize: 8,
      rows: [{ sellerId: SELLER, displayName: "فروشگاه نمونه", roles: ["selling"] }],
    }), { status: 200, headers: { "Content-Type": "application/json" } });
  };
  const result = await queryItemScopeSellerRoster({ kind: "platform" }, { currency: "IRR", locale: "fa-IR", scope: spec, search: "فروشگاه", page: 2 }, { request });
  assert.equal(result.totalCount, 500);
  assert.equal(result.page, 2);
  assert.equal(result.rows.length, 1);
  assert.equal(result.rows[0].sellerId, SELLER);
  assert.deepEqual(result.rows[0].roles, ["selling"]);
  assert.ok(seenPath.endsWith("/seller-roster"));
  assert.equal(seenBody.search, "فروشگاه");
  assert.equal(seenBody.page, 2);
});

test("roster adapter rejects a row with a non-GUID seller id (fails closed, no fixture identity)", async () => {
  const request = respond({ status: "valid", totalCount: 1, page: 1, pageSize: 8, rows: [{ sellerId: "seller-1", displayName: "x", roles: [] }] });
  await assert.rejects(
    () => queryItemScopeSellerRoster({ kind: "platform" }, { currency: "IRR", locale: "fa-IR", scope: spec, page: 1 }, { request }),
    (error: unknown) => error instanceof ItemScopeRequestError,
  );
});

test("roster adapter rejects an over-cap page (>20 rows)", async () => {
  const rows = Array.from({ length: 21 }, () => ({ sellerId: SELLER, displayName: "x", roles: [] }));
  const request = respond({ status: "valid", totalCount: 21, page: 1, pageSize: 21, rows });
  await assert.rejects(
    () => queryItemScopeSellerRoster({ kind: "platform" }, { currency: "IRR", locale: "fa-IR", scope: spec, page: 1 }, { request }),
    (error: unknown) => error instanceof ItemScopeRequestError,
  );
});

test("roster adapter surfaces a non-enumerable scope status (memory-kind) without inventing rows", async () => {
  const request = respond({ status: "invalid", issueCodes: ["scope-not-enumerable"], totalCount: 0, page: 1, pageSize: 8, rows: [] });
  const result = await queryItemScopeSellerRoster({ kind: "platform" }, { currency: "IRR", locale: "fa-IR", scope: spec, page: 1 }, { request });
  assert.equal(result.status, "invalid");
  assert.deepEqual(result.issueCodes, ["scope-not-enumerable"]);
  assert.equal(result.rows.length, 0);
});

test("item scope uses canonical platform, admin-seller and authenticated seller routes", () => {
  assert.equal(itemScopeBase({ kind: "platform" }), "/v1/admin/promotion-item-scopes");
  assert.equal(itemScopeBase({ kind: "seller", sellerPartyId: SELLER }), "/v1/admin/promotion-item-scopes/seller/" + SELLER);
  assert.equal(itemScopeBase({ kind: "seller-self" }), "/v1/seller/promotion-item-scopes");
});

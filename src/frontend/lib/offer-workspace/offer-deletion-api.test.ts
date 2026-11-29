import assert from "node:assert/strict";
import test from "node:test";
import { createOfferDeletionClient, deletionSucceeded, type OfferDeleteIntent } from "./offer-deletion-api.ts";

const item: OfferDeleteIntent = { offerId: "offer-a", expectedVersion: "2026-11-29T00:00:00Z", operationId: "operation-a" };
test("stale delete is not retried with a newer revision", async () => {
  const original = globalThis.fetch;
  let count = 0;
  try {
    globalThis.fetch = async (_url, init) => {
      count++;
      assert.equal(JSON.parse(String(init?.body)).expectedVersion, item.expectedVersion);
      return Response.json({ errorCode: "concurrency.conflict" }, { status: 409 });
    };
    const row = await createOfferDeletionClient("/v1/admin/offers", () => ({})).single(item);
    assert.equal(count, 1);
    assert.equal(row.errorCode, "concurrency.conflict");
    assert.equal(deletionSucceeded(row), false);
  } finally { globalThis.fetch = original; }
});
test("HTTP success alone is not a durable receipt", async () => {
  const original = globalThis.fetch;
  try {
    globalThis.fetch = async () => Response.json({ status: "deleted" });
    const row = await createOfferDeletionClient("/v1/admin/offers", () => ({})).single(item);
    assert.equal(deletionSucceeded(row), false);
  } finally { globalThis.fetch = original; }
});
test("mixed bulk results keep the unsuccessful rows and correlate operation receipts", async () => {
  const original = globalThis.fetch;
  const protectedItem = { ...item, offerId: "offer-b", operationId: "operation-b" };
  const missingItem = { ...item, offerId: "offer-c", operationId: "operation-c" };
  try {
    globalThis.fetch = async (_url, init) => {
      assert.deepEqual(JSON.parse(String(init?.body)).items, [item, protectedItem, missingItem]);
      return Response.json({ items: [
        { offerId: protectedItem.offerId, operationId: protectedItem.operationId, status: "failed", errorCode: "offer.delete.protected" },
        { offerId: item.offerId, operationId: item.operationId, status: "deleted" },
      ] });
    };
    const rows = await createOfferDeletionClient("/v1/admin/offers", () => ({})).bulk([item, protectedItem, missingItem]);
    assert.deepEqual(rows.map(deletionSucceeded), [true, false, false]);
    assert.equal(rows[1]?.errorCode, "offer.delete.protected");
  } finally { globalThis.fetch = original; }
});

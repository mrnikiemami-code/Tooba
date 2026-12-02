import assert from "node:assert/strict";
import test from "node:test";
import { mapPaymentMethod } from "./payment-methods-api.ts";

test("delete capability requires explicit true from Payment authority", () => {
  const row = { id: "method-id", code: "manual", methodType: "Manual", isActive: true,
    updatedAt: "2026-12-02T10:00:00Z", translations: [] };
  assert.equal(mapPaymentMethod(row)?.canDelete, false);
  assert.equal(mapPaymentMethod({ ...row, canDelete: false })?.canDelete, false);
  assert.equal(mapPaymentMethod({ ...row, canDelete: "true" })?.canDelete, false);
  assert.equal(mapPaymentMethod({ ...row, canDelete: true })?.canDelete, true);
  assert.equal(mapPaymentMethod({ ...row, CanDelete: true })?.canDelete, true);
});

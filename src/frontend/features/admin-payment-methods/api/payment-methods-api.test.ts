import assert from "node:assert/strict";
import test from "node:test";
import { loadPaymentMethodManageCapability, mapPaymentMethod } from "./payment-methods-api.ts";

test("delete capability requires explicit true from Payment authority", () => {
  const row = { id: "method-id", code: "manual", isActive: true,
    updatedAt: "2026-12-02T10:00:00Z", translations: [] };
  assert.equal(mapPaymentMethod(row)?.canDelete, false);
  assert.equal(mapPaymentMethod({ ...row, canDelete: false })?.canDelete, false);
  assert.equal(mapPaymentMethod({ ...row, canDelete: "true" })?.canDelete, false);
  assert.equal(mapPaymentMethod({ ...row, canDelete: true })?.canDelete, true);
  assert.equal(mapPaymentMethod({ ...row, CanDelete: true })?.canDelete, true);
});


test("reference DTO requires no execution type and ignores legacy metadata", () => {
  const row = { id: "method-id", code: "cash-cheque", name: "Cash and cheque",
    isActive: true, updatedAt: "2026-12-02T10:00:00Z", translations: [] };
  const mapped = mapPaymentMethod(row);
  assert.equal(mapped?.code, "cash-cheque");
  assert.ok(mapped);
  assert.equal(Object.hasOwn(mapped, "methodType"), false);
  assert.deepEqual(mapPaymentMethod({ ...row, methodType: "legacy" }), mapped);
});

test("manage affordance follows the exact server authorization probe and fails closed", async () => {
  const original = globalThis.fetch;
  try {
    for (const status of [204, 200, 401, 403, 503]) {
      globalThis.fetch = async (input, init) => {
        assert.equal(input, "/v1/admin/payment-methods/manage-capability");
        assert.equal(init?.cache, "no-store");
        return new Response(null, { status });
      };
      assert.equal(await loadPaymentMethodManageCapability(), status === 204);
    }
    globalThis.fetch = async () => { throw new Error("network failure"); };
    assert.equal(await loadPaymentMethodManageCapability(), false);
  } finally {
    globalThis.fetch = original;
  }
});

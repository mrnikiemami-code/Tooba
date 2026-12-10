import assert from "node:assert/strict";
import test from "node:test";
import { createAudienceRequestHeaders, AudienceApiError } from "./audience-api.ts";

test("seller requests use seller actor and scope; old client rejects changed identity", () => {
  const previous = Object.getOwnPropertyDescriptor(globalThis, "window");
  const values = new Map([
    ["tooba.adminActorUserId", "admin-actor"],
    ["tooba.sellerActorUserId", "seller-actor"],
    ["tooba.sellerPartyId", "seller-party"],
  ]);
  Object.defineProperty(globalThis, "window", { configurable: true, value: { localStorage: { getItem: (key: string) => values.get(key) ?? null } } });
  try {
    const seller = createAudienceRequestHeaders({ kind: "seller" });
    assert.equal(seller()["X-Tooba-Dev-Actor-User-Id"], "seller-actor");
    assert.equal(seller()["X-Tooba-Seller-Party-Id"], "seller-party");
    values.set("tooba.sellerPartyId", "other-seller");
    assert.throws(() => seller(), (error: unknown) => error instanceof AudienceApiError && error.status === 409);
  } finally {
    if (previous) Object.defineProperty(globalThis, "window", previous);
    else Reflect.deleteProperty(globalThis, "window");
  }
});

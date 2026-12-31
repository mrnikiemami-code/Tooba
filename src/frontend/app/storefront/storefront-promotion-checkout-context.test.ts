import assert from "node:assert/strict";
import test from "node:test";
import { notifyCartChanged, writeCartSession, StorefrontCartApiError } from "./storefront-cart-api.ts";
import { readStoredCouponCode, writeStoredCouponCode } from "./storefront-checkout-api.ts";
import { clearPromotionDraftSession, getPromotionDraftSession, getShippingPromotionInput,
  loadStorefrontPromotionCheckoutContext } from "./storefront-promotion-checkout-context.ts";

test("server mode and protected re-capture intent are bound to the exact live cart owner", async () => {
  const cartId = "11111111-1111-4111-8111-111111111111";
  const method = "22222222-2222-4222-8222-222222222222";
  const reference = "33333333-3333-4333-8333-333333333333";
  const storage = new Map<string, string>();
  const priorWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
  const priorFetch = globalThis.fetch;
  Object.defineProperty(globalThis, "window", { configurable: true, value: {
    sessionStorage: { getItem: (key: string) => storage.get(key) ?? null,
      setItem: (key: string, value: string) => storage.set(key, value),
      removeItem: (key: string) => storage.delete(key) },
    localStorage: { getItem: () => null }, dispatchEvent: () => true,
  } });
  try {
    writeCartSession(cartId, "guest-test");
    writeStoredCouponCode("legacy-only");
    let version = 12;
    let mode = "V2";
    globalThis.fetch = async (url, init) => {
      if (String(url).endsWith("/coupon")) {
        assert.equal(JSON.parse(String(init?.body)).code, "transient");
        return Response.json({ reference, validUntil: "2099-01-01T00:00:00Z" });
      }
      assert.equal(String(url), `/v1/storefront/cart/${cartId}/promotion-checkout-context`);
      return Response.json({ cartId, cartVersion: version, shippingSelectionRevision: "9007199254740993", mode });
    };
    const context = await loadStorefrontPromotionCheckoutContext(cartId, version);
    assert.equal(context.mode, "V2");
    assert.equal(readStoredCouponCode(), null);
    assert.equal(getShippingPromotionInput(context), null);
    const session = getPromotionDraftSession(context);
    session.paymentMethodId = method;
    session.coupon = await session.controller.applyCoupon(cartId, version, "transient");
    assert.deepEqual(getShippingPromotionInput(context), {
      expectedCartVersion: version, paymentMethodId: method, shippingSelectionRevision: "9007199254740993",
      protectedCouponReference: reference, giftSelections: [],
    });
    assert.ok(![...storage.values()].some(value => value.includes("transient")));
    notifyCartChanged();
    assert.throws(() => context.assertCurrent(), StorefrontCartApiError);
    version++;
    const changed = await loadStorefrontPromotionCheckoutContext(cartId, version);
    assert.equal(getShippingPromotionInput(changed), null);
    assert.equal(getPromotionDraftSession(changed).coupon, null);
    mode = "Unknown";
    await assert.rejects(loadStorefrontPromotionCheckoutContext(cartId, version), StorefrontCartApiError);
  } finally {
    clearPromotionDraftSession();
    globalThis.fetch = priorFetch;
    if (priorWindow) Object.defineProperty(globalThis, "window", priorWindow);
    else Reflect.deleteProperty(globalThis, "window");
  }
});

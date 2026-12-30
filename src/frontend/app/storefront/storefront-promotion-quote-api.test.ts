import assert from "node:assert/strict";
import test from "node:test";
import { createStorefrontPromotionAcceptance, createStorefrontPromotionQuoteController,
  mapStorefrontPromotionQuote } from "./storefront-promotion-quote-api.ts";
import { StorefrontCartApiError, writeCartSession, notifyCartChanged } from "./storefront-cart-api.ts";
import { invalidateStorefrontSession } from "./storefront-identity-api.ts";

const cartId = "11111111-1111-4111-8111-111111111111";
const method = "22222222-2222-4222-8222-222222222222";
const expiry = "2099-01-01T00:00:00Z";
const price = {
  fingerprint: "c".repeat(64), validUntil: expiry,
  merchandiseNetMinor: "9007199254740993", merchandiseTaxMinor: "10", shippingNetMinor: "0",
  finalPayableMinor: "9007199254741003",
};
const quote = {
  cartId, cartVersion: 12, status: "Quoted", currency: "IRR", currencyScale: 0,
  proposalId: "a".repeat(64), materialFingerprint: "b".repeat(64), validUntil: expiry,
  merchandiseDiscountMinor: "100", shippingDiscountMinor: "0",
  giftChoices: null, gifts: [], payableStatus: "Quoted", payable: price,
};
const input = { cartId, expectedCartVersion: 12, paymentMethodId: method, shippingSelectionRevision: "9007199254740993" };

test("V2 quote preserves exact minor strings and rejects money on non-quoted or malformed outcomes", () => {
  assert.equal(mapStorefrontPromotionQuote(quote).payable?.finalPayableMinor, "9007199254741003");
  assert.equal(mapStorefrontPromotionQuote({ ...quote, status: "NoEligible", merchandiseDiscountMinor: null,
    shippingDiscountMinor: null }).payable?.finalPayableMinor, "9007199254741003");
  assert.throws(() => mapStorefrontPromotionQuote({ ...quote, status: "PolicyBlocked" }), StorefrontCartApiError);
  assert.throws(() => mapStorefrontPromotionQuote({ ...quote, payable: { ...price, finalPayableMinor: 10 } }), StorefrontCartApiError);
  assert.throws(() => mapStorefrontPromotionQuote({ ...quote, payable: { ...price, finalPayableMinor: "9223372036854775808" } }), StorefrontCartApiError);
  assert.throws(() => mapStorefrontPromotionQuote({ ...quote, payable: null }), StorefrontCartApiError);
});

test("quote controller binds explicit acceptance to the exact cart/selection and fences invalidation", async () => {
  const storage = new Map<string, string>();
  const priorWindow = Object.getOwnPropertyDescriptor(globalThis, "window");
  const priorFetch = globalThis.fetch;
  Object.defineProperty(globalThis, "window", { configurable: true, value: {
    sessionStorage: {
      getItem: (key: string) => storage.get(key) ?? null,
      setItem: (key: string, value: string) => storage.set(key, value),
      removeItem: (key: string) => storage.delete(key),
    },
    localStorage: { getItem: () => null },
    dispatchEvent: () => true,
  } });
  try {
    writeCartSession(cartId, "guest-test");
    let seen: Record<string, unknown> = {};
    globalThis.fetch = async (_url, init) => {
      seen = JSON.parse(String(init?.body));
      return Response.json(quote);
    };
    const controller = createStorefrontPromotionQuoteController();
    const snapshot = await controller.refresh(input);
    const accepted = createStorefrontPromotionAcceptance(snapshot);
    assert.equal(accepted.body.payableFingerprint, price.fingerprint);
    assert.equal(accepted.shippingSelectionRevision, input.shippingSelectionRevision);
    assert.deepEqual(Object.keys(seen).sort(), ["expectedCartVersion", "giftSelections", "paymentMethodId",
      "protectedCouponReference", "shippingSelectionRevision"].sort());
    assert.equal(seen.shippingSelectionRevision, input.shippingSelectionRevision);
    controller.invalidate();
    assert.throws(() => accepted.assertCurrent(), StorefrontCartApiError);

    const ref = "33333333-3333-4333-8333-333333333333";
    const calls: { url: string; body: Record<string, unknown> }[] = [];
    globalThis.fetch = async (url, init) => {
      calls.push({ url: String(url), body: JSON.parse(String(init?.body)) });
      return String(url).endsWith("/coupon")
        ? Response.json({ reference: ref, validUntil: expiry })
        : Response.json(quote);
    };
    const admitted = await controller.applyCoupon(cartId, 12, "one-time-raw");
    assert.equal(admitted.reference, ref);
    const couponQuote = await controller.refresh({ ...input, protectedCouponReference: ref });
    assert.equal(createStorefrontPromotionAcceptance(couponQuote).body.protectedCouponReference, ref);
    assert.equal(calls[0].url, "/v1/storefront/promotion/checkout/coupon");
    assert.equal(calls[0].body.code, "one-time-raw");
    assert.equal(calls[1].body.protectedCouponReference, ref);
    assert.ok(!JSON.stringify(calls[1].body).includes("one-time-raw"));
    controller.removeCoupon();
    assert.throws(() => couponQuote.assertCurrent(), StorefrontCartApiError);
    await assert.rejects(controller.refresh({ ...input, protectedCouponReference: ref }), StorefrontCartApiError);
    assert.equal(calls.length, 2, "removed coupon reference must not be sent");

    const mutationSnapshot = await controller.refresh(input);
    const mutationAcceptance = createStorefrontPromotionAcceptance(mutationSnapshot);
    notifyCartChanged(); // a successful quantity/add/remove response, even with the same cart pointer
    assert.throws(() => mutationAcceptance.assertCurrent(), StorefrontCartApiError);

    const next = await controller.refresh(input);
    invalidateStorefrontSession();
    assert.throws(() => createStorefrontPromotionAcceptance(next), StorefrontCartApiError);

    globalThis.fetch = async () => Response.json({ ...quote, cartVersion: 13 });
    await assert.rejects(controller.refresh(input), StorefrontCartApiError);
  } finally {
    globalThis.fetch = priorFetch;
    if (priorWindow) Object.defineProperty(globalThis, "window", priorWindow);
    else Reflect.deleteProperty(globalThis, "window");
  }
});

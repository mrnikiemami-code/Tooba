/**
 * TB-250 — mounted cart seller sections + money + mutations (jsdom harness).
 * Run with:
 *   npx tsx --tsconfig tsconfig.mount-tests.json --test app/storefront/storefront-cart.mount.test.ts
 */
import "../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement } from "react";
import { AppRouterContext, type AppRouterInstance } from "next/dist/shared/lib/app-router-context.shared-runtime.js";
import test from "node:test";
import {
  click,
  flush,
  mount,
  q,
  setInputValue,
  waitFor,
} from "../../features/order-carrier-execution/test-dom-harness.ts";
import { LocaleProvider } from "../../lib/i18n/locale-context.tsx";
import { StorefrontCartMountFixture } from "./storefront-cart-mount-fixture.tsx";
import { clearCartSession, writeCartSession } from "./storefront-cart-api.ts";
import { resetStorefrontSessionCacheForTests } from "./storefront-identity-api.ts";

const ARMAN = "seller-arman-250";
const NILVA = "seller-nilva-250";
const CART_ID = "11111111-1111-4111-8111-111111111250";
const COUPON_REFERENCE = "11111111-1111-4111-8111-111111111251";
const GIFT = {
  campaignId: "11111111-1111-4111-8111-111111111252",
  revisionId: "11111111-1111-4111-8111-111111111253",
  termsFingerprint: "terms",
  benefitId: "11111111-1111-4111-8111-111111111254",
  rowId: "11111111-1111-4111-8111-111111111255",
  effectiveCommitmentId: "11111111-1111-4111-8111-111111111256",
  compositionFingerprint: null,
};
const OFFER_ID = "11111111-1111-4111-8111-111111111257";
const noop = () => {};
const router: AppRouterInstance = {
  back: noop, forward: noop, refresh: noop, push: noop, replace: noop, prefetch: noop,
};

function mountCart() {
  return mount(createElement(AppRouterContext.Provider, { value: router },
    createElement(LocaleProvider, { locale: "fa" }, createElement(StorefrontCartMountFixture))));
}

type CartDto = {
  cartId: string;
  version: number;
  market: string;
  defaultCurrency: string;
  channel: string;
  itemCount: number;
  totalsByCurrency: Array<{ currency: string; subtotalExclusiveOfTax: number }>;
  lines: Array<Record<string, unknown>>;
  guestSecret: string | null;
  status: string;
};

function baseCart(version: number, overrides: Partial<CartDto> = {}): CartDto {
  return {
    cartId: CART_ID,
    version,
    market: "IR",
    defaultCurrency: "IRR",
    channel: "Marketplace",
    itemCount: 3,
    totalsByCurrency: [{ currency: "IRR", subtotalExclusiveOfTax: 600_000 }],
    guestSecret: "secret-tb250",
    status: "Active",
    lines: [
      {
        lineId: "line-samsung",
        offerId: "offer-samsung",
        catalogVariantId: "var-samsung",
        sellerPartyId: ARMAN,
        productId: "prod-samsung",
        productSlug: "samsung",
        title: "Samsung",
        sellerDisplayName: "فروشگاه آرمان",
        quantity: 1,
        unitAmountExclusiveOfTax: 100_000,
        lineAmountExclusiveOfTax: 100_000,
        currency: "IRR",
        quotedTaxExclusive: true,
        availability: "Available",
      },
      {
        lineId: "line-huawei",
        offerId: "offer-huawei",
        catalogVariantId: "var-huawei",
        sellerPartyId: ARMAN,
        productId: "prod-huawei",
        productSlug: "huawei",
        title: "Huawei",
        sellerDisplayName: "فروشگاه آرمان",
        quantity: 2,
        unitAmountExclusiveOfTax: 100_000,
        lineAmountExclusiveOfTax: 200_000,
        currency: "IRR",
        quotedTaxExclusive: true,
        availability: "Available",
      },
      {
        lineId: "line-xiaomi",
        offerId: "offer-xiaomi",
        catalogVariantId: "var-xiaomi",
        sellerPartyId: NILVA,
        productId: "prod-xiaomi",
        productSlug: "xiaomi",
        title: "Xiaomi",
        sellerDisplayName: "فروشگاه نیلوا",
        quantity: 1,
        unitAmountExclusiveOfTax: 300_000.72,
        lineAmountExclusiveOfTax: 300_000.72,
        currency: "IRR",
        quotedTaxExclusive: true,
        availability: "Available",
      },
    ],
    ...overrides,
  };
}

type Ledger = {
  cartGets: number;
  linePatches: number;
  lineDeletes: number;
  couponPosts: number;
};

function installCartFetch(state: { cart: CartDto }, mode: "Legacy" | "V2" = "Legacy") {
  const quoteBodies: Record<string, unknown>[] = [];
  const protectedPosts: Record<string, unknown>[] = [];
  const validUntil = new Date(Date.now() + 120_000).toISOString();
  const ledger: Ledger = { cartGets: 0, linePatches: 0, lineDeletes: 0, couponPosts: 0 };
  const original = globalThis.fetch;
  globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(typeof input === "string" || input instanceof URL ? input : input.url);
    const method = (init?.method ?? "GET").toUpperCase();

    if (url.includes("/api/auth/me")) {
      return new Response(JSON.stringify({ authenticated: false }), {
        status: 200,
        headers: { "Content-Type": "application/json" },
      });
    }
    if (url.includes("/v1/storefront/cart/") && url.includes("/lines/") && method === "PATCH") {
      ledger.linePatches += 1;
      const body = JSON.parse(String(init?.body ?? "{}")) as { quantity?: number };
      const lineId = url.split("/lines/")[1]?.split("?")[0] ?? "";
      const nextLines = state.cart.lines.map((line) => {
        if (line.lineId !== lineId) return line;
        const qty = body.quantity ?? Number(line.quantity);
        const unit = Number(line.unitAmountExclusiveOfTax ?? 0);
        return { ...line, quantity: qty, lineAmountExclusiveOfTax: unit * qty };
      });
      const subtotal = nextLines.reduce((sum, line) => sum + Number(line.lineAmountExclusiveOfTax ?? 0), 0);
      state.cart = {
        ...state.cart,
        version: state.cart.version + 1,
        lines: nextLines,
        itemCount: nextLines.reduce((s, l) => s + Number(l.quantity ?? 0), 0),
        totalsByCurrency: [{ currency: "IRR", subtotalExclusiveOfTax: subtotal }],
      };
      return new Response(JSON.stringify(state.cart), {
        status: 200,
        headers: { "Content-Type": "application/json" },
      });
    }
    if (url.includes("/v1/storefront/cart/") && url.includes("/lines/") && method === "DELETE") {
      ledger.lineDeletes += 1;
      const lineId = url.split("/lines/")[1]?.split("?")[0] ?? "";
      const remaining = state.cart.lines.filter((line) => line.lineId !== lineId);
      const subtotal = remaining.reduce((sum, line) => sum + Number(line.lineAmountExclusiveOfTax ?? 0), 0);
      state.cart = {
        ...state.cart,
        version: state.cart.version + 1,
        lines: remaining,
        itemCount: remaining.reduce((s, l) => s + Number(l.quantity ?? 0), 0),
        totalsByCurrency: [{ currency: "IRR", subtotalExclusiveOfTax: subtotal }],
      };
      return new Response(JSON.stringify(state.cart), {
        status: 200,
        headers: { "Content-Type": "application/json" },
      });
    }
    if (url.endsWith(`/v1/storefront/cart/${CART_ID}/promotion-checkout-context`) && method === "GET") {
      return Response.json({ cartId: CART_ID, cartVersion: state.cart.version, mode, shippingSelectionRevision: null });
    }
    if (url === "/v1/storefront/promotion/checkout/coupon" && method === "POST") {
      protectedPosts.push(JSON.parse(String(init?.body)));
      return Response.json({ reference: COUPON_REFERENCE, validUntil });
    }
    if (url.endsWith(`/v1/storefront/cart/${CART_ID}/promotion-quote-v2`) && method === "POST") {
      const body = JSON.parse(String(init?.body));
      quoteBodies.push(body);
      const cart = { cartId: CART_ID, cartVersion: state.cart.version, currency: "IRR", currencyScale: 0 };
      if (body.protectedCouponReference === COUPON_REFERENCE && !body.giftSelections.length) {
        return Response.json({
          ...cart, status: "ChoiceRequired",
          giftChoices: [{ ...cart, options: [{ selection: GIFT, rowKind: "offer", offerId: OFFER_ID }] }],
          giftPresentations: [{ selection: GIFT, title: "هدیهٔ آزمایشی" }],
        });
      }
      if (body.protectedCouponReference === COUPON_REFERENCE) {
        return Response.json({
          ...cart, status: "Quoted", proposalId: "proposal", materialFingerprint: "material", validUntil,
          merchandiseDiscountMinor: "1000", shippingDiscountMinor: "0",
        });
      }
      return Response.json({ ...cart, status: "NoEligible", proposalId: "base", materialFingerprint: "base-material", validUntil });
    }
    if (url.includes(`/v1/storefront/cart/${CART_ID}`) && method === "GET") {
      ledger.cartGets += 1;
      return new Response(JSON.stringify(state.cart), {
        status: 200,
        headers: { "Content-Type": "application/json" },
      });
    }
    if (url.includes("/v1/storefront/checkout/preview")) {
      ledger.couponPosts += 1;
      return new Response(
        JSON.stringify({
          cartId: CART_ID,
          discountAmount: 1000,
          currency: "IRR",
          subtotalExclusiveOfTax: 599_000,
          shippingAmount: 0,
          taxAmount: 0,
          payableAmount: 599_000,
          sellerOrders: [],
          shippingGroups: [],
        }),
        { status: 200, headers: { "Content-Type": "application/json" } },
      );
    }
    return new Response(JSON.stringify({ errorCode: "not_found", detail: url }), { status: 404 });
  }) as typeof fetch;

  return {
    quoteBodies,
    protectedPosts,
    get cartGets() {
      return ledger.cartGets;
    },
    get linePatches() {
      return ledger.linePatches;
    },
    get lineDeletes() {
      return ledger.lineDeletes;
    },
    get couponPosts() {
      return ledger.couponPosts;
    },
    restore() {
      globalThis.fetch = original;
    },
  };
}

test("mount cart: two seller sections, integer IRR amounts, update/remove/coupon, bounded network", async () => {
  resetStorefrontSessionCacheForTests();
  clearCartSession();
  writeCartSession(CART_ID, "secret-tb250");
  const state = { cart: baseCart(4) };
  const fx = installCartFetch(state);

  let tree: Awaited<ReturnType<typeof mountCart>> | undefined;
  try {
    tree = await mountCart();
    const container = tree.container;
    await waitFor(() => !!container.querySelector('[data-testid="cart-page"]'));
    await waitFor(() => container.querySelectorAll('[data-testid="cart-seller-section"]').length === 2);

    const sections = container.querySelectorAll('[data-testid="cart-seller-section"]');
    assert.equal(sections.length, 2);
    assert.equal(sections[0]?.getAttribute("data-seller-party-id"), ARMAN);
    assert.equal(sections[1]?.getAttribute("data-seller-party-id"), NILVA);
    assert.equal(container.querySelectorAll('[data-testid="cart-line"]').length, 3);

    const goods = q(container, '[data-testid="cart-summary-goods-amount"]');
    assert.equal(goods.getAttribute("data-goods-available"), "true");
    assert.match(goods.textContent ?? "", /ریال/);
    assert.equal((goods.textContent ?? "").includes("."), false);
    assert.equal((goods.textContent ?? "").includes("۷۲"), false);

    for (const label of [...container.querySelectorAll('[data-testid="cart-line-amount"]')].map(
      (node) => node.textContent ?? "",
    )) {
      assert.match(label, /ریال/);
      assert.equal(label.includes("."), false);
    }

    const qtyPlus = container.querySelector(
      '[data-line-id="line-huawei"] [data-testid="cart-line-qty"] button[aria-label="افزایش"]',
    ) as HTMLButtonElement;
    await click(qtyPlus);
    await waitFor(() => fx.linePatches >= 1);
    await flush();

    const removeBtn = container.querySelector(
      '[data-line-id="line-xiaomi"] [data-testid="cart-line-remove"]',
    ) as HTMLButtonElement;
    await click(removeBtn);
    await waitFor(() => fx.lineDeletes >= 1);
    await waitFor(() => container.querySelectorAll('[data-testid="cart-line"]').length === 2);

    await waitFor(() => !!container.querySelector("#cart-coupon"));
    await setInputValue(q(container, "#cart-coupon"), "SAVE");
    const apply = [...container.querySelectorAll("button")].find((b) =>
      (b.textContent ?? "").includes("اعمال"),
    );
    assert.ok(apply);
    await click(apply!);
    await waitFor(() => fx.couponPosts >= 1);
    await waitFor(() => !!container.querySelector('[data-testid="cart-coupon-message"]'));

    assert.ok(fx.cartGets <= 4, `unexpected cart GET storm: ${fx.cartGets}`);
    assert.equal(fx.linePatches, 1);
    assert.equal(fx.lineDeletes, 1);
    assert.equal(fx.couponPosts, 1);
  } finally {
    await tree?.unmount();
    fx.restore();
    clearCartSession();
  }
});

test("mount Cart V2: admit coupon, select the exact gift, re-quote and invalidate on cart mutation", async () => {
  resetStorefrontSessionCacheForTests();
  clearCartSession();
  writeCartSession(CART_ID, "secret-tb250");
  const fx = installCartFetch({ cart: baseCart(4) }, "V2");
  let tree: Awaited<ReturnType<typeof mountCart>> | undefined;
  try {
    tree = await mountCart();
    const container = tree.container;
    await waitFor(() => !!container.querySelector('[data-testid="cart-promotion-v2"]'));
    const panel = q(container, '[data-testid="cart-promotion-v2"]');
    const input = q(panel, "input");
    await waitFor(() => input instanceof HTMLInputElement && !input.disabled);
    await setInputValue(input, "PRIVATE-SAVE");
    await click(q(panel, 'button[type="submit"]'));
    await waitFor(() => Boolean(panel.querySelector("fieldset button")));
    await click(q(panel, "fieldset button"));
    await waitFor(() => panel.textContent?.includes("تخفیف کالا:") === true);

    assert.deepEqual(fx.protectedPosts, [{ cartId: CART_ID, expectedCartVersion: 4, code: "PRIVATE-SAVE" }]);
    assert.deepEqual(fx.quoteBodies.at(-1)?.giftSelections, [GIFT]);
    assert.equal(fx.quoteBodies.at(-1)?.protectedCouponReference, COUPON_REFERENCE);
    assert.equal(JSON.stringify(fx.quoteBodies).includes("PRIVATE-SAVE"), false);
    assert.equal(JSON.stringify(window.sessionStorage).includes("PRIVATE-SAVE"), false);
    assert.equal(fx.couponPosts, 0);

    await click(q(container, '[data-line-id="line-xiaomi"] [data-testid="cart-line-remove"]'));
    await waitFor(() => fx.quoteBodies.at(-1)?.expectedCartVersion === 5);
    assert.equal(fx.quoteBodies.at(-1)?.protectedCouponReference, null);
    assert.deepEqual(fx.quoteBodies.at(-1)?.giftSelections, []);
  } finally {
    await tree?.unmount();
    fx.restore();
    clearCartSession();
  }
});

import assert from "node:assert/strict";
import test from "node:test";
import { mapStorefrontCart, toCustomerCartMessage, StorefrontCartApiError } from "./storefront-cart-api.ts";

test("cart mapper keeps offer identity and ignores product price fields", () => {
  const cart = mapStorefrontCart({
    cartId: "cart-1",
    version: 4,
    market: "IR",
    currency: "IRR",
    channel: "Marketplace",
    itemCount: 2,
    subtotalExclusiveOfTax: 3580000,
    guestSecret: "once",
    price: 1,
    lines: [
      {
        lineId: "line-1",
        offerId: "offer-primary",
        catalogVariantId: "variant-1",
        sellerPartyId: "seller-1",
        productId: "product-1",
        productSlug: "linen-shirt",
        title: "پیراهن",
        sellerDisplayName: "دیجی‌استایل نمونه",
        quantity: 2,
        unitAmountExclusiveOfTax: 1790000,
        lineAmountExclusiveOfTax: 3580000,
        currency: "IRR",
        quotedTaxExclusive: true,
        price: 99,
      },
    ],
  });
  assert.equal(cart?.cartId, "cart-1");
  assert.equal(cart?.lines[0]?.offerId, "offer-primary");
  assert.equal(cart?.subtotalExclusiveOfTax, 3580000);
  assert.equal("price" in (cart?.lines[0] ?? {}), false);
});

test("bootstrapCartSessionFromQuery writes session when both ids present", async () => {
  const { bootstrapCartSessionFromQuery, readCartSession, clearCartSession } = await import("./storefront-cart-api.ts");
  const store = new Map<string, string>();
  const sessionStorage: Storage = {
    get length() {
      return store.size;
    },
    clear() {
      store.clear();
    },
    key(index) {
      return Array.from(store.keys())[index] ?? null;
    },
    getItem(k) {
      return store.has(k) ? store.get(k)! : null;
    },
    setItem(k, v) {
      store.set(k, String(v));
    },
    removeItem(k) {
      store.delete(k);
    },
  };
  (globalThis as { window?: Window }).window = {
    sessionStorage,
    dispatchEvent: () => true,
  } as unknown as Window;
  clearCartSession();
  assert.equal(bootstrapCartSessionFromQuery({ cartId: null, guestSecret: "x" }), false);
  assert.equal(bootstrapCartSessionFromQuery({ cartId: "c1", guestSecret: "s1" }), true);
  assert.deepEqual(readCartSession(), { cartId: "c1", guestSecret: "s1" });
});

test("customer cart message hides Held reservation wording", () => {
  const hidden = toCustomerCartMessage(
    new StorefrontCartApiError(409, "cart.inventory.stale", "فقط رزرو Held قابل آزادسازی یا مصرف است."),
  );
  assert.equal(hidden.includes("Held"), false);
  assert.match(hidden, /موجودی/);
});

test("customer cart message hides raw exception type names", () => {
  const hidden = toCustomerCartMessage(new StorefrontCartApiError(500, null, "PostgresException"));
  assert.equal(hidden.includes("Postgres"), false);
  assert.match(hidden, /سبد/);
});

test("cart mapper defaults missing status to Active", () => {
  const cart = mapStorefrontCart({
    cartId: "cart-status",
    version: 1,
    lines: [],
  });
  assert.equal(cart?.status, "Active");
  const converted = mapStorefrontCart({
    cartId: "cart-converted",
    version: 8,
    status: "Converted",
    lines: [],
  });
  assert.equal(converted?.status, "Converted");
});

function mockSession() {
  const store = new Map<string, string>();
  const sessionStorage: Storage = {
    get length() {
      return store.size;
    },
    clear() {
      store.clear();
    },
    key(index) {
      return Array.from(store.keys())[index] ?? null;
    },
    getItem(k) {
      return store.has(k) ? store.get(k)! : null;
    },
    setItem(k, v) {
      store.set(k, String(v));
    },
    removeItem(k) {
      store.delete(k);
    },
  };
  (globalThis as { window?: Window }).window = {
    sessionStorage,
    dispatchEvent: () => true,
  } as unknown as Window;
  return store;
}

test("committed checkout proofs are keyed by checkout and survive active cart detach", async () => {
  const {
    writeCartSession,
    clearCartSession,
    readCartSession,
    writeCommittedCheckoutProof,
    readCommittedCheckoutProof,
    persistCommittedCheckoutAndDetachActiveCart,
    resolveCommittedCheckoutAccess,
    resolvePaymentResultAccess,
  } = await import("./storefront-cart-api.ts");
  mockSession();
  writeCartSession("old-cart", "old-secret");
  persistCommittedCheckoutAndDetachActiveCart("chk-a", "old-cart");
  assert.deepEqual(readCartSession(), { cartId: null, guestSecret: null });
  assert.equal(readCommittedCheckoutProof("chk-a")?.guestSecret, "old-secret");
  writeCommittedCheckoutProof({
    checkoutId: "chk-b",
    cartId: "cart-b",
    guestSecret: "secret-b",
    storeKey: "storefront",
  });
  assert.equal(readCommittedCheckoutProof("chk-a")?.cartId, "old-cart");
  assert.equal(readCommittedCheckoutProof("chk-b")?.cartId, "cart-b");
  writeCartSession("new-cart", "new-secret");
  const accessA = resolveCommittedCheckoutAccess("chk-a");
  assert.deepEqual(accessA, { cartId: "old-cart", guestSecret: "old-secret" });
  assert.notEqual(accessA.cartId, readCartSession().cartId);
  assert.deepEqual(resolvePaymentResultAccess("pay-missing"), { cartId: null, guestSecret: null });
});

test("ensureStorefrontCart rotates Converted cart and never posts lines to it", async () => {
  const { writeCartSession, ensureStorefrontCart, addOfferToCart, readCartSession } = await import(
    "./storefront-cart-api.ts"
  );
  mockSession();
  writeCartSession("converted-cart", "old-secret");
  const calls: Array<{ url: string; method: string }> = [];
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input);
    const method = (init?.method ?? "GET").toUpperCase();
    calls.push({ url, method });
    if (url.includes("/cart/converted-cart") && method === "GET") {
      return new Response(
        JSON.stringify({
          cartId: "converted-cart",
          version: 8,
          status: "Converted",
          lines: [],
          guestSecret: "old-secret",
        }),
        { status: 200 },
      );
    }
    if (url.includes("/cart/fresh-cart") && method === "GET") {
      return new Response(
        JSON.stringify({
          cartId: "fresh-cart",
          version: 1,
          status: "Active",
          lines: [],
          guestSecret: "new-secret",
        }),
        { status: 200 },
      );
    }
    if (url.endsWith("/v1/storefront/cart") && method === "POST") {
      return new Response(
        JSON.stringify({
          cartId: "fresh-cart",
          version: 1,
          status: "Active",
          lines: [],
          guestSecret: "new-secret",
        }),
        { status: 200 },
      );
    }
    if (url.includes("/cart/fresh-cart/lines") && method === "POST") {
      return new Response(
        JSON.stringify({
          cartId: "fresh-cart",
          version: 2,
          status: "Active",
          lines: [{ lineId: "l1", offerId: "o1", quantity: 1 }],
          guestSecret: "new-secret",
        }),
        { status: 200 },
      );
    }
    return new Response(JSON.stringify({ errorCode: "cart.rejected" }), { status: 400 });
  }) as typeof fetch;
  try {
    const rotated = await ensureStorefrontCart();
    assert.equal(rotated.cartId, "fresh-cart");
    assert.equal(rotated.status, "Active");
    assert.deepEqual(readCartSession(), { cartId: "fresh-cart", guestSecret: "new-secret" });
    await addOfferToCart("o1", 1);
    assert.equal(calls.some((c) => c.url.includes("converted-cart") && c.method === "POST"), false);
    assert.equal(calls.some((c) => c.url.includes("fresh-cart/lines") && c.method === "POST"), true);
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("addOfferToCart rotates when Host omits status and rejects Converted mutation", async () => {
  const { writeCartSession, addOfferToCart, readCartSession } = await import("./storefront-cart-api.ts");
  mockSession();
  writeCartSession("stale-converted", "old-secret");
  const calls: string[] = [];
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input);
    const method = (init?.method ?? "GET").toUpperCase();
    calls.push(`${method} ${url}`);
    if (url.includes("/cart/stale-converted") && method === "GET") {
      return new Response(
        JSON.stringify({ cartId: "stale-converted", version: 4, lines: [], guestSecret: "old-secret" }),
        { status: 200 },
      );
    }
    if (url.includes("/cart/stale-converted/lines") && method === "POST") {
      return new Response(
        JSON.stringify({ errorCode: "cart.rejected", detail: "عملیات سبد انجام نشد. لطفاً دوباره تلاش کنید." }),
        { status: 400 },
      );
    }
    if (url.endsWith("/v1/storefront/cart") && method === "POST") {
      return new Response(
        JSON.stringify({ cartId: "fresh-cart", version: 1, status: "Active", lines: [], guestSecret: "new-secret" }),
        { status: 200 },
      );
    }
    if (url.includes("/cart/fresh-cart/lines") && method === "POST") {
      return new Response(
        JSON.stringify({
          cartId: "fresh-cart",
          version: 2,
          status: "Active",
          lines: [{ lineId: "l1", offerId: "o1", quantity: 1 }],
        }),
        { status: 200 },
      );
    }
    return new Response(JSON.stringify({ errorCode: "cart.rejected" }), { status: 400 });
  }) as typeof fetch;
  try {
    const next = await addOfferToCart("o1", 1);
    assert.equal(next.cartId, "fresh-cart");
    assert.deepEqual(readCartSession(), { cartId: "fresh-cart", guestSecret: "new-secret" });
    assert.equal(calls.some((row) => row.includes("stale-converted/lines")), true);
    assert.equal(calls.some((row) => row.includes("fresh-cart/lines")), true);
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("authenticated ensure prefers current cart and does not POST a guest cart", async () => {
  const { writeCartSession, ensureStorefrontCart, readCartSession, resetStorefrontMergeTransition } = await import("./storefront-cart-api.ts");
  const { resetStorefrontSessionCacheForTests } = await import("./storefront-identity-api.ts");
  mockSession();
  resetStorefrontSessionCacheForTests();
  resetStorefrontMergeTransition();
  writeCartSession("guest-cart", "guest-secret");
  const calls: string[] = [];
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input);
    const method = (init?.method ?? "GET").toUpperCase();
    calls.push(`${method} ${url}`);
    if (url.includes("/api/auth/me")) {
      return new Response(JSON.stringify({ userId: "user-1" }), { status: 200 });
    }
    if (url.includes("/cart/current")) {
      return new Response(
        JSON.stringify({
          cartId: "leftover-empty",
          version: 1,
          status: "Active",
          lines: [],
        }),
        { status: 200 },
      );
    }
    if (url.includes("/cart/merge")) {
      return new Response(
        JSON.stringify({
          cartId: "guest-cart",
          version: 2,
          status: "Active",
          lines: [{ lineId: "l1", offerId: "o1", quantity: 2 }],
        }),
        { status: 200 },
      );
    }
    return new Response(JSON.stringify({ errorCode: "cart.rejected" }), { status: 400 });
  }) as typeof fetch;
  try {
    const cart = await ensureStorefrontCart();
    assert.equal(cart.cartId, "guest-cart");
    assert.equal(cart.lines.length, 1);
    assert.deepEqual(readCartSession(), { cartId: "guest-cart", guestSecret: null });
    assert.equal(calls.some((row) => row.startsWith("POST /v1/storefront/cart") && !row.includes("merge")), false);
    assert.equal(calls.some((row) => row.includes("/cart/merge")), true);
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("cart mapper keeps quantity policy fields for mini-cart and /cart", () => {
  const cart = mapStorefrontCart({
    cartId: "cart-2",
    version: 1,
    market: "IR",
    currency: "IRR",
    channel: "Marketplace",
    itemCount: 1.5,
    subtotalExclusiveOfTax: 150000,
    lines: [
      {
        lineId: "line-2",
        offerId: "offer-2",
        catalogVariantId: "variant-2",
        sellerPartyId: "seller-2",
        title: "وزن‌دار",
        sellerDisplayName: "فروشنده",
        quantity: 1.5,
        unitAmountExclusiveOfTax: 100000,
        lineAmountExclusiveOfTax: 150000,
        currency: "IRR",
        quotedTaxExclusive: true,
        quantityDecimalPlaces: 2,
        quantityStep: 0.5,
        unitDisplayName: "کیلوگرم",
      },
    ],
  });
  assert.equal(cart?.itemCount, 1.5);
  assert.equal(cart?.lines[0]?.quantityDecimalPlaces, 2);
  assert.equal(cart?.lines[0]?.quantityStep, 0.5);
  assert.equal(cart?.lines[0]?.unitDisplayName, "کیلوگرم");
});

test("one login transition posts merge at most once even when callers race", async () => {
  const { writeCartSession, mergeStorefrontCartAfterLogin, resetStorefrontMergeTransition } = await import("./storefront-cart-api.ts");
  const { resetStorefrontSessionCacheForTests } = await import("./storefront-identity-api.ts");
  mockSession();
  resetStorefrontSessionCacheForTests();
  resetStorefrontMergeTransition();
  writeCartSession("guest-cart", "guest-secret");
  let merges = 0;
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input);
    if (url.includes("/api/auth/me")) {
      return new Response(JSON.stringify({ userId: "user-1", mobile: "09111111111" }), { status: 200 });
    }
    if (url.includes("/cart/merge")) {
      merges += 1;
      return new Response(
        JSON.stringify({
          cartId: "account-cart",
          version: 2,
          status: "Active",
          lines: [{ lineId: "l1", offerId: "o1", quantity: 2 }],
        }),
        { status: 200 },
      );
    }
    return new Response("no", { status: 404 });
  }) as typeof fetch;
  try {
    const [a, b, c] = await Promise.all([
      mergeStorefrontCartAfterLogin(),
      mergeStorefrontCartAfterLogin(),
      mergeStorefrontCartAfterLogin(),
    ]);
    assert.equal(merges, 1);
    assert.equal(a?.cartId, "account-cart");
    assert.equal(b?.cartId, "account-cart");
    assert.equal(c?.cartId, "account-cart");
    const again = await mergeStorefrontCartAfterLogin();
    assert.equal(again, null);
    assert.equal(merges, 1);
  } finally {
    globalThis.fetch = originalFetch;
    resetStorefrontMergeTransition();
    resetStorefrontSessionCacheForTests();
  }
});

test("refresh and navigation after merge do not post a second merge", async () => {
  const { writeCartSession, mergeStorefrontCartAfterLogin, loadStorefrontCart, resetStorefrontMergeTransition } = await import("./storefront-cart-api.ts");
  const { resetStorefrontSessionCacheForTests } = await import("./storefront-identity-api.ts");
  mockSession();
  resetStorefrontSessionCacheForTests();
  resetStorefrontMergeTransition();
  writeCartSession("guest-cart", "guest-secret");
  let merges = 0;
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async (input: string | URL | Request) => {
    const url = String(input);
    if (url.includes("/api/auth/me")) {
      return new Response(JSON.stringify({ userId: "user-1" }), { status: 200 });
    }
    if (url.includes("/cart/merge")) {
      merges += 1;
      return new Response(
        JSON.stringify({
          cartId: "account-cart",
          version: 2,
          status: "Active",
          lines: [{ lineId: "l1", offerId: "o1", quantity: 1 }],
        }),
        { status: 200 },
      );
    }
    if (url.includes("/cart/current")) {
      return new Response(
        JSON.stringify({
          cartId: "account-cart",
          version: 2,
          status: "Active",
          lines: [{ lineId: "l1", offerId: "o1", quantity: 1 }],
        }),
        { status: 200 },
      );
    }
    return new Response("no", { status: 404 });
  }) as typeof fetch;
  try {
    await mergeStorefrontCartAfterLogin();
    const refreshed = await loadStorefrontCart();
    const navigated = await loadStorefrontCart();
    assert.equal(merges, 1);
    assert.equal(refreshed?.cartId, "account-cart");
    assert.equal(navigated?.lines[0]?.quantity, 1);
  } finally {
    globalThis.fetch = originalFetch;
    resetStorefrontMergeTransition();
    resetStorefrontSessionCacheForTests();
  }
});

test("late old-cart response cannot write or clear a replacement cart pointer", async () => {
  const { loadStorefrontCart, readCartSession, writeCartSession } = await import("./storefront-cart-api.ts");
  const { markStorefrontSessionAnonymous, resetStorefrontSessionCacheForTests } = await import("./storefront-identity-api.ts");
  mockSession();
  markStorefrontSessionAnonymous();
  const original = globalThis.fetch;
  try {
    for (const status of [200, 404]) {
      writeCartSession("old-cart", "old-secret");
      let finish!: (response: Response) => void;
      let started!: () => void;
      const requestStarted = new Promise<void>((resolve) => { started = resolve; });
      globalThis.fetch = ((input: string | URL | Request, init?: RequestInit) => {
        assert.match(String(input), /old-cart$/);
        assert.equal(new Headers(init?.headers).get("X-Tooba-Guest-Secret"), "old-secret");
        started();
        return new Promise<Response>((resolve) => { finish = resolve; });
      }) as typeof fetch;
      const old = loadStorefrontCart();
      await requestStarted;
      writeCartSession("new-cart", "new-secret");
      const rejected = assert.rejects(old, { errorCode: "cart.version.conflict" });
      finish(new Response(JSON.stringify({ cartId: "old-cart", version: 1, status: "Active", lines: [] }), { status }));
      await rejected;
      assert.deepEqual(readCartSession(), { cartId: "new-cart", guestSecret: "new-secret" });
    }
  } finally {
    globalThis.fetch = original;
    resetStorefrontSessionCacheForTests();
  }
});

test("late authenticated current-cart read cannot restore logged-out cart", async () => {
  const { loadStorefrontCart, readCartSession, writeCartSession, clearCartSession } = await import("./storefront-cart-api.ts");
  const { markStorefrontSessionAnonymous, resetStorefrontSessionCacheForTests } = await import("./storefront-identity-api.ts");
  mockSession();
  resetStorefrontSessionCacheForTests();
  writeCartSession("account-cart", null);
  const original = globalThis.fetch;
  let finish!: (response: Response) => void;
  let started!: () => void;
  const requestStarted = new Promise<void>((resolve) => { started = resolve; });
  globalThis.fetch = ((input: string | URL | Request) => {
    if (String(input).includes("/api/auth/me")) {
      return Promise.resolve(new Response(JSON.stringify({ userId: "previous-user" })));
    }
    assert.match(String(input), /cart\/current$/);
    started();
    return new Promise<Response>((resolve) => { finish = resolve; });
  }) as typeof fetch;
  try {
    const old = loadStorefrontCart();
    await requestStarted;
    markStorefrontSessionAnonymous();
    clearCartSession();
    const rejected = assert.rejects(old, { errorCode: "cart.version.conflict" });
    finish(new Response(JSON.stringify({ cartId: "account-cart", version: 4, status: "Active", lines: [] })));
    await rejected;
    assert.deepEqual(readCartSession(), { cartId: null, guestSecret: null });
  } finally {
    globalThis.fetch = original;
    resetStorefrontSessionCacheForTests();
  }
});

test("rotating an active cart without a new guest secret never carries the old secret", async () => {
  const { readCartSession, writeCartSession } = await import("./storefront-cart-api.ts");
  mockSession();
  writeCartSession("old-cart", "old-secret");
  writeCartSession("new-cart", undefined);
  assert.deepEqual(readCartSession(), { cartId: "new-cart", guestSecret: null });
});

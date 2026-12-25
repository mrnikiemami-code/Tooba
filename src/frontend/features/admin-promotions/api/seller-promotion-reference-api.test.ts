import assert from "node:assert/strict";
import { test } from "node:test";
import { createOperationalGiftSelectionAdapter } from "../operational/operational-gift-adapter.ts";
import { loadSellerOfferCurrencies, loadSellerReferencePage } from "./seller-promotion-reference-api.ts";
import { bundleReferenceIdentity, loadBundleReferenceRevisions, type PromotionReferenceRequest } from "./condition-reference-api.ts";

const id = (n: number) => "10000000-0000-0000-0000-" + String(n).padStart(12, "0");
const SELLER = "11111111-1111-4111-8111-111111111111";
const json = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status });

function recorder(handler: (path: string, init: RequestInit) => Response | Promise<Response>) {
  const calls: { path: string; init: RequestInit }[] = [];
  const request: PromotionReferenceRequest = async (path, init) => {
    calls.push({ path, init });
    return handler(path, init);
  };
  return { calls, request };
}

test("SELLER LANE: offer page query uses only the seller offers route and maps price and offer facts", async () => {
  const { calls, request } = recorder(() => json({
    items: [{
      offerId: id(1), productTitle: "کالای ۱", variantLabel: "قرمز", sellerDisplayName: "فروشگاه آرمان",
      sellerSku: "SKU-1", status: "active", amount: 125000, currency: "IRR", sellerPartyId: SELLER,
      giftCapable: true, saleCapable: false,
    }],
    page: 1, pageSize: 20, totalCount: 1,
  }));

  const page = await loadSellerReferencePage("offer", "  کالا ", 1, undefined, "gift", request, { sellerId: SELLER });

  assert.equal(calls.length, 1);
  assert.equal(calls[0].path, "/v1/seller/offers/query");
  assert.equal(calls[0].init.method, "POST");
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), {
    page: 1,
    pageSize: 20,
    search: "کالا",
    sort: [],
    filters: [{ field: "capability", operator: "equals", value: "gift" }],
  });
  assert.equal(page.total, 1);
  assert.equal(page.source, "reference");
  assert.equal(page.rows[0].id, id(1));
  assert.equal(page.rows[0].label, "کالای ۱ · قرمز · فروشگاه آرمان · SKU-1");
  assert.deepEqual(page.rows[0].price, { amount: 125000, currency: "IRR", sellerId: SELLER });
  assert.deepEqual(page.rows[0].offer, {
    productTitle: "کالای ۱", variantLabel: "قرمز", sellerLabel: "فروشگاه آرمان", sellerSku: "SKU-1",
    status: "active", giftCapable: true, saleCapable: false,
  });
});

test("SELLER LANE: offer page fails closed on invalid input, malformed payloads and server errors", async () => {
  let invoked = 0;
  const request: PromotionReferenceRequest = async () => {
    invoked += 1;
    return json({ items: [], totalCount: 0 });
  };
  await assert.rejects(loadSellerReferencePage("offer", "", 0, undefined, "gift", request), /reference-unavailable/);
  await assert.rejects(loadSellerReferencePage("offer", "", 100001, undefined, "gift", request), /reference-unavailable/);
  await assert.rejects(loadSellerReferencePage("offer", "x".repeat(201), 1, undefined, "gift", request), /reference-unavailable/);
  await assert.rejects(loadSellerReferencePage("offer", "", 1, undefined, "other" as "gift", request), /reference-unavailable/);
  await assert.rejects(loadSellerReferencePage("offer", "", 1, [id(1), id(1)], "gift", request), /reference-unavailable/);
  await assert.rejects(loadSellerReferencePage("offer", "", 2, [id(1)], "gift", request), /reference-unavailable/);
  assert.equal(invoked, 0);

  const duplicate = recorder(() => json({
    items: [{ offerId: id(1), productTitle: "A" }, { offerId: id(1), productTitle: "B" }], totalCount: 2,
  }));
  await assert.rejects(loadSellerReferencePage("offer", "", 1, undefined, "gift", duplicate.request), /reference-unavailable/);

  const missingId = recorder(() => json({ items: [{ productTitle: "A" }], totalCount: 1 }));
  await assert.rejects(loadSellerReferencePage("offer", "", 1, undefined, "sale", missingId.request), /reference-unavailable/);

  const oversized = recorder(() => json({
    items: Array.from({ length: 21 }, (_, i) => ({ offerId: id(i + 1), productTitle: "P" + i })), totalCount: 21,
  }));
  await assert.rejects(loadSellerReferencePage("offer", "", 1, undefined, "gift", oversized.request), /reference-unavailable/);

  const inconsistentTotal = recorder(() => json({
    items: [{ offerId: id(1), productTitle: "A" }], totalCount: 0,
  }));
  await assert.rejects(loadSellerReferencePage("offer", "", 1, undefined, "gift", inconsistentTotal.request), /reference-unavailable/);

  const denied = recorder(() => json({ errorCode: "seller.authorization.denied" }, 403));
  await assert.rejects(loadSellerReferencePage("offer", "", 1, undefined, "gift", denied.request), /reference-unavailable/);
  assert.equal(denied.calls.every((call) => call.path === "/v1/seller/offers/query"), true);
});

test("SELLER LANE: offer resolution reads the seller offer item route and keeps missing offers unavailable", async () => {
  const { calls, request } = recorder((path) => {
    if (path === "/v1/seller/offers/" + id(1)) {
      return json({ offerId: id(1), productTitle: "هدیه", amount: 5000, currency: "IRR", sellerPartyId: SELLER });
    }
    if (path === "/v1/seller/offers/" + id(2)) return json({ errorCode: "promotion.missing" }, 404);
    return json({ errorCode: "seller.authorization.denied" }, 403);
  });

  const page = await loadSellerReferencePage("offer", "", 1, [id(1), id(2), id(3)], "gift", request, { sellerId: SELLER });

  assert.deepEqual(calls.map((call) => call.path), [
    "/v1/seller/offers/" + id(1),
    "/v1/seller/offers/" + id(2),
    "/v1/seller/offers/" + id(3),
  ]);
  assert.equal(page.total, 3);
  assert.equal(page.rows[0].label, "هدیه");
  assert.deepEqual(page.rows[0].price, { amount: 5000, currency: "IRR", sellerId: SELLER });
  assert.deepEqual(page.rows[1], { id: id(2), label: "", source: "unavailable" });
  assert.deepEqual(page.rows[2], { id: id(3), label: "", source: "unavailable" });

  const mismatch = recorder(() => json({ offerId: id(9), productTitle: "دیگر" }));
  await assert.rejects(
    loadSellerReferencePage("offer", "", 1, [id(1)], "gift", mismatch.request, { sellerId: SELLER }),
    /reference-unavailable/,
  );

  const serverError = recorder(() => json({ errorCode: "server.failure" }, 500));
  await assert.rejects(
    loadSellerReferencePage("offer", "", 1, [id(1)], "gift", serverError.request, { sellerId: SELLER }),
    /reference-unavailable/,
  );
});

test("SELLER LANE: product and variant pages call seller catalog routes and id lookups fail closed", async () => {
  const product = recorder(() => json({ items: [{ productId: id(1), title: "محصول" }], totalCount: 1 }));
  const products = await loadSellerReferencePage("product", "  م ح ", 2, undefined, "gift", product.request, { locale: "fa-IR" });
  assert.equal(product.calls.length, 1);
  const productUrl = new URL(product.calls[0].path, "http://seller.local");
  assert.equal(productUrl.pathname, "/v1/seller/catalog-products");
  assert.equal(productUrl.searchParams.get("page"), "2");
  assert.equal(productUrl.searchParams.get("pageSize"), "20");
  assert.equal(productUrl.searchParams.get("locale"), "fa-IR");
  assert.equal(productUrl.searchParams.get("search"), "م ح");
  assert.deepEqual(products.rows, [{ id: id(1), label: "محصول", source: "reference" }]);

  const variant = recorder(() => json({
    items: [{ catalogVariantId: id(2), productTitle: "محصول", catalogCode: "V-1" }], totalCount: 1,
  }));
  const variants = await loadSellerReferencePage("variant", "", 1, undefined, "gift", variant.request);
  assert.equal(variant.calls.length, 1);
  const variantUrl = new URL(variant.calls[0].path, "http://seller.local");
  assert.equal(variantUrl.pathname, "/v1/seller/catalog-variants");
  assert.equal(variantUrl.searchParams.get("page"), "1");
  assert.equal(variantUrl.searchParams.get("pageSize"), "20");
  assert.equal(variantUrl.searchParams.get("locale"), null);
  assert.deepEqual(variants.rows, [{ id: id(2), label: "محصول · V-1", source: "reference" }]);

  let invoked = 0;
  const forbiddenRequest: PromotionReferenceRequest = async () => {
    invoked += 1;
    return json({ items: [], totalCount: 0 });
  };
  const productIds = await loadSellerReferencePage("product", "", 1, [id(1), id(2)], "gift", forbiddenRequest);
  const variantIds = await loadSellerReferencePage("variant", "", 1, [id(2)], "gift", forbiddenRequest);
  assert.equal(invoked, 0);
  assert.deepEqual(productIds, {
    rows: [{ id: id(1), label: "", source: "unavailable" }, { id: id(2), label: "", source: "unavailable" }],
    total: 2, source: "reference",
  });
  assert.deepEqual(variantIds, { rows: [{ id: id(2), label: "", source: "unavailable" }], total: 1, source: "reference" });

  const noTitle = recorder(() => json({ items: [{ productId: id(1) }], totalCount: 1 }));
  await assert.rejects(loadSellerReferencePage("product", "", 1, undefined, "gift", noTitle.request), /reference-unavailable/);
  const noCode = recorder(() => json({ items: [{ catalogVariantId: id(2) }], totalCount: 1 }));
  await assert.rejects(loadSellerReferencePage("variant", "", 1, undefined, "gift", noCode.request), /reference-unavailable/);
});

test("SELLER LANE: self reference reads the seller dashboard and never fabricates an identity", async () => {
  const dashboard = recorder((path) => {
    assert.equal(path, "/v1/seller/dashboard");
    return json({ sellerDisplayName: "فروشگاه آرمان" });
  });
  const self = await loadSellerReferencePage("seller", "", 1, undefined, "gift", dashboard.request, { sellerId: SELLER.toUpperCase() });
  assert.equal(dashboard.calls.length, 1);
  assert.deepEqual(self, {
    rows: [{ id: SELLER.toLowerCase(), label: "فروشگاه آرمان", source: "reference" }],
    total: 1, source: "reference",
  });

  const filtered = await loadSellerReferencePage("seller", "ناموجود", 1, undefined, "gift", dashboard.request, { sellerId: SELLER });
  assert.deepEqual(filtered, { rows: [], total: 0, source: "reference" });

  const secondPage = await loadSellerReferencePage("seller", "", 2, undefined, "gift", dashboard.request, { sellerId: SELLER });
  assert.deepEqual(secondPage, { rows: [], total: 0, source: "reference" });

  const byIds = await loadSellerReferencePage("seller", "", 1, [SELLER, id(2)], "gift", dashboard.request, { sellerId: SELLER });
  assert.deepEqual(byIds, {
    rows: [
      { id: SELLER, label: "فروشگاه آرمان", source: "reference" },
      { id: id(2), label: "", source: "unavailable" },
    ],
    total: 2, source: "reference",
  });

  let invoked = 0;
  const noSellerRequest: PromotionReferenceRequest = async () => {
    invoked += 1;
    return json({ sellerDisplayName: "should-not-be-read" });
  };
  assert.deepEqual(
    await loadSellerReferencePage("seller", "", 1, undefined, "gift", noSellerRequest, {}),
    { rows: [], total: 0, source: "reference" },
  );
  assert.deepEqual(
    await loadSellerReferencePage("seller", "", 1, [id(1)], "gift", noSellerRequest, {}),
    { rows: [{ id: id(1), label: "", source: "unavailable" }], total: 1, source: "reference" },
  );
  assert.equal(invoked, 0);

  const offline = recorder(() => json({ errorCode: "seller.authorization.denied" }, 403));
  assert.deepEqual(
    await loadSellerReferencePage("seller", "", 1, undefined, "gift", offline.request, { sellerId: SELLER }),
    { rows: [], total: 0, source: "reference" },
  );
});

test("SELLER LANE: admin-only reference kinds fail closed without any server request", async () => {
  let invoked = 0;
  const request: PromotionReferenceRequest = async () => {
    invoked += 1;
    return json({ items: [], totalCount: 0 });
  };
  for (const kind of ["brand", "category", "market"] as const) {
    assert.deepEqual(
      await loadSellerReferencePage(kind, "", 1, undefined, "gift", request),
      { rows: [], total: 0, source: "reference" },
    );
    assert.deepEqual(
      await loadSellerReferencePage(kind, "", 1, [id(1)], "gift", request),
      { rows: [{ id: id(1), label: "", source: "unavailable" }], total: 1, source: "reference" },
    );
  }
  assert.equal(invoked, 0);
});

test("SELLER LANE: currency options come from the seller-owned currencies route", async () => {
  const { calls, request } = recorder(() => json([
    { code: "IRR", englishName: "Iranian Rial", nativeName: "ریال", decimalPlaces: 0 },
  ]));
  const currencies = await loadSellerOfferCurrencies(request);
  assert.deepEqual(calls.map((call) => call.path), ["/v1/seller/offers/currencies"]);
  assert.deepEqual(currencies, [{ code: "IRR", englishName: "Iranian Rial", nativeName: "ریال", decimalPlaces: 0 }]);

  const failed = recorder(() => json({ errorCode: "seller.authorization.denied" }, 403));
  await assert.rejects(loadSellerOfferCurrencies(failed.request), /reference-unavailable/);

  const malformed = recorder(() => json({ items: [] }));
  await assert.rejects(loadSellerOfferCurrencies(malformed.request), /offer\.currency\.invalid_reference/);
});

const bundleRow = (rev: number, seller = SELLER) => ({ id: id(1), label: "Bundle", bundleRevision: rev, compositionMode: "fixed_all_of", sellerPartyId: seller, currency: "IRR", components: [{ offerId: id(2), sellerPartyId: seller, quantity: 1 }], isPublishable: true });

test("F04-01 seller bundle list is owner-scoped and actual, never admin", async () => {
  const { calls, request } = recorder(() => json({ items: [bundleRow(2)], totalCount: 1 }));
  const result = await loadSellerReferencePage("bundle", "", 1, undefined, "gift", request, { sellerId: SELLER });
  assert.equal(result.rows[0]?.bundle?.bundleRevision, 2);
  assert.match(calls[0]!.path, /^\/v1\/seller\/catalog\/bundles\/references\?/);
  const foreign = recorder(() => json({ items: [bundleRow(2, id(99))], totalCount: 1 }));
  await assert.rejects(loadSellerReferencePage("bundle", "", 1, undefined, "gift", foreign.request, { sellerId: SELLER }), /reference-unavailable/);
});

test("F04-01 exact seller bundle read keeps two revisions of one identity and refuses a substituted revision", async () => {
  const keys = [bundleReferenceIdentity(id(1), 1), bundleReferenceIdentity(id(1), 2)];
  const { calls, request } = recorder(() => json({ items: [bundleRow(1), bundleRow(2)], totalCount: 2 }));
  const rows = await loadBundleReferenceRevisions(keys, request, "seller", SELLER);
  assert.deepEqual(rows.map(row => bundleReferenceIdentity(row.id, row.bundle?.bundleRevision)), keys);
  const url = new URL(calls[0]!.path, "https://example.test");
  assert.equal(url.pathname, "/v1/seller/catalog/bundles/references");
  assert.deepEqual(url.searchParams.getAll("includeRevision"), keys);
  const wrong = recorder(() => json({ items: [bundleRow(3)], totalCount: 1 }));
  await assert.rejects(loadBundleReferenceRevisions(keys, wrong.request, "seller", SELLER), /reference-unavailable/);
  await assert.rejects(loadBundleReferenceRevisions(keys, null, "seller", SELLER), /reference-unavailable/);
});

test("F04-02 gift-only Offer without a default price stays on the candidate page", async () => {
  const { request } = recorder(() => json({ items: [{
    offerId: id(1), sellerPartyId: SELLER, productTitle: "هدیه",
    status: "Active", giftCapable: true, saleCapable: false, amount: null, currency: "",
  }], totalCount: 1 }));
  const adapter = createOperationalGiftSelectionAdapter(request, { lane: "seller", sellerId: SELLER });
  const page = await adapter.readPage({ source: "offer", page: 1, pageSize: 20, search: "" });
  assert.equal(page.total, 1);
  assert.equal(page.rows[0]?.key, "offer:" + id(1));
  assert.equal(page.rows[0]?.capability, "gift-only");
});

test("F04-02 seller Offer reads reject absent owner, missing identity, and foreign owner", async () => {
  for (const payload of [
    { productTitle: "A", sellerPartyId: SELLER },
    { offerId: id(1), productTitle: "A" },
    { offerId: id(1), productTitle: "A", sellerPartyId: id(99) },
  ]) {
    const exact = recorder(() => json(payload));
    await assert.rejects(loadSellerReferencePage("offer", "", 1, [id(1)], "gift", exact.request, { sellerId: SELLER }), /reference-unavailable/);
    const page = recorder(() => json({ items: [payload], totalCount: 1 }));
    await assert.rejects(loadSellerReferencePage("offer", "", 1, undefined, "gift", page.request, { sellerId: SELLER }), /reference-unavailable/);
  }
});

test("F04-04 temporary insufficient bundle component stock stays authorized but unavailable", async () => {
  const { request } = recorder(path => path.startsWith("/v1/seller/catalog/bundles/references")
    ? json({ items: [bundleRow(2)], totalCount: 1 })
    : json({ offerId: id(2), sellerPartyId: SELLER, productTitle: "Component", status: "Active",
      giftCapable: true, saleCapable: false, giftAvailableQuantity: 0, unitQuantityMetadataAvailable: true,
      unitQuantityDecimalPlaces: 0 }));
  const adapter = createOperationalGiftSelectionAdapter(request, { lane: "seller", sellerId: SELLER });
  const page = await adapter.readPage({ source: "bundle", search: "", page: 1, pageSize: 20 });
  assert.equal(page.total, 1);
  assert.equal(page.rows[0]?.authorization, "authorized");
  assert.equal(page.rows[0]?.availability, "unavailable");
  assert.equal(adapter.validateSelection(page.rows).ok, true);
});

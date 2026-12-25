import "../../../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement } from "react";
import test from "node:test";
import { ensureDom, flush, mount, q, waitFor, type MountedTree } from "../../../../features/order-carrier-execution/test-dom-harness.ts";
import { ApprovedCatalogContext } from "../../../../features/admin-promotions/approved/catalog-context.tsx";
import { createApprovedCatalogSnapshot } from "../../../../features/admin-promotions/approved/catalog-snapshot.ts";
import { PromotionPartnerRuntimeContext, type PromotionPartnerLane } from "../../../../features/admin-promotions/approved/partner-runtime-context.tsx";
import {
  checkSetPriceEligibility, useCampaignItemScopeResolutions, useSetPriceEligibility,
} from "../../../../features/admin-promotions/approved/preview-item-scope-resolution.ts";
import { readScopedPriceRows } from "../../../../features/admin-promotions/approved/preview-scoped-price-data.ts";
import { previewEmptyItemScope, type PreviewItemScope } from "../../../../features/admin-promotions/approved/preview-model-item-scope.ts";
import { previewCampaignFromTemplate, previewEmptyLimits } from "../../../../features/admin-promotions/approved/preview-model-templates.ts";
import { previewNewGroup } from "../../../../features/admin-promotions/approved/preview-model-conditions.ts";
import type { PreviewCampaign } from "../../../../features/admin-promotions/approved/preview-model.ts";
import type { PromotionReferenceRequest } from "../../../../features/admin-promotions/index.ts";

const operationalCatalog = createApprovedCatalogSnapshot({ operational: true });
const scope: PreviewItemScope = { ...previewEmptyItemScope(), mode: "all" };
const baseCampaign = previewCampaignFromTemplate("campaign-r1", {}, "custom", {
  condition: previewNewGroup("root"), rewards: [], stacking: "stackable", priority: 0,
  exclusiveGroup: null, limits: previewEmptyLimits(), claimPolicy: "auto", couponCode: null,
});
const campaign: PreviewCampaign = {
  ...baseCampaign,
  rules: [{ id: "rule-r1", condition: baseCampaign.condition, rewards: [], itemScope: scope }],
  activeRuleId: "rule-r1",
};
const sellerId = "11111111-1111-4111-8111-444444444444";
const offerId = "11111111-1111-4111-8111-333333333333";
const productId = "11111111-1111-4111-8111-555555555555";

function resolvePayload(fingerprint: string, eligible = 1, offerCount = 1) {
  return {
    status: "valid", issueCodes: [], fingerprint, productCount: 1, offerCount, sellerCount: 1,
    products: [{ productId, name: "Product" }], sellerIds: [sellerId],
    eligibleOfferCount: eligible, ineligibleOfferCount: 0, quantityDecimalPlaces: 0,
  };
}

function resolveResponse(fingerprint: string, eligible = 1): Response {
  return new Response(JSON.stringify(resolvePayload(fingerprint, eligible)), { status: 200 });
}

function matchedResponse(fingerprint: string): Response {
  return new Response(JSON.stringify({
    status: "valid", issueCodes: [], fingerprint, totalCount: 1, page: 1, pageSize: 20,
    rows: [{
      offerId, productId, productTitle: "Product", variantLabel: null, sellerId,
      sellerName: "Seller", sellerSku: null, amount: 50000, amountExact: "50000", currency: "IRR",
    }],
  }), { status: 200 });
}

function deferredRequest(seen: string[]) {
  const pending: Array<(response: Response) => void> = [];
  const request: PromotionReferenceRequest = async (path) => {
    seen.push(path);
    return new Promise<Response>((resolve) => pending.push(resolve));
  };
  return {
    request,
    release: (fingerprint: string, eligible = 1) => {
      while (pending.length > 0) pending.shift()!(resolveResponse(fingerprint, eligible));
    },
  };
}

function ScopeProbe() {
  const state = useCampaignItemScopeResolutions(campaign, "IRR", "fa-IR", null);
  const rule = state.byRuleId["rule-r1"];
  const status = rule?.status ?? "missing";
  const fingerprint = rule?.status === "ready" ? rule.result.fingerprint : "";
  return createElement("div", {
    "data-testid": "scope-probe", "data-status": status, "data-fingerprint": fingerprint,
  });
}

function PriceProbe() {
  const state = useSetPriceEligibility(scope, "IRR", "fa-IR", null, 100000, true);
  const eligible = state.status === "ready" ? String(state.eligible) : "";
  return createElement("div", {
    "data-testid": "price-probe", "data-status": state.status, "data-eligible": eligible,
  });
}

function Host({ request, lane = "admin", seller }: {
  request: PromotionReferenceRequest | null;
  lane?: PromotionPartnerLane;
  seller?: string | null;
}) {
  return createElement(ApprovedCatalogContext.Provider, { value: operationalCatalog },
    createElement(PromotionPartnerRuntimeContext.Provider,
      { value: { kind: "operational", request, lane, sellerId: seller ?? null } },
      createElement("div", null, createElement(ScopeProbe), createElement(PriceProbe))));
}

function attribute(tree: MountedTree, testId: string, name: string): string {
  return q(tree.container, `[data-testid="${testId}"]`).getAttribute(name) ?? "";
}

function settle(ms = 40): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

ensureDom();

test("R1: explicit null operational transport is rejected before item-scope, price and selection reads", async () => {
  const originalFetch = globalThis.fetch;
  let ambient = 0;
  globalThis.fetch = (async () => { ambient += 1; throw new Error("ambient fetch forbidden"); }) as typeof fetch;
  const tree = await mount(createElement(Host, { request: null }));
  try {
    await waitFor(() => attribute(tree, "scope-probe", "data-status") === "unavailable");
    assert.equal(attribute(tree, "price-probe", "data-status"), "unavailable");
    assert.equal(attribute(tree, "scope-probe", "data-fingerprint"), "");
    assert.equal(attribute(tree, "price-probe", "data-eligible"), "");
    assert.deepEqual(
      await checkSetPriceEligibility(scope, "IRR", "fa-IR", null, 100000, { request: null, lane: "admin" }),
      { ok: false, code: "scope-unavailable" },
    );
    assert.deepEqual(
      await checkSetPriceEligibility(scope, "IRR", "fa-IR", null, 100000, { lane: "seller" }),
      { ok: false, code: "scope-unavailable" },
    );
    await assert.rejects(readScopedPriceRows(scope, "IRR", "fa-IR", null, { request: null, lane: "admin" }), /scope-unavailable/);
    await assert.rejects(readScopedPriceRows(scope, "IRR", "fa-IR", null, { request: null, lane: "seller" }), /scope-unavailable/);
    assert.equal(ambient, 0);
  } finally {
    await tree.unmount();
    globalThis.fetch = originalFetch;
  }
});

test("R1: old same-key ready scope and price state are invalidated immediately when the request changes", async () => {
  const seenA: string[] = [];
  const requestA: PromotionReferenceRequest = async (path) => {
    seenA.push(path);
    return resolveResponse("A", 1);
  };
  const tree = await mount(createElement(Host, { request: requestA }));
  try {
    await waitFor(() => attribute(tree, "scope-probe", "data-status") === "ready"
      && attribute(tree, "price-probe", "data-status") === "ready");
    assert.equal(attribute(tree, "scope-probe", "data-fingerprint"), "A");
    assert.equal(attribute(tree, "price-probe", "data-eligible"), "1");

    const seenB: string[] = [];
    const deferredB = deferredRequest(seenB);
    await tree.rerender(createElement(Host, { request: deferredB.request }));

    assert.equal(attribute(tree, "scope-probe", "data-status"), "loading");
    assert.equal(attribute(tree, "scope-probe", "data-fingerprint"), "");
    assert.equal(attribute(tree, "price-probe", "data-status"), "loading");
    assert.equal(attribute(tree, "price-probe", "data-eligible"), "");

    await waitFor(() => seenB.length >= 2);
    deferredB.release("B", 2);
    await waitFor(() => attribute(tree, "scope-probe", "data-status") === "ready"
      && attribute(tree, "price-probe", "data-status") === "ready");
    assert.equal(attribute(tree, "scope-probe", "data-fingerprint"), "B");
    assert.equal(attribute(tree, "price-probe", "data-eligible"), "2");
    assert.equal(seenA.length, 2);
    assert.equal(seenB.length, 2);
  } finally {
    await tree.unmount();
  }
});

test("R1: stale in-flight scope and price responses from the previous request are ignored", async () => {
  const seenA: string[] = [];
  const deferredA = deferredRequest(seenA);
  const tree = await mount(createElement(Host, { request: deferredA.request }));
  try {
    await waitFor(() => seenA.length >= 2);
    const seenB: string[] = [];
    const requestB: PromotionReferenceRequest = async (path) => {
      seenB.push(path);
      return resolveResponse("B", 2);
    };
    await tree.rerender(createElement(Host, { request: requestB }));
    await waitFor(() => attribute(tree, "scope-probe", "data-status") === "ready"
      && attribute(tree, "price-probe", "data-status") === "ready");
    assert.equal(attribute(tree, "scope-probe", "data-fingerprint"), "B");
    assert.equal(attribute(tree, "price-probe", "data-eligible"), "2");

    deferredA.release("A", 9);
    await settle();
    await flush();
    assert.equal(attribute(tree, "scope-probe", "data-status"), "ready");
    assert.equal(attribute(tree, "scope-probe", "data-fingerprint"), "B");
    assert.equal(attribute(tree, "price-probe", "data-status"), "ready");
    assert.equal(attribute(tree, "price-probe", "data-eligible"), "2");
    assert.equal(seenB.length, 2);
  } finally {
    await tree.unmount();
  }
});

test("R1/F02: seller lane hook and scoped-price reads stay on seller-owned routes with the captured request", async () => {
  const originalFetch = globalThis.fetch;
  let ambient = 0;
  globalThis.fetch = (async () => { ambient += 1; throw new Error("ambient fetch forbidden"); }) as typeof fetch;
  const seen: string[] = [];
  const request: PromotionReferenceRequest = async (path) => {
    seen.push(path);
    return path.endsWith("/matched") ? matchedResponse("seller-fp") : resolveResponse("seller-fp", 2);
  };
  const tree = await mount(createElement(Host, { request, lane: "seller", seller: sellerId }));
  try {
    await waitFor(() => attribute(tree, "scope-probe", "data-status") === "ready"
      && attribute(tree, "price-probe", "data-status") === "ready");
    assert.equal(attribute(tree, "scope-probe", "data-fingerprint"), "seller-fp");
    assert.equal(attribute(tree, "price-probe", "data-eligible"), "2");
    assert.ok(seen.length >= 2);
    assert.ok(seen.every(path => path === "/v1/seller/promotion-item-scopes/resolve"), seen.join(","));

    const before = seen.length;
    const rows = await readScopedPriceRows(scope, "IRR", "fa-IR", null, { request, lane: "seller", decimalPlaces: 0 });
    assert.equal(rows.length, 1);
    assert.equal(rows[0]?.sellerId, sellerId);
    assert.deepEqual(seen.slice(before), [
      "/v1/seller/promotion-item-scopes/resolve",
      "/v1/seller/promotion-item-scopes/matched",
    ]);
    assert.ok(!seen.some(path => path.includes("/v1/admin/")), seen.join(","));
    assert.equal(ambient, 0);
  } finally {
    await tree.unmount();
    globalThis.fetch = originalFetch;
  }
});

test("R1: admin scoped-price reads forward the captured request instead of using ambient admin fetch", async () => {
  const originalFetch = globalThis.fetch;
  let ambient = 0;
  globalThis.fetch = (async () => { ambient += 1; throw new Error("ambient fetch forbidden"); }) as typeof fetch;
  const seen: string[] = [];
  const request: PromotionReferenceRequest = async (path) => {
    seen.push(path);
    return path.endsWith("/matched") ? matchedResponse("admin-fp") : resolveResponse("admin-fp", 1);
  };
  try {
    const rows = await readScopedPriceRows(scope, "IRR", "fa-IR", null, { request, lane: "admin", decimalPlaces: 0 });
    assert.equal(rows.length, 1);
    assert.deepEqual(seen, [
      "/v1/admin/promotion-item-scopes/resolve",
      "/v1/admin/promotion-item-scopes/matched",
    ]);
    assert.equal(ambient, 0);
  } finally {
    globalThis.fetch = originalFetch;
  }
});

/**
 * TB-253-R2 … TB-254 — operational delivery group workflow.
 *
 * TB-254 (user visual rejection «این چیه … اون تیک‌ها چیه؟»): the normal delivery card is DISPLAY of
 * server-owned groups + their parcels. Reviewed quantities and the explicit parcel-reuse choice live
 * in the ONE titled Marketplace group dialog, and exactly one surface owns parcel actions.
 *
 * Static structure is asserted with renderToStaticMarkup; behaviour (dialog review, single-flight,
 * refusal retention, lost response, viewer scope, one parcel owner) with a real jsdom + react-dom
 * mount of the shipped panel.
 * Run with:
 *   npx tsx --tsconfig tsconfig.mount-tests.json --test app/admin/orders/admin-order-operational-delivery.mount.test.ts
 */
import "../../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { act, createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import test from "node:test";
import { toast } from "react-toastify";
import { mapAdminOrderDetail } from "../admin-api.ts";
import type {
  AdminOperationalDeliveryGroup,
  AdminOrderDetail,
  AdminOrderLine,
  AdminShipment,
} from "./admin-order-model.ts";
import { AdminOrderOperationalDeliverySection } from "./admin-order-operational-delivery-section.tsx";
import { AdminOrderItemsShippingPanel } from "../admin-order-items-shipping-panel.tsx";
import { clearShipmentPlanAttempt } from "./admin-shipment-plan-attempt.ts";
import {
  click,
  clickBurst,
  ensureDom,
  flush,
  mount,
  q,
  qq,
  setInputValue,
  waitFor,
} from "../../../features/order-carrier-execution/test-dom-harness.ts";
import {
  clearOperationalGroupAttempt,
  readOperationalGroupAttempt,
  resolveOperationalGroupAttempt,
} from "./operational-group-occurrence-store.ts";
import {
  PostDispatchExceptionDialog,
  readPostDispatchAttempt,
  writePostDispatchAttempt,
  type PostDispatchExceptionRequest,
} from "../../../features/order-operational-groups/index.ts";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";

const CHECKOUT = "c1";
const GROUP_KEY = "mp-post-combined";

// Server-render of the dialog needs the global React that the mount harness installs.
ensureDom();

const PREPARE_SELECTOR = `[data-testid='admin-order-operational-prepare-${GROUP_KEY}']`;
const DIALOG_ROOT_SELECTOR = `[data-testid='admin-order-operational-dialog-${GROUP_KEY}']`;
const DIALOG_SUBMIT_SELECTOR = `[data-testid='admin-order-operational-dialog-submit-${GROUP_KEY}']`;
const RECONCILE_RETRY_SELECTOR = `[data-testid='admin-order-operational-reconcile-retry-${GROUP_KEY}']`;
const RETAINED_OPEN_SELECTOR = `[data-testid='admin-order-operational-retained-${GROUP_KEY}']`;
const WORKFLOW_ERROR_SELECTOR = "[data-testid='admin-order-operational-workflow-error']";
const QTY_OL1_SELECTOR = "[data-testid='admin-order-operational-qty-ol1']";
const REUSE_SH1_SELECTOR = "[data-testid='admin-order-operational-reuse-parcel-sh1']";

/** Opaque handle of the one dialog surface, so "inside the dialog" is asserted, not assumed. */
function insideDialog(element: Element | null): boolean {
  return Boolean(element?.closest("dialog"));
}

/** Strips dialog bodies so "the normal page has no inline selection control" is measurable. */
function outsideDialogs(html: string): string {
  return html.replace(/<dialog[^>]*>[\s\S]*?<\/dialog>/g, "<dialog></dialog>");
}

async function openGroupDialog(container: HTMLElement): Promise<void> {
  await waitFor(() => qq(container, PREPARE_SELECTOR).length === 1);
  await click(q(container, PREPARE_SELECTOR));
  await flush();
  assert.ok(qq(container, DIALOG_ROOT_SELECTOR).length === 1, "the group dialog must be the review surface");
}

async function submitGroupDialog(container: HTMLElement): Promise<void> {
  await click(q(container, DIALOG_SUBMIT_SELECTOR));
  await flush();
}

function baseDetail(overrides: Partial<AdminOrderDetail> = {}): AdminOrderDetail {
  const mapped = mapAdminOrderDetail({
    checkoutId: CHECKOUT,
    reference: "R1",
    currency: "IRR",
    sellerOrders: [
      {
        sellerOrderId: "so1",
        orderNumber: "SO-1",
        sellerDisplayName: "آرمان",
        lines: [{
          orderLineId: "ol1",
          offerId: "o1",
          productTitle: "شال آرمان",
          quantity: 2,
          quantityPacked: 2,
          quantityAllocated: 0,
          unitAmount: 1000,
          linePayable: 2000,
          currency: "IRR",
        }],
        shipments: [],
      },
      {
        sellerOrderId: "so2",
        orderNumber: "SO-2",
        sellerDisplayName: "نیلوا",
        lines: [{
          orderLineId: "ol2",
          offerId: "o2",
          productTitle: "پیراهن نیلوا",
          quantity: 1,
          quantityPacked: 1,
          quantityAllocated: 0,
          unitAmount: 3000,
          linePayable: 3000,
          currency: "IRR",
        }],
        shipments: [],
      },
    ],
    shippingGroups: [
      {
        shippingGroupId: "g1",
        sellerOrderId: "so1",
        sellerPartyId: "sp1",
        methodCode: "post",
        methodLabel: "پیشتاز",
        serviceCode: null,
        optionCode: null,
        shippingChargeSnapshot: 125000,
        currency: "IRR",
        deliveryDate: "2026-11-10",
        deliveryTimeWindow: "14:00–15:00",
        deliveryTimeZone: "Asia/Tehran",
        ownerKind: "Marketplace",
        ownerTenantKey: null,
        ownerSellerPartyId: null,
        orderLineIds: ["ol1"],
        createParcelEligible: true,
        createParcelBlockReasonFa: null,
        payableAtCheckoutAmount: 125000,
        carrierCollectAmount: 0,
        transportMode: "Manual",
      },
      {
        shippingGroupId: "g2",
        sellerOrderId: "so2",
        sellerPartyId: "sp2",
        methodCode: "post",
        methodLabel: "پیشتاز",
        serviceCode: null,
        optionCode: null,
        shippingChargeSnapshot: 125000,
        currency: "IRR",
        deliveryDate: "2026-11-10",
        deliveryTimeWindow: "14:00–15:00",
        deliveryTimeZone: "Asia/Tehran",
        ownerKind: "Marketplace",
        ownerTenantKey: null,
        ownerSellerPartyId: null,
        orderLineIds: ["ol2"],
        createParcelEligible: true,
        createParcelBlockReasonFa: null,
        payableAtCheckoutAmount: 125000,
        carrierCollectAmount: 0,
        transportMode: "Manual",
      },
    ],
    operationalDeliveryGroups: [
      {
        operationalGroupKey: GROUP_KEY,
        methodLabel: "پیشتاز",
        methodCode: "post",
        serviceCode: null,
        optionCode: null,
        deliveryDate: "2026-11-10",
        deliveryTimeWindow: "14:00–15:00",
        responsibilityLabelFa: "ارسال توسط مارکت‌پلیس",
        isCrossSellerMarketplace: true,
        separateReasonFa: null,
        consolidateEligible: true,
        consolidateBlockReasonFa: null,
        combinedFeeTotal: 250000,
        currency: "IRR",
        members: [
          {
            shippingGroupId: "g1",
            sellerOrderId: "so1",
            sellerPartyId: "sp1",
            sellerDisplayName: "آرمان",
            orderLineIds: ["ol1"],
            createParcelEligible: true,
            createParcelBlockReasonFa: null,
            transportMode: "Manual",
            feeAmount: 125000,
            currency: "IRR",
            lines: [{
              orderLineId: "ol1",
              title: "شال آرمان",
              remainingPackedQuantity: 2,
              packedQuantity: 2,
            }],
          },
          {
            shippingGroupId: "g2",
            sellerOrderId: "so2",
            sellerPartyId: "sp2",
            sellerDisplayName: "نیلوا",
            orderLineIds: ["ol2"],
            createParcelEligible: true,
            createParcelBlockReasonFa: null,
            transportMode: "Manual",
            feeAmount: 125000,
            currency: "IRR",
            lines: [{
              orderLineId: "ol2",
              title: "پیراهن نیلوا",
              remainingPackedQuantity: 1,
              packedQuantity: 1,
            }],
          },
        ],
        feeBreakdown: [
          { shippingGroupId: "g1", sellerDisplayName: "آرمان", feeAmount: 125000, currency: "IRR" },
          { shippingGroupId: "g2", sellerDisplayName: "نیلوا", feeAmount: 125000, currency: "IRR" },
        ],
        actorMayManageOperations: true,
      },
    ],
  });
  assert.ok(mapped);
  return { ...mapped!, ...overrides };
}

function withParcels(detail: AdminOrderDetail, packaged: boolean): AdminOrderDetail {
  return {
    ...detail,
    sellerOrders: detail.sellerOrders.map((seller, idx) => ({
      ...seller,
      shipments: [{
        shipmentId: `sh${idx + 1}`,
        status: "Created",
        carrierDisplayName: "پست",
        shippingGroupId: idx === 0 ? "g1" : "g2",
        shippingMethodCode: "post",
        itemCount: 1,
        lines: [{ orderLineId: idx === 0 ? "ol1" : "ol2", quantity: 1 }],
        trackingReference: null,
        activePackageNumber: packaged ? `PKG-${idx + 1}` : null,
        packageLockedReasonFa: null,
      }],
    })),
  };
}

/** TB-270-R3: the exact request URL is part of the fact, so a plan preview for the SOURCE cannot pass as the child. */
type FetchCall = { method: string; url: string; body: Record<string, unknown> };

function installFetch(responder: (call: FetchCall, index: number) => Response | Promise<Response>): FetchCall[] {
  const calls: FetchCall[] = [];
  const original = globalThis.fetch;
  globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const method = (init?.method ?? "GET").toUpperCase();
    let body: Record<string, unknown> = {};
    if (typeof init?.body === "string") {
      body = JSON.parse(init.body) as Record<string, unknown>;
    }
    const call = { method, url: String(input), body };
    calls.push(call);
    try {
      return await responder(call, calls.length);
    } catch (error) {
      if (error instanceof Error) throw error;
      throw new Error(String(error));
    }
  }) as typeof fetch;
  (globalThis as typeof globalThis & { __restoreFetch?: () => void }).__restoreFetch = () => {
    globalThis.fetch = original;
  };
  return calls;
}

function restoreFetch() {
  const g = globalThis as typeof globalThis & { __restoreFetch?: () => void };
  g.__restoreFetch?.();
  delete g.__restoreFetch;
}

/**
 * The panel's default viewer scope is the anonymous group scope (`DEFAULT_ADMIN_ACTOR_ID` is empty).
 * Tests share one jsdom sessionStorage, so an attempt retained by a previous failing test must be
 * cleared explicitly instead of leaking into the next mount.
 */
function resetGroupScope(checkout: string, scopeKey: string | null = null) {
  clearOperationalGroupAttempt(checkout, GROUP_KEY, scopeKey);
  sessionStorage.removeItem(`tb.operational-group-attempt.v2:${checkout}:__group__:${GROUP_KEY}`);
}

function operationsPage(
  extraActions: Array<Record<string, unknown>> = [],
  packingModes?: string[],
) {
  return new Response(
    JSON.stringify({
      checkoutId: CHECKOUT,
      actions: [
        {
          code: "prepare_operational_group",
          labelFa: "ایجاد مرسوله‌ها و بستهٔ مشترک",
          labelEn: "Prepare group parcels and common package",
          requiredPermission: "order.handle",
          requiresConfirm: true,
          confirmMessageFa: "تأیید؟",
          ...(packingModes ? { packingModes } : {}),
        },
        ...extraActions,
      ],
      lineCapabilities: [],
      sellerCapabilities: [],
    }),
    { status: 200, headers: { "content-type": "application/json" } },
  );
}

function shipmentAction(code: string, sellerOrderId: string, shipmentId: string) {
  return {
    code,
    labelFa: code,
    labelEn: code,
    sellerOrderId,
    fulfillmentId: `f-${sellerOrderId}`,
    shipmentId,
    requiredPermission: "order.handle",
    requiresConfirm: false,
    confirmMessageFa: null,
  };
}

function postResponse(status: number, payload: unknown) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { "content-type": "application/json" },
  });
}

/**
 * Tests share one jsdom sessionStorage, so a post-dispatch envelope retained by a previous case must be
 * cleared explicitly instead of leaking a reconcile entry into the next mount. The fixture's fulfillment
 * id is the seller order id (the detail carries no fulfillmentId).
 */
function clearPostDispatchForParcel(shipmentId: string, fulfillmentId = "so1") {
  for (const mode of ["record_non_delivery", "start_return", "record_return_receipt", "resend_shipment"] as const) {
    sessionStorage.removeItem(
      `tb.post-dispatch-attempt.v1:${CHECKOUT}:__viewer__:${fulfillmentId}:${shipmentId}:${mode}`,
    );
  }
}

/**
 * TB-258-R3: the RAW sessionStorage envelope for one parcel, read from real storage (never the store's
 * in-memory mirror). Non-null proves the reviewed request was reload-durable at that moment.
 */
function durablePostDispatchEnvelope(checkoutId: string, shipmentId: string, fulfillmentId = "so1"): string | null {
  const prefix = `tb.post-dispatch-attempt.v1:${checkoutId}:`;
  for (let index = 0; index < sessionStorage.length; index += 1) {
    const key = sessionStorage.key(index);
    if (!key || !key.startsWith(prefix) || !key.includes(`:${fulfillmentId}:${shipmentId}:`)) continue;
    const raw = sessionStorage.getItem(key);
    if (raw && raw.includes(shipmentId)) return raw;
  }
  return null;
}

// ---------------------------------------------------------------- TB-254 display

test("TB-254 static render: the group card is display-only and owns no inline selection control", () => {
  const detail = withParcels(baseDetail(), false);
  let prepareCalls = 0;
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => {
        prepareCalls += 1;
      },
    }),
  );

  // Readable delivery facts and the group action.
  assert.match(html, /ارسال سفارش/);
  assert.ok(html.includes(`admin-order-operational-group-${GROUP_KEY}`));
  assert.match(html, /data-cross-seller="true"/);
  assert.match(html, /آرمان/);
  assert.match(html, /نیلوا/);
  assert.match(html, /شال آرمان/);
  assert.match(html, /پیراهن نیلوا/);
  assert.match(html, /هزینهٔ ارسال/);
  assert.match(html, /admin-order-operational-parcel-sh1/);
  assert.match(html, /admin-order-operational-prepare-mp-post-combined/);
  assert.match(html, /آماده‌سازی ارسال گروه/);
  assert.doesNotMatch(html, /store-alpha|Asia\/Tehran|tenant/i);

  // The normal page (everything outside the dialog body) has no checkbox and no quantity field.
  const page = outsideDialogs(html);
  assert.doesNotMatch(page, /type="checkbox"/i);
  assert.doesNotMatch(page, /inputmode="decimal"/i);

  // …and the review controls live inside the one titled dialog, not on the card.
  assert.match(html, /<dialog/);
  assert.match(html, /admin-order-operational-dialog-mp-post-combined/);
  assert.match(html, /admin-order-operational-reuse-parcel-sh1/);
  assert.match(html, /admin-order-operational-qty-ol1/);
  assert.ok(insideDialogMarkup(html, "admin-order-operational-qty-ol1"), "quantity input must sit inside the dialog");
  assert.ok(insideDialogMarkup(html, "admin-order-operational-reuse-parcel-sh1"), "reuse choice must sit inside the dialog");
  assert.equal(prepareCalls, 0);
});

/** True when `testId` occurs after the opening <dialog> and before its close. */
function insideDialogMarkup(html: string, testId: string): boolean {
  const dialogStart = html.indexOf("<dialog");
  const dialogEnd = html.indexOf("</dialog>", dialogStart);
  if (dialogStart < 0 || dialogEnd < 0) return false;
  const index = html.indexOf(`data-testid="${testId}"`);
  return index > dialogStart && index < dialogEnd;
}

/**
 * TB-266-R1: an order created before a captured shipping group existed has no accepted group history, so the
 * forward create is permanently impossible. The section must state that permanent fact instead of asking for a
 * reload of something that will never appear.
 */
test("TB-266-R1 static render: an uncaptured historical order states the permanent reason, not a reload", () => {
  const packedDetail = baseDetail({ shippingGroups: [], operationalDeliveryGroups: [] });
  const packedHtml = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: packedDetail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
    }),
  );
  assert.ok(packedHtml.includes("admin-order-operational-delivery-no-captured-group"));
  assert.doesNotMatch(packedHtml, /admin-order-operational-delivery-empty/);
  assert.match(packedHtml, /گروه ارسال ثبت‌شده ندارد/);
  assert.match(packedHtml, /ایجاد مرسوله برای این سفارش ممکن نیست/);
  assert.doesNotMatch(packedHtml, /دوباره بارگذاری/);
  assert.doesNotMatch(packedHtml, /ایجاد مرسوله</);

  // A genuinely transient empty projection (nothing packed yet) keeps the ordinary retry copy.
  const emptyDetail = baseDetail({ shippingGroups: [], operationalDeliveryGroups: [] });
  for (const seller of emptyDetail.sellerOrders) {
    for (const line of seller.lines) line.quantityPacked = 0;
  }
  const emptyHtml = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: emptyDetail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
    }),
  );
  assert.ok(emptyHtml.includes("admin-order-operational-delivery-empty"));
  assert.doesNotMatch(emptyHtml, /admin-order-operational-delivery-no-captured-group/);
});

test("TB-254 mounted: the operational section has no selection control outside the dialog", async () => {
  resetGroupScope(CHECKOUT);
  installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(200, { ok: true });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: withParcels(baseDetail(), false),
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(mounted.container, PREPARE_SELECTOR).length === 1);
    const section = q(mounted.container, "[data-testid='admin-order-operational-delivery']");
    const inlineCheckboxes = qq(section, "input[type='checkbox']").filter((el) => !insideDialog(el));
    const inlineQuantity = qq(section, "input[inputmode='decimal']").filter((el) => !insideDialog(el));
    assert.equal(inlineCheckboxes.length, 0, "no unexplained checkbox on the delivery card");
    assert.equal(inlineQuantity.length, 0, "no quantity field on the delivery card");

    // The same controls exist, but only inside the dialog surface.
    assert.ok(insideDialog(q(mounted.container, REUSE_SH1_SELECTOR)));
    assert.ok(insideDialog(q(mounted.container, QTY_OL1_SELECTOR)));
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-254 mounted: a group-covered parcel has exactly ONE owner; an orphan parcel stays in the seller list", async () => {
  resetGroupScope(CHECKOUT);
  installFetch((call) => {
    if (call.method === "GET") {
      return operationsPage([
        shipmentAction("assign_tracking", "so1", "sh1"),
        shipmentAction("assign_tracking", "so2", "sh2"),
      ]);
    }
    return postResponse(200, { ok: true });
  });
  try {
    const detail = withParcels(baseDetail(), false);
    // A legacy parcel of so1 that no operational group covers.
    detail.sellerOrders = detail.sellerOrders.map((seller) =>
      seller.id === "so1"
        ? {
          ...seller,
          shipments: [
            ...(seller.shipments ?? []),
            {
              shipmentId: "shx",
              status: "Created",
              carrierDisplayName: "پست",
              shippingGroupId: null,
              shippingMethodCode: "post",
              itemCount: 1,
              lines: [{ orderLineId: "ol1", quantity: 1 }],
              trackingReference: null,
              activePackageNumber: null,
              packageLockedReasonFa: null,
            },
          ],
        }
        : seller,
    );

    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail,
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(mounted.container, PREPARE_SELECTOR).length === 1);
    await flush();

    // Group parcels appear once, inside the operational card.
    assert.equal(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh1']").length, 1);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh2']").length, 1);
    // …and not a second time as a seller-aside card.
    assert.equal(qq(mounted.container, "[data-testid='admin-order-shipment-card-sh1']").length, 0);
    assert.equal(qq(mounted.container, `[data-testid='admin-order-seller-shipments-so2']`).length, 0);

    // The one permitted next action is rendered exactly once — by the group card.
    const tracking = qq(mounted.container, "[data-testid='admin-order-shipment-assign-tracking-sh1']");
    assert.equal(tracking.length, 1);
    assert.ok(tracking[0].closest("[data-testid='admin-order-operational-delivery']"));

    // A parcel outside every group keeps the seller list (nothing is silently hidden).
    const aside = q(mounted.container, "[data-testid='admin-order-seller-shipments-so1']");
    assert.equal(qq(aside, "[data-testid='admin-order-shipment-card-shx']").length, 1);
    assert.equal(qq(aside, "[data-testid='admin-order-shipment-card-sh1']").length, 0);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-254 mounted: a Store-owned group with existing parcels has no selection control and one tracking action", async () => {
  resetGroupScope(CHECKOUT);
  installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("assign_tracking", "so1", "sh1")]);
    return postResponse(200, { ok: true });
  });
  try {
    const detail = withParcels(baseDetail(), false);
    detail.operationalDeliveryGroups = [{
      ...detail.operationalDeliveryGroups![0],
      isCrossSellerMarketplace: false,
      responsibilityLabelFa: "ارسال توسط فروشگاه",
      members: [detail.operationalDeliveryGroups![0].members[0]],
      feeBreakdown: [detail.operationalDeliveryGroups![0].feeBreakdown[0]],
    }];
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail,
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-operational-group-${GROUP_KEY}']`).length === 1);
    await flush();

    const section = q(mounted.container, "[data-testid='admin-order-operational-delivery']");
    // No consolidation surface at all for a store-owned group…
    assert.equal(qq(section, "dialog").length, 0);
    assert.equal(qq(section, `[data-testid='admin-order-operational-dialog-${GROUP_KEY}']`).length, 0);
    // …and therefore no checkbox / quantity field / consolidate entry.
    assert.equal(qq(section, "input[type='checkbox']").length, 0);
    assert.equal(qq(section, "input[inputmode='decimal']").length, 0);
    assert.equal(qq(section, "[data-testid^='admin-order-operational-prepare-']").length, 0);
    // The parcel's permitted next action is still reachable exactly once.
    assert.equal(qq(section, "[data-testid='admin-order-shipment-assign-tracking-sh1']").length, 1);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

// ---------------------------------------------------------------- TB-254-R1 readability / package owner

test("TB-254-R1 mounted: a shared package has ONE owner row and no duplicate locked-child action", async () => {
  resetGroupScope(CHECKOUT);
  installFetch((call) => {
    if (call.method === "GET") {
      return operationsPage([
        shipmentAction("dispatch_shipment", "so1", "sh1"),
        shipmentAction("dispatch_shipment", "so2", "sh2"),
      ]);
    }
    return postResponse(200, { ok: true });
  });
  try {
    const detail = withParcels(baseDetail(), false);
    // Both member parcels joined the SAME consolidated package.
    detail.sellerOrders = detail.sellerOrders.map((seller) => ({
      ...seller,
      shipments: (seller.shipments ?? []).map((shipment) => ({
        ...shipment,
        activePackageNumber: "PKG-9",
        packageLockedReasonFa: "این مرسوله در بستهٔ مشترک است.",
      })),
    }));

    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail,
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(mounted.container, PREPARE_SELECTOR).length === 1);
    await flush();

    // Exactly ONE package owner row for the shared package…
    assert.equal(qq(mounted.container, "[data-testid='admin-order-operational-package-lock-PKG-9']").length, 1);
    // …and the locked children expose no competing lifecycle action.
    for (const id of ["sh1", "sh2"]) {
      assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-parcel-${id}']`).length, 0);
      assert.equal(qq(mounted.container, `[data-testid='admin-order-shipment-dispatch-${id}']`).length, 0);
      assert.equal(qq(mounted.container, `[data-testid='admin-order-shipment-card-${id}']`).length, 0);
    }
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-254-R1 mounted: essential item titles wrap instead of truncating (group card + dialog)", async () => {
  resetGroupScope(CHECKOUT);
  installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(200, { ok: true });
  });
  try {
    const longTitle = "شال پشمی بافت‌دستی طرح ترمه با حاشیهٔ ابریشمی و جعبهٔ هدیهٔ چرمی — مدل زمستانهٔ ویژه";
    const detail = baseDetail();
    detail.operationalDeliveryGroups = detail.operationalDeliveryGroups!.map((group) => ({
      ...group,
      members: group.members.map((member) => ({
        ...member,
        lines: member.lines?.map((line) => ({ ...line, title: longTitle })),
      })),
    }));
    detail.sellerOrders = detail.sellerOrders.map((seller) => ({
      ...seller,
      lines: seller.lines.map((line) => ({ ...line, title: longTitle })),
    }));

    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail, checkoutId: CHECKOUT }),
    );
    await openGroupDialog(mounted.container);

    // Group card title: full identification, no ellipsis class, wraps to the next line.
    const cardTitle = q(mounted.container, "[data-testid='admin-order-operational-item-ol1'] span");
    assert.equal(cardTitle.textContent, longTitle);
    assert.ok(!cardTitle.className.includes("truncate"));
    assert.ok(cardTitle.className.includes("break-words"));

    // Dialog review title: same contract.
    const dialogTitle = q(mounted.container, `[data-testid='admin-order-operational-line-ol1'] span`);
    assert.equal(dialogTitle.textContent, longTitle);
    assert.ok(!dialogTitle.className.includes("truncate"));
    assert.ok(dialogTitle.className.includes("break-words"));

    // The review quantity input is a 44px target, not a compact 28px box.
    const qty = q(mounted.container, QTY_OL1_SELECTOR) as HTMLInputElement;
    assert.ok(qty.className.includes("min-h-11"));
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-254-R1 mounted: a retained envelope keeps its recorded titles after partial progress", async () => {
  resetR4Attempt();
  const restoreViewer = withR4Viewer();
  installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(500, { error: { code: "order.operation.failed" } });
  });
  try {
    const first = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: R4_CHECKOUT },
        checkoutId: R4_CHECKOUT,
      }),
    );
    await openGroupDialog(first.container);
    await submitGroupDialog(first.container);
    await waitFor(() => qq(first.container, RETAINED_OPEN_SELECTOR).length === 1);
    await first.unmount();

    // Partial server progress: every packed quantity is now consumed, so the fresh review rows are
    // empty. The RECORDED request must still be readable (titles + quantities), not "کالای سفارش".
    const progressed = baseDetail();
    progressed.operationalDeliveryGroups = progressed.operationalDeliveryGroups!.map((group) => ({
      ...group,
      members: group.members.map((member) => ({
        ...member,
        lines: member.lines?.map((line) => ({ ...line, remainingPackedQuantity: 0 })),
      })),
    }));
    const second = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...progressed, checkoutId: R4_CHECKOUT },
        checkoutId: R4_CHECKOUT,
      }),
    );
    await waitFor(() => qq(second.container, RETAINED_OPEN_SELECTOR).length === 1);
    await click(q(second.container, RETAINED_OPEN_SELECTOR));
    await flush();

    const line1 = q(second.container, "[data-testid='admin-order-operational-retained-line-ol1']");
    const line2 = q(second.container, "[data-testid='admin-order-operational-retained-line-ol2']");
    assert.match(line1.textContent ?? "", /شال آرمان/);
    assert.match(line1.textContent ?? "", /۲/);
    assert.match(line2.textContent ?? "", /پیراهن نیلوا/);
    assert.doesNotMatch(line1.textContent ?? "", /کالای سفارش/);
    // The page outside the dialog still owns no review input.
    const outside = outsideDialogs(second.container.innerHTML);
    assert.doesNotMatch(outside, /inputmode="decimal"/);
    assert.doesNotMatch(outside, /type="checkbox"/);
    await second.unmount();
  } finally {
    restoreFetch();
    restoreViewer();
    resetR4Attempt();
  }
});

// ---------------------------------------------------------------- TB-253-R2 behaviour via the dialog

test("mounted: reviewed quantities produce exactly one group request across two sellers", async () => {
  resetGroupScope(CHECKOUT);
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(200, {
      ok: true,
      code: "prepare_operational_group",
      packageNumber: "PKG-1",
    });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: baseDetail(),
        checkoutId: CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    assert.equal((q(mounted.container, QTY_OL1_SELECTOR) as HTMLInputElement).value, "2");
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts.length, 1);
    assert.equal(posts[0].body.code, "prepare_operational_group");
    assert.deepEqual(posts[0].body.operationalGroupShippingGroupIds, ["g1", "g2"]);
    assert.deepEqual(posts[0].body.selections, [
      { orderLineId: "ol1", quantity: 2 },
      { orderLineId: "ol2", quantity: 1 },
    ]);
    assert.deepEqual(posts[0].body.reuseShipmentIds, []);
    assert.equal(posts[0].body.shippingMethodCode, null);
    const occurrence = posts[0].body.operationalGroupOccurrenceId;
    assert.equal(typeof occurrence, "string");
    assert.match(
      String(occurrence),
      /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i,
    );
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("mounted: same-tick double submit performs exactly one mutation", async () => {
  resetGroupScope(CHECKOUT);
  let release: (() => void) | null = null;
  const gate = new Promise<void>((resolve) => {
    release = resolve;
  });
  const calls = installFetch(async (call) => {
    if (call.method === "GET") return operationsPage();
    await gate;
    return postResponse(200, { ok: true, code: "prepare_operational_group" });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: baseDetail(),
        checkoutId: CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    await clickBurst(q(mounted.container, DIALOG_SUBMIT_SELECTOR), 2);
    assert.equal(calls.filter((c) => c.method === "POST").length, 1);
    release?.();
    await flush();
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("mounted: retry keeps the prebound occurrence; a completed run mints a new one", async () => {
  resetGroupScope(CHECKOUT);
  let attempts = 0;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    attempts += 1;
    if (attempts === 1) {
      return postResponse(409, { error: { code: "order.operational_group.workflow_pending" } });
    }
    return postResponse(200, { ok: true, code: "prepare_operational_group" });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: baseDetail(),
        checkoutId: CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await waitFor(() => qq(mounted.container, WORKFLOW_ERROR_SELECTOR).length === 1);
    await flush();

    // Unresolved: the dialog is read-only and only replays the recorded envelope.
    assert.equal(qq(mounted.container, PREPARE_SELECTOR).length, 0);
    assert.equal((q(mounted.container, QTY_OL1_SELECTOR) as HTMLInputElement).disabled, true);
    await click(q(mounted.container, RECONCILE_RETRY_SELECTOR));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts[0].body.operationalGroupOccurrenceId, posts[1].body.operationalGroupOccurrenceId);

    // The successful second attempt finished the occurrence: the next deliberate run is a new one.
    await flush();
    await waitFor(() => qq(mounted.container, PREPARE_SELECTOR).length === 1);
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 3);
    const third = calls.filter((c) => c.method === "POST")[2];
    assert.notEqual(third.body.operationalGroupOccurrenceId, posts[0].body.operationalGroupOccurrenceId);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("mounted: remount after a lost response reuses the same prebound occurrence", async () => {
  resetGroupScope(CHECKOUT);
  let attempt = 0;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    attempt += 1;
    if (attempt === 1) throw new TypeError("network down");
    return postResponse(200, { ok: true, code: "prepare_operational_group" });
  });
  try {
    const first = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: baseDetail(),
        checkoutId: CHECKOUT,
      }),
    );
    await openGroupDialog(first.container);
    await submitGroupDialog(first.container);
    await waitFor(() => qq(first.container, WORKFLOW_ERROR_SELECTOR).length === 1);
    await first.unmount();

    // Remount: the reviewed request and its occurrence survive the mount boundary.
    const second = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: baseDetail(),
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(second.container, RETAINED_OPEN_SELECTOR).length === 1);
    assert.equal(qq(second.container, PREPARE_SELECTOR).length, 0);
    await click(q(second.container, RETAINED_OPEN_SELECTOR));
    await flush();
    await click(q(second.container, RECONCILE_RETRY_SELECTOR));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts[0].body.operationalGroupOccurrenceId, posts[1].body.operationalGroupOccurrenceId);
    assert.deepEqual(posts[0].body.selections, posts[1].body.selections);
    await second.unmount();
  } finally {
    restoreFetch();
  }
});

test("mounted: known refusal is shown inside the dialog and the reviewed quantities are retained", async () => {
  resetGroupScope(CHECKOUT);
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(409, { error: { code: "order.operational_group.workflow_selection_required" } });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: baseDetail(),
        checkoutId: CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    await setInputValue(q(mounted.container, QTY_OL1_SELECTOR), "2");
    await submitGroupDialog(mounted.container);
    await waitFor(() => qq(mounted.container, WORKFLOW_ERROR_SELECTOR).length === 1);
    assert.equal(calls.filter((c) => c.method === "POST").length, 1);
    const qty = q(mounted.container, QTY_OL1_SELECTOR) as HTMLInputElement;
    assert.equal(qty.value, "2");
    assert.equal(qty.disabled, true, "the recorded envelope is read-only until it is resolved");
    assert.ok(insideDialog(q(mounted.container, WORKFLOW_ERROR_SELECTOR)));
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("mounted: lost response surfaces an inline error; remount offers no second allocation", async () => {
  resetGroupScope(CHECKOUT);
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    throw new TypeError("network down");
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: baseDetail(),
        checkoutId: CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await waitFor(() => qq(mounted.container, WORKFLOW_ERROR_SELECTOR).length === 1);
    assert.equal(calls.filter((c) => c.method === "POST").length, 1);
    await mounted.unmount();

    // Remount with the server's recorded parcels/packages: no second allocation is offered.
    const reconciledDetail = withParcels(baseDetail(), true);
    reconciledDetail.operationalDeliveryGroups = reconciledDetail.operationalDeliveryGroups!.map((group) => ({
      ...group,
      consolidateEligible: false,
      consolidateBlockReasonFa: "بستهٔ تجمیعی این گروه قبلاً ایجاد شده است.",
    }));
    const reconciled = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: reconciledDetail,
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(reconciled.container, "[data-testid^='admin-order-operational-group-']").length === 1);
    assert.equal(qq(reconciled.container, PREPARE_SELECTOR).length, 0);
    assert.equal(calls.filter((c) => c.method === "POST").length, 1);
    await reconciled.unmount();
  } finally {
    restoreFetch();
  }
});

test("mounted: actor without manage permission sees no actionable create", async () => {
  installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(200, { ok: true });
  });
  try {
    const detail = baseDetail();
    const gated: AdminOrderDetail = {
      ...detail,
      operationalDeliveryGroups: detail.operationalDeliveryGroups!.map((group) => ({
        ...group,
        actorMayManageOperations: false,
      })),
    };
    const mounted = await mount(
      createElement(AdminOrderOperationalDeliverySection, {
        detail: gated,
        pendingCode: null,
        onCreateShipment: () => undefined,
        onPrepareOperationalGroup: () => undefined,
      }),
    );
    assert.equal(qq(mounted.container, PREPARE_SELECTOR).length, 0);
    assert.equal(qq(mounted.container, "[data-testid^='admin-order-operational-create-']").length, 0);
    assert.equal(qq(mounted.container, "[data-testid^='admin-order-operational-no-authority-']").length, 1);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("static render: seller-owned groups stay independent and offer no group workflow", () => {
  const detail = baseDetail();
  const sellerOwned: AdminOrderDetail = {
    ...detail,
    operationalDeliveryGroups: [{
      ...detail.operationalDeliveryGroups![0],
      operationalGroupKey: "seller-a",
      isCrossSellerMarketplace: false,
      responsibilityLabelFa: "ارسال توسط فروشنده",
      separateReasonFa: "ارسال بر عهده فروشنده است و با فروشندگان دیگر تجمیع نمی‌شود.",
      consolidateEligible: false,
      consolidateBlockReasonFa: null,
      members: [detail.operationalDeliveryGroups![0].members[0]],
      feeBreakdown: [detail.operationalDeliveryGroups![0].feeBreakdown[0]],
    }],
  };
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: sellerOwned,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
    }),
  );
  assert.match(html, /admin-order-operational-group-seller-a/);
  assert.equal((html.match(/data-cross-seller="false"/g) ?? []).length, 1);
  assert.doesNotMatch(html, /admin-order-operational-prepare-seller-a/);
});

test("panel source uses synchronous single-flight, try/finally and inline error", async () => {
  const { readFileSync } = await import("node:fs");
  const { dirname, join } = await import("node:path");
  const { fileURLToPath } = await import("node:url");
  const here = dirname(fileURLToPath(import.meta.url));
  const panel = readFileSync(join(here, "../admin-order-items-shipping-panel.tsx"), "utf8");
  assert.match(panel, /groupWorkflowInFlight/);
  assert.match(panel, /useRef\(false\)/);
  assert.match(panel, /prepare_operational_group/);
  assert.match(panel, /try\s*\{/);
  assert.match(panel, /finally\s*\{/);
  assert.match(panel, /completed: false/);
  assert.match(panel, /errorFa/);
  assert.doesNotMatch(panel, /onConsolidateGroup/);

  // TB-254: the section is display-only; the dialog owns the review inputs.
  const section = readFileSync(join(here, "admin-order-operational-delivery-section.tsx"), "utf8");
  assert.match(section, /AdminOperationalGroupWorkflowDialog/);
  assert.doesNotMatch(section, /type="checkbox"/);
  assert.doesNotMatch(section, /inputMode="decimal"/);
  assert.doesNotMatch(section, /<input/);

  // One parcel owner: group-covered shipments are excluded from the seller list.
  assert.match(panel, /operationalGroupShippingGroupIds/);
  assert.match(panel, /orphanShipments/);
});

// ---------------------------------------------------------------- TB-253-R4

const R4_SCOPE = "admin:r4-viewer";
const R4_CHECKOUT = "r4-c1";

function resetR4Attempt(groupKey = GROUP_KEY) {
  clearOperationalGroupAttempt(R4_CHECKOUT, groupKey, R4_SCOPE);
  clearOperationalGroupAttempt(R4_CHECKOUT, groupKey, "admin:other-viewer");
  sessionStorage.removeItem(`tb.operational-group-attempt.v2:${R4_CHECKOUT}:__group__:${groupKey}`);
}

/** Pins the viewer used by the panel's occurrence scope for the duration of a test. */
function withR4Viewer(): () => void {
  const previous = window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY);
  window.localStorage.setItem(ADMIN_ACTOR_STORAGE_KEY, "r4-viewer");
  return () => {
    if (previous === null) window.localStorage.removeItem(ADMIN_ACTOR_STORAGE_KEY);
    else window.localStorage.setItem(ADMIN_ACTOR_STORAGE_KEY, previous);
  };
}

test("R4 mounted: the COMPLETE prebound envelope is persisted before the first POST", async () => {
  resetR4Attempt();
  const restoreViewer = withR4Viewer();
  let envelopeAtPost: ReturnType<typeof readOperationalGroupAttempt> = null;
  let bodyAtPost: Record<string, unknown> | null = null;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    envelopeAtPost = readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, R4_SCOPE);
    bodyAtPost = call.body;
    return postResponse(500, { error: { code: "order.operation.failed" } });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: R4_CHECKOUT },
        checkoutId: R4_CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();

    // The envelope (not just the id) existed BEFORE the request was sent.
    assert.ok(envelopeAtPost, "envelope must be recorded before the first mutation");
    assert.deepEqual([...envelopeAtPost!.members].sort(), ["g1", "g2"]);
    assert.deepEqual(envelopeAtPost!.selections, [
      { orderLineId: "ol1", quantity: 2 },
      { orderLineId: "ol2", quantity: 1 },
    ]);
    assert.deepEqual(envelopeAtPost!.reuseShipmentIds, []);
    assert.ok(envelopeAtPost!.fingerprint.length > 0);
    assert.equal(envelopeAtPost!.occurrenceId, bodyAtPost!.operationalGroupOccurrenceId);

    // 5xx keeps the SAME occurrence and offers an explicit reconcile of it.
    const retained = readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, R4_SCOPE);
    assert.ok(retained);
    assert.equal(retained!.occurrenceId, envelopeAtPost!.occurrenceId);
    assert.equal(retained!.attempts, 1);
    assert.ok(retained!.lastFailedAtUtc);
    assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 1);
    await mounted.unmount();
  } finally {
    restoreFetch();
    restoreViewer();
    resetR4Attempt();
  }
});

test("R4/R5 mounted: retrying the SAME envelope reconciles it; a CHANGED review is blocked while unresolved", async () => {
  resetR4Attempt();
  const restoreViewer = withR4Viewer();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(500, { error: { code: "order.operation.failed" } });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: R4_CHECKOUT },
        checkoutId: R4_CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const first = calls.filter((c) => c.method === "POST")[0];

    // Unchanged retry: exactly the recorded occurrence.
    await click(q(mounted.container, RECONCILE_RETRY_SELECTOR));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    await flush();
    const second = calls.filter((c) => c.method === "POST")[1];
    assert.equal(second.body.operationalGroupOccurrenceId, first.body.operationalGroupOccurrenceId);
    assert.deepEqual(second.body.selections, first.body.selections);
    assert.deepEqual(second.body.reuseShipmentIds, first.body.reuseShipmentIds);

    // R5: the normal Create path is GONE while the recorded operation is unresolved — no remint,
    // and the recorded envelope is read-only in the UI.
    const recordedBefore = readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, R4_SCOPE);
    assert.ok(recordedBefore);
    assert.equal(qq(mounted.container, PREPARE_SELECTOR).length, 0);
    assert.equal((q(mounted.container, QTY_OL1_SELECTOR) as HTMLInputElement).disabled, true);
    assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 1);

    // The same guard holds at the resolver boundary, so no caller can bypass the JSX state.
    const blocked = resolveOperationalGroupAttempt({
      checkoutId: R4_CHECKOUT,
      operationalGroupKey: GROUP_KEY,
      scopeKey: R4_SCOPE,
      request: {
        members: ["g1", "g2"],
        selections: [
          { orderLineId: "ol1", quantity: 1 },
          { orderLineId: "ol2", quantity: 1 },
        ],
        reuseShipmentIds: [],
      },
    });
    assert.equal(blocked.blockedByRetainedAttempt, true);
    assert.equal(blocked.changedRequest, true);
    assert.equal(blocked.occurrenceId, recordedBefore!.occurrenceId);
    const stillRecorded = readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, R4_SCOPE);
    assert.deepEqual(stillRecorded!.selections, recordedBefore!.selections);
    assert.equal(calls.filter((c) => c.method === "POST").length, 2);
    await mounted.unmount();
  } finally {
    restoreFetch();
    restoreViewer();
    resetR4Attempt();
  }
});

test("R4 mounted: closing and reopening the dialog never cancels or re-mints the recorded operation", async () => {
  resetR4Attempt();
  const restoreViewer = withR4Viewer();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    return postResponse(503, { error: { code: "order.operation.unavailable" } });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: R4_CHECKOUT },
        checkoutId: R4_CHECKOUT,
      }),
    );
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const recorded = readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, R4_SCOPE);
    assert.ok(recorded);

    // Closing the dialog (explicit «بستن») neither cancels nor clears the occurrence.
    await click(q(mounted.container, `[data-testid='admin-order-operational-dialog-close-${GROUP_KEY}']`));
    await flush();
    assert.equal(qq(mounted.container, PREPARE_SELECTOR).length, 0);
    assert.ok(readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, R4_SCOPE));
    assert.equal(calls.filter((c) => c.method === "POST").length, 1);

    // Reopening from «پیگیری نتیجه» restores the same read-only envelope.
    await click(q(mounted.container, RETAINED_OPEN_SELECTOR));
    await flush();
    assert.equal((q(mounted.container, QTY_OL1_SELECTOR) as HTMLInputElement).disabled, true);
    await click(q(mounted.container, RECONCILE_RETRY_SELECTOR));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts[1].body.operationalGroupOccurrenceId, recorded!.occurrenceId);
    await mounted.unmount();
  } finally {
    restoreFetch();
    restoreViewer();
    resetR4Attempt();
  }
});

test("R4 mounted: an undefined outcome (cancellation) keeps the exact envelope", async () => {
  clearOperationalGroupAttempt("c1", GROUP_KEY, R4_SCOPE);
  const observed: string[] = [];
  const detail = baseDetail();
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      occurrenceScopeKey: R4_SCOPE,
      onPrepareOperationalGroup: (_group, request) => {
        observed.push(request.operationalGroupOccurrenceId);
        return undefined;
      },
    }),
  );
  await openGroupDialog(mounted.container);
  await submitGroupDialog(mounted.container);
  await flush();
  const afterFirst = readOperationalGroupAttempt("c1", GROUP_KEY, R4_SCOPE);
  assert.ok(afterFirst, "cancelled/undefined outcome must not clear the attempt");
  assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 1);
  await click(q(mounted.container, RECONCILE_RETRY_SELECTOR));
  await flush();
  assert.equal(observed.length, 2);
  assert.equal(observed[0], observed[1]);
  await mounted.unmount();
  clearOperationalGroupAttempt("c1", GROUP_KEY, R4_SCOPE);
});

test("R4 store: an occurrence recorded by one viewer scope is never inherited by another", () => {
  const request = {
    members: ["g1", "g2"],
    selections: [
      { orderLineId: "ol1", quantity: 2 },
      { orderLineId: "ol2", quantity: 1 },
    ],
    reuseShipmentIds: [],
  };
  const a = resolveOperationalGroupAttempt({
    checkoutId: R4_CHECKOUT,
    operationalGroupKey: GROUP_KEY,
    scopeKey: "admin:viewer-a",
    request,
  });
  const aAgain = resolveOperationalGroupAttempt({
    checkoutId: R4_CHECKOUT,
    operationalGroupKey: GROUP_KEY,
    scopeKey: "admin:viewer-a",
    request,
  });
  assert.equal(aAgain.occurrenceId, a.occurrenceId);
  assert.equal(aAgain.resumingRecordedAttempt, true);

  const b = resolveOperationalGroupAttempt({
    checkoutId: R4_CHECKOUT,
    operationalGroupKey: GROUP_KEY,
    scopeKey: "admin:viewer-b",
    request,
  });
  assert.notEqual(b.occurrenceId, a.occurrenceId);
  assert.equal(b.resumingRecordedAttempt, false);
  assert.equal(readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, "admin:viewer-b")!.occurrenceId, b.occurrenceId);
  assert.equal(readOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, "admin:viewer-a")!.occurrenceId, a.occurrenceId);

  clearOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, "admin:viewer-a");
  clearOperationalGroupAttempt(R4_CHECKOUT, GROUP_KEY, "admin:viewer-b");
});

test("R4 mounted: partial server progress + lost response keeps the envelope even when create is no longer ready", async () => {
  const checkout = "r4-c2";
  clearOperationalGroupAttempt(checkout, GROUP_KEY, R4_SCOPE);
  const restoreViewer = withR4Viewer();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    const index = calls.filter((c) => c.method === "POST").length;
    if (index === 1) throw new TypeError("connection reset");
    return postResponse(200, { ok: true, code: "prepare_operational_group" });
  });
  try {
    const first = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: checkout },
        checkoutId: checkout,
      }),
    );
    await openGroupDialog(first.container);
    await submitGroupDialog(first.container);
    await waitFor(() => qq(first.container, WORKFLOW_ERROR_SELECTOR).length === 1);
    await first.unmount();
    const recorded = readOperationalGroupAttempt(checkout, GROUP_KEY, R4_SCOPE);
    assert.ok(recorded);
    const firstPost = calls.filter((c) => c.method === "POST")[0];

    // Partial server progress consumed the packed quantities AND create is no longer ready: the
    // reviewed envelope must still be reconcilable, not silently re-derived from remaining = 0.
    const progressed = baseDetail();
    progressed.checkoutId = checkout;
    progressed.operationalDeliveryGroups = progressed.operationalDeliveryGroups!.map((group) => ({
      ...group,
      consolidateEligible: false,
      consolidateBlockReasonFa: "مقدار بسته‌بندی‌شدهٔ باقی‌مانده صفر است.",
      members: group.members.map((member) => ({
        ...member,
        lines: (member.lines ?? []).map((line) => ({ ...line, remainingPackedQuantity: 0 })),
      })),
    }));
    const second = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: progressed,
        checkoutId: checkout,
      }),
    );
    await waitFor(() => qq(second.container, "[data-testid^='admin-order-operational-group-']").length === 1);
    assert.equal(qq(second.container, PREPARE_SELECTOR).length, 0);
    assert.equal(qq(second.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 1);

    // The only offered path is the explicit reconcile of the recorded envelope.
    await click(q(second.container, RETAINED_OPEN_SELECTOR));
    await flush();
    await click(q(second.container, RECONCILE_RETRY_SELECTOR));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    await flush();
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts.length, 2);
    assert.equal(posts[1].body.operationalGroupOccurrenceId, firstPost.body.operationalGroupOccurrenceId);
    assert.deepEqual(posts[1].body.selections, firstPost.body.selections);
    assert.deepEqual(posts[1].body.operationalGroupShippingGroupIds, firstPost.body.operationalGroupShippingGroupIds);

    // Completed reconciliation clears the retained envelope; no implicit extra parcel/occurrence.
    assert.equal(qq(second.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 0);
    assert.equal(readOperationalGroupAttempt(checkout, GROUP_KEY, R4_SCOPE), null);
    assert.equal(calls.filter((c) => c.method === "POST").length, 2);
    await second.unmount();
  } finally {
    restoreFetch();
    restoreViewer();
    clearOperationalGroupAttempt(checkout, GROUP_KEY, R4_SCOPE);
  }
});

// ---------------------------------------------------------------- TB-253-R5

test("R5 mounted: a viewer switch cannot act on the previous viewer's retained refs", async () => {
  const checkout = "r5-c1";
  clearOperationalGroupAttempt(checkout, GROUP_KEY, "admin:viewer-a");
  clearOperationalGroupAttempt(checkout, GROUP_KEY, "admin:viewer-b");
  const restoreViewer = withR4Viewer();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    throw new TypeError("connection reset");
  });
  try {
    window.localStorage.setItem(ADMIN_ACTOR_STORAGE_KEY, "viewer-a");
    const first = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: checkout },
        checkoutId: checkout,
      }),
    );
    await openGroupDialog(first.container);
    await submitGroupDialog(first.container);
    await waitFor(() => qq(first.container, WORKFLOW_ERROR_SELECTOR).length === 1);
    await flush();
    const viewerARecord = readOperationalGroupAttempt(checkout, GROUP_KEY, "admin:viewer-a");
    assert.ok(viewerARecord);
    const firstPost = calls.filter((c) => c.method === "POST")[0];
    await first.unmount();

    // Another admin session sees NO retained envelope and no reconcile action for viewer A.
    window.localStorage.setItem(ADMIN_ACTOR_STORAGE_KEY, "viewer-b");
    const second = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: checkout },
        checkoutId: checkout,
      }),
    );
    await waitFor(() => qq(second.container, PREPARE_SELECTOR).length === 1);
    assert.equal(qq(second.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 0);
    await openGroupDialog(second.container);
    await submitGroupDialog(second.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    await flush();
    const secondPost = calls.filter((c) => c.method === "POST")[1];
    assert.notEqual(secondPost.body.operationalGroupOccurrenceId, firstPost.body.operationalGroupOccurrenceId);
    assert.equal(
      readOperationalGroupAttempt(checkout, GROUP_KEY, "admin:viewer-a")!.occurrenceId,
      viewerARecord!.occurrenceId,
    );
    await second.unmount();
  } finally {
    restoreFetch();
    restoreViewer();
    clearOperationalGroupAttempt(checkout, GROUP_KEY, "admin:viewer-a");
    clearOperationalGroupAttempt(checkout, GROUP_KEY, "admin:viewer-b");
  }
});

// ---------------------------------------------------------------- TB-253-R6

test("R6 state: a refused operation keeps the exact envelope and blocks a changed review", async () => {
  const detail = baseDetail();
  const scope = R4_SCOPE;
  type SentEnvelope = {
    occurrenceId: string;
    members: string[];
    selections: Array<{ orderLineId: string; quantity: number }>;
    reuseShipmentIds: string[];
  };
  const sent: SentEnvelope[] = [];
  const outcomes: Array<boolean | { completed: boolean } | undefined> = [];
  clearOperationalGroupAttempt("c1", GROUP_KEY, scope);
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      occurrenceScopeKey: scope,
      onPrepareOperationalGroup: (_group, request) => {
        sent.push({
          occurrenceId: request.operationalGroupOccurrenceId,
          members: [...request.operationalGroupShippingGroupIds],
          selections: request.selections.map((s) => ({ ...s })),
          reuseShipmentIds: [...request.reuseShipmentIds],
        });
        return outcomes.shift();
      },
    }),
  );
  try {
    // First operation is refused (a denial carries no proof that the occurrence was never claimed).
    outcomes.push({ completed: false });
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await flush();
    const recorded = readOperationalGroupAttempt("c1", GROUP_KEY, scope);
    assert.ok(recorded, "the refused envelope must be retained");
    const occurrenceId = recorded!.occurrenceId;
    assert.equal(sent.length, 1);
    assert.equal(sent[0].occurrenceId, occurrenceId);
    assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 1);

    // A changed review may not start a new operation and may not touch the recorded envelope.
    assert.equal(qq(mounted.container, PREPARE_SELECTOR).length, 0);
    const qty = q(mounted.container, QTY_OL1_SELECTOR) as HTMLInputElement;
    assert.equal(qty.disabled, true);
    assert.equal(qty.value, "2");
    assert.equal(sent.length, 1, "a changed review must not send a new request");
    const afterChange = readOperationalGroupAttempt("c1", GROUP_KEY, scope);
    assert.ok(afterChange);
    assert.equal(afterChange!.occurrenceId, occurrenceId);
    assert.deepEqual(afterChange!.selections, recorded!.selections);
    assert.deepEqual(afterChange!.members, recorded!.members);
    assert.equal(afterChange!.fingerprint, recorded!.fingerprint);

    // The exact recorded envelope is still reconcilable.
    outcomes.push({ completed: false });
    await click(q(mounted.container, RECONCILE_RETRY_SELECTOR));
    await flush();
    assert.equal(sent.length, 2);
    assert.equal(sent[1].occurrenceId, occurrenceId);
    assert.deepEqual(sent[1].selections, recorded!.selections);
    assert.deepEqual(sent[1].members, recorded!.members);
    assert.ok(readOperationalGroupAttempt("c1", GROUP_KEY, scope));

    // Only an authoritative completion clears it.
    outcomes.push({ completed: true });
    await click(q(mounted.container, RECONCILE_RETRY_SELECTOR));
    await flush();
    assert.equal(readOperationalGroupAttempt("c1", GROUP_KEY, scope), null);
    assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 0);

    // The next deliberate action is a genuinely new occurrence, minted by the reopened dialog.
    outcomes.push({ completed: false });
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await flush();
    assert.equal(sent.length, 4);
    assert.notEqual(sent[3].occurrenceId, occurrenceId);
    assert.ok(readOperationalGroupAttempt("c1", GROUP_KEY, scope));
  } finally {
    await mounted.unmount();
    clearOperationalGroupAttempt("c1", GROUP_KEY, scope);
  }
});

test("R6 mounted: denial/compatibility/foreign refusals and transport loss keep the same occurrence", async () => {
  const checkout = R4_CHECKOUT;
  resetR4Attempt();
  const restoreViewer = withR4Viewer();
  const codes = [
    "order.operation.denied",
    "order.operational_group.consolidate_incompatible",
    "order.operational_group.workflow_group_foreign",
  ];
  let step = 0;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage();
    step += 1;
    if (step === 1) return postResponse(403, { error: { code: codes[0] } });
    if (step === 2) return postResponse(409, { error: { code: codes[1] } });
    if (step === 3) return postResponse(409, { error: { code: codes[2] } });
    if (step === 4) return postResponse(500, { error: { code: "order.operation.failed" } });
    throw new TypeError("network down");
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: { ...baseDetail(), checkoutId: checkout },
        checkoutId: checkout,
      }),
    );
    await openGroupDialog(mounted.container);
    const seenOccurrences: unknown[] = [];

    for (let index = 1; index <= 5; index += 1) {
      // The first send comes from the normal dialog action; every later one is an explicit reconcile.
      await click(q(mounted.container, index === 1 ? DIALOG_SUBMIT_SELECTOR : RECONCILE_RETRY_SELECTOR));
      await waitFor(() => calls.filter((c) => c.method === "POST").length === index);
      await flush();
      const posts = calls.filter((c) => c.method === "POST");
      seenOccurrences.push(posts[index - 1].body.operationalGroupOccurrenceId);
      const retained = readOperationalGroupAttempt(checkout, GROUP_KEY, R4_SCOPE);
      assert.ok(retained, `attempt ${index} must remain retained`);
      assert.equal(retained!.occurrenceId, seenOccurrences[0]);
      assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 1);
    }

    // Every refusal and the transport loss replayed the SAME recorded occurrence and envelope.
    assert.equal(new Set(seenOccurrences).size, 1);
    const finalRecord = readOperationalGroupAttempt(checkout, GROUP_KEY, R4_SCOPE);
    assert.ok(finalRecord);
    assert.deepEqual([...finalRecord!.members].sort(), ["g1", "g2"]);
    assert.deepEqual(finalRecord!.selections, [
      { orderLineId: "ol1", quantity: 2 },
      { orderLineId: "ol2", quantity: 1 },
    ]);
    await mounted.unmount();
  } finally {
    restoreFetch();
    restoreViewer();
    resetR4Attempt();
  }
});


/* ───────────────────────────── TB-256-R1: planned dispatch ───────────────────────────── */

function withPlannedDispatch(
  detail: AdminOrderDetail,
  planned: AdminOperationalDeliveryGroup["plannedDispatch"],
): AdminOrderDetail {
  return {
    ...detail,
    operationalDeliveryGroups: detail.operationalDeliveryGroups.map((group) => ({
      ...group,
      plannedDispatch: planned,
    })),
  };
}

test("TB-256-R1 static: «موعد ارسال» is a SEPARATE row from the customer delivery promise", () => {
  const detail = withPlannedDispatch(baseDetail(), {
    handoffDate: "2026-11-07",
    handoffTimeWindow: "09:00–17:00",
    handoffTimeZone: "Asia/Tehran",
    transportWorkingDays: 3,
    policyVersion: 1,
    distinctVariants: 2,
  });
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
    }),
  );

  // Both facts render; the handoff row carries its own testid and its own date.
  // TB-267: labels are professional row labels (no trailing colon) and the carrier row names its owner.
  assert.match(html, /تحویل مشتری<\/dt>/);
  assert.match(html, /موعد ارسال حامل<\/dt>/);
  assert.ok(html.includes(`admin-order-operational-planned-dispatch-${GROUP_KEY}`));
  assert.match(html, /۰۹:۰۰–۱۷:۰۰|09:00–17:00/);
  assert.match(html, /۳ روز کاری حمل|3 روز کاری حمل/);
  assert.match(html, /زودترین از ۲ برنامه|زودترین از 2 برنامه/);
  // The carrier time zone is never shown as customer copy.
  assert.doesNotMatch(html, /Asia\/Tehran/);
});

test("TB-256-R1 static: a historical group without a plan renders no «موعد ارسال» row", () => {
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: withPlannedDispatch(baseDetail(), null),
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
    }),
  );

  assert.match(html, /تحویل مشتری<\/dt>/);
  assert.doesNotMatch(html, /موعد ارسال حامل<\/dt>/);
  assert.ok(!html.includes("admin-order-operational-planned-dispatch-"));
});

/* ──────────────────────── TB-258: post-dispatch exception lifecycle ─────────────────────── */

const NO_CAPS = {
  canTrack: false,
  canDispatch: false,
  canDeliver: false,
  canCancel: false,
  canRecordNonDelivery: false,
  canStartReturn: false,
  canRecordReturnReceipt: false,
  canResend: false,
};

/** A textarea ignores the input-element value setter, so its own prototype setter is used. */
async function setTextAreaValue(target: Element, value: string): Promise<void> {
  const area = target as HTMLTextAreaElement;
  await act(async () => {
    const setter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, "value")?.set;
    if (setter) setter.call(area, value);
    area.dispatchEvent(new Event("input", { bubbles: true }));
  });
  await flush();
}

/**
 * A dispatched group parcel (`sh1` = so1/g1 with 2 units, `sh2` = so2/g2 with 1 unit).
 * The exception facts are server data here; the card only renders what it is given.
 */
function withExceptionParcel(
  detail: AdminOrderDetail,
  shipment: Partial<AdminShipment> = {},
  line: Partial<AdminOrderLine> = {},
): AdminOrderDetail {
  return {
    ...detail,
    sellerOrders: detail.sellerOrders.map((seller, idx) => ({
      ...seller,
      lines: seller.lines.map((item) => ({ ...item, ...line })),
      shipments: [{
        shipmentId: `sh${idx + 1}`,
        status: "Dispatched",
        carrierDisplayName: "پست",
        shippingGroupId: idx === 0 ? "g1" : "g2",
        shippingMethodCode: "post",
        itemCount: 1,
        lines: [{ orderLineId: idx === 0 ? "ol1" : "ol2", quantity: idx === 0 ? 2 : 1 }],
        trackingReference: `TRK-000${idx + 1}`,
        activePackageNumber: null,
        packageLockedReasonFa: null,
        ...(idx === 0 ? shipment : {}),
      }],
    })),
  };
}

test("TB-258 static: only the post-dispatch action the server projected is actionable", () => {
  const detail = withExceptionParcel(baseDetail());
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: (_seller, shipment) =>
        shipment.shipmentId === "sh1" ? { ...NO_CAPS, canRecordNonDelivery: true } : NO_CAPS,
    }),
  );

  // A dispatched, not-yet-delivered parcel offers exactly the non-delivery exit…
  assert.ok(html.includes("admin-order-post-dispatch-nondelivery-sh1"));
  assert.match(html, /ثبت عدم تحویل/);
  // …and nothing the projector did not permit for that parcel.
  assert.ok(!html.includes("admin-order-post-dispatch-start-return-sh1"));
  assert.ok(!html.includes("admin-order-post-dispatch-receipt-sh1"));
  assert.ok(!html.includes("admin-order-post-dispatch-resend-sh1"));
  // A parcel with no permitted exception has no exception row at all.
  assert.ok(!html.includes("admin-order-post-dispatch-actions-sh2"));
});

test("TB-258 static: a returned parcel with usable capacity offers resend; facts stay readable", () => {
  const detail = withExceptionParcel(
    baseDetail(),
    { status: "Returned", nonDeliveredAt: "2026-11-08T10:00:00Z", returnedAt: "2026-11-09T10:00:00Z" },
    { returnedUsableQuantity: 1, resendableQuantity: 1, deliveredQuantity: 0 },
  );
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: (_seller, shipment) =>
        shipment.shipmentId === "sh1" ? { ...NO_CAPS, canResend: true } : NO_CAPS,
    }),
  );

  assert.ok(html.includes("admin-order-post-dispatch-resend-sh1"));
  assert.match(html, /ارسال مجدد/);
  assert.ok(html.includes("admin-order-post-dispatch-facts-sh1"));
  assert.match(html, /عدم تحویل ثبت شده/);
  assert.match(html, /دریافت در مبدأ تأیید شده/);
});

test("TB-258 mounted: non-delivery posts one explicit reason and keeps the dispatch history", async () => {
  resetGroupScope(CHECKOUT);
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("record_non_delivery", "so1", "sh1")]);
    return postResponse(200, { ok: true });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: withExceptionParcel(baseDetail()),
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-nondelivery-sh1']").length === 1);
    // The tracking code of the dispatched parcel is still displayed (nothing is erased).
    assert.match(q(mounted.container, "[data-testid='admin-order-operational-parcel-sh1']").innerHTML, /TRK-0001/);

    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-nondelivery-sh1']"));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length === 1);
    const dialog = q(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']");
    assert.equal(dialog.getAttribute("data-mode"), "record_non_delivery");
    assert.ok(dialog.closest("dialog"), "the review is a real dialog");

    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-reason-refused'] input"));
    await setTextAreaValue(
      q(mounted.container, "[data-testid='admin-order-post-dispatch-note-sh1']"),
      "مشتری درب منزل نبود",
    );
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();

    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts.length, 1);
    assert.equal(posts[0].body.code, "record_non_delivery");
    assert.equal(posts[0].body.shipmentId, "sh1");
    assert.equal(posts[0].body.reason, "refused");
    assert.equal(posts[0].body.note, "مشتری درب منزل نبود");
    assert.equal(posts[0].body.trackingReference, null);
    // The successful exit closes the review.
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length === 0);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-258-R2 mounted: origin receipt splits ONE line into usable and damaged quantities", async () => {
  resetGroupScope(CHECKOUT);
  clearPostDispatchForParcel("sh1");
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("record_return_receipt", "so1", "sh1")]);
    return postResponse(200, { ok: true });
  });
  try {
    const detail = withExceptionParcel(
      baseDetail(),
      { status: "Returning" },
      { returnedUsableQuantity: 0, resendableQuantity: 0 },
    );
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail, checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-sh1']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-sh1']"));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-line-ol1']").length === 1);

    // Both physical conditions are reviewed on the SAME line. The default is the exact parcel quantity
    // as usable and zero damaged — no invented number, no silent split.
    const usable = q(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-usable-ol1']") as HTMLInputElement;
    const damaged = q(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-damaged-ol1']") as HTMLInputElement;
    assert.equal(usable.value, "2");
    assert.equal(damaged.value, "0");

    // 2 usable + 1 damaged would be 3 units out of a 2-unit line: refused inline, nothing is sent and
    // nothing is silently clamped down to a representable number.
    await setInputValue(damaged, "1");
    await waitFor(
      () => qq(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-line-error-ol1']").length === 1,
    );
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await flush();
    assert.equal(calls.filter((c) => c.method === "POST").length, 0, "an over-count must never be posted");
    assert.equal(
      (q(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-damaged-ol1']") as HTMLInputElement).value,
      "1",
      "the reviewed number is kept for correction, not rewritten",
    );

    // The representable split: 1 usable + 1 damaged of the same 2-unit line in ONE request.
    await setInputValue(usable, "1");
    await waitFor(
      () => qq(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-line-error-ol1']").length === 0,
    );
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts[0].body.code, "record_return_receipt");
    assert.equal(posts[0].body.shipmentId, "sh1");
    assert.deepEqual(posts[0].body.receiptItems, [
      { orderLineId: "ol1", quantity: 1, condition: 0 },
      { orderLineId: "ol1", quantity: 1, condition: 1 },
    ]);
    await mounted.unmount();
  } finally {
    restoreFetch();
    clearPostDispatchForParcel("sh1");
  }
});

test("TB-258-R2 mounted: an unresolved recorded request keeps ONE recovery entry after the action vanishes", async () => {
  resetGroupScope(CHECKOUT);
  clearPostDispatchForParcel("sh1");
  // The fresh projection offers NOTHING for this parcel: the ordinary receipt button is gone.
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([]);
    return postResponse(200, { ok: true });
  });
  try {
    const detail = withExceptionParcel(
      baseDetail(),
      { status: "Returning" },
      { returnedUsableQuantity: 0, resendableQuantity: 0 },
    );
    const seller = detail.sellerOrders[0]!;
    const recorded: PostDispatchExceptionRequest = {
      code: "record_return_receipt",
      receiptItems: [
        { orderLineId: "ol1", quantity: 1, condition: 0 },
        { orderLineId: "ol1", quantity: 1, condition: 1 },
      ],
      note: "بازگشت با یک قلم آسیب‌دیده",
    };
    // A previous attempt lost its response, so the exact envelope is still retained for this parcel.
    writePostDispatchAttempt({
      scope: {
        viewerScopeKey: null,
        checkoutId: CHECKOUT,
        fulfillmentId: seller.fulfillmentId ?? seller.id,
        sourceShipmentId: "sh1",
        mode: "record_return_receipt",
      },
      request: recorded,
    });

    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail, checkoutId: CHECKOUT }),
    );

    // The normal action is NOT projected…
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-receipt-sh1']").length === 0);
    // …but the parcel still exposes exactly one concise recovery entry for the recorded request.
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-reconcile-sh1']").length === 1);
    const recovery = q(mounted.container, "[data-testid='admin-order-post-dispatch-reconcile-sh1']");
    assert.match(recovery.textContent ?? "", /تأیید دریافت در مبدأ/);
    assert.ok(
      qq(mounted.container, "[data-testid='admin-order-post-dispatch-reconcile-row-sh1']").length === 1,
      "exactly one recovery row per parcel",
    );

    // It restores the EXACT recorded review instead of minting a new one.
    await click(recovery);
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length === 1);
    assert.equal(
      q(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").getAttribute("data-mode"),
      "record_return_receipt",
    );
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-retained-sh1']").length === 1);

    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts[0].body.code, "record_return_receipt");
    assert.equal(posts[0].body.shipmentId, "sh1");
    // The same reviewed request is replayed verbatim — not a new allocation, not a changed quantity.
    assert.deepEqual(posts[0].body.receiptItems, recorded.code === "record_return_receipt" ? recorded.receiptItems : []);
    assert.equal(posts[0].body.note, "بازگشت با یک قلم آسیب‌دیده");

    // Authoritative completion clears it: the stale entry disappears and never comes back.
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-reconcile-sh1']").length === 0);
    assert.equal(
      readPostDispatchAttempt({
        viewerScopeKey: null,
        checkoutId: CHECKOUT,
        fulfillmentId: seller.fulfillmentId ?? seller.id,
        sourceShipmentId: "sh1",
        mode: "record_return_receipt",
      }),
      null,
    );
    await mounted.unmount();
  } finally {
    restoreFetch();
    clearPostDispatchForParcel("sh1");
  }
});

test("TB-258-R3 mounted: a storage that cannot persist the intent refuses the NEW send and sends nothing", async () => {
  resetGroupScope(CHECKOUT);
  clearPostDispatchForParcel("sh1");
  /** Set by the fetch stub: proves the envelope was ALREADY reload-durable when the POST left the browser. */
  let envelopeAtPost: string | null = null;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("record_non_delivery", "so1", "sh1")]);
    envelopeAtPost = durablePostDispatchEnvelope("c1", "sh1");
    return postResponse(200, { ok: true });
  });
  const originalStorage = globalThis.sessionStorage;
  const originalDescriptor = Object.getOwnPropertyDescriptor(globalThis, "sessionStorage");
  const broken = {
    getItem() { throw new Error("storage disabled"); },
    setItem() { throw new Error("storage disabled"); },
    removeItem() { throw new Error("storage disabled"); },
    clear() { throw new Error("storage disabled"); },
    key() { throw new Error("storage disabled"); },
    get length(): number { throw new Error("storage disabled"); },
  } as unknown as Storage;
  const installStorage = (value: Storage) => {
    Object.defineProperty(globalThis, "sessionStorage", { configurable: true, writable: true, value });
  };
  const restoreStorage = () => {
    if (originalDescriptor) Object.defineProperty(globalThis, "sessionStorage", originalDescriptor);
    else installStorage(originalStorage);
  };

  try {
    installStorage(broken);
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: withExceptionParcel(baseDetail()), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-nondelivery-sh1']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-nondelivery-sh1']"));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-reason-refused'] input"));

    // A memory-only envelope does not survive a reload, so the send boundary must refuse it outright.
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await flush();
    assert.equal(
      calls.filter((c) => c.method === "POST").length,
      0,
      "an intent that is not reload-durable must never reach the network",
    );
    const refusal = q(mounted.container, "[data-testid='admin-order-post-dispatch-error-sh1']");
    assert.match(refusal.textContent ?? "", /ارسال نشد/);
    // The reviewed values and the open review are kept for a corrected retry.
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length, 1);
    assert.equal(
      (q(mounted.container, "[data-testid='admin-order-post-dispatch-reason-refused'] input") as HTMLInputElement).checked,
      true,
      "the reviewed reason is retained, not reset",
    );

    // Storage restored: exactly one deliberate send, and its envelope was durable BEFORE the request left.
    restoreStorage();
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts.length, 1);
    assert.equal(posts[0].body.code, "record_non_delivery");
    assert.equal(posts[0].body.shipmentId, "sh1");
    assert.equal(posts[0].body.reason, "refused");
    assert.ok(envelopeAtPost, "the complete envelope must already be reload-durable when the POST is made");
    assert.match(envelopeAtPost, /record_non_delivery/);
    assert.match(envelopeAtPost, /refused/);
    await mounted.unmount();
  } finally {
    restoreStorage();
    restoreFetch();
    clearPostDispatchForParcel("sh1");
  }
});

test("TB-258-R2 static: no recorded request means no recovery entry, and no invented action", () => {
  clearPostDispatchForParcel("sh1");
  const detail = withExceptionParcel(
    baseDetail(),
    { status: "Returning" },
    { returnedUsableQuantity: 0, resendableQuantity: 0 },
  );
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: () => NO_CAPS,
    }),
  );

  // Nothing was recorded for this parcel, so the card offers no post-dispatch exit at all.
  assert.ok(!html.includes("admin-order-post-dispatch-reconcile-sh1"));
  assert.ok(!html.includes("admin-order-post-dispatch-receipt-sh1"));
  assert.ok(!html.includes("admin-order-post-dispatch-actions-sh1"));
});

test("TB-258 mounted: resend is bounded by usable received quantity and replays one stable key", async () => {
  resetGroupScope(CHECKOUT);
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resend_shipment", "so1", "sh1")]);
    return postResponse(200, { ok: true });
  });
  try {
    // 2 units left the warehouse, only 1 came back usable.
    const detail = withExceptionParcel(
      baseDetail(),
      { status: "Returned", returnedAt: "2026-11-09T10:00:00Z" },
      { returnedUsableQuantity: 1, resendableQuantity: 1, deliveredQuantity: 0 },
    );
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail, checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-resend-sh1']").length === 1);

    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-resend-sh1']"));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-resend-line-ol1']").length === 1);
    const qty = q(mounted.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']") as HTMLInputElement;
    assert.equal(qty.value, "1", "the default is the exact usable capacity, not the original parcel quantity");
    assert.equal(qty.max, "1");
    // Attempting more than the usable capacity is clamped by the review, never sent.
    await setInputValue(qty, "5");
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const first = calls.filter((c) => c.method === "POST")[0];
    assert.equal(first.body.code, "resend_shipment");
    assert.deepEqual(first.body.selections, [{ orderLineId: "ol1", quantity: 1 }]);
    assert.equal(typeof first.body.idempotencyKey, "string");
    assert.ok(String(first.body.idempotencyKey).length > 0);

    // A NEW review is a new occurrence: the previous key is never silently reused.
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length === 0);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-resend-sh1']"));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    const second = calls.filter((c) => c.method === "POST")[1];
    assert.notEqual(second.body.idempotencyKey, first.body.idempotencyKey);
    assert.deepEqual(second.body.selections, first.body.selections);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-258 mounted: a refused exception keeps the review open with one inline error", async () => {
  resetGroupScope(CHECKOUT);
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("record_non_delivery", "so1", "sh1")]);
    return postResponse(409, { error: { code: "order.shipment.non_delivery_transition_invalid" } });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: withExceptionParcel(baseDetail()),
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-nondelivery-sh1']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-nondelivery-sh1']"));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();

    // Refused: exactly one request, the review stays open, and the error is inside the review.
    assert.equal(calls.filter((c) => c.method === "POST").length, 1);
    const error = q(mounted.container, "[data-testid='admin-order-post-dispatch-error-sh1']");
    assert.ok(error.closest("dialog"));
    assert.ok(qq(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']").length === 1);
    // No fake delivery: the parcel still shows no delivered fact.
    assert.ok(!q(mounted.container, "[data-testid='admin-order-operational-parcel-sh1']").innerHTML.includes("تحویل‌شده"));
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

/* ──────────────────── TB-258-R1: retained reviewed request safety ─────────────────── */

function resetPostDispatchAttempts() {
  for (let index = sessionStorage.length - 1; index >= 0; index -= 1) {
    const key = sessionStorage.key(index);
    if (key && key.startsWith("tb.post-dispatch-attempt.")) sessionStorage.removeItem(key);
  }
}

const R1_SCOPE = {
  viewerScopeKey: "admin:r1-viewer-a",
  checkoutId: "c-r1",
  fulfillmentId: "f-r1",
  sourceShipmentId: "sh-r1",
  mode: "resend_shipment" as const,
};

function r1Lines(resendableQuantity: number) {
  return [{
    orderLineId: "ol1",
    title: "شال آرمان",
    parcelQuantity: 2,
    resendableQuantity,
    returnedUsableQuantity: 2,
    returnedDamagedQuantity: 0,
  }];
}

function r1Dialog(
  lines: ReturnType<typeof r1Lines>,
  onSubmit: (request: PostDispatchExceptionRequest) => Promise<boolean>,
  scope: typeof R1_SCOPE = R1_SCOPE,
) {
  return createElement(PostDispatchExceptionDialog, {
    open: true,
    mode: scope.mode,
    parcelLabel: "TRK-R1",
    parcelKey: scope.sourceShipmentId,
    attemptScope: scope,
    lines,
    pending: false,
    errorFa: null,
    onClose: () => undefined,
    onSubmit,
  });
}

test("TB-258-R1 mounted: a lines refresh never resets the open review or mints a new occurrence", async () => {
  resetPostDispatchAttempts();
  const requests: PostDispatchExceptionRequest[] = [];
  const submit = async (request: PostDispatchExceptionRequest) => {
    requests.push(request);
    return true;
  };
  const mounted = await mount(r1Dialog(r1Lines(2), submit));
  await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']").length === 1);

  // The operator edits the reviewed quantity away from the default.
  await setInputValue(q(mounted.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']"), "1");

  // A harmless rerender with a NEW lines array (same facts) must not recreate the review.
  await mounted.rerender(r1Dialog([...r1Lines(2)], submit));
  await flush();
  const qty = q(mounted.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']") as HTMLInputElement;
  assert.equal(qty.value, "1", "the edited quantity survives a lines reference change");
  assert.ok(
    !qq(mounted.container, `[data-testid='admin-order-post-dispatch-retained-sh-r1']`).length,
    "an untouched open review is not a retained attempt",
  );

  await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']"));
  await flush();
  assert.equal(requests.length, 1);
  assert.deepEqual(requests[0], {
    code: "resend_shipment",
    selections: [{ orderLineId: "ol1", quantity: 1 }],
    idempotencyKey: (requests[0] as { idempotencyKey: string }).idempotencyKey,
  });
  assert.ok(String((requests[0] as { idempotencyKey: string }).idempotencyKey).length > 0);
  // Completion cleared the envelope, so a deliberate next review is a new occurrence.
  assert.equal(readPostDispatchAttempt(R1_SCOPE), null);
  await mounted.unmount();
});

test("TB-258-R1 mounted: two same-tick submits send exactly one mutation with one occurrence", async () => {
  resetPostDispatchAttempts();
  const requests: PostDispatchExceptionRequest[] = [];
  const submit = async (request: PostDispatchExceptionRequest) => {
    requests.push(request);
    await new Promise((resolve) => setTimeout(resolve, 5));
    return true;
  };
  const mounted = await mount(r1Dialog(r1Lines(2), submit));
  await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']").length === 1);
  await clickBurst(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']"), 3);
  await waitFor(() => requests.length >= 1);
  await flush();
  assert.equal(requests.length, 1, "one reviewed action is one mutation");
  // The delayed answer resolves AFTER the burst: let its continuation settle inside THIS test, otherwise
  // a late completion could clear another test's envelope for the same shared scope.
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 40));
  });
  await mounted.unmount();
});

test("TB-258-R1 mounted: uncertain outcome + remount + consumed capacity reconciles the EXACT saved request", async () => {
  resetPostDispatchAttempts();
  const requests: PostDispatchExceptionRequest[] = [];
  let accept = false;
  const submit = async (request: PostDispatchExceptionRequest) => {
    requests.push(request);
    return accept;
  };

  const first = await mount(r1Dialog(r1Lines(2), submit));
  await waitFor(() => qq(first.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']").length === 1);
  await setInputValue(q(first.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']"), "2");
  await click(q(first.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']"));
  await flush();
  assert.equal(requests.length, 1, "the request really left the browser");
  // Network loss / 5xx: the review is retained instead of being thrown away.
  assert.ok(qq(first.container, "[data-testid='admin-order-post-dispatch-retained-sh-r1']").length === 1);
  // The retained review and the durable envelope are written by the same async send continuation; wait
  // for that continuation instead of racing it.
  await waitFor(() => readPostDispatchAttempt(R1_SCOPE) !== null, { timeoutMs: 500 });
  const recorded = readPostDispatchAttempt(R1_SCOPE);
  assert.ok(recorded, "the complete envelope is durable before/after the mutation");
  assert.deepEqual(recorded!.request.selections, [{ orderLineId: "ol1", quantity: 2 }]);
  await first.unmount();

  // Remount after the parcel changed: fresh usable capacity is now 0 (partial progress server-side).
  const second = await mount(r1Dialog(r1Lines(0), submit));
  await waitFor(() => qq(second.container, "[data-testid='admin-order-post-dispatch-retained-sh-r1']").length === 1);
  assert.equal(
    qq(second.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']").length,
    0,
    "a changed review cannot replace the unresolved attempt",
  );

  accept = true;
  await click(q(second.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']"));
  await waitFor(() => requests.length === 2);
  await flush();
  assert.deepEqual(requests[1], requests[0], "reconcile submits the SAME occurrence and payload verbatim");
  assert.equal(readPostDispatchAttempt(R1_SCOPE), null, "authoritative completion clears the envelope");
  await second.unmount();
});

test("TB-258-R1 store: another viewer never inherits the retained request", async () => {
  resetPostDispatchAttempts();
  let accept = false;
  const submit = async () => accept;
  const viewerA = await mount(r1Dialog(r1Lines(2), submit));
  await waitFor(() => qq(viewerA.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']").length === 1);
  await click(q(viewerA.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']"));
  await flush();
  assert.ok(readPostDispatchAttempt(R1_SCOPE));
  await viewerA.unmount();

  const viewerBScope = { ...R1_SCOPE, viewerScopeKey: "admin:r1-viewer-b" };
  accept = true;
  const viewerB = await mount(r1Dialog(r1Lines(2), submit, viewerBScope));
  await waitFor(() => qq(viewerB.container, "[data-testid='admin-order-post-dispatch-resend-qty-ol1']").length === 1);
  assert.equal(
    qq(viewerB.container, "[data-testid='admin-order-post-dispatch-retained-sh-r1']").length,
    0,
    "viewer B reviews its own request",
  );
  assert.equal(readPostDispatchAttempt({ ...R1_SCOPE, viewerScopeKey: "admin:r1-viewer-b" }), null);
  await click(q(viewerB.container, "[data-testid='admin-order-post-dispatch-submit-sh-r1']"));
  await flush();
  // Viewer B's completed review never touched viewer A's retained envelope.
  assert.ok(readPostDispatchAttempt(R1_SCOPE));
  await viewerB.unmount();
  resetPostDispatchAttempts();
});

/* ──────────────────── TB-259: operator physical packing choice ──────────────────── */

const PACKING_COMMON_SELECTOR = `[data-testid='admin-order-operational-packing-common-${GROUP_KEY}']`;
const PACKING_SEPARATE_SELECTOR = `[data-testid='admin-order-operational-packing-separate-${GROUP_KEY}']`;
const PACKING_FIELDSET_SELECTOR = `[data-testid='admin-order-operational-packing-${GROUP_KEY}']`;
const RETAINED_PACKING_SELECTOR = `[data-testid='admin-order-operational-retained-packing-${GROUP_KEY}']`;
const PACKING_KEY = `tb.operational-group-attempt.v2:${CHECKOUT}:__group__:${GROUP_KEY}`;

/** The RAW retained envelope of this checkout/group/scope, read from real sessionStorage. */
function rawGroupEnvelope(checkoutId: string = CHECKOUT, groupKey: string = GROUP_KEY): string | null {
  return sessionStorage.getItem(`tb.operational-group-attempt.v2:${checkoutId}:__group__:${groupKey}`);
}

function separateResult(shipmentIds: string[] = ["sh-a", "sh-b"]) {
  return {
    replayed: false,
    packingMode: "separate",
    consolidatedPackageId: null,
    packageNumber: null,
    shipmentIds,
  };
}

function commonResult(packageId = "pkg-1", shipmentIds: string[] = ["sh-a", "sh-b"]) {
  return {
    replayed: false,
    packingMode: "common",
    consolidatedPackageId: packageId,
    packageNumber: "MP-1",
    shipmentIds,
  };
}

test("TB-259 mounted: the operator chooses «مرسوله‌های جدا» and that exact choice is reviewed, durable before the POST and posted", async () => {
  resetGroupScope(CHECKOUT);
  let envelopeAtPost: string | null = null;
  let bodyAtPost: Record<string, unknown> | null = null;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([], ["common", "separate"]);
    envelopeAtPost = rawGroupEnvelope();
    bodyAtPost = call.body;
    return postResponse(200, separateResult());
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: baseDetail(), checkoutId: CHECKOUT }),
    );
    await openGroupDialog(mounted.container);

    // Both server-projected choices are offered in ONE explicit fieldset; the safe default is the
    // existing common package and nothing is preselected silently other than that.
    assert.ok(insideDialog(q(mounted.container, PACKING_FIELDSET_SELECTOR)));
    assert.equal(qq(mounted.container, PACKING_COMMON_SELECTOR).length, 1);
    assert.equal(qq(mounted.container, PACKING_SEPARATE_SELECTOR).length, 1);
    assert.equal(
      (q(mounted.container, PACKING_COMMON_SELECTOR!) as HTMLInputElement).checked,
      true,
      "common is the unchanged default",
    );

    await click(q(mounted.container, PACKING_SEPARATE_SELECTOR));
    await flush();
    assert.equal((q(mounted.container, PACKING_SEPARATE_SELECTOR!) as HTMLInputElement).checked, true);

    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();

    // The reviewed choice travels in the request AND was durably retained before the first POST.
    assert.equal(bodyAtPost!.operationalGroupPackingMode, "separate");
    assert.ok(envelopeAtPost, "the complete envelope must be persisted before the mutation");
    const parsed = JSON.parse(envelopeAtPost!) as Record<string, unknown>;
    assert.equal(parsed.packingMode, "separate");
    assert.equal(parsed.occurrenceId, bodyAtPost!.operationalGroupOccurrenceId);
    assert.deepEqual([...(parsed.members as string[])].sort(), ["g1", "g2"]);

    // A separate completion is COMPLETE: no common package id exists and nothing is left pending.
    assert.equal(rawGroupEnvelope(), null, "the reviewed envelope is finished, not pending");
    assert.equal(qq(mounted.container, WORKFLOW_ERROR_SELECTOR).length, 0);
    assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-reconcile-${GROUP_KEY}']`).length, 0);
    assert.equal(
      q(mounted.container, DIALOG_ROOT_SELECTOR)?.closest("dialog")?.hasAttribute("open") ?? false,
      false,
      "the dialog closes on completion",
    );
    await mounted.unmount();
  } finally {
    restoreFetch();
    resetGroupScope(CHECKOUT);
  }
});

test("TB-259 mounted: a separate result with no consolidated package is authoritative completion, never pending", async () => {
  resetGroupScope(CHECKOUT);
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([], ["common", "separate"]);
    return postResponse(200, separateResult(["sh-1", "sh-2"]));
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: baseDetail(), checkoutId: CHECKOUT }),
    );
    await openGroupDialog(mounted.container);
    await click(q(mounted.container, PACKING_SEPARATE_SELECTOR));
    await flush();
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();

    // Had null `consolidatedPackageId` been read as "incomplete", this envelope would stay retained and
    // a reconcile entry would appear. Exactly one send happened and nothing was retained.
    assert.equal(calls.filter((c) => c.method === "POST").length, 1);
    assert.equal(rawGroupEnvelope(), null);
    assert.equal(readOperationalGroupAttempt(CHECKOUT, GROUP_KEY, null), null);
    assert.equal(qq(mounted.container, `[data-testid='admin-order-operational-retained-${GROUP_KEY}']`).length, 0);
    await mounted.unmount();
  } finally {
    restoreFetch();
    resetGroupScope(CHECKOUT);
  }
});

test("TB-259 mounted: while an attempt is unresolved the recorded choice is read-only and a changed packing choice is refused", async () => {
  resetGroupScope(CHECKOUT);
  let accept = false;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([], ["common", "separate"]);
    if (accept) return postResponse(200, commonResult());
    return postResponse(500, { error: { code: "order.operation.failed" } });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: baseDetail(), checkoutId: CHECKOUT }),
    );
    await openGroupDialog(mounted.container);
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();

    // The recorded common choice is now read-only: the radios are disabled and the retained label says so.
    assert.ok(rawGroupEnvelope());
    assert.equal((q(mounted.container, PACKING_COMMON_SELECTOR!) as HTMLInputElement).disabled, true);
    assert.equal((q(mounted.container, PACKING_SEPARATE_SELECTOR!) as HTMLInputElement).disabled, true);
    assert.ok(insideDialog(q(mounted.container, RETAINED_PACKING_SELECTOR)));

    // At the state boundary the SAME members/selections with a different packing choice are blocked:
    // the choice is part of the reviewed identity, so it can never silently replace the record.
    const blocked = resolveOperationalGroupAttempt({
      checkoutId: CHECKOUT,
      operationalGroupKey: GROUP_KEY,
      scopeKey: null,
      request: {
        members: ["g1", "g2"],
        selections: [
          { orderLineId: "ol1", quantity: 2 },
          { orderLineId: "ol2", quantity: 1 },
        ],
        reuseShipmentIds: [],
        packingMode: "separate",
      },
    });
    assert.equal(blocked.blockedByRetainedAttempt, true);
    assert.equal(blocked.attempt?.packingMode, "common");
    assert.equal(calls.filter((c) => c.method === "POST").length, 1, "a changed review sends nothing");

    // Replaying the recorded envelope (unchanged common choice) still completes it.
    accept = true;
    await click(q(mounted.container, RECONCILE_RETRY_SELECTOR));
    await flush();
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 2);
    await flush();
    const replayed = calls.filter((c) => c.method === "POST")[1];
    assert.equal(replayed.body.operationalGroupPackingMode, "common");
    assert.equal(rawGroupEnvelope(), null);
    await mounted.unmount();
  } finally {
    restoreFetch();
    resetGroupScope(CHECKOUT);
  }
});

test("TB-259 mounted: an envelope that cannot be retained refuses the NEW send and sends nothing", async () => {
  resetGroupScope(CHECKOUT);
  /** Set by the fetch stub: proves the chosen packing mode was already reload-durable when the POST left. */
  let envelopeAtPost: string | null = null;
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([], ["common", "separate"]);
    envelopeAtPost = rawGroupEnvelope();
    return postResponse(200, separateResult());
  });
  const originalStorage = globalThis.sessionStorage;
  const originalDescriptor = Object.getOwnPropertyDescriptor(globalThis, "sessionStorage");
  const installStorage = (value: Storage) => {
    Object.defineProperty(globalThis, "sessionStorage", { configurable: true, writable: true, value });
  };
  const restoreStorage = () => {
    if (originalDescriptor) Object.defineProperty(globalThis, "sessionStorage", originalDescriptor);
    else installStorage(originalStorage);
  };
  const broken = {
    getItem() { throw new Error("storage disabled"); },
    setItem() { throw new Error("storage disabled"); },
    removeItem() { throw new Error("storage disabled"); },
    clear() { throw new Error("storage disabled"); },
    key() { throw new Error("storage disabled"); },
    get length(): number { throw new Error("storage disabled"); },
  } as unknown as Storage;

  try {
    installStorage(broken);
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: baseDetail(), checkoutId: CHECKOUT }),
    );
    await openGroupDialog(mounted.container);
    await click(q(mounted.container, PACKING_SEPARATE_SELECTOR));
    await flush();

    // A memory-only envelope does not survive a reload, so the send boundary must refuse it outright:
    // a lost response would otherwise be indistinguishable from a brand-new operation.
    await submitGroupDialog(mounted.container);
    await flush();
    assert.equal(
      calls.filter((c) => c.method === "POST").length,
      0,
      "an envelope that is not reload-durable must never reach the network",
    );
    const refusal = q(mounted.container, WORKFLOW_ERROR_SELECTOR);
    assert.match(refusal.textContent ?? "", /ارسال نشد/);
    // The reviewed choice and the open review are kept for a corrected retry.
    assert.ok(insideDialog(q(mounted.container, DIALOG_ROOT_SELECTOR)));
    assert.equal((q(mounted.container, PACKING_SEPARATE_SELECTOR!) as HTMLInputElement).checked, true);

    // Storage restored: exactly one deliberate send, with the reviewed choice durable BEFORE the request.
    restoreStorage();
    await submitGroupDialog(mounted.container);
    await waitFor(() => calls.filter((c) => c.method === "POST").length === 1);
    await flush();
    const posts = calls.filter((c) => c.method === "POST");
    assert.equal(posts.length, 1);
    assert.equal(posts[0].body.operationalGroupPackingMode, "separate");
    assert.ok(envelopeAtPost, "the complete reviewed envelope must already be durable when the POST is made");
    assert.equal((JSON.parse(envelopeAtPost!) as Record<string, unknown>).packingMode, "separate");
    assert.equal(rawGroupEnvelope(), null, "the completed separate operation is finished, not pending");
    await mounted.unmount();
  } finally {
    restoreStorage();
    restoreFetch();
    resetGroupScope(CHECKOUT);
  }
});

test("TB-259 static: only the packing choices the server projected are offered for the group", () => {
  const detail = baseDetail();
  const separateOnly = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
      packingModes: ["separate"],
    }),
  );
  assert.match(separateOnly, /admin-order-operational-packing-separate-mp-post-combined/);
  assert.doesNotMatch(separateOnly, /admin-order-operational-packing-common-mp-post-combined/);

  const both = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
      packingModes: ["common", "separate"],
    }),
  );
  assert.match(both, /admin-order-operational-packing-common-mp-post-combined/);
  assert.match(both, /admin-order-operational-packing-separate-mp-post-combined/);
  // The card itself stays display-only: the choice lives in the reviewed dialog.
  assert.equal((outsideDialogs(both).match(/type="radio"/g) ?? []).length, 0);
});

/**
 * TB-261 — the user's screenshot, exactly as the server reports it: the ONLY parcel of `sh1` came back at
 * origin and its receipt is 1 «آسیب‌دیده», so `resendableQuantity` is genuinely 0 and «ارسال مجدد» must NOT
 * appear. The defect was never the refusal - it was the silence: a stale «در مسیر تحویل» label and no reason.
 */
test("TB-261 mounted: a damaged origin receipt localizes the carrier return and states why resend is absent", async () => {
  const detail = withExceptionParcel(
    baseDetail(),
    {
      status: "Returned",
      nonDeliveryReason: "refused",
      nonDeliveredAt: "2026-11-11T10:48:04Z",
      returnStartedAt: "2026-11-11T10:48:15Z",
      returnedAt: "2026-11-11T10:48:33Z",
      returnReceiptLines: [{ orderLineId: "ol1", quantity: 2, condition: "Damaged" }],
    },
    { returnedUsableQuantity: 0, resendableQuantity: 0, deliveredQuantity: 0 },
  );
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: () => NO_CAPS,
    }),
  );
  // TB-268: the returned source parcel lives in its own tab; «همه» shows both parcels of the group.
  await click(q(mounted.container, `[data-testid='admin-order-operational-parcel-tabs-${GROUP_KEY}-tab-all']`));
  const html = mounted.container.innerHTML;

  // The carrier exception is named in operator Persian, never as a raw enum and never as customer «مرجوعی».
  assert.match(html, /دریافت‌شده در مبدأ/);
  assert.ok(!html.includes(">Returned<"), "a raw carrier enum must never reach the operator");
  assert.ok(!html.includes("مرجوعی"), "a carrier return is not the customer RMA vocabulary");
  // The honest reason is non-empty: the damaged units are an explicit unresolved requirement (TB-262).
  assert.ok(html.includes("admin-order-post-dispatch-damaged-sh1"));
  assert.match(html, /آسیب‌دیده — نیازمند تعیین تکلیف/);
  // Damaged goods fund nothing: no resend control is offered and no raw reason is invented.
  assert.ok(!html.includes("admin-order-post-dispatch-resend-sh1"));
  // The unrelated sibling parcel of the same seller keeps ITS OWN state.
  const sibling = html.slice(html.indexOf("admin-order-operational-parcel-sh2"));
  assert.match(sibling, /ارسال‌شده به حامل/);
  assert.doesNotMatch(sibling, /دریافت‌شده در مبدأ/);
  await mounted.unmount();
});

/** A returned parcel whose usable capacity was already spent on ITS OWN resend parcel. */
function withResendChild(detail: AdminOrderDetail, child: Partial<AdminShipment> = {}): AdminOrderDetail {
  return {
    ...detail,
    sellerOrders: detail.sellerOrders.map((seller, idx) =>
      idx !== 0
        ? seller
        : {
            ...seller,
            shipments: [
              ...(seller.shipments ?? []),
              {
                shipmentId: "sh1-resend",
                status: "Created",
                carrierDisplayName: "پست",
                shippingGroupId: "g1",
                shippingMethodCode: "post",
                shippingMethodLabel: "پیشتاز",
                itemCount: 2,
                lines: [{ orderLineId: "ol1", quantity: 2 }],
                trackingReference: null,
                activePackageNumber: null,
                packageLockedReasonFa: null,
                resendOfShipmentId: "sh1",
                ...child,
              },
            ],
          },
    ),
  };
}

test("TB-261 mounted: consumed usable capacity names the existing resend parcel instead of a dead end", async () => {
  const detail = withResendChild(
    withExceptionParcel(
      baseDetail(),
      {
        status: "Returned",
        returnedAt: "2026-11-09T10:00:00Z",
        returnReceiptLines: [{ orderLineId: "ol1", quantity: 2, condition: "Usable" }],
      },
      { returnedUsableQuantity: 2, resendableQuantity: 0, deliveredQuantity: 0 },
    ),
    { trackingReference: "TRK-RESEND-1" },
  );
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: () => NO_CAPS,
    }),
  );
  await click(q(mounted.container, `[data-testid='admin-order-operational-parcel-tabs-${GROUP_KEY}-tab-all']`));
  const html = mounted.container.innerHTML;

  // Capacity is spent, so no second resend may be offered for the same source…
  assert.ok(!html.includes("admin-order-post-dispatch-resend-sh1"));
  // …and the operator is told exactly where it went, with the child's own truthful state.
  assert.ok(html.includes("admin-order-post-dispatch-capacity-consumed-sh1"));
  assert.match(html, /مصرف شده است/);
  assert.match(html, /TRK-RESEND-1/);
  assert.match(html, /پیگیری ارسال مجدد/);
  assert.ok(!html.includes("آسیب‌دیده — نیازمند تعیین تکلیف"), "a healthy receipt must not invent damage");
  await mounted.unmount();
});

test("TB-261 static: positive own usable capacity offers exactly one deliberate resend", () => {
  const detail = withExceptionParcel(
    baseDetail(),
    {
      status: "Returned",
      returnedAt: "2026-11-09T10:00:00Z",
      returnReceiptLines: [{ orderLineId: "ol1", quantity: 2, condition: "Usable" }],
    },
    { returnedUsableQuantity: 2, resendableQuantity: 2, deliveredQuantity: 0 },
  );
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: (_seller, shipment) =>
        shipment.shipmentId === "sh1" ? { ...NO_CAPS, canResend: true } : NO_CAPS,
    }),
  );

  assert.ok(html.includes("admin-order-post-dispatch-resend-sh1"));
  assert.match(html, /ارسال مجدد/);
  // Only the server-projected parcel gets the control; the sibling is untouched.
  assert.ok(!html.includes("admin-order-post-dispatch-resend-sh2"));
  assert.ok(!html.includes("admin-order-post-dispatch-capacity-consumed-sh1"));
});

test("TB-261 static: a mixed line reports its own parcels, never one parcel's stale state", () => {
  const detail = withExceptionParcel(baseDetail());
  const withLineStates: AdminOrderDetail = {
    ...detail,
    sellerOrders: detail.sellerOrders.map((seller) => ({
      ...seller,
      lines: seller.lines.map((line) => ({
        ...line,
        operationalStatus: line.orderLineId === "ol1" ? "Returned" : "InTransit",
      })),
    })),
  };
  const html = renderToStaticMarkup(
    createElement(AdminOrderItemsShippingPanel, { detail: withLineStates, checkoutId: CHECKOUT }),
  );
  const returnedLine = html.slice(html.indexOf("admin-order-line-status-ol1"));
  const movingLine = html.slice(html.indexOf("admin-order-line-status-ol2"));
  assert.match(returnedLine, /دریافت‌شده در مبدأ/);
  assert.doesNotMatch(returnedLine.slice(0, 200), /در مسیر تحویل/);
  assert.match(movingLine, /در مسیر تحویل/);
});

// ---------------------------------------------------------------- TB-262 damaged-goods resolution

const DAMAGED_SCOPE = {
  viewerScopeKey: "admin:damaged-viewer-a",
  checkoutId: "c-damaged",
  fulfillmentId: "f-damaged",
  sourceShipmentId: "sh-damaged",
  mode: "resolve_damaged_goods" as const,
};

function damagedLines(outstanding: number) {
  return [{
    orderLineId: "ol1",
    title: "شال آرمان",
    parcelQuantity: 3,
    resendableQuantity: 0,
    returnedUsableQuantity: 2,
    returnedDamagedQuantity: 1,
    damagedOutstandingQuantity: outstanding,
  }];
}

function damagedDialog(
  lines: ReturnType<typeof damagedLines>,
  onSubmit: (request: PostDispatchExceptionRequest) => Promise<boolean>,
  scope: typeof DAMAGED_SCOPE = DAMAGED_SCOPE,
  resume: {
    orderLineId: string;
    quantity: number;
    outcome: "replacement" | "referral";
    occurrenceKey: string;
  } | null = null,
) {
  return createElement(PostDispatchExceptionDialog, {
    open: true,
    mode: "resolve_damaged_goods" as const,
    parcelLabel: "TRK-DMG",
    parcelKey: scope.sourceShipmentId,
    attemptScope: scope,
    lines,
    pending: false,
    errorFa: null,
    damagedResume: resume,
    onClose: () => undefined,
    onSubmit,
  });
}

test("TB-262 mounted: one reviewed damaged decision is durable before the POST and posts exactly once", async () => {
  resetPostDispatchAttempts();
  const requests: PostDispatchExceptionRequest[] = [];
  let rawAtPost: string | null = null;
  const submit = async (request: PostDispatchExceptionRequest) => {
    rawAtPost = durablePostDispatchEnvelope("c-damaged", "sh-damaged", "f-damaged");
    requests.push(request);
    return true;
  };

  const mounted = await mount(damagedDialog(damagedLines(1), submit));
  await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-qty-sh-damaged']").length === 1);
  await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement'] input"));
  await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-damaged']"));
  await flush();

  assert.equal(requests.length, 1, "one reviewed decision is one mutation");
  const request = requests[0] as Extract<PostDispatchExceptionRequest, { code: "resolve_damaged_goods" }>;
  assert.equal(request.code, "resolve_damaged_goods");
  assert.equal(request.orderLineId, "ol1");
  assert.equal(request.quantity, 1);
  assert.equal(request.outcome, "replacement");
  assert.ok(request.idempotencyKey.length > 0);
  assert.ok(rawAtPost, "the complete envelope is reload-durable BEFORE the mutation");
  assert.ok(String(rawAtPost).includes("resolve_damaged_goods"));
  assert.equal(readPostDispatchAttempt(DAMAGED_SCOPE), null, "authoritative completion clears the envelope");
  await mounted.unmount();
});

test("TB-262 mounted: a quantity above this parcel's own damaged remainder is refused with zero POST", async () => {
  resetPostDispatchAttempts();
  const requests: PostDispatchExceptionRequest[] = [];
  const submit = async (request: PostDispatchExceptionRequest) => {
    requests.push(request);
    return true;
  };

  const mounted = await mount(damagedDialog(damagedLines(1), submit));
  await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-qty-sh-damaged']").length === 1);
  await setInputValue(q(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-qty-sh-damaged']"), "2");
  await flush();
  assert.equal(
    qq(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-damaged']").length,
    1,
  );
  const submitButton = q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-damaged']") as HTMLButtonElement;
  assert.equal(submitButton.disabled, true, "an over-quantity review cannot be sent");
  await click(submitButton);
  await flush();
  assert.equal(requests.length, 0, "nothing leaves the browser");
  assert.equal(readPostDispatchAttempt(DAMAGED_SCOPE), null);
  await mounted.unmount();
});

test("TB-262 mounted: an uncertain decision is retained and reconciles the EXACT reviewed payload", async () => {
  resetPostDispatchAttempts();
  const requests: PostDispatchExceptionRequest[] = [];
  let accept = false;
  const submit = async (request: PostDispatchExceptionRequest) => {
    requests.push(request);
    return accept;
  };

  const first = await mount(damagedDialog(damagedLines(1), submit));
  await waitFor(() => qq(first.container, "[data-testid='admin-order-post-dispatch-damaged-qty-sh-damaged']").length === 1);
  await click(q(first.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-referral'] input"));
  await click(q(first.container, "[data-testid='admin-order-post-dispatch-submit-sh-damaged']"));
  await flush();
  assert.equal(requests.length, 1);
  assert.ok(qq(first.container, "[data-testid='admin-order-post-dispatch-retained-sh-damaged']").length === 1);
  assert.ok(readPostDispatchAttempt(DAMAGED_SCOPE), "the exact decision stays durable while unresolved");
  await first.unmount();

  // The fresh projection no longer offers anything; the retained review is the ONLY thing that may be sent.
  const second = await mount(damagedDialog(damagedLines(0), submit));
  await waitFor(() => qq(second.container, "[data-testid='admin-order-post-dispatch-retained-sh-damaged']").length === 1);
  assert.equal(
    qq(second.container, "[data-testid='admin-order-post-dispatch-damaged-qty-sh-damaged']").length,
    0,
    "a changed review cannot replace the unresolved attempt",
  );

  accept = true;
  await click(q(second.container, "[data-testid='admin-order-post-dispatch-submit-sh-damaged']"));
  await waitFor(() => requests.length === 2);
  await flush();
  assert.deepEqual(requests[1], requests[0], "reconcile submits the same occurrence and payload verbatim");
  assert.equal(readPostDispatchAttempt(DAMAGED_SCOPE), null);
  await second.unmount();
});

test("TB-262-R1 mounted: a server-recorded pending decision resumes with its OWN occurrence key", async () => {
  resetPostDispatchAttempts();
  const requests: PostDispatchExceptionRequest[] = [];
  let rawAtPost: string | null = null;
  const submit = async (request: PostDispatchExceptionRequest) => {
    rawAtPost = durablePostDispatchEnvelope("c-damaged", "sh-damaged", "f-damaged");
    requests.push(request);
    return true;
  };

  // The damaged unit is ALREADY committed to a durable decision (the outstanding quantity is 0), so the reload has
  // no local envelope and no leftover quantity: only the server-owned fact may drive the continuation.
  const mounted = await mount(
    damagedDialog(damagedLines(0), submit, DAMAGED_SCOPE, {
      orderLineId: "ol1",
      quantity: 1,
      outcome: "replacement",
      occurrenceKey: "occ-tb262r1-recorded",
    }),
  );
  await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-damaged']").length === 1);
  await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh-damaged']"));
  await flush();

  assert.equal(requests.length, 1, "a pending decision is continued, not re-reviewed");
  const request = requests[0] as Extract<PostDispatchExceptionRequest, { code: "resolve_damaged_goods" }>;
  assert.equal(request.code, "resolve_damaged_goods");
  assert.equal(request.orderLineId, "ol1");
  assert.equal(request.quantity, 1);
  assert.equal(request.outcome, "replacement");
  assert.equal(request.idempotencyKey, "occ-tb262r1-recorded", "the recorded occurrence is reused verbatim");
  assert.ok(rawAtPost, "the complete envelope is reload-durable BEFORE the mutation");
  assert.equal(readPostDispatchAttempt(DAMAGED_SCOPE), null, "authoritative completion clears the envelope");
  await mounted.unmount();
});

test("TB-262-R1 static: a pending damaged decision is a durable sentence with a resume entry", () => {
  const detail = withExceptionParcel(
    baseDetail(),
    {
      status: "Returned",
      returnedAt: "2026-11-09T10:00:00Z",
      returnReceiptLines: [{ orderLineId: "ol1", quantity: 1, condition: "Damaged" }],
      lines: [{ orderLineId: "ol1", quantity: 2, outstandingDamagedQuantity: 0 }],
      damagedResolutions: [{
        damagedGoodsResolutionId: "dgr-1",
        orderLineId: "ol1",
        quantity: 1,
        outcome: "Replacement",
        status: "Reserved",
        occurrenceKey: "occ-tb262r1-recorded",
        replacementShipmentId: null,
      }],
    },
    { outstandingDamagedQuantity: 0 },
  );
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: (_seller, shipment) =>
        shipment.shipmentId === "sh1" ? { ...NO_CAPS, canResolveDamagedGoods: true } : NO_CAPS,
    }),
  );

  // The server-owned fact states what is true: the decision exists and its stock is held for this active order.
  assert.ok(html.includes("admin-order-post-dispatch-damaged-decision-dgr-1"));
  assert.match(html, /موجودی سالم برای همین سفارش نگه داشته شده/);
  // …and the ONE entry continues it instead of pretending a replacement parcel already exists.
  assert.ok(html.includes("admin-order-post-dispatch-damaged-action-sh1"));
  assert.match(html, /ادامهٔ تعیین تکلیف کالای آسیب‌دیده/);
  assert.doesNotMatch(html, /مرسولهٔ جایگزین ساخته شده است/);
});

/* ──────────────────── TB-263: known pending / refused / unknown are DIFFERENT facts ─────────────────── */

/**
 * The screenshot fixture as a COMMITTED task fixture: one returned damaged parcel whose durable decision is
 * recorded but whose replacement parcel does not exist yet. Nothing here is read from the user's order.
 */
function damagedReturnDetail(): AdminOrderDetail {
  return withExceptionParcel(
    baseDetail(),
    {
      status: "Returned",
      returnedAt: "2026-11-09T10:00:00Z",
      returnReceiptLines: [{ orderLineId: "ol1", quantity: 1, condition: "Damaged" }],
      lines: [{ orderLineId: "ol1", quantity: 2, outstandingDamagedQuantity: 1 }],
      damagedResolutions: [{
        damagedGoodsResolutionId: "dgr-tb263",
        orderLineId: "ol1",
        quantity: 1,
        outcome: "Replacement",
        status: "Recorded",
        occurrenceKey: "occ-tb263-recorded",
        replacementShipmentId: null,
      }],
    },
    { outstandingDamagedQuantity: 1 },
  );
}

/** The shared toast object, observed instead of installing a second notification system. */
function spyOnSuccess(): { messages: string[]; restore: () => void } {
  const target = toast as unknown as { success: (message: unknown, options?: unknown) => unknown };
  const original = target.success;
  const messages: string[] = [];
  target.success = (message: unknown) => {
    messages.push(String(message));
    return 1;
  };
  return { messages, restore: () => { target.success = original; } };
}

function damagedPanel(onCompleted?: () => void) {
  return createElement(AdminOrderItemsShippingPanel, {
    detail: damagedReturnDetail(),
    checkoutId: CHECKOUT,
    ...(onCompleted ? { onCompleted } : {}),
  });
}

async function openDamagedReview(container: HTMLElement): Promise<void> {
  await waitFor(
    () => qq(container, "[data-testid='admin-order-post-dispatch-damaged-action-sh1']").length === 1,
  );
  await click(q(container, "[data-testid='admin-order-post-dispatch-damaged-action-sh1']"));
  await waitFor(
    () => qq(container, "[data-testid='admin-order-post-dispatch-submit-sh1']").length === 1,
  );
}

test("TB-263 mounted: an authoritative completion closes the review with exactly ONE toast and no uncertainty", async () => {
  resetPostDispatchAttempts();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", "sh1")]);
    return postResponse(200, { ok: true });
  });
  const spy = spyOnSuccess();
  try {
    let completed = 0;
    const mounted = await mount(damagedPanel(() => { completed += 1; }));
    await openDamagedReview(mounted.container);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((call) => call.method === "POST").length === 1);
    await flush();

    assert.equal(spy.messages.length, 1, "a confirmed action reports exactly once");
    assert.match(spy.messages[0]!, /آسیب‌دیده/);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length, 0);
    // No amber "unknown" notice, no red duplicate and no blocking box for a success.
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-retained-sh1']").length, 0);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-error-sh1']").length, 0);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-blocking']").length, 0);
    assert.ok(completed >= 1, "the owning facts are refreshed once");
    assert.equal(durablePostDispatchEnvelope(CHECKOUT, "sh1", "so1"), null, "only a completion clears the envelope");
    await mounted.unmount();
  } finally {
    spy.restore();
    restoreFetch();
  }
});

test("TB-263 mounted: a durably recorded decision awaiting healthy stock is PENDING, never an unknown response", async () => {
  resetPostDispatchAttempts();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", "sh1")]);
    return postResponse(409, { errorCode: "fulfillment.damage.replacement_unavailable" });
  });
  const spy = spyOnSuccess();
  try {
    const mounted = await mount(damagedPanel());
    await openDamagedReview(mounted.container);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((call) => call.method === "POST").length === 1);
    await flush();

    const pending = q(mounted.container, "[data-testid='admin-order-post-dispatch-pending-sh1']");
    assert.match(pending.textContent ?? "", /موجودی سالم این کالا برای جایگزینی کافی نیست/);
    assert.match(pending.textContent ?? "", /تصمیم ثبت‌شده حفظ شده است/);
    // The old misinformation is gone: not a lost response, not a red duplicate, not a toast.
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-retained-sh1']").length, 0);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-error-sh1']").length, 0);
    assert.equal(spy.messages.length, 0, "a pending decision is not a completed action");
    // The reviewed decision stays replayable VERBATIM: a retry cannot mint a second decision or hold.
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((call) => call.method === "POST").length === 2);
    await flush();
    const posts = calls.filter((call) => call.method === "POST");
    assert.equal(posts[0]!.body.idempotencyKey, "occ-tb263-recorded");
    assert.equal(posts[1]!.body.idempotencyKey, posts[0]!.body.idempotencyKey);
    assert.equal(posts[1]!.body.quantity, 1);
    assert.equal(posts[1]!.body.damagedOutcome, "replacement");
    await mounted.unmount();
  } finally {
    spy.restore();
    restoreFetch();
  }
});

test("TB-263 mounted: a genuine transport loss keeps the exact envelope and says so concisely", async () => {
  resetPostDispatchAttempts();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", "sh1")]);
    throw new Error("network down");
  });
  const spy = spyOnSuccess();
  try {
    const mounted = await mount(damagedPanel());
    await openDamagedReview(mounted.container);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((call) => call.method === "POST").length === 1);
    await flush();

    const retained = q(mounted.container, "[data-testid='admin-order-post-dispatch-retained-sh1']");
    assert.match(retained.textContent ?? "", /نتیجهٔ قطعی این درخواست مشخص نشد/);
    // No instruction to inspect the server and no "do not close this window" copy remains.
    assert.doesNotMatch(retained.textContent ?? "", /خطای سرور|حذف نکنید|پنجره را نبندید/);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-pending-sh1']").length, 0);
    assert.equal(spy.messages.length, 0);

    // Closing is safe: the same reviewed request is still there, and a retry replays the SAME occurrence.
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-close-sh1']"));
    await flush();
    await openDamagedReview(mounted.container);
    const reopened = q(mounted.container, "[data-testid='admin-order-post-dispatch-retained-sh1']");
    assert.match(reopened.textContent ?? "", /نتیجهٔ قطعی این درخواست مشخص نشد/);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((call) => call.method === "POST").length === 2);
    await flush();
    const posts = calls.filter((call) => call.method === "POST");
    assert.equal(posts[1]!.body.idempotencyKey, posts[0]!.body.idempotencyKey);
    await mounted.unmount();
  } finally {
    spy.restore();
    restoreFetch();
  }
});

test("TB-263 mounted: a denied submission closes the review into the ONE existing MessageBox, with no duplicate surface", async () => {
  resetPostDispatchAttempts();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", "sh1")]);
    return postResponse(403, { errorCode: "order.operation.denied" });
  });
  const spy = spyOnSuccess();
  try {
    const mounted = await mount(damagedPanel());
    await openDamagedReview(mounted.container);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((call) => call.method === "POST").length === 1);
    await flush();

    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length, 0);
    const box = q(mounted.container, "[data-testid='admin-order-post-dispatch-blocking']");
    assert.match(box.textContent ?? "", /مجوز انجام این عملیات وجود ندارد/);
    // Exactly one blocking surface and nothing else repeating the same reason.
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-blocking']").length, 1);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-blocking-ok']").length, 1);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-error-sh1']").length, 0);
    assert.equal(spy.messages.length, 0);
    // The exact reviewed envelope is retained, so no decision/hold can be minted by a later review.
    const raw = durablePostDispatchEnvelope(CHECKOUT, "sh1", "so1");
    assert.ok(raw);
    assert.equal(JSON.parse(raw!).request.idempotencyKey, "occ-tb263-recorded");
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-blocking-ok']"));
    await flush();
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-blocking']").length, 0);
    await mounted.unmount();
  } finally {
    spy.restore();
    restoreFetch();
  }
});

/* ───────────────────────── TB-264: operational preparation deadlines ───────────────────────── */

test("TB-264 static: a preparation-aware plan shows its own deadline row in the carrier zone", () => {
  const detail = withPlannedDispatch(baseDetail(), {
    handoffDate: "2026-11-12",
    handoffTimeWindow: "09:00–17:00",
    handoffTimeZone: "Asia/Tehran",
    transportWorkingDays: 2,
    policyVersion: 2,
    distinctVariants: 1,
    preparationStartUtc: "2026-11-12T11:15:00+00:00",
    transferDepartureUtc: "2026-11-12T12:45:00+00:00",
    handoffDeadlineUtc: "2026-11-12T13:30:00+00:00",
    preparationMinutes: 90,
    handoffMinutes: 45,
  });
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
    }),
  );

  // The deadlines are a THIRD fact: never merged into the customer promise nor into the handoff row.
  assert.ok(html.includes(`admin-order-operational-deadlines-${GROUP_KEY}`));
  assert.match(html, /مهلت‌های عملیاتی/);
  assert.match(html, /آماده‌سازی از/);
  assert.match(html, /خروج به سوی حامل/);
  assert.match(html, /آخرین مهلت تحویل به حامل/);
  // TB-267: the instants are labelled ONCE with a human zone name; the raw zone id never reaches the operator.
  assert.match(html, /به وقت تهران/);
  assert.doesNotMatch(html, /Asia\/Tehran/);
});

test("TB-264 static: a legacy policy-v1 plan renders no deadline row and invents none", () => {
  const detail = withPlannedDispatch(baseDetail(), {
    handoffDate: "2026-11-12",
    handoffTimeWindow: "09:00–17:00",
    handoffTimeZone: "Asia/Tehran",
    transportWorkingDays: 2,
    policyVersion: 1,
    distinctVariants: 1,
    preparationStartUtc: null,
    transferDepartureUtc: null,
    handoffDeadlineUtc: null,
    preparationMinutes: null,
    handoffMinutes: null,
  });
  const html = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onPrepareOperationalGroup: () => undefined,
    }),
  );

  assert.match(html, /موعد ارسال حامل<\/dt>/);
  assert.ok(!html.includes("admin-order-operational-deadlines-"));
  assert.doesNotMatch(html, /مهلت‌های عملیاتی/);
});

/* ──────────────────── TB-265: courier-origin receipt → EXISTING returns case ─────────────────── */

/**
 * TB-265: a returned parcel whose RECEIVED USABLE quantity is not already committed to a resend can be
 * handed to the existing returns workflow. The reviewed quantity is the ONLY quantity the case claims, and
 * creating the case refunds nothing by itself.
 */
test("TB-265 mounted: the reviewed courier-origin quantity opens ONE linked returns case", async () => {
  resetPostDispatchAttempts();
  const calls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("create_courier_return", "so1", "sh1")]);
    return postResponse(200, { ok: true });
  });
  const spy = spyOnSuccess();
  try {
    const detail = withExceptionParcel(
      baseDetail(),
      {
        status: "Returned",
        returnedAt: "2026-11-09T10:00:00Z",
        returnReceiptLines: [{ orderLineId: "ol1", quantity: 2, condition: "Usable" }],
      },
      { resendableQuantity: 2, returnedUsableQuantity: 2, returnedDamagedQuantity: 0, damagedOutstandingQuantity: 0 },
    );
    const mounted = await mount(createElement(AdminOrderItemsShippingPanel, { detail, checkoutId: CHECKOUT }));

    await waitFor(
      () => qq(mounted.container, "[data-testid='admin-order-post-dispatch-courier-return-sh1']").length === 1,
    );
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-courier-return-sh1']"));
    await waitFor(
      () => qq(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']").length === 1,
    );

    // The case starts at zero: nothing but the operator's own statement becomes a claim.
    const usable = q(mounted.container, "[data-testid='admin-order-post-dispatch-courier-usable-ol1']") as HTMLInputElement;
    assert.equal(usable.value, "0");
    await setInputValue(usable, "2");
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-submit-sh1']"));
    await waitFor(() => calls.filter((call) => call.method === "POST").length === 1);
    await flush();

    const body = calls.filter((call) => call.method === "POST")[0]!.body;
    assert.equal(body.code, "create_courier_return");
    assert.deepEqual(body.courierReturnItems, [{ orderLineId: "ol1", quantity: 2, condition: "usable" }]);
    assert.ok(String(body.idempotencyKey ?? "").length > 0, "one reviewed occurrence identity is sent");
    assert.equal(spy.messages.length, 1, "a confirmed case reports exactly once");
    assert.match(spy.messages[0]!, /پروندهٔ مرجوعی ساخته شد/);
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-dialog-sh1']").length, 0);
    assert.equal(durablePostDispatchEnvelope(CHECKOUT, "sh1", "so1"), null, "only a completion clears the envelope");
    await mounted.unmount();
  } finally {
    spy.restore();
    restoreFetch();
  }
});

test("TB-265 static: the courier-return entry exists only when the server projects it", () => {
  const detail = withExceptionParcel(
    baseDetail(),
    {
      status: "Returned",
      returnedAt: "2026-11-09T10:00:00Z",
      returnReceiptLines: [{ orderLineId: "ol1", quantity: 2, condition: "Usable" }],
    },
    { resendableQuantity: 2, returnedUsableQuantity: 2, returnedDamagedQuantity: 0, damagedOutstandingQuantity: 0 },
  );
  const withEntry = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: (_seller, shipment) =>
        shipment.shipmentId === "sh1" ? { ...NO_CAPS, canCreateCourierReturn: true } : NO_CAPS,
    }),
  );
  assert.ok(withEntry.includes("admin-order-post-dispatch-courier-return-sh1"));
  assert.match(withEntry, /ایجاد پروندهٔ مرجوعی/);

  const withoutEntry = renderToStaticMarkup(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: () => NO_CAPS,
    }),
  );
  assert.ok(!withoutEntry.includes("admin-order-post-dispatch-courier-return-sh1"));
});

// ------------------------------------------------------- TB-268 group parcel tabs (quiet operator view)

const TAB_BASE = `admin-order-operational-parcel-tabs-${GROUP_KEY}`;
const tabSelector = (key: string) => `[data-testid='${TAB_BASE}-tab-${key}']`;
const panelSelector = `[data-testid='${TAB_BASE}-panel']`;

/** Extra parcels on the group's first member so one group really holds several lifecycle states. */
function withExtraParcels(
  detail: AdminOrderDetail,
  extra: Array<Partial<AdminShipment>>,
): AdminOrderDetail {
  return {
    ...detail,
    sellerOrders: detail.sellerOrders.map((seller, idx) => (idx !== 0 ? seller : {
      ...seller,
      shipments: [
        ...(seller.shipments ?? []),
        ...extra.map((overrides, index) => ({
          shipmentId: `sh-extra-${index + 1}`,
          status: "Created",
          carrierDisplayName: "پست",
          shippingGroupId: "g1",
          shippingMethodCode: "post",
          itemCount: 1,
          lines: [{ orderLineId: "ol1", quantity: 1 }],
          trackingReference: null,
          activePackageNumber: null,
          packageLockedReasonFa: null,
          ...overrides,
        })),
      ],
    })),
  };
}

/** sh1 = Dispatched with a real action, sh2 = Dispatched, extra1 = Delivered, extra2 = Created. */
function mixedLifecycleDetail(): AdminOrderDetail {
  return withExtraParcels(
    withExceptionParcel(baseDetail()),
    [{ status: "Delivered", deliveredAt: "2026-11-10T09:00:00Z" }, { status: "Created" }],
  );
}

function mixedCaps(_seller: AdminSellerOrder, shipment: AdminShipment) {
  return shipment.shipmentId === "sh1" ? { ...NO_CAPS, canDispatch: true } : NO_CAPS;
}

function activeTabOf(container: HTMLElement): string | null {
  return q(container, panelSelector).getAttribute("data-active-tab");
}

function tabLabel(container: HTMLElement, key: string): string {
  return (q(container, tabSelector(key)).textContent ?? "").trim();
}

test("TB-268: the strip shows «همه» plus only the non-zero categories, in Persian-digit counts", async () => {
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: mixedLifecycleDetail(),
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: mixedCaps,
    }),
  );
  const html = mounted.container.innerHTML;

  // Every category that exists in this group is one tab; nothing is invented for the empty ones.
  assert.ok(qq(mounted.container, `[data-testid='${TAB_BASE}']`).length === 1);
  for (const key of ["all", "needsAction", "inTransit", "delivered"]) {
    assert.equal(qq(mounted.container, tabSelector(key)).length, 1, `${key} must be offered`);
  }
  for (const key of ["returning", "receivedAtOrigin", "resend", "cancelled"]) {
    assert.equal(qq(mounted.container, tabSelector(key)).length, 0, `${key} is empty here and must stay hidden`);
  }

  // Counts are the operator's own digits and match the group's real parcels.
  assert.match(tabLabel(mounted.container, "all"), /^همه\s*\(۴\)$/);
  assert.match(tabLabel(mounted.container, "needsAction"), /^نیازمند اقدام\s*\(۱\)$/);
  assert.match(tabLabel(mounted.container, "inTransit"), /^در مسیر\s*\(۲\)$/);
  assert.match(tabLabel(mounted.container, "delivered"), /^تحویل‌شده\s*\(۱\)$/);
  // A latin digit would mean a raw count leaked into the Persian operator surface.
  assert.doesNotMatch(tabLabel(mounted.container, "all"), /\(4\)/);

  // The most actionable category is selected first, so the form opens on what needs the operator.
  assert.equal(activeTabOf(mounted.container), "needsAction");
  assert.equal(q(mounted.container, tabSelector("needsAction")).getAttribute("aria-selected"), "true");
  assert.ok(html.includes("admin-order-operational-parcel-sh1"));
  assert.ok(!html.includes("admin-order-operational-parcel-sh2"), "the quiet default hides other categories");
  assert.ok(!html.includes("admin-order-operational-parcel-sh-extra-1"));

  // The sibling in the same category stays visible: the filter never splits one status in two.
  await click(q(mounted.container, tabSelector("inTransit")));
  assert.ok(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh1']").length === 1);
  assert.ok(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh2']").length === 1);
  assert.equal(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh-extra-1']").length, 0);

  // «همه» is the whole group truth, including a parcel no category names.
  await click(q(mounted.container, tabSelector("all")));
  assert.equal(activeTabOf(mounted.container), "all");
  for (const id of ["sh1", "sh2", "sh-extra-1", "sh-extra-2"]) {
    assert.equal(
      qq(mounted.container, `[data-testid='admin-order-operational-parcel-${id}']`).length,
      1,
      `${id} must be reachable through «همه»`,
    );
  }
  await mounted.unmount();
});

test("TB-268: overlapping lineage counts on both tabs, and a resend is not a status", async () => {
  const detail = withResendChild(
    withExceptionParcel(
      baseDetail(),
      { status: "Returned", returnedAt: "2026-11-09T10:00:00Z" },
      { returnedUsableQuantity: 2, resendableQuantity: 0, deliveredQuantity: 0 },
    ),
    { trackingReference: "TRK-RESEND-1" },
  );
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: () => NO_CAPS,
    }),
  );

  // sh1 is ReceivedAtOrigin, sh2 is InTransit, and the child is BOTH its own status and a resend.
  assert.match(tabLabel(mounted.container, "receivedAtOrigin"), /\(۱\)$/);
  assert.match(tabLabel(mounted.container, "resend"), /\(۱\)$/);
  assert.match(tabLabel(mounted.container, "inTransit"), /\(۱\)$/);
  assert.match(tabLabel(mounted.container, "all"), /\(۳\)$/);
  assert.equal(qq(mounted.container, tabSelector("delivered")).length, 0);

  // Nothing needs an action here, so the resend category is the operator's first stop.
  assert.equal(activeTabOf(mounted.container), "resend");
  assert.ok(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh1-resend']").length === 1);
  assert.equal(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh1']").length, 0);

  // The source parcel is still one click away and still names its own resend child.
  await click(q(mounted.container, tabSelector("receivedAtOrigin")));
  assert.equal(activeTabOf(mounted.container), "receivedAtOrigin");
  assert.ok(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh1']").length === 1);
  assert.ok(mounted.container.innerHTML.includes("admin-order-operational-parcel-resend-link-sh1"));
  await mounted.unmount();
});

test("TB-268: RTL keyboard navigation moves the selection and the focus together", async () => {
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: mixedLifecycleDetail(),
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: mixedCaps,
    }),
  );
  const strip = q(mounted.container, `[data-testid='${TAB_BASE}']`);
  const press = async (key: string) => {
    await act(async () => {
      strip.dispatchEvent(new KeyboardEvent("keydown", { key, bubbles: true, cancelable: true }));
    });
    await flush();
  };

  // Roving tabindex: only the selected tab is in the page tab order.
  assert.equal(q(mounted.container, tabSelector("needsAction")).tabIndex, 0);
  assert.equal(q(mounted.container, tabSelector("all")).tabIndex, -1);
  assert.equal(q(mounted.container, tabSelector("delivered")).tabIndex, -1);

  // RTL: ArrowLeft advances to the next tab, ArrowRight goes back.
  await press("ArrowLeft");
  assert.equal(activeTabOf(mounted.container), "inTransit");
  assert.equal(document.activeElement, q(mounted.container, tabSelector("inTransit")));
  assert.equal(q(mounted.container, tabSelector("inTransit")).tabIndex, 0);
  assert.equal(q(mounted.container, tabSelector("needsAction")).tabIndex, -1);

  await press("ArrowRight");
  assert.equal(activeTabOf(mounted.container), "needsAction");

  await press("End");
  assert.equal(activeTabOf(mounted.container), "delivered");
  assert.equal(document.activeElement, q(mounted.container, tabSelector("delivered")));

  await press("Home");
  assert.equal(activeTabOf(mounted.container), "all");
  assert.equal(document.activeElement, q(mounted.container, tabSelector("all")));

  // Wrapping never escapes the strip and never selects a hidden category.
  await press("ArrowRight");
  assert.equal(activeTabOf(mounted.container), "delivered");
  await press("ArrowLeft");
  assert.equal(activeTabOf(mounted.container), "all");
  await mounted.unmount();
});

test("TB-268: a lineage chip reveals the EXISTING counterpart card in its own tab", async () => {
  const detail = withResendChild(
    withExceptionParcel(
      baseDetail(),
      { status: "Returned", returnedAt: "2026-11-09T10:00:00Z", returnReceiptLines: [{ orderLineId: "ol1", quantity: 2, condition: "Usable" }] },
      { returnedUsableQuantity: 2, resendableQuantity: 0, deliveredQuantity: 0 },
    ),
    { trackingReference: "TRK-RESEND-1" },
  );
  const mounted = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail,
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: () => NO_CAPS,
    }),
  );
  await click(q(mounted.container, tabSelector("receivedAtOrigin")));
  await click(q(mounted.container, "[data-testid='admin-order-operational-parcel-resend-link-sh1']"));
  assert.equal(activeTabOf(mounted.container), "resend");
  const child = q(mounted.container, "[data-testid='admin-order-operational-parcel-sh1-resend']");
  assert.equal(qq(mounted.container, "[data-testid='admin-order-operational-parcel-sh1-resend']").length, 1, "the counterpart is revealed, never duplicated");
  assert.equal(document.activeElement, child);
  // The jump is not an action: the resend entry is absent because capacity is already committed.
  assert.ok(!mounted.container.innerHTML.includes("admin-order-post-dispatch-resend-sh1"));
  await mounted.unmount();
});

test("TB-268: one parcel, or a not-yet-authoritative projection, adds no navigation", async () => {
  const onlyOne = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: {
        ...baseDetail(),
        sellerOrders: baseDetail().sellerOrders.map((seller, idx) => (idx !== 0 ? { ...seller, shipments: [] } : {
          ...seller,
          shipments: [{
            shipmentId: "sh1",
            status: "Created",
            carrierDisplayName: "پست",
            shippingGroupId: "g1",
            shippingMethodCode: "post",
            itemCount: 2,
            lines: [{ orderLineId: "ol1", quantity: 2 }],
            trackingReference: null,
            activePackageNumber: null,
            packageLockedReasonFa: null,
          }],
        })),
      },
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: () => NO_CAPS,
    }),
  );
  assert.equal(qq(onlyOne.container, `[data-testid='${TAB_BASE}']`).length, 0, "one parcel needs no tabs");
  assert.equal(activeTabOf(onlyOne.container), "all");
  assert.ok(qq(onlyOne.container, "[data-testid='admin-order-operational-parcel-sh1']").length === 1);
  await onlyOne.unmount();

  const provisional = await mount(
    createElement(AdminOrderOperationalDeliverySection, {
      detail: mixedLifecycleDetail(),
      pendingCode: null,
      capabilitiesReady: false,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      parcelCapabilities: mixedCaps,
    }),
  );
  assert.equal(qq(provisional.container, `[data-testid='${TAB_BASE}']`).length, 0, "an unfinished projection may not hide a parcel");
  assert.equal(activeTabOf(provisional.container), "all");
  for (const id of ["sh1", "sh2", "sh-extra-1", "sh-extra-2"]) {
    assert.ok(qq(provisional.container, `[data-testid='admin-order-operational-parcel-${id}']`).length === 1);
  }
  await provisional.unmount();
});

test("TB-268: a retained unresolved attempt funds «نیازمند اقدام» and survives a tab switch", async () => {
  resetPostDispatchAttempts();
  clearPostDispatchForParcel("sh1");
  writePostDispatchAttempt({
    scope: {
      viewerScopeKey: null,
      checkoutId: CHECKOUT,
      fulfillmentId: "so1",
      sourceShipmentId: "sh1",
      mode: "resend_shipment",
    },
    request: { code: "resend_shipment", selections: [{ orderLineId: "ol1", quantity: 1 }], idempotencyKey: "occ-tb268" },
    attempts: 1,
  });

  try {
    const section = () => createElement(AdminOrderOperationalDeliverySection, {
      detail: mixedLifecycleDetail(),
      pendingCode: null,
      onCreateShipment: () => undefined,
      onParcelException: () => true,
      // The projection permits NOTHING: only the recorded obligation can need the operator.
      parcelCapabilities: () => NO_CAPS,
    });
    const mounted = await mount(section());
    assert.match(tabLabel(mounted.container, "needsAction"), /\(۱\)$/);
    assert.equal(activeTabOf(mounted.container), "needsAction", "a recorded obligation outranks every status");
    assert.ok(qq(mounted.container, "[data-testid='admin-order-post-dispatch-reconcile-sh1']").length === 1);

    // Away and back: the recovery entry is re-read from the retained envelope, never lost by filtering.
    await click(q(mounted.container, tabSelector("delivered")));
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-reconcile-sh1']").length, 0);
    await click(q(mounted.container, tabSelector("needsAction")));
    assert.equal(qq(mounted.container, "[data-testid='admin-order-post-dispatch-reconcile-sh1']").length, 1);
    await mounted.unmount();
  } finally {
    clearPostDispatchForParcel("sh1");
  }
});

test("TB-268: a selected tab that becomes empty keeps its selection and says so", async () => {
  const full = mixedLifecycleDetail();
  const shrunk = withExtraParcels(withExceptionParcel(baseDetail()), [{ status: "Created" }]);
  const section = (detail: AdminOrderDetail) => createElement(AdminOrderOperationalDeliverySection, {
    detail,
    pendingCode: null,
    onCreateShipment: () => undefined,
    onParcelException: () => true,
    parcelCapabilities: () => NO_CAPS,
  });

  const mounted = await mount(section(full));
  await click(q(mounted.container, tabSelector("delivered")));
  assert.equal(activeTabOf(mounted.container), "delivered");

  // An authoritative refresh drops the only delivered parcel: no surprise jump while the operator reads.
  await mounted.rerender(section(shrunk));
  await flush();
  assert.equal(activeTabOf(mounted.container), "delivered");
  const kept = q(mounted.container, tabSelector("delivered"));
  assert.equal(kept.getAttribute("aria-selected"), "true");
  assert.match((kept.textContent ?? "").trim(), /\(۰\)$/);
  assert.match(
    (q(mounted.container, `[data-testid='${TAB_BASE}-empty']`).textContent ?? "").trim(),
    /^مرسوله‌ای در این بخش نیست\.$/,
  );
  await mounted.unmount();
});

/* ─────────── TB-270-R3: the ACTUAL create/recover → own-plan handoff on the shipped panel ─────────── */

/**
 * The four cases below mount the real panel and let it go through its real post-dispatch path. The plan
 * modal is the real one, so its preview request is the observable proof: a modal opened for the SOURCE
 * parcel, or a calendar offered when no parcel was proven, would show up as a different URL or as an extra
 * request. The fixtures are the server's OWN snapshot shape (`shipments[]`), not a local guess.
 */

const PARCEL_SOURCE = "sh1";
const RESEND_CHILD = "sh1-resend";
const REPLACEMENT_CHILD = "sh1-replacement";

function planPreviewPayload(checkoutId: string, shipmentId: string, kind: "resend" | "replacement") {
  return {
    checkoutId,
    sellerOrderId: "so1",
    fulfillmentId: "so1",
    shipmentId,
    shippingGroupId: "g1",
    attemptKind: kind,
    sourceShipmentId: PARCEL_SOURCE,
    sourceFingerprint: "ol1=1",
    readinessSource: kind === "resend" ? "return_receipt" : "replacement_hold",
    readinessAtUtc: "2026-11-14T09:00:00Z",
    methodCode: "post",
    methodLabel: "پیشتاز",
    snapshotId: "snap-1",
    draftId: "draft-1",
    sourceRevision: 7,
    formatVersion: 4,
    areaGroupId: "area-1",
    rateRowId: "row-1",
    servedAtUtc: "2026-11-15T06:00:00Z",
    reviewFingerprint: "fp-1",
    options: [{
      receivingDate: "2026-11-16",
      receivingOpensAt: "09:00",
      receivingClosesAt: "10:00",
      receivingTimeZone: "Asia/Tehran",
      handoffDate: "2026-11-14",
      handoffOpensAt: "08:00",
      handoffClosesAt: "20:00",
      handoffTimeZone: "Asia/Tehran",
      preparationStartUtc: "2026-11-13T03:00:00Z",
      transferDepartureUtc: "2026-11-13T06:00:00Z",
      handoffDeadlineUtc: "2026-11-13T16:30:00Z",
    }],
    confirmedPlan: null,
    blockerCode: null,
    blockerFa: null,
    missingCapturedInputs: null,
    schedulingReasonCode: "shipping.scheduling.ok",
  };
}

/** The exact server snapshot a create/recover answers with, plus the parcel it produced (if any). */
function createdParcelSnapshot(
  child: Record<string, unknown> | null,
  sourceExtras: Record<string, unknown> = {},
) {
  return {
    fulfillmentId: "so1",
    sellerOrderId: "so1",
    shipments: [
      {
        shipmentId: PARCEL_SOURCE,
        status: "Returned",
        carrierDisplayName: "پست",
        trackingReference: "TRK-0001",
        itemCount: 2,
        lines: [{ orderLineId: "ol1", quantity: 2 }],
        returnedAt: "2026-11-09T10:00:00Z",
        ...sourceExtras,
      },
      ...(child ? [child] : []),
    ],
  };
}

function returnedForResend(): AdminOrderDetail {
  return withExceptionParcel(
    baseDetail(),
    { status: "Returned", returnedAt: "2026-11-09T10:00:00Z" },
    { returnedUsableQuantity: 1, resendableQuantity: 1, deliveredQuantity: 0 },
  );
}

function returnedForDamaged(): AdminOrderDetail {
  return withExceptionParcel(
    baseDetail(),
    {
      status: "Returned",
      returnedAt: "2026-11-09T10:00:00Z",
      returnReceiptLines: [{ orderLineId: "ol1", quantity: 1, condition: "Damaged" }],
      lines: [{ orderLineId: "ol1", quantity: 2, outstandingDamagedQuantity: 1 }],
    },
    { returnedUsableQuantity: 0, resendableQuantity: 0, deliveredQuantity: 0, outstandingDamagedQuantity: 1 },
  );
}

/** One already-existing resend child, so the parcel CARD's own plan entry can be exercised. */
function existingResendChild(childId: string): AdminOrderDetail {
  const base = withExceptionParcel(baseDetail());
  return {
    ...base,
    sellerOrders: base.sellerOrders.map((seller, idx) => (idx !== 0 ? seller : {
      ...seller,
      shipments: [{
        shipmentId: childId,
        status: "Created",
        carrierDisplayName: "پست",
        shippingGroupId: "g1",
        shippingMethodCode: "post",
        itemCount: 1,
        lines: [{ orderLineId: "ol1", quantity: 1 }],
        trackingReference: null,
        activePackageNumber: null,
        packageLockedReasonFa: null,
        resendOfShipmentId: PARCEL_SOURCE,
      }],
    })),
  };
}

function planRequests(calls: FetchCall[]): string[] {
  return calls
    .filter((call) => call.method === "GET" && call.url.includes("/shipment-plan/"))
    .map((call) => call.url.slice(call.url.indexOf("/shipment-plan/")));
}

function postRequests(calls: FetchCall[]): FetchCall[] {
  return calls.filter((call) => call.method === "POST");
}

test("TB-270-R3 mounted: a returned-source resend create opens the plan for the EXACT created child", async () => {
  resetGroupScope(CHECKOUT);
  resetPostDispatchAttempts();
  clearShipmentPlanAttempt({ viewerScopeKey: null, checkoutId: CHECKOUT, shipmentId: RESEND_CHILD });
  const calls = installFetch((call) => {
    if (call.method === "GET") {
      const marker = "/shipment-plan/";
      const at = call.url.indexOf(marker);
      if (at >= 0) {
        const shipmentId = decodeURIComponent(call.url.slice(at + marker.length));
        return postResponse(200, planPreviewPayload(CHECKOUT, shipmentId, "resend"));
      }
      return operationsPage([shipmentAction("resend_shipment", "so1", PARCEL_SOURCE)]);
    }
    const key = String(call.body.idempotencyKey ?? "");
    return postResponse(200, createdParcelSnapshot({
      shipmentId: RESEND_CHILD,
      status: "Created",
      carrierDisplayName: "پست",
      trackingReference: null,
      itemCount: 1,
      lines: [{ orderLineId: "ol1", quantity: 1 }],
      shippingGroupId: "g1",
      resendOfShipmentId: PARCEL_SOURCE,
      shippingDispatchKey: key,
    }));
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForResend(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-resend-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-resend-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(calls).length === 1);
    assert.equal(postRequests(calls)[0].body.code, "resend_shipment");

    // The exception review closed and the SAME panel opened planning for the parcel that really exists.
    await waitFor(() => qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length === 1);
    await waitFor(() => planRequests(calls).length === 1);
    assert.equal(
      qq(mounted.container, `[data-testid='admin-order-post-dispatch-dialog-${PARCEL_SOURCE}']`).length,
      0,
      "the two surfaces never overlap",
    );
    const requested = planRequests(calls)[0];
    assert.equal(requested, `/shipment-plan/${RESEND_CHILD}`, "the preview is for the child, never the source");
    assert.ok(!requested.endsWith(`/shipment-plan/${PARCEL_SOURCE}`));
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-270-R3 mounted: a replacement with real stock opens the plan for the EXACT replacement child", async () => {
  resetGroupScope(CHECKOUT);
  resetPostDispatchAttempts();
  clearShipmentPlanAttempt({ viewerScopeKey: null, checkoutId: CHECKOUT, shipmentId: REPLACEMENT_CHILD });
  const calls = installFetch((call) => {
    if (call.method === "GET") {
      const marker = "/shipment-plan/";
      const at = call.url.indexOf(marker);
      if (at >= 0) {
        const shipmentId = decodeURIComponent(call.url.slice(at + marker.length));
        return postResponse(200, planPreviewPayload(CHECKOUT, shipmentId, "replacement"));
      }
      return operationsPage([shipmentAction("resolve_damaged_goods", "so1", PARCEL_SOURCE)]);
    }
    const key = String(call.body.idempotencyKey ?? "");
    return postResponse(200, createdParcelSnapshot({
      shipmentId: REPLACEMENT_CHILD,
      status: "Created",
      carrierDisplayName: "پست",
      trackingReference: null,
      itemCount: 1,
      lines: [{ orderLineId: "ol1", quantity: 1 }],
      shippingGroupId: "g1",
      damagedResolutionId: "dgr-1",
      shippingDispatchKey: key,
      isReplacement: true,
    }, {
      damagedResolutions: [{
        damagedGoodsResolutionId: "dgr-1",
        orderLineId: "ol1",
        quantity: 1,
        outcome: "Replacement",
        status: "Reserved",
        occurrenceKey: key,
        replacementShipmentId: REPLACEMENT_CHILD,
      }],
    }));
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForDamaged(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-outcome-replacement']`).length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement'] input"));
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(calls).length === 1);
    assert.equal(postRequests(calls)[0].body.code, "resolve_damaged_goods");
    assert.equal(postRequests(calls)[0].body.damagedOutcome, "replacement");

    await waitFor(() => qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length === 1);
    await waitFor(() => planRequests(calls).length === 1);
    assert.equal(planRequests(calls)[0], `/shipment-plan/${REPLACEMENT_CHILD}`);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-270-R3 mounted: a pending hold, a referral and a completed replay open NO calendar", async () => {
  resetGroupScope(CHECKOUT);
  resetPostDispatchAttempts();

  // 1) The decision is recorded but its stock holds NO parcel yet: nothing to plan.
  const pendingCalls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", PARCEL_SOURCE)]);
    const key = String(call.body.idempotencyKey ?? "");
    return postResponse(200, createdParcelSnapshot(null, {
      damagedResolutions: [{
        damagedGoodsResolutionId: "dgr-pending",
        orderLineId: "ol1",
        quantity: 1,
        outcome: "Replacement",
        status: "Reserved",
        occurrenceKey: key,
        replacementShipmentId: null,
      }],
    }));
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForDamaged(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement'] input"));
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(pendingCalls).length === 1);
    await flush();
    assert.equal(qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length, 0);
    assert.equal(planRequests(pendingCalls).length, 0, "an unproven parcel gets no invented calendar");
    await mounted.unmount();
  } finally {
    restoreFetch();
  }

  // 2) A referral is not a replacement: no parcel, no plan surface.
  resetPostDispatchAttempts();
  const referralCalls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", PARCEL_SOURCE)]);
    return postResponse(200, createdParcelSnapshot(null, {
      damagedResolutions: [{
        damagedGoodsResolutionId: "dgr-referral",
        orderLineId: "ol1",
        quantity: 1,
        outcome: "Referral",
        status: "Recorded",
        occurrenceKey: String(call.body.idempotencyKey ?? ""),
        replacementShipmentId: null,
      }],
    }));
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForDamaged(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-referral']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-referral'] input"));
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(referralCalls).length === 1);
    await flush();
    assert.equal(qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length, 0);
    assert.equal(planRequests(referralCalls).length, 0);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }

  // 3) An exact replay of an already-dispatched resend answers history, not a plannable parcel.
  resetPostDispatchAttempts();
  const replayCalls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resend_shipment", "so1", PARCEL_SOURCE)]);
    const key = String(call.body.idempotencyKey ?? "");
    return postResponse(200, createdParcelSnapshot({
      shipmentId: RESEND_CHILD,
      status: "Dispatched",
      carrierDisplayName: "پست",
      trackingReference: "TRK-RESEND",
      itemCount: 1,
      lines: [{ orderLineId: "ol1", quantity: 1 }],
      shippingGroupId: "g1",
      resendOfShipmentId: PARCEL_SOURCE,
      shippingDispatchKey: key,
      dispatchedAt: "2026-11-13T08:00:00Z",
    }));
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForResend(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-resend-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-resend-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(replayCalls).length === 1);
    await flush();
    assert.equal(qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length, 0);
    assert.equal(planRequests(replayCalls).length, 0, "completed history is never made plannable");
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-270-R3 mounted: the parcel CARD's existing plan entry still opens that exact parcel", async () => {
  resetGroupScope(CHECKOUT);
  clearShipmentPlanAttempt({ viewerScopeKey: null, checkoutId: CHECKOUT, shipmentId: RESEND_CHILD });
  const calls = installFetch((call) => {
    if (call.method === "GET") {
      const marker = "/shipment-plan/";
      const at = call.url.indexOf(marker);
      if (at >= 0) {
        const shipmentId = decodeURIComponent(call.url.slice(at + marker.length));
        return postResponse(200, planPreviewPayload(CHECKOUT, shipmentId, "resend"));
      }
      return operationsPage([shipmentAction("plan_shipment_dispatch", "so1", RESEND_CHILD)]);
    }
    return postResponse(200, { ok: true });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, {
        detail: existingResendChild(RESEND_CHILD),
        checkoutId: CHECKOUT,
      }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-shipment-plan-${RESEND_CHILD}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-shipment-plan-${RESEND_CHILD}']`));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length === 1);
    assert.deepEqual(planRequests(calls), [`/shipment-plan/${RESEND_CHILD}`]);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

test("TB-270-R4 mounted: a child WITHOUT the reviewed key, a decision of ANOTHER source and an ambiguous pair open NO calendar", async () => {
  // 1) Resend: the only Created child of the source carries a DIFFERENT occurrence key.
  resetGroupScope(CHECKOUT);
  resetPostDispatchAttempts();
  const wrongKeyCalls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resend_shipment", "so1", PARCEL_SOURCE)]);
    return postResponse(200, createdParcelSnapshot({
      shipmentId: RESEND_CHILD,
      status: "Created",
      carrierDisplayName: "پست",
      trackingReference: null,
      itemCount: 1,
      lines: [{ orderLineId: "ol1", quantity: 1 }],
      shippingGroupId: "g1",
      resendOfShipmentId: PARCEL_SOURCE,
      shippingDispatchKey: "key-of-another-occurrence",
    }));
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForResend(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-resend-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-resend-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(wrongKeyCalls).length === 1);
    await flush();
    assert.equal(
      qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length,
      0,
      "one leftover Created child is never proof of THIS operation",
    );
    assert.equal(planRequests(wrongKeyCalls).length, 0);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }

  // 2) Replacement: the reviewed key lives on ANOTHER source parcel's decision, not the requested source.
  resetPostDispatchAttempts();
  const otherSourceCalls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", PARCEL_SOURCE)]);
    const key = String(call.body.idempotencyKey ?? "");
    return postResponse(200, {
      fulfillmentId: "so1",
      sellerOrderId: "so1",
      shipments: [
        {
          shipmentId: PARCEL_SOURCE,
          status: "Returned",
          carrierDisplayName: "پست",
          trackingReference: "TRK-0001",
          itemCount: 2,
          lines: [{ orderLineId: "ol1", quantity: 2 }],
          returnedAt: "2026-11-09T10:00:00Z",
          damagedResolutions: [],
        },
        {
          shipmentId: "sh-other-source",
          status: "Returned",
          carrierDisplayName: "پست",
          trackingReference: "TRK-0002",
          itemCount: 1,
          lines: [{ orderLineId: "ol1", quantity: 1 }],
          returnedAt: "2026-11-08T10:00:00Z",
          damagedResolutions: [{
            damagedGoodsResolutionId: "dgr-other",
            orderLineId: "ol1",
            quantity: 1,
            outcome: "Replacement",
            status: "Reserved",
            occurrenceKey: key,
            replacementShipmentId: "sh-other-child",
          }],
        },
        {
          shipmentId: "sh-other-child",
          status: "Created",
          carrierDisplayName: "پست",
          trackingReference: null,
          itemCount: 1,
          lines: [{ orderLineId: "ol1", quantity: 1 }],
          shippingGroupId: "g1",
          damagedResolutionId: "dgr-other",
          resendOfShipmentId: "sh-other-source",
          isReplacement: true,
        },
      ],
    });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForDamaged(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement'] input"));
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(otherSourceCalls).length === 1);
    await flush();
    assert.equal(
      qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length,
      0,
      "another source's decision is a different operation and is never substituted",
    );
    assert.equal(planRequests(otherSourceCalls).length, 0);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }

  // 3) Ambiguity: one reviewed key answers for TWO different replacement parcels on the requested source.
  resetPostDispatchAttempts();
  const ambiguousCalls = installFetch((call) => {
    if (call.method === "GET") return operationsPage([shipmentAction("resolve_damaged_goods", "so1", PARCEL_SOURCE)]);
    const key = String(call.body.idempotencyKey ?? "");
    const decision = (id: string, child: string) => ({
      damagedGoodsResolutionId: id,
      orderLineId: "ol1",
      quantity: 1,
      outcome: "Replacement",
      status: "Reserved",
      occurrenceKey: key,
      replacementShipmentId: child,
    });
    return postResponse(200, {
      fulfillmentId: "so1",
      sellerOrderId: "so1",
      shipments: [
        {
          shipmentId: PARCEL_SOURCE,
          status: "Returned",
          carrierDisplayName: "پست",
          trackingReference: "TRK-0001",
          itemCount: 2,
          lines: [{ orderLineId: "ol1", quantity: 2 }],
          returnedAt: "2026-11-09T10:00:00Z",
          damagedResolutions: [decision("dgr-a", "sh-child-a"), decision("dgr-b", "sh-child-b")],
        },
        {
          shipmentId: "sh-child-a",
          status: "Created",
          carrierDisplayName: "پست",
          trackingReference: null,
          itemCount: 1,
          lines: [{ orderLineId: "ol1", quantity: 1 }],
          shippingGroupId: "g1",
          damagedResolutionId: "dgr-a",
          resendOfShipmentId: PARCEL_SOURCE,
          isReplacement: true,
        },
        {
          shipmentId: "sh-child-b",
          status: "Created",
          carrierDisplayName: "پست",
          trackingReference: null,
          itemCount: 1,
          lines: [{ orderLineId: "ol1", quantity: 1 }],
          shippingGroupId: "g1",
          damagedResolutionId: "dgr-b",
          resendOfShipmentId: PARCEL_SOURCE,
          isReplacement: true,
        },
      ],
    });
  });
  try {
    const mounted = await mount(
      createElement(AdminOrderItemsShippingPanel, { detail: returnedForDamaged(), checkoutId: CHECKOUT }),
    );
    await waitFor(() => qq(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`).length === 1);
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-damaged-action-${PARCEL_SOURCE}']`));
    await waitFor(() => qq(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement']").length === 1);
    await click(q(mounted.container, "[data-testid='admin-order-post-dispatch-damaged-outcome-replacement'] input"));
    await click(q(mounted.container, `[data-testid='admin-order-post-dispatch-submit-${PARCEL_SOURCE}']`));
    await waitFor(() => postRequests(ambiguousCalls).length === 1);
    await flush();
    assert.equal(
      qq(mounted.container, "[data-testid='admin-shipment-plan-modal']").length,
      0,
      "an ambiguous decision pair never auto-opens a calendar",
    );
    assert.equal(planRequests(ambiguousCalls).length, 0);
    await mounted.unmount();
  } finally {
    restoreFetch();
  }
});

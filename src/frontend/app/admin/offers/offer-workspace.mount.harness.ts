import { createElement } from "react";
import { mount, waitFor } from "../../../features/order-carrier-execution/test-dom-harness.ts";
import { OfferWorkspace } from "../../../lib/offer-workspace/offer-workspace.tsx";
import type { OfferWorkspaceAdapter, OfferWorkspaceDetail } from "../../../lib/offer-workspace/types.ts";
import { baseDetail } from "./offer-workspace.mount.fixtures.ts";
export interface Calls {
  commercial: number;
  price: number;
  inventory: number;
  fulfillment: number;
  created: number;
  createdId: string | null;
  cancelled: number;
}

export function editAdapter(over: Partial<OfferWorkspaceAdapter> = {}, detail = baseDetail()): {
  adapter: OfferWorkspaceAdapter;
  calls: Calls;
  current: () => OfferWorkspaceDetail;
} {
  const calls: Calls = { commercial: 0, price: 0, inventory: 0, fulfillment: 0, created: 0, createdId: null, cancelled: 0 };
  let current = detail;
  const adapter: OfferWorkspaceAdapter = {
    role: "admin",
    mode: "edit",
    offerId: detail.offerId,
    loadDetail: async () => ({ ok: true, detail: current }),
    searchProducts: async () => ({ rows: [], totalCount: 0, page: 1, pageSize: 10, hasMore: false }),
    loadProductVariants: async () => [],
    createDraft: async () => ({ ok: false, errorCode: "edit" }),
    saveCommercial: async (patch) => {
      calls.commercial += 1;
      current = { ...current, ...patchToDetail(patch) };
      return { ok: true, detail: current };
    },
    savePrice: async (input) => {
      calls.price += 1;
      current = { ...current, amount: input.amount, currency: input.currency };
      return { ok: true, detail: current };
    },
    saveInventory: async (input) => {
      calls.inventory += 1;
      current = {
        ...current,
        inventoryLocations: current.inventoryLocations.map((row) =>
          row.stockItemId === input.stockItemId
            ? { ...row, onHand: input.onHand, available: input.onHand - row.reserved }
            : row,
        ),
      };
      current = {
        ...current,
        onHand: current.inventoryLocations.reduce((sum, row) => sum + row.onHand, 0),
        availableUnits: current.inventoryLocations.reduce((sum, row) => sum + row.available, 0),
      };
      return { ok: true, detail: current };
    },
    saveFulfillment: async (input) => { calls.fulfillment += 1; current = { ...current, fulfillmentResponsibility: input.responsibility, fulfillmentShippingTypeId: input.shippingTypeId }; return { ok: true }; },
    loadShippingTypes: async () => [
      { shippingTypeId: "type-standard", code: "standard", label: "عادی", isActive: true },
      { shippingTypeId: "type-heavy", code: "heavy", label: "سنگین", isActive: false },
    ],
    onCreated: (offerId) => {
      calls.created += 1;
      calls.createdId = offerId;
    },
    onCancel: () => {
      calls.cancelled += 1;
    },
    ...over,
  };
  return { adapter, calls, current: () => current };
}

function patchToDetail(patch: {
  sellerSku: string | null;
  status?: string | null;
  returnPolicyChoice?: string | null;
  customReturnWindowDays?: number | null;
  minimumOrderQuantity?: number | null;
  maximumOrderQuantity?: number | null;
}): Partial<OfferWorkspaceDetail> {
  return {
    sellerSku: patch.sellerSku,
    ...(patch.status != null ? { status: patch.status } : {}),
    ...(patch.returnPolicyChoice != null ? { returnPolicyChoice: patch.returnPolicyChoice } : {}),
    ...(patch.customReturnWindowDays !== undefined
      ? { customReturnWindowDays: patch.customReturnWindowDays }
      : {}),
    ...(patch.minimumOrderQuantity !== undefined
      ? { minimumOrderQuantity: patch.minimumOrderQuantity }
      : {}),
    ...(patch.maximumOrderQuantity !== undefined
      ? { maximumOrderQuantity: patch.maximumOrderQuantity }
      : {}),
  };
}

export async function mountEdit(over: Partial<OfferWorkspaceAdapter> = {}, detail = baseDetail()) {
  const harness = editAdapter(over, detail);
  const tree = await mount(createElement(OfferWorkspace, { adapter: harness.adapter }));
  await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-workspace]")));
  return { ...harness, ...tree };
}

export function createAdapter(over: Partial<OfferWorkspaceAdapter> = {}): OfferWorkspaceAdapter {
  return {
    role: "admin",
    mode: "create",
    loadChannels: async () => ["Marketplace"],
    loadInventoryLocations: async () => [],
    searchSellers: async () => ({ rows: [{ sellerPartyId: "seller-1", displayName: "فروشنده" }], totalCount: 1, page: 1, pageSize: 10, hasMore: false }),
    searchProducts: async () => ({
      rows: [
        { productId: "p-1", title: "محصول چندتنوع", brandName: "برند", primaryMediaAssetId: null, publishedVariantCount: 2 },
        { productId: "p-2", title: "محصول تک‌تنوع", brandName: null, primaryMediaAssetId: null, publishedVariantCount: 1 },
        { productId: "p-3", title: "محصول بدون تنوع", brandName: null, primaryMediaAssetId: null, publishedVariantCount: 0 },
      ],
      totalCount: 3,
      page: 1,
      pageSize: 10,
      hasMore: false,
    }),
    loadProductVariants: async (productId) => productId === "p-1"
      ? [
          { catalogVariantId: "v-1a", productId: "p-1", productTitle: "محصول چندتنوع", displayLabel: "رنگ: آبی · سایز: ۳۲", axisLabels: [{ name: "رنگ", value: "آبی" }, { name: "سایز", value: "۳۲" }], catalogCode: "C-1A", status: "Published" },
          { catalogVariantId: "v-1b", productId: "p-1", productTitle: "محصول چندتنوع", displayLabel: "رنگ: مشکی · سایز: ۳۴", axisLabels: [{ name: "رنگ", value: "مشکی" }, { name: "سایز", value: "۳۴" }], catalogCode: "C-1B", status: "Published" },
        ]
      : productId === "p-2"
        ? [{ catalogVariantId: "v-2a", productId: "p-2", productTitle: "محصول تک‌تنوع", displayLabel: "ظرفیت: ۱ لیتر", axisLabels: [{ name: "ظرفیت", value: "۱ لیتر" }], catalogCode: "C-2A", status: "Published" }]
        : [],
    createDraft: async () => ({ ok: false, errorCode: "unused" }),
    saveCommercial: async () => ({ ok: false, errorCode: "create" }),
    savePrice: async () => ({ ok: false, errorCode: "create" }),
    saveInventory: async () => ({ ok: false, errorCode: "create" }),
    onCreated: () => undefined,
    onCancel: () => undefined,
    ...over,
  };
}

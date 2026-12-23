import type { PreviewLocalizedText } from "./preview-model-base.ts";
import { PREVIEW_STORE_CURRENCY } from "./preview-model-base.ts";
import type { PreviewConditionNode } from "./preview-model-conditions.ts";
import type { PreviewFacts, PreviewLineFacts } from "./preview-model-eval.ts";
import { previewEvaluateTree, previewFactsForLine } from "./preview-model-eval.ts";

/* ————————————————————— سبد نمونه و انتخاب‌گر خط ————————————————————— */

export type PreviewCartLine = {
  id: string;
  offerId: string;
  variantId: string;
  categoryId: string;
  brandId: string;
  sellerPartyId: string;
  unitPriceMinor: number;
  quantity: number;
  titles: PreviewLocalizedText;
};

export type PreviewCartFixture = {
  id: string;
  titles: PreviewLocalizedText;
  lines: PreviewCartLine[];
  shippingCostMinor: number;
  shippingMethod: string;
  paymentMethod: string;
  market: string;
  salesChannel: string;
  customerSegment: string;
  membershipTier: string;
  firstPurchase: boolean;
  lifetimeOrderCount: number;
  lifetimeSpendMinor: number;
  dayOfWeek: string;
  organizationPartyIds: readonly string[];
  couponCode: string | null;
};

export function previewLineTotal(line: PreviewCartLine): number {
  return Math.round(line.unitPriceMinor * line.quantity); // IRR fixture: integer minor units.
}

export function previewCartSubtotal(cart: PreviewCartFixture): number {
  return cart.lines.reduce((sum, line) => sum + previewLineTotal(line), 0);
}

export function previewCartFacts(cart: PreviewCartFixture, couponCode: string | null): PreviewFacts {
  const offers = [...new Set(cart.lines.map((line) => line.offerId))];
  const variants = [...new Set(cart.lines.map((line) => line.variantId))];
  const categories = [...new Set(cart.lines.map((line) => line.categoryId))];
  const brands = [...new Set(cart.lines.map((line) => line.brandId))];
  const sellers = [...new Set(cart.lines.map((line) => line.sellerPartyId))];
  const coupons = couponCode ? [couponCode.trim().toUpperCase()] : [];
  return {
    offerIds: offers,
    variantIds: variants,
    categoryIds: categories,
    brandIds: brands,
    sellerPartyIds: sellers,
    organizationPartyIds: cart.organizationPartyIds,
    couponCodes: coupons,
    market: cart.market,
    salesChannel: cart.salesChannel,
    currency: PREVIEW_STORE_CURRENCY,
    customerSegment: cart.customerSegment,
    membershipTier: cart.membershipTier,
    firstPurchase: cart.firstPurchase,
    lifetimeOrderCount: cart.lifetimeOrderCount,
    lifetimeSpendMinor: cart.lifetimeSpendMinor,
    cartSubtotalMinor: previewCartSubtotal(cart),
    itemCount: cart.lines.length,
    quantity: cart.lines.reduce((sum, line) => sum + line.quantity, 0),
    shippingMethod: cart.shippingMethod,
    paymentMethod: cart.paymentMethod,
    dayOfWeek: cart.dayOfWeek,
    lines: cart.lines.map(previewLineFactsOf),
  };
}

export type PreviewSelectionMode = "all" | "include" | "exclude";

/**
 * انتخاب خط: یا همه، یا فهرست مستقیم، یا فیلتر شرطی، یا استثنا از یک مبنا.
 * `excludeIds` روی هر مبنا اعمال می‌شود و مقدم بر آن است (حذف همیشه می‌برد).
 */
export type PreviewLineSelector =
  | { kind: "all"; excludeIds?: string[] }
  | { kind: "offer"; ids: string[]; excludeIds?: string[] }
  | { kind: "category"; ids: string[]; excludeIds?: string[] }
  | { kind: "brand"; ids: string[]; excludeIds?: string[] }
  | { kind: "seller"; ids: string[]; excludeIds?: string[] }
  | { kind: "condition"; tree: PreviewConditionNode; excludeIds?: string[] };

export function previewSelectLines(
  selector: PreviewLineSelector,
  lines: readonly PreviewCartLine[],
  facts?: PreviewFacts,
): PreviewCartLine[] {
  const excluded = new Set((selector.excludeIds ?? []).map((id) => id.trim()).filter(Boolean));
  const base = lines.filter((line) => !excluded.has(line.offerId) && !excluded.has(line.variantId));
  if (selector.kind === "all") return base;
  if (selector.kind === "condition") {
    return base.filter((line) => {
      const lineFacts = previewFactsForLine(facts ?? previewNeutralFacts(), previewLineFactsOf(line));
      return previewEvaluateTree(selector.tree, lineFacts).truth === "true";
    });
  }
  const ids = selector.ids.map((id) => id.trim()).filter(Boolean);
  if (ids.length === 0) return [];
  return base.filter((line) => {
    if (selector.kind === "offer") return ids.includes(line.offerId);
    if (selector.kind === "category") return ids.includes(line.categoryId);
    if (selector.kind === "brand") return ids.includes(line.brandId);
    return ids.includes(line.sellerPartyId);
  });
}

/** نمای سطری یک خط سبد. */
const CART_PRODUCT_BY_OFFER: Readonly<Record<string, string>> = {
  "offer-1": "sample-product-shoe", "offer-2": "sample-product-conditioner", "offer-3": "sample-product-shampoo",
  "offer-4": "sample-product-soap", "offer-5": "sample-product-soap",
};

export function previewCartLineProductId(offerId: string): string {
  return CART_PRODUCT_BY_OFFER[offerId] ?? "product-" + offerId;
}

export function previewLineFactsOf(line: PreviewCartLine): PreviewLineFacts {
  return {
    offerId: line.offerId,
    productId: previewCartLineProductId(line.offerId),
    variantId: line.variantId,
    categoryId: line.categoryId,
    brandId: line.brandId,
    sellerPartyId: line.sellerPartyId,
    quantity: line.quantity,
    lineSubtotalMinor: previewLineTotal(line),
  };
}

/** واقعیت‌های خنثی برای ارزیابی مستقل یک خط؛ هیچ مقدار کسب‌وکاری فرض نمی‌شود. */
export function previewNeutralFacts(): PreviewFacts {
  return {
    offerIds: [],
    variantIds: [],
    categoryIds: [],
    brandIds: [],
    sellerPartyIds: [],
    market: "",
    salesChannel: "",
    currency: "IRR",
    customerSegment: "",
    membershipTier: "",
    organizationPartyIds: [],
    firstPurchase: false,
    lifetimeOrderCount: 0,
    lifetimeSpendMinor: 0,
    cartSubtotalMinor: 0,
    itemCount: 0,
    quantity: 0,
    shippingMethod: "",
    paymentMethod: "",
    dayOfWeek: "",
    couponCodes: [],
  };
}

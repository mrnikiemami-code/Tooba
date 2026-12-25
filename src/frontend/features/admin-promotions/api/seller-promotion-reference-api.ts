/**
 * Seller-lane reference transport for promotion authoring. Every read goes through an
 * authenticated seller route; seller identity and scope stay on the Host and no admin-only
 * reference route is ever called from this lane.
 */
import type { AdminOfferCurrencyOption } from "../../../app/admin/offers/admin-offer-api";
import { parseOfferCurrencies } from "../../../lib/offer-workspace/currency-contract.ts";
import {
  PROMOTION_REFERENCE_PAGE_SIZE, mapPromotionReferencePage,
  type PromotionOfferPurpose,
  type PromotionPagedReferenceKind,
  type PromotionReferenceOfferMeta,
  type PromotionReferencePage,
  type PromotionReferenceRequest,
  type PromotionReferenceRow,
} from "./condition-reference-api.ts";

const text = (value: unknown): string | undefined =>
  typeof value === "string" && value.trim() ? value.trim() : undefined;
const flag = (value: unknown): boolean | undefined => (typeof value === "boolean" ? value : undefined);
const prop = (row: Record<string, unknown>, camel: string, pascal: string): unknown => row[camel] ?? row[pascal];

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error("reference-unavailable");
  return value as Record<string, unknown>;
}

function offerLabel(parts: {
  productTitle?: string; variantLabel?: string; sellerLabel?: string; sellerSku?: string;
}): string {
  return [parts.productTitle, parts.variantLabel, parts.sellerLabel, parts.sellerSku]
    .filter((part): part is string => Boolean(part)).join(" · ");
}

function offerRow(id: string, fields: {
  productTitle?: string; variantLabel?: string; sellerLabel?: string; sellerSku?: string;
  status?: string; amount: unknown; currency?: string; sellerId: string;
  giftCapable?: boolean; saleCapable?: boolean; quantityMetadataAvailable?: boolean;
  quantityPrecision?: unknown; quantityStep?: unknown; giftAvailableQuantity?: unknown;
}): PromotionReferenceRow {
  const label = offerLabel(fields);
  const meta: PromotionReferenceOfferMeta = {};
  if (fields.productTitle) meta.productTitle = fields.productTitle;
  if (fields.variantLabel) meta.variantLabel = fields.variantLabel;
  if (fields.sellerLabel) meta.sellerLabel = fields.sellerLabel;
  if (fields.sellerSku) meta.sellerSku = fields.sellerSku;
  if (fields.status) meta.status = fields.status;
  if (fields.giftCapable !== undefined) meta.giftCapable = fields.giftCapable;
  if (fields.saleCapable !== undefined) meta.saleCapable = fields.saleCapable;
  if (typeof fields.giftAvailableQuantity === "number" && Number.isFinite(fields.giftAvailableQuantity) && fields.giftAvailableQuantity >= 0)
    meta.giftAvailableQuantity = fields.giftAvailableQuantity;
  if (fields.quantityMetadataAvailable === true && typeof fields.quantityPrecision === "number"
      && Number.isSafeInteger(fields.quantityPrecision) && fields.quantityPrecision >= 0 && fields.quantityPrecision <= 6
      && (fields.quantityStep == null || (typeof fields.quantityStep === "number" && Number.isFinite(fields.quantityStep) && fields.quantityStep > 0))) {
    meta.quantityPrecision = fields.quantityPrecision;
    meta.quantityStep = typeof fields.quantityStep === "number" ? fields.quantityStep : null;
  }
  const amount = typeof fields.amount === "number" && Number.isFinite(fields.amount) ? fields.amount : null;
  return {
    id, label, source: label ? "reference" : "unavailable",
    price: { amount, currency: fields.currency ?? "", sellerId: fields.sellerId },
    offer: meta,
  };
}

function unavailableRows(ids: readonly string[]): PromotionReferencePage {
  return { rows: ids.map(id => ({ id, label: "", source: "unavailable" as const })), total: ids.length, source: "reference" };
}

function emptyPage(): PromotionReferencePage {
  return { rows: [], total: 0, source: "reference" };
}

async function loadSellerOfferPage(search: string, page: number, purpose: PromotionOfferPurpose,
  request: PromotionReferenceRequest, sellerId?: string): Promise<PromotionReferencePage> {
  const response = await request("/v1/seller/offers/query", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      page,
      pageSize: PROMOTION_REFERENCE_PAGE_SIZE,
      search: search.trim() || undefined,
      sort: [],
      filters: [{ field: "capability", operator: "equals", value: purpose }],
    }),
    cache: "no-store",
  });
  if (!response.ok) throw new Error("reference-unavailable");
  const payload = record(await response.json());
  if (!Array.isArray(payload.items) || payload.items.length > PROMOTION_REFERENCE_PAGE_SIZE
      || typeof payload.totalCount !== "number" || !Number.isSafeInteger(payload.totalCount)
      || payload.totalCount < payload.items.length) throw new Error("reference-unavailable");
  const rows = payload.items.map(raw => {
    const item = record(raw);
    const id = text(prop(item, "offerId", "OfferId"));
    const owner = text(prop(item, "sellerPartyId", "SellerPartyId"));
    if (!id || !owner || (sellerId && owner.toLowerCase() !== sellerId.trim().toLowerCase())) throw new Error("reference-unavailable");
    return offerRow(id, {
      productTitle: text(prop(item, "productTitle", "ProductTitle")),
      variantLabel: text(prop(item, "variantLabel", "VariantLabel")),
      sellerLabel: text(prop(item, "sellerDisplayName", "SellerDisplayName")),
      sellerSku: text(prop(item, "sellerSku", "SellerSku")),
      status: text(prop(item, "status", "Status")),
      amount: prop(item, "amount", "Amount"),
      currency: text(prop(item, "currency", "Currency")),
      sellerId: owner,
      giftCapable: flag(prop(item, "giftCapable", "GiftCapable")),
      saleCapable: flag(prop(item, "saleCapable", "SaleCapable")),
      quantityMetadataAvailable: flag(prop(item, "unitQuantityMetadataAvailable", "UnitQuantityMetadataAvailable")),
      quantityPrecision: prop(item, "unitQuantityDecimalPlaces", "UnitQuantityDecimalPlaces"),
      quantityStep: prop(item, "unitQuantityStep", "UnitQuantityStep"),
      giftAvailableQuantity: prop(item, "giftAvailableQuantity", "GiftAvailableQuantity"),
    });
  });
  if (new Set(rows.map(row => row.id.toLowerCase())).size !== rows.length) throw new Error("reference-unavailable");
  return { rows, total: payload.totalCount, source: "reference" };
}

async function loadSellerOfferById(ids: readonly string[], request: PromotionReferenceRequest,
  sellerId?: string): Promise<PromotionReferencePage> {
  const rows: PromotionReferenceRow[] = [];
  for (const id of ids) {
    const response = await request("/v1/seller/offers/" + encodeURIComponent(id), { cache: "no-store" });
    if (response.status === 401 || response.status === 403 || response.status === 404) {
      rows.push({ id, label: "", source: "unavailable" });
      continue;
    }
    if (!response.ok) throw new Error("reference-unavailable");
    const item = record(await response.json());
    const offerId = text(prop(item, "offerId", "OfferId"));
    const owner = text(prop(item, "sellerPartyId", "SellerPartyId"));
    if (!offerId || offerId.toLowerCase() !== id.toLowerCase() || !owner
        || (sellerId && owner.toLowerCase() !== sellerId.trim().toLowerCase())) throw new Error("reference-unavailable");
    rows.push(offerRow(offerId, {
      productTitle: text(prop(item, "productTitle", "ProductTitle")),
      variantLabel: text(prop(item, "variantLabel", "VariantLabel")),
      sellerLabel: text(prop(item, "sellerDisplayName", "SellerDisplayName")),
      sellerSku: text(prop(item, "sellerSku", "SellerSku")),
      status: text(prop(item, "status", "Status")),
      amount: prop(item, "amount", "Amount"),
      currency: text(prop(item, "currency", "Currency")),
      sellerId: owner,
      giftCapable: flag(prop(item, "giftCapable", "GiftCapable")),
      saleCapable: flag(prop(item, "saleCapable", "SaleCapable")),
      quantityMetadataAvailable: flag(prop(item, "unitQuantityMetadataAvailable", "UnitQuantityMetadataAvailable")),
      quantityPrecision: prop(item, "unitQuantityDecimalPlaces", "UnitQuantityDecimalPlaces"),
      quantityStep: prop(item, "unitQuantityStep", "UnitQuantityStep"),
      giftAvailableQuantity: prop(item, "giftAvailableQuantity", "GiftAvailableQuantity"),
    }));
  }
  return { rows, total: rows.length, source: "reference" };
}

async function loadSellerProductPage(search: string, page: number, request: PromotionReferenceRequest,
  locale: string): Promise<PromotionReferencePage> {
  const params = new URLSearchParams({ page: String(page), pageSize: String(PROMOTION_REFERENCE_PAGE_SIZE), locale });
  if (search.trim()) params.set("search", search.trim());
  const response = await request("/v1/seller/catalog-products?" + params, { cache: "no-store" });
  if (!response.ok) throw new Error("reference-unavailable");
  const payload = record(await response.json());
  if (!Array.isArray(payload.items) || payload.items.length > PROMOTION_REFERENCE_PAGE_SIZE
      || typeof payload.totalCount !== "number" || !Number.isSafeInteger(payload.totalCount)
      || payload.totalCount < payload.items.length) throw new Error("reference-unavailable");
  const rows = payload.items.map(raw => {
    const item = record(raw);
    const id = text(prop(item, "productId", "ProductId"));
    const title = text(prop(item, "title", "Title"));
    if (!id || !title) throw new Error("reference-unavailable");
    return { id, label: title, source: "reference" as const };
  });
  if (new Set(rows.map(row => row.id)).size !== rows.length) throw new Error("reference-unavailable");
  return { rows, total: payload.totalCount, source: "reference" };
}

async function loadSellerVariantPage(search: string, page: number,
  request: PromotionReferenceRequest): Promise<PromotionReferencePage> {
  const params = new URLSearchParams({ page: String(page), pageSize: String(PROMOTION_REFERENCE_PAGE_SIZE) });
  if (search.trim()) params.set("search", search.trim());
  const response = await request("/v1/seller/catalog-variants?" + params, { cache: "no-store" });
  if (!response.ok) throw new Error("reference-unavailable");
  const payload = record(await response.json());
  if (!Array.isArray(payload.items) || payload.items.length > PROMOTION_REFERENCE_PAGE_SIZE
      || typeof payload.totalCount !== "number" || !Number.isSafeInteger(payload.totalCount)
      || payload.totalCount < payload.items.length) throw new Error("reference-unavailable");
  const rows = payload.items.map(raw => {
    const item = record(raw);
    const id = text(prop(item, "catalogVariantId", "CatalogVariantId"));
    const label = [text(prop(item, "productTitle", "ProductTitle")), text(prop(item, "catalogCode", "CatalogCode"))]
      .filter(Boolean).join(" · ");
    if (!id || !label) throw new Error("reference-unavailable");
    return { id, label, source: "reference" as const };
  });
  if (new Set(rows.map(row => row.id)).size !== rows.length) throw new Error("reference-unavailable");
  return { rows, total: payload.totalCount, source: "reference" };
}

async function loadSellerSelfPage(sellerId: string | undefined, search: string, page: number,
  ids: readonly string[] | undefined, request: PromotionReferenceRequest): Promise<PromotionReferencePage> {
  const own = text(sellerId)?.toLowerCase();
  if (!own) return ids ? unavailableRows(ids) : emptyPage();
  let name: string | undefined;
  try {
    const response = await request("/v1/seller/dashboard", { cache: "no-store" });
    if (response.ok) {
      const data = record(await response.json());
      name = text(prop(data, "sellerDisplayName", "SellerDisplayName"));
    }
  } catch {
    name = undefined;
  }
  const selfRow: PromotionReferenceRow = name
    ? { id: own, label: name, source: "reference" }
    : { id: own, label: "", source: "unavailable" };
  if (ids) {
    return {
      rows: ids.map(id => (id.toLowerCase() === own ? { ...selfRow, id } : { id, label: "", source: "unavailable" as const })),
      total: ids.length, source: "reference",
    };
  }
  if (!name || page !== 1) return emptyPage();
  const matches = search.trim() ? name.toLocaleLowerCase().includes(search.trim().toLocaleLowerCase()) : true;
  return matches ? { rows: [selfRow], total: 1, source: "reference" } : emptyPage();
}

export type SellerReferenceOptions = { sellerId?: string; locale?: string };

/** Bounded seller-lane reference read; bounded kinds read their owning seller API, admin-only kinds fail closed. */
export async function loadSellerReferencePage(kind: PromotionPagedReferenceKind, search: string, page: number,
  ids: readonly string[] | undefined, purpose: PromotionOfferPurpose = "gift",
  request: PromotionReferenceRequest, options: SellerReferenceOptions = {}): Promise<PromotionReferencePage> {
  if (!Number.isSafeInteger(page) || page < 1 || page > 100000 || search.trim().length > 200
      || (purpose !== "gift" && purpose !== "sale")
      || (ids && (ids.length < 1 || ids.length > PROMOTION_REFERENCE_PAGE_SIZE || page !== 1
          || search.trim() || new Set(ids).size !== ids.length || ids.some(id => !id.trim())))) {
    throw new Error("reference-unavailable");
  }
  if (kind === "offer") {
    return ids
      ? loadSellerOfferById(ids, request, options.sellerId)
      : loadSellerOfferPage(search, page, purpose, request, options.sellerId);
  }
  if (kind === "product") {
    return ids ? unavailableRows(ids) : loadSellerProductPage(search, page, request, options.locale ?? "fa-IR");
  }
  if (kind === "variant") {
    return ids ? unavailableRows(ids) : loadSellerVariantPage(search, page, request);
  }
  if (kind === "seller") return loadSellerSelfPage(options.sellerId, search, page, ids, request);
  if (kind === "bundle") {
    const params = new URLSearchParams({ page: String(page), pageSize: String(PROMOTION_REFERENCE_PAGE_SIZE) });
    if (search.trim()) params.set("search", search.trim());
    ids?.forEach(id => params.append("includeId", id));
    const response = await request("/v1/seller/catalog/bundles/references?" + params, { cache: "no-store" });
    if (!response.ok) throw new Error("reference-unavailable");
    const result = mapPromotionReferencePage(await response.json());
    if (result.rows.some(row => !row.bundle?.sellerPartyId || (options.sellerId
      && row.bundle.sellerPartyId.toLowerCase() !== options.sellerId.toLowerCase())
      || (ids && !ids.some(id => id.toLowerCase() === row.id.toLowerCase())))) throw new Error("reference-unavailable");
    return result;
  }
  // Brand, category and market references have no seller surface; fail closed without admin calls.
  return ids ? unavailableRows(ids) : emptyPage();
}

export async function loadSellerOfferCurrencies(request: PromotionReferenceRequest): Promise<AdminOfferCurrencyOption[]> {
  const response = await request("/v1/seller/offers/currencies", { cache: "no-store" });
  if (!response.ok) throw new Error("reference-unavailable");
  return parseOfferCurrencies(await response.json());
}

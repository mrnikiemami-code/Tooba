/** Typed, read-only reference transport for promotion authoring; data ownership stays in Catalog/Party/Offer. */
import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";

export const PROMOTION_REFERENCE_PAGE_SIZE = 20;
export type PromotionPagedReferenceKind = "seller" | "brand" | "category" | "product" | "variant" | "market" | "offer" | "bundle";
export type PromotionReferencePrice = { amount: number | null; currency: string; sellerId: string };
export type PromotionReferenceOfferMeta = { productTitle?: string; variantLabel?: string; sellerLabel?: string };
export type PromotionReferenceBundleMeta = {
  bundleRevision?: number;
  compositionMode?: string;
  sellerPartyId?: string;
  currency?: string;
};
export type PromotionReferenceRow = {
  id: string;
  label: string;
  source: "reference" | "unavailable";
  /** Offer-owned price snapshot; never inferred by the promotion preview. */
  price?: PromotionReferencePrice;
  offer?: PromotionReferenceOfferMeta;
  bundle?: PromotionReferenceBundleMeta;
};
export type PromotionReferencePage = { rows: PromotionReferenceRow[]; total: number; source: "reference" };

const optionalText = (value: unknown): string | undefined =>
  typeof value === "string" && value.trim() ? value.trim() : undefined;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error("reference-unavailable");
  return value as Record<string, unknown>;
}

export function mapPromotionReferencePage(payload: unknown, offer = false): PromotionReferencePage {
  const obj = record(payload);
  if (!Array.isArray(obj.items) || obj.items.length > PROMOTION_REFERENCE_PAGE_SIZE
      || typeof obj.totalCount !== "number" || !Number.isSafeInteger(obj.totalCount)
      || obj.totalCount < obj.items.length) throw new Error("reference-unavailable");
  const rows = obj.items.map(raw => {
    const row = record(raw), id = offer ? row.offerId : row.id;
    const label = offer
      ? [row.productTitle, row.variantLabel, row.sellerDisplayName, row.sellerSku]
          .filter(x => typeof x === "string" && x.trim()).join(" · ")
      : row.label;
    if (typeof id !== "string" || !id.trim() || typeof label !== "string") throw new Error("reference-unavailable");
    if (!offer) {
      const bundle: PromotionReferenceBundleMeta = {};
      if (typeof row.bundleRevision === "number" && Number.isSafeInteger(row.bundleRevision) && row.bundleRevision >= 1) bundle.bundleRevision = row.bundleRevision;
      const compositionMode = optionalText(row.compositionMode);
      if (compositionMode) bundle.compositionMode = compositionMode;
      const sellerPartyId = optionalText(row.sellerPartyId);
      if (sellerPartyId) bundle.sellerPartyId = sellerPartyId;
      const currency = optionalText(row.currency);
      if (currency && /^[A-Z]{3}$/.test(currency)) bundle.currency = currency;
      return {
        id, label: label.trim(), source: label.trim() ? "reference" as const : "unavailable" as const,
        ...(Object.keys(bundle).length > 0 ? { bundle } : {}),
      };
    }
    const amount = typeof row.amount === "number" && Number.isFinite(row.amount) ? row.amount : null;
    const currency = typeof row.currency === "string" ? row.currency.trim() : "";
    const sellerId = typeof row.sellerPartyId === "string" ? row.sellerPartyId.trim() : "";
    const offerMeta: PromotionReferenceOfferMeta = {};
    const productTitle = optionalText(row.productTitle), variantLabel = optionalText(row.variantLabel), sellerLabel = optionalText(row.sellerDisplayName);
    if (productTitle) offerMeta.productTitle = productTitle;
    if (variantLabel) offerMeta.variantLabel = variantLabel;
    if (sellerLabel) offerMeta.sellerLabel = sellerLabel;
    return {
      id, label: label.trim(), source: label.trim() ? "reference" as const : "unavailable" as const,
      price: { amount, currency, sellerId }, offer: offerMeta,
    };
  });
  if (new Set(rows.map(row => row.id)).size !== rows.length) throw new Error("reference-unavailable");
  return { rows, total: obj.totalCount, source: "reference" };
}

/** Offer exact-ID reread only; Offer search uses its existing public grid contract. */
export async function loadPromotionReferencePage(kind: PromotionPagedReferenceKind, search: string, page: number,
    ids?: readonly string[]): Promise<PromotionReferencePage> {
  if (!Number.isSafeInteger(page) || page < 1 || page > 100000 || search.trim().length > 200
      || (ids && (ids.length < 1 || ids.length > PROMOTION_REFERENCE_PAGE_SIZE || page !== 1
          || search.trim() || new Set(ids).size !== ids.length || ids.some(id => !id.trim())))
      || (kind === "offer" && !ids)) throw new Error("reference-unavailable");
  const path = kind === "seller" ? "/v1/admin/sellers/references"
    : kind === "market" ? "/v1/admin/offers/market-references"
    : kind === "offer" ? "/v1/admin/offers/references"
    : kind === "bundle" ? "/v1/admin/catalog/bundles/references"
    : "/v1/admin/catalog/references/" + kind;
  const params = kind === "offer" ? new URLSearchParams()
    : new URLSearchParams({ page: String(page), pageSize: String(PROMOTION_REFERENCE_PAGE_SIZE) });
  if (search.trim()) params.set("search", search.trim());
  ids?.forEach(id => params.append(kind === "market" ? "includeCode" : "includeId", id));
  const actor = typeof window === "undefined" ? "" : window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "";
  const response = await fetch(path + "?" + params, {
    headers: adminRequestHeaders({ [ADMIN_DEV_ACTOR_HEADER]: actor }), cache: "no-store"
  });
  if (!response.ok) throw new Error(kind === "market" && response.status === 409 ? "market-reference-unavailable" : "reference-unavailable");
  return mapPromotionReferencePage(await response.json(), kind === "offer");
}

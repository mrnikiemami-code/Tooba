/** Typed, read-only reference transport for promotion authoring; data ownership stays in Catalog/Party/Offer. */
import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";

export const PROMOTION_REFERENCE_PAGE_SIZE = 20;
export type PromotionPagedReferenceKind = "seller" | "brand" | "category" | "product" | "variant" | "market" | "offer";
export type PromotionReferenceRow = { id: string; label: string; source: "reference" | "unavailable" };
export type PromotionReferencePage = { rows: PromotionReferenceRow[]; total: number; source: "reference" };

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
    return { id, label: label.trim(), source: label.trim() ? "reference" as const : "unavailable" as const };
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

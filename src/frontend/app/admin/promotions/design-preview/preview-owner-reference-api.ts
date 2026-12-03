/** Route-local read adapters; no new endpoint, persistence or commerce authority. */
import { queryAdminOffersGrid, loadAdminCatalogVariants, searchAdminCatalogProducts, loadAdminOfferCurrencies } from "../../offers/admin-offer-api";
import { queryAdminSellersGrid } from "../../../../features/admin-sellers";
import { loadPaymentMethods } from "../../../../features/admin-payment-methods";
import { previewFieldOptions } from "./preview-fixtures.ts";
import { previewOptionLabel } from "./preview-i18n.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";
import type { OwnerRef, ReferenceKind } from "./preview-owner-conditions.ts";

export const REFERENCE_PAGE_SIZE = 20;
export type ReferencePage = { rows: OwnerRef[]; total: number; source: "reference" | "sample" };
const ref = (id: string, label: string): OwnerRef => ({ id, label, source: "reference" });
const localPage = (rows: OwnerRef[], query: string, page: number, source: ReferencePage["source"]): ReferencePage => {
  const matches = rows.filter(row => row.label.toLocaleLowerCase().includes(query.toLocaleLowerCase()));
  return { rows: matches.slice((page - 1) * REFERENCE_PAGE_SIZE, page * REFERENCE_PAGE_SIZE), total: matches.length, source };
};
const sampleFields: Partial<Record<ReferenceKind, PreviewFactField>> = {
  brand: "brandId", category: "categoryId", market: "market", shipping: "shippingMethod", weekday: "dayOfWeek",
};

export async function queryOwnerReferences(kind: ReferenceKind, query: string, page: number, locale: "fa" | "en", languageId?: string): Promise<ReferencePage> {
  const fa = locale === "fa";
  const grid = { page, pageSize: REFERENCE_PAGE_SIZE, search: query, sorts: [], filters: {} };
  if (kind === "offer") {
    const result = await queryAdminOffersGrid(grid);
    if (result.source !== "host") throw new Error("reference-unavailable");
    return { rows: result.page.rows.map(row => ref(row.offerId, [row.productTitle, row.variantLabel, row.sellerDisplayName, row.sellerSku].filter(Boolean).join(" · "))), total: result.page.total, source: "reference" };
  }
  if (kind === "seller") {
    const result = await queryAdminSellersGrid(grid);
    if (result.source !== "host") throw new Error("reference-unavailable");
    return { rows: result.page.rows.map(row => ref(row.sellerPartyId, row.displayName)), total: result.page.total, source: "reference" };
  }
  if (kind === "variant") {
    const result = await loadAdminCatalogVariants(query, page, REFERENCE_PAGE_SIZE);
    if (result.source !== "host") throw new Error("reference-unavailable");
    return { rows: result.rows.map(row => ref(row.catalogVariantId, [row.productTitle, row.catalogCode].filter(Boolean).join(" · "))), total: result.totalCount, source: "reference" };
  }
  if (kind === "product") {
    const result = await searchAdminCatalogProducts(query, page, REFERENCE_PAGE_SIZE, fa ? "fa-IR" : "en-US");
    // Current owner client conflates HTTP failure with empty response; do not
    // claim verified error/empty separation until its contract is improved.
    return { rows: result.rows.map(row => ref(row.productId, [row.title, row.brandName].filter(Boolean).join(" · "))), total: result.totalCount, source: "reference" };
  }
  if (kind === "currency") {
    const rows = await loadAdminOfferCurrencies();
    if (!rows.length) throw new Error("reference-unavailable");
    return localPage(rows.map(row => ref(row.code, (fa ? row.nativeName : row.englishName) + " · " + row.code)), query, page, "reference");
  }
  if (kind === "payment") {
    const result = await loadPaymentMethods(false);
    if (!result.ok) throw new Error("reference-unavailable");
    return localPage(result.data.filter(row => row.isActive).map(row => ref(row.id, (row.translations.find(t => t.languageId === languageId)?.name ?? row.name) + " · " + row.code)), query, page, "reference");
  }
  const field = sampleFields[kind];
  if (!field) throw new Error("reference-unavailable");
  const source = kind === "weekday" ? "reference" : "sample";
  const options = previewFieldOptions(field);
  const ordered = kind === "weekday" && !fa ? [...options.slice(2), ...options.slice(0, 2)] : options;
  return localPage(ordered.map(row => ({ id: row.id, label: previewOptionLabel(row.labels, locale), source })), query, page, source);
}

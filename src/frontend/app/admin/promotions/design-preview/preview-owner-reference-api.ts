/** Route-local read adapters; no new endpoint, persistence or commerce authority. */
import { queryAdminOffersGrid, loadAdminCatalogVariants, searchAdminCatalogProducts, loadAdminOfferCurrencies } from "../../offers/admin-offer-api";
import { loadOneLevelCatalog } from "../../shipping-services/flat-method-catalog-api.ts";
import { listAdminBrandOptions } from "../../host-client";
import { fetchCategoryTree } from "../../catalog-category-api";
import { getProductVariantEditorState } from "../../catalog-attribute-api";
import { queryAdminSellersGrid } from "../../../../features/admin-sellers";
import { loadPaymentMethods } from "../../../../features/admin-payment-methods";
import { previewFieldOptions } from "./preview-fixtures.ts";
import { previewOptionLabel } from "./preview-i18n.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";
import type { OwnerRef, ReferenceKind } from "./preview-owner-conditions.ts";

export const REFERENCE_PAGE_SIZE = 20;
export type ReferencePage = { rows: OwnerRef[]; total: number; source: "reference" | "sample"; needsSearch?: boolean; refineSearch?: boolean };
const ref = (id: string, label: string): OwnerRef => ({ id, label, source: "reference" });
const localPage = (rows: OwnerRef[], query: string, page: number, source: ReferencePage["source"]): ReferencePage => {
  const matches = rows.filter(row => row.label.toLocaleLowerCase().includes(query.toLocaleLowerCase()));
  return { rows: matches.slice((page - 1) * REFERENCE_PAGE_SIZE, page * REFERENCE_PAGE_SIZE), total: matches.length, source };
};
const sampleFields: Partial<Record<ReferenceKind, PreviewFactField>> = {
  market: "market", weekday: "dayOfWeek",
};

export async function queryOwnerReferences(kind: ReferenceKind, query: string, page: number, locale: "fa" | "en", languageId?: string, sellerId?: string): Promise<ReferencePage> {
  const fa = locale === "fa";
  const grid = { page, pageSize: REFERENCE_PAGE_SIZE, search: query, sorts: [], filters: {} };
  // sellerId identifies the separate condition scope; reference listing does not prove that seller's entitlement.
  void sellerId;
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
    const result = await searchAdminCatalogProducts(query, page, REFERENCE_PAGE_SIZE, fa ? "fa-IR" : "en-US", true);
    return { rows: result.rows.map(row => ref(row.productId, [row.title, row.brandName].filter(Boolean).join(" · "))), total: result.totalCount, source: "reference" };
  }
  if (kind === "brand" || kind === "category") {
    // The existing search endpoints do not expose a page/total contract.
    // Never preload the whole taxonomy; ask for a narrower server search when necessary.
    if (!query.trim()) return { rows: [], total: 0, source: "reference", needsSearch: true };
    let rows: OwnerRef[];
    if (kind === "brand") {
      const result = await listAdminBrandOptions(query);
      if (!result.ok) throw new Error("reference-unavailable");
      rows = result.items.filter(row => row.brandId && row.name).map(row => ref(row.brandId, row.name));
    } else {
      const result = await fetchCategoryTree(fa ? "fa-IR" : "en-US", query);
      if (result.state !== "ok") throw new Error("reference-unavailable");
      rows = result.data.map(row => ref(row.id, row.name));
    }
    if (rows.length > REFERENCE_PAGE_SIZE) return { rows: [], total: rows.length, source: "reference", refineSearch: true };
    return { rows, total: rows.length, source: "reference" };
  }
  if (kind === "shipping") {
    // Canonical one-level service reference, not Offer fulfillment eligibility
    // (the latter requires responsibility AND a shipping type). Scope is an
    // independent condition; the future engine must resolve actual method facts.
    const result=await loadOneLevelCatalog();
    if(result.state!=="ok") throw new Error("reference-unavailable");
    const activeLanguage=languageId??result.data.activeLanguageId;
    return localPage(result.data.methods.filter(row=>row.isActive).flatMap(row=>{
      const name=row.translations.find(t=>t.languageId===activeLanguage)?.name;
      return name ? [ref(row.methodCode,name+" · "+row.methodCode)] : [];
    }),query,page,"reference");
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

/** A source product is only used to browse canonical axis definitions/options, not as a hidden predicate. */
export async function loadOwnerVariantAxes(productId:string, locale:"fa"|"en") {
  const result=await getProductVariantEditorState(productId,locale==="fa"?"fa-IR":"en-US");
  if(result.state!=="ok") throw new Error("reference-unavailable");
  return result.data.axes.map(axis=>({
    definition:ref(axis.definitionId,axis.localizedName),
    options:axis.options.filter(option=>option.isActive).map(option=>ref(option.optionId,option.localizedLabel+" · "+option.code)),
  }));
}

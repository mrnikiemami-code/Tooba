/** Route-local typed read adapters; authority and paging remain in owning modules. */
import { promotionCurrencyReferenceLabel, promotionWeekdayReferences } from "../../../lib/i18n/promotion-resource-resolver.ts";
import { queryAdminOffersGrid, loadAdminOfferCurrencies } from "../../../app/admin/offers/admin-offer-api";
import { loadOneLevelCatalog } from "../../../app/admin/shipping-services/flat-method-catalog-api.ts";
import { loadPromotionReferencePage, PROMOTION_REFERENCE_PAGE_SIZE } from "../index.ts";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";
import { loadSellerOfferCurrencies, loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import { getProductVariantEditorState } from "../../../app/admin/catalog-attribute-api";
import { loadPaymentMethods } from "../../admin-payment-methods";
import type { OwnerRef, ReferenceKind } from "./preview-owner-conditions.ts";

export const REFERENCE_PAGE_SIZE = PROMOTION_REFERENCE_PAGE_SIZE;
export type ReferencePage = { rows: OwnerRef[]; total: number; source: "reference" | "sample"; refineSearch?: boolean };
const ref = (id: string, label: string, extra?: Pick<OwnerRef, "price" | "offer">): OwnerRef => ({ id, label, source: "reference", ...extra });
const localPage = (rows: OwnerRef[], query: string, page: number, source: ReferencePage["source"]): ReferencePage => {
  const matches = rows.filter(row => row.label.toLocaleLowerCase().includes(query.toLocaleLowerCase()));
  return { rows: matches.slice((page - 1) * REFERENCE_PAGE_SIZE, page * REFERENCE_PAGE_SIZE), total: matches.length, source };
};

export async function queryOwnerReferences(kind: ReferenceKind, query: string, page: number, locale: string, languageId?: string, sellerId?: string, request?: PromotionReferenceRequest, lane: "admin" | "seller" = "admin"): Promise<ReferencePage> {
  const grid = { page, pageSize: REFERENCE_PAGE_SIZE, search: query, sorts: [], filters: {} };
  // sellerId identifies the separate condition scope; reference listing does not prove that seller's entitlement.
  void sellerId;
  if (lane === "seller") {
    if (!request) throw new Error("reference-unavailable");
    if (kind === "offer") {
      const pageRows = await loadSellerReferencePage("offer", query, page, undefined, "gift", request, { sellerId });
      return { rows: pageRows.rows.map(row => ref(row.id, row.label, { price: row.price, offer: row.offer })), total: pageRows.total, source: "reference" };
    }
    if (kind === "seller" || kind === "brand" || kind === "category" || kind === "product" || kind === "variant" || kind === "market") {
      const pageRows = await loadSellerReferencePage(kind, query, page, undefined, "gift", request, { sellerId, locale });
      return { rows: pageRows.rows, total: pageRows.total, source: "reference" };
    }
    if (kind === "currency") {
      const rows = await loadSellerOfferCurrencies(request);
      if (!rows.length) throw new Error("reference-unavailable");
      return localPage(rows.map(row => ref(row.code, promotionCurrencyReferenceLabel(locale, row) + " · " + row.code)), query, page, "reference");
    }
    if (kind !== "weekday") throw new Error("reference-unavailable");
    return localPage(promotionWeekdayReferences(locale).map(row => ref(row.id, row.label)), query, page, "reference");
  }
  if (kind === "offer") {
    const result = await queryAdminOffersGrid(grid);
    if (result.source !== "host") throw new Error("reference-unavailable");
    return {
      rows: result.page.rows.map(row => ref(row.offerId,
        [row.productTitle, row.variantLabel, row.sellerDisplayName, row.sellerSku].filter(Boolean).join(" · "),
        {
          price: { amount: row.amount, currency: row.currency, sellerId: row.sellerPartyId },
          offer: {
            productTitle: row.productTitle || undefined,
            variantLabel: row.variantLabel ?? undefined,
            sellerLabel: row.sellerDisplayName ?? undefined,
            sellerSku: row.sellerSku ?? undefined,
          },
        })),
      total: result.page.total, source: "reference",
    };
  }
  if (kind === "seller" || kind === "brand" || kind === "category" || kind === "product" || kind === "variant") {
    return loadPromotionReferencePage(kind, query, page, undefined, "gift", request);
  }
  if (kind === "shipping") {
    // Canonical one-level service reference, not Offer fulfillment eligibility
    // (the latter requires responsibility AND a shipping type). Scope is an
    // independent condition; the future engine must resolve actual method facts.
    const result=await loadOneLevelCatalog();
    if(result.state!=="ok" || !result.data) throw new Error("reference-unavailable");
    const activeLanguage=languageId??result.data.activeLanguageId;
    return localPage(result.data.methods.filter(row=>row.isActive).flatMap(row=>{
      const name=row.translations.find(t=>t.languageId===activeLanguage)?.name;
      return name ? [ref(row.methodCode,name+" · "+row.methodCode)] : [];
    }),query,page,"reference");
  }
  if (kind === "currency") {
    const rows = await loadAdminOfferCurrencies();
    if (!rows.length) throw new Error("reference-unavailable");
    return localPage(rows.map(row => ref(row.code, promotionCurrencyReferenceLabel(locale,row) + " · " + row.code)), query, page, "reference");
  }
  if (kind === "payment") {
    const result = await loadPaymentMethods(false);
    if (!result.ok) throw new Error("reference-unavailable");
    return localPage(result.data.filter(row => row.isActive).map(row => ref(row.id, (row.translations.find(t => t.languageId === languageId)?.name ?? row.name) + " · " + row.code)), query, page, "reference");
  }
  if(kind === "market"){
    return loadPromotionReferencePage("market",query,page,undefined,"gift",request);
  }
  if(kind !== "weekday") throw new Error("reference-unavailable");
  return localPage(promotionWeekdayReferences(locale).map(row => ref(row.id,row.label)),query,page,"reference");
}

/** A source product is only used to browse canonical axis definitions/options, not as a hidden predicate. */
export async function loadOwnerVariantAxes(productId:string, culture:string, options:{lane?:"admin"|"seller"}={}) {
  // Variant attribute axes are an administrator catalog surface; a seller lane fails closed.
  if (options.lane === "seller") throw new Error("reference-unavailable");
  const result=await getProductVariantEditorState(productId,culture);
  if(result.state!=="ok" || !result.data) throw new Error("reference-unavailable");
  return result.data.axes.map(axis=>({
    definition:ref(axis.definitionId,axis.localizedName),
    options:axis.options.filter(option=>option.isActive).map(option=>ref(option.optionId,option.localizedLabel+" · "+option.code)),
  }));
}

type PagedKind="seller"|"brand"|"category"|"product"|"variant";
const pagedKinds=new Set<ReferenceKind>(["seller","brand","category","product","variant"]);
/** Resolve only the visible selected page in one owning query; no full-set request or N+1. */
export async function resolveOwnerReferencePage(kind:ReferenceKind,ids:readonly string[],locale: string,languageId?:string,options?:readonly OwnerRef[],request?:PromotionReferenceRequest,lane:"admin"|"seller"="admin",sellerId?:string):Promise<OwnerRef[]>{
  if(ids.length===0)return [];
  if(ids.length>REFERENCE_PAGE_SIZE||new Set(ids).size!==ids.length)throw new Error("reference-unavailable");
  if(options)return options.filter(row=>ids.includes(row.id));
  if(lane==="seller"){
    if(!request)throw new Error("reference-unavailable");
    if(kind==="offer")return (await loadSellerReferencePage("offer","",1,ids,"gift",request,{sellerId})).rows.map(row=>ref(row.id,row.label,{price:row.price,offer:row.offer}));
    if(kind==="seller"||kind==="brand"||kind==="category"||kind==="product"||kind==="variant"||kind==="market")return (await loadSellerReferencePage(kind,"",1,ids,"gift",request,{sellerId,locale})).rows;
    if(kind==="weekday")return promotionWeekdayReferences(locale).map(row=>ref(row.id,row.label)).filter(row=>ids.includes(row.id));
    if(kind==="currency"){
      const rows=await loadSellerOfferCurrencies(request);
      if(!rows.length)throw new Error("reference-unavailable");
      return rows.filter(row=>ids.includes(row.code)).map(row=>ref(row.code,promotionCurrencyReferenceLabel(locale,row)+" · "+row.code));
    }
    throw new Error("reference-unavailable");
  }
  if(pagedKinds.has(kind))return (await loadPromotionReferencePage(kind as PagedKind,"",1,ids,"gift",request)).rows;
  if(kind==="offer")return (await loadPromotionReferencePage("offer","",1,ids,"gift",request)).rows.map(row=>ref(row.id,row.label,{price:row.price,offer:row.offer}));
  // Small reference catalogs are already read through their owning adapters.
  if(kind==="market")return (await loadPromotionReferencePage("market","",1,ids,"gift",request)).rows;
  if(kind==="weekday")return (await queryOwnerReferences(kind,"",1,locale,languageId)).rows.filter(row=>ids.includes(row.id));
  if(kind==="currency"){
    const rows=await loadAdminOfferCurrencies();
    if(!rows.length)throw new Error("reference-unavailable");
    return rows.filter(row=>ids.includes(row.code)).map(row=>ref(row.code,promotionCurrencyReferenceLabel(locale,row)+" · "+row.code));
  }
  if(kind==="payment"){
    const result=await loadPaymentMethods(false);
    if(!result.ok)throw new Error("reference-unavailable");
    return result.data.filter(row=>row.isActive&&ids.includes(row.id)).map(row=>ref(row.id,(row.translations.find(t=>t.languageId===languageId)?.name??row.name)+" · "+row.code));
  }
  if(kind==="shipping"){
    const result=await loadOneLevelCatalog();
    if(result.state!=="ok" || !result.data)throw new Error("reference-unavailable");
    const data=result.data;
    return data.methods.filter(row=>row.isActive&&ids.includes(row.methodCode)).flatMap(row=>{
      const name=row.translations.find(t=>t.languageId===(languageId??data.activeLanguageId))?.name;
      return name?[ref(row.methodCode,name+" · "+row.methodCode)]:[];
    });
  }
  throw new Error("reference-unavailable");
}

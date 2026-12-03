/** Route-local typed read adapters; authority and paging remain in owning modules. */
import { queryAdminOffersGrid, loadAdminOfferCurrencies } from "../../offers/admin-offer-api";
import { loadOneLevelCatalog } from "../../shipping-services/flat-method-catalog-api.ts";
import { adminHeaders } from "../../admin-api.ts";
import { getProductVariantEditorState } from "../../catalog-attribute-api";
import { loadPaymentMethods } from "../../../../features/admin-payment-methods";
import { previewFieldOptions } from "./preview-fixtures.ts";
import { previewOptionLabel } from "./preview-i18n.ts";
import type { OwnerRef, ReferenceKind } from "./preview-owner-conditions.ts";

export const REFERENCE_PAGE_SIZE = 20;
export type ReferencePage = { rows: OwnerRef[]; total: number; source: "reference" | "sample"; refineSearch?: boolean };
const ref = (id: string, label: string): OwnerRef => ({ id, label, source: "reference" });
const localPage = (rows: OwnerRef[], query: string, page: number, source: ReferencePage["source"]): ReferencePage => {
  const matches = rows.filter(row => row.label.toLocaleLowerCase().includes(query.toLocaleLowerCase()));
  return { rows: matches.slice((page - 1) * REFERENCE_PAGE_SIZE, page * REFERENCE_PAGE_SIZE), total: matches.length, source };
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
  if (kind === "seller" || kind === "brand" || kind === "category" || kind === "product" || kind === "variant") {
    return readPagedReference(kind, query, page);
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
  if(kind === "market"){
    return readMarketPage(query,page);
  }
  if(kind !== "weekday") throw new Error("reference-unavailable");
  const options = previewFieldOptions("dayOfWeek");
  const ordered = !fa ? [...options.slice(2), ...options.slice(0, 2)] : options;
  return localPage(ordered.map(row => ref(row.id,previewOptionLabel(row.labels,locale))),query,page,"reference");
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

type PagedKind="seller"|"brand"|"category"|"product"|"variant";
const pagedKinds=new Set<ReferenceKind>(["seller","brand","category","product","variant"]);
const endpoint=(kind:PagedKind)=>kind==="seller"?"/v1/admin/sellers/references":"/v1/admin/catalog/references/"+kind;

async function readReferenceJson(path:string):Promise<unknown>{
  const response=await fetch(path,{headers:adminHeaders(),cache:"no-store"});
  if(!response.ok)throw new Error("reference-unavailable");
  return response.json();
}
function record(value:unknown):Record<string,unknown>{
  if(!value||typeof value!=="object"||Array.isArray(value))throw new Error("reference-unavailable");
  return value as Record<string,unknown>;
}
function pagePayload(payload:unknown,offer=false):ReferencePage{
  const obj=record(payload);
  if(!Array.isArray(obj.items)||obj.items.length>REFERENCE_PAGE_SIZE||typeof obj.totalCount!=="number"||!Number.isSafeInteger(obj.totalCount)||obj.totalCount<obj.items.length)throw new Error("reference-unavailable");
  const rows=obj.items.map(raw=>{
    const row=record(raw),id=offer?row.offerId:row.id;
    const label=offer?[row.productTitle,row.variantLabel,row.sellerDisplayName,row.sellerSku].filter(x=>typeof x==="string"&&x.trim()).join(" · "):row.label;
    if(typeof id!=="string"||!id.trim()||typeof label!=="string")throw new Error("reference-unavailable");
    return label.trim()?ref(id,label.trim()):{id,label:"",source:"unavailable" as const};
  });
  if(new Set(rows.map(row=>row.id)).size!==rows.length)throw new Error("reference-unavailable");
  return {rows,total:obj.totalCount,source:"reference"};
}
async function readMarketPage(search:string,page:number,codes?:readonly string[]):Promise<ReferencePage>{
  const params=new URLSearchParams({page:String(page),pageSize:String(REFERENCE_PAGE_SIZE)});
  if(search.trim())params.set("search",search.trim());
  codes?.forEach(code=>params.append("includeCode",code));
  return pagePayload(await readReferenceJson("/v1/admin/offers/market-references?"+params));
}
async function readPagedReference(kind:PagedKind,search:string,page:number,ids?:readonly string[]):Promise<ReferencePage>{
  const params=new URLSearchParams({page:String(page),pageSize:String(REFERENCE_PAGE_SIZE)});
  if(search.trim())params.set("search",search.trim());
  ids?.forEach(id=>params.append("includeId",id));
  return pagePayload(await readReferenceJson(endpoint(kind)+"?"+params));
}
/** Resolve only the visible selected page in one owning query; no full-set request or N+1. */
export async function resolveOwnerReferencePage(kind:ReferenceKind,ids:readonly string[],locale:"fa"|"en",languageId?:string,options?:readonly OwnerRef[]):Promise<OwnerRef[]>{
  if(ids.length===0)return [];
  if(ids.length>REFERENCE_PAGE_SIZE||new Set(ids).size!==ids.length)throw new Error("reference-unavailable");
  if(options)return options.filter(row=>ids.includes(row.id));
  if(pagedKinds.has(kind))return (await readPagedReference(kind as PagedKind,"",1,ids)).rows;
  if(kind==="offer"){
    const params=new URLSearchParams();
    ids.forEach(id=>params.append("includeId",id));
    return pagePayload(await readReferenceJson("/v1/admin/offers/references?"+params),true).rows;
  }
  // Small reference catalogs are already read through their owning adapters.
  if(kind==="market")return (await readMarketPage("",1,ids)).rows;
  if(kind==="weekday")return (await queryOwnerReferences(kind,"",1,locale,languageId)).rows.filter(row=>ids.includes(row.id));
  if(kind==="currency"){
    const rows=await loadAdminOfferCurrencies();
    if(!rows.length)throw new Error("reference-unavailable");
    return rows.filter(row=>ids.includes(row.code)).map(row=>ref(row.code,(locale==="fa"?row.nativeName:row.englishName)+" · "+row.code));
  }
  if(kind==="payment"){
    const result=await loadPaymentMethods(false);
    if(!result.ok)throw new Error("reference-unavailable");
    return result.data.filter(row=>row.isActive&&ids.includes(row.id)).map(row=>ref(row.id,(row.translations.find(t=>t.languageId===languageId)?.name??row.name)+" · "+row.code));
  }
  if(kind==="shipping"){
    const result=await loadOneLevelCatalog();
    if(result.state!=="ok")throw new Error("reference-unavailable");
    return result.data.methods.filter(row=>row.isActive&&ids.includes(row.methodCode)).flatMap(row=>{
      const name=row.translations.find(t=>t.languageId===(languageId??result.data.activeLanguageId))?.name;
      return name?[ref(row.methodCode,name+" · "+row.methodCode)]:[];
    });
  }
  throw new Error("reference-unavailable");
}

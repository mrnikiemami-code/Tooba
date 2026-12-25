"use client";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import {useEffect,useState} from "react";
import {useRegistryLocale} from "../../../lib/i18n/locale-context.tsx";
import {Button, SearchableSelect} from "../../../design-system";
import {OwnerReferencePicker} from "./preview-owner-reference-picker.tsx";
import {loadOwnerVariantAxes} from "./preview-owner-reference-api.ts";
import {ownerIsSingle,type SelectorLeaf,type OwnerRef} from "./preview-owner-conditions.ts";
import type {Locale} from "./preview-owner-condition-controls.tsx";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

type Axis=Awaited<ReturnType<typeof loadOwnerVariantAxes>>[number];
export function OwnerVariantAttribute({value,locale,onChange}:{value:SelectorLeaf;locale:Locale;onChange:(next:SelectorLeaf)=>void}){

  const culture=useRegistryLocale().locale.culture;
  const lane=operationalLane(usePromotionPartnerRuntime());
  const product=value.attributeSourceProduct;
  const [result,setResult]=useState<{key:string;axes?:Axis[];error?:boolean}|null>(null);
  const [attempt,setAttempt]=useState(0);
  const key=JSON.stringify([product?.id,culture,lane,attempt]);
  useEffect(()=>{
    if(!product?.id)return;
    let active=true;
    void loadOwnerVariantAxes(product.id,culture,{lane}).then(axes=>{if(active)setResult({key,axes});}).catch(()=>{if(active)setResult({key,error:true});});
    return()=>{active=false;};
  },[product?.id,culture,key,lane]);
  const loaded=result?.key===key?result:null;
  const axis=loaded?.axes?.find(row=>row.definition.id===value.attributeDefinition?.id);
  const options=(rows:OwnerRef[])=>rows.map(row=>({value:row.id,label:row.label,searchText:row.label}));
  return <div className="space-y-3">
    <OwnerReferencePicker kind="product" single label={promotionPreviewOwnerText(locale, "productToBrowseAttributes")} locale={locale} value={product?[product]:[]} onChange={rows=>onChange({...value,attributeSourceProduct:rows[0]??null,attributeDefinition:null,refs:[]})}/>
    <p className="text-xs text-muted">{promotionPreviewOwnerText(locale, "thisProductIsOnlyForBrowsingAttributes")}</p>
    {product&&!loaded?<p role="status" className="text-xs text-muted">{promotionPreviewOwnerText(locale, "loadingAttributes")}</p>:null}
    {loaded?.error?<div className="flex items-center gap-2"><p role="alert" className="text-xs text-danger">{promotionPreviewOwnerText(locale, "attributeReferenceUnavailable")}</p><Button type="button" tone="secondary" onClick={()=>setAttempt(n=>n+1)}>{promotionPreviewOwnerText(locale, "retry")}</Button></div>:null}
    {loaded?.axes?<SearchableSelect label={promotionPreviewOwnerText(locale, "variantAttribute")} placeholder={promotionPreviewOwnerText(locale, "selectAttribute")} searchLabel={promotionPreviewOwnerText(locale, "search")} emptyLabel={promotionPreviewOwnerText(locale, "noResults")} value={value.attributeDefinition?.id??""} fitViewport options={options(loaded.axes.map(row=>row.definition))} onChange={id=>onChange({...value,attributeDefinition:loaded.axes?.find(row=>row.definition.id===id)?.definition??null,refs:[]})}/>:null}
    {axis?<OwnerReferencePicker key={axis.definition.id} kind="attribute" label={promotionPreviewOwnerText(locale, "attributeValues")} locale={locale} value={value.refs} options={axis.options} single={ownerIsSingle(value.operator)} onChange={refs=>onChange({...value,refs})}/>:null}
  </div>;
}

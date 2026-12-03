"use client";
import {useEffect,useState} from "react";
import {Button, AppMultiSelect, SearchableSelect} from "../../../../design-system";
import {OwnerReferencePicker} from "./preview-owner-reference-picker.tsx";
import {loadOwnerVariantAxes} from "./preview-owner-reference-api.ts";
import {ownerIsSingle,type SelectorLeaf,type OwnerRef} from "./preview-owner-conditions.ts";
import type {Locale} from "./preview-owner-condition-controls.tsx";

type Axis=Awaited<ReturnType<typeof loadOwnerVariantAxes>>[number];
export function OwnerVariantAttribute({value,locale,onChange}:{value:SelectorLeaf;locale:Locale;onChange:(next:SelectorLeaf)=>void}){
  const fa=locale==="fa";
  const product=value.attributeSourceProduct;
  const [result,setResult]=useState<{key:string;axes?:Axis[];error?:boolean}|null>(null);
  const [attempt,setAttempt]=useState(0);
  const key=JSON.stringify([product?.id,locale,attempt]);
  useEffect(()=>{
    if(!product?.id)return;
    let active=true;
    void loadOwnerVariantAxes(product.id,locale).then(axes=>{if(active)setResult({key,axes});}).catch(()=>{if(active)setResult({key,error:true});});
    return()=>{active=false;};
  },[product?.id,locale,key]);
  const loaded=result?.key===key?result:null;
  const axis=loaded?.axes?.find(row=>row.definition.id===value.attributeDefinition?.id);
  const options=(rows:OwnerRef[])=>rows.map(row=>({value:row.id,label:row.label,searchText:row.label}));
  const selectRefs=(ids:string[])=>onChange({...value,refs:(axis?.options??[]).filter(row=>ids.includes(row.id))});
  return <div className="space-y-3">
    <OwnerReferencePicker kind="product" single label={fa?"کالای مرجع ویژگی‌ها":"Product to browse attributes"} locale={locale} value={product?[product]:[]} onChange={rows=>onChange({...value,attributeSourceProduct:rows[0]??null,attributeDefinition:null,refs:[]})}/>
    <p className="text-xs text-muted">{fa?"این کالا فقط برای یافتن ویژگی‌هاست؛ شرط کالا به‌صورت مستقل تعریف می‌شود.":"This product is only for browsing attributes; the product predicate is independent."}</p>
    {product&&!loaded?<p role="status" className="text-xs text-muted">{fa?"در حال دریافت ویژگی‌ها…":"Loading attributes…"}</p>:null}
    {loaded?.error?<div className="flex items-center gap-2"><p role="alert" className="text-xs text-danger">{fa?"مرجع ویژگی در دسترس نیست.":"Attribute reference unavailable."}</p><Button type="button" tone="secondary" onClick={()=>setAttempt(n=>n+1)}>{fa?"تلاش مجدد":"Retry"}</Button></div>:null}
    {loaded?.axes?<SearchableSelect label={fa?"ویژگی وارینت":"Variant attribute"} placeholder={fa?"انتخاب ویژگی":"Select attribute"} searchLabel={fa?"جستجو":"Search"} emptyLabel={fa?"موردی یافت نشد":"No results"} value={value.attributeDefinition?.id??""} fitViewport options={options(loaded.axes.map(row=>row.definition))} onChange={id=>onChange({...value,attributeDefinition:loaded.axes?.find(row=>row.definition.id===id)?.definition??null,refs:[]})}/>:null}
    {axis?(ownerIsSingle(value.operator)?
      <SearchableSelect label={fa?"مقدار ویژگی":"Attribute value"} placeholder={fa?"انتخاب مقدار":"Select value"} searchLabel={fa?"جستجو":"Search"} emptyLabel={fa?"موردی یافت نشد":"No results"} fitViewport value={value.refs[0]?.id??""} options={options(axis.options)} onChange={id=>selectRefs([id])}/>:
      <AppMultiSelect label={fa?"مقادیر ویژگی":"Attribute values"} searchLabel={fa?"جستجو":"Search"} emptyLabel={fa?"موردی یافت نشد":"No results"} options={options(axis.options)} value={value.refs.map(row=>row.id)} onChange={selectRefs}/>
    ):null}
  </div>;
}

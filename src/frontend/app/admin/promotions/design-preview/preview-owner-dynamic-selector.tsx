"use client";
import { Button, Select } from "../../../../design-system";
import { OwnerVariantAttribute } from "./preview-owner-variant-attribute.tsx";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import { OwnerCurrencyPicker, OwnerNumericBounds, OwnerOperatorSelect, type Locale } from "./preview-owner-condition-controls.tsx";
import { previewOfferSelectorOptions } from "./preview-owner-offer-fixtures.ts";
import { ownerSelectorFields, ownerNewSelectorLeaf, ownerNextSelectorId, ownerIsSingle, NUMERIC_OPERATORS, SELECTION_OPERATORS, type SelectorNode, type SelectorGroup, type SelectorField } from "./preview-owner-conditions.ts";

const labels: Record<SelectorField,readonly [string,string]> = {
  product:["کالا","Product"], variant:["وارینت","Variant"], brand:["برند","Brand"],
  category:["دسته‌بندی","Category"], seller:["فروشنده","Seller"], market:["بازار","Market"],
  currency:["ارز","Currency"], attribute:["ویژگی وارینت","Variant attribute"], salePrice:["قیمت فروش","Sale price"],
};
type Props={node:SelectorNode;type:"offer"|"variant";locale:Locale;depth:number;maxDepth:number;remaining:number;sampleOnly?:boolean;onChange:(node:SelectorNode)=>void;onRemove?:()=>void};
function SelectorNodeEditor({node,type,locale,depth,maxDepth,remaining,sampleOnly=false,onChange,onRemove}:Props) {
  const fa=locale==="fa";
  if(node.kind==="leaf") return <div className="min-w-0 space-y-3 rounded-ds border border-border bg-surface p-3">
    <div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <label className="grid gap-1 text-sm"><span>{fa?"فیلد انتخاب پویا":"Dynamic field"}</span>
        <Select value={node.field} onChange={event=>onChange(ownerNewSelectorLeaf(event.target.value as SelectorField, node.id))}>{ownerSelectorFields(type).map(field=><option key={field} value={field}>{labels[field][fa?0:1]}</option>)}</Select>
      </label>
      <OwnerOperatorSelect value={node.operator} options={node.field==="salePrice"?NUMERIC_OPERATORS:SELECTION_OPERATORS} locale={locale} onChange={operator=>onChange({...node,operator,refs:ownerIsSingle(operator)&&node.refs.length>1?[]:node.refs})}/>
    </div>
    {node.field==="salePrice"?<>
      {sampleOnly?<OwnerReferencePicker kind="currency" single label={fa?"ارز مبنای مقایسه":"Comparison currency"} locale={locale} value={node.currency?[node.currency]:[]} options={previewOfferSelectorOptions("currency",locale)} onChange={rows=>onChange({...node,currency:rows[0]??null})}/>:<OwnerCurrencyPicker value={node.currency} locale={locale} onChange={currency=>onChange({...node,currency})}/>} 
      <OwnerNumericBounds operator={node.operator} from={node.from} to={node.to} locale={locale} onChange={(from,to)=>onChange({...node,from,to})}/>
    </>:node.field==="attribute"?<OwnerVariantAttribute value={node} locale={locale} onChange={onChange}/>:<OwnerReferencePicker kind={node.field} label={labels[node.field][fa?0:1]} locale={locale} value={node.refs} single={ownerIsSingle(node.operator)} options={sampleOnly?previewOfferSelectorOptions(node.field,locale):undefined} onChange={refs=>onChange({...node,refs})}/>}
    {onRemove?<Button type="button" tone="ghost" className="text-danger" onClick={onRemove}>{fa?"حذف شرط":"Remove condition"}</Button>:null}
  </div>;
  const blocked=depth>=maxDepth||remaining<=0||(node.operator==="not"&&node.children.length>0);
  return <div className="min-w-0 space-y-2 rounded-ds border border-border bg-secondary/20 p-2">
    <div className="flex flex-wrap items-center gap-1" role="group" aria-label={fa?"ترکیب منطقی":"Logical combination"}>
      {(["all","any","not"] as const).map(operator=><Button key={operator} type="button" tone={node.operator===operator?"primary":"secondary"} aria-pressed={node.operator===operator} disabled={operator==="not"&&node.children.length>1} onClick={()=>onChange({...node,operator})}>{operator==="all"?"AND":operator==="any"?"OR":"NOT"}</Button>)}
      {onRemove?<Button type="button" tone="ghost" className="ms-auto text-danger" onClick={onRemove}>{fa?"حذف گروه":"Remove group"}</Button>:null}
    </div>
    <div className="min-w-0 space-y-2 border-s-2 border-border ps-2">
      {node.children.map(child=><SelectorNodeEditor key={child.id} node={child} type={type} locale={locale} depth={depth+1} maxDepth={maxDepth} remaining={remaining} sampleOnly={sampleOnly} onChange={next=>onChange({...node,children:node.children.map(item=>item.id===child.id?next:item)})} onRemove={()=>onChange({...node,children:node.children.filter(item=>item.id!==child.id)})}/>)}
      {!node.children.length?<p className="text-xs text-muted">{fa?"حداقل یک شرط اضافه کنید.":"Add at least one condition."}</p>:null}
    </div>
    <div className="flex flex-wrap gap-2">
      <Button type="button" tone="secondary" disabled={blocked} onClick={()=>onChange({...node,children:[...node.children,ownerNewSelectorLeaf("product",ownerNextSelectorId(node))]})}>{fa?"افزودن شرط":"Add condition"}</Button>
      <Button type="button" tone="ghost" disabled={blocked} onClick={()=>onChange({...node,children:[...node.children,{id:ownerNextSelectorId(node),kind:"group",operator:"all",children:[]}]})}>{fa?"افزودن گروه":"Add group"}</Button>
    </div>
  </div>;
}
export function OwnerDynamicSelector({value,type,locale,maxDepth,remaining,sampleOnly=false,onChange}:{value:SelectorGroup;type:"offer"|"variant";locale:Locale;maxDepth:number;remaining:number;sampleOnly?:boolean;onChange:(value:SelectorGroup)=>void}) {
  return <section className="min-w-0 space-y-2">
    <p className="text-xs text-muted">{locale==="fa"?"تمام شروط این انتخابگر روی همان پیشنهاد یا وارینت بررسی می‌شوند؛ فهرست شناسه‌ها گسترش نمی‌یابد.":"All predicates apply to the same Offer or Variant; no expansion into an ID list."}</p>
    <SelectorNodeEditor node={value} type={type} locale={locale} depth={1} maxDepth={maxDepth} remaining={remaining} sampleOnly={sampleOnly} onChange={next=>{if(next.kind==="group")onChange(next);}}/>
  </section>;
}

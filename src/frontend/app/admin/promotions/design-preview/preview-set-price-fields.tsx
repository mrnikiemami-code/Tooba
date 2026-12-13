"use client";

/** S11-A: explicit special-price authoring. Live offer read snapshots; bundle catalog remains a preview fixture. */
import { Button, Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import { PREVIEW_SHARED_BUNDLE, previewBundleNormalTotal } from "./preview-model-final-preview.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures-catalog.ts";

function PriceRadio<T extends string>({ name, label, value, options, onChange }: { name:string;label:string;value:T;options:readonly {value:T;label:string}[];onChange:(value:T)=>void }) {
  return <fieldset className="min-w-0"><legend className="mb-1 text-[11px] font-bold text-muted">{label}</legend>
    <div className="grid gap-1.5 sm:grid-cols-2">{options.map(option=><label key={option.value} className={`flex min-h-10 min-w-0 cursor-pointer items-center gap-2 rounded-lg border p-2 text-xs ${value===option.value?"border-primary bg-primary/5 font-bold":"border-border bg-surface"}`}>
      <input type="radio" name={name} value={option.value} checked={value===option.value} onChange={()=>onChange(option.value)}/><span>{option.label}</span>
    </label>)}</div>
  </fieldset>;
}
function integer(raw:string):number|undefined {
  const normalized=raw.replace(/[۰-۹]/g,d=>String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g,d=>String("٠١٢٣٤٥٦٧٨٩".indexOf(d)));
  if (!/^\d*$/.test(normalized)) return undefined;
  const n=Number(normalized);return Number.isSafeInteger(n)?n:undefined;
}
export function PreviewSetPriceFields({reward,currency,currencyLabel,sellerId,locale,onChange}:{reward:PreviewReward;currency:string;currencyLabel:string;sellerId?:string;locale:PreviewLocale;onChange:(reward:PreviewReward)=>void}) {
  const {locale:active}=useRegistryLocale();
  const m=promotionPreviewMessagesFor(active.culture);
  const fmt=new Intl.NumberFormat(active.culture);
  const money=(n:number)=>`${fmt.format(n)}${currencyLabel?" "+currencyLabel:""}`;
  if(reward.kind!=="line-target-price"&&reward.kind!=="bundle-price")return null;
  const mode=reward.kind==="bundle-price"?"bundle":"unit";
  const bundle=PREVIEW_SHARED_BUNDLE;
  // Registry languageId is optional; fall back by culture so a missing id cannot index labels.
  const labelKey=active.languageId??(active.culture.toLowerCase().startsWith("fa")?"lang-fa":"lang-en");
  const bundleLabel=bundle.labels[labelKey]??bundle.labels["lang-en"]!;
  const labelOf=(id:string)=>{const offer=PREVIEW_OFFERS.find(o=>o.id===id);return offer?.labels[labelKey]??offer?.labels["lang-en"]??m.spInvalidOffer;};
  const switchMode=(next:"unit"|"bundle")=>{
    if(next===mode)return;
    onChange(next==="unit"?{kind:"line-target-price",id:reward.id,funding:reward.funding,priceMinor:0,target:{kind:"offer",ids:[]},design:{targetMode:"selected",offerPrices:[]}}:
      {kind:"bundle-price",id:reward.id,funding:reward.funding,priceMinor:0,bundleOfferIds:[],completeness:"all-of",chooseCount:null,design:{bundleMode:"fixed"}});
  };
  const input=(id:string,label:string,value:number,change:(n:number)=>void)=><Field id={id} label={label}><div className="relative min-w-0">
    <Input type="text" inputMode="numeric" dir={active.direction} className="!text-start pe-20" data-testid={id} value={value===0?"":String(value)} placeholder="0"
      onChange={event=>{const n=integer(event.target.value);if(n!==undefined)change(n);}}/>
    {currencyLabel?<span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-xs text-muted">{currencyLabel}</span>:null}
  </div></Field>;
  return <div className="space-y-3 text-start" data-testid="promotion-preview-setprice">
    <PriceRadio<"unit"|"bundle"> name={reward.id+"-price-mode"} label={m.spMode} value={mode} options={[{value:"unit",label:m.spUnit},{value:"bundle",label:m.spBundle}]} onChange={switchMode}/>
    {reward.kind==="line-target-price"?(()=>{
      const rows=reward.design?.offerPrices??[];
      const selected:OwnerRef[]=rows.map(row=>({id:row.offerId,label:row.label??labelOf(row.offerId),source:"reference",price:row.currentMinor===undefined?undefined:{amount:row.currentMinor,currency:row.currency??"",sellerId:row.sellerId??""}}));
      return <div className="space-y-2" data-testid="promotion-preview-setprice-unit">
        <div className="flex flex-wrap items-center gap-2 rounded-lg border border-border p-2">
          <span className="text-xs font-bold">{m.spOfferTable}: {fmt.format(rows.length)}</span>
          <OwnerReferencePicker kind="offer" label={m.spOfferTable} value={selected} locale={locale} sellerId={sellerId} triggerLabel={m.targetManage} triggerTone="primary"
            validateExplicitSelection={items=>items.length>200?m.targetExplicitLimit:items.some(item=>!item.price||item.price.currency!==currency||!Number.isSafeInteger(item.price.amount)||!(Number(item.price.amount)>0)||(sellerId&&item.price.sellerId!==sellerId))?m.spInvalidOffer:null}
            onChange={items=>onChange({...reward,target:{kind:"offer",ids:items.map(item=>item.id)},design:{...reward.design,offerPrices:items.map(item=>({offerId:item.id,priceMinor:rows.find(row=>row.offerId===item.id)?.priceMinor??0,currentMinor:item.price?.amount??undefined,currency:item.price?.currency,sellerId:item.price?.sellerId,label:item.label}))}})}/>
          {rows.length>0?<Button type="button" tone="ghost" onClick={()=>onChange({...reward,target:{kind:"offer",ids:[]},design:{...reward.design,offerPrices:[]}})}>{m.targetClear}</Button>:null}
        </div>
        {rows.map(row=><div key={row.offerId} className="grid min-w-0 items-center gap-2 rounded-lg border border-border p-2 sm:grid-cols-[2fr_1fr_1fr]" data-testid={`promotion-preview-setprice-offer-${row.offerId}`}>
          <span className="min-w-0 break-words text-sm font-medium">{row.label??labelOf(row.offerId)}</span>
          <div className="text-xs"><span className="block text-muted">{m.spCurrent}</span><span className="font-medium">{money(row.currentMinor??PREVIEW_OFFERS.find(o=>o.id===row.offerId)?.unitPriceMinor??0)}</span></div>
          {input(`sp-price-${row.offerId}-input`,m.spSpecial,row.priceMinor,n=>onChange({...reward,design:{...reward.design,offerPrices:rows.map(item=>item.offerId===row.offerId?{...item,priceMinor:n}:item)}}))}
        </div>)}
      </div>;
    })():<div className="space-y-3" data-testid="promotion-preview-setprice-bundle">
      <Field id={reward.id+"-bundle"} label={m.spBundlePick}><Select value={reward.design?.bundleId??""} onChange={event=>{const chosen=event.target.value===bundle.id;onChange({...reward,bundleOfferIds:chosen?bundle.components.map(item=>item.offerId):[],design:{...reward.design,bundleId:chosen?bundle.id:undefined}});}}>
        <option value="">{m.dash}</option>{!sellerId || sellerId === bundle.sellerPartyId ? <option value={bundle.id}>{bundleLabel} · {m.sampleNote}</option> : null}
      </Select></Field>
      {reward.design?.bundleId===bundle.id?<><PriceRadio<"all-of"|"choose-n"> name={reward.id+"-bundle-mode"} label={m.spMode} value={reward.completeness} options={[{value:"all-of",label:m.spFixedBundle},{value:"choose-n",label:m.spChooseBundle}]} onChange={completeness=>onChange({...reward,completeness,chooseCount:null,design:{...reward.design,bundleMode:completeness==="all-of"?"fixed":"choose-n"}})}/>
        {reward.completeness==="choose-n"?<div className="max-w-xs"><Field id={reward.id+"-choose"} label={m.spChooseCount}><Input type="text" inputMode="numeric" dir={active.direction} className="!text-start" value={reward.chooseCount??""} onChange={event=>{const n=integer(event.target.value);if(n!==undefined)onChange({...reward,chooseCount:n||null});}}/></Field></div>:null}
        <div className="rounded-lg border border-border p-2 space-y-2"><h4 className="text-xs font-bold">{m.spComponents}</h4>
          {bundle.components.map(item=><div key={item.offerId} className="flex flex-wrap justify-between gap-2 text-xs"><span>{labelOf(item.offerId)} × {fmt.format(item.quantity)}</span><span>{money(item.quantity*item.unitPriceMinor)}</span></div>)}
          {reward.completeness==="all-of"?<div className="border-t border-border pt-2 text-xs font-medium">{m.spCurrent}: {money(previewBundleNormalTotal(bundle))}</div>:null}
        </div>
        <div className="max-w-xs">{input(reward.id+"-bundle-price-input",m.spTotalPrice,reward.priceMinor,n=>onChange({...reward,priceMinor:n}))}</div>
        <PriceRadio<"once"|"repeat"> name={reward.id+"-bundle-repeat"} label={m.repeatLabel} value={reward.design?.repeatEnabled?"repeat":"once"} options={[{value:"once",label:m.repeatOnce},{value:"repeat",label:m.repeatTimes}]} onChange={value=>onChange({...reward,design:{...reward.design,repeatEnabled:value==="repeat",repeatStep:1}})}/>
      </>:null}
    </div>}
  </div>;
}

"use client";

/**
 * S11-A: explicit special-price authoring.
 * Unit mode selects real offers through the central grid; bundle mode selects one catalog-owned
 * bundle through the same grid with the local-options adapter (preview-only sample catalog).
 */
import { Button, Field, Input } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures-catalog.ts";
import {
  PREVIEW_SET_PRICE_BUNDLES, previewBundleApplicableNormal, previewBundleChoiceRange, previewBundleDefinition,
  previewBundleFixedTotal, previewBundleSupported, type PreviewBundleDefinition,
} from "./preview-model-set-price.ts";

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
  const registry=useRegistryLocale();
  const active=registry.locale;
  const m=promotionPreviewMessagesFor(active.culture);
  const fmt=new Intl.NumberFormat(active.culture);
  const money=(n:number)=>`${fmt.format(n)}${currencyLabel?" "+currencyLabel:""}`;
  if(reward.kind!=="line-target-price"&&reward.kind!=="bundle-price")return null;
  const mode=reward.kind==="bundle-price"?"bundle":"unit";
  const labelOf=(id:string)=>resolveRegistryFixtureLabel(PREVIEW_OFFERS.find(o=>o.id===id)?.labels,registry,m.dash);
  const bundleLabel=(bundle:PreviewBundleDefinition)=>resolveRegistryFixtureLabel(bundle.labels,registry,m.spBundle);

  /** Precise rejection reasons for the central MessageBox; never a generic offer error. */
  const offerRejection=(items:readonly OwnerRef[]):string|null=>{
    if(items.length>200)return m.targetExplicitLimit;
    if(!currency)return m.spCampaignCurrencyMissing;
    if(new Set(items.map(item=>item.id)).size!==items.length)return m.spOfferIdentityInvalid;
    for(const item of items){
      if(item.source!=="reference"||!item.id.trim()||!item.label.trim())return m.spOfferIdentityInvalid;
      if(!item.price||item.price.amount===null||!Number.isSafeInteger(item.price.amount)||item.price.amount<=0)return m.spOfferPriceUnavailable;
      if(!item.price.currency||item.price.currency!==currency)return m.spOfferCurrencyMismatch;
      if(sellerId&&item.price.sellerId!==sellerId)return m.spOfferSellerScope;
    }
    return null;
  };
  const bundleRejection=(items:readonly OwnerRef[]):string|null=>{
    if(items.length>1)return m.spOfferIdentityInvalid;
    const bundle=items[0]?previewBundleDefinition(items[0].id):null;
    if(items[0]&&(!bundle||!previewBundleSupported(bundle)))return m.spBundleUnsupported;
    if(bundle&&sellerId&&bundle.sellerPartyId!==sellerId)return m.spBundleSellerScope;
    if(bundle&&!currency)return m.spCampaignCurrencyMissing;
    if(bundle&&bundle.currency!==currency)return m.spBundleCurrencyMismatch;
    return null;
  };

  const switchMode=(next:"unit"|"bundle")=>{
    if(next===mode)return;
    onChange((next==="unit"?{kind:"line-target-price",id:reward.id,funding:reward.funding,priceMinor:0,target:{kind:"offer",ids:[]},design:{targetMode:"selected",offerPrices:[],specialPriceQtyCap:null}}:
      {kind:"bundle-price",id:reward.id,funding:reward.funding,priceMinor:0,bundleOfferIds:[],completeness:"all-of",chooseCount:null,design:{specialPriceQtyCap:null}}) as PreviewReward);
  };

  const priceInput=(id:string,value:number,change:(n:number)=>void)=><div className="relative min-w-0">
    <Input type="text" inputMode="numeric" dir={active.direction} className="!text-start pe-20" data-testid={id} value={value===0?"":String(value)} placeholder="0"
      onChange={event=>{const n=integer(event.target.value);if(n!==undefined)change(n);}}/>
    {currencyLabel?<span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-[11px] text-muted">{currencyLabel}</span>:null}
  </div>;

  const clearUnit=()=>onChange({...reward,target:{kind:"offer",ids:[]},design:{...reward.design,offerPrices:[]}} as PreviewReward);

  if(reward.kind==="line-target-price"){
    const rows=reward.design?.offerPrices??[];
    const selected:OwnerRef[]=rows.map(row=>({
      id:row.offerId,label:row.label??labelOf(row.offerId),source:"reference",
      price:{amount:row.currentMinor??null,currency:row.currency??"",sellerId:row.sellerId??""},
      offer:{productTitle:row.productTitle,variantLabel:row.variantLabel,sellerLabel:row.sellerLabel},
    }));
    const mergeSelection=(items:OwnerRef[])=>{
      const existing=new Map(rows.map(row=>[row.offerId,row]));
      const nextRows=items.map(item=>{
        const prior=existing.get(item.id);
        return {
          offerId:item.id,
          priceMinor:prior?.priceMinor??0,
          currentMinor:item.price?.amount??undefined,
          currency:item.price?.currency||undefined,
          sellerId:item.price?.sellerId||undefined,
          label:item.label,
          productTitle:item.offer?.productTitle??prior?.productTitle,
          variantLabel:item.offer?.variantLabel??prior?.variantLabel,
          sellerLabel:item.offer?.sellerLabel??prior?.sellerLabel,
        };
      });
      onChange({...reward,target:{kind:"offer",ids:nextRows.map(row=>row.offerId)},design:{...reward.design,offerPrices:nextRows}} as PreviewReward);
    };
    const patchRow=(offerId:string,patch:{priceMinor:number})=>{
      onChange({...reward,design:{...reward.design,offerPrices:rows.map(row=>row.offerId===offerId?{...row,...patch}:row)}});
    };
    return <div className="space-y-3 text-start" data-testid="promotion-preview-setprice">
      <PriceRadio<"unit"|"bundle"> name={reward.id+"-price-mode"} label={m.spMode} value={mode} options={[{value:"unit",label:m.spUnit},{value:"bundle",label:m.spBundle}]} onChange={switchMode}/>
      <div className="space-y-2" data-testid="promotion-preview-setprice-unit">
        <div className="flex flex-wrap items-center gap-2 rounded-lg border border-border p-2">
          <span className="text-xs font-bold" data-testid="sp-offer-count">{m.spOfferTable}: {fmt.format(rows.length)}</span>
          <OwnerReferencePicker kind="offer" label={m.spOfferTable} value={selected} locale={locale} sellerId={sellerId}
            triggerLabel={m.targetManage} triggerTone="primary" triggerTestId="sp-manage-offers"
            validateExplicitSelection={offerRejection} onChange={mergeSelection}/>
          {rows.length>0?<Button type="button" tone="ghost" className="px-2 text-xs text-danger" onClick={clearUnit} data-testid="sp-clear-offers">{m.targetClear}</Button>:null}
        </div>
        {rows.length===0?null:<div className="space-y-1.5" data-testid="sp-offer-table">
          <div className="hidden gap-2 px-2 text-[10px] font-bold text-muted sm:grid sm:grid-cols-[minmax(0,2fr)_minmax(0,1.2fr)_minmax(0,1.2fr)_minmax(0,1fr)_minmax(0,1fr)_auto]">
            <span>{m.spTableProduct}</span><span>{m.spTableVariant}</span><span>{m.spTableSeller}</span><span>{m.spCurrent}</span><span>{m.spSpecial}</span><span aria-hidden/>
          </div>
          {rows.map(row=><div key={row.offerId} className="grid min-w-0 items-center gap-2 rounded-lg border border-border p-2 sm:grid-cols-[minmax(0,2fr)_minmax(0,1.2fr)_minmax(0,1.2fr)_minmax(0,1fr)_minmax(0,1fr)_auto]" data-testid={`sp-offer-row-${row.offerId}`}>
            <div className="min-w-0"><span className="block text-[10px] text-muted sm:hidden">{m.spTableProduct}</span><span className="min-w-0 break-words text-sm font-medium">{row.productTitle||m.dash}</span></div>
            <div className="min-w-0"><span className="block text-[10px] text-muted sm:hidden">{m.spTableVariant}</span><span className="min-w-0 break-words text-xs text-muted">{row.variantLabel||m.dash}</span></div>
            <div className="min-w-0"><span className="block text-[10px] text-muted sm:hidden">{m.spTableSeller}</span><span className="min-w-0 break-words text-xs text-muted">{row.sellerLabel||m.dash}</span></div>
            <div className="min-w-0"><span className="block text-[10px] text-muted sm:hidden">{m.spCurrent}</span><span className="text-xs font-medium" dir="ltr">{row.currentMinor!==undefined&&row.currentMinor>0?money(row.currentMinor):m.dash}</span></div>
            <div className="min-w-0"><span className="block text-[10px] text-muted sm:hidden">{m.spSpecial}</span>
              {priceInput(`sp-price-${row.offerId}-input`,row.priceMinor,n=>patchRow(row.offerId,{priceMinor:n}))}
            </div>
            <Button type="button" tone="ghost" className="justify-self-start px-2 text-xs text-danger sm:justify-self-end" data-testid={`sp-remove-${row.offerId}`}
              onClick={()=>onChange({...reward,target:{kind:"offer",ids:rows.filter(item=>item.offerId!==row.offerId).map(item=>item.offerId)},design:{...reward.design,offerPrices:rows.filter(item=>item.offerId!==row.offerId)}})}>
              {m.remove}
            </Button>
          </div>)}
        </div>}
      </div>
    </div>;
  }

  const bundle=previewBundleDefinition(reward.design?.bundleId);
  const supported=bundle!==null&&previewBundleSupported(bundle);
  const choiceRange=supported&&bundle.structure==="choice"?previewBundleChoiceRange(bundle):null;
  const fixedTotal=supported&&bundle.structure==="fixed"?previewBundleFixedTotal(bundle):null;
  const applicable=supported?previewBundleApplicableNormal(bundle):null;
  const options=PREVIEW_SET_PRICE_BUNDLES.filter(item=>item.available&&(!sellerId||item.sellerPartyId===sellerId))
    .map(item=>({id:item.id,label:bundleLabel(item),source:"reference" as const}));
  const pickerValue:OwnerRef[]=bundle?[{id:bundle.id,label:bundleLabel(bundle),source:"reference"}]:[];
  return <div className="space-y-3 text-start" data-testid="promotion-preview-setprice">
    <PriceRadio<"unit"|"bundle"> name={reward.id+"-price-mode"} label={m.spMode} value={mode} options={[{value:"unit",label:m.spUnit},{value:"bundle",label:m.spBundle}]} onChange={switchMode}/>
    <div className="space-y-2" data-testid="promotion-preview-setprice-bundle">
      <div className="flex flex-wrap items-center gap-2 rounded-lg border border-border p-2">
        <span className="min-w-0 break-words text-sm font-medium" data-testid="sp-bundle-name">{bundle?bundleLabel(bundle):m.spBundleNone}</span>
        <OwnerReferencePicker kind="bundle" label={m.spBundle} value={pickerValue} locale={locale} single options={options}
          triggerLabel={m.targetManage} triggerTone="primary" triggerTestId="sp-manage-bundle"
          validateExplicitSelection={bundleRejection}
          onChange={items=>{
            const next=items[0]?previewBundleDefinition(items[0].id):null;
            const same=next?.id===bundle?.id;
            onChange({...reward,bundleOfferIds:next?next.components.map(item=>item.offerId):[],priceMinor:same?reward.priceMinor:0,completeness:"all-of",chooseCount:null,
              design:{...reward.design,bundleId:next?.id,specialPriceQtyCap:reward.design?.specialPriceQtyCap??null}});
          }}/>
        {bundle?<Button type="button" tone="ghost" className="px-2 text-xs text-danger" data-testid="sp-clear-bundle"
          onClick={()=>onChange({...reward,priceMinor:0,bundleOfferIds:[],design:{...reward.design,bundleId:undefined,specialPriceQtyCap:reward.design?.specialPriceQtyCap??null}})}>{m.targetClear}</Button>:null}
      </div>
      {supported?<div className="space-y-2 rounded-lg border border-border p-2" data-testid="sp-bundle-readonly">
        {bundle.structure==="choice"?<p className="text-xs text-muted">{m.spChoiceDefined}: <span className="font-bold text-foreground">{fmt.format(bundle.choiceCount??0)}</span></p>:null}
        <p className="text-[11px] font-bold text-muted">{m.spComponents}</p>
        <div className="space-y-1" data-testid="sp-bundle-components">
          {bundle.components.map(item=><div key={item.offerId} className="flex min-w-0 flex-wrap items-center justify-between gap-2 text-xs">
            <span className="min-w-0 break-words">{labelOf(item.offerId)} × {fmt.format(item.quantity)}</span>
            <span className="shrink-0 font-medium" dir="ltr">{money(item.quantity*item.unitPriceMinor)}</span>
          </div>)}
        </div>
        <div className="border-t border-border pt-2 text-xs font-medium">
          {bundleStructureLabel(bundle.structure,m)}: <span dir="ltr">{fixedTotal!==null?money(fixedTotal):choiceRange?`${money(choiceRange.cheapest)} – ${money(choiceRange.dearest)}`:m.dash}</span>
        </div>
      </div>:null}
      <div className="max-w-xs">
        <Field id={reward.id+"-bundle-price-input"} label={m.spTotalPrice} hint={applicable!==null?money(applicable):undefined}>
          {priceInput(reward.id+"-bundle-price-input",reward.priceMinor,n=>onChange({...reward,priceMinor:n}))}
        </Field>
      </div>
    </div>
  </div>;
}

function bundleStructureLabel(structure: "fixed" | "choice", m: ReturnType<typeof promotionPreviewMessagesFor>): string {
  return structure === "fixed" ? m.spBundleFixedStructure : m.spBundleChoiceStructure;
}

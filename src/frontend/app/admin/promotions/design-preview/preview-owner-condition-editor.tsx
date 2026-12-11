"use client";
import { Button, Checkbox, Input, SearchableSelect, Select } from "../../../../design-system";
import type { PreviewOwnerContext } from "./preview-basic.tsx";
import { PreviewInheritedCurrency, usePreviewCampaignCurrency } from "./preview-currency-context.tsx";
import { previewAlignConditionCurrency, previewNewConditionInCurrency, previewOwnerCurrencyMismatch } from "./preview-currency-model.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import { OwnerCurrencyPicker, OwnerDateInput, OwnerDecimalInput, OwnerNumericBounds, OwnerOperatorSelect, type Locale } from "./preview-owner-condition-controls.tsx";
import { OwnerDynamicSelector } from "./preview-owner-dynamic-selector.tsx";
import { PreviewOwnerOfferSelector } from "./preview-owner-offer-selector.tsx";
import { OWNER_CONDITIONS, ownerMeta, ownerConditionLabel, ownerNewCondition, ownerOperators, ownerHasScope, ownerIsSingle, type OwnerCondition, type OwnerConditionType, type ReferenceKind } from "./preview-owner-conditions.ts";

export function OwnerConditionSelect({value,locale,onChange}:{value:OwnerConditionType|"";locale:Locale;onChange:(value:OwnerConditionType)=>void}) {
  const fa=locale==="fa";
  return <SearchableSelect label={fa?"نوع شرط":"Condition type"} placeholder={fa?"انتخاب نوع شرط":"Select condition type"} searchLabel={fa?"جستجوی شرط":"Search condition"} emptyLabel={fa?"موردی یافت نشد":"No results"} fitViewport value={value} options={OWNER_CONDITIONS.map(row=>({value:row[0],label:row[fa?2:3],searchText:row[2]+" "+row[3]}))} onChange={next=>{if(OWNER_CONDITIONS.some(row=>row[0]===next))onChange(next as OwnerConditionType);}}/>;
}
type Props={value:OwnerCondition;locale:Locale;ownerContext:PreviewOwnerContext;maxDepth:number;remaining:number;onChange:(next:OwnerCondition)=>void;operatorInHeader?:boolean};
export function OwnerConditionEditor({value,locale,ownerContext,maxDepth,remaining,onChange,operatorInHeader=false}:Props) {
  const fa=locale==="fa";
  const family=ownerMeta(value.type)[4];
  const campaignCurrency=usePreviewCampaignCurrency();
  const patch=(next:Partial<OwnerCondition>)=>onChange({...value,...next});
  const operators=ownerOperators(value.type);
  const dynamic=(value.type==="offer"||value.type==="variant");
  const label=ownerConditionLabel(value.type,locale);
  const modeLabel=fa?"نوع انتخاب":"Selection mode";
  return <div className="min-w-0 space-y-3" data-testid={"promotion-owner-condition-"+value.type}>
    <div className={operatorInHeader ? "grid min-w-0 gap-2 sm:max-w-xs" : "grid min-w-0 gap-3 sm:grid-cols-2"}>
      <div className="grid min-w-0 gap-1"><span className="text-sm">{fa?"نوع شرط":"Condition type"}</span>
        <OwnerConditionSelect value={value.type} locale={locale} onChange={type=>onChange(campaignCurrency===undefined?ownerNewCondition(type):previewNewConditionInCurrency(type,campaignCurrency))}/>
      </div>
      {!operatorInHeader && operators.length>0 && value.type!=="offer" && !(value.type==="currency"&&campaignCurrency!==undefined)?<OwnerOperatorSelect value={value.operator} options={operators} locale={locale} onChange={operator=>patch({operator,refs:ownerIsSingle(operator)&&value.refs.length>1?[]:value.refs})}/>:null}
    </div>
    {ownerHasScope(value.type)?<div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <label className="grid gap-1 text-sm"><span>{fa?"محدوده شرط":"Condition scope"}</span>
        <Select value={value.scope} onChange={event=>patch({scope:event.target.value==="seller"?"seller":"store",seller:null,...(value.type==="shipping"?{refs:[]}:{})})}>
          <option value="store">{fa?"کل فروشگاه / پلتفرم":"Entire store / platform"}</option>
          {ownerContext.kind!=="single-store"?<option value="seller">{fa?"یک فروشنده مشخص":"One specific seller"}</option>:null}
        </Select>
      </label>
      {value.scope==="seller"&&ownerContext.kind==="single-store"?<p role="alert" className="text-xs text-danger">{fa?"این محدوده در فروشگاه تک‌فروشنده معتبر نیست؛ کل فروشگاه را انتخاب کنید.":"Seller scope is invalid in SingleStore; select the entire store."}</p>:null}
      {value.scope==="seller"&&ownerContext.kind!=="single-store"?<OwnerReferencePicker kind="seller" single label={fa?"فروشنده":"Seller"} locale={locale} value={value.seller?[value.seller]:[]} onChange={rows=>patch({seller:rows[0]??null,...(value.type==="shipping"?{refs:[]}:{})})}/>:null}
    </div>:null}
    {value.type==="offer"?<PreviewOwnerOfferSelector value={value} locale={locale} maxDepth={maxDepth} remaining={remaining} onChange={onChange} operatorInHeader={operatorInHeader}/>:<>
    {dynamic?<div className="flex flex-wrap items-center gap-2" role="group" aria-label={modeLabel}>
      <span className="text-sm text-muted">{modeLabel}</span>
      <Button type="button" tone={value.mode==="direct"?"primary":"secondary"} aria-pressed={value.mode==="direct"} onClick={()=>patch({mode:"direct"})}>{fa?"مستقیم":"Direct"}</Button>
      <Button type="button" tone={value.mode==="dynamic"?"primary":"secondary"} aria-pressed={value.mode==="dynamic"} disabled={value.mode!=="dynamic"&&(remaining<=0||maxDepth<1)} onClick={()=>patch({mode:"dynamic"})}>{fa?"پویا":"Dynamic"}</Button>
    </div>:null}
    {family==="reference"?(value.type==="currency"&&campaignCurrency!==undefined?<PreviewInheritedCurrency code={campaignCurrency} mismatch={previewOwnerCurrencyMismatch(value,campaignCurrency)} repair={()=>onChange(previewAlignConditionCurrency(value,campaignCurrency))}/>:dynamic&&value.mode==="dynamic"?
      <OwnerDynamicSelector value={value.selector} type={value.type as "offer"|"variant"} locale={locale} maxDepth={maxDepth} remaining={remaining} onChange={selector=>patch({selector})}/>:
      <OwnerReferencePicker key={value.type+":"+value.scope+":"+(value.seller?.id??"")} kind={value.type as ReferenceKind} sellerId={value.type==="shipping"&&value.scope==="seller"?value.seller?.id:undefined} label={label} value={value.refs} single={ownerIsSingle(value.operator)} locale={locale} onChange={refs=>patch({refs})}/>):null}
    </>}
    {value.type==="category"?<Checkbox label={fa?"شامل زیردسته‌ها نیز باشد":"Include descendants"} checked={value.includeDescendants} onChange={event=>patch({includeDescendants:event.target.checked})}/>:null}
    {family==="history"?<div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <label className="grid gap-1 text-sm"><span>{fa?"بازه سابقه خرید":"Purchase history period"}</span>
        <Select value={value.history} onChange={event=>patch({history:event.target.value as OwnerCondition["history"]})}>
          <option value="all">{fa?"تمام سابقه":"All history"}</option>
          <option value="days">{fa?"تعداد روز گذشته":"Last N days"}</option>
          <option value="dates">{fa?"از تاریخ تا تاریخ":"Date range"}</option>
        </Select>
      </label>
      {value.history==="days"?<OwnerDecimalInput label={fa?"تعداد روز":"Number of days"} whole value={value.days} locale={locale} onChange={days=>patch({days})}/>:null}
      {value.history==="dates"?<div className="grid gap-3 sm:col-span-2 sm:grid-cols-2">
        <OwnerDateInput id="history-from" label={fa?"از تاریخ":"Start date"} value={value.dateFrom} locale={locale} onChange={dateFrom=>patch({dateFrom})}/>
        <OwnerDateInput id="history-to" label={fa?"تا تاریخ":"End date"} value={value.dateTo} locale={locale} onChange={dateTo=>patch({dateTo})}/>
      </div>:null}
    </div>:null}
    {value.type==="historyAmount"||value.type==="cartAmount"?(campaignCurrency!==undefined?<PreviewInheritedCurrency code={campaignCurrency} mismatch={previewOwnerCurrencyMismatch(value,campaignCurrency)} repair={()=>onChange(previewAlignConditionCurrency(value,campaignCurrency))}/>:<OwnerCurrencyPicker value={value.currency} locale={locale} onChange={currency=>patch({currency})}/>):null}
    {value.type==="cartWeight"?<label className="grid gap-1 text-sm"><span>{fa?"واحد وزن":"Weight unit"}</span>
      <Select value={value.weightUnit} onChange={event=>patch({weightUnit:event.target.value==="g"?"g":"kg"})}><option value="kg">{fa?"کیلوگرم":"Kilogram"}</option><option value="g">{fa?"گرم":"Gram"}</option></Select>
    </label>:null}
    {family==="quantity"?<div className="space-y-3">
      <label className="grid gap-1 text-sm"><span>{fa?"نوع مرجع":"Reference type"}</span>
        <Select value={value.itemKind} onChange={event=>patch({itemKind:event.target.value==="variant"?"variant":"product",refs:[]})}><option value="product">{fa?"کالا":"Product"}</option><option value="variant">{fa?"وارینت":"Variant"}</option></Select>
      </label>
      <OwnerReferencePicker kind={value.itemKind} label={fa?"اقلام مشمول قانون":"Qualifying items"} value={value.refs} locale={locale} onChange={refs=>patch({refs})}/>
      <p className="text-xs text-muted">{fa?"مجموع تعداد خرید اقلام انتخاب‌شده؛ کالاهای هدیه محاسبه نمی‌شوند.":"Sum purchased quantity of selected items; gifts are excluded."}</p>
    </div>:null}
    {family==="history"||family==="cart"||family==="quantity"?<OwnerNumericBounds operator={value.operator} from={value.from} to={value.to} locale={locale} whole={value.type==="historyCount"||value.type==="cartLines"} onChange={(from,to)=>patch({from,to})}/>:null}
    {family==="clock"?<div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <label className="grid gap-1 text-sm"><span>{fa?"ساعت شروع":"Start time"}</span><Input type="time" dir="ltr" value={value.startTime} onChange={event=>patch({startTime:event.target.value})}/></label>
      <label className="grid gap-1 text-sm"><span>{fa?"ساعت پایان":"End time"}</span><Input type="time" dir="ltr" value={value.endTime} onChange={event=>patch({endTime:event.target.value})}/></label>
      {value.startTime&&value.endTime&&value.endTime<value.startTime?<p className="text-xs text-muted sm:col-span-2">{fa?"بازه از نیمه‌شب عبور می‌کند.":"Range crosses midnight."}</p>:null}
    </div>:null}
  </div>;
}

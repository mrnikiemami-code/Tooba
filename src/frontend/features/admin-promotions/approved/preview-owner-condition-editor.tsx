"use client";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { useState } from "react";
import { Button, Checkbox, Input, SearchableSelect, Select } from "../../../design-system";
import type { PreviewOwnerContext } from "./preview-basic.tsx";
import { PreviewInheritedCurrency, usePreviewCampaignCurrency } from "./preview-currency-context.tsx";
import { previewAlignConditionCurrency, previewOwnerCurrencyMismatch } from "./preview-currency-model.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import { previewQuantityConditionAvailable, previewQuantityRowsMatchScope } from "./preview-quantity-condition.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { OwnerCurrencyPicker, OwnerDateInput, OwnerDecimalInput, OwnerNumericBounds, type Locale } from "./preview-owner-condition-controls.tsx";
import { OwnerDynamicSelector } from "./preview-owner-dynamic-selector.tsx";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import { PreviewOwnerOfferSelector } from "./preview-owner-offer-selector.tsx";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { OWNER_CONDITIONS, OWNER_PRODUCT_QUANTITY_LIMIT, OWNER_PRODUCT_QUANTITY_PAGE_SIZE, OWNER_PRODUCT_QUANTITY_MAX_VALUE, ownerMeta, ownerConditionLabel, ownerHasScope, ownerIsSingle, type OwnerCondition, type OwnerConditionType, type ReferenceKind } from "./preview-owner-conditions.ts";

const ITEM_IDENTIFYING_TYPES: ReadonlySet<string> = new Set(["offer", "variant", "brand", "category", "seller", "market"]);

export function OwnerConditionSelect({value,locale,allowQuantityCondition=false,onChange}:{value:OwnerConditionType|"";locale:Locale;allowQuantityCondition?:boolean;onChange:(value:OwnerConditionType)=>void}) {

  const visible = OWNER_CONDITIONS.filter(row=>row[0]!=="currency"&&!ITEM_IDENTIFYING_TYPES.has(row[0])&&(row[0]!=="qualifyingQuantity"||allowQuantityCondition));
  return <SearchableSelect label={promotionPreviewOwnerText(locale, "conditionType")} placeholder={promotionPreviewOwnerText(locale, "selectConditionType")} searchLabel={promotionPreviewOwnerText(locale, "searchCondition")} emptyLabel={promotionPreviewOwnerText(locale, "noResults")} fitViewport value={value} options={visible.map(row=>({value:row[0],label:ownerConditionLabel(row[0],locale),searchText:ownerConditionLabel(row[0],locale)+" "+row[2]+" "+row[3]}))} onChange={next=>{if(next!=="currency"&&!ITEM_IDENTIFYING_TYPES.has(next)&&visible.some(row=>row[0]===next))onChange(next as OwnerConditionType);}}/>;
}
type Props={value:OwnerCondition;locale:Locale;ownerContext:PreviewOwnerContext;maxDepth:number;remaining:number;onChange:(next:OwnerCondition)=>void;quantityState?:ItemScopeResolutionState;onRepairQuantity?:()=>void};
export function OwnerConditionEditor({value,locale,ownerContext,maxDepth,remaining,onChange,quantityState,onRepairQuantity}:Props) {

  const registry=useRegistryLocale();
  const operational = usePromotionPartnerRuntime().kind === "operational";
  const pm=promotionPreviewMessagesFor(registry.locale.culture);
  const family=ownerMeta(value.type)[4];
  const quantityFormat = new Intl.NumberFormat(registry.locale.culture, { useGrouping: false });
  const [quantityPage, setQuantityPage] = useState(0);
  const quantityRows = value.type === "qualifyingQuantity" ? (value.productQuantities ?? []) : [];
  const quantityScopeCount = quantityState?.status === "ready" && quantityState.result.status === "valid"
    ? quantityState.result.productCount : null;
  const quantityScopePending = quantityState?.status === "loading";
  const quantityScopeMessage = quantityScopePending ? pm.quantityScopePending
    : quantityScopeCount !== null && quantityScopeCount > OWNER_PRODUCT_QUANTITY_LIMIT
      ? promotionPreviewText(pm.quantityScopeTooMany, { limit: quantityFormat.format(OWNER_PRODUCT_QUANTITY_LIMIT), count: quantityFormat.format(quantityScopeCount) })
      : pm.quantityScopeBlocked;
  const quantityPages = Math.max(1, Math.ceil(quantityRows.length / OWNER_PRODUCT_QUANTITY_PAGE_SIZE));
  const currentQuantityPage = Math.min(quantityPage, quantityPages - 1);
  const visibleQuantityRows = quantityRows.slice(currentQuantityPage * OWNER_PRODUCT_QUANTITY_PAGE_SIZE, (currentQuantityPage + 1) * OWNER_PRODUCT_QUANTITY_PAGE_SIZE);
  const campaignCurrency=usePreviewCampaignCurrency();
  const patch=(next:Partial<OwnerCondition>)=>onChange({...value,...next});
  const dynamic=(value.type==="offer"||value.type==="variant");
  const label=ownerConditionLabel(value.type,locale);
  const modeLabel=promotionPreviewOwnerText(locale, "selectionMode");
  // The condition type is fixed by the add workflow and shown in the shared header; this editor edits parameters only.
  return <div className="min-w-0 space-y-3" data-testid={"promotion-owner-condition-"+value.type}>
    {ownerHasScope(value.type)?<div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <label className="grid gap-1 text-sm"><span>{promotionPreviewOwnerText(locale, "conditionScope")}</span>
        <Select value={value.scope} onChange={event=>patch({scope:event.target.value==="seller"?"seller":"store",seller:null,...(value.type==="shipping"?{refs:[]}:{})})}>
          <option value="store">{promotionPreviewOwnerText(locale, "entireStorePlatform")}</option>
          {ownerContext.kind!=="single-store"?<option value="seller">{promotionPreviewOwnerText(locale, "oneSpecificSeller")}</option>:null}
        </Select>
      </label>
      {value.scope==="seller"&&ownerContext.kind==="single-store"?<p role="alert" className="text-xs text-danger">{promotionPreviewOwnerText(locale, "sellerScopeIsInvalidInSingleStoreSelect")}</p>:null}
      {value.scope==="seller"&&ownerContext.kind!=="single-store"?<OwnerReferencePicker kind="seller" single label={promotionPreviewOwnerText(locale, "seller")} locale={locale} value={value.seller?[value.seller]:[]} onChange={rows=>patch({seller:rows[0]??null,...(value.type==="shipping"?{refs:[]}:{})})}/>:null}
    </div>:null}
    {value.type==="offer"?<PreviewOwnerOfferSelector value={value} locale={locale} maxDepth={maxDepth} remaining={remaining} onChange={onChange} operatorInHeader/>:<>
    {dynamic?<div className="flex flex-wrap items-center gap-2" role="group" aria-label={modeLabel}>
      <span className="text-sm text-muted">{modeLabel}</span>
      <Button type="button" tone={value.mode==="direct"?"primary":"secondary"} aria-pressed={value.mode==="direct"} onClick={()=>patch({mode:"direct"})}>{promotionPreviewOwnerText(locale, "direct")}</Button>
      <Button type="button" tone={value.mode==="dynamic"?"primary":"secondary"} aria-pressed={value.mode==="dynamic"} disabled={value.type==="variant"&&operational||value.mode!=="dynamic"&&(remaining<=0||maxDepth<1)} onClick={()=>patch({mode:"dynamic"})}>{promotionPreviewOwnerText(locale, "dynamic")}</Button>
    </div>:null}
    {family==="reference"?(value.type==="currency"&&campaignCurrency!==undefined?<PreviewInheritedCurrency code={campaignCurrency} mismatch={previewOwnerCurrencyMismatch(value,campaignCurrency)} repair={()=>onChange(previewAlignConditionCurrency(value,campaignCurrency))}/>:dynamic&&value.mode==="dynamic"?
      <OwnerDynamicSelector value={value.selector} type={value.type as "offer"|"variant"} locale={locale} maxDepth={maxDepth} remaining={remaining} onChange={selector=>patch({selector})}/>:
      <OwnerReferencePicker key={value.type+":"+value.scope+":"+(value.seller?.id??"")} kind={value.type as ReferenceKind} sellerId={value.type==="shipping"&&value.scope==="seller"?value.seller?.id:undefined} label={label} value={value.refs} single={ownerIsSingle(value.operator)} locale={locale} onChange={refs=>patch({refs})}/>):null}
    </>}
    {value.type==="category"?<Checkbox label={promotionPreviewOwnerText(locale, "includeDescendants")} checked={value.includeDescendants} onChange={event=>patch({includeDescendants:event.target.checked})}/>:null}
    {family==="history"?<div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <label className="grid gap-1 text-sm"><span>{promotionPreviewOwnerText(locale, "purchaseHistoryPeriod")}</span>
        <Select value={value.history} onChange={event=>patch({history:event.target.value as OwnerCondition["history"]})}>
          <option value="all">{promotionPreviewOwnerText(locale, "allHistory")}</option>
          <option value="days">{promotionPreviewOwnerText(locale, "lastNDays")}</option>
          <option value="dates">{promotionPreviewOwnerText(locale, "dateRange")}</option>
        </Select>
      </label>
      {value.history==="days"?<OwnerDecimalInput label={promotionPreviewOwnerText(locale, "numberOfDays")} whole value={value.days} locale={locale} onChange={days=>patch({days})}/>:null}
      {value.history==="dates"?<div className="grid gap-3 sm:col-span-2 sm:grid-cols-2">
        <OwnerDateInput id="history-from" label={promotionPreviewOwnerText(locale, "startDate")} value={value.dateFrom} locale={locale} onChange={dateFrom=>patch({dateFrom})}/>
        <OwnerDateInput id="history-to" label={promotionPreviewOwnerText(locale, "endDate")} value={value.dateTo} locale={locale} onChange={dateTo=>patch({dateTo})}/>
      </div>:null}
    </div>:null}
    {value.type==="historyAmount"||value.type==="cartAmount"?(campaignCurrency!==undefined?<PreviewInheritedCurrency code={campaignCurrency} mismatch={previewOwnerCurrencyMismatch(value,campaignCurrency)} repair={()=>onChange(previewAlignConditionCurrency(value,campaignCurrency))}/>:<OwnerCurrencyPicker value={value.currency} locale={locale} onChange={currency=>patch({currency})}/>):null}
    {value.type==="cartWeight"?<label className="grid gap-1 text-sm"><span>{promotionPreviewOwnerText(locale, "weightUnit")}</span>
      <Select value={value.weightUnit} onChange={event=>patch({weightUnit:event.target.value==="g"?"g":"kg"})}><option value="kg">{promotionPreviewOwnerText(locale, "kilogram")}</option><option value="g">{promotionPreviewOwnerText(locale, "gram")}</option></Select>
    </label>:null}
    {family==="quantity"?<div className="space-y-2" data-testid="owner-quantity-scope">
      {value.type==="qualifyingQuantity"?<>
        {Array.isArray(value.productQuantities)&&value.operator==="gte"?<>
          {previewQuantityConditionAvailable(quantityState ?? null) && !previewQuantityRowsMatchScope(quantityRows, quantityState)
            ? <div className="space-y-2"><p role="alert" className="rounded-lg border border-danger/40 bg-danger/5 px-3 py-2 text-sm text-danger">{pm.quantityRowsOutOfSync}</p>
              {onRepairQuantity ? <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="owner-quantity-repair" onClick={onRepairQuantity}>{pm.quantityRepairAction}</Button> : null}</div> : null}
          {quantityRows.length > OWNER_PRODUCT_QUANTITY_LIMIT || (!previewQuantityConditionAvailable(quantityState ?? null) && quantityState !== undefined)
            ? <p role={quantityScopePending ? "status" : "alert"} className={`rounded-lg border px-3 py-2 text-sm ${quantityScopePending ? "border-border bg-secondary/30 text-muted" : "border-danger/40 bg-danger/5 text-danger font-medium"}`} data-testid="owner-quantity-blocked">{quantityScopeMessage}</p>
            : <div className="w-full min-w-0 overflow-hidden rounded-xl border border-border bg-surface" data-testid="owner-quantity-products" data-page={currentQuantityPage + 1} data-pages={quantityPages}>
                <div className="grid grid-cols-[minmax(0,1fr)_6rem] items-center gap-3 border-b border-border bg-secondary/30 px-3 py-2 text-xs font-semibold text-muted">
                  <span>{pm.itemsColProduct}</span><span className="text-center">{pm.fixedCombinationQuantityLabel}</span>
                </div>
                {visibleQuantityRows.map(row=><div key={row.productId} className="grid min-w-0 grid-cols-[minmax(0,1fr)_6rem] items-center gap-3 border-b border-border px-3 py-2 last:border-b-0" data-testid={"owner-quantity-row-"+row.productId}>
                  <span className="min-w-0 break-words text-sm">{row.productName || pm.quantityUnknownProduct}</span>
                  <Input type="text" inputMode="numeric" dir="ltr" className="!w-full !min-h-9 text-center tabular-nums" aria-label={row.productName || pm.quantityUnknownProduct} data-testid={"owner-quantity-input-"+row.productId}
                    value={row.quantity===null||row.quantity===undefined?"":quantityFormat.format(row.quantity)} placeholder="—"
                    onChange={event=>{const digits=event.target.value.replace(/[۰-۹]/g,d=>String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g,d=>String("٠١٢٣٤٥٦٧٨٩".indexOf(d)));if(!/^\d*$/.test(digits))return;const n=digits===""?null:Number(digits);if(n!==null&&(!Number.isSafeInteger(n)||n>OWNER_PRODUCT_QUANTITY_MAX_VALUE))return;patch({productQuantities:value.productQuantities!.map(item=>item.productId===row.productId?{...item,quantity:n}:item)});}}/>
                </div>)}
                {quantityPages > 1 ? <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border bg-secondary/20 px-3 py-2" data-testid="owner-quantity-pagination">
                  <span className="text-xs text-muted tabular-nums">{promotionPreviewText(pm.fixedCombinationProductCount, { count: quantityFormat.format(quantityRows.length) })}</span>
                  <div className="flex items-center gap-2">
                    <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" disabled={currentQuantityPage === 0} onClick={()=>setQuantityPage(currentQuantityPage-1)} data-testid="owner-quantity-prev">{pm.fixedCombinationPrev}</Button>
                    <span className="text-xs text-muted tabular-nums" data-testid="owner-quantity-page">{promotionPreviewText(pm.fixedCombinationPage, { page: quantityFormat.format(currentQuantityPage+1), pages: quantityFormat.format(quantityPages) })}</span>
                    <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" disabled={currentQuantityPage >= quantityPages-1} onClick={()=>setQuantityPage(currentQuantityPage+1)} data-testid="owner-quantity-next">{pm.fixedCombinationNext}</Button>
                  </div>
                </div> : null}
              </div>}
        </>:<div className="space-y-2" data-testid="owner-quantity-legacy">
          <p role="status" className="rounded-lg border border-border bg-secondary/30 p-2 text-xs text-muted">{pm.quantityLegacyRepair}</p>
          {onRepairQuantity?<Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="owner-quantity-repair" disabled={!previewQuantityConditionAvailable(quantityState ?? null)} onClick={onRepairQuantity}>{pm.quantityRepairAction}</Button>:null}
        </div>}
      </>:<p className="text-xs text-muted">{pm.quantityScopeBlocked}</p>}
    </div>:null}
    {(family==="history"||family==="cart"||family==="quantity")&&value.type!=="qualifyingQuantity"?<OwnerNumericBounds operator={value.operator} from={value.from} to={value.to} locale={locale} whole={value.type==="historyCount"||value.type==="cartLines"} onChange={(from,to)=>patch({from,to})}/>:null}
    {family==="clock"?<div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <label className="grid gap-1 text-sm"><span>{promotionPreviewOwnerText(locale, "startTime")}</span><Input type="time" dir="ltr" value={value.startTime} onChange={event=>patch({startTime:event.target.value})}/></label>
      <label className="grid gap-1 text-sm"><span>{promotionPreviewOwnerText(locale, "endTime")}</span><Input type="time" dir="ltr" value={value.endTime} onChange={event=>patch({endTime:event.target.value})}/></label>
      {value.startTime&&value.endTime&&value.endTime<value.startTime?<p className="text-xs text-muted sm:col-span-2">{promotionPreviewOwnerText(locale, "rangeCrossesMidnight")}</p>:null}
    </div>:null}
  </div>;
}

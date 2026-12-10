"use client";

import { Badge, Button, Card, Field, Input, SearchableSelect, Textarea } from "../../../../design-system";
import { JalaliDatePicker } from "../../../../design-system/app-data-grid/jalali-date-picker";
import dayjs from "dayjs";
import { previewLocaleLanguageId, PREVIEW_STORE_CURRENCY, type PreviewCampaign, type PreviewLocale } from "./preview-model.ts";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_SELLERS } from "./preview-fixtures.ts";
import { previewChoiceOptions } from "./preview-choice.tsx";
import { previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";
import type { AdminOfferCurrencyOption } from "../../offers/admin-offer-api";

function PreviewDateTime({label, value, locale, onChange, id}: {label:string; value:string; locale:PreviewLocale; onChange:(iso:string)=>void; id:string}) {
  const date=dayjs(value);
  const valid=Boolean(value)&&date.isValid();
  if(locale==="en") return <Field id={id} label={label}><Input type="datetime-local" value={valid?date.format("YYYY-MM-DDTHH:mm"):""} onChange={e=>{const next=dayjs(e.target.value);onChange(e.target.value&&next.isValid()?next.toISOString():"");}} /></Field>;
  return <div className="min-w-0 space-y-1" data-testid={id}>
    <span className="block text-sm font-medium">{label}</span>
    <div className="grid min-w-0 grid-cols-[minmax(0,1fr)_minmax(0,6.5rem)] gap-2">
      <JalaliDatePicker value={valid?value:undefined} locale="fa" ariaLabel={label+" (شمسی)"} onChange={iso=>{
        if(!iso){onChange("");return;}
        const next=dayjs(iso).hour(valid?date.hour():0).minute(valid?date.minute():0).second(0).millisecond(0);
        onChange(next.isValid()?next.toISOString():"");
      }} />
      <Input type="time" dir="ltr" aria-label={label+" — ساعت"} disabled={!valid} value={valid?date.format("HH:mm"):""} onChange={e=>{
        const [hour,minute]=e.target.value.split(":").map(Number);
        if(valid&&e.target.value&&Number.isFinite(hour)&&Number.isFinite(minute))onChange(date.hour(hour).minute(minute).second(0).millisecond(0).toISOString());
      }} />
    </div>
  </div>;
}

export type PreviewOwnerContext = { kind:"single-store" } | { kind:"marketplace-seller"; sellerId:string } | { kind:"marketplace-admin" };

export function PreviewBasic({campaign, description, locale, messages, errors, onPatch, onDescriptionChange, ownerContext, currencies, currencyStatus, onRetryCurrencies}:{
 campaign:PreviewCampaign; description:string; locale:PreviewLocale; messages:PreviewMessages; errors:readonly string[];
 onPatch:(patch:Partial<PreviewCampaign>)=>void; onDescriptionChange:(value:string)=>void;
 ownerContext:PreviewOwnerContext; currencies:readonly AdminOfferCurrencyOption[]; currencyStatus:"loading"|"ready"|"unavailable"; onRetryCurrencies:()=>void;
}) {
  const fa=locale==="fa";
  const lang=previewLocaleLanguageId(locale);
  const registry=useRegistryLocale();
  const previewMessagesForRegistry=promotionPreviewMessagesFor(registry.locale.culture);
  // Shared multilingual input for customer-facing campaign content only: stable registry language IDs,
  // with the old fixture keys used solely as a display fallback until the field is edited.
  const languages=registry.languages.filter(row=>row.active);
  const languageKey=(row:{languageId?:string;culture:string})=>row.languageId??row.culture;
  const legacyKey=(row:{culture:string})=>row.culture.toLowerCase().startsWith("fa")?"lang-fa":"lang-en";
  const nameValue=(row:{languageId?:string;culture:string})=>campaign.names[languageKey(row)]??campaign.names[legacyKey(row)]??"";
  const currency=campaign.currencyCode??PREVIEW_STORE_CURRENCY;
  return <section className="min-w-0" data-testid="promotion-preview-basic">
    <Card className="!p-4">
      <div className="grid min-w-0 gap-4 sm:grid-cols-2">
        <div className="grid min-w-0 gap-3 sm:col-span-2 sm:grid-cols-[minmax(0,3fr)_minmax(0,1fr)] sm:items-end">
          {languages.length>0?<div className="grid min-w-0 gap-2 sm:grid-cols-3" data-testid="promotion-preview-names">
            {languages.map(row=><Field key={languageKey(row)} id={"preview-name-"+languageKey(row)} label={(fa?"نام کمپین":"Campaign name")+" — "+(row.nativeName??row.code)}>
              <Input value={nameValue(row)} dir={row.direction==="rtl"?"rtl":"ltr"} data-testid={"promotion-preview-name-"+languageKey(row)} onChange={e=>onPatch({names:{...campaign.names,[languageKey(row)]:e.target.value}})} />
            </Field>)}
          </div>:<Field id="preview-name" label={fa?"نام کمپین *":"Campaign name *"}><Input value={campaign.names[lang]??""} onChange={e=>onPatch({names:{...campaign.names,[lang]:e.target.value}})} /></Field>}
          <div className="space-y-1">
            <span className="block text-sm font-medium">{messages.statusVersionLabel}</span>
            <div className="flex min-h-11 flex-wrap items-center gap-2 rounded-ds border border-border bg-secondary/40 px-3">
              <Badge tone={previewStatusTone(campaign.status)}>{previewStatusLabel(campaign.status,locale)}</Badge><span dir="ltr" className="text-sm tabular-nums">v{campaign.version}</span>
            </div>
          </div>
        </div>
        <div className={ownerContext.kind==="marketplace-admin"?"min-w-0 space-y-1":"min-w-0 space-y-1 sm:col-span-2"}>
          <span className="block text-sm font-medium">{messages.currencyLabel} *</span>
          <SearchableSelect label={messages.currencyLabel} placeholder={fa?"انتخاب ارز":"Select currency"} searchLabel={fa?"جستجوی ارز":"Search currency"} emptyLabel={messages.choiceEmpty} value={currency} options={currencies.map(row=>({value:row.code,label:(fa?row.nativeName:row.englishName)+" — "+row.code,searchText:row.code+" "+row.nativeName+" "+row.englishName}))} onChange={code=>onPatch({currencyCode:code})} disabled={currencyStatus!=="ready"} loading={currencyStatus==="loading"} fitViewport testId="promotion-preview-currency" />
          {currencyStatus==="unavailable"?<div className="flex items-center gap-2 text-xs text-muted"><span>{fa?"مرجع ارز در دسترس نیست.":"Currency reference unavailable."}</span><Button type="button" tone="ghost" onClick={onRetryCurrencies}>{fa?"تلاش مجدد":"Retry"}</Button></div>:null}
          {currency&&currency!==PREVIEW_STORE_CURRENCY?<p className="text-xs text-muted">{fa?"سبد نمونه ریالی است؛ شبیه‌سازی ارز دیگر بدون سبد هم‌ارز انجام نمی‌شود.":"Sample carts are IRR; other currencies require a matching cart."}</p>:null}
        </div>
        {ownerContext.kind==="marketplace-admin"?<div className="min-w-0 space-y-1">
          <span className="block text-sm font-medium">{messages.ownerLabel}</span>
          <SearchableSelect label={messages.ownerLabel} placeholder={fa?"انتخاب مالک":"Select owner"} searchLabel={fa?"جستجوی فروشنده":"Search seller"} emptyLabel={messages.choiceEmpty} fitViewport value={campaign.ownerSellerId??""} options={[{value:"",label:fa?"پلتفرم":"Platform"},...previewChoiceOptions(PREVIEW_SELLERS,locale)]} onChange={id=>onPatch({ownerSellerId:id||null})} testId="promotion-preview-owner" />
          <p className="text-xs text-muted">{fa?"مالک نمونه؛ مستقل از دامنه و تأمین مالی":"Sample owner; independent of scope and funding"}</p>
        </div>:null}
        <PreviewDateTime id="preview-start" label={messages.startLabel+" *"} value={campaign.validFrom} locale={locale} onChange={validFrom=>onPatch({validFrom})}/>
        <PreviewDateTime id="preview-end" label={messages.endLabel+" *"} value={campaign.validTo} locale={locale} onChange={validTo=>onPatch({validTo})}/>
        <div className="sm:col-span-2"><Field id="preview-description" label={messages.descriptionLabel}><Textarea value={description} onChange={e=>onDescriptionChange(e.target.value)}/></Field></div>
        <div className="min-w-0 space-y-1 sm:col-span-2" data-testid="preview-combination">
          <label className="inline-flex items-center gap-2 text-sm font-medium">
            <input type="checkbox" className="h-4 w-4" checked={campaign.combinableWithCampaigns === true} onChange={e=>onPatch({combinableWithCampaigns: e.target.checked})} />
            {previewMessagesForRegistry.combinable}
          </label>
          <p className="text-xs text-muted">{previewMessagesForRegistry.combinableHint}</p>
          <p className="text-xs text-warning">{previewMessagesForRegistry.combinablePending}</p>
        </div>
      </div>
      {errors.length>0?<ul className="mt-3 space-y-1" role="alert">{errors.map(error=><li key={error} className="text-xs text-danger">{error}</li>)}</ul>:null}
    </Card>
  </section>;
}

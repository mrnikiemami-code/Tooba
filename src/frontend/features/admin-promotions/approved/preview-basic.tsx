"use client";

import { promotionCurrencyReferenceLabel } from "../../../lib/i18n/promotion-resource-resolver.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { useState } from "react";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { Badge, Button, Card, Field, Input, SearchableSelect, Select, Textarea } from "../../../design-system";
import { JalaliDatePicker } from "../../../design-system/app-data-grid/jalali-date-picker";
import dayjs from "dayjs";
import { PREVIEW_STORE_CURRENCY, previewRegistryLanguageKey, previewRegistryNameValue, previewRegistryNamePatch, type PreviewCampaign, type PreviewLocale } from "./preview-model.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { previewCampaignCurrencyLocked } from "./preview-currency-model.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import { isItemScopeGuid } from "../index.ts";
import { previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";
import type { AdminOfferCurrencyOption } from "../../../app/admin/offers/admin-offer-api";

function PreviewDateTime({label, value, jalali, onChange, id}: {label:string; value:string; jalali:boolean; onChange:(iso:string)=>void; id:string}) {
  const date=dayjs(value);
  const valid=Boolean(value)&&date.isValid();
  if(!jalali) return <Field id={id} label={label}><Input type="datetime-local" value={valid?date.format("YYYY-MM-DDTHH:mm"):""} onChange={e=>{const next=dayjs(e.target.value);onChange(e.target.value&&next.isValid()?next.toISOString():"");}} /></Field>;
  return <div className="min-w-0 space-y-1" data-testid={id}>
    <span className="block text-sm font-medium">{label}</span>
    <div className="grid min-w-0 grid-cols-[minmax(0,1fr)_minmax(8.5rem,auto)] gap-2">
      <JalaliDatePicker value={valid?value:undefined} locale="fa" ariaLabel={label+" (شمسی)"} onChange={iso=>{
        if(!iso){onChange("");return;}
        const next=dayjs(iso).hour(valid?date.hour():0).minute(valid?date.minute():0).second(0).millisecond(0);
        onChange(next.isValid()?next.toISOString():"");
      }} />
      <Input type="time" dir="ltr" className="min-w-[8.5rem]" aria-label={label+" — ساعت"} disabled={!valid} value={valid?date.format("HH:mm"):""} onChange={e=>{
        const [hour,minute]=e.target.value.split(":").map(Number);
        if(valid&&e.target.value&&Number.isFinite(hour)&&Number.isFinite(minute))onChange(date.hour(hour).minute(minute).second(0).millisecond(0).toISOString());
      }} />
    </div>
  </div>;
}

export type PreviewOwnerContext = { kind:"single-store" } | { kind:"marketplace-seller"; sellerId:string } | { kind:"marketplace-admin" };

/**
 * Real campaign-owner seller selection. Uses the existing bounded, searchable, paginated seller
 * reference dialog (potential thousands of sellers; ≤20 per page; no full preload) instead of a
 * fixture dropdown. The stored owner is the seller's exact GUID; its display name is re-resolved
 * by id so a locale/tab switch or reopen never shows a raw UUID or a fabricated name.
 */
export function CampaignOwnerScopeField({ownerId, locale, messages, onOwnerChange, previewMessages}:{
  ownerId:string|null; locale:PreviewLocale; messages:PreviewMessages;
  onOwnerChange:(ownerId:string|null)=>void; previewMessages:ReturnType<typeof promotionPreviewMessagesFor>;
}) {
  const resolved = useSellerDisplayNames(ownerId && isItemScopeGuid(ownerId) ? [ownerId] : [], locale);
  const ownerRefs: OwnerRef[] = ownerId ? [{ id: ownerId, label: resolved[ownerId] ?? previewMessages.basicSellerOwner, source: resolved[ownerId] ? "reference" : "unavailable" }] : [];
  const onChange = (rows: OwnerRef[]) => {
    const row = rows[0];
    if (!row) onOwnerChange(null);
    else if (row.source === "reference" && isItemScopeGuid(row.id)) onOwnerChange(row.id.toLowerCase());
  };
  return <div className="min-w-0 space-y-1">
    <span className="block text-sm font-medium">{messages.ownerLabel}</span>
    <div className="flex min-w-0 flex-wrap items-center gap-2">
      <div className="min-w-0">
        <OwnerReferencePicker kind="seller" single label={messages.ownerLabel} locale={locale} value={ownerRefs} onChange={onChange} triggerLabel={ownerId ? resolved[ownerId] ?? previewMessages.fundingPayerSeller : previewMessages.fundingPayerSeller} triggerTone={ownerId ? "primary" : "secondary"} triggerTestId="promotion-preview-owner" />
      </div>
      <Button type="button" tone={ownerId ? "secondary" : "primary"} aria-pressed={!ownerId} onClick={()=>{if(ownerId)onOwnerChange(null);}} data-testid="promotion-preview-owner-platform">{previewMessages.fundingPayerPlatform}</Button>
    </div>
    <p className="text-xs text-muted">{previewMessages.basicOwnerHint}</p>
  </div>;
}

/** Marketplace operational scope control: switches the authorized campaign grid itself, with no seller picker dialog. */
export function CampaignOwnershipScopeField({scope, locale, messages, onScopeChange, previewMessages}:{
  scope:"platform"|"seller-owned"; locale:PreviewLocale; messages:PreviewMessages;
  onScopeChange:(scope:"platform"|"seller-owned")=>void; previewMessages:ReturnType<typeof promotionPreviewMessagesFor>;
}) {
  return <div className="min-w-0 space-y-1">
    <span className="block text-sm font-medium">{messages.ownerLabel}</span>
    <div role="group" aria-label={messages.ownerLabel} className="flex min-w-0 flex-wrap items-center gap-2">
      <Button type="button" tone={scope==="seller-owned"?"primary":"secondary"} aria-pressed={scope==="seller-owned"} onClick={()=>onScopeChange("seller-owned")} data-testid="promotion-preview-owner">{promotionPreviewOwnerText(locale,"sellerOwnershipScope")}</Button>
      <Button type="button" tone={scope==="platform"?"primary":"secondary"} aria-pressed={scope==="platform"} onClick={()=>onScopeChange("platform")} data-testid="promotion-preview-owner-platform">{previewMessages.fundingPayerPlatform}</Button>
    </div>
    <p className="text-xs text-muted">{promotionPreviewOwnerText(locale,"sellerOwnershipScopeHint")}</p>
  </div>;
}

/** Seller-owned / single-store campaigns are locked to the context's real identity; never editable and
 * never a fixture label — a real seller GUID re-resolves its name, otherwise the exact ID is retained. */
function FixedOwnerField({kind, sellerId, locale, messages, previewMessages}:{
  kind:"single-store"|"marketplace-seller"|"marketplace-admin"; sellerId:string|null; locale:PreviewLocale; messages:PreviewMessages;
  previewMessages:ReturnType<typeof promotionPreviewMessagesFor>;
}) {
  const resolved = useSellerDisplayNames(sellerId && isItemScopeGuid(sellerId) ? [sellerId] : [], locale);
  const label = kind==="single-store"
    ? previewMessages.basicStoreOwner
    : sellerId ? (resolved[sellerId] ?? previewMessages.basicSellerOwner)
      : kind === "marketplace-admin" ? previewMessages.fundingPayerPlatform : previewMessages.basicSellerOwner;
  return <div className="min-w-0 space-y-1">
    <Field id="preview-fixed-owner" label={messages.ownerLabel}>
      <div className="rounded-ds border border-border bg-secondary/40 px-3 py-2 text-sm">{label}</div>
    </Field>
    <p className="text-xs text-muted">{previewMessages.basicFixedOwnerHint}</p>
  </div>;
}

export function PreviewBasic({campaign, description, locale, messages, onPatch, onDescriptionChange, ownerContext, ownerLocked = false, currencies, currencyStatus, onRetryCurrencies}:{
 campaign:PreviewCampaign; description:string; locale:PreviewLocale; messages:PreviewMessages;
 onPatch:(patch:Partial<PreviewCampaign>)=>void; onDescriptionChange:(value:string)=>void;
 ownerContext:PreviewOwnerContext; ownerLocked?:boolean; currencies:readonly AdminOfferCurrencyOption[]; currencyStatus:"loading"|"ready"|"unavailable"; onRetryCurrencies:()=>void;
}) {
  const registry=useRegistryLocale();
  const { operational } = useApprovedCatalog();
  const previewMessagesForRegistry=promotionPreviewMessagesFor(registry.locale.culture);
  const languages=registry.languages.filter(row=>row.active);
  const languageKey=previewRegistryLanguageKey;
  const nameValue=(row:typeof languages[number])=>previewRegistryNameValue(campaign.names,row);
  const [selectedLanguage,setSelectedLanguage]=useState("");
  const editingLanguage=languages.find(row=>languageKey(row)===selectedLanguage)
    ??languages.find(row=>row.culture===registry.locale.culture)
    ??languages.find(row=>row.isDefault)??languages[0];
  const nameCount=languages.filter(row=>nameValue(row).trim()).length;
  const editName=(value:string)=>{
    if(!editingLanguage)return;
    onPatch({names:previewRegistryNamePatch(campaign.names,editingLanguage,value)});
  };
  const currency=campaign.currencyCode??"";
  const currencyLocked=previewCampaignCurrencyLocked(campaign);
  return <section className="min-w-0" data-testid="promotion-preview-basic">
    <Card className="!p-4">
      <div className="grid min-w-0 gap-4 sm:grid-cols-2">
        <div className="grid min-w-0 gap-3 sm:col-span-2 sm:grid-cols-[minmax(0,3fr)_minmax(0,1fr)] sm:items-end">
          <div className="min-w-0 space-y-2" data-testid="promotion-preview-names">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="text-sm font-medium">{previewMessagesForRegistry.basicCampaignName} *</span>
              <span className="text-xs text-muted" data-testid="promotion-preview-name-count">{new Intl.NumberFormat(registry.locale.culture).format(nameCount)} / {new Intl.NumberFormat(registry.locale.culture).format(languages.length)} {previewMessagesForRegistry.basicTranslated}</span>
            </div>
            {editingLanguage?<div className="grid min-w-0 gap-2 sm:grid-cols-[minmax(0,10rem)_minmax(0,1fr)] sm:items-end">
              <Field id="preview-content-language" label={previewMessagesForRegistry.basicContentLanguage}>
                <Select data-testid="promotion-preview-content-language" value={languageKey(editingLanguage)} onChange={event=>setSelectedLanguage(event.target.value)}>
                  {languages.map(row=><option key={languageKey(row)} value={languageKey(row)}>{row.nativeName||row.code}{nameValue(row).trim()?" ✓":""}</option>)}
                </Select>
              </Field>
              <Field id={"preview-name-"+languageKey(editingLanguage)} label={editingLanguage.nativeName||editingLanguage.code}>
                <Input value={nameValue(editingLanguage)} dir={editingLanguage.direction} data-testid={"promotion-preview-name-"+languageKey(editingLanguage)} onChange={event=>editName(event.target.value)}/>
              </Field>
            </div>:<p className="text-xs text-muted">{previewMessagesForRegistry.basicLanguagesUnavailable}</p>}
          </div>
          <div className="space-y-1">
            <span className="block text-sm font-medium">{messages.statusVersionLabel}</span>
            <div className="flex min-h-11 flex-wrap items-center gap-2 rounded-ds border border-border bg-secondary/40 px-3">
              <Badge tone={previewStatusTone(campaign.status)}>{previewStatusLabel(campaign.status,locale)}</Badge><span dir="ltr" className="text-sm tabular-nums">v{campaign.version}</span>
            </div>
          </div>
        </div>
        <div className="min-w-0 space-y-1">
          <span className="block text-sm font-medium">{messages.currencyLabel} *</span>
          <SearchableSelect label={messages.currencyLabel} placeholder={promotionPreviewOwnerText(locale, "selectCurrency")} searchLabel={promotionPreviewOwnerText(locale, "searchCurrency")} emptyLabel={messages.choiceEmpty} value={currency} options={currencies.map(row=>({value:row.code,label:promotionCurrencyReferenceLabel(registry.locale.culture,row)+" — "+row.code,searchText:row.code+" "+row.nativeName+" "+row.englishName}))} onChange={code=>{if(!currencyLocked)onPatch({currencyCode:code});}} disabled={currencyStatus!=="ready"||currencyLocked} loading={currencyStatus==="loading"} fitViewport testId="promotion-preview-currency" />
          <p className="text-xs text-muted">{previewMessagesForRegistry.basicCurrencyHint}</p>
          {currencyLocked?<p className="text-xs text-muted" data-testid="promotion-preview-currency-locked">{previewMessagesForRegistry.basicCurrencyLocked}</p>:null}
          {currencyStatus==="unavailable"?<div className="flex items-center gap-2 text-xs text-muted"><span>{promotionPreviewOwnerText(locale, "currencyReferenceUnavailable")}</span><Button type="button" tone="ghost" onClick={onRetryCurrencies}>{promotionPreviewOwnerText(locale, "retry")}</Button></div>:null}
          {!operational&&currency&&currency!==PREVIEW_STORE_CURRENCY?<p className="text-xs text-muted">{promotionPreviewOwnerText(locale, "sampleCartsAreIRROtherCurrenciesRequire")}</p>:null}
        </div>
        {!ownerLocked&&ownerContext.kind==="marketplace-admin"?<CampaignOwnerScopeField ownerId={campaign.ownerSellerId??null} locale={locale} messages={messages} onOwnerChange={ownerSellerId=>onPatch({ownerSellerId})} previewMessages={previewMessagesForRegistry} />:<FixedOwnerField kind={ownerContext.kind} sellerId={ownerLocked?campaign.ownerSellerId??null:ownerContext.kind==="marketplace-seller"?ownerContext.sellerId:null} locale={locale} messages={messages} previewMessages={previewMessagesForRegistry} />}
        <PreviewDateTime id="preview-start" label={messages.startLabel+" *"} value={campaign.validFrom} jalali={registry.locale.calendar==="jalali"} onChange={validFrom=>onPatch({validFrom})}/>
        <PreviewDateTime id="preview-end" label={messages.endLabel+" *"} value={campaign.validTo} jalali={registry.locale.calendar==="jalali"} onChange={validTo=>onPatch({validTo})}/>
        <div className="sm:col-span-2"><Field id="preview-description" label={messages.descriptionLabel}><Textarea value={description} onChange={e=>onDescriptionChange(e.target.value)}/></Field></div>
        <div className="min-w-0 space-y-1 sm:col-span-2" data-testid="preview-combination">
          <label className="inline-flex items-center gap-2 text-sm font-medium">
            <input type="checkbox" className="h-4 w-4" checked={campaign.combinableWithCampaigns === true} onChange={e=>onPatch({combinableWithCampaigns: e.target.checked})} />
            {previewMessagesForRegistry.combinable}
          </label>
          <p className="text-xs text-muted">{previewMessagesForRegistry.combinableHint}</p>
          {campaign.combinableWithCampaigns ? <p className="text-xs text-warning">{previewMessagesForRegistry.combinablePending}</p> : null}
        </div>
        <div className="min-w-0 space-y-1 sm:col-span-2" data-testid="preview-gift-replacement">
          <label className="inline-flex items-center gap-2 text-sm font-medium">
            <input type="checkbox" className="h-4 w-4" checked={campaign.allowSellerGiftReplacement === true} onChange={e=>onPatch({allowSellerGiftReplacement: e.target.checked})} />
            {previewMessagesForRegistry.giftReplacement}
          </label>
          <p className="text-xs text-muted">{previewMessagesForRegistry.giftReplacementHint}</p>
        </div>
      </div>
    </Card>
  </section>;
}

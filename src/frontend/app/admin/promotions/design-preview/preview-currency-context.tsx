"use client";
import { createContext, useContext } from "react";
import { Button } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";

export const PreviewCampaignCurrencyContext = createContext<string | undefined>(undefined);
export const usePreviewCampaignCurrency = () => useContext(PreviewCampaignCurrencyContext);
export function PreviewInheritedCurrency({code, mismatch, repair}: {code:string; mismatch?:boolean; repair?:()=>void}) {
  const registry=useRegistryLocale();
  const m=promotionPreviewMessagesFor(registry.locale.culture);
  let currencyName=code;
  if(code) {
    try { currencyName=new Intl.DisplayNames([registry.locale.culture], {type:"currency"}).of(code)??code; } catch { /* Keep the code if the locale or currency is unavailable. */ }
  }
  return <div className="min-w-0 space-y-1" data-testid="promotion-inherited-currency">
    <p className="flex flex-wrap items-baseline gap-x-2 text-sm"><span className="text-muted">{m.basicCurrencyInherited}:</span><span className="font-medium" dir="auto">{currencyName||m.basicCurrencyMissing}</span></p>
    {mismatch&&code?<div className="space-y-1"><p role="alert" className="text-xs text-danger">{m.basicCurrencyConflict}</p>{repair?<Button type="button" tone="secondary" onClick={repair}>{m.basicCurrencyRepair}</Button>:null}</div>:null}
  </div>;
}

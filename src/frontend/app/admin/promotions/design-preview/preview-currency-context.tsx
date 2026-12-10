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
  return <div className="min-w-0 space-y-1" data-testid="promotion-inherited-currency">
    <span className="block text-sm font-medium">{m.basicCurrencyInherited}</span>
    <div className="rounded-ds border border-border bg-secondary/40 px-3 py-2 text-sm" dir="auto">{code||m.basicCurrencyMissing}</div>
    {mismatch&&code?<div className="space-y-1"><p role="alert" className="text-xs text-danger">{m.basicCurrencyConflict}</p>{repair?<Button type="button" tone="secondary" onClick={repair}>{m.basicCurrencyRepair}</Button>:null}</div>:null}
  </div>;
}

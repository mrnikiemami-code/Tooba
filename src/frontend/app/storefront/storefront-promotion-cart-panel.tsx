"use client";

import { useEffect, useState } from "react";
import { Tag } from "lucide-react";
import { useLocale } from "../../lib/i18n/locale-context.tsx";
import type { StorefrontPromotionCheckoutContext } from "./storefront-promotion-checkout-context.ts";
import { useStorefrontPromotionQuote } from "./use-storefront-promotion-checkout.ts";
import { PromotionGiftChoices } from "./storefront-promotion-display.tsx";
import { formatPromotionMinor } from "./storefront-money.ts";
import { storefrontPromotionMessagesFor } from "../../lib/i18n/storefront-promotion-messages.ts";

export function StorefrontPromotionCartPanel({ context, disabled, onBusy }: {
  context: StorefrontPromotionCheckoutContext; disabled: boolean; onBusy: (value: boolean) => void;
}) {
  const locale = useLocale();
  const messages = storefrontPromotionMessagesFor(locale);
  const state = useStorefrontPromotionQuote(context, null);
  const [code, setCode] = useState("");
  const [couponError, setCouponError] = useState(false);
  const quote = state.snapshot?.quote;
  useEffect(() => {
    onBusy(state.pending || quote?.status === "ChoiceRequired");
    return () => onBusy(false);
  }, [state.pending, quote?.status, onBusy]);
  const busy = disabled || state.pending;
  async function apply() {
    const submitted = code.trim();
    if (!submitted || busy) return;
    setCode(""); setCouponError(false);
    try { await state.applyCoupon(submitted); }
    catch { setCouponError(true); }
  }
  return <div className="bg-surface rounded-2xl border border-gray-200 p-4 md:p-5 shadow-sm space-y-3"
    data-storefront-surface-role="card" data-testid="cart-promotion-v2">
    <h4 className="text-sm font-bold text-gray-900 flex items-center gap-2">
      <Tag className="w-4 h-4 text-primary" />{messages.discountCode}
    </h4>
    <form className="flex gap-2" onSubmit={event => { event.preventDefault(); void apply(); }}>
      <input aria-label={messages.discountCode} type="text" autoComplete="off" value={code}
        onChange={event => { setCode(event.target.value); setCouponError(false); }} disabled={busy}
        className="min-w-0 flex-1 px-3 py-2.5 rounded-xl text-xs bg-gray-50 border border-gray-200 font-mono"
        placeholder={messages.discountCode} />
      <button type="submit" disabled={busy || !code.trim()} className="px-4 rounded-xl bg-primary text-white text-xs font-bold disabled:opacity-60">
        {messages.apply}
      </button>
    </form>
    {state.couponApplied ? <div className="flex justify-between gap-2 text-xs">
      <span>{messages.codeSubmitted}</span>
      <button type="button" disabled={busy} className="text-primary font-bold shrink-0" onClick={state.removeCoupon}>{messages.remove}</button>
    </div> : null}
    {couponError ? <p role="alert" className="text-xs text-red-600">{messages.codeRejected}</p> : null}
    {state.pending ? <p role="status" className="text-xs text-gray-500">{messages.checkingDiscounts}</p> : null}
    {state.failed || quote?.status === "RepriceRequired" || quote?.status === "PolicyBlocked" || quote?.status === "ResourceLimit" ?
      <div role="status" className="text-xs text-amber-700 flex justify-between gap-2">
        <span>{messages.discountsUnavailable}</span>
        <button type="button" disabled={busy} onClick={state.refresh} className="text-primary font-bold">{messages.retry}</button>
      </div> : null}
    {quote?.status === "NoEligible" ? <p className="text-xs text-gray-500">{messages.noDiscounts}</p> : null}
    {quote?.status === "Quoted" && quote.merchandiseDiscountMinor !== null && quote.currency && quote.currencyScale !== null ?
      <p className="text-sm font-bold text-emerald-700">{messages.itemDiscountPrefix}
        {formatPromotionMinor(quote.merchandiseDiscountMinor, quote.currency, quote.currencyScale, locale)}</p> : null}
    {quote ? <PromotionGiftChoices quote={quote} selectGift={state.selectGift} disabled={busy} /> : null}
    {state.gifts.length ? <button type="button" disabled={busy} onClick={state.clearGifts} className="text-xs text-primary font-bold">
      {messages.changeGift}</button> : null}
  </div>;
}

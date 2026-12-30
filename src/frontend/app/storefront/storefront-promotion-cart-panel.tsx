"use client";

import { useEffect, useState } from "react";
import { Gift, Tag } from "lucide-react";
import { useLocale } from "../../lib/i18n/locale-context.tsx";
import type { StorefrontPromotionCheckoutContext } from "./storefront-promotion-checkout-context.ts";
import { useStorefrontPromotionQuote } from "./use-storefront-promotion-checkout.ts";
import type { StorefrontGiftSelection, StorefrontPromotionQuote } from "./storefront-promotion-quote-api.ts";

export function formatPromotionMinor(minor: string, currency: string, scale: number, locale: string) {
  const digits = minor.padStart(scale + 1, "0");
  const whole = (scale ? digits.slice(0, -scale) : digits).replace(/\B(?=(\d{3})+(?!\d))/g, locale === "en" ? "," : "٬");
  const amount = whole + (scale ? (locale === "en" ? "." : "٫") + digits.slice(-scale) : "");
  const localized = locale === "en" ? amount : amount.replace(/\d/g, n => "۰۱۲۳۴۵۶۷۸۹"[Number(n)]);
  return localized + " " + (locale !== "en" && currency === "IRR" ? "ریال" : currency);
}
const selectionKey = (value: StorefrontGiftSelection) => JSON.stringify(value);

export function PromotionGiftChoices({ quote, selectGift, disabled }: {
  quote: StorefrontPromotionQuote; selectGift: (value: StorefrontGiftSelection) => void; disabled: boolean;
}) {
  const fa = useLocale() !== "en";
  if (!quote.giftChoices.length && !quote.gifts.length) return null;
  const titles = new Map(quote.giftPresentations.map(item => [selectionKey(item.selection), item.title]));
  return <div className="space-y-3">
    <h3 className="text-sm font-bold flex items-center gap-2"><Gift className="w-4 h-4 text-primary" />
      {fa ? "هدیه‌های سفارش" : "Order gifts"}</h3>
    {quote.giftChoices.map((choice, index) => <fieldset key={index} disabled={disabled} className="space-y-2">
      <legend className="text-xs text-gray-600 mb-1">{fa ? "هدیه خود را انتخاب کنید" : "Choose your gift"}</legend>
      {choice.options.map(option => {
        const key = selectionKey(option.selection);
        const title = titles.get(key);
        return title ? <button type="button" key={key} onClick={() => selectGift(option.selection)}
          className="w-full text-start rounded-xl border border-gray-200 px-3 py-2 text-sm hover:border-primary disabled:opacity-60">
          {title}
        </button> : null;
      })}
      {choice.options.some(option => !titles.has(selectionKey(option.selection))) ?
        <p role="status" className="text-xs text-amber-700">{fa ? "اطلاعات هدیه در دسترس نیست." : "Gift details are unavailable."}</p> : null}
    </fieldset>)}
    {quote.gifts.map(gift => {
      const key = selectionKey(gift.selection);
      const title = titles.get(key);
      return title ? <p key={key} className="text-sm text-emerald-700">{title} · {gift.quantity.toLocaleString(fa ? "fa-IR" : "en")}</p> : null;
    })}
  </div>;
}

export function StorefrontPromotionCartPanel({ context, disabled, onBusy }: {
  context: StorefrontPromotionCheckoutContext; disabled: boolean; onBusy: (value: boolean) => void;
}) {
  const locale = useLocale();
  const fa = locale !== "en";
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
      <Tag className="w-4 h-4 text-primary" />{fa ? "کد تخفیف" : "Discount code"}
    </h4>
    <form className="flex gap-2" onSubmit={event => { event.preventDefault(); void apply(); }}>
      <input aria-label={fa ? "کد تخفیف" : "Discount code"} type="text" autoComplete="off" value={code}
        onChange={event => { setCode(event.target.value); setCouponError(false); }} disabled={busy}
        className="min-w-0 flex-1 px-3 py-2.5 rounded-xl text-xs bg-gray-50 border border-gray-200 font-mono"
        placeholder={fa ? "کد تخفیف" : "Discount code"} />
      <button type="submit" disabled={busy || !code.trim()} className="px-4 rounded-xl bg-primary text-white text-xs font-bold disabled:opacity-60">
        {fa ? "اعمال" : "Apply"}
      </button>
    </form>
    {state.couponApplied ? <div className="flex justify-between gap-2 text-xs">
      <span>{fa ? "کد ثبت شد؛ تخفیف پس از بررسی مشخص می‌شود." : "Code submitted; discounts are subject to validation."}</span>
      <button type="button" disabled={busy} className="text-primary font-bold shrink-0" onClick={state.removeCoupon}>{fa ? "حذف" : "Remove"}</button>
    </div> : null}
    {couponError ? <p role="alert" className="text-xs text-red-600">{fa ? "کد تخفیف پذیرفته نشد." : "The discount code was not accepted."}</p> : null}
    {state.pending ? <p role="status" className="text-xs text-gray-500">{fa ? "در حال بررسی تخفیف‌ها…" : "Checking discounts…"}</p> : null}
    {state.failed || quote?.status === "RepriceRequired" || quote?.status === "PolicyBlocked" || quote?.status === "ResourceLimit" ?
      <div role="status" className="text-xs text-amber-700 flex justify-between gap-2">
        <span>{fa ? "تخفیف‌ها فعلاً قابل بررسی نیستند." : "Discounts are currently unavailable."}</span>
        <button type="button" disabled={busy} onClick={state.refresh} className="text-primary font-bold">{fa ? "تلاش دوباره" : "Retry"}</button>
      </div> : null}
    {quote?.status === "NoEligible" ? <p className="text-xs text-gray-500">{fa ? "تخفیف فعالی برای این سبد وجود ندارد." : "No discounts apply to this cart."}</p> : null}
    {quote?.status === "Quoted" && quote.merchandiseDiscountMinor !== null && quote.currency && quote.currencyScale !== null ?
      <p className="text-sm font-bold text-emerald-700">{fa ? "تخفیف کالا: " : "Item discount: "}
        {formatPromotionMinor(quote.merchandiseDiscountMinor, quote.currency, quote.currencyScale, locale)}</p> : null}
    {quote ? <PromotionGiftChoices quote={quote} selectGift={state.selectGift} disabled={busy} /> : null}
    {state.gifts.length ? <button type="button" disabled={busy} onClick={state.clearGifts} className="text-xs text-primary font-bold">
      {fa ? "تغییر انتخاب هدیه" : "Change gift selection"}</button> : null}
  </div>;
}

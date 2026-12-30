"use client";

import { Gift } from "lucide-react";
import { useLocale } from "../../lib/i18n/locale-context.tsx";
import { storefrontPromotionMessagesFor } from "../../lib/i18n/storefront-promotion-messages.ts";
import type { StorefrontGiftSelection, StorefrontPromotionQuote } from "./storefront-promotion-quote-api.ts";

const selectionKey = (value: StorefrontGiftSelection) => JSON.stringify(value);

export function PromotionGiftChoices({ quote, selectGift, disabled }: {
  quote: StorefrontPromotionQuote; selectGift: (value: StorefrontGiftSelection) => void; disabled: boolean;
}) {
  const locale = useLocale();
  const messages = storefrontPromotionMessagesFor(locale);
  if (!quote.giftChoices.length && !quote.gifts.length) return null;
  const titles = new Map(quote.giftPresentations.map(item => [selectionKey(item.selection), item.title]));
  return <div className="space-y-3">
    <h3 className="text-sm font-bold flex items-center gap-2"><Gift className="w-4 h-4 text-primary" />
      {messages.orderGifts}</h3>
    {quote.giftChoices.map((choice, index) => <fieldset key={index} disabled={disabled} className="space-y-2">
      <legend className="text-xs text-gray-600 mb-1">{messages.chooseGift}</legend>
      {choice.options.map(option => {
        const key = selectionKey(option.selection);
        const title = titles.get(key);
        return title ? <button type="button" key={key} onClick={() => selectGift(option.selection)}
          className="w-full text-start rounded-xl border border-gray-200 px-3 py-2 text-sm hover:border-primary disabled:opacity-60">
          {title}
        </button> : null;
      })}
      {choice.options.some(option => !titles.has(selectionKey(option.selection))) ?
        <p role="status" className="text-xs text-amber-700">{messages.giftUnavailable}</p> : null}
    </fieldset>)}
    {quote.gifts.map(gift => {
      const key = selectionKey(gift.selection);
      const title = titles.get(key);
      return title ? <p key={key} className="text-sm text-emerald-700">{title} · {gift.quantity.toLocaleString(locale)}</p> : null;
    })}
  </div>;
}


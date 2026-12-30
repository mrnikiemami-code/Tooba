"use client";

import { useEffect, useRef, useState } from "react";
import { CreditCard, Check, ShoppingBag, Truck, ChevronLeft } from "lucide-react";
import { useRouter } from "next/navigation";
import { LocalizedLink as Link } from "../../lib/i18n/LocalizedLink.tsx";
import { useLocale } from "../../lib/i18n/locale-context";
import { acceptLanguageForLocale } from "../../lib/i18n/locale";
import { StorefrontCartApiError } from "../storefront/storefront-cart-api.ts";
import { isPromotionGuid, type StorefrontPromotionCheckoutContext } from "../storefront/storefront-promotion-checkout-context.ts";
import { useStorefrontPromotionQuote } from "../storefront/use-storefront-promotion-checkout.ts";
import { PromotionGiftChoices } from "../storefront/storefront-promotion-display.tsx";
import { formatPromotionMinor } from "../storefront/storefront-money.ts";
import { storefrontPromotionMessagesFor } from "../../lib/i18n/storefront-promotion-messages.ts";
import { MessageBox } from "../../design-system";
import { StorefrontPaymentMethodPicker } from "../storefront/storefront-payment-methods.tsx";
import {
  loadStorefrontPaymentMethods, requiresProviderRedirect, type StorefrontPaymentMethodsPage,
  type StorefrontPaymentMethodId, type StorefrontPaymentInitiation,
} from "../storefront/storefront-payment-api.ts";
import { startFinalClickPayment, StorefrontPromotionPaymentUnknownError, toCustomerPromotionPaymentMessage } from "../storefront/storefront-final-click-api.ts";
import { createStorefrontPromotionAcceptance, type StorefrontPromotionQuoteSnapshot } from "../storefront/storefront-promotion-quote-api.ts";

function selectableMethods(page: StorefrontPaymentMethodsPage | null) {
  // A V1 wallet coverage quote is not evidence of the payable V2 amount.
  const rows = page?.methods ?? [];
  return rows.filter(row => {
    const code = row.code.toLowerCase();
    return (code === "gateway" || code === "manual") && isPromotionGuid(row.paymentMethodId)
      && rows.filter(other => other.code.toLowerCase() === code).length === 1;
  });
}

export function StorefrontPromotionPaymentHandoff({ context, reloadContext }: {
  context: StorefrontPromotionCheckoutContext; reloadContext: () => void;
}) {
  const locale = useLocale();
  const messages = storefrontPromotionMessagesFor(locale);
  const culture = acceptLanguageForLocale(locale);
  const router = useRouter();
  const [methods, setMethods] = useState<StorefrontPaymentMethodsPage | null>(null);
  const [methodFailed, setMethodFailed] = useState(false);
  const [method, setMethod] = useState<StorefrontPaymentMethodId | null>(null);
  const [accepted, setAccepted] = useState<StorefrontPromotionQuoteSnapshot | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [recovery, setRecovery] = useState<string | null>(null);
  const [recoverUnknown, setRecoverUnknown] = useState<(() => Promise<StorefrontPaymentInitiation>) | null>(null);
  const [paying, setPaying] = useState(false);
  const gate = useRef(false);
  useEffect(() => {
    let disposed = false;
    setMethods(null); setMethod(null); setAccepted(null); setMethodFailed(false);
    void loadStorefrontPaymentMethods(culture).then(page => {
      if (!disposed) { context.assertCurrent(); setMethods(page); }
    }).catch(() => { if (!disposed) setMethodFailed(true); });
    return () => { disposed = true; };
  }, [culture, context]);
  const rows = selectableMethods(methods);
  const selected = rows.find(row => row.code.toLowerCase() === method);
  const state = useStorefrontPromotionQuote(context, selected?.paymentMethodId?.toLowerCase() ?? null);
  const snapshot = state.snapshot;
  const quote = snapshot?.quote;
  const price = quote?.payable;
  const canConfirm = Boolean(selected && context.shippingSelectionRevision && snapshot && price
    && (quote?.status === "Quoted" || quote?.status === "NoEligible") && quote.payableStatus === "Quoted"
    && Date.parse(price.validUntil) > Date.now() && !state.pending && !paying && !recoverUnknown && !recovery);
  const confirmed = canConfirm && accepted === snapshot;
  const amount = (minor: string) => quote?.currency && quote.currencyScale !== null
    ? formatPromotionMinor(minor, quote.currency, quote.currencyScale, locale) : "—";

  function route(initiated: StorefrontPaymentInitiation) {
    if (requiresProviderRedirect(initiated)) {
      if (initiated.redirectUrl.startsWith("/") && !initiated.redirectUrl.startsWith("//"))
        router.push(initiated.redirectUrl);
      else window.location.assign(initiated.redirectUrl);
      return;
    }
    const manual = initiated.providerCode.toLowerCase() === "manual" ? "&awaitingManual=1" : "";
    window.location.assign(`/payment/result?paymentId=${encodeURIComponent(initiated.paymentId)}&checkoutId=${encodeURIComponent(initiated.checkoutId)}${manual}`);
  }

  function reportFailure(cause: unknown) {
    setAccepted(null);
    if (cause instanceof StorefrontPromotionPaymentUnknownError) {
      setRecoverUnknown(() => cause.recover);
      setError(messages.paymentOutcomeUnknown);
      return;
    }
    const checkoutId = cause instanceof StorefrontCartApiError ? cause.meta.checkoutId ?? null : null;
    setRecovery(checkoutId);
    if (checkoutId) setRecoverUnknown(null);
    setError(toCustomerPromotionPaymentMessage(cause, locale));
    if (!checkoutId && !recoverUnknown) state.refresh();
  }

  async function recoverPayment() {
    if (gate.current || !recoverUnknown) return;
    gate.current = true; setPaying(true); setError(null);
    try { route(await recoverUnknown()); }
    catch (cause) { reportFailure(cause); }
    finally { gate.current = false; setPaying(false); }
  }

  async function pay() {
    if (gate.current || !confirmed || !snapshot || !method || !selected) return;
    gate.current = true; setPaying(true); setError(null); setRecovery(null);
    try {
      context.assertCurrent();
      const acceptance = createStorefrontPromotionAcceptance(snapshot);
      route(await startFinalClickPayment({ cartId: context.cartId, expectedCartVersion: context.cartVersion,
        expectedSelectionRevision: context.shippingSelectionRevision, method,
        providerCode: selected.code, promotionAcceptance: acceptance }));
    } catch (cause) {
      reportFailure(cause);
    } finally { gate.current = false; setPaying(false); }
  }

  return <div className="min-h-screen bg-page pb-10" data-storefront-surface-role="page" data-testid="payment-handoff-page">
    <div className="max-w-[1800px] mx-auto px-4 sm:px-6 pt-4 md:pt-6">
      <div className="rounded-2xl md:rounded-3xl bg-gradient-to-l from-primary to-primary-strong min-h-[180px] flex flex-col items-center justify-center text-white text-center p-8">
        <CreditCard className="w-6 h-6 mb-3" />
        <h1 className="text-2xl font-black">{messages.orderPayment}</h1>
      </div>
      <div className="flex flex-wrap items-center justify-center gap-1.5 sm:gap-2 -mt-5 relative z-20 mb-8">
        {[
          { id: "cart", label: messages.cart, Icon: ShoppingBag },
          { id: "shipping", label: messages.shipping, Icon: Truck },
          { id: "payment", label: messages.payment, Icon: CreditCard },
        ].map(({ id, label, Icon }) => <div key={id} className="flex items-center gap-1.5 min-w-0">
          <div className={`flex items-center gap-1.5 px-3 py-2.5 rounded-xl text-xs font-bold ${id === "payment" ? "bg-primary text-white" : "bg-red-50 text-red-600"}`}>
            <Icon className="w-4 h-4" />{id !== "payment" ? <Check className="w-3 h-3" /> : null}{label}
          </div>{id !== "payment" ? <ChevronLeft className="hidden sm:block w-4 h-4 text-red-400 rtl:rotate-0 ltr:rotate-180" /> : null}
        </div>)}
      </div>
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 max-w-5xl mx-auto">
        <div className="lg:col-span-5 space-y-4">
          <section className="bg-surface rounded-2xl border border-gray-200 p-5 shadow-sm space-y-3" data-storefront-surface-role="card">
            <h2 className="font-black">{messages.orderSummary}</h2>
            {price && quote?.currency ? <>
              {[
                [messages.itemsAfterDiscount, price.merchandiseNetMinor],
                [messages.tax, price.merchandiseTaxMinor],
                [messages.shippingAfterDiscount, price.shippingNetMinor],
                ...(quote.merchandiseDiscountMinor !== null ? [[messages.itemDiscount, quote.merchandiseDiscountMinor]] : []),
                ...(quote.shippingDiscountMinor !== null ? [[messages.shippingDiscount, quote.shippingDiscountMinor]] : []),
              ].map(([label, minor]) => <div key={label} className="flex justify-between text-sm gap-2"><span className="text-gray-600">{label}</span><span className="font-bold">{amount(minor)}</span></div>)}
              <div className="border-t pt-3 flex justify-between font-black text-primary gap-2" data-testid="payment-payable-amount">
                <span>{messages.totalPayable}</span><span>{amount(price.finalPayableMinor)}</span>
              </div>
            </> : <p role="status" className="text-sm text-gray-600">{state.pending
              ? (messages.checkingOrderAmount)
              : (messages.finalAmountNotConfirmed)}</p>}
            {quote ? <PromotionGiftChoices quote={quote} disabled={state.pending || paying || Boolean(recovery || recoverUnknown)} selectGift={value => { setAccepted(null); state.selectGift(value); }} /> : null}
            {state.gifts.length ? <button type="button" disabled={state.pending || paying || Boolean(recovery || recoverUnknown)}
              onClick={() => { setAccepted(null); state.clearGifts(); }} className="text-xs font-bold text-primary">
              {messages.changeGift}
            </button> : null}
            {!recovery && !recoverUnknown && !paying ? <>
              <Link href="/shipping" className="block text-sm text-primary font-bold">{messages.editShipping}</Link>
              <Link href="/cart" className="block text-sm text-primary font-bold">{messages.editCart}</Link>
            </> : null}
          </section>
        </div>
        <div className="lg:col-span-7 space-y-4">
          {!recovery && !recoverUnknown ? (rows.length ? <StorefrontPaymentMethodPicker selected={method} onChange={value => {
            if (!paying && !gate.current) { setAccepted(null); setMethod(value); setError(null); }
          }} quote={null} showMixedDeferred={false} hostEnabledCodes={rows.map(row => row.code.toLowerCase())}
            methodReference={methods} /> : <p className="text-sm text-gray-600" role="status">
            {methodFailed || methods ? (messages.noPaymentMethod)
              : (messages.checkingPaymentMethods)}
          </p>) : null}
          {(state.failed || quote?.status === "RepriceRequired" || quote?.payableStatus === "RepriceRequired"
            || quote?.status === "PolicyBlocked" || quote?.status === "ResourceLimit" || methodFailed) && !paying && !recovery && !recoverUnknown ?
            <div className="rounded-xl border border-amber-200 bg-amber-50 p-4 text-sm text-amber-800" role="status">
              <p>{messages.reviewChanged}</p>
              <button type="button" className="mt-2 text-primary font-bold" onClick={() => { setAccepted(null); reloadContext(); }}>
                {messages.reviewAgain}
              </button>
            </div> : null}
          {recoverUnknown ? <div className="space-y-3">
            <p role="status" className="text-sm text-gray-600">{messages.recoveryUnavailable}</p>
            <button type="button" disabled={paying} onClick={() => void recoverPayment()}
              className="w-full px-6 py-3.5 rounded-2xl bg-primary text-white text-sm font-bold disabled:opacity-50"
              data-testid="payment-recover-unknown">{paying ? messages.checking : messages.recoverPayment}</button>
          </div> : !recovery ? <>
            <label className="flex items-center gap-2 text-sm bg-surface border border-gray-200 rounded-xl p-4">
              <input type="checkbox" checked={confirmed} disabled={!canConfirm} onChange={event => setAccepted(event.target.checked ? snapshot : null)} />
              {messages.confirmAmount}
            </label>
            <button type="button" disabled={!confirmed || paying} onClick={() => void pay()}
              className="w-full px-6 py-3.5 rounded-2xl bg-primary text-white text-sm font-bold disabled:opacity-50 shadow-lg shadow-primary/25"
              data-testid="payment-submit">{paying ? (messages.checking)
                : (messages.confirmAndPay)}</button>
          </> : <Link href={`/payment?checkoutId=${encodeURIComponent(recovery)}`} className="inline-flex px-4 py-2 rounded-xl bg-primary text-white font-bold">
            {messages.continuePayment}
          </Link>}
          <MessageBox open={error !== null} title={messages.paymentProblem} text={error ?? ""}
            tone="warning" testId="payment-promotion-feedback" onClose={() => setError(null)} />
        </div>
      </div>
    </div>
  </div>;
}

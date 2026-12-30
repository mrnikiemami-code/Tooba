"use client";

/**
 * روش پرداخت Shopeiva-locked — هندسه PaymentMethods.jsx بدون کارت جعلی/شارژ.
 * کیف پول فقط وقتی Host canPayFullyWithWallet بدهد؛ mixed tender ادعا نمی‌شود.
 * درگاه/دستی فقط وقتی در کاتالوگ Host (Store-enabled) باشند.
 */

import { CheckCircle, CreditCard, Landmark, ShieldCheck, Wallet } from "lucide-react";
import { formatOfferAmount } from "./storefront-api.ts";
import { useLocale } from "../../lib/i18n/locale-context";
import { dirForLocale } from "../../lib/i18n/locale";
import { storefrontPromotionMessagesFor } from "../../lib/i18n/storefront-promotion-messages.ts";
import type { StorefrontPaymentMethodsPage, StorefrontPaymentMethodId, StorefrontWalletQuote } from "./storefront-payment-api.ts";

const DEFAULT_ACCENT = "rgb(var(--color-primary))";

export function StorefrontPaymentMethodPicker({
  selected,
  onChange,
  quote,
  showMixedDeferred = true,
  hostEnabledCodes,
  methodReference,
  accent = DEFAULT_ACCENT,
}: {
  selected: StorefrontPaymentMethodId | null;
  onChange: (id: StorefrontPaymentMethodId) => void;
  quote: StorefrontWalletQuote | null;
  /** اگر mixed LIVE نیست، نشان «به‌زودی» یا پنهان — پیش‌فرض نشان deferred. */
  showMixedDeferred?: boolean;
  /** No optimistic gateway fallback when the authoritative catalog is absent. */
  hostEnabledCodes?: string[];
  methodReference?: StorefrontPaymentMethodsPage | null;
  accent?: string;
}) {
  const locale = useLocale();
  const messages = storefrontPromotionMessagesFor(locale);
  const walletEligible = Boolean(quote?.canPayFullyWithWallet);
  const methodLabel = (code: string) => methodReference?.methods.find(row => row.code.toLowerCase() === code);
  const gateway = methodLabel("gateway");
  const manual = methodLabel("manual");
  const mixedLive = Boolean(quote?.mixedTenderAvailable);
  const manualEnabled = Boolean(hostEnabledCodes?.some(code => code.toLowerCase() === "manual"));
  const gatewayEnabled = Boolean(hostEnabledCodes?.some(code => code.toLowerCase() === "gateway"));

  return (
    <section
      className="bg-surface border border-gray-200 rounded-2xl p-4 md:p-5 shadow-sm space-y-3"
      data-testid="payment-method-picker"
      dir={dirForLocale(locale)}
    >
      <div className="flex items-center gap-2.5 mb-1">
        <div
          className="w-9 h-9 rounded-lg flex items-center justify-center"
          style={{ backgroundColor: "rgb(var(--color-primary) / 0.1)" }}
        >
          <CreditCard className="w-4 h-4" style={{ color: accent }} />
        </div>
        <h2 className="text-base md:text-lg font-bold text-gray-900">{messages.paymentMethodTitle}</h2>
      </div>

      {gatewayEnabled ? (
        <MethodRow
          id="gateway"
          selected={selected === "gateway"}
          onSelect={() => onChange("gateway")}
          title={gateway?.label || (locale === "fa" ? gateway?.labelFa : "") || messages.onlinePayment}
          subtitle={gateway?.description || (locale === "fa" ? gateway?.descriptionFa : "") || ""}
          icon={ShieldCheck}
          iconClass="text-primary"
          iconBg="bg-primary/10"
          accent={accent}
          testId="payment-method-gateway"
        />
      ) : null}

      {walletEligible ? (
        <MethodRow
          id="wallet"
          selected={selected === "wallet"}
          onSelect={() => onChange("wallet")}
          title={methodReference?.walletLabel ?? (locale === "fa" ? "کیف پول" : "Wallet")}
          subtitle={
            quote
              ? `موجودی: ${formatOfferAmount(quote.balance, quote.currency)} · قابل استفاده: ${formatOfferAmount(quote.maxUsableAmount, quote.currency)}`
              : "پرداخت کامل از موجودی کیف پول"
          }
          icon={Wallet}
          iconClass="text-violet-500"
          iconBg="bg-violet-50"
          accent={accent}
          testId="payment-method-wallet"
        />
      ) : null}

      {manualEnabled ? (
        <MethodRow
          id="manual"
          selected={selected === "manual"}
          onSelect={() => onChange("manual")}
          title={manual?.label || (locale === "fa" ? manual?.labelFa : "") || messages.manualPayment}
          subtitle={manual?.description || (locale === "fa" ? manual?.descriptionFa : "") || ""}
          icon={Landmark}
          iconClass="text-amber-600"
          iconBg="bg-amber-50"
          accent={accent}
          testId="payment-method-manual"
        />
      ) : null}

      {selected === "wallet" && quote ? (
        <div
          className="mt-1 p-4 rounded-xl bg-violet-50 border border-violet-200 space-y-1.5"
          data-testid="payment-wallet-summary"
        >
          <p className="text-xs font-bold text-violet-700">پرداخت کامل با کیف پول</p>
          <p className="text-[10px] md:text-xs text-gray-600">
            موجودی: <span className="font-bold">{formatOfferAmount(quote.balance, quote.currency)}</span>
          </p>
          <p className="text-[10px] md:text-xs text-gray-600">
            مبلغ قابل استفاده:{" "}
            <span className="font-bold">{formatOfferAmount(quote.maxUsableAmount, quote.currency)}</span>
          </p>
          <p className="text-[10px] md:text-xs text-gray-600">
            باقی‌مانده قابل پرداخت:{" "}
            <span className="font-bold text-violet-700">
              {formatOfferAmount(quote.remainingPayable, quote.currency)}
            </span>
            {quote.remainingPayable === 0 ? " (صفر — بدون درگاه)" : null}
          </p>
        </div>
      ) : null}

      {!mixedLive && showMixedDeferred ? (
        <div
          className="rounded-xl border border-dashed border-gray-200 bg-gray-50 px-3 py-2.5"
          data-testid="payment-mixed-deferred"
        >
          <p className="text-[10px] md:text-xs text-gray-500">
            پرداخت ترکیبی کیف پول + درگاه فعلاً فعال نیست (DEFERRED) و در این صفحه ادعا نمی‌شود.
          </p>
        </div>
      ) : null}

      {!walletEligible && quote && quote.balance > 0 && !quote.canPayFullyWithWallet ? (
        <p className="text-[10px] text-amber-700 bg-amber-50 border border-amber-100 rounded-xl px-3 py-2" data-testid="payment-wallet-insufficient">
          موجودی کیف پول برای پوشش کامل مبلغ کافی نیست. فقط روش‌های فعال فروشگاه در دسترس است.
        </p>
      ) : null}
    </section>
  );
}

function MethodRow({
  id,
  selected,
  onSelect,
  title,
  subtitle,
  icon: Icon,
  iconClass,
  iconBg,
  accent,
  testId,
}: {
  id: string;
  selected: boolean;
  onSelect: () => void;
  title: string;
  subtitle: string;
  icon: typeof CreditCard;
  iconClass: string;
  iconBg: string;
  accent: string;
  testId: string;
}) {
  return (
    <button
      type="button"
      onClick={onSelect}
      data-testid={testId}
      data-method={id}
      className={`w-full flex items-center gap-3 md:gap-4 p-3 md:p-4 rounded-xl border-2 transition-all text-start ${
        selected
          ? "shadow-sm"
          : "border-gray-200 hover:border-gray-300"
      }`}
      style={
        selected
          ? { borderColor: accent, backgroundColor: "rgb(var(--color-primary) / 0.05)", boxShadow: "0 1px 8px rgb(var(--color-primary) / 0.1)" }
          : undefined
      }
    >
      <div className={`w-11 h-11 md:w-12 md:h-12 rounded-xl ${iconBg} flex items-center justify-center shrink-0`}>
        <Icon className={`w-5 h-5 md:w-6 md:h-6 ${iconClass}`} />
      </div>
      <div className="flex-1 min-w-0">
        <p className="text-sm md:text-base font-bold text-gray-900">{title}</p>
        <p className="text-[10px] md:text-xs text-gray-500 truncate">{subtitle}</p>
      </div>
      <div
        className={`shrink-0 w-4 h-4 md:w-5 md:h-5 rounded-full border-2 flex items-center justify-center transition-all ${
          selected ? "" : "border-gray-300"
        }`}
        style={selected ? { borderColor: accent, backgroundColor: accent } : undefined}
      >
        {selected ? <CheckCircle className="w-3 h-3 md:w-3.5 md:h-3.5 text-white" /> : null}
      </div>
    </button>
  );
}

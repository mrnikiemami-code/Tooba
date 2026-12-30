"use client";

import { storefrontPromotionMessagesFor } from "../../lib/i18n/storefront-promotion-messages.ts";
import { LocalizedLink as Link } from "../../lib/i18n/LocalizedLink.tsx";
import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import {
  ArrowLeft,
  ChevronLeft,
  CreditCard,
  HeadphonesIcon,
  Percent,
  RotateCcw,
  Shield,
  ShieldCheck,
  ShoppingBag,
  Tag,
  Truck,
} from "lucide-react";
import { formatOfferAmount, loadStorefrontHome } from "./storefront-api.ts";
import {
  CART_CHANGED_EVENT,
  changeCartLineQuantity,
  loadStorefrontCart,
  removeCartLine,
  toCustomerCartMessage,
  type StorefrontCartPage,
} from "./storefront-cart-api.ts";
import { AUTH_CHANGED_EVENT } from "./storefront-identity-api.ts";
import { loadStorefrontPendingPayments, type StorefrontPendingPaymentItem } from "./storefront-pending-payment-api.ts";
import { StorefrontPendingPayments } from "./storefront-pending-payments.tsx";
import { useLocale } from "../../lib/i18n/locale-context.tsx";
import { loginPath } from "../../lib/auth/login-return-to.ts";
import { requiresCheckoutLogin } from "./storefront-identity-api.ts";
import {
  previewStorefrontCheckout,
  readStoredCouponCode,
  writeStoredCouponCode,
  toCustomerCheckoutMessage,
} from "./storefront-checkout-api.ts";
import { StorefrontProductCardView } from "./storefront-product-card.tsx";
import type { StorefrontProductCard } from "./storefront-model.ts";
import { pickCartRecommendations } from "./storefront-cart-recommendations.ts";
import { acceptCartSnapshot, isSameCartRevision, noteCartOwnerRead } from "./storefront-cart-read-ownership.ts";
import { useStorefrontPromotionContext } from "./use-storefront-promotion-checkout.ts";
import { StorefrontPromotionCartPanel } from "./storefront-promotion-cart-panel.tsx";
import { StorefrontCartSellerSections } from "./storefront-cart-seller-sections.tsx";

/**
 * سبد خرید با پوستهٔ Shopeiva روی حقیقت Cart Host.
 * کوپن از Host ارزیابی می‌شود؛ تخفیف جعلی در UI ساخته نمی‌شود.
 * TB-245-R4: پیشنهادها فقط پس از usable شدن سبد اصلی، با یک مالک و لغو روی unmount.
 */
export function StorefrontShopeivaCart() {
  const [cart, setCart] = useState<StorefrontCartPage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [couponInput, setCouponInput] = useState("");
  const [couponMessage, setCouponMessage] = useState<string | null>(null);
  const [couponDiscount, setCouponDiscount] = useState<number | null>(null);
  const [couponBusy, setCouponBusy] = useState(false);
  const [pendingItems, setPendingItems] = useState<StorefrontPendingPaymentItem[]>([]);
  const [recommendations, setRecommendations] = useState<StorefrontProductCard[]>([]);
  const removedPendingIds = useRef(new Set<string>());
  const actorGeneration = useRef(0);
  const cartGeneration = useRef(0);
  const couponGeneration = useRef(0);
  const pendingGeneration = useRef(0);
  const mutationInFlight = useRef(false);
  const refreshInFlight = useRef(false);
  const invalidateCoupon = useCallback(() => {
    couponGeneration.current += 1;
    setCouponBusy(false);
    setCouponDiscount(null);
    setCouponMessage(null);
  }, []);
  const locale = useLocale();
  const promotion = useStorefrontPromotionContext(cart?.lines.length ? cart.cartId : null, cart?.version);
  const [promotionBusy, setPromotionBusy] = useState(false);
  useEffect(() => {
    if (promotion.context?.mode === "V2") { setCouponInput(""); invalidateCoupon(); }
  }, [promotion.context?.mode, invalidateCoupon]);
  const [checkoutHref, setCheckoutHref] = useState("/shipping");
  const applyPendingItems = useCallback((items: StorefrontPendingPaymentItem[]) => {
    setPendingItems(items.filter((item) => !removedPendingIds.current.has(item.checkoutId)));
  }, []);
  const refreshPending = useCallback(() => {
    const mine = ++pendingGeneration.current;
    void loadStorefrontPendingPayments()
      .then((page) => {
        if (mine === pendingGeneration.current) applyPendingItems(page.items);
      })
      .catch(() => undefined);
  }, [applyPendingItems]);
  const removePendingFromCart = useCallback((checkoutId: string) => {
    removedPendingIds.current.add(checkoutId);
    setPendingItems((current) => current.filter((item) => item.checkoutId !== checkoutId));
  }, []);

  useEffect(() => {
    let cancelled = false;
    const mine = ++cartGeneration.current;
    const actor = actorGeneration.current;
    const pending = ++pendingGeneration.current;
    refreshInFlight.current = true;
    setRefreshing(true);
    setBusy(false);
    invalidateCoupon();
    noteCartOwnerRead("cart-route-mount-cart");
    setCouponInput(readStoredCouponCode() ?? "");
    void loadStorefrontCart()
      .then((page) => {
        if (cancelled || mine !== cartGeneration.current) return;
        setCart((previous) => acceptCartSnapshot(previous, page));
        setError(null);
      })
      .catch((cause: unknown) => {
        if (cancelled || mine !== cartGeneration.current) return;
        setError(toCustomerCartMessage(cause));
        setCart(null);
      })
      .finally(() => {
        if (!cancelled && mine === cartGeneration.current) {
          refreshInFlight.current = false;
          setRefreshing(false);
          setLoading(false);
        }
      });
    noteCartOwnerRead("cart-route-mount-pending");
    void loadStorefrontPendingPayments()
      .then((page) => {
        if (cancelled || pending !== pendingGeneration.current) return;
        applyPendingItems(page.items);
      })
      .catch(() => {
        if (!cancelled && pending === pendingGeneration.current) setPendingItems([]);
      });
    noteCartOwnerRead("cart-route-mount-login");
    void requiresCheckoutLogin().then((needsLogin) => {
      if (cancelled || actor !== actorGeneration.current) return;
      setCheckoutHref(needsLogin ? loginPath(locale, `/${locale}/shipping`) : "/shipping");
    });
    return () => {
      cancelled = true;
    };
  }, [locale, applyPendingItems, invalidateCoupon]);

  useEffect(() => {
    const refresh = () => {
      const mine = ++cartGeneration.current;
      refreshInFlight.current = true;
      setRefreshing(true);
      invalidateCoupon();
      noteCartOwnerRead("cart-route-event-cart");
      void loadStorefrontCart()
        .then((page) => {
          if (mine !== cartGeneration.current) return;
          setCart((previous) => acceptCartSnapshot(previous, page));
          setError(null);
        })
        .catch((cause: unknown) => {
          if (mine !== cartGeneration.current) return;
          setError(toCustomerCartMessage(cause));
          setCart(null);
        })
        .finally(() => {
          if (mine !== cartGeneration.current) return;
          refreshInFlight.current = false;
          setRefreshing(false);
          setLoading(false);
        });
    };
    const onAuthChanged = () => {
      const actor = ++actorGeneration.current;
      pendingGeneration.current += 1;
      mutationInFlight.current = false;
      setBusy(false);
      setCart(null);
      setPendingItems([]);
      removedPendingIds.current.clear();
      writeStoredCouponCode(null);
      setCouponInput("");
      refresh();
      refreshPending();
      void requiresCheckoutLogin().then((needsLogin) => {
        if (actor !== actorGeneration.current) return;
        setCheckoutHref(needsLogin ? loginPath(locale, `/${locale}/shipping`) : "/shipping");
      }).catch(() => undefined);
    };
    window.addEventListener(CART_CHANGED_EVENT, refresh);
    window.addEventListener(AUTH_CHANGED_EVENT, onAuthChanged);
    return () => {
      cartGeneration.current += 1;
      actorGeneration.current += 1;
      pendingGeneration.current += 1;
      couponGeneration.current += 1;
      refreshInFlight.current = false;
      mutationInFlight.current = false;
      window.removeEventListener(CART_CHANGED_EVENT, refresh);
      window.removeEventListener(AUTH_CHANGED_EVENT, onAuthChanged);
    };
  }, [invalidateCoupon, locale, refreshPending]);

  // TB-245-R4: پیشنهادها فقط بعد از usable شدن سبد؛ یک درخواست در هر mount؛ شکست بی‌صدا.
  useEffect(() => {
    if (loading) return;
    let cancelled = false;
    noteCartOwnerRead("cart-route-recommendations");
    void loadStorefrontHome()
      .then((home) => {
        if (cancelled) return;
        setRecommendations(pickCartRecommendations(home));
      })
      .catch(() => {
        if (!cancelled) setRecommendations([]);
      });
    return () => {
      cancelled = true;
    };
  }, [loading]);

  async function applyCoupon() {
    if (!cart || promotion.context?.mode !== "Legacy" || refreshInFlight.current || mutationInFlight.current) return;
    const mine = ++couponGeneration.current;
    const revision = cartGeneration.current;
    const isCurrent = () => mine === couponGeneration.current && revision === cartGeneration.current;
    const code = couponInput.trim();
    if (!code) {
      writeStoredCouponCode(null);
      setCouponDiscount(null);
      setCouponMessage("کد تخفیف پاک شد.");
      setCouponBusy(false);
      return;
    }
    writeStoredCouponCode(null);
    setCouponDiscount(null);
    setCouponBusy(true);
    setCouponMessage(null);
    try {
      const preview = await previewStorefrontCheckout(cart.cartId, code);
      if (!isCurrent()) return;
      if (!isSameCartRevision(cart, preview.cartId, preview.cartVersion)) {
        setCouponDiscount(null);
        setCouponMessage(locale === "en" ? "Your cart changed. Apply the code again." : "سبد خرید تغییر کرده است؛ کد را دوباره اعمال کنید.");
        return;
      }
      writeStoredCouponCode(preview.discountAmount > 0 ? code : null);
      setCouponDiscount(preview.discountAmount);
      setCouponMessage(
        preview.discountAmount > 0
          ? `تخفیف ${formatOfferAmount(preview.discountAmount, preview.currency)} اعمال شد.`
          : "این کد برای سبد فعلی قابل اعمال نیست.",
      );
    } catch (cause) {
      if (!isCurrent()) return;
      setCouponMessage(toCustomerCheckoutMessage(cause));
      setCouponDiscount(null);
    } finally {
      if (isCurrent()) setCouponBusy(false);
    }
  }

  async function mutate(action: () => Promise<StorefrontCartPage>) {
    if (mutationInFlight.current || refreshInFlight.current) return;
    const actor = actorGeneration.current;
    const mine = ++cartGeneration.current;
    mutationInFlight.current = true;
    invalidateCoupon();
    setBusy(true);
    setError(null);
    try {
      const page = await action();
      // A successful command normally emits CART_CHANGED before returning.
      if (mine === cartGeneration.current) setCart((previous) => acceptCartSnapshot(previous, page));
    } catch (cause) {
      if (mine === cartGeneration.current) setError(toCustomerCartMessage(cause));
    } finally {
      if (actor === actorGeneration.current) {
        mutationInFlight.current = false;
        setBusy(false);
      }
    }
  }

  if (loading) {
    return (
      <div className="py-16 text-center text-sm text-gray-500" data-testid="cart-loading">
        در حال بارگذاری سبد…
      </div>
    );
  }

  const itemCount = cart?.itemCount ?? 0;
  const currency = cart?.currency ?? "IRR";
  const goodsAvailable = Boolean(cart?.goodsSubtotalAvailable && cart.subtotalExclusiveOfTax != null);
  const subtotal = goodsAvailable ? (cart!.subtotalExclusiveOfTax as number) : null;
  const goodsLabel =
    subtotal != null ? formatOfferAmount(subtotal, currency) : locale === "en" ? "Unavailable" : "نامشخص";
  const discountPercent = promotion.context?.mode !== "Legacy" ? null :
    couponDiscount != null && couponDiscount > 0 && subtotal != null && subtotal > 0
      ? Math.min(100, Math.round((couponDiscount / subtotal) * 100))
      : 0;
  const cartProductIds = new Set((cart?.lines ?? []).map((line) => line.productId).filter(Boolean));
  const recommendationCards = recommendations
    .filter((card) => card.inStock && card.primaryOfferId && !cartProductIds.has(card.productId))
    .slice(0, 8);
  const checkoutBlocked = !goodsAvailable || busy || refreshing || couponBusy || promotionBusy
    || !promotion.context || promotion.context.mode === "Unavailable";

  return (
    <div className="pb-10 bg-section-surface" data-testid="cart-page" data-storefront-surface-role="section">
      <nav className="text-xs text-gray-500 pt-4 mb-2 flex flex-wrap gap-2" aria-label="مسیر صفحه" data-testid="cart-breadcrumb">
        <Link href="/" className="hover:text-primary">
          خانه
        </Link>
        <span>/</span>
        <span className="text-gray-800 font-bold">سبد خرید</span>
      </nav>

      <CartHero itemCount={itemCount} subtotalLabel={goodsLabel} discountPercent={discountPercent} promotionV2={promotion.context?.mode === "V2"} />

      <div id="pending-payments">
        <StorefrontPendingPayments
          items={pendingItems}
          onRefresh={refreshPending}
          onRemoved={removePendingFromCart}
        />
      </div>

      {!cart || cart.lines.length === 0 ? (
        <CartEmpty error={error} hasPending={pendingItems.length > 0} locale={locale} />
      ) : (
        <section className="pt-8 md:pt-10">
          <div className="grid grid-cols-1 lg:grid-cols-3 gap-4 md:gap-6">
            <div className="lg:col-span-2 space-y-3" data-testid="cart-items" data-storefront-surface-role="inherit">
              {error ? (
                <p className="text-sm text-red-600 bg-red-50 border border-red-100 rounded-xl p-3" role="alert">
                  {error}
                </p>
              ) : null}
              <StorefrontCartSellerSections
                lines={cart.lines}
                busy={busy || refreshing}
                locale={locale === "en" ? "en" : "fa"}
                onRemove={(lineId) => void mutate(() => removeCartLine(lineId))}
                onChangeQuantity={(lineId, quantity) =>
                  void mutate(() => changeCartLineQuantity(lineId, quantity))
                }
              />
            </div>

            <div className="lg:col-span-1">
              <div className="lg:sticky lg:top-24 space-y-4" data-testid="cart-summary">
                <div className="bg-surface-elevated rounded-2xl border border-gray-200 p-4 md:p-5 shadow-md" data-storefront-surface-role="elevated">
                  <h2 className="text-base md:text-lg font-black text-gray-900 flex items-center gap-2 mb-4">
                    <CreditCard className="w-4 h-4 text-primary" />
                    خلاصه سفارش
                  </h2>
                  <div className="space-y-2.5 text-sm">
                    <div className="flex justify-between">
                      <span className="text-gray-500">تعداد کالاها</span>
                      <span className="font-bold">{cart.itemCount.toLocaleString("fa-IR")}</span>
                    </div>
                    <div className="flex justify-between" data-testid="cart-summary-goods">
                      <span className="text-gray-500">مبلغ کالا (بدون مالیات)</span>
                      <span
                        className={`font-bold ${goodsAvailable ? "" : "text-amber-700"}`}
                        data-testid="cart-summary-goods-amount"
                        data-goods-available={goodsAvailable ? "true" : "false"}
                      >
                        {goodsLabel}
                      </span>
                    </div>
                    <div className="flex justify-between">
                      <span className="text-gray-500">هزینه ارسال</span>
                      <span className="font-bold text-gray-500">در تسویه</span>
                    </div>
                    <div className="border-t border-gray-200 pt-2.5 flex justify-between" data-testid="cart-summary-pending-final">
                      <span className="font-black">مبلغ نهایی</span>
                      <span className="font-black text-gray-500 text-xs md:text-sm">
                        {promotion.context?.mode === "V2" ? storefrontPromotionMessagesFor(locale).finalAfterShippingPayment : "پس از انتخاب ارسال"}
                      </span>
                    </div>
                  </div>
                  {!goodsAvailable ? (
                    <p
                      className="mt-3 text-xs text-amber-700 bg-amber-50 border border-amber-100 rounded-xl p-2"
                      role="status"
                      data-testid="cart-goods-unavailable"
                    >
                      مبلغ کالا در دسترس نیست؛ ادامه به ارسال فعلاً ممکن نیست.
                    </p>
                  ) : null}
                  {checkoutBlocked ? (
                    <button
                      type="button"
                      disabled
                      className="mt-4 w-full py-3 rounded-2xl font-black text-sm flex items-center justify-center gap-2 bg-gray-300 text-gray-600 cursor-not-allowed"
                      data-testid="cart-checkout-cta"
                      aria-disabled="true"
                    >
                      ادامه خرید
                      <ChevronLeft className="w-4 h-4" />
                    </button>
                  ) : (
                  <Link
                    href={checkoutHref}
                    className="mt-4 w-full py-3 rounded-2xl font-black text-sm flex items-center justify-center gap-2 bg-primary text-white hover:bg-primary-strong shadow-lg shadow-primary/25"
                    data-testid="cart-checkout-cta"
                  >
                    ادامه خرید
                    <ChevronLeft className="w-4 h-4" />
                  </Link>
                  )}
                  <div className="flex items-center justify-center gap-3 mt-3 text-[10px] text-gray-400">
                    <span className="flex items-center gap-1">
                      <Shield className="w-3 h-3" /> پرداخت امن
                    </span>
                  </div>
                </div>

                {promotion.context?.mode === "Legacy" ? <div className="bg-surface rounded-2xl border border-gray-200 p-4 md:p-5 shadow-sm" data-storefront-surface-role="card" data-testid="cart-coupon">
                  <h4 className="text-xs md:text-sm font-bold text-gray-900 flex items-center gap-2 mb-3">
                    <Tag className="w-4 h-4 text-primary" />
                    کد تخفیف
                  </h4>
                  <div className="flex gap-2">
                    <input
                      id="cart-coupon"
                      type="text"
                      value={couponInput}
                      onChange={(e) => {
                        invalidateCoupon();
                        writeStoredCouponCode(null);
                        setCouponInput(e.target.value.toUpperCase());
                      }}
                      placeholder="کد تخفیف"
                      className="flex-1 px-3.5 py-2.5 rounded-xl text-xs bg-gray-50 border border-gray-200 text-gray-900 outline-none focus:ring-2 focus:ring-primary font-mono uppercase"
                    />
                    <button
                      type="button"
                      disabled={couponBusy || busy || refreshing}
                      onClick={() => void applyCoupon()}
                      className="px-4 py-2.5 rounded-xl bg-primary text-white text-xs font-bold hover:bg-blue-700 disabled:opacity-60 shrink-0"
                    >
                      {couponBusy ? "…" : "اعمال"}
                    </button>
                  </div>
                  {couponMessage ? (
                    <p className={`text-[10px] md:text-xs mt-2 leading-5 ${couponDiscount && couponDiscount > 0 ? "text-emerald-700" : "text-amber-700"}`}>
                      {couponMessage}
                    </p>
                  ) : null}
                </div> : promotion.context?.mode === "V2" ? (
                  <StorefrontPromotionCartPanel key={promotion.context.cartId} context={promotion.context}
                    disabled={busy || refreshing} onBusy={setPromotionBusy} />
                ) : (
                  <div className="bg-surface rounded-2xl border border-gray-200 p-4 text-sm" role="status">
                    {promotion.failed || promotion.context?.mode === "Unavailable"
                      ? <button type="button" className="text-primary font-bold" onClick={promotion.retry}>
                          {locale === "en" ? "Retry checkout" : "بررسی دوباره تسویه"}
                        </button>
                      : locale === "en" ? "Checking checkout…" : "در حال بررسی تسویه…"}
                  </div>
                )}
              </div>
            </div>
          </div>
        </section>
      )}

      <CartBenefits />

      {recommendationCards.length > 0 ? (
        <section className="pt-8 md:pt-10" data-testid="cart-recommendations" aria-labelledby="cart-recommendations-title">
          <div className="flex items-end justify-between gap-3 mb-4">
            <h2 id="cart-recommendations-title" className="text-lg md:text-xl font-black text-gray-900">
              پیشنهاد برای شما
            </h2>
          </div>
          <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 gap-3 md:gap-4">
            {recommendationCards.map((card) => (
              <StorefrontProductCardView key={card.productId} card={card} showHoverActions={false} />
            ))}
          </div>
        </section>
      ) : null}
    </div>
  );
}

function CartHero({
  itemCount,
  subtotalLabel,
  discountPercent,
  promotionV2,
}: {
  itemCount: number;
  subtotalLabel: string;
  discountPercent: number | null;
  promotionV2: boolean;
}) {
  const messages = storefrontPromotionMessagesFor(useLocale());
  return (
    <section className="w-full bg-section-accent rounded-2xl md:rounded-3xl" data-testid="cart-hero" data-storefront-surface-role="accent">
      <div className="relative overflow-hidden rounded-2xl md:rounded-3xl bg-gradient-to-l from-primary to-primary-strong min-h-[160px] md:min-h-[180px]">
        <div className="absolute inset-0 opacity-[0.08]">
          <div className="absolute -top-20 -right-20 w-56 h-56 rounded-full bg-surface" />
          <div className="absolute -bottom-16 -left-16 w-40 h-40 rounded-full bg-surface" />
          <div className="absolute top-10 left-1/4 w-20 h-20 rounded-full bg-surface" />
        </div>
        <div className="relative z-10 flex flex-col items-center justify-center text-center p-6 md:p-10">
          <span className="inline-flex items-center gap-1.5 bg-surface/15 backdrop-blur-sm text-white text-[10px] md:text-xs font-bold px-3 py-1.5 rounded-full mb-3">
            <ShoppingBag className="w-3.5 h-3.5" />
            {itemCount.toLocaleString("fa-IR")} کالا در سبد خرید
          </span>
          <h1 className="text-xl md:text-3xl font-black text-white leading-snug mb-1">سبد خرید شما</h1>
          <p className="text-sm md:text-base text-white/80 leading-relaxed">مرور کنید، ویرایش کنید و سفارش دهید</p>
        </div>
      </div>
      <div className="grid grid-cols-3 gap-1.5 md:gap-4 -mt-8 md:-mt-10 relative z-20">
        <MetricCard
          icon={<ShoppingBag className="w-3 h-3 md:w-5 md:h-5 text-primary" />}
          value={itemCount.toLocaleString("fa-IR")}
          label="تعداد کالا"
          tone="blue"
        />
        <MetricCard
          icon={<CreditCard className="w-3 h-3 md:w-5 md:h-5 text-emerald-500" />}
          value={subtotalLabel}
          label={promotionV2 ? messages.subtotalBeforeDiscount : "جمع کل"}
          tone="emerald"
        />
        <MetricCard
          icon={<Percent className="w-3 h-3 md:w-5 md:h-5 text-amber-500" />}
          value={discountPercent === null ? "—" : `٪${discountPercent.toLocaleString("fa-IR")}`}
          label="تخفیف"
          tone="amber"
        />
      </div>
    </section>
  );
}

function MetricCard({
  icon,
  value,
  label,
  tone,
}: {
  icon: ReactNode;
  value: string;
  label: string;
  tone: "blue" | "emerald" | "amber";
}) {
  const bg =
    tone === "blue" ? "bg-primary/10" : tone === "emerald" ? "bg-emerald-50" : "bg-amber-50";
  return (
    <div className="flex items-center gap-1 md:gap-3 p-1.5 md:p-5 rounded-2xl bg-surface border border-gray-200 shadow-lg" data-storefront-surface-role="card">
      <div className={`w-6 h-6 md:w-12 md:h-12 rounded-lg md:rounded-xl ${bg} flex items-center justify-center shrink-0`}>
        {icon}
      </div>
      <div className="min-w-0">
        <p className="text-[9px] md:text-lg font-black text-gray-900 truncate">{value}</p>
        <p className="text-[7px] md:text-xs text-gray-500 truncate leading-tight">{label}</p>
      </div>
    </div>
  );
}

function CartEmpty({
  error,
  hasPending = false,
  locale = "fa",
}: {
  error: string | null;
  hasPending?: boolean;
  locale?: "fa" | "en";
}) {
  const fa = locale === "fa";
  const title = hasPending
    ? fa
      ? "سبد فعال شما خالی است"
      : "Your active cart is empty"
    : fa
      ? "سبد خرید شما خالی است"
      : "Your cart is empty";
  const body = hasPending
    ? fa
      ? "سفارش‌های در انتظار پرداخت بالاتر نمایش داده شده‌اند. می‌توانید خرید جدید را از فروشگاه شروع کنید."
      : "Unpaid orders are shown above. You can start a new purchase from the store."
    : fa
      ? "هنوز کالایی به سبد اضافه نشده است. برای شروع خرید به فروشگاه بروید."
      : "No items have been added yet. Visit the store to start shopping.";
  return (
    <div className="py-16 md:py-24 text-center" data-testid="cart-empty" data-has-pending={hasPending ? "true" : "false"}>
      <div className="w-28 h-28 md:w-36 md:h-36 rounded-full bg-gray-100 flex items-center justify-center mx-auto mb-6">
        <ShoppingBag className="w-14 h-14 md:w-20 md:h-20 text-gray-300" />
      </div>
      <h2 className="text-xl md:text-2xl font-black text-gray-900 mb-2">{title}</h2>
      <p className="text-sm md:text-base text-gray-500 mb-8 max-w-md mx-auto">
        {body}
      </p>
      {error ? <p className="text-sm text-red-600 mb-6">{error}</p> : null}
      <Link
        href="/products"
        className="inline-flex items-center gap-2 px-6 py-3 bg-primary text-white rounded-xl font-black text-sm hover:bg-primary-strong shadow-lg shadow-primary/25"
      >
        <ArrowLeft className="w-4 h-4" />
        بازگشت به فروشگاه
      </Link>
    </div>
  );
}

function CartBenefits() {
  const benefits = [
    { icon: Truck, title: "ارسال مطمئن", desc: "هزینه و روش ارسال در تسویه مشخص می‌شود" },
    { icon: RotateCcw, title: "بازگشت کالا", desc: "طبق سیاست فروشنده و شرایط سفارش" },
    { icon: ShieldCheck, title: "ضمانت اصالت", desc: "تضمین اصل بودن کالا" },
    { icon: HeadphonesIcon, title: "پشتیبانی", desc: "پیگیری سفارش از حساب کاربری شما" },
  ];
  return (
    <section className="pt-8 md:pt-10 bg-section-alternate rounded-2xl px-1" data-testid="cart-benefits" data-storefront-surface-role="alternate">
      <div className="w-full h-px bg-gradient-to-r from-transparent via-gray-200 to-transparent mb-8" />
      <div className="grid grid-cols-2 md:grid-cols-4 gap-3 md:gap-4">
        {benefits.map((item) => (
          <div
            key={item.title}
            className="flex items-center gap-3 p-4 md:p-5 rounded-2xl bg-transparent"
            data-storefront-surface-role="inherit"
          >
            <div className="w-10 h-10 md:w-12 md:h-12 rounded-xl bg-primary/5 flex items-center justify-center shrink-0">
              <item.icon className="w-4 h-4 md:w-5 md:h-5 text-primary" />
            </div>
            <div>
              <p className="text-xs md:text-sm font-bold text-gray-900">{item.title}</p>
              <p className="text-[9px] md:text-xs text-gray-500">{item.desc}</p>
            </div>
          </div>
        ))}
      </div>
    </section>
  );
}

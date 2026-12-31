import {
  cartHeaders,
  assertCartResponseOwner,
  captureCartResponseOwner,
  cartHeadersFromAccess,
  clearCartSession,
  COMMITTED_PROOF_STORE_KEY,
  readCartSession,
  StorefrontCartApiError,
  writeCommittedCheckoutProof,
  writePaymentResultProof,
} from "./storefront-cart-api.ts";
import { customerAuthHeaders } from "../customer-panel/customer-api.ts";
import {
  mapStorefrontCheckout,
  readStoredCouponCode,
  toCustomerCheckoutMessage,
  type StorefrontCheckoutPage,
} from "./storefront-checkout-api.ts";
import {
  mapStorefrontPaymentInitiation,
  toCustomerPaymentMessage,
  type StorefrontPaymentInitiation,
  type StorefrontPaymentMethodId,
} from "./storefront-payment-api.ts";
import { type Locale } from "../../lib/i18n/locale.ts";
import { storefrontPromotionMessagesFor } from "../../lib/i18n/storefront-promotion-messages.ts";
import type { StorefrontPromotionAcceptance } from "./storefront-promotion-quote-api.ts";

/**
 * «کلیک نهایی پرداخت» با آدرس سبد (Order 028) — مسیر واحد پول‌محور بدون commit زودهنگام ارسال.
 *
 * قرارداد مبلغ/موجودی/سیاست مهلت در بک‌اند است: این ماژول هیچ مبلغ، شناسهٔ سفارش، شناسهٔ کاربر یا
 * مهلتی نمی‌سازد و در درخواست نمی‌فرستد. شناسهٔ سبد فقط از مسیر، نسخهٔ مورد انتظار سبد از پیش‌نویس
 * خوانده‌شده، و گواه مهمان از هدر/کوکی متعارف می‌آید.
 */
const FINAL_CLICK_IDEMPOTENCY_KEY = "tooba.storefront.finalClickIdempotency";

function asRecord(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" ? (value as Record<string, unknown>) : null;
}

function readProp(record: Record<string, unknown>, ...names: string[]): unknown {
  for (const name of names) {
    if (Object.prototype.hasOwnProperty.call(record, name) && record[name] !== undefined) {
      return record[name];
    }
  }
  return undefined;
}

function asString(value: unknown, fallback = ""): string {
  return value == null ? fallback : String(value);
}

/**
 * پیش‌نویس خواندنی پرداخت برای سبد Active.
 *
 * مسیر: GET /v1/storefront/cart/{cartId}/payment-draft (Order 011). پاسخ همان قرارداد نقل‌قول متعارف
 * با checkoutId=null است؛ بنابراین هنوز سفارشی ساخته نشده و نه رزروی می‌شود و نه تبدیلی. مبلغ و روش ارسال
 * نمایش‌داده‌شده همیشه از همین پاسخ خام می‌آید (هیچ نقل‌قول جعلی ساخته نمی‌شود).
 */
export async function loadCartPaymentDraft(
  cartId: string,
  couponCode?: string | null,
): Promise<StorefrontCheckoutPage> {
  const query = new URLSearchParams();
  const code = resolveCouponIntent(couponCode);
  if (code) query.set("couponCode", code);
  const suffix = query.size > 0 ? `?${query.toString()}` : "";
  const response = await fetch(`/v1/storefront/cart/${encodeURIComponent(cartId)}/payment-draft${suffix}`, {
    method: "GET",
    cache: "no-store",
    headers: {
      ...cartHeaders(),
      ...customerAuthHeaders(),
    },
  });
  const payload: unknown = await response.json().catch(() => null);
  if (!response.ok) {
    const record = asRecord(payload);
    throw new StorefrontCartApiError(
      response.status,
      record ? asString(readProp(record, "errorCode", "ErrorCode")) || null : null,
      record ? asString(readProp(record, "detail", "Detail")) || null : null,
      { checkoutId: readProblemCheckoutId(record) },
    );
  }
  const page = mapStorefrontCheckout(payload);
  if (!page) {
    throw new StorefrontCartApiError(500, "checkout.invalid", "پاسخ پیش‌نویس پرداخت نامعتبر است.");
  }
  return page;
}

/** شناسهٔ سفارشِ نگه‌داشته‌شده در ProblemDetails برای بازیابی همان سفارش پس از شکست پس از commit. */
function readProblemCheckoutId(record: Record<string, unknown> | null): string | null {
  if (!record) return null;
  const raw = readProp(record, "checkoutId", "CheckoutId");
  return raw == null ? null : asString(raw) || null;
}

/**
 * کلید idempotency پایدار برای «همان عملیات»: تا زمانی که سبد یا روش پرداخت عوض نشود، هر رندر/تلاش
 * دوبارهٔ React همان کلید را می‌فرستد و کلیک دوم همان سفارش/پرداخت را replay می‌کند. تغییر روش پرداخت
 * (یا سبد) یک قصد/تلاش متمایز است و کلید خودش را دارد.
 */
function finalClickIdempotencyKey(cartId: string, providerCode: string, acceptance?: StorefrontPromotionAcceptance): string {
  const provider = providerCode.trim().toLowerCase() || "gateway";
  const scope = `${FINAL_CLICK_IDEMPOTENCY_KEY}.${cartId}.${provider}`;
  const scoped = acceptance ? `${scope}.v2.${acceptance.cartVersion}.${acceptance.body.payableFingerprint}` : scope;
  if (typeof window === "undefined") return crypto.randomUUID();
  const existing = window.sessionStorage.getItem(scoped);
  if (existing) return existing;
  const created = crypto.randomUUID();
  window.sessionStorage.setItem(scoped, created);
  return created;
}

function providerCodeFor(method: StorefrontPaymentMethodId, explicit?: string | null): string {
  const trimmed = explicit?.trim();
  if (trimmed) return trimmed;
  return method === "wallet" ? "wallet" : method === "manual" ? "manual" : "gateway";
}

/**
 * پاسخ 028 وضعیت را در paymentStatus می‌دهد؛ قرارداد متعارف شروع پرداخت آن را status می‌نامد.
 * نرمال‌سازی فقط نام را یکسان می‌کند و هیچ مقداری را جعل/تخمین نمی‌زند.
 */
function normalizeInitiationPayload(payload: unknown): unknown {
  const record = asRecord(payload);
  if (!record) return payload;
  return {
    ...record,
    status: asString(readProp(record, "status", "Status")) || asString(readProp(record, "paymentStatus", "PaymentStatus")),
  };
}

/** Only an already-dispatched V2 request may offer recovery. The closure retains its exact
 * key/body and captured owner in memory, not a new quote or a persisted coupon credential. */
export class StorefrontPromotionPaymentUnknownError extends Error {
  readonly recover: () => Promise<StorefrontPaymentInitiation>;
  constructor(recover: () => Promise<StorefrontPaymentInitiation>) {
    super("PromotionPaymentOutcomeUnknown");
    this.recover = recover;
  }
}

export interface StorefrontFinalClickInput {
  cartId: string;
  expectedCartVersion: number;
  method: StorefrontPaymentMethodId;
  providerCode?: string | null;
  /**
   * TB-237-R1: قصد کوپن. `undefined` یعنی «همان قصد ذخیره‌شدهٔ جاری»؛ `null`/تهی یعنی
   * «صریحاً پاک شد» و هرگز به مقدار ذخیره‌شده برنمی‌گردد.
   */
  couponCode?: string | null;
  /**
   * TB-237-R1: نسخهٔ ریشهٔ انتخاب capture‌شده به‌صورت متن دقیق، از همان نمای
   * پیش‌نویس پرداخت سرور. `null` یعنی مسیر قدیمی/بدون انتخاب capture‌شده.
   */
  expectedSelectionRevision?: string | null;
  /** Explicit confirmation of a current V2 proposal; never inferred from legacy cart/coupon state. */
  promotionAcceptance?: StorefrontPromotionAcceptance;
}

/** قصد کوپن: `undefined` = قصد ذخیره‌شدهٔ جاری، `null`/تهی = صریحاً بدون کوپن. */
function resolveCouponIntent(couponCode: string | null | undefined): string | null {
  if (couponCode === undefined) return readStoredCouponCode();
  const trimmed = couponCode?.trim() ?? "";
  return trimmed.length > 0 ? trimmed : null;
}

/**
 * کلیک نهایی: تنها نقطهٔ شروع پرداخت روی سبد Active.
 *
 * مسیر: POST /v1/storefront/cart/{cartId}/start-payment (Order 028). بدنه فقط نسخهٔ سبد + کلید
 * idempotency + انتخاب روش + کد تخفیف ذخیره‌شده است؛ مبلغ/شناسهٔ سفارش/شناسهٔ کاربر/مهلت از مرورگر نمی‌آید.
 */
export async function startFinalClickPayment(
  input: StorefrontFinalClickInput,
): Promise<StorefrontPaymentInitiation> {
  // Retain this dispatched intent, not mutable caller state, for an exact recovery.
  input = Object.freeze({ ...input });
  const providerCode = providerCodeFor(input.method, input.providerCode);
  const acceptance = input.promotionAcceptance;
  const owner = acceptance === undefined ? null : captureCartResponseOwner();
  if (acceptance !== undefined) {
    if (!acceptance || acceptance.cartId !== input.cartId.toLowerCase()
        || acceptance.cartVersion !== input.expectedCartVersion
        || acceptance.shippingSelectionRevision !== input.expectedSelectionRevision
        || input.couponCode?.trim() || owner?.access.cartId?.toLowerCase() !== acceptance.cartId) {
      throw new StorefrontCartApiError(409, "checkout.price.changed");
    }
    acceptance.assertCurrent();
  }
  // Never forward or read the raw legacy coupon intent for an explicit V2 request.
  const coupon = acceptance ? null : resolveCouponIntent(input.couponCode);
  const idempotencyKey = finalClickIdempotencyKey(input.cartId, providerCode, acceptance);
  const recover = () => send(true);

  async function send(recoveryOnly: boolean): Promise<StorefrontPaymentInitiation> {
    if (owner) assertCartResponseOwner(owner);
    if (recoveryOnly && (!owner || !acceptance)) throw new StorefrontCartApiError(409, "checkout.rejected");
    const v2 = acceptance ? { promotionQuoteVersion: 2, promotionAcceptance: acceptance.body,
      ...(recoveryOnly ? { promotionRecoveryOnly: true } : {}) } : {};
    const headers = {
      "content-type": "application/json",
      ...(owner ? cartHeadersFromAccess(owner.access) : cartHeaders()),
      ...customerAuthHeaders(),
    };
    let response: Response;
    try {
      response = await fetch(`/v1/storefront/cart/${encodeURIComponent(input.cartId)}/start-payment`, {
        method: "POST",
        cache: "no-store",
        headers,
        body: JSON.stringify({
          expectedCartVersion: input.expectedCartVersion,
          idempotencyKey,
          useWallet: input.method === "wallet",
          providerCode,
          couponCode: coupon || null,
          expectedSelectionRevision: input.expectedSelectionRevision ?? null,
          ...v2,
        }),
      });
    } catch (cause) {
      if (owner) {
        assertCartResponseOwner(owner);
        throw new StorefrontPromotionPaymentUnknownError(recover);
      }
      throw cause;
    }
    const payload: unknown = await response.json().catch(() => null);
    if (owner) assertCartResponseOwner(owner);
    if (!response.ok) {
      const problemCheckoutId = readProblemCheckoutId(asRecord(payload));
      if (problemCheckoutId) persistCommittedProof(problemCheckoutId, input.cartId);
      const record = asRecord(payload);
      const code = record ? asString(readProp(record, "errorCode", "ErrorCode")) || null : null;
      // Only an authoritative, conclusive rejection can release the customer to reprice.
      // An ambiguous response or recovery rejection must never trigger a fresh submission.
      if (owner && !problemCheckoutId && (recoveryOnly || response.status >= 500
          || response.status === 408 || !code || code === "checkout.rejected"))
        throw new StorefrontPromotionPaymentUnknownError(recover);
      throw new StorefrontCartApiError(response.status, code,
        record ? asString(readProp(record, "detail", "Detail")) || null : null,
        { checkoutId: problemCheckoutId });
    }
    const initiation = mapStorefrontPaymentInitiation(normalizeInitiationPayload(payload));
    if (!initiation || (owner && !initiation.checkoutId)) {
      if (owner) throw new StorefrontPromotionPaymentUnknownError(recover);
      throw new StorefrontCartApiError(500, "payment.rejected", "پاسخ شروع پرداخت نامعتبر بود.");
    }
    if (initiation.checkoutId) persistFinalClickSuccess(initiation, input.cartId);
    return initiation;
  }

  return send(false);
}

/** اثبات سفارش متعهد را برای بازیابی همان سفارش می‌نویسد (بدون دست‌زدن به اشاره‌گر سبد). */
function persistCommittedProof(checkoutId: string, sourceCartId: string): void {
  writeCommittedCheckoutProof({
    checkoutId,
    cartId: sourceCartId,
    guestSecret: readCartSession().guestSecret ?? "",
    storeKey: COMMITTED_PROOF_STORE_KEY,
  });
}

/**
 * پس از شروع موفق: اثبات سفارش + اثبات نتیجهٔ پرداخت نوشته می‌شود و اشاره‌گر سبد فعال جدا می‌گردد
 * (سبد مصرف شده است). صفحهٔ نتیجه/بازیابی از همین اثبات تغذیه می‌شود، نه از سبد فعال جدید.
 */
function persistFinalClickSuccess(initiation: StorefrontPaymentInitiation, sourceCartId: string): void {
  const guestSecret = readCartSession().guestSecret ?? "";
  persistCommittedProof(initiation.checkoutId as string, sourceCartId);
  writePaymentResultProof({
    paymentId: initiation.paymentId,
    checkoutId: initiation.checkoutId,
    cartId: sourceCartId,
    guestSecret,
  });
  clearCartSession();
}

/**
 * پیام مشتری برای شکست کلیک نهایی. هیچ کد فنی و هیچ ادعای «تمدید خودکار» ساخته نمی‌شود:
 * برای مهلت رزرو ازدست‌رفته فقط مسیر عملی «بازگشت به سبد» پیشنهاد می‌شود.
 */
export function toCustomerFinalClickMessage(error: unknown, locale: Locale = "fa"): string {
  const fa = locale === "fa";
  if (error instanceof StorefrontCartApiError) {
    switch (error.errorCode) {
      case "checkout.open_unpaid_limit_reached":
      case "checkout.reservation_commit_limit_reached":
      case "checkout.price.changed":
        return toCustomerCheckoutMessage(error, locale);
      case "payment.reservation.not_payable":
        return fa
          ? "مهلت نگه‌داری موجودی این سفارش دیگر قابل شروع نیست. به سبد خرید برگردید، سفارش را بازبینی کنید و دوباره تلاش کنید."
          : "The stock hold for this order can no longer be started. Return to the cart, review it, then try again.";
      case "payment.wallet.mixed_deferred":
        // نقل‌قول کیف‌پول بین پیش‌نمایش و کلیک نهایی تغییر کرده است (سرور همچنان authoritative است و هیچ
        // برداشتی رخ نداده). پیام فقط مسیر عملی «بازگشت به سبد/انتخاب روش دیگر» را پیشنهاد می‌کند.
        return fa
          ? "موجودی کیف پول برای پرداخت کامل این سبد کافی نیست یا تغییر کرده است. به سبد خرید برگردید و روش دیگری انتخاب کنید یا موجودی را بررسی کنید."
          : "Your wallet balance no longer covers this cart in full. Return to the cart and choose another method or review your balance.";
      case "payment.wallet.insufficient":
        return fa
          ? "موجودی کیف پول برای پرداخت کامل این سبد کافی نیست. روش دیگری انتخاب کنید."
          : "Your wallet balance is not enough to pay for this cart in full. Choose another method.";
      case "checkout.inventory.unavailable":
        return fa
          ? "موجودی یکی از کالاها در دسترس نیست. به سبد خرید برگردید و سبد را بازبینی کنید."
          : "One of the items is no longer available. Return to the cart and review it.";
      case "checkout.cart.missing":
      case "shipping.cart.missing":
        return fa
          ? "سبد خرید پیدا نشد. لطفاً دوباره از سبد شروع کنید."
          : "The cart was not found. Please restart from the cart.";
      case "checkout.cart.expired":
      case "cart.expired":
        return fa
          ? "سبد خرید منقضی شده است. لطفاً دوباره از سبد شروع کنید."
          : "The cart has expired. Please restart from the cart.";
      case "shipping.selection.required":
        return fa
          ? "اطلاعات ارسال این سبد ذخیره نشده است. مرحلهٔ ارسال را دوباره تکمیل کنید."
          : "Shipping details for this cart were not saved. Complete the shipping step again.";
      case "checkout.cart.empty":
        return fa ? "سبد خرید خالی است." : "The cart is empty.";
      case "checkout.version.conflict":
      case "cart.version.conflict":
        return fa
          ? "سبد خرید شما هم‌زمان در جای دیگری تغییر کرده است. برای دیدن مبالغ به‌روز به سبد برگردید و دوباره تلاش کنید."
          : "Your cart changed elsewhere. Return to the cart to see updated amounts, then try again.";
      case "checkout.access.denied":
      case "payment.access.denied":
        return fa
          ? "دسترسی به اطلاعات پرداخت این سبد تأیید نشد. لطفاً دوباره از بخش سفارش‌های خود وارد پرداخت شوید."
          : "Access to this cart payment was not confirmed. Re-enter payment from your orders.";
      default:
        return toCustomerPaymentMessage(error);
    }
  }
  return toCustomerPaymentMessage(error);
}

/** V2 never surfaces transport details/codes or legacy Persian fallbacks on an English route. */
export function toCustomerPromotionPaymentMessage(error: unknown, locale: Locale): string {
  const messages = storefrontPromotionMessagesFor(locale);
  if (!(error instanceof StorefrontCartApiError)) return messages.paymentUnavailable;
  switch (error.errorCode) {
    case "checkout.price.changed":
    case "checkout.version.conflict":
    case "cart.version.conflict":
    case "shipping.selection.required": return messages.paymentPriceChanged;
    case "checkout.access.denied":
    case "payment.access.denied": return messages.paymentAccessDenied;
    case "payment.method.unavailable": return messages.paymentMethodUnavailable;
    case "checkout.cart.missing":
    case "checkout.cart.expired":
    case "checkout.cart.empty":
    case "cart.expired":
    case "checkout.inventory.unavailable": return messages.paymentCartUnavailable;
    default: return messages.paymentUnavailable;
  }
}

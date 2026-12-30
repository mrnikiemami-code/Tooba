import { loadStorefrontSession, storefrontSessionGeneration } from "./storefront-identity-api.ts";
import { acceptLanguageForLocale, type Locale } from "../../lib/i18n/locale.ts";
import { readBrowserLocaleCookie } from "../../lib/i18n/locale-cookie.ts";
import { isDisplayableServerDetail } from "../../lib/i18n/displayable-server-detail.ts";
import { cartErrorText } from "./storefront-customer-error-text.ts";

/**
 * نشست انتقال هویت مهمان سبد. حقیقت مبلغ/تعداد در sessionStorage نیست.
 */
const CART_ID_KEY = "tooba.storefront.cartId";
const GUEST_SECRET_KEY = "tooba.storefront.guestSecret";
let cartSessionRevision = 0;
let cartContentGeneration = 0;

/** Monotonic browser generation of successful cart mutations, independent of ownership. */
export function storefrontCartContentGeneration(): number { return cartContentGeneration; }

export const CART_CHANGED_EVENT = "tooba-cart-changed";

/**
 * شناسه و راز مهمان را برای حمل درخواست می‌خواند. Totals را نگه نمی‌دارد.
 */
export function readCartSession(): { cartId: string | null; guestSecret: string | null } {
  if (typeof window === "undefined") {
    return { cartId: null, guestSecret: null };
  }
  return {
    cartId: window.sessionStorage.getItem(CART_ID_KEY),
    guestSecret: window.sessionStorage.getItem(GUEST_SECRET_KEY),
  };
}

/**
 * اعلام تغییر محتوای سبد برای UI (نشان هدر / مینی‌سبد / صفحهٔ سبد).
 * فقط بعد از جهش واقعی فراخوانی شود — نه بعد از GET معمولی؛ وگرنه حلقهٔ رفرش ساخته می‌شود.
 */
export function notifyCartChanged(): void {
  if (typeof window === "undefined") {
    return;
  }
  cartContentGeneration += 1;
  window.dispatchEvent(new Event(CART_CHANGED_EVENT));
}

/**
 * پس از ساخت سبد، فقط شناسه و راز را ذخیره می‌کند.
 * به‌تنهایی رویداد UI شلیک نمی‌کند.
 */
export function writeCartSession(cartId: string, guestSecret: string | null | undefined): void {
  const before = readCartSession();
  const nextSecret = guestSecret === undefined && before.cartId === cartId ? before.guestSecret : guestSecret ?? null;
  if (before.cartId !== cartId || before.guestSecret !== nextSecret) cartSessionRevision += 1;
  window.sessionStorage.setItem(CART_ID_KEY, cartId);
  if (nextSecret) {
    window.sessionStorage.setItem(GUEST_SECRET_KEY, nextSecret);
  } else {
    window.sessionStorage.removeItem(GUEST_SECRET_KEY);
  }
}

/**
 * برای User-Preview: اگر URL شامل cartId/guestSecret باشد نشست را یک‌بار seed می‌کند.
 * فقط Development/preview؛ حقیقت مبلغ همچنان از Host است.
 */
export function bootstrapCartSessionFromQuery(params: {
  cartId?: string | null;
  guestSecret?: string | null;
}): boolean {
  if (typeof window === "undefined") {
    return false;
  }
  const cartId = params.cartId?.trim();
  const guestSecret = params.guestSecret?.trim();
  if (!cartId || !guestSecret) {
    return false;
  }
  writeCartSession(cartId, guestSecret);
  notifyCartChanged();
  return true;
}

/**
 * فقط اشاره‌گر سبد فعال را پاک می‌کند. اثبات سفارش/پرداخت متعهد باقی می‌ماند.
 */
export function clearCartSession(): void {
  if (typeof window === "undefined") {
    return;
  }
  cartSessionRevision += 1;
  window.sessionStorage.removeItem(CART_ID_KEY);
  window.sessionStorage.removeItem(GUEST_SECRET_KEY);
  notifyCartChanged();
}

const PAYMENT_RESULT_PROOF_KEY = "tooba.storefront.paymentResultProof";
const COMMITTED_CHECKOUT_PROOFS_KEY = "tooba.storefront.committedCheckoutProofs";
export const COMMITTED_PROOF_STORE_KEY = "storefront";

export type StorefrontPaymentResultProof = {
  paymentId: string;
  checkoutId: string;
  cartId: string;
  guestSecret: string;
};

export type StorefrontCommittedCheckoutProof = {
  checkoutId: string;
  cartId: string;
  guestSecret: string;
  storeKey: string;
};

export type StorefrontCommittedAccess = {
  cartId: string | null;
  guestSecret: string | null;
};

/**
 * قبل از detach سبد فعال، اثبات باریک نتیجهٔ پرداخت را نگه می‌دارد.
 */
export function writePaymentResultProof(proof: StorefrontPaymentResultProof): void {
  if (typeof window === "undefined") {
    return;
  }
  const paymentId = proof.paymentId?.trim();
  const checkoutId = proof.checkoutId?.trim();
  const cartId = proof.cartId?.trim();
  const guestSecret = proof.guestSecret?.trim() ?? "";
  if (!paymentId || !checkoutId || !cartId) {
    return;
  }
  window.sessionStorage.setItem(
    PAYMENT_RESULT_PROOF_KEY,
    JSON.stringify({ paymentId, checkoutId, cartId, guestSecret }),
  );
}

/**
 * اثبات نتیجهٔ پرداخت برای همان paymentId (یا آخرین ذخیره).
 */
export function readPaymentResultProof(paymentId?: string | null): StorefrontPaymentResultProof | null {
  if (typeof window === "undefined") {
    return null;
  }
  const raw = window.sessionStorage.getItem(PAYMENT_RESULT_PROOF_KEY);
  if (!raw) {
    return null;
  }
  try {
    const parsed = JSON.parse(raw) as StorefrontPaymentResultProof;
    if (!parsed?.paymentId || !parsed.cartId) {
      return null;
    }
    if (paymentId && parsed.paymentId !== paymentId) {
      return null;
    }
    return parsed;
  } catch {
    return null;
  }
}

function readCommittedCheckoutProofMap(): Record<string, StorefrontCommittedCheckoutProof> {
  if (typeof window === "undefined") {
    return {};
  }
  const raw = window.sessionStorage.getItem(COMMITTED_CHECKOUT_PROOFS_KEY);
  if (!raw) {
    return {};
  }
  try {
    const parsed = JSON.parse(raw) as Record<string, StorefrontCommittedCheckoutProof>;
    return parsed && typeof parsed === "object" ? parsed : {};
  } catch {
    return {};
  }
}

/**
 * اثبات سفارش متعهد را به‌ازای checkoutId می‌نویسد و کلیدهای دیگر را بازنویسی نمی‌کند.
 */
export function writeCommittedCheckoutProof(proof: StorefrontCommittedCheckoutProof): void {
  if (typeof window === "undefined") {
    return;
  }
  const checkoutId = proof.checkoutId?.trim();
  const cartId = proof.cartId?.trim();
  const guestSecret = proof.guestSecret?.trim() ?? "";
  const storeKey = (proof.storeKey?.trim() || COMMITTED_PROOF_STORE_KEY);
  if (!checkoutId || !cartId) {
    return;
  }
  const next = readCommittedCheckoutProofMap();
  next[checkoutId] = { checkoutId, cartId, guestSecret, storeKey };
  window.sessionStorage.setItem(COMMITTED_CHECKOUT_PROOFS_KEY, JSON.stringify(next));
}

export function listCommittedCheckoutProofs(): StorefrontCommittedCheckoutProof[] {
  return Object.values(readCommittedCheckoutProofMap()).filter((proof) => {
    if (!proof?.checkoutId || !proof.cartId) {
      return false;
    }
    if (proof.storeKey && proof.storeKey !== COMMITTED_PROOF_STORE_KEY) {
      return false;
    }
    return true;
  });
}

export function removeCommittedCheckoutProof(checkoutId: string): void {
  if (typeof window === "undefined") {
    return;
  }
  const id = checkoutId?.trim();
  if (!id) {
    return;
  }
  const next = readCommittedCheckoutProofMap();
  if (!(id in next)) {
    return;
  }
  delete next[id];
  window.sessionStorage.setItem(COMMITTED_CHECKOUT_PROOFS_KEY, JSON.stringify(next));
}

export function readCommittedCheckoutProof(checkoutId: string): StorefrontCommittedCheckoutProof | null {
  const id = checkoutId?.trim();
  if (!id) {
    return null;
  }
  const proof = readCommittedCheckoutProofMap()[id];
  if (!proof?.checkoutId || !proof.cartId) {
    return null;
  }
  if (proof.storeKey && proof.storeKey !== COMMITTED_PROOF_STORE_KEY) {
    return null;
  }
  return proof;
}

/**
 * مالکیت نتیجهٔ پرداخت. به سبد فعال جدید برنمی‌گردد.
 */
export function resolvePaymentResultAccess(paymentId?: string | null): StorefrontCommittedAccess {
  const proof = readPaymentResultProof(paymentId);
  if (proof) {
    return { cartId: proof.cartId, guestSecret: proof.guestSecret };
  }
  return { cartId: null, guestSecret: null };
}

/**
 * مالکیت پرداخت/checkout پس از commit. سبد فعال منبع اختیار نیست.
 */
export function resolveCommittedCheckoutAccess(
  checkoutId: string,
  paymentId?: string | null,
): StorefrontCommittedAccess {
  if (paymentId) {
    const paymentProof = readPaymentResultProof(paymentId);
    if (paymentProof && paymentProof.checkoutId === checkoutId) {
      return { cartId: paymentProof.cartId, guestSecret: paymentProof.guestSecret };
    }
  }
  const committed = readCommittedCheckoutProof(checkoutId);
  if (committed) {
    return { cartId: committed.cartId, guestSecret: committed.guestSecret };
  }
  return { cartId: null, guestSecret: null };
}

/**
 * پس از commit موفق: اثبات سفارش را می‌نویسد و اشاره‌گر سبد فعال را جدا می‌کند.
 */
export function persistCommittedCheckoutAndDetachActiveCart(checkoutId: string, sourceCartId: string): void {
  const session = readCartSession();
  writeCommittedCheckoutProof({
    checkoutId,
    cartId: sourceCartId,
    guestSecret: session.guestSecret ?? "",
    storeKey: COMMITTED_PROOF_STORE_KEY,
  });
  clearCartSession();
}

export function persistPaymentResultProofFromAccess(
  mapped: { paymentId: string; checkoutId: string },
  access: StorefrontCommittedAccess,
): void {
  if (!access.cartId) {
    return;
  }
  writePaymentResultProof({
    paymentId: mapped.paymentId,
    checkoutId: mapped.checkoutId,
    cartId: access.cartId,
    guestSecret: access.guestSecret ?? "",
  });
}

export function isActiveShoppingCartStatus(status: string | null | undefined): boolean {
  const normalized = (status ?? "Active").trim().toLowerCase();
  return normalized === "active";
}

export type {
  StorefrontCartCurrencyTotal,
  StorefrontCartLine,
  StorefrontCartPage,
} from "./storefront-cart-map.ts";
export { mapStorefrontCart } from "./storefront-cart-map.ts";
import {
  mapStorefrontCart,
  type StorefrontCartPage,
} from "./storefront-cart-map.ts";

function asRecord(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" ? (value as Record<string, unknown>) : null;
}

function readProp(record: Record<string, unknown>, camel: string, pascal: string): unknown {
  return record[camel] ?? record[pascal];
}

function asString(value: unknown, fallback = ""): string {
  return value == null ? fallback : String(value);
}

export type StorefrontCartApiErrorMeta = {
  currentCount?: number;
  maxCount?: number;
  nextAvailableAt?: string | null;
  /** شناسهٔ سفارشِ پایدارشده در ProblemDetails برای بازیابی همان سفارش پس از شکست پس از commit. */
  checkoutId?: string | null;
};

export class StorefrontCartApiError extends Error {
  readonly status: number;
  readonly errorCode: string | null;
  readonly detail: string | null;
  readonly meta: StorefrontCartApiErrorMeta;

  constructor(status: number, errorCode: string | null, detail?: string | null, meta?: StorefrontCartApiErrorMeta) {
    super(detail ?? errorCode ?? "خطای سبد");
    this.status = status;
    this.errorCode = errorCode;
    this.detail = detail ?? null;
    this.meta = meta ?? {};
  }
}

const TECHNICAL_CART_ERROR = /Held|reservation|رزرو|آزادسازی/i;
const RAW_TECHNICAL_DETAIL = /Exception|Npgsql|Postgres|Microsoft\.|System\.|Tooba\.|\bat\s/i;

/**
 * پیام قابل‌نمایش مشتری. واژگان فنی رزرو موجودی و نام استثنای سرویس را پنهان می‌کند،
 * و متن سرور را فقط در خط زبان فعال می‌پذیرد (نشت انگلیسی روی UI فارسی ممنوع).
 */
export function toCustomerCartMessage(error: unknown, locale: Locale = "fa"): string {
  if (error instanceof StorefrontCartApiError) {
    if (isDisplayableServerDetail(error.detail, locale)) {
      return error.detail as string;
    }
    return cartErrorText(error.errorCode, locale);
  }
  if (error instanceof Error) {
    if (TECHNICAL_CART_ERROR.test(error.message)) {
      return cartErrorText("cart.inventory.stale", locale);
    }
    if (RAW_TECHNICAL_DETAIL.test(error.message) || !isDisplayableServerDetail(error.message, locale)) {
      return cartErrorText("cart.generic", locale);
    }
    return error.message;
  }
  return cartErrorText("cart.failed", locale);
}

export type CartResponseOwner = Readonly<{
  identity: number;
  revision: number;
  access: ReturnType<typeof readCartSession>;
}>;

export function captureCartResponseOwner(): CartResponseOwner {
  return { identity: storefrontSessionGeneration(), revision: cartSessionRevision, access: readCartSession() };
}

function assertIdentityGeneration(identity: number): void {
  if (identity !== storefrontSessionGeneration()) {
    throw new StorefrontCartApiError(409, "cart.version.conflict");
  }
}

/** A completed request cannot restore an earlier actor or overwrite a different active cart. */
export function assertCartResponseOwner(owner: CartResponseOwner, returned?: StorefrontCartPage): void {
  assertIdentityGeneration(owner.identity);
  const current = readCartSession();
  if (owner.revision === cartSessionRevision
      && owner.access.cartId === current.cartId && owner.access.guestSecret === current.guestSecret) return;
  // Concurrent authoritative reads of the same newly installed cart may both complete.
  if (returned && returned.cartId === current.cartId
      && (returned.guestSecret ?? null) === current.guestSecret) return;
  throw new StorefrontCartApiError(409, "cart.version.conflict");
}

async function parseCartResponse(response: Response, owner: CartResponseOwner, expectedCartId?: string): Promise<StorefrontCartPage> {
  const payload: unknown = await response.json().catch(() => null);
  assertIdentityGeneration(owner.identity);
  if (!response.ok) {
    assertCartResponseOwner(owner);
    const record = asRecord(payload);
    throw new StorefrontCartApiError(
      response.status,
      record ? asString(readProp(record, "errorCode", "ErrorCode")) || null : null,
      record ? asString(readProp(record, "detail", "Detail")) || null : null,
    );
  }
  const cart = mapStorefrontCart(payload);
  if (!cart) {
    throw new StorefrontCartApiError(response.status, "cart.invalid", "پاسخ سبد نامعتبر است.");
  }
  assertCartResponseOwner(owner, cart);
  if (expectedCartId && cart.cartId !== expectedCartId) throw new StorefrontCartApiError(409, "cart.version.conflict");
  persistActiveCartSession(cart);
  return cart;
}

let mergeInFlight: Promise<StorefrontCartPage | null> | null = null;
let lastMergedAuthUserId: string | null = null;
let mergeGeneration = 0;

/**
 * Clears the login-transition merge lock so the next login can merge once.
 */
export function resetStorefrontMergeTransition(): void {
  mergeGeneration += 1;
  mergeInFlight = null;
  lastMergedAuthUserId = null;
}

export async function mergeStorefrontCartAfterLogin(): Promise<StorefrontCartPage | null> {
  if (mergeInFlight) {
    return mergeInFlight;
  }
  const generation = mergeGeneration;
  const identityGeneration = storefrontSessionGeneration();
  const request = runMergeAfterLogin(generation, identityGeneration).finally(() => {
    if (mergeInFlight === request) mergeInFlight = null;
  });
  mergeInFlight = request;
  return request;
}

async function runMergeAfterLogin(generation: number, identityGeneration: number): Promise<StorefrontCartPage | null> {
  const identity = await loadStorefrontSession();
  assertIdentityGeneration(identityGeneration);
  if (generation !== mergeGeneration || !identity.authenticated) return null;
  const guestPending = Boolean(readCartSession().guestSecret);
  if (identity.authenticated && identity.userId && lastMergedAuthUserId === identity.userId && !guestPending) {
    return null;
  }
  const owner = captureCartResponseOwner();
  const session = owner.access;
  const response = await fetch("/v1/storefront/cart/merge", {
    method: "POST",
    cache: "no-store",
    credentials: "include",
    headers: cartHeadersFromAccess(session),
    body: JSON.stringify(session.cartId ? { cartId: session.cartId } : {}),
  });
  if (!response.ok) {
    assertCartResponseOwner(owner);
    return null;
  }
  const cart = mapStorefrontCart(await response.json().catch(() => null));
  if (generation !== mergeGeneration) return null;
  assertCartResponseOwner(owner, cart ?? undefined);
  if (!cart || !isActiveShoppingCartStatus(cart.status)) return null;
  writeCartSession(cart.cartId, null);
  if (identity.authenticated && identity.userId) {
    lastMergedAuthUserId = identity.userId;
  }
  notifyCartChanged();
  return cart;
}

async function isStorefrontAuthenticated(): Promise<boolean> {
  const session = await loadStorefrontSession();
  return session.authenticated;
}

async function loadAuthenticatedCurrentCart(): Promise<StorefrontCartPage | null> {
  const owner = captureCartResponseOwner();
  const response = await fetch("/v1/storefront/cart/current", {
    cache: "no-store",
    credentials: "include",
  });
  if (!response.ok) {
    assertCartResponseOwner(owner);
    return null;
  }
  const cart = mapStorefrontCart(await response.json().catch(() => null));
  assertCartResponseOwner(owner, cart ?? undefined);
  if (!cart || !isActiveShoppingCartStatus(cart.status)) return null;
  const guestPending = Boolean(readCartSession().guestSecret);
  if (guestPending && cart.lines.length === 0) {
    return cart;
  }
  writeCartSession(cart.cartId, null);
  return cart;
}

function persistActiveCartSession(cart: StorefrontCartPage): void {
  if (!isActiveShoppingCartStatus(cart.status)) {
    return;
  }
  if (cart.guestSecret) {
    writeCartSession(cart.cartId, cart.guestSecret);
  } else {
    const current = readCartSession();
    writeCartSession(cart.cartId, current.cartId === cart.cartId ? current.guestSecret : null);
  }
}

export function cartHeaders(version?: number): HeadersInit {
  return cartHeadersFromAccess(readCartSession(), version);
}

export function cartHeadersFromAccess(access: StorefrontCommittedAccess, version?: number): HeadersInit {
  const headers: Record<string, string> = {
    "content-type": "application/json",
    "accept-language": acceptLanguageForLocale(readBrowserLocaleCookie()),
  };
  if (access.guestSecret) {
    headers["X-Tooba-Guest-Secret"] = access.guestSecret;
  }
  if (version != null) {
    headers["X-Tooba-Cart-Version"] = String(version);
  }
  return headers;
}

async function createFreshActiveCart(): Promise<StorefrontCartPage> {
  const owner = captureCartResponseOwner();
  const created = await fetch("/v1/storefront/cart", { method: "POST", cache: "no-store" });
  return parseCartResponse(created, owner);
}

function shouldRotateActiveCart(status: number): boolean {
  return status === 401 || status === 403 || status === 404;
}

/**
 * فقط سبد Active را برای خرید برمی‌گرداند. Converted/غیرقابل‌دسترسی rotate می‌شود.
 */
export async function ensureStorefrontCart(): Promise<StorefrontCartPage> {
  const identity = storefrontSessionGeneration();
  const authenticated = await isStorefrontAuthenticated();
  assertIdentityGeneration(identity);
  if (authenticated) {
    const current = await loadAuthenticatedCurrentCart();
    assertIdentityGeneration(identity);
    const guestPending = Boolean(readCartSession().guestSecret);
    if (guestPending && (!current || current.lines.length === 0)) {
      const merged = await mergeStorefrontCartAfterLogin();
      assertIdentityGeneration(identity);
      if (merged) {
        return merged;
      }
    }
    if (current) {
      return current;
    }
  }
  assertIdentityGeneration(identity);
  const owner = captureCartResponseOwner();
  const session = owner.access;
  if (session.cartId && (session.guestSecret || authenticated)) {
    const existing = await fetch(`/v1/storefront/cart/${session.cartId}`, {
      cache: "no-store",
      credentials: "include",
      headers: cartHeadersFromAccess(session),
    });
    if (existing.ok) {
      const payload: unknown = await existing.json().catch(() => null);
      const cart = mapStorefrontCart(payload);
      assertCartResponseOwner(owner, cart ?? undefined);
      if (cart && cart.cartId !== session.cartId) throw new StorefrontCartApiError(409, "cart.version.conflict");
      if (cart && isActiveShoppingCartStatus(cart.status)) {
        persistActiveCartSession(cart);
        return cart;
      }
      clearCartSession();
    } else if (shouldRotateActiveCart(existing.status)) {
      assertCartResponseOwner(owner);
      clearCartSession();
    } else {
      return parseCartResponse(existing, owner);
    }
  }
  assertIdentityGeneration(identity);
  if (authenticated) {
    const merged = await mergeStorefrontCartAfterLogin();
    assertIdentityGeneration(identity);
    if (merged) {
      return merged;
    }
    throw new StorefrontCartApiError(401, "checkout.authentication_required", "سبد احرازشده پیدا نشد.");
  }
  return createFreshActiveCart();
}

/**
 * سبد جاری را می‌خواند. بدون نشست یا سبد غیر Active مقدار null است.
 */
export async function loadStorefrontCart(): Promise<StorefrontCartPage | null> {
  const identity = storefrontSessionGeneration();
  const authenticated = await isStorefrontAuthenticated();
  assertIdentityGeneration(identity);
  if (authenticated) {
    const current = await loadAuthenticatedCurrentCart();
    assertIdentityGeneration(identity);
    const guestPending = Boolean(readCartSession().guestSecret);
    if (guestPending && (!current || current.lines.length === 0)) {
      const merged = await mergeStorefrontCartAfterLogin();
      assertIdentityGeneration(identity);
      if (merged) {
        return merged;
      }
    }
    if (current) {
      return current;
    }
  }
  assertIdentityGeneration(identity);
  const owner = captureCartResponseOwner();
  const session = owner.access;
  if (!session.cartId) {
    return null;
  }
  if (!session.guestSecret) {
    const me = await loadStorefrontSession();
    assertCartResponseOwner(owner);
    if (!me.authenticated) {
      return null;
    }
  }
  const response = await fetch(`/v1/storefront/cart/${session.cartId}`, {
    cache: "no-store",
    credentials: "include",
    headers: cartHeadersFromAccess(session),
  });
  if (shouldRotateActiveCart(response.status)) {
    assertCartResponseOwner(owner);
    clearCartSession();
    return null;
  }
  if (!response.ok) {
    return parseCartResponse(response, owner);
  }
  const payload: unknown = await response.json().catch(() => null);
  const cart = mapStorefrontCart(payload);
  assertCartResponseOwner(owner, cart ?? undefined);
  if (cart && cart.cartId !== session.cartId) throw new StorefrontCartApiError(409, "cart.version.conflict");
  if (!cart || !isActiveShoppingCartStatus(cart.status)) {
    clearCartSession();
    return null;
  }
  persistActiveCartSession(cart);
  return cart;
}

/**
 * Offer انتخاب‌شده را با تعداد به سبد زنده اضافه می‌کند.
 * merchandisingCampaignId فقط زمینهٔ واجدشرایطی است؛ مبلغ از کلاینت ارسال نمی‌شود.
 * سبد Converted اینجا نگه داشته نمی‌شود؛ ensure فقط Active می‌سازد.
 */
export async function addOfferToCart(
  offerId: string,
  quantity: number,
  merchandisingCampaignId?: string | null,
): Promise<StorefrontCartPage> {
  const identity = storefrontSessionGeneration();
  try {
    return await addOfferToActiveCart(offerId, quantity, merchandisingCampaignId);
  } catch (cause) {
    if (!shouldRotateAfterAddFailure(cause)) {
      throw cause;
    }
    assertIdentityGeneration(identity);
    clearCartSession();
    return addOfferToActiveCart(offerId, quantity, merchandisingCampaignId);
  }
}

function shouldRotateAfterAddFailure(cause: unknown): boolean {
  return cause instanceof StorefrontCartApiError && cause.errorCode === "cart.rejected";
}

async function addOfferToActiveCart(
  offerId: string,
  quantity: number,
  merchandisingCampaignId?: string | null,
): Promise<StorefrontCartPage> {
  const identity = storefrontSessionGeneration();
  const cart = await ensureStorefrontCart();
  assertIdentityGeneration(identity);
  const owner = captureCartResponseOwner();
  if (owner.access.cartId !== cart.cartId) throw new StorefrontCartApiError(409, "cart.version.conflict");
  const body: Record<string, unknown> = { offerId, quantity };
  if (merchandisingCampaignId) {
    body.merchandisingCampaignId = merchandisingCampaignId;
  }
  const response = await fetch(`/v1/storefront/cart/${cart.cartId}/lines?expectedVersion=${cart.version}`, {
    method: "POST",
    cache: "no-store",
    headers: cartHeadersFromAccess(owner.access, cart.version),
    body: JSON.stringify(body),
  });
  const next = await parseCartResponse(response, owner, cart.cartId);
  notifyCartChanged();
  return next;
}

/**
 * تعداد خط را از پاسخ Host عوض می‌کند.
 */
export async function changeCartLineQuantity(lineId: string, quantity: number): Promise<StorefrontCartPage> {
  const identity = storefrontSessionGeneration();
  const cart = await ensureStorefrontCart();
  assertIdentityGeneration(identity);
  const owner = captureCartResponseOwner();
  if (owner.access.cartId !== cart.cartId) throw new StorefrontCartApiError(409, "cart.version.conflict");
  const response = await fetch(`/v1/storefront/cart/${cart.cartId}/lines/${lineId}?expectedVersion=${cart.version}`, {
    method: "PATCH",
    cache: "no-store",
    headers: cartHeadersFromAccess(owner.access, cart.version),
    body: JSON.stringify({ quantity }),
  });
  const next = await parseCartResponse(response, owner, cart.cartId);
  notifyCartChanged();
  return next;
}

/**
 * خط را از سبد Host حذف می‌کند.
 */
export async function removeCartLine(lineId: string): Promise<StorefrontCartPage> {
  const identity = storefrontSessionGeneration();
  const cart = await ensureStorefrontCart();
  assertIdentityGeneration(identity);
  const owner = captureCartResponseOwner();
  if (owner.access.cartId !== cart.cartId) throw new StorefrontCartApiError(409, "cart.version.conflict");
  const response = await fetch(`/v1/storefront/cart/${cart.cartId}/lines/${lineId}?expectedVersion=${cart.version}`, {
    method: "DELETE",
    cache: "no-store",
    headers: cartHeadersFromAccess(owner.access, cart.version),
  });
  const next = await parseCartResponse(response, owner, cart.cartId);
  notifyCartChanged();
  return next;
}

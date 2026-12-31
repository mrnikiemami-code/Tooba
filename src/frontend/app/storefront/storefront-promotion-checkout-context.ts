import {
  assertCartResponseOwner, captureCartResponseOwner, cartHeadersFromAccess,
  StorefrontCartApiError, storefrontCartContentGeneration, type CartResponseOwner,
} from "./storefront-cart-api.ts";
import { customerAuthHeaders } from "../customer-panel/customer-api.ts";
import { writeStoredCouponCode } from "./storefront-checkout-api.ts";
import {
  createStorefrontPromotionQuoteController, type StorefrontGiftSelection,
  type StorefrontProtectedCouponReceipt, type StorefrontPromotionQuoteInput,
} from "./storefront-promotion-quote-api.ts";

export interface StorefrontPromotionCheckoutContext {
  readonly cartId: string;
  readonly cartVersion: number;
  readonly mode: "Legacy" | "V2" | "Unavailable";
  readonly shippingSelectionRevision: string | null;
  assertCurrent(): void;
}

function invalid(): never { throw new StorefrontCartApiError(409, "checkout.price.changed"); }

export const isPromotionGuid = (value: unknown): value is string =>
  typeof value === "string" && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";

export async function loadStorefrontPromotionCheckoutContext(
  cartId: string, expectedVersion?: number, signal?: AbortSignal,
): Promise<StorefrontPromotionCheckoutContext> {
  const owner = captureCartResponseOwner();
  const generation = storefrontCartContentGeneration();
  if (!isPromotionGuid(cartId) || owner.access.cartId?.toLowerCase() !== cartId.toLowerCase()) return invalid();
  function assertCurrent() {
    assertCartResponseOwner(owner);
    if (signal?.aborted || generation !== storefrontCartContentGeneration()) return invalid();
  }
  const response = await fetch(`/v1/storefront/cart/${encodeURIComponent(cartId)}/promotion-checkout-context`, {
    cache: "no-store", signal,
    headers: { ...cartHeadersFromAccess(owner.access), ...customerAuthHeaders() },
  });
  const raw: unknown = await response.json().catch(() => null);
  assertCurrent();
  if (!response.ok || !raw || typeof raw !== "object" || Array.isArray(raw)) return invalid();
  const row = raw as Record<string, unknown>;
  const value = (key: string) => row[key] ?? row[key[0].toUpperCase() + key.slice(1)] ?? null;
  const id = value("cartId"), version = value("cartVersion"), mode = value("mode");
  const revision = value("shippingSelectionRevision");
  if (!isPromotionGuid(id) || id.toLowerCase() !== cartId.toLowerCase()
      || typeof version !== "number" || !Number.isSafeInteger(version) || version < 0
      || (expectedVersion !== undefined && version !== expectedVersion)
      || (mode !== "Legacy" && mode !== "V2" && mode !== "Unavailable")
      || (revision !== null && (typeof revision !== "string" || !/^[1-9][0-9]{0,18}$/.test(revision)
        || (revision.length === 19 && revision > "9223372036854775807")))) return invalid();
  if (mode === "V2") writeStoredCouponCode(null);
  return Object.freeze({ cartId: id.toLowerCase(), cartVersion: version, mode,
    shippingSelectionRevision: revision, assertCurrent });
}

interface PromotionDraftSession {
  owner: CartResponseOwner;
  generation: number;
  cartId: string;
  cartVersion: number;
  controller: ReturnType<typeof createStorefrontPromotionQuoteController>;
  coupon: StorefrontProtectedCouponReceipt | null;
  paymentMethodId: string | null;
  gifts: readonly StorefrontGiftSelection[];
}
let active: PromotionDraftSession | null = null;

export function clearPromotionDraftSession() {
  active?.controller.removeCoupon();
  active = null;
}

/** Memory only. A new cart, identity or content revision must not inherit a protected admission or selected gift. */
export function getPromotionDraftSession(context: StorefrontPromotionCheckoutContext): PromotionDraftSession {
  context.assertCurrent();
  if (context.mode !== "V2") return invalid();
  const generation = storefrontCartContentGeneration();
  if (active) {
    try { assertCartResponseOwner(active.owner); } catch { clearPromotionDraftSession(); }
  }
  if (!active || active.generation !== generation || active.cartId !== context.cartId
      || active.cartVersion !== context.cartVersion) {
    clearPromotionDraftSession();
    active = { owner: captureCartResponseOwner(), generation, cartId: context.cartId, cartVersion: context.cartVersion,
      controller: createStorefrontPromotionQuoteController(), coupon: null, gifts: [], paymentMethodId: null };
  }
  if (active.coupon && Date.parse(active.coupon.validUntil) <= Date.now()) {
    active.controller.removeCoupon();
    active.coupon = null;
  }
  return active;
}

/** Prior real payment choice is only a rate-recapture intent, never payment acceptance. */
export function getShippingPromotionInput(context: StorefrontPromotionCheckoutContext): Omit<StorefrontPromotionQuoteInput, "cartId"> | null {
  if (context.mode !== "V2" || !context.shippingSelectionRevision) return null;
  const session = getPromotionDraftSession(context);
  if (!session.paymentMethodId) return null;
  return { expectedCartVersion: context.cartVersion, paymentMethodId: session.paymentMethodId,
    shippingSelectionRevision: context.shippingSelectionRevision, protectedCouponReference: session.coupon?.reference ?? null,
    giftSelections: session.gifts };
}

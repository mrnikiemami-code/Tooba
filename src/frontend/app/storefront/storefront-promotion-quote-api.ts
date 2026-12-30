import {
  assertCartResponseOwner,
  captureCartResponseOwner,
  cartHeadersFromAccess,
  StorefrontCartApiError,
  storefrontCartContentGeneration,
  type CartResponseOwner,
} from "./storefront-cart-api.ts";
import { customerAuthHeaders } from "../customer-panel/customer-api.ts";

export type PromotionQuoteStatus = "IncompleteFacts" | "RepriceRequired" | "ResourceLimit"
  | "NoEligible" | "PolicyBlocked" | "ChoiceRequired" | "Quoted";

export interface StorefrontGiftSelection {
  readonly campaignId: string;
  readonly revisionId: string;
  readonly termsFingerprint: string;
  readonly benefitId: string;
  readonly rowId: string;
  readonly effectiveCommitmentId: string;
  readonly compositionFingerprint: string | null;
}

export interface StorefrontGiftOption {
  readonly selection: StorefrontGiftSelection;
  readonly rowKind: string;
  readonly offerId: string | null;
  readonly bundleId: string | null;
  readonly bundleRevision: number | null;
}

export interface StorefrontGiftChoice {
  readonly cartId: string;
  readonly cartVersion: number;
  readonly currency: string;
  readonly options: readonly StorefrontGiftOption[];
}

export interface StorefrontProposedGift {
  readonly selection: StorefrontGiftSelection;
  readonly referenceOfferId: string;
  readonly bundleId: string | null;
  readonly bundleRevision: number | null;
  readonly quantity: number;
  readonly quantityPrecision: number;
}

export interface StorefrontPromotionPayable {
  readonly fingerprint: string;
  readonly validUntil: string;
  readonly merchandiseNetMinor: string;
  readonly merchandiseTaxMinor: string;
  readonly shippingNetMinor: string;
  readonly finalPayableMinor: string;
}

export interface StorefrontPromotionQuote {
  readonly cartId: string;
  readonly cartVersion: number;
  readonly status: PromotionQuoteStatus;
  readonly currency: string | null;
  readonly currencyScale: number | null;
  readonly proposalId: string | null;
  readonly materialFingerprint: string | null;
  readonly validUntil: string | null;
  readonly merchandiseDiscountMinor: string | null;
  readonly shippingDiscountMinor: string | null;
  readonly giftChoices: readonly StorefrontGiftChoice[];
  readonly gifts: readonly StorefrontProposedGift[];
  readonly giftPresentations: readonly { selection: StorefrontGiftSelection; title: string }[];
  readonly payableStatus: "IncompleteFacts" | "RepriceRequired" | "Quoted" | null;
  readonly payable: StorefrontPromotionPayable | null;
}

export interface StorefrontPromotionQuoteInput {
  readonly cartId: string;
  readonly expectedCartVersion: number;
  readonly paymentMethodId?: string | null;
  readonly shippingSelectionRevision?: string | null;
  readonly giftSelections?: readonly StorefrontGiftSelection[] | null;
  readonly protectedCouponReference?: string | null;
}

export interface StorefrontProtectedCouponReceipt {
  readonly reference: string;
  readonly validUntil: string;
  readonly cartId: string;
  readonly cartVersion: number;
}

export interface StorefrontPromotionAcceptanceBody {
  readonly proposalId: string;
  readonly payableFingerprint: string;
  readonly paymentMethodId: string;
  readonly giftSelections: readonly StorefrontGiftSelection[] | null;
  readonly protectedCouponReference: string | null;
}

/** In-memory display snapshot, never persisted. The server remains the only acceptance authority. */
export interface StorefrontPromotionQuoteSnapshot {
  readonly quote: StorefrontPromotionQuote;
  readonly input: StorefrontPromotionQuoteInput;
  assertCurrent(): void;
}

export interface StorefrontPromotionAcceptance {
  readonly cartId: string;
  readonly cartVersion: number;
  readonly shippingSelectionRevision: string;
  readonly body: StorefrontPromotionAcceptanceBody;
  assertCurrent(): void;
}

type RecordValue = Record<string, unknown>;
const statuses = new Set<PromotionQuoteStatus>([
  "IncompleteFacts", "RepriceRequired", "ResourceLimit", "NoEligible", "PolicyBlocked", "ChoiceRequired", "Quoted",
]);
const MAX_MINOR = "9223372036854775807";
function invalid(): never {
  throw new StorefrontCartApiError(502, "checkout.invalid");
}
function changed(): never {
  throw new StorefrontCartApiError(409, "checkout.price.changed");
}
function record(value: unknown): RecordValue {
  if (value === null || typeof value !== "object" || Array.isArray(value)) return invalid();
  return value as RecordValue;
}
function field(value: RecordValue, key: string): unknown {
  const pascal = key.charAt(0).toUpperCase() + key.slice(1);
  return value[key] ?? value[pascal] ?? null;
}
function str(value: unknown, max = 128): string {
  return typeof value === "string" && value.trim() !== "" && value.length <= max ? value : invalid();
}
function guid(value: unknown): string {
  const id = str(value, 36);
  return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id)
    && id !== "00000000-0000-0000-0000-000000000000" ? id.toLowerCase() : invalid();
}
function hash(value: unknown): string {
  const result = str(value, 64);
  return /^[0-9a-f]{64}$/i.test(result) ? result : invalid();
}
function int(value: unknown, min = 0, max = Number.MAX_SAFE_INTEGER): number {
  return typeof value === "number" && Number.isSafeInteger(value) && value >= min && value <= max ? value : invalid();
}
function minor(value: unknown): string {
  // Never convert an owner monetary amount or a selection revision to JS Number.
  return typeof value === "string" && /^(0|[1-9][0-9]{0,18})$/.test(value)
    && (value.length < MAX_MINOR.length || value <= MAX_MINOR) ? value : invalid();
}
function date(value: unknown): string {
  const v = str(value, 64);
  return Number.isFinite(Date.parse(v)) ? v : invalid();
}
function optional<T>(value: unknown, parse: (raw: unknown) => T): T | null {
  return value === null || value === undefined ? null : parse(value);
}
function list<T>(value: unknown, parse: (raw: unknown) => T): readonly T[] {
  if (value == null) return Object.freeze([]);
  if (!Array.isArray(value)) return invalid();
  return Object.freeze(value.map(parse));
}
function giftSelection(raw: unknown): StorefrontGiftSelection {
  const r = record(raw);
  return Object.freeze({
    campaignId: guid(field(r, "campaignId")),
    revisionId: guid(field(r, "revisionId")),
    termsFingerprint: str(field(r, "termsFingerprint")),
    benefitId: guid(field(r, "benefitId")),
    rowId: guid(field(r, "rowId")),
    effectiveCommitmentId: guid(field(r, "effectiveCommitmentId")),
    compositionFingerprint: optional(field(r, "compositionFingerprint"), str),
  });
}
function choiceOption(raw: unknown): StorefrontGiftOption {
  const r = record(raw);
  return Object.freeze({
    selection: giftSelection(field(r, "selection")),
    rowKind: str(field(r, "rowKind")),
    offerId: optional(field(r, "offerId"), guid),
    bundleId: optional(field(r, "bundleId"), guid),
    bundleRevision: optional(field(r, "bundleRevision"), v => int(v, 1)),
  });
}
function choice(raw: unknown): StorefrontGiftChoice {
  const r = record(raw);
  const options = list(field(r, "options"), choiceOption);
  if (!options.length) return invalid();
  return Object.freeze({
    cartId: guid(field(r, "cartId")), cartVersion: int(field(r, "cartVersion")),
    currency: str(field(r, "currency"), 16), options,
  });
}
function gift(raw: unknown): StorefrontProposedGift {
  const r = record(raw);
  const quantity = field(r, "quantity");
  // Gift is not a paid line; a nonzero customer charge is not a valid gift.
  if (typeof quantity !== "number" || !Number.isFinite(quantity) || quantity <= 0
      || field(r, "customerChargeMinor") !== 0) return invalid();
  return Object.freeze({
    selection: giftSelection(field(r, "selection")),
    referenceOfferId: guid(field(r, "referenceOfferId")),
    bundleId: optional(field(r, "bundleId"), guid),
    bundleRevision: optional(field(r, "bundleRevision"), v => int(v, 1)),
    quantity, quantityPrecision: int(field(r, "quantityPrecision"), 0, 6),
  });
}
function payable(raw: unknown): StorefrontPromotionPayable {
  const r = record(raw);
  return Object.freeze({
    fingerprint: hash(field(r, "fingerprint")), validUntil: date(field(r, "validUntil")),
    merchandiseNetMinor: minor(field(r, "merchandiseNetMinor")),
    merchandiseTaxMinor: minor(field(r, "merchandiseTaxMinor")),
    shippingNetMinor: minor(field(r, "shippingNetMinor")),
    finalPayableMinor: minor(field(r, "finalPayableMinor")),
  });
}

/** Reject inconsistent outcomes; no fallback to V1, fixture, inferred discount or fabricated zero. */
export function mapStorefrontPromotionQuote(raw: unknown): StorefrontPromotionQuote {
  const r = record(raw);
  const status = field(r, "status") as PromotionQuoteStatus;
  if (!statuses.has(status)) return invalid();
  const payableStatus = field(r, "payableStatus");
  if (payableStatus !== null && payableStatus !== "Quoted" && payableStatus !== "IncompleteFacts"
      && payableStatus !== "RepriceRequired") return invalid();
  const result: StorefrontPromotionQuote = {
    cartId: guid(field(r, "cartId")), cartVersion: int(field(r, "cartVersion"), 0, 2147483647), status,
    currency: optional(field(r, "currency"), v => str(v, 16)),
    currencyScale: optional(field(r, "currencyScale"), v => int(v, 0, 4)),
    proposalId: optional(field(r, "proposalId"), str),
    materialFingerprint: optional(field(r, "materialFingerprint"), str),
    validUntil: optional(field(r, "validUntil"), date),
    merchandiseDiscountMinor: optional(field(r, "merchandiseDiscountMinor"), minor),
    shippingDiscountMinor: optional(field(r, "shippingDiscountMinor"), minor),
    giftChoices: list(field(r, "giftChoices"), choice),
    gifts: list(field(r, "gifts"), gift),
    giftPresentations: list(field(r, "giftPresentations"), raw => {
      const presentation = record(raw);
      return Object.freeze({ selection: giftSelection(field(presentation, "selection")),
        title: str(field(presentation, "title"), 4096) });
    }),
    payableStatus, payable: optional(field(r, "payable"), payable),
  };
  const complete = status === "Quoted" || status === "NoEligible";
  if (complete !== Boolean(result.proposalId && result.materialFingerprint && result.validUntil
      && result.currency && result.currencyScale !== null)) return invalid();
  if (!complete && (result.proposalId || result.materialFingerprint || result.validUntil)) return invalid();
  if (status === "Quoted") {
    if (result.merchandiseDiscountMinor === null || result.shippingDiscountMinor === null) return invalid();
  } else if (result.merchandiseDiscountMinor !== null || result.shippingDiscountMinor !== null || result.gifts.length) {
    return invalid();
  }
  if ((status === "ChoiceRequired") !== Boolean(result.giftChoices.length)
      || result.giftChoices.some(c => c.cartId !== result.cartId || c.cartVersion !== result.cartVersion
        || c.currency !== result.currency)) return invalid();
  const presentationKeys = result.giftPresentations.map(p => JSON.stringify(p.selection));
  const visibleSelections = new Set([...result.giftChoices.flatMap(choice => choice.options.map(o => o.selection)),
    ...result.gifts.map(g => g.selection)].map(x => JSON.stringify(x)));
  if (new Set(presentationKeys).size !== presentationKeys.length
      || presentationKeys.some(key => !visibleSelections.has(key))) return invalid();
  if ((payableStatus === "Quoted") !== Boolean(result.payable)
      || (result.payable && ((status !== "Quoted" && status !== "NoEligible") || result.payable.validUntil !== result.validUntil))) return invalid();
  return Object.freeze(result);
}

function freezeInput(input: StorefrontPromotionQuoteInput): StorefrontPromotionQuoteInput {
  const revision = optional(input.shippingSelectionRevision, minor);
  if (revision === "0") return invalid();
  const gifts = list(input.giftSelections, giftSelection);
  if (gifts.length > 40 || new Set(gifts.map(x => JSON.stringify(x))).size !== gifts.length) return invalid();
  return Object.freeze({
    cartId: guid(input.cartId), expectedCartVersion: int(input.expectedCartVersion, 0, 2147483647),
    paymentMethodId: optional(input.paymentMethodId, guid), shippingSelectionRevision: revision,
    giftSelections: gifts, protectedCouponReference: optional(input.protectedCouponReference, guid),
  });
}

async function fetchQuote(input: StorefrontPromotionQuoteInput, owner: CartResponseOwner, signal: AbortSignal) {
  const { cartId, ...body } = input;
  const response = await fetch(`/v1/storefront/cart/${encodeURIComponent(cartId)}/promotion-quote-v2`, {
    method: "POST", cache: "no-store", signal,
    headers: { ...cartHeadersFromAccess(owner.access), ...customerAuthHeaders() },
    body: JSON.stringify(body),
  });
  const raw: unknown = await response.json().catch(() => null);
  assertCartResponseOwner(owner);
  if (!response.ok) {
    const issue = raw && typeof raw === "object" && !Array.isArray(raw) ? raw as RecordValue : {};
    const code = field(issue, "errorCode");
    throw new StorefrontCartApiError(response.status, typeof code === "string" ? code : null);
  }
  const quote = mapStorefrontPromotionQuote(raw);
  if (quote.cartId !== cartId || (quote.cartVersion !== input.expectedCartVersion && quote.status !== "RepriceRequired")) {
    return changed();
  }
  return quote;
}

/** Per-cart/checkout view controller. Invalidate on cart mutation, identity, coupon, gift, shipping or payment changes.
 * Starting refresh invalidates the previous proposal immediately, even if the server later returns the same ID. */
export function createStorefrontPromotionQuoteController() {
  let generation = 0;
  let pending: AbortController | null = null;
  let coupon: { receipt: StorefrontProtectedCouponReceipt; owner: CartResponseOwner; cartGeneration: number } | null = null;
  function invalidate() {
    generation++;
    pending?.abort();
    pending = null;
  }
  function removeCoupon() {
    invalidate();
    coupon = null;
  }

  /** Admission is not a discount. Only Promotion may issue the short-lived opaque reference.
   * Raw code is submitted once in the protected POST body, never stored, echoed, or retried. */
  async function applyCoupon(cartId: string, cartVersion: number, code: string): Promise<StorefrontProtectedCouponReceipt> {
    removeCoupon();
    const currentGeneration = generation;
    const cartGeneration = storefrontCartContentGeneration();
    const id = guid(cartId);
    int(cartVersion, 1, 2147483647);
    const owner = captureCartResponseOwner();
    if (owner.access.cartId?.toLowerCase() !== id) return changed();
    const controller = new AbortController();
    pending = controller;
    try {
      const response = await fetch("/v1/storefront/promotion/checkout/coupon", {
        method: "POST", cache: "no-store", signal: controller.signal,
        headers: { ...cartHeadersFromAccess(owner.access), ...customerAuthHeaders() },
        body: JSON.stringify({ cartId: id, expectedCartVersion: cartVersion, code }),
      });
      const raw: unknown = await response.json().catch(() => null);
      if (currentGeneration !== generation || controller.signal.aborted
          || cartGeneration !== storefrontCartContentGeneration()) return changed();
      assertCartResponseOwner(owner);
      // Do not expose owner diagnostics or a server echo of the raw submitted code.
      if (!response.ok) throw new StorefrontCartApiError(response.status, "promotion.checkout_v2.unavailable");
      const r = record(raw);
      const receipt = Object.freeze({
        reference: guid(field(r, "reference")), validUntil: date(field(r, "validUntil")),
        cartId: id, cartVersion,
      });
      if (Date.parse(receipt.validUntil) <= Date.now()) return changed();
      coupon = { receipt, owner, cartGeneration };
      return receipt;
    } finally {
      if (pending === controller) pending = null;
    }
  }

  /** Expiry or a changed actor/cart/version invalidates the admission; never re-send raw code. */
  function assertCoupon(input: StorefrontPromotionQuoteInput) {
    const reference = input.protectedCouponReference;
    if (reference == null) return;
    if (!coupon || coupon.receipt.reference !== reference || coupon.receipt.cartId !== input.cartId
        || coupon.receipt.cartVersion !== input.expectedCartVersion
        || coupon.cartGeneration !== storefrontCartContentGeneration()
        || Date.parse(coupon.receipt.validUntil) <= Date.now()) {
      coupon = null;
      return changed();
    }
    try { assertCartResponseOwner(coupon.owner); }
    catch (error) { coupon = null; throw error; }
  }

  async function refresh(value: StorefrontPromotionQuoteInput): Promise<StorefrontPromotionQuoteSnapshot> {
    invalidate();
    const currentGeneration = generation;
    const cartGeneration = storefrontCartContentGeneration();
    const input = freezeInput(value);
    // Dropping the reference is an explicit removal. Never resurrect an earlier admission.
    if (!input.protectedCouponReference) coupon = null;
    assertCoupon(input);
    const owner = captureCartResponseOwner();
    if (owner.access.cartId?.toLowerCase() !== input.cartId) return changed();
    const controller = new AbortController();
    pending = controller;
    function assertCurrent() {
      if (generation !== currentGeneration || controller.signal.aborted
          || cartGeneration !== storefrontCartContentGeneration()) return changed();
      assertCartResponseOwner(owner);
      assertCoupon(input);
    }
    try {
      const quote = await fetchQuote(input, owner, controller.signal);
      assertCurrent();
      return Object.freeze({ quote, input, assertCurrent });
    } finally {
      if (pending === controller) pending = null;
    }
  }
  return { refresh, invalidate, applyCoupon, removeCoupon };
}

/** Called only on an explicit confirmation of the displayed price. No money is sent to the server. */
export function createStorefrontPromotionAcceptance(snapshot: StorefrontPromotionQuoteSnapshot): StorefrontPromotionAcceptance {
  const { input, quote } = snapshot;
  const price = quote.payable;
  const payment = input.paymentMethodId;
  const revision = input.shippingSelectionRevision;
  const proposal = quote.proposalId;
  if ((quote.status !== "Quoted" && quote.status !== "NoEligible") || quote.payableStatus !== "Quoted" || !price || !proposal || !payment || !revision
      || quote.cartVersion !== input.expectedCartVersion || quote.cartId !== input.cartId) return changed();
  function assertCurrent() {
    snapshot.assertCurrent();
    if (Date.parse(price!.validUntil) <= Date.now()) return changed();
  }
  assertCurrent();
  return Object.freeze({
    cartId: quote.cartId, cartVersion: quote.cartVersion, shippingSelectionRevision: revision,
    body: Object.freeze({ proposalId: proposal, payableFingerprint: price.fingerprint, paymentMethodId: payment,
      giftSelections: input.giftSelections ?? null, protectedCouponReference: input.protectedCouponReference ?? null }),
    assertCurrent,
  });
}

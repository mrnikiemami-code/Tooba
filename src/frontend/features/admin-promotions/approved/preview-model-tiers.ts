/**
 * TOOBA-PROMOTION-P0 — پله‌ها، کران‌ها، تکرار و محاسبهٔ مبلغ پله.
 */
import type { PreviewGiftBundleComponent, PreviewGiftProvenance, PreviewGiftItem } from "./preview-gift-candidates-base.ts";
import type { PreviewFundingSplit } from "./preview-model-money.ts";
import { previewApplyRate } from "./preview-model-money.ts";

export type PreviewTierBenefit = {
  kind: "percentage" | "fixed" | "gift-pack" | "gift-choice";
  percentageBps: number | null;
  amountMinor: number | null;
  giftOfferId: string | null;
  giftQty: number | null;
  /** Persisted server tier-gift row identity, preserved verbatim across every round trip when present. */
  giftRowId?: string | null;
  /** Explicit bundle identity; giftOfferId is the reference Offer, not the bundle identity. */
  giftBundleId?: string | null;
  giftBundleRevision?: number | null;
  giftQuantityPrecision?: number | null;
  giftQuantityStep?: number | null;
  giftQuantityMetadataPending?: boolean;
  /** Owner reference supplier and exact versioned composition, presentation only; contract validates authority. */
  giftSellerId?: string;
  giftBundleComponents?: PreviewGiftBundleComponent[];
  giftProvenance?: PreviewGiftProvenance;
  giftFixtureLabel?: PreviewGiftItem["fixtureLabel"];
  componentId?: string | null;
  /** فهرست مجاز انتخاب هدیه؛ فقط برای `gift-choice`. */
  choices?: string[];
  /** تأمین مستقل هر سود درون پله؛ نبودش یعنی تأمین خود reward. */
  funding?: PreviewFundingSplit;
  /** Tier v2 explicit gift metadata (contract-pending unless authoritative authorization exists). */
  giftMeta?: { productTitle: string; variantLabel: string; sellerName: string; capability: string; authorization: "authorized" | "pending" };
};

export type PreviewTierMode = "all-units" | "marginal";

/**
 * یک پله با کران صریح و چند پاداش.
 * قواعد یکتا: اگر `benefits` پر باشد همان منبع حقیقت است؛ دو مقدار تکی
 * `percentageBps`/`fixedAmountMinor` فقط شکرِ سازگاری برای seedها هستند و
 * هنگام ارزیابی به یک benefit گسترده می‌شوند. کران بالا با `includeMax` صریح است
 * (پیش‌فرض `[from, to)`).
 */
export type PreviewTierRow = {
  id: string;
  minQuantity: number | null;
  maxQuantity: number | null;
  minSubtotalMinor: number | null;
  maxSubtotalMinor: number | null;
  /** کران بالا صریح؛ پیش‌فرض `false` یعنی `[from, to)`. */
  includeMax: boolean;
  /** کران پایین صریح؛ پیش‌فرض `true` یعنی `[from, ...]`. */
  includeMin?: boolean;
  benefits?: PreviewTierBenefit[];
  /** تکرار پله برای هر `repeatEvery` واحد تا سقف `repeatCap` (اختیاری). */
  repeatEvery?: number | null;
  repeatCap?: number | null;
  percentageBps: number | null;
  fixedAmountMinor: number | null;
};

/** پاداش‌های مؤثر یک پله؛ `benefits` بر دو مقدار تکی مقدم است. */
export function previewTierBenefits(tier: PreviewTierRow): PreviewTierBenefit[] {
  if (tier.benefits && tier.benefits.length > 0) return tier.benefits;
  if (tier.percentageBps !== null) {
    return [{ kind: "percentage", percentageBps: tier.percentageBps, amountMinor: null, giftOfferId: null, giftQty: null }];
  }
  if (tier.fixedAmountMinor !== null) {
    return [{ kind: "fixed", percentageBps: null, amountMinor: tier.fixedAmountMinor, giftOfferId: null, giftQty: null }];
  }
  return [];
}

/**
 * آیا مقدار در بازهٔ پله می‌افتد؛ کران پایین/بالا صریح و NaN-safe هستند.
 * `includeMin` پیش‌فرض `true` و `includeMax` پیش‌فرض `false` است.
 */
export function previewTierContains(tier: PreviewTierRow, basis: "quantity" | "subtotal", value: number): boolean {
  const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
  const to = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
  if (from === null || !Number.isFinite(value)) return false;
  const minInclusive = tier.includeMin !== false;
  if (minInclusive ? value < from : value <= from) return false;
  if (to === null) return true;
  return tier.includeMax ? value <= to : value < to;
}

function previewTierEndsBelow(
  hi: number | null,
  hiInclusive: boolean,
  lo: number,
  loInclusive: boolean,
): boolean {
  if (hi === null) return false;
  if (hi < lo) return true;
  // نزدیک‌شدن در نقطهٔ مشترک فقط وقتی «هم‌پوشان» است که هر دو کران شامل باشند.
  return hi === lo && !(hiInclusive && loInclusive);
}

/** دو پلهٔ هم‌مبنا نباید هم‌پوشانی داشته باشند؛ شامل/غیرشامل هر دو کران دقیق سنجیده می‌شود. */
export function previewTierOverlaps(a: PreviewTierRow, b: PreviewTierRow, basis: "quantity" | "subtotal"): boolean {
  const aFrom = basis === "quantity" ? a.minQuantity : a.minSubtotalMinor;
  const bFrom = basis === "quantity" ? b.minQuantity : b.minSubtotalMinor;
  const aTo = basis === "quantity" ? a.maxQuantity : a.maxSubtotalMinor;
  const bTo = basis === "quantity" ? b.maxQuantity : b.maxSubtotalMinor;
  if (aFrom === null || bFrom === null) return false;

  const aEndsBelowB = previewTierEndsBelow(aTo, a.includeMax, bFrom, b.includeMin !== false);
  const bEndsBelowA = previewTierEndsBelow(bTo, b.includeMax, aFrom, a.includeMin !== false);
  return !aEndsBelowB && !bEndsBelowA;
}

export function previewNewTierRow(id: string, minQuantity: number | null, minSubtotalMinor: number | null): PreviewTierRow {
  return {
    id,
    minQuantity,
    maxQuantity: null,
    minSubtotalMinor,
    maxSubtotalMinor: null,
    includeMax: false,
    percentageBps: 500,
    fixedAmountMinor: null,
  };
}

export function previewTierForQuantity(tiers: readonly PreviewTierRow[], quantity: number): PreviewTierRow | null {
  const matches = tiers
    .filter((tier) => previewTierContains(tier, "quantity", quantity))
    .sort((a, b) => (b.minQuantity ?? 0) - (a.minQuantity ?? 0));
  return matches[0] ?? null;
}

/** مجموع پاداش‌های پولی یک پله (هدیه جدا شمرده می‌شود و پول نیست). */
export function previewTierMoneyMinor(tier: PreviewTierRow, basisMinor: number): number {
  return previewTierBenefits(tier).reduce((sum, benefit) => {
    if (benefit.kind === "percentage") return sum + (benefit.percentageBps === null ? 0 : previewApplyRate(basisMinor, benefit.percentageBps));
    if (benefit.kind === "fixed") return sum + Math.min(benefit.amountMinor ?? 0, basisMinor);
    return sum;
  }, 0);
}

/**
 * ضریب تکرار پله: چند بار سود همین پله اعمال می‌شود.
 * `repeatEvery` صریح است تا کمیت اعشاری هم بدون فرض «۱ واحد» پشتیبانی شود.
 */
export function previewRepeatMultiplier(
  repeatEvery: number | null | undefined,
  repeatCap: number | null | undefined,
  quantity: number,
): number {
  if (repeatEvery === null || repeatEvery === undefined || repeatEvery <= 0 || !Number.isFinite(quantity)) return 1;
  const repeats = Math.floor(quantity / repeatEvery + 1e-9);
  if (repeats <= 0) return 0;
  if (repeatCap === null || repeatCap === undefined) return repeats;
  return Math.max(0, Math.min(repeats, repeatCap));
}

/**
 * حالت تجمعی: فقط بخش هر پله، نه کل مبنا؛ پیوسته و بدون فرض عدد صحیح.
 * طول بازه `upper - from` است (نه `to - 1`)، پس کمیت اعشاری و مبلغ درست شمرده می‌شوند.
 */
export function previewMarginalMoneyMinor(tiers: readonly PreviewTierRow[], basis: "quantity" | "subtotal", value: number, unitMinor: number): number {
  let total = 0;
  for (const tier of [...tiers].sort((a, b) => (a.minQuantity ?? a.minSubtotalMinor ?? 0) - (b.minQuantity ?? b.minSubtotalMinor ?? 0))) {
    const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
    const to = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
    if (from === null || !Number.isFinite(value)) continue;
    if (value <= from) continue;
    const upper = to === null ? value : Math.min(value, to);
    const span = Math.max(0, upper - from);
    if (span <= 0) continue;
    const spanMinor = basis === "quantity" ? span * unitMinor : span;
    for (const benefit of previewTierBenefits(tier)) {
      if (benefit.kind === "percentage" && benefit.percentageBps !== null) total += previewApplyRate(spanMinor, benefit.percentageBps);
      else if (benefit.kind === "fixed") total += Math.min(benefit.amountMinor ?? 0, spanMinor);
    }
  }
  return total;
}

export function previewTierForSpend(tiers: readonly PreviewTierRow[], subtotalMinor: number): PreviewTierRow | null {
  const matches = tiers
    .filter((tier) => previewTierContains(tier, "subtotal", subtotalMinor))
    .sort((a, b) => (b.minSubtotalMinor ?? 0) - (a.minSubtotalMinor ?? 0));
  return matches[0] ?? null;
}

/** Stable semantic identity for tier gift rows, never a reference Offer alone for bundles. */
export function previewTierGiftKey(gift: Pick<PreviewTierBenefit, "giftOfferId" | "giftBundleId" | "giftBundleRevision">): string {
  return gift.giftBundleId ? `bundle:${gift.giftBundleId}@${gift.giftBundleRevision ?? ""}` : gift.giftOfferId ?? "";
}

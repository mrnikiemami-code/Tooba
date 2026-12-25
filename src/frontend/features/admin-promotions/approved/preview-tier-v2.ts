/**
 * OWNER-TIERED-AND-GIFT-DESIGN — explicitly versioned tier semantics (tierVersion 2).
 *
 * New authoring: inclusive [from, to] ranges, whole positive bounds, explicit upper bound, no repeat,
 * percentage/fixed optional and at most one each plus zero or more explicit gift Offers. Legacy tier
 * rewards (no tierVersion 2) keep the historical evaluator unchanged.
 */
import { previewTierGiftKey, type PreviewTierBenefit, type PreviewTierRow } from "./preview-model-tiers.ts";
import { previewApplyRate } from "./preview-model-money.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import type { PreviewTierCapSet } from "./preview-limits-model.ts";
import { previewTierBenefitCapFor } from "./preview-limits-model.ts";

export const PREVIEW_TIER_V2_VERSION = 2;
export const PREVIEW_TIER_QUANTITY_MAX_DECIMALS = 6;
export type PreviewTierV2Mode = "final" | "cumulative";
export type PreviewTierV2Basis = "quantity" | "amount";

export type PreviewTierV2Issue =
  | "tier-v2-empty" | "tier-v2-bounds" | "tier-v2-overlap" | "tier-v2-benefit-empty"
  | "tier-v2-benefit-invalid" | "tier-v2-gift-pending" | "tier-v2-gift-invalid"
  | "tier-v2-repeat-unsupported" | "tier-v2-legacy-component"
  | "tier-v2-quantity-pending" | "tier-v2-quantity-unavailable" | "tier-v2-quantity-precision";

/** Authoritative quantity support derived from the server-owned item-scope resolution. */
export type PreviewTierV2QuantitySupport =
  | { status: "authoritative"; precision: number }
  | { status: "pending" }
  | { status: "unavailable" };

/** Unknown/unavailable scope precision never silently degrades to confirmed whole units. */
export function previewTierQuantitySupport(
  _scope?: PreviewItemScope | null,
  state?: ItemScopeResolutionState,
): PreviewTierV2QuantitySupport {
  if (!state || state.status === "loading" || state.status === "unconfigured") return { status: "pending" };
  if (state.status !== "ready" || state.result.status !== "valid") return { status: "unavailable" };
  const precision = state.result.quantityDecimalPlaces;
  if (typeof precision !== "number" || !Number.isSafeInteger(precision) || precision < 0 || precision > PREVIEW_TIER_QUANTITY_MAX_DECIMALS) {
    return { status: "unavailable" };
  }
  return { status: "authoritative", precision };
}

/** Explicit stored tier design precision; absent/invalid legacy v2 data defaults to whole units. */
export function previewTierV2QuantityPrecision(reward: Pick<PreviewReward, "design">): number {
  const raw = reward.design?.quantityPrecision;
  return typeof raw === "number" && Number.isSafeInteger(raw) && raw >= 0 && raw <= PREVIEW_TIER_QUANTITY_MAX_DECIMALS ? raw : 0;
}

function previewTierV2StoredPrecisionValid(reward: Pick<PreviewReward, "design">): boolean {
  const raw = reward.design?.quantityPrecision;
  if (raw === undefined || raw === null) return true;
  return typeof raw === "number" && Number.isSafeInteger(raw) && raw >= 0 && raw <= PREVIEW_TIER_QUANTITY_MAX_DECIMALS;
}

const quantityDigitMap: Record<string, string> = {
  "۰": "0", "۱": "1", "۲": "2", "۳": "3", "۴": "4", "۵": "5", "۶": "6", "۷": "7", "۸": "8", "۹": "9",
  "٠": "0", "١": "1", "٢": "2", "٣": "3", "٤": "4", "٥": "5", "٦": "6", "٧": "7", "٨": "8", "٩": "9",
};

export function previewNormalizeQuantityDigits(text: string): string {
  return text.replace(/[۰-۹٠-٩]/g, (digit) => quantityDigitMap[digit] ?? digit);
}

/** Exact decimal-string → scaled integer at the given precision; positive values only. */
export function previewTierQuantityToScaled(value: unknown, precision: number, allowZero = false): number | null {
  if (typeof value !== "number" || !Number.isFinite(value) || value < 0 || (!allowZero && value === 0) || value >= 1e14) return null;
  if (!Number.isSafeInteger(precision) || precision < 0 || precision > PREVIEW_TIER_QUANTITY_MAX_DECIMALS) return null;
  const text = String(value);
  const match = /^(\d+)(?:\.(\d+))?$/.exec(text);
  if (!match) return null;
  const fraction = match[2] ?? "";
  if (fraction.length > precision) return null;
  const scaled = Number(match[1] + fraction.padEnd(precision, "0"));
  return Number.isSafeInteger(scaled) && scaled >= (allowZero ? 0 : 1) ? scaled : null;
}

/** Any finite non-negative quantity converted to quantum units (rounds values finer than the quantum). */
function quantityValueToScaled(value: number, precision: number): number | null {
  if (!Number.isFinite(value) || value < 0) return null;
  if (value === 0) return 0;
  const exact = previewTierQuantityToScaled(value, precision);
  if (exact !== null) return exact;
  const factor = 10 ** precision;
  const scaled = Math.round(value * factor);
  return Number.isSafeInteger(scaled) ? scaled : null;
}

export type PreviewTierQuantityInput =
  | { kind: "empty" }
  | { kind: "incomplete" }
  | { kind: "valid"; value: number; scaled: number }
  | { kind: "invalid" };

/** Locale-tolerant raw decimal parser: localized digits and decimal separators are preserved while typing. */
export function previewParseTierQuantityInput(raw: string, precision: number, allowZero = false): PreviewTierQuantityInput {
  const normalized = previewNormalizeQuantityDigits(raw).trim();
  if (normalized === "") return { kind: "empty" };
  if (!Number.isSafeInteger(precision) || precision < 0 || precision > PREVIEW_TIER_QUANTITY_MAX_DECIMALS) return { kind: "invalid" };
  if (/^-/.test(normalized)) return { kind: "invalid" };
  const unified = normalized.replace(/[٫،,]/g, ".");
  if (!/^\d*(?:\.\d*)?$/.test(unified)) return { kind: "invalid" };
  const parts = unified.split(".");
  if (parts.length > 2) return { kind: "invalid" };
  const integerPart = parts[0] ?? "";
  const fractionPart = parts[1] ?? "";
  const hasSeparator = parts.length === 2;
  if (integerPart === "" && fractionPart === "") return { kind: "invalid" };
  if (hasSeparator && fractionPart === "") {
    if (integerPart === "") return { kind: "invalid" };
    if (precision === 0) return { kind: "invalid" };
    return { kind: "incomplete" };
  }
  if (fractionPart.length > precision) return { kind: "invalid" };
  const digits = (integerPart === "" ? "0" : integerPart) + fractionPart.padEnd(precision, "0");
  const scaled = Number(digits);
  if (!Number.isSafeInteger(scaled) || scaled < (allowZero ? 0 : 1)) return { kind: "invalid" };
  const value = scaled / 10 ** precision;
  if (previewTierQuantityToScaled(value, precision, allowZero) !== scaled) return { kind: "invalid" };
  return { kind: "valid", value, scaled };
}

export type PreviewTierV2GiftAward = {
  offerId: string;
  qty: number;
  tierId: string;
  tierIndex: number;
  productTitle: string;
  variantLabel: string;
  sellerName: string;
  capability: string;
  authorization: "authorized" | "pending";
};

export function previewTierIsV2(reward: PreviewReward): boolean {
  return (reward.kind === "quantity-tier" || reward.kind === "spend-tier")
    && reward.design?.tierVersion === PREVIEW_TIER_V2_VERSION;
}

export function previewTierV2Basis(reward: Pick<PreviewReward, "kind">): PreviewTierV2Basis {
  return reward.kind === "quantity-tier" ? "quantity" : "amount";
}

export function previewTierV2Mode(reward: { mode?: string }): PreviewTierV2Mode {
  return reward.mode === "marginal" ? "cumulative" : "final";
}

export function previewNewTierV2(id: string): PreviewTierRow {
  return {
    id,
    minQuantity: null,
    maxQuantity: null,
    minSubtotalMinor: null,
    maxSubtotalMinor: null,
    includeMax: true,
    includeMin: true,
    benefits: [],
    repeatEvery: null,
    repeatCap: null,
    percentageBps: null,
    fixedAmountMinor: null,
  };
}

export function previewTierV2Bounds(tier: PreviewTierRow, basis: PreviewTierV2Basis): { from: number | null; to: number | null } {
  return basis === "quantity"
    ? { from: tier.minQuantity, to: tier.maxQuantity }
    : { from: tier.minSubtotalMinor, to: tier.maxSubtotalMinor };
}

export function previewTierV2Components(tier: PreviewTierRow): { percentage: PreviewTierBenefit | null; fixed: PreviewTierBenefit | null; gifts: PreviewTierBenefit[] } {
  const benefits = tier.benefits ?? [];
  return {
    percentage: benefits.find((benefit) => benefit.kind === "percentage") ?? null,
    fixed: benefits.find((benefit) => benefit.kind === "fixed") ?? null,
    gifts: benefits.filter((benefit) => benefit.kind === "gift-pack"),
  };
}

export function previewTierV2RangeContains(tier: PreviewTierRow, basis: PreviewTierV2Basis, value: number, quantityPrecision = 0): boolean {
  const { from, to } = previewTierV2Bounds(tier, basis);
  if (from === null || to === null) return false;
  if (basis === "quantity") {
    const fromScaled = previewTierQuantityToScaled(from, quantityPrecision);
    const toScaled = previewTierQuantityToScaled(to, quantityPrecision);
    const valueScaled = quantityValueToScaled(value, quantityPrecision);
    return fromScaled !== null && toScaled !== null && valueScaled !== null && fromScaled <= toScaled && valueScaled >= fromScaled && valueScaled <= toScaled;
  }
  return Number.isSafeInteger(from) && Number.isSafeInteger(to) && from <= to && value >= from && value <= to;
}

export function previewTierV2Overlaps(a: PreviewTierRow, b: PreviewTierRow, basis: PreviewTierV2Basis, quantityPrecision = 0): boolean {
  const ra = previewTierV2Bounds(a, basis);
  const rb = previewTierV2Bounds(b, basis);
  if (ra.from === null || ra.to === null || rb.from === null || rb.to === null) return false;
  if (basis === "quantity") {
    const aFrom = previewTierQuantityToScaled(ra.from, quantityPrecision);
    const aTo = previewTierQuantityToScaled(ra.to, quantityPrecision);
    const bFrom = previewTierQuantityToScaled(rb.from, quantityPrecision);
    const bTo = previewTierQuantityToScaled(rb.to, quantityPrecision);
    if (aFrom !== null && aTo !== null && bFrom !== null && bTo !== null) {
      return aFrom <= bTo && bFrom <= aTo;
    }
  }
  return ra.from <= rb.to && rb.from <= ra.to;
}

function positiveSafeInt(value: unknown): value is number {
  return typeof value === "number" && Number.isSafeInteger(value) && value >= 1;
}

/** Legacy tier shapes that cannot be converted without discarding meaning (explicit repair/read-only path). */
export function previewTierLegacyUnsupported(reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>): boolean {
  if ((reward.repeatEvery ?? null) !== null || (reward.repeatCap ?? null) !== null) return true;
  const basis = previewTierV2Basis(reward);
  return reward.tiers.some((tier) => {
    const b = previewTierV2Bounds(tier, basis);
    if (b.from === null || b.to === null) return true;
    if ((tier.repeatEvery ?? null) !== null || (tier.repeatCap ?? null) !== null) return true;
    const benefits = tier.benefits ?? [];
    if (benefits.some((benefit) => benefit.kind === "gift-choice")) return true;
    const percentage = benefits.filter((benefit) => benefit.kind === "percentage").length + (tier.percentageBps !== null ? 1 : 0);
    const fixed = benefits.filter((benefit) => benefit.kind === "fixed").length + (tier.fixedAmountMinor !== null ? 1 : 0);
    return percentage > 1 || fixed > 1;
  });
}

/**
 * Explicit conversion initiated by the owner (never silent): only finite legacy tiers without repeat or
 * unsupported legacy component shapes are convertible. Legacy [from,to) becomes [from,to-1]; row
 * percentage/fixed single values become explicit components.
 */
export function previewRepairTierToV2(reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>): { ok: boolean; reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }> } {
  if (previewTierLegacyUnsupported(reward)) return { ok: false, reward };
  const basis = previewTierV2Basis(reward);
  const seen = new Set<string>();
  const tiers: PreviewTierRow[] = [];
  for (const tier of reward.tiers) {
    if (seen.has(tier.id)) return { ok: false, reward };
    seen.add(tier.id);
    const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
    const legacyTo = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
    if (from === null || legacyTo === null) return { ok: false, reward };
    const included = tier.includeMax === true;
    const to = included ? legacyTo : legacyTo - 1;
    if (!Number.isSafeInteger(from) || !Number.isSafeInteger(to) || from < 1 || to < from) return { ok: false, reward };
    const explicit = tier.benefits && tier.benefits.length > 0 ? tier.benefits : null;
    const benefits: PreviewTierBenefit[] = [];
    if (explicit) {
      for (const benefit of explicit) {
        if (benefit.kind === "percentage" && benefit.percentageBps !== null && benefit.percentageBps > 0) {
          benefits.push({ kind: "percentage", percentageBps: benefit.percentageBps, amountMinor: null, giftOfferId: null, giftQty: null });
        } else if (benefit.kind === "fixed" && benefit.amountMinor !== null && benefit.amountMinor > 0) {
          benefits.push({ kind: "fixed", percentageBps: null, amountMinor: benefit.amountMinor, giftOfferId: null, giftQty: null });
        } else if (benefit.kind === "gift-pack" && (benefit.giftOfferId || benefit.giftBundleId)) {
          benefits.push({ ...benefit, giftMeta: { ...(benefit.giftMeta ?? { productTitle: "", variantLabel: "", sellerName: "", capability: "pending", authorization: "pending" }) } });
        }
      }
    } else {
      if (tier.percentageBps !== null && tier.percentageBps > 0) benefits.push({ kind: "percentage", percentageBps: tier.percentageBps, amountMinor: null, giftOfferId: null, giftQty: null });
      if (tier.fixedAmountMinor !== null && tier.fixedAmountMinor > 0) benefits.push({ kind: "fixed", percentageBps: null, amountMinor: tier.fixedAmountMinor, giftOfferId: null, giftQty: null });
    }
    tiers.push({
      id: tier.id,
      minQuantity: basis === "quantity" ? from : null,
      maxQuantity: basis === "quantity" ? to : null,
      minSubtotalMinor: basis === "amount" ? from : null,
      maxSubtotalMinor: basis === "amount" ? to : null,
      includeMax: true,
      includeMin: true,
      benefits,
      repeatEvery: null,
      repeatCap: null,
      percentageBps: null,
      fixedAmountMinor: null,
    });
  }
  return { ok: true, reward: { ...reward, tiers, repeatEvery: null, repeatCap: null, design: { ...reward.design, tierVersion: PREVIEW_TIER_V2_VERSION } } };
}

/** Central validation shared by authoring, workspace save, review and evaluator fail-closed checks. */
export function previewTierV2Issues(
  reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>,
  giftContractAvailable = false,
  quantitySupport?: PreviewTierV2QuantitySupport,
): PreviewTierV2Issue[] {
  const issues = new Set<PreviewTierV2Issue>();
  if (reward.tiers.length === 0) { issues.add("tier-v2-empty"); return [...issues]; }
  if ((reward.repeatEvery ?? null) !== null || (reward.repeatCap ?? null) !== null) issues.add("tier-v2-repeat-unsupported");
  const basis = previewTierV2Basis(reward);
  const quantityBasis = basis === "quantity";
  const storedPrecisionValid = previewTierV2StoredPrecisionValid(reward);
  const storedPrecision = previewTierV2QuantityPrecision(reward);
  if (quantityBasis) {
    if (!storedPrecisionValid) issues.add("tier-v2-quantity-precision");
    if (quantitySupport?.status === "pending") issues.add("tier-v2-quantity-pending");
    else if (quantitySupport?.status === "unavailable") issues.add("tier-v2-quantity-unavailable");
  }
  const allowedQuantityPrecision: number | null = !quantityBasis
    ? null
    : quantitySupport
      ? quantitySupport.status === "authoritative" ? Math.min(storedPrecisionValid ? storedPrecision : 0, quantitySupport.precision) : null
      : storedPrecisionValid ? storedPrecision : null;
  const overlapPrecision = allowedQuantityPrecision ?? storedPrecision;
  const ids = new Set<string>();
  for (const tier of reward.tiers) {
    if (!tier.id || ids.has(tier.id)) issues.add("tier-v2-bounds");
    ids.add(tier.id);
    if ((tier.repeatEvery ?? null) !== null || (tier.repeatCap ?? null) !== null) issues.add("tier-v2-repeat-unsupported");
    if ((tier.repeatEvery ?? null) !== null || (tier.repeatCap ?? null) !== null) issues.add("tier-v2-repeat-unsupported");
    const { from, to } = previewTierV2Bounds(tier, basis);
    const boundsFlag = tier.includeMax !== true || tier.includeMin === false;
    if (quantityBasis && allowedQuantityPrecision !== null) {
      const fromScaled = previewTierQuantityToScaled(from, allowedQuantityPrecision);
      const toScaled = previewTierQuantityToScaled(to, allowedQuantityPrecision);
      if (boundsFlag || fromScaled === null || toScaled === null || toScaled < fromScaled) issues.add("tier-v2-bounds");
    } else if (!positiveSafeInt(from) || !positiveSafeInt(to) || to < from || boundsFlag) issues.add("tier-v2-bounds");
    const benefits = tier.benefits ?? [];
    let percentageCount = 0;
    let fixedCount = 0;
    let validBenefit = false;
    const giftIds = new Set<string>();
    if (tier.percentageBps !== null && tier.percentageBps !== undefined) issues.add("tier-v2-legacy-component");
    if (tier.fixedAmountMinor !== null && tier.fixedAmountMinor !== undefined) issues.add("tier-v2-legacy-component");
    for (const benefit of benefits) {
      if (benefit.kind === "percentage") {
        percentageCount += 1;
        if (typeof benefit.percentageBps === "number" && Number.isSafeInteger(benefit.percentageBps) && benefit.percentageBps > 0 && benefit.percentageBps <= 10000) validBenefit = true;
        else issues.add("tier-v2-benefit-invalid");
      } else if (benefit.kind === "fixed") {
        fixedCount += 1;
        if (positiveSafeInt(benefit.amountMinor)) validBenefit = true;
        else issues.add("tier-v2-benefit-invalid");
      } else if (benefit.kind === "gift-pack") {
        const key = previewTierGiftKey(benefit);
        const precision = benefit.giftBundleId ? 0 : benefit.giftQuantityPrecision ?? 0;
        const quantity = previewTierQuantityToScaled(benefit.giftQty, precision);
        const step = benefit.giftQuantityStep == null ? null : previewTierQuantityToScaled(benefit.giftQuantityStep, precision);
        if (benefit.giftQuantityMetadataPending || benefit.giftFixtureLabel) issues.add("tier-v2-gift-pending");
        if (!benefit.giftOfferId || !key || quantity === null
            || (benefit.giftQuantityStep != null && (step === null || quantity % step !== 0))
            || (benefit.giftBundleId && !positiveSafeInt(benefit.giftBundleRevision))) issues.add("tier-v2-gift-invalid");
        else if (giftIds.has(key)) issues.add("tier-v2-gift-invalid");
        else {
          giftIds.add(key);
          const authorization = benefit.giftMeta?.authorization;
          if (authorization === "authorized" && giftContractAvailable) validBenefit = true;
          else issues.add("tier-v2-gift-pending");
        }
      } else {
        issues.add("tier-v2-legacy-component");
        if (benefit.giftOfferId && benefit.giftQty && benefit.giftQty > 0) issues.add("tier-v2-gift-pending");
      }
    }
    if (percentageCount > 1 || fixedCount > 1 || giftIds.size > 20) issues.add("tier-v2-benefit-invalid");
    if (!validBenefit) issues.add("tier-v2-benefit-empty");
  }
  for (let i = 0; i < reward.tiers.length; i += 1) {
    for (let j = i + 1; j < reward.tiers.length; j += 1) {
      if (previewTierV2Overlaps(reward.tiers[i]!, reward.tiers[j]!, basis, overlapPrecision)) issues.add("tier-v2-overlap");
    }
  }
  return [...issues];
}

function greatestCommonDivisor(a: number, b: number): number {
  let x = Math.abs(a);
  let y = Math.abs(b);
  while (y > 0) {
    const next = x % y;
    x = y;
    y = next;
  }
  return x || 1;
}

/** Exact scaled-integer allocation: baseMinor * coveredQuantum / totalQuantum * bps / 10000, rounded half-up. */
function coveredRateMinor(baseMinor: number, coveredScaled: number, totalScaled: number, bps: number): number {
  if (totalScaled <= 0 || !Number.isFinite(baseMinor) || coveredScaled <= 0 || bps <= 0) return 0;
  if (!Number.isSafeInteger(baseMinor) || !Number.isSafeInteger(coveredScaled) || !Number.isSafeInteger(totalScaled) || !Number.isSafeInteger(bps)) {
    return Math.round((baseMinor * (coveredScaled / totalScaled) * bps) / 10000);
  }
  // Cross-reduce before multiplying so the exact rational stays within safe integers.
  const numerators = [baseMinor, coveredScaled, bps];
  const denominators = [totalScaled, 10000];
  for (let i = 0; i < numerators.length; i += 1) {
    for (let j = 0; j < denominators.length; j += 1) {
      const divisor = greatestCommonDivisor(numerators[i]!, denominators[j]!);
      if (divisor > 1) {
        numerators[i] = numerators[i]! / divisor;
        denominators[j] = denominators[j]! / divisor;
      }
    }
  }
  let numerator = 1;
  for (const factor of numerators) {
    numerator *= factor;
    if (!Number.isSafeInteger(numerator)) return Math.round((baseMinor * (coveredScaled / totalScaled) * bps) / 10000);
  }
  let denominator = 1;
  for (const factor of denominators) {
    denominator *= factor;
    if (!Number.isSafeInteger(denominator)) return Math.round((baseMinor * (coveredScaled / totalScaled) * bps) / 10000);
  }
  return Math.round(numerator / denominator);
}

export type PreviewTierV2Evaluation = {
  benefitMinor: number;
  gifts: PreviewTierV2GiftAward[];
  matchedTierIds: string[];
  evidence: string[];
};

/**
 * New-tier evaluator. Final: only the matching inclusive tier applies (percentage on whole eligible
 * subtotal, fixed once, gifts once). Cumulative: every reached tier (value >= inclusive from) accrues;
 * percentage only on its covered portion, fixed and gifts once per reached tier. Money is capped by the
 * eligible subtotal; no unrelated goods, no gift rows and no global/per-tier multiplier exist.
 */
export function previewEvaluateTierV2(
  reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>,
  eligibleValue: number,
  eligibleSubtotalMinor: number,
  eligibleQuantity: number,
  options: { giftContractAvailable?: boolean; tierCaps?: Record<string, PreviewTierCapSet> } = {},
): PreviewTierV2Evaluation {
  const evidence: string[] = [];
  if (!Number.isFinite(eligibleValue) || eligibleValue <= 0 || !Number.isFinite(eligibleSubtotalMinor) || eligibleSubtotalMinor <= 0) {
    return { benefitMinor: 0, gifts: [], matchedTierIds: [], evidence: ["tier-v2-zero-basis"] };
  }
  const issues = previewTierV2Issues(reward, options.giftContractAvailable === true)
    .filter((issue) => !issue.startsWith("tier-v2-gift-"));
  if (issues.length > 0) return { benefitMinor: 0, gifts: [], matchedTierIds: [], evidence: ["tier-v2-invalid"] };
  const basis = previewTierV2Basis(reward);
  const quantityPrecision = previewTierV2QuantityPrecision(reward);
  const mode = previewTierV2Mode(reward);
  const tierCaps = options.tierCaps;
  const indexed = reward.tiers.map((tier, tierIndex) => ({ tier, tierIndex })).sort((a, b) => {
    const fa = previewTierV2Bounds(a.tier, basis).from ?? 0;
    const fb = previewTierV2Bounds(b.tier, basis).from ?? 0;
    return fa - fb || a.tierIndex - b.tierIndex;
  });
  let money = 0;
  let fixedTotal = 0;
  let percentageTotal = 0;
  const gifts: PreviewTierV2GiftAward[] = [];
  const matchedTierIds: string[] = [];
  const collect = (tier: PreviewTierRow, tierIndex: number) => {
    const components = previewTierV2Components(tier);
    const set = tierCaps?.[tier.id];
    for (const gift of components.gifts) {
      let qty = gift.giftQty ?? 0;
      if (set) {
        const cap = previewTierBenefitCapFor(set, tier.id, gift);
        // Tier gift caps use the natural count unit; a zero cap grants no gift at all.
        if (cap && cap.unit === "count" && cap.amount !== null && qty > cap.amount) qty = cap.amount;
      }
      if (!(qty > 0)) continue;
      gifts.push({
        offerId: gift.giftOfferId ?? "",
        qty,
        tierId: tier.id,
        tierIndex,
        productTitle: gift.giftMeta?.productTitle ?? "",
        variantLabel: gift.giftMeta?.variantLabel ?? "",
        sellerName: gift.giftMeta?.sellerName ?? "",
        capability: gift.giftMeta?.capability ?? "pending",
        authorization: gift.giftMeta?.authorization === "authorized" && options.giftContractAvailable === true ? "authorized" : "pending",
      });
    }
  };
  // Per-tier caps apply to a single matched tier's own money (never multiplied by repeats). An explicit
  // per-benefit money cap trims that one component; the aggregate money cap then bounds the tier's total.
  const capTierMoney = (tier: PreviewTierRow, tierPercentage: number, tierFixed: number): { percentage: number; fixed: number } => {
    const set = tierCaps?.[tier.id];
    if (!set) return { percentage: tierPercentage, fixed: tierFixed };
    const components = previewTierV2Components(tier);
    let percentage = tierPercentage;
    let fixed = tierFixed;
    if (components.percentage) {
      const cap = previewTierBenefitCapFor(set, tier.id, components.percentage);
      if (cap && cap.unit === "money" && cap.amount !== null && percentage > cap.amount) percentage = cap.amount;
    }
    if (components.fixed) {
      const cap = previewTierBenefitCapFor(set, tier.id, components.fixed);
      if (cap && cap.unit === "money" && cap.amount !== null && fixed > cap.amount) fixed = cap.amount;
    }
    if (set.aggregateMinor !== null && percentage + fixed > set.aggregateMinor) {
      // Deterministic priority/order preserved: percentage first, then fixed consumes the remainder.
      const total = Math.min(set.aggregateMinor, percentage + fixed);
      percentage = Math.min(percentage, total);
      fixed = Math.min(fixed, total - percentage);
    }
    return { percentage, fixed };
  };
  if (mode === "final") {
    for (const { tier, tierIndex } of indexed) {
      if (!previewTierV2RangeContains(tier, basis, eligibleValue, quantityPrecision)) continue;
      const components = previewTierV2Components(tier);
      let tierPercentage = components.percentage?.percentageBps != null ? previewApplyRate(eligibleSubtotalMinor, components.percentage.percentageBps) : 0;
      let tierFixed = components.fixed?.amountMinor ?? 0;
      ({ percentage: tierPercentage, fixed: tierFixed } = capTierMoney(tier, tierPercentage, tierFixed));
      percentageTotal = tierPercentage;
      fixedTotal = tierFixed;
      money = Math.min(eligibleSubtotalMinor, percentageTotal + fixedTotal);
      matchedTierIds.push(tier.id);
      collect(tier, tierIndex);
      evidence.push("tier-v2:final", `tier:${tier.id}`);
      break;
    }
    if (matchedTierIds.length === 0) evidence.push("tier-v2:no-match");
  } else {
    for (const { tier, tierIndex } of indexed) {
      const { from, to } = previewTierV2Bounds(tier, basis);
      if (from === null || to === null) continue;
      if (basis === "quantity") {
        const fromScaled = previewTierQuantityToScaled(from, quantityPrecision);
        const toScaled = previewTierQuantityToScaled(to, quantityPrecision);
        const valueScaled = quantityValueToScaled(eligibleValue, quantityPrecision);
        const totalScaled = quantityValueToScaled(eligibleQuantity, quantityPrecision);
        if (fromScaled === null || toScaled === null || valueScaled === null || totalScaled === null) continue;
        if (valueScaled < fromScaled) continue;
        matchedTierIds.push(tier.id);
        const components = previewTierV2Components(tier);
        let tierPercentage = 0;
        if (components.percentage?.percentageBps != null) {
          // Covered quantity in actual quantum (10^-precision) units; +1 quantum keeps inclusive bounds.
          const coveredScaled = Math.max(0, Math.min(valueScaled, toScaled) - fromScaled + 1);
          tierPercentage = coveredRateMinor(eligibleSubtotalMinor, coveredScaled, totalScaled, components.percentage.percentageBps);
        }
        let tierFixed = components.fixed?.amountMinor ?? 0;
        ({ percentage: tierPercentage, fixed: tierFixed } = capTierMoney(tier, tierPercentage, tierFixed));
        percentageTotal += tierPercentage;
        fixedTotal += tierFixed;
        collect(tier, tierIndex);
        continue;
      }
      if (eligibleValue < from) continue;
      matchedTierIds.push(tier.id);
      const components = previewTierV2Components(tier);
      let tierPercentage = 0;
      if (components.percentage?.percentageBps != null) {
        const coveredSpend = Math.max(0, Math.min(eligibleValue, to) - from + 1);
        tierPercentage = previewApplyRate(coveredSpend, components.percentage.percentageBps);
      }
      let tierFixed = components.fixed?.amountMinor ?? 0;
      ({ percentage: tierPercentage, fixed: tierFixed } = capTierMoney(tier, tierPercentage, tierFixed));
      percentageTotal += tierPercentage;
      fixedTotal += tierFixed;
      collect(tier, tierIndex);
    }
    money = Math.min(eligibleSubtotalMinor, percentageTotal + fixedTotal);
    if (matchedTierIds.length === 0) evidence.push("tier-v2:no-match");
    else evidence.push("tier-v2:cumulative", `tiers:${matchedTierIds.length}`);
  }
  if (tierCaps && Object.keys(tierCaps).length > 0) evidence.push("tier-caps-applied");
  if (gifts.some((gift) => gift.authorization !== "authorized")) evidence.push("tier-v2-gift-pending");
  return { benefitMinor: Math.max(0, money), gifts, matchedTierIds, evidence };
}

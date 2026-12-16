/**
 * OWNER-TIERED-AND-GIFT-DESIGN — explicitly versioned tier semantics (tierVersion 2).
 *
 * New authoring: inclusive [from, to] ranges, whole positive bounds, explicit upper bound, no repeat,
 * percentage/fixed optional and at most one each plus zero or more explicit gift Offers. Legacy tier
 * rewards (no tierVersion 2) keep the historical evaluator unchanged.
 */
import type { PreviewTierBenefit, PreviewTierRow } from "./preview-model-tiers.ts";
import { previewApplyRate } from "./preview-model-money.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

export const PREVIEW_TIER_V2_VERSION = 2;
export type PreviewTierV2Mode = "final" | "cumulative";
export type PreviewTierV2Basis = "quantity" | "amount";

export type PreviewTierV2Issue =
  | "tier-v2-empty" | "tier-v2-bounds" | "tier-v2-overlap" | "tier-v2-benefit-empty"
  | "tier-v2-benefit-invalid" | "tier-v2-gift-pending" | "tier-v2-gift-invalid"
  | "tier-v2-repeat-unsupported" | "tier-v2-legacy-component";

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

export function previewTierV2RangeContains(tier: PreviewTierRow, basis: PreviewTierV2Basis, value: number): boolean {
  const { from, to } = previewTierV2Bounds(tier, basis);
  if (from === null || to === null) return false;
  return Number.isSafeInteger(from) && Number.isSafeInteger(to) && from <= to && value >= from && value <= to;
}

export function previewTierV2Overlaps(a: PreviewTierRow, b: PreviewTierRow, basis: PreviewTierV2Basis): boolean {
  const ra = previewTierV2Bounds(a, basis);
  const rb = previewTierV2Bounds(b, basis);
  if (ra.from === null || ra.to === null || rb.from === null || rb.to === null) return false;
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
        } else if (benefit.kind === "gift-pack" && benefit.giftOfferId) {
          benefits.push({ ...benefit, giftMeta: { ...(benefit.giftMeta ?? { productTitle: benefit.giftOfferId, variantLabel: "", sellerName: "", capability: "pending", authorization: "pending" }) } });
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
export function previewTierV2Issues(reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>, giftContractAvailable = false): PreviewTierV2Issue[] {
  const issues = new Set<PreviewTierV2Issue>();
  if (reward.tiers.length === 0) { issues.add("tier-v2-empty"); return [...issues]; }
  if ((reward.repeatEvery ?? null) !== null || (reward.repeatCap ?? null) !== null) issues.add("tier-v2-repeat-unsupported");
  const basis = previewTierV2Basis(reward);
  const ids = new Set<string>();
  for (const tier of reward.tiers) {
    if (!tier.id || ids.has(tier.id)) issues.add("tier-v2-bounds");
    ids.add(tier.id);
    if ((tier.repeatEvery ?? null) !== null || (tier.repeatCap ?? null) !== null) issues.add("tier-v2-repeat-unsupported");
    if ((tier.repeatEvery ?? null) !== null || (tier.repeatCap ?? null) !== null) issues.add("tier-v2-repeat-unsupported");
    const { from, to } = previewTierV2Bounds(tier, basis);
    if (!positiveSafeInt(from) || !positiveSafeInt(to) || to < from || tier.includeMax !== true || tier.includeMin === false) issues.add("tier-v2-bounds");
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
        const offerId = (benefit.giftOfferId ?? "").trim();
        if (!offerId || !positiveSafeInt(benefit.giftQty)) issues.add("tier-v2-gift-invalid");
        else if (giftIds.has(offerId)) issues.add("tier-v2-gift-invalid");
        else {
          giftIds.add(offerId);
          const authorization = benefit.giftMeta?.authorization;
          if (authorization === "authorized" && giftContractAvailable) validBenefit = true;
          else issues.add("tier-v2-gift-pending");
        }
      } else {
        issues.add("tier-v2-legacy-component");
        if (benefit.giftOfferId && benefit.giftQty && benefit.giftQty > 0) issues.add("tier-v2-gift-pending");
      }
    }
    if (percentageCount > 1 || fixedCount > 1) issues.add("tier-v2-benefit-invalid");
    if (!validBenefit) issues.add("tier-v2-benefit-empty");
  }
  for (let i = 0; i < reward.tiers.length; i += 1) {
    for (let j = i + 1; j < reward.tiers.length; j += 1) {
      if (previewTierV2Overlaps(reward.tiers[i]!, reward.tiers[j]!, basis)) issues.add("tier-v2-overlap");
    }
  }
  return [...issues];
}

function safeRatioRate(baseMinor: number, numerator: number, denominator: number, bps: number): number {
  if (denominator <= 0 || !Number.isFinite(baseMinor) || numerator <= 0 || bps <= 0) return 0;
  const product = baseMinor * numerator * bps;
  if (Number.isSafeInteger(product) && Number.isSafeInteger(denominator * 10000)) return Math.round(product / (denominator * 10000));
  return Math.round((baseMinor * (numerator / denominator) * bps) / 10000);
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
  options: { giftContractAvailable?: boolean } = {},
): PreviewTierV2Evaluation {
  const evidence: string[] = [];
  if (!Number.isFinite(eligibleValue) || eligibleValue <= 0 || !Number.isFinite(eligibleSubtotalMinor) || eligibleSubtotalMinor <= 0) {
    return { benefitMinor: 0, gifts: [], matchedTierIds: [], evidence: ["tier-v2-zero-basis"] };
  }
  const issues = previewTierV2Issues(reward, options.giftContractAvailable === true)
    .filter((issue) => !issue.startsWith("tier-v2-gift-"));
  if (issues.length > 0) return { benefitMinor: 0, gifts: [], matchedTierIds: [], evidence: ["tier-v2-invalid"] };
  const basis = previewTierV2Basis(reward);
  const mode = previewTierV2Mode(reward);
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
    for (const gift of components.gifts) {
      gifts.push({
        offerId: gift.giftOfferId ?? "",
        qty: gift.giftQty ?? 0,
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
  if (mode === "final") {
    for (const { tier, tierIndex } of indexed) {
      if (!previewTierV2RangeContains(tier, basis, eligibleValue)) continue;
      const components = previewTierV2Components(tier);
      if (components.percentage?.percentageBps != null) percentageTotal = previewApplyRate(eligibleSubtotalMinor, components.percentage.percentageBps);
      fixedTotal = components.fixed?.amountMinor ?? 0;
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
      if (from === null || to === null || eligibleValue < from) continue;
      matchedTierIds.push(tier.id);
      const components = previewTierV2Components(tier);
      if (components.percentage?.percentageBps != null) {
        if (basis === "quantity") {
          const coveredUnits = Math.max(0, Math.min(eligibleValue, to) - from + 1);
          percentageTotal += safeRatioRate(eligibleSubtotalMinor, coveredUnits, eligibleQuantity, components.percentage.percentageBps);
        } else {
          const coveredSpend = Math.max(0, Math.min(eligibleValue, to) - from + 1);
          percentageTotal += previewApplyRate(coveredSpend, components.percentage.percentageBps);
        }
      }
      fixedTotal += components.fixed?.amountMinor ?? 0;
      collect(tier, tierIndex);
    }
    money = Math.min(eligibleSubtotalMinor, percentageTotal + fixedTotal);
    if (matchedTierIds.length === 0) evidence.push("tier-v2:no-match");
    else evidence.push("tier-v2:cumulative", `tiers:${matchedTierIds.length}`);
  }
  if (gifts.some((gift) => gift.authorization !== "authorized")) evidence.push("tier-v2-gift-pending");
  return { benefitMinor: Math.max(0, money), gifts, matchedTierIds, evidence };
}

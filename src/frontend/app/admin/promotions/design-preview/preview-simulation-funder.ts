/**
 * OWNER-LIMITS-FORM-FINAL — funder-commitment gate for the design-preview simulator.
 *
 * Budget/provider caps apply to FINAL cost, i.e. the post-largest-remainder shares. Largest-remainder
 * splits are not monotone in the benefit (Alabama paradox), so binary search cannot be trusted.
 * Instead an upper bound is PROVEN from the settlement model (each smallest possible share of a
 * benefit `b` is floor(b·w/W)), then every integer from that bound downward is settled exactly until
 * one fits; if no proven bound exists the award is safely declined rather than claimed maximal.
 */
import type { PreviewFunderRemaining } from "./preview-limits-model.ts";
import { previewFunderCapacityCovers } from "./preview-limits-model.ts";
import type { PreviewSettledAward, PreviewSettlementModel } from "./preview-simulation-settle.ts";

/** Aggregate per-seller and per-partner share rows from a settled award. */
export function previewSettledShares(settled: PreviewSettledAward): {
  sellerShares: Array<{ sellerId: string; amountMinor: number }>;
  partnerShares: Array<{ partnerId: string; amountMinor: number }>;
} {
  const seller = new Map<string, number>();
  for (const row of settled.sellerSplit?.lines ?? []) {
    seller.set(row.sellerId, (seller.get(row.sellerId) ?? 0) + row.amountMinor);
  }
  const partner = new Map<string, number>();
  for (const row of settled.partnerSplit?.rows ?? []) {
    partner.set(row.partnerId, (partner.get(row.partnerId) ?? 0) + row.amountMinor);
  }
  return {
    sellerShares: [...seller.entries()].map(([sellerId, amountMinor]) => ({ sellerId, amountMinor })),
    partnerShares: [...partner.entries()].map(([partnerId, amountMinor]) => ({ partnerId, amountMinor })),
  };
}

function covers(remaining: PreviewFunderRemaining, settled: PreviewSettledAward): boolean {
  const { sellerShares, partnerShares } = previewSettledShares(settled);
  return previewFunderCapacityCovers(remaining, settled.funding, sellerShares, partnerShares);
}

function ceilDivBig(numerator: bigint, denominator: bigint): bigint {
  return (numerator + denominator - BigInt(1)) / denominator;
}

/**
 * Necessary upper bound on any benefit `n` whose settled share can fit capacity `cap`:
 * a part of previewAllocate(b, weights) is at least floor(b·weight/W); trimming by min-price floor
 * can lower b below n by at most one minor unit per allocation line (`k`), so b ≥ n - k.
 * floor((n-k)·weight/W) ≤ cap ⇒ n ≤ ceil((cap+1)·W/weight) - 1 + k.
 */
function provenBound(cap: number, weight: number, totalWeight: number, slack: number): number {
  if (weight <= 0) return Number.POSITIVE_INFINITY;
  const x = ceilDivBig((BigInt(cap) + BigInt(1)) * BigInt(totalWeight), BigInt(weight));
  const bound = x - BigInt(1) + BigInt(slack);
  return bound > BigInt(Number.MAX_SAFE_INTEGER) ? Number.MAX_SAFE_INTEGER : Number(bound);
}

function sellerCapacity(remaining: PreviewFunderRemaining, sellerId: string): number | null {
  if (remaining.seller.has(sellerId)) return remaining.seller.get(sellerId) ?? null;
  if (remaining.sellerDefault === null) return null;
  return Math.max(0, remaining.sellerDefault - (remaining.sellerUsed.get(sellerId) ?? 0));
}

/** Proven upper bound over every funder constraint; null when no bound can be proven. */
function upperBound(remaining: PreviewFunderRemaining, model: PreviewSettlementModel): number | null {
  const { platformMinor: P, sellerMinor: S, partnerMinor: Q } = model.fundingWeights;
  for (const weight of [P, S, Q]) {
    if (!Number.isSafeInteger(weight) || weight < 0) return null;
  }
  const W = P + S + Q;
  if (!Number.isSafeInteger(W) || W <= 0) return null;
  const slack = Math.max(0, model.lineCount);
  let bound = Number.POSITIVE_INFINITY;
  if (remaining.platform !== null) {
    bound = Math.min(bound, provenBound(remaining.platform, P, W, slack));
  }
  if (S > 0) {
    if (model.unknownSeller || model.sellers.length === 0) return null;
    let sumCaps = 0;
    let allCapped = true;
    for (const sellerId of model.sellers) {
      const cap = sellerCapacity(remaining, sellerId);
      if (cap === null) {
        allCapped = false;
        break;
      }
      sumCaps += cap;
    }
    if (allCapped) bound = Math.min(bound, provenBound(sumCaps, S, W, slack));
  }
  if (Q > 0 && model.partners.length > 0) {
    const totalBps = model.partners.reduce((sum, row) => sum + (row.bps > 0 ? row.bps : 0), 0);
    let maxPartnerMinor: number | null = null;
    if (totalBps > 0) {
      for (const partner of model.partners) {
        if (partner.bps <= 0) continue;
        const cap = remaining.partner.get(partner.partnerId);
        if (cap === null || cap === undefined) continue;
        const allowedPartnerMinor = ceilDivBig((BigInt(cap) + BigInt(1)) * BigInt(totalBps), BigInt(partner.bps)) - BigInt(1);
        const clamped = allowedPartnerMinor > BigInt(Number.MAX_SAFE_INTEGER) ? Number.MAX_SAFE_INTEGER : Number(allowedPartnerMinor);
        maxPartnerMinor = maxPartnerMinor === null ? clamped : Math.min(maxPartnerMinor, clamped);
      }
    }
    if (maxPartnerMinor !== null) bound = Math.min(bound, provenBound(maxPartnerMinor, Q, W, slack));
  }
  if (Q > 0 && model.partners.length === 0 && remaining.partner.size > 0) return null;
  return Number.isFinite(bound) ? bound : null;
}

const MAX_EXACT_SCAN = 100_000;

/**
 * Greatest `benefit ≤ desired` whose exact settled shares fit all remaining funder obligations.
 * Returns `null` when even a positive grant cannot be proven to fit.
 */
export function previewFunderMaxBenefit(
  remaining: PreviewFunderRemaining,
  desired: number,
  settle: (benefit: number) => PreviewSettledAward,
): PreviewSettledAward | null {
  if (desired <= 0) return null;
  const atDesired = settle(desired);
  if (covers(remaining, atDesired)) return atDesired;
  if (atDesired.floorApplied || !atDesired.model) return null;
  const bound = upperBound(remaining, atDesired.model);
  if (bound === null) return null;
  const start = Math.min(desired - 1, bound);
  if (start <= 0) return null;
  const floor = Math.max(1, start - MAX_EXACT_SCAN + 1);
  for (let amount = start; amount >= floor; amount -= 1) {
    const settled = settle(amount);
    if (settled.benefit > 0 && covers(remaining, settled)) return settled;
  }
  return null;
}

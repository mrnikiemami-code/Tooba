/**
 * OWNER-LIMITS-FORM-FINAL — funder-commitment gate for the design-preview simulator.
 *
 * Budget/provider caps apply to FINAL cost, i.e. the post-largest-remainder shares. This module finds
 * the greatest benefit whose exact per-funder shares fit every remaining obligation: a divisible
 * monetary outcome is trimmed to that maximum, while a protected/atomic outcome is granted whole or not
 * at all. It never recomputes or invents a share; the caller supplies the canonical settlement.
 */
import type { PreviewFunderRemaining } from "./preview-limits-model.ts";
import { previewFunderCapacityCovers } from "./preview-limits-model.ts";
import type { PreviewSettledAward } from "./preview-simulation-settle.ts";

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

/**
 * Greatest `benefit ≤ desired` whose exact settled shares fit all remaining funder obligations.
 * Returns `null` when even a positive grant cannot fit. Monotone binary search over the integer minor
 * amount; the returned boundary is verified so the result is provably maximal under the share split.
 */
export function previewFunderMaxBenefit(
  remaining: PreviewFunderRemaining,
  desired: number,
  settle: (benefit: number) => PreviewSettledAward,
): PreviewSettledAward | null {
  if (desired <= 0) return null;
  const atDesired = settle(desired);
  if (covers(remaining, atDesired)) return atDesired;
  let lo = 0;
  let hi = desired;
  let best: PreviewSettledAward | null = null;
  while (lo <= hi) {
    const mid = Math.floor((lo + hi) / 2);
    if (mid > 0) {
      const settled = settle(mid);
      if (settled.benefit > 0 && covers(remaining, settled)) {
        best = settled;
        lo = mid + 1;
        continue;
      }
    }
    hi = mid - 1;
  }
  return best;
}

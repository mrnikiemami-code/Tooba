/**
 * OWNER-LIMITS-FORM-FINAL — pure award settlement shared by the simulator's fire path and its
 * funder-capacity probe. Given a final benefit amount it produces the exact line allocations (scaled,
 * min-price-floored), the reconciled platform/seller/partner funding, and the per-seller/per-partner
 * share rows. It never invents money: every share comes from the engine's own largest-remainder split.
 */
import type { PreviewCartLine } from "./preview-model-cart.ts";
import { previewLineTotal } from "./preview-model-cart.ts";
import type { PreviewFundedAmounts } from "./preview-model-money.ts";
import { previewAllocate } from "./preview-model-money.ts";
import type { PreviewLineAllocation, PreviewReward, PreviewRewardOutcome } from "./preview-model-rewards.ts";
import { previewScaleAllocations } from "./preview-model-rewards.ts";
import type { PreviewPartnerShare } from "./preview-funding-model.ts";
import { previewAttributeSellerMinor, previewGiftRowsBlocking, previewGiftValueOf, previewGiftValuationRows, previewSplitPartnerMinor } from "./preview-funding-model.ts";

export type PreviewSettledAward = {
  allocations: PreviewLineAllocation[];
  funding: { platformMinor: number; sellerMinor: number; partnerMinor: number };
  sellerSplit: ReturnType<typeof previewAttributeSellerMinor> | null;
  partnerSplit: ReturnType<typeof previewSplitPartnerMinor> | null;
  benefit: number;
  floorApplied: boolean;
};

export function previewSettleAward(params: {
  benefit: number;
  allocations: PreviewLineAllocation[];
  affectsPayable: boolean;
  fundingSplit: PreviewFundedAmounts;
  partners: ReadonlyArray<PreviewPartnerShare>;
  lines: readonly PreviewCartLine[];
  lineDiscounts: ReadonlyMap<string, number>;
  minPriceFloorMinor: number | null;
}): PreviewSettledAward {
  let { benefit } = params;
  let allocations = params.allocations;
  let floorApplied = false;
  if (params.affectsPayable && allocations.length > 0) {
    const scaled = previewScaleAllocations(allocations, benefit);
    const floor = params.minPriceFloorMinor;
    allocations = scaled.map((allocation) => {
      const line = params.lines.find((item) => item.id === allocation.lineId);
      if (!line) return allocation;
      const allowed = Math.max(0, previewLineTotal(line) - Math.round((floor ?? 0) * line.quantity) - (params.lineDiscounts.get(line.id) ?? 0));
      if (allocation.amountMinor <= allowed) return allocation;
      floorApplied = true;
      return { lineId: allocation.lineId, amountMinor: allowed };
    });
    benefit = allocations.reduce((sum, item) => sum + item.amountMinor, 0);
  }
  const [platformMinor, sellerMinor, partnerMinor] = previewAllocate(benefit, [
    params.fundingSplit.platformMinor,
    params.fundingSplit.sellerMinor,
    params.fundingSplit.partnerMinor,
  ]);
  const funding = { platformMinor: platformMinor ?? 0, sellerMinor: sellerMinor ?? 0, partnerMinor: partnerMinor ?? 0 };
  const sellerSplit = allocations.length > 0
    ? previewAttributeSellerMinor(allocations, (lineId) => params.lines.find((line) => line.id === lineId)?.sellerPartyId ?? null, funding.sellerMinor)
    : null;
  const partnerSplit = params.partners.length > 0
    ? previewSplitPartnerMinor(funding.partnerMinor, params.partners)
    : null;
  return { allocations, funding, sellerSplit, partnerSplit, benefit, floorApplied };
}

/**
 * Apply a point cap AFTER the existing fixed/increment computation. Points never touch money, so this
 * returns only the resolved integer points (or a rejection detail). Capped at zero grants nothing.
 */
/**
 * Versioned gift budget gate: a whole gift object/pack is granted only when its complete authorized
 * funded cost fits the remaining budget. Incomplete valuation is not yet an enforceable monetary
 * obligation, so it keeps the existing pending-auth path (granted, zero cost) rather than blocking.
 */
export function previewGiftBudgetGate(
  reward: PreviewReward,
  outcome: PreviewRewardOutcome,
  remainingBudget: number | null,
): { status: "ok" | "blocked"; costMinor: number } {
  if (reward.kind !== "gift-line" || reward.design?.giftVersion !== 2) return { status: "ok", costMinor: 0 };
  const items = Array.isArray(reward.design.giftItems) ? reward.design.giftItems : [];
  if (items.length === 0 || remainingBudget === null) return { status: "ok", costMinor: 0 };
  const rows = previewGiftValuationRows(
    items.map((item) => ({ key: item.key, title: item.productTitle, supplierId: item.sellerId ?? null, quantity: item.quantity })),
    null,
    reward.design,
    { marketplaceEditable: false, currency: null },
  );
  if (previewGiftRowsBlocking(rows)) return { status: "ok", costMinor: 0 };
  let cost = 0;
  for (const row of rows) {
    const unit = previewGiftValueOf(reward.design, row.key) ?? row.amountMinor ?? 0;
    const mult = outcome.giftRepeatSets !== undefined && outcome.giftRepeatSets > 0 ? outcome.giftRepeatSets : 1;
    cost += unit * Math.max(1, Math.round(row.quantity * mult));
  }
  return cost > remainingBudget ? { status: "blocked", costMinor: cost } : { status: "ok", costMinor: cost };
}

/**
 * Apply a point cap AFTER the existing fixed/increment computation. Points never touch money, so this
 * returns only the resolved integer points (or a rejection detail). Capped at zero grants nothing.
 */
export function previewSettlePoints(
  points: number | null,
  pointCap: { unit: "money" | "count" | "points"; amount: number | null } | undefined,
  evidence: readonly string[],
): { points: number; notes: string[] } {
  const notes = [...evidence];
  if (points === null || points <= 0) return { points: 0, notes };
  let next = points;
  if (pointCap && pointCap.unit === "points" && pointCap.amount !== null && next > pointCap.amount) {
    next = pointCap.amount;
    notes.push("points-cap-applied");
  }
  return { points: next > 0 ? next : 0, notes };
}

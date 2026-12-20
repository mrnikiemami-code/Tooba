/**
 * OWNER-LIMITS-FORM-FINAL — pure award settlement shared by the simulator's fire path and its
 * funder-capacity probe. Given a final benefit amount it produces the exact line allocations (scaled,
 * min-price-floored), the reconciled platform/seller/partner funding, and the per-seller/per-partner
 * share rows. It never invents money: every share comes from the engine's own largest-remainder split.
 */
import type { PreviewCartLine } from "./preview-model-cart.ts";
import { previewLineTotal } from "./preview-model-cart.ts";
import type { PreviewFundedAmounts, PreviewFundingSplit } from "./preview-model-money.ts";
import { previewAllocate, previewSplitFunding } from "./preview-model-money.ts";
import type { PreviewLineAllocation, PreviewReward, PreviewRewardOutcome } from "./preview-model-rewards.ts";
import { previewScaleAllocations } from "./preview-model-rewards.ts";
import type { PreviewPartnerShare } from "./preview-funding-model.ts";
import { previewAttributeSellerMinor, previewGiftRowsBlocking, previewGiftValueOf, previewGiftValuationRows, previewGiftValuationVersionOf, previewSplitPartnerMinor } from "./preview-funding-model.ts";
import { giftSupplierFromOffer } from "./preview-model-participation.ts";

/**
 * Enough of the settlement's internal split for the funder gate to prove an upper bound on any
 * feasible benefit (funding ratio weights, named partners, attributed sellers, allocation count).
 */
export type PreviewSettlementModel = {
  fundingWeights: { platformMinor: number; sellerMinor: number; partnerMinor: number };
  partners: ReadonlyArray<PreviewPartnerShare>;
  sellers: readonly string[];
  unknownSeller: boolean;
  lineCount: number;
};

export type PreviewSettledAward = {
  allocations: PreviewLineAllocation[];
  funding: { platformMinor: number; sellerMinor: number; partnerMinor: number };
  sellerSplit: ReturnType<typeof previewAttributeSellerMinor> | null;
  partnerSplit: ReturnType<typeof previewSplitPartnerMinor> | null;
  benefit: number;
  floorApplied: boolean;
  model?: PreviewSettlementModel;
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
  const sellers = new Set<string>();
  let unknownSeller = false;
  for (const allocation of params.allocations) {
    if (!(allocation.amountMinor > 0)) continue;
    const sellerId = params.lines.find((line) => line.id === allocation.lineId)?.sellerPartyId ?? null;
    if (sellerId) sellers.add(sellerId);
    else unknownSeller = true;
  }
  const model: PreviewSettlementModel = {
    fundingWeights: {
      platformMinor: params.fundingSplit.platformMinor,
      sellerMinor: params.fundingSplit.sellerMinor,
      partnerMinor: params.fundingSplit.partnerMinor,
    },
    partners: params.partners,
    sellers: [...sellers],
    unknownSeller,
    lineCount: params.allocations.length,
  };
  return { allocations, funding, sellerSplit, partnerSplit, benefit, floorApplied, model };
}

/**
 * Authoritative monetary cost of awarded v2 gift items (offer amounts already scaled by repeat sets).
 * Unknown/invalid valuation is only tolerated in the preview-only path where no monetary budget or
 * provider cap exists; when a monetary valuation IS required (limited budget or funder caps), the
 * award fails closed instead of being treated as free.
 */
export type PreviewGiftCostRow = { key: string; title: string; sellerId: string | null; quantity: number; amountMinor: number };
export type PreviewGiftCostResult =
  | { status: "none" }
  | { status: "unvalued-preview" }
  | { status: "valued"; costMinor: number; rows: PreviewGiftCostRow[] }
  | { status: "blocked"; reason: "gift-valuation-required" | "gift-cost-invalid" };

export function previewGiftAwardCost(params: {
  reward: PreviewReward;
  outcome: PreviewRewardOutcome;
  split: PreviewFundingSplit | null;
  currency: string | null;
  valuationRequired: boolean;
}): PreviewGiftCostResult {
  const { reward, outcome, split, currency, valuationRequired } = params;
  const awarded: Array<{ key: string; title: string; sellerId: string | null; quantity: number }> = [];
  if (reward.kind === "gift-line" && reward.design?.giftVersion === 2) {
    if (outcome.giftItems && outcome.giftItems.length > 0) {
      for (const item of outcome.giftItems) {
        awarded.push({ key: item.key, title: item.productTitle, sellerId: item.sellerId ?? null, quantity: item.quantity });
      }
    } else if (outcome.giftChoice?.status === "awarded" && outcome.giftChoice.award) {
      const award = outcome.giftChoice.award;
      awarded.push({ key: award.key, title: award.productTitle, sellerId: award.sellerId ?? null, quantity: outcome.giftChoice.awardQuantity ?? award.quantity ?? 1 });
    }
  } else if ((reward.kind === "quantity-tier" || reward.kind === "spend-tier") && outcome.gifts && outcome.gifts.length > 0) {
    // Same reward can carry both a cash component and tier gifts: value the awarded gift part too.
    for (const gift of outcome.gifts) {
      awarded.push({
        key: `${gift.tierId}:${gift.offerId}`,
        title: gift.productTitle || gift.offerId,
        sellerId: giftSupplierFromOffer(gift.offerId),
        quantity: gift.qty,
      });
    }
  }
  if (awarded.length === 0) return { status: "none" };
  const rows = previewGiftValuationRows(
    awarded.map((row) => ({ key: row.key, title: row.title, supplierId: row.sellerId, quantity: row.quantity })),
    split,
    reward.design,
    { marketplaceEditable: false, currency },
  );
  if (previewGiftRowsBlocking(rows)) {
    return valuationRequired ? { status: "blocked", reason: "gift-valuation-required" } : { status: "unvalued-preview" };
  }
  const costRows: PreviewGiftCostRow[] = [];
  let costMinor = 0;
  for (let index = 0; index < awarded.length; index += 1) {
    const row = rows[index]!;
    const awardRow = awarded[index]!;
    let unit: number | null = null;
    if (previewGiftValuationVersionOf(reward.design) === 2) {
      const entry = reward.design?.giftValuations?.find((candidate) => candidate.key === row.key);
      unit = entry && entry.currency === currency ? previewGiftValueOf(reward.design, row.key) : null;
    } else {
      unit = row.amountMinor;
    }
    if (unit === null || !Number.isSafeInteger(unit) || unit <= 0 || !(row.quantity > 0) || !Number.isFinite(row.quantity)) {
      return valuationRequired ? { status: "blocked", reason: "gift-cost-invalid" } : { status: "unvalued-preview" };
    }
    const raw = unit * row.quantity;
    const amount = Math.round(raw);
    if (!Number.isFinite(raw) || !Number.isSafeInteger(amount) || amount <= 0 || Math.abs(raw - amount) > 1e-6) {
      return valuationRequired ? { status: "blocked", reason: "gift-cost-invalid" } : { status: "unvalued-preview" };
    }
    costMinor += amount;
    if (!Number.isSafeInteger(costMinor)) {
      return valuationRequired ? { status: "blocked", reason: "gift-cost-invalid" } : { status: "unvalued-preview" };
    }
    costRows.push({ key: row.key, title: awardRow.title, sellerId: awardRow.sellerId, quantity: row.quantity, amountMinor: amount });
  }
  return { status: "valued", costMinor, rows: costRows };
}

/** Settle an awarded gift cost through its actual provider split, seller and partner attribution. */
export type PreviewGiftObligation = {
  costMinor: number;
  funding: { platformMinor: number; sellerMinor: number; partnerMinor: number };
  sellerSplit: ReturnType<typeof previewAttributeSellerMinor> | null;
  partnerSplit: ReturnType<typeof previewSplitPartnerMinor> | null;
};

export function previewSettleGiftObligation(params: {
  costMinor: number;
  rows: ReadonlyArray<{ key: string; sellerId: string | null; amountMinor: number }>;
  fundingSplit: PreviewFundingSplit;
  partners: ReadonlyArray<PreviewPartnerShare>;
}): PreviewGiftObligation | null {
  const { costMinor, rows, fundingSplit, partners } = params;
  if (!Number.isSafeInteger(costMinor) || costMinor <= 0) return null;
  if (rows.reduce((sum, row) => sum + row.amountMinor, 0) !== costMinor) return null;
  const funding = previewSplitFunding(costMinor, fundingSplit);
  if (funding.platformMinor + funding.sellerMinor + funding.partnerMinor !== costMinor) return null;
  const pseudoLines = rows.map((row, index) => ({ lineId: `gift:${index}`, amountMinor: row.amountMinor }));
  const sellerSplit = previewAttributeSellerMinor(
    pseudoLines,
    (lineId) => {
      const index = Number(lineId.slice("gift:".length));
      return rows[index]?.sellerId ?? null;
    },
    funding.sellerMinor,
  );
  if (funding.sellerMinor > 0 && (!sellerSplit.reconciled || sellerSplit.lines.reduce((sum, row) => sum + row.amountMinor, 0) !== funding.sellerMinor)) {
    return null;
  }
  let partnerSplit: PreviewGiftObligation["partnerSplit"] = null;
  if (partners.length > 0) {
    const split = previewSplitPartnerMinor(funding.partnerMinor, partners);
    if (!split.reconciled) return null;
    partnerSplit = split;
  } else if (funding.partnerMinor > 0) {
    return null;
  }
  return { costMinor, funding, sellerSplit, partnerSplit };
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

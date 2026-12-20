/**
 * Exact per-party simulated money derived from a fired reward / simulation result. Pure projection
 * over the engine's already-reconciled funding; it never recomputes or guesses an unallocated share.
 */
import type { PreviewFiredReward, PreviewSimulationResult } from "./preview-model-simulation.ts";

/**
 * Platform/seller are single buckets; each named partner is itemized from `partnerAttribution`
 * (largest-remainder, already reconciled to the aggregate partner amount in the engine). A partner
 * bucket that cannot be itemized is reported via `reconciled=false` rather than silently merged, so
 * the UI can show "unavailable", never a guess.
 */
export type PreviewFiredFundingByParty = {
  benefitMinor: number;
  platformMinor: number;
  sellerMinor: number;
  partnerMinor: number;
  partners: Array<{ partnerId: string; amountMinor: number }>;
  reconciled: boolean;
};

export function previewFiredFundingByParty(reward: PreviewFiredReward): PreviewFiredFundingByParty {
  const partners = reward.partnerAttribution?.map((row) => ({ partnerId: row.partnerId, amountMinor: row.amountMinor })) ?? [];
  const namedSum = partners.reduce((sum, row) => sum + row.amountMinor, 0);
  const reconciled = reward.partnerFundingReconciled !== false && namedSum === reward.funding.partnerMinor;
  return {
    benefitMinor: reward.benefitMinor,
    platformMinor: reward.funding.platformMinor,
    sellerMinor: reward.funding.sellerMinor,
    partnerMinor: reward.funding.partnerMinor,
    partners,
    reconciled,
  };
}

/** Aggregate per-party money across every fired reward; the sum equals `funding.benefitMinor`. */
export function previewSimulatedFundingByParty(result: PreviewSimulationResult): PreviewFiredFundingByParty {
  const partners = new Map<string, number>();
  let platformMinor = 0;
  let sellerMinor = 0;
  let partnerMinor = 0;
  let reconciled = true;
  for (const reward of result.fired) {
    const row = previewFiredFundingByParty(reward);
    platformMinor += row.platformMinor;
    sellerMinor += row.sellerMinor;
    partnerMinor += row.partnerMinor;
    if (!row.reconciled) reconciled = false;
    for (const partner of row.partners) partners.set(partner.partnerId, (partners.get(partner.partnerId) ?? 0) + partner.amountMinor);
  }
  const rows = [...partners.entries()].map(([partnerId, amountMinor]) => ({ partnerId, amountMinor }));
  const namedSum = rows.reduce((sum, row) => sum + row.amountMinor, 0);
  return {
    benefitMinor: result.funding.benefitMinor,
    platformMinor,
    sellerMinor,
    partnerMinor,
    partners: rows,
    reconciled: reconciled && namedSum === partnerMinor,
  };
}

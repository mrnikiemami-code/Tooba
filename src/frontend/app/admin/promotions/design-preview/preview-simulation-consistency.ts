/**
 * OWNER-LIMITS-FORM-CLOSURE — financial invariants of a simulation result, kept in its own module
 * so the simulation engine stays under the file-size limit. Pure predicates; no behavior changes.
 */
import type { PreviewSimulationResult } from "./preview-simulation-types.ts";

/** بررسی ناوردای مالی نتیجهٔ شبیه‌سازی؛ در تست و نشانگر UI استفاده می‌شود. */
export function previewSimulationIsConsistent(result: PreviewSimulationResult): boolean {
  const lineSum = result.lineResults.reduce((sum, line) => sum + line.discountMinor, 0);
  if (lineSum !== result.order.lineDiscountMinor) return false;
  if (result.order.payableMinor < 0) return false;
  const fundingSum = result.funding.platformMinor + result.funding.sellerMinor + result.funding.partnerMinor;
  if (fundingSum !== result.funding.benefitMinor) return false;
  const firedBenefit = result.fired.reduce((sum, reward) => sum + reward.benefitMinor, 0);
  if (firedBenefit !== result.funding.benefitMinor) return false;
  if (result.order.shippingDiscountMinor < 0 || result.order.shippingDiscountMinor > result.order.shippingBaseMinor) return false;
  if (result.order.payableMinor !== result.order.subtotalMinor - result.order.lineDiscountMinor + result.order.shippingBaseMinor - result.order.shippingDiscountMinor) return false;
  if (result.fired.some((reward) => reward.payableBenefitMinor < 0 || reward.payableBenefitMinor > reward.benefitMinor)) return false;
  // Per-partner attribution must reconcile exactly to the aggregate partner amount on every reward.
  if (result.fired.some((reward) => {
    if (!reward.partnerAttribution) return false;
    const sum = reward.partnerAttribution.reduce((total, row) => total + row.amountMinor, 0);
    return sum !== reward.funding.partnerMinor || reward.partnerFundingReconciled === false;
  })) return false;
  // A versioned gift's separate monetary obligation must reconcile to its own provider split.
  if (result.fired.some((reward) => {
    if (reward.giftCostMinor === undefined) return false;
    if (reward.giftCostMinor < 0) return true;
    if (!reward.giftFunding) return reward.giftCostMinor !== 0;
    const gift = reward.giftFunding;
    if (gift.platformMinor + gift.sellerMinor + gift.partnerMinor !== reward.giftCostMinor) return true;
    if (reward.giftSellerAttribution && (
      reward.giftSellerFundingReconciled === false
      || reward.giftSellerAttribution.reduce((total, row) => total + row.amountMinor, 0) !== gift.sellerMinor
    )) return true;
    if (reward.giftPartnerAttribution && (
      reward.giftPartnerFundingReconciled === false
      || reward.giftPartnerAttribution.reduce((total, row) => total + row.amountMinor, 0) !== gift.partnerMinor
    )) return true;
    return false;
  })) return false;
  if (result.fired.some((reward) => reward.kind === "deferred-credit" && reward.payableBenefitMinor !== 0)) return false;
  if (result.fired.some((reward) => reward.kind === "loyalty-points" && reward.evidence.includes("loyalty-pending-program")
    && (reward.payableBenefitMinor !== 0 || reward.benefitMinor !== 0
      || reward.funding.platformMinor !== 0 || reward.funding.sellerMinor !== 0 || reward.funding.partnerMinor !== 0
      || reward.points === null || reward.points <= 0))) return false;
  return result.lineResults.every((line) => line.discountMinor <= line.subtotalMinor);
}

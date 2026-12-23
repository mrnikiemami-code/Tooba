/**
 * OWNER-LIMITS-FORM-FINAL — shared simulation result/rejection types.
 *
 * Extracted verbatim from preview-model-simulation.ts (same public names, re-exported there) so the
 * simulation engine stays a focused implementation module rather than an oversized one. No behavior here.
 */
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";
import type { PreviewFundedAmounts } from "./preview-model-money.ts";
import type { PreviewLineAllocation, PreviewRewardKind } from "./preview-model-rewards.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";

export type PreviewRejectionReason =
  | "not-active"
  | "outside-validity"
  | "condition-not-met"
  | "no-benefit"
  | "budget-exhausted"
  | "total-limit"
  | "customer-limit"
  | "exclusive-lost"
  | "best-of-lost"
  | "conflict-fail-closed"
  | "min-price-floor";

export type PreviewRejection = { campaignId: string; reason: PreviewRejectionReason; detail: string | null };

/** فهرست پایدار دلایل رد برای فیلتر/شمارش در UI؛ برچسب از i18n. */
export const PREVIEW_REJECTION_REASONS: readonly PreviewRejectionReason[] = [
  "not-active",
  "outside-validity",
  "condition-not-met",
  "no-benefit",
  "budget-exhausted",
  "total-limit",
  "customer-limit",
  "exclusive-lost",
  "best-of-lost",
  "conflict-fail-closed",
  "min-price-floor",
];

export type PreviewFiredReward = {
  campaignId: string;
  campaignVersion: number;
  rewardId: string;
  kind: PreviewRewardKind;
  benefitMinor: number;
  payableBenefitMinor: number;
  allocations: PreviewLineAllocation[];
  gifts?: import("./preview-tier-v2.ts").PreviewTierV2GiftAward[];
  giftItems?: import("./preview-model-rewards.ts").PreviewGiftAward[];
  giftChoice?: import("./preview-model-rewards.ts").PreviewGiftChoiceOutcome;
  giftRepeatSets?: number;
  /** Actual authorized monetary cost of awarded v2 gift items (kept separate from cash benefit/payable). */
  giftCostMinor?: number;
  giftFunding?: PreviewFundedAmounts;
  giftSellerAttribution?: Array<{ lineId: string; sellerId: string; amountMinor: number }>;
  giftSellerFundingReconciled?: boolean;
  giftPartnerAttribution?: Array<{ partnerId: string; bps: number; amountMinor: number }>;
  giftPartnerFundingReconciled?: boolean;
  funding: PreviewFundedAmounts;
  /** Per-partner share of the aggregate partner amount (largest-remainder, exact reconciliation). */
  partnerAttribution?: Array<{ partnerId: string; bps: number; amountMinor: number }>;
  /** False when the aggregate partner amount could not be split (invalid track); never silently dropped. */
  partnerFundingReconciled?: boolean;
  points: number | null;
  /** Versioned credit only: net eligible merchandise after final payable discounts. */
  creditBasisMinor?: number;
  /** Seller share attributed line by line to the actual selling party of each eligible line. */
  sellerAttribution?: Array<{ lineId: string; sellerId: string; amountMinor: number }>;
  /** False when the seller share could not be attributed per line (no authoritative line split). */
  sellerFundingReconciled?: boolean;
  evidence: string[];
};

export type PreviewCustomerPeriodFacts = Record<string, Partial<Record<"day" | "week" | "month", Record<string, number>>>>;

export type PreviewSimulationInput = {
  campaigns: readonly PreviewCampaign[];
  cart: PreviewCartFixture;
  couponCode: string | null;
  nowIso?: string;
  unknownFields?: readonly PreviewFactField[];
  /** Preview context for participation admission; defaults to marketplace (platform) semantics. */
  edition?: PreviewEdition;
  /** Actual period-keyed per-customer usage facts (campaign id → period → bucket → count). Missing = fail closed. */
  customerPeriodFacts?: PreviewCustomerPeriodFacts;
};

export type PreviewSimulationResult = {
  cartId: string;
  currency: string;
  lineResults: Array<{ lineId: string; subtotalMinor: number; discountMinor: number; payableMinor: number }>;
  order: {
    subtotalMinor: number;
    lineDiscountMinor: number;
    shippingBaseMinor: number;
    shippingDiscountMinor: number;
    payableMinor: number;
  };
  funding: PreviewFundedAmounts & { benefitMinor: number };
  fired: PreviewFiredReward[];
  rejected: PreviewRejection[];
  evidence: Array<{ campaignId: string; nodeId: string; field: PreviewFactField; matched: boolean }>;
  budgetRemainingMinor: number | null;
};

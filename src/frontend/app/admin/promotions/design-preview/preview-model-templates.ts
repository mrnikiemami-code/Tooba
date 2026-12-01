/**
 * TOOBA-PROMOTION-P0 — قالب‌های شروع کمپین.
 */
import type { PreviewLocalizedText } from "./preview-model-base.ts";
import type { PreviewCampaign, PreviewClaimPolicy, PreviewLimits, PreviewStackingPolicy } from "./preview-model-campaign.ts";
import { previewCloneCondition, previewCloneReward } from "./preview-model-campaign.ts";
import type { PreviewConditionNode } from "./preview-model-conditions.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { previewEmptyCustomerTarget } from "./preview-model-customers.ts";

/* ————————————————————— قالب‌های شروع ————————————————————— */

export type PreviewTemplateConfig = {
  condition: PreviewConditionNode;
  rewards: PreviewReward[];
  stacking: PreviewStackingPolicy;
  priority: number;
  exclusiveGroup: string | null;
  limits: PreviewLimits;
  claimPolicy: PreviewClaimPolicy;
  couponCode: string | null;
};

/** ساخت کمپین تازه از یک قالب؛ همهٔ شناسه‌ها پیشوند campaign تازه می‌گیرند. */
export function previewCampaignFromTemplate(
  id: string,
  names: PreviewLocalizedText,
  patternId: string,
  config: PreviewTemplateConfig,
): PreviewCampaign {
  return {
    id,
    version: 1,
    names: { ...names },
    patternId,
    status: "draft",
    validFrom: "2026-11-01T00:00:00Z",
    validTo: "2026-12-31T23:59:59Z",
    condition: previewCloneCondition(config.condition),
    rewards: config.rewards.map((reward) => previewCloneReward(reward)),
    stacking: config.stacking,
    priority: config.priority,
    exclusiveGroup: config.exclusiveGroup,
    limits: { ...config.limits },
    claimPolicy: config.claimPolicy,
    couponCode: config.couponCode,
    targetCustomers: previewEmptyCustomerTarget(),
  };
}

export function previewEmptyLimits(): PreviewLimits {
  return {
    totalRedemptionsCap: null,
    usedTotal: 0,
    perCustomerCap: null,
    usedByCustomer: 0,
    budgetMinor: null,
    consumedMinor: 0,
    minPriceFloorMinor: null,
  };
}

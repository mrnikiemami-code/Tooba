/**
 * TOOBA-S11-A — وضعیت کامل‌بودن مزایا و شمارش هدیهٔ پله‌ای برای پیش‌نمایش طراحی.
 * مقدار «کالاهای اهدایی» هرگز در محرک شمرده نمی‌شود؛ ورودی این توابع فقط مقدار خرید است.
 */
import type { PreviewReward } from "./preview-model-rewards.ts";
import { previewGiftMode } from "./preview-model-rewards.ts";
import { previewFundingIsValid } from "./preview-model-money.ts";
import type { PreviewTierBenefit, PreviewTierRow } from "./preview-model-tiers.ts";
import { previewRepeatMultiplier, previewTierBenefits, previewTierForQuantity, previewTierOverlaps } from "./preview-model-tiers.ts";
import { previewGiftIsV2 } from "./preview-gift-candidates.ts";

export type PreviewBenefitIssueCode =
  | "no-benefits" | "choice-empty" | "choice-count" | "pack-empty" | "tier-overlap"
  | "tier-empty" | "bundle-offers" | "funding-invalid";

export function previewBenefitIssues(rewards: readonly PreviewReward[]): PreviewBenefitIssueCode[] {
  const issues = new Set<PreviewBenefitIssueCode>();
  const relevant = rewards.filter((reward) => reward.kind !== "referral");
  if (relevant.length === 0) issues.add("no-benefits");
  for (const reward of relevant) {
    if (!previewFundingIsValid(reward.funding)) issues.add("funding-invalid");
    if (reward.kind === "gift-line" && !previewGiftIsV2(reward.design)) {
      const mode = previewGiftMode(reward);
      if (mode === "pack" && (reward.components ?? []).filter((item) => item.offerId && item.quantity > 0).length === 0) issues.add("pack-empty");
      if (mode === "choice") {
        const choices = (reward.choices ?? []).filter(Boolean);
        const choose = reward.chooseCount ?? 1;
        if (choices.length === 0) issues.add("choice-empty");
        else if (!Number.isInteger(choose) || choose < 1 || choose > choices.length) issues.add("choice-count");
      }
    }
    if (reward.kind === "bundle-price" && reward.bundleOfferIds.filter(Boolean).length === 0) issues.add("bundle-offers");
    if (reward.kind === "quantity-tier" || reward.kind === "spend-tier") {
      const basis = reward.kind === "quantity-tier" ? "quantity" : "subtotal";
      if (reward.tiers.some((tier) => previewTierBenefits(tier).length === 0)) issues.add("tier-empty");
      if (reward.tiers.some((tier, index) => reward.tiers.slice(index + 1).some((other) => previewTierOverlaps(tier, other, basis))))
        issues.add("tier-overlap");
    }
  }
  return [...issues];
}

export type PreviewTierGiftOutcome = {
  matchedTierId: string | null;
  gifts: Array<{ offerId: string; quantity: number }>;
  giftCount: number;
};

function giftBenefits(tier: PreviewTierRow): PreviewTierBenefit[] {
  return previewTierBenefits(tier).filter((benefit) => benefit.kind === "gift-pack" || benefit.kind === "gift-choice");
}

/** هدیه‌های پلهٔ منطبق برای مقدار خرید؛ مقدار هدیه‌شده در ورودی نیست و در محرک شمرده نمی‌شود. */
export function previewTierGiftOutcome(tiers: readonly PreviewTierRow[], purchasedQuantity: number): PreviewTierGiftOutcome {
  const tier = previewTierForQuantity(tiers, purchasedQuantity);
  if (!tier) return { matchedTierId: null, gifts: [], giftCount: 0 };
  const gifts = giftBenefits(tier).map((benefit) => ({
    offerId: benefit.choices?.[0] ?? benefit.giftOfferId ?? "",
    quantity: Math.max(0, Math.round(benefit.giftQty ?? 0)),
  }));
  return { matchedTierId: tier.id, gifts, giftCount: gifts.reduce((sum, gift) => sum + gift.quantity, 0) };
}

/** «هر N واحد خرید» → کف تقسیم با سقف صریح؛ هرگز صفر یا منفی نمی‌شود مگر مقدار کمتر از N باشد. */
export function previewEveryUnitsGift(purchasedQuantity: number, every: number, cap: number | null): number {
  return previewRepeatMultiplier(every, cap, Math.max(0, purchasedQuantity));
}

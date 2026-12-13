/** TOOBA-S11-A BENEFITS-V2 — catalog mapping, neutral drafts, validation and safe cloning. */
import { previewCloneReward } from "./preview-model-campaign.ts";
import { PREVIEW_SHARED_BUNDLE, previewBenefitDesignIssues, previewBundleNormalTotal, previewUnitPriceRows } from "./preview-model-final-preview.ts";
import type { PreviewBenefitDesignIssue } from "./preview-model-final-preview.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewTierRow } from "./preview-model-tiers.ts";
import { previewTierBenefits, previewTierOverlaps } from "./preview-model-tiers.ts";
import type { PreviewFundingPlan } from "./preview-model-final-preview.ts";

export type PreviewBenefitUiType =
  | "percentage" | "fixed" | "set-price" | "tiered"
  | "gift-product" | "gift-bundle" | "gift-choice"
  | "shipping" | "cashback" | "loyalty";

export const PREVIEW_BENEFIT_CATALOG: readonly { type: PreviewBenefitUiType; group: "price" | "gifts" | "other" }[] = [
  { type: "percentage", group: "price" },
  { type: "fixed", group: "price" },
  { type: "set-price", group: "price" },
  { type: "tiered", group: "price" },
  { type: "gift-product", group: "gifts" },
  { type: "gift-bundle", group: "gifts" },
  { type: "gift-choice", group: "gifts" },
  { type: "shipping", group: "other" },
  { type: "cashback", group: "other" },
  { type: "loyalty", group: "other" },
];

/** Legacy kinds stay explicitly recognizable, never relabeled as a catalog type. */
export function previewBenefitUiType(reward: PreviewReward): PreviewBenefitUiType | "legacy" {
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
      return "percentage";
    case "line-fixed":
    case "cart-fixed":
      return "fixed";
    case "line-target-price":
    case "bundle-price":
      return "set-price";
    case "quantity-tier":
    case "spend-tier":
      return "tiered";
    case "gift-line":
      if (reward.giftMode === "pack") return "gift-bundle";
      if (reward.giftMode === "choice") return "gift-choice";
      return "gift-product";
    case "shipping":
      return "shipping";
    case "deferred-credit":
      return "cashback";
    case "loyalty-points":
      return "loyalty";
    case "nth-item":
    case "referral":
      return "legacy";
  }
}

const target = (matchedAvailable: boolean) => matchedAvailable
  ? { selector: { kind: "matched" as const, conditionRef: "campaign" as const }, mode: "matched" as const }
  : { selector: { kind: "all" as const }, mode: "cart" as const };

/** Neutral tier: explicit lower bound, open upper bound; no fabricated rate. */
export function previewNewTierBenefitRow(id: string, basis: "quantity" | "amount"): PreviewTierRow {
  return {
    id,
    minQuantity: basis === "quantity" ? 0 : null,
    maxQuantity: null,
    minSubtotalMinor: basis === "amount" ? 0 : null,
    maxSubtotalMinor: null,
    includeMax: false,
    includeMin: true,
    benefits: [{ kind: "percentage", percentageBps: 0, amountMinor: null, giftOfferId: null, giftQty: null }],
    repeatEvery: null,
    repeatCap: null,
    percentageBps: 0,
    fixedAmountMinor: null,
  };
}

/** New benefits start empty/neutral: no sample Offers, rates, methods or choices. */
export function previewNewBenefitDraft(type: PreviewBenefitUiType, id: string, matchedAvailable: boolean): PreviewReward {
  const fundingPlan: PreviewReward["funding"] = { platformBps: 10000, sellerBps: 0, partnerBps: 0 };
  const baseTarget = target(matchedAvailable);
  switch (type) {
    case "percentage":
      return { kind: "line-percentage", id, funding: fundingPlan, percentageBps: 0, capMinor: null, target: { kind: "all" }, design: { targetMode: baseTarget.mode } };
    case "fixed":
      return { kind: "line-fixed", id, funding: fundingPlan, amountMinor: 0, capMinor: null, target: { kind: "all" }, design: { targetMode: baseTarget.mode, amountBasis: "total" } };
    case "set-price":
      return { kind: "line-target-price", id, funding: fundingPlan, priceMinor: 0, target: { kind: "offer", ids: [] }, design: { targetMode: "selected", offerPrices: [] } };
    case "tiered":
      return { kind: "quantity-tier", id, funding: fundingPlan, target: { kind: "all" }, tiers: [previewNewTierBenefitRow(`${id}-t1`, "quantity")], mode: "all-units", repeatEvery: null, repeatCap: null };
    case "gift-product":
      return { kind: "gift-line", id, funding: fundingPlan, giftMode: "different", triggerQty: 1, giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0, inventoryPolicy: "reserve", target: { kind: "all" } };
    case "gift-bundle":
      return { kind: "gift-line", id, funding: fundingPlan, giftMode: "pack", triggerQty: 1, giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0, inventoryPolicy: "reserve", target: { kind: "all" }, design: { giftBundleId: "" } };
    case "gift-choice":
      return { kind: "gift-line", id, funding: fundingPlan, giftMode: "choice", triggerQty: 1, giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0, inventoryPolicy: "reserve", target: { kind: "all" }, chooseCount: 1, design: { choiceOptions: [] } };
    case "shipping":
      return { kind: "shipping", id, funding: fundingPlan, mode: "free", percentageBps: null, amountMinor: null, targetMethods: [], design: { methodMode: "all" } };
    case "cashback":
      return { kind: "deferred-credit", id, funding: fundingPlan, mode: "percentage", amountMinor: null, percentageBps: 0, destination: "wallet", design: { targetMode: baseTarget.mode } };
    case "loyalty":
      return { kind: "loyalty-points", id, funding: fundingPlan, mode: "fixed", multiplier: 1, fixedPoints: 0, design: { pointsPerIncrement: 10, incrementMinor: 100000 } };
  }
}

export type PreviewBenefitIssueCode =
  | "target-incomplete" | "rate-zero" | "amount-zero" | "price-increase" | "price-no-offers"
  | "bundle-incomplete" | "gift-product-missing" | "gift-bundle-missing" | "choice-invalid"
  | "shipping-methods" | "shipping-amount" | "cashback-zero" | "loyalty-zero"
  | "tier-empty" | "tier-bounds" | "tier-overlap" | "tier-benefit-empty" | "repeat-invalid";

const targetComplete = (reward: PreviewReward): boolean => {
  const design = (reward as { design?: { targetMode?: string } }).design;
  if (design?.targetMode === "matched") return true; // gated by matchedAvailable at the editor
  if (design?.targetMode === "cart") return true;
  if (design?.targetMode === "selected" && reward.design?.targetSelectionPreview) return reward.design.targetSelectionPreview.selectedCount > 0;
  if (!("target" in reward)) return design?.targetMode !== "selected";
  const selector = reward.target as { kind: string; ids?: string[] };
  if (selector.kind === "all") return design?.targetMode !== "selected";
  if (selector.kind === "condition") return design?.targetMode !== "selected";
  return Array.isArray(selector.ids) && selector.ids.length > 0;
};

/** Pending/future execution warnings are not blocking; only incomplete/invalid inputs are. */
export function previewBenefitBlockingDesignIssues(reward: PreviewReward): PreviewBenefitDesignIssue[] {
  return previewBenefitDesignIssues(reward).filter((issue) => issue !== "abnormal-price-pending");
}

export function previewBenefitBlockingIssues(reward: PreviewReward): PreviewBenefitIssueCode[] {
  const issues = new Set<PreviewBenefitIssueCode>();
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
      if (!(reward.percentageBps > 0)) issues.add("rate-zero");
      if (!targetComplete(reward)) issues.add("target-incomplete");
      break;
    case "line-fixed":
    case "cart-fixed":
      if (!Number.isSafeInteger(reward.amountMinor) || reward.amountMinor <= 0) issues.add("amount-zero");
      if (!targetComplete(reward)) issues.add("target-incomplete");
      if (reward.design?.repeatEnabled === true) {
        const step = reward.design.repeatStep;
        if (reward.design.amountBasis === "per-unit" || typeof step !== "number" || !Number.isSafeInteger(step) || step <= 0) issues.add("repeat-invalid");
      }
      break;
    case "line-target-price": {
      const rows = previewUnitPriceRows(reward);
      if (rows.length === 0 || rows.length > 200 || rows.some(row => !Number.isSafeInteger(row.specialMinor) || (row.specialMinor ?? 0) <= 0)) issues.add("price-no-offers");
      if (reward.target.kind !== "offer" || reward.target.ids.length !== rows.length || new Set(rows.map(row => row.offerId)).size !== rows.length || rows.some(row => reward.target.kind !== "offer" || !reward.target.ids.includes(row.offerId))) issues.add("target-incomplete");
      if (rows.some(row => row.currentMinor <= 0 || (row.specialMinor ?? 0) > row.currentMinor)) issues.add("price-increase");
      break;
    }
    case "bundle-price": {
      const bundle = PREVIEW_SHARED_BUNDLE;
      const expected = bundle.components.map(item => item.offerId);
      const ids = reward.bundleOfferIds;
      const choose = reward.completeness === "choose-n";
      const count = reward.chooseCount ?? 0;
      const valid = reward.design?.bundleId === bundle.id && ids.length === expected.length && new Set(ids).size === ids.length && expected.every(id => ids.includes(id)) && (!choose || (Number.isSafeInteger(count) && count >= 1 && count <= expected.length));
      if (!valid || !Number.isSafeInteger(reward.priceMinor) || reward.priceMinor <= 0) issues.add("bundle-incomplete");
      const minimum = choose ? bundle.components.map(item => item.quantity * item.unitPriceMinor).sort((a,b)=>a-b).slice(0,count).reduce((a,b)=>a+b,0) : previewBundleNormalTotal(bundle);
      if (valid && reward.priceMinor > minimum) issues.add("price-increase");
      break;
    }
    case "quantity-tier":
    case "spend-tier": {
      if (reward.tiers.length === 0) { issues.add("tier-empty"); break; }
      const basis = reward.kind === "quantity-tier" ? "quantity" : "subtotal";
      let invalid = false;
      let overlap = false;
      let empty = false;
      for (const tier of reward.tiers) {
        const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
        const to = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
        if (from === null) invalid = true;
        if (to !== null && from !== null && to <= from) invalid = true;
        if (to === null && !(tier.repeatEvery && tier.repeatEvery > 0)) invalid = true;
        const effective = previewTierBenefits(tier);
        if (!effective.some((benefit) =>
          benefit.kind === "percentage" ? (benefit.percentageBps ?? 0) > 0
            : benefit.kind === "fixed" ? (benefit.amountMinor ?? 0) > 0
              : Boolean(benefit.giftOfferId) && (benefit.giftQty ?? 0) > 0)) empty = true;
      }
      for (let i = 0; i < reward.tiers.length; i += 1) {
        for (let j = i + 1; j < reward.tiers.length; j += 1) {
          if (previewTierOverlaps(reward.tiers[i]!, reward.tiers[j]!, basis)) overlap = true;
        }
      }
      if (invalid) issues.add("tier-bounds");
      if (overlap) issues.add("tier-overlap");
      if (empty) issues.add("tier-benefit-empty");
      if (!(reward.repeatEvery === null || reward.repeatEvery === undefined || reward.repeatEvery > 0)) issues.add("tier-bounds");
      break;
    }
    case "gift-line":
      if (reward.design?.choiceOptions?.length || reward.giftMode === "choice") {
        const options = reward.design?.choiceOptions ?? [];
        const choose = reward.chooseCount ?? 1;
        const dup = new Set(options.map((option) => `${option.bundleId ?? ""}|${option.offerId}|${option.variantId}`));
        if (options.length === 0 || choose < 1 || choose > options.length || dup.size !== options.length || options.some((option) => option.quantity < 1))
          issues.add("choice-invalid");
      } else if (reward.giftMode === "pack") {
        if (!reward.design?.giftBundleId) issues.add("gift-bundle-missing");
      } else if (!reward.giftVariantId) {
        issues.add("gift-product-missing");
      }
      break;
    case "shipping":
      if (reward.mode === "percentage" && !((reward.percentageBps ?? 0) > 0)) issues.add("shipping-amount");
      if (reward.mode === "fixed" && !((reward.amountMinor ?? 0) > 0)) issues.add("shipping-amount");
      if ((reward.design?.methodMode ?? "all") === "selected" && reward.targetMethods.length === 0) issues.add("shipping-methods");
      break;
    case "deferred-credit":
      if (reward.mode === "percentage" ? !((reward.percentageBps ?? 0) > 0) : !((reward.amountMinor ?? 0) > 0)) issues.add("cashback-zero");
      if (!targetComplete(reward)) issues.add("target-incomplete");
      break;
    case "loyalty-points":
      if (reward.mode === "fixed" ? reward.fixedPoints <= 0 : !((reward.design?.pointsPerIncrement ?? 0) > 0 && (reward.design?.incrementMinor ?? 0) > 0)) issues.add("loyalty-zero");
      break;
    case "nth-item":
    case "referral":
      break;
  }
  return [...issues];
}

/** Independent clones for duplication: new IDs per benefit and a remap old→new for funding overrides. */
export function previewCloneBenefitsForCampaign(rewards: readonly PreviewReward[], campaignId: string): { rewards: PreviewReward[]; idMap: Record<string, string> } {
  const idMap: Record<string, string> = {};
  const cloned = rewards.map((reward, index) => {
    const id = `${campaignId}-b${index + 1}`;
    idMap[reward.id] = id;
    return { ...structuredClone(previewCloneReward(reward)), id };
  });
  return { rewards: cloned, idMap };
}

export function previewRemapBenefitFunding(
  overrides: Record<string, PreviewFundingPlan> | undefined,
  idMap: Record<string, string>,
): Record<string, PreviewFundingPlan> | undefined {
  if (!overrides) return undefined;
  const next: Record<string, PreviewFundingPlan> = {};
  for (const [oldId, plan] of Object.entries(overrides)) {
    const newId = idMap[oldId];
    if (newId) next[newId] = structuredClone(plan);
  }
  return Object.keys(next).length ? next : undefined;
}

/** Deleting a benefit removes only its own funding override. */
export function previewRemoveBenefit(
  rewards: readonly PreviewReward[],
  overrides: Record<string, PreviewFundingPlan> | undefined,
  rewardId: string,
): { rewards: PreviewReward[]; benefitFunding: Record<string, PreviewFundingPlan> | undefined } {
  const nextRewards = rewards.filter((reward) => reward.id !== rewardId);
  if (!overrides || !(rewardId in overrides)) return { rewards: nextRewards, benefitFunding: overrides };
  const benefitFunding = { ...overrides };
  delete benefitFunding[rewardId];
  return { rewards: nextRewards, benefitFunding: Object.keys(benefitFunding).length ? benefitFunding : undefined };
}

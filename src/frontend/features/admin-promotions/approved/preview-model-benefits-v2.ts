/** TOOBA-S11-A BENEFITS-V2 — catalog mapping, neutral drafts, validation and safe cloning. */
import { previewCloneReward } from "./preview-model-campaign.ts";
import { previewBenefitDesignIssues } from "./preview-model-final-preview.ts";
import type { PreviewBenefitDesignIssue } from "./preview-model-final-preview.ts";
import { scopedPriceRestored } from "./preview-scoped-price-model.ts";
import { previewBundleApplicableNormal, previewBundleDefinition, previewBundleSupported } from "./preview-model-set-price.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewTierRow } from "./preview-model-tiers.ts";
import { previewTierBenefits, previewTierOverlaps } from "./preview-model-tiers.ts";
import type { PreviewFundingPlan } from "./preview-model-final-preview.ts";
import { PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS, previewCombinationQuantityValid, previewFixedLegacyAggregate } from "./preview-fixed-combination.ts";
import { PREVIEW_TIER_V2_VERSION, previewNewTierV2, previewTierIsV2, previewTierLegacyUnsupported, previewTierV2Issues } from "./preview-tier-v2.ts";
import type { PreviewTierV2QuantitySupport } from "./preview-tier-v2.ts";
import { PREVIEW_GIFT_ITEMS_VERSION, previewGiftIsV2, previewGiftV2Issues } from "./preview-gift-candidates.ts";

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
      return { kind: "line-target-price", id, funding: fundingPlan, priceMinor: 0, target: { kind: "offer", ids: [] }, design: { targetMode: "selected", offerSelection: null, specialPriceQtyCap: null } };
    case "tiered":
      return { kind: "quantity-tier", id, funding: fundingPlan, target: { kind: "all" }, tiers: [previewNewTierV2(`${id}-t1`)], mode: "all-units", repeatEvery: null, repeatCap: null, design: { tierVersion: PREVIEW_TIER_V2_VERSION } };
    case "gift-product":
      return {
        kind: "gift-line", id, funding: fundingPlan, giftMode: "different", triggerQty: 1,
        giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0, inventoryPolicy: "reserve", target: { kind: "all" },
        design: { giftVersion: PREVIEW_GIFT_ITEMS_VERSION, giftItems: [] },
      };
    case "gift-bundle":
      return { kind: "gift-line", id, funding: fundingPlan, giftMode: "pack", triggerQty: 1, giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0, inventoryPolicy: "reserve", target: { kind: "all" }, design: { giftBundleId: "" } };
    case "gift-choice":
      return {
        kind: "gift-line", id, funding: fundingPlan, giftMode: "choice", triggerQty: 1,
        giftVariantId: "", giftQty: 1, giftUnitPriceMinor: 0, inventoryPolicy: "reserve", target: { kind: "all" },
        chooseCount: 1, design: { giftVersion: PREVIEW_GIFT_ITEMS_VERSION, giftItems: [] },
      };
    case "shipping":
      return { kind: "shipping", id, funding: fundingPlan, mode: "free", percentageBps: null, amountMinor: null, targetMethods: [], design: { methodMode: "all" } };
    case "cashback":
      return { kind: "deferred-credit", id, funding: fundingPlan, mode: "percentage", amountMinor: null, percentageBps: 0, destination: "wallet", design: { targetMode: baseTarget.mode, creditVersion: 2, creditCapMinor: null, creditExpiryDays: 30 } };
    case "loyalty":
      return { kind: "loyalty-points", id, funding: fundingPlan, mode: "fixed", multiplier: 1, fixedPoints: 0, design: { loyaltyVersion: 2, pointsPerIncrement: 0, incrementMinor: 0 } };
  }
}

export type PreviewBenefitIssueCode =
  | "target-incomplete" | "rate-zero" | "amount-zero" | "price-increase" | "price-no-offers"
  | "bundle-incomplete" | "gift-product-missing" | "gift-bundle-missing" | "choice-invalid"
  | "shipping-methods" | "shipping-amount" | "cashback-zero" | "cashback-policy-invalid" | "loyalty-zero"
  | "tier-empty" | "tier-bounds" | "tier-overlap" | "tier-benefit-empty" | "tier-benefit-invalid" | "repeat-invalid" | "tier-quantity-pending"
  | "price-row-mismatch" | "price-current-missing" | "price-currency" | "price-campaign-currency"
  | "price-seller-scope" | "price-exceeds-current" | "price-cap-invalid" | "repeat-legacy-repair"
  | "gift-items-empty" | "gift-items-limit" | "gift-items-invalid" | "gift-quantity-invalid" | "gift-authorization-invalid" | "gift-repeat-invalid" | "gift-choice-invalid"
  | "bundle-catalog-invalid" | "bundle-currency" | "bundle-campaign-currency" | "bundle-seller-scope" | "bundle-price-exceeds-normal" | "selection-missing";

export type PreviewBenefitValidationContext = { currency?: string; sellerId?: string | null; /** Item-identifying scope lives in the rule Items scope (new rules model). */ scopeManaged?: boolean; quantitySupport?: PreviewTierV2QuantitySupport; giftContractAvailable?: boolean };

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

export function previewBenefitBlockingIssues(reward: PreviewReward, context: PreviewBenefitValidationContext = {}): PreviewBenefitIssueCode[] {
  const issues = new Set<PreviewBenefitIssueCode>();
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
      if (!(reward.percentageBps > 0)) issues.add("rate-zero");
      if (!context.scopeManaged && !targetComplete(reward)) issues.add("target-incomplete");
      break;
    case "line-fixed":
    case "cart-fixed":
      if (!Number.isSafeInteger(reward.amountMinor) || reward.amountMinor <= 0) issues.add("amount-zero");
      if (!context.scopeManaged && !targetComplete(reward)) issues.add("target-incomplete");
      if (reward.design?.fixedMode === "combination") {
        const rows = reward.design.combinationQuantities;
        if (!rows || rows.length < 1 || rows.length > PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS) issues.add("repeat-invalid");
        else {
          const seen = new Set<string>();
          for (const row of rows) {
            if (!row || !row.productId || seen.has(row.productId) || !previewCombinationQuantityValid(row.quantity)) { issues.add("repeat-invalid"); break; }
            seen.add(row.productId);
          }
        }
        if (reward.design.repeatEnabled === true || reward.design.repeatStep != null) issues.add("repeat-invalid");
        if (reward.design.repeatCap != null && (!Number.isSafeInteger(reward.design.repeatCap) || reward.design.repeatCap <= 0)) issues.add("repeat-invalid");
      } else if (previewFixedLegacyAggregate(reward.design)) {
        // Historical aggregate repeat settings are preserved read-only and require explicit repair.
        issues.add("repeat-legacy-repair");
      } else if (reward.design?.fixedMode !== undefined && reward.design.repeatEnabled === true) {
        issues.add("repeat-invalid");
      }
      break;
    case "line-target-price": {
      const rows = reward.design?.offerPrices ?? [];
      if (reward.design?.scopedPriceScopeKey || reward.design?.scopedPriceMode === "items") {
        const restored = scopedPriceRestored(reward);
        const bundles = reward.design.bundlePrices ?? [];
        const ids = reward.target.kind === "offer" ? reward.target.ids : [];
        if (rows.length + bundles.length < 1 || rows.length + bundles.length > 60 || ids.length !== rows.length || new Set(ids).size !== ids.length || new Set(rows.map(r => r.offerId)).size !== rows.length || rows.some(r => !ids.includes(r.offerId)) || new Set(bundles.map(r => r.bundleId + "@" + r.version)).size !== bundles.length) issues.add("price-row-mismatch");
        for (const row of [...rows, ...bundles]) {
          if (!Number.isSafeInteger(row.priceMinor) || row.priceMinor <= 0) issues.add("price-no-offers");
          if ((!restored || row.currentMinor !== undefined) && (!Number.isSafeInteger(row.currentMinor) || (row.currentMinor ?? 0) <= 0)) issues.add("price-current-missing");
          if (row.currentMinor !== undefined && row.priceMinor >= row.currentMinor) issues.add("price-exceeds-current");
          if (context.currency !== undefined && (!context.currency || row.currency !== context.currency)) issues.add("price-currency");
          if (context.sellerId && (!restored || row.sellerId !== undefined) && row.sellerId !== context.sellerId) issues.add("price-seller-scope");
        }
        if (reward.design.specialPriceQtyCap != null && (!Number.isSafeInteger(reward.design.specialPriceQtyCap) || reward.design.specialPriceQtyCap <= 0)) issues.add("price-cap-invalid");
        break;
      }
      if (rows.length === 0) {
        // Canonical common-price authoring: one special price + server-owned selection set reference.
        if (!Number.isSafeInteger(reward.priceMinor) || reward.priceMinor <= 0) issues.add("price-no-offers");
        if (context.scopeManaged) {
          // In the rule Items scope model the server-owned selection reference lives on the rule scope.
          if (reward.design?.specialPriceQtyCap !== undefined && reward.design.specialPriceQtyCap !== null
              && (!Number.isSafeInteger(reward.design.specialPriceQtyCap) || reward.design.specialPriceQtyCap <= 0)) issues.add("price-cap-invalid");
          break;
        }
        const selection = reward.design?.offerSelection;
        if (!selection || !selection.selectionSetId || !Number.isSafeInteger(selection.memberCount) || selection.memberCount <= 0) issues.add("selection-missing");
        else if (context.currency !== undefined) {
          if (!context.currency) issues.add("price-campaign-currency");
          else if (selection.currency !== context.currency) issues.add("price-currency");
        }
        if (reward.design?.specialPriceQtyCap !== undefined && reward.design.specialPriceQtyCap !== null
            && (!Number.isSafeInteger(reward.design.specialPriceQtyCap) || reward.design.specialPriceQtyCap <= 0)) issues.add("price-cap-invalid");
        break;
      }
      // Historical per-offer configuration: preserved and validated unchanged (never silently migrated).
      if (rows.length > 200) issues.add("price-row-mismatch");
      const ids = reward.target.kind === "offer" ? reward.target.ids : [];
      if (reward.target.kind !== "offer" || ids.length !== rows.length || new Set(ids).size !== ids.length || new Set(rows.map(row => row.offerId)).size !== rows.length || rows.some(row => !ids.includes(row.offerId))) issues.add("price-row-mismatch");
      if (rows.some(row => !Number.isSafeInteger(row.priceMinor) || row.priceMinor <= 0)) issues.add("price-no-offers");
      if (rows.some(row => !Number.isSafeInteger(row.currentMinor) || (row.currentMinor ?? 0) <= 0)) issues.add("price-current-missing");
      if (rows.some(row => (row.currentMinor ?? 0) > 0 && row.priceMinor > (row.currentMinor ?? 0))) issues.add("price-exceeds-current");
      if (context.currency !== undefined) {
        if (!context.currency) issues.add("price-campaign-currency");
        else if (rows.some(row => !row.currency || row.currency !== context.currency)) issues.add("price-currency");
      }
      if (context.sellerId && rows.some(row => row.sellerId !== context.sellerId)) issues.add("price-seller-scope");
      if (reward.design?.specialPriceQtyCap !== undefined && reward.design.specialPriceQtyCap !== null
          && (!Number.isSafeInteger(reward.design.specialPriceQtyCap) || reward.design.specialPriceQtyCap <= 0)) issues.add("price-cap-invalid");
      break;
    }
    case "bundle-price": {
      const bundle = previewBundleDefinition(reward.design?.bundleId);
      if (!bundle || !previewBundleSupported(bundle)) { issues.add("bundle-catalog-invalid"); break; }
      if (!Number.isSafeInteger(reward.priceMinor) || reward.priceMinor <= 0) issues.add("bundle-incomplete");
      const applicable = previewBundleApplicableNormal(bundle);
      if (applicable === null) issues.add("bundle-catalog-invalid");
      else if (Number.isSafeInteger(reward.priceMinor) && reward.priceMinor > applicable) issues.add("bundle-price-exceeds-normal");
      if (context.currency !== undefined) {
        if (!context.currency) issues.add("bundle-campaign-currency");
        else if (bundle.currency !== context.currency) issues.add("bundle-currency");
      }
      if (context.sellerId && bundle.sellerPartyId !== context.sellerId) issues.add("bundle-seller-scope");
      if (reward.design?.specialPriceQtyCap !== undefined && reward.design.specialPriceQtyCap !== null
          && (!Number.isSafeInteger(reward.design.specialPriceQtyCap) || reward.design.specialPriceQtyCap <= 0)) issues.add("price-cap-invalid");
      break;
    }
    case "quantity-tier":
    case "spend-tier": {
      if (previewTierIsV2(reward)) {
        for (const issue of previewTierV2Issues(reward, context.giftContractAvailable === true, context.quantitySupport)) {
          if (issue === "tier-v2-empty") issues.add("tier-empty");
          else if (issue === "tier-v2-quantity-pending" || issue === "tier-v2-quantity-unavailable") issues.add("tier-quantity-pending");
          else if (issue === "tier-v2-quantity-precision") issues.add("tier-bounds");
          else if (issue === "tier-v2-bounds") issues.add("tier-bounds");
          else if (issue === "tier-v2-overlap") issues.add("tier-overlap");
          else if (issue === "tier-v2-benefit-empty") issues.add("tier-benefit-empty");
          else if (issue === "tier-v2-repeat-unsupported") issues.add("repeat-invalid");
          else issues.add("tier-benefit-invalid");
        }
        break;
      }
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
      if (previewGiftIsV2(reward.design)) {
        const giftIssues = previewGiftV2Issues({
          giftMode: reward.giftMode ?? "different",
          items: reward.design?.giftItems,
          chooseCount: reward.chooseCount,
          repeatEnabled: reward.design?.repeatEnabled,
          repeatStep: reward.design?.repeatStep,
          repeatCap: reward.design?.repeatCap,
          fixtureAllowed: false,
        });
        for (const issue of giftIssues) {
          if (issue.code === "gift-items-empty") issues.add("gift-items-empty");
          else if (issue.code === "gift-items-limit") issues.add("gift-items-limit");
          else if (issue.code === "gift-item-quantity-invalid" || issue.code === "gift-quantity-metadata-unsupported" || issue.code === "gift-choice-quantity-not-one") issues.add("gift-quantity-invalid");
          else if (issue.code === "gift-item-unauthorized" || issue.code === "gift-item-pending" || issue.code === "gift-fixture-not-allowed") issues.add("gift-authorization-invalid");
          else if (issue.code === "gift-repeat-step-invalid" || issue.code === "gift-repeat-cap-invalid") issues.add("gift-repeat-invalid");
          else if (issue.code === "gift-choice-repeat-not-allowed" || issue.code === "gift-choice-count-invalid" || issue.code === "gift-invalid-mode") issues.add("gift-choice-invalid");
          else issues.add("gift-items-invalid");
        }
        break;
      }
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
      if (reward.mode === "percentage" && (!Number.isSafeInteger(reward.percentageBps) || (reward.percentageBps ?? 0) <= 0 || (reward.percentageBps ?? 0) > 10000)) issues.add("shipping-amount");
      if (reward.mode === "fixed" && (!Number.isFinite(reward.amountMinor) || (reward.amountMinor ?? 0) <= 0)) issues.add("shipping-amount");
      if ((reward.design?.methodMode ?? "all") === "selected" && reward.targetMethods.length === 0) issues.add("shipping-methods");
      break;
    case "deferred-credit":
      if (reward.mode === "percentage" ? (!Number.isSafeInteger(reward.percentageBps) || (reward.percentageBps ?? 0) <= 0 || (reward.percentageBps ?? 0) > 10000) : (!Number.isSafeInteger(reward.amountMinor) || (reward.amountMinor ?? 0) <= 0)) issues.add("cashback-zero");
      if (reward.design?.creditVersion === 2) {
        const days = reward.design.creditExpiryDays;
        const cap = reward.design.creditCapMinor;
        const badDays = days !== null && (typeof days !== "number" || !Number.isSafeInteger(days) || days <= 0);
        const badCap = cap != null && (typeof cap !== "number" || !Number.isSafeInteger(cap) || cap <= 0);
        const capOutsidePercentage = reward.mode !== "percentage" && cap != null;
        if (badDays || badCap || capOutsidePercentage || reward.destination !== "wallet" || reward.design.repeatEnabled) issues.add("cashback-policy-invalid");
      }
      if (!context.scopeManaged && !targetComplete(reward)) issues.add("target-incomplete");
      break;
    case "loyalty-points":
      if (reward.design?.loyaltyVersion === 2) {
        const positiveInteger = (value: unknown) => typeof value === "number" && Number.isSafeInteger(value) && value > 0;
        if (reward.mode === "fixed" ? !positiveInteger(reward.fixedPoints) : !positiveInteger(reward.design.pointsPerIncrement) || !positiveInteger(reward.design.incrementMinor)) issues.add("loyalty-zero");
        if (reward.design.repeatEnabled) issues.add("loyalty-zero");
      } else if (reward.mode === "fixed" ? reward.fixedPoints <= 0 : !((reward.design?.pointsPerIncrement ?? 0) > 0 && (reward.design?.incrementMinor ?? 0) > 0)) issues.add("loyalty-zero");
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
    const copy = { ...structuredClone(previewCloneReward(reward)), id };
    if (copy.kind === "line-target-price" && copy.design?.offerPrices)
      copy.design = { ...copy.design, scopedPriceBinding: undefined, offerPrices: copy.design.offerPrices.map(row => ({ ...row, targetId: undefined })) };
    return copy;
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

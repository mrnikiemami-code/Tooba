/**
 * TOOBA-S11-A FINAL UI PREVIEW — pure preview-only models for the approved design:
 * benefit targets, price bases, shared catalog bundle, gifts, funding allocations and limits.
 * No production calculation, persistence, reservation or financial effect.
 */
import { scopedPriceRestored } from "./preview-scoped-price-model.ts";
import { previewAllocate } from "./preview-model-money.ts";
import type { PreviewReward, PreviewRewardDesign } from "./preview-model-rewards.ts";
import { PREVIEW_OFFERS } from "./catalog.ts";

export type PreviewEdition = "single-store" | "marketplace-platform" | "marketplace-seller";

export function previewEditionOf(owner: { kind: "single-store" | "marketplace-seller" | "marketplace-admin" }): PreviewEdition {
  if (owner.kind === "single-store") return "single-store";
  return owner.kind === "marketplace-seller" ? "marketplace-seller" : "marketplace-platform";
}

/* ————————————————————— shared catalog bundle (fixture) ————————————————————— */

export type PreviewBundleFixture = {
  id: string;
  version: number;
  sellerPartyId: string;
  labels: Record<string, string>;
  components: Array<{ offerId: string; variantId: string; quantity: number; unit: "piece" | "kg"; unitPriceMinor: number }>;
};

/** One shared, versioned bundle used by normal sale, SetPrice and GiftBundle (fixture only). */
export const PREVIEW_SHARED_BUNDLE: PreviewBundleFixture = {
  id: "bundle-combo-shared-1",
  version: 3,
  sellerPartyId: "seller-1",
  labels: { "lang-fa": "بستهٔ مراقبت روزانه", "lang-en": "Daily Care Bundle" },
  components: [
    { offerId: "offer-1", variantId: "variant-1", quantity: 1, unit: "piece", unitPriceMinor: 100_000 },
    { offerId: "offer-3", variantId: "variant-2", quantity: 2, unit: "piece", unitPriceMinor: 50_000 },
    { offerId: "offer-5", variantId: "variant-3", quantity: 1, unit: "piece", unitPriceMinor: 80_000 },
  ],
};

export function previewBundleNormalTotal(bundle: PreviewBundleFixture): number {
  return bundle.components.reduce((sum, item) => sum + item.quantity * item.unitPriceMinor, 0);
}

export type PreviewBundleState = {
  normalTotalMinor: number;
  specialTotalMinor: number;
  savingMinor: number;
  complete: boolean;
  extraItemMinor: number;
  componentCount: number;
  version: number;
};

/** Fixed or choose-N bundle state against a simple sample cart (OfferId + quantity). */
export function previewBundleState(
  bundle: PreviewBundleFixture,
  mode: "fixed" | "choose-n",
  chosenOfferIds: readonly string[],
  cart: ReadonlyArray<{ offerId: string; quantity: number; unitPriceMinor: number }>,
  specialTotalMinor: number,
): PreviewBundleState {
  const wanted = mode === "fixed" ? bundle.components.map((item) => item.offerId) : [...new Set(chosenOfferIds)];
  const complete = wanted.length > 0 && wanted.every((offerId) => {
    const component = bundle.components.find((item) => item.offerId === offerId);
    const line = cart.find((item) => item.offerId === offerId);
    return Boolean(component && line && line.quantity >= component.quantity);
  });
  const normalTotalMinor = previewBundleNormalTotal(bundle);
  const extraItemMinor = cart
    .filter((line) => !wanted.includes(line.offerId))
    .reduce((sum, line) => sum + line.quantity * line.unitPriceMinor, 0);
  return {
    normalTotalMinor,
    specialTotalMinor,
    savingMinor: complete ? Math.max(0, normalTotalMinor - specialTotalMinor) : 0,
    complete,
    extraItemMinor,
    componentCount: bundle.components.length,
    version: bundle.version,
  };
}

/* ————————————————————— targets, bases and repetition ————————————————————— */

export type PreviewTargetMode = "matched" | "cart" | "selected";
export type PreviewRewardTargetMode = PreviewTargetMode;

export function previewRewardTargetMode(reward: PreviewReward): PreviewTargetMode {
  return reward.design?.targetMode ?? (reward.kind === "cart-fixed" || reward.kind === "cart-percentage" ? "cart" : "selected");
}

/** The matched-items target is enabled only when this rule has an item-selecting condition. */
export function previewCanUseMatchedTarget(ruleSelectsItems: boolean): boolean {
  return ruleSelectsItems;
}

export function previewFixedBasis(reward: PreviewReward): "per-unit" | "total" {
  return reward.design?.amountBasis ?? "total";
}

export function previewRewardRepeatable(reward: PreviewReward): boolean {
  switch (reward.kind) {
    case "line-fixed":
    case "cart-fixed":
    case "bundle-price":
    case "gift-line":
      return true;
    case "loyalty-points":
      return reward.design?.loyaltyVersion !== 2;
    case "deferred-credit":
      return reward.design?.creditVersion !== 2 && reward.mode === "amount";
    default:
      return false;
  }
}

export function previewLegacySameGift(reward: PreviewReward): boolean {
  return reward.kind === "gift-line" && (reward.giftMode === "same");
}

export function previewFixedExample(basis: "per-unit" | "total"): { quantity: number; amountMinor: number; totalMinor: number } {
  const quantity = 10 + 5;
  const amountMinor = 20_000;
  return { quantity, amountMinor, totalMinor: basis === "per-unit" ? quantity * amountMinor : amountMinor };
}

/* ————————————————————— unit special price ————————————————————— */

export type PreviewUnitPriceRow = { offerId: string; currentMinor: number; specialMinor: number | null };

export function previewUnitPriceRows(reward: PreviewReward): PreviewUnitPriceRow[] {
  // Current price must come from the Offer read snapshot; never fabricate it from catalog fixtures.
  return (reward.design?.offerPrices ?? []).map((row) => ({ offerId: row.offerId, currentMinor: row.currentMinor ?? 0, specialMinor: row.priceMinor }));
}

export function previewUnitPriceStatus(row: PreviewUnitPriceRow): { reductionBps: number; increase: boolean } {
  if (row.specialMinor === null || row.currentMinor <= 0 || row.specialMinor >= row.currentMinor)
    return { reductionBps: 0, increase: row.specialMinor !== null && row.specialMinor > row.currentMinor };
  return { reductionBps: Math.round(((row.currentMinor - row.specialMinor) / row.currentMinor) * 10_000), increase: false };
}

/* ————————————————————— gift choice ————————————————————— */

export type PreviewGiftOption = { id: string; offerId: string; variantId: string; bundleId: string | null; quantity: number; available: boolean };

export function previewGiftChoiceIssues(options: readonly PreviewGiftOption[], chooseCount: number): string[] {
  const issues: string[] = [];
  if (options.length === 0) issues.push("choice-empty");
  if (!Number.isInteger(chooseCount) || chooseCount < 1 || chooseCount > options.length) issues.push("choice-count");
  const distinct = new Set(options.map((option) => option.bundleId ? "bundle:" + option.bundleId : "variant:" + option.variantId));
  if (distinct.size !== options.length) issues.push("choice-duplicate-variant");
  if (options.some((option) => option.quantity < 1)) issues.push("choice-quantity");
  return issues;
}

/* ————————————————————— funding plan ————————————————————— */

export type PreviewFundingPartyType = "platform" | "seller" | "partner";
export type PreviewAgreementStatus = "approved" | "pending" | "missing" | "expired" | "not-required";
export type PreviewFundingAllocation = {
  id: string;
  partyType: PreviewFundingPartyType;
  partyId: string | null;
  shareBps: number;
  agreement: PreviewAgreementStatus;
};
export type PreviewFundingPlan = {
  mode: "platform" | "seller" | "partner" | "shared";
  allocations: PreviewFundingAllocation[];
};
export type PreviewFundingIssue =
  | "funding-total" | "funding-negative" | "funding-duplicate" | "funding-zero"
  | "funding-agreement" | "funding-identity";

// Explicitly sample-only partner references for design-preview authoring/simulation. Stable,
// nonproduction ids; never a real Party row or settlement contract. A commercial partner is a
// pre-established relationship maintained outside a campaign, so these samples carry only a
// registered active/inactive eligibility flag — no per-campaign approval, expiry or pending cycle.
// Alpha/Beta/Gamma/Delta/Epsilon are active registered samples; Zeta is inactive and proves that an
// ineligible identity is filtered from new selection. `agreement` is retained only for the legacy v1
// plan path (previewFundingPlanFor) and is never consulted for new v2 authoring.
export const PREVIEW_PARTNERS = [
  { id: "partner-alpha", labels: { "lang-fa": "شریک آلفا", "lang-en": "Partner Alpha", "lang-ru": "Партнёр Альфа" }, agreement: "approved" as PreviewAgreementStatus, active: true },
  { id: "partner-beta", labels: { "lang-fa": "شریک بتا", "lang-en": "Partner Beta", "lang-ru": "Партнёр Бета" }, agreement: "approved" as PreviewAgreementStatus, active: true },
  { id: "partner-gamma", labels: { "lang-fa": "شریک گاما", "lang-en": "Partner Gamma", "lang-ru": "Партнёр Гамма" }, agreement: "approved" as PreviewAgreementStatus, active: true },
  { id: "partner-delta", labels: { "lang-fa": "شریک دلتا", "lang-en": "Partner Delta", "lang-ru": "Партнёр Дельта" }, agreement: "approved" as PreviewAgreementStatus, active: true },
  { id: "partner-epsilon", labels: { "lang-fa": "شریک اپسیلون", "lang-en": "Partner Epsilon", "lang-ru": "Партнёр Эпсилон" }, agreement: "approved" as PreviewAgreementStatus, active: true },
  { id: "partner-zeta", labels: { "lang-fa": "شریک زتا", "lang-en": "Partner Zeta", "lang-ru": "Партнёр Зета" }, agreement: "not-required" as PreviewAgreementStatus, active: false },
];

export function previewFundingPlanFor(mode: "platform" | "seller" | "partner" | "shared", edition: PreviewEdition, partnerId: string | null = null): PreviewFundingPlan {
  const platform = edition === "single-store" ? "store" : "platform";
  if (mode === "shared") {
    if (edition === "single-store") {
      return {
        mode, allocations: [
          { id: "a-store", partyType: "platform", partyId: "store", shareBps: 2500, agreement: "not-required" },
          { id: "a-partner", partyType: "partner", partyId: PREVIEW_PARTNERS[0]!.id, shareBps: 7500, agreement: "approved" },
        ],
      };
    }
    return {
      mode, allocations: [
        { id: "a-platform", partyType: "platform", partyId: platform, shareBps: 2500, agreement: "not-required" },
        { id: "a-seller", partyType: "seller", partyId: "seller-1", shareBps: 7500, agreement: edition === "marketplace-seller" ? "approved" : "pending" },
      ],
    };
  }
  return {
    mode,
    allocations: [{
      id: "a-1",
      partyType: mode,
      partyId: mode === "partner" ? partnerId ?? PREVIEW_PARTNERS[0]!.id : mode === "seller" ? "seller-1" : platform,
      shareBps: 10_000,
      agreement: mode === "partner" ? "approved" : "not-required",
    }],
  };
}

export function previewFundingPlanIssues(plan: PreviewFundingPlan, edition: PreviewEdition): { totalBps: number; issues: PreviewFundingIssue[] } {
  const issues = new Set<PreviewFundingIssue>();
  const totalBps = plan.allocations.reduce((sum, row) => sum + row.shareBps, 0);
  if (totalBps !== 10_000) issues.add("funding-total");
  if (plan.allocations.some((row) => row.shareBps < 0 || !Number.isFinite(row.shareBps))) issues.add("funding-negative");
  if (totalBps === 0 || plan.allocations.every((row) => row.shareBps === 0)) issues.add("funding-zero");
  const identities = plan.allocations.map((row) => row.partyType + ":" + (row.partyId ?? ""));
  if (new Set(identities).size !== identities.length) issues.add("funding-duplicate");
  for (const row of plan.allocations) {
    if (row.shareBps <= 0) continue;
    if (!row.partyId) { issues.add("funding-identity"); continue; }
    if (row.partyType === "partner" && row.agreement !== "approved") issues.add("funding-agreement");
    if (row.partyType === "seller" && edition === "single-store") issues.add("funding-identity");
  }
  return { totalBps, issues: [...issues] };
}

export function previewFundingSplitByPlan(plan: PreviewFundingPlan, costMinor: number): Array<{ id: string; amountMinor: number }> {
  const parts = previewAllocate(costMinor, plan.allocations.map((row) => row.shareBps));
  return plan.allocations.map((row, index) => ({ id: row.id, amountMinor: parts[index] ?? 0 }));
}

export function previewFundingExampleCosts(): { discount: number; cappedDiscount: number; giftCompensation: number } {
  return { discount: 200_000, cappedDiscount: 120_000, giftCompensation: 60_000 };
}

/** Inheritance: a benefit override wins; otherwise the campaign default applies. */
export function previewResolveFundingPlan(defaultPlan: PreviewFundingPlan, overrides: Readonly<Record<string, PreviewFundingPlan>>, benefitId: string): PreviewFundingPlan {
  return overrides[benefitId] ?? defaultPlan;
}

/* ————————————————————— limits ————————————————————— */

export type PreviewFinalLimits = {
  budgetMode: "limited" | "unlimited";
  budgetMinor: number | null;
  budgetPeriod: "campaign" | "month" | "day";
  reservedMinor: number;
  consumedMinor: number;
  releasedMinor: number;
  asOf: string;
  totalCap: number | null;
  perCustomerCap: number | null;
  perCustomerPeriod: "order" | "day" | "month" | "campaign";
  benefitAmountCapMinor: number | null;
  rewardQtyCap: number | null;
  behavior: "reject" | "partial";
  sellerLimits: Array<{ id: string; target: string; cap: number | null; period: string }>;
};

/**
 * Empty legacy-shaped seed: no fake amounts, counters, as-of date or seller rows. New authoring uses
 * the v2 model; this stays only as a compatibility default for legacy readers.
 */
export function previewDefaultFinalLimits(): PreviewFinalLimits {
  return {
    budgetMode: "unlimited", budgetMinor: null, budgetPeriod: "campaign",
    reservedMinor: 0, consumedMinor: 0, releasedMinor: 0, asOf: "",
    totalCap: null, perCustomerCap: null, perCustomerPeriod: "campaign",
    benefitAmountCapMinor: null, rewardQtyCap: null, behavior: "reject",
    sellerLimits: [],
  };
}

export type PreviewLimitIssue = "budget-empty" | "budget-invalid" | "budget-negative" | "cap-negative" | "cap-invalid" | "behavior-pending";

export function previewFinalLimitIssues(limits: PreviewFinalLimits): PreviewLimitIssue[] {
  const issues = new Set<PreviewLimitIssue>();
  if (limits.budgetMode === "limited" && limits.budgetMinor === null) issues.add("budget-empty");
  if (limits.budgetMode === "limited" && limits.budgetMinor !== null && limits.budgetMinor < 0) issues.add("budget-negative");
  if (limits.perCustomerCap !== null && (!Number.isInteger(limits.perCustomerCap) || limits.perCustomerCap < 0)) issues.add("cap-invalid");
  if (limits.behavior === "partial") issues.add("behavior-pending");
  return [...issues];
}

export function previewBudgetAvailable(limits: PreviewFinalLimits): number | null {
  if (limits.budgetMode !== "limited" || limits.budgetMinor === null) return null;
  return Math.max(0, limits.budgetMinor - limits.reservedMinor - limits.consumedMinor);
}

export type PreviewLimitExcessCase = { id: string; titleKey: string; detailKey: string; outcome: "reject" | "partial" | "pending" };

export const PREVIEW_LIMIT_EXCESS_CASES: readonly PreviewLimitExcessCase[] = [
  { id: "lx-discount", titleKey: "limitsExceededDiscount", detailKey: "limitsReject", outcome: "reject" },
  { id: "lx-gift", titleKey: "limitsExceededGift", detailKey: "limitsReject", outcome: "reject" },
  { id: "lx-bundle", titleKey: "limitsExceededBundle", detailKey: "limitsReject", outcome: "reject" },
  { id: "lx-budget", titleKey: "limitsExceededBudget", detailKey: "limitsReject", outcome: "reject" },
  { id: "lx-customer", titleKey: "limitsExceededCustomer", detailKey: "limitsPartial", outcome: "pending" },
];

/* ————————————————————— benefit design validation (list) ————————————————————— */

export type PreviewBenefitDesignIssue = "legacy-same-gift" | "target-incomplete" | "price-increase" | "gift-choice" | "bundle-incomplete" | "abnormal-price-pending";

export function previewBenefitDesignIssues(reward: PreviewReward, completeForDisplay = true): PreviewBenefitDesignIssue[] {
  const issues = new Set<PreviewBenefitDesignIssue>();
  const unifiedGift = reward.kind === "gift-line" && reward.design?.giftVersion === 2;
  if (!unifiedGift && previewLegacySameGift(reward)) issues.add("legacy-same-gift");
  if ((reward.kind === "line-percentage" || reward.kind === "line-fixed" || reward.kind === "deferred-credit") &&
      previewRewardTargetMode(reward) === "selected" && !reward.design?.targetSelectionPreview && "target" in reward && (reward.target.kind === "all" || (reward.target as { ids?: string[] }).ids?.length === 0))
    issues.add("target-incomplete");
  if (reward.kind === "line-target-price" && [...(reward.design?.offerPrices ?? []), ...(reward.design?.bundlePrices ?? [])].some((row) =>
      (!scopedPriceRestored(reward) || row.currentMinor !== undefined) && row.priceMinor > (row.currentMinor ?? 0)))
    issues.add("price-increase");
  if (!unifiedGift && reward.kind === "gift-line" && (reward.giftMode === "choice" || (reward.design?.choiceOptions?.length ?? 0) > 0)
      && previewGiftChoiceIssues(reward.design?.choiceOptions ?? [], reward.chooseCount ?? 1).length > 0) issues.add("gift-choice");
  if (reward.kind === "bundle-price" && !reward.design?.bundleId) issues.add("bundle-incomplete");
  if (reward.kind === "line-target-price") issues.add("abnormal-price-pending");
  if (!completeForDisplay) issues.add("target-incomplete");
  return [...issues];
}

export function previewDesignOf(reward: PreviewReward): PreviewRewardDesign {
  return reward.design ?? {};
}

/** Matched-items target is only meaningful when the same rule has an item-selecting condition. */
const PREVIEW_ITEM_FACT_FIELDS = new Set(["offerId", "variantId", "categoryId", "brandId"]);
const PREVIEW_ITEM_CONDITION_TYPES = new Set(["offer", "variant", "category", "brand", "qualifyingQuantity"]);

export function previewRuleSelectsItems(node: import("./preview-model-conditions.ts").PreviewConditionNode): boolean {
  if (node.kind === "predicate") {
    if (node.ownerCondition) return PREVIEW_ITEM_CONDITION_TYPES.has(node.ownerCondition.type);
    return PREVIEW_ITEM_FACT_FIELDS.has(node.field);
  }
  return node.children.some(previewRuleSelectsItems);
}

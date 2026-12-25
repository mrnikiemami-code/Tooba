/**
 * Reverse mapping: server-owned Promotion contract snapshot back to the owner-approved preview
 * authoring fields. Pure mapping only.
 */
import type {
  CampaignContractBenefitInput,
  CampaignContractDocument,
  CampaignContractFundingPlanInput,
  CampaignContractGiftRowInput,
  CampaignContractSnapshot,
} from "../api/campaign-contract-api.ts";
import type { PreviewClaimPolicy, PreviewLimits } from "../approved/preview-model-campaign.ts";
import type { PreviewLocalizedText } from "../approved/preview-model-base.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";
import type { PreviewGiftItem } from "../approved/preview-gift-candidates-base.ts";
import { previewGiftBundleKey, previewGiftOfferKey, type PreviewGiftBundleComponent } from "../approved/preview-gift-candidates-base.ts";
import type { PreviewTierBenefit, PreviewTierRow } from "../approved/preview-model-tiers.ts";
import type { PreviewFundingAllocationV2, PreviewFundingMode, PreviewFundingPlanV2, PreviewFundingPartyType } from "../approved/preview-funding-model.ts";
import { PREVIEW_FUNDING_MODES, previewFundingSplitOfPlan } from "../approved/preview-funding-model.ts";
import type { PreviewFundingSplit } from "../approved/preview-model-money.ts";
import type { PreviewCapUnit, PreviewFunderLimit, PreviewLimitsV2, PreviewTierCapSet } from "../approved/preview-limits-model.ts";
import { previewDefaultLimitsV2, previewTierBenefitKey } from "../approved/preview-limits-model.ts";
import { normalizeGuid, type ContractMapperIssue } from "./preview-contract-core.ts";

export type ContractReverseOptions = {
  ownerSellerId?: string | null;
  offerLabelOf?: (offerId: string) => string;
  variantLabelOf?: (offerId: string) => string | null;
  offerQuantityOf?: (offerId: string) => { precision: number; step: number | null } | null;
  offerSellerOf?: (offerId: string) => { sellerId: string; sellerName: string } | null;
  bundleLabelOf?: (bundleId: string, revision?: number) => string;
  bundleSellerOf?: (bundleId: string, revision?: number) => { sellerId: string; sellerName: string } | null;
  bundleComponentsOf?: (bundleId: string, revision: number) => PreviewGiftBundleComponent[] | null;
  productLabelOf?: (productId: string) => string;
};

export type ReverseContractResult = {
  names: PreviewLocalizedText;
  description: string | undefined;
  currencyCode: string;
  ownerSellerId: string | null;
  validFrom: string;
  validTo: string;
  rewards: PreviewReward[];
  limits: PreviewLimits;
  combinableWithCampaigns: boolean;
  fundingPlanV2: PreviewFundingPlanV2;
  benefitFundingV2: Record<string, PreviewFundingPlanV2>;
  limitsV2: PreviewLimitsV2;
  claimPolicy: PreviewClaimPolicy;
  couponCode: string | null;
  participationDeadline: string | null;
  issues: ContractMapperIssue[];
};

export function reverseFundingPlan(plan: CampaignContractFundingPlanInput, ownerSellerId: string | null): PreviewFundingPlanV2 | null {
  if (!(PREVIEW_FUNDING_MODES as readonly string[]).includes(plan.mode)) return null;
  const mode = plan.mode as PreviewFundingMode;
  const allocations: PreviewFundingAllocationV2[] = plan.allocations.map(row => {
    const partyType: PreviewFundingPartyType = row.partyType === "seller" || row.partyType === "partner" ? row.partyType : "platform";
    const partyId = partyType === "partner" ? row.partyId : partyType === "seller" ? ownerSellerId ?? "seller" : "platform";
    const shareBps = row.shareBps ?? (mode === "shared" ? null : 10000);
    return {
      id: row.allocationId,
      partyType,
      partyId,
      shareBps,
      shareRaw: shareBps === null ? null : String(shareBps / 100),
    };
  });
  return { version: 2, mode, allocations };
}

const reverseCapUnit = (unit: string): PreviewCapUnit => (unit === "count" ? "count" : unit === "points" ? "points" : "money");

function reverseMoneyCap(benefit: CampaignContractBenefitInput): number | null {
  const cap = benefit.caps.find(entry => entry.unit === "money");
  return cap ? cap.capAmount : null;
}

function reverseTierRow(basis: "quantity" | "spend", tier: CampaignContractDocument["benefits"][number]["tiers"][number], issues: ContractMapperIssue[]): PreviewTierRow {
  const benefits: PreviewTierBenefit[] = [];
  for (const component of tier.components) {
    if (component.componentKind === "percentage") {
      benefits.push({
        kind: "percentage", percentageBps: component.percentageBps ?? 0, amountMinor: null, giftOfferId: null, giftQty: null,
      });
    } else {
      benefits.push({
        kind: "fixed", percentageBps: null, amountMinor: component.amountMinor ?? 0, giftOfferId: null, giftQty: null,
      });
    }
  }
  for (const gift of tier.gifts) {
    if (gift.rowKind === "offer" && gift.offerId) {
      benefits.push({
        kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: gift.offerId, giftQty: gift.quantity,
        giftRowId: gift.rowId,
      });
    } else {
      issues.push({ code: "tier.bundle-gift-unsupported", detail: gift.rowId });
    }
  }
  return {
    id: tier.tierId,
    minQuantity: basis === "quantity" ? tier.quantityFrom : null,
    maxQuantity: basis === "quantity" ? tier.quantityTo : null,
    minSubtotalMinor: basis === "spend" ? tier.spendFromMinor : null,
    maxSubtotalMinor: basis === "spend" ? tier.spendToMinor : null,
    includeMax: true,
    includeMin: true,
    benefits,
    percentageBps: null,
    fixedAmountMinor: null,
  };
}

function reverseGiftItem(
  row: CampaignContractGiftRowInput,
  options: ContractReverseOptions,
): PreviewGiftItem | null {
  if (row.rowKind === "offer" && row.offerId) {
    const offerId = row.offerId;
    const meta = options.offerSellerOf?.(offerId) ?? null;
    const quantity = options.offerQuantityOf?.(offerId) ?? null;
    return {
      kind: "offer",
      key: previewGiftOfferKey(offerId),
      rowId: row.rowId,
      offerId,
      productTitle: options.offerLabelOf?.(offerId) ?? offerId,
      variantLabel: options.variantLabelOf?.(offerId) ?? "",
      sellerId: meta?.sellerId ?? "",
      sellerName: meta?.sellerName ?? "",
      quantity: row.quantity,
      ...(options.offerQuantityOf ? { quantityPrecision: quantity?.precision ?? null, quantityStep: quantity?.step ?? null, quantityMetadataPending: quantity === null } : {}),
      capability: "gift-only",
      authorization: "authorized",
    };
  }
  if (row.rowKind === "bundle" && row.bundleId && row.bundleRevision) {
    const bundleId = row.bundleId;
    const revision = row.bundleRevision;
    const meta = options.bundleSellerOf?.(bundleId, revision) ?? null;
    // The persisted reference Offer is the owner's explicit choice and is preserved verbatim on
    // every round trip; it is never re-derived from bundle components.
    return {
      kind: "bundle",
      key: previewGiftBundleKey(bundleId, revision),
      rowId: row.rowId,
      bundleId,
      bundleRevision: revision,
      referenceOfferId: normalizeGuid(row.offerId),
      components: options.bundleComponentsOf?.(bundleId, revision) ?? [],
      productTitle: options.bundleLabelOf?.(bundleId, revision) ?? bundleId,
      sellerId: meta?.sellerId ?? "",
      sellerName: meta?.sellerName ?? "",
      quantity: row.quantity,
      capability: "gift-only",
      authorization: "authorized",
    };
  }
  return null;
}

function reverseReward(
  benefit: CampaignContractBenefitInput,
  split: PreviewFundingSplit,
  options: ContractReverseOptions,
  issues: ContractMapperIssue[],
): PreviewReward | null {
  const id = benefit.benefitId;
  const funding = { ...split };
  const targetAll = { kind: "all" as const };
  if (benefit.form === "tiered") {
    if (benefit.family !== null) {
      issues.push({ code: "benefit.tiered-family-unexpected", detail: id });
    }
    const basis: "quantity" | "spend" = benefit.tierBasis === "spend" ? "spend" : "quantity";
    const tiers = benefit.tiers.map(tier => reverseTierRow(basis, tier, issues));
    const mode = benefit.tierMode === "cumulative" ? "marginal" as const : "all-units" as const;
    const design = { tierVersion: 2, quantityPrecision: benefit.quantityPrecision ?? 0 };
    if (basis === "quantity") {
      return { kind: "quantity-tier", id, funding, tiers, target: targetAll, mode, design };
    }
    return { kind: "spend-tier", id, funding, tiers, mode, design };
  }
  if (benefit.form !== "single") {
    issues.push({ code: "benefit.form-unsupported", detail: id });
    return null;
  }
  switch (benefit.family) {
    case "percentage_off": {
      return {
        kind: "line-percentage", id, funding,
        percentageBps: benefit.percentageBps ?? 0,
        capMinor: reverseMoneyCap(benefit),
        target: targetAll,
      };
    }
    case "fixed_amount_off": {
      const design = benefit.fixedMode === "repeating_combination"
        ? {
            fixedMode: "combination" as const,
            combinationQuantities: benefit.combinationItems.map(item => ({
              productId: item.productId,
              productName: options.productLabelOf?.(item.productId) ?? item.productId,
              quantity: item.requiredQuantity,
            })),
          }
        : benefit.fixedMode === "per_unit"
          ? { fixedMode: "per-unit" as const, amountBasis: "per-unit" as const }
          : { fixedMode: "once" as const, amountBasis: "total" as const };
      return {
        kind: "line-fixed", id, funding,
        amountMinor: benefit.amountMinor ?? 0,
        capMinor: reverseMoneyCap(benefit),
        target: targetAll,
        design,
      };
    }
    case "set_price": {
      if (benefit.setPriceVariant === "bundle") {
        const completeness: "all-of" | "choose-n" = benefit.bundleCompositionMode === "choose_n" ? "choose-n" : "all-of";
        return {
          kind: "bundle-price", id, funding,
          bundleOfferIds: [],
          priceMinor: benefit.bundlePriceMinor ?? 0,
          completeness,
          chooseCount: benefit.chooseNCount ?? null,
          design: {
            bundleId: benefit.bundleId ?? undefined,
            bundleMode: benefit.bundleCompositionMode === "choose_n" ? "choose-n" : "fixed",
          },
        };
      }
      const targets = benefit.setPriceTargets;
      return {
        kind: "line-target-price", id, funding,
        priceMinor: targets[0]?.specialPriceMinor ?? 0,
        target: targetAll,
        design: {
          offerPrices: targets.map(target => ({
            offerId: target.offerId,
            priceMinor: target.specialPriceMinor,
            currency: target.currency,
          })),
        },
      };
    }
    case "gift_product":
    case "gift_bundle":
    case "gift_choice": {
      const items: PreviewGiftItem[] = [];
      for (const row of benefit.giftItems) {
        const item = reverseGiftItem(row, options);
        if (item) items.push(item);
        else issues.push({ code: "gift.row-unmapped", detail: row.rowId });
      }
      const giftMode = benefit.family === "gift_choice" ? "choice" : benefit.family === "gift_bundle" ? "pack" : "different";
      const design = {
        giftVersion: 2,
        giftItems: items,
        ...(benefit.receiptMode === "repeating"
          ? { repeatEnabled: true, repeatStep: benefit.repeatStep, repeatCap: benefit.repeatCap }
          : {}),
      };
      return {
        kind: "gift-line", id, funding,
        giftMode,
        triggerQty: 1,
        giftVariantId: "",
        giftQty: 1,
        giftUnitPriceMinor: 0,
        inventoryPolicy: "reserve",
        target: targetAll,
        ...(giftMode === "choice"
          ? { choices: items.map(item => item.offerId ?? item.bundleId ?? ""), chooseCount: benefit.chooseCount ?? 1 }
          : {}),
        design,
      };
    }
    case "shipping_discount": {
      const mode: "free" | "percentage" | "fixed" = benefit.shippingDiscountKind === "percentage"
        ? "percentage" : benefit.shippingDiscountKind === "fixed" ? "fixed" : "free";
      return {
        kind: "shipping", id, funding, mode,
        percentageBps: benefit.shippingPercentageBps,
        amountMinor: benefit.shippingAmountMinor,
        targetMethods: [...benefit.shippingMethods],
        design: { methodMode: benefit.shippingMethodScope === "selected" ? "selected" : "all" },
      };
    }
    case "cashback": {
      const mode: "amount" | "percentage" = benefit.creditKind === "fixed" ? "amount" : "percentage";
      return {
        kind: "deferred-credit", id, funding, mode,
        amountMinor: benefit.creditAmountMinor,
        percentageBps: benefit.creditPercentageBps,
        destination: "wallet",
        design: {
          creditVersion: 2,
          creditCapMinor: reverseMoneyCap(benefit),
          creditExpiryDays: benefit.creditExpiryKind === "days" ? benefit.creditExpiryDays : null,
        },
      };
    }
    case "loyalty_points": {
      const fixed = benefit.loyaltyAwardMode === "fixed";
      return {
        kind: "loyalty-points", id, funding,
        mode: fixed ? "fixed" : "multiplier",
        multiplier: 0,
        fixedPoints: benefit.loyaltyFixedPoints ?? 0,
        design: {
          loyaltyVersion: 2,
          incrementMinor: benefit.loyaltyIncrementMinor ?? undefined,
          pointsPerIncrement: benefit.loyaltyPointsPerIncrement ?? undefined,
        },
      };
    }
    default: {
      issues.push({ code: "benefit.family-unsupported", detail: benefit.family ?? id });
      return null;
    }
  }
}

/** Reverse mapping: server contract snapshot back to approved preview authoring fields. */
export function fromServerContractSnapshot(
  snapshot: CampaignContractSnapshot,
  options: ContractReverseOptions = {},
): ReverseContractResult {
  const issues: ContractMapperIssue[] = [];
  const document = snapshot.document;
  const currency = document?.currency ?? snapshot.currency ?? "IRR";
  const ownerSellerId = options.ownerSellerId !== undefined ? options.ownerSellerId : snapshot.sellerPartyId ?? null;
  const names: Record<string, string> = snapshot.localizedNames && Object.keys(snapshot.localizedNames).length > 0
    ? { ...snapshot.localizedNames }
    : snapshot.name ? { "lang-en": snapshot.name } : {};

  const plans = document?.fundingPlans ?? [];
  const defaultContractPlan = plans.find(plan => plan.planScope === "campaign_default") ?? null;
  const fundingPlanV2: PreviewFundingPlanV2 = (defaultContractPlan ? reverseFundingPlan(defaultContractPlan, ownerSellerId) : null) ?? {
    version: 2,
    mode: "platform",
    allocations: [{ id: "campaign-default-platform", partyType: "platform", partyId: "platform", shareBps: 10000, shareRaw: "100" }],
  };
  const benefitFundingV2: Record<string, PreviewFundingPlanV2> = {};
  for (const plan of plans) {
    if (plan.planScope !== "benefit_override" || !plan.benefitId) continue;
    const mapped = reverseFundingPlan(plan, ownerSellerId);
    if (mapped) benefitFundingV2[plan.benefitId] = mapped;
  }
  const splitOf = (benefitId: string): PreviewFundingSplit =>
    previewFundingSplitOfPlan(benefitFundingV2[benefitId] ?? fundingPlanV2);

  const rewards: PreviewReward[] = [];
  for (const benefit of document?.benefits ?? []) {
    const reward = reverseReward(benefit, splitOf(benefit.benefitId), options, issues);
    if (reward) rewards.push(reward);
  }

  const limitsV2: PreviewLimitsV2 = previewDefaultLimitsV2();
  const contractLimits = document?.limits ?? null;
  if (contractLimits) {
    limitsV2.budget = {
      mode: contractLimits.budgetMode === "unlimited" ? "unlimited" : "limited",
      capMinor: contractLimits.budgetMode === "unlimited" ? null : contractLimits.budgetCapMinor,
    };
    limitsV2.maxOrders = contractLimits.maxCampaignOrders;
    limitsV2.maxUsesPerCustomer = contractLimits.maxUsesPerCustomer;
    limitsV2.maxMonetaryPerOrderMinor = contractLimits.maxMonetaryPerOrderMinor;
    limitsV2.perCustomerPeriod = contractLimits.perCustomerPeriod === "day" || contractLimits.perCustomerPeriod === "week" || contractLimits.perCustomerPeriod === "month"
      ? contractLimits.perCustomerPeriod : "campaign";
    const funderLimits: PreviewFunderLimit[] = contractLimits.funderLimits.map(limit => {
      const kind: PreviewFunderLimit["kind"] = limit.funderKind === "seller" || limit.funderKind === "partner" ? limit.funderKind : "platform";
      const identityId = kind === "platform" ? null : limit.partyId;
      const key = kind === "platform" ? "platform" : kind === "seller" ? (identityId ? `seller:${identityId}` : "seller:*") : `partner:${identityId ?? ""}`;
      return { key, kind, identityId, capMinor: limit.capMinor };
    });
    limitsV2.funderLimits = funderLimits;
  }

  for (const benefit of document?.benefits ?? []) {
    const rewardId = benefit.benefitId;
    for (const cap of benefit.caps) {
      limitsV2.benefitCaps[rewardId] = { unit: reverseCapUnit(cap.unit), amount: cap.capAmount };
    }
    if (benefit.form === "tiered") {
      const perTier: Record<string, PreviewTierCapSet> = {};
      for (const tier of benefit.tiers) {
        if (tier.caps.length === 0) continue;
        const set: PreviewTierCapSet = { benefitCaps: {}, aggregateMinor: null };
        for (const cap of tier.caps) {
          if (cap.targetKind === "aggregate") {
            set.aggregateMinor = cap.capAmount;
            continue;
          }
          if (cap.targetKind === "component") {
            const component = tier.components.find(item => item.componentId === cap.componentId);
            if (!component) {
              issues.push({ code: "tier.cap-component-missing", detail: cap.capId });
              continue;
            }
            const key = previewTierBenefitKey(tier.tierId, {
              kind: component.componentKind, percentageBps: component.percentageBps, amountMinor: component.amountMinor,
            });
            set.benefitCaps[key] = { unit: reverseCapUnit(cap.unit), amount: cap.capAmount };
            continue;
          }
          if (cap.targetKind === "gift_row") {
            const row = tier.gifts.find(item => item.rowId === cap.tierGiftId);
            if (!row) {
              issues.push({ code: "tier.cap-gift-missing", detail: cap.capId });
              continue;
            }
            const key = previewTierBenefitKey(tier.tierId, {
              kind: "gift-pack", giftOfferId: row.offerId, giftQty: row.quantity,
            });
            set.benefitCaps[key] = { unit: reverseCapUnit(cap.unit), amount: cap.capAmount };
          }
        }
        perTier[tier.tierId] = set;
      }
      if (Object.keys(perTier).length > 0) limitsV2.tierCaps[rewardId] = perTier;
    }
  }

  const limits: PreviewLimits = {
    totalRedemptionsCap: limitsV2.maxOrders,
    usedTotal: 0,
    perCustomerCap: limitsV2.maxUsesPerCustomer,
    usedByCustomer: 0,
    budgetMinor: limitsV2.budget.mode === "limited" ? limitsV2.budget.capMinor : null,
    consumedMinor: 0,
    minPriceFloorMinor: null,
  };
  const claimPolicy: PreviewClaimPolicy = contractLimits?.claimPolicy === "code" ? "code" : "auto";
  const participationDeadline = document?.participationDeadline ?? snapshot.participationDeadline ?? null;
  return {
    names,
    description: snapshot.description ?? undefined,
    currencyCode: currency,
    ownerSellerId,
    validFrom: snapshot.effectiveFrom,
    validTo: snapshot.effectiveTo ?? snapshot.effectiveFrom,
    rewards,
    limits,
    combinableWithCampaigns: snapshot.combinableWithCampaigns,
    fundingPlanV2,
    benefitFundingV2,
    limitsV2,
    claimPolicy,
    couponCode: claimPolicy === "code" ? contractLimits?.couponCode ?? null : null,
    participationDeadline,
    issues,
  };
}

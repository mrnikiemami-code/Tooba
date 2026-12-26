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
import { campaignSetPriceTargetKey } from "../api/campaign-contract-api.ts";
import type { PreviewClaimPolicy, PreviewLimits } from "../approved/preview-model-campaign.ts";
import type { PreviewLocalizedText } from "../approved/preview-model-base.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";
import type { PreviewGiftItem } from "../approved/preview-gift-candidates-base.ts";
import { previewGiftBundleKey, previewGiftOfferKey, type PreviewGiftBundleComponent, type PreviewGiftAuthorization } from "../approved/preview-gift-candidates-base.ts";
import type { PreviewTierBenefit, PreviewTierRow } from "../approved/preview-model-tiers.ts";
import type { PreviewFundingAllocationV2, PreviewFundingMode, PreviewFundingPlanV2, PreviewFundingPartyType } from "../approved/preview-funding-model.ts";
import { PREVIEW_FUNDING_MODES, previewFundingSplitOfPlan } from "../approved/preview-funding-model.ts";
import type { PreviewFundingSplit } from "../approved/preview-model-money.ts";
import type { PreviewCapUnit, PreviewFunderLimit, PreviewLimitsV2, PreviewTierCapSet } from "../approved/preview-limits-model.ts";
import { previewBenefitCapUnit, previewDefaultLimitsV2, previewTierBenefitKey } from "../approved/preview-limits-model.ts";
import { previewTierQuantityToScaled } from "../approved/preview-tier-v2.ts";
import { isIntIn, isFiniteNumber, normalizeGuid, type ContractMapperIssue } from "./preview-contract-core.ts";

export type ContractReverseOptions = {
  ownerSellerId?: string | null;
  offerLabelOf?: (offerId: string) => string;
  variantLabelOf?: (offerId: string) => string | null;
  offerQuantityPolicyOf?: (offerId: string) => { quantityPrecision?: number; quantityStep?: number | null } | null;
  offerSellerOf?: (offerId: string) => { sellerId: string; sellerName: string } | null;
  giftOfferAuthorityOf?: (offerId: string) => PreviewGiftAuthorization;
  giftBundleAuthorityOf?: (bundleId: string, revision: number, offerId: string | null) => PreviewGiftAuthorization;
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
  allowSellerGiftReplacement: boolean;
  fundingPlanV2?: PreviewFundingPlanV2;
  benefitFundingV2: Record<string, PreviewFundingPlanV2>;
  limitsV2: PreviewLimitsV2;
  claimPolicy: PreviewClaimPolicy;
  couponCode: string | null;
  participationDeadline: string | null;
  authoringSource: "new" | "persisted";
  contractName: string;
  issues: ContractMapperIssue[];
};

export function reverseFundingPlan(
  plan: CampaignContractFundingPlanInput,
  ownerSellerId: string | null,
  issues: ContractMapperIssue[] = [],
): PreviewFundingPlanV2 | null {
  const before = issues.length;
  if (!(PREVIEW_FUNDING_MODES as readonly string[]).includes(plan.mode)) {
    issues.push({ code: "funding.mode-unknown", detail: plan.mode });
    return null;
  }
  const mode = plan.mode as PreviewFundingMode;
  const allocations: PreviewFundingAllocationV2[] = [];
  for (const row of plan.allocations) {
    if (row.partyType !== "platform" && row.partyType !== "seller" && row.partyType !== "partner") {
      issues.push({ code: "funding.party-type-invalid", detail: String(row.partyType) });
      continue;
    }
    const partyType: PreviewFundingPartyType = row.partyType;
    let partyId: string | null = null;
    if (partyType === "partner") {
      const resolved = normalizeGuid(row.partyId);
      if (!resolved) {
        issues.push({ code: "funding.partner-reference-unresolved", detail: row.partyId ?? row.allocationId });
        continue;
      }
      partyId = resolved;
    } else if (partyType === "seller") {
      const resolved = normalizeGuid(row.partyId) ?? normalizeGuid(ownerSellerId);
      if (resolved) partyId = resolved;
      else if (mode === "shared") partyId = null;
      else {
        issues.push({ code: "funding.seller-identity-missing", detail: row.allocationId });
        continue;
      }
    } else {
      const persisted = typeof row.partyId === "string" ? row.partyId.trim() : "";
      partyId = normalizeGuid(row.partyId) ?? (persisted || "platform");
    }
    let shareBps: number;
    if (mode === "shared") {
      if (!isIntIn(row.shareBps, 1, 10000)) {
        issues.push({ code: "funding.share-invalid", detail: row.allocationId });
        continue;
      }
      shareBps = row.shareBps;
    } else {
      if (row.shareBps !== null && row.shareBps !== 10000) {
        issues.push({ code: "funding.single-share-invalid", detail: row.allocationId });
        continue;
      }
      shareBps = 10000;
    }
    allocations.push({
      id: row.allocationId,
      partyType,
      partyId,
      shareBps,
      shareRaw: String(shareBps / 100),
    });
  }
  if (mode === "platform" || mode === "seller" || mode === "partner") {
    if (allocations.length !== 1) {
      issues.push({ code: "funding.single-allocation-required", detail: plan.planId });
    } else if (allocations[0]!.partyType !== mode) {
      issues.push({ code: "funding.single-party-mismatch", detail: plan.planId });
    }
  } else {
    if (allocations.length < 2) {
      issues.push({ code: "funding.shared-allocation-required", detail: plan.planId });
    }
    let total = 0;
    let platformCount = 0;
    let sellerCount = 0;
    const partnerIds = new Set<string>();
    for (const row of allocations) {
      total += row.shareBps ?? 0;
      if (row.partyType === "platform") platformCount += 1;
      else if (row.partyType === "seller") sellerCount += 1;
      else if (row.partyType === "partner" && row.partyId) {
        if (partnerIds.has(row.partyId)) issues.push({ code: "funding.partner-duplicate", detail: row.partyId });
        partnerIds.add(row.partyId);
      }
    }
    if (total !== 10000) issues.push({ code: "funding.total-not-10000", detail: String(total) });
    if (platformCount > 1) issues.push({ code: "funding.platform-duplicate", detail: plan.planId });
    if (sellerCount > 1) issues.push({ code: "funding.seller-duplicate", detail: plan.planId });
  }
  if (issues.length > before) return null;
  return { version: 2, mode, allocations };
}

const reverseCapUnit = (unit: string): PreviewCapUnit | null =>
  unit === "count" || unit === "points" || unit === "money" ? unit : null;

function reverseMoneyCap(benefit: CampaignContractBenefitInput): number | null {
  const cap = benefit.caps.find(entry => entry.unit === "money");
  return cap ? cap.capAmount : null;
}

function reverseTierRow(basis: "quantity" | "spend", tier: CampaignContractDocument["benefits"][number]["tiers"][number], options: ContractReverseOptions, issues: ContractMapperIssue[]): PreviewTierRow {
  const benefits: PreviewTierBenefit[] = [];
  for (const component of tier.components) {
    if (component.componentKind === "percentage" && isIntIn(component.percentageBps, 1, 10000)) {
      benefits.push({
        kind: "percentage", componentId: component.componentId, percentageBps: component.percentageBps ?? 0, amountMinor: null, giftOfferId: null, giftQty: null,
      });
    } else if (component.componentKind === "fixed" && isIntIn(component.amountMinor, 1, Number.MAX_SAFE_INTEGER)) {
      benefits.push({
        kind: "fixed", componentId: component.componentId, percentageBps: null, amountMinor: component.amountMinor ?? 0, giftOfferId: null, giftQty: null,
      });
    } else {
      issues.push({ code: "tier.component-unsupported", detail: component.componentId });
    }
  }
  for (const gift of tier.gifts) {
    const item = reverseGiftItem(gift, options);
    if (item && gift.offerId) {
      benefits.push({
        kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: gift.offerId, giftQty: gift.quantity,
        giftRowId: gift.rowId, giftBundleId: item.bundleId, giftBundleRevision: item.bundleRevision,
        giftQuantityPrecision: item.quantityPrecision, giftQuantityStep: item.quantityStep,
        giftQuantityMetadataPending: item.quantityMetadataPending, giftSellerId: item.sellerId,
        giftBundleComponents: item.components, giftProvenance: item.provenance,
        giftMeta: { productTitle: item.productTitle, variantLabel: item.variantLabel ?? "",
          sellerName: item.sellerName, capability: item.capability, authorization: item.authorization === "authorized" ? "authorized" : "pending" },
      });
    } else {
      issues.push({ code: "tier.gift-row-unrepresentable", detail: gift.rowId });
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
    const quantity = options.offerQuantityPolicyOf?.(offerId) ?? null;
    return {
      kind: "offer",
      key: previewGiftOfferKey(offerId),
      rowId: row.rowId,
      offerId,
      productTitle: options.offerLabelOf?.(offerId) ?? "",
      variantLabel: options.variantLabelOf?.(offerId) ?? "",
      sellerId: meta?.sellerId ?? "",
      sellerName: meta?.sellerName ?? "",
      quantity: row.quantity,
      ...(options.offerQuantityPolicyOf ? { quantityPrecision: quantity?.quantityPrecision ?? null,
        quantityStep: quantity?.quantityStep ?? null, quantityMetadataPending: quantity?.quantityPrecision == null } : {}),
      capability: "gift-only",
      authorization: options.giftOfferAuthorityOf?.(offerId) ?? "authorized",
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
      productTitle: options.bundleLabelOf?.(bundleId, revision) ?? "",
      sellerId: meta?.sellerId ?? "",
      sellerName: meta?.sellerName ?? "",
      quantity: row.quantity,
      capability: "gift-only",
      authorization: options.giftBundleAuthorityOf?.(bundleId, revision, normalizeGuid(row.offerId)) ?? "authorized",
    };
  }
  return null;
}

/** Guard fields that the approved editor would otherwise default or discard on save. */
function representableBenefit(b: CampaignContractBenefitInput): boolean {
  if (b.setPriceScopeMode != null || b.setPriceScopeBinding != null) {
    if (b.setPriceScopeMode !== "items" || typeof b.setPriceScopeBinding !== "string"
        || !/^[a-f0-9]{64}$/.test(b.setPriceScopeBinding) || b.form !== "single" || b.family !== "set_price"
        || b.setPriceVariant !== "unit" || b.setPriceTargets.length < 1 || b.setPriceTargets.length > 60
        || b.setPriceTargets.some(t => !normalizeGuid(t.targetId))
        || new Set(b.setPriceTargets.map(t => normalizeGuid(t.targetId))).size !== b.setPriceTargets.length
        || b.setPriceTargets.some(t => campaignSetPriceTargetKey(t) === null)
        || new Set(b.setPriceTargets.map(campaignSetPriceTargetKey)).size !== b.setPriceTargets.length) return false;
  }
  const positive = (value: unknown) => isIntIn(value, 1, Number.MAX_SAFE_INTEGER);
  const bps = (value: unknown) => isIntIn(value, 1, 10000);
  const noRepeat = b.repeatStep === null && b.repeatCap === null;
  if (b.form === "tiered") {
    return b.family === null && b.receiptMode === null && noRepeat
      && (b.tierMode === "final" || b.tierMode === "cumulative")
      && (b.tierBasis === "quantity" ? isIntIn(b.quantityPrecision, 0, 6)
        : b.tierBasis === "spend" && b.quantityPrecision === null)
      && b.tiers.length > 0 && b.tiers.every(t => t.basis === b.tierBasis);
  }
  if (b.form !== "single") return false;
  const once = b.receiptMode === "once" && noRepeat;
  switch (b.family) {
    case "percentage_off": return once && isIntIn(b.percentageBps, 0, 10000);
    case "fixed_amount_off": return positive(b.amountMinor) && (
      b.fixedMode === "repeating_combination" ? b.receiptMode === "repeating" && noRepeat
        : (b.fixedMode === "total" || b.fixedMode === "per_unit") && once);
    case "set_price": return once && (b.setPriceVariant === "unit"
      ? b.setPriceTargets.length > 0 && b.setPriceTargets.every(t => positive(t.specialPriceMinor) && campaignSetPriceTargetKey(t) !== null
          && (b.setPriceScopeMode === "items" || t.targetKind !== "bundle"))
      : b.setPriceVariant === "bundle" && positive(b.bundlePriceMinor) && !!normalizeGuid(b.bundleId)
        && positive(b.bundleRevision) && (b.bundleCompositionMode === "fixed_all_of" && b.chooseNCount === null
          || b.bundleCompositionMode === "choose_n" && positive(b.chooseNCount)));
    case "gift_choice": return once && b.chooseCount === 1;
    case "gift_product":
    case "gift_bundle": return once || (b.receiptMode === "repeating"
      && isFiniteNumber(b.repeatStep) && b.repeatStep > 0 && (b.repeatCap === null || positive(b.repeatCap)));
    case "shipping_discount": return once
      && (b.shippingMethodScope === "all_authorized" && b.shippingMethods.length === 0
        || b.shippingMethodScope === "selected" && b.shippingMethods.length > 0)
      && (b.shippingDiscountKind === "free" || b.shippingDiscountKind === "percentage" && bps(b.shippingPercentageBps)
        || b.shippingDiscountKind === "fixed" && positive(b.shippingAmountMinor));
    case "cashback": return once && b.creditVersion === 2
      && (b.creditKind === "fixed" && positive(b.creditAmountMinor) || b.creditKind === "percentage" && bps(b.creditPercentageBps))
      && (b.creditExpiryKind === "never" && b.creditExpiryDays === null || b.creditExpiryKind === "days" && positive(b.creditExpiryDays));
    case "loyalty_points": return once && b.loyaltyVersion === 2
      && (b.loyaltyAwardMode === "fixed" && positive(b.loyaltyFixedPoints)
        || b.loyaltyAwardMode === "per_spend_increment" && positive(b.loyaltyIncrementMinor) && positive(b.loyaltyPointsPerIncrement));
    default: return false;
  }
}

function reverseReward(
  benefit: CampaignContractBenefitInput,
  split: PreviewFundingSplit,
  options: ContractReverseOptions,
  issues: ContractMapperIssue[],
): PreviewReward | null {
  const id = benefit.benefitId;
  if (!representableBenefit(benefit)) {
    issues.push({ code: "benefit.material-unrepresentable", detail: id });
    return null;
  }
  const funding = { ...split };
  const targetAll = { kind: "all" as const };
  if (benefit.form === "tiered") {
    const basis: "quantity" | "spend" = benefit.tierBasis === "spend" ? "spend" : "quantity";
    const tiers = benefit.tiers.map(tier => reverseTierRow(basis, tier, options, issues));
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
              combinationItemId: item.combinationItemId,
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
            ...(benefit.bundleId && benefit.bundleRevision ? { persistedBundleRevision: { bundleId: benefit.bundleId, revision: benefit.bundleRevision } } : {}),
            ...(benefit.caps.some(c => c.unit === "count") ? { specialPriceQtyCap: benefit.caps.find(c => c.unit === "count")!.capAmount } : {}),
            bundleMode: benefit.bundleCompositionMode === "choose_n" ? "choose-n" : "fixed",
          },
        };
      }
      const targets = benefit.setPriceTargets;
      const offers = targets.filter(t => t.targetKind !== "bundle");
      const bundles = targets.filter(t => t.targetKind === "bundle");
      const matrix = benefit.setPriceScopeMode === "items";
      const physical = benefit.caps.find(c => c.unit === "quantity");
      return {
        kind: "line-target-price", id, funding,
        priceMinor: matrix ? 0 : targets[0]?.specialPriceMinor ?? 0,
        target: matrix ? { kind: "offer", ids: offers.map(t => t.offerId!) } : targetAll,
        design: {
          ...(matrix ? { scopedPriceMode: "items" as const, scopedPriceBinding: benefit.setPriceScopeBinding! } : {}),
          ...(physical ? { specialPriceQtyCap: physical.quantityAmount ?? null, specialPriceQtyPrecision: physical.quantityPrecision ?? 0 } : {}),
          ...(benefit.caps.some(c => c.unit === "count") ? { specialPriceLegacyCountCap: benefit.caps.find(c => c.unit === "count")!.capAmount } : {}),
          offerPrices: offers.map(target => ({
            targetId: target.targetId,
            offerId: target.offerId!,
            priceMinor: target.specialPriceMinor,
            currency: target.currency,
          })),
          ...(bundles.length ? { bundlePrices: bundles.map(target => ({
            targetId: target.targetId, bundleId: target.bundleId!, version: target.bundleRevision!,
            priceMinor: target.specialPriceMinor, currency: target.currency,
          })) } : {}),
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
  const isNewDraft = document === null && snapshot.revisionId === null
    && (snapshot.revisionNumber ?? 0) === 0 && (snapshot.contractVersion ?? 0) === 0;
  const authoringSource: "new" | "persisted" = isNewDraft ? "new" : "persisted";
  const currencyRaw = String(document?.currency ?? snapshot.currency ?? "").trim().toUpperCase();
  const currencyValid = /^[A-Z]{3}$/.test(currencyRaw);
  const currency = currencyValid ? currencyRaw : "";
  if (!currencyRaw) {
    if (authoringSource === "persisted") issues.push({ code: "contract.currency-missing" });
  } else if (!currencyValid) {
    issues.push({ code: "contract.currency-invalid", detail: currencyRaw });
  }
  const ownerSellerId = options.ownerSellerId !== undefined ? options.ownerSellerId : snapshot.sellerPartyId ?? null;
  const contractName = String(snapshot.name ?? "").trim();
  const names: Record<string, string> = {};
  for (const [key, raw] of Object.entries(snapshot.localizedNames ?? {})) {
    if (!/^[A-Za-z0-9_-]{1,32}$/.test(key)) {
      issues.push({ code: "profile.locale-key-invalid", detail: key });
      continue;
    }
    const value = typeof raw === "string" ? raw.trim() : "";
    if (!value) continue;
    if (value.length > 200) {
      issues.push({ code: "profile.name-too-long", detail: key });
      continue;
    }
    names[key] = value;
  }
  if (authoringSource === "persisted" && Object.keys(names).length === 0) {
    issues.push({ code: "profile.translation-missing" });
  }

  const plans = document?.fundingPlans ?? [];
  const benefitIds = new Set((document?.benefits ?? []).map(benefit => benefit.benefitId.toLowerCase()));
  let fundingPlanV2: PreviewFundingPlanV2 | undefined;
  const benefitFundingV2: Record<string, PreviewFundingPlanV2> = {};
  const defaultPlans = plans.filter(plan => plan.planScope === "campaign_default");
  if (defaultPlans.length > 1) {
    issues.push({ code: "funding.default-duplicate", detail: defaultPlans.map(plan => plan.planId).join(",") });
  } else if (defaultPlans.length === 1) {
    const mapped = reverseFundingPlan(defaultPlans[0]!, ownerSellerId, issues);
    if (mapped) fundingPlanV2 = mapped;
    else issues.push({ code: "funding.default-unrepresentable", detail: defaultPlans[0]!.planId });
  } else if (authoringSource === "persisted") {
    issues.push({ code: "funding.default-missing" });
  }
  for (const plan of plans) {
    if (plan.planScope === "campaign_default") continue;
    if (plan.planScope !== "benefit_override") {
      issues.push({ code: "funding.plan-scope-unknown", detail: plan.planScope || plan.planId });
      continue;
    }
    if (!plan.benefitId) {
      issues.push({ code: "funding.override-benefit-missing", detail: plan.planId });
      continue;
    }
    const benefitId = normalizeGuid(plan.benefitId) ?? plan.benefitId;
    if (!benefitIds.has(benefitId.toLowerCase())) {
      issues.push({ code: "funding.override-benefit-unknown", detail: benefitId });
      continue;
    }
    if (Object.prototype.hasOwnProperty.call(benefitFundingV2, benefitId)) {
      issues.push({ code: "funding.override-duplicate", detail: benefitId });
      continue;
    }
    const mapped = reverseFundingPlan(plan, ownerSellerId, issues);
    if (mapped) benefitFundingV2[benefitId] = mapped;
    else issues.push({ code: "funding.override-unrepresentable", detail: benefitId });
  }
  const zeroSplit: PreviewFundingSplit = { platformBps: 0, sellerBps: 0, partnerBps: 0 };
  const splitOf = (benefitId: string): PreviewFundingSplit => {
    const plan = benefitFundingV2[benefitId] ?? fundingPlanV2;
    return plan ? previewFundingSplitOfPlan(plan) : zeroSplit;
  };

  const rewards: PreviewReward[] = [];
  for (const benefit of document?.benefits ?? []) {
    if (currency && benefit.setPriceScopeMode === "items" && benefit.setPriceTargets.some(t => t.currency !== currency)) {
      issues.push({ code: "benefit.material-unrepresentable", detail: benefit.benefitId });
      continue;
    }
    const reward = reverseReward(benefit, splitOf(benefit.benefitId), options, issues);
    if (reward) rewards.push(reward);
  }

  const limitsV2: PreviewLimitsV2 = previewDefaultLimitsV2();
  const contractLimits = document?.limits ?? null;
  if (contractLimits) {
    if (contractLimits.budgetMode !== "unlimited" && contractLimits.budgetMode !== "limited") {
      issues.push({ code: "limits.budget-mode-unknown", detail: contractLimits.budgetMode });
    }
    limitsV2.budget = {
      mode: contractLimits.budgetMode === "unlimited" ? "unlimited" : "limited",
      capMinor: contractLimits.budgetMode === "unlimited" ? null : contractLimits.budgetCapMinor,
    };
    limitsV2.maxOrders = contractLimits.maxCampaignOrders;
    limitsV2.maxUsesPerCustomer = contractLimits.maxUsesPerCustomer;
    limitsV2.maxMonetaryPerOrderMinor = contractLimits.maxMonetaryPerOrderMinor;
    const periodRaw = contractLimits.perCustomerPeriod;
    if (periodRaw === "campaign" || periodRaw === "day" || periodRaw === "week" || periodRaw === "month") {
      limitsV2.perCustomerPeriod = periodRaw;
    } else {
      limitsV2.perCustomerPeriod = "campaign";
      if (periodRaw !== null && periodRaw !== undefined && periodRaw !== "") {
        issues.push({ code: "limits.customer-period-unknown", detail: periodRaw });
      }
    }
    const funderLimits: PreviewFunderLimit[] = [];
    for (const limit of contractLimits.funderLimits) {
      if (limit.funderKind !== "platform" && limit.funderKind !== "seller" && limit.funderKind !== "partner") {
        issues.push({ code: "limits.funder-kind-unknown", detail: limit.funderKind });
        continue;
      }
      const kind: PreviewFunderLimit["kind"] = limit.funderKind;
      const identityId = kind === "platform" ? null : limit.partyId;
      const key = kind === "platform" ? "platform" : kind === "seller" ? (identityId ? `seller:${identityId}` : "seller:*") : `partner:${identityId ?? ""}`;
      funderLimits.push({ key, limitId: limit.limitId, kind, identityId, capMinor: limit.capMinor });
    }
    limitsV2.funderLimits = funderLimits;
  }

  for (const benefit of document?.benefits ?? []) {
    const rewardId = benefit.benefitId;
    const seenUnits = new Set<string>();
    let ordinaryCap: { unit: PreviewCapUnit; amount: number | null } | undefined;
    let invalidCaps = false;
    const rejectCap = () => { invalidCaps = true; issues.push({ code: "benefit.cap-unrepresentable", detail: rewardId }); };
    for (const cap of benefit.caps) {
      if (seenUnits.has(cap.unit)) { rejectCap(); continue; }
      seenUnits.add(cap.unit);
      if (cap.unit === "quantity") {
        if (benefit.family !== "set_price" || benefit.setPriceVariant !== "unit"
            || cap.capAmount !== null || !isIntIn(cap.quantityPrecision, 0, 6)
            || (cap.quantityAmount != null && previewTierQuantityToScaled(cap.quantityAmount, cap.quantityPrecision ?? 0, true) === null))
          rejectCap();
        continue; // Mapped into the approved special-price quantity control.
      }
      const unit = reverseCapUnit(cap.unit);
      if (benefit.family === "set_price" && unit === "count") {
        if (cap.capAmount !== null && !isIntIn(cap.capAmount, 0, Number.MAX_SAFE_INTEGER))
          rejectCap();
        continue;
      }
      const reward = rewards.find(r => r.id === rewardId);
      if (!unit || !reward || unit !== previewBenefitCapUnit(reward.kind) || (cap.capAmount !== null && !isIntIn(cap.capAmount, 0, Number.MAX_SAFE_INTEGER))
          || ordinaryCap !== undefined) {
        rejectCap();
        continue;
      }
      ordinaryCap = { unit, amount: cap.capAmount };
    }
    if (invalidCaps && benefit.caps.length > 1) issues.push({ code: "benefit.multiple-caps-unrepresentable", detail: rewardId });
    if (!invalidCaps && ordinaryCap) limitsV2.benefitCaps[rewardId] = ordinaryCap;
    if (benefit.form === "tiered") {
      const perTier: Record<string, PreviewTierCapSet> = {};
      for (const tier of benefit.tiers) {
        if (tier.caps.length === 0) continue;
        const set: PreviewTierCapSet = { benefitCaps: {}, aggregateMinor: null };
        for (const cap of tier.caps) {
          const unit = reverseCapUnit(cap.unit);
          if (!unit || (cap.capAmount !== null && !isIntIn(cap.capAmount, 0, Number.MAX_SAFE_INTEGER))) {
            issues.push({ code: "tier.cap-unrepresentable", detail: cap.capId });
            continue;
          }
          if (cap.targetKind === "aggregate") {
            if (unit !== "money" || set.aggregateCapId || tier.components.length < 2) {
              issues.push({ code: "tier.cap-unrepresentable", detail: cap.capId });
              continue;
            }
            set.aggregateMinor = cap.capAmount;
            set.aggregateCapId = cap.capId;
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
            if (Object.prototype.hasOwnProperty.call(set.benefitCaps, key)) {
              issues.push({ code: "tier.cap-unrepresentable", detail: cap.capId });
              continue;
            }
            set.benefitCaps[key] = { unit, amount: cap.capAmount, capId: cap.capId };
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
              giftBundleId: row.bundleId, giftBundleRevision: row.bundleRevision,
            });
            if (Object.prototype.hasOwnProperty.call(set.benefitCaps, key)) {
              issues.push({ code: "tier.cap-unrepresentable", detail: cap.capId });
              continue;
            }
            set.benefitCaps[key] = { unit, amount: cap.capAmount, capId: cap.capId };
            continue;
          }
          issues.push({ code: "tier.cap-unrepresentable", detail: cap.capId });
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
  const claimRaw = contractLimits?.claimPolicy;
  let claimPolicy: PreviewClaimPolicy = "auto";
  if (claimRaw === "code") claimPolicy = "code";
  else if (claimRaw === "auto") claimPolicy = "auto";
  else if (claimRaw !== null && claimRaw !== undefined && claimRaw !== "") {
    issues.push({ code: "limits.claim-policy-unknown", detail: claimRaw });
  }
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
    allowSellerGiftReplacement: snapshot.allowSellerGiftReplacement === true,
    ...(fundingPlanV2 ? { fundingPlanV2 } : {}),
    benefitFundingV2,
    limitsV2,
    claimPolicy,
    couponCode: claimPolicy === "code" ? contractLimits?.couponCode ?? null : null,
    participationDeadline,
    authoringSource,
    contractName,
    issues,
  };
}

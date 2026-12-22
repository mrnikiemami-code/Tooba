import type {
  CampaignContractBenefitInput, CampaignContractDocument, CampaignContractFundingAllocationInput,
  CampaignContractFundingPlanInput, CampaignContractGiftRowInput, CampaignContractGiftValuationInput,
  CampaignContractLifecycle, CampaignContractLimitsInput, CampaignContractSetPriceTargetInput,
  CampaignContractSnapshot, CampaignContractTierCapInput, CampaignContractTierComponentInput, CampaignContractTierInput,
} from "./campaign-contract-api.ts";

export type ContractDraft = {
  name: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  market: string;
  document: CampaignContractDocument;
};

export const contractFixedModes = ["total", "per_unit", "repeating_combination"] as const;
export const contractPlanModes = ["platform", "seller", "partner", "shared"] as const;
export const contractPartyTypes = ["platform", "seller", "partner"] as const;
export const contractBudgetModes = ["limited", "unlimited"] as const;
export const contractPeriods = ["campaign", "day", "week", "month"] as const;
export const contractClaimPolicies = ["auto", "code"] as const;
export const contractFunderKinds = ["platform", "seller", "partner"] as const;
export const contractBenefitFamilies = [
  "percentage_off", "fixed_amount_off", "set_price", "gift_product", "gift_choice", "gift_bundle",
  "shipping_discount", "cashback", "loyalty_points",
] as const;
export const contractShippingKinds = ["free", "percentage", "fixed"] as const;
export const contractShippingScopes = ["all", "selected"] as const;
export const contractCreditKinds = ["percentage", "fixed"] as const;
export const contractCreditExpiryKinds = ["days", "none"] as const;
export const contractLoyaltyAwardModes = ["fixed", "increment"] as const;
export const contractSetPriceVariants = ["unit", "bundle"] as const;
export const contractGiftRowKinds = ["offer", "bundle"] as const;
export const contractTierBases = ["quantity", "spend"] as const;
export const contractTierModes = ["cumulative", "final"] as const;
export const contractTierComponentKinds = ["percentage", "fixed"] as const;
export const contractValuationAuthorities = ["marketplace", "supplier"] as const;
export const contractValuationBases = ["per_unit", "per_package"] as const;

const listed = (values: readonly string[], value: string | null): boolean =>
  value !== null && values.includes(value);
const isInt = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v);
const isIntIn = (v: unknown, min: number, max: number): v is number => isInt(v) && v >= min && v <= max;
const isNullableIntIn = (v: unknown, min: number): boolean => v === null || isIntIn(v, min, Number.MAX_SAFE_INTEGER);
const isGuid = (v: unknown): v is string => typeof v === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const isInstant = (v: unknown): v is string => typeof v === "string"
  && /(?:Z|[+-]\d\d:\d\d)$/i.test(v) && Number.isFinite(Date.parse(v));
const isCurrency = (v: unknown): v is string => typeof v === "string" && /^[A-Z]{3}$/.test(v.trim().toUpperCase());

/** Only plainly editable single benefits; richer rows are still editable field-by-field in the operational form. */
export function isEditableSingleBenefit(benefit: CampaignContractBenefitInput): boolean {
  return benefit.form === "single" && benefit.receiptMode === "once"
    && (benefit.family === "percentage_off"
      || (benefit.family === "fixed_amount_off" && (benefit.fixedMode === "total" || benefit.fixedMode === "per_unit")));
}

export function emptyContractBenefitBase(benefitId = crypto.randomUUID()): CampaignContractBenefitInput {
  return {
    benefitId, form: "single", family: "percentage_off", tierBasis: null, tierMode: null,
    quantityPrecision: null, receiptMode: "once", repeatStep: null, repeatCap: null,
    percentageBps: null, amountMinor: null, fixedMode: null, setPriceVariant: null,
    bundleId: null, bundleRevision: null, bundleCompositionMode: null,
    chooseNCount: null, bundlePriceMinor: null, chooseCount: null, shippingDiscountKind: null,
    shippingMethodScope: null, shippingPercentageBps: null, shippingAmountMinor: null,
    creditVersion: null, creditKind: null, creditPercentageBps: null, creditAmountMinor: null,
    creditExpiryKind: null, creditExpiryDays: null, loyaltyVersion: null, loyaltyAwardMode: null,
    loyaltyFixedPoints: null, loyaltyIncrementMinor: null, loyaltyPointsPerIncrement: null,
    giftItems: [], setPriceTargets: [], combinationItems: [], shippingMethods: [], tiers: [],
    caps: [], giftValuations: [],
  };
}

export function newContractGiftRow(rowKind: "offer" | "bundle"): CampaignContractGiftRowInput {
  return rowKind === "bundle"
    ? { rowId: crypto.randomUUID(), rowKind, offerId: null, bundleId: "", bundleRevision: 1, quantity: 1 }
    : { rowId: crypto.randomUUID(), rowKind, offerId: "", bundleId: null, bundleRevision: null, quantity: 1 };
}

export function newContractSetPriceTarget(currency = ""): CampaignContractSetPriceTargetInput {
  return { targetId: crypto.randomUUID(), offerId: "", specialPriceMinor: 0, currency };
}

export function newContractTier(basis: string): CampaignContractTierInput {
  return {
    tierId: crypto.randomUUID(), basis, quantityFrom: 1, quantityTo: 1, spendFromMinor: null, spendToMinor: null,
    components: [{ componentId: crypto.randomUUID(), componentKind: "percentage", percentageBps: 500, amountMinor: null }],
    gifts: [], caps: [],
  };
}

export function newContractTierComponent(kind: "percentage" | "fixed"): CampaignContractTierComponentInput {
  return kind === "fixed"
    ? { componentId: crypto.randomUUID(), componentKind: kind, percentageBps: null, amountMinor: 1000 }
    : { componentId: crypto.randomUUID(), componentKind: kind, percentageBps: 500, amountMinor: null };
}

export function newContractTierCap(
  targetKind: "component" | "gift_row" | "aggregate",
  componentId: string | null,
  tierGiftId: string | null,
): CampaignContractTierCapInput {
  return {
    capId: crypto.randomUUID(), targetKind, componentId, tierGiftId,
    unit: targetKind === "gift_row" ? "count" : "money", capAmount: null,
  };
}

export function newPendingGiftValuation(
  benefitId: string, giftItemId: string | null, tierGiftId: string | null,
): CampaignContractGiftValuationInput {
  return {
    valuationId: crypto.randomUUID(), benefitId, giftItemId, tierGiftId, status: "pending_supplier",
    authority: null, authorityPartyId: null, valuationBasis: null, amountMinor: null, currency: null,
    validityDays: null, agreementRef: null, approvedAt: null, approvedByPartyId: null,
  };
}

export function newContractBenefit(family: string): CampaignContractBenefitInput {
  const base = emptyContractBenefitBase();
  base.family = family;
  if (family === "percentage_off") base.percentageBps = 1000;
  else if (family === "fixed_amount_off") {
    base.amountMinor = 1000; base.fixedMode = "total"; base.receiptMode = "once";
  } else if (family === "set_price") {
    base.setPriceVariant = "unit"; base.setPriceTargets = [newContractSetPriceTarget()];
  } else if (family === "gift_product") {
    base.giftItems = [newContractGiftRow("offer")];
  } else if (family === "gift_choice") {
    base.chooseCount = 1; base.giftItems = [newContractGiftRow("offer")];
  } else if (family === "gift_bundle") {
    base.giftItems = [newContractGiftRow("bundle")];
  } else if (family === "shipping_discount") {
    base.shippingDiscountKind = "free"; base.shippingMethodScope = "all";
  } else if (family === "cashback") {
    base.creditVersion = 2; base.creditKind = "percentage"; base.creditPercentageBps = 1000;
    base.creditExpiryKind = "days"; base.creditExpiryDays = 30;
  } else if (family === "loyalty_points") {
    base.loyaltyVersion = 2; base.loyaltyAwardMode = "fixed"; base.loyaltyFixedPoints = 100;
  }
  return base;
}

export function newContractTieredBenefit(family = "percentage_off"): CampaignContractBenefitInput {
  const base = emptyContractBenefitBase();
  base.form = "tiered"; base.family = family; base.tierBasis = "quantity"; base.tierMode = "cumulative";
  base.quantityPrecision = 0; base.receiptMode = "once";
  base.tiers = [newContractTier("quantity")];
  return base;
}

export function defaultContractAllocations(mode: string): CampaignContractFundingAllocationInput[] {
  if (mode === "platform" || mode === "seller" || mode === "partner") {
    return [{ allocationId: crypto.randomUUID(), partyType: mode, partyId: null, shareBps: null }];
  }
  return [
    { allocationId: crypto.randomUUID(), partyType: "platform", partyId: null, shareBps: 5000 },
    { allocationId: crypto.randomUUID(), partyType: "partner", partyId: null, shareBps: 5000 },
  ];
}

export function defaultContractLimits(): CampaignContractLimitsInput {
  return {
    budgetMode: "limited", budgetCapMinor: 1_000_000, maxCampaignOrders: 100, maxUsesPerCustomer: 2,
    perCustomerPeriod: "campaign", maxMonetaryPerOrderMinor: 500_000, claimPolicy: "auto",
    couponCode: null, funderLimits: [],
  };
}

export function defaultContractDocument(currency = "IRR"): CampaignContractDocument {
  return {
    currency, participationDeadline: null, benefits: [newContractBenefit("percentage_off")],
    fundingPlans: [{
      planId: crypto.randomUUID(), planScope: "campaign_default", benefitId: null, mode: "platform",
      allocations: defaultContractAllocations("platform"),
    }],
    limits: defaultContractLimits(),
  };
}

export function createContractDraftFromSnapshot(snapshot: CampaignContractSnapshot): ContractDraft {
  return {
    name: snapshot.name,
    effectiveFrom: snapshot.effectiveFrom,
    effectiveTo: snapshot.effectiveTo,
    market: snapshot.market ?? "",
    document: snapshot.document ?? defaultContractDocument(snapshot.currency ?? "IRR"),
  };
}

const optionalGuid = (value: string | null): string | null =>
  value === null || value.trim() === "" ? null : value.trim();

function normalizeBenefit(benefit: CampaignContractBenefitInput): CampaignContractBenefitInput {
  return {
    ...benefit,
    giftItems: benefit.giftItems.map(row => ({
      ...row,
      rowKind: row.rowKind.trim().toLowerCase(),
      offerId: row.rowKind === "offer" ? optionalGuid(row.offerId) : null,
      bundleId: row.rowKind === "bundle" ? optionalGuid(row.bundleId) : null,
      bundleRevision: row.rowKind === "bundle" ? row.bundleRevision : null,
    })),
    setPriceTargets: benefit.setPriceTargets.map(target => ({
      ...target, offerId: target.offerId.trim(), currency: target.currency.trim().toUpperCase(),
    })),
    shippingMethods: benefit.shippingMethods.map(code => code.trim()).filter(code => code.length > 0),
    tiers: benefit.tiers.map(tier => ({
      ...tier,
      gifts: tier.gifts.map(row => ({
        ...row,
        rowKind: row.rowKind.trim().toLowerCase(),
        offerId: row.rowKind === "offer" ? optionalGuid(row.offerId) : null,
        bundleId: row.rowKind === "bundle" ? optionalGuid(row.bundleId) : null,
        bundleRevision: row.rowKind === "bundle" ? row.bundleRevision : null,
      })),
    })),
  };
}

export function normalizeContractDocumentForSave(document: CampaignContractDocument): CampaignContractDocument {
  const limits = document.limits;
  const normalized: CampaignContractDocument = {
    ...document,
    currency: document.currency.trim().toUpperCase(),
    benefits: document.benefits.map(normalizeBenefit),
  };
  if (!limits) return normalized;
  const claim = limits.claimPolicy || "auto";
  const code = (limits.couponCode ?? "").trim().toUpperCase();
  return {
    ...normalized,
    limits: {
      ...limits,
      perCustomerPeriod: limits.perCustomerPeriod || "campaign",
      claimPolicy: claim,
      couponCode: claim === "code" ? code : null,
    },
  };
}

const lifecycleTransitions: Readonly<Record<CampaignContractLifecycle, readonly CampaignContractLifecycle[]>> = {
  draft: ["confirmed", "withdrawn"],
  confirmed: ["published", "superseded", "withdrawn"],
  published: ["active", "expired", "withdrawn", "superseded"],
  active: ["expired", "withdrawn", "superseded"],
  expired: [],
  withdrawn: [],
  superseded: [],
};

export function nextCampaignContractStatuses(lifecycle: CampaignContractLifecycle): readonly CampaignContractLifecycle[] {
  return lifecycleTransitions[lifecycle];
}

function validatePlan(plan: CampaignContractFundingPlanInput): boolean {
  const allocations = plan.allocations;
  if (allocations.length === 0) return false;
  if (new Set(allocations.map(a => a.allocationId)).size !== allocations.length) return false;
  const partnerIds = new Set<string>();
  for (const a of allocations) {
    if (!isGuid(a.allocationId) || !listed(contractPartyTypes, a.partyType)) return false;
    if (a.shareBps !== null && !isIntIn(a.shareBps, 0, 10000)) return false;
    if (a.partyId !== null && !isGuid(a.partyId)) return false;
    if (a.partyType === "platform" || a.partyType === "seller") {
      if (a.partyId !== null) return false;
    } else {
      if (a.partyId === null || partnerIds.has(a.partyId)) return false;
      partnerIds.add(a.partyId);
    }
  }
  const single = allocations[0]!;
  const fullShare = single.shareBps === null || single.shareBps === 10000;
  if (plan.mode === "platform") return allocations.length === 1 && single.partyType === "platform" && fullShare;
  if (plan.mode === "seller") return allocations.length === 1 && single.partyType === "seller" && fullShare;
  if (plan.mode === "partner") {
    return allocations.length === 1 && single.partyType === "partner" && single.partyId !== null && fullShare;
  }
  if (plan.mode === "shared") {
    if (allocations.length < 2) return false;
    if (allocations.some(a => a.shareBps === null || a.shareBps < 1)) return false;
    if (allocations.reduce((sum, a) => sum + (a.shareBps ?? 0), 0) !== 10000) return false;
    if (allocations.filter(a => a.partyType === "platform").length > 1) return false;
    return allocations.filter(a => a.partyType === "seller").length <= 1;
  }
  return false;
}

function validateGiftRows(rows: readonly CampaignContractGiftRowInput[], allowBundle: boolean): boolean {
  if (rows.length === 0 || rows.length > 20) return false;
  const rowIds = new Set<string>();
  const offers = new Set<string>();
  const bundles = new Set<string>();
  for (const row of rows) {
    if (!isGuid(row.rowId) || rowIds.has(row.rowId) || !isIntIn(row.quantity, 1, Number.MAX_SAFE_INTEGER)) return false;
    rowIds.add(row.rowId);
    if (row.rowKind === "offer") {
      if (!isGuid(row.offerId) || row.bundleId !== null || row.bundleRevision !== null || offers.has(row.offerId)) return false;
      offers.add(row.offerId);
    } else if (row.rowKind === "bundle") {
      if (!allowBundle || row.offerId !== null || !isGuid(row.bundleId)
          || !isIntIn(row.bundleRevision, 1, Number.MAX_SAFE_INTEGER)) return false;
      const key = row.bundleId + ":" + row.bundleRevision;
      if (bundles.has(key)) return false;
      bundles.add(key);
    } else return false;
  }
  return true;
}

function validateTiers(tiers: readonly CampaignContractTierInput[], basis: string | null): boolean {
  if (!listed(contractTierBases, basis) || tiers.length === 0) return false;
  let previousTo = -1;
  for (const tier of tiers) {
    if (!isGuid(tier.tierId) || tier.basis !== basis) return false;
    const from = tier.basis === "quantity" ? tier.quantityFrom : tier.spendFromMinor;
    const to = tier.basis === "quantity" ? tier.quantityTo : tier.spendToMinor;
    if (from === null || to === null || !isInt(from) || !isInt(to) || from <= 0 || to < from) return false;
    if (from <= previousTo) return false;
    previousTo = to;
    if (tier.components.length === 0 && tier.gifts.length === 0) return false;
    const componentIds = new Set<string>();
    const componentKinds = new Set<string>();
    for (const c of tier.components) {
      if (!isGuid(c.componentId) || componentIds.has(c.componentId) || componentKinds.has(c.componentKind)) return false;
      componentIds.add(c.componentId);
      componentKinds.add(c.componentKind);
      if (c.componentKind === "percentage") {
        if (!isIntIn(c.percentageBps, 0, 10000) || c.amountMinor !== null) return false;
      } else if (c.componentKind === "fixed") {
        if (!isInt(c.amountMinor) || c.amountMinor <= 0 || c.percentageBps !== null) return false;
      } else return false;
    }
    if (tier.gifts.length > 0) {
      const giftIds = new Set<string>();
      const offers = new Set<string>();
      const bundles = new Set<string>();
      for (const g of tier.gifts) {
        if (!isGuid(g.rowId) || giftIds.has(g.rowId) || !isIntIn(g.quantity, 1, Number.MAX_SAFE_INTEGER)) return false;
        giftIds.add(g.rowId);
        if (g.rowKind === "offer") {
          if (!isGuid(g.offerId) || g.bundleId !== null || g.bundleRevision !== null || offers.has(g.offerId)) return false;
          offers.add(g.offerId);
        } else if (g.rowKind === "bundle") {
          if (g.offerId !== null || !isGuid(g.bundleId)
              || !isIntIn(g.bundleRevision, 1, Number.MAX_SAFE_INTEGER)) return false;
          const key = g.bundleId + ":" + g.bundleRevision;
          if (bundles.has(key)) return false;
          bundles.add(key);
        } else return false;
      }
    }
    const capIds = new Set<string>();
    for (const cap of tier.caps) {
      if (!isGuid(cap.capId) || capIds.has(cap.capId)) return false;
      capIds.add(cap.capId);
      if (cap.capAmount !== null && !isIntIn(cap.capAmount, 0, Number.MAX_SAFE_INTEGER)) return false;
      if (cap.targetKind === "component") {
        if (cap.componentId === null || !componentIds.has(cap.componentId)
            || cap.tierGiftId !== null || cap.unit !== "money") return false;
      } else if (cap.targetKind === "gift_row") {
        if (cap.tierGiftId === null || !tier.gifts.some(g => g.rowId === cap.tierGiftId)
            || cap.componentId !== null || cap.unit !== "count") return false;
      } else if (cap.targetKind === "aggregate") {
        if (cap.componentId !== null || cap.tierGiftId !== null || cap.unit !== "money"
            || tier.components.length < 2) return false;
      } else return false;
    }
  }
  return true;
}

function validateBenefit(benefit: CampaignContractBenefitInput, documentCurrency: string): boolean {
  const gifts = benefit.giftItems, targets = benefit.setPriceTargets, combos = benefit.combinationItems;
  const shipping = benefit.shippingMethods, tiers = benefit.tiers, caps = benefit.caps;
  if (gifts.some(g => g === null) || targets.some(t => t === null) || combos.some(c => c === null)
      || shipping.some(s => typeof s !== "string" || s.trim().length === 0 || s.trim().length > 64)
      || tiers.some(t => t === null) || caps.some(c => c === null)) return false;
  if (new Set(gifts.map(g => g.rowId)).size !== gifts.length) return false;
  for (const g of gifts) {
    if (!isGuid(g.rowId) || !isIntIn(g.quantity, 1, Number.MAX_SAFE_INTEGER)) return false;
    if (g.rowKind === "offer") {
      if (!isGuid(g.offerId) || g.bundleId !== null || g.bundleRevision !== null) return false;
    } else if (g.rowKind === "bundle") {
      if (g.offerId !== null || !isGuid(g.bundleId)
          || !isIntIn(g.bundleRevision, 1, Number.MAX_SAFE_INTEGER)) return false;
    } else return false;
  }
  if (new Set(gifts.filter(g => g.rowKind === "offer").map(g => g.offerId)).size
      !== gifts.filter(g => g.rowKind === "offer").length) return false;
  if (new Set(gifts.filter(g => g.rowKind === "bundle").map(g => g.bundleId + ":" + g.bundleRevision)).size
      !== gifts.filter(g => g.rowKind === "bundle").length) return false;
  for (const t of targets) {
    if (!isGuid(t.targetId) || !isGuid(t.offerId) || !isInt(t.specialPriceMinor) || t.specialPriceMinor <= 0
        || !isCurrency(t.currency)) return false;
    if (t.currency.trim().toUpperCase() !== documentCurrency) return false;
  }
  if (new Set(targets.map(t => t.targetId)).size !== targets.length
      || new Set(targets.map(t => t.offerId)).size !== targets.length) return false;
  if (combos.some(c => !isGuid(c.combinationItemId) || !isGuid(c.productId)
      || !isIntIn(c.requiredQuantity, 1, Number.MAX_SAFE_INTEGER))) return false;
  if (new Set(combos.map(c => c.combinationItemId)).size !== combos.length
      || new Set(combos.map(c => c.productId)).size !== combos.length) return false;
  if (new Set(shipping.map(s => s.trim())).size !== shipping.length) return false;
  if (caps.some(c => c.benefitId !== benefit.benefitId || typeof c.unit !== "string" || !c.unit.trim()
      || (c.capAmount !== null && !isIntIn(c.capAmount, 0, Number.MAX_SAFE_INTEGER)))) return false;
  if (new Set(caps.map(c => c.unit)).size !== caps.length) return false;
  if (benefit.form === "single") {
    if (tiers.length > 0) return false;
    switch (benefit.family) {
      case "gift_product":
        if (gifts.length < 1 || gifts.length > 20 || targets.length > 0 || combos.length > 0 || shipping.length > 0) return false;
        break;
      case "gift_choice":
        if (gifts.length < 1 || gifts.length > 20 || benefit.chooseCount !== 1
            || gifts.some(g => g.quantity !== 1) || targets.length > 0 || combos.length > 0 || shipping.length > 0) return false;
        break;
      case "gift_bundle":
        if (gifts.length < 1 || gifts.length > 20 || gifts.some(g => g.rowKind !== "bundle")
            || targets.length > 0 || combos.length > 0 || shipping.length > 0) return false;
        break;
      case "set_price":
        if (benefit.setPriceVariant === "unit") {
          if (targets.length < 1 || targets.length > 60 || gifts.length > 0 || combos.length > 0 || shipping.length > 0) return false;
        } else if (benefit.setPriceVariant === "bundle") {
          if (targets.length > 0 || gifts.length > 0 || combos.length > 0 || shipping.length > 0
              || !isGuid(benefit.bundleId) || !isIntIn(benefit.bundleRevision, 1, Number.MAX_SAFE_INTEGER)) return false;
        } else return false;
        break;
      case "shipping_discount":
        if (benefit.shippingMethodScope === "selected") {
          if (shipping.length < 1 || shipping.length > 200) return false;
        } else if (shipping.length > 0) return false;
        if (gifts.length > 0 || targets.length > 0 || combos.length > 0) return false;
        if (!listed(contractShippingKinds, benefit.shippingDiscountKind)) return false;
        break;
      case "fixed_amount_off":
        if (benefit.fixedMode === "repeating_combination") {
          if (combos.length < 1 || combos.length > 50) return false;
        } else if (combos.length > 0) return false;
        if (gifts.length > 0 || targets.length > 0 || shipping.length > 0) return false;
        break;
      case "percentage_off":
      case "cashback":
      case "loyalty_points":
        if (gifts.length > 0 || targets.length > 0 || combos.length > 0 || shipping.length > 0) return false;
        break;
      default:
        return false;
    }
  } else if (benefit.form === "tiered") {
    if (gifts.length > 0 || targets.length > 0 || combos.length > 0 || shipping.length > 0) return false;
    if (!validateTiers(tiers, benefit.tierBasis)) return false;
  } else return false;
  if (!benefit.form || !benefit.family) return false;
  if (benefit.form === "tiered" && !listed(contractTierModes, benefit.tierMode)) return false;
  return true;
}

function validateValuations(benefit: CampaignContractBenefitInput): boolean {
  const seen = new Set<string>();
  const giftRows = new Set(benefit.giftItems.map(g => g.rowId));
  const tierGifts = new Set(benefit.tiers.flatMap(t => t.gifts.map(g => g.rowId)));
  const usedGiftItems = new Set<string>();
  const usedTierGifts = new Set<string>();
  for (const v of benefit.giftValuations) {
    if (!isGuid(v.valuationId) || seen.has(v.valuationId) || v.benefitId !== benefit.benefitId) return false;
    seen.add(v.valuationId);
    if ((v.giftItemId !== null) === (v.tierGiftId !== null)) return false;
    if (v.giftItemId !== null) {
      if (!isGuid(v.giftItemId) || !giftRows.has(v.giftItemId) || usedGiftItems.has(v.giftItemId)) return false;
      usedGiftItems.add(v.giftItemId);
    }
    if (v.tierGiftId !== null) {
      if (!isGuid(v.tierGiftId) || !tierGifts.has(v.tierGiftId) || usedTierGifts.has(v.tierGiftId)) return false;
      usedTierGifts.add(v.tierGiftId);
    }
    if (v.status === "pending_supplier") {
      if (v.authority !== null || v.authorityPartyId !== null || v.valuationBasis !== null || v.amountMinor !== null
          || v.currency !== null || v.validityDays !== null || v.agreementRef !== null
          || v.approvedAt !== null || v.approvedByPartyId !== null) return false;
    } else if (v.status === "valued") {
      if (!listed(contractValuationAuthorities, v.authority) || !listed(contractValuationBases, v.valuationBasis)
          || !isInt(v.amountMinor) || v.amountMinor <= 0 || !isCurrency(v.currency)) return false;
    } else return false;
  }
  return true;
}

/** Client-side mirror of the frozen server draft rules; the Host remains the authority. */
export function validateContractDraftInput(input: {
  name: string; effectiveFrom: string; effectiveTo: string | null; market: string;
  document: CampaignContractDocument;
}): boolean {
  const name = input.name.trim();
  if (!name || name.length > 256) return false;
  if (!isInstant(input.effectiveFrom)) return false;
  if (input.effectiveTo !== null
      && (!isInstant(input.effectiveTo) || Date.parse(input.effectiveTo) <= Date.parse(input.effectiveFrom))) {
    return false;
  }
  if (input.market.trim().length > 16) return false;
  const d = input.document;
  if (!/^[A-Z]{3}$/.test(d.currency)) return false;
  if (d.participationDeadline !== null && !isInstant(d.participationDeadline)) return false;
  if (d.benefits.length === 0) return false;
  const benefitIds = new Set(d.benefits.map(b => b.benefitId));
  if (benefitIds.size !== d.benefits.length || [...benefitIds].some(id => !isGuid(id))) return false;
  for (const b of d.benefits) {
    if (b.family === "percentage_off" && b.form === "single") {
      if (!isIntIn(b.percentageBps, 0, 10000) || b.amountMinor !== null || b.fixedMode !== null
          || b.receiptMode !== "once") return false;
    } else if (b.family === "fixed_amount_off" && b.form === "single") {
      if (!isInt(b.amountMinor) || b.amountMinor <= 0 || b.percentageBps !== null
          || !listed(contractFixedModes, b.fixedMode)) return false;
      const expected = b.fixedMode === "repeating_combination" ? "repeating" : "once";
      if (b.receiptMode !== expected) return false;
    }
    if (!validateBenefit(b, d.currency)) return false;
    if (!validateValuations(b)) return false;
  }
  const plans = d.fundingPlans;
  if (plans.filter(p => p.planScope === "campaign_default").length !== 1) return false;
  if (new Set(plans.map(p => p.planId)).size !== plans.length) return false;
  const overrideBenefits = plans.filter(p => p.planScope === "benefit_override").map(p => p.benefitId);
  if (new Set(overrideBenefits).size !== overrideBenefits.length) return false;
  for (const p of plans) {
    if (!listed(contractPlanModes, p.mode) || !isGuid(p.planId)) return false;
    if (p.planScope === "campaign_default" && p.benefitId !== null) return false;
    if (p.planScope === "benefit_override" && (p.benefitId === null || !benefitIds.has(p.benefitId))) return false;
    if (p.planScope !== "campaign_default" && p.planScope !== "benefit_override") return false;
    if (!validatePlan(p)) return false;
  }
  const l = d.limits;
  if (!l) return false;
  if (!listed(contractBudgetModes, l.budgetMode)) return false;
  const capOk = l.budgetMode === "unlimited"
    ? l.budgetCapMinor === null
    : isIntIn(l.budgetCapMinor, 0, Number.MAX_SAFE_INTEGER);
  if (!capOk) return false;
  if (!isNullableIntIn(l.maxCampaignOrders, 0) || !isNullableIntIn(l.maxUsesPerCustomer, 0)
      || !isNullableIntIn(l.maxMonetaryPerOrderMinor, 0)) return false;
  if (!listed(contractPeriods, l.perCustomerPeriod || "campaign")) return false;
  const claim = l.claimPolicy || "auto";
  if (!listed(contractClaimPolicies, claim)) return false;
  const coupon = (l.couponCode ?? "").trim().toUpperCase();
  if (claim === "auto" && coupon.length > 0) return false;
  if (claim === "code" && (coupon.length === 0 || coupon.length > 64 || /\s/.test(coupon))) return false;
  const funders = l.funderLimits;
  if (new Set(funders.map(f => f.limitId)).size !== funders.length) return false;
  let platforms = 0;
  let sellerWithoutParty = 0;
  const sellerIds = new Set<string>();
  const partnerIds = new Set<string>();
  for (const f of funders) {
    if (!listed(contractFunderKinds, f.funderKind) || !isGuid(f.limitId)) return false;
    if (f.partyId !== null && !isGuid(f.partyId)) return false;
    if (f.capMinor !== null && !isIntIn(f.capMinor, 0, Number.MAX_SAFE_INTEGER)) return false;
    if (f.funderKind === "platform") {
      if (f.partyId !== null) return false;
      platforms++;
    } else if (f.funderKind === "seller") {
      if (f.partyId === null) sellerWithoutParty++;
      else if (sellerIds.has(f.partyId)) return false;
      else sellerIds.add(f.partyId);
    } else if (f.partyId === null || partnerIds.has(f.partyId)) {
      return false;
    } else {
      partnerIds.add(f.partyId);
    }
  }
  return platforms <= 1 && sellerWithoutParty <= 1;
}

/** Effective funding authority for a gift valuation, derived from the benefit's plan just like the Host. */
export function expectedValuationAuthority(document: CampaignContractDocument, benefitId: string): "marketplace" | "supplier" {
  const plan = document.fundingPlans.find(p => p.planScope === "benefit_override" && p.benefitId === benefitId)
    ?? document.fundingPlans.find(p => p.planScope === "campaign_default");
  const marketplaceFunds = (plan?.allocations ?? []).some(allocation =>
    allocation.partyType === "platform" && (plan?.mode === "shared" ? (allocation.shareBps ?? 0) > 0 : true));
  return marketplaceFunds ? "marketplace" : "supplier";
}

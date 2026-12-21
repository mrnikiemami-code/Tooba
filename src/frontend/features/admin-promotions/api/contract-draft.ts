import type {
  CampaignContractBenefitInput, CampaignContractDocument, CampaignContractFundingAllocationInput,
  CampaignContractFundingPlanInput, CampaignContractLifecycle, CampaignContractLimitsInput,
  CampaignContractSnapshot,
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

/** Only plain single-benefit percentage/fixed rows are editable in this form; richer rows are preserved verbatim. */
export function isEditableSingleBenefit(benefit: CampaignContractBenefitInput): boolean {
  return benefit.form === "single" && benefit.receiptMode === "once"
    && (benefit.family === "percentage_off"
      || (benefit.family === "fixed_amount_off" && (benefit.fixedMode === "total" || benefit.fixedMode === "per_unit")))
    && benefit.giftItems.length === 0 && benefit.setPriceTargets.length === 0
    && benefit.combinationItems.length === 0 && benefit.shippingMethods.length === 0
    && benefit.tiers.length === 0 && benefit.caps.length === 0 && benefit.giftValuations.length === 0;
}

export function newContractBenefit(family: "percentage_off" | "fixed_amount_off"): CampaignContractBenefitInput {
  return {
    benefitId: crypto.randomUUID(), form: "single", family, tierBasis: null, tierMode: null,
    quantityPrecision: null, receiptMode: "once", repeatStep: null, repeatCap: null,
    percentageBps: family === "percentage_off" ? 1000 : null,
    amountMinor: family === "fixed_amount_off" ? 1000 : null,
    fixedMode: family === "fixed_amount_off" ? "total" : null,
    setPriceVariant: null, bundleId: null, bundleRevision: null, bundleCompositionMode: null,
    chooseNCount: null, bundlePriceMinor: null, chooseCount: null, shippingDiscountKind: null,
    shippingMethodScope: null, shippingPercentageBps: null, shippingAmountMinor: null,
    creditVersion: null, creditKind: null, creditPercentageBps: null, creditAmountMinor: null,
    creditExpiryKind: null, creditExpiryDays: null, loyaltyVersion: null, loyaltyAwardMode: null,
    loyaltyFixedPoints: null, loyaltyIncrementMinor: null, loyaltyPointsPerIncrement: null,
    giftItems: [], setPriceTargets: [], combinationItems: [], shippingMethods: [], tiers: [],
    caps: [], giftValuations: [],
  };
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

export function normalizeContractDocumentForSave(document: CampaignContractDocument): CampaignContractDocument {
  const limits = document.limits;
  if (!limits) return document;
  const claim = limits.claimPolicy || "auto";
  const code = (limits.couponCode ?? "").trim().toUpperCase();
  return {
    ...document,
    currency: document.currency.trim().toUpperCase(),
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
    if (b.form !== "single") continue;
    if (b.family === "percentage_off") {
      if (!isIntIn(b.percentageBps, 0, 10000) || b.amountMinor !== null || b.fixedMode !== null
          || b.receiptMode !== "once") return false;
    } else if (b.family === "fixed_amount_off") {
      if (!isInt(b.amountMinor) || b.amountMinor <= 0 || b.percentageBps !== null
          || !listed(contractFixedModes, b.fixedMode)) return false;
      const expected = b.fixedMode === "repeating_combination" ? "repeating" : "once";
      if (b.receiptMode !== expected) return false;
    }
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

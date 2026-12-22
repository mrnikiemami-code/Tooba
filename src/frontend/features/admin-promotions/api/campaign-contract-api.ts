import { CampaignCustomerApiError, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";
import { commercialCampaignCollectionPath } from "./commercial-campaign-api.ts";

export type CampaignContractLifecycle =
  | "draft" | "confirmed" | "published" | "active" | "expired" | "withdrawn" | "superseded";

export const campaignContractLifecycles: readonly CampaignContractLifecycle[] = [
  "draft", "confirmed", "published", "active", "expired", "withdrawn", "superseded",
];

export type CampaignContractGiftRowInput = {
  rowId: string; rowKind: string; offerId: string | null; bundleId: string | null;
  bundleRevision: number | null; quantity: number;
};
export type CampaignContractSetPriceTargetInput = {
  targetId: string; offerId: string; specialPriceMinor: number; currency: string;
};
export type CampaignContractCombinationItemInput = {
  combinationItemId: string; productId: string; requiredQuantity: number;
};
export type CampaignContractTierComponentInput = {
  componentId: string; componentKind: string; percentageBps: number | null; amountMinor: number | null;
};
export type CampaignContractBenefitCapInput = { benefitId: string; unit: string; capAmount: number | null };
export type CampaignContractTierCapInput = {
  capId: string; targetKind: string; componentId: string | null; tierGiftId: string | null;
  unit: string; capAmount: number | null;
};
export type CampaignContractTierInput = {
  tierId: string; basis: string; quantityFrom: number | null; quantityTo: number | null;
  spendFromMinor: number | null; spendToMinor: number | null;
  components: CampaignContractTierComponentInput[]; gifts: CampaignContractGiftRowInput[];
  caps: CampaignContractTierCapInput[];
};
export type CampaignContractGiftValuationInput = {
  valuationId: string; benefitId: string; giftItemId: string | null; tierGiftId: string | null;
  status: string; authority: string | null; authorityPartyId: string | null; valuationBasis: string | null;
  amountMinor: number | null; currency: string | null; validityDays: number | null; agreementRef: string | null;
  approvedAt: string | null; approvedByPartyId: string | null;
};
export type CampaignContractBenefitInput = {
  benefitId: string; form: string; family: string | null; tierBasis: string | null; tierMode: string | null;
  quantityPrecision: number | null; receiptMode: string | null; repeatStep: number | null; repeatCap: number | null;
  percentageBps: number | null; amountMinor: number | null; fixedMode: string | null; setPriceVariant: string | null;
  bundleId: string | null; bundleRevision: number | null; bundleCompositionMode: string | null;
  chooseNCount: number | null; bundlePriceMinor: number | null; chooseCount: number | null;
  shippingDiscountKind: string | null; shippingMethodScope: string | null; shippingPercentageBps: number | null;
  shippingAmountMinor: number | null; creditVersion: number | null; creditKind: string | null;
  creditPercentageBps: number | null; creditAmountMinor: number | null; creditExpiryKind: string | null;
  creditExpiryDays: number | null; loyaltyVersion: number | null; loyaltyAwardMode: string | null;
  loyaltyFixedPoints: number | null; loyaltyIncrementMinor: number | null; loyaltyPointsPerIncrement: number | null;
  giftItems: CampaignContractGiftRowInput[]; setPriceTargets: CampaignContractSetPriceTargetInput[];
  combinationItems: CampaignContractCombinationItemInput[]; shippingMethods: string[];
  tiers: CampaignContractTierInput[]; caps: CampaignContractBenefitCapInput[];
  giftValuations: CampaignContractGiftValuationInput[];
};
export type CampaignContractFundingAllocationInput = {
  allocationId: string; partyType: string; partyId: string | null; shareBps: number | null;
};
export type CampaignContractFundingPlanInput = {
  planId: string; planScope: string; benefitId: string | null; mode: string;
  allocations: CampaignContractFundingAllocationInput[];
};
export type CampaignContractFunderLimitInput = {
  limitId: string; funderKind: string; partyId: string | null; capMinor: number | null;
};
export type CampaignContractLimitsInput = {
  budgetMode: string; budgetCapMinor: number | null; maxCampaignOrders: number | null;
  maxUsesPerCustomer: number | null; perCustomerPeriod: string | null;
  maxMonetaryPerOrderMinor: number | null; claimPolicy: string | null; couponCode: string | null;
  funderLimits: CampaignContractFunderLimitInput[];
};
export type CampaignContractDocument = {
  currency: string; participationDeadline: string | null; benefits: CampaignContractBenefitInput[];
  fundingPlans: CampaignContractFundingPlanInput[]; limits: CampaignContractLimitsInput | null;
};

export type CampaignContractSnapshot = {
  campaignId: string; sellerPartyId: string | null; name: string;
  effectiveFrom: string; effectiveTo: string | null; campaignRevision: number;
  revisionId: string | null; revisionNumber: number; contractVersion: number;
  lifecycle: CampaignContractLifecycle; market: string | null; currency: string | null;
  participationDeadline: string | null; termsFingerprint: string | null;
  createdAt: string | null; confirmedAt: string | null; publishedAt: string | null;
  activatedAt: string | null; endedAt: string | null; withdrawnAt: string | null; supersededAt: string | null;
  document: CampaignContractDocument | null;
  publishBlockers: string[]; activationBlockers: string[];
};
export type CampaignContractSaveInput = {
  expectedRevision: number; name: string; effectiveFrom: string; effectiveTo: string | null;
  market: string | null; document: CampaignContractDocument;
};
export type CampaignContractTransitionInput = {
  expectedRevision: number; revisionId: string; nextStatus: CampaignContractLifecycle; reason: string | null;
};
export type CampaignContractTransitionResult = { snapshot: CampaignContractSnapshot; transitionId: string };
export type CampaignContractValuationApprovalInput = {
  expectedRevision: number; revisionId: string; benefitId: string; authority: string; basis: string;
  amountMinor: number; currency: string; validityDays: number | null; agreementRef: string | null;
};

type Request = (path: string, init: RequestInit) => Promise<Response>;
const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const guid = (v: unknown): v is string => typeof v === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const record = (v: unknown): Record<string, unknown> =>
  v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : invalid();
const instant = (v: unknown): v is string => typeof v === "string"
  && /(?:Z|[+-]\d\d:\d\d)$/i.test(v) && Number.isFinite(Date.parse(v));
const count = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v) && v >= 0;
const int = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v);
const num = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v);
const str = (v: unknown): v is string => typeof v === "string";
const currency = (v: unknown): v is string => typeof v === "string" && /^[A-Z]{3}$/.test(v);
const lifecycle = (v: unknown): v is CampaignContractLifecycle =>
  typeof v === "string" && (campaignContractLifecycles as readonly string[]).includes(v);
const guidOf = (v: unknown): string => guid(v) ? v.toLowerCase() : invalid();
const nullableGuid = (v: unknown): string | null => v == null ? null : guidOf(v);
const stringOf = (v: unknown): string => str(v) ? v : invalid();
const nullableString = (v: unknown): string | null => v == null ? null : stringOf(v);
const nullableInt = (v: unknown): number | null => v == null ? null : int(v) ? v : invalid();
const nullableNum = (v: unknown): number | null => v == null ? null : num(v) ? v : invalid();
const nullableInstant = (v: unknown): string | null => v == null ? null : instant(v) ? v : invalid();
const array = (v: unknown): unknown[] => Array.isArray(v) ? v : invalid();

function readGiftRow(raw: unknown): CampaignContractGiftRowInput {
  const g = record(raw);
  return {
    rowId: guidOf(g.rowId), rowKind: stringOf(g.rowKind), offerId: nullableGuid(g.offerId),
    bundleId: nullableGuid(g.bundleId), bundleRevision: nullableInt(g.bundleRevision),
    quantity: num(g.quantity) ? g.quantity : invalid(),
  };
}
function readSetPriceTarget(raw: unknown): CampaignContractSetPriceTargetInput {
  const t = record(raw);
  return {
    targetId: guidOf(t.targetId), offerId: guidOf(t.offerId),
    specialPriceMinor: int(t.specialPriceMinor) ? t.specialPriceMinor : invalid(),
    currency: currency(t.currency) ? t.currency : invalid(),
  };
}
function readCombinationItem(raw: unknown): CampaignContractCombinationItemInput {
  const c = record(raw);
  return {
    combinationItemId: guidOf(c.combinationItemId), productId: guidOf(c.productId),
    requiredQuantity: int(c.requiredQuantity) ? c.requiredQuantity : invalid(),
  };
}
function readTierComponent(raw: unknown): CampaignContractTierComponentInput {
  const c = record(raw);
  return {
    componentId: guidOf(c.componentId), componentKind: stringOf(c.componentKind),
    percentageBps: nullableInt(c.percentageBps), amountMinor: nullableInt(c.amountMinor),
  };
}
function readBenefitCap(raw: unknown): CampaignContractBenefitCapInput {
  const c = record(raw);
  return { benefitId: guidOf(c.benefitId), unit: stringOf(c.unit), capAmount: nullableInt(c.capAmount) };
}
function readTierCap(raw: unknown): CampaignContractTierCapInput {
  const c = record(raw);
  return {
    capId: guidOf(c.capId), targetKind: stringOf(c.targetKind), componentId: nullableGuid(c.componentId),
    tierGiftId: nullableGuid(c.tierGiftId), unit: stringOf(c.unit), capAmount: nullableInt(c.capAmount),
  };
}
function readTier(raw: unknown): CampaignContractTierInput {
  const t = record(raw);
  return {
    tierId: guidOf(t.tierId), basis: stringOf(t.basis), quantityFrom: nullableNum(t.quantityFrom),
    quantityTo: nullableNum(t.quantityTo), spendFromMinor: nullableInt(t.spendFromMinor),
    spendToMinor: nullableInt(t.spendToMinor), components: array(t.components).map(readTierComponent),
    gifts: array(t.gifts).map(readGiftRow), caps: array(t.caps).map(readTierCap),
  };
}
function readGiftValuation(raw: unknown): CampaignContractGiftValuationInput {
  const v = record(raw);
  return {
    valuationId: guidOf(v.valuationId), benefitId: guidOf(v.benefitId), giftItemId: nullableGuid(v.giftItemId),
    tierGiftId: nullableGuid(v.tierGiftId), status: stringOf(v.status), authority: nullableString(v.authority),
    authorityPartyId: nullableGuid(v.authorityPartyId), valuationBasis: nullableString(v.valuationBasis),
    amountMinor: nullableInt(v.amountMinor), currency: v.currency == null ? null : currency(v.currency) ? v.currency : invalid(),
    validityDays: nullableInt(v.validityDays), agreementRef: nullableString(v.agreementRef),
    approvedAt: nullableInstant(v.approvedAt), approvedByPartyId: nullableGuid(v.approvedByPartyId),
  };
}
function readBenefit(raw: unknown): CampaignContractBenefitInput {
  const b = record(raw);
  return {
    benefitId: guidOf(b.benefitId), form: stringOf(b.form), family: nullableString(b.family),
    tierBasis: nullableString(b.tierBasis), tierMode: nullableString(b.tierMode),
    quantityPrecision: nullableInt(b.quantityPrecision), receiptMode: nullableString(b.receiptMode),
    repeatStep: nullableNum(b.repeatStep), repeatCap: nullableInt(b.repeatCap),
    percentageBps: nullableInt(b.percentageBps), amountMinor: nullableInt(b.amountMinor),
    fixedMode: nullableString(b.fixedMode), setPriceVariant: nullableString(b.setPriceVariant),
    bundleId: nullableGuid(b.bundleId), bundleRevision: nullableInt(b.bundleRevision),
    bundleCompositionMode: nullableString(b.bundleCompositionMode), chooseNCount: nullableInt(b.chooseNCount),
    bundlePriceMinor: nullableInt(b.bundlePriceMinor), chooseCount: nullableInt(b.chooseCount),
    shippingDiscountKind: nullableString(b.shippingDiscountKind),
    shippingMethodScope: nullableString(b.shippingMethodScope),
    shippingPercentageBps: nullableInt(b.shippingPercentageBps), shippingAmountMinor: nullableInt(b.shippingAmountMinor),
    creditVersion: nullableInt(b.creditVersion), creditKind: nullableString(b.creditKind),
    creditPercentageBps: nullableInt(b.creditPercentageBps), creditAmountMinor: nullableInt(b.creditAmountMinor),
    creditExpiryKind: nullableString(b.creditExpiryKind), creditExpiryDays: nullableInt(b.creditExpiryDays),
    loyaltyVersion: nullableInt(b.loyaltyVersion), loyaltyAwardMode: nullableString(b.loyaltyAwardMode),
    loyaltyFixedPoints: nullableInt(b.loyaltyFixedPoints), loyaltyIncrementMinor: nullableInt(b.loyaltyIncrementMinor),
    loyaltyPointsPerIncrement: nullableInt(b.loyaltyPointsPerIncrement),
    giftItems: array(b.giftItems).map(readGiftRow), setPriceTargets: array(b.setPriceTargets).map(readSetPriceTarget),
    combinationItems: array(b.combinationItems).map(readCombinationItem),
    shippingMethods: array(b.shippingMethods).map(stringOf), tiers: array(b.tiers).map(readTier),
    caps: array(b.caps).map(readBenefitCap), giftValuations: array(b.giftValuations).map(readGiftValuation),
  };
}
function readAllocation(raw: unknown): CampaignContractFundingAllocationInput {
  const a = record(raw);
  return {
    allocationId: guidOf(a.allocationId), partyType: stringOf(a.partyType), partyId: nullableGuid(a.partyId),
    shareBps: nullableInt(a.shareBps),
  };
}
function readFundingPlan(raw: unknown): CampaignContractFundingPlanInput {
  const p = record(raw);
  return {
    planId: guidOf(p.planId), planScope: stringOf(p.planScope), benefitId: nullableGuid(p.benefitId),
    mode: stringOf(p.mode), allocations: array(p.allocations).map(readAllocation),
  };
}
function readFunderLimit(raw: unknown): CampaignContractFunderLimitInput {
  const f = record(raw);
  return {
    limitId: guidOf(f.limitId), funderKind: stringOf(f.funderKind), partyId: nullableGuid(f.partyId),
    capMinor: nullableInt(f.capMinor),
  };
}
function readLimits(raw: unknown): CampaignContractLimitsInput {
  const l = record(raw);
  return {
    budgetMode: stringOf(l.budgetMode), budgetCapMinor: nullableInt(l.budgetCapMinor),
    maxCampaignOrders: nullableInt(l.maxCampaignOrders), maxUsesPerCustomer: nullableInt(l.maxUsesPerCustomer),
    perCustomerPeriod: nullableString(l.perCustomerPeriod),
    maxMonetaryPerOrderMinor: nullableInt(l.maxMonetaryPerOrderMinor), claimPolicy: nullableString(l.claimPolicy),
    couponCode: nullableString(l.couponCode), funderLimits: array(l.funderLimits).map(readFunderLimit),
  };
}
function readDocument(raw: unknown): CampaignContractDocument {
  const d = record(raw);
  return {
    currency: currency(d.currency) ? d.currency : invalid(),
    participationDeadline: nullableInstant(d.participationDeadline),
    benefits: array(d.benefits).map(readBenefit),
    fundingPlans: array(d.fundingPlans).map(readFundingPlan),
    limits: d.limits == null ? null : readLimits(d.limits),
  };
}
function readSnapshot(raw: unknown): CampaignContractSnapshot {
  const s = record(raw);
  const revisionNumber = count(s.revisionNumber) ? s.revisionNumber : invalid();
  const revisionId = nullableGuid(s.revisionId);
  if ((revisionNumber === 0) !== (revisionId === null)) return invalid();
  if (!guid(s.campaignId) || typeof s.name !== "string" || !instant(s.effectiveFrom)
      || (s.effectiveTo != null && !instant(s.effectiveTo)) || !count(s.campaignRevision)
      || !count(s.contractVersion) || !lifecycle(s.lifecycle)
      || (s.sellerPartyId != null && !guid(s.sellerPartyId))
      || (s.market != null && !str(s.market)) || (s.currency != null && !currency(s.currency))
      || (s.termsFingerprint != null && (typeof s.termsFingerprint !== "string"
        || !/^[0-9a-f]{64}$/.test(s.termsFingerprint)))) return invalid();
  const blockers = (v: unknown) => array(v).map(stringOf);
  return {
    campaignId: s.campaignId.toLowerCase(), sellerPartyId: nullableGuid(s.sellerPartyId), name: s.name,
    effectiveFrom: s.effectiveFrom, effectiveTo: nullableInstant(s.effectiveTo),
    campaignRevision: s.campaignRevision, revisionId, revisionNumber,
    contractVersion: s.contractVersion, lifecycle: s.lifecycle,
    market: nullableString(s.market), currency: s.currency == null ? null : s.currency,
    participationDeadline: nullableInstant(s.participationDeadline),
    termsFingerprint: s.termsFingerprint == null ? null : s.termsFingerprint as string,
    createdAt: nullableInstant(s.createdAt), confirmedAt: nullableInstant(s.confirmedAt),
    publishedAt: nullableInstant(s.publishedAt), activatedAt: nullableInstant(s.activatedAt),
    endedAt: nullableInstant(s.endedAt), withdrawnAt: nullableInstant(s.withdrawnAt),
    supersededAt: nullableInstant(s.supersededAt),
    document: s.document == null ? null : readDocument(s.document),
    publishBlockers: blockers(s.publishBlockers), activationBlockers: blockers(s.activationBlockers),
  };
}

/** Authorized S11 campaign contract client; the Host resolves identity, supplier and partner facts, never the client. */
export function createCampaignContractApi(owner: CampaignCustomerOwner, request: Request) {
  const base = commercialCampaignCollectionPath(owner);
  const contractPath = (campaignId: string) => {
    if (!guid(campaignId)) throw new RangeError("invalid-campaign-id");
    return base + "/" + campaignId.toLowerCase() + "/contract";
  };
  async function send(path: string, init: RequestInit) {
    let response: Response;
    try { response = await request(path, init); }
    catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
    }
    if (response.status !== 200) return invalid();
    return data;
  }
  const headers = { Accept: "application/json", "Content-Type": "application/json" };
  return {
    async read(campaignId: string): Promise<CampaignContractSnapshot> {
      const snapshot = readSnapshot(await send(contractPath(campaignId), {
        method: "GET", headers: { Accept: "application/json" },
      }));
      if (snapshot.campaignId !== campaignId.toLowerCase()) return invalid();
      return snapshot;
    },
    async save(campaignId: string, input: CampaignContractSaveInput): Promise<CampaignContractSnapshot> {
      if (!count(input.expectedRevision) || input.expectedRevision < 1
          || typeof input.name !== "string" || !input.name.trim() || input.name.trim().length > 256
          || !instant(input.effectiveFrom)
          || (input.effectiveTo !== null && (!instant(input.effectiveTo)
            || Date.parse(input.effectiveTo) <= Date.parse(input.effectiveFrom)))
          || (input.market !== null && (typeof input.market !== "string" || !input.market.trim()
            || input.market.trim().length > 16))) throw new RangeError("invalid-campaign-contract-input");
      const document = readDocument(input.document);
      const body = {
        expectedRevision: input.expectedRevision, name: input.name.trim(),
        effectiveFrom: new Date(input.effectiveFrom).toISOString(),
        effectiveTo: input.effectiveTo === null ? null : new Date(input.effectiveTo).toISOString(),
        market: input.market === null ? null : input.market.trim(), document,
      };
      const snapshot = readSnapshot(await send(contractPath(campaignId), {
        method: "PUT", headers, body: JSON.stringify(body),
      }));
      if (snapshot.campaignId !== campaignId.toLowerCase() || snapshot.revisionId === null
          || snapshot.campaignRevision !== input.expectedRevision + 1 || snapshot.lifecycle !== "draft") return invalid();
      return snapshot;
    },
    async transition(campaignId: string, input: CampaignContractTransitionInput): Promise<CampaignContractTransitionResult> {
      if (!count(input.expectedRevision) || input.expectedRevision < 1 || !guid(input.revisionId)
          || !lifecycle(input.nextStatus)
          || (input.reason !== null && (typeof input.reason !== "string" || input.reason.trim().length > 256)))
        throw new RangeError("invalid-campaign-contract-transition");
      const result = record(await send(contractPath(campaignId) + "/transitions", {
        method: "POST", headers,
        body: JSON.stringify({ expectedRevision: input.expectedRevision,
          revisionId: input.revisionId.toLowerCase(), nextStatus: input.nextStatus,
          reason: input.reason === null ? null : input.reason.trim() }),
      }));
      const snapshot = readSnapshot(result.snapshot);
      if (!guid(result.transitionId) || snapshot.campaignId !== campaignId.toLowerCase()
          || snapshot.revisionId !== input.revisionId.toLowerCase()
          || snapshot.lifecycle !== input.nextStatus
          || snapshot.campaignRevision !== input.expectedRevision + 1) return invalid();
      return { snapshot, transitionId: (result.transitionId as string).toLowerCase() };
    },
    async approveValuation(campaignId: string, valuationId: string,
        input: CampaignContractValuationApprovalInput): Promise<CampaignContractSnapshot> {
      if (!count(input.expectedRevision) || input.expectedRevision < 1 || !guid(input.revisionId)
          || !guid(input.benefitId) || !guid(valuationId)
          || (input.authority !== "marketplace" && input.authority !== "supplier")
          || (input.basis !== "per_unit" && input.basis !== "per_package")
          || !int(input.amountMinor) || input.amountMinor <= 0 || !currency(input.currency)
          || (input.validityDays !== null && (!int(input.validityDays) || input.validityDays < 1))
          || (input.agreementRef !== null && (typeof input.agreementRef !== "string"
            || input.agreementRef.trim().length > 128))) throw new RangeError("invalid-campaign-contract-valuation");
      const body = {
        expectedRevision: input.expectedRevision, revisionId: input.revisionId.toLowerCase(),
        benefitId: input.benefitId.toLowerCase(), authority: input.authority, basis: input.basis,
        amountMinor: input.amountMinor, currency: input.currency.toUpperCase(), validityDays: input.validityDays,
        agreementRef: input.agreementRef === null ? null : (input.agreementRef.trim() || null),
      };
      const snapshot = readSnapshot(await send(contractPath(campaignId) + "/valuations/"
        + valuationId.toLowerCase() + "/approval", { method: "POST", headers, body: JSON.stringify(body) }));
      if (snapshot.campaignId !== campaignId.toLowerCase() || snapshot.revisionId !== input.revisionId.toLowerCase()
          || snapshot.campaignRevision !== input.expectedRevision + 1 || snapshot.lifecycle !== "draft") return invalid();
      return snapshot;
    },
  };
}

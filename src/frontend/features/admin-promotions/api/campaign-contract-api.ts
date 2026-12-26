import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";
import { readGiftCommitments, type CampaignGiftCommitment } from "./campaign-gift-commitment-api.ts";
import type { CampaignWorkspaceSaveInput } from "./campaign-workspace-api.ts";
import { readBundleRevisionKey } from "./campaign-bundle-revisions.ts";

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
  targetId: string; specialPriceMinor: number; currency: string;
} & ({ targetKind?: "offer" | null; offerId: string; bundleId?: null; bundleRevision?: null }
  | { targetKind: "bundle"; offerId: null; bundleId: string; bundleRevision: number });
/** Complete typed target identity; legacy null kind is an ordinary Offer. */
export function campaignSetPriceTargetKey(target: CampaignContractSetPriceTargetInput): string | null {
  if (target.targetKind === "bundle") {
    const bundle = readBundleRevisionKey(target);
    return target.offerId === null && bundle ? "bundle:" + bundle.bundleId + "@" + bundle.bundleRevision : null;
  }
  return (target.targetKind == null || target.targetKind === "offer") && guid(target.offerId)
    && target.bundleId == null && target.bundleRevision == null ? "offer:" + target.offerId.toLowerCase() : null;
}
export type CampaignContractCombinationItemInput = {
  combinationItemId: string; productId: string; requiredQuantity: number;
};
export type CampaignContractTierComponentInput = {
  componentId: string; componentKind: string; percentageBps: number | null; amountMinor: number | null;
};
export type CampaignContractBenefitCapInput = { benefitId: string; unit: string; capAmount: number | null; quantityAmount?: number | null; quantityPrecision?: number | null };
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
  setPriceScopeMode?: string | null; setPriceScopeBinding?: string | null;
  giftItems: CampaignContractGiftRowInput[]; setPriceTargets: CampaignContractSetPriceTargetInput[];
  combinationItems: CampaignContractCombinationItemInput[]; shippingMethods: string[];
  tiers: CampaignContractTierInput[]; caps: CampaignContractBenefitCapInput[];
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

export type CampaignContractProfile = {
  names: Record<string, string> | null; description: string | null; combinableWithCampaigns: boolean;
  allowSellerGiftReplacement: boolean;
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
  localizedNames: Record<string, string> | null; description: string | null;
  combinableWithCampaigns: boolean;
  allowSellerGiftReplacement: boolean;
  giftCommitments?: CampaignGiftCommitment[];
};
export type CampaignContractSaveInput = {
  expectedRevision: number; name: string; effectiveFrom: string; effectiveTo: string | null;
  market: string | null; document: CampaignContractDocument; profile?: CampaignContractProfile | null;
};
export type CampaignContractTransitionInput = {
  expectedRevision: number; revisionId: string; nextStatus: CampaignContractLifecycle; reason: string | null;
};
export type CampaignContractTransitionResult = { snapshot: CampaignContractSnapshot; transitionId: string };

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
// A server exact echo detects historical decimals that the numeric JSON parser cannot represent.
// Keep such a document out of the writable editor instead of saving a rounded value.
const nullableExactQuantity = (v: unknown, exact: unknown): number | null => {
  const value = nullableNum(v);
  if (exact === undefined || (value === null && exact === null)) return value;
  if (value === null || typeof exact !== "string" || String(value) !== exact) return invalid();
  return value;
};
const nullableInstant = (v: unknown): string | null => v == null ? null : instant(v) ? v : invalid();
const array = (v: unknown): unknown[] => Array.isArray(v) ? v : invalid();
const localeKey = /^[A-Za-z0-9_-]{1,32}$/;
const readNames = (v: unknown): Record<string, string> | null => {
  if (v == null) return null;
  const r = record(v);
  const result: Record<string, string> = {};
  for (const [key, value] of Object.entries(r)) {
    if (!localeKey.test(key) || typeof value !== "string" || value.length > 200) return invalid();
    if (value.length > 0) result[key] = value;
  }
  return Object.keys(result).length > 0 ? result : null;
};
const readProfile = (raw: unknown): CampaignContractProfile | null => {
  if (raw == null) return null;
  const p = record(raw);
  const names = readNames(p.names);
  const description = p.description == null ? null : stringOf(p.description);
  if (description !== null && description.length > 2000) return invalid();
  if (p.combinableWithCampaigns != null && typeof p.combinableWithCampaigns !== "boolean") return invalid();
  if (p.allowSellerGiftReplacement != null && typeof p.allowSellerGiftReplacement !== "boolean") return invalid();
  return {
    names, description,
    combinableWithCampaigns: p.combinableWithCampaigns === true,
    allowSellerGiftReplacement: p.allowSellerGiftReplacement === true,
  };
};

function readGiftRow(raw: unknown): CampaignContractGiftRowInput {
  const g = record(raw);
  return {
    rowId: guidOf(g.rowId), rowKind: stringOf(g.rowKind), offerId: nullableGuid(g.offerId),
    bundleId: nullableGuid(g.bundleId), bundleRevision: nullableInt(g.bundleRevision),
    quantity: nullableExactQuantity(g.quantity, g.quantityExact) ?? invalid(),
  };
}
function readSetPriceTarget(raw: unknown): CampaignContractSetPriceTargetInput {
  const t = record(raw);
  const common = { targetId: guidOf(t.targetId),
    specialPriceMinor: int(t.specialPriceMinor) && t.specialPriceMinor > 0 ? t.specialPriceMinor : invalid(),
    currency: currency(t.currency) ? t.currency : invalid() };
  if (t.targetKind === "bundle") {
    const key = readBundleRevisionKey(t);
    if (!key || t.offerId != null) return invalid();
    return { ...common, ...key, targetKind: "bundle", offerId: null };
  }
  if (t.targetKind != null && t.targetKind !== "offer" || t.bundleId != null || t.bundleRevision != null) return invalid();
  return { ...common, offerId: guidOf(t.offerId) };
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
  return { benefitId: guidOf(c.benefitId), unit: stringOf(c.unit), capAmount: nullableInt(c.capAmount),
    ...(c.unit === "quantity" ? { quantityAmount: nullableExactQuantity(c.quantityAmount, c.quantityAmountExact),
      quantityPrecision: nullableInt(c.quantityPrecision) } : {}) };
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
    tierId: guidOf(t.tierId), basis: stringOf(t.basis), quantityFrom: nullableExactQuantity(t.quantityFrom, t.quantityFromExact),
    quantityTo: nullableExactQuantity(t.quantityTo, t.quantityToExact), spendFromMinor: nullableInt(t.spendFromMinor),
    spendToMinor: nullableInt(t.spendToMinor), components: array(t.components).map(readTierComponent),
    gifts: array(t.gifts).map(readGiftRow), caps: array(t.caps).map(readTierCap),
  };
}
function readBenefit(raw: unknown): CampaignContractBenefitInput {
  const b = record(raw);
  return {
    benefitId: guidOf(b.benefitId), form: stringOf(b.form), family: nullableString(b.family),
    tierBasis: nullableString(b.tierBasis), tierMode: nullableString(b.tierMode),
    quantityPrecision: nullableInt(b.quantityPrecision), receiptMode: nullableString(b.receiptMode),
    repeatStep: nullableExactQuantity(b.repeatStep, b.repeatStepExact), repeatCap: nullableInt(b.repeatCap),
    percentageBps: nullableInt(b.percentageBps), amountMinor: nullableInt(b.amountMinor),
    fixedMode: nullableString(b.fixedMode), setPriceVariant: nullableString(b.setPriceVariant),
    setPriceScopeMode: nullableString(b.setPriceScopeMode), setPriceScopeBinding: nullableString(b.setPriceScopeBinding),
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
    caps: array(b.caps).map(readBenefitCap),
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
    ...(s.giftCommitments != null ? { giftCommitments: readGiftCommitments(s.giftCommitments, revisionId) } : {}),
    publishBlockers: blockers(s.publishBlockers), activationBlockers: blockers(s.activationBlockers),
    localizedNames: readNames(s.localizedNames),
    description: s.description == null ? null : stringOf(s.description),
    combinableWithCampaigns: s.combinableWithCampaigns == null ? false
      : typeof s.combinableWithCampaigns === "boolean" ? s.combinableWithCampaigns : invalid(),
    allowSellerGiftReplacement: s.allowSellerGiftReplacement == null ? false
      : typeof s.allowSellerGiftReplacement === "boolean" ? s.allowSellerGiftReplacement : invalid(),
  };
}

/** Authorized S11 campaign contract client; the Host resolves identity, supplier and partner facts, never the client. */
function normalizeSaveInput(input: CampaignContractSaveInput) {
  if (!count(input.expectedRevision) || input.expectedRevision < 1
      || typeof input.name !== "string" || !input.name.trim() || input.name.trim().length > 256
      || !instant(input.effectiveFrom)
      || (input.effectiveTo !== null && (!instant(input.effectiveTo)
        || Date.parse(input.effectiveTo) <= Date.parse(input.effectiveFrom)))
      || (input.market !== null && (typeof input.market !== "string" || !input.market.trim()
        || input.market.trim().length > 16))) throw new RangeError("invalid-campaign-contract-input");
  const document = readDocument(input.document);
  const profile = input.profile == null ? null : readProfile(input.profile);
  if (profile !== null && profile.names !== null) {
    for (const [key, value] of Object.entries(profile.names)) {
      if (!localeKey.test(key) || key.length > 32 || value.length > 200) return invalid();
    }
  }
  return {
    expectedRevision: input.expectedRevision, name: input.name.trim(),
    effectiveFrom: new Date(input.effectiveFrom).toISOString(),
    effectiveTo: input.effectiveTo === null ? null : new Date(input.effectiveTo).toISOString(),
    market: input.market === null ? null : input.market.trim(), document, profile,
  };
}

export function createCampaignContractApi(owner: CampaignCustomerOwner, request: Request) {
  const contractPath = (campaignId: string) => {
    if (!guid(campaignId)) throw new RangeError("invalid-campaign-id");
    return campaignCustomerTreePath({ campaignId: campaignId.toLowerCase(), owner }).replace(/\/customer-targeting$/, "/contract");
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
    async read(campaignId: string, revisionId?: string): Promise<CampaignContractSnapshot> {
      if (revisionId !== undefined && !guid(revisionId)) throw new RangeError("invalid-campaign-contract-revision");
      const path = contractPath(campaignId) + (revisionId ? "?revisionId=" + encodeURIComponent(revisionId) : "");
      const snapshot = readSnapshot(await send(path, {
        method: "GET", headers: { Accept: "application/json" },
      }));
      if (snapshot.campaignId !== campaignId.toLowerCase() || (revisionId && snapshot.revisionId !== revisionId.toLowerCase())) return invalid();
      return snapshot;
    },
    async save(campaignId: string, input: CampaignContractSaveInput): Promise<CampaignContractSnapshot> {
      const body = normalizeSaveInput(input);
      const snapshot = readSnapshot(await send(contractPath(campaignId), {
        method: "PUT", headers, body: JSON.stringify(body),
      }));
      if (snapshot.campaignId !== campaignId.toLowerCase() || snapshot.revisionId === null
          || snapshot.campaignRevision !== input.expectedRevision + 1 || snapshot.lifecycle !== "draft") return invalid();
      return snapshot;
    },
    async saveWorkspace(campaignId: string, input: CampaignWorkspaceSaveInput): Promise<CampaignContractSnapshot> {
      const body = { ...input, ...normalizeSaveInput(input) };
      const snapshot = readSnapshot(await send(contractPath(campaignId) + "/workspace", {
        method: "PUT", headers, body: JSON.stringify(body),
      }));
      if (snapshot.campaignId !== campaignId.toLowerCase() || snapshot.revisionId === null
          || snapshot.campaignRevision <= input.expectedRevision || snapshot.lifecycle !== "draft") return invalid();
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
  };
}

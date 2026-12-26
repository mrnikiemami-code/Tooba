import { sellerParticipationRoleLabel, sellerParticipationStatusLabel } from "../../lib/i18n/seller-participation-messages.ts";
/**
 * کلاینت Host برای صندوق درخواست‌های مشارکت فروشنده.
 * هر خواندن/پاسخ فقط با SellerPartyId مجاز همین Actor است؛ Host مرز را حل می‌کند.
 */

import {
  asNumber,
  asNullableString,
  asString,
  currentActor,
  isDeniedStatus,
  readJson,
  readProp,
  sellerHeaders,
  type HostReadSource,
} from "./seller-api.ts";

import { matchingBundleTerms, readBundleRevisionKeys, readSellerSetPriceTargets, type SellerParticipationBundleKey } from "./seller-participation-bundle-terms.ts";
import { hasRawText, validBenefitCaps, validContractDocument } from "./seller-participation-contract-rules.ts";

import type {
  SellerParticipationGiftRow,
  SellerParticipationTierComponent,
  SellerParticipationBenefitCap,
  SellerParticipationTierCap,
  SellerParticipationTier,
  SellerParticipationBenefit,
} from "./seller-participation-benefit-types.ts";
export type {
  SellerParticipationGiftRow,
  SellerParticipationSetPriceTarget,
  SellerParticipationCombinationItem,
  SellerParticipationTierComponent,
  SellerParticipationBenefitCap,
  SellerParticipationTierCap,
  SellerParticipationTier,
  SellerParticipationBenefit,
} from "./seller-participation-benefit-types.ts";

export interface SellerParticipationInboxRow {
  requestId: string;
  campaignId: string;
  campaignName: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  responseDeadline: string;
  status: string;
  roles: string[];
  createdAt: string;
  respondedAt: string | null;
}

export interface SellerParticipationInboxPage {
  rows: SellerParticipationInboxRow[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface SellerParticipationFundingAllocation {
  allocationId: string;
  partyType: string;
  partyId: string | null;
  shareBps: number | null;
}

export interface SellerParticipationFundingPlan {
  planId: string;
  planScope: string;
  benefitId: string | null;
  mode: string;
  allocations: SellerParticipationFundingAllocation[];
}

export interface SellerParticipationFunderLimit {
  limitId: string;
  funderKind: string;
  partyId: string | null;
  capMinor: number | null;
}

export interface SellerParticipationLimits {
  budgetMode: string;
  budgetCapMinor: number | null;
  maxCampaignOrders: number | null;
  maxUsesPerCustomer: number | null;
  perCustomerPeriod: string | null;
  maxMonetaryPerOrderMinor: number | null;
  claimPolicy: string;
  couponCode: string | null;
  funderLimits: SellerParticipationFunderLimit[];
}

export interface SellerParticipationTermsDocument {
  currency: string;
  participationDeadline: string | null;
  benefits: SellerParticipationBenefit[];
  fundingPlans: SellerParticipationFundingPlan[];
  limits: SellerParticipationLimits | null;
}

export interface SellerParticipationScopeReference {
  selectionSetId: string;
  nodeId: string;
  setRevision: number;
  memberCount: number;
}

export interface SellerParticipationScopeGroup {
  kind: string;
  ids: string[];
  selections?: SellerParticipationScopeReference[];
}

export interface SellerParticipationScopePage {
  page: number;
  pageSize: number;
  ids: string[];
  sellerRelevantIds: string[] | null;
}

export interface SellerParticipationConditionNode {
  kind: string;
  operator: string | null;
  excluding: boolean;
  fact: string | null;
  includeDescendants: boolean;
  memberCount: number;
  children: SellerParticipationConditionNode[];
  productQuantities: { productId: string; requiredQuantity: number }[] | null;
  salePrice: { operator: string; threshold: string; upperThreshold: string | null; currency: string } | null;
  bundleRevisions: SellerParticipationBundleKey[] | null;
}

export interface SellerParticipationConditionSummary {
  mode: string;
  root: SellerParticipationConditionNode | null;
  complete: boolean;
  productLabels: Record<string, Record<string, string>>;
}

export interface SellerParticipationTerms {
  /** Scale frozen by Pricing at confirmation; absent for historical letters. */
  currencyDecimalPlaces?: number | null;
  revisionId: string;
  revisionNumber: number;
  lifecycle: string;
  currency: string;
  market: string | null;
  effectiveFrom: string;
  effectiveTo: string | null;
  participationDeadline: string | null;
  termsFingerprint: string;
  document: SellerParticipationTermsDocument;
  itemScope: SellerParticipationScopeGroup[];
  conditions: SellerParticipationConditionSummary;
}

export interface SellerGiftReplacementShare {
  allocationId: string;
  allocationOrder: number;
  partyType: string;
  partyId: string | null;
  shareBps: number;
  shareAmountMinor: number;
}

export interface SellerGiftReplacementSide {
  revisionId: string;
  benefitId: string;
  tierId: string | null;
  giftRowId: string;
  rowKind: string;
  referenceOfferId: string;
  bundleId: string | null;
  bundleRevision: number | null;
  quantity: number;
  authority: string;
  planId: string;
  market: string;
  currency: string;
  currencyDecimalPlaces: number;
  salesChannel: number;
  priceId: string;
  unitPriceMinor: number;
  totalMinor: number;
  customerChargeMinor: number;
  shares: SellerGiftReplacementShare[];
}

export interface SellerGiftReplacementRow {
  giftRowId: string;
  benefitId: string;
  tierId: string | null;
  rowKind: string;
  referenceOfferId: string;
  bundleId: string | null;
  bundleRevision: number | null;
  quantity: number;
}

export interface SellerGiftReplacementProposal {
  proposalId: string;
  requestId: string;
  campaignId: string;
  campaignRevision: number;
  revisionId: string;
  proposalVersion: number;
  status: string;
  termsFingerprint: string;
  originalTermsFingerprint: string;
  proposedTermsFingerprint: string;
  benefitId: string;
  tierId: string | null;
  giftRowId: string;
  originalRowKind: string;
  originalReferenceOfferId: string;
  originalBundleId: string | null;
  originalBundleRevision: number | null;
  proposedRowKind: string;
  proposedReferenceOfferId: string;
  proposedBundleId: string | null;
  proposedBundleRevision: number | null;
  quantity: number;
  authority: string;
  planId: string;
  market: string;
  currency: string;
  currencyDecimalPlaces: number;
  salesChannel: number;
  proposedPriceId: string;
  proposedUnitPriceMinor: number;
  proposedTotalMinor: number;
  customerChargeMinor: number;
  original: SellerGiftReplacementSide | null;
  proposed: SellerGiftReplacementSide | null;
  responseDeadline: string;
  submittedByPartyId: string;
  submittedAt: string;
  decidedByActorId: string | null;
  decidedAt: string | null;
}

export interface SellerGiftReplacementAgreement {
  agreementId: string;
  proposalId: string;
  requestId: string;
  campaignId: string;
  campaignRevision: number;
  revisionId: string;
  termsFingerprint: string;
  sellerPartyId: string;
  proposalVersion: number;
  benefitId: string;
  tierId: string | null;
  giftRowId: string;
  original: SellerGiftReplacementSide | null;
  proposed: SellerGiftReplacementSide | null;
  approvedByActorId: string;
  approvedAt: string;
}

export interface SellerGiftReplacementQuote {
  requestId: string;
  campaignId: string;
  campaignRevision: number;
  revisionId: string;
  revisionTermsFingerprint: string;
  responseDeadline: string;
  sellerPartyId: string;
  giftRowId: string;
  benefitId: string;
  tierId: string | null;
  original: SellerGiftReplacementSide;
  proposed: SellerGiftReplacementSide;
  originalTermsFingerprint: string;
  proposedTermsFingerprint: string;
  termsFingerprint: string;
}

export interface SellerGiftReplacementSelection {
  giftRowId: string;
  proposedRowKind: "offer" | "bundle";
  proposedReferenceOfferId: string;
  proposedBundleId: string | null;
  proposedBundleRevision: number | null;
}

export interface SellerParticipationLetter extends SellerParticipationInboxRow {
  /** فقط برای گیرندهٔ تأییدشده و تا پیش از مهلت و در وضعیت pending صادق است. */
  canRespond: boolean;
  canAccept: boolean;
  terms: SellerParticipationTerms | null;
  termsStale: boolean;
  allowSellerGiftReplacement: boolean;
  canProposeGiftReplacement: boolean;
  replaceableGiftRows: SellerGiftReplacementRow[];
  pendingGiftReplacement: SellerGiftReplacementProposal | null;
  giftReplacementHistory: SellerGiftReplacementProposal[];
  effectiveGiftReplacement: SellerGiftReplacementAgreement | null;
}

function asRoles(value: unknown): string[] {
  if (!Array.isArray(value)) return [];
  return value.filter((item): item is string => typeof item === "string" && item.length > 0);
}

function asRecord(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

function asRecords(value: unknown): Record<string, unknown>[] {
  return Array.isArray(value)
    ? value.map(asRecord).filter((item): item is Record<string, unknown> => item != null)
    : [];
}

function asNullableNumber(value: unknown): number | null {
  if (value === null || value === undefined || value === "") return null;
  const n = Number(value);
  return Number.isFinite(n) ? n : null;
}

function asStringArray(value: unknown): string[] {
  if (!Array.isArray(value)) return [];
  return value.map((item) => asString(item)).filter((item) => item.length > 0);
}

// Exact readbacks are authoritative; the existing number remains for old letters.
function quantityEcho(item: Record<string, unknown>, key: string, precision?: number): string | null {
  const pascal = key[0].toUpperCase() + key.slice(1);
  const value = readProp(item, key, pascal);
  const echo = readProp(item, key + "Exact", pascal + "Exact");
  if (typeof value !== "number" || !Number.isFinite(value) || value < 0) return null;
  if (typeof echo !== "string" || !/^\d{1,14}(\.\d{1,6})?$/.test(echo) || Number(echo) !== value) return null;
  const [whole, fraction = ""] = echo.split(".");
  const scale = precision ?? fraction.length;
  if (fraction.length > scale || BigInt(whole + fraction.padEnd(scale, "0")) > BigInt(Number.MAX_SAFE_INTEGER)) return null;
  return echo;
}

function precisionOf(value: unknown): number | null {
  return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 6 ? value : null;
}

function mapGiftRow(item: Record<string, unknown>): SellerParticipationGiftRow {
  return {
    rowId: asString(readProp(item, "rowId", "RowId")),
    rowKind: asString(readProp(item, "rowKind", "RowKind")),
    offerId: asNullableString(readProp(item, "offerId", "OfferId")),
    bundleId: asNullableString(readProp(item, "bundleId", "BundleId")),
    bundleRevision: asNullableNumber(readProp(item, "bundleRevision", "BundleRevision")),
    quantity: asNumber(readProp(item, "quantity", "Quantity")),
    quantityExact: quantityEcho(item, "quantity"),
  };
}

function mapTierCap(item: Record<string, unknown>): SellerParticipationTierCap {
  return {
    capId: asString(readProp(item, "capId", "CapId")),
    targetKind: asString(readProp(item, "targetKind", "TargetKind")),
    componentId: asNullableString(readProp(item, "componentId", "ComponentId")),
    tierGiftId: asNullableString(readProp(item, "tierGiftId", "TierGiftId")),
    unit: asString(readProp(item, "unit", "Unit")),
    capAmount: asNullableNumber(readProp(item, "capAmount", "CapAmount")),
  };
}

function mapTierComponent(item: Record<string, unknown>): SellerParticipationTierComponent {
  return {
    componentId: asString(readProp(item, "componentId", "ComponentId")),
    componentKind: asString(readProp(item, "componentKind", "ComponentKind")),
    percentageBps: asNullableNumber(readProp(item, "percentageBps", "PercentageBps")),
    amountMinor: asNullableNumber(readProp(item, "amountMinor", "AmountMinor")),
  };
}

function mapTier(item: Record<string, unknown>): SellerParticipationTier {
  return {
    tierId: asString(readProp(item, "tierId", "TierId")),
    basis: asString(readProp(item, "basis", "Basis")),
    quantityFrom: asNullableNumber(readProp(item, "quantityFrom", "QuantityFrom")),
    quantityTo: asNullableNumber(readProp(item, "quantityTo", "QuantityTo")),
    quantityFromExact: quantityEcho(item, "quantityFrom"),
    quantityToExact: quantityEcho(item, "quantityTo"),
    spendFromMinor: asNullableNumber(readProp(item, "spendFromMinor", "SpendFromMinor")),
    spendToMinor: asNullableNumber(readProp(item, "spendToMinor", "SpendToMinor")),
    components: asRecords(readProp(item, "components", "Components")).map(mapTierComponent),
    gifts: asRecords(readProp(item, "gifts", "Gifts")).map(mapGiftRow),
    caps: asRecords(readProp(item, "caps", "Caps")).map(mapTierCap),
  };
}

function mapBenefitCap(item: Record<string, unknown>): SellerParticipationBenefitCap {
  const rawUnit = readProp(item, "unit", "Unit");
  const unit = asString(rawUnit);
  const rawAmount = readProp(item, "capAmount", "CapAmount");
  const rawQuantity = readProp(item, "quantityAmount", "QuantityAmount");
  const rawPrecision = readProp(item, "quantityPrecision", "QuantityPrecision");
  const quantityPrecision = precisionOf(rawPrecision);
  const quantityAmountExact = quantityPrecision === null ? null : quantityEcho(item, "quantityAmount", quantityPrecision);
  const complete = typeof rawUnit === "string" && (unit === "quantity"
    ? rawAmount == null && quantityPrecision !== null && (rawQuantity == null
        ? readProp(item, "quantityAmountExact", "QuantityAmountExact") == null : quantityAmountExact !== null)
    : ["money", "count", "points"].includes(unit) && rawQuantity == null && rawPrecision == null
      && (rawAmount == null || (typeof rawAmount === "number" && Number.isSafeInteger(rawAmount) && rawAmount >= 0)));
  return {
    benefitId: asString(readProp(item, "benefitId", "BenefitId")), unit,
    capAmount: asNullableNumber(rawAmount), quantityAmount: asNullableNumber(rawQuantity),
    quantityAmountExact, quantityPrecision, complete,
  };
}

function mapBenefit(item: Record<string, unknown>): SellerParticipationBenefit {
  const rawId = readProp(item, "benefitId", "BenefitId");
  const benefitId = asString(rawId);
  const caps = asRecords(readProp(item, "caps", "Caps")).map(mapBenefitCap);
  const rawMode = readProp(item, "setPriceScopeMode", "SetPriceScopeMode");
  const rawBinding = readProp(item, "setPriceScopeBinding", "SetPriceScopeBinding");
  const mode = asNullableString(rawMode);
  const binding = asNullableString(rawBinding);
  const precision = precisionOf(readProp(item, "quantityPrecision", "QuantityPrecision"));
  const targets = readSellerSetPriceTargets(readProp(item, "setPriceTargets", "SetPriceTargets"), rawMode === "items");
  const scopeComplete = rawMode == null ? rawBinding == null
    : rawMode === "items" && typeof rawBinding === "string" && /^[0-9a-f]{64}$/.test(rawBinding);
  const complete = hasRawText(rawId) && targets !== null && validBenefitCaps(item, benefitId, caps) && scopeComplete;
  return {
    complete, setPriceScopeMode: mode, setPriceScopeBinding: binding,
    benefitId,
    form: asString(readProp(item, "form", "Form")),
    family: asString(readProp(item, "family", "Family")),
    tierBasis: asNullableString(readProp(item, "tierBasis", "TierBasis")),
    tierMode: asNullableString(readProp(item, "tierMode", "TierMode")),
    quantityPrecision: precision,
    repeatStepExact: quantityEcho(item, "repeatStep"),
    receiptMode: asNullableString(readProp(item, "receiptMode", "ReceiptMode")),
    repeatStep: asNullableNumber(readProp(item, "repeatStep", "RepeatStep")),
    repeatCap: asNullableNumber(readProp(item, "repeatCap", "RepeatCap")),
    percentageBps: asNullableNumber(readProp(item, "percentageBps", "PercentageBps")),
    amountMinor: asNullableNumber(readProp(item, "amountMinor", "AmountMinor")),
    fixedMode: asNullableString(readProp(item, "fixedMode", "FixedMode")),
    setPriceVariant: asNullableString(readProp(item, "setPriceVariant", "SetPriceVariant")),
    bundleId: asNullableString(readProp(item, "bundleId", "BundleId")),
    bundleRevision: asNullableNumber(readProp(item, "bundleRevision", "BundleRevision")),
    bundleCompositionMode: asNullableString(readProp(item, "bundleCompositionMode", "BundleCompositionMode")),
    chooseNCount: asNullableNumber(readProp(item, "chooseNCount", "ChooseNCount")),
    bundlePriceMinor: asNullableNumber(readProp(item, "bundlePriceMinor", "BundlePriceMinor")),
    chooseCount: asNullableNumber(readProp(item, "chooseCount", "ChooseCount")),
    shippingDiscountKind: asNullableString(readProp(item, "shippingDiscountKind", "ShippingDiscountKind")),
    shippingMethodScope: asNullableString(readProp(item, "shippingMethodScope", "ShippingMethodScope")),
    shippingPercentageBps: asNullableNumber(readProp(item, "shippingPercentageBps", "ShippingPercentageBps")),
    shippingAmountMinor: asNullableNumber(readProp(item, "shippingAmountMinor", "ShippingAmountMinor")),
    creditVersion: asNullableString(readProp(item, "creditVersion", "CreditVersion")),
    creditKind: asNullableString(readProp(item, "creditKind", "CreditKind")),
    creditPercentageBps: asNullableNumber(readProp(item, "creditPercentageBps", "CreditPercentageBps")),
    creditAmountMinor: asNullableNumber(readProp(item, "creditAmountMinor", "CreditAmountMinor")),
    creditExpiryKind: asNullableString(readProp(item, "creditExpiryKind", "CreditExpiryKind")),
    creditExpiryDays: asNullableNumber(readProp(item, "creditExpiryDays", "CreditExpiryDays")),
    loyaltyVersion: asNullableString(readProp(item, "loyaltyVersion", "LoyaltyVersion")),
    loyaltyAwardMode: asNullableString(readProp(item, "loyaltyAwardMode", "LoyaltyAwardMode")),
    loyaltyFixedPoints: asNullableNumber(readProp(item, "loyaltyFixedPoints", "LoyaltyFixedPoints")),
    loyaltyIncrementMinor: asNullableNumber(readProp(item, "loyaltyIncrementMinor", "LoyaltyIncrementMinor")),
    loyaltyPointsPerIncrement: asNullableNumber(readProp(item, "loyaltyPointsPerIncrement", "LoyaltyPointsPerIncrement")),
    giftItems: asRecords(readProp(item, "giftItems", "GiftItems")).map(mapGiftRow),
    setPriceTargets: targets ?? [],
    combinationItems: asRecords(readProp(item, "combinationItems", "CombinationItems")).map((combo) => ({
      combinationItemId: asString(readProp(combo, "combinationItemId", "CombinationItemId")),
      productId: asString(readProp(combo, "productId", "ProductId")),
      requiredQuantity: asNumber(readProp(combo, "requiredQuantity", "RequiredQuantity")),
    })),
    shippingMethods: asStringArray(readProp(item, "shippingMethods", "ShippingMethods")),
    tiers: asRecords(readProp(item, "tiers", "Tiers")).map(mapTier),
    caps,
  };
}

function mapFundingPlan(item: Record<string, unknown>): SellerParticipationFundingPlan {
  return {
    planId: asString(readProp(item, "planId", "PlanId")),
    planScope: asString(readProp(item, "planScope", "PlanScope")),
    benefitId: asNullableString(readProp(item, "benefitId", "BenefitId")),
    mode: asString(readProp(item, "mode", "Mode")),
    allocations: asRecords(readProp(item, "allocations", "Allocations")).map((allocation) => ({
      allocationId: asString(readProp(allocation, "allocationId", "AllocationId")),
      partyType: asString(readProp(allocation, "partyType", "PartyType")),
      partyId: asNullableString(readProp(allocation, "partyId", "PartyId")),
      shareBps: asNullableNumber(readProp(allocation, "shareBps", "ShareBps")),
    })),
  };
}

function mapFunderLimit(item: Record<string, unknown>): SellerParticipationFunderLimit {
  return {
    limitId: asString(readProp(item, "limitId", "LimitId")),
    funderKind: asString(readProp(item, "funderKind", "FunderKind")),
    partyId: asNullableString(readProp(item, "partyId", "PartyId")),
    capMinor: asNullableNumber(readProp(item, "capMinor", "CapMinor")),
  };
}

function mapLimits(value: unknown): SellerParticipationLimits | null {
  const item = asRecord(value);
  if (!item) return null;
  return {
    budgetMode: asString(readProp(item, "budgetMode", "BudgetMode")),
    budgetCapMinor: asNullableNumber(readProp(item, "budgetCapMinor", "BudgetCapMinor")),
    maxCampaignOrders: asNullableNumber(readProp(item, "maxCampaignOrders", "MaxCampaignOrders")),
    maxUsesPerCustomer: asNullableNumber(readProp(item, "maxUsesPerCustomer", "MaxUsesPerCustomer")),
    perCustomerPeriod: asNullableString(readProp(item, "perCustomerPeriod", "PerCustomerPeriod")),
    maxMonetaryPerOrderMinor: asNullableNumber(readProp(item, "maxMonetaryPerOrderMinor", "MaxMonetaryPerOrderMinor")),
    claimPolicy: asString(readProp(item, "claimPolicy", "ClaimPolicy")),
    couponCode: asNullableString(readProp(item, "couponCode", "CouponCode")),
    funderLimits: asRecords(readProp(item, "funderLimits", "FunderLimits")).map(mapFunderLimit),
  };
}

function mapConditionNode(value: unknown, currency: string): SellerParticipationConditionNode | null {
  const item = asRecord(value);
  if (!item) return null;
  const kind = asString(readProp(item, "kind", "Kind"));
  if (kind !== "group" && kind !== "predicate") return null;
  const rawChildren = readProp(item, "children", "Children");
  if (!Array.isArray(rawChildren)) return null;
  const children = rawChildren.map(child => mapConditionNode(child, currency));
  if (children.some(child => child === null)) return null;
  const operator = asNullableString(readProp(item, "operator", "Operator"));
  const fact = asNullableString(readProp(item, "fact", "Fact"));
  const memberCount = readProp(item, "memberCount", "MemberCount");
  if (typeof memberCount !== "number" || !Number.isSafeInteger(memberCount) || memberCount < 0) return null;
  const rawQuantities = readProp(item, "productQuantities", "ProductQuantities");
  const rawPrice = readProp(item, "salePrice", "SalePrice");
  const rawBundles = readProp(item, "bundleRevisions", "BundleRevisions");
  const bundleRevisions = fact === "bundle_revision" ? readBundleRevisionKeys(rawBundles) : null;
  if (fact === "bundle_revision" ? !bundleRevisions || kind !== "predicate" || operator !== "in"
      || bundleRevisions.length !== memberCount || readProp(item, "excluding", "Excluding") === true
      || readProp(item, "includeDescendants", "IncludeDescendants") === true
      : rawBundles != null) return null;
  let productQuantities: SellerParticipationConditionNode["productQuantities"] = null;
  let salePrice: SellerParticipationConditionNode["salePrice"] = null;
  if (kind === "group") {
    if (!["all", "any", "not"].includes(operator ?? "") || fact != null
      || (operator !== "all" && children.length === 0) || (operator === "not" && children.length !== 1)) return null;
  } else if (!fact || !operator || children.length !== 0) return null;
  if (fact === "qualifying_product_quantities") {
    const record = asRecord(rawQuantities);
    const rows = record && readProp(record, "rows", "Rows");
    if (kind !== "predicate" || operator !== "gte" || !Array.isArray(rows)
      || rows.length < 1 || rows.length > 40 || rows.length !== memberCount) return null;
    productQuantities = [];
    for (const row of rows) {
      const entry = asRecord(row);
      if (!entry) return null;
      const productId = readProp(entry, "productId", "ProductId");
      const requiredQuantity = readProp(entry, "requiredQuantity", "RequiredQuantity");
      if (typeof productId !== "string" || !scopeGuid(productId) || typeof requiredQuantity !== "number"
        || !Number.isSafeInteger(requiredQuantity) || requiredQuantity < 1 || requiredQuantity > 2147483647
        || productQuantities.some(existing => existing.productId.toLowerCase() === productId.toLowerCase())) return null;
      productQuantities.push({ productId, requiredQuantity });
    }
  } else if (rawQuantities != null) return null;
  if (fact === "offer_sale_price") {
    const price = asRecord(rawPrice);
    if (!price || kind !== "predicate") return null;
    const op = readProp(price, "operator", "Operator");
    const threshold = readProp(price, "threshold", "Threshold");
    const upper = readProp(price, "upperThreshold", "UpperThreshold");
    const priceCurrency = readProp(price, "currency", "Currency");
    const exact = (v: unknown): v is string => typeof v === "string" && /^\d{1,15}(\.\d{1,4})?$/.test(v);
    const scaled = (v: string) => { const [whole, fraction = ""] = v.split("."); return BigInt(whole + fraction.padEnd(4, "0")); };
    if (typeof op !== "string" || op !== operator || !["eq", "ne", "gt", "gte", "lt", "lte", "between"].includes(op)
      || !exact(threshold) || typeof priceCurrency !== "string" || !/^[A-Z]{3}$/.test(priceCurrency) || priceCurrency !== currency) return null;
    if (op === "between" ? !exact(upper) || scaled(upper) < scaled(threshold) : upper != null) return null;
    salePrice = { operator: op, threshold, upperThreshold: typeof upper === "string" ? upper : null, currency: priceCurrency };
  } else if (rawPrice != null) return null;
  return {
    kind, operator, fact, memberCount,
    excluding: readProp(item, "excluding", "Excluding") === true,
    includeDescendants: readProp(item, "includeDescendants", "IncludeDescendants") === true,
    children: children as SellerParticipationConditionNode[],
    productQuantities, salePrice, bundleRevisions,
  };
}

function mapConditions(value: unknown, scope: SellerParticipationScopeGroup[], currency: string): SellerParticipationConditionSummary {
  const item = asRecord(value);
  if (!item) return { mode: "unavailable", root: null, complete: false, productLabels: {} };
  const mode = asString(readProp(item, "mode", "Mode"));
  const rawRoot = readProp(item, "root", "Root");
  if (mode === "all_items" && rawRoot == null && scope.length === 0) return { mode, root: null, complete: true, productLabels: {} };
  const root = mode === "conditions" ? mapConditionNode(rawRoot, currency) : null;
  const productIds = new Set<string>();
  const visit = (node: SellerParticipationConditionNode) => {
    node.productQuantities?.forEach(row => productIds.add(row.productId.toLowerCase()));
    node.children.forEach(visit);
  };
  if (root) visit(root);
  const productLabels: Record<string, Record<string, string>> = {};
  const rawLabels = asRecord(readProp(item, "productLabels", "ProductLabels"));
  for (const [culture, value] of Object.entries(rawLabels ?? {}).slice(0, 32)) {
    const raw = asRecord(value);
    if (!raw || !/^[a-zA-Z0-9-]{1,32}$/.test(culture)) continue;
    const rows = Object.entries(raw).map(([id, title]) => [id.toLowerCase(), title] as const);
    if (rows.length === productIds.size && rows.every(([id, title]) => productIds.has(id) && typeof title === "string" && title.trim()))
      productLabels[culture.toLowerCase()] = Object.fromEntries(rows) as Record<string, string>;
  }
  return { mode, root, complete: root !== null && (productIds.size === 0 || Object.keys(productLabels).length > 0), productLabels };
}

const scopeGuid = (value: string) => /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";

function mapTerms(value: unknown): SellerParticipationTerms | null {
  const item = asRecord(value);
  if (!item) return null;
  const document = asRecord(readProp(item, "document", "Document"));
  const scope: SellerParticipationScopeGroup[] = [];
  for (const group of asRecords(readProp(item, "itemScope", "ItemScope"))) {
    const kind = asString(readProp(group, "kind", "Kind"));
    const rawIds = readProp(group, "ids", "Ids");
    if (Array.isArray(rawIds) && rawIds.length > 20) return null;
    const ids = asStringArray(rawIds);
    const rawSelections = readProp(group, "selections", "Selections");
    if (rawSelections == null) { scope.push({ kind, ids }); continue; }
    if (!Array.isArray(rawSelections)) return null;
    const selections: SellerParticipationScopeReference[] = [];
    for (const raw of rawSelections) {
      const source = asRecord(raw);
      if (!source) return null;
      const selectionSetId = asString(readProp(source, "selectionSetId", "SelectionSetId"));
      const nodeId = asString(readProp(source, "nodeId", "NodeId"));
      const setRevision = readProp(source, "setRevision", "SetRevision");
      const memberCount = readProp(source, "memberCount", "MemberCount");
      if (!scopeGuid(selectionSetId) || !scopeGuid(nodeId) || typeof setRevision !== "number"
          || !Number.isSafeInteger(setRevision) || setRevision < 1 || typeof memberCount !== "number"
          || !Number.isSafeInteger(memberCount) || memberCount < 1 || memberCount > 500000) return null;
      selections.push({ selectionSetId, nodeId, setRevision, memberCount });
    }
    if (new Set(selections.map(x => x.selectionSetId)).size !== selections.length) return null;
    scope.push({ kind, ids, selections });
  }
  if (scope.reduce((sum, group) => sum + group.ids.length, 0) > 20) return null;
  const scale = readProp(item, "currencyDecimalPlaces", "CurrencyDecimalPlaces");
  if (scale != null && (typeof scale !== "number" || !Number.isSafeInteger(scale) || scale < 0 || scale > 4)) return null;
  return {
    currencyDecimalPlaces: typeof scale === "number" ? scale : null,
    revisionId: asString(readProp(item, "revisionId", "RevisionId")),
    revisionNumber: asNumber(readProp(item, "revisionNumber", "RevisionNumber")),
    lifecycle: asString(readProp(item, "lifecycle", "Lifecycle")),
    currency: asString(readProp(item, "currency", "Currency")),
    market: asNullableString(readProp(item, "market", "Market")),
    effectiveFrom: asString(readProp(item, "effectiveFrom", "EffectiveFrom")),
    effectiveTo: asNullableString(readProp(item, "effectiveTo", "EffectiveTo")),
    participationDeadline: asNullableString(readProp(item, "participationDeadline", "ParticipationDeadline")),
    termsFingerprint: asString(readProp(item, "termsFingerprint", "TermsFingerprint")),
    document: {
      currency: asString(readProp(document ?? {}, "currency", "Currency")) || asString(readProp(item, "currency", "Currency")),
      participationDeadline: asNullableString(readProp(document ?? {}, "participationDeadline", "ParticipationDeadline")),
      benefits: asRecords(readProp(document ?? {}, "benefits", "Benefits")).map(mapBenefit),
      fundingPlans: asRecords(readProp(document ?? {}, "fundingPlans", "FundingPlans")).map(mapFundingPlan),
      limits: mapLimits(readProp(document ?? {}, "limits", "Limits")),
    },
    itemScope: scope,
    conditions: mapConditions(readProp(item, "conditions", "Conditions"), scope, asString(readProp(item, "currency", "Currency"))),
  };
}

function readRows(root: Record<string, unknown>): Record<string, unknown>[] {
  const raw = readProp(root, "rows", "Rows");
  return Array.isArray(raw)
    ? raw.filter((item): item is Record<string, unknown> => !!item && typeof item === "object")
    : [];
}

function mapRow(item: Record<string, unknown>): SellerParticipationInboxRow | null {
  const requestId = asString(readProp(item, "requestId", "RequestId"));
  if (!requestId) return null;
  return {
    requestId,
    campaignId: asString(readProp(item, "campaignId", "CampaignId")),
    campaignName: asString(readProp(item, "campaignName", "CampaignName")),
    effectiveFrom: asString(readProp(item, "effectiveFrom", "EffectiveFrom")),
    effectiveTo: asNullableString(readProp(item, "effectiveTo", "EffectiveTo")),
    responseDeadline: asString(readProp(item, "responseDeadline", "ResponseDeadline")),
    status: asString(readProp(item, "status", "Status")),
    roles: asRoles(readProp(item, "roles", "Roles")),
    createdAt: asString(readProp(item, "createdAt", "CreatedAt")),
    respondedAt: asNullableString(readProp(item, "respondedAt", "RespondedAt")),
  };
}

export function mapSellerParticipationInbox(payload: unknown): SellerParticipationInboxPage | null {
  if (!payload || typeof payload !== "object") return null;
  const root = payload as Record<string, unknown>;
  const rows = readRows(root)
    .map(mapRow)
    .filter((row): row is SellerParticipationInboxRow => row != null);
  return {
    rows,
    totalCount: Math.max(0, asNumber(readProp(root, "totalCount", "TotalCount"))),
    page: Math.max(1, asNumber(readProp(root, "page", "Page"), 1)),
    pageSize: Math.max(1, asNumber(readProp(root, "pageSize", "PageSize"), 20)),
  };
}

// A number already rounded by JSON cannot be represented as exact money. Block
// acceptance when an authored monetary field is outside the safe wire range.
function safeMonetaryTerms(document: SellerParticipationTermsDocument): boolean {
  const safe = (value: number | null) => value === null || (Number.isSafeInteger(value) && value >= 0);
  const cap = (item: { unit: string; capAmount: number | null }) => item.unit !== "money" || safe(item.capAmount);
  const benefits = document.benefits.every(benefit =>
    [benefit.amountMinor, benefit.bundlePriceMinor, benefit.shippingAmountMinor,
      benefit.creditAmountMinor, benefit.loyaltyIncrementMinor].every(safe)
    && benefit.setPriceTargets.every(target => safe(target.specialPriceMinor))
    && benefit.caps.every(cap)
    && benefit.tiers.every(tier => [tier.spendFromMinor, tier.spendToMinor].every(safe)
      && tier.components.every(component => safe(component.amountMinor)) && tier.caps.every(cap)));
  const limits = document.limits;
  return benefits && (limits === null || (safe(limits.budgetCapMinor) && safe(limits.maxMonetaryPerOrderMinor)
    && limits.funderLimits.every(limit => safe(limit.capMinor))));
}

const hex64 = (value: unknown): value is string => typeof value === "string" && /^[0-9a-f]{64}$/.test(value);
const guidOrNull = (value: unknown): string | null | undefined => {
  if (value == null) return null;
  return typeof value === "string" && scopeGuid(value) ? value.toLowerCase() : undefined;
};
const moneyMinor = (value: unknown): number | null =>
  typeof value === "number" && Number.isSafeInteger(value) && value >= 0 ? value : null;
const rowKinds = ["offer", "bundle"] as const;
const proposalStatuses = ["pending", "approved", "rejected", "withdrawn", "invalidated"] as const;

function mapGiftReplacementShare(item: Record<string, unknown>): SellerGiftReplacementShare | null {
  const allocationId = asString(readProp(item, "allocationId", "AllocationId"));
  const partyType = asString(readProp(item, "partyType", "PartyType"));
  const shareBps = asNullableNumber(readProp(item, "shareBps", "ShareBps"));
  const shareAmountMinor = moneyMinor(readProp(item, "shareAmountMinor", "ShareAmountMinor"));
  const order = readProp(item, "allocationOrder", "AllocationOrder");
  const partyId = guidOrNull(readProp(item, "partyId", "PartyId"));
  if (!scopeGuid(allocationId) || !partyType || shareBps === null || !Number.isSafeInteger(shareBps)
      || shareBps < 0 || shareBps > 10000 || shareAmountMinor === null || partyId === undefined
      || typeof order !== "number" || !Number.isSafeInteger(order) || order < 0) return null;
  return { allocationId: allocationId.toLowerCase(), allocationOrder: order, partyType,
    partyId, shareBps, shareAmountMinor };
}

function mapGiftReplacementSide(value: unknown): SellerGiftReplacementSide | null {
  const item = asRecord(value);
  if (!item) return null;
  const revisionId = guidOrNull(readProp(item, "revisionId", "RevisionId"));
  const benefitId = guidOrNull(readProp(item, "benefitId", "BenefitId"));
  const tierId = guidOrNull(readProp(item, "tierId", "TierId"));
  const giftRowId = guidOrNull(readProp(item, "giftRowId", "GiftRowId"));
  const rowKind = asString(readProp(item, "rowKind", "RowKind"));
  const referenceOfferId = guidOrNull(readProp(item, "referenceOfferId", "ReferenceOfferId"));
  const bundleId = guidOrNull(readProp(item, "bundleId", "BundleId"));
  const rawRevision = readProp(item, "bundleRevision", "BundleRevision");
  const bundleRevision = rawRevision == null ? null : typeof rawRevision === "number" && Number.isSafeInteger(rawRevision) && rawRevision >= 1 ? rawRevision : undefined;
  const quantity = readProp(item, "quantity", "Quantity");
  const authority = asString(readProp(item, "authority", "Authority"));
  const planId = guidOrNull(readProp(item, "planId", "PlanId"));
  const market = asString(readProp(item, "market", "Market"));
  const currency = asString(readProp(item, "currency", "Currency"));
  const scale = readProp(item, "currencyDecimalPlaces", "CurrencyDecimalPlaces");
  const salesChannel = readProp(item, "salesChannel", "SalesChannel");
  const priceId = guidOrNull(readProp(item, "priceId", "PriceId"));
  const unitPriceMinor = moneyMinor(readProp(item, "unitPriceMinor", "UnitPriceMinor"));
  const totalMinor = moneyMinor(readProp(item, "totalMinor", "TotalMinor"));
  const customerChargeMinor = moneyMinor(readProp(item, "customerChargeMinor", "CustomerChargeMinor"));
  const shares = asRecords(readProp(item, "shares", "Shares")).map(mapGiftReplacementShare);
  if (!revisionId || !benefitId || tierId === undefined || !giftRowId || !rowKinds.includes(rowKind as typeof rowKinds[number])
      || !referenceOfferId || bundleId === undefined || bundleRevision === undefined
      || (rowKind === "bundle" ? !bundleId || bundleRevision === null : bundleId !== null || bundleRevision !== null)
      || typeof quantity !== "number" || !Number.isFinite(quantity) || quantity <= 0 || !authority
      || !planId || !market || !/^[A-Z]{3}$/.test(currency)
      || typeof scale !== "number" || !Number.isSafeInteger(scale) || scale < 0 || scale > 4
      || typeof salesChannel !== "number" || !Number.isSafeInteger(salesChannel)
      || !priceId || unitPriceMinor === null || totalMinor === null || customerChargeMinor === null
      || shares.some(share => share === null)) return null;
  return { revisionId, benefitId, tierId, giftRowId, rowKind, referenceOfferId, bundleId,
    bundleRevision, quantity, authority, planId, market, currency, currencyDecimalPlaces: scale,
    salesChannel, priceId, unitPriceMinor, totalMinor, customerChargeMinor,
    shares: shares as SellerGiftReplacementShare[] };
}

function mapGiftReplacementRow(value: unknown): SellerGiftReplacementRow | null {
  const item = asRecord(value);
  if (!item) return null;
  const giftRowId = guidOrNull(readProp(item, "giftRowId", "GiftRowId"));
  const benefitId = guidOrNull(readProp(item, "benefitId", "BenefitId"));
  const tierId = guidOrNull(readProp(item, "tierId", "TierId"));
  const rowKind = asString(readProp(item, "rowKind", "RowKind"));
  const referenceOfferId = guidOrNull(readProp(item, "referenceOfferId", "ReferenceOfferId"));
  const bundleId = guidOrNull(readProp(item, "bundleId", "BundleId"));
  const rawRevision = readProp(item, "bundleRevision", "BundleRevision");
  const bundleRevision = rawRevision == null ? null : typeof rawRevision === "number" && Number.isSafeInteger(rawRevision) && rawRevision >= 1 ? rawRevision : undefined;
  const quantity = readProp(item, "quantity", "Quantity");
  if (!giftRowId || !benefitId || tierId === undefined || !rowKinds.includes(rowKind as typeof rowKinds[number])
      || !referenceOfferId || bundleId === undefined || bundleRevision === undefined
      || typeof quantity !== "number" || !Number.isFinite(quantity) || quantity <= 0) return null;
  return { giftRowId, benefitId, tierId, rowKind, referenceOfferId, bundleId, bundleRevision, quantity };
}

function mapGiftReplacementProposal(value: unknown): SellerGiftReplacementProposal | null {
  const item = asRecord(value);
  if (!item) return null;
  const proposalId = guidOrNull(readProp(item, "proposalId", "ProposalId"));
  const requestId = guidOrNull(readProp(item, "requestId", "RequestId"));
  const campaignId = guidOrNull(readProp(item, "campaignId", "CampaignId"));
  const revisionId = guidOrNull(readProp(item, "revisionId", "RevisionId"));
  const campaignRevision = readProp(item, "campaignRevision", "CampaignRevision");
  const proposalVersion = readProp(item, "proposalVersion", "ProposalVersion");
  const status = asString(readProp(item, "status", "Status"));
  const termsFingerprint = readProp(item, "termsFingerprint", "TermsFingerprint");
  const originalTermsFingerprint = readProp(item, "originalTermsFingerprint", "OriginalTermsFingerprint");
  const proposedTermsFingerprint = readProp(item, "proposedTermsFingerprint", "ProposedTermsFingerprint");
  const benefitId = guidOrNull(readProp(item, "benefitId", "BenefitId"));
  const tierId = guidOrNull(readProp(item, "tierId", "TierId"));
  const giftRowId = guidOrNull(readProp(item, "giftRowId", "GiftRowId"));
  const originalRowKind = asString(readProp(item, "originalRowKind", "OriginalRowKind"));
  const originalReferenceOfferId = guidOrNull(readProp(item, "originalReferenceOfferId", "OriginalReferenceOfferId"));
  const originalBundleId = guidOrNull(readProp(item, "originalBundleId", "OriginalBundleId"));
  const proposedRowKind = asString(readProp(item, "proposedRowKind", "ProposedRowKind"));
  const proposedReferenceOfferId = guidOrNull(readProp(item, "proposedReferenceOfferId", "ProposedReferenceOfferId"));
  const proposedBundleId = guidOrNull(readProp(item, "proposedBundleId", "ProposedBundleId"));
  const quantity = readProp(item, "quantity", "Quantity");
  const authority = asString(readProp(item, "authority", "Authority"));
  const planId = guidOrNull(readProp(item, "planId", "PlanId"));
  const market = asString(readProp(item, "market", "Market"));
  const currency = asString(readProp(item, "currency", "Currency"));
  const scale = readProp(item, "currencyDecimalPlaces", "CurrencyDecimalPlaces");
  const salesChannel = readProp(item, "salesChannel", "SalesChannel");
  const proposedPriceId = guidOrNull(readProp(item, "proposedPriceId", "ProposedPriceId"));
  const proposedUnitPriceMinor = moneyMinor(readProp(item, "proposedUnitPriceMinor", "ProposedUnitPriceMinor"));
  const proposedTotalMinor = moneyMinor(readProp(item, "proposedTotalMinor", "ProposedTotalMinor"));
  const customerChargeMinor = moneyMinor(readProp(item, "customerChargeMinor", "CustomerChargeMinor"));
  const rawOriginal = readProp(item, "original", "Original");
  const rawProposed = readProp(item, "proposed", "Proposed");
  const original = rawOriginal == null ? null : mapGiftReplacementSide(rawOriginal);
  const proposed = rawProposed == null ? null : mapGiftReplacementSide(rawProposed);
  const responseDeadline = asString(readProp(item, "responseDeadline", "ResponseDeadline"));
  const submittedByPartyId = guidOrNull(readProp(item, "submittedByPartyId", "SubmittedByPartyId"));
  const submittedAt = asString(readProp(item, "submittedAt", "SubmittedAt"));
  const decidedByActorId = guidOrNull(readProp(item, "decidedByActorId", "DecidedByActorId"));
  const decidedAt = asNullableString(readProp(item, "decidedAt", "DecidedAt"));
  const bundleRevision = (key: "original" | "proposed") => {
    const raw = readProp(item, key + "BundleRevision", key[0].toUpperCase() + key.slice(1) + "BundleRevision");
    return raw == null ? null : typeof raw === "number" && Number.isSafeInteger(raw) && raw >= 1 ? raw : undefined;
  };
  const originalBundleRevision = bundleRevision("original");
  const proposedBundleRevision = bundleRevision("proposed");
  if (!proposalId || !requestId || !campaignId || !revisionId
      || typeof campaignRevision !== "number" || !Number.isSafeInteger(campaignRevision) || campaignRevision < 1
      || typeof proposalVersion !== "number" || !Number.isSafeInteger(proposalVersion) || proposalVersion < 1
      || !proposalStatuses.includes(status as typeof proposalStatuses[number])
      || !hex64(termsFingerprint) || !hex64(originalTermsFingerprint) || !hex64(proposedTermsFingerprint)
      || !benefitId || tierId === undefined || !giftRowId
      || !rowKinds.includes(originalRowKind as typeof rowKinds[number])
      || !rowKinds.includes(proposedRowKind as typeof rowKinds[number])
      || !originalReferenceOfferId || originalBundleId === undefined || originalBundleRevision === undefined
      || !proposedReferenceOfferId || proposedBundleId === undefined || proposedBundleRevision === undefined
      || typeof quantity !== "number" || !Number.isFinite(quantity) || quantity <= 0 || !authority
      || !planId || !market || !/^[A-Z]{3}$/.test(currency)
      || typeof scale !== "number" || !Number.isSafeInteger(scale) || scale < 0 || scale > 4
      || typeof salesChannel !== "number" || !Number.isSafeInteger(salesChannel)
      || !proposedPriceId || proposedUnitPriceMinor === null || proposedTotalMinor === null || customerChargeMinor === null
      || (rawOriginal != null && original === null) || (rawProposed != null && proposed === null)
      || (original !== null && (original.giftRowId !== giftRowId || original.benefitId !== benefitId
        || original.rowKind !== originalRowKind || original.referenceOfferId !== originalReferenceOfferId
        || original.quantity !== quantity))
      || (proposed !== null && (proposed.giftRowId !== giftRowId || proposed.benefitId !== benefitId
        || proposed.rowKind !== proposedRowKind || proposed.referenceOfferId !== proposedReferenceOfferId
        || proposed.quantity !== quantity))
      || !responseDeadline || !submittedByPartyId || !submittedAt || decidedByActorId === undefined) return null;
  return { proposalId, requestId, campaignId, campaignRevision, revisionId, proposalVersion, status,
    termsFingerprint, originalTermsFingerprint, proposedTermsFingerprint, benefitId, tierId, giftRowId,
    originalRowKind, originalReferenceOfferId, originalBundleId, originalBundleRevision,
    proposedRowKind, proposedReferenceOfferId, proposedBundleId, proposedBundleRevision,
    quantity, authority, planId, market, currency, currencyDecimalPlaces: scale, salesChannel,
    proposedPriceId, proposedUnitPriceMinor, proposedTotalMinor, customerChargeMinor, original, proposed,
    responseDeadline, submittedByPartyId, submittedAt, decidedByActorId, decidedAt };
}

function mapGiftReplacementAgreement(value: unknown): SellerGiftReplacementAgreement | null {
  const item = asRecord(value);
  if (!item) return null;
  const agreementId = guidOrNull(readProp(item, "agreementId", "AgreementId"));
  const proposalId = guidOrNull(readProp(item, "proposalId", "ProposalId"));
  const requestId = guidOrNull(readProp(item, "requestId", "RequestId"));
  const campaignId = guidOrNull(readProp(item, "campaignId", "CampaignId"));
  const revisionId = guidOrNull(readProp(item, "revisionId", "RevisionId"));
  const campaignRevision = readProp(item, "campaignRevision", "CampaignRevision");
  const termsFingerprint = readProp(item, "termsFingerprint", "TermsFingerprint");
  const sellerPartyId = guidOrNull(readProp(item, "sellerPartyId", "SellerPartyId"));
  const proposalVersion = readProp(item, "proposalVersion", "ProposalVersion");
  const benefitId = guidOrNull(readProp(item, "benefitId", "BenefitId"));
  const tierId = guidOrNull(readProp(item, "tierId", "TierId"));
  const giftRowId = guidOrNull(readProp(item, "giftRowId", "GiftRowId"));
  const rawOriginal = readProp(item, "original", "Original");
  const rawProposed = readProp(item, "proposed", "Proposed");
  const original = rawOriginal == null ? null : mapGiftReplacementSide(rawOriginal);
  const proposed = rawProposed == null ? null : mapGiftReplacementSide(rawProposed);
  const approvedByActorId = guidOrNull(readProp(item, "approvedByActorId", "ApprovedByActorId"));
  const approvedAt = asString(readProp(item, "approvedAt", "ApprovedAt"));
  if (!agreementId || !proposalId || !requestId || !campaignId || !revisionId
      || typeof campaignRevision !== "number" || !Number.isSafeInteger(campaignRevision) || campaignRevision < 1
      || !hex64(termsFingerprint) || !sellerPartyId
      || typeof proposalVersion !== "number" || !Number.isSafeInteger(proposalVersion) || proposalVersion < 1
      || !benefitId || tierId === undefined || !giftRowId
      || (rawOriginal != null && original === null) || (rawProposed != null && proposed === null)
      || !approvedByActorId || !approvedAt) return null;
  return { agreementId, proposalId, requestId, campaignId, campaignRevision, revisionId, termsFingerprint,
    sellerPartyId, proposalVersion, benefitId, tierId, giftRowId, original, proposed, approvedByActorId, approvedAt };
}

function mapGiftReplacementQuote(payload: unknown): SellerGiftReplacementQuote | null {
  const item = asRecord(payload);
  if (!item) return null;
  const requestId = guidOrNull(readProp(item, "requestId", "RequestId"));
  const campaignId = guidOrNull(readProp(item, "campaignId", "CampaignId"));
  const campaignRevision = readProp(item, "campaignRevision", "CampaignRevision");
  const revisionId = guidOrNull(readProp(item, "revisionId", "RevisionId"));
  const revisionTermsFingerprint = readProp(item, "revisionTermsFingerprint", "RevisionTermsFingerprint");
  const responseDeadline = asString(readProp(item, "responseDeadline", "ResponseDeadline"));
  const sellerPartyId = guidOrNull(readProp(item, "sellerPartyId", "SellerPartyId"));
  const giftRowId = guidOrNull(readProp(item, "giftRowId", "GiftRowId"));
  const benefitId = guidOrNull(readProp(item, "benefitId", "BenefitId"));
  const tierId = guidOrNull(readProp(item, "tierId", "TierId"));
  const original = mapGiftReplacementSide(readProp(item, "original", "Original"));
  const proposed = mapGiftReplacementSide(readProp(item, "proposed", "Proposed"));
  const originalTermsFingerprint = readProp(item, "originalTermsFingerprint", "OriginalTermsFingerprint");
  const proposedTermsFingerprint = readProp(item, "proposedTermsFingerprint", "ProposedTermsFingerprint");
  const termsFingerprint = readProp(item, "termsFingerprint", "TermsFingerprint");
  if (!requestId || !campaignId || typeof campaignRevision !== "number" || !Number.isSafeInteger(campaignRevision) || campaignRevision < 1
      || !revisionId || !hex64(revisionTermsFingerprint) || !responseDeadline || !sellerPartyId || !giftRowId || !benefitId
      || tierId === undefined || !original || !proposed || !hex64(originalTermsFingerprint)
      || !hex64(proposedTermsFingerprint) || !hex64(termsFingerprint)) return null;
  return { requestId, campaignId, campaignRevision, revisionId, revisionTermsFingerprint, responseDeadline,
    sellerPartyId, giftRowId, benefitId, tierId, original, proposed, originalTermsFingerprint,
    proposedTermsFingerprint, termsFingerprint };
}

export function mapSellerParticipationLetter(payload: unknown): SellerParticipationLetter | null {
  if (!payload || typeof payload !== "object") return null;
  const item = payload as Record<string, unknown>;
  const row = mapRow(item);
  if (!row) return null;
  const raw = readProp(item, "canRespond", "CanRespond");
  const rawTerms = readProp(item, "terms", "Terms");
  const terms = mapTerms(rawTerms);
  const termsStale = readProp(item, "termsStale", "TermsStale") === true;
  const canRespond = raw === true && !termsStale;
  const allowSellerGiftReplacement = readProp(item, "allowSellerGiftReplacement", "AllowSellerGiftReplacement") === true;
  const rawPending = readProp(item, "pendingGiftReplacement", "PendingGiftReplacement");
  const pendingGiftReplacement = rawPending == null ? null : mapGiftReplacementProposal(rawPending);
  const rawHistory = readProp(item, "giftReplacementHistory", "GiftReplacementHistory");
  const historyRows = rawHistory == null ? [] : Array.isArray(rawHistory) ? rawHistory.map(mapGiftReplacementProposal) : [null];
  const rawEffective = readProp(item, "effectiveGiftReplacement", "EffectiveGiftReplacement");
  const effectiveGiftReplacement = rawEffective == null ? null : mapGiftReplacementAgreement(rawEffective);
  const rawReplaceable = readProp(item, "replaceableGiftRows", "ReplaceableGiftRows");
  const replaceableRows = rawReplaceable == null ? [] : Array.isArray(rawReplaceable) ? rawReplaceable.map(mapGiftReplacementRow) : [null];
  const giftReplacementUnavailable = (rawPending != null && pendingGiftReplacement === null)
    || historyRows.some(historyRow => historyRow === null)
    || (rawEffective != null && effectiveGiftReplacement === null)
    || replaceableRows.some(replaceableRow => replaceableRow === null);
  const canProposeGiftReplacement = canRespond && allowSellerGiftReplacement && pendingGiftReplacement === null
    && !giftReplacementUnavailable
    && readProp(item, "canProposeGiftReplacement", "CanProposeGiftReplacement") === true;
  return {
    ...row,
    canRespond,
    canAccept: canRespond && pendingGiftReplacement === null && !giftReplacementUnavailable
      && readProp(item, "canAccept", "CanAccept") === true && terms !== null && terms.conditions.complete && terms.document.benefits.every(benefit => benefit.complete)
      && validContractDocument(rawTerms, terms.document) && safeMonetaryTerms(terms.document)
      && matchingBundleTerms(terms.conditions.root, terms.document.benefits, terms.currency),
    terms,
    termsStale,
    allowSellerGiftReplacement,
    canProposeGiftReplacement,
    replaceableGiftRows: replaceableRows.filter((replaceableRow): replaceableRow is SellerGiftReplacementRow => replaceableRow !== null),
    pendingGiftReplacement,
    giftReplacementHistory: historyRows.filter((historyRow): historyRow is SellerGiftReplacementProposal => historyRow !== null),
    effectiveGiftReplacement,
  };
}

/** Resource labels use the current registry culture at UI call sites. */
export function formatParticipationStatus(status: string, culture = "fa-IR"): string {
  return sellerParticipationStatusLabel(status, culture);
}
export function formatParticipationRole(role: string, culture = "fa-IR"): string {
  return sellerParticipationRoleLabel(role, culture);
}

/** صندوق درخواست‌های مشارکت همین فروشنده. */
export async function loadSellerParticipationInbox(
  sellerPartyId: string,
  options?: { status?: string; page?: number; pageSize?: number },
): Promise<{ source: HostReadSource; page: SellerParticipationInboxPage | null; message?: string; denied?: boolean }> {
  try {
    const params = new URLSearchParams();
    if (options?.status && options.status !== "all") params.set("status", options.status);
    params.set("page", String(options?.page ?? 1));
    params.set("pageSize", String(options?.pageSize ?? 20));
    const response = await fetch(`/v1/seller/promotion-participation-requests?${params.toString()}`, {
      headers: sellerHeaders(sellerPartyId, currentActor()),
    });
    if (isDeniedStatus(response.status)) {
      return { source: "error", page: null, message: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { source: "error", page: null, message: "seller-participation-http-" + String(response.status) };
    }
    const page = mapSellerParticipationInbox(await readJson(response));
    return page
      ? { source: "host", page }
      : { source: "error", page: null, message: "seller-participation-invalid" };
  } catch {
    return { source: "error", page: null, message: "host-unreachable" };
  }
}

/** نامهٔ کامل یک درخواست؛ برای فروشندهٔ دیگر 404 است. */
export async function loadSellerParticipationLetter(
  sellerPartyId: string,
  requestId: string,
  signal?: AbortSignal,
): Promise<{ source: HostReadSource; letter: SellerParticipationLetter | null; message?: string; denied?: boolean }> {
  try {
    const response = await fetch(`/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}`, {
      headers: sellerHeaders(sellerPartyId, currentActor()),
      signal,
    });
    if (isDeniedStatus(response.status) || response.status === 404) {
      return { source: "error", letter: null, message: "seller.participation.missing", denied: true };
    }
    if (!response.ok) {
      return { source: "error", letter: null, message: "seller-participation-http-" + String(response.status) };
    }
    const letter = mapSellerParticipationLetter(await readJson(response));
    return letter
      ? { source: "host", letter }
      : { source: "error", letter: null, message: "seller-participation-invalid" };
  } catch {
    return { source: "error", letter: null, message: "host-unreachable" };
  }
}

/** Exact revision-bound scope page; rejects mismatched echoes and incomplete pages. */
export async function loadSellerParticipationScopePage(sellerPartyId: string, requestId: string,
  terms: Pick<SellerParticipationTerms, "revisionId" | "termsFingerprint">, kind: string,
  selection: SellerParticipationScopeReference, page: number): Promise<SellerParticipationScopePage> {
  if (!scopeGuid(requestId) || !scopeGuid(terms.revisionId) || !scopeGuid(selection.selectionSetId)
      || !/^[0-9a-f]{64}$/.test(terms.termsFingerprint) || !Number.isSafeInteger(page) || page < 1
      || page > Math.ceil(selection.memberCount / 20)) throw new Error("invalid-scope-page");
  const query = new URLSearchParams({ revisionId: terms.revisionId, termsFingerprint: terms.termsFingerprint,
    kind, selectionSetId: selection.selectionSetId, setRevision: String(selection.setRevision),
    memberCount: String(selection.memberCount), page: String(page) });
  const response = await fetch(`/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/scope-members?${query}`, {
    headers: sellerHeaders(sellerPartyId, currentActor()),
  });
  if (!response.ok) throw new Error("scope-page-unavailable");
  const data = asRecord(await readJson(response));
  if (!data) throw new Error("invalid-scope-page");
  const get = (camel: string, pascal: string) => readProp(data, camel, pascal);
  const raw = get("ids", "Ids");
  if (get("revisionId", "RevisionId") !== terms.revisionId || get("termsFingerprint", "TermsFingerprint") !== terms.termsFingerprint
      || get("kind", "Kind") !== kind || get("selectionSetId", "SelectionSetId") !== selection.selectionSetId
      || get("setRevision", "SetRevision") !== selection.setRevision || get("memberCount", "MemberCount") !== selection.memberCount
      || get("page", "Page") !== page || get("pageSize", "PageSize") !== 20 || !Array.isArray(raw)
      || raw.length !== Math.min(20, selection.memberCount - (page - 1) * 20)
      || raw.some(id => typeof id !== "string" || !scopeGuid(id)) || new Set(raw).size !== raw.length)
    throw new Error("invalid-scope-page");
  const relevant = get("sellerRelevantIds", "SellerRelevantIds");
  if (relevant != null && (!Array.isArray(relevant) || new Set(relevant).size !== relevant.length
      || relevant.some(id => typeof id !== "string" || !raw.includes(id)))) throw new Error("invalid-scope-page");
  return { page, pageSize: 20, ids: raw as string[], sellerRelevantIds: relevant == null ? null : relevant as string[] };
}

/** پاسخ به درخواست مشارکت (تأیید/رد) فقط توسط گیرندهٔ احرازشده. */
export async function respondSellerParticipation(
  sellerPartyId: string,
  requestId: string,
  accept: boolean,
  signal?: AbortSignal,
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  const action = accept ? "accept" : "decline";
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/${action}`,
      { method: "POST", headers: sellerHeaders(sellerPartyId, currentActor()), signal },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      const body = (await response.json().catch(() => null)) as { errorCode?: string } | null;
      return { ok: false, errorCode: body?.errorCode ?? `seller.participation.${action}-failed` };
    }
    return { ok: true, letter: mapSellerParticipationLetter(await readJson(response)) };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

async function readSellerErrorCode(response: Response, fallback: string): Promise<string> {
  const body = (await response.json().catch(() => null)) as { errorCode?: string } | null;
  return typeof body?.errorCode === "string" && body.errorCode.length > 0 ? body.errorCode : fallback;
}

/** Server-revalidated comparison quote for one replacement; writes nothing. */
export async function quoteSellerGiftReplacement(
  sellerPartyId: string,
  requestId: string,
  selection: SellerGiftReplacementSelection,
  signal?: AbortSignal,
): Promise<{ ok: true; quote: SellerGiftReplacementQuote } | { ok: false; errorCode: string; denied?: boolean }> {
  if (!scopeGuid(sellerPartyId) || !scopeGuid(requestId) || !scopeGuid(selection.giftRowId)
      || (selection.proposedRowKind !== "offer" && selection.proposedRowKind !== "bundle")
      || !scopeGuid(selection.proposedReferenceOfferId)
      || (selection.proposedRowKind === "bundle"
        ? !selection.proposedBundleId || !scopeGuid(selection.proposedBundleId)
          || !Number.isSafeInteger(selection.proposedBundleRevision) || (selection.proposedBundleRevision ?? 0) < 1
        : selection.proposedBundleId !== null || selection.proposedBundleRevision !== null))
    return { ok: false, errorCode: "seller-participation-invalid-selection" };
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/gift-replacement/quote`,
      {
        method: "POST",
        headers: sellerHeaders(sellerPartyId, currentActor(), { "Content-Type": "application/json" }),
        body: JSON.stringify({
          giftRowId: selection.giftRowId,
          proposedRowKind: selection.proposedRowKind,
          proposedReferenceOfferId: selection.proposedReferenceOfferId,
          proposedBundleId: selection.proposedBundleId,
          proposedBundleRevision: selection.proposedBundleRevision,
        }),
        signal,
      },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { ok: false, errorCode: await readSellerErrorCode(response, "seller.participation.gift-replacement-quote-failed") };
    }
    const quote = mapGiftReplacementQuote(await readJson(response));
    if (!quote || quote.requestId !== requestId.toLowerCase()
        || quote.sellerPartyId !== sellerPartyId.toLowerCase()
        || quote.giftRowId !== selection.giftRowId.toLowerCase()
        || quote.original.giftRowId !== quote.giftRowId || quote.proposed.giftRowId !== quote.giftRowId
        || quote.original.benefitId !== quote.benefitId || quote.proposed.benefitId !== quote.benefitId
        || quote.original.quantity !== quote.proposed.quantity
        || quote.proposed.rowKind !== selection.proposedRowKind
        || quote.proposed.referenceOfferId !== selection.proposedReferenceOfferId.toLowerCase()
        || quote.proposed.bundleId !== (selection.proposedBundleId?.toLowerCase() ?? null)
        || quote.proposed.bundleRevision !== selection.proposedBundleRevision) {
      return { ok: false, errorCode: "seller-participation-invalid" };
    }
    return { ok: true, quote };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

/** Submits the seller's explicit agreement to the exact displayed quotation terms. */
export async function submitSellerGiftReplacement(
  sellerPartyId: string,
  requestId: string,
  quote: SellerGiftReplacementQuote,
  signal?: AbortSignal,
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  if (!scopeGuid(sellerPartyId) || !scopeGuid(requestId)
      || quote.requestId !== requestId.toLowerCase()
      || quote.sellerPartyId !== sellerPartyId.toLowerCase()
      || !guidOrNull(quote.proposed.referenceOfferId)) {
    return { ok: false, errorCode: "seller-participation-invalid-selection" };
  }
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/gift-replacement`,
      {
        method: "POST",
        headers: sellerHeaders(sellerPartyId, currentActor(), { "Content-Type": "application/json" }),
        body: JSON.stringify({
          giftRowId: quote.giftRowId,
          proposedRowKind: quote.proposed.rowKind,
          proposedReferenceOfferId: quote.proposed.referenceOfferId,
          proposedBundleId: quote.proposed.bundleId,
          proposedBundleRevision: quote.proposed.bundleRevision,
          originalTermsFingerprint: quote.originalTermsFingerprint,
          proposedTermsFingerprint: quote.proposedTermsFingerprint,
          termsFingerprint: quote.termsFingerprint,
        }),
        signal,
      },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { ok: false, errorCode: await readSellerErrorCode(response, "seller.participation.gift-replacement-submit-failed") };
    }
    return { ok: true, letter: mapSellerParticipationLetter(await readJson(response)) };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

/** Withdraws the authenticated seller's own pending proposal bound to its exact version. */
export async function withdrawSellerGiftReplacement(
  sellerPartyId: string,
  requestId: string,
  proposalId: string,
  proposalVersion: number,
  signal?: AbortSignal,
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  if (!scopeGuid(sellerPartyId) || !scopeGuid(requestId) || !scopeGuid(proposalId)
      || !Number.isSafeInteger(proposalVersion) || proposalVersion < 1) {
    return { ok: false, errorCode: "seller-participation-invalid-selection" };
  }
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/gift-replacement/${encodeURIComponent(proposalId)}/withdraw`,
      {
        method: "POST",
        headers: sellerHeaders(sellerPartyId, currentActor(), { "Content-Type": "application/json" }),
        body: JSON.stringify({ proposalVersion }),
        signal,
      },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { ok: false, errorCode: await readSellerErrorCode(response, "seller.participation.gift-replacement-withdraw-failed") };
    }
    return { ok: true, letter: mapSellerParticipationLetter(await readJson(response)) };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

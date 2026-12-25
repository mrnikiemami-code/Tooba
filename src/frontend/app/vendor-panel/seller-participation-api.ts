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

export interface SellerParticipationGiftRow {
  rowId: string;
  rowKind: string;
  offerId: string | null;
  bundleId: string | null;
  bundleRevision: number | null;
  quantity: number;
  quantityExact: string | null;
}

export interface SellerParticipationSetPriceTarget {
  targetId: string;
  targetKind: "offer" | "bundle";
  offerId: string | null;
  bundleId: string | null;
  bundleRevision: number | null;
  specialPriceMinor: number;
  currency: string;
}

export interface SellerParticipationCombinationItem {
  combinationItemId: string;
  productId: string;
  requiredQuantity: number;
}

export interface SellerParticipationTierComponent {
  componentId: string;
  componentKind: string;
  percentageBps: number | null;
  amountMinor: number | null;
}

export interface SellerParticipationBenefitCap {
  benefitId: string;
  unit: string;
  capAmount: number | null;
  quantityAmount: number | null;
  quantityAmountExact: string | null;
  quantityPrecision: number | null;
  complete: boolean;
}

export interface SellerParticipationTierCap {
  capId: string;
  targetKind: string;
  componentId: string | null;
  tierGiftId: string | null;
  unit: string;
  capAmount: number | null;
}

export interface SellerParticipationTier {
  tierId: string;
  basis: string;
  quantityFrom: number | null;
  quantityTo: number | null;
  quantityFromExact: string | null;
  quantityToExact: string | null;
  spendFromMinor: number | null;
  spendToMinor: number | null;
  components: SellerParticipationTierComponent[];
  gifts: SellerParticipationGiftRow[];
  caps: SellerParticipationTierCap[];
}

export interface SellerParticipationBenefit {
  benefitId: string;
  form: string;
  family: string;
  tierBasis: string | null;
  tierMode: string | null;
  quantityPrecision: number | null;
  repeatStepExact: string | null;
  setPriceScopeMode: string | null;
  setPriceScopeBinding: string | null;
  complete: boolean;
  receiptMode: string | null;
  repeatStep: number | null;
  repeatCap: number | null;
  percentageBps: number | null;
  amountMinor: number | null;
  fixedMode: string | null;
  setPriceVariant: string | null;
  bundleId: string | null;
  bundleRevision: number | null;
  bundleCompositionMode: string | null;
  chooseNCount: number | null;
  bundlePriceMinor: number | null;
  chooseCount: number | null;
  shippingDiscountKind: string | null;
  shippingMethodScope: string | null;
  shippingPercentageBps: number | null;
  shippingAmountMinor: number | null;
  creditVersion: string | null;
  creditKind: string | null;
  creditPercentageBps: number | null;
  creditAmountMinor: number | null;
  creditExpiryKind: string | null;
  creditExpiryDays: number | null;
  loyaltyVersion: string | null;
  loyaltyAwardMode: string | null;
  loyaltyFixedPoints: number | null;
  loyaltyIncrementMinor: number | null;
  loyaltyPointsPerIncrement: number | null;
  giftItems: SellerParticipationGiftRow[];
  setPriceTargets: SellerParticipationSetPriceTarget[];
  combinationItems: SellerParticipationCombinationItem[];
  shippingMethods: string[];
  tiers: SellerParticipationTier[];
  caps: SellerParticipationBenefitCap[];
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

export interface SellerParticipationLetter extends SellerParticipationInboxRow {
  /** فقط برای گیرندهٔ تأییدشده و تا پیش از مهلت و در وضعیت pending صادق است. */
  canRespond: boolean;
  canAccept: boolean;
  terms: SellerParticipationTerms | null;
  termsStale: boolean;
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
  const unit = asString(readProp(item, "unit", "Unit"));
  const rawAmount = readProp(item, "capAmount", "CapAmount");
  const rawQuantity = readProp(item, "quantityAmount", "QuantityAmount");
  const rawPrecision = readProp(item, "quantityPrecision", "QuantityPrecision");
  const quantityPrecision = precisionOf(rawPrecision);
  const quantityAmountExact = quantityPrecision === null ? null : quantityEcho(item, "quantityAmount", quantityPrecision);
  const complete = unit === "quantity"
    ? rawAmount == null && quantityPrecision !== null && (rawQuantity == null
        ? readProp(item, "quantityAmountExact", "QuantityAmountExact") == null : quantityAmountExact !== null)
    : ["money", "count", "points"].includes(unit) && rawQuantity == null && rawPrecision == null
      && (rawAmount == null || (typeof rawAmount === "number" && Number.isSafeInteger(rawAmount) && rawAmount >= 0));
  return {
    benefitId: asString(readProp(item, "benefitId", "BenefitId")), unit,
    capAmount: asNullableNumber(rawAmount), quantityAmount: asNullableNumber(rawQuantity),
    quantityAmountExact, quantityPrecision, complete,
  };
}

function mapBenefit(item: Record<string, unknown>): SellerParticipationBenefit {
  const caps = asRecords(readProp(item, "caps", "Caps")).map(mapBenefitCap);
  const mode = asNullableString(readProp(item, "setPriceScopeMode", "SetPriceScopeMode"));
  const binding = asNullableString(readProp(item, "setPriceScopeBinding", "SetPriceScopeBinding"));
  const precision = precisionOf(readProp(item, "quantityPrecision", "QuantityPrecision"));
  const targets = readSellerSetPriceTargets(readProp(item, "setPriceTargets", "SetPriceTargets"));
  const complete = targets !== null && caps.every(cap => cap.complete) && (mode === null ? binding === null
    : mode === "items" && binding !== null && /^[0-9a-f]{64}$/.test(binding));
  return {
    complete, setPriceScopeMode: mode, setPriceScopeBinding: binding,
    benefitId: asString(readProp(item, "benefitId", "BenefitId")),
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
  return {
    ...row,
    canRespond,
    canAccept: canRespond && readProp(item, "canAccept", "CanAccept") === true && terms !== null && terms.conditions.complete && terms.document.benefits.every(benefit => benefit.complete) && safeMonetaryTerms(terms.document)
      && matchingBundleTerms(terms.conditions.root, terms.document.benefits, terms.currency),
    terms,
    termsStale,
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
): Promise<{ source: HostReadSource; letter: SellerParticipationLetter | null; message?: string; denied?: boolean }> {
  try {
    const response = await fetch(`/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}`, {
      headers: sellerHeaders(sellerPartyId, currentActor()),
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
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  const action = accept ? "accept" : "decline";
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/${action}`,
      { method: "POST", headers: sellerHeaders(sellerPartyId, currentActor()) },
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

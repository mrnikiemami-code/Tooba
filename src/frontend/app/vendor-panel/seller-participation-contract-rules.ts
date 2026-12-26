import { readProp } from "./seller-api.ts";
import type { SellerParticipationBenefitCap } from "./seller-participation-benefit-types.ts";

export const hasRawText = (value: unknown): value is string => typeof value === "string" && value.trim().length > 0;

function validCapForBenefit(benefit: Record<string, unknown>, unit: string): boolean {
  const form = readProp(benefit, "form", "Form"), family = readProp(benefit, "family", "Family");
  const variant = readProp(benefit, "setPriceVariant", "SetPriceVariant");
  if (form === "tiered") return unit === "money";
  if (family === "gift_product" || family === "gift_bundle" || family === "gift_choice") return unit === "count";
  if (family === "loyalty_points") return unit === "points";
  if (family === "set_price") return variant === "unit" ? unit === "money" || unit === "quantity"
    : variant === "bundle" && (unit === "money" || unit === "count");
  return ["percentage_off", "fixed_amount_off", "shipping_discount", "cashback"].includes(family as string) && unit === "money";
}

export function validBenefitCaps(item: Record<string, unknown>, benefitId: string, caps: SellerParticipationBenefitCap[]): boolean {
  const raw = readProp(item, "caps", "Caps");
  if (raw == null) return caps.length === 0;
  if (!Array.isArray(raw) || raw.length !== caps.length || new Set(caps.map(cap => cap.unit)).size !== caps.length) return false;
  return raw.every((entry, index) => {
    const row = asRawRecord(entry), rawId = row && readProp(row, "benefitId", "BenefitId"), cap = caps[index];
    return row !== null && cap !== undefined && typeof rawId === "string" && rawId.toLowerCase() === benefitId.toLowerCase()
      && cap.complete && validCapForBenefit(item, cap.unit);
  });
}

function asRawRecord(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : null;
}

function validFunding(document: Record<string, unknown>, benefitIds: Set<string>): boolean {
  const rawPlans = readProp(document, "fundingPlans", "FundingPlans");
  if (!Array.isArray(rawPlans) || rawPlans.length === 0) return false;
  const planIds = new Set<string>(), allocationIds = new Set<string>(), overrides = new Set<string>();
  let defaults = 0;
  for (const value of rawPlans) {
    const plan = asRawRecord(value);
    if (!plan) return false;
    const planId = readProp(plan, "planId", "PlanId"), scope = readProp(plan, "planScope", "PlanScope");
    const mode = readProp(plan, "mode", "Mode"), benefitId = readProp(plan, "benefitId", "BenefitId");
    if (!hasRawText(planId) || planIds.has(planId.toLowerCase())
      || !["campaign_default", "benefit_override"].includes(scope as string)
      || !["platform", "seller", "partner", "shared"].includes(mode as string)) return false;
    planIds.add(planId.toLowerCase());
    if (scope === "campaign_default") {
      if (benefitId != null || ++defaults > 1) return false;
    } else {
      if (!hasRawText(benefitId) || !benefitIds.has(benefitId.toLowerCase()) || overrides.has(benefitId.toLowerCase())) return false;
      overrides.add(benefitId.toLowerCase());
    }
    const allocations = readProp(plan, "allocations", "Allocations");
    if (!Array.isArray(allocations) || allocations.length === 0
      || (mode === "shared" ? allocations.length < 2 : allocations.length !== 1)) return false;
    let total = 0, platforms = 0, sellers = 0;
    const partners = new Set<string>();
    for (const rawAllocation of allocations) {
      const allocation = asRawRecord(rawAllocation);
      if (!allocation) return false;
      const allocationId = readProp(allocation, "allocationId", "AllocationId");
      const partyType = readProp(allocation, "partyType", "PartyType");
      const partyId = readProp(allocation, "partyId", "PartyId"), share = readProp(allocation, "shareBps", "ShareBps");
      if (!hasRawText(allocationId) || allocationIds.has(allocationId.toLowerCase())) return false;
      allocationIds.add(allocationId.toLowerCase());
      if (partyType !== "platform" && partyType !== "seller" && partyType !== "partner") return false;
      if (partyType === "partner") {
        if (!hasRawText(partyId) || partners.has(partyId.toLowerCase())) return false;
        partners.add(partyId.toLowerCase());
      } else if (partyId != null) return false;
      if (share != null && (typeof share !== "number" || !Number.isInteger(share) || share < 0 || share > 10000)) return false;
      if (mode === "shared") {
        if (typeof share !== "number" || share < 1) return false;
        total += share;
        if (partyType === "platform" && ++platforms > 1) return false;
        if (partyType === "seller" && ++sellers > 1) return false;
      } else if (partyType !== mode || (share != null && share !== 10000)) return false;
    }
    if (mode === "shared" && total !== 10000) return false;
  }
  return defaults === 1;
}

// Recognize only wire discriminants understood by the seller terms presentation.
// Business validation remains owned by Promotion; this rejects unreadable/inconsistent consent data.
const singleFamilies = new Set([
  "percentage_off", "fixed_amount_off", "set_price", "gift_product", "gift_bundle",
  "gift_choice", "shipping_discount", "cashback", "loyalty_points",
]);
function validBenefitWireShape(benefit: Record<string, unknown>): boolean {
  const form = readProp(benefit, "form", "Form"), family = readProp(benefit, "family", "Family");
  if (form === "tiered") return true;
  if (form !== "single" || typeof family !== "string" || !singleFamilies.has(family)) return false;
  if (family !== "percentage_off") return true;
  const bps = readProp(benefit, "percentageBps", "PercentageBps");
  return typeof bps === "number" && Number.isSafeInteger(bps) && bps >= 0 && bps <= 10000;
}

export function validContractDocument(rawTerms: unknown, document: { benefits: readonly { benefitId: string }[] }): boolean {
  const terms = asRawRecord(rawTerms), rawDocument = terms && asRawRecord(readProp(terms, "document", "Document"));
  const rawBenefits = rawDocument && readProp(rawDocument, "benefits", "Benefits");
  if (!terms || !rawDocument || !Array.isArray(rawBenefits) || rawBenefits.length === 0 || document.benefits.length !== rawBenefits.length) return false;
  const currency = readProp(terms, "currency", "Currency"), documentCurrency = readProp(rawDocument, "currency", "Currency");
  if (typeof currency !== "string" || !/^[A-Z]{3}$/.test(currency) || documentCurrency !== currency) return false;
  const benefitIds = new Set<string>();
  for (const value of rawBenefits) {
    const benefit = asRawRecord(value), id = benefit && readProp(benefit, "benefitId", "BenefitId");
    if (!benefit || !hasRawText(id) || benefitIds.has(id.toLowerCase()) || !validBenefitWireShape(benefit)) return false;
    benefitIds.add(id.toLowerCase());
  }
  return validFunding(rawDocument, benefitIds);
}

/**
 * Maps the approved preview campaign authoring model onto the server-owned Promotion contract
 * document and back. Every server-owned identifier is derived deterministically from the
 * preview identity so repeated saves/reopens stay stable; anything the server contract cannot
 * represent returns an explicit blocking issue instead of being silently dropped.
 *
 * Benefit mapping lives in `preview-contract-benefits.ts`; reverse mapping (server snapshot
 * back to approved authoring fields) lives in `preview-contract-reverse.ts`; shared guards
 * and option/result shapes live in `preview-contract-core.ts`.
 */
import type {
  CampaignContractBenefitInput,
  CampaignContractDocument,
  CampaignContractFunderLimitInput,
  CampaignContractFundingAllocationInput,
  CampaignContractFundingPlanInput,
  CampaignContractLimitsInput,
  CampaignContractProfile,
} from "../api/campaign-contract-api.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";
import type { PreviewFundingPlanV2 } from "../approved/preview-funding-model.ts";
import { PREVIEW_FUNDING_MODES, previewFundingAllowedModes, previewFundingContextOf, previewFundingSplitOfPlan } from "../approved/preview-funding-model.ts";
import type { PreviewFundingSplit } from "../approved/preview-model-money.ts";
import { previewResolveLimits } from "../approved/preview-limits-model.ts";
import { mapBenefit } from "./preview-contract-benefits.ts";
import {
  contractId,
  idsOf,
  isInstant,
  isIntIn,
  localeKey,
  normalizeGuid,
  type ContractMapperIssue,
  type ContractMapperOptions,
  type ContractMappingResult,
} from "./preview-contract-core.ts";
import { reverseFundingPlan } from "./preview-contract-reverse.ts";

export { fromServerContractSnapshot } from "./preview-contract-reverse.ts";
export type { ContractReverseOptions, ReverseContractResult } from "./preview-contract-reverse.ts";
export type { ContractMapperIssue, ContractMapperOptions, ContractMappingResult } from "./preview-contract-core.ts";
export type { PreviewCampaignStatus } from "../approved/preview-model-campaign.ts";

function legacyFundingToV2(
  plan: PreviewCampaign["fundingPlan"],
  ownerSellerId: string | null | undefined,
): PreviewFundingPlanV2 | null {
  if (!plan) return null;
  const mode = plan.mode;
  if (mode !== "platform" && mode !== "seller" && mode !== "partner" && mode !== "shared") return null;
  return {
    version: 2,
    mode,
    allocations: plan.allocations.map(row => ({
      id: row.id,
      partyType: row.partyType,
      partyId: row.partyType === "platform" ? "platform" : row.partyType === "seller" ? row.partyId ?? ownerSellerId ?? "seller" : row.partyId,
      shareBps: row.shareBps,
      shareRaw: row.shareBps === null ? null : String(row.shareBps / 100),
    })),
  };
}

function mapFundingPlan(
  campaign: PreviewCampaign,
  plan: PreviewFundingPlanV2,
  scope: "campaign_default" | "benefit_override",
  benefitId: string | null,
  options: ContractMapperOptions,
  issues: ContractMapperIssue[],
): CampaignContractFundingPlanInput {
  const planKey = scope === "benefit_override" ? `benefit:${benefitId}` : "campaign_default";
  const planId = contractId(campaign.id, "funding-plan", planKey);
  if (!(PREVIEW_FUNDING_MODES as readonly string[]).includes(plan.mode)) {
    issues.push({ code: "funding.mode-unknown", detail: plan.mode });
  }
  const context = previewFundingContextOf(options.edition ?? "marketplace-platform", options.ownerSellerId ?? null, options.sellerAuthorized === true);
  if ((PREVIEW_FUNDING_MODES as readonly string[]).includes(plan.mode) && !previewFundingAllowedModes(context).includes(plan.mode)) {
    issues.push({ code: "funding.mode-not-allowed", detail: plan.mode });
  }
  const allocations: CampaignContractFundingAllocationInput[] = [];
  plan.allocations.forEach((row, index) => {
    if (row.partyType !== "platform" && row.partyType !== "seller" && row.partyType !== "partner") {
      issues.push({ code: "funding.party-type-invalid", detail: String(row.partyType) });
      return;
    }
    let partyId: string | null = null;
    if (row.partyType === "partner") {
      const resolved = normalizeGuid(row.partyId) ?? normalizeGuid(options.partnerIdOf?.(row.partyId ?? "") ?? null);
      if (!resolved) {
        issues.push({ code: "funding.partner-reference-unresolved", detail: row.partyId ?? "" });
        return;
      }
      partyId = resolved;
    }
    allocations.push({
      allocationId: contractId(planId, "allocation", row.partyType, partyId ?? "", index),
      partyType: row.partyType,
      partyId,
      shareBps: row.shareBps,
    });
  });
  if (plan.mode === "platform" || plan.mode === "seller" || plan.mode === "partner") {
    if (allocations.length !== 1) {
      issues.push({ code: "funding.single-allocation-required", detail: planKey });
    } else {
      const row = allocations[0]!;
      if (row.partyType !== plan.mode) issues.push({ code: "funding.single-party-mismatch", detail: planKey });
      if (row.shareBps !== null && row.shareBps !== 10000) issues.push({ code: "funding.single-share-invalid", detail: planKey });
    }
  } else if (plan.mode === "shared") {
    if (allocations.length < 2) issues.push({ code: "funding.shared-allocation-required", detail: planKey });
    let total = 0;
    let platformCount = 0;
    let sellerCount = 0;
    const partnerIds = new Set<string>();
    for (const row of allocations) {
      if (!isIntIn(row.shareBps, 1, 10000)) issues.push({ code: "funding.share-invalid", detail: planKey });
      else total += row.shareBps;
      if (row.partyType === "platform") platformCount += 1;
      else if (row.partyType === "seller") sellerCount += 1;
      else if (row.partyType === "partner" && row.partyId) {
        if (partnerIds.has(row.partyId)) issues.push({ code: "funding.partner-duplicate", detail: row.partyId });
        partnerIds.add(row.partyId);
      }
    }
    if (total !== 10000) issues.push({ code: "funding.total-not-10000", detail: String(total) });
    if (platformCount > 1) issues.push({ code: "funding.platform-duplicate", detail: planKey });
    if (sellerCount > 1) issues.push({ code: "funding.seller-duplicate", detail: planKey });
  }
  return { planId, planScope: scope, benefitId: scope === "benefit_override" ? benefitId : null, mode: plan.mode, allocations };
}

function mapLimits(campaign: PreviewCampaign, options: ContractMapperOptions, issues: ContractMapperIssue[]): CampaignContractLimitsInput {
  const resolved = previewResolveLimits(campaign);
  const budgetMode = resolved.budgetMode === "unlimited" ? "unlimited" : "limited";
  let budgetCapMinor: number | null = budgetMode === "limited" ? resolved.budgetCapMinor : null;
  if (budgetMode === "limited") {
    if (budgetCapMinor === null) {
      issues.push({ code: "limits.budget-blank" });
    } else if (!isIntIn(budgetCapMinor, 0, Number.MAX_SAFE_INTEGER)) {
      issues.push({ code: "limits.budget-invalid" });
      budgetCapMinor = null;
    }
  }
  const countOrNull = (value: number | null, code: string): number | null => {
    if (value === null) return null;
    if (!isIntIn(value, 0, Number.MAX_SAFE_INTEGER)) {
      issues.push({ code });
      return null;
    }
    return value;
  };
  const maxCampaignOrders = countOrNull(resolved.maxOrders, "limits.max-orders-invalid");
  const maxUsesPerCustomer = countOrNull(resolved.maxUsesPerCustomer, "limits.max-uses-invalid");
  const maxMonetaryPerOrderMinor = countOrNull(resolved.maxMonetaryPerOrderMinor, "limits.max-money-invalid");
  const customerPeriod = resolved.customerPeriod;
  const perCustomerPeriod = customerPeriod === "campaign" || customerPeriod === "day" || customerPeriod === "week" || customerPeriod === "month"
    ? customerPeriod : "campaign";
  const claimPolicy = campaign.claimPolicy === "code" ? "code" : "auto";
  let couponCode: string | null = null;
  if (claimPolicy === "code") {
    const raw = (campaign.couponCode ?? "").trim().toUpperCase();
    if (!/^\S{1,64}$/.test(raw)) issues.push({ code: "limits.coupon-invalid" });
    else couponCode = raw;
  }
  const funderLimits: CampaignContractFunderLimitInput[] = [];
  const partnerIds = new Set<string>();
  let platformCount = 0;
  let sellerAnonymousCount = 0;
  for (const limit of resolved.funderLimits) {
    if (limit.kind !== "platform" && limit.kind !== "seller" && limit.kind !== "partner") {
      issues.push({ code: "limits.funder-kind-invalid", detail: limit.key });
      continue;
    }
    let partyId: string | null = null;
    if (limit.kind === "partner") {
      const resolvedPartner = normalizeGuid(limit.identityId) ?? normalizeGuid(limit.identityId ? options.partnerIdOf?.(limit.identityId) ?? null : null);
      if (!resolvedPartner) {
        issues.push({ code: "funding.partner-reference-unresolved", detail: limit.key });
        continue;
      }
      if (partnerIds.has(resolvedPartner)) {
        issues.push({ code: "limits.funder-partner-duplicate", detail: limit.key });
        continue;
      }
      partnerIds.add(resolvedPartner);
      partyId = resolvedPartner;
    } else if (limit.kind === "seller" && limit.identityId) {
      const resolvedSeller = normalizeGuid(limit.identityId) ?? normalizeGuid(options.sellerPartyIdOf?.(limit.identityId) ?? null);
      if (!resolvedSeller) {
        issues.push({ code: "limits.seller-identity-unresolved", detail: limit.key });
        continue;
      }
      partyId = resolvedSeller;
    }
    if (limit.kind === "platform") {
      platformCount += 1;
      if (platformCount > 1) {
        issues.push({ code: "limits.funder-platform-duplicate", detail: limit.key });
        continue;
      }
    }
    if (limit.kind === "seller" && partyId === null) {
      sellerAnonymousCount += 1;
      if (sellerAnonymousCount > 1) {
        issues.push({ code: "limits.funder-seller-duplicate", detail: limit.key });
        continue;
      }
    }
    let capMinor = limit.capMinor;
    if (capMinor !== null && !isIntIn(capMinor, 0, Number.MAX_SAFE_INTEGER)) {
      issues.push({ code: "limits.funder-cap-invalid", detail: limit.key });
      capMinor = null;
    }
    funderLimits.push({
      limitId: normalizeGuid(limit.limitId) ?? contractId(campaign.id, "funder-limit", limit.key),
      funderKind: limit.kind,
      partyId,
      capMinor,
    });
  }
  return {
    budgetMode,
    budgetCapMinor,
    maxCampaignOrders,
    maxUsesPerCustomer,
    perCustomerPeriod,
    maxMonetaryPerOrderMinor,
    claimPolicy,
    couponCode,
    funderLimits,
  };
}

function mapProfile(campaign: PreviewCampaign, issues: ContractMapperIssue[]): { profile: CampaignContractProfile; contractName: string } {
  const names: Record<string, string> = {};
  for (const [key, raw] of Object.entries(campaign.names ?? {})) {
    if (!localeKey.test(key)) {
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
  const localizedNames = Object.keys(names).length > 0 ? names : null;
  const descriptionRaw = typeof campaign.description === "string" ? campaign.description.trim() : "";
  if (descriptionRaw.length > 2000) issues.push({ code: "profile.description-too-long" });
  const description = descriptionRaw.length > 0 && descriptionRaw.length <= 2000 ? descriptionRaw : null;
  const contractName = (names["lang-fa"] ?? names["lang-en"] ?? Object.values(names)[0] ?? "").trim();
  if (!contractName) issues.push({ code: "profile.name-missing" });
  else if (contractName.length > 256) issues.push({ code: "profile.name-too-long" });
  return {
    profile: { names: localizedNames, description, combinableWithCampaigns: campaign.combinableWithCampaigns === true },
    contractName: contractName.slice(0, 256),
  };
}

/** Forward mapping: approved campaign authoring model to the server contract document. */
export function mapPreviewCampaignToContractDocument(
  campaign: PreviewCampaign,
  options: ContractMapperOptions = {},
): ContractMappingResult {
  const issues: ContractMapperIssue[] = [];
  const currencyRaw = String(options.currency ?? campaign.currencyCode ?? "IRR").trim().toUpperCase();
  if (!/^[A-Z]{3}$/.test(currencyRaw)) issues.push({ code: "contract.currency-invalid", detail: currencyRaw });
  const currency = /^[A-Z]{3}$/.test(currencyRaw) ? currencyRaw : "IRR";

  const effectiveFrom = campaign.validFrom;
  if (!isInstant(effectiveFrom)) issues.push({ code: "contract.effective-from-invalid" });
  const effectiveTo = campaign.validTo;
  if (!isInstant(effectiveTo)) issues.push({ code: "contract.effective-to-invalid" });
  else if (isInstant(effectiveFrom) && Date.parse(effectiveTo) <= Date.parse(effectiveFrom)) {
    issues.push({ code: "contract.effective-range-invalid" });
  }

  const benefits: CampaignContractBenefitInput[] = [];
  const benefitIdByReward = new Map<string, string>();
  const seenRewards = new Set<string>();
  if (campaign.rewards.length === 0) issues.push({ code: "contract.benefits-empty" });
  for (const reward of campaign.rewards) {
    if (seenRewards.has(reward.id)) {
      issues.push({ code: "contract.duplicate-reward-id", detail: reward.id });
      continue;
    }
    seenRewards.add(reward.id);
    const mapped = mapBenefit(campaign, reward, currency, options, issues);
    benefitIdByReward.set(reward.id, idsOf(campaign.id, reward.id).benefitId);
    if (mapped) benefits.push(mapped);
  }

  const defaultPlan: PreviewFundingPlanV2 = campaign.fundingPlanV2
    ?? legacyFundingToV2(campaign.fundingPlan, campaign.ownerSellerId)
    ?? {
      version: 2,
      mode: "platform",
      allocations: [{ id: "campaign-default-platform", partyType: "platform", partyId: "platform", shareBps: 10000, shareRaw: "100" }],
    };
  const fundingPlans: CampaignContractFundingPlanInput[] = [
    mapFundingPlan(campaign, defaultPlan, "campaign_default", null, options, issues),
  ];
  const overridesV2 = campaign.benefitFundingV2 ?? {};
  const overridesLegacy = campaign.benefitFunding ?? {};
  for (const reward of campaign.rewards) {
    const benefitId = benefitIdByReward.get(reward.id);
    if (!benefitId) continue;
    const override = overridesV2[reward.id] ?? legacyFundingToV2(overridesLegacy[reward.id], campaign.ownerSellerId);
    if (!override) continue;
    fundingPlans.push(mapFundingPlan(campaign, override, "benefit_override", benefitId, options, issues));
  }
  for (const key of Object.keys(overridesV2)) {
    if (!seenRewards.has(key)) issues.push({ code: "funding.orphan-override", detail: key });
  }

  const limits = mapLimits(campaign, options, issues);
  const deadlineRaw = campaign.participation?.responseDeadline ?? options.participationDeadline ?? null;
  const deadlineText = typeof deadlineRaw === "string" ? deadlineRaw.trim() : "";
  let participationDeadline: string | null = null;
  if (deadlineRaw !== null && deadlineText !== "") {
    if (isInstant(deadlineText)) participationDeadline = deadlineText;
    else issues.push({ code: "participation.deadline-invalid" });
  }
  const { profile, contractName } = mapProfile(campaign, issues);

  const document: CampaignContractDocument = { currency, participationDeadline, benefits, fundingPlans, limits };
  if (issues.length > 0) return { ok: false, issues };
  return { ok: true, document, profile, contractName, effectiveFrom, effectiveTo, issues };
}

export type ContractFundingSplitLookup = (benefitId: string) => PreviewFundingSplit;

/** Resolves the effective funding split per mapped benefit from a contract document. */
export function contractFundingSplitLookup(document: CampaignContractDocument): ContractFundingSplitLookup {
  const defaultPlan = document.fundingPlans.find(plan => plan.planScope === "campaign_default") ?? null;
  const overrides = new Map<string, PreviewFundingPlanV2>();
  if (defaultPlan) {
    for (const plan of document.fundingPlans) {
      if (plan.planScope !== "benefit_override" || !plan.benefitId) continue;
      const mapped = reverseFundingPlan(plan, null);
      if (mapped) overrides.set(plan.benefitId, mapped);
    }
  }
  const defaultSplit: PreviewFundingSplit = defaultPlan
    ? (reverseFundingPlan(defaultPlan, null) ? previewFundingSplitOfPlan(reverseFundingPlan(defaultPlan, null)!) : { platformBps: 10000, sellerBps: 0, partnerBps: 0 })
    : { platformBps: 10000, sellerBps: 0, partnerBps: 0 };
  return (benefitId) => {
    const override = overrides.get(benefitId);
    return override ? previewFundingSplitOfPlan(override) : defaultSplit;
  };
}

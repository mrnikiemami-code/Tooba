import type { AdminOfferCurrencyOption } from "../../../app/admin/offers/admin-offer-api";
import type { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionPreviewOwnerText, type PromotionPreviewOwnerMessageKey } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";

export type PromotionPreviewTab = "basic" | "items" | "conditions" | "customers" | "rewards" | "funding" | "limits" | "simulator";
export type PromotionPreviewScreen = "campaigns" | "templates" | "offer-discounts" | PromotionPreviewTab;
export const PROMOTION_PREVIEW_TABS: readonly PromotionPreviewTab[] = ["basic", "items", "conditions", "customers", "rewards", "funding", "limits", "simulator"];
export const PROMOTION_PREVIEW_TAB_KEYS = {
  basic: "navBasic", items: "navItems", conditions: "navConditions", customers: "navCustomers",
  rewards: "navBenefits", funding: "navParticipationFunding", limits: "navLimits", simulator: "navSimulator",
} as const satisfies Record<PromotionPreviewTab, keyof ReturnType<typeof promotionPreviewMessagesFor>>;

export type PreviewCurrencyReadiness = {
  ready: boolean;
  currency: string;
  reference: AdminOfferCurrencyOption | null;
  decimals: number;
  reason: PromotionPreviewOwnerMessageKey | null;
};

export function previewCurrencyReadiness(
  code: string | null | undefined,
  currencies: readonly AdminOfferCurrencyOption[],
  status: "loading" | "ready" | "unavailable",
): PreviewCurrencyReadiness {
  const currency = String(code ?? "").trim();
  const reference = currency ? currencies.find(row => row.code === currency) ?? null : null;
  const decimals = reference && Number.isInteger(reference.decimalPlaces) && reference.decimalPlaces >= 0 && reference.decimalPlaces <= 4
    ? reference.decimalPlaces : NaN;
  if (status === "loading") return { ready: false, currency, reference, decimals, reason: "currencyReferenceLoading" };
  if (status !== "ready") return { ready: false, currency, reference, decimals, reason: "currencyReferenceUnavailable" };
  if (!reference) return { ready: false, currency, reference, decimals, reason: "selectAValidCurrency" };
  if (!Number.isInteger(decimals)) return { ready: false, currency, reference, decimals, reason: "currencyPrecisionUnavailable" };
  return { ready: true, currency, reference, decimals, reason: null };
}

export function previewHasCanonicalName(campaign: PreviewCampaign | null | undefined): boolean {
  return Object.values(campaign?.names ?? {}).some(value => typeof value === "string" && value.trim() !== "");
}

export function previewActiveAuthoringBlockers(
  campaign: PreviewCampaign | null | undefined,
  options: { currencyReady: boolean; canonicalNames?: boolean },
): { code: string; detail?: string }[] {
  if (!campaign?.authoringBlockers?.length) return [];
  const canonicalNames = options.canonicalNames ?? previewHasCanonicalName(campaign);
  const hasExplicitPlan = Boolean(campaign.fundingPlanV2 ?? campaign.fundingPlan);
  return campaign.authoringBlockers.filter(blocker => {
    if ((blocker.code === "contract.currency-missing" || blocker.code === "contract.currency-invalid") && options.currencyReady) return false;
    if (blocker.code === "profile.translation-missing" && canonicalNames) return false;
    if (blocker.code === "funding.default-missing" && hasExplicitPlan) return false;
    return true;
  });
}

const AUTHORING_ISSUE_KEYS: Record<string, PromotionPreviewOwnerMessageKey> = {
  "contract.currency-missing": "authoringCurrencyMissing",
  "contract.currency-invalid": "authoringCurrencyInvalid",
  "profile.translation-missing": "authoringTranslationMissing",
  "profile.name-missing": "authoringNameMissing",
  "profile.name-too-long": "authoringNameTooLong",
  "profile.locale-key-invalid": "authoringLocaleInvalid",
  "profile.description-too-long": "authoringDescriptionTooLong",
  "funding.default-missing": "authoringFundingDefaultMissing",
  "funding.default-duplicate": "authoringFundingUnrepresentable",
  "funding.default-unrepresentable": "authoringFundingUnrepresentable",
  "funding.override-unrepresentable": "authoringFundingUnrepresentable",
  "funding.override-benefit-missing": "authoringFundingOverrideInvalid",
  "funding.override-benefit-unknown": "authoringFundingOverrideInvalid",
  "funding.override-duplicate": "authoringFundingOverrideInvalid",
  "funding.orphan-override": "authoringFundingOverrideInvalid",
  "gift.row-unmapped": "authoringGiftUnrepresentable",
  "customer.reference-invalid": "customerSelectionReferenceInvalid",
  "customer.invalid-value": "customerSelectionReferenceInvalid",
  "customer.staged-invalid": "customerSelectionReferenceInvalid",
  "customer.select-all-invalid": "customerSelectionReferenceInvalid",
  "customer.reference-unavailable": "customerSelectionReferenceInvalid",
  "customer.reference-stale": "customerSelectionReferenceStale",
  "customer.authority-changed": "customerSelectionAuthorityChanged",
  "customer.matching-changed": "customerSelectionMatchingChanged",
  "customer.matching-reselect-required": "customerSelectionMatchingReselect",
  "campaign.owner-required": "campaignOwnerRequired",
};

function authoringIssueKey(code: string): PromotionPreviewOwnerMessageKey | null {
  if (AUTHORING_ISSUE_KEYS[code]) return AUTHORING_ISSUE_KEYS[code]!;
  if (code.startsWith("funding.")) return "authoringFundingPlanInvalid";
  if (code.startsWith("limits.")) return "authoringLimitsInvalid";
  if (code.startsWith("benefit.")) return "authoringBenefitUnrepresentable";
  if (code.startsWith("tier.")) return "authoringTierGiftUnrepresentable";
  if (code.startsWith("gift.")) return "authoringGiftUnrepresentable";
  if (code.startsWith("condition.") || code.startsWith("rule.")) return "authoringRuleInvalid";
  if (code.startsWith("contract.") || code.startsWith("participation.")) return "authoringContractInvalid";
  return null;
}

export function previewOperationalIssueText(locale: string, codes: readonly string[]): string {
  if (!codes.length) return "";
  const keys: PromotionPreviewOwnerMessageKey[] = [];
  for (const code of codes) {
    const key = authoringIssueKey(code) ?? "operationalMappingIssues";
    if (!keys.includes(key)) keys.push(key);
  }
  return keys.map(key => promotionPreviewOwnerText(locale, key)).join(" • ");
}

/** A known domain issue is located in its responsible tab; unknown errors remain general. */
export function previewOperationalIssueDetails(locale: string, codes: readonly string[], messages: ReturnType<typeof promotionPreviewMessagesFor>): string[] {
  return [...new Set(codes.map(code => {
    const tab: PromotionPreviewTab | undefined =
      /^(profile\.|contract\.currency|campaign\.owner)/.test(code) ? "basic" :
      /^(scope\.|item\.)/.test(code) ? "items" :
      /^(rule\.|condition\.)/.test(code) ? "conditions" :
      /^customer\./.test(code) ? "customers" :
      /^(gift\.|tier\.|benefit\.)/.test(code) ? "rewards" :
      /^(funding\.|participation\.)/.test(code) ? "funding" :
      /^limits\./.test(code) ? "limits" : undefined;
    const text = previewOperationalIssueText(locale, [code]);
    return tab ? messages[PROMOTION_PREVIEW_TAB_KEYS[tab]] + ": " + text : text;
  }))];
}

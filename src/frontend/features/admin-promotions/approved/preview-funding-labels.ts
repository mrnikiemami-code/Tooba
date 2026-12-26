/** Presentation labels and formatting for the preview funding tab. */
import type { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import type { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { legacyApprovedCatalog, isOperationalCatalog } from "./catalog.ts";
import { type PreviewParticipationCandidate, type PreviewParticipationIssueCode, type PreviewParticipationRole } from "./preview-model-participation.ts";
import { PREVIEW_PARTNER_REFERENCES, type PreviewFundingIssueCode, type PreviewFundingPartyType, type PreviewFundingMode, type PreviewPartnerReference } from "./preview-funding-model.ts";
import type { PreviewFundingSplit } from "./preview-model-money.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

export type Messages = ReturnType<typeof promotionPreviewMessagesFor>;

export const PARTICIPATION_PAGE_SIZE = 8;

export const ISSUE_KEYS = {
  "funding-plan-missing": "fundingIssuePlanMissing",
  "funding-mode-unknown": "fundingIssueModeUnknown",
  "funding-share-empty": "fundingIssueShareEmpty",
  "funding-share-invalid": "fundingIssueShareInvalid",
  "funding-share-negative": "fundingIssueShareNegative",
  "funding-share-over": "fundingIssueShareOver",
  "funding-share-integer": "fundingIssueShareInteger",
  "funding-share-unsafe": "fundingIssueShareUnsafe",
  "funding-total": "fundingIssueTotal",
  "funding-zero": "fundingIssueZero",
  "funding-single-active": "fundingIssueSingleActive",
  "funding-duplicate-identity": "fundingIssueDuplicateIdentity",
  "funding-duplicate-role": "fundingIssueDuplicateRole",
  "funding-role-mismatch": "fundingIssueRoleMismatch",
  "funding-unknown-party": "fundingIssueUnknownParty",
  "funding-partner-inactive": "fundingIssuePartnerInactive",
  "funding-seller-unavailable": "fundingIssueSellerUnavailable",
  "funding-unauthorized": "fundingIssueUnauthorized",
  "funding-multi-partner-unsupported": "fundingIssueMultiPartner",
} as const satisfies Record<PreviewFundingIssueCode, keyof Messages>;

export const PARTICIPATION_ISSUE_KEYS = {
  "participation-deadline-missing": "participationDeadlineMissing",
  "participation-deadline-invalid": "participationDeadlineInvalid",
  "participation-deadline-after-start": "participationDeadlineAfterStart",
  "participation-candidates-pending": "participationIssueCandidatesPending",
  "participation-no-accepted-sellers": "participationIssueNoAccepted",
} as const satisfies Record<PreviewParticipationIssueCode, keyof Messages>;

export const ROLE_KEYS = {
  selling: "participationRoleSelling",
  "gift-supplier": "participationRoleGiftSupplier",
} as const satisfies Record<PreviewParticipationRole, keyof Messages>;

export const MODE_KEYS = {
  platform: "fundingModePlatform",
  seller: "fundingModeSeller",
  partner: "fundingModePartner",
  shared: "fundingModeShared",
} as const satisfies Record<PreviewFundingMode, keyof Messages>;

// Plain per-row payer labels in the shared table: «پلتفرم» / «فروشنده کالا» / «شریک تجاری».
// Distinct from MODE_KEYS (the method selector); MODE_KEYS wording is preserved for the selector,
// the effective-split summaries and existing approved surfaces.
export const PARTY_LABEL_KEYS = {
  platform: "fundingPayerPlatform",
  seller: "fundingPayerSeller",
  partner: "fundingPayerPartner",
} as const satisfies Record<PreviewFundingPartyType, keyof Messages>;

export type CandidateStatus = "accepted" | "pending" | "declined" | "noResponse" | "changed";

export const STATUS_KEYS = {
  accepted: "participationStatusAccepted",
  pending: "participationStatusPending",
  declined: "participationStatusRejected",
  noResponse: "participationStatusNoResponse",
  changed: "participationStatusChanged",
} as const satisfies Record<CandidateStatus, keyof Messages>;

/* ————————————————————— labels and helpers ————————————————————— */

export function candidateLabel(candidate: PreviewParticipationCandidate, names: Record<string, string>, registry: ReturnType<typeof useRegistryLocale>, messages: Messages): string {
  const fetched = names[candidate.sellerId];
  if (fetched && fetched.trim()) return fetched;
  const labels = candidate.labels;
  if (labels) {
    // Candidate labels resolve through the active registry language; a lone id label is not a name.
    const localized = resolveRegistryFixtureLabel(labels, registry, "");
    const isIdFallback = Object.keys(labels).length === 1 && localized === candidate.sellerId;
    if (localized && !isIdFallback) return localized;
  }
  return messages.participationNameUnavailable;
}

export function partnerReference(partnerId: string | null): PreviewPartnerReference | null {
  if (!partnerId) return null;
  return PREVIEW_PARTNER_REFERENCES.find((row) => row.id === partnerId) ?? null;
}

export function partnerLabel(
  partnerId: string,
  registry: ReturnType<typeof useRegistryLocale>,
  messages: Messages,
  resolved?: Record<string, string>,
  operational = isOperationalCatalog(),
): string {
  // A server-resolved registry label (real code — name) wins; it is the authoritative operational
  // identity, while the sample directory below only backs the design preview.
  const live = resolved?.[partnerId.toLowerCase()];
  if (live && live.trim()) return live;
  // Operational mode never falls back to the sample directory: an unresolved real party is reported
  // unknown rather than borrowing a sample name, even while the transport is loading or unreachable.
  if (operational) return messages.fundingIssueUnknownParty;
  const reference = partnerReference(partnerId);
  if (!reference) return messages.fundingIssueUnknownParty;
  // Verified reference labels follow the active registry language, never a two-letter guess.
  return resolveRegistryFixtureLabel(reference.labels, registry, messages.fundingIssueUnknownParty);
}

export function agreementLabel(agreement: PreviewPartnerReference["agreement"] | undefined, messages: Messages): string {
  if (agreement === "approved") return messages.agreementApproved;
  if (agreement === "pending") return messages.agreementPending;
  if (agreement === "expired") return messages.agreementExpired;
  if (agreement === "not-required") return messages.agreementNotRequired;
  return messages.agreementMissing;
}

export function partyLabel(
  partyType: PreviewFundingPartyType,
  partyId: string | null,
  sellerOptions: ReadonlyArray<{ id: string; label: string }>,
  messages: Messages,
): string {
  if (partyType === "platform") return messages.fundingModePlatform;
  if (partyType === "seller") {
    const match = sellerOptions.find((option) => option.id === partyId);
    return match?.label ?? messages.fundingIssueUnknownParty;
  }
  return partyId ? messages.fundingModePartner : messages.fundingIssueUnknownParty;
}

export function splitTextOf(split: PreviewFundingSplit | null, messages: Messages, percentText: (bps: number) => string): string {
  if (!split) return messages.fundingUnavailable;
  const parts: string[] = [];
  if (split.platformBps > 0) parts.push(`${messages.fundingModePlatform} ${percentText(split.platformBps)}`);
  if (split.sellerBps > 0) parts.push(`${messages.fundingModeSeller} ${percentText(split.sellerBps)}`);
  if (split.partnerBps > 0) parts.push(`${messages.fundingModePartner} ${percentText(split.partnerBps)}`);
  return parts.length ? parts.join(" · ") : messages.fundingIssueZero;
}

/**
 * Split text that names each distinct partner (A/B/C) instead of the aggregate "partner" bucket.
 * Falls back to the aggregate three-way text when there is no named partner breakdown.
 */
export function splitTextWithPartners(
  split: PreviewFundingSplit | null,
  partners: ReadonlyArray<{ partnerId: string; bps: number }>,
  messages: Messages,
  percentText: (bps: number) => string,
  partnerLabelOf: (partnerId: string) => string,
): string {
  if (!split) return messages.fundingUnavailable;
  const parts: string[] = [];
  if (split.platformBps > 0) parts.push(`${messages.fundingModePlatform} ${percentText(split.platformBps)}`);
  if (split.sellerBps > 0) parts.push(`${messages.fundingModeSeller} ${percentText(split.sellerBps)}`);
  if (partners.length > 0) {
    for (const row of partners) parts.push(`${partnerLabelOf(row.partnerId)} ${percentText(row.bps)}`);
  } else if (split.partnerBps > 0) {
    parts.push(`${messages.fundingModePartner} ${percentText(split.partnerBps)}`);
  }
  return parts.length ? parts.join(" · ") : messages.fundingIssueZero;
}

export function benefitTitle(reward: PreviewReward, messages: Messages, culture: string): string {
  void culture;
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage": return messages.familyPercentage;
    case "quantity-tier":
    case "spend-tier": return messages.familyTiered;
    case "line-fixed":
    case "cart-fixed": return messages.familyFixed;
    case "line-target-price":
    case "bundle-price": return messages.familySetPrice;
    case "gift-line": return reward.giftMode === "pack" ? messages.familyGiftBundle : reward.giftMode === "choice" ? messages.familyGiftChoice : messages.familyGiftProduct;
    case "shipping": return messages.familyShipping;
    case "deferred-credit": return messages.familyCashback;
    case "loyalty-points": return messages.familyLoyalty;
    default: return messages.dash;
  }
}

export function benefitSummary(reward: PreviewReward, culture: string, messages: Messages): string {
  const percent = (bps: number) => new Intl.NumberFormat(culture, { style: "percent", maximumFractionDigits: 2 }).format(bps / 10_000);
  const count = (value: number) => new Intl.NumberFormat(culture).format(value);
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage": return percent(reward.percentageBps);
    case "line-fixed":
    case "cart-fixed": return count(reward.amountMinor);
    case "line-target-price":
    case "bundle-price": return count(reward.priceMinor);
    case "quantity-tier":
    case "spend-tier": return count(reward.tiers.length);
    case "gift-line": return count(reward.design?.giftItems?.length ?? reward.components?.length ?? reward.choices?.length ?? reward.giftQty);
    case "shipping": return reward.mode === "free" ? messages.shipFreeOption : reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : count(reward.amountMinor ?? 0);
    case "deferred-credit": return reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : count(reward.amountMinor ?? 0);
    case "loyalty-points": return messages.fundingPointsNotValued;
    default: return "";
  }
}

export function giftTitle(raw: string, registry: ReturnType<typeof useRegistryLocale>, messages: Messages, catalog = legacyApprovedCatalog()): string {
  const unavailable = messages.participationNameUnavailable;
  const text = typeof raw === "string" ? raw.trim() : "";
  if (!text) return unavailable;
  if (text.startsWith("gift:") || text.startsWith("pack:")) {
    const offerId = text.slice(text.indexOf(":") + 1);
    const offer = catalog.PREVIEW_OFFERS.find((row) => row.id === offerId);
    if (!offer) return unavailable;
    const label = resolveRegistryFixtureLabel(offer.labels, registry, messages.dash);
    return label === messages.dash ? unavailable : label;
  }
  if (/^\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?$/i.test(text)) return unavailable;
  return text;
}

export function giftStatusLabel(status: string, messages: Messages): string {
  if (status === "valued") return messages.giftValuationStatusValued;
  if (status === "pending-supplier") return messages.giftValuationStatusPendingSupplier;
  if (status === "invalid") return messages.giftValuationStatusInvalid;
  if (status === "ambiguous") return messages.giftValuationAmbiguous;
  return messages.giftValuationMissing;
}

export function giftStatusTone(status: string): "success" | "warning" | "danger" {
  if (status === "valued") return "success";
  if (status === "pending-supplier") return "warning";
  return "danger";
}

export function statusTone(status: CandidateStatus): "success" | "warning" | "danger" | "neutral" {
  if (status === "accepted") return "success";
  if (status === "pending") return "warning";
  if (status === "changed") return "warning";
  return "danger";
}

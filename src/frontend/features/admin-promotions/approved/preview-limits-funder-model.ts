/**
 * OWNER-LIMITS-FORM-FINAL — derive the funder commitment rows from the effective funding resolver.
 * No identity is typed by hand, no seller is reselected and no contractual cap is invented: only the
 * parties that actually fund an authored benefit appear, ordered platform → sellers → partners.
 */
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import { previewCampaignRules } from "./preview-model-campaign.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import {
  previewEffectiveFunding,
  previewFundingContextOf,
  previewPartnerReference,
  type PreviewFundingContext,
} from "./preview-funding-model.ts";
import { previewFunderKey, previewFunderLimitOf, type PreviewFunderKind, type PreviewLimitsV2 } from "./preview-limits-model.ts";
import { resolveRegistryFixtureLabel, type RegistryLocaleState } from "../../../lib/i18n/registry-locale-model.ts";

type PreviewLabelRegistry = Pick<RegistryLocaleState, "locale" | "languages">;


export type PreviewDerivedFunder = {
  key: string;
  kind: PreviewFunderKind;
  identityId: string | null;
  /** Localized partner label, or null for platform/seller-default (labelled by the form). */
  partnerLabel: string | null;
  capMinor: number | null;
};

export type PreviewDerivedFunders = {
  platform: boolean;
  sellerShare: boolean;
  partners: Array<{ id: string; label: string | null }>;
  /** True when the funding intent cannot be resolved (unsettled plan); rows are then not authoritative. */
  unreadable: boolean;
};

export function previewFundingContextFor(campaign: PreviewCampaign, edition: PreviewEdition, operationalPartners?: boolean): PreviewFundingContext {
  return previewFundingContextOf(edition, campaign.ownerSellerId ?? null, false, operationalPartners);
}

/**
 * Which funders an authored campaign actually uses. A v2 plan that is not settled is reported as
 * unreadable so the form can stay honest instead of showing a guessed row set.
 */
export function previewDerivedFunders(campaign: PreviewCampaign, edition: PreviewEdition, registry: PreviewLabelRegistry, operationalPartners?: boolean): PreviewDerivedFunders {
  const context = previewFundingContextFor(campaign, edition, operationalPartners);
  const rewards = previewCampaignRules(campaign).flatMap((rule) => rule.rewards);
  let platform = false;
  let sellerShare = false;
  let unreadable = false;
  const partners = new Map<string, string | null>();
  for (const reward of rewards) {
    const effective = previewEffectiveFunding(
      { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
      context,
      reward.funding,
    );
    if (!effective.ok || !effective.split) { unreadable = true; continue; }
    if (effective.split.platformBps > 0) platform = true;
    if (effective.split.sellerBps > 0) sellerShare = true;
    for (const partner of effective.partners) {
      if (partner.bps <= 0) continue;
      const ref = context.operationalPartners ? null : previewPartnerReference(partner.partnerId);
      // Never fall back to the raw partner id/UUID in a consumer-facing label.
      const label = ref ? resolveRegistryFixtureLabel(ref.labels, registry, "") : "";
      partners.set(partner.partnerId, label || null);
    }
  }
  return {
    platform,
    sellerShare,
    partners: [...partners.entries()].map(([id, label]) => ({ id, label })),
    unreadable,
  };
}

/** Rows in canonical order with their authored cap (from explicit v2 only; absent = unlimited). */
export function previewFunderRows(campaign: PreviewCampaign, edition: PreviewEdition, registry: PreviewLabelRegistry, operationalPartners?: boolean): { rows: PreviewDerivedFunder[]; derived: PreviewDerivedFunders } {
  const derived = previewDerivedFunders(campaign, edition, registry, operationalPartners);
  const limits: PreviewLimitsV2 | undefined = campaign.limitsV2;
  const capOf = (kind: PreviewFunderKind, identityId: string | null): number | null =>
    limits ? previewFunderLimitOf(limits, kind, identityId)?.capMinor ?? null : null;
  const rows: PreviewDerivedFunder[] = [];
  if (derived.platform) {
    rows.push({ key: previewFunderKey("platform", null), kind: "platform", identityId: null, partnerLabel: null, capMinor: capOf("platform", null) });
  }
  if (derived.sellerShare) {
    rows.push({ key: previewFunderKey("seller", null), kind: "seller", identityId: null, partnerLabel: null, capMinor: capOf("seller", null) });
  }
  for (const partner of derived.partners) {
    rows.push({ key: previewFunderKey("partner", partner.id), kind: "partner", identityId: partner.id, partnerLabel: partner.label, capMinor: capOf("partner", partner.id) });
  }
  return { rows, derived };
}


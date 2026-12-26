/** Presentation gate for the existing gift editor; the Promotion server is authoritative. */
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import {
  previewFundingAllowedModes,
  previewNewFundingPlanV2,
  previewValidateFundingPlan,
  type PreviewFundingContext,
  type PreviewFundingPlanV2,
} from "./preview-funding-model.ts";

export type GiftReferenceEditAccess = "all" | "own" | "none";
export type GiftFundingCampaign = Pick<PreviewCampaign, "ownerSellerId" | "fundingPlan" | "benefitFunding" | "fundingPlanV2" | "benefitFundingV2" | "authoringSource">;

export function legacyFundingToV2(plan: PreviewCampaign["fundingPlan"],
  ownerSellerId: string | null | undefined): PreviewFundingPlanV2 | null {
  if (!plan) return null;
  const mode = plan.mode;
  if (mode !== "platform" && mode !== "seller" && mode !== "partner" && mode !== "shared") return null;
  return {
    version: 2, mode,
    allocations: plan.allocations.map(row => ({
      id: row.id, partyType: row.partyType,
      partyId: row.partyType === "platform" ? "platform" : row.partyType === "seller" ? row.partyId ?? ownerSellerId ?? "seller" : row.partyId,
      shareBps: row.shareBps, shareRaw: row.shareBps === null ? null : String(row.shareBps / 100),
    })),
  };
}

/** Authoritative default for a brand-new draft derived from explicit context, never a persisted gap. */
export function derivedNewDraftFunding(campaign: GiftFundingCampaign, context: PreviewFundingContext): PreviewFundingPlanV2 {
  const mode = context.ownerSellerId && previewFundingAllowedModes(context).includes("seller") ? "seller" : "platform";
  return previewNewFundingPlanV2(mode, context);
}

export function contractDefaultFunding(campaign: GiftFundingCampaign): PreviewFundingPlanV2 | null {
  const explicit = campaign.fundingPlanV2 ?? legacyFundingToV2(campaign.fundingPlan, campaign.ownerSellerId);
  if (explicit) return explicit;
  if (campaign.authoringSource === "new" || campaign.authoringSource === "persisted") return null;
  return { version: 2, mode: "platform",
    allocations: [{ id: "campaign-default-platform", partyType: "platform", partyId: "platform", shareBps: 10000, shareRaw: "100" }] };
}

export function contractBenefitFundingOverride(campaign: GiftFundingCampaign, benefitId: string): PreviewFundingPlanV2 | null {
  return campaign.benefitFundingV2?.[benefitId] ?? legacyFundingToV2(campaign.benefitFunding?.[benefitId], campaign.ownerSellerId);
}

export function giftReferenceEditAccess(campaign: GiftFundingCampaign, benefitId: string,
  context: PreviewFundingContext, lane: "admin" | "seller", actorSellerId?: string | null): GiftReferenceEditAccess {
  const raw = contractBenefitFundingOverride(campaign, benefitId) ?? contractDefaultFunding(campaign)
    ?? (campaign.authoringSource === "new" ? derivedNewDraftFunding(campaign, context) : null);
  if (!raw) return "none";
  // The wire contract treats a null single-party share as 100%; shared plans must be exact.
  const plan = raw.mode !== "shared" && raw.allocations.length === 1 && raw.allocations[0]?.shareBps === null
    ? { ...raw, allocations: raw.allocations.map(row => ({ ...row, shareBps: 10000, shareRaw: "100" })) } : raw;
  if (!previewValidateFundingPlan(plan, context).ok
    || (plan.mode === "shared" && plan.allocations.some(row => !Number.isSafeInteger(row.shareBps) || (row.shareBps ?? 0) <= 0))) return "none";
  if (plan.allocations.some(row => row.partyType === "platform" && (row.shareBps ?? 0) > 0))
    return lane === "admin" ? "all" : "none";
  // S11 F04: an authorized platform admin may nominate the initial supplier gift even when the
  // benefit is fully seller-funded; the server derives the supplier from the selected Offer/Bundle
  // reference. Seller-owned campaigns keep their own lane, and sellers never gain admin draft access.
  if (lane === "admin") return campaign.ownerSellerId ? "none" : "all";
  return lane === "seller" && actorSellerId && campaign.ownerSellerId
    && actorSellerId.toLowerCase() === campaign.ownerSellerId.toLowerCase() ? "own" : "none";
}

export function giftReferenceRowEditable(access: GiftReferenceEditAccess, actorSellerId: string | null | undefined,
  supplierId: string | null | undefined): boolean {
  return access === "all" || (access === "own" && Boolean(actorSellerId && supplierId
    && actorSellerId.toLowerCase() === supplierId.toLowerCase()));
}

/**
 * Shared contract-mapper primitives: deterministic identifiers, primitive guards and the
 * option/result shapes shared by the forward and reverse Promotion contract mapping.
 */
import type { CampaignContractDocument, CampaignContractProfile } from "../api/campaign-contract-api.ts";
import type { PreviewEdition } from "../approved/preview-model-final-preview.ts";
import { deterministicGuid, isGuid } from "./preview-ids.ts";

export type ContractMapperIssue = { code: string; detail?: string };

export type ContractMapperOptions = {
  currency?: string | null;
  ownerSellerId?: string | null;
  edition?: PreviewEdition;
  sellerAuthorized?: boolean;
  partnerIdOf?: (partnerId: string) => string | null;
  sellerPartyIdOf?: (sellerId: string) => string | null;
  bundleOfferIdOf?: (bundleId: string, revision: number) => string | null;
  bundleRevisionOf?: (bundleId: string) => number | null;
  participationDeadline?: string | null;
};

export type ContractMappingResult =
  | {
      ok: true;
      document: CampaignContractDocument;
      profile: CampaignContractProfile;
      contractName: string;
      effectiveFrom: string;
      effectiveTo: string;
      issues: ContractMapperIssue[];
    }
  | { ok: false; issues: ContractMapperIssue[] };

export const isInt = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v);
export const isIntIn = (v: unknown, min: number, max: number): v is number => isInt(v) && v >= min && v <= max;
export const isFiniteNumber = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v);
export const normalizeGuid = (v: unknown): string | null => (isGuid(v) && v.toLowerCase() !== "00000000-0000-0000-0000-000000000000" ? v.toLowerCase() : null);
export const isInstant = (v: unknown): v is string => typeof v === "string" && /(?:Z|[+-]\d\d:\d\d)$/i.test(v) && Number.isFinite(Date.parse(v));
export const localeKey = /^[A-Za-z0-9_-]{1,32}$/;

export const contractId = (...parts: readonly (string | number | null | undefined)[]) => deterministicGuid("s11-contract", ...parts);

export function idsOf(campaignId: string, rewardId: string) {
  const benefitId = normalizeGuid(rewardId) ?? contractId(campaignId, "benefit", rewardId);
  return {
    benefitId,
    giftRowId: (key: string) => contractId(benefitId, "gift-row", key),
    setPriceTargetId: (offerId: string) => contractId(benefitId, "set-price-target", offerId),
    combinationItemId: (productId: string) => contractId(benefitId, "combination-item", productId),
    tierId: (tierId: string) => contractId(benefitId, "tier", tierId),
  };
}

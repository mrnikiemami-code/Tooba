/** Exact immutable commitment wire values; never parse monetary longs into JS Numbers. */
import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";

export type CampaignGiftCommitment = {
  commitmentId: string; revisionId: string; benefitId: string; giftItemId: string | null; tierGiftId: string | null;
  rowKind: "offer" | "bundle"; referenceOfferId: string; bundleId: string | null; bundleRevision: number | null;
  quantity: number; supplierPartyId: string; authority: "marketplace" | "supplier"; planId: string;
  market: string; currency: string; currencyDecimalPlaces: number; salesChannel: number; priceId: string;
  unitPriceMinor: string; totalMinor: string; customerChargeMinor: string; committedAt: string;
  shares: { allocationId: string; partyType: "platform" | "seller" | "partner"; partyId: string | null;
    shareBps: number; shareAmountMinor: string }[];
};

const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const record = (raw: unknown): Record<string, unknown> =>
  raw && typeof raw === "object" && !Array.isArray(raw) ? raw as Record<string, unknown> : invalid();
const id = (raw: unknown): string => typeof raw === "string" && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(raw)
  && raw !== "00000000-0000-0000-0000-000000000000" ? raw.toLowerCase() : invalid();
const optionalId = (raw: unknown) => raw == null ? null : id(raw);
const minor = (raw: unknown): string => typeof raw === "string" && /^(0|[1-9][0-9]{0,18})$/.test(raw)
  && BigInt(raw) <= BigInt("9223372036854775807") ? raw : invalid();

export function readGiftCommitments(raw: unknown, revisionId: string | null): CampaignGiftCommitment[] {
  if (raw == null) return [];
  if (!Array.isArray(raw)) return invalid();
  const seen = new Set<string>();
  return raw.map((value): CampaignGiftCommitment => {
    const row = record(value);
    const commitmentId = id(row.commitmentId), rowRevision = id(row.revisionId);
    const giftItemId = optionalId(row.giftItemId), tierGiftId = optionalId(row.tierGiftId);
    const bundleId = optionalId(row.bundleId), bundleRevision = row.bundleRevision == null ? null : row.bundleRevision;
    if (seen.has(commitmentId) || revisionId !== rowRevision || (giftItemId === null) === (tierGiftId === null)
      || (row.rowKind !== "offer" && row.rowKind !== "bundle")
      || (row.rowKind === "offer" ? bundleId !== null || bundleRevision !== null
        : !bundleId || typeof bundleRevision !== "number" || !Number.isSafeInteger(bundleRevision) || bundleRevision < 1)
      || typeof row.quantity !== "number" || !Number.isFinite(row.quantity) || row.quantity <= 0
      || (row.authority !== "marketplace" && row.authority !== "supplier")
      || typeof row.market !== "string" || !row.market.trim()
      || typeof row.currency !== "string" || !/^[A-Z]{3}$/.test(row.currency)
      || typeof row.currencyDecimalPlaces !== "number" || !Number.isInteger(row.currencyDecimalPlaces)
      || row.currencyDecimalPlaces < 0 || row.currencyDecimalPlaces > 4
      || typeof row.salesChannel !== "number" || !Number.isInteger(row.salesChannel) || row.salesChannel < 0 || row.salesChannel > 5
      || typeof row.committedAt !== "string" || !Number.isFinite(Date.parse(row.committedAt))
      || !Array.isArray(row.shares) || row.shares.length === 0) return invalid();
    seen.add(commitmentId);
    const unitPriceMinor = minor(row.unitPriceMinor), totalMinor = minor(row.totalMinor), customerChargeMinor = minor(row.customerChargeMinor);
    if (unitPriceMinor === "0" || totalMinor === "0" || customerChargeMinor !== "0") return invalid();
    const allocations = new Set<string>();
    const shares: CampaignGiftCommitment["shares"] = row.shares.map(value => {
      const share = record(value), allocationId = id(share.allocationId), partyId = optionalId(share.partyId);
      const partyType = share.partyType, shareBps = share.shareBps;
      if (allocations.has(allocationId) || (partyType !== "platform" && partyType !== "seller" && partyType !== "partner")
        || (partyType === "partner" && !partyId) || typeof shareBps !== "number"
        || !Number.isInteger(shareBps) || shareBps < 1 || shareBps > 10000) return invalid();
      allocations.add(allocationId);
      return { allocationId, partyType, partyId, shareBps, shareAmountMinor: minor(share.shareAmountMinor) };
    });
    if (shares.reduce((sum, share) => sum + share.shareBps, 0) !== 10000
      || shares.reduce((sum, share) => sum + BigInt(share.shareAmountMinor), BigInt(0)) !== BigInt(totalMinor)) return invalid();
    return { commitmentId, revisionId: rowRevision, benefitId: id(row.benefitId), giftItemId, tierGiftId,
      rowKind: row.rowKind, referenceOfferId: id(row.referenceOfferId), bundleId, bundleRevision: bundleRevision as number | null,
      quantity: row.quantity, supplierPartyId: id(row.supplierPartyId), authority: row.authority, planId: id(row.planId),
      market: row.market, currency: row.currency, currencyDecimalPlaces: row.currencyDecimalPlaces, salesChannel: row.salesChannel, priceId: id(row.priceId),
      unitPriceMinor, totalMinor, customerChargeMinor, committedAt: row.committedAt, shares };
  });
}

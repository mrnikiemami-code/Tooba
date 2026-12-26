import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";

type AdminOwner = Exclude<CampaignCustomerOwner, { kind: "seller" }>;
export type CampaignParticipationRequest = (path: string, init: RequestInit) => Promise<Response>;
export type CampaignParticipationSummary = {
  campaignId: string;
  status: "draft" | "confirmed";
  confirmedRevision: number | null;
  responseDeadline: string | null;
  totalRecipients: number;
  pending: number;
  accepted: number;
  declined: number;
  expired: number;
  excluded: number;
  superseded: number;
  pendingGiftReplacements: number;
  approvedGiftReplacements: number;
};

const count = (value: unknown): value is number => typeof value === "number" && Number.isSafeInteger(value) && value >= 0;
const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const record = (value: unknown): Record<string, unknown> =>
  value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : invalid();
const instant = (value: unknown): value is string =>
  typeof value === "string" && /(?:Z|[+-]\d\d:\d\d)$/i.test(value) && Number.isFinite(Date.parse(value));

/** Reads the owning campaign's frozen-revision summary. No client-derived counts or automatic retry. */
export async function readCampaignParticipationSummary(
  scope: { campaignId: string; owner: AdminOwner },
  request: CampaignParticipationRequest,
  signal?: AbortSignal,
): Promise<CampaignParticipationSummary> {
  const d = await participationRequest(participationPath(scope), request, { method: "GET", signal });
  const campaignId = scope.campaignId.toLowerCase();
  if (typeof d.campaignId !== "string" || d.campaignId.toLowerCase() !== campaignId
      || (d.status !== "draft" && d.status !== "confirmed")
      || !count(d.totalRecipients) || !count(d.pending) || !count(d.accepted) || !count(d.declined)
      || !count(d.expired) || !count(d.excluded) || !count(d.superseded)) return invalid();
  const confirmedRevision = d.confirmedRevision ?? null;
  const responseDeadline = d.responseDeadline ?? null;
  if (confirmedRevision !== null && (!count(confirmedRevision) || confirmedRevision < 1)) return invalid();
  if (responseDeadline !== null && !instant(responseDeadline)) return invalid();
  const pendingGiftReplacements = d.pendingGiftReplacements ?? 0;
  const approvedGiftReplacements = d.approvedGiftReplacements ?? 0;
  if (!count(pendingGiftReplacements) || !count(approvedGiftReplacements)) return invalid();
  const sum = d.pending + d.accepted + d.declined + d.expired + d.excluded;
  // Superseded is historical, not a part of today's recipient population.
  if (!Number.isSafeInteger(sum) || sum !== d.totalRecipients
      || (confirmedRevision === null && (responseDeadline !== null || sum !== 0))
      || (confirmedRevision !== null && (d.status !== "confirmed" || responseDeadline === null))) return invalid();
  return {
    campaignId, status: d.status, confirmedRevision, responseDeadline,
    totalRecipients: d.totalRecipients, pending: d.pending, accepted: d.accepted,
    declined: d.declined, expired: d.expired, excluded: d.excluded, superseded: d.superseded,
    pendingGiftReplacements, approvedGiftReplacements,
  };
}

type Scope = { campaignId: string; owner: AdminOwner };
const guid = (value: unknown): value is string => typeof value === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";
const statuses = ["pending", "accepted", "declined", "expired", "excluded", "superseded"] as const;
const roles = ["selling", "gift-supplier"] as const;
export type ParticipationRosterStatus = typeof statuses[number];
export type ParticipationRosterRole = typeof roles[number];
const fingerprints = (value: unknown): value is string => typeof value === "string" && /^[0-9a-f]{64}$/i.test(value);
const rowKinds = ["offer", "bundle"] as const;
const proposalStatuses = ["pending", "approved", "rejected", "withdrawn", "invalidated"] as const;
export type ParticipationGiftProposalStatus = typeof proposalStatuses[number];
const nullableGuid = (value: unknown): value is string | null => value === null || guid(value);
const nullableInstant = (value: unknown): value is string | null => value === null || instant(value);
const minorNonNegative = (value: unknown): value is number => count(value);
const finitePositive = (value: unknown): value is number => typeof value === "number" && Number.isFinite(value) && value > 0;

export type ParticipationGiftReplacementShare = {
  allocationId: string; allocationOrder: number; partyType: string; partyId: string | null;
  shareBps: number; shareAmountMinor: number;
};
export type ParticipationGiftReplacementSide = {
  revisionId: string; benefitId: string; tierId: string | null; giftRowId: string;
  rowKind: typeof rowKinds[number]; referenceOfferId: string; bundleId: string | null;
  bundleRevision: number | null; quantity: number; authority: string; planId: string;
  market: string; currency: string; currencyDecimalPlaces: number; salesChannel: number;
  priceId: string; unitPriceMinor: number; totalMinor: number; customerChargeMinor: number;
  shares: ParticipationGiftReplacementShare[];
};
export type ParticipationGiftReplacementProposal = {
  proposalId: string; requestId: string; campaignId: string; campaignRevision: number;
  revisionId: string; proposalVersion: number; status: ParticipationGiftProposalStatus;
  termsFingerprint: string; originalTermsFingerprint: string; proposedTermsFingerprint: string;
  benefitId: string; tierId: string | null; giftRowId: string;
  originalRowKind: typeof rowKinds[number]; originalReferenceOfferId: string;
  originalBundleId: string | null; originalBundleRevision: number | null;
  proposedRowKind: typeof rowKinds[number]; proposedReferenceOfferId: string;
  proposedBundleId: string | null; proposedBundleRevision: number | null;
  quantity: number; authority: string; planId: string; market: string; currency: string;
  currencyDecimalPlaces: number; salesChannel: number; proposedPriceId: string;
  proposedUnitPriceMinor: number; proposedTotalMinor: number; customerChargeMinor: number;
  original: ParticipationGiftReplacementSide | null; proposed: ParticipationGiftReplacementSide | null;
  responseDeadline: string; submittedByPartyId: string; submittedAt: string;
  decidedByActorId: string | null; decidedAt: string | null;
};
export type ParticipationGiftReplacementAgreement = {
  agreementId: string; proposalId: string; requestId: string; campaignId: string;
  campaignRevision: number; revisionId: string; termsFingerprint: string;
  sellerPartyId: string; proposalVersion: number; benefitId: string; tierId: string | null;
  giftRowId: string; original: ParticipationGiftReplacementSide | null;
  proposed: ParticipationGiftReplacementSide | null; approvedByActorId: string; approvedAt: string;
};
export type ParticipationRosterRow = {
  sellerPartyId: string; displayName: string | null; roles: ParticipationRosterRole[];
  status: ParticipationRosterStatus; canExclude: boolean; requestId: string | null;
  allowSellerGiftReplacement: boolean;
  pendingGiftReplacement: ParticipationGiftReplacementProposal | null;
  giftReplacementHistory: ParticipationGiftReplacementProposal[];
  effectiveGiftReplacement: ParticipationGiftReplacementAgreement | null;
};

function readGiftShare(raw: unknown): ParticipationGiftReplacementShare {
  const s = record(raw);
  if (!guid(s.allocationId) || !count(s.allocationOrder) || typeof s.partyType !== "string"
      || !s.partyType.trim() || !nullableGuid(s.partyId) || !count(s.shareBps) || s.shareBps > 10000
      || !minorNonNegative(s.shareAmountMinor)) return invalid();
  return {
    allocationId: s.allocationId.toLowerCase(), allocationOrder: s.allocationOrder,
    partyType: s.partyType, partyId: s.partyId === null ? null : s.partyId.toLowerCase(),
    shareBps: s.shareBps, shareAmountMinor: s.shareAmountMinor,
  };
}

function readGiftSide(raw: unknown): ParticipationGiftReplacementSide {
  const s = record(raw);
  if (!guid(s.revisionId) || !guid(s.benefitId) || !nullableGuid(s.tierId) || !guid(s.giftRowId)
      || (s.rowKind !== "offer" && s.rowKind !== "bundle") || !guid(s.referenceOfferId)
      || !nullableGuid(s.bundleId)
      || (s.bundleRevision !== null && (!count(s.bundleRevision) || s.bundleRevision < 1))
      || !finitePositive(s.quantity) || typeof s.authority !== "string" || !s.authority.trim()
      || !guid(s.planId) || typeof s.market !== "string" || !s.market.trim()
      || typeof s.currency !== "string" || !/^[A-Z]{3}$/.test(s.currency)
      || !count(s.currencyDecimalPlaces) || s.currencyDecimalPlaces > 4 || !count(s.salesChannel)
      || !guid(s.priceId) || !minorNonNegative(s.unitPriceMinor) || !minorNonNegative(s.totalMinor)
      || !minorNonNegative(s.customerChargeMinor) || !Array.isArray(s.shares) || s.shares.length === 0) return invalid();
  const shares = s.shares.map(readGiftShare);
  if (new Set(shares.map(share => share.allocationId)).size !== shares.length) return invalid();
  if ((s.rowKind === "bundle") !== (s.bundleId !== null) || (s.rowKind === "bundle") !== (s.bundleRevision !== null)) return invalid();
  return {
    revisionId: s.revisionId.toLowerCase(), benefitId: s.benefitId.toLowerCase(),
    tierId: s.tierId === null ? null : s.tierId.toLowerCase(), giftRowId: s.giftRowId.toLowerCase(),
    rowKind: s.rowKind, referenceOfferId: s.referenceOfferId.toLowerCase(),
    bundleId: s.bundleId === null ? null : s.bundleId.toLowerCase(),
    bundleRevision: s.bundleRevision, quantity: s.quantity, authority: s.authority,
    planId: s.planId.toLowerCase(), market: s.market, currency: s.currency,
    currencyDecimalPlaces: s.currencyDecimalPlaces, salesChannel: s.salesChannel,
    priceId: s.priceId.toLowerCase(), unitPriceMinor: s.unitPriceMinor, totalMinor: s.totalMinor,
    customerChargeMinor: s.customerChargeMinor, shares,
  };
}

function readGiftProposal(raw: unknown): ParticipationGiftReplacementProposal {
  const p = record(raw);
  const status = p.status as ParticipationGiftProposalStatus;
  if (!guid(p.proposalId) || !guid(p.requestId) || !guid(p.campaignId) || !count(p.campaignRevision) || p.campaignRevision < 1
      || !guid(p.revisionId) || !count(p.proposalVersion) || p.proposalVersion < 1 || !proposalStatuses.includes(status)
      || !fingerprints(p.termsFingerprint) || !fingerprints(p.originalTermsFingerprint) || !fingerprints(p.proposedTermsFingerprint)
      || !guid(p.benefitId) || !nullableGuid(p.tierId) || !guid(p.giftRowId)
      || (p.originalRowKind !== "offer" && p.originalRowKind !== "bundle") || !guid(p.originalReferenceOfferId)
      || !nullableGuid(p.originalBundleId)
      || (p.originalBundleRevision !== null && (!count(p.originalBundleRevision) || p.originalBundleRevision < 1))
      || (p.proposedRowKind !== "offer" && p.proposedRowKind !== "bundle") || !guid(p.proposedReferenceOfferId)
      || !nullableGuid(p.proposedBundleId)
      || (p.proposedBundleRevision !== null && (!count(p.proposedBundleRevision) || p.proposedBundleRevision < 1))
      || !finitePositive(p.quantity) || typeof p.authority !== "string" || !p.authority.trim()
      || !guid(p.planId) || typeof p.market !== "string" || !p.market.trim()
      || typeof p.currency !== "string" || !/^[A-Z]{3}$/.test(p.currency)
      || !count(p.currencyDecimalPlaces) || p.currencyDecimalPlaces > 4 || !count(p.salesChannel)
      || !guid(p.proposedPriceId) || !minorNonNegative(p.proposedUnitPriceMinor)
      || !minorNonNegative(p.proposedTotalMinor) || !minorNonNegative(p.customerChargeMinor)
      || !instant(p.responseDeadline) || !guid(p.submittedByPartyId) || !instant(p.submittedAt)
      || !nullableGuid(p.decidedByActorId) || !nullableInstant(p.decidedAt)) return invalid();
  const original = p.original == null ? null : readGiftSide(p.original);
  const proposed = p.proposed == null ? null : readGiftSide(p.proposed);
  if (original && (original.giftRowId !== p.giftRowId.toLowerCase() || original.benefitId !== p.benefitId.toLowerCase()
      || original.referenceOfferId !== p.originalReferenceOfferId.toLowerCase() || original.quantity !== p.quantity
      || original.rowKind !== p.originalRowKind)) return invalid();
  if (proposed && (proposed.giftRowId !== p.giftRowId.toLowerCase() || proposed.benefitId !== p.benefitId.toLowerCase()
      || proposed.referenceOfferId !== p.proposedReferenceOfferId.toLowerCase() || proposed.quantity !== p.quantity
      || proposed.rowKind !== p.proposedRowKind)) return invalid();
  return {
    proposalId: p.proposalId.toLowerCase(), requestId: p.requestId.toLowerCase(),
    campaignId: p.campaignId.toLowerCase(), campaignRevision: p.campaignRevision,
    revisionId: p.revisionId.toLowerCase(), proposalVersion: p.proposalVersion, status,
    termsFingerprint: p.termsFingerprint.toLowerCase(), originalTermsFingerprint: p.originalTermsFingerprint.toLowerCase(),
    proposedTermsFingerprint: p.proposedTermsFingerprint.toLowerCase(), benefitId: p.benefitId.toLowerCase(),
    tierId: p.tierId === null ? null : p.tierId.toLowerCase(), giftRowId: p.giftRowId.toLowerCase(),
    originalRowKind: p.originalRowKind, originalReferenceOfferId: p.originalReferenceOfferId.toLowerCase(),
    originalBundleId: p.originalBundleId === null ? null : p.originalBundleId.toLowerCase(),
    originalBundleRevision: p.originalBundleRevision, proposedRowKind: p.proposedRowKind,
    proposedReferenceOfferId: p.proposedReferenceOfferId.toLowerCase(),
    proposedBundleId: p.proposedBundleId === null ? null : p.proposedBundleId.toLowerCase(),
    proposedBundleRevision: p.proposedBundleRevision, quantity: p.quantity, authority: p.authority,
    planId: p.planId.toLowerCase(), market: p.market, currency: p.currency,
    currencyDecimalPlaces: p.currencyDecimalPlaces, salesChannel: p.salesChannel,
    proposedPriceId: p.proposedPriceId.toLowerCase(), proposedUnitPriceMinor: p.proposedUnitPriceMinor,
    proposedTotalMinor: p.proposedTotalMinor, customerChargeMinor: p.customerChargeMinor,
    original, proposed, responseDeadline: p.responseDeadline, submittedByPartyId: p.submittedByPartyId.toLowerCase(),
    submittedAt: p.submittedAt, decidedByActorId: p.decidedByActorId === null ? null : p.decidedByActorId.toLowerCase(),
    decidedAt: p.decidedAt,
  };
}

function readGiftAgreement(raw: unknown): ParticipationGiftReplacementAgreement {
  const a = record(raw);
  if (!guid(a.agreementId) || !guid(a.proposalId) || !guid(a.requestId) || !guid(a.campaignId)
      || !count(a.campaignRevision) || a.campaignRevision < 1 || !guid(a.revisionId) || !fingerprints(a.termsFingerprint)
      || !guid(a.sellerPartyId) || !count(a.proposalVersion) || a.proposalVersion < 1
      || !guid(a.benefitId) || !nullableGuid(a.tierId) || !guid(a.giftRowId)
      || !guid(a.approvedByActorId) || !instant(a.approvedAt)) return invalid();
  const original = a.original == null ? null : readGiftSide(a.original);
  const proposed = a.proposed == null ? null : readGiftSide(a.proposed);
  if (!proposed || proposed.giftRowId !== a.giftRowId.toLowerCase() || proposed.benefitId !== a.benefitId.toLowerCase()) return invalid();
  return {
    agreementId: a.agreementId.toLowerCase(), proposalId: a.proposalId.toLowerCase(),
    requestId: a.requestId.toLowerCase(), campaignId: a.campaignId.toLowerCase(),
    campaignRevision: a.campaignRevision, revisionId: a.revisionId.toLowerCase(),
    termsFingerprint: a.termsFingerprint.toLowerCase(), sellerPartyId: a.sellerPartyId.toLowerCase(),
    proposalVersion: a.proposalVersion, benefitId: a.benefitId.toLowerCase(),
    tierId: a.tierId === null ? null : a.tierId.toLowerCase(), giftRowId: a.giftRowId.toLowerCase(),
    original, proposed, approvedByActorId: a.approvedByActorId.toLowerCase(), approvedAt: a.approvedAt,
  };
}
export type ParticipationRosterPage = {
  campaignId: string; confirmedRevision: number; page: number; pageSize: 20;
  totalCount: number; rows: ParticipationRosterRow[];
};

function participationPath(scope: Scope): string {
  if (scope.owner.kind !== "platform" && scope.owner.kind !== "admin-seller")
    throw new RangeError("invalid-campaign-participation-owner");
  return campaignCustomerTreePath(scope).replace(/\/customer-targeting$/, "/participation");
}

async function participationRequest(path: string, request: CampaignParticipationRequest, init: RequestInit) {
  let response: Response;
  try {
    response = await request(path, { ...init, headers: {
      Accept: "application/json", ...(init.body ? { "Content-Type": "application/json" } : {}),
    } });
  } catch {
    throw new CampaignCustomerApiError(0, "host-unreachable");
  }
  const raw: unknown = await response.json().catch(() => null);
  if (!response.ok) {
    const code = raw && typeof raw === "object" ? (raw as Record<string, unknown>).errorCode : undefined;
    throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
  }
  if (response.status !== 200) return invalid();
  return record(raw);
}

export async function readCampaignParticipationRoster(scope: Scope, revision: number, page: number,
  search: string, request: CampaignParticipationRequest, signal?: AbortSignal): Promise<ParticipationRosterPage> {
  if (!count(revision) || revision < 1 || !count(page) || page < 1 || page > 100000 || search.trim().length > 64)
    throw new RangeError("invalid-campaign-participation-roster");
  const query = new URLSearchParams({ revision: String(revision), page: String(page), search: search.trim() });
  const d = await participationRequest(participationPath(scope) + "/recipients?" + query, request, { method: "GET", signal });
  const campaignId = scope.campaignId.toLowerCase();
  if (!guid(d.campaignId) || d.campaignId.toLowerCase() !== campaignId || d.confirmedRevision !== revision
      || d.page !== page || d.pageSize !== 20 || !count(d.totalCount) || !Array.isArray(d.rows)
      || d.rows.length !== Math.min(20, Math.max(0, d.totalCount - (page - 1) * 20))) return invalid();
  const seen = new Set<string>();
  const rows = d.rows.map((raw): ParticipationRosterRow => {
    const row = record(raw);
    const status = row.status as ParticipationRosterStatus;
    if (!guid(row.sellerPartyId) || seen.has(row.sellerPartyId.toLowerCase())
        || !statuses.includes(status) || !Array.isArray(row.roles) || row.roles.length === 0
        || !row.roles.every(role => roles.includes(role)) || new Set(row.roles).size !== row.roles.length
        || (row.displayName !== null && (typeof row.displayName !== "string" || !row.displayName.trim()))
        || typeof row.canExclude !== "boolean" || (row.canExclude && status !== "pending" && status !== "accepted")
        || (row.allowSellerGiftReplacement !== undefined && typeof row.allowSellerGiftReplacement !== "boolean")
        || (row.requestId != null && !guid(row.requestId))
        || (row.giftReplacementHistory !== undefined && !Array.isArray(row.giftReplacementHistory)))
      return invalid();
    const requestId = row.requestId == null ? null : row.requestId.toLowerCase();
    const pendingGiftReplacement = row.pendingGiftReplacement == null ? null : readGiftProposal(row.pendingGiftReplacement);
    const history = row.giftReplacementHistory == null ? []
      : (row.giftReplacementHistory as unknown[]).map(readGiftProposal);
    const effectiveGiftReplacement = row.effectiveGiftReplacement == null ? null : readGiftAgreement(row.effectiveGiftReplacement);
    const sellerPartyId = row.sellerPartyId.toLowerCase();
    const proposals = pendingGiftReplacement ? [pendingGiftReplacement, ...history] : history;
    if (proposals.some(item => item.campaignId !== campaignId
        || (requestId !== null && item.requestId !== requestId))
        || (effectiveGiftReplacement !== null
          && (effectiveGiftReplacement.campaignId !== campaignId
            || effectiveGiftReplacement.sellerPartyId !== sellerPartyId
            || (requestId !== null && effectiveGiftReplacement.requestId !== requestId)))) return invalid();
    seen.add(sellerPartyId);
    return { sellerPartyId, displayName: row.displayName as string | null,
      roles: row.roles as ParticipationRosterRole[], status, canExclude: row.canExclude,
      requestId, allowSellerGiftReplacement: row.allowSellerGiftReplacement === true,
      pendingGiftReplacement, giftReplacementHistory: history, effectiveGiftReplacement };
  });
  return { campaignId, confirmedRevision: revision, page, pageSize: 20, totalCount: d.totalCount, rows };
}

export async function excludeCampaignParticipant(scope: Scope, revision: number, sellerPartyId: string,
  request: CampaignParticipationRequest, signal?: AbortSignal): Promise<void> {
  if (!count(revision) || revision < 1 || !guid(sellerPartyId)) throw new RangeError("invalid-campaign-participation-exclusion");
  const d = await participationRequest(participationPath(scope) + "/exclude", request, {
    method: "POST", body: JSON.stringify({ campaignRevision: revision, sellerPartyId }), signal,
  });
  if (!guid(d.campaignId) || d.campaignId.toLowerCase() !== scope.campaignId.toLowerCase()
      || d.campaignRevision !== revision || !guid(d.sellerPartyId)
      || d.sellerPartyId.toLowerCase() !== sellerPartyId.toLowerCase() || d.status !== "excluded") return invalid();
}

export type CampaignGiftReplacementDecisionInput = {
  requestId: string; proposalId: string; proposalVersion: number; termsFingerprint: string;
};
export type CampaignGiftReplacementDecisionReceipt = {
  campaignId: string; campaignRevision: number; requestId: string; sellerPartyId: string;
  proposalId: string; proposalVersion: number; proposalStatus: "approved" | "rejected";
  requestStatus: string; termsFingerprint: string; originalTermsFingerprint: string;
  proposedTermsFingerprint: string; agreement: ParticipationGiftReplacementAgreement | null;
};

/** Admin decision bound to the exact displayed proposal version and fingerprint; never a free-form edit. */
export async function decideCampaignGiftReplacement(scope: Scope, input: CampaignGiftReplacementDecisionInput,
  approve: boolean, request: CampaignParticipationRequest, signal?: AbortSignal): Promise<CampaignGiftReplacementDecisionReceipt> {
  if (!guid(input.requestId) || !guid(input.proposalId) || !count(input.proposalVersion) || input.proposalVersion < 1
      || !fingerprints(input.termsFingerprint)) throw new RangeError("invalid-campaign-gift-replacement-decision");
  const action = approve ? "approve" : "reject";
  const d = await participationRequest(participationPath(scope) + "/gift-replacement/" + action, request, {
    method: "POST",
    body: JSON.stringify({
      requestId: input.requestId, proposalId: input.proposalId,
      proposalVersion: input.proposalVersion, termsFingerprint: input.termsFingerprint,
    }),
    signal,
  });
  const expectedProposal = approve ? "approved" : "rejected";
  const expectedRequest = approve ? "accepted" : "pending";
  if (!guid(d.campaignId) || d.campaignId.toLowerCase() !== scope.campaignId.toLowerCase()
      || !count(d.campaignRevision) || d.campaignRevision < 1
      || !guid(d.requestId) || d.requestId.toLowerCase() !== input.requestId.toLowerCase()
      || !guid(d.sellerPartyId) || !guid(d.proposalId) || d.proposalId.toLowerCase() !== input.proposalId.toLowerCase()
      || d.proposalVersion !== input.proposalVersion || d.proposalStatus !== expectedProposal
      || typeof d.requestStatus !== "string" || d.requestStatus !== expectedRequest || !fingerprints(d.termsFingerprint)
      || d.termsFingerprint.toLowerCase() !== input.termsFingerprint.toLowerCase()
      || !fingerprints(d.originalTermsFingerprint) || !fingerprints(d.proposedTermsFingerprint)) return invalid();
  const agreement = d.agreement == null ? null : readGiftAgreement(d.agreement);
  if (approve) {
    if (!agreement || agreement.proposalId !== input.proposalId.toLowerCase()
        || agreement.requestId !== input.requestId.toLowerCase()
        || agreement.campaignId !== scope.campaignId.toLowerCase()
        || agreement.campaignRevision !== d.campaignRevision
        || agreement.proposalVersion !== input.proposalVersion
        || agreement.termsFingerprint !== d.termsFingerprint.toLowerCase()
        || agreement.sellerPartyId !== d.sellerPartyId.toLowerCase()) return invalid();
  } else if (agreement !== null) return invalid();
  return {
    campaignId: d.campaignId.toLowerCase(), campaignRevision: d.campaignRevision,
    requestId: d.requestId.toLowerCase(), sellerPartyId: d.sellerPartyId.toLowerCase(),
    proposalId: d.proposalId.toLowerCase(), proposalVersion: d.proposalVersion,
    proposalStatus: expectedProposal, requestStatus: d.requestStatus,
    termsFingerprint: d.termsFingerprint.toLowerCase(),
    originalTermsFingerprint: d.originalTermsFingerprint.toLowerCase(),
    proposedTermsFingerprint: d.proposedTermsFingerprint.toLowerCase(), agreement,
  };
}

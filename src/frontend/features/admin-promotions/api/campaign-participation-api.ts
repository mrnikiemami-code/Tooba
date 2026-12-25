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
  const sum = d.pending + d.accepted + d.declined + d.expired + d.excluded;
  // Superseded is historical, not a part of today's recipient population.
  if (!Number.isSafeInteger(sum) || sum !== d.totalRecipients
      || (confirmedRevision === null && (responseDeadline !== null || sum !== 0))
      || (confirmedRevision !== null && (d.status !== "confirmed" || responseDeadline === null))) return invalid();
  return {
    campaignId, status: d.status, confirmedRevision, responseDeadline,
    totalRecipients: d.totalRecipients, pending: d.pending, accepted: d.accepted,
    declined: d.declined, expired: d.expired, excluded: d.excluded, superseded: d.superseded,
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
export type ParticipationRosterRow = {
  sellerPartyId: string; displayName: string | null; roles: ParticipationRosterRole[];
  status: ParticipationRosterStatus; canExclude: boolean;
};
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
        || typeof row.canExclude !== "boolean" || (row.canExclude && status !== "pending" && status !== "accepted"))
      return invalid();
    seen.add(row.sellerPartyId.toLowerCase());
    return { sellerPartyId: row.sellerPartyId.toLowerCase(), displayName: row.displayName as string | null,
      roles: row.roles as ParticipationRosterRole[], status, canExclude: row.canExclude };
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

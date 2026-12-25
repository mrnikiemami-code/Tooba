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
  if (scope.owner.kind !== "platform" && scope.owner.kind !== "admin-seller")
    throw new RangeError("invalid-campaign-participation-owner");
  const path = campaignCustomerTreePath(scope).replace(/\/customer-targeting$/, "/participation");
  let response: Response;
  try {
    response = await request(path, { method: "GET", headers: { Accept: "application/json" }, signal });
  } catch {
    throw new CampaignCustomerApiError(0, "host-unreachable");
  }
  const raw: unknown = await response.json().catch(() => null);
  if (!response.ok) {
    const code = raw && typeof raw === "object" ? (raw as Record<string, unknown>).errorCode : undefined;
    throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
  }
  if (response.status !== 200) return invalid();
  const d = record(raw);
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

import { toHostGridQuery } from "../../../design-system/app-data-grid/grid-query-mapper.ts";
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";

export type CampaignCustomerOwner =
  | { kind: "platform" }
  | { kind: "admin-seller"; sellerPartyId: string }
  | { kind: "seller" };

export type CampaignCustomerTreeScope = {
  campaignId: string;
  owner: CampaignCustomerOwner;
};

export type CampaignCustomerScope = CampaignCustomerTreeScope & {
  side: "include" | "exclude";
  criterionId: string;
  allowDraftCriterion?: boolean;
};

export type CampaignCustomerSession = {
  sessionId: string;
  selectionSetId: string;
  criterionId: string;
  side: "include" | "exclude";
  baseCampaignRevision: number;
  baseSetRevision: number;
  revision: number;
  memberCount: number;
  state: "editing" | "confirmed" | "cancelled" | "expired";
  expiresAt?: string;
  committedCampaignRevision?: number;
  committedSetRevision?: number;
};

export type CampaignCustomerCommitted = {
  selectionSetId?: string;
  side: "include" | "exclude";
  criterionId: string;
  memberCount: number;
  campaignRevision: number;
  setRevision: number;
};

export type CampaignCustomerRow = {
  id: string;
  customerUserId: string;
  displayName?: string;
  contactMobile?: string;
  orderCount: number;
  lastOrderAt?: string;
  status: string;
  isSelected: boolean;
};

export class CampaignCustomerApiError extends Error {
  readonly status: number;
  readonly code: string;
  constructor(status: number, code: string) {
    super(code);
    this.status = status;
    this.code = code;
    this.name = "CampaignCustomerApiError";
  }
}

const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const guid = (value: unknown): value is string =>
  typeof value === "string" && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";
const fingerprint = (value: unknown): value is string => typeof value === "string" && /^[0-9a-f]{64}$/i.test(value);
const count = (value: unknown): value is number =>
  typeof value === "number" && Number.isSafeInteger(value) && value >= 0;
const record = (value: unknown): Record<string, unknown> =>
  value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : invalid();

export function campaignCustomerTreePath(scope: CampaignCustomerTreeScope): string {
  if (!guid(scope.campaignId)) throw new RangeError("invalid-campaign-customer-scope");
  const owner = scope.owner;
  if (owner.kind === "admin-seller" && !guid(owner.sellerPartyId)) throw new RangeError("invalid-seller-scope");
  return (owner.kind === "seller" ? "/v1/seller" : "/v1/admin")
    + "/promotion-campaigns/" + scope.campaignId
    + (owner.kind === "admin-seller" ? "/seller/" + owner.sellerPartyId : "")
    + "/customer-targeting";
}

export function campaignCustomerPath(scope: CampaignCustomerScope): string {
  if (!guid(scope.criterionId)) throw new RangeError("invalid-campaign-customer-scope");
  return campaignCustomerTreePath(scope);
}

function session(value: unknown, scope: CampaignCustomerScope): CampaignCustomerSession {
  const s = record(value);
  if (!guid(s.sessionId) || !guid(s.selectionSetId) || s.criterionId !== scope.criterionId.toLowerCase()
      || s.side !== scope.side || !count(s.baseCampaignRevision) || !count(s.baseSetRevision)
      || !count(s.revision) || s.revision < 1 || !count(s.memberCount)
      || !["editing", "confirmed", "cancelled", "expired"].includes(String(s.state))) return invalid();
  if (s.state === "confirmed" && (!count(s.committedCampaignRevision) || !count(s.committedSetRevision))) return invalid();
  return s as CampaignCustomerSession;
}

function idsWithin(ids: readonly string[], max: number) {
  if (ids.length > max || ids.some(id => !guid(id)) || new Set(ids).size !== ids.length)
    throw new RangeError("invalid-campaign-customer-id-batch");
}

export function campaignCustomerMatchingQuery(query: GridServerQuery) {
  if (!Number.isSafeInteger(query.page) || query.page < 1 || query.page > Math.floor(2147483647 / 20) || !Number.isSafeInteger(query.pageSize)
      || query.pageSize < 1 || query.pageSize > 20) throw new RangeError("invalid-campaign-customer-page");
  return toHostGridQuery(query);
}

/** Scoped wire client. Authentication headers come from the existing caller's authenticated panel transport.
 * No authority, actor or market is taken from selection payloads. No full membership endpoint exists.
 * Caller owns operation UUIDs and reuses the same UUID/body on transport retry. */
export function createCampaignCustomerSelectionApi(scope: CampaignCustomerScope,
  request: (path: string, init: RequestInit) => Promise<Response>) {
  const base = campaignCustomerPath(scope);
  async function send(path: string, body?: unknown): Promise<unknown> {
    let response: Response;
    try {
      response = await request(base + path, body === undefined
        ? { method: "GET", headers: { Accept: "application/json" } }
        : { method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" }, body: JSON.stringify(body) });
    } catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const error = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new CampaignCustomerApiError(response.status, typeof error === "string" ? error : `admin.http.${response.status}`);
    }
    return data;
  }
  const route = (id: string, suffix = "") => {
    if (!guid(id)) throw new RangeError("invalid-campaign-customer-session");
    return "/edit-sessions/" + id + suffix;
  };
  const readSession = (data: unknown, id?: string) => {
    const result = session(data, scope);
    if (id && result.sessionId !== id) return invalid();
    return result;
  };
  const mutation = async (id: string, suffix: string, body: unknown) =>
    readSession(record(await send(route(id, suffix), body)).session, id);

  return {
    async committed(): Promise<CampaignCustomerCommitted> {
      const data = record(await send("/committed/" + scope.side + "/" + scope.criterionId));
      if (data.side !== scope.side || data.criterionId !== scope.criterionId.toLowerCase() || !count(data.memberCount)
          || !count(data.campaignRevision) || data.campaignRevision < 1 || !count(data.setRevision)
          || (data.selectionSetId != null && !guid(data.selectionSetId))) return invalid();
      return data as CampaignCustomerCommitted;
    },
    async begin(requestId: string, expectedCampaignRevision: number, expectedSetRevision: number) {
      if (!guid(requestId) || !count(expectedCampaignRevision) || expectedCampaignRevision < 1 || !count(expectedSetRevision)) throw new RangeError("invalid-request-id-or-revision");
      return readSession(await send("/edit-sessions", {
        requestId, side: scope.side, criterionId: scope.criterionId, expectedCampaignRevision, expectedSetRevision,
        ...(scope.allowDraftCriterion ? { allowDraftCriterion: true } : {}),
      }));
    },
    async get(id: string) { return readSession(await send(route(id)), id); },
    async page(id: string, expectedRevision: number, query: GridServerQuery, selectedOnly: boolean) {
      const data = record(await send(route(id, selectedOnly ? "/selected/query" : "/candidates/query"), {
        expectedRevision, query: campaignCustomerMatchingQuery(query),
      }));
      if (data.sessionRevision !== expectedRevision || data.page !== query.page || data.pageSize !== query.pageSize
          || !count(data.totalCount) || !Array.isArray(data.rows) || data.rows.length > query.pageSize
          || data.rows.length > data.totalCount) return invalid();
      const rows = data.rows.map((raw): CampaignCustomerRow => {
        const row = record(raw);
        if (!guid(row.customerUserId) || !count(row.orderCount) || typeof row.status !== "string"
            || typeof row.isSelected !== "boolean" || (selectedOnly && !row.isSelected)) return invalid();
        return { id: row.customerUserId, customerUserId: row.customerUserId,
          displayName: typeof row.displayName === "string" ? row.displayName : undefined,
          contactMobile: typeof row.contactMobile === "string" ? row.contactMobile : undefined,
          orderCount: row.orderCount, lastOrderAt: typeof row.lastOrderAt === "string" ? row.lastOrderAt : undefined,
          status: row.status, isSelected: row.isSelected };
      });
      if (new Set(rows.map(row => row.id)).size !== rows.length) return invalid();
      return { rows, total: data.totalCount };
    },
    async probe(id: string, expectedRevision: number, ids: readonly string[]) {
      idsWithin(ids, 20);
      if (!ids.length) return [];
      const data = record(await send(route(id, "/probe"), { expectedRevision, ids }));
      if (data.sessionRevision !== expectedRevision || !Array.isArray(data.selectedIds)
          || data.selectedIds.length > ids.length || data.selectedIds.some(v => !ids.includes(v))
          || new Set(data.selectedIds).size !== data.selectedIds.length) return invalid();
      return data.selectedIds as string[];
    },
    async delta(id: string, expectedRevision: number, operationId: string, add: readonly string[], remove: readonly string[]) {
      idsWithin([...add, ...remove], 200);
      if (add.length + remove.length === 0) throw new RangeError("empty-campaign-customer-delta");
      if (!guid(operationId)) throw new RangeError("invalid-operation-id");
      return mutation(id, "/delta", { expectedRevision, operationId, add, remove });
    },
    async preview(query: GridServerQuery) {
      const data = record(await send("/matching/preview", campaignCustomerMatchingQuery(query)));
      if (!count(data.matchingCount) || !fingerprint(data.fingerprint)) return invalid();
      return { matchingCount: data.matchingCount, fingerprint: data.fingerprint };
    },
    async selectAll(id: string, expectedRevision: number, operationId: string, query: GridServerQuery,
      preview: { matchingCount: number; fingerprint: string }) {
      if (!guid(operationId) || !count(preview.matchingCount) || !fingerprint(preview.fingerprint)) throw new RangeError("invalid-operation");
      return mutation(id, "/select-all", { expectedRevision, operationId, query: campaignCustomerMatchingQuery(query),
        expectedMatchingCount: preview.matchingCount, confirmedFingerprint: preview.fingerprint });
    },
    async clear(id: string, expectedRevision: number, operationId: string) {
      if (!guid(operationId)) throw new RangeError("invalid-operation-id");
      return mutation(id, "/clear", { expectedRevision, operationId });
    },
    async confirm(id: string, expectedRevision: number) {
      const result = readSession(await send(route(id, "/confirm"), { expectedRevision }), id);
      return result.state === "confirmed" ? result : invalid();
    },
    async cancel(id: string, expectedRevision: number) {
      const result = readSession(await send(route(id, "/cancel"), { expectedRevision }), id);
      if (result.state !== "cancelled") return invalid();
    },
  };
}

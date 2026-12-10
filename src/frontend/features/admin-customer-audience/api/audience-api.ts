/**
 * Owner-scoped CustomerAudience client: references, members, assignment history and the bounded
 * explicit assignment delta. Every call goes to the module-owned route of the current owner scope;
 * actor identity stays in the existing admin header and is never part of a request body.
 */
import { adminHeaders, ADMIN_DEV_ACTOR_HEADER } from "../../../app/admin/admin-api.ts";
import { currentActor, readSellerPartyId, sellerHeaders } from "../../../app/vendor-panel/seller-api.ts";

export type AudienceOwner =
  | { kind: "platform" }
  | { kind: "admin-seller"; sellerPartyId: string }
  | { kind: "seller" };

export type AudienceKind = "MembershipLevel" | "CustomerGroup";

export type AudienceLabel = { languageId: string; text: string };

export type AudienceReferenceRow = {
  id: string;
  kind: AudienceKind;
  code: string;
  active: boolean;
  revision: number;
  labels: AudienceLabel[];
};

export type AudienceReferencePage = { rows: AudienceReferenceRow[]; total: number; page: number; pageSize: number };

export type AudienceMemberRow = { customerUserId: string; displayName: string; revision: number; assignedAt: string };

export type AudienceMemberPage = {
  rows: AudienceMemberRow[];
  total: number;
  page: number;
  pageSize: number;
  referenceActive: boolean;
  referenceRevision: number;
};

export type AudienceAssignmentRow = {
  id: string;
  referenceId: string;
  kind: AudienceKind;
  from: string;
  to: string | null;
  assignedBy: string;
  endedBy: string | null;
};

export type AudienceAssignmentPage = { rows: AudienceAssignmentRow[]; revision: number; total: number; page: number; pageSize: number };

export type AudienceAction = "SetLevel" | "ClearLevel" | "AddGroup" | "RemoveGroup";

export type AudienceCustomerRevision = { customerUserId: string; revision: number };

export type AudienceAssignmentReceipt = { customers: AudienceCustomerRevision[]; changedCount: number };

export class AudienceApiError extends Error {
  readonly status: number;
  readonly code: string;
  constructor(status: number, code: string) {
    super(code);
    this.status = status;
    this.code = code;
    this.name = "AudienceApiError";
  }
}

const guid = (value: unknown): value is string => typeof value === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";
const count = (value: unknown): value is number => typeof value === "number" && Number.isSafeInteger(value) && value >= 0;
const invalid = (): never => { throw new AudienceApiError(0, "admin.invalid-response"); };
const record = (value: unknown): Record<string, unknown> =>
  value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : invalid();

export function audienceBasePath(owner: AudienceOwner): string {
  if (owner.kind === "admin-seller" && !guid(owner.sellerPartyId)) throw new RangeError("invalid-seller-scope");
  return (owner.kind === "seller" ? "/v1/seller" : "/v1/admin") + "/customer-audience"
    + (owner.kind === "admin-seller" ? "/seller/" + owner.sellerPartyId.toLowerCase() : "");
}

/** Capture the existing panel identity for this client; never reuse admin actor on a seller route.
 * A stale client cannot send a pending operation under a newly selected panel identity. */
export function createAudienceRequestHeaders(owner: AudienceOwner) {
  if (owner.kind === "seller") {
    const sellerId = readSellerPartyId(), actor = currentActor();
    return (extra?: Record<string, string>) => {
      if (!sellerId || readSellerPartyId() !== sellerId || currentActor() !== actor)
        throw new AudienceApiError(409, "customer-audience.conflict");
      return sellerHeaders(sellerId, actor, extra);
    };
  }
  const actor = adminHeaders()[ADMIN_DEV_ACTOR_HEADER];
  return (extra?: Record<string, string>) => {
    const headers = adminHeaders(extra);
    if (headers[ADMIN_DEV_ACTOR_HEADER] !== actor) throw new AudienceApiError(409, "customer-audience.conflict");
    return headers;
  };
}

function parseLabel(raw: unknown): AudienceLabel {
  const row = record(raw);
  if (!guid(row.languageId) || typeof row.text !== "string") return invalid();
  return { languageId: row.languageId.toLowerCase(), text: row.text };
}

function parseReference(raw: unknown, kind: AudienceKind): AudienceReferenceRow {
  const row = record(raw);
  if (!guid(row.id) || row.code == null || typeof row.code !== "string" || !row.code.trim()
      || typeof row.isActive !== "boolean" || !Number.isSafeInteger(row.revision) || (row.revision as number) < 1
      || !Array.isArray(row.labels)) return invalid();
  return { id: row.id.toLowerCase(), kind, code: row.code, active: row.isActive, revision: row.revision as number,
    labels: row.labels.map(parseLabel) };
}

const PAGE_SIZE = 20;

export function createAudienceApi(owner: AudienceOwner) {
  const base = audienceBasePath(owner);
  const headers = createAudienceRequestHeaders(owner);
  async function send(path: string, init: RequestInit): Promise<unknown> {
    let response: Response;
    const requestHeaders = headers(init.body ? { "Content-Type": "application/json" } : undefined);
    try { response = await fetch(base + path, { ...init, headers: requestHeaders, credentials: "same-origin", cache: "no-store" }); }
    catch { throw new AudienceApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new AudienceApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
    }
    return data;
  }
  const referenceRoute = (kind: AudienceKind, suffix = "") => "/references/" + kind + suffix;
  const body = (init: Omit<RequestInit, "body">, value: unknown): RequestInit => ({ ...init, body: JSON.stringify(value) });
  return {
    /** One bounded page per kind; all rows validated before any of them is returned. */
    async references(kind: AudienceKind, page: number, search: string, activeOnly: boolean): Promise<AudienceReferencePage> {
      if (!Number.isSafeInteger(page) || page < 1 || search.length > 128) return invalid();
      const params = new URLSearchParams({ activeOnly: String(activeOnly), page: String(page), pageSize: String(PAGE_SIZE), search: search.trim() });
      const data = record(await send(referenceRoute(kind) + "?" + params, { method: "GET" }));
      if (data.page !== page || data.pageSize !== PAGE_SIZE || !count(data.totalCount) || !Array.isArray(data.rows)
          || data.rows.length > PAGE_SIZE || data.rows.length > (data.totalCount as number)) return invalid();
      const rows = data.rows.map(raw => parseReference(raw, kind));
      if (new Set(rows.map(row => row.id)).size !== rows.length) return invalid();
      return { rows, total: data.totalCount as number, page, pageSize: PAGE_SIZE };
    },
    async resolve(kind: AudienceKind, ids: readonly string[]): Promise<AudienceReferenceRow[]> {
      if (ids.length === 0) return [];
      if (ids.length > 200 || ids.some(id => !guid(id)) || new Set(ids).size !== ids.length) throw new RangeError("invalid-resolve-batch");
      const data = await send(referenceRoute(kind, "/resolve"), body({ method: "POST" }, { ids }));
      if (!Array.isArray(data) || data.length !== ids.length) return invalid();
      const rows = data.map(raw => parseReference(raw, kind));
      if (rows.some(row => !ids.includes(row.id))) return invalid();
      return rows;
    },
    async create(kind: AudienceKind, code: string, labels: readonly AudienceLabel[]): Promise<AudienceReferenceRow> {
      if (!code.trim() || code.length > 64) throw new RangeError("invalid-code");
      const data = await send(referenceRoute(kind), body({ method: "POST" }, { code: code.trim(), labels }));
      return parseReference(data, kind);
    },
    async rename(kind: AudienceKind, id: string, expectedRevision: number, labels: readonly AudienceLabel[]): Promise<AudienceReferenceRow> {
      if (!guid(id) || !count(expectedRevision) || expectedRevision < 1) throw new RangeError("invalid-rename");
      const data = await send(referenceRoute(kind, "/" + id + "/labels"), body({ method: "PUT" }, { expectedRevision, labels }));
      return parseReference(data, kind);
    },
    async setRetired(kind: AudienceKind, id: string, expectedRevision: number, retire: boolean): Promise<AudienceReferenceRow> {
      if (!guid(id) || !count(expectedRevision) || expectedRevision < 1) throw new RangeError("invalid-retire");
      const data = await send(referenceRoute(kind, "/" + id + (retire ? "/retire" : "/reactivate")),
        body({ method: "POST" }, { expectedRevision }));
      return parseReference(data, kind);
    },
    async members(kind: AudienceKind, id: string, page: number, search: string): Promise<AudienceMemberPage> {
      if (!guid(id) || !Number.isSafeInteger(page) || page < 1 || search.length > 128) return invalid();
      const params = new URLSearchParams({ page: String(page), pageSize: String(PAGE_SIZE), search: search.trim() });
      const data = record(await send(referenceRoute(kind, "/" + id + "/members?" + params), { method: "GET" }));
      if (data.page !== page || data.pageSize !== PAGE_SIZE || !count(data.totalCount) || !count(data.referenceRevision)
          || typeof data.referenceIsActive !== "boolean" || !Array.isArray(data.rows) || data.rows.length > PAGE_SIZE) return invalid();
      const rows = data.rows.map((raw): AudienceMemberRow => {
        const row = record(raw);
        if (!guid(row.customerUserId) || typeof row.displayName !== "string" || !count(row.revision)
            || typeof row.assignedAt !== "string" || !Number.isFinite(Date.parse(row.assignedAt))) return invalid();
        return { customerUserId: row.customerUserId.toLowerCase(), displayName: row.displayName,
          revision: row.revision, assignedAt: row.assignedAt };
      });
      return { rows, total: data.totalCount, page, pageSize: PAGE_SIZE,
        referenceActive: data.referenceIsActive, referenceRevision: data.referenceRevision };
    },
    async assignments(customerUserId: string, currentOnly: boolean, page: number): Promise<AudienceAssignmentPage> {
      if (!guid(customerUserId) || !Number.isSafeInteger(page) || page < 1) return invalid();
      const params = new URLSearchParams({ currentOnly: String(currentOnly), page: String(page), pageSize: String(PAGE_SIZE) });
      const data = record(await send("/assignments/" + customerUserId + "?" + params, { method: "GET" }));
      if (!count(data.revision) || !count(data.totalCount) || data.page !== page || data.pageSize !== PAGE_SIZE
          || !Array.isArray(data.rows) || data.rows.length > PAGE_SIZE) return invalid();
      const rows = data.rows.map((raw): AudienceAssignmentRow => {
        const row = record(raw);
        const kind = row.kind === 1 || row.kind === "MembershipLevel" ? "MembershipLevel"
          : row.kind === 2 || row.kind === "CustomerGroup" ? "CustomerGroup" : invalid();
        if (!guid(row.id) || !guid(row.referenceId) || typeof row.from !== "string" || !Number.isFinite(Date.parse(row.from))
            || (row.to != null && (typeof row.to !== "string" || !Number.isFinite(Date.parse(row.to))))
            || !guid(row.assignedBy) || (row.endedBy != null && !guid(row.endedBy))) return invalid();
        return { id: row.id.toLowerCase(), referenceId: row.referenceId.toLowerCase(), kind,
          from: row.from, to: typeof row.to === "string" ? row.to : null,
          assignedBy: row.assignedBy.toLowerCase(), endedBy: typeof row.endedBy === "string" ? row.endedBy.toLowerCase() : null };
      });
      return { rows, revision: data.revision, total: data.totalCount, page, pageSize: PAGE_SIZE };
    },
    /** One explicit action per call; the Host validates the whole delta atomically. */
    async assign(action: AudienceAction, referenceId: string | null, customers: readonly AudienceCustomerRevision[]): Promise<AudienceAssignmentReceipt> {
      if (customers.length === 0 || customers.length > 200) throw new RangeError("invalid-assignment-batch");
      if (customers.some(c => !guid(c.customerUserId) || !count(c.revision)) || new Set(customers.map(c => c.customerUserId)).size !== customers.length) throw new RangeError("invalid-assignment-customers");
      if (action === "ClearLevel" ? referenceId !== null : !guid(referenceId)) throw new RangeError("invalid-assignment-reference");
      const data = record(await send("/assignments", body({ method: "POST" }, { action, referenceId, customers })));
      if (!count(data.changedCount) || data.changedCount > customers.length || !Array.isArray(data.customers) || data.customers.length !== customers.length) return invalid();
      const result = data.customers.map((raw): AudienceCustomerRevision => {
        const row = record(raw);
        if (!guid(row.customerUserId) || !count(row.revision)) return invalid();
        return { customerUserId: row.customerUserId.toLowerCase(), revision: row.revision };
      });
      if (new Set(result.map(row => row.customerUserId)).size !== result.length || result.some(row => !customers.some(c => c.customerUserId.toLowerCase() === row.customerUserId))) return invalid();
      return { customers: result, changedCount: data.changedCount };
    },
  };
}

export type AudienceApi = ReturnType<typeof createAudienceApi>;

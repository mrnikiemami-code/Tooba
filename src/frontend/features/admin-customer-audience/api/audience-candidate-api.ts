/**
 * Bounded candidate page over the Order-owned population through the module-owned
 * /assignment-candidates/query route. Never returns more than the owner contract allows (20 rows).
 */
import { adminHeaders } from "../../../app/admin/admin-api.ts";
import { SELLER_PARTY_HEADER, readSellerPartyId } from "../../../app/vendor-panel/seller-api.ts";
import { toHostGridQuery } from "../../../design-system/app-data-grid/grid-query-mapper.ts";
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { AudienceApiError, audienceBasePath, type AudienceOwner } from "./audience-api.ts";

export type AudienceCandidateRow = {
  id: string;
  customerUserId: string;
  displayName: string;
  orderCount: number;
  lastOrderAt: string | null;
  status: "Active" | "Inactive";
};

export type AudienceCandidatePage = { rows: AudienceCandidateRow[]; total: number };

const guid = (value: unknown): value is string => typeof value === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";
const count = (value: unknown): value is number => typeof value === "number" && Number.isSafeInteger(value) && value >= 0;
const invalid = (): never => { throw new AudienceApiError(0, "admin.invalid-response"); };
const record = (value: unknown): Record<string, unknown> =>
  value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : invalid();
const PAGE_SIZE = 20;

/** Order owns filtering; the UI passes only search + page. Any other predicate is refused. */
export function candidateQuery(query: GridServerQuery) {
  if (Object.keys(query.filters ?? {}).length || query.advancedFilter?.conditions.length) {
    throw new RangeError("unsupported-candidate-predicate");
  }
  return toHostGridQuery({ page: query.page, pageSize: PAGE_SIZE, sorts: [], filters: {}, search: query.search });
}

export function createAudienceCandidateApi(owner: AudienceOwner) {
  const base = audienceBasePath(owner);
  async function send(path: string, value: unknown): Promise<unknown> {
    let response: Response;
    try {
      response = await fetch(base + path, { method: "POST", credentials: "same-origin", cache: "no-store",
        headers: owner.kind === "seller"
          ? { ...adminHeaders({ "Content-Type": "application/json" }), [SELLER_PARTY_HEADER]: readSellerPartyId() ?? "" }
          : adminHeaders({ "Content-Type": "application/json" }),
        body: JSON.stringify(value) });
    } catch { throw new AudienceApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new AudienceApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
    }
    return data;
  }
  function candidate(raw: unknown): AudienceCandidateRow {
    const row = record(raw);
    if (!guid(row.customerUserId) || typeof row.displayName !== "string" || !count(row.orderCount)
        || (row.status !== "Active" && row.status !== "Inactive")
        || (row.lastOrderAt != null && !Number.isFinite(Date.parse(row.lastOrderAt as string)))) return invalid();
    return { id: row.customerUserId.toLowerCase(), customerUserId: row.customerUserId.toLowerCase(),
      displayName: row.displayName, orderCount: row.orderCount,
      lastOrderAt: typeof row.lastOrderAt === "string" ? row.lastOrderAt : null, status: row.status };
  }
  return {
    async page(query: GridServerQuery): Promise<AudienceCandidatePage> {
      const page = record(await send("/assignment-candidates/query", { query: candidateQuery(query) }));
      if (!Array.isArray(page.items) || page.items.length > PAGE_SIZE || !count(page.totalCount)
          || page.page !== query.page || page.pageSize !== PAGE_SIZE) return invalid();
      const rows = page.items.map(candidate);
      if (new Set(rows.map(row => row.id)).size !== rows.length) return invalid();
      return { rows, total: page.totalCount };
    },
    /** One bounded page of display rows for the given identities; the caller supplies at most 20 distinct IDs. */
    async hydrate(ids: readonly string[]): Promise<AudienceCandidateRow[]> {
      if (ids.length === 0) return [];
      if (ids.length > PAGE_SIZE || ids.some(id => !guid(id)) || new Set(ids).size !== ids.length) {
        throw new RangeError("invalid-candidate-hydrate");
      }
      const data = await send("/assignment-candidates/hydrate", { customerUserIds: ids });
      if (!Array.isArray(data) || data.length > ids.length) return invalid();
      const rows = data.map(candidate);
      if (new Set(rows.map(row => row.id)).size !== rows.length || rows.some(row => !ids.includes(row.customerUserId))) return invalid();
      return rows;
    },
  };
}

export type AudienceCandidateApi = ReturnType<typeof createAudienceCandidateApi>;

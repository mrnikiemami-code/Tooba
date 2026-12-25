import type { GridFilterValue, GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";

export type BenefitOfferSelectionScope =
  | { kind: "platform" }
  | { kind: "seller"; sellerPartyId: string }
  | { kind: "seller-self" };

export type BenefitOfferSelectionQuery = {
  page: number;
  pageSize: number;
  searchTerms: string[];
  priceMin: number | null;
  priceMax: number | null;
};

export type BenefitOfferSelectionSession = {
  sessionId: string;
  selectionSetId?: string | null;
  ownerSellerId?: string | null;
  currency: string;
  specialPriceMinor: number;
  market: string;
  baseSetRevision: number;
  revision: number;
  memberCount: number;
  state: "editing" | "confirmed" | "cancelled" | "expired";
  expiresAt: string;
  closedAt?: string | null;
  committedSetRevision?: number | null;
  clearedBase?: boolean;
};

export type BenefitOfferSelectionSet = {
  selectionSetId: string;
  ownerSellerId?: string | null;
  currency: string;
  specialPriceMinor: number;
  market: string;
  memberCount: number;
  revision: number;
  updatedAt: string;
};

export type BenefitOfferSelectionPage = { offerIds: string[]; totalCount: number; revision: number };
export type BenefitOfferSelectionMatching = { matchingCount: number; fingerprint: string };
export type BenefitOfferSelectionReasonCounts = {
  missing: number;
  statusInactive: number;
  sellerScope: number;
  currencyMismatch: number;
  priceMissing: number;
  priceAboveOrEqual: number;
};
export type BenefitOfferSelectionRevalidation = {
  valid: boolean;
  invalidCount: number;
  reasons: BenefitOfferSelectionReasonCounts;
  set: BenefitOfferSelectionSet;
};

export class BenefitOfferSelectionApiError extends Error {
  readonly status: number;
  readonly code: string;
  constructor(status: number, code: string) {
    super(code);
    this.status = status;
    this.code = code;
    this.name = "BenefitOfferSelectionApiError";
  }
}

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export const isSelectionGuid = (value: unknown): value is string =>
  typeof value === "string" && guidPattern.test(value) && value !== "00000000-0000-0000-0000-000000000000";

const count = (value: unknown): value is number => typeof value === "number" && Number.isSafeInteger(value) && value >= 0;
const record = (value: unknown): Record<string, unknown> => {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
  return value as Record<string, unknown>;
};

export function benefitOfferSelectionBase(scope: BenefitOfferSelectionScope): string {
  if (scope.kind === "seller-self") return "/v1/seller/promotion-benefit-offer-selections";
  return scope.kind === "seller"
    ? "/v1/admin/promotion-benefit-offer-selections/seller/" + scope.sellerPartyId
    : "/v1/admin/promotion-benefit-offer-selections";
}

/** Maps the shared grid query onto the server's normalized SKU/eligibility predicate; unsupported filters fail closed. */
export function toBenefitOfferSelectionQuery(query: GridServerQuery): BenefitOfferSelectionQuery {
  if (!Number.isSafeInteger(query.page) || query.page < 1 || query.page > 100000
      || !Number.isSafeInteger(query.pageSize) || query.pageSize < 1 || query.pageSize > 20)
    throw new RangeError("invalid-benefit-offer-page");
  const terms: string[] = [];
  const addText = (value: GridFilterValue) => {
    if (value.kind !== "text") throw new RangeError("unsupported-benefit-offer-filter");
    if (value.operator !== "contains") throw new RangeError("unsupported-benefit-offer-filter");
    const trimmed = value.query.trim();
    if (trimmed) terms.push(trimmed);
  };
  if (query.search?.trim()) terms.push(query.search.trim());
  for (const [field, value] of Object.entries(query.filters ?? {})) {
    if (field !== "label") throw new RangeError("unsupported-benefit-offer-filter");
    addText(value);
  }
  if (query.advancedFilter) {
    if ((query.advancedFilter.connectors ?? []).some((connector) => connector !== "and"))
      throw new RangeError("unsupported-benefit-offer-filter");
    for (const condition of query.advancedFilter.conditions) {
      if (condition.field !== "label") throw new RangeError("unsupported-benefit-offer-filter");
      addText(condition.value);
    }
  }
  if (terms.length > 5 || terms.some((term) => term.length > 64)) throw new RangeError("unsupported-benefit-offer-filter");
  return { page: query.page, pageSize: query.pageSize, searchTerms: terms, priceMin: null, priceMax: null };
}

/** Grid filter snapshot (predicate only) mapped onto the server predicate for matching preview/select-all. */
export function toBenefitOfferSelectionQueryFromFilter(filter: {
  search?: string; filters?: GridServerQuery["filters"]; advancedFilter?: GridServerQuery["advancedFilter"];
}): BenefitOfferSelectionQuery {
  return toBenefitOfferSelectionQuery({
    page: 1, pageSize: 20, sorts: [], search: filter.search, filters: filter.filters ?? {}, advancedFilter: filter.advancedFilter,
  });
}

type RequestFn = (path: string, init: RequestInit) => Promise<Response>;

async function defaultRequest(path: string, init: RequestInit): Promise<Response> {
  const actor = typeof window === "undefined" ? "" : window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "";
  return fetch(path, { ...init, headers: { ...adminRequestHeaders({ [ADMIN_DEV_ACTOR_HEADER]: actor }), ...(init.headers ?? {}) } });
}

function readSession(value: unknown): BenefitOfferSelectionSession {
  const s = record(value);
  if (!isSelectionGuid(s.sessionId) || typeof s.currency !== "string" || !count(s.memberCount)
      || !count(s.revision) || s.revision < 1 || !count(s.baseSetRevision)
      || !["editing", "confirmed", "cancelled", "expired"].includes(String(s.state))) throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
  return s as unknown as BenefitOfferSelectionSession;
}

function readSet(value: unknown): BenefitOfferSelectionSet {
  const s = record(value);
  if (!isSelectionGuid(s.selectionSetId) || typeof s.currency !== "string" || !count(s.memberCount)
      || !count(s.revision) || s.revision < 1) throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
  return s as unknown as BenefitOfferSelectionSet;
}

function readPage(value: unknown, query: BenefitOfferSelectionQuery): BenefitOfferSelectionPage {
  const p = record(value);
  if (!Array.isArray(p.offerIds) || p.offerIds.length > query.pageSize || p.offerIds.some((id) => !isSelectionGuid(id))
      || !count(p.totalCount) || p.offerIds.length > p.totalCount || !count(p.revision))
    throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
  return { offerIds: p.offerIds as string[], totalCount: p.totalCount, revision: p.revision };
}

export function createBenefitOfferSelectionApi(scope: BenefitOfferSelectionScope, request: RequestFn = defaultRequest) {
  const base = benefitOfferSelectionBase(scope);
  async function send(method: "GET" | "POST", path: string, body?: unknown): Promise<unknown> {
    let response: Response;
    try {
      response = await request(base + path, body === undefined
        ? { method, headers: { Accept: "application/json" } }
        : { method, headers: { Accept: "application/json", "Content-Type": "application/json" }, body: JSON.stringify(body) });
    } catch {
      throw new BenefitOfferSelectionApiError(0, "host-unreachable");
    }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const errorCode = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new BenefitOfferSelectionApiError(response.status, typeof errorCode === "string" ? errorCode : `admin.http.${response.status}`);
    }
    return data;
  }
  const sessionPath = (id: string, suffix = "") => {
    if (!isSelectionGuid(id)) throw new RangeError("invalid-benefit-offer-session");
    return "/edit-sessions/" + id + suffix;
  };
  const sessionMutation = async (id: string, suffix: string, body: unknown) => {
    const result = readSession(await send("POST", sessionPath(id, suffix), body));
    if (result.sessionId !== id) throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
    return result;
  };
  return {
    async begin(requestId: string, params: { selectionSetId?: string | null; expectedSetRevision?: number | null; currency: string; specialPriceMinor: number }) {
      if (!isSelectionGuid(requestId)) throw new RangeError("invalid-benefit-offer-request");
      return readSession(await send("POST", "/edit-sessions", { requestId, ...params }));
    },
    async getSession(id: string) { return readSession(await send("GET", sessionPath(id))); },
    async getSet(id: string) {
      if (!isSelectionGuid(id)) throw new RangeError("invalid-benefit-offer-set");
      return readSet(await send("GET", "/sets/" + id));
    },
    async candidates(id: string, expectedRevision: number, query: BenefitOfferSelectionQuery) {
      return readPage(await send("POST", sessionPath(id, "/candidates/query"), { expectedRevision, query }), query);
    },
    async selected(id: string, expectedRevision: number, query: BenefitOfferSelectionQuery) {
      return readPage(await send("POST", sessionPath(id, "/selected/query"), { expectedRevision, query }), query);
    },
    async probe(id: string, expectedRevision: number, ids: readonly string[]) {
      if (ids.length > 20 || ids.some((item) => !isSelectionGuid(item))) throw new RangeError("invalid-benefit-offer-probe");
      const data = await send("POST", sessionPath(id, "/probe"), { expectedRevision, ids });
      if (!Array.isArray(data) || data.length > ids.length || data.some((value) => !ids.includes(String(value))))
        throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
      return data as string[];
    },
    async preview(id: string, expectedRevision: number, query: BenefitOfferSelectionQuery): Promise<BenefitOfferSelectionMatching> {
      const data = record(await send("POST", sessionPath(id, "/matching/preview"), { expectedRevision, query }));
      if (!count(data.matchingCount) || typeof data.fingerprint !== "string" || !/^[0-9a-f]{64}$/i.test(data.fingerprint))
        throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
      return { matchingCount: data.matchingCount, fingerprint: data.fingerprint };
    },
    async delta(id: string, expectedRevision: number, operationId: string, add: readonly string[], remove: readonly string[]) {
      if (add.length + remove.length > 200 || add.some((item) => !isSelectionGuid(item)) || remove.some((item) => !isSelectionGuid(item)) || !isSelectionGuid(operationId))
        throw new RangeError("invalid-benefit-offer-delta");
      return sessionMutation(id, "/delta", { expectedRevision, operationId, add, remove });
    },
    async selectAll(id: string, expectedRevision: number, operationId: string, query: BenefitOfferSelectionQuery, expectedMatchingCount: number, confirmedFingerprint: string) {
      if (!isSelectionGuid(operationId) || !count(expectedMatchingCount)) throw new RangeError("invalid-benefit-offer-select-all");
      return sessionMutation(id, "/select-all", { expectedRevision, operationId, query, expectedMatchingCount, confirmedFingerprint });
    },
    async clear(id: string, expectedRevision: number, operationId: string) {
      if (!isSelectionGuid(operationId)) throw new RangeError("invalid-benefit-offer-operation");
      return sessionMutation(id, "/clear", { expectedRevision, operationId });
    },
    async confirm(id: string, expectedRevision: number) {
      const result = await sessionMutation(id, "/confirm", { expectedRevision });
      return result.state === "confirmed" ? result : Promise.reject(new BenefitOfferSelectionApiError(0, "admin.invalid-response"));
    },
    async cancel(id: string, expectedRevision: number) {
      await send("POST", sessionPath(id, "/cancel"), { expectedRevision });
    },
    async revalidate(setId: string, expectedSetRevision: number, specialPriceMinor: number): Promise<BenefitOfferSelectionRevalidation> {
      if (!isSelectionGuid(setId)) throw new RangeError("invalid-benefit-offer-set");
      const data = record(await send("POST", `/sets/${setId}/revalidate`, { expectedSetRevision, specialPriceMinor }));
      if (typeof data.valid !== "boolean" || !count(data.invalidCount)) throw new BenefitOfferSelectionApiError(0, "admin.invalid-response");
      return { valid: data.valid, invalidCount: data.invalidCount, reasons: (data.reasons ?? {}) as BenefitOfferSelectionReasonCounts, set: readSet(data.set) };
    },
    async removeInvalid(setId: string, expectedSetRevision: number, specialPriceMinor: number, operationId: string) {
      if (!isSelectionGuid(setId) || !isSelectionGuid(operationId)) throw new RangeError("invalid-benefit-offer-operation");
      return readSet(await send("POST", `/sets/${setId}/remove-invalid`, { expectedSetRevision, specialPriceMinor, operationId }));
    },
  };
}

export type BenefitOfferSelectionApi = ReturnType<typeof createBenefitOfferSelectionApi>;

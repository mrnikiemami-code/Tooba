import { bundleRevisionKey, readBundleRevisionKey, readBundleRevisionOperands, type CampaignBundleRevisionKey } from "./campaign-bundle-revisions.ts";
/** Server-side item-scope resolver + server-owned direct selection transport (bounded requests only). */
import type { GridFilterValue, GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";
import { paidBundleIdentity, parsePaidBundleKeys, type PaidBundleKey } from "./campaign-bundle-revisions.ts";
import type { BenefitOfferSelectionScope } from "./benefit-offer-selection-api.ts";

export type ItemScopeApiError = { status: number; code: string };

export class ItemScopeRequestError extends Error {
  readonly status: number;
  readonly code: string;
  constructor(status: number, code: string) {
    super(code);
    this.status = status;
    this.code = code;
    this.name = "ItemScopeRequestError";
  }
}

export type ItemScopeSelectionRef = { selectionSetId: string; setRevision: number; memberCount: number };
export type ItemScopeDirectPayload = {
  offerIds?: string[];
  productIds?: string[];
  variantIds?: string[];
  offerSet?: ItemScopeSelectionRef | null;
  productSet?: ItemScopeSelectionRef | null;
  variantSet?: ItemScopeSelectionRef | null;
  bundleRevisions?: PaidBundleKey[];
};
export type ItemScopeSelectorPayload = {
  kind: string;
  operator?: string | null;
  field?: string | null;
  leafOperator?: string | null;
  refIds?: string[] | null;
  from?: string | null;
  to?: string | null;
  currency?: string | null;
  children?: ItemScopeSelectorPayload[] | null;
};
export type ItemScopeSpecPayload = { mode: string; direct?: ItemScopeDirectPayload | null; dynamic?: ItemScopeSelectorPayload | null };

export type ItemScopeProduct = { productId: string; name: string };
export type ItemScopeBundlePrice = PaidBundleKey & { sellerId: string; basePriceMinor: number; currency: string; priceId: string; compositionFingerprint: string };
export type ItemScopeResolveResult = {
  status: "valid" | "invalid" | string;
  issueCodes: string[];
  fingerprint: string;
  productCount: number;
  offerCount: number;
  sellerCount: number;
  products: ItemScopeProduct[];
  sellerIds: string[];
  eligibleOfferCount: number | null;
  ineligibleOfferCount: number | null;
  /** Authoritative max quantity decimal places over the full eligible paid scope; null when unknown/unavailable. */
  quantityDecimalPlaces: number | null;
  bundlePrices?: ItemScopeBundlePrice[];
};
export type ItemScopeMatchedRow = {
  offerId: string;
  productId: string;
  productTitle: string;
  variantLabel: string | null;
  sellerId: string;
  sellerName: string;
  sellerSku: string | null;
  amount: number;
  /** Exact Pricing-owner major-unit decimal; required for operational money conversion. */
  amountExact?: string;
  currency: string;
};
export type ItemScopeMatchedResult = {
  status: string;
  issueCodes: string[];
  fingerprint: string;
  totalCount: number;
  page: number;
  pageSize: number;
  rows: ItemScopeMatchedRow[];
};

/** Authoritative roster row: real Party seller identity, localized display name and participating roles. */
export type ItemScopeSellerRosterRow = { sellerId: string; displayName: string; roles: string[] };
export type ItemScopeSellerRosterResult = {
  status: string;
  issueCodes: string[];
  totalCount: number;
  page: number;
  pageSize: number;
  rows: ItemScopeSellerRosterRow[];
};

export type ItemScopeSelectionQuery = { page: number; pageSize: number; searchTerms: string[] };
export type ItemScopeSelectionSession = {
  sessionId: string;
  selectionSetId?: string | null;
  ownerSellerId?: string | null;
  kind: "offer" | "product" | "variant";
  currency: string;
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
export type ItemScopeSelectionSet = {
  selectionSetId: string;
  ownerSellerId?: string | null;
  kind: "offer" | "product" | "variant";
  currency: string;
  market: string;
  memberCount: number;
  revision: number;
  updatedAt: string;
};
export type ItemScopeSelectionPage = { ids: string[]; totalCount: number; revision: number };
export type ItemScopeSelectionMatching = { matchingCount: number; fingerprint: string };

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export const isItemScopeGuid = (value: unknown): value is string =>
  typeof value === "string" && guidPattern.test(value) && value !== "00000000-0000-0000-0000-000000000000";

export type ItemScopeApiScope = BenefitOfferSelectionScope | { kind: "seller-self" };

export function itemScopeBase(scope: ItemScopeApiScope): string {
  if (scope.kind === "seller-self") return "/v1/seller/promotion-item-scopes";
  return scope.kind === "seller"
    ? "/v1/admin/promotion-item-scopes/seller/" + scope.sellerPartyId
    : "/v1/admin/promotion-item-scopes";
}

type RequestFn = (path: string, init: RequestInit) => Promise<Response>;

async function defaultRequest(path: string, init: RequestInit): Promise<Response> {
  const actor = typeof window === "undefined" ? "" : window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "";
  return fetch(path, { ...init, headers: { ...adminRequestHeaders({ [ADMIN_DEV_ACTOR_HEADER]: actor }), ...(init.headers ?? {}) } });
}

async function readJson(response: Response): Promise<unknown> {
  const data: unknown = await response.json().catch(() => null);
  if (!response.ok) {
    const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
    throw new ItemScopeRequestError(response.status, typeof code === "string" ? code : `admin.http.${response.status}`);
  }
  return data;
}

const record = (value: unknown): Record<string, unknown> => {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new ItemScopeRequestError(0, "admin.invalid-response");
  return value as Record<string, unknown>;
};
const int = (value: unknown): number => typeof value === "number" && Number.isSafeInteger(value) && value >= 0
  ? value
  : (() => { throw new ItemScopeRequestError(0, "admin.invalid-response"); })();

function readResolve(value: unknown): ItemScopeResolveResult {
  const data = record(value);
  if (typeof data.status !== "string" || typeof data.fingerprint !== "string") throw new ItemScopeRequestError(0, "admin.invalid-response");
  const products = Array.isArray(data.products) ? data.products : [];
  const rawPrecision = data.quantityDecimalPlaces;
  const quantityDecimalPlaces = typeof rawPrecision === "number" && Number.isSafeInteger(rawPrecision) && rawPrecision >= 0 && rawPrecision <= 6
    ? rawPrecision
    : null;
  const bundlePrices = data.bundlePrices == null ? undefined : (() => {
    if (!Array.isArray(data.bundlePrices) || !parsePaidBundleKeys(data.bundlePrices)) throw new ItemScopeRequestError(0, "admin.invalid-response");
    return data.bundlePrices.map(raw => {
      const row = record(raw);
      if (!isItemScopeGuid(row.bundleId) || typeof row.bundleRevision !== "number" || !isItemScopeGuid(row.sellerId)
          || !isItemScopeGuid(row.priceId) || typeof row.currency !== "string" || !/^[A-Z]{3}$/.test(row.currency)
          || typeof row.compositionFingerprint !== "string" || !/^[a-f0-9]{64}$/.test(row.compositionFingerprint)
          || int(row.basePriceMinor) <= 0) throw new ItemScopeRequestError(0, "admin.invalid-response");
      return { bundleId: row.bundleId.toLowerCase(), bundleRevision: row.bundleRevision, sellerId: row.sellerId.toLowerCase(),
        basePriceMinor: int(row.basePriceMinor), currency: row.currency, priceId: row.priceId, compositionFingerprint: row.compositionFingerprint };
    });
  })();
  return {
    status: data.status,
    issueCodes: Array.isArray(data.issueCodes) ? data.issueCodes.map(String) : [],
    fingerprint: data.fingerprint,
    productCount: int(data.productCount),
    offerCount: int(data.offerCount),
    sellerCount: int(data.sellerCount),
    products: products.slice(0, 50).map(raw => {
      const row = record(raw);
      return { productId: String(row.productId ?? ""), name: String(row.name ?? "") };
    }),
    sellerIds: Array.isArray(data.sellerIds) ? data.sellerIds.slice(0, 20).map(String) : [],
    eligibleOfferCount: data.eligibleOfferCount === null || data.eligibleOfferCount === undefined ? null : int(data.eligibleOfferCount),
    ineligibleOfferCount: data.ineligibleOfferCount === null || data.ineligibleOfferCount === undefined ? null : int(data.ineligibleOfferCount),
    quantityDecimalPlaces,
    ...(bundlePrices ? { bundlePrices } : {}),
  };
}

function readMatched(value: unknown): ItemScopeMatchedResult {
  const data = record(value);
  const rows = Array.isArray(data.rows) ? data.rows : [];
  if (rows.length > 20) throw new ItemScopeRequestError(0, "admin.invalid-response");
  return {
    status: String(data.status ?? "invalid"),
    issueCodes: Array.isArray(data.issueCodes) ? data.issueCodes.map(String) : [],
    fingerprint: String(data.fingerprint ?? ""),
    totalCount: int(data.totalCount ?? 0),
    page: int(data.page ?? 1),
    pageSize: int(data.pageSize ?? 20),
    rows: rows.map(raw => {
      const row = record(raw);
      return {
        offerId: String(row.offerId ?? ""),
        productId: String(row.productId ?? ""),
        productTitle: String(row.productTitle ?? ""),
        variantLabel: row.variantLabel == null ? null : String(row.variantLabel),
        sellerId: String(row.sellerId ?? ""),
        sellerName: String(row.sellerName ?? ""),
        sellerSku: row.sellerSku == null ? null : String(row.sellerSku),
        amount: typeof row.amount === "number" && Number.isFinite(row.amount) ? row.amount : 0,
        amountExact: typeof row.amountExact === "string" ? row.amountExact : undefined,
        currency: String(row.currency ?? ""),
      };
    }),
  };
}

export async function resolveItemScope(
  scope: ItemScopeApiScope,
  payload: { currency: string; locale: string; scope: ItemScopeSpecPayload; strictlyAbovePrice?: number | null },
  options: { signal?: AbortSignal; request?: RequestFn } = {},
): Promise<ItemScopeResolveResult> {
  const request = options.request ?? defaultRequest;
  const response = await request(itemScopeBase(scope) + "/resolve", {
    method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
    body: JSON.stringify(payload), signal: options.signal,
  });
  const result = readResolve(await readJson(response));
  const requested = payload.scope.direct?.bundleRevisions;
  if (result.status === "valid" && requested !== undefined) {
    const keys = parsePaidBundleKeys(requested);
    const actual = result.bundlePrices ?? [];
    if (!keys || keys.length !== actual.length || result.offerCount + actual.length > 60
        || keys.some(key => !actual.some(row => paidBundleIdentity(row.bundleId, row.bundleRevision) === paidBundleIdentity(key.bundleId, key.bundleRevision)
          && row.currency === payload.currency && (scope.kind !== "seller" || row.sellerId === scope.sellerPartyId.toLowerCase()))))
      throw new ItemScopeRequestError(0, "admin.invalid-response");
  } else if (result.bundlePrices?.length) throw new ItemScopeRequestError(0, "admin.invalid-response");
  return result;
}

export type ItemScopeBundlePriceRow = CampaignBundleRevisionKey & { sellerId: string; basePriceMinor: number; currency: string };

/** Exact current whole-bundle minor amounts; an incomplete or mismatched result is never selectable. */
export async function queryItemScopeBundlePrices(
  scope: ItemScopeApiScope, currency: string, keys: readonly CampaignBundleRevisionKey[],
  options: { signal?: AbortSignal; request?: RequestFn } = {},
): Promise<ItemScopeBundlePriceRow[]> {
  const operands = readBundleRevisionOperands({ keys });
  if (!operands || !/^[A-Z]{3}$/.test(currency) || scope.kind === "seller-self" && !options.request
      || scope.kind === "seller" && !isItemScopeGuid(scope.sellerPartyId))
    throw new ItemScopeRequestError(0, "promotion.benefit_selection.invalid");
  const request = options.request ?? defaultRequest;
  const response = await request(itemScopeBase(scope) + "/bundle-prices", {
    method: "POST", cache: "no-store", headers: { Accept: "application/json", "Content-Type": "application/json" },
    body: JSON.stringify({ currency, bundleRevisions: operands.keys }), signal: options.signal,
  });
  const data = record(await readJson(response));
  if (data.complete !== true || !Array.isArray(data.rows) || data.rows.length !== operands.keys.length)
    throw new ItemScopeRequestError(0, "admin.invalid-response");
  const wanted = new Set(operands.keys.map(bundleRevisionKey));
  return data.rows.map(raw => {
    const row = record(raw), key = readBundleRevisionKey(row);
    if (!key || !wanted.delete(bundleRevisionKey(key)) || !isItemScopeGuid(row.sellerId)
        || scope.kind === "seller" && row.sellerId.toLowerCase() !== scope.sellerPartyId.toLowerCase()
        || row.currency !== currency || typeof row.basePriceMinor !== "number" || !Number.isSafeInteger(row.basePriceMinor)
        || row.basePriceMinor <= 0) throw new ItemScopeRequestError(0, "admin.invalid-response");
    return { ...key, sellerId: row.sellerId.toLowerCase(), basePriceMinor: row.basePriceMinor, currency };
  });
}

function readRoster(value: unknown): ItemScopeSellerRosterResult {
  const data = record(value);
  const rows = Array.isArray(data.rows) ? data.rows : [];
  if (rows.length > 20) throw new ItemScopeRequestError(0, "admin.invalid-response");
  return {
    status: String(data.status ?? "invalid"),
    issueCodes: Array.isArray(data.issueCodes) ? data.issueCodes.map(String) : [],
    totalCount: int(data.totalCount ?? 0),
    page: int(data.page ?? 1),
    pageSize: int(data.pageSize ?? 20),
    rows: rows.map(raw => {
      const row = record(raw);
      if (!isItemScopeGuid(row.sellerId)) throw new ItemScopeRequestError(0, "admin.invalid-response");
      return {
        sellerId: String(row.sellerId),
        displayName: String(row.displayName ?? ""),
        roles: Array.isArray(row.roles) ? row.roles.map(String) : [],
      };
    }),
  };
}

export async function queryItemScopeMatched(
  scope: ItemScopeApiScope,
  payload: { currency: string; locale: string; scope: ItemScopeSpecPayload; search?: string; page: number },
  options: { signal?: AbortSignal; request?: RequestFn } = {},
): Promise<ItemScopeMatchedResult> {
  const request = options.request ?? defaultRequest;
  const response = await request(itemScopeBase(scope) + "/matched", {
    method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
    body: JSON.stringify(payload), signal: options.signal,
  });
  return readMatched(await readJson(response));
}

/** Authoritative bounded roster of the exact distinct eligible sellers for the authored scope (admin read-only). */
export async function queryItemScopeSellerRoster(
  scope: ItemScopeApiScope,
  payload: { currency: string; locale: string; scope: ItemScopeSpecPayload; search?: string; page: number },
  options: { signal?: AbortSignal; request?: RequestFn } = {},
): Promise<ItemScopeSellerRosterResult> {
  const request = options.request ?? defaultRequest;
  const response = await request(itemScopeBase(scope) + "/seller-roster", {
    method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
    body: JSON.stringify(payload), signal: options.signal,
  });
  return readRoster(await readJson(response));
}

/** Maps the shared grid query onto the bounded server selection predicate; unsupported filters fail closed. */
export function toItemScopeSelectionQuery(query: GridServerQuery): ItemScopeSelectionQuery {
  if (!Number.isSafeInteger(query.page) || query.page < 1 || query.page > 100000
      || !Number.isSafeInteger(query.pageSize) || query.pageSize < 1 || query.pageSize > 20)
    throw new RangeError("invalid-item-scope-page");
  const terms: string[] = [];
  const addText = (value: GridFilterValue) => {
    if (value.kind !== "text") throw new RangeError("unsupported-item-scope-filter");
    if (value.operator !== "contains") throw new RangeError("unsupported-item-scope-filter");
    const trimmed = value.query.trim();
    if (trimmed) terms.push(trimmed);
  };
  if (query.search?.trim()) terms.push(query.search.trim());
  for (const [field, value] of Object.entries(query.filters ?? {})) {
    if (field !== "label") throw new RangeError("unsupported-item-scope-filter");
    addText(value);
  }
  if (query.advancedFilter) {
    if ((query.advancedFilter.connectors ?? []).some(connector => connector !== "and")) throw new RangeError("unsupported-item-scope-filter");
    for (const condition of query.advancedFilter.conditions) {
      if (condition.field !== "label") throw new RangeError("unsupported-item-scope-filter");
      addText(condition.value);
    }
  }
  if (terms.length > 5 || terms.some(term => term.length > 64)) throw new RangeError("unsupported-item-scope-filter");
  return { page: query.page, pageSize: query.pageSize, searchTerms: terms };
}

export function toItemScopeSelectionQueryFromFilter(filter: {
  search?: string; filters?: GridServerQuery["filters"]; advancedFilter?: GridServerQuery["advancedFilter"];
}): ItemScopeSelectionQuery {
  return toItemScopeSelectionQuery({ page: 1, pageSize: 20, sorts: [], search: filter.search, filters: filter.filters ?? {}, advancedFilter: filter.advancedFilter });
}

function readSession(value: unknown): ItemScopeSelectionSession {
  const s = record(value);
  if (!isItemScopeGuid(s.sessionId) || !["offer", "product", "variant"].includes(String(s.kind))
      || !count(s.memberCount) || !count(s.revision) || s.revision < 1 || !count(s.baseSetRevision)
      || !["editing", "confirmed", "cancelled", "expired"].includes(String(s.state)))
    throw new ItemScopeRequestError(0, "admin.invalid-response");
  return s as unknown as ItemScopeSelectionSession;
}
function count(value: unknown): value is number { return typeof value === "number" && Number.isSafeInteger(value) && value >= 0; }
function readSet(value: unknown): ItemScopeSelectionSet {
  const s = record(value);
  if (!isItemScopeGuid(s.selectionSetId) || !["offer", "product", "variant"].includes(String(s.kind))
      || !count(s.memberCount) || !count(s.revision) || s.revision < 1) throw new ItemScopeRequestError(0, "admin.invalid-response");
  return s as unknown as ItemScopeSelectionSet;
}
function readPage(value: unknown, query: ItemScopeSelectionQuery): ItemScopeSelectionPage {
  const p = record(value);
  if (!Array.isArray(p.ids) || p.ids.length > query.pageSize || p.ids.some(id => !isItemScopeGuid(id))
      || !count(p.totalCount) || p.ids.length > p.totalCount || !count(p.revision)) throw new ItemScopeRequestError(0, "admin.invalid-response");
  return { ids: p.ids as string[], totalCount: p.totalCount, revision: p.revision };
}

export function createItemScopeSelectionApi(scope: ItemScopeApiScope, request: RequestFn = defaultRequest) {
  const base = itemScopeBase(scope) + "/selections";
  async function send(method: "GET" | "POST", path: string, body?: unknown): Promise<unknown> {
    let response: Response;
    try {
      response = await request(base + path, body === undefined
        ? { method, headers: { Accept: "application/json" } }
        : { method, headers: { Accept: "application/json", "Content-Type": "application/json" }, body: JSON.stringify(body) });
    } catch {
      throw new ItemScopeRequestError(0, "host-unreachable");
    }
    return readJson(response);
  }
  const sessionPath = (id: string, suffix = "") => {
    if (!isItemScopeGuid(id)) throw new RangeError("invalid-item-scope-session");
    return "/edit-sessions/" + id + suffix;
  };
  const sessionMutation = async (id: string, suffix: string, body: unknown) => {
    const result = readSession(await send("POST", sessionPath(id, suffix), body));
    if (result.sessionId !== id) throw new ItemScopeRequestError(0, "admin.invalid-response");
    return result;
  };
  return {
    async begin(requestId: string, params: { selectionSetId?: string | null; expectedSetRevision?: number | null; kind: "offer" | "product" | "variant"; currency: string }) {
      if (!isItemScopeGuid(requestId)) throw new RangeError("invalid-item-scope-request");
      return readSession(await send("POST", "/edit-sessions", { requestId, ...params }));
    },
    async getSession(id: string) { return readSession(await send("GET", sessionPath(id))); },
    async getSet(id: string) {
      if (!isItemScopeGuid(id)) throw new RangeError("invalid-item-scope-set");
      return readSet(await send("GET", "/sets/" + id));
    },
    async candidates(id: string, expectedRevision: number, query: ItemScopeSelectionQuery) {
      return readPage(await send("POST", sessionPath(id, "/candidates/query"), { expectedRevision, query }), query);
    },
    async selected(id: string, expectedRevision: number, query: ItemScopeSelectionQuery) {
      return readPage(await send("POST", sessionPath(id, "/selected/query"), { expectedRevision, query }), query);
    },
    async probe(id: string, expectedRevision: number, ids: readonly string[]) {
      if (ids.length > 20 || ids.some(item => !isItemScopeGuid(item))) throw new RangeError("invalid-item-scope-probe");
      const data = await send("POST", sessionPath(id, "/probe"), { expectedRevision, ids });
      if (!Array.isArray(data) || data.length > ids.length || data.some(value => !ids.includes(String(value))))
        throw new ItemScopeRequestError(0, "admin.invalid-response");
      return data as string[];
    },
    async previewMatching(id: string, expectedRevision: number, query: ItemScopeSelectionQuery): Promise<ItemScopeSelectionMatching> {
      const data = record(await send("POST", sessionPath(id, "/matching/preview"), { expectedRevision, query }));
      if (!count(data.matchingCount) || typeof data.fingerprint !== "string" || !/^[0-9a-f]{64}$/i.test(data.fingerprint))
        throw new ItemScopeRequestError(0, "admin.invalid-response");
      return { matchingCount: data.matchingCount, fingerprint: data.fingerprint };
    },
    async delta(id: string, expectedRevision: number, operationId: string, add: readonly string[], remove: readonly string[]) {
      if (add.length + remove.length > 200 || add.some(item => !isItemScopeGuid(item)) || remove.some(item => !isItemScopeGuid(item)) || !isItemScopeGuid(operationId))
        throw new RangeError("invalid-item-scope-delta");
      return sessionMutation(id, "/delta", { expectedRevision, operationId, add, remove });
    },
    async selectAll(id: string, expectedRevision: number, operationId: string, query: ItemScopeSelectionQuery, expectedMatchingCount: number, confirmedFingerprint: string) {
      if (!isItemScopeGuid(operationId) || !count(expectedMatchingCount)) throw new RangeError("invalid-item-scope-select-all");
      return sessionMutation(id, "/select-all", { expectedRevision, operationId, query, expectedMatchingCount, confirmedFingerprint });
    },
    async clear(id: string, expectedRevision: number, operationId: string) {
      if (!isItemScopeGuid(operationId)) throw new RangeError("invalid-item-scope-operation");
      return sessionMutation(id, "/clear", { expectedRevision, operationId });
    },
    async confirm(id: string, expectedRevision: number) {
      const result = await sessionMutation(id, "/confirm", { expectedRevision });
      return result.state === "confirmed" ? result : Promise.reject(new ItemScopeRequestError(0, "admin.invalid-response"));
    },
    async cancel(id: string, expectedRevision: number) {
      await send("POST", sessionPath(id, "/cancel"), { expectedRevision });
    },
  };
}

export type ItemScopeSelectionApi = ReturnType<typeof createItemScopeSelectionApi>;

import { toHostGridQuery } from "../../../design-system/app-data-grid/grid-query-mapper.ts";
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";

export type CommercialCampaignListSummary = {
  lifecycle: "draft" | "confirmed" | "published" | "active" | "expired" | "withdrawn" | "superseded";
  name: string;
  localizedNames: Record<string, string> | null;
  displayName?: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  budgetMode: "limited" | "unlimited" | null;
  budgetCapMinor: number | null;
};
export type CommercialCampaignDraft = {
  campaignId: string;
  sellerPartyId: string | null;
  name: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  revision: number;
  summary?: CommercialCampaignListSummary;
};
export type CommercialCampaignPage = { rows: CommercialCampaignDraft[]; totalCount: number; page: number; pageSize: number };
export type CommercialCampaignCreate = Pick<CommercialCampaignDraft, "name" | "effectiveFrom" | "effectiveTo">;
type Request = (path: string, init: RequestInit) => Promise<Response>;
const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const guid = (v: unknown): v is string => typeof v === "string" && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const count = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v) && v >= 0;
const instant = (v: unknown): v is string => typeof v === "string" && /(?:Z|[+-]\d\d:\d\d)$/i.test(v) && Number.isFinite(Date.parse(v));
const record = (v: unknown): Record<string, unknown> => v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : invalid();

/** Owner options come from the authenticated Host, not from the selected UI scope. */
export async function readAdminCampaignEdition(request: Request): Promise<"single-store" | "marketplace"> {
  let response: Response;
  try {
    response = await request("/v1/admin/promotion-campaigns/owner-capabilities", { method: "GET", headers: { Accept: "application/json" } });
  } catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
  const data: unknown = await response.json().catch(() => null);
  if (!response.ok) {
    const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
    throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
  }
  if (response.status !== 200) return invalid();
  const available = record(data).sellerOwnershipAvailable;
  if (typeof available !== "boolean") return invalid();
  return available ? "marketplace" : "single-store";
}

/** Selecting an admin owner changes only the requested resource scope, never the authenticated actor. */
export function adminCommercialCampaignOwner(sellerPartyId: string | null): CampaignCustomerOwner {
  if (sellerPartyId === null) return { kind: "platform" };
  if (!guid(sellerPartyId)) throw new RangeError("invalid-seller-scope");
  return { kind: "admin-seller", sellerPartyId: sellerPartyId.toLowerCase() };
}

export function commercialCampaignCollectionPath(owner: CampaignCustomerOwner): string {
  if (owner.kind === "admin-seller" && !guid(owner.sellerPartyId)) throw new RangeError("invalid-seller-scope");
  return (owner.kind === "seller" ? "/v1/seller" : "/v1/admin") + "/promotion-campaigns"
    + (owner.kind === "admin-seller" ? "/seller/" + owner.sellerPartyId : "");
}

/** The server authorizes and persists the opaque creation identity; no fixture or PromotionDefinition substitution. */
export function createCommercialCampaignApi(owner: CampaignCustomerOwner, request: Request, authenticatedSellerPartyId?: string) {
  const base = commercialCampaignCollectionPath(owner);
  const expectedOwner = owner.kind === "platform" ? null : owner.kind === "admin-seller" ? owner.sellerPartyId : authenticatedSellerPartyId;
  if (expectedOwner !== null && !guid(expectedOwner)) throw new RangeError("invalid-seller-scope");
  const expected = expectedOwner?.toLowerCase() ?? null;
  function draft(raw: unknown, sellerOwned = false): CommercialCampaignDraft {
    const d = record(raw);
    const rawSeller = d.sellerPartyId == null ? null : d.sellerPartyId;
    const seller = rawSeller == null ? null : (guid(rawSeller) ? rawSeller.toLowerCase() : invalid());
    if (!guid(d.campaignId) || (sellerOwned ? seller === null : seller !== expected)
        || typeof d.name !== "string" || !d.name.trim() || d.name.length > 256 || !instant(d.effectiveFrom)
        || (d.effectiveTo != null && (!instant(d.effectiveTo) || Date.parse(d.effectiveTo) <= Date.parse(d.effectiveFrom)))
        || !count(d.revision) || d.revision < 1) return invalid();
    return { campaignId: d.campaignId.toLowerCase(), sellerPartyId: sellerOwned ? seller : expected, name: d.name, effectiveFrom: d.effectiveFrom,
      effectiveTo: typeof d.effectiveTo === "string" ? d.effectiveTo : null, revision: d.revision };
  }
  function summary(raw: unknown): CommercialCampaignListSummary {
    const d = record(raw);
    const lifecycle = d.lifecycle;
    if (lifecycle !== "draft" && lifecycle !== "confirmed" && lifecycle !== "published"
        && lifecycle !== "active" && lifecycle !== "expired" && lifecycle !== "withdrawn" && lifecycle !== "superseded") return invalid();
    if (typeof d.name !== "string" || !d.name.trim() || d.name.length > 256 || !instant(d.effectiveFrom)
        || (d.effectiveTo != null && (!instant(d.effectiveTo) || Date.parse(d.effectiveTo) <= Date.parse(d.effectiveFrom)))) return invalid();
    const names = d.localizedNames == null ? null : record(d.localizedNames);
    if (names && (Object.keys(names).length > 32 || Object.values(names).some(v => typeof v !== "string"))) return invalid();
    const mode = d.budgetMode ?? null;
    const cap = d.budgetCapMinor ?? null;
    if ((mode !== null && mode !== "limited" && mode !== "unlimited") || (cap !== null && !count(cap))
        || (mode !== "limited" && cap !== null)) return invalid();
    const displayName = d.displayName ?? undefined;
    if (displayName !== undefined && (typeof displayName !== "string" || !displayName.trim())) return invalid();
    return { lifecycle, name: d.name, localizedNames: names as Record<string, string> | null,
      ...(displayName === undefined ? {} : { displayName }),
      effectiveFrom: d.effectiveFrom, effectiveTo: typeof d.effectiveTo === "string" ? d.effectiveTo : null,
      budgetMode: mode, budgetCapMinor: cap };
  }
  async function send(path: string, init: RequestInit, expectedStatus: number) {
    let response: Response;
    try { response = await request(path, init); }
    catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
    }
    if (response.status !== expectedStatus) return invalid();
    return data;
  }
  const get = (path: string) => send(path, { method: "GET", headers: { Accept: "application/json" } }, 200);
  function parsePage(rawPage: unknown, pageNumber: number, pageSize: number, requireSummary: boolean,
    sellerOwned: boolean, requireDisplayName = false): CommercialCampaignPage {
    const d = record(rawPage);
    if (d.page !== pageNumber || d.pageSize !== pageSize || !count(d.totalCount) || !Array.isArray(d.rows)
        || d.rows.length > pageSize || d.rows.length > d.totalCount) return invalid();
    if (requireSummary && d.rows.length !== Math.max(0, Math.min(pageSize, d.totalCount - (pageNumber - 1) * pageSize))) return invalid();
    const rows = d.rows.map(raw => {
      const row = draft(raw, sellerOwned);
      const value = record(raw).summary;
      const parsed = value != null || requireSummary ? summary(value) : undefined;
      if (requireDisplayName && !parsed?.displayName) return invalid();
      return parsed ? { ...row, summary: parsed } : row;
    });
    if (new Set(rows.map(x => x.campaignId)).size !== rows.length) return invalid();
    return { rows, totalCount: d.totalCount, page: pageNumber, pageSize };
  }
  async function readPage(path: string, pageNumber: number, requireSummary: boolean, sellerOwned: boolean) {
    if (!Number.isSafeInteger(pageNumber) || pageNumber < 1 || pageNumber > 100000) throw new RangeError("invalid-campaign-page");
    return parsePage(await get(path), pageNumber, 20, requireSummary, sellerOwned);
  }
  return {
    async queryGrid(query: GridServerQuery, culture: string, sellerOwned = false): Promise<CommercialCampaignPage> {
      if (sellerOwned && owner.kind !== "platform") throw new RangeError("invalid-seller-scope");
      if (!Number.isSafeInteger(query.page) || query.page < 1 || query.page > 100000 ||
          !Number.isSafeInteger(query.pageSize) || query.pageSize < 1 || query.pageSize > 20) throw new RangeError("invalid-campaign-page");
      const data = await send(base + "/query" + (sellerOwned ? "?ownerScope=seller" : ""), {
        method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
        body: JSON.stringify({ query: toHostGridQuery(query), culture }),
      }, 200);
      return parsePage(data, query.page, query.pageSize, true, sellerOwned, true);
    },
    async list(page = 1, requireSummary = false): Promise<CommercialCampaignPage> {
      if (!Number.isSafeInteger(page) || page < 1 || page > 100000) throw new RangeError("invalid-campaign-page");
      return readPage(base + "?page=" + page + "&pageSize=20", page, requireSummary, false);
    },
    async listSellerOwned(pageNumber = 1, requireSummary = false): Promise<CommercialCampaignPage> {
      if (owner.kind !== "platform") throw new RangeError("invalid-seller-scope");
      if (!Number.isSafeInteger(pageNumber) || pageNumber < 1 || pageNumber > 100000) throw new RangeError("invalid-campaign-page");
      return readPage(base + "?ownerScope=seller&page=" + pageNumber + "&pageSize=20", pageNumber, requireSummary, true);
    },
    async read(campaignId: string): Promise<CommercialCampaignDraft> {
      const path = campaignCustomerTreePath({ campaignId, owner }).replace(/\/customer-targeting$/, "");
      const result = draft(await get(path));
      if (result.campaignId !== campaignId.toLowerCase()) return invalid();
      return result;
    },
    async create(input: CommercialCampaignCreate, creationId: string): Promise<CommercialCampaignDraft> {
      if (!guid(creationId) || typeof input.name !== "string" || !input.name.trim() || input.name.trim().length > 256
          || !instant(input.effectiveFrom) || (input.effectiveTo !== null && (!instant(input.effectiveTo)
            || Date.parse(input.effectiveTo) <= Date.parse(input.effectiveFrom)))) throw new RangeError("invalid-campaign-input");
      const body = { creationId: creationId.toLowerCase(), name: input.name.trim(), effectiveFrom: new Date(input.effectiveFrom).toISOString(),
        effectiveTo: input.effectiveTo === null ? null : new Date(input.effectiveTo).toISOString() };
      const result = draft(await send(base, { method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
        body: JSON.stringify(body) }, 201));
      if (result.campaignId !== body.creationId || result.name !== body.name
          || Date.parse(result.effectiveFrom) !== Date.parse(body.effectiveFrom)
          || (result.effectiveTo === null ? null : Date.parse(result.effectiveTo)) !== (body.effectiveTo === null ? null : Date.parse(body.effectiveTo))) return invalid();
      return result;
    },
  };
}

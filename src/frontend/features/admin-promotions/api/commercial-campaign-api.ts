import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";

export type CommercialCampaignDraft = {
  campaignId: string;
  sellerPartyId: string | null;
  name: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  revision: number;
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
  function draft(raw: unknown): CommercialCampaignDraft {
    const d = record(raw);
    const seller = d.sellerPartyId == null ? null : d.sellerPartyId;
    if (!guid(d.campaignId) || (seller !== null && !guid(seller)) || (seller?.toLowerCase() ?? null) !== expected
        || typeof d.name !== "string" || !d.name.trim() || d.name.length > 256 || !instant(d.effectiveFrom)
        || (d.effectiveTo != null && (!instant(d.effectiveTo) || Date.parse(d.effectiveTo) <= Date.parse(d.effectiveFrom)))
        || !count(d.revision) || d.revision < 1) return invalid();
    return { campaignId: d.campaignId.toLowerCase(), sellerPartyId: expected, name: d.name, effectiveFrom: d.effectiveFrom,
      effectiveTo: typeof d.effectiveTo === "string" ? d.effectiveTo : null, revision: d.revision };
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
  return {
    async list(page = 1): Promise<CommercialCampaignPage> {
      if (!Number.isSafeInteger(page) || page < 1 || page > 100000) throw new RangeError("invalid-campaign-page");
      const d = record(await get(base + "?page=" + page + "&pageSize=20"));
      if (d.page !== page || d.pageSize !== 20 || !count(d.totalCount) || !Array.isArray(d.rows)
          || d.rows.length > 20 || d.rows.length > d.totalCount) return invalid();
      const rows = d.rows.map(draft);
      if (new Set(rows.map(x => x.campaignId)).size !== rows.length) return invalid();
      return { rows, totalCount: d.totalCount, page, pageSize: 20 };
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

import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerTreeScope } from "./campaign-customer-selection-api.ts";

export type CampaignAudienceKind = "membership_level" | "customer_group";
export type CampaignAudienceReference = { id: string; code: string; label: string; active: boolean };
type Request = (path: string, init: RequestInit) => Promise<Response>;
const guid = (v: unknown): v is string => typeof v === "string" && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const record = (v: unknown): Record<string, unknown> => v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : invalid();

export function createCampaignAudienceReferenceApi(scope: CampaignCustomerTreeScope, request: Request, languageId?: string) {
  campaignCustomerTreePath(scope);
  const owner = scope.owner;
  const base = (owner.kind === "seller" ? "/v1/seller" : "/v1/admin") + "/customer-audience"
    + (owner.kind === "admin-seller" ? "/seller/" + owner.sellerPartyId : "") + "/references/";
  const route = (kind: CampaignAudienceKind) => base + (kind === "membership_level" ? "MembershipLevel" : "CustomerGroup");
  async function send(path: string, init: RequestInit): Promise<unknown> {
    let response: Response;
    try { response = await request(path, init); } catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) throw new CampaignCustomerApiError(response.status, "customer-audience.reference-unavailable");
    return data;
  }
  function parse(raw: unknown, kind: CampaignAudienceKind): CampaignAudienceReference {
    const row = record(raw);
    const number = kind === "membership_level" ? 1 : 2;
    const name = kind === "membership_level" ? "membershiplevel" : "customergroup";
    if (!guid(row.id) || typeof row.code !== "string" || !row.code.trim() || typeof row.isActive !== "boolean"
        || !(row.kind === number || (typeof row.kind === "string" && row.kind.replaceAll("_", "").toLowerCase() === name))
        || !Array.isArray(row.labels)) return invalid();
    const labels = row.labels.map(record);
    const match = labels.find(l => typeof l.languageId === "string" && l.languageId.toLowerCase() === languageId?.toLowerCase());
    const label = typeof match?.text === "string" && match.text.trim() ? match.text : row.code;
    return { id: row.id.toLowerCase(), code: row.code, label, active: row.isActive };
  }
  function rows(raw: unknown, kind: CampaignAudienceKind, maximum: number) {
    if (!Array.isArray(raw) || raw.length > maximum) return invalid();
    const parsed = raw.map(row => parse(row, kind));
    if (new Set(parsed.map(row => row.id)).size !== parsed.length) return invalid();
    return parsed;
  }
  return {
    async page(kind: CampaignAudienceKind, page: number, search = "") {
      if (!Number.isInteger(page) || page < 1 || page > 100000 || search.length > 128) return invalid();
      const params = new URLSearchParams({ activeOnly: "true", page: String(page), pageSize: "20", search: search.trim() });
      const data = record(await send(route(kind) + "?" + params, { method: "GET", headers: { Accept: "application/json" } }));
      const result = rows(data.rows, kind, 20);
      if (data.page !== page || data.pageSize !== 20 || typeof data.totalCount !== "number"
          || !Number.isSafeInteger(data.totalCount) || data.totalCount < result.length || result.some(row => !row.active)) return invalid();
      return { rows: result, total: data.totalCount };
    },
    async resolve(kind: CampaignAudienceKind, ids: readonly string[]) {
      if (ids.length === 0) return [];
      if (ids.length > 200 || ids.some(id => !guid(id)) || new Set(ids).size !== ids.length) return invalid();
      const result = rows(await send(route(kind) + "/resolve", { method: "POST",
        headers: { Accept: "application/json", "Content-Type": "application/json" }, body: JSON.stringify({ ids }) }), kind, 200);
      if (result.length !== ids.length || result.some(row => !ids.includes(row.id))) return invalid();
      return result;
    },
  };
}

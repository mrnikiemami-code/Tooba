import { CampaignCustomerApiError } from "./campaign-customer-selection-api.ts";

export type PartnerReferenceRow = {
  partyId: string;
  displayName: string;
  partyKind: string;
  partyStatus: string;
  isEligible: boolean;
  code: string | null;
};
export type PartnerReferencePage = {
  items: PartnerReferenceRow[];
  page: number;
  pageSize: number;
  totalCount: number;
};

export const PARTNER_REFERENCE_PAGE_SIZE = 20;

/** Split distinct ids into resolve batches of at most the endpoint's per-call limit (`resolve` rejects >20). */
export function partnerResolveBatches(ids: readonly string[]): string[][] {
  const batches: string[][] = [];
  for (let index = 0; index < ids.length; index += PARTNER_REFERENCE_PAGE_SIZE) {
    batches.push(ids.slice(index, index + PARTNER_REFERENCE_PAGE_SIZE));
  }
  return batches;
}

export type PartnerReferenceRequest = (path: string, init: RequestInit) => Promise<Response>;

/** A result belongs to the exact authorized transport and query that produced it. */
export type PartnerRequestSnapshot<T> = { request: PartnerReferenceRequest; key: string; value: T };
export function currentPartnerSnapshot<T>(
  snapshot: PartnerRequestSnapshot<T> | null,
  request: PartnerReferenceRequest | null,
  key: string,
): T | undefined {
  if (!request || !snapshot || snapshot.request !== request || snapshot.key !== key) return undefined;
  return snapshot.value;
}
const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
export const isPartnerPartyId = (v: unknown): v is string => typeof v === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const record = (v: unknown): Record<string, unknown> =>
  v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : invalid();
const count = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v) && v >= 0;
const nonEmpty = (v: unknown): v is string => typeof v === "string" && v.trim().length > 0;

function readRow(raw: unknown): PartnerReferenceRow {
  const r = record(raw);
  if (!isPartnerPartyId(r.partyId) || !nonEmpty(r.displayName) || !nonEmpty(r.partyKind) || !nonEmpty(r.partyStatus)
      || r.isEligible !== true || (r.code != null && !nonEmpty(r.code))) return invalid();
  return {
    partyId: r.partyId.toLowerCase(), displayName: r.displayName.trim(), partyKind: r.partyKind,
    partyStatus: r.partyStatus, isEligible: true, code: r.code == null ? null : r.code.trim(),
  };
}

function readPage(raw: unknown, expectedPageSize: number): PartnerReferencePage {
  const p = record(raw);
  if (!Array.isArray(p.items) || !count(p.page) || p.page < 1 || p.page > 100000
      || !count(p.pageSize) || p.pageSize !== expectedPageSize
      || !count(p.totalCount) || p.items.length > expectedPageSize) return invalid();
  const items = p.items.map(readRow);
  if (new Set(items.map(i => i.partyId)).size !== items.length) return invalid();
  return { items, page: p.page, pageSize: p.pageSize, totalCount: p.totalCount };
}

/** Display label from code and name only; a raw Party id is never shown as a label. */
export function partnerReferenceLabel(row: PartnerReferenceRow): string {
  return row.code ? row.code + " — " + row.displayName : row.displayName;
}

/** Authorized S11 partner reference client over the Party-owned eligible registry route. */
export function createPartnerReferenceApi(request: PartnerReferenceRequest) {
  const base = "/v1/admin/partners/references";
  async function send(path: string) {
    let response: Response;
    try { response = await request(path, { method: "GET", headers: { Accept: "application/json" } }); }
    catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
    const data: unknown = await response.json().catch(() => null);
    if (!response.ok) {
      const code = data && typeof data === "object" ? (data as Record<string, unknown>).errorCode : undefined;
      throw new CampaignCustomerApiError(response.status, typeof code === "string" ? code : "admin.http." + response.status);
    }
    if (response.status !== 200) return invalid();
    return data;
  }
  return {
    async search(input: { search?: string; page: number }): Promise<PartnerReferencePage> {
      if (!count(input.page) || input.page < 1 || input.page > 100000) throw new RangeError("invalid-partner-page");
      const term = (input.search ?? "").trim();
      if (term.length > 200) throw new RangeError("invalid-partner-search");
      const query = "page=" + input.page + "&pageSize=" + PARTNER_REFERENCE_PAGE_SIZE
        + (term ? "&search=" + encodeURIComponent(term) : "");
      const page = readPage(await send(base + "?" + query), PARTNER_REFERENCE_PAGE_SIZE);
      if (page.page !== input.page) return invalid();
      return page;
    },
    async resolve(partyIds: readonly string[]): Promise<PartnerReferenceRow[]> {
      if (partyIds.length === 0 || partyIds.length > PARTNER_REFERENCE_PAGE_SIZE) {
        throw new RangeError("invalid-partner-resolve");
      }
      const ids = partyIds.map(id => isPartnerPartyId(id) ? id.toLowerCase() : invalid());
      if (new Set(ids).size !== ids.length) throw new RangeError("invalid-partner-resolve");
      const query = "page=1&pageSize=" + PARTNER_REFERENCE_PAGE_SIZE + ids.map(id => "&includeId=" + id).join("");
      const page = readPage(await send(base + "?" + query), PARTNER_REFERENCE_PAGE_SIZE);
      if (page.page !== 1 || page.items.some(item => !ids.includes(item.partyId))) return invalid();
      return page.items;
    },
  };
}

/**
 * Authorized all-matching assignment: preview -> prepare -> commit/cancel on the owner route.
 * Selection payloads carry only the preview fingerprints; the Host binds scope, actor and expiry.
 */
import { adminHeaders } from "../../../app/admin/admin-api.ts";
import { SELLER_PARTY_HEADER, readSellerPartyId } from "../../../app/vendor-panel/seller-api.ts";
import { toHostGridQuery } from "../../../design-system/app-data-grid/grid-query-mapper.ts";
import { AudienceApiError, audienceBasePath, type AudienceAction, type AudienceOwner } from "./audience-api.ts";

export type BulkPreview = { matchedCount: number; selectionFingerprint: string; queryFingerprint: string; targetRevision: number | null };
/** Selection content for prepare: the owner echoes the preview it was issued from. */
export type BulkSelection = { operationId: string; action: AudienceAction; referenceId: string | null; preview: BulkPreview };
export type BulkStatus = "Prepared" | "Committed" | "Cancelled" | "Expired";
export type BulkPreparation = { operationId: string; status: BulkStatus; revision: number; expiresAt: string; matchedCount: number };
export type BulkReceipt = { operationId: string; matchedCount: number; changedCount: number; selectionFingerprint: string; committedAt: string };

const guid = (value: unknown): value is string => typeof value === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";
const count = (value: unknown): value is number => typeof value === "number" && Number.isSafeInteger(value) && value >= 0;
const invalid = (): never => { throw new AudienceApiError(0, "admin.invalid-response"); };
const record = (value: unknown): Record<string, unknown> =>
  value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : invalid();
const fingerprint = (value: unknown): value is string => typeof value === "string" && /^[0-9a-f]{64}$/i.test(value);

/** business-only filter: optional search + bounded page; column filters and sort are not offered by this owner surface. */
export function bulkFilter(page: number, search = ""): Record<string, unknown> {
  const host = toHostGridQuery({ page, pageSize: 20, sorts: [], filters: {}, search: search.trim() || undefined });
  return { ...host, sort: [], filters: [] };
}

export function createAudienceBulkApi(owner: AudienceOwner) {
  const base = audienceBasePath(owner) + "/assignments/bulk";
  async function post(path: string, value: unknown): Promise<unknown> {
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
  function preparation(raw: unknown): BulkPreparation {
    const p = record(raw);
    const status = p.status === "Prepared" || p.status === "Committed" || p.status === "Cancelled" || p.status === "Expired" ? p.status : invalid();
    if (!guid(p.operationId) || !Number.isSafeInteger(p.revision) || typeof p.expiresAt !== "string" || !count(p.matchedCount)) return invalid();
    return { operationId: p.operationId.toLowerCase(), status, revision: p.revision as number, expiresAt: p.expiresAt, matchedCount: p.matchedCount };
  }
  return {
    async preview(action: AudienceAction, referenceId: string | null, page: number, search = ""): Promise<BulkPreview> {
      const p = record(await post("/preview", { action, referenceId, filter: bulkFilter(page, search) }));
      if (!count(p.matchedCount) || !fingerprint(p.selectionFingerprint)
          || (p.targetRevision != null && !(count(p.targetRevision) && p.targetRevision > 0))) return invalid();
      return { matchedCount: p.matchedCount, selectionFingerprint: p.selectionFingerprint,
        queryFingerprint: typeof p.queryFingerprint === "string" ? p.queryFingerprint : "",
        targetRevision: p.targetRevision == null ? null : p.targetRevision as number };
    },
    async prepare(selection: BulkSelection, page: number, search = ""): Promise<BulkPreparation> {
      return preparation(await post("/prepare", { selection, filter: bulkFilter(page, search) }));
    },
    /** A retried commit with the same selection is the same operation, not a new write. */
    async commit(selection: BulkSelection, expectedRevision: number, page: number, search = ""): Promise<BulkReceipt> {
      const r = record(await post("/commit", { selection, expectedRevision, filter: bulkFilter(page, search) }));
      if (!guid(r.operationId) || !count(r.matchedCount) || !count(r.changedCount) || !fingerprint(r.selectionFingerprint)
          || typeof r.committedAt !== "string") return invalid();
      return { operationId: r.operationId.toLowerCase(), matchedCount: r.matchedCount, changedCount: r.changedCount,
        selectionFingerprint: r.selectionFingerprint, committedAt: r.committedAt };
    },
    async cancel(selection: BulkSelection, expectedRevision: number): Promise<BulkPreparation> {
      return preparation(await post("/cancel", { selection, expectedRevision }));
    },
  };
}

export type AudienceBulkApi = ReturnType<typeof createAudienceBulkApi>;

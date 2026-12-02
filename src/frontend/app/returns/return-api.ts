/**
 * کلاینت و نگاشت مرجوعی/بازگشت وجه مشترک بین Customer/Seller/Admin.
 * فقط دادهٔ واقعی Host؛ بدون وضعیت ساختگی.
 */

import { ADMIN_DEV_ACTOR_HEADER, type AdminResult } from "../admin/admin-api.ts";
import type { GridServerQuery } from "../../design-system/data-grid/types.ts";
import { postAdminGridQuery, type AdminGridQueryResult } from "../../design-system/app-data-grid/admin-grid-query-client.ts";
import { customerAuthHeaders } from "../customer-panel/customer-api.ts";
import {
  DEV_ACTOR_HEADER,
  SELLER_PARTY_HEADER,
  readActorUserId,
  type HostReadSource,
} from "../vendor-panel/seller-api.ts";

import { type RefundDestination, DEFAULT_REFUND_DESTINATION, type ReturnSnapshot, type ReturnListRow, type ReturnWorkQueueRow, type AdminReturnWorkCounts, type ReturnWorkQueueSelection, type CreateReturnLineInput, type CustomerReturnEligibilitySnapshot } from "./return-contracts.ts";
import { record, prop, text, number, mapReturnSnapshot, mapReturnList, mapReturnWorkQueueRow, mapAdminReturnWorkCounts, mapCustomerReturnEligibility } from "./return-projections.ts";
export { type ReturnItem, type RefundAttempt, type RefundDestination, DEFAULT_REFUND_DESTINATION, type ReturnSnapshot, type ReturnDecisionRevision, type ReturnResolutionLine, type ReturnResolution, type ReturnCustody, type ReturnCorrectionAssessment, type ReturnReceivingLine, type ReturnReceivingSummary, type ReturnWorkCategory, type ReturnWorkDescription, type ReturnReceiptLine, type ReturnReceiptOccurrence, type ReturnListRow, type ReturnWorkQueueLine, type ReturnWorkQueueRow, type AdminReturnWorkCounts, type ReturnWorkQueueSelection, type CreateReturnLineInput, type CustomerReturnEligibilityLine, type CustomerReturnEligibilitySnapshot } from "./return-contracts.ts";
export { mapReturnSnapshot, mapReturnDecisionRevision, mapReturnResolutionLine, mapReturnResolution, mapReturnCustody, mapReturnCorrection, mapReturnList, mapReturnWorkQueueRow, mapAdminReturnWorkCounts, mapReturnWorkQueueList, mapCustomerReturnEligibility } from "./return-projections.ts";
export { normalizeRefundDestination, formatRefundDestination, RETURN_WORK_STRIPS, normalizeReturnWorkSelection, readReturnWorkSelectionFromUrl, writeReturnWorkSelectionToUrl, formatReturnWorkCategory, returnWorkBadgeClass, formatReturnCondition, formatReturnDisposition, type ReturnQueueFilter, RETURN_QUEUE_FILTERS, formatUnitLabel, formatReturnStatus, formatRefundLifecycleStatus, refundLifecycleBadgeClass, formatRefundAttemptStatus, returnStatusBadgeClass, formatReturnDate, formatReturnEligibilityBlocker } from "./return-presentation.ts";

/** فهرست مرجوعی‌های مشتری. */
export async function loadCustomerReturns(): Promise<ReturnSnapshot[] | null> {
  try {
    const response = await fetch("/api/customer/returns", {
      credentials: "include",
      headers: customerAuthHeaders(),
    });
    if (response.status === 404) return [];
    if (!response.ok) return null;
    const payload = await response.json();
    if (!Array.isArray(payload)) return null;
    return payload.map(mapReturnSnapshot).filter((row): row is ReturnSnapshot => row !== null);
  } catch {
    return null;
  }
}

/** جزئیات مرجوعی مشتری. */
export async function loadCustomerReturnDetail(returnRequestId: string): Promise<ReturnSnapshot | null> {
  try {
    const response = await fetch(`/api/customer/returns/${encodeURIComponent(returnRequestId)}`, {
      credentials: "include",
      headers: customerAuthHeaders(),
    });
    if (response.status === 404) return null;
    if (!response.ok) return null;
    return mapReturnSnapshot(await response.json());
  } catch {
    return null;
  }
}

/**
 * TB-278: the authoritative per-line eligibility of ONE seller order of the signed-in customer's own checkout.
 *
 * A foreign/unknown seller order is a typed refusal (`return.not_owner` / `return.missing`) — never an empty list that
 * the surface could read as "nothing to return". A transport failure is distinguished from a refusal, so the page can
 * say "unavailable, try again" instead of inventing eligibility.
 */
export async function loadCustomerReturnEligibility(
  sellerOrderId: string,
): Promise<{ ok: true; snapshot: CustomerReturnEligibilitySnapshot } | { ok: false; errorCode: string; status: number }> {
  try {
    const response = await fetch(`/api/customer/returns/eligibility/${encodeURIComponent(sellerOrderId)}`, {
      credentials: "include",
      headers: customerAuthHeaders(),
    });
    const payload = await response.json().catch(() => null);
    if (!response.ok) {
      const code = text(prop(record(payload) ?? {}, "errorCode", "ErrorCode"), "") || "return.rejected";
      return { ok: false, errorCode: code, status: response.status };
    }
    const snapshot = mapCustomerReturnEligibility(payload);
    if (!snapshot) return { ok: false, errorCode: "return.invalid-response", status: response.status };
    return { ok: true, snapshot };
  } catch {
    return { ok: false, errorCode: "host-unreachable", status: 0 };
  }
}

/** درخواست مرجوعی مشتری را ثبت می‌کند. */
export async function createCustomerReturn(input: {
  sellerOrderId: string;
  reason?: string;
  items: CreateReturnLineInput[];
  destination?: RefundDestination;
  idempotencyKey?: string;
}): Promise<{ ok: true; snapshot: ReturnSnapshot } | { ok: false; errorCode: string }> {
  try {
    const response = await fetch("/api/customer/returns", {
      method: "POST",
      credentials: "include",
      headers: { ...customerAuthHeaders(), "Content-Type": "application/json" },
      body: JSON.stringify({
        sellerOrderId: input.sellerOrderId,
        idempotencyKey: input.idempotencyKey ?? crypto.randomUUID(),
        reason: input.reason ?? null,
        destination: input.destination ?? DEFAULT_REFUND_DESTINATION,
        refundDestination: input.destination ?? DEFAULT_REFUND_DESTINATION,
        items: input.items,
      }),
    });
    if (!response.ok) {
      const payload = record(await response.json().catch(() => null));
      return { ok: false, errorCode: text(prop(payload ?? {}, "errorCode", "ErrorCode"), "return.rejected") };
    }
    const snapshot = mapReturnSnapshot(await response.json());
    if (!snapshot) return { ok: false, errorCode: "return.invalid-response" };
    return { ok: true, snapshot };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

/**
 * TB-278: sends EXACTLY the frozen customer return body of ONE child submission.
 *
 * The bytes are produced once by `return-submission.ts` and replayed verbatim on every retry of the same child, so a
 * duplicate click, a lost response or a resume after reload can never mint a different idempotency key or a different
 * quantity — the owning Returns directory answers the SAME stored case.
 */
export async function sendCustomerReturnBody(
  body: string,
): Promise<{ ok: true; snapshot: ReturnSnapshot } | { ok: false; errorCode: string; status: number }> {
  try {
    const response = await fetch("/api/customer/returns", {
      method: "POST",
      credentials: "include",
      headers: { ...customerAuthHeaders(), "Content-Type": "application/json" },
      body,
    });
    const payload = await response.json().catch(() => null);
    if (!response.ok) {
      const errorCode = text(prop(record(payload) ?? {}, "errorCode", "ErrorCode"), "return.rejected");
      return { ok: false, errorCode, status: response.status };
    }
    const snapshot = mapReturnSnapshot(payload);
    if (!snapshot) return { ok: false, errorCode: "return.invalid-response", status: response.status };
    return { ok: true, snapshot };
  } catch {
    return { ok: false, errorCode: "host-unreachable", status: 0 };
  }
}

function sellerHeaders(sellerPartyId: string, json = false): Record<string, string> {
  const headers: Record<string, string> = {
    Accept: "application/json",
    [SELLER_PARTY_HEADER]: sellerPartyId,
  };
  if (json) headers["Content-Type"] = "application/json";
  const actor = readActorUserId();
  if (actor) headers[DEV_ACTOR_HEADER] = actor;
  return headers;
}

function adminActorHeader(json = false): Record<string, string> {
  const actor = typeof window !== "undefined"
    ? window.localStorage.getItem("tooba.adminActorUserId") ?? ""
    : "";
  const headers: Record<string, string> = { Accept: "application/json", [ADMIN_DEV_ACTOR_HEADER]: actor };
  if (json) headers["Content-Type"] = "application/json";
  return headers;
}

/** فهرست مرجوعی فروشنده. */
export async function loadSellerReturns(
  sellerPartyId: string,
): Promise<{ source: HostReadSource; rows: ReturnListRow[]; message?: string; denied?: boolean }> {
  try {
    const response = await fetch("/v1/seller/returns", { headers: sellerHeaders(sellerPartyId) });
    if (response.status === 401 || response.status === 403) {
      return { source: "error", rows: [], message: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) return { source: "error", rows: [], message: `seller-return-http-${response.status}` };
    return { source: "host", rows: mapReturnList(await response.json()) };
  } catch {
    return { source: "error", rows: [], message: "host-unreachable" };
  }
}

/** جزئیات مرجوعی فروشنده. */
export async function loadSellerReturnDetail(
  sellerPartyId: string,
  returnRequestId: string,
): Promise<{ source: HostReadSource; snapshot: ReturnSnapshot | null; message?: string; denied?: boolean }> {
  try {
    const response = await fetch(`/v1/seller/returns/${encodeURIComponent(returnRequestId)}`, {
      headers: sellerHeaders(sellerPartyId),
    });
    if (response.status === 401 || response.status === 403 || response.status === 404) {
      return { source: "error", snapshot: null, message: "return.missing", denied: true };
    }
    if (!response.ok) return { source: "error", snapshot: null, message: `seller-return-http-${response.status}` };
    return { source: "host", snapshot: mapReturnSnapshot(await response.json()) };
  } catch {
    return { source: "error", snapshot: null, message: "host-unreachable" };
  }
}

async function sellerMutate(
  sellerPartyId: string,
  path: string,
  body?: unknown,
): Promise<{ ok: true; snapshot: ReturnSnapshot } | { ok: false; errorCode: string; denied?: boolean }> {
  try {
    const response = await fetch(path, {
      method: "POST",
      headers: sellerHeaders(sellerPartyId, Boolean(body)),
      body: body ? JSON.stringify(body) : undefined,
    });
    if (response.status === 401 || response.status === 403 || response.status === 404) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      const payload = record(await response.json().catch(() => null));
      return { ok: false, errorCode: text(prop(payload ?? {}, "errorCode", "ErrorCode"), "return.rejected") };
    }
    const snapshot = mapReturnSnapshot(await response.json());
    if (!snapshot) return { ok: false, errorCode: "return.invalid-response" };
    return { ok: true, snapshot };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

export function sellerApproveReturn(
  sellerPartyId: string,
  returnRequestId: string,
  destination?: RefundDestination,
  reviewed?: { expectedDecisionVersion?: number | null; expectedResolutionVersion?: number | null },
) {
  const dest = destination ?? DEFAULT_REFUND_DESTINATION;
  return sellerMutate(sellerPartyId, `/v1/seller/returns/${returnRequestId}/approve`, {
    destination: dest,
    refundDestination: dest,
    // TB-279-R2 (D): the version of the snapshot the seller actually reviewed, never a fresh read at dispatch.
    expectedDecisionVersion: reviewed?.expectedDecisionVersion ?? null,
    expectedResolutionVersion: reviewed?.expectedResolutionVersion ?? null,
  });
}

export function sellerRejectReturn(
  sellerPartyId: string,
  returnRequestId: string,
  reason?: string,
  reviewed?: { expectedDecisionVersion?: number | null; expectedResolutionVersion?: number | null },
) {
  return sellerMutate(sellerPartyId, `/v1/seller/returns/${returnRequestId}/reject`, {
    reason: reason ?? null,
    expectedDecisionVersion: reviewed?.expectedDecisionVersion ?? null,
    expectedResolutionVersion: reviewed?.expectedResolutionVersion ?? null,
  });
}

/** فهرست مرجوعی Admin. */
export async function loadAdminReturns(): Promise<AdminResult<ReturnListRow[]>> {
  try {
    const response = await fetch("/v1/admin/returns", { headers: adminActorHeader() });
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) return { state: "error", data: null, status: response.status, message: `admin.http.${response.status}` };
    return { state: "ok", data: mapReturnList(payload), status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

/** Server GridQuery — صف کار مرجوعی Admin. */
export function queryAdminReturnsGrid(query: GridServerQuery): Promise<AdminGridQueryResult<ReturnWorkQueueRow>> {
  return postAdminGridQuery("/v1/admin/returns/query", query, adminActorHeader(), mapReturnWorkQueueRow);
}

/**
 * TB-275: Server GridQuery of the work queue WITH the pre-paging work-strip counts.
 * <para>
 * The selection is sent as the ONE `workCategory` cell filter (never inside the advanced-filter expression, which the
 * server refuses) and the counts come from the same constrained classification, so a badge can never disagree with
 * the rows it selects. An absent selection is the honest active work set, not "everything".
 * </para>
 */
export function queryAdminReturnsWorkQueue(
  query: GridServerQuery,
  selection: ReturnWorkQueueSelection,
): Promise<AdminGridQueryResult<ReturnWorkQueueRow> & { meta?: AdminReturnWorkCounts }> {
  const filters = { ...query.filters };
  delete filters.queueFilter;
  if (selection !== "open") {
    filters.workCategory = { kind: "status", values: [selection] };
  } else {
    delete filters.workCategory;
  }
  return postAdminGridQuery(
    "/v1/admin/returns/query",
    { ...query, filters },
    adminActorHeader(),
    mapReturnWorkQueueRow,
    mapAdminReturnWorkCounts,
  );
}

/** جزئیات مرجوعی Admin. */
export async function loadAdminReturnDetail(returnRequestId: string): Promise<AdminResult<ReturnSnapshot>> {
  try {
    const response = await fetch(`/v1/admin/returns/${encodeURIComponent(returnRequestId)}`, {
      headers: adminActorHeader(),
    });
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (response.status === 404) return { state: "ok", data: null, status: 404 };
    if (!response.ok) return { state: "error", data: null, status: response.status, message: `admin.http.${response.status}` };
    return { state: "ok", data: mapReturnSnapshot(payload), status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

/** retry refund توسط Admin — TB-279-R2: fenced by the reviewed failed attempt AND decision revision. */
export async function adminRetryReturnRefund(
  returnRequestId: string,
  expectedFailedAttemptId?: string | null,
  expectedDecisionVersion?: number | null,
): Promise<AdminResult<ReturnSnapshot>> {
  const params = new URLSearchParams();
  if (expectedFailedAttemptId) params.set("expectedFailedAttemptId", expectedFailedAttemptId);
  if (typeof expectedDecisionVersion === "number") {
    params.set("expectedDecisionVersion", String(expectedDecisionVersion));
  }
  const query = params.toString() ? `?${params.toString()}` : "";
  try {
    const response = await fetch(
      `/v1/admin/returns/${encodeURIComponent(returnRequestId)}/retry-refund${query}`,
      {
        method: "POST",
        headers: adminActorHeader(),
      },
    );
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return {
        state: "denied",
        data: null,
        status: response.status,
        message: "admin.authorization.denied",
        code: "admin.authorization.denied",
      };
    }
    if (!response.ok) {
      const code = text(prop(record(payload) ?? {}, "errorCode", "ErrorCode"), "") || null;
      return { state: "error", data: null, status: response.status, message: code ?? "return.rejected", code };
    }
    return { state: "ok", data: mapReturnSnapshot(payload), status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable", code: null };
  }
}

/**
 * TB-275: record ONE physical customer receipt occurrence (inspected quantities only).
 * <para>
 * The occurrence key is the reviewed identity of that delivery, so a duplicate click or a lost response resolves to
 * the SAME stored occurrence instead of creating a second physical fact.
 * </para>
 */
export async function adminRecordReturnReceipt(input: {
  returnRequestId: string;
  occurrenceKey: string;
  items: { returnItemId: string; quantity: number; condition: "Usable" | "Damaged" }[];
}): Promise<AdminResult<ReturnSnapshot>> {
  return adminReturnsPost(`/v1/admin/returns/${encodeURIComponent(input.returnRequestId)}/receipt`, {
    occurrenceKey: input.occurrenceKey,
    items: input.items,
  });
}

/** TB-275: the reviewed recovery intent (`resume_pending_refund` / `settle_physical_disposition`). */
export async function adminRecoverReturn(input: {
  returnRequestId: string;
  kind: "resume_pending_refund" | "settle_physical_disposition";
  expectedRefundAttemptId?: string | null;
}): Promise<AdminResult<ReturnSnapshot>> {
  return adminReturnsPost(`/v1/admin/returns/${encodeURIComponent(input.returnRequestId)}/recover`, {
    kind: input.kind,
    expectedRefundAttemptId: input.expectedRefundAttemptId ?? null,
  });
}

async function adminReturnsPost(path: string, body: unknown): Promise<AdminResult<ReturnSnapshot>> {
  try {
    const response = await fetch(path, {
      method: "POST",
      headers: adminActorHeader(true),
      body: JSON.stringify(body),
    });
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return {
        state: "denied",
        data: null,
        status: response.status,
        message: "admin.authorization.denied",
        code: "admin.authorization.denied",
      };
    }
    if (!response.ok) {
      // TB-276: the raw typed code is published beside the localised message, so a reviewer can tell a proven
      // no-effect refusal from an unknown outcome instead of pattern-matching Persian text.
      const code = text(prop(record(payload) ?? {}, "errorCode", "ErrorCode"), "") || null;
      return {
        state: "error",
        data: null,
        status: response.status,
        message: code ?? "return.rejected",
        code,
      };
    }
    return { state: "ok", data: mapReturnSnapshot(payload), status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable", code: null };
  }
}

/**
 * TB-279: the audited decision correction of one decided case. The occurrence key makes a duplicate click or a lost
 * response resolve to the SAME appended revision instead of recording a second one.
 */
export async function adminReopenReturnForReview(input: {
  returnRequestId: string;
  occurrenceKey: string;
  reason: string;
  expectedDecisionVersion: number;
}): Promise<AdminResult<ReturnSnapshot>> {
  return adminReturnsPost(`/v1/admin/returns/${encodeURIComponent(input.returnRequestId)}/reopen`, {
    occurrenceKey: input.occurrenceKey,
    reason: input.reason,
    expectedDecisionVersion: input.expectedDecisionVersion,
  });
}

/** TB-279 / TB-279-R2: publishes the reviewed per-item/condition split of a legacy multi-item case. */
export async function adminPublishReturnResolution(input: {
  returnRequestId: string;
  occurrenceKey: string;
  expectedResolutionVersion: number;
  lines: {
    returnItemId: string;
    acceptedUsable: number;
    acceptedDamaged: number;
    rejectedReceivedUsable: number;
    rejectedReceivedDamaged: number;
    rejectedUnreceived: number;
    reason?: string | null;
  }[];
}): Promise<AdminResult<ReturnSnapshot>> {
  return adminReturnsPost(`/v1/admin/returns/${encodeURIComponent(input.returnRequestId)}/resolution`, {
    occurrenceKey: input.occurrenceKey,
    expectedResolutionVersion: input.expectedResolutionVersion,
    lines: input.lines,
  });
}

/** TB-279 / TB-279-R2: records ONE actual handback occurrence of rejected received goods to the owning customer. */
export async function adminRecordReturnCustody(input: {
  returnRequestId: string;
  occurrenceKey: string;
  returnItemId: string;
  quantity: number;
  condition: "Usable" | "Damaged";
  proofReference: string;
  /** TB-279-R2: the reviewed proof kind; only the operator attestation is an available owning fact today. */
  proofKind?: "operator_attestation";
}): Promise<AdminResult<ReturnSnapshot>> {
  return adminReturnsPost(`/v1/admin/returns/${encodeURIComponent(input.returnRequestId)}/custody`, {
    occurrenceKey: input.occurrenceKey,
    returnItemId: input.returnItemId,
    quantity: input.quantity,
    condition: input.condition,
    proofReference: input.proofReference,
    proofKind: input.proofKind ?? "operator_attestation",
  });
}

/**
 * TB-279-R2 (R1-A): the deliberate FIRST refund, fenced by the reviewed EFFECTIVE decision revision.
 * <para>
 * The revision travels as the route's reviewed context (never as a body amount/payment), so a correction published
 * after the operator reviewed the case refuses this start instead of sending money against the earlier plan.
 * </para>
 */
export function adminStartReturnRefund(
  returnRequestId: string,
  expectedDecisionVersion: number | null,
): Promise<AdminResult<ReturnSnapshot>> {
  const query =
    typeof expectedDecisionVersion === "number"
      ? `?expectedDecisionVersion=${encodeURIComponent(String(expectedDecisionVersion))}`
      : "";
  return adminReturnsPost(`/v1/admin/returns/${encodeURIComponent(returnRequestId)}/start-refund${query}`, {});
}

/**
 * TB-276: sends the FROZEN reviewed body of a Returns-owned command exactly as it was reviewed.
 * <para>
 * The body is the parsed form of the stored `requestBody`, so a retry of an unknown outcome re-sends the same command
 * bytes instead of rebuilding the request from a newer detail read.
 */
export function sendReviewedReturnCommand(
  returnRequestId: string,
  route: "receipt" | "recover" | "start-refund" | "reopen" | "resolution" | "custody",
  body: Record<string, unknown>,
): Promise<AdminResult<ReturnSnapshot>> {
  return adminReturnsPost(`/v1/admin/returns/${encodeURIComponent(returnRequestId)}/${route}`, body);
}

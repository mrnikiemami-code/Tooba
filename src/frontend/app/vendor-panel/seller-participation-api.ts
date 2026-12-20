/**
 * کلاینت Host برای صندوق درخواست‌های مشارکت فروشنده.
 * هر خواندن/پاسخ فقط با SellerPartyId مجاز همین Actor است؛ Host مرز را حل می‌کند.
 */

import {
  asNumber,
  asNullableString,
  asString,
  currentActor,
  isDeniedStatus,
  readJson,
  readProp,
  sellerHeaders,
  type HostReadSource,
} from "./seller-api.ts";

export interface SellerParticipationInboxRow {
  requestId: string;
  campaignId: string;
  campaignName: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  responseDeadline: string;
  status: string;
  roles: string[];
  createdAt: string;
  respondedAt: string | null;
}

export interface SellerParticipationInboxPage {
  rows: SellerParticipationInboxRow[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface SellerParticipationLetter extends SellerParticipationInboxRow {
  /** فقط برای گیرندهٔ تأییدشده و تا پیش از مهلت و در وضعیت pending صادق است. */
  canRespond: boolean;
}

function asRoles(value: unknown): string[] {
  if (!Array.isArray(value)) return [];
  return value.filter((item): item is string => typeof item === "string" && item.length > 0);
}

function readRows(root: Record<string, unknown>): Record<string, unknown>[] {
  const raw = readProp(root, "rows", "Rows");
  return Array.isArray(raw)
    ? raw.filter((item): item is Record<string, unknown> => !!item && typeof item === "object")
    : [];
}

function mapRow(item: Record<string, unknown>): SellerParticipationInboxRow | null {
  const requestId = asString(readProp(item, "requestId", "RequestId"));
  if (!requestId) return null;
  return {
    requestId,
    campaignId: asString(readProp(item, "campaignId", "CampaignId")),
    campaignName: asString(readProp(item, "campaignName", "CampaignName"), "کمپین"),
    effectiveFrom: asString(readProp(item, "effectiveFrom", "EffectiveFrom")),
    effectiveTo: asNullableString(readProp(item, "effectiveTo", "EffectiveTo")),
    responseDeadline: asString(readProp(item, "responseDeadline", "ResponseDeadline")),
    status: asString(readProp(item, "status", "Status")),
    roles: asRoles(readProp(item, "roles", "Roles")),
    createdAt: asString(readProp(item, "createdAt", "CreatedAt")),
    respondedAt: asNullableString(readProp(item, "respondedAt", "RespondedAt")),
  };
}

export function mapSellerParticipationInbox(payload: unknown): SellerParticipationInboxPage | null {
  if (!payload || typeof payload !== "object") return null;
  const root = payload as Record<string, unknown>;
  const rows = readRows(root)
    .map(mapRow)
    .filter((row): row is SellerParticipationInboxRow => row != null);
  return {
    rows,
    totalCount: Math.max(0, asNumber(readProp(root, "totalCount", "TotalCount"))),
    page: Math.max(1, asNumber(readProp(root, "page", "Page"), 1)),
    pageSize: Math.max(1, asNumber(readProp(root, "pageSize", "PageSize"), 20)),
  };
}

export function mapSellerParticipationLetter(payload: unknown): SellerParticipationLetter | null {
  if (!payload || typeof payload !== "object") return null;
  const item = payload as Record<string, unknown>;
  const row = mapRow(item);
  if (!row) return null;
  const raw = readProp(item, "canRespond", "CanRespond");
  return { ...row, canRespond: raw === true };
}

/** برچسب فارسی وضعیت درخواست مشارکت. */
export function formatParticipationStatus(status: string): string {
  switch (status) {
    case "pending":
      return "در انتظار پاسخ شما";
    case "accepted":
      return "پذیرفته‌شده";
    case "declined":
      return "ردشده";
    case "expired":
      return "منقضی‌شده";
    case "superseded":
      return "جایگزین‌شده";
    default:
      return status || "—";
  }
}

/** برچسب فارسی نقش مشارکت. */
export function formatParticipationRole(role: string): string {
  switch (role) {
    case "selling":
      return "فروشندهٔ کالا";
    case "gift-supplier":
      return "تأمین‌کنندهٔ هدیه";
    default:
      return role || "—";
  }
}

/** صندوق درخواست‌های مشارکت همین فروشنده. */
export async function loadSellerParticipationInbox(
  sellerPartyId: string,
  options?: { status?: string; page?: number; pageSize?: number },
): Promise<{ source: HostReadSource; page: SellerParticipationInboxPage | null; message?: string; denied?: boolean }> {
  try {
    const params = new URLSearchParams();
    if (options?.status && options.status !== "all") params.set("status", options.status);
    params.set("page", String(options?.page ?? 1));
    params.set("pageSize", String(options?.pageSize ?? 20));
    const response = await fetch(`/v1/seller/promotion-participation-requests?${params.toString()}`, {
      headers: sellerHeaders(sellerPartyId, currentActor()),
    });
    if (isDeniedStatus(response.status)) {
      return { source: "error", page: null, message: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { source: "error", page: null, message: "seller-participation-http-" + String(response.status) };
    }
    const page = mapSellerParticipationInbox(await readJson(response));
    return page
      ? { source: "host", page }
      : { source: "error", page: null, message: "seller-participation-invalid" };
  } catch {
    return { source: "error", page: null, message: "host-unreachable" };
  }
}

/** نامهٔ کامل یک درخواست؛ برای فروشندهٔ دیگر 404 است. */
export async function loadSellerParticipationLetter(
  sellerPartyId: string,
  requestId: string,
): Promise<{ source: HostReadSource; letter: SellerParticipationLetter | null; message?: string; denied?: boolean }> {
  try {
    const response = await fetch(`/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}`, {
      headers: sellerHeaders(sellerPartyId, currentActor()),
    });
    if (isDeniedStatus(response.status) || response.status === 404) {
      return { source: "error", letter: null, message: "seller.participation.missing", denied: true };
    }
    if (!response.ok) {
      return { source: "error", letter: null, message: "seller-participation-http-" + String(response.status) };
    }
    const letter = mapSellerParticipationLetter(await readJson(response));
    return letter
      ? { source: "host", letter }
      : { source: "error", letter: null, message: "seller-participation-invalid" };
  } catch {
    return { source: "error", letter: null, message: "host-unreachable" };
  }
}

/** پاسخ به درخواست مشارکت (تأیید/رد) فقط توسط گیرندهٔ احرازشده. */
export async function respondSellerParticipation(
  sellerPartyId: string,
  requestId: string,
  accept: boolean,
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  const action = accept ? "accept" : "decline";
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/${action}`,
      { method: "POST", headers: sellerHeaders(sellerPartyId, currentActor()) },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      const body = (await response.json().catch(() => null)) as { errorCode?: string } | null;
      return { ok: false, errorCode: body?.errorCode ?? `seller.participation.${action}-failed` };
    }
    return { ok: true, letter: mapSellerParticipationLetter(await readJson(response)) };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

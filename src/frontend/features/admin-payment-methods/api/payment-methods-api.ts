import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";
import { createAdminAccessApi, hasGlobalOwnerCapability } from "../../../app/access-control/access-control-api";

function adminHeaders(extra?: Record<string, string>): Record<string, string> {
  const actor = typeof window === "undefined" ? "" : window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "";
  return adminRequestHeaders({ [ADMIN_DEV_ACTOR_HEADER]: actor, ...extra });
}

export type PaymentMethodType = "Gateway" | "Manual" | "Wallet";

export type PaymentMethodTranslationRow = { languageId: string; name: string };

export type PaymentMethodRow = {
  id: string;
  code: string;
  name: string;
  accountingCode: string | null;
  methodType: PaymentMethodType;
  isActive: boolean;
  sortOrder: number;
  canDelete: boolean;
  translations: PaymentMethodTranslationRow[];
  createdAt: string;
  updatedAt: string;
};

function prop(record: Record<string, unknown>, camel: string, pascal: string): unknown {
  return record[camel] ?? record[pascal];
}

function text(value: unknown): string {
  return value == null ? "" : String(value);
}

function num(value: unknown, fallback = 0): number {
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : fallback;
}

function mapTranslation(value: unknown): PaymentMethodTranslationRow | null {
  if (!value || typeof value !== "object") return null;
  const row = value as Record<string, unknown>;
  const languageId = text(prop(row, "languageId", "LanguageId"));
  const name = text(prop(row, "name", "Name"));
  return languageId && name.trim() ? { languageId, name } : null;
}

export function mapPaymentMethod(value: unknown): PaymentMethodRow | null {
  if (!value || typeof value !== "object") return null;
  const row = value as Record<string, unknown>;
  const id = text(prop(row, "id", "Id"));
  const code = text(prop(row, "code", "Code"));
  const methodType = prop(row, "methodType", "MethodType");
  const isActive = prop(row, "isActive", "IsActive");
  const updatedAt = prop(row, "updatedAt", "UpdatedAt");
  if (!id || !code || (methodType !== "Gateway" && methodType !== "Manual" && methodType !== "Wallet") || typeof isActive !== "boolean" || typeof updatedAt !== "string" || !Number.isFinite(Date.parse(updatedAt))) return null;
  const rawTranslations = prop(row, "translations", "Translations");
  if (!Array.isArray(rawTranslations)) return null;
  const translations = rawTranslations.map(mapTranslation);
  if (translations.some(item => item === null)) return null;
  return {
    id,
    code,
    name: text(prop(row, "name", "Name")) || code,
    accountingCode: text(prop(row, "accountingCode", "AccountingCode")) || null,
    methodType,
    isActive,
    sortOrder: num(prop(row, "sortOrder", "SortOrder")),
    canDelete: prop(row, "canDelete", "CanDelete") === true,
    translations: translations as PaymentMethodTranslationRow[],
    createdAt: text(prop(row, "createdAt", "CreatedAt")),
    updatedAt: text(prop(row, "updatedAt", "UpdatedAt")),
  };
}

export async function loadPaymentMethods(includeInactive = true): Promise<{ ok: true; data: PaymentMethodRow[] } | { ok: false; denied?: boolean; message?: string }> {
  try {
    const response = await fetch(`/v1/admin/payment-methods?includeInactive=${includeInactive}`, { headers: adminHeaders(), cache: "no-store" });
    if (response.status === 401 || response.status === 403) return { ok: false, denied: true };
    if (!response.ok) return { ok: false, message: "payment.method.list_failed" };
    const payload = await response.json();
    if (!Array.isArray(payload)) return { ok: false, message: "payment.method.invalid_response" };
    const rows = payload.map(mapPaymentMethod);
    if (rows.some(row => row === null)) return { ok: false, message: "payment.method.invalid_response" };
    return { ok: true, data: rows as PaymentMethodRow[] };
  } catch {
    return { ok: false, message: "host-unreachable" };
  }
}

export type PaymentMethodWrite = {
  code?: string;
  name: string;
  accountingCode: string | null;
  methodType: PaymentMethodType;
  isActive: boolean;
  sortOrder: number;
  translations: PaymentMethodTranslationRow[];
  expectedUpdatedAt?: string;
};

async function write(path: string, method: "POST" | "PUT", body: PaymentMethodWrite): Promise<{ ok: true; data: PaymentMethodRow } | { ok: false; message?: string }> {
  try {
    const response = await fetch(path, { method, headers: adminHeaders({ "Content-Type": "application/json" }), body: JSON.stringify(body) });
    if (!response.ok) {
      const payload = await response.json().catch(() => null) as { errorCode?: string; title?: string } | null;
      return { ok: false, message: payload?.errorCode ?? payload?.title ?? "payment.method.save_failed" };
    }
    const payload = await response.json();
    const data = mapPaymentMethod(payload);
    return data ? { ok: true, data } : { ok: false, message: "payment.method.invalid_response" };
  } catch {
    return { ok: false, message: "host-unreachable" };
  }
}

export function createPaymentMethod(body: PaymentMethodWrite) {
  return write("/v1/admin/payment-methods", "POST", body);
}

export function updatePaymentMethod(id: string, body: PaymentMethodWrite) {
  return write(`/v1/admin/payment-methods/${id}`, "PUT", body);
}

export async function deletePaymentMethod(id: string, expectedUpdatedAt: string): Promise<{ ok: true } | { ok: false; message?: string }> {
  try {
    const response = await fetch(`/v1/admin/payment-methods/${id}?expectedUpdatedAt=${encodeURIComponent(expectedUpdatedAt)}`, { method: "DELETE", headers: adminHeaders() });
    if (response.status === 204) return { ok: true };
    const payload = await response.json().catch(() => null) as { errorCode?: string; title?: string } | null;
    return { ok: false, message: payload?.errorCode ?? payload?.title ?? "payment.method.delete_failed" };
  } catch {
    return { ok: false, message: "host-unreachable" };
  }
}



/** UI affordance only: every mutation still passes the canonical server authorization check. */
export async function loadPaymentMethodManageCapability(): Promise<boolean> {
  try {
    const effective = await createAdminAccessApi().getMyCapabilities();
    return hasGlobalOwnerCapability(effective, "payment.methods.manage");
  } catch {
    return false;
  }
}

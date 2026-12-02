import { adminHeaders } from "./admin-api";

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
  translations: PaymentMethodTranslationRow[];
  createdAt: string;
  updatedAt: string;
};

export type PaymentMethodLanguageRow = {
  languageId: string;
  code: string;
  displayName: string;
  nativeName: string;
  active: boolean;
  sortOrder: number;
};

function prop(record: Record<string, unknown>, camel: string, pascal: string): unknown {
  return record[camel] ?? record[pascal];
}

function text(value: unknown): string {
  return value == null ? "" : String(value);
}

function bool(value: unknown, fallback = false): boolean {
  return typeof value === "boolean" ? value : fallback;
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
  return languageId ? { languageId, name } : null;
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
  const translations = prop(row, "translations", "Translations");
  return {
    id,
    code,
    name: text(prop(row, "name", "Name")) || code,
    accountingCode: text(prop(row, "accountingCode", "AccountingCode")) || null,
    methodType,
    isActive,
    sortOrder: num(prop(row, "sortOrder", "SortOrder")),
    translations: Array.isArray(translations) ? translations.map(mapTranslation).filter((x): x is PaymentMethodTranslationRow => x !== null) : [],
    createdAt: text(prop(row, "createdAt", "CreatedAt")),
    updatedAt: text(prop(row, "updatedAt", "UpdatedAt")),
  };
}

function mapLanguage(value: unknown): PaymentMethodLanguageRow | null {
  if (!value || typeof value !== "object") return null;
  const row = value as Record<string, unknown>;
  const languageId = text(prop(row, "languageId", "LanguageId"));
  const code = text(prop(row, "code", "Code"));
  if (!languageId || !code) return null;
  return {
    languageId,
    code,
    displayName: text(prop(row, "displayName", "DisplayName")) || code,
    nativeName: text(prop(row, "nativeName", "NativeName")) || code,
    active: bool(prop(row, "active", "Active"), true),
    sortOrder: num(prop(row, "sortOrder", "SortOrder")),
  };
}

export async function loadPaymentMethods(): Promise<{ ok: true; data: PaymentMethodRow[] } | { ok: false; denied?: boolean; message?: string }> {
  try {
    const response = await fetch("/v1/admin/payment-methods?includeInactive=true", { headers: adminHeaders() });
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

export async function loadPaymentMethodLanguages(): Promise<{ ok: true; data: PaymentMethodLanguageRow[] } | { ok: false }> {
  try {
    const response = await fetch("/v1/admin/languages", { headers: adminHeaders() });
    if (!response.ok) return { ok: false };
    const payload = await response.json();
    return { ok: true, data: Array.isArray(payload) ? payload.map(mapLanguage).filter((x): x is PaymentMethodLanguageRow => x !== null) : [] };
  } catch {
    return { ok: false };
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

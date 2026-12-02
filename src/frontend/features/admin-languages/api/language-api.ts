/**
 * Admin client for canonical Language/Locale registry.
 */
import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders, type AdminResult } from "../../../lib/admin/admin-result.ts";
import { mapSupportedLocale, type SupportedLocaleDefinition } from "../../../lib/i18n/supported-locales.ts";

function actorId(): string {
  if (typeof window === "undefined") return "";
  return window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "";
}

function adminHeaders(extra?: Record<string, string>): Record<string, string> {
  return adminRequestHeaders({ [ADMIN_DEV_ACTOR_HEADER]: actorId(), ...extra });
}

export async function loadAdminLanguages(): Promise<AdminResult<SupportedLocaleDefinition[]>> {
  try {
    const response = await fetch("/v1/admin/languages", { headers: adminHeaders(), cache: "no-store" });
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: "admin.languages.load_failed" };
    }
    if (!Array.isArray(payload)) {
      return { state: "error", data: null, status: response.status, message: "admin.languages.invalid_response" };
    }
    const rows: SupportedLocaleDefinition[] = [];
    const ids = new Set<string>();
    const prefixes = new Set<string>();
    for (const value of payload) {
      if (!value || typeof value !== "object") {
        return { state: "error", data: null, status: response.status, message: "admin.languages.invalid_response" };
      }
      const raw = value as Record<string, unknown>;
      const row = mapSupportedLocale(raw);
      const active = raw.active ?? raw.Active;
      const direction = raw.direction ?? raw.Direction;
      if (!row?.languageId || typeof active !== "boolean" || (direction !== "rtl" && direction !== "ltr")
        || ids.has(row.languageId.toLowerCase()) || prefixes.has(row.urlPrefix.toLowerCase())) {
        return { state: "error", data: null, status: response.status, message: "admin.languages.invalid_response" };
      }
      ids.add(row.languageId.toLowerCase());
      prefixes.add(row.urlPrefix.toLowerCase());
      rows.push(row);
    }
    return { state: "ok", data: rows, status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function updateAdminLanguage(
  code: string,
  body: Partial<SupportedLocaleDefinition>,
): Promise<AdminResult<SupportedLocaleDefinition>> {
  try {
    const response = await fetch(`/v1/admin/languages/${encodeURIComponent(code)}`, {
      method: "PUT",
      headers: adminHeaders({ "Content-Type": "application/json" }),
      body: JSON.stringify({
        code: body.code,
        urlPrefix: body.urlPrefix,
        displayName: body.displayName,
        nativeName: body.nativeName,
        direction: body.direction,
        culture: body.culture,
        calendarDisplay: body.calendarDisplay === "gregorian" ? "Gregorian" : "Jalali",
        active: body.active,
        isDefault: body.default,
        sortOrder: body.sortOrder,
      }),
    });
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: "admin.languages.update_failed" };
    }
    const mapped = mapSupportedLocale(payload);
    if (!mapped) {
      return { state: "error", data: null, status: response.status, message: "admin.languages.invalid_response" };
    }
    return { state: "ok", data: mapped, status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function patchAdminLanguage(
  code: string,
  patch: Partial<Pick<SupportedLocaleDefinition, "active" | "default" | "sortOrder">>,
): Promise<AdminResult<SupportedLocaleDefinition>> {
  try {
    const response = await fetch(`/v1/admin/languages/${encodeURIComponent(code)}`, {
      method: "PATCH",
      headers: adminHeaders({ "Content-Type": "application/json" }),
      body: JSON.stringify({
        active: patch.active,
        isDefault: patch.default,
        sortOrder: patch.sortOrder,
      }),
    });
    const payload = await response.json().catch(() => null);
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: "admin.languages.patch_failed" };
    }
    const mapped = mapSupportedLocale(payload);
    if (!mapped) {
      return { state: "error", data: null, status: response.status, message: "admin.languages.invalid_response" };
    }
    return { state: "ok", data: mapped, status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

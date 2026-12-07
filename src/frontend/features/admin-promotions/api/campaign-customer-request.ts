import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";
import { CSRF_COOKIE_NAME, CSRF_HEADER_NAME } from "../../../lib/auth/constants.ts";

function csrfToken(): string | undefined {
  if (typeof document === "undefined") return undefined;
  const raw = document.cookie.split(";").map(part => part.trim()).find(part => part.startsWith(CSRF_COOKIE_NAME + "="));
  try { return raw ? decodeURIComponent(raw.slice(CSRF_COOKIE_NAME.length + 1)) : undefined; }
  catch { return undefined; }
}

/** The existing same-origin Host rewrite and panel header contract; never supplies a fabricated actor.
 * Capture the mounted panel actor so a session cannot silently move to a newly selected identity.
 * A seller panel supplies its existing sellerHeaders transport instead. */
export function createAdminCampaignCustomerRequest(actorUserId: string | null) {
  return (path: string, init: RequestInit): Promise<Response> => {
    if (typeof window !== "undefined" && window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) !== actorUserId)
      return Promise.reject(new Error("panel-actor-changed"));
    const headers = new Headers(adminRequestHeaders(actorUserId ? { [ADMIN_DEV_ACTOR_HEADER]: actorUserId } : undefined));
    new Headers(init.headers).forEach((value, key) => headers.set(key, value));
    const csrf = csrfToken();
    if (csrf && init.method !== "GET") headers.set(CSRF_HEADER_NAME, csrf);
    return fetch(path, { ...init, headers, credentials: "same-origin", cache: "no-store" });
  };
}

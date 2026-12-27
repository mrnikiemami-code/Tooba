import { ADMIN_ACTOR_STORAGE_KEY } from "./admin-result.ts";

export const ADMIN_DEV_ACTOR_EVENT = "tooba:admin-dev-actor";

let resolvedForPage = false;
let pending: Promise<boolean> | null = null;

function storedActor(): string {
  if (typeof window === "undefined") return "";
  return window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY)?.trim() ?? "";
}

async function syncActor(): Promise<boolean> {
  try {
    const response = await fetch("/v1/admin/dev-context", { headers: { Accept: "application/json" } });
    if (response.ok) {
      const payload: unknown = await response.json();
      const record = payload && typeof payload === "object" && !Array.isArray(payload)
        ? payload as Record<string, unknown> : null;
      const raw = record ? record.actorUserId ?? record.ActorUserId : null;
      const actor = typeof raw === "string" ? raw.trim() : "";
      if (actor) {
        if (window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) !== actor) {
          window.localStorage.setItem(ADMIN_ACTOR_STORAGE_KEY, actor);
          window.dispatchEvent(new Event(ADMIN_DEV_ACTOR_EVENT));
        }
        resolvedForPage = true;
        return true;
      }
    }
  } catch {
    // Keep an existing stored actor when the development seam is unreachable.
  }
  return Boolean(storedActor());
}

/** Actor نمونهٔ Admin را از seam توسعهٔ Host می‌گیرد و ذخیرهٔ کهنهٔ Edition دیگر را جایگزین می‌کند. */
export function prepareAdminDevActor(): Promise<boolean> {
  if (typeof window === "undefined") return Promise.resolve(false);
  if (pending) return pending;
  if (resolvedForPage) return Promise.resolve(Boolean(storedActor()));
  pending = syncActor().finally(() => { pending = null; });
  return pending;
}

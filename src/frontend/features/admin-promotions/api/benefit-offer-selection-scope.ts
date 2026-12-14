import { loadPromotionReferencePage } from "../index.ts";
import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result.ts";
import { isSelectionGuid, type BenefitOfferSelectionScope } from "./benefit-offer-selection-api.ts";

let cachedSellerScope: Promise<BenefitOfferSelectionScope | null> | null = null;

async function adminHeaders(): Promise<Record<string, string>> {
  let actor = typeof window === "undefined" ? "" : window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "";
  if (!actor && typeof window !== "undefined") {
    const context = await fetch("/v1/admin/dev-context", { headers: { Accept: "application/json" } }).catch(() => null);
    const payload = context && context.ok ? await context.json().catch(() => null) : null;
    actor = payload && typeof payload === "object" && typeof payload.actorUserId === "string" ? payload.actorUserId : "";
    if (actor) window.localStorage.setItem(ADMIN_ACTOR_STORAGE_KEY, actor);
  }
  return { ...adminRequestHeaders({ [ADMIN_DEV_ACTOR_HEADER]: actor }), "Content-Type": "application/json" };
}

/** Resolves a real seller identity from the live offer read when the seller directory is empty. */
async function firstLiveSellerId(): Promise<string | null> {
  try {
    const response = await fetch("/v1/admin/offers/query", {
      method: "POST",
      headers: await adminHeaders(),
      body: JSON.stringify({ page: 1, pageSize: 20, sort: [], filters: [] }),
    });
    if (!response.ok) return null;
    const payload = await response.json().catch(() => null);
    const items = payload && Array.isArray(payload.items) ? payload.items : [];
    for (const item of items) {
      const sellerId = item && typeof item === "object" ? (item as Record<string, unknown>).sellerPartyId : undefined;
      if (isSelectionGuid(sellerId)) return sellerId;
    }
    return null;
  } catch {
    return null;
  }
}

/**
 * Resolves the real server scope for benefit offer selection. Platform previews use the platform
 * scope; a preview seller fixture identity resolves to a real seller reference (never a fabricated id)
 * and fails closed when no real seller identity is available.
 */
export async function resolvePreviewSelectionScope(sellerId?: string | null): Promise<BenefitOfferSelectionScope | null> {
  if (!sellerId) return { kind: "platform" };
  if (isSelectionGuid(sellerId)) return { kind: "seller", sellerPartyId: sellerId };
  cachedSellerScope ??= (async () => {
    try {
      const page = await loadPromotionReferencePage("seller", "", 1);
      const row = page.rows.find((candidate) => isSelectionGuid(candidate.id));
      if (row) return { kind: "seller" as const, sellerPartyId: row.id };
    } catch { /* fall through to the live offer read */ }
    const liveSeller = await firstLiveSellerId();
    return liveSeller ? { kind: "seller" as const, sellerPartyId: liveSeller } : null;
  })();
  const resolved = await cachedSellerScope;
  if (!resolved) cachedSellerScope = null;
  return resolved;
}

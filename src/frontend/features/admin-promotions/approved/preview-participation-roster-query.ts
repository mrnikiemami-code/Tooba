import { ItemScopeRequestError, queryItemScopeSellerRoster, type ItemScopeSpecPayload } from "../api/item-scope-api.ts";
import { resolvePreviewSelectionScope, type SelectionScopeLane } from "../api/benefit-offer-selection-scope.ts";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";
import type { ParticipationRosterQuery } from "./preview-funding-participation.tsx";

/**
 * Builds the authoritative, server-paged seller roster reader for the authored scope. The owning
 * module resolves the exact distinct eligible population and owns the total; search is a server-side
 * name predicate so it reaches sellers beyond the first page. Returns undefined when there is no
 * enumerable live scope (no external consent, or a fixture identity that cannot authorize a read) —
 * the viewer then falls back to an explicit incomplete-scope error rather than a truncated list.
 */
export function buildParticipationRosterQuery(
  spec: ItemScopeSpecPayload,
  currency: string,
  locale: string,
  sellerPreviewId?: string | null,
  request?: PromotionReferenceRequest | null,
  lane: SelectionScopeLane = "admin",
): ParticipationRosterQuery | undefined {
  if (spec.mode === "none") return undefined;
  return async ({ search, page, pageSize }) => {
    void pageSize; // the owning module fixes the roster page size (8 rows)
    const scope = await resolvePreviewSelectionScope(sellerPreviewId ?? null, lane);
    if (!scope || request === null || (lane === "seller" && !request)) throw new ItemScopeRequestError(0, "scope-unavailable");
    const result = await queryItemScopeSellerRoster(scope, {
      currency, locale, scope: spec, search: search || undefined, page,
    }, { request });
    if (result.status !== "valid") throw new ItemScopeRequestError(0, result.status);
    return {
      rows: result.rows.map((row) => ({ sellerId: row.sellerId, displayName: row.displayName, roles: row.roles })),
      total: result.totalCount,
    };
  };
}


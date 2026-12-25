import { isSelectionGuid, type BenefitOfferSelectionScope } from "./benefit-offer-selection-api.ts";

/**
 * Resolves the real server scope for benefit offer selection. Platform previews use the platform
 * scope; a real seller GUID resolves to that exact seller. A sample/fixture identity (any non-GUID)
 * is NEVER rewritten to a live seller — it cannot authorize a real API read, so it fails closed.
 * There is no first-live-seller fallback and no process-global cache: scope identity belongs to the
 * caller's actual selection, not to whichever seller happened to load first.
 */
export type SelectionScopeLane = "admin" | "seller";
type AdminBenefitOfferSelectionScope = Exclude<BenefitOfferSelectionScope, { kind: "seller-self" }>;

export function resolvePreviewSelectionScope(
  sellerId: string | null | undefined,
  lane: "seller",
): Promise<BenefitOfferSelectionScope | null>;
export function resolvePreviewSelectionScope(
  sellerId?: string | null,
  lane?: "admin",
): Promise<AdminBenefitOfferSelectionScope | null>;
export function resolvePreviewSelectionScope(
  sellerId?: string | null,
  lane?: SelectionScopeLane,
): Promise<BenefitOfferSelectionScope | null>;
export async function resolvePreviewSelectionScope(
  sellerId?: string | null,
  lane: SelectionScopeLane = "admin",
): Promise<BenefitOfferSelectionScope | null> {
  if (lane === "seller") {
    if (sellerId && !isSelectionGuid(sellerId)) return null;
    return { kind: "seller-self" };
  }
  if (!sellerId) return { kind: "platform" };
  if (isSelectionGuid(sellerId)) return { kind: "seller", sellerPartyId: sellerId };
  return null;
}

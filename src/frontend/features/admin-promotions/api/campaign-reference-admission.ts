/** Exact reference read/admission for the existing Catalog/Offer picker. Server save remains authoritative. */
import {
  loadPromotionReferencePage, PROMOTION_REFERENCE_PAGE_SIZE,
  type PromotionOfferPurpose, type PromotionReferenceRequest, type PromotionReferenceRow,
} from "./condition-reference-api.ts";
import { loadSellerReferencePage } from "./seller-promotion-reference-api.ts";

export const referenceIdentity = (id: string): string => id.trim().toLowerCase();
export const uniqueReferenceIds = (ids: readonly string[]): string[] =>
  [...new Set(ids.map(referenceIdentity).filter(Boolean))].sort();

export type OfferReferenceRestriction = {
  purpose: PromotionOfferPurpose;
  includeIds?: readonly string[];
  currency?: string;
  sellerId?: string;
  /** Draft gift identity is admissible before campaign-context valuation is frozen. */
  allowPendingValuation?: boolean;
};

/** Undefined means normal search; an explicit empty member list cannot admit any row. */
export function referenceOfferEligible(row: PromotionReferenceRow, restriction: OfferReferenceRestriction): boolean {
  if (row.source !== "reference" || !row.price || !row.offer || !referenceIdentity(row.id)) return false;
  if (restriction.includeIds !== undefined
      && !restriction.includeIds.some(id => referenceIdentity(id) === referenceIdentity(row.id))) return false;
  if ((row.offer.status ?? "").toLowerCase() !== "active") return false;
  if (restriction.purpose === "gift" ? row.offer.giftCapable !== true : row.offer.saleCapable !== true) return false;
  const { amount, currency, sellerId } = row.price;
  const ownerEligible = Boolean(referenceIdentity(sellerId))
    && (restriction.sellerId === undefined || (Boolean(referenceIdentity(restriction.sellerId))
      && referenceIdentity(sellerId) === referenceIdentity(restriction.sellerId)));
  if (!ownerEligible) return false;
  // The Offer grid's amount/currency are a store-default quote, not campaign-context proof.
  // Only the draft identity picker may allow pending valuation; priced consumers still use
  // the strict existing path and Confirm always resolves actual revision market/channel/currency.
  if (restriction.purpose === "gift" && restriction.allowPendingValuation) return true;
  return amount !== null && Number.isFinite(amount) && amount > 0
    && /^[A-Z]{3}$/.test(currency) && (!restriction.currency || currency === restriction.currency);
}

/** Exact reads never broaden empty input and never accept response rows outside the requested batch. */
export async function readExactOfferReferences(
  includeIds: readonly string[], purpose: PromotionOfferPurpose, request?: PromotionReferenceRequest | null,
  lane: "admin" | "seller" = "admin", sellerId?: string,
): Promise<PromotionReferenceRow[]> {
  const ids = uniqueReferenceIds(includeIds);
  if (ids.length === 0) return [];
  if (request === null || (lane === "seller" && !request)) throw new Error("reference-unavailable");
  const rows: PromotionReferenceRow[] = [];
  for (let index = 0; index < ids.length; index += PROMOTION_REFERENCE_PAGE_SIZE) {
    const chunk = ids.slice(index, index + PROMOTION_REFERENCE_PAGE_SIZE);
    const allowed = new Set(chunk);
    const page = lane === "seller"
      ? await loadSellerReferencePage("offer", "", 1, chunk, purpose, request!, { sellerId })
      : await loadPromotionReferencePage("offer", "", 1, chunk, purpose, request ?? undefined);
    const seen = new Set(page.rows.map(row => referenceIdentity(row.id)));
    if (page.total !== page.rows.length || seen.size !== page.rows.length
        || [...seen].some(id => !allowed.has(id))) throw new Error("reference-unavailable");
    rows.push(...page.rows);
  }
  return rows;
}

/** Never confirm stale preselected metadata: resolve each chosen identity against the current exact read. */
export function admittedOfferSelection(
  selected: readonly PromotionReferenceRow[], admitted: readonly PromotionReferenceRow[] | null,
  restriction: OfferReferenceRestriction,
): PromotionReferenceRow[] | null {
  if (!admitted || selected.length === 0) return null;
  const byId = new Map(admitted.map(row => [referenceIdentity(row.id), row]));
  const ids = selected.map(row => referenceIdentity(row.id));
  if (new Set(ids).size !== ids.length) return null;
  const rows: PromotionReferenceRow[] = [];
  for (const id of ids) {
    const row = byId.get(id);
    if (!row || !referenceOfferEligible(row, restriction)) return null;
    rows.push(row);
  }
  return rows;
}

type Member = { offerId: string; quantity: number };
const composition = (components: readonly Member[]): string =>
  JSON.stringify(components.map(component => JSON.stringify([referenceIdentity(component.offerId), component.quantity])).sort());

/** Structural admission specific to gifts; generic Catalog/SetPrice composition policy is unchanged. */
export function supportedGiftBundle(row: PromotionReferenceRow): boolean {
  const bundle = row.bundle;
  if (row.source !== "reference" || !bundle || bundle.compositionMode !== "fixed_all_of"
      || bundle.isPublishable !== true || !bundle.sellerPartyId?.trim()
      || !Array.isArray(bundle.components) || bundle.components.length === 0) return false;
  const ids = bundle.components.map(component => referenceIdentity(component.offerId));
  return ids.every(Boolean) && new Set(ids).size === ids.length
    && bundle.components.every(component => referenceIdentity(component.sellerPartyId) === referenceIdentity(bundle.sellerPartyId!)
      && Number.isFinite(component.quantity) && component.quantity > 0);
}

/** Catalog references describe the exact requested revision. Never substitute a newer one. */
export function exactBundleReferenceConstraint(
  row: PromotionReferenceRow | undefined,
  expected: { bundleId: string; revision: number | null | undefined; currency: string; sellerId?: string; components?: readonly Member[] },
): { sellerId: string; includeIds: string[] } | null {
  const bundle = row?.bundle;
  if (!row || row.source !== "reference" || !bundle || !expected.bundleId.trim()
      || referenceIdentity(row.id) !== referenceIdentity(expected.bundleId)
      || typeof expected.revision !== "number" || !Number.isSafeInteger(expected.revision) || expected.revision < 1
      || bundle.bundleRevision !== expected.revision || !/^[A-Z]{3}$/.test(expected.currency) || bundle.currency !== expected.currency
      || !bundle.sellerPartyId?.trim() || (expected.sellerId !== undefined
        && referenceIdentity(bundle.sellerPartyId) !== referenceIdentity(expected.sellerId))
      || !Array.isArray(bundle.components) || bundle.components.length === 0) return null;
  if (expected.components !== undefined && composition(bundle.components) !== composition(expected.components)) return null;
  const sellerId = bundle.sellerPartyId;
  if (!supportedGiftBundle(row)) return null;
  return { sellerId, includeIds: uniqueReferenceIds(bundle.components.map(component => component.offerId)) };
}

/** Display-only enrichment; never attaches a price or authorization to the Catalog component. */
export type ComponentReferenceName = { productTitle: string; variantLabel?: string };
export const componentReferenceKey = (offerId: string, sellerId: string): string =>
  JSON.stringify([referenceIdentity(offerId), referenceIdentity(sellerId)]);
/** Catalog owns composition, not a synthesized marketing title. Display only actual supplier-matched
 * component titles; a missing member label leaves the identity for the localized unavailable UI. */
export function bundleCompositionLabel(row: PromotionReferenceRow, names: ReadonlyMap<string, ComponentReferenceName>): string {
  const components = row.bundle?.components ?? [];
  if (components.length === 0) return row.id;
  const labels = components.map(component => {
    const label = names.get(componentReferenceKey(component.offerId, component.sellerPartyId));
    return label?.productTitle?.trim() ? [label.productTitle.trim(), label.variantLabel?.trim()].filter(Boolean).join(" · ") : null;
  });
  return labels.every(label => label !== null) ? labels.join(" + ") : row.id;
}

export function componentNamesFromOffers(row: PromotionReferenceRow,
  offers: ReadonlyMap<string, PromotionReferenceRow>): Map<string, ComponentReferenceName> {
  const names = new Map<string, ComponentReferenceName>();
  for (const component of row.bundle?.components ?? []) {
    const offer = offers.get(referenceIdentity(component.offerId));
    if (offer?.source !== "reference" || !offer.offer?.productTitle?.trim()
      || !offer.price?.sellerId || referenceIdentity(offer.price.sellerId) !== referenceIdentity(component.sellerPartyId)) continue;
    names.set(componentReferenceKey(component.offerId, component.sellerPartyId), {
      productTitle: offer.offer.productTitle, variantLabel: offer.offer.variantLabel,
    });
  }
  return names;
}

export type BundleReferencePresentationRow = PromotionReferenceRow & {
  componentNames?: ReadonlyMap<string, ComponentReferenceName>;
  compositionLabel?: string;
};

/** One current Catalog page, batched exact Offer reads, supplier-matched label metadata only. */
export async function enrichBundleComponentNames(
  rows: readonly PromotionReferenceRow[], purpose: PromotionOfferPurpose, request?: PromotionReferenceRequest | null,
  lane: "admin" | "seller" = "admin", sellerId?: string,
): Promise<BundleReferencePresentationRow[]> {
  const ids = uniqueReferenceIds(rows.flatMap(row => (row.bundle?.components ?? []).map(component => component.offerId)));
  if (ids.length === 0 || request === null) return [...rows];
  try {
    const offers = await readExactOfferReferences(ids, purpose, request, lane, sellerId);
    const byId = new Map(offers.map(row => [referenceIdentity(row.id), row]));
    return rows.map(row => {
      const componentNames = componentNamesFromOffers(row, byId);
      return { ...row, compositionLabel: bundleCompositionLabel(row, componentNames), componentNames };
    });
  } catch {
    // Non-authoritative optional label resolution must never invent a display label or modify Catalog selection.
    return rows.map(row => ({ ...row, label: row.id }));
  }
}

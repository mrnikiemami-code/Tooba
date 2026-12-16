/**
 * OWNER-TIERED-AND-GIFT-DESIGN — one promotion-local reusable Gift Offer selection adapter.
 *
 * ADR PROMO-GIFT-OFFER-VALUATION-001 requires an explicit authorized gift-capable Offer identity
 * (independent sale/gift capability, trusted seller identity, supplier authorization, lifecycle and
 * approved valuation). The audited Catalog/Offer contracts and database schema at baseline have no
 * gift capability column, no supplier authorization agreement and no gift Offer read endpoint, so
 * this adapter fails closed with an explicit pending state instead of treating sale Offers, sample
 * fixtures or unfiltered references as gifts.
 */
export const GIFT_OFFER_CONTRACT = {
  status: "blocked" as const,
  code: "BLOCKED_GIFT_OFFER_CONTRACT",
  missingGates: [
    "Offer gift capability (sale-only / sale+gift / gift-only) is not present in Offer contracts or offer.offers schema.",
    "Authorized supplier / cross-seller gift supply agreement is not modeled or exposed by Offer/Catalog APIs.",
    "Approved gift valuation authority and amount contract (ADR §3, Funding-owned) is not connected; no retail-price fallback is permitted.",
    "No authorized gift Offer read endpoint exists; existing /offers/references is an unfiltered sale reference list.",
  ],
  auditedSources: [
    "src/backend/Modules/Offer/Tooba.Offer.Contracts/Ports (no gift capability or gift offer query contract)",
    "src/backend/Modules/Catalog/Tooba.Catalog.Contracts/Ports (no gift capability contract)",
    "postgres offer.offers columns at baseline (no capability/gift columns)",
    "src/frontend/features/admin-promotions/api/condition-reference-api.ts kinds: seller|brand|category|product|variant|market|offer (unfiltered)",
  ],
  existingCallerAudit: [
    "tiered gifts: wired through this adapter; pending empty state (this task).",
    "gift-product: legacy fixture Offer dropdown in preview-benefit-fields; intentionally unchanged until the contract exists.",
    "gift-bundle: existing preview-only shared bundle fixture; no authoritative gift bundle revision consumed.",
    "gift-choice: legacy choice options fixture; unsupported in new tier design and preserved read-only for old data.",
    "buy-N gift flows: existing preview gift-line semantics preserved; not migrated in this task.",
  ],
} as const;

export type PreviewGiftOfferCandidate = {
  offerId: string;
  productTitle: string;
  variantLabel: string;
  sellerName: string;
  capability: "gift-only" | "sale-and-gift";
  authorization: "authorized";
};

export type PreviewGiftOfferQuery = { search: string; page: number; pageSize: number };

export type PreviewGiftOfferPage =
  | { status: "ready"; rows: PreviewGiftOfferCandidate[]; total: number }
  | { status: "pending"; rows: []; total: 0; code: "BLOCKED_GIFT_OFFER_CONTRACT" };

export type PreviewGiftOfferAdapter = {
  contractStatus: typeof GIFT_OFFER_CONTRACT;
  readPage(query: PreviewGiftOfferQuery): Promise<PreviewGiftOfferPage>;
  resolveSelected(offerIds: readonly string[]): Promise<{ status: "pending" | "unavailable"; rows: [] }>;
  validateSelection(offerIds: readonly string[]): Promise<{ ok: boolean; code: string }>;
};

/** Fail-closed adapter boundary; ready to swap to an authoritative contract implementation later. */
export function createGiftOfferSelectionAdapter(): PreviewGiftOfferAdapter {
  const pending = async (): Promise<PreviewGiftOfferPage> => ({ status: "pending", rows: [], total: 0, code: "BLOCKED_GIFT_OFFER_CONTRACT" });
  return {
    contractStatus: GIFT_OFFER_CONTRACT,
    readPage: pending,
    resolveSelected: async () => ({ status: "pending", rows: [] }),
    validateSelection: async () => ({ ok: false, code: "BLOCKED_GIFT_OFFER_CONTRACT" }),
  };
}

export function previewGiftOfferContractAvailable(): boolean {
  return false;
}

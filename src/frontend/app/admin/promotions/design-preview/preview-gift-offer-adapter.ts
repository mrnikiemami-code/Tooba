/**
 * OWNER-TIERED-AND-GIFT-DESIGN — compatibility Offer-only view of the shared unified gift adapter.
 * The unified adapter accepts both Offer and authoritative Bundle candidates for the two gift
 * benefit editors; tiered gifts keep their existing Offer-only contract via this wrapper.
 */
import {
  GIFT_OFFER_CONTRACT,
  PREVIEW_GIFT_CANDIDATE_PAGE_SIZE,
  createGiftSelectionAdapter,
  previewGiftOfferContractAvailable,
  type PreviewGiftCandidatePage,
  type PreviewGiftOfferCandidate,
} from "./preview-gift-candidates.ts";

export { GIFT_OFFER_CONTRACT, previewGiftOfferContractAvailable };
export type { PreviewGiftOfferCandidate };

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

function offerPageOf(page: PreviewGiftCandidatePage): PreviewGiftOfferPage {
  if (page.status === "pending") {
    return { status: "pending", rows: [], total: 0, code: "BLOCKED_GIFT_OFFER_CONTRACT" };
  }
  return {
    status: "ready",
    rows: page.rows.filter((row): row is PreviewGiftOfferCandidate => row.kind === "offer"),
    total: page.total,
  };
}

/** Fail-closed adapter boundary; ready to swap to an authoritative contract implementation later. */
export function createGiftOfferSelectionAdapter(): PreviewGiftOfferAdapter {
  const unified = createGiftSelectionAdapter();
  return {
    contractStatus: GIFT_OFFER_CONTRACT,
    readPage: async (query) => offerPageOf(await unified.readPage({
      source: "offer",
      search: query.search,
      page: query.page,
      pageSize: query.pageSize || PREVIEW_GIFT_CANDIDATE_PAGE_SIZE,
    })),
    resolveSelected: async () => ({ status: "pending", rows: [] }),
    validateSelection: async (offerIds) => ({
      ok: false,
      code: offerIds.length > 20 ? "gift-items-limit" : "BLOCKED_GIFT_OFFER_CONTRACT",
    }),
  };
}

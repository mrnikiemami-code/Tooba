/**
 * Server-backed adapter for the approved unified gift editor and tiered gift picker.
 * Offer candidates come from the authoritative gift-capable Offer reference contract;
 * Bundle candidates come from versioned Catalog bundle references. Inventory availability
 * is not connected, so every candidate is honestly marked "unknown".
 */
import {
  loadPromotionReferencePage, loadBundleReferenceRevisions, PROMOTION_REFERENCE_PAGE_SIZE,
  type PromotionOfferPurpose, type PromotionPagedReferenceKind, type PromotionReferencePage,
  type PromotionReferenceRow, type PromotionReferenceRequest,
} from "../api/condition-reference-api.ts";
import { loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import {
  PREVIEW_GIFT_CANDIDATE_PAGE_SIZE,
  UNIFIED_GIFT_CONTRACT,
  previewGiftBundleKey,
  previewGiftItemFromCandidate,
  previewGiftOfferKey,
  previewGiftSelectionValidate,
  type PreviewGiftBundleCandidate,
  type PreviewGiftCandidate,
  type PreviewGiftCandidatePage,
  type PreviewGiftCandidateQuery,
  type PreviewGiftItem,
  type PreviewGiftOfferCandidate,
  type PreviewGiftSelectionAdapter,
} from "../approved/preview-gift-candidates.ts";

function clampPageSize(value: number): number {
  return Number.isSafeInteger(value) && value >= 1 && value <= PREVIEW_GIFT_CANDIDATE_PAGE_SIZE ? value : PREVIEW_GIFT_CANDIDATE_PAGE_SIZE;
}

function offerCandidateOf(row: PromotionReferenceRow): PreviewGiftOfferCandidate | null {
  if (row.source !== "reference" || !row.offer || !row.price) return null;
  const meta = row.offer;
  if ((meta.status ?? "").toLowerCase() !== "active" || meta.giftCapable !== true) return null;
  // The owner’s gift capability is independent of a price in the store default context.
  // Confirmation resolves authoritative campaign-context valuation separately.
  const { sellerId } = row.price;
  if (!sellerId.trim()) return null;
  const productTitle = meta.productTitle?.trim() || row.label.trim();
  if (!productTitle) return null;
  return {
    kind: "offer",
    key: previewGiftOfferKey(row.id),
    offerId: row.id,
    productTitle,
    variantLabel: meta.variantLabel?.trim() || "—",
    sellerId: sellerId.trim(),
    sellerName: meta.sellerLabel?.trim() || sellerId.trim(),
    capability: meta.saleCapable === true ? "sale-and-gift" : "gift-only",
    authorization: "authorized",
    availability: "unknown",
  };
}

function bundleCandidateOf(row: PromotionReferenceRow): PreviewGiftBundleCandidate | null {
  const bundle = row.bundle;
  if (row.source !== "reference" || !bundle) return null;
  const revision = bundle.bundleRevision;
  const sellerId = bundle.sellerPartyId?.trim() ?? "";
  const title = row.label.trim();
  if (typeof revision !== "number" || !Number.isSafeInteger(revision) || revision < 1) return null;
  if (!sellerId || !title || !Array.isArray(bundle.components) || bundle.components.length === 0) return null;
  return {
    kind: "bundle",
    key: previewGiftBundleKey(row.id, revision),
    bundleId: row.id,
    bundleRevision: revision,
    productTitle: title,
    variantLabel: null,
    sellerId,
    sellerName: bundle.sellerLabel?.trim() || sellerId,
    capability: "gift-only",
    authorization: "authorized",
    availability: "unknown",
    components: bundle.components.map((component) => ({
      offerId: component.offerId,
      quantity: component.quantity,
      availability: "unknown" as const,
    })),
    provenance: { bundleRevisionRef: row.id + "@" + String(revision) },
  };
}

export type GiftAdapterOptions = { lane?: "admin" | "seller"; sellerId?: string };

function readReferencePage(kind: PromotionPagedReferenceKind, search: string, page: number,
  ids: readonly string[] | undefined, purpose: PromotionOfferPurpose, request?: PromotionReferenceRequest,
  options: GiftAdapterOptions = {}): Promise<PromotionReferencePage> {
  if (options.lane !== "seller") return loadPromotionReferencePage(kind, search, page, ids, purpose, request);
  if (!request) throw new Error("reference-unavailable");
  return loadSellerReferencePage(kind, search, page, ids, purpose, request, { sellerId: options.sellerId });
}

async function loadByIds(kind: "offer" | "bundle", ids: readonly string[], request?: PromotionReferenceRequest,
  options: GiftAdapterOptions = {}): Promise<PromotionReferenceRow[]> {
  const rows: PromotionReferenceRow[] = [];
  for (let index = 0; index < ids.length; index += PROMOTION_REFERENCE_PAGE_SIZE) {
    const chunk = ids.slice(index, index + PROMOTION_REFERENCE_PAGE_SIZE);
    const page = await readReferencePage(kind, "", 1, chunk, "gift", request, options);
    rows.push(...page.rows);
  }
  return rows;
}

export function createOperationalGiftSelectionAdapter(request?: PromotionReferenceRequest,
  options: GiftAdapterOptions = {}): PreviewGiftSelectionAdapter {
  return {
    contractStatus: UNIFIED_GIFT_CONTRACT,
    labelledFixture: false,
    readPage: async (query: PreviewGiftCandidateQuery): Promise<PreviewGiftCandidatePage> => {
      if (!request) throw new Error("reference-unavailable");
      const page = Number.isSafeInteger(query.page) && query.page >= 1 ? query.page : 1;
      const pageSize = clampPageSize(query.pageSize);
      const result = await readReferencePage(query.source, query.search, page, undefined, "gift", request, options);
      const rows = result.rows
        .map((row): PreviewGiftCandidate | null => query.source === "bundle" ? bundleCandidateOf(row) : offerCandidateOf(row))
        .filter((row): row is PreviewGiftCandidate => row !== null);
      // An Offer capability page must not silently discard owner rows while retaining its count.
      if (query.source === "offer" && rows.length !== result.rows.length) throw new Error("reference-unavailable");
      return { status: "ready", source: query.source, rows, total: result.total, page, pageSize };
    },
    resolveSelected: async (keys) => {
      if (!request) return { status: "unavailable", rows: [], code: "reference-unavailable" };
      try {
        const offerIds = keys.filter((key) => key.startsWith("offer:")).map((key) => key.slice("offer:".length)).filter(Boolean);
        const bundleKeys = [...new Set(keys
          .filter((key) => key.startsWith("bundle:"))
          .map((key) => key.slice("bundle:".length)))];
        const candidates = new Map<string, PreviewGiftCandidate>();
        for (const row of await loadByIds("offer", offerIds, request, options)) {
          const candidate = offerCandidateOf(row);
          if (candidate) candidates.set(candidate.key, candidate);
        }
        for (const row of await loadBundleReferenceRevisions(bundleKeys, request, options.lane, options.sellerId)) {
          const candidate = bundleCandidateOf(row);
          if (candidate) candidates.set(candidate.key, candidate);
        }
        const rows: PreviewGiftItem[] = [];
        for (const key of keys) {
          const candidate = candidates.get(key);
          if (!candidate) return { status: "unavailable", rows: [], code: "gift-candidate-not-found" };
          const item = previewGiftItemFromCandidate(candidate, 1, false);
          if (!item) return { status: "unavailable", rows: [], code: "gift-candidate-invalid" };
          rows.push(item);
        }
        return { status: "ready", rows };
      } catch {
        return { status: "unavailable", rows: [], code: "gift-candidate-not-found" };
      }
    },
    validateSelection: (candidates) => previewGiftSelectionValidate(candidates, { fixtureAllowed: false }),
  };
}

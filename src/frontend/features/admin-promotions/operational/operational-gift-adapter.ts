/**
 * Server-backed adapter for the approved unified gift editor and tiered gift picker.
 * Offer candidates come from the authoritative gift-capable Offer reference contract;
 * Bundle candidates come from versioned Catalog bundle references. Inventory availability
 * is not connected, so every candidate is honestly marked "unknown".
 */
import {
  loadPromotionReferencePage, PROMOTION_REFERENCE_PAGE_SIZE,
  type PromotionReferenceRow, type PromotionReferenceRequest,
} from "../api/condition-reference-api.ts";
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
  const { amount, currency, sellerId } = row.price;
  if (amount === null || !Number.isFinite(amount) || amount <= 0) return null;
  if (!/^[A-Z]{3}$/.test(currency) || !sellerId.trim()) return null;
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

async function loadByIds(kind: "offer" | "bundle", ids: readonly string[], request?: PromotionReferenceRequest): Promise<PromotionReferenceRow[]> {
  const rows: PromotionReferenceRow[] = [];
  for (let index = 0; index < ids.length; index += PROMOTION_REFERENCE_PAGE_SIZE) {
    const chunk = ids.slice(index, index + PROMOTION_REFERENCE_PAGE_SIZE);
    const page = kind === "offer"
      ? await loadPromotionReferencePage("offer", "", 1, chunk, "gift", request)
      : await loadPromotionReferencePage("bundle", "", 1, chunk, "gift", request);
    rows.push(...page.rows);
  }
  return rows;
}

export function createOperationalGiftSelectionAdapter(request?: PromotionReferenceRequest): PreviewGiftSelectionAdapter {
  return {
    contractStatus: UNIFIED_GIFT_CONTRACT,
    labelledFixture: false,
    readPage: async (query: PreviewGiftCandidateQuery): Promise<PreviewGiftCandidatePage> => {
      if (!request) throw new Error("reference-unavailable");
      const page = Number.isSafeInteger(query.page) && query.page >= 1 ? query.page : 1;
      const pageSize = clampPageSize(query.pageSize);
      const result = query.source === "bundle"
        ? await loadPromotionReferencePage("bundle", query.search, page, undefined, "gift", request)
        : await loadPromotionReferencePage("offer", query.search, page, undefined, "gift", request);
      const rows = result.rows
        .map((row): PreviewGiftCandidate | null => query.source === "bundle" ? bundleCandidateOf(row) : offerCandidateOf(row))
        .filter((row): row is PreviewGiftCandidate => row !== null);
      return { status: "ready", source: query.source, rows, total: result.total, page, pageSize };
    },
    resolveSelected: async (keys) => {
      if (!request) return { status: "unavailable", rows: [], code: "reference-unavailable" };
      try {
        const offerIds = keys.filter((key) => key.startsWith("offer:")).map((key) => key.slice("offer:".length)).filter(Boolean);
        const bundleIds = [...new Set(keys
          .filter((key) => key.startsWith("bundle:"))
          .map((key) => key.slice("bundle:".length).split("@")[0] ?? "")
          .filter(Boolean))];
        const candidates = new Map<string, PreviewGiftCandidate>();
        for (const row of await loadByIds("offer", offerIds, request)) {
          const candidate = offerCandidateOf(row);
          if (candidate) candidates.set(candidate.key, candidate);
        }
        for (const row of await loadByIds("bundle", bundleIds, request)) {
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

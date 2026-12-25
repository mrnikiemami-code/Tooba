/**
 * Server-backed adapter for the approved unified gift editor and tiered gift picker.
 * Offer candidates come from the authoritative gift-capable Offer reference contract;
 * Bundle candidates come from versioned Catalog references and exact component Offer facts.
 * Availability is a current observation, not reservation or confirmation authority.
 */
import {
  loadPromotionReferencePage, loadBundleReferenceRevisions, PROMOTION_REFERENCE_PAGE_SIZE,
  type PromotionOfferPurpose, type PromotionPagedReferenceKind, type PromotionReferencePage,
  type PromotionReferenceRow, type PromotionReferenceRequest,
} from "../api/condition-reference-api.ts";
import { bundleCompositionLabel, componentNamesFromOffers, readExactOfferReferences, referenceIdentity } from "../api/campaign-reference-admission.ts";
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
    quantityPrecision: meta.quantityPrecision ?? null,
    quantityStep: meta.quantityStep ?? null,
    quantityMetadataPending: meta.quantityPrecision === undefined,
    authorization: "authorized",
    availability: meta.giftAvailableQuantity == null ? "unknown" : meta.giftAvailableQuantity >= 1 ? "available" : "unavailable",
  };
}

function bundleCandidateOf(row: PromotionReferenceRow, facts: ReadonlyMap<string, PromotionReferenceRow>): PreviewGiftBundleCandidate | null {
  const bundle = row.bundle;
  if (row.source !== "reference" || !bundle) return null;
  const revision = bundle.bundleRevision;
  const sellerId = bundle.sellerPartyId?.trim() ?? "";
  const title = bundleCompositionLabel(row, componentNamesFromOffers(row, facts));
  if (typeof revision !== "number" || !Number.isSafeInteger(revision) || revision < 1) return null;
  if (!sellerId || !title || !Array.isArray(bundle.components) || bundle.components.length === 0) return null;
  const componentIds = bundle.components.map(component => referenceIdentity(component.offerId));
  const supported = bundle.compositionMode === "fixed_all_of" && bundle.isPublishable === true
    && /^[A-Z]{3}$/.test(bundle.currency ?? "")
    && new Set(componentIds).size === componentIds.length
    && bundle.components.every(component => referenceIdentity(component.sellerPartyId) === referenceIdentity(sellerId));
  const componentFacts = componentIds.map(id => facts.get(id));
  const authorized = supported && componentFacts.every(fact => fact && offerCandidateOf(fact)
    && referenceIdentity(fact.price?.sellerId ?? "") === referenceIdentity(sellerId));
  const authorization = !supported ? "unauthorized" : authorized ? "authorized"
    : componentFacts.some(fact => fact?.source === "reference") ? "unauthorized" : "pending";
  const components = bundle.components.map(component => {
    const fact = facts.get(referenceIdentity(component.offerId));
    const available = fact?.offer?.giftAvailableQuantity;
    const availability = authorization !== "authorized" || available == null ? "unknown" as const
      : available >= component.quantity ? "available" as const : "unavailable" as const;
    return { offerId: component.offerId, quantity: component.quantity, availability };
  });
  const availability = components.some(component => component.availability === "unavailable") ? "unavailable"
    : components.every(component => component.availability === "available") ? "available" : "unknown";
  return {
    kind: "bundle",
    key: previewGiftBundleKey(row.id, revision),
    bundleId: row.id,
    bundleRevision: revision,
    productTitle: title,
    variantLabel: null,
    sellerId,
    sellerName: bundle.sellerLabel?.trim() || componentFacts.find(fact => fact?.offer?.sellerLabel && referenceIdentity(fact.price?.sellerId ?? "") === referenceIdentity(sellerId))?.offer?.sellerLabel || sellerId,
    capability: "gift-only",
    authorization,
    availability,
    components,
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

async function bundleCandidates(rows: readonly PromotionReferenceRow[], request: PromotionReferenceRequest,
  options: GiftAdapterOptions): Promise<PreviewGiftBundleCandidate[]> {
  const ids = rows.flatMap(row => row.bundle?.components?.map(component => component.offerId) ?? []);
  let facts = new Map<string, PromotionReferenceRow>();
  try {
    const offers = await readExactOfferReferences(ids, "gift", request, options.lane, options.sellerId);
    facts = new Map(offers.map(row => [referenceIdentity(row.id), row]));
  } catch {
    // No factual component response means pending, never an authorized bundle.
  }
  return rows.map(row => bundleCandidateOf(row, facts)).filter((row): row is PreviewGiftBundleCandidate => row !== null);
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
      const rows: PreviewGiftCandidate[] = query.source === "bundle"
        ? await bundleCandidates(result.rows, request, options)
        : result.rows.map(offerCandidateOf).filter((row): row is PreviewGiftOfferCandidate => row !== null);
      // An Offer capability page must not silently discard owner rows while retaining its count.
      if (rows.length !== result.rows.length) throw new Error("reference-unavailable");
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
        const bundleRows = await loadBundleReferenceRevisions(bundleKeys, request, options.lane, options.sellerId);
        for (const candidate of await bundleCandidates(bundleRows, request, options)) {
          candidates.set(candidate.key, candidate);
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

/**
 * TOOBA-S11-A — unified gift candidate model types, contracts, structural validation and
 * fail-closed/harness adapter boundary (Offer identity OR authoritative BundleId+revision).
 *
 * A Bundle is equivalent to a product as a selectable gift in BOTH gift benefits; only identity,
 * authoritative composition, inventory and funding provenance differ. Real Offer/Bundle/inventory
 * contracts are absent at this baseline, so the production adapter fails closed with explicit
 * pending states and never treats sale Offers or preview fixtures as gift capable. Isolated tests
 * may use the labelled fixture harness; fixture items carry PREVIEW_GIFT_HARNESS_LABEL and are
 * rejected by save/review/evaluation unless a test explicitly enables the labelled harness.
 */


export const PREVIEW_GIFT_ITEMS_VERSION = 2;
export const PREVIEW_GIFT_MAX_ITEMS = 20;
export const PREVIEW_GIFT_SELECTED_PAGE_SIZE = 8;
export const PREVIEW_GIFT_CANDIDATE_PAGE_SIZE = 20;
export const PREVIEW_GIFT_HARNESS_LABEL = "ISOLATED_LABELLED_GIFT_HARNESS";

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
    "tiered gifts: wired through this adapter; pending empty state.",
    "gift-product: unified gift editor uses the shared pending adapter; legacy fixture dropdown no longer used for new authoring.",
    "gift-bundle: historical records preserved read-only; no authoritative gift bundle revision source consumed.",
    "gift-choice: unified choice editor uses the shared pending adapter; legacy choice fixture preserved read-only for old data.",
    "buy-N gift flows: existing preview gift-line semantics preserved; not migrated in this task.",
  ],
} as const;

export const GIFT_BUNDLE_CONTRACT = {
  status: "blocked" as const,
  code: "BLOCKED_GIFT_BUNDLE_CONTRACT",
  missingGates: [
    "No authoritative Bundle module/contracts exist in the backend (no BundleId+revision read API or gift-capable bundle composition source).",
    "Bundle availability per component and complete required composition cannot be read from any authoritative contract.",
    "Preview-only bundle fixtures in preview-model-set-price.ts are not an authorized gift bundle source and are never accepted as gifts.",
  ],
} as const;

export const GIFT_INVENTORY_CONTRACT = {
  status: "blocked" as const,
  code: "BLOCKED_GIFT_INVENTORY_CONTRACT",
  missingGates: [
    "Inventory exposes availability/reservation contracts, but no authoritative gift/bundle composition availability contract that proves a complete required Bundle composition can be fulfilled.",
    "No customer gift-choice reservation contract is integrated in this preview task; reservation is not claimed operational.",
  ],
} as const;

export const UNIFIED_GIFT_CONTRACT = {
  status: "blocked" as const,
  code: "BLOCKED_GIFT_OFFER_CONTRACT",
  offer: GIFT_OFFER_CONTRACT,
  bundle: GIFT_BUNDLE_CONTRACT,
  inventory: GIFT_INVENTORY_CONTRACT,
} as const;

export type PreviewGiftKind = "offer" | "bundle";
export type PreviewGiftAuthorization = "authorized" | "pending" | "unauthorized";
export type PreviewGiftAvailability = "available" | "unavailable" | "unknown";
export type PreviewGiftCapability = "gift-only" | "sale-and-gift";
export type PreviewGiftSource = "offer" | "bundle";

/** Independent per-item supply/valuation/funding provenance references (never prices). */
export type PreviewGiftProvenance = {
  authorizationRef?: string;
  supplyRef?: string;
  valuationRef?: string;
  fundingRef?: string;
  inventoryRef?: string;
  /** Authoritative bundle revision identity reference for bundle items only. */
  bundleRevisionRef?: string;
};

export type PreviewGiftBundleComponent = {
  offerId: string;
  quantity: number;
  availability: PreviewGiftAvailability;
  supplyRef?: string;
};

type PreviewGiftCandidateBase = {
  key: string;
  productTitle: string;
  sellerId: string;
  sellerName: string;
  capability: PreviewGiftCapability;
  authorization: PreviewGiftAuthorization;
  availability: PreviewGiftAvailability;
  provenance?: PreviewGiftProvenance;
  fixtureLabel?: typeof PREVIEW_GIFT_HARNESS_LABEL;
};

export type PreviewGiftOfferCandidate = PreviewGiftCandidateBase & {
  kind: "offer";
  offerId: string;
  variantLabel: string;
  /** Trusted Offer unit precision, when authoritative; absent/null means whole units only. */
  quantityPrecision?: number | null;
  quantityStep?: number | null;
  quantityMetadataPending?: boolean;
  /** Sale price is intentionally absent; gift-only Offers must not require a sale price. */
};

export type PreviewGiftBundleCandidate = PreviewGiftCandidateBase & {
  kind: "bundle";
  bundleId: string;
  bundleRevision: number;
  variantLabel?: string | null;
  components: PreviewGiftBundleComponent[];
  /** Explicit authorized reference Offer chosen by the owner from the bundle's members. */
  referenceOfferId?: string | null;
};

export type PreviewGiftCandidate = PreviewGiftOfferCandidate | PreviewGiftBundleCandidate;

/** Canonical selected row persisted on reward.design.giftItems (no price fields). */
export type PreviewGiftItem = {
  kind: PreviewGiftKind;
  key: string;
  /** Persisted server gift-row identity, preserved verbatim across every round trip when present. */
  rowId?: string | null;
  offerId?: string;
  bundleId?: string;
  bundleRevision?: number;
  /**
   * Explicit owner-chosen authorized reference Offer for a bundle gift row. Preserved verbatim
   * across every round trip so the persisted contract row reference never drifts to a component
   * that the owner did not pick (no component-first derivation).
   */
  referenceOfferId?: string | null;
  /** Authoritative bundle composition snapshot preserved with the selected bundle row. */
  components?: PreviewGiftBundleComponent[];
  productTitle: string;
  variantLabel?: string | null;
  sellerId: string;
  sellerName: string;
  quantity: number;
  quantityPrecision?: number | null;
  quantityStep?: number | null;
  quantityMetadataPending?: boolean;
  capability: PreviewGiftCapability;
  authorization: PreviewGiftAuthorization;
  provenance?: PreviewGiftProvenance;
  fixtureLabel?: typeof PREVIEW_GIFT_HARNESS_LABEL;
};

export function previewGiftOfferKey(offerId: string): string {
  return "offer:" + offerId;
}

export function previewGiftBundleKey(bundleId: string, revision: number): string {
  return "bundle:" + bundleId + "@" + revision;
}

export function previewGiftCandidateKey(
  candidate: Pick<PreviewGiftOfferCandidate, "kind" | "offerId"> | Pick<PreviewGiftBundleCandidate, "kind" | "bundleId" | "bundleRevision">,
): string {
  return candidate.kind === "offer"
    ? previewGiftOfferKey(candidate.offerId)
    : previewGiftBundleKey(candidate.bundleId, candidate.bundleRevision);
}

export function previewGiftItemKey(item: Pick<PreviewGiftItem, "kind" | "offerId" | "bundleId" | "bundleRevision">): string | null {
  if (item.kind === "offer") return typeof item.offerId === "string" && item.offerId ? previewGiftOfferKey(item.offerId) : null;
  if (typeof item.bundleId !== "string" || !item.bundleId || typeof item.bundleRevision !== "number" || !Number.isSafeInteger(item.bundleRevision) || item.bundleRevision < 1) return null;
  return previewGiftBundleKey(item.bundleId, item.bundleRevision);
}

export function previewGiftIsV2(design: { giftVersion?: number } | null | undefined): boolean {
  return design?.giftVersion === PREVIEW_GIFT_ITEMS_VERSION;
}

/** A Bundle is available only when its complete required composition can be fulfilled. */
export function previewBundleGiftAvailability(candidate: Pick<PreviewGiftBundleCandidate, "components">): PreviewGiftAvailability {
  if (!Array.isArray(candidate.components) || candidate.components.length === 0) return "unavailable";
  let unknown = false;
  for (const component of candidate.components) {
    if (!component || typeof component.offerId !== "string" || !component.offerId.trim()) return "unavailable";
    if (typeof component.quantity !== "number" || !Number.isFinite(component.quantity) || component.quantity <= 0) return "unavailable";
    if (component.availability === "unavailable") return "unavailable";
    if (component.availability !== "available") unknown = true;
  }
  return unknown ? "unknown" : "available";
}

export function previewGiftCandidateAvailability(candidate: PreviewGiftCandidate): PreviewGiftAvailability {
  if (candidate.kind === "bundle") {
    const composition = previewBundleGiftAvailability(candidate);
    if (composition !== "available") return composition;
  }
  return candidate.availability;
}

/* ------------------------------------------------------------------ */
/* Candidate structural validation                                      */
/* ------------------------------------------------------------------ */

export type PreviewGiftCandidateIssueCode =
  | "gift-candidate-invalid"
  | "gift-candidate-key-mismatch"
  | "gift-candidate-offer-invalid"
  | "gift-candidate-bundle-invalid"
  | "gift-candidate-seller-missing"
  | "gift-candidate-capability-invalid"
  | "gift-candidate-authorization-invalid";

function nonEmptyText(value: unknown): value is string {
  return typeof value === "string" && value.trim().length > 0;
}

export function previewGiftCandidateIssues(candidate: PreviewGiftCandidate): PreviewGiftCandidateIssueCode[] {
  const issues: PreviewGiftCandidateIssueCode[] = [];
  if (!candidate || typeof candidate !== "object") return ["gift-candidate-invalid"];
  if (candidate.capability !== "gift-only" && candidate.capability !== "sale-and-gift") issues.push("gift-candidate-capability-invalid");
  if (candidate.authorization !== "authorized" && candidate.authorization !== "pending" && candidate.authorization !== "unauthorized") issues.push("gift-candidate-authorization-invalid");
  if (!nonEmptyText(candidate.productTitle) || !nonEmptyText(candidate.sellerId) || !nonEmptyText(candidate.sellerName)) issues.push("gift-candidate-seller-missing");
  if (candidate.fixtureLabel !== undefined && candidate.fixtureLabel !== PREVIEW_GIFT_HARNESS_LABEL) issues.push("gift-candidate-invalid");
  if (candidate.kind === "offer") {
    if (!nonEmptyText(candidate.offerId) || typeof candidate.variantLabel !== "string") issues.push("gift-candidate-offer-invalid");
    else if (candidate.key !== previewGiftOfferKey(candidate.offerId)) issues.push("gift-candidate-key-mismatch");
    if (candidate.quantityPrecision !== undefined && candidate.quantityPrecision !== null) {
      const precision = candidate.quantityPrecision;
      if (!Number.isSafeInteger(precision) || precision < 0 || precision > 6) issues.push("gift-candidate-offer-invalid");
    }
  } else if (candidate.kind === "bundle") {
    if (!nonEmptyText(candidate.bundleId) || !Number.isSafeInteger(candidate.bundleRevision) || candidate.bundleRevision < 1) {
      issues.push("gift-candidate-bundle-invalid");
    } else if (candidate.key !== previewGiftBundleKey(candidate.bundleId, candidate.bundleRevision)) {
      issues.push("gift-candidate-key-mismatch");
    }
    if (!Array.isArray(candidate.components) || candidate.components.length === 0) issues.push("gift-candidate-bundle-invalid");
    else {
      for (const component of candidate.components) {
        if (!component || !nonEmptyText(component.offerId) || typeof component.quantity !== "number" || !Number.isFinite(component.quantity) || component.quantity <= 0) {
          issues.push("gift-candidate-bundle-invalid");
          break;
        }
      }
    }
  } else {
    issues.push("gift-candidate-invalid");
  }
  return issues;
}

export function previewGiftCandidateMatchesSearch(candidate: PreviewGiftCandidate, search: string): boolean {
  const term = search.trim().toLocaleLowerCase();
  if (!term) return true;
  const fields = [
    candidate.productTitle,
    candidate.variantLabel ?? "",
    candidate.sellerName,
    candidate.kind === "offer" ? candidate.offerId : candidate.bundleId + " " + String(candidate.bundleRevision),
  ];
  return fields.some((field) => field.toLocaleLowerCase().includes(term));
}

/* ------------------------------------------------------------------ */
/* Adapter boundary (shared by both gift benefits and tier caller)      */
/* ------------------------------------------------------------------ */

export type PreviewGiftCandidateQuery = {
  source: PreviewGiftSource;
  search: string;
  page: number;
  pageSize: number;
};

export type PreviewGiftPendingCode =
  | "BLOCKED_GIFT_OFFER_CONTRACT"
  | "BLOCKED_GIFT_BUNDLE_CONTRACT"
  | "BLOCKED_GIFT_INVENTORY_CONTRACT";

export type PreviewGiftCandidatePage =
  | { status: "ready"; source: PreviewGiftSource; rows: PreviewGiftCandidate[]; total: number; page: number; pageSize: number; fixtureLabel?: typeof PREVIEW_GIFT_HARNESS_LABEL }
  | { status: "pending"; source: PreviewGiftSource; rows: []; total: 0; code: PreviewGiftPendingCode; blockers: readonly string[]; page: number; pageSize: number };

export type PreviewGiftSelectionAdapter = {
  contractStatus: typeof UNIFIED_GIFT_CONTRACT;
  /** True only for the isolated labelled fixture harness; never true for production authoring. */
  labelledFixture: boolean;
  readPage(query: PreviewGiftCandidateQuery): Promise<PreviewGiftCandidatePage>;
  resolveSelected(keys: readonly string[], options?: { fixtureAllowed?: boolean }): Promise<{ status: "ready"; rows: PreviewGiftItem[] } | { status: "pending" | "unavailable"; rows: []; code: string }>;
  validateSelection(candidates: readonly PreviewGiftCandidate[], options?: { fixtureAllowed?: boolean }): { ok: true } | { ok: false; code: string };
};

/** Pure filter-before-page helper used by the labelled harness adapter and model tests. */
export function previewGiftCandidatePageOf(
  candidates: readonly PreviewGiftCandidate[],
  query: PreviewGiftCandidateQuery,
  fixtureLabel?: typeof PREVIEW_GIFT_HARNESS_LABEL,
): PreviewGiftCandidatePage {
  const pageSize = Number.isSafeInteger(query.pageSize) && query.pageSize >= 1 && query.pageSize <= PREVIEW_GIFT_CANDIDATE_PAGE_SIZE
    ? query.pageSize
    : PREVIEW_GIFT_CANDIDATE_PAGE_SIZE;
  const page = Number.isSafeInteger(query.page) && query.page >= 1 ? query.page : 1;
  const filtered = candidates
    .filter((candidate) => candidate.kind === query.source)
    .filter((candidate) => previewGiftCandidateMatchesSearch(candidate, query.search));
  const start = (page - 1) * pageSize;
  return {
    status: "ready",
    source: query.source,
    rows: filtered.slice(start, start + pageSize),
    total: filtered.length,
    page,
    pageSize,
    ...(fixtureLabel ? { fixtureLabel } : {}),
  };
}

function pendingPage(code: PreviewGiftPendingCode, source: PreviewGiftSource, blockers: readonly string[], query: PreviewGiftCandidateQuery): PreviewGiftCandidatePage {
  const pageSize = Number.isSafeInteger(query.pageSize) && query.pageSize >= 1 && query.pageSize <= PREVIEW_GIFT_CANDIDATE_PAGE_SIZE
    ? query.pageSize
    : PREVIEW_GIFT_CANDIDATE_PAGE_SIZE;
  const page = Number.isSafeInteger(query.page) && query.page >= 1 ? query.page : 1;
  return { status: "pending", source, rows: [], total: 0, code, blockers, page, pageSize };
}

export function previewGiftOfferContractAvailable(): boolean {
  return false;
}

export function previewGiftBundleContractAvailable(): boolean {
  return false;
}

export function previewGiftInventoryContractAvailable(): boolean {
  return false;
}

/** Fail-closed production adapter; ready to swap to an authoritative contract implementation later. */
export function createGiftSelectionAdapter(): PreviewGiftSelectionAdapter {
  return {
    contractStatus: UNIFIED_GIFT_CONTRACT,
    labelledFixture: false,
    readPage: async (query) => {
      if (query.source === "bundle") {
        return pendingPage(
          previewGiftBundleContractAvailable() ? "BLOCKED_GIFT_INVENTORY_CONTRACT" : "BLOCKED_GIFT_BUNDLE_CONTRACT",
          query.source,
          previewGiftBundleContractAvailable() ? GIFT_INVENTORY_CONTRACT.missingGates : GIFT_BUNDLE_CONTRACT.missingGates,
          query,
        );
      }
      return pendingPage(
        previewGiftOfferContractAvailable() ? "BLOCKED_GIFT_INVENTORY_CONTRACT" : "BLOCKED_GIFT_OFFER_CONTRACT",
        query.source,
        previewGiftOfferContractAvailable() ? GIFT_INVENTORY_CONTRACT.missingGates : GIFT_OFFER_CONTRACT.missingGates,
        query,
      );
    },
    resolveSelected: async () => ({ status: "pending", rows: [], code: "BLOCKED_GIFT_OFFER_CONTRACT" }),
    validateSelection: (candidates) => {
      if (candidates.length > PREVIEW_GIFT_MAX_ITEMS) return { ok: false, code: "gift-items-limit" };
      return { ok: false, code: "BLOCKED_GIFT_OFFER_CONTRACT" };
    },
  };
}

/**
 * ISOLATED LABELLED TEST HARNESS ONLY — every returned person carries
 * {@link PREVIEW_GIFT_HARNESS_LABEL}; must never be wired into production save/award paths.
 */
export function createGiftHarnessSelectionAdapter(candidates: readonly PreviewGiftCandidate[]): PreviewGiftSelectionAdapter {
  const labelled: PreviewGiftCandidate[] = candidates.map((candidate): PreviewGiftCandidate => ({ ...candidate, fixtureLabel: PREVIEW_GIFT_HARNESS_LABEL }));
  const acceptFixtures = { fixtureAllowed: true };
  return {
    contractStatus: UNIFIED_GIFT_CONTRACT,
    labelledFixture: true,
    readPage: async (query) => previewGiftCandidatePageOf(labelled, query, PREVIEW_GIFT_HARNESS_LABEL),
    resolveSelected: async (keys, options) => {
      const allowed = options?.fixtureAllowed === true;
      const rows: PreviewGiftItem[] = [];
      for (const key of keys) {
        const candidate = labelled.find((entry) => entry.key === key);
        if (!candidate) return { status: "unavailable", rows: [], code: "gift-candidate-not-found" };
        if (!allowed || candidate.authorization !== "authorized") return { status: "pending", rows: [], code: candidate.authorization === "authorized" ? "gift-fixture-not-allowed" : "gift-item-unauthorized" };
        const item = previewGiftItemFromCandidate(candidate, 1, allowed);
        if (!item) return { status: "unavailable", rows: [], code: "gift-candidate-invalid" };
        rows.push(item);
      }
      return { status: "ready", rows };
    },
    validateSelection: (selection, options) => previewGiftSelectionValidate(selection, options?.fixtureAllowed === true ? acceptFixtures : {}),
  };
}

/* ------------------------------------------------------------------ */
/* Selected item conversion, merge, removal, pagination                */
/* ------------------------------------------------------------------ */

export function previewGiftItemFromCandidate(
  candidate: PreviewGiftCandidate,
  quantity: number,
  fixtureAllowed = false,
): PreviewGiftItem | null {
  if (previewGiftCandidateIssues(candidate).length > 0) return null;
  if (candidate.authorization !== "authorized") return null;
  if (candidate.fixtureLabel && (!fixtureAllowed || candidate.fixtureLabel !== PREVIEW_GIFT_HARNESS_LABEL)) return null;
  const base: PreviewGiftItem = {
    kind: candidate.kind,
    key: candidate.key,
    productTitle: candidate.productTitle,
    variantLabel: candidate.kind === "offer" ? candidate.variantLabel : candidate.variantLabel ?? null,
    sellerId: candidate.sellerId,
    sellerName: candidate.sellerName,
    quantity,
    capability: candidate.capability,
    authorization: candidate.authorization,
    ...(candidate.provenance ? { provenance: { ...candidate.provenance } } : {}),
    ...(candidate.fixtureLabel ? { fixtureLabel: candidate.fixtureLabel } : {}),
  };
  if (candidate.kind === "offer") {
    return {
      ...base,
      offerId: candidate.offerId,
      quantityPrecision: candidate.quantityPrecision ?? null,
      ...(candidate.quantityStep !== undefined ? { quantityStep: candidate.quantityStep } : {}),
      ...(candidate.quantityMetadataPending !== undefined ? { quantityMetadataPending: candidate.quantityMetadataPending } : {}),
    };
  }
  return {
    ...base,
    bundleId: candidate.bundleId,
    bundleRevision: candidate.bundleRevision,
    components: candidate.components.map((component) => ({ ...component })),
    quantityPrecision: null,
    ...(typeof candidate.referenceOfferId === "string" && candidate.referenceOfferId ? { referenceOfferId: candidate.referenceOfferId } : {}),
    provenance: {
      ...(candidate.provenance ?? {}),
      bundleRevisionRef: candidate.provenance?.bundleRevisionRef ?? candidate.bundleId + "@" + String(candidate.bundleRevision),
    },
  };
}

export function previewGiftCandidateFromItem(
  item: PreviewGiftItem,
  availability: PreviewGiftAvailability = "available",
): PreviewGiftCandidate {
  const base = {
    key: item.key,
    productTitle: item.productTitle,
    sellerId: item.sellerId,
    sellerName: item.sellerName,
    capability: item.capability,
    authorization: item.authorization,
    availability,
    ...(item.provenance ? { provenance: { ...item.provenance } } : {}),
    ...(item.fixtureLabel ? { fixtureLabel: item.fixtureLabel } : {}),
  };
  if (item.kind === "offer") {
    return { ...base, kind: "offer", offerId: item.offerId ?? "", variantLabel: item.variantLabel ?? "", quantityPrecision: item.quantityPrecision ?? null, ...(item.quantityStep !== undefined ? { quantityStep: item.quantityStep } : {}), ...(item.quantityMetadataPending !== undefined ? { quantityMetadataPending: item.quantityMetadataPending } : {}) };
  }
  return {
    ...base,
    kind: "bundle",
    bundleId: item.bundleId ?? "",
    bundleRevision: item.bundleRevision ?? 0,
    variantLabel: item.variantLabel ?? null,
    components: (item.components ?? []).map((component) => ({ ...component })),
    ...(typeof item.referenceOfferId === "string" && item.referenceOfferId ? { referenceOfferId: item.referenceOfferId } : {}),
  };
}

export function previewGiftSelectionValidate(
  candidates: readonly PreviewGiftCandidate[],
  options: { fixtureAllowed?: boolean } = {},
): { ok: true } | { ok: false; code: string } {
  if (candidates.length > PREVIEW_GIFT_MAX_ITEMS) return { ok: false, code: "gift-items-limit" };
  const seen = new Set<string>();
  for (const candidate of candidates) {
    const issues = previewGiftCandidateIssues(candidate);
    if (issues.length > 0) return { ok: false, code: issues[0]! };
    if (seen.has(candidate.key)) return { ok: false, code: "gift-duplicate-item" };
    seen.add(candidate.key);
    if (candidate.authorization === "pending") return { ok: false, code: "gift-candidate-pending" };
    if (candidate.authorization !== "authorized") return { ok: false, code: "gift-candidate-unauthorized" };
    if (candidate.fixtureLabel && (!options.fixtureAllowed || candidate.fixtureLabel !== PREVIEW_GIFT_HARNESS_LABEL)) {
      return { ok: false, code: "gift-fixture-not-allowed" };
    }
  }
  return { ok: true };
}

/* Selection merge, pagination, shared validation, repeat semantics and customer choice. */
import { previewRepeatMultiplier } from "./preview-model-tiers.ts";
import {
  PREVIEW_GIFT_HARNESS_LABEL, PREVIEW_GIFT_MAX_ITEMS, PREVIEW_GIFT_SELECTED_PAGE_SIZE,
  previewBundleGiftAvailability, previewGiftCandidateAvailability, previewGiftCandidateIssues,
  previewGiftItemFromCandidate, previewGiftItemKey,
  type PreviewGiftCandidate, type PreviewGiftItem, type PreviewGiftKind, type PreviewGiftProvenance,
} from "./preview-gift-candidates-base.ts";

export * from "./preview-gift-candidates-base.ts";

function nonEmptyText(value: unknown): value is string {
  return typeof value === "string" && value.trim().length > 0;
}

export type PreviewGiftSelectionMode = "all" | "choice";

export type PreviewGiftMergeErrorCode =
  | "gift-items-limit"
  | "gift-duplicate-item"
  | "gift-candidate-invalid"
  | "gift-candidate-unauthorized"
  | "gift-candidate-pending"
  | "gift-fixture-not-allowed"
  | "gift-item-price-forbidden";

export type PreviewGiftMergeResult =
  | { ok: true; items: PreviewGiftItem[]; added: number; retained: number; removed: number }
  | { ok: false; code: PreviewGiftMergeErrorCode; limit?: number; key?: string };

/** Revision identity covers the complete member/quantity multiset, not refreshed availability or labels. */
function bundleCompositionIdentity(item: PreviewGiftItem): string {
  return JSON.stringify((item.components ?? []).map(component =>
    JSON.stringify([component.offerId.toLowerCase(), component.quantity])).sort());
}

/**
 * Confirm from the central modal replaces the committed selection: retained keys keep their
 * existing quantities, new keys default to 1 (choice mode always fixes quantity 1), and >20 is
 * rejected without truncating or discarding the previous selection.
 */
export function previewGiftMergeSelection(
  current: readonly PreviewGiftItem[],
  selected: readonly PreviewGiftCandidate[],
  options: { mode?: PreviewGiftSelectionMode; fixtureAllowed?: boolean } = {},
): PreviewGiftMergeResult {
  const mode = options.mode ?? "all";
  if (selected.length > PREVIEW_GIFT_MAX_ITEMS) return { ok: false, code: "gift-items-limit", limit: PREVIEW_GIFT_MAX_ITEMS };
  const existingByKey = new Map<string, PreviewGiftItem>();
  for (const item of current) {
    if (existingByKey.has(item.key)) return { ok: false, code: "gift-duplicate-item", key: item.key };
    existingByKey.set(item.key, item);
  }
  const seen = new Set<string>();
  const next: PreviewGiftItem[] = [];
  let added = 0;
  for (const candidate of selected) {
    const issues = previewGiftCandidateIssues(candidate);
    if (issues.length > 0) return { ok: false, code: "gift-candidate-invalid", key: candidate.key };
    if (seen.has(candidate.key)) return { ok: false, code: "gift-duplicate-item", key: candidate.key };
    seen.add(candidate.key);
    if (candidate.authorization === "pending") return { ok: false, code: "gift-candidate-pending", key: candidate.key };
    if (candidate.authorization !== "authorized") return { ok: false, code: "gift-candidate-unauthorized", key: candidate.key };
    if (candidate.fixtureLabel && (!options.fixtureAllowed || candidate.fixtureLabel !== PREVIEW_GIFT_HARNESS_LABEL)) {
      return { ok: false, code: "gift-fixture-not-allowed", key: candidate.key };
    }
    const previous = existingByKey.get(candidate.key);
    const quantity = mode === "choice" ? 1 : previous?.quantity ?? 1;
    let item = previewGiftItemFromCandidate(candidate, quantity, options.fixtureAllowed === true);
    if (!item) return { ok: false, code: "gift-candidate-invalid", key: candidate.key };
    if (previous) {
      // The modal refreshes catalog metadata, not the persisted row or the owner's reference choice.
      // A bundle key includes its revision; an actual revision change is a new selection.
      if (previewGiftItemKey(previous) !== candidate.key || previous.sellerId.toLowerCase() !== item.sellerId.toLowerCase())
        return { ok: false, code: "gift-candidate-invalid", key: candidate.key };
      if (item.kind === "bundle" && bundleCompositionIdentity(previous) !== bundleCompositionIdentity(item))
        return { ok: false, code: "gift-candidate-invalid", key: candidate.key };
      const { referenceOfferId: _candidateReference, ...refreshed } = item;
      item = {
        ...refreshed,
        ...(previous.rowId !== undefined ? { rowId: previous.rowId } : {}),
        ...(item.kind === "bundle" && previous.referenceOfferId !== undefined ? { referenceOfferId: previous.referenceOfferId } : {}),
      };
    } else {
      added += 1;
    }
    const reference = item.referenceOfferId;
    if (item.kind === "bundle" && reference
        && !item.components?.some(component => component.offerId.toLowerCase() === reference.toLowerCase()))
      return { ok: false, code: "gift-candidate-invalid", key: candidate.key };
    next.push(item);
  }
  // Preserve committed order for retained rows, then append new rows in modal order.
  const selectedKeys = new Set(next.map((item) => item.key));
  const ordered = [
    ...current.filter((item) => selectedKeys.has(item.key)).map((item) => next.find((entry) => entry.key === item.key)!),
    ...next.filter((item) => !existingByKey.has(item.key)),
  ];
  const retained = ordered.length - added;
  const removed = current.filter((item) => !selectedKeys.has(item.key)).length;
  if (ordered.length > PREVIEW_GIFT_MAX_ITEMS) return { ok: false, code: "gift-items-limit", limit: PREVIEW_GIFT_MAX_ITEMS };
  return { ok: true, items: ordered, added, retained, removed };
}

export function previewGiftRemoveItem(items: readonly PreviewGiftItem[], key: string): PreviewGiftItem[] {
  return items.filter((item) => item.key !== key);
}

export function previewGiftSetQuantity(items: readonly PreviewGiftItem[], key: string, quantity: number): PreviewGiftItem[] {
  return items.map((item) => (item.key === key ? { ...item, quantity } : item));
}

export type PreviewGiftSelectedPage<T extends { key: string }> = {
  rows: T[];
  page: number;
  pageCount: number;
  total: number;
  hasPrev: boolean;
  hasNext: boolean;
  showPager: boolean;
};

export function previewGiftSelectedPageCount(total: number): number {
  if (!Number.isFinite(total) || total <= 0) return 1;
  return Math.max(1, Math.ceil(total / PREVIEW_GIFT_SELECTED_PAGE_SIZE));
}

/** Selected table page size is exactly 8 rows (8/8/4 at 20); clamps after deletes; hidden at <=8. */
export function previewGiftSelectedPageOf<T extends { key: string }>(items: readonly T[], requestedPage: number): PreviewGiftSelectedPage<T> {
  const total = items.length;
  const pageCount = previewGiftSelectedPageCount(total);
  const raw = Number.isFinite(requestedPage) ? Math.floor(requestedPage) : 1;
  const page = Math.min(pageCount, Math.max(1, raw));
  const start = (page - 1) * PREVIEW_GIFT_SELECTED_PAGE_SIZE;
  return {
    rows: items.slice(start, start + PREVIEW_GIFT_SELECTED_PAGE_SIZE),
    page,
    pageCount,
    total,
    hasPrev: page > 1,
    hasNext: page < pageCount,
    showPager: total > PREVIEW_GIFT_SELECTED_PAGE_SIZE,
  };
}

/* ------------------------------------------------------------------ */
/* Shared validation (draft save / review / evaluation)                */
/* ------------------------------------------------------------------ */

export type PreviewGiftIssueCode =
  | "gift-items-empty"
  | "gift-items-limit"
  | "gift-duplicate-item"
  | "gift-item-invalid"
  | "gift-item-key-mismatch"
  | "gift-item-price-forbidden"
  | "gift-item-quantity-invalid"
  | "gift-quantity-metadata-unsupported"
  | "gift-item-unauthorized"
  | "gift-item-pending"
  | "gift-fixture-not-allowed"
  | "gift-choice-quantity-not-one"
  | "gift-choice-repeat-not-allowed"
  | "gift-choice-count-invalid"
  | "gift-invalid-mode"
  | "gift-repeat-step-invalid"
  | "gift-repeat-cap-invalid";

export type PreviewGiftIssue = {
  code: PreviewGiftIssueCode;
  key?: string;
  index?: number;
  limit?: number;
};

const FORBIDDEN_GIFT_PRICE_FIELDS = [
  "giftUnitPriceMinor",
  "unitPriceMinor",
  "salePriceMinor",
  "retailPriceMinor",
  "priceMinor",
  "amountMinor",
  "valuationMinor",
  "giftValuationMinor",
] as const;

export function previewGiftItemHasPriceField(item: unknown): boolean {
  if (!item || typeof item !== "object") return false;
  const record = item as Record<string, unknown>;
  return FORBIDDEN_GIFT_PRICE_FIELDS.some((field) => Object.prototype.hasOwnProperty.call(record, field));
}

function validPrecisionMetadata(precision: number | null | undefined): { ok: true; precision: number } | { ok: false } {
  if (precision === undefined || precision === null) return { ok: true, precision: 0 };
  if (!Number.isSafeInteger(precision) || precision < 0 || precision > 6) return { ok: false };
  return { ok: true, precision };
}

export function previewGiftQuantityIssues(item: Pick<PreviewGiftItem, "quantity" | "quantityPrecision" | "quantityStep" | "quantityMetadataPending" | "kind">): PreviewGiftIssueCode[] {
  const issues: PreviewGiftIssueCode[] = [];
  if (item.kind === "offer" && item.quantityMetadataPending) return ["gift-quantity-metadata-unsupported"];
  const metadata = validPrecisionMetadata(item.kind === "bundle" ? 0 : item.quantityPrecision);
  if (!metadata.ok) return ["gift-quantity-metadata-unsupported"];
  if (typeof item.quantity !== "number" || !Number.isFinite(item.quantity) || item.quantity <= 0) return ["gift-item-quantity-invalid"];
  if (metadata.precision === 0) {
    if (!Number.isSafeInteger(item.quantity) || (item.kind === "offer" && item.quantityStep != null
      && (!Number.isSafeInteger(item.quantityStep) || item.quantityStep <= 0 || item.quantity % item.quantityStep !== 0))) issues.push("gift-item-quantity-invalid");
    return issues;
  }
  const factor = 10 ** metadata.precision;
  const scaled = item.quantity * factor;
  if (!Number.isSafeInteger(Math.round(scaled)) || Math.abs(scaled - Math.round(scaled)) > 1e-9 || Math.round(scaled) < 1) {
    issues.push("gift-item-quantity-invalid");
  }
  if (item.kind === "offer" && item.quantityStep != null) {
    const step = item.quantityStep * factor;
    if (!Number.isSafeInteger(Math.round(step)) || Math.round(step) < 1 || Math.abs(step - Math.round(step)) > 1e-9
      || Math.round(scaled) % Math.round(step) !== 0) return ["gift-item-quantity-invalid"];
  }
  return issues;
}

export function previewGiftItemsIssues(
  items: readonly PreviewGiftItem[] | null | undefined,
  options: { mode?: PreviewGiftSelectionMode; fixtureAllowed?: boolean } = {},
): PreviewGiftIssue[] {
  const mode = options.mode ?? "all";
  if (!Array.isArray(items) || items.length === 0) return [{ code: "gift-items-empty" }];
  if (items.length > PREVIEW_GIFT_MAX_ITEMS) return [{ code: "gift-items-limit", limit: PREVIEW_GIFT_MAX_ITEMS }];
  const issues: PreviewGiftIssue[] = [];
  const seen = new Set<string>();
  items.forEach((rawItem, index) => {
    const item = rawItem as PreviewGiftItem;
    if (!item || typeof item !== "object") {
      issues.push({ code: "gift-item-invalid", index });
      return;
    }
    if (previewGiftItemHasPriceField(item)) issues.push({ code: "gift-item-price-forbidden", index, key: typeof item.key === "string" ? item.key : undefined });
    const kindValid = item.kind === "offer" || item.kind === "bundle";
    const computedKey = kindValid ? previewGiftItemKey(item) : null;
    if (!kindValid || computedKey === null) {
      issues.push({ code: "gift-item-invalid", index, key: typeof item.key === "string" ? item.key : undefined });
      return;
    }
    if (typeof item.key !== "string" || item.key !== computedKey) {
      issues.push({ code: "gift-item-key-mismatch", index, key: item.key });
      return;
    }
    if (item.kind === "offer" && (typeof item.variantLabel !== "string" || item.variantLabel.length === 0)) {
      issues.push({ code: "gift-item-invalid", index, key: item.key });
    }
    if (item.kind === "bundle") {
      if (!Array.isArray(item.components) || item.components.length === 0) {
        issues.push({ code: "gift-item-invalid", index, key: item.key });
      } else if (item.components.some((component) => !component || !nonEmptyText(component.offerId) ||
        typeof component.quantity !== "number" || !Number.isFinite(component.quantity) || component.quantity <= 0 ||
        (component.availability !== "available" && component.availability !== "unavailable" && component.availability !== "unknown"))) {
        issues.push({ code: "gift-item-invalid", index, key: item.key });
      }
    }
    if (item.capability !== "gift-only" && item.capability !== "sale-and-gift") {
      issues.push({ code: "gift-item-invalid", index, key: item.key });
    }
    if (!nonEmptyText(item.productTitle) || !nonEmptyText(item.sellerId) || !nonEmptyText(item.sellerName)) {
      issues.push({ code: "gift-item-invalid", index, key: item.key });
    }
    if (seen.has(item.key)) {
      issues.push({ code: "gift-duplicate-item", index, key: item.key });
      return;
    }
    seen.add(item.key);
    if (item.fixtureLabel !== undefined && (!options.fixtureAllowed || item.fixtureLabel !== PREVIEW_GIFT_HARNESS_LABEL)) {
      issues.push({ code: "gift-fixture-not-allowed", index, key: item.key });
    }
    if (item.authorization === "pending") issues.push({ code: "gift-item-pending", index, key: item.key });
    else if (item.authorization !== "authorized") issues.push({ code: "gift-item-unauthorized", index, key: item.key });
    if (mode === "choice") {
      if (item.quantity !== 1) issues.push({ code: "gift-choice-quantity-not-one", index, key: item.key });
    }
    for (const code of previewGiftQuantityIssues(item)) issues.push({ code, index, key: item.key });
  });
  return issues;
}

export type PreviewGiftRepeatTerms = {
  repeatEnabled?: boolean;
  repeatStep?: number | null;
  repeatCap?: number | null;
};

export type PreviewGiftV2IssuesInput = PreviewGiftRepeatTerms & {
  giftMode: string;
  items: readonly PreviewGiftItem[] | null | undefined;
  chooseCount?: number | null;
  fixtureAllowed?: boolean;
};

/** Shared draft-save / review / evaluation validation for the versioned gift collection. */
export function previewGiftV2Issues(input: PreviewGiftV2IssuesInput): PreviewGiftIssue[] {
  const mode: PreviewGiftSelectionMode | null = input.giftMode === "choice" ? "choice" : input.giftMode === "different" || input.giftMode === "same" ? "all" : null;
  if (mode === null) return [{ code: "gift-invalid-mode" }];
  const issues: PreviewGiftIssue[] = [];
  if (mode === "choice" && input.chooseCount !== undefined && input.chooseCount !== null && input.chooseCount !== 1) {
    issues.push({ code: "gift-choice-count-invalid" });
  }
  issues.push(...previewGiftItemsIssues(input.items, { mode, fixtureAllowed: input.fixtureAllowed === true }));
  issues.push(...previewGiftRepeatTermsIssues(mode, input));
  return issues;
}

export function previewGiftRepeatTermsIssues(mode: PreviewGiftSelectionMode, terms: PreviewGiftRepeatTerms): PreviewGiftIssue[] {
  const issues: PreviewGiftIssue[] = [];
  const enabled = terms.repeatEnabled === true;
  if (mode === "choice") {
    if (enabled) issues.push({ code: "gift-choice-repeat-not-allowed" });
    return issues;
  }
  if (!enabled) return issues;
  const step = terms.repeatStep;
  if (typeof step !== "number" || !Number.isFinite(step) || step <= 0) issues.push({ code: "gift-repeat-step-invalid" });
  const cap = terms.repeatCap;
  if (cap !== undefined && cap !== null) {
    if (!Number.isSafeInteger(cap) || cap < 1) issues.push({ code: "gift-repeat-cap-invalid" });
  }
  return issues;
}

export type PreviewGiftRepeatMultiplierResult =
  | { ok: true; multiplier: number; sets: number; capApplied: boolean }
  | { ok: false; code: "gift-repeat-step-invalid" | "gift-repeat-cap-invalid" | "gift-repeat-quantity-invalid" };

/**
 * Once returns 1 set; repeating multiplies every configured gift row by the same completed
 * eligible interval count, clamped by the optional repeat cap. Unsupported metadata fails closed.
 */
export function previewGiftRepeatMultiplier(input: {
  eligibleQuantity: number;
  repeatEnabled?: boolean;
  repeatStep?: number | null;
  repeatCap?: number | null;
}): PreviewGiftRepeatMultiplierResult {
  if (typeof input.eligibleQuantity !== "number" || !Number.isFinite(input.eligibleQuantity) || input.eligibleQuantity < 0) {
    return { ok: false, code: "gift-repeat-quantity-invalid" };
  }
  if (input.repeatEnabled !== true) return { ok: true, multiplier: 1, sets: 1, capApplied: false };
  const step = input.repeatStep;
  if (typeof step !== "number" || !Number.isFinite(step) || step <= 0) return { ok: false, code: "gift-repeat-step-invalid" };
  const cap = input.repeatCap;
  if (cap !== undefined && cap !== null && (!Number.isSafeInteger(cap) || cap < 1)) return { ok: false, code: "gift-repeat-cap-invalid" };
  const rawSets = Math.floor(input.eligibleQuantity / step + 1e-9);
  const multiplier = previewRepeatMultiplier(step, cap ?? null, input.eligibleQuantity);
  return {
    ok: true,
    multiplier,
    sets: multiplier,
    capApplied: cap !== undefined && cap !== null && rawSets > cap,
  };
}

/* ------------------------------------------------------------------ */
/* Customer choice selection + revalidation (no production reservation) */
/* ------------------------------------------------------------------ */

export type PreviewGiftChoiceRejectionCode =
  | "gift-choice-required"
  | "gift-choice-multiple"
  | "gift-choice-not-allowed"
  | "gift-choice-unavailable"
  | "gift-choice-unauthorized"
  | "gift-choice-stale-revision"
  | "gift-choice-bundle-incomplete"
  | "gift-choice-none-available"
  | "gift-contract-pending"
  | "gift-fixture-not-allowed"
  | "gift-choice-invalid-candidate";

export type PreviewGiftChoiceResult =
  | {
      status: "awarded";
      key: string;
      kind: PreviewGiftKind;
      offerId?: string;
      bundleId?: string;
      bundleRevision?: number;
      awardQuantity: 1;
      completeBundle: boolean;
      item: PreviewGiftItem;
      provenance?: PreviewGiftProvenance;
      fixtureLabel?: typeof PREVIEW_GIFT_HARNESS_LABEL;
      evidence: string[];
    }
  | { status: "rejected"; code: PreviewGiftChoiceRejectionCode; availableKeys: string[]; evidence: string[] };

export type PreviewGiftChoiceOptions = {
  /** True only when an authoritative gift contract is available (tests use explicit harness). */
  contractAvailable?: boolean;
  /** Explicit isolated labelled harness switch; never enabled by production UI. */
  fixtureAllowed?: boolean;
};

function choiceCandidateIsSelectable(candidate: PreviewGiftCandidate): boolean {
  return candidate.authorization === "authorized" && previewGiftCandidateAvailability(candidate) === "available";
}

/** Keys currently eligible and available for customer selection (authorized admin candidates only). */
export function previewCustomerGiftChoiceAvailableKeys(
  authoredItems: readonly PreviewGiftItem[],
  currentCandidates: readonly PreviewGiftCandidate[],
): string[] {
  const allowed = new Set(authoredItems.map((item) => item.key));
  return currentCandidates
    .filter((candidate) => allowed.has(candidate.key) && choiceCandidateIsSelectable(candidate))
    .map((candidate) => candidate.key);
}

/**
 * Revalidates a single customer choice against the current authoritative view. A Bundle is
 * awarded as one complete instance (never components, never partial). No auto-substitution and
 * no production reservation are performed; stale/out-of-stock/unauthorized choices are rejected.
 */
export function previewCustomerGiftChoice(
  authoredItems: readonly PreviewGiftItem[],
  currentCandidates: readonly PreviewGiftCandidate[],
  selectedKeys: readonly string[],
  options: PreviewGiftChoiceOptions = {},
): PreviewGiftChoiceResult {
  const availableKeys = previewCustomerGiftChoiceAvailableKeys(authoredItems, currentCandidates);
  const contractAvailable = options.contractAvailable === true;
  if (!contractAvailable) {
    return { status: "rejected", code: "gift-contract-pending", availableKeys, evidence: ["gift-contract-pending"] };
  }
  const fixtureItems = authoredItems.filter((item) => item.fixtureLabel !== undefined || item.fixtureLabel === PREVIEW_GIFT_HARNESS_LABEL);
  if (fixtureItems.length > 0 && options.fixtureAllowed !== true) {
    return { status: "rejected", code: "gift-fixture-not-allowed", availableKeys, evidence: ["gift-fixture-not-allowed"] };
  }
  if (authoredItems.length === 0) {
    return { status: "rejected", code: "gift-choice-none-available", availableKeys, evidence: ["gift-choice-no-candidates"] };
  }
  if (selectedKeys.length === 0) {
    const code: PreviewGiftChoiceRejectionCode = availableKeys.length === 0 ? "gift-choice-none-available" : "gift-choice-required";
    return { status: "rejected", code, availableKeys, evidence: [code] };
  }
  if (selectedKeys.length > 1) {
    return { status: "rejected", code: "gift-choice-multiple", availableKeys, evidence: ["gift-choice-multiple"] };
  }
  const key = selectedKeys[0]!;
  const authored = authoredItems.find((item) => item.key === key);
  if (!authored) {
    return { status: "rejected", code: "gift-choice-not-allowed", availableKeys, evidence: ["gift-choice-not-in-authored-candidates"] };
  }
  if (authored.fixtureLabel !== undefined && (authored.fixtureLabel !== PREVIEW_GIFT_HARNESS_LABEL || options.fixtureAllowed !== true)) {
    return { status: "rejected", code: "gift-fixture-not-allowed", availableKeys, evidence: ["gift-fixture-not-allowed"] };
  }
  const current = currentCandidates.find((candidate) => candidate.key === key);
  if (!current) {
    if (authored.kind === "bundle" && typeof authored.bundleId === "string") {
      const sameBundle = currentCandidates.find((candidate) => candidate.kind === "bundle" && candidate.bundleId === authored.bundleId);
      if (sameBundle) {
        return { status: "rejected", code: "gift-choice-stale-revision", availableKeys, evidence: ["gift-choice-stale-revision"] };
      }
    }
    return { status: "rejected", code: "gift-choice-unavailable", availableKeys, evidence: ["gift-choice-missing-current-candidate"] };
  }
  const candidateIssues = previewGiftCandidateIssues(current);
  if (candidateIssues.length > 0) {
    return { status: "rejected", code: "gift-choice-invalid-candidate", availableKeys, evidence: candidateIssues.map((code) => "gift-candidate:" + code) };
  }
  if (current.kind !== authored.kind) {
    return { status: "rejected", code: "gift-choice-invalid-candidate", availableKeys, evidence: ["gift-choice-kind-mismatch"] };
  }
  if (current.authorization !== "authorized") {
    return { status: "rejected", code: "gift-choice-unauthorized", availableKeys, evidence: ["gift-choice-unauthorized"] };
  }
  if (current.kind === "bundle") {
    const composition = previewBundleGiftAvailability(current);
    if (composition !== "available") {
      const incomplete = composition === "unavailable" && current.components.some((component) => component.availability === "unavailable" || component.availability !== "available");
      return {
        status: "rejected",
        code: incomplete ? "gift-choice-bundle-incomplete" : "gift-choice-unavailable",
        availableKeys,
        evidence: ["gift-choice-bundle-composition:" + composition],
      };
    }
    if (current.availability !== "available") {
      return { status: "rejected", code: "gift-choice-unavailable", availableKeys, evidence: ["gift-choice-bundle-availability:" + current.availability] };
    }
  } else if (current.availability !== "available") {
    return { status: "rejected", code: "gift-choice-unavailable", availableKeys, evidence: ["gift-choice-availability:" + current.availability] };
  }
  if (!availableKeys.includes(key)) {
    return { status: "rejected", code: "gift-choice-unavailable", availableKeys, evidence: ["gift-choice-not-currently-available"] };
  }
  const fixtureLabel = authored.fixtureLabel ?? current.fixtureLabel;
  if (fixtureLabel !== undefined) {
    if (fixtureLabel !== PREVIEW_GIFT_HARNESS_LABEL || options.fixtureAllowed !== true) {
      return { status: "rejected", code: "gift-fixture-not-allowed", availableKeys, evidence: ["gift-fixture-not-allowed"] };
    }
  }
  const provenance: PreviewGiftProvenance | undefined = authored.provenance
    ? { ...authored.provenance }
    : current.provenance
      ? { ...current.provenance }
      : undefined;
  const awardedItem: PreviewGiftItem = {
    ...authored,
    quantity: 1,
    authorization: "authorized",
    ...(provenance ? { provenance } : {}),
    ...(current.kind === "bundle"
      ? {
          bundleId: current.bundleId,
          bundleRevision: current.bundleRevision,
          provenance: {
            ...(provenance ?? {}),
            bundleRevisionRef: provenance?.bundleRevisionRef ?? current.bundleId + "@" + String(current.bundleRevision),
          },
        }
      : { quantityPrecision: current.quantityPrecision ?? null }),
  };
  const evidence = [
    "gift-choice-awarded:quantity=1",
    current.kind === "bundle" ? "gift-choice-complete-bundle" : "gift-choice-single-offer",
    ...(fixtureLabel ? ["gift-fixture:" + fixtureLabel] : []),
  ];
  return {
    status: "awarded",
    key,
    kind: current.kind,
    ...(current.kind === "offer" ? { offerId: current.offerId } : { bundleId: current.bundleId, bundleRevision: current.bundleRevision }),
    awardQuantity: 1,
    completeBundle: current.kind === "bundle",
    item: awardedItem,
    ...(provenance ? { provenance } : {}),
    ...(fixtureLabel ? { fixtureLabel } : {}),
    evidence,
  };
}

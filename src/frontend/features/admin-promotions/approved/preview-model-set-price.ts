/**
 * S11-A SetPrice preview model — catalog-owned bundle structure and pure unit/bundle
 * special-price arithmetic. Preview only: no persistence and no production engine change.
 */
import { PREVIEW_STORE_CURRENCY } from "./preview-model-base.ts";
import type { PreviewCartLine } from "./preview-model-cart.ts";
import { previewLineTotal } from "./preview-model-cart.ts";
import type { PreviewLineAllocation } from "./preview-model-rewards.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

export type PreviewBundleStructure = "fixed" | "choice";
export type PreviewBundleComponent = { offerId: string; quantity: number; unitPriceMinor: number };
export type PreviewBundleDefinition = {
  id: string;
  version: number;
  labels: Record<string, string>;
  sellerPartyId: string;
  currency: string;
  structure: PreviewBundleStructure;
  /** Catalog-defined required choice count for customer-choice bundles. */
  choiceCount: number | null;
  /** Catalog-owned availability; unavailable bundles are never selectable. */
  available: boolean;
  components: readonly PreviewBundleComponent[];
};

/**
 * Preview-only sample catalog; the real bundle catalog API is not connected in this phase.
 * Kept self-contained so reward evaluation never imports UI fixture modules.
 */
export const PREVIEW_SET_PRICE_BUNDLES: readonly PreviewBundleDefinition[] = [
  {
    id: "bundle-combo-shared-1",
    version: 3,
    labels: { "lang-fa": "بستهٔ مراقبت روزانه", "lang-en": "Daily Care Bundle" },
    sellerPartyId: "seller-1",
    currency: PREVIEW_STORE_CURRENCY,
    structure: "fixed",
    choiceCount: null,
    available: true,
    components: [
      { offerId: "offer-1", quantity: 1, unitPriceMinor: 100_000 },
      { offerId: "offer-3", quantity: 2, unitPriceMinor: 50_000 },
      { offerId: "offer-5", quantity: 1, unitPriceMinor: 80_000 },
    ],
  },
  {
    id: "bundle-basket-1",
    version: 2,
    labels: { "lang-fa": "بستهٔ هدفون و کتاب", "lang-en": "Headphones and book bundle" },
    sellerPartyId: "seller-2",
    currency: PREVIEW_STORE_CURRENCY,
    structure: "fixed",
    choiceCount: null,
    available: true,
    components: [
      { offerId: "offer-2", quantity: 1, unitPriceMinor: 3_200_000 },
      { offerId: "offer-4", quantity: 1, unitPriceMinor: 400_000 },
    ],
  },
  {
    id: "bundle-choice-care-1",
    version: 1,
    labels: { "lang-fa": "بستهٔ انتخابی مراقبت روزانه", "lang-en": "Daily care choice bundle" },
    sellerPartyId: "seller-1",
    currency: PREVIEW_STORE_CURRENCY,
    structure: "choice",
    choiceCount: 2,
    available: true,
    components: [
      { offerId: "offer-1", quantity: 1, unitPriceMinor: 4_900_000 },
      { offerId: "offer-3", quantity: 1, unitPriceMinor: 2_400_000 },
      { offerId: "offer-4", quantity: 1, unitPriceMinor: 400_000 },
      { offerId: "offer-5", quantity: 1, unitPriceMinor: 300_000 },
    ],
  },
];

export function previewBundleDefinition(id: string | undefined, catalog: readonly PreviewBundleDefinition[] = PREVIEW_SET_PRICE_BUNDLES): PreviewBundleDefinition | null {
  return catalog.find((bundle) => bundle.id === id) ?? null;
}

/** Fail closed on incomplete catalog definitions; never invent missing structure or quantities. */
export function previewBundleSupported(bundle: PreviewBundleDefinition | null): bundle is PreviewBundleDefinition {
  if (!bundle || !bundle.available || !bundle.sellerPartyId.trim() || !bundle.currency.trim() || bundle.components.length === 0) return false;
  if (bundle.components.some((item) => !item.offerId.trim() || !Number.isSafeInteger(item.quantity) || item.quantity <= 0 || !Number.isSafeInteger(item.unitPriceMinor) || item.unitPriceMinor < 0)) return false;
  if (new Set(bundle.components.map((item) => item.offerId)).size !== bundle.components.length) return false;
  if (bundle.structure === "fixed") return bundle.choiceCount === null;
  return Number.isSafeInteger(bundle.choiceCount) && (bundle.choiceCount ?? 0) >= 1 && (bundle.choiceCount ?? 0) <= bundle.components.length
    && bundle.components.every((item) => item.quantity === 1);
}

export function previewBundleFixedTotal(bundle: PreviewBundleDefinition): number {
  return bundle.components.reduce((sum, item) => sum + item.quantity * item.unitPriceMinor, 0);
}

/** Allowed customer-choice compositions: pick choiceCount distinct components, one unit each. */
export function previewBundleChoiceRange(bundle: PreviewBundleDefinition): { cheapest: number; dearest: number } | null {
  if (!previewBundleSupported(bundle) || bundle.structure !== "choice" || bundle.choiceCount === null) return null;
  const costs = bundle.components.map((item) => item.quantity * item.unitPriceMinor).sort((a, b) => a - b);
  const count = bundle.choiceCount;
  return {
    cheapest: costs.slice(0, count).reduce((sum, value) => sum + value, 0),
    dearest: costs.slice(-count).reduce((sum, value) => sum + value, 0),
  };
}

/** Applicable per-bundle normal value used for validation and conservative discounting. */
export function previewBundleApplicableNormal(bundle: PreviewBundleDefinition): number | null {
  if (!previewBundleSupported(bundle)) return null;
  if (bundle.structure === "fixed") return previewBundleFixedTotal(bundle);
  return previewBundleChoiceRange(bundle)?.cheapest ?? null;
}

function quantitiesByOffer(lines: readonly PreviewCartLine[], offerIds: ReadonlySet<string>): Map<string, number> {
  const quantities = new Map<string, number>();
  for (const line of lines) if (offerIds.has(line.offerId)) quantities.set(line.offerId, (quantities.get(line.offerId) ?? 0) + line.quantity);
  return quantities;
}

/** Maximum complete bundles without reusing the same purchased units. */
export function previewCompleteBundleCount(bundle: PreviewBundleDefinition, lines: readonly PreviewCartLine[]): number {
  if (!previewBundleSupported(bundle)) return 0;
  const quantities = quantitiesByOffer(lines, new Set(bundle.components.map((item) => item.offerId)));
  if (bundle.structure === "fixed") {
    let complete = Number.POSITIVE_INFINITY;
    for (const item of bundle.components) complete = Math.min(complete, Math.floor((quantities.get(item.offerId) ?? 0) / item.quantity));
    return Number.isFinite(complete) ? complete : 0;
  }
  const counts = bundle.components.map((item) => quantities.get(item.offerId) ?? 0);
  const choiceCount = bundle.choiceCount ?? 0;
  if (choiceCount < 1) return 0;
  const total = counts.reduce((sum, value) => sum + value, 0);
  let best = 0;
  for (let candidate = Math.floor(total / choiceCount); candidate >= 1; candidate -= 1) {
    const usable = counts.reduce((sum, value) => sum + Math.min(value, candidate), 0);
    if (usable >= choiceCount * candidate) { best = candidate; break; }
  }
  return best;
}

/** Per-offer units consumed by complete bundles, used for proportional allocation. */
export function previewConsumedBundleUnits(bundle: PreviewBundleDefinition, lines: readonly PreviewCartLine[], bundles: number): Map<string, number> {
  const consumed = new Map<string, number>();
  if (!previewBundleSupported(bundle) || bundles <= 0) return consumed;
  if (bundle.structure === "fixed") {
    for (const item of bundle.components) consumed.set(item.offerId, item.quantity * bundles);
    return consumed;
  }
  const quantities = quantitiesByOffer(lines, new Set(bundle.components.map((item) => item.offerId)));
  const remaining = new Map(bundle.components.map((item) => [item.offerId, quantities.get(item.offerId) ?? 0]));
  for (let index = 0; index < bundles; index += 1) {
    const picks = [...remaining.entries()].filter(([, value]) => value > 0).sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0])).slice(0, bundle.choiceCount ?? 0);
    for (const [offerId] of picks) {
      remaining.set(offerId, (remaining.get(offerId) ?? 0) - 1);
      consumed.set(offerId, (consumed.get(offerId) ?? 0) + 1);
    }
  }
  return consumed;
}

/**
 * Effective special-priced quantity cap.
 * - Authored cap from Limits wins; empty means unlimited.
 * - Legacy bundle editors defaulted to one-time; that intent is preserved as cap 1.
 * - Legacy explicit repetition keeps its authored cap, otherwise the canonical rule applies.
 */
export function previewSpecialPriceCap(reward: PreviewReward): { cap: number | null; ambiguousLegacy: boolean } {
  const explicit = reward.design?.specialPriceQtyCap;
  if (explicit !== undefined) {
    if (explicit === null) return { cap: null, ambiguousLegacy: false };
    if (Number.isSafeInteger(explicit) && explicit > 0) return { cap: explicit, ambiguousLegacy: false };
    return { cap: 0, ambiguousLegacy: false };
  }
  if (reward.kind === "line-target-price") return { cap: null, ambiguousLegacy: false };
  if (reward.design?.repeatEnabled === true) {
    const legacyCap = reward.design.repeatCap;
    if (legacyCap === undefined || legacyCap === null) return { cap: null, ambiguousLegacy: false };
    if (Number.isSafeInteger(legacyCap) && legacyCap > 0) return { cap: legacyCap, ambiguousLegacy: false };
    return { cap: 0, ambiguousLegacy: true };
  }
  return { cap: 1, ambiguousLegacy: false };
}

export type PreviewSetPriceOutcome = { amountMinor: number; allocations: PreviewLineAllocation[]; evidence: string[] };

const emptyOutcome = (evidence: string[]): PreviewSetPriceOutcome => ({ amountMinor: 0, allocations: [], evidence });

/** Unit special price: each selected offer uses its own configured price and any authored unit cap. */

/** Canonical common-price model: every eligible purchased unit of a member offer receives one price. */
function commonPriceOutcome(reward: PreviewReward, lines: readonly PreviewCartLine[], memberOfferIds: ReadonlySet<string> | null): PreviewSetPriceOutcome {
  if (memberOfferIds === null) return emptyOutcome(["selection-membership-unresolved"]);
  const special = reward.kind === "line-target-price" ? reward.priceMinor : 0;
  if (!Number.isSafeInteger(special) || special <= 0) return emptyOutcome(["setprice-price-invalid"]);
  const explicit = reward.design?.specialPriceQtyCap;
  const cap = explicit === undefined || explicit === null ? null : Number.isSafeInteger(explicit) && explicit > 0 ? explicit : 0;
  if (cap === 0) return emptyOutcome(["setprice-cap-invalid"]);
  let remaining = cap;
  let amountMinor = 0;
  const allocations: PreviewLineAllocation[] = [];
  const evidence: string[] = [];
  for (const line of lines) {
    if (!memberOfferIds.has(line.offerId)) continue;
    let units = line.quantity;
    if (remaining !== null) { units = Math.min(units, remaining); remaining -= units; }
    if (units <= 0) continue;
    const discount = Math.min(previewLineTotal(line), Math.max(0, line.unitPriceMinor - special) * units);
    if (discount <= 0) continue;
    allocations.push({ lineId: line.id, amountMinor: discount });
    amountMinor += discount;
  }
  if (allocations.length === 0) evidence.push("setprice-no-eligible-units");
  return { amountMinor, allocations, evidence };
}

export function previewUnitSpecialPriceOutcome(reward: PreviewReward, lines: readonly PreviewCartLine[], memberOfferIds?: ReadonlySet<string> | null): PreviewSetPriceOutcome {
  if (reward.kind !== "line-target-price") return emptyOutcome(["setprice-kind-mismatch"]);
  if (reward.design?.scopedPriceScopeKey && reward.design.bundlePrices?.length) return emptyOutcome(["bundle-catalog-integration-pending"]);
  if (reward.design?.offerSelection || !(reward.design?.offerPrices?.length)) return commonPriceOutcome(reward, lines, memberOfferIds ?? null);
  const rows = new Map((reward.design?.offerPrices ?? []).map((row) => [row.offerId, row]));
  const selected = new Set(reward.target.kind === "offer" ? reward.target.ids : []);
  const { cap } = previewSpecialPriceCap(reward);
  if (cap === 0) return emptyOutcome(["setprice-cap-invalid"]);
  let remaining = cap;
  let amountMinor = 0;
  const allocations: PreviewLineAllocation[] = [];
  const evidence: string[] = [];
  for (const line of lines) {
    if (!selected.has(line.offerId)) continue;
    const row = rows.get(line.offerId);
    if (!row) { evidence.push("setprice-row-missing"); continue; }
    if (reward.design?.scopedPriceScopeKey && (!memberOfferIds?.has(line.offerId) || row.sellerId !== line.sellerPartyId)) continue;
    const current = reward.design?.scopedPriceScopeKey ? line.unitPriceMinor : row.currentMinor, special = row.priceMinor;
    if (!Number.isSafeInteger(current) || (current ?? 0) <= 0 || !Number.isSafeInteger(special) || special <= 0) { evidence.push("setprice-price-invalid"); continue; }
    if (special > (current ?? 0) || (reward.design?.scopedPriceScopeKey && special === current)) { evidence.push("setprice-price-above-current"); continue; }
    let units = line.quantity;
    if (remaining !== null) { units = Math.min(units, remaining); remaining -= units; }
    if (units <= 0) continue;
    const discount = Math.min(previewLineTotal(line), ((current ?? 0) - special) * units);
    if (discount <= 0) continue;
    allocations.push({ lineId: line.id, amountMinor: discount });
    amountMinor += discount;
  }
  if (allocations.length === 0) evidence.push("setprice-no-eligible-units");
  return { amountMinor, allocations, evidence };
}

/** Bundle special price: complete bundles only, never reusing units, never discounting extras. */
export function previewBundleSpecialPriceOutcome(reward: PreviewReward, lines: readonly PreviewCartLine[], catalog: readonly PreviewBundleDefinition[] = PREVIEW_SET_PRICE_BUNDLES): PreviewSetPriceOutcome {
  if (reward.kind !== "bundle-price") return emptyOutcome(["setprice-kind-mismatch"]);
  const bundle = previewBundleDefinition(reward.design?.bundleId, catalog);
  if (!bundle || !previewBundleSupported(bundle)) return emptyOutcome(["bundle-unsupported"]);
  const normal = previewBundleApplicableNormal(bundle);
  if (normal === null) return emptyOutcome(["bundle-unsupported"]);
  const special = reward.priceMinor;
  if (!Number.isSafeInteger(special) || special <= 0) return emptyOutcome(["bundle-price-invalid"]);
  if (special > normal) return emptyOutcome(["bundle-price-above-normal"]);
  const { cap, ambiguousLegacy } = previewSpecialPriceCap(reward);
  if (cap === 0) return emptyOutcome([ambiguousLegacy ? "bundle-legacy-ambiguous" : "setprice-cap-invalid"]);
  const complete = previewCompleteBundleCount(bundle, lines);
  if (complete === 0) return emptyOutcome(["bundle-incomplete"]);
  const bundles = cap === null ? complete : Math.min(complete, cap);
  const perBundleDiscount = normal - special;
  if (perBundleDiscount <= 0) return emptyOutcome(["bundle-not-cheaper"]);
  const consumed = previewConsumedBundleUnits(bundle, lines, bundles);
  const weights = [...consumed.entries()].map(([offerId, units]) => ({ offerId, value: units * (bundle.components.find((item) => item.offerId === offerId)?.unitPriceMinor ?? 0) }));
  const eligibleSubtotal = weights.reduce((sum, row) => sum + row.value, 0);
  const amountMinor = Math.min(perBundleDiscount * bundles, eligibleSubtotal);
  if (amountMinor <= 0) return emptyOutcome(["bundle-not-cheaper"]);
  const allocations: PreviewLineAllocation[] = [];
  let remainingMinor = amountMinor;
  const ordered = [...weights].sort((a, b) => b.value - a.value);
  for (let index = 0; index < ordered.length; index += 1) {
    const row = ordered[index]!;
    const share = index === ordered.length - 1 ? remainingMinor : Math.round((amountMinor * row.value) / Math.max(1, eligibleSubtotal));
    const safeShare = Math.min(row.value, Math.max(0, share));
    remainingMinor -= safeShare;
    const line = lines.find((item) => item.offerId === row.offerId);
    if (line && safeShare > 0) allocations.push({ lineId: line.id, amountMinor: safeShare });
  }
  const evidence = ["bundle-complete", `bundles:${bundles}`];
  if (cap !== null && complete > cap) evidence.push("cap-applied");
  if (bundle.structure === "choice") evidence.push("bundle-choice-min-composition");
  return { amountMinor, allocations, evidence };
}

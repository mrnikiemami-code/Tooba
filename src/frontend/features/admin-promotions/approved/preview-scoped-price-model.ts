/** Owner UAT-02: a special-price row is an actual Offer or a versioned bundle, never a catalog product alone. */
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { previewBundleDefinition, previewBundleSupported, previewBundleApplicableNormal } from "./preview-model-set-price.ts";

export const PREVIEW_MAX_PRICE_TARGETS = 60;
export type ScopedPriceRow = {
  kind: "offer" | "bundle";
  id: string;
  label: string;
  detail: string;
  variant?: string;
  seller?: string;
  currentMinor: number;
  currency: string;
  sellerId: string;
  version?: number;
};
export type ScopedBundlePrice = { bundleId: string; version: number; label: string; currentMinor: number; priceMinor: number; currency: string; sellerId: string };

export function scopedBundleIds(scope?: PreviewItemScope | null): string[] {
  return scope?.mode === "direct" ? [...new Set(scope.bundleIds ?? [])].sort() : [];
}
export function scopedHasOrdinarySelection(scope?: PreviewItemScope | null): boolean {
  if (!scope || scope.mode === "none") return false;
  if (scope.mode !== "direct") return true;
  const d = scope.direct;
  return d.offers.length + d.products.length + d.variants.length > 0
    || [d.offerSet, d.productSet, d.variantSet, d.serverSelection].some(s => (s?.memberCount ?? 0) > 0);
}
export function scopedPriceTargetCount(scope?: PreviewItemScope | null, state?: ItemScopeResolutionState): number | null {
  if (!scope || scope.mode === "none") return null;
  const bundles = scopedBundleIds(scope).length;
  if (!scopedHasOrdinarySelection(scope)) return bundles;
  if (state?.status !== "ready" || state.result.status !== "valid") return null;
  return state.result.offerCount + bundles;
}
/** A real operational selection cannot be represented by the design-only bundle catalog. */
export function scopedBundlesSupported(scope: PreviewItemScope | null | undefined, allowPreviewBundles: boolean): boolean {
  return allowPreviewBundles || scopedBundleIds(scope).length === 0;
}
export function scopedPriceAvailable(scope?: PreviewItemScope | null, state?: ItemScopeResolutionState, allowPreviewBundles = true): boolean {
  if (!scopedBundlesSupported(scope, allowPreviewBundles)) return false;
  const count = scopedPriceTargetCount(scope, state);
  return count !== null && count >= 1 && count <= PREVIEW_MAX_PRICE_TARGETS;
}
export const scopedPriceKey = (row: Pick<ScopedPriceRow, "kind" | "id">): string => row.kind + ":" + row.id;
export function scopedPriceValid(price: number, current: number): boolean {
  return Number.isSafeInteger(price) && price > 0 && Number.isSafeInteger(current) && price < current;
}
export function scopedBundleRows(scope: PreviewItemScope | null | undefined, currency: string, sellerId?: string | null, allowPreviewBundles = true): ScopedPriceRow[] {
  if (!scopedBundlesSupported(scope, allowPreviewBundles)) throw new Error("operational-bundle-unavailable");
  return scopedBundleIds(scope).map(id => {
    const bundle = previewBundleDefinition(id);
    if (!previewBundleSupported(bundle) || bundle.currency !== currency || (sellerId && bundle.sellerPartyId !== sellerId)) throw new Error("bundle-invalid");
    const currentMinor = previewBundleApplicableNormal(bundle);
    if (currentMinor === null || !Number.isSafeInteger(currentMinor) || currentMinor <= 0) throw new Error("bundle-invalid");
    return { kind: "bundle", id, label: Object.values(bundle.labels)[0] ?? id, detail: "", variant: "", seller: "", currentMinor, currency, sellerId: bundle.sellerPartyId, version: bundle.version };
  });
}
export function scopedRewardPriceMap(reward: PreviewReward): Record<string, number> {
  const result: Record<string, number> = {};
  if (reward.kind === "line-target-price") {
    for (const row of reward.design?.offerPrices ?? []) result["offer:" + row.offerId] = row.priceMinor;
    for (const row of reward.design?.bundlePrices ?? []) result["bundle:" + row.bundleId] = row.priceMinor;
  } else if (reward.kind === "bundle-price" && reward.design?.bundleId) {
    result["bundle:" + reward.design.bundleId] = reward.priceMinor;
  }
  return result;
}
export function scopedPriceDraft(reward: PreviewReward, rows: readonly ScopedPriceRow[], values: Record<string, number>, scopeKey: string): Extract<PreviewReward, { kind: "line-target-price" }> {
  const offers = rows.filter(row => row.kind === "offer").map(row => ({
    offerId: row.id, label: row.label, currentMinor: row.currentMinor, currency: row.currency, sellerId: row.sellerId,
    priceMinor: values[scopedPriceKey(row)] ?? 0,
  }));
  const bundles = rows.filter(row => row.kind === "bundle").map(row => ({
    bundleId: row.id, version: row.version!, label: row.label, currentMinor: row.currentMinor, currency: row.currency, sellerId: row.sellerId,
    priceMinor: values[scopedPriceKey(row)] ?? 0,
  }));
  return { kind: "line-target-price", id: reward.id, funding: reward.funding, priceMinor: 0,
    target: { kind: "offer", ids: offers.map(row => row.offerId) },
    design: { ...reward.design, bundleId: undefined, offerSelection: null, targetMode: "selected",
      offerPrices: offers, bundlePrices: bundles, scopedPriceScopeKey: scopeKey, specialPriceQtyCap: reward.design?.specialPriceQtyCap ?? null },
  };
}
/** Require exact current membership and a strict reduction for every selected price target. */
export function scopedPriceDraftMatches(reward: PreviewReward, rows: readonly ScopedPriceRow[], scopeKey: string): boolean {
  if (reward.kind !== "line-target-price" || reward.design?.scopedPriceScopeKey !== scopeKey || rows.length < 1 || rows.length > PREVIEW_MAX_PRICE_TARGETS) return false;
  const offers = reward.design.offerPrices ?? [], bundles = reward.design.bundlePrices ?? [];
  const saved = new Map<string, { priceMinor: number; currentMinor?: number; currency?: string; sellerId?: string; version?: number }>();
  for (const row of offers) saved.set("offer:" + row.offerId, row);
  for (const row of bundles) saved.set("bundle:" + row.bundleId, row);
  if (saved.size !== rows.length || offers.length + bundles.length !== rows.length) return false;
  return rows.every(row => {
    const value = saved.get(scopedPriceKey(row));
    return value && value.currentMinor === row.currentMinor && value.currency === row.currency && value.sellerId === row.sellerId
      && value.version === row.version && scopedPriceValid(value.priceMinor, row.currentMinor);
  });
}

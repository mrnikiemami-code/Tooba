/** Owner UAT-02: a special-price row is an actual Offer or a versioned bundle, never a catalog product alone. */
import { bundleRevisionKey, type CampaignBundleRevisionKey, parsePaidBundleKeys } from "../api/campaign-bundle-revisions.ts";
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
export type ScopedBundlePrice = { bundleId: string; version: number; targetId?: string; label?: string; currentMinor?: number; priceMinor: number; currency: string; sellerId?: string };

export function scopedBundleIds(scope?: PreviewItemScope | null): string[] {
  return scope?.mode === "direct" ? [...new Set(scope.bundleIds ?? [])].sort() : [];
}
export function scopedBundleKeys(scope?: PreviewItemScope | null): CampaignBundleRevisionKey[] {
  return scope?.mode === "direct" ? [...(scope.bundleRevisions ?? [])].sort((a, b) => bundleRevisionKey(a).localeCompare(bundleRevisionKey(b))) : [];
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
  const paid = scope.bundleRevisions?.length ?? 0;
  const bundles = scopedBundleIds(scope).length + paid;
  if (paid > 0 && (state?.status !== "ready" || state.result.status !== "valid"
      || state.result.bundlePrices?.length !== paid)) return null;
  if (!scopedHasOrdinarySelection(scope)) return bundles;
  if (state?.status !== "ready" || state.result.status !== "valid") return null;
  return state.result.offerCount + bundles;
}
/** Keep real revisions and design-only fixtures strictly separate. */
export function scopedBundlesSupported(scope: PreviewItemScope | null | undefined, allowPreviewBundles: boolean): boolean {
  const paid = scope?.bundleRevisions?.length ?? 0;
  return allowPreviewBundles ? paid === 0 : scopedBundleIds(scope).length === 0
    && (paid === 0 || scope?.mode === "direct" && !!parsePaidBundleKeys(scope.bundleRevisions));
}
export function scopedPriceAvailable(scope?: PreviewItemScope | null, state?: ItemScopeResolutionState, allowPreviewBundles = true): boolean {
  if (!scopedBundlesSupported(scope, allowPreviewBundles)) return false;
  const count = scopedPriceTargetCount(scope, state);
  return count !== null && count >= 1 && count <= PREVIEW_MAX_PRICE_TARGETS;
}
export const scopedPriceKey = (row: Pick<ScopedPriceRow, "kind" | "id" | "version">): string => row.kind + ":" + row.id + (row.kind === "bundle" ? "@" + row.version : "");
/** Exact major-unit wire/input token to the contract's integer minor units. Never round or infer scale. */
export function scopedPriceMinor(token: unknown, decimalPlaces: number | undefined): number | null {
  if (!Number.isInteger(decimalPlaces) || decimalPlaces === undefined || decimalPlaces < 0 || decimalPlaces > 4
      || typeof token !== "string" || !/^\d{1,29}(?:\.\d{1,28})?$/.test(token)) return null;
  const [whole, fraction = ""] = token.split(".");
  if (/[^0]/.test(fraction.slice(decimalPlaces))) return null;
  const digits = (whole + fraction.slice(0, decimalPlaces).padEnd(decimalPlaces, "0")).replace(/^0+(?=\d)/, "");
  const minor = Number(digits);
  return Number.isSafeInteger(minor) && String(minor) === digits ? minor : null;
}
/** Exact display token, even where a floating major-unit number cannot preserve all minor digits. */
export function scopedPriceMajorToken(minor: number, decimalPlaces: number): string {
  if (!Number.isSafeInteger(minor) || minor < 0 || !Number.isInteger(decimalPlaces) || decimalPlaces < 0 || decimalPlaces > 4) return "";
  const digits = String(minor).padStart(decimalPlaces + 1, "0");
  return decimalPlaces === 0 ? digits : digits.slice(0, -decimalPlaces) + "." + digits.slice(-decimalPlaces);
}
/** MoneyInput accepts a major-unit number; refuse a number that cannot round-trip its precise minor units. */
export function scopedPriceInputMajor(minor: number | null, decimalPlaces: number): number | null {
  if (minor === null) return null;
  const token = scopedPriceMajorToken(minor, decimalPlaces);
  const major = Number(token);
  return token && scopedPriceMinor(String(major), decimalPlaces) === minor ? major : null;
}
/** All exact typed bundle rows must belong to this Items scope, not another revision. */
export function scopedBundleMatrixMatches(scope: PreviewItemScope | undefined, reward: PreviewReward): boolean {
  const keys = scopedBundleKeys(scope);
  const rows = reward.design?.bundlePrices ?? [];
  if (!keys.length) return rows.length === 0 || scopedBundleIds(scope).length > 0;
  const expected = new Set(keys.map(bundleRevisionKey));
  return reward.kind === "line-target-price" && reward.design?.scopedPriceMode === "items"
    && keys.length === expected.size && rows.length === expected.size
    && rows.every(row => expected.delete(bundleRevisionKey({ bundleId: row.bundleId, bundleRevision: row.version })));
}
export function scopedPriceRestored(reward: PreviewReward): boolean {
  return reward.kind === "line-target-price" && reward.design?.scopedPriceMode === "items"
    && reward.design.scopedPriceScopeKey === undefined && /^[a-f0-9]{64}$/.test(reward.design.scopedPriceBinding ?? "");
}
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
export function scopedRewardPriceMap(reward: PreviewReward, currency?: string): Record<string, number> {
  const result: Record<string, number> = {};
  if (reward.kind === "line-target-price") {
    for (const row of reward.design?.offerPrices ?? []) if (currency === undefined || row.currency === currency) result["offer:" + row.offerId] = row.priceMinor;
    for (const row of reward.design?.bundlePrices ?? []) if (currency === undefined || row.currency === currency) result[scopedPriceKey({ kind: "bundle", id: row.bundleId, version: row.version })] = row.priceMinor;
  } else if (reward.kind === "bundle-price" && reward.design?.bundleId) {
    if (currency === undefined) result[scopedPriceKey({ kind: "bundle", id: reward.design.bundleId,
      version: reward.design.persistedBundleRevision?.revision ?? previewBundleDefinition(reward.design.bundleId)?.version })] = reward.priceMinor;
  }
  return result;
}
export function scopedPriceDraft(reward: PreviewReward, rows: readonly ScopedPriceRow[], values: Record<string, number>, scopeKey: string): Extract<PreviewReward, { kind: "line-target-price" }> {
  const offers = rows.filter(row => row.kind === "offer").map(row => ({
    offerId: row.id, targetId: reward.design?.offerPrices?.find(prior => prior.offerId === row.id)?.targetId,
    label: row.label, currentMinor: row.currentMinor, currency: row.currency, sellerId: row.sellerId,
    priceMinor: values[scopedPriceKey(row)] ?? 0,
  }));
  const bundles = rows.filter(row => row.kind === "bundle").map(row => ({
    bundleId: row.id, version: row.version!, targetId: reward.design?.bundlePrices?.find(prior => prior.bundleId === row.id && prior.version === row.version)?.targetId,
    label: row.label, currentMinor: row.currentMinor, currency: row.currency, sellerId: row.sellerId,
    priceMinor: values[scopedPriceKey(row)] ?? 0,
  }));
  return { kind: "line-target-price", id: reward.id, funding: reward.funding, priceMinor: 0,
    target: { kind: "offer", ids: offers.map(row => row.offerId) },
    design: { ...reward.design, bundleId: undefined, offerSelection: null, targetMode: "selected",
      offerPrices: offers, bundlePrices: bundles, scopedPriceScopeKey: scopeKey, scopedPriceMode: "items", scopedPriceBinding: undefined,
      specialPriceQtyCap: reward.design?.specialPriceQtyCap ?? null },
  };
}
/** Require exact current membership and a strict reduction for every selected price target. */
export function scopedPriceDraftMatches(reward: PreviewReward, rows: readonly ScopedPriceRow[], scopeKey: string): boolean {
  const restored = scopedPriceRestored(reward);
  if (reward.kind !== "line-target-price" || !reward.design || (!restored && reward.design.scopedPriceScopeKey !== scopeKey) || rows.length < 1 || rows.length > PREVIEW_MAX_PRICE_TARGETS) return false;
  const offers = reward.design.offerPrices ?? [], bundles = reward.design.bundlePrices ?? [];
  const saved = new Map<string, { priceMinor: number; currentMinor?: number; currency?: string; sellerId?: string; version?: number }>();
  for (const row of offers) saved.set("offer:" + row.offerId, row);
  for (const row of bundles) saved.set(scopedPriceKey({ kind: "bundle", id: row.bundleId, version: row.version }), row);
  if (saved.size !== rows.length || offers.length + bundles.length !== rows.length) return false;
  return rows.every(row => {
    const value = saved.get(scopedPriceKey(row));
    return value && (restored && value.currentMinor === undefined || value.currentMinor === row.currentMinor)
      && value.currency === row.currency && (restored && value.sellerId === undefined || value.sellerId === row.sellerId)
      && value.version === row.version && scopedPriceValid(value.priceMinor, row.currentMinor);
  });
}

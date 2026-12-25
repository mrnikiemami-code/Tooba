"use client";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import { itemScopeSpecFor, type ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { PREVIEW_MAX_PRICE_TARGETS, scopedBundleIds, scopedBundleRows, scopedHasOrdinarySelection, scopedPriceAvailable, scopedPriceMinor, type ScopedPriceRow } from "./preview-scoped-price-model.ts";
import { queryItemScopeMatched, resolveItemScope } from "../index.ts";
import { resolvePreviewSelectionScope } from "../index.ts";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";
import type { PromotionPartnerLane } from "./partner-runtime-context.tsx";

/** Stable, commercial scope key; display names and the price input are not part of request identity. */
export function scopedPriceScopeKey(scope: PreviewItemScope | undefined, currency: string, sellerId?: string | null): string {
  return JSON.stringify({ scope: itemScopeSpecFor(scope), bundles: scopedBundleIds(scope), currency, sellerId: sellerId ?? null });
}
export async function readScopedPriceRows(scope: PreviewItemScope | undefined, currency: string, locale: string, sellerId?: string | null, options: { allowPreviewBundles?: boolean; decimalPlaces?: number; state?: ItemScopeResolutionState; signal?: AbortSignal; request?: PromotionReferenceRequest | null; lane?: PromotionPartnerLane } = {}): Promise<ScopedPriceRow[]> {
  if (options.request === null || (options.lane === "seller" && !options.request) || !scope || !currency) throw new Error("scope-unavailable");
  // Missing opt-in is operational-safe: reject a mixed or bundle-only selection before any fixture read.
  const bundles = scopedBundleRows(scope, currency, sellerId, options.allowPreviewBundles === true);
  if (options.allowPreviewBundles !== true && scopedPriceMinor("0", options.decimalPlaces) === null) throw new Error("currency-scale-unavailable");
  if (!scopedHasOrdinarySelection(scope)) {
    if (bundles.length < 1 || bundles.length > PREVIEW_MAX_PRICE_TARGETS) throw new Error("scope-limit");
    return bundles;
  }
  const authority = await resolvePreviewSelectionScope(sellerId ?? null, options.lane ?? "admin");
  if (!authority || options.signal?.aborted) throw new Error("scope-unavailable");
  const spec = itemScopeSpecFor(scope);
  const request = options.request;
  const result = options.state?.status === "ready" ? options.state.result : await resolveItemScope(authority, { scope: spec, currency, locale }, { signal: options.signal, request });
  if (!scopedPriceAvailable(scope, { status: "ready", result }, options.allowPreviewBundles === true)) throw new Error("scope-limit");
  if (result.offerCount === 0) return bundles;
  const pages = await Promise.all(Array.from({ length: Math.ceil(result.offerCount / 20) }, (_, i) =>
    queryItemScopeMatched(authority, { scope: spec, currency, locale, page: i + 1 }, { signal: options.signal, request })));
  if (pages.some(p => p.status !== "valid" || p.totalCount !== result.offerCount || p.fingerprint !== result.fingerprint)) throw new Error("scope-changed");
  const matched = pages.flatMap(p => p.rows);
  if (matched.length !== result.offerCount || new Set(matched.map(row => row.offerId)).size !== matched.length
      || matched.some(row => !row.offerId || !row.productTitle || !row.sellerId || row.currency !== currency)) throw new Error("scope-changed");
  return [...matched.map((row): ScopedPriceRow => {
    const currentMinor = row.amountExact !== undefined ? scopedPriceMinor(row.amountExact, options.decimalPlaces)
      : options.allowPreviewBundles === true && Number.isSafeInteger(row.amount) ? row.amount : null;
    if (currentMinor === null || currentMinor <= 0) throw new Error("scope-price-unavailable");
    const seller = row.sellerName !== row.sellerId ? row.sellerName : "";
    return {
      kind: "offer", id: row.offerId, label: row.productTitle, detail: [row.variantLabel, seller, row.sellerSku].filter(Boolean).join(" · "),
      variant: row.variantLabel ?? "", seller: seller || row.sellerSku || "",
      currentMinor, currency: row.currency, sellerId: row.sellerId,
    };
  }), ...bundles];
}

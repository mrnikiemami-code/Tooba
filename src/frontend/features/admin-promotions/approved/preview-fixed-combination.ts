/**
 * OWNER-UAT-03 U04: repeating fixed-amount discount authored as a complete product combination.
 *
 * New authoring is strict: the repeat option exists only for a known valid Items scope of 1..50 distinct
 * eligible catalog products from the authorized resolver; quantities are keyed by stable product id.
 * Historical aggregate repeat settings stay distinguishable and are never silently converted.
 */
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import type { SelectorNode } from "./preview-owner-conditions.ts";

export const PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS = 50;
export const PREVIEW_FIXED_COMBINATION_PAGE_SIZE = 8;
export type PreviewFixedMode = "once" | "per-unit" | "combination";
export type PreviewCombinationRow = { combinationItemId?: string; productId: string; productName: string; quantity: number | null };
export type PreviewCombinationProduct = { productId: string; productName: string };

export type PreviewFixedCombinationAvailability =
  | { status: "available"; products: PreviewCombinationProduct[]; fingerprint: string }
  | { status: "hidden"; reason: "scope" | "ambiguous" | "unknown" | "zero" | "too-many" | "products-mismatch"; productCount?: number; pending?: boolean };

function selectorUsesVariant(node: SelectorNode): boolean {
  if (node.kind === "leaf") return node.field === "variant";
  return node.children.some(selectorUsesVariant);
}

/** Variant-specific or bundle-mixed scopes make product-level composition ambiguous: fail closed. */
export function previewCombinationScopeAmbiguous(scope?: PreviewItemScope | null): boolean {
  if (!scope || scope.mode === "none") return false;
  if ((scope.bundleIds?.length ?? 0) > 0) return true;
  if (scope.mode === "direct") return scope.direct.variants.length > 0 || (scope.direct.variantSet?.memberCount ?? 0) > 0;
  if (scope.mode === "dynamic") return selectorUsesVariant(scope.dynamic);
  return false;
}

export function previewFixedCombinationAvailability(
  scope?: PreviewItemScope | null,
  state?: ItemScopeResolutionState,
): PreviewFixedCombinationAvailability {
  if (!scope || scope.mode === "none") return { status: "hidden", reason: "scope" };
  if (previewCombinationScopeAmbiguous(scope)) return { status: "hidden", reason: "ambiguous" };
  if (!state || state.status !== "ready" || state.result.status !== "valid") return { status: "hidden", reason: "unknown", pending: state?.status === "loading" };
  const count = state.result.productCount;
  if (count === 0) return { status: "hidden", reason: "zero" };
  if (count > PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS) return { status: "hidden", reason: "too-many", productCount: count };
  const products = state.result.products;
  if (products.length !== count) return { status: "hidden", reason: "products-mismatch" };
  const ids = new Set(products.map((row) => row.productId));
  if (ids.size !== count || products.some((row) => !row.productId || !row.name.trim())) return { status: "hidden", reason: "products-mismatch" };
  return {
    status: "available",
    products: products.map((row) => ({ productId: row.productId, productName: row.name })),
    fingerprint: state.result.fingerprint,
  };
}

export function previewFixedMode(mode: string | undefined, amountBasis: string | undefined): PreviewFixedMode {
  if (mode === "once" || mode === "per-unit" || mode === "combination") return mode;
  return amountBasis === "per-unit" ? "per-unit" : "once";
}

/** Legacy aggregate repeat settings authored before UAT-03: distinguishable, never translated implicitly. */
export function previewFixedLegacyAggregate(design: { fixedMode?: string; repeatEnabled?: boolean; repeatStep?: number | null } | undefined): boolean {
  return design !== undefined && design.fixedMode === undefined && design.repeatEnabled === true;
}

/** One row per distinct product, preserving unchanged quantities by stable product id; stale rows dropped. */
export function previewSyncCombinationRows(
  existing: readonly PreviewCombinationRow[] | undefined,
  products: readonly PreviewCombinationProduct[],
): PreviewCombinationRow[] {
  const byProduct = new Map((existing ?? []).map((row) => [row.productId, row]));
  return products.map((product) => {
    const old = byProduct.get(product.productId);
    return { ...old, productId: product.productId, productName: product.productName, quantity: old?.quantity ?? null };
  });
}

export function previewCombinationRowsMatch(rows: readonly PreviewCombinationRow[] | undefined, products: readonly PreviewCombinationProduct[]): boolean {
  if (!rows || rows.length !== products.length) return false;
  const ids = new Set(products.map((row) => row.productId));
  const seen = new Set<string>();
  return rows.every((row) => ids.has(row.productId) && !seen.has(row.productId) && (seen.add(row.productId), true));
}

export function previewCombinationQuantityValid(quantity: unknown): quantity is number {
  return typeof quantity === "number" && Number.isSafeInteger(quantity) && quantity >= 1;
}

/** Every current product has exactly one positive integer required quantity; stale/missing rows fail closed. */
export function previewCombinationRowsValid(rows: readonly PreviewCombinationRow[] | undefined, products: readonly PreviewCombinationProduct[]): boolean {
  if (!rows || rows.length < 1 || rows.length > PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS) return false;
  if (!previewCombinationRowsMatch(rows, products)) return false;
  return rows.every((row) => previewCombinationQuantityValid(row.quantity));
}

/**
 * Complete-composition repetitions: min_i floor(purchased_i / required_i). Any missing product or
 * incomplete configuration yields zero repetitions — never a partial or aggregate count.
 */
export function previewFixedCombinationRepetitions(
  rows: readonly PreviewCombinationRow[] | undefined,
  purchasedByProduct: ReadonlyMap<string, number>,
): number {
  if (!rows || rows.length === 0) return 0;
  const seen = new Set<string>();
  let repetitions = Number.POSITIVE_INFINITY;
  for (const row of rows) {
    if (!row || !row.productId || seen.has(row.productId)) return 0;
    seen.add(row.productId);
    if (!previewCombinationQuantityValid(row.quantity)) return 0;
    const purchased = purchasedByProduct.get(row.productId) ?? 0;
    const count = Number.isFinite(purchased) && purchased > 0 ? Math.floor(purchased / row.quantity) : 0;
    if (count < repetitions) repetitions = count;
    if (repetitions <= 0) return 0;
  }
  return Number.isFinite(repetitions) ? repetitions : 0;
}

/** Attack-safe purchased quantity aggregation across eligible cart lines by stable product id. */
export function previewPurchasedUnitsByProduct(
  lines: readonly { offerId: string; quantity: number }[],
  productIdOfOffer: (offerId: string) => string,
): Map<string, number> {
  const result = new Map<string, number>();
  for (const line of lines) {
    if (!Number.isFinite(line.quantity) || line.quantity <= 0) continue;
    const productId = productIdOfOffer(line.offerId);
    if (!productId) continue;
    result.set(productId, (result.get(productId) ?? 0) + line.quantity);
  }
  return result;
}

/**
 * S11-A ITEM-SCOPE-UAT-01 / U09 — per-product qualifying purchase quantity condition synchronization.
 * Rows are keyed by stable product identity from the committed server item-scope resolution (1..40).
 */
import type { PreviewConditionNode, PreviewPredicate } from "./preview-model-conditions.ts";
import type { OwnerCondition, OwnerProductQuantity } from "./preview-owner-conditions.ts";
import { OWNER_PRODUCT_QUANTITY_LIMIT, OWNER_PRODUCT_QUANTITY_MAX_VALUE } from "./preview-owner-conditions.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";

export type PreviewQuantityConditionIssue =
  | "quantity-scope-blocked"
  | "quantity-scope-pending"
  | "quantity-legacy-repair"
  | "quantity-rows-invalid"
  | "quantity-rows-out-of-sync"
  | "quantity-values-missing";

export type QuantityProductOption = { productId: string; name: string };

function providerIsLegacyAggregate(owner: OwnerCondition): boolean {
  return owner.usesItemScope === true || owner.refs.length > 0;
}

function resolvedProducts(state: ItemScopeResolutionState | null | undefined): QuantityProductOption[] | null {
  if (!state || state.status !== "ready") return null;
  const { result } = state;
  if (result.status !== "valid") return null;
  if (result.productCount < 1 || result.productCount > OWNER_PRODUCT_QUANTITY_LIMIT) return null;
  if (result.products.length !== result.productCount || result.products.some(row => !row.productId)
    || new Set(result.products.map(row => row.productId)).size !== result.productCount) return null;
  return result.products.map(row => ({ productId: row.productId, name: row.name }));
}

/** Exact match, independent of product ordering and display label. */
export function previewQuantityRowsMatchScope(rows: readonly OwnerProductQuantity[],
  state: ItemScopeResolutionState | null | undefined): boolean {
  const products = resolvedProducts(state);
  return products !== null && rows.length === products.length
    && new Set(rows.map(row => row.productId)).size === rows.length
    && rows.every(row => products.some(product => product.productId === row.productId));
}

/** U09 gate: show/add the quantity condition only for a known committed 1..40 distinct product scope. */
export function previewQuantityConditionAvailable(state: ItemScopeResolutionState | null | undefined): boolean {
  return resolvedProducts(state) !== null;
}

export function previewQuantityRowsForProducts(
  products: readonly QuantityProductOption[],
  existing?: readonly OwnerProductQuantity[] | null,
): OwnerProductQuantity[] {
  const byId = new Map((existing ?? []).filter(row => row && row.productId).map(row => [row.productId, row]));
  return products.slice(0, OWNER_PRODUCT_QUANTITY_LIMIT).map(product => {
    const prior = byId.get(product.productId);
    return { productId: product.productId, productName: product.name, quantity: prior ? prior.quantity : null };
  });
}

function mapPredicates(node: PreviewConditionNode, fn: (predicate: PreviewPredicate) => PreviewPredicate): PreviewConditionNode {
  if (node.kind === "group") {
    return { ...node, children: node.children.map(child => mapPredicates(child, fn)) };
  }
  return fn(node);
}

/** Synchronizes per-product rows with the committed Items scope, preserving entered quantities for unchanged products. */
export function previewSyncConditionQuantities(
  condition: PreviewConditionNode,
  state: ItemScopeResolutionState | null | undefined,
): { condition: PreviewConditionNode; changed: boolean } {
  const products = resolvedProducts(state);
  if (!products) return { condition, changed: false };
  let changed = false;
  const next = mapPredicates(condition, predicate => {
    const owner = predicate.ownerCondition;
    if (!owner || owner.type !== "qualifyingQuantity") return predicate;
    if (!Array.isArray(owner.productQuantities) && (owner.usesItemScope || owner.refs.length > 0)) return predicate;
    if (!Array.isArray(owner.productQuantities) && providerIsLegacyAggregate(owner)) return predicate;
    // Scope changes cannot silently discard an entered minimum. Keep the existing values
    // for explicit repair; labels can still refresh automatically for an unchanged identity set.
    if (Array.isArray(owner.productQuantities) && owner.productQuantities.some(row => row.quantity !== null)
      && !previewQuantityRowsMatchScope(owner.productQuantities, state)) return predicate;
    const rows = previewQuantityRowsForProducts(products, Array.isArray(owner.productQuantities) ? owner.productQuantities : null);
    if (Array.isArray(owner.productQuantities) && JSON.stringify(rows) === JSON.stringify(owner.productQuantities)) return predicate;
    changed = true;
    return { ...predicate, ownerCondition: { ...owner, productQuantities: rows } };
  });
  return { condition: next, changed };
}

/** Explicit repair for previously saved aggregate/legacy quantity conditions (never silent). */
export function previewRepairQuantityCondition(
  condition: PreviewConditionNode,
  predicateId: string,
  state: ItemScopeResolutionState | null | undefined,
): { condition: PreviewConditionNode; changed: boolean } {
  const products = resolvedProducts(state);
  if (!products) return { condition, changed: false };
  let changed = false;
  const next = mapPredicates(condition, predicate => {
    if (predicate.id !== predicateId) return predicate;
    const owner = predicate.ownerCondition;
    if (!owner || owner.type !== "qualifyingQuantity") return predicate;
    changed = true;
    return {
      ...predicate,
      ownerCondition: {
        ...owner,
        operator: "gte",
        from: "",
        to: "",
        usesItemScope: false,
        refs: [],
        productQuantities: previewQuantityRowsForProducts(products, owner.productQuantities),
      },
    };
  });
  return { condition: next, changed };
}

export function previewFindQuantityCondition(condition: PreviewConditionNode, predicateId: string): OwnerCondition | null {
  if (condition.kind === "group") {
    for (const child of condition.children) {
      const found = previewFindQuantityCondition(child, predicateId);
      if (found) return found;
    }
    return null;
  }
  return condition.id === predicateId && condition.ownerCondition?.type === "qualifyingQuantity"
    ? condition.ownerCondition
    : null;
}

export function previewQuantityConditionExecutable(
  condition: PreviewConditionNode,
  state: ItemScopeResolutionState | null | undefined,
): boolean {
  return previewQuantityConditionIssues(condition, state).length === 0;
}

export function previewQuantityConditionIssues(
  condition: PreviewConditionNode,
  state: ItemScopeResolutionState | null | undefined,
): PreviewQuantityConditionIssue[] {
  const issues: PreviewQuantityConditionIssue[] = [];
  const products = resolvedProducts(state);
  const visit = (node: PreviewConditionNode) => {
    if (node.kind === "group") { node.children.forEach(visit); return; }
    const owner = node.ownerCondition;
    if (!owner || owner.type !== "qualifyingQuantity") return;
    if (!products) {
      issues.push(state?.status === "loading" ? "quantity-scope-pending" : "quantity-scope-blocked");
      return;
    }
    if (owner.operator !== "gte") { issues.push("quantity-legacy-repair"); return; }
    if (!Array.isArray(owner.productQuantities)) {
      issues.push(owner.usesItemScope || owner.refs.length > 0 ? "quantity-legacy-repair" : "quantity-values-missing");
      return;
    }
    const rows = owner.productQuantities;
    if (rows.length < 1 || rows.length > OWNER_PRODUCT_QUANTITY_LIMIT || new Set(rows.map(row => row.productId)).size !== rows.length) {
      issues.push("quantity-rows-invalid");
      return;
    }
    const expected = new Set(products.map(product => product.productId));
    if (rows.length !== expected.size || rows.some(row => !expected.has(row.productId))) {
      issues.push("quantity-rows-out-of-sync");
      return;
    }
    if (rows.some(row => typeof row.quantity !== "number" || !Number.isSafeInteger(row.quantity) || row.quantity < 1 || row.quantity > OWNER_PRODUCT_QUANTITY_MAX_VALUE)) {
      issues.push("quantity-values-missing");
    }
  };
  visit(condition);
  return [...new Set(issues)];
}

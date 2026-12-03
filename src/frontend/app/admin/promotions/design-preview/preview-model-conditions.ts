/**
 * TOOBA-PROMOTION-P0 — درخت شرط نوع‌دار، سقف‌ها و اعتبارسنجی انتشار-محور.
 */

/* ————————————————————— درخت شرط نوع‌دار ————————————————————— */

import { ownerConditionValid, ownerSelectorStats, type OwnerCondition } from "./preview-owner-conditions.ts";

export type PreviewFactFamily = "target" | "context" | "party" | "history" | "money" | "logistics" | "payment" | "time" | "trigger";
export type PreviewFactField =
  | "offerId"
  | "variantId"
  | "categoryId"
  | "brandId"
  | "sellerPartyId"
  | "market"
  | "salesChannel"
  | "currency"
  | "customerSegment"
  | "membershipTier"
  | "organizationPartyId"
  | "firstPurchase"
  | "lifetimeOrderCount"
  | "lifetimeSpend"
  | "cartSubtotal"
  | "itemCount"
  | "quantity"
  | "shippingMethod"
  | "paymentMethod"
  | "couponCode"
  | "dayOfWeek";

export type PreviewFactFieldType = "set" | "number" | "boolean" | "enum";

export type PreviewFactFieldMeta = {
  id: PreviewFactField;
  family: PreviewFactFamily;
  valueType: PreviewFactFieldType;
  /** واحد نمایش مقدار عددی؛ فقط برای کمک به ویرایشگر. */
  unit: "money" | "count" | null;
};

export const PREVIEW_FACT_FIELDS: readonly PreviewFactFieldMeta[] = [
  { id: "offerId", family: "target", valueType: "set", unit: null },
  { id: "variantId", family: "target", valueType: "set", unit: null },
  { id: "categoryId", family: "target", valueType: "set", unit: null },
  { id: "brandId", family: "target", valueType: "set", unit: null },
  { id: "sellerPartyId", family: "target", valueType: "set", unit: null },
  { id: "market", family: "context", valueType: "enum", unit: null },
  { id: "salesChannel", family: "context", valueType: "enum", unit: null },
  { id: "currency", family: "context", valueType: "enum", unit: null },
  { id: "customerSegment", family: "party", valueType: "enum", unit: null },
  { id: "membershipTier", family: "party", valueType: "enum", unit: null },
  { id: "organizationPartyId", family: "party", valueType: "set", unit: null },
  { id: "firstPurchase", family: "history", valueType: "boolean", unit: null },
  { id: "lifetimeOrderCount", family: "history", valueType: "number", unit: "count" },
  { id: "lifetimeSpend", family: "history", valueType: "number", unit: "money" },
  { id: "cartSubtotal", family: "money", valueType: "number", unit: "money" },
  { id: "itemCount", family: "money", valueType: "number", unit: "count" },
  { id: "quantity", family: "money", valueType: "number", unit: "count" },
  { id: "shippingMethod", family: "logistics", valueType: "enum", unit: null },
  { id: "paymentMethod", family: "payment", valueType: "enum", unit: null },
  { id: "couponCode", family: "trigger", valueType: "set", unit: null },
  { id: "dayOfWeek", family: "time", valueType: "enum", unit: null },
];

export function previewFieldMeta(field: PreviewFactField): PreviewFactFieldMeta {
  return PREVIEW_FACT_FIELDS.find((meta) => meta.id === field) ?? PREVIEW_FACT_FIELDS[0]!;
}

export type PreviewPredicateOperator = "in" | "notIn" | "gte" | "lte" | "between" | "eq" | "notEq" | "isTrue" | "isFalse";

export function previewOperatorsFor(field: PreviewFactField): readonly PreviewPredicateOperator[] {
  const type = previewFieldMeta(field).valueType;
  if (type === "set") return ["in", "notIn"];
  if (type === "number") return ["gte", "lte", "between"];
  if (type === "boolean") return ["isTrue", "isFalse"];
  return ["eq", "notEq"];
}

export type PreviewPredicateValue =
  | { kind: "set"; values: string[] }
  | { kind: "number"; from: number | null; to: number | null }
  | { kind: "boolean"; value: boolean }
  | { kind: "enum"; value: string };

/** دامنهٔ ارزیابی برگ؛ بدون اعلام صریح منتشرشدنی نیست. */
export type PreviewEvalScope = "cart" | "line" | "lineAny" | "lineAll" | "shippingGroup" | "giftSet";

export type PreviewPredicate = {
  kind: "predicate";
  id: string;
  field: PreviewFactField;
  operator: PreviewPredicateOperator;
  value: PreviewPredicateValue;
  /** پیش‌فرض cart؛ برای شرط‌های سطری باید صریح باشد. */
  scope?: PreviewEvalScope;
  /** New owner-approved UI authoring, deliberately not interpreted by the legacy simulator. */
  ownerCondition?: OwnerCondition;
};

export type PreviewConditionOperator = "all" | "any" | "not";

export type PreviewConditionGroup = {
  kind: "group";
  id: string;
  operator: PreviewConditionOperator;
  children: PreviewConditionNode[];
};

export type PreviewConditionNode = PreviewConditionGroup | PreviewPredicate;

/** سقف‌های kernel: عمق ≤ ۸ و تعداد گره ≤ ۲۵۶. */
export const PREVIEW_TREE_MAX_DEPTH = 8;
export const PREVIEW_TREE_MAX_NODES = 256;

export function previewDefaultValue(field: PreviewFactField): PreviewPredicateValue {
  const type = previewFieldMeta(field).valueType;
  if (type === "set") return { kind: "set", values: [] };
  if (type === "number") return { kind: "number", from: null, to: null };
  if (type === "boolean") return { kind: "boolean", value: true };
  return { kind: "enum", value: "" };
}

export function previewNewPredicate(field: PreviewFactField, id: string): PreviewPredicate {
  const operators = previewOperatorsFor(field);
  return { kind: "predicate", id, field, operator: operators[0]!, value: previewDefaultValue(field) };
}

export function previewNewGroup(id: string, operator: PreviewConditionOperator = "all", children: PreviewConditionNode[] = []): PreviewConditionGroup {
  return { kind: "group", id, operator, children };
}

/** شناسهٔ گره بعدی، قطعی و مستقل از شمارندهٔ جهانی. */
export function previewNextNodeId(root: PreviewConditionNode, prefix = "n"): string {
  const ids = new Set<string>();
  previewWalk(root, (node) => ids.add(node.id));
  let index = ids.size + 1;
  while (ids.has(`${prefix}-${index}`)) index += 1;
  return `${prefix}-${index}`;
}

export function previewWalk(node: PreviewConditionNode, visit: (node: PreviewConditionNode, depth: number) => void, depth = 1): void {
  visit(node, depth);
  if (node.kind === "group") {
    for (const child of node.children) previewWalk(child, visit, depth + 1);
  }
}

export function previewFindNode(root: PreviewConditionNode, id: string): PreviewConditionNode | null {
  let found: PreviewConditionNode | null = null;
  previewWalk(root, (node) => {
    if (node.id === id) found = node;
  });
  return found;
}

export function previewAddChild(root: PreviewConditionNode, parentId: string, child: PreviewConditionNode): PreviewConditionNode {
  if (root.kind !== "group") return root;
  if (root.id === parentId) return { ...root, children: [...root.children, child] };
  return { ...root, children: root.children.map((node) => previewAddChild(node, parentId, child)) };
}

/** حذف گره؛ ریشه هرگز حذف نمی‌شود. */
export function previewRemoveNode(root: PreviewConditionNode, id: string): PreviewConditionNode {
  if (root.kind !== "group" || root.id === id) return root;
  return {
    ...root,
    children: root.children
      .filter((child) => child.id !== id)
      .map((child) => previewRemoveNode(child, id)),
  };
}

export function previewReplaceNode(root: PreviewConditionNode, id: string, next: PreviewConditionNode): PreviewConditionNode {
  if (root.id === id) return next;
  if (root.kind !== "group") return root;
  return { ...root, children: root.children.map((child) => previewReplaceNode(child, id, next)) };
}

/**
 * «تودرتو کردن»: گره را داخل یک گروه تازه با عملگر دلخواه می‌گذارد (nest).
 * اگر گره ریشه باشد، همان گروه تازه ریشه می‌شود و گره فرزندش.
 */
export function previewWrapNode(root: PreviewConditionNode, id: string, operator: PreviewConditionOperator, groupId: string): PreviewConditionNode {
  const target = previewFindNode(root, id);
  if (!target) return root;
  const wrapped = previewNewGroup(groupId, operator, [target]);
  return previewReplaceNode(root, id, wrapped);
}

/** برداشتن یک سطح گروه: فرزندان جای گروه می‌نشینند (unwrap). */
export function previewUnwrapNode(root: PreviewConditionNode, id: string): PreviewConditionNode {
  const target = previewFindNode(root, id);
  if (!target || target.kind !== "group" || target.id === root.id) return root;
  if (root.kind !== "group") return root;
  const children: PreviewConditionNode[] = [];
  for (const child of root.children) {
    if (child.id === id && child.kind === "group") children.push(...child.children);
    else children.push(previewUnwrapNode(child, id));
  }
  return { ...root, children };
}

export type PreviewTreeStats = {
  depth: number;
  nodeCount: number;
  groupCount: number;
  predicateCount: number;
  emptyGroupIds: string[];
  notArityIds: string[];
};

export function previewTreeStats(root: PreviewConditionNode): PreviewTreeStats {
  const stats: PreviewTreeStats = { depth: 0, nodeCount: 0, groupCount: 0, predicateCount: 0, emptyGroupIds: [], notArityIds: [] };
  previewWalk(root, (node, depth) => {
    stats.depth = Math.max(stats.depth, depth);
    stats.nodeCount += 1;
    if (node.kind === "group") {
      stats.groupCount += 1;
      if (node.children.length === 0) stats.emptyGroupIds.push(node.id);
      if (node.operator === "not" && node.children.length !== 1) stats.notArityIds.push(node.id);
    } else {
      stats.predicateCount += 1;
      const value = node.ownerCondition;
      if (value?.mode === "dynamic" && (value.type === "offer" || value.type === "variant")) {
        const nested = ownerSelectorStats(value.selector);
        stats.nodeCount += nested.count;
        stats.depth = Math.max(stats.depth, depth + nested.depth);
      }
    }
  });
  return stats;
}

export type PreviewTreeIssueCode =
  | "empty-group"
  | "not-arity"
  | "depth-exceeded"
  | "node-limit"
  | "missing-value"
  | "invalid-range";

export type PreviewTreeIssue = { nodeId: string; code: PreviewTreeIssueCode };

function previewPredicateIssue(predicate: PreviewPredicate): PreviewTreeIssueCode | null {
  if (predicate.ownerCondition) return ownerConditionValid(predicate.ownerCondition) ? null : "missing-value";
  const type = previewFieldMeta(predicate.field).valueType;
  if (predicate.value.kind !== type || !previewOperatorsFor(predicate.field).includes(predicate.operator)) return "missing-value";
  if (type === "set" && predicate.value.kind === "set" && predicate.value.values.filter((value) => value.trim()).length === 0) {
    return "missing-value";
  }
  if (type === "number" && predicate.value.kind === "number") {
    const { from, to } = predicate.value;
    if (from === null && to === null) return "missing-value";
    if ([from, to].some(value => value !== null && (!Number.isFinite(value) || value < 0))) return "invalid-range";
    if (predicate.operator === "between" && (from === null || to === null)) return "missing-value";
    if (predicate.operator === "between" && from !== null && to !== null && from > to) return "invalid-range";
    if (predicate.operator === "gte" && from === null) return "missing-value";
    if (predicate.operator === "lte" && to === null) return "missing-value";
  }
  if (type === "enum" && predicate.value.kind === "enum" && predicate.value.value.trim() === "") return "missing-value";
  return null;
}

/** اعتبارسنجی انتشار-محور: خالی‌بودن گروه، arity در Not، عمق و سقف گره. */
export function previewTreeIssues(root: PreviewConditionNode, singleStore = false): PreviewTreeIssue[] {
  const issues: PreviewTreeIssue[] = [];
  const stats = previewTreeStats(root);
  if (stats.depth > PREVIEW_TREE_MAX_DEPTH) issues.push({ nodeId: root.id, code: "depth-exceeded" });
  if (stats.nodeCount > PREVIEW_TREE_MAX_NODES) issues.push({ nodeId: root.id, code: "node-limit" });
  for (const id of stats.emptyGroupIds) issues.push({ nodeId: id, code: "empty-group" });
  for (const id of stats.notArityIds) issues.push({ nodeId: id, code: "not-arity" });
  previewWalk(root, (node) => {
    if (node.kind !== "predicate") return;
    const code = singleStore && node.ownerCondition?.scope === "seller" ? "missing-value" : previewPredicateIssue(node);
    if (code) issues.push({ nodeId: node.id, code });
  });
  return issues;
}

export function previewTreeIsValid(root: PreviewConditionNode): boolean {
  return previewTreeIssues(root).length === 0;
}

/**
 * Maps the approved preview condition tree to the server-owned condition tree contract and back.
 * Unsupported preview-only shapes return explicit blocking issue codes; nothing is silently dropped.
 */
import type {
  CampaignConditionNode,
  CampaignConditionReplacementNode,
  CampaignReferenceSetOperands,
  CampaignScalarOperands,
} from "../api/campaign-condition-api.ts";
import type { PreviewConditionGroup, PreviewConditionNode, PreviewPredicate } from "../approved/preview-model-conditions.ts";
import type { OwnerCondition, OwnerConditionType, OwnerOperator, OwnerRef } from "../approved/preview-owner-conditions.ts";
import { isGuid } from "./preview-ids.ts";
import { normalizeGuid, isIntIn } from "./preview-contract-core.ts";
import { OWNER_PRODUCT_QUANTITY_LIMIT, OWNER_PRODUCT_QUANTITY_MAX_VALUE } from "../approved/preview-owner-conditions.ts";

export type ConditionMappingIssue = { code: string; nodeId?: string };

export type PreviewConditionMapping =
  | { ok: true; root: CampaignConditionReplacementNode; nodeCount: number; depth: number }
  | { ok: false; issues: ConditionMappingIssue[] };

const EMPTY_INPUT = {
  groupOperator: null,
  targetFact: null,
  comparisonOperator: null,
  includeDescendants: false,
  scalar: null,
  referenceSet: null,
  qualifyingQuantity: null,
} as const;

const conditionBlock = (): CampaignConditionReplacementNode => ({ ...EMPTY_INPUT });

const refOf = (id: string): OwnerRef => ({ id, label: id, source: "reference" });

const ownerTypeByField: Partial<Record<PreviewPredicate["field"], OwnerConditionType>> = {
  offerId: "offer",
  variantId: "variant",
  categoryId: "category",
  brandId: "brand",
  sellerPartyId: "seller",
  market: "market",
  currency: "currency",
  shippingMethod: "shipping",
  paymentMethod: "payment",
  dayOfWeek: "weekday",
  lifetimeOrderCount: "historyCount",
  lifetimeSpend: "historyAmount",
  cartSubtotal: "cartAmount",
  itemCount: "cartLines",
  quantity: "cartQuantity",
};

const unsupportedFields = new Set<string>(["customerSegment", "membershipTier", "couponCode", "salesChannel", "organizationPartyId"]);

function ownerConditionOf(predicate: PreviewPredicate): { condition: OwnerCondition } | { issue: string } {
  if (predicate.ownerCondition) return { condition: predicate.ownerCondition };
  if (unsupportedFields.has(predicate.field)) return { issue: "condition.unsupported-fact" };
  if (predicate.field === "firstPurchase") {
    if (predicate.operator === "isFalse") return { issue: "condition.first-purchase-negation-unsupported" };
    if (predicate.value.kind !== "boolean") return { issue: "condition.invalid-value" };
    return {
      condition: {
        type: "firstPurchase", operator: "eq", refs: [], mode: "direct",
        selector: { id: "selector-root", kind: "group", operator: "all", children: [] }, includeDescendants: false,
        scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
        from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "",
      },
    };
  }
  const type = ownerTypeByField[predicate.field];
  if (!type) return { issue: "condition.unsupported-fact" };
  if (predicate.value.kind === "set") {
    const operator: OwnerOperator = predicate.operator === "notIn" ? "none"
      : type === "offer" || type === "variant" || type === "category" || type === "brand" || type === "seller"
        ? (predicate.operator === "in" ? (type === "offer" ? "any" : "any") : "none")
        : predicate.operator === "in" ? "any" : "none";
    return {
      condition: {
        type, operator, refs: predicate.value.values.map(refOf), mode: "direct",
        selector: { id: "selector-root", kind: "group", operator: "all", children: [] }, includeDescendants: false,
        scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
        from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "",
      },
    };
  }
  if (predicate.value.kind === "number") {
    const operator: OwnerOperator = predicate.operator === "gte" ? "gte" : predicate.operator === "lte" ? "lte" : "between";
    return {
      condition: {
        type, operator, refs: [], mode: "direct",
        selector: { id: "selector-root", kind: "group", operator: "all", children: [] }, includeDescendants: false,
        scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
        from: predicate.value.from == null ? "" : String(predicate.value.from),
        to: predicate.value.to == null ? "" : String(predicate.value.to),
        currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "",
      },
    };
  }
  if (predicate.value.kind === "enum") {
    return {
      condition: {
        type, operator: predicate.operator === "notEq" ? "none" : "any", refs: [refOf(predicate.value.value)], mode: "direct",
        selector: { id: "selector-root", kind: "group", operator: "all", children: [] }, includeDescendants: false,
        scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
        from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "",
      },
    };
  }
  return { issue: "condition.unsupported-fact" };
}

const numericDecimal = /^\d+(?:\.\d{1,4})?$/;
const numericWhole = /^\d+$/;
const MAX_SCALAR_VALUE = 999999999999999.9999;

function numeric(value: string, whole: boolean): number | null {
  if (!(whole ? numericWhole : numericDecimal).test(value)) return null;
  const [intPart, frac = ""] = value.split(".");
  if (intPart.replace(/^0+(?=\d)/, "").length > 15) return null;
  if (frac.replace(/0+$/, "").length > 4) return null;
  const parsed = Number(value);
  if (!Number.isFinite(parsed) || parsed > MAX_SCALAR_VALUE) return null;
  if (whole) return Number.isSafeInteger(parsed) ? parsed : null;
  return Math.abs(parsed * 10000 - Math.round(parsed * 10000)) <= 1e-6 ? parsed : null;
}

const ownerNumericOperator: Partial<Record<OwnerOperator, string>> = {
  eq: "eq", ne: "neq", gt: "gt", gte: "gte", lt: "lt", lte: "lte", between: "between",
};

function historyFields(condition: OwnerCondition, fact: "history_order_count" | "history_purchase_amount", base: CampaignScalarOperands): CampaignScalarOperands | null {
  if (condition.history === "all") return { ...base, historyWindow: "all" };
  if (condition.history === "days") {
    const days = numeric(condition.days, true);
    if (days === null || days < 1 || !Number.isSafeInteger(days)) return null;
    return { ...base, historyWindow: "days", windowDays: days };
  }
  if (condition.history === "dates") {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(condition.dateFrom) || !/^\d{4}-\d{2}-\d{2}$/.test(condition.dateTo)
        || condition.dateFrom > condition.dateTo) return null;
    return { ...base, historyWindow: "dates", dateFrom: condition.dateFrom, dateTo: condition.dateTo };
  }
  return null;
}

function ownerRefs(condition: OwnerCondition, single: boolean): string[] | null {
  const refs = condition.refs;
  if (refs.length < 1 || refs.length > 200 || (single && refs.length !== 1)) return null;
  const ids: string[] = [];
  for (const ref of refs) {
    if (!ref || ref.source !== "reference") return null;
    const id = ref.id.trim();
    if (!id || !ref.label.trim()) return null;
    ids.push(id);
  }
  return new Set(ids).size === ids.length ? ids : null;
}

function selectionOperator(operator: OwnerOperator): string | null {
  if (operator === "eq") return "eq";
  if (operator === "ne") return "neq";
  if (operator === "any") return "in";
  if (operator === "none") return "not_in";
  return null;
}

type LeafResult = { node: CampaignConditionReplacementNode } | { issue: string; nodeId: string };

function mapDirectTarget(fact: string, operator: string | null, includeDescendants: boolean, ids: string[] | null, offer: boolean): LeafResult & { nodeId?: string } {
  if (!operator || !ids) return { issue: "condition.invalid-target", nodeId: "" };
  if (ids.length === 0) return { issue: "condition.target-requires-references", nodeId: "" };
  if (!ids.every(isGuid)) return { issue: "condition.reference-not-authoritative-guid", nodeId: "" };
  if ((operator === "eq" || operator === "neq") && ids.length > 1) return { issue: "condition.invalid-target", nodeId: "" };
  if (operator === "all_of" && !offer) return { issue: "condition.invalid-target", nodeId: "" };
  if (operator === "all_of" && ids.length < 2) return { issue: "condition.invalid-target", nodeId: "" };
  return {
    node: {
      ...conditionBlock(),
      targetFact: fact,
      comparisonOperator: operator,
      includeDescendants,
      directReferenceIds: ids,
    },
  };
}

function mapOwnerCondition(nodeId: string, condition: OwnerCondition): LeafResult {
  if (condition.type === "qualifyingQuantity") {
    if (!Array.isArray(condition.productQuantities)) return { issue: "condition.qualifying-quantity-unsupported", nodeId };
    if (condition.operator !== "gte" || condition.itemKind !== "product" || condition.mode !== "direct"
      || condition.usesItemScope || condition.refs.length !== 0 || condition.from !== "" || condition.to !== ""
      || condition.includeDescendants || condition.scope !== "store" || condition.seller !== null || condition.currency !== null
      || condition.productQuantities.length < 1 || condition.productQuantities.length > OWNER_PRODUCT_QUANTITY_LIMIT)
      return { issue: "condition.qualifying-quantity-invalid", nodeId };
    const rows: { productId: string; requiredQuantity: number }[] = [];
    const seen = new Set<string>();
    for (const row of condition.productQuantities) {
      const productId = normalizeGuid(row?.productId);
      if (!productId || seen.has(productId) || !isIntIn(row.quantity, 1, OWNER_PRODUCT_QUANTITY_MAX_VALUE))
        return { issue: "condition.qualifying-quantity-invalid", nodeId };
      seen.add(productId);
      rows.push({ productId, requiredQuantity: row.quantity });
    }
    return { node: { ...conditionBlock(), productQuantities: { rows } } };
  }
  const offer = condition.type === "offer";
  const scopeSeller = (): { sellerId: string | null } | { issue: string } => {
    if (condition.scope !== "seller") return { sellerId: null };
    const seller = condition.seller;
    if (!seller || seller.source !== "reference" || !isGuid(seller.id)) return { issue: "condition.seller-reference-required" };
    return { sellerId: seller.id.toLowerCase() };
  };

  if (condition.type === "offer" || condition.type === "variant" || condition.type === "brand" || condition.type === "category" || condition.type === "seller") {
    if (condition.mode === "dynamic") return { issue: "condition.dynamic-selector-unsupported", nodeId };
    const single = condition.operator === "eq" || condition.operator === "ne";
    const ids = ownerRefs(condition, single);
    const operator = offer
      ? (condition.operator === "any" ? "in" : condition.operator === "all" ? "all_of" : condition.operator === "none" ? "not_in" : null)
      : selectionOperator(condition.operator);
    const fact = condition.type === "offer" ? "offer_id" : condition.type === "variant" ? "variant_id"
      : condition.type === "brand" ? "brand_id" : condition.type === "category" ? "category_id" : "seller_party_id";
    const mapped = mapDirectTarget(fact, operator, condition.type === "category" && condition.includeDescendants, ids, offer);
    return "node" in mapped ? mapped : { issue: mapped.issue, nodeId };
  }

  if (condition.type === "market" || condition.type === "currency" || condition.type === "shipping" || condition.type === "payment" || condition.type === "weekday") {
    const single = condition.operator === "eq" || condition.operator === "ne";
    const ids = ownerRefs(condition, single);
    const operator = selectionOperator(condition.operator);
    if (!ids || !operator) return { issue: "condition.invalid-reference-set", nodeId };
    const scope = condition.type === "shipping" ? scopeSeller() : { sellerId: null };
    if ("issue" in scope) return { issue: scope.issue, nodeId };
    let operands: CampaignReferenceSetOperands;
    if (condition.type === "payment") {
      if (!ids.every(isGuid)) return { issue: "condition.reference-not-authoritative-guid", nodeId };
      operands = { fact: "payment_method", operator, paymentMethodIds: ids.map(id => id.toLowerCase()) };
    } else {
      const codes = condition.type === "currency"
        ? ids.map(id => id.toUpperCase())
        : condition.type === "weekday"
          ? ids.map(id => id.toLowerCase())
          : ids;
      const maxCodeLength = condition.type === "market" ? 16 : 32;
      if (codes.some(code => !code || code.length > maxCodeLength || code.trim() !== code)) return { issue: "condition.invalid-reference-code", nodeId };
      if (new Set(codes).size !== codes.length) return { issue: "condition.invalid-reference-code", nodeId };
      if (condition.type === "currency" && codes.some(code => !/^[A-Z]{3}$/.test(code))) return { issue: "condition.invalid-reference-code", nodeId };
      if (condition.type === "weekday" && codes.some(code => !["sat", "sun", "mon", "tue", "wed", "thu", "fri"].includes(code))) return { issue: "condition.invalid-reference-code", nodeId };
      operands = { fact: condition.type === "market" ? "market" : condition.type === "currency" ? "currency" : condition.type === "shipping" ? "shipping_method" : "weekday", operator, codes };
    }
    if (scope.sellerId !== null) operands = { ...operands, sellerId: scope.sellerId };
    return { node: { ...conditionBlock(), referenceSet: operands } };
  }

  if (condition.type === "clock") {
    const time = /^([01]\d|2[0-3]):[0-5]\d$/;
    if (!time.test(condition.startTime) || !time.test(condition.endTime)) return { issue: "condition.invalid-clock", nodeId };
    return {
      node: {
        ...conditionBlock(),
        scalar: { fact: "clock_range", operator: "between", sellerId: null, value: null, upperValue: null, currency: null, unit: null, historyWindow: null, windowDays: null, dateFrom: null, dateTo: null, timeFrom: condition.startTime, timeTo: condition.endTime },
      },
    };
  }
  if (condition.type === "firstPurchase") {
    const scope = scopeSeller();
    if ("issue" in scope) return { issue: scope.issue, nodeId };
    return { node: { ...conditionBlock(), scalar: { fact: "first_purchase", operator: "exists", sellerId: scope.sellerId, value: null, upperValue: null, currency: null, unit: null, historyWindow: null, windowDays: null, dateFrom: null, dateTo: null, timeFrom: null, timeTo: null } } };
  }

  const whole = condition.type === "historyCount" || condition.type === "cartLines";
  const operator = ownerNumericOperator[condition.operator];
  if (!operator) return { issue: "condition.invalid-numeric-operator", nodeId };
  const value = numeric(condition.from, whole);
  const upper = condition.operator === "between" ? numeric(condition.to, whole) : null;
  if (value === null || (condition.operator === "between" && (upper === null || upper < value))) return { issue: "condition.invalid-number", nodeId };
  const scope = condition.scope === "seller" ? scopeSeller() : { sellerId: null };
  if ("issue" in scope) return { issue: scope.issue, nodeId };
  const baseScalar = (fact: string): CampaignScalarOperands => ({
    fact, operator, sellerId: scope.sellerId, value, upperValue: upper, currency: null, unit: null,
    historyWindow: null, windowDays: null, dateFrom: null, dateTo: null, timeFrom: null, timeTo: null,
  });
  if (condition.type === "historyCount" || condition.type === "historyAmount") {
    if (condition.type === "historyAmount") {
      if (!condition.currency || condition.currency.source !== "reference" || !/^[A-Za-z]{3}$/.test(condition.currency.id)) return { issue: "condition.currency-required", nodeId };
    }
    const scalar = historyFields(condition, condition.type === "historyCount" ? "history_order_count" : "history_purchase_amount", baseScalar(condition.type === "historyCount" ? "history_order_count" : "history_purchase_amount"));
    if (!scalar) return { issue: "condition.invalid-history-window", nodeId };
    return { node: { ...conditionBlock(), scalar: { ...scalar, currency: condition.type === "historyAmount" ? condition.currency!.id.toUpperCase() : null } } };
  }
  if (condition.type === "cartAmount") {
    if (!condition.currency || condition.currency.source !== "reference" || !/^[A-Za-z]{3}$/.test(condition.currency.id)) return { issue: "condition.currency-required", nodeId };
    return { node: { ...conditionBlock(), scalar: { ...baseScalar("cart_amount"), currency: condition.currency.id.toUpperCase() } } };
  }
  if (condition.type === "cartLines") return { node: { ...conditionBlock(), scalar: baseScalar("cart_line_count") } };
  if (condition.type === "cartQuantity") return { node: { ...conditionBlock(), scalar: baseScalar("cart_quantity") } };
  if (condition.type === "cartWeight") return { node: { ...conditionBlock(), scalar: { ...baseScalar("cart_weight"), unit: condition.weightUnit === "g" ? "g" : "kg" } } };
  return { issue: "condition.unsupported-fact", nodeId };
}

function mapPredicate(predicate: PreviewPredicate): LeafResult {
  if (predicate.scope && predicate.scope !== "cart") return { issue: "condition.line-scope-unsupported", nodeId: predicate.id };
  const owner = ownerConditionOf(predicate);
  if ("issue" in owner) return { issue: owner.issue, nodeId: predicate.id };
  return mapOwnerCondition(predicate.id, owner.condition);
}

class ConditionMapper {
  readonly issues: ConditionMappingIssue[] = [];
  count = 0;
  maxDepth = 0;

  block(code: string, nodeId?: string) {
    this.issues.push({ code, ...(nodeId ? { nodeId } : {}) });
  }

  node(input: PreviewConditionNode, depth: number): CampaignConditionReplacementNode | null {
    if (depth > 8) { this.block("condition.depth-exceeded", input.id); return null; }
    this.count += 1;
    if (this.count > 256) { this.block("condition.node-limit-exceeded", input.id); return null; }
    this.maxDepth = Math.max(this.maxDepth, depth);
    if (input.kind === "group") {
      if (input.operator !== "all" && input.operator !== "any" && input.operator !== "not") { this.block("condition.unsupported-group-operator", input.id); return null; }
      if (input.operator === "not" && input.children.length > 1) { this.block("condition.not-requires-single-child", input.id); return null; }
      const children: CampaignConditionReplacementNode[] = [];
      for (const child of input.children) {
        const mapped = this.node(child, depth + 1);
        if (mapped) children.push(mapped);
      }
      return { ...conditionBlock(), groupOperator: input.operator, children };
    }
    const mapped = mapPredicate(input);
    if ("issue" in mapped) { this.block(mapped.issue, mapped.nodeId || input.id); return null; }
    return mapped.node;
  }
}

/** Forward mapping: approved preview tree to server replacement tree. */
export function mapPreviewConditionTree(tree: PreviewConditionNode): PreviewConditionMapping {
  if (tree.kind !== "group") return { ok: false, issues: [{ code: "condition.root-must-be-group", nodeId: tree.id }] };
  const mapper = new ConditionMapper();
  const root = mapper.node(tree, 1);
  if (!root || mapper.issues.length > 0) return { ok: false, issues: mapper.issues.map(issue => ({ ...issue })) };
  if (mapper.count > 256) return { ok: false, issues: [{ code: "condition.node-limit-exceeded" }] };
  return { ok: true, root, nodeCount: mapper.count, depth: mapper.maxDepth };
}

/* ————————————————————— reverse mapping ————————————————————— */

const reverseTargetByFact: Record<string, OwnerConditionType> = {
  offer_id: "offer", variant_id: "variant", brand_id: "brand", category_id: "category", seller_party_id: "seller",
};

const reverseReferenceByFact: Record<string, OwnerConditionType> = {
  market: "market", currency: "currency", shipping_method: "shipping", payment_method: "payment", weekday: "weekday",
};

const reverseScalarByFact: Record<string, OwnerConditionType> = {
  clock_range: "clock", first_purchase: "firstPurchase", history_order_count: "historyCount",
  history_purchase_amount: "historyAmount", cart_amount: "cartAmount", cart_line_count: "cartLines",
  cart_quantity: "cartQuantity", cart_weight: "cartWeight",
};

function reverseOwnerOperator(operator: string, fromOffer = false): OwnerOperator | null {
  if (fromOffer) {
    if (operator === "in") return "any";
    if (operator === "not_in") return "none";
    if (operator === "all_of") return "all";
    return null;
  }
  if (operator === "eq") return "eq";
  if (operator === "neq") return "ne";
  if (operator === "in") return "any";
  if (operator === "not_in") return "none";
  return null;
}

function reverseNumericOperator(operator: string): OwnerOperator | null {
  if (operator === "neq") return "ne";
  if (operator === "eq" || operator === "gt" || operator === "gte" || operator === "lt" || operator === "lte" || operator === "between") return operator;
  return null;
}

// OwnerCondition is authoritative; legacy predicate fields are only a compatibility view.
function legacyNumericOperator(operator: OwnerOperator): PreviewPredicate["operator"] {
  if (operator === "eq") return "eq";
  if (operator === "ne") return "notEq";
  if (operator === "between") return "between";
  return operator === "lt" || operator === "lte" ? "lte" : "gte";
}

function minuteValue(value: string | null | undefined): string | null {
  if (value == null) return null;
  return /^([01]\d|2[0-3]):[0-5]\d(?::00(?:\.0+)?)?$/.test(value) ? value.slice(0, 5) : null;
}

const scalarKeys = ["fact", "operator", "sellerId", "value", "upperValue", "currency", "unit",
  "historyWindow", "windowDays", "dateFrom", "dateTo", "timeFrom", "timeTo"] as const satisfies readonly (keyof CampaignScalarOperands)[];
function exactScalarRoundTrip(original: CampaignScalarOperands, mapped: CampaignScalarOperands | null): boolean {
  return mapped !== null && scalarKeys.every(key => {
    if (key === "timeFrom" || key === "timeTo") {
      const value = original[key];
      return value == null ? mapped[key] == null : minuteValue(value) !== null && minuteValue(value) === mapped[key];
    }
    return (original[key] ?? null) === (mapped[key] ?? null);
  });
}

function exactReferenceRoundTrip(original: CampaignReferenceSetOperands, mapped: CampaignReferenceSetOperands | null): boolean {
  return mapped !== null && original.fact === mapped.fact && original.operator === mapped.operator
    && (original.sellerId ?? null) === (mapped.sellerId ?? null)
    && JSON.stringify(original.codes ?? null) === JSON.stringify(mapped.codes ?? null)
    && JSON.stringify(original.paymentMethodIds ?? null) === JSON.stringify(mapped.paymentMethodIds ?? null);
}

const emptySelector = (): OwnerCondition["selector"] => ({ id: "selector-root", kind: "group", operator: "all", children: [] });

function reverseLeaf(
  node: CampaignConditionNode,
  members: readonly string[],
  labelOf: (id: string) => string,
): { condition: OwnerCondition; field: PreviewPredicate["field"]; operator: PreviewPredicate["operator"]; value: PreviewPredicate["value"] } | null {
  if (node.nodeKind !== "predicate" || node.groupOperator !== null) return null;
  if (node.salePrice) return null; // Items-only predicate, never a qualifying condition.
  const typedCount = Number(node.productQuantities != null) + Number(node.qualifyingQuantity != null)
    + Number(node.referenceSet != null) + Number(node.scalar != null);
  if (typedCount > 1 || (typedCount > 0 && node.includeDescendants)) return null;
  if (node.productQuantities) {
    if (node.predicateFact !== "qualifying_product_quantities" || node.comparisonOperator !== "gte"
      || node.memberCount !== 0 || node.selectionSetId !== null || node.selectionSetRevision !== null
      || node.adoptedItemScopeSetId != null || members.length !== 0) return null;
    const condition: OwnerCondition = {
      type: "qualifyingQuantity", operator: "gte", refs: [], mode: "direct", selector: emptySelector(),
      includeDescendants: false, scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
      from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "",
      productQuantities: node.productQuantities.rows.map(row => {
        const label = labelOf(row.productId);
        return { productId: row.productId, productName: label === row.productId ? "" : label, quantity: row.requiredQuantity };
      }),
    };
    const mapped = mapOwnerCondition(node.nodeId, condition);
    if (!("node" in mapped) || !mapped.node.productQuantities) return null;
    return { condition, field: "quantity", operator: "gte", value: { kind: "number", from: null, to: null } };
  }
  if (node.qualifyingQuantity) {
    const q = node.qualifyingQuantity;
    const operator = reverseNumericOperator(q.operator);
    if (!operator || (q.referenceKind !== "product_id" && q.referenceKind !== "variant_id")
      || node.predicateFact !== "qualifying_quantity" || node.comparisonOperator !== q.operator) return null;
    const condition: OwnerCondition = {
      type: "qualifyingQuantity", operator, refs: [], mode: "direct", selector: emptySelector(),
      includeDescendants: false, scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
      from: String(q.value), to: q.upperValue == null ? "" : String(q.upperValue), currency: null, weightUnit: "kg",
      itemKind: q.referenceKind === "variant_id" ? "variant" : "product", startTime: "", endTime: "", productQuantities: null,
    };
    return { condition, field: "quantity", operator: legacyNumericOperator(operator), value: { kind: "number", from: q.value, to: q.upperValue ?? null } };
  }
  if (node.referenceSet) {
    const s = node.referenceSet;
    const type = reverseReferenceByFact[s.fact];
    const operator = reverseOwnerOperator(s.operator);
    if (!type || !operator || node.predicateFact !== s.fact || node.comparisonOperator !== s.operator) return null;
    const values = s.fact === "payment_method" ? (s.paymentMethodIds ?? []) : (s.codes ?? []);
    const condition: OwnerCondition = {
      type, operator, refs: values.map(id => ({ id, label: labelOf(id), source: "reference" })), mode: "direct", selector: emptySelector(),
      includeDescendants: false, scope: s.sellerId ? "seller" : "store",
      seller: s.sellerId ? { id: s.sellerId, label: labelOf(s.sellerId), source: "reference" } : null,
      history: "all", days: "", dateFrom: "", dateTo: "", from: "", to: "", currency: null, weightUnit: "kg",
      itemKind: "product", startTime: "", endTime: "",
    };
    const mapped = mapOwnerCondition(node.nodeId, condition);
    if (!("node" in mapped) || !exactReferenceRoundTrip(s, mapped.node.referenceSet)) return null;
    const field = s.fact === "market" ? "market" : s.fact === "currency" ? "currency" : s.fact === "shipping_method" ? "shippingMethod" : s.fact === "payment_method" ? "paymentMethod" : "dayOfWeek";
    const legacyOperator: PreviewPredicate["operator"] = s.operator === "eq" ? "eq" : s.operator === "neq" ? "notEq" : s.operator === "not_in" ? "notIn" : "in";
    return { condition, field, operator: legacyOperator, value: { kind: "set", values: [...values] } };
  }
  if (node.scalar) {
    const s = node.scalar;
    const type = reverseScalarByFact[s.fact];
    const operator = s.fact === "clock_range" ? (s.operator === "between" ? "between" : null)
      : s.fact === "first_purchase" ? (s.operator === "exists" ? "eq" : null) : reverseNumericOperator(s.operator);
    if (!type || !operator || node.predicateFact !== s.fact || node.comparisonOperator !== s.operator) return null;
    const condition: OwnerCondition = {
      type, operator, refs: [], mode: "direct", selector: emptySelector(),
      includeDescendants: false, scope: s.sellerId ? "seller" : "store",
      seller: s.sellerId ? { id: s.sellerId, label: labelOf(s.sellerId), source: "reference" } : null,
      history: s.historyWindow === "days" ? "days" : s.historyWindow === "dates" ? "dates" : "all",
      days: s.windowDays == null ? "" : String(s.windowDays), dateFrom: s.dateFrom ?? "", dateTo: s.dateTo ?? "",
      from: s.value == null ? "" : String(s.value), to: s.upperValue == null ? "" : String(s.upperValue),
      currency: s.currency ? { id: s.currency, label: s.currency, source: "reference" } : null,
      weightUnit: s.unit === "g" ? "g" : "kg", itemKind: "product", startTime: s.timeFrom ?? "", endTime: s.timeTo ?? "",
    };
    if (type === "clock") {
      condition.startTime = minuteValue(s.timeFrom) ?? "";
      condition.endTime = minuteValue(s.timeTo) ?? "";
    }
    const mapped = mapOwnerCondition(node.nodeId, condition);
    if (!("node" in mapped) || !exactScalarRoundTrip(s, mapped.node.scalar)) return null;
    const field = s.fact === "clock_range" ? "dayOfWeek" : s.fact === "first_purchase" ? "firstPurchase" : s.fact === "history_order_count" ? "lifetimeOrderCount"
      : s.fact === "history_purchase_amount" ? "lifetimeSpend" : s.fact === "cart_amount" ? "cartSubtotal" : s.fact === "cart_line_count" ? "itemCount" : "quantity";
    if (s.fact === "clock_range") return { condition, field, operator: "eq", value: { kind: "enum", value: `${condition.startTime}-${condition.endTime}` } };
    if (s.fact === "first_purchase") return { condition, field, operator: "isTrue", value: { kind: "boolean", value: true } };
    const legacyOperator = legacyNumericOperator(operator);
    return { condition, field, operator: legacyOperator, value: { kind: "number", from: s.value ?? null, to: s.upperValue ?? null } };
  }
  if (node.predicateFact) {
    const targetFact = node.predicateFact;
    const type = reverseTargetByFact[targetFact];
    const operator = node.comparisonOperator ?? "";
    if (!type) return null;
    const fromOffer = targetFact === "offer_id";
    const ownerOperator = reverseOwnerOperator(operator, fromOffer);
    if (!ownerOperator || (node.includeDescendants && type !== "category")) return null;
    const refs: OwnerRef[] = members.map(id => ({ id, label: labelOf(id), source: "reference" }));
    const condition: OwnerCondition = {
      type, operator: ownerOperator, refs, mode: "direct", selector: emptySelector(),
      includeDescendants: node.includeDescendants, scope: "store", seller: null, history: "all", days: "", dateFrom: "",
      dateTo: "", from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "",
    };
    const mapped = mapOwnerCondition(node.nodeId, condition);
    if (!("node" in mapped) || mapped.node.comparisonOperator !== operator
      || mapped.node.targetFact !== targetFact || mapped.node.directReferenceIds?.length !== members.length
      || node.memberCount !== members.length) return null;
    const field: PreviewPredicate["field"] = targetFact === "offer_id" ? "offerId" : targetFact === "variant_id" ? "variantId"
      : targetFact === "brand_id" ? "brandId" : targetFact === "category_id" ? "categoryId" : "sellerPartyId";
    const legacyOperator: PreviewPredicate["operator"] = operator === "eq" ? "eq" : operator === "neq" ? "notEq" : operator === "not_in" ? "notIn" : "in";
    return { condition, field, operator: legacyOperator, value: { kind: "set", values: members.map(id => id) } };
  }
  return null;
}

export type ReverseConditionContext = {
  children: ReadonlyMap<string, readonly CampaignConditionNode[]>;
  members: ReadonlyMap<string, readonly string[]>;
  labelOf?: (id: string) => string;
};

/** Reverse mapping: server node views to the approved preview tree, always yielding a best-effort tree. */
export function fromServerConditionNodeLenient(root: CampaignConditionNode, context: ReverseConditionContext): { tree: PreviewConditionNode; issues: ConditionMappingIssue[] } {
  const labelOf = context.labelOf ?? ((id: string) => id);
  const issues: ConditionMappingIssue[] = [];
  const build = (node: CampaignConditionNode): PreviewConditionNode => {
    if (node.nodeKind === "group") {
      const children = (context.children.get(node.nodeId) ?? []).map(build);
      if (node.groupOperator !== "all" && node.groupOperator !== "any" && node.groupOperator !== "not")
        issues.push({ code: "condition.unsupported-group-operator", nodeId: node.nodeId });
      if (node.groupOperator === "not" && children.length > 1)
        issues.push({ code: "condition.not-requires-single-child", nodeId: node.nodeId });
      if (node.scalar || node.referenceSet || node.qualifyingQuantity || node.productQuantities || node.salePrice || node.predicateFact !== null
        || node.comparisonOperator !== null || node.includeDescendants)
        issues.push({ code: "condition.unsupported-server-predicate", nodeId: node.nodeId });
      const group: PreviewConditionGroup = {
        kind: "group",
        id: node.nodeId,
        operator: node.groupOperator === "any" ? "any" : node.groupOperator === "not" ? "not" : "all",
        children,
      };
      return group;
    }
    // A legacy aggregate qualifying quantity is readable but cannot be losslessly edited in the
    // approved per-product form. Keep its value visible while marking the record read-only.
    if (node.qualifyingQuantity)
      issues.push({ code: "condition.qualifying-quantity-unsupported", nodeId: node.nodeId });
    const leaf = (context.children.get(node.nodeId)?.length ?? 0) > 0
      ? null : reverseLeaf(node, context.members.get(node.nodeId) ?? [], labelOf);
    if (!leaf) {
      issues.push({ code: "condition.unsupported-server-predicate", nodeId: node.nodeId });
      const predicate: PreviewPredicate = { kind: "predicate", id: node.nodeId, field: "offerId", operator: "in", value: { kind: "set", values: [] } };
      return predicate;
    }
    return { kind: "predicate", id: node.nodeId, field: leaf.field, operator: leaf.operator, value: leaf.value, ownerCondition: leaf.condition };
  };
  const tree = build(root);
  if (tree.kind !== "group") issues.push({ code: "condition.root-must-be-group", nodeId: root.nodeId });
  return { tree, issues };
}

/** Reverse mapping: server node views to the approved preview tree. */
export function fromServerConditionNode(root: CampaignConditionNode, context: ReverseConditionContext): { ok: true; tree: PreviewConditionNode } | { ok: false; issues: ConditionMappingIssue[] } {
  const { tree, issues } = fromServerConditionNodeLenient(root, context);
  if (issues.length > 0) return { ok: false, issues };
  return { ok: true, tree };
}

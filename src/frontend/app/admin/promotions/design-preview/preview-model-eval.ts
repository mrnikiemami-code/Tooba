import type {
  PreviewConditionNode,
  PreviewEvalScope,
  PreviewFactField,
  PreviewPredicate,
} from "./preview-model-conditions.ts";
import { previewFieldMeta, previewTreeIssues, previewWalk } from "./preview-model-conditions.ts";

/* ————————————————————— واقعیت‌های ارزیابی ————————————————————— */

export type PreviewFacts = {
  offerIds: readonly string[];
  variantIds: readonly string[];
  categoryIds: readonly string[];
  brandIds: readonly string[];
  sellerPartyIds: readonly string[];
  organizationPartyIds: readonly string[];
  couponCodes: readonly string[];
  market: string;
  salesChannel: string;
  currency: string;
  customerSegment: string;
  membershipTier: string;
  firstPurchase: boolean;
  lifetimeOrderCount: number;
  lifetimeSpendMinor: number;
  cartSubtotalMinor: number;
  itemCount: number;
  quantity: number;
  shippingMethod: string;
  paymentMethod: string;
  dayOfWeek: string;
  /** واقعیت‌هایی که در شبیه‌سازی نامعلوم اعلام شده‌اند؛ نتیجهشان هرگز «درست» نیست. */
  unknownFields?: readonly PreviewFactField[];
  /** نمای سطری برای دامنه‌های line/lineAny/lineAll. */
  lines?: readonly PreviewLineFacts[];
  /** Scoped purchased quantity from the rule Items scope (legacy aggregate use only). */
  scopeQuantity?: number;
  /** Offer identities in the rule Items scope for U09 per-product quantity evaluation. */
  scopeOfferIds?: readonly string[];
};

export type PreviewLineFacts = {
  offerId: string;
  productId?: string;
  variantId: string;
  categoryId: string;
  brandId: string;
  sellerPartyId: string;
  quantity: number;
  lineSubtotalMinor: number;
};

export function previewFactsForLine(facts: PreviewFacts, line: PreviewLineFacts): PreviewFacts {
  return {
    ...facts,
    offerIds: [line.offerId],
    variantIds: [line.variantId],
    categoryIds: line.categoryId ? [line.categoryId] : [],
    brandIds: line.brandId ? [line.brandId] : [],
    sellerPartyIds: line.sellerPartyId ? [line.sellerPartyId] : [],
    quantity: line.quantity,
    cartSubtotalMinor: line.lineSubtotalMinor,
  };
}

export type PreviewTruth = "true" | "false" | "unknown";

export type PreviewPredicateEvidence = { nodeId: string; field: PreviewFactField; matched: boolean; truth: PreviewTruth };

export type PreviewTreeEvaluation = { matched: boolean; truth: PreviewTruth; evidence: PreviewPredicateEvidence[] };

/** هر واقعیت می‌تواند نامعلوم باشد؛ نامعلوم هرگز مجوز تخفیف نیست. */
function previewFactIsUnknown(facts: PreviewFacts, field: PreviewFactField): boolean {
  return (facts.unknownFields ?? []).includes(field);
}

/** نیتمان Kleene: خروجی نامعلوم تا وقتی تصمیم قطعی نشده باقی می‌ماند. */
export function previewNegate(truth: PreviewTruth): PreviewTruth {
  if (truth === "unknown") return "unknown";
  return truth === "true" ? "false" : "true";
}

function previewAll(truths: readonly PreviewTruth[]): PreviewTruth {
  if (truths.some((t) => t === "false")) return "false";
  if (truths.some((t) => t === "unknown")) return "unknown";
  return "true";
}

function previewAny(truths: readonly PreviewTruth[]): PreviewTruth {
  if (truths.some((t) => t === "true")) return "true";
  if (truths.some((t) => t === "unknown")) return "unknown";
  return "false";
}

function previewNumericFact(facts: PreviewFacts, field: PreviewFactField): number {
  switch (field) {
    case "lifetimeOrderCount":
      return facts.lifetimeOrderCount;
    case "lifetimeSpend":
      return facts.lifetimeSpendMinor;
    case "cartSubtotal":
      return facts.cartSubtotalMinor;
    case "itemCount":
      return facts.itemCount;
    case "quantity":
      return facts.quantity;
    default:
      return 0;
  }
}

function previewSetFact(facts: PreviewFacts, field: PreviewFactField): readonly string[] {
  switch (field) {
    case "offerId":
      return facts.offerIds;
    case "variantId":
      return facts.variantIds;
    case "categoryId":
      return facts.categoryIds;
    case "brandId":
      return facts.brandIds;
    case "sellerPartyId":
      return facts.sellerPartyIds;
    case "organizationPartyId":
      return facts.organizationPartyIds;
    case "couponCode":
      return facts.couponCodes;
    default:
      return [];
  }
}

function previewEnumFact(facts: PreviewFacts, field: PreviewFactField): string {
  switch (field) {
    case "market":
      return facts.market;
    case "salesChannel":
      return facts.salesChannel;
    case "currency":
      return facts.currency;
    case "customerSegment":
      return facts.customerSegment;
    case "membershipTier":
      return facts.membershipTier;
    case "shippingMethod":
      return facts.shippingMethod;
    case "paymentMethod":
      return facts.paymentMethod;
    case "dayOfWeek":
      return facts.dayOfWeek;
    default:
      return "";
  }
}

export function previewEvaluatePredicate(predicate: PreviewPredicate, facts: PreviewFacts): PreviewTruth {
  if (predicate.ownerCondition || previewFactIsUnknown(facts, predicate.field)) return "unknown";
  const type = previewFieldMeta(predicate.field).valueType;
  if (type === "set") {
    const fact = previewSetFact(facts, predicate.field);
    if (predicate.value.kind !== "set") return "false";
    const wanted = predicate.value.values.map((value) => value.trim()).filter(Boolean);
    if (wanted.length === 0) return "false";
    const hit = wanted.some((value) => fact.includes(value));
    return (predicate.operator === "notIn" ? !hit : hit) ? "true" : "false";
  }
  if (type === "boolean") {
    const fact = predicate.field === "firstPurchase" ? facts.firstPurchase : false;
    const wanted = predicate.operator === "isFalse" ? false : true;
    return fact === wanted ? "true" : "false";
  }
  if (type === "enum") {
    if (predicate.value.kind !== "enum") return "false";
    const hit = previewEnumFact(facts, predicate.field) === predicate.value.value;
    return (predicate.operator === "notEq" ? !hit : hit) ? "true" : "false";
  }
  if (predicate.value.kind !== "number") return "false";
  const fact = previewNumericFact(facts, predicate.field);
  const { from, to } = predicate.value;
  if (predicate.operator === "gte") return from !== null && fact >= from ? "true" : "false";
  if (predicate.operator === "lte") return to !== null && fact <= to ? "true" : "false";
  if (predicate.operator === "between") {
    if (from !== null && fact < from) return "false";
    if (to !== null && fact > to) return "false";
    return from !== null || to !== null ? "true" : "false";
  }
  return "false";
}

const PREVIEW_LINE_SCOPES: readonly PreviewEvalScope[] = ["line", "lineAny", "lineAll"];

/**
 * برگ را در دامنهٔ اعلام‌شده‌اش می‌سنجد. دامنهٔ سطری روی هر خط جدا ارزیابی می‌شود و
 * با همان سه‌مقداری ترکیب می‌گردد؛ سبد بدون خط هرگز «درست» نمی‌شود (نه حتی به‌طور خلأیی).
 */
export function previewEvaluateScopedPredicate(predicate: PreviewPredicate, facts: PreviewFacts): PreviewTruth {
  const scope = predicate.scope ?? "cart";
  if (!PREVIEW_LINE_SCOPES.includes(scope)) return previewEvaluatePredicate(predicate, facts);
  const lines = facts.lines ?? [];
  if (lines.length === 0) return "false";
  const truths = lines.map((line) => previewEvaluatePredicate(predicate, previewFactsForLine(facts, line)));
  return scope === "lineAll" ? previewAll(truths) : previewAny(truths);
}

/**
 * ارزیابی سه‌مقداری درخت: All = همه، Any = حداقل یکی، Not = نقیض تنها فرزند.
 * گروه خالی یا Not با arity نامعتبر «نامطابق» است تا هرگز به‌طور تصادفی تخفیف ندهد.
 * Not(unknown) = unknown و فقط «درست» صلاحیت می‌آورد.
 */
export function previewEvaluateTree(node: PreviewConditionNode, facts: PreviewFacts): PreviewTreeEvaluation {
  // Invalid descendants cannot become eligible through NOT or OR.
  if (previewTreeIssues(node).length > 0) return { matched: false, truth: "false", evidence: [] };
  // New UI-only authored definitions require the future authoritative evaluator.
  let authored = false;
  previewWalk(node, item => { if (item.kind === "predicate" && item.ownerCondition) authored = true; });
  if (authored) return { matched: false, truth: "unknown", evidence: [] };
  return evaluateValidTree(node, facts);
}

function evaluateValidTree(node: PreviewConditionNode, facts: PreviewFacts): PreviewTreeEvaluation {
  if (node.kind === "predicate") {
    const truth = previewEvaluateScopedPredicate(node, facts);
    const matched = truth === "true";
    return { matched, truth, evidence: [{ nodeId: node.id, field: node.field, matched, truth }] };
  }
  if (node.children.length === 0) return { matched: false, truth: "false", evidence: [] };
  if (node.operator === "not") {
    if (node.children.length !== 1) return { matched: false, truth: "false", evidence: [] };
    const inner = evaluateValidTree(node.children[0]!, facts);
    const truth = previewNegate(inner.truth);
    return { matched: truth === "true", truth, evidence: inner.evidence };
  }
  const parts = node.children.map((child) => evaluateValidTree(child, facts));
  const evidence = parts.flatMap((part) => part.evidence);
  const truth = node.operator === "all"
    ? previewAll(parts.map((part) => part.truth))
    : previewAny(parts.map((part) => part.truth));
  return { matched: truth === "true", truth, evidence };
}

/* ————————————————————— rule-scoped owner-condition evaluation (new rules model only) ————————————————————— */

import type { OwnerCondition } from "./preview-owner-conditions.ts";

function ownerSelectionTruth(owner: OwnerCondition, value: string): PreviewTruth {
  const ids = owner.refs.filter((ref) => (ref.source === "reference" || ref.source === "sample") && ref.id.trim() !== "").map((ref) => ref.id);
  if (ids.length === 0) return "unknown";
  switch (owner.operator) {
    case "eq": return ids[0] === value ? "true" : "false";
    case "ne": return ids[0] !== value ? "true" : "false";
    case "any": return ids.includes(value) ? "true" : "false";
    case "all": return ids.every((id) => id === value) ? "true" : "false";
    case "none": return ids.includes(value) ? "false" : "true";
    default: return "false";
  }
}

function ownerBoundsTruth(owner: OwnerCondition, value: number): PreviewTruth {
  const parse = (raw: string) => { const trimmed = raw.trim(); if (trimmed === "") return null; const n = Number(trimmed); return Number.isFinite(n) ? n : NaN; };
  const from = parse(owner.from);
  const to = parse(owner.to);
  if (Number.isNaN(from) || Number.isNaN(to)) return "false";
  switch (owner.operator) {
    case "gte": return from !== null && value >= from ? "true" : "false";
    case "lte": return to !== null && value <= to ? "true" : "false";
    case "gt": return from !== null && value > from ? "true" : "false";
    case "lt": return to !== null && value < to ? "true" : "false";
    case "eq": return from !== null && value === from ? "true" : "false";
    case "ne": return from !== null && value !== from ? "true" : "false";
    case "between": return (from !== null || to !== null) && (from === null || value >= from) && (to === null || value <= to) ? "true" : "false";
    default: return "false";
  }
}

/** Eligibility-only owner conditions in the new rules model; unsupported/time facts stay unknown (fail closed). */
export function previewEvaluateOwnerCondition(owner: OwnerCondition, facts: PreviewFacts): PreviewTruth {
  const unknown = facts.unknownFields ?? [];
  switch (owner.type) {
    case "weekday":
      if (unknown.includes("dayOfWeek")) return "unknown";
      return ownerSelectionTruth(owner, facts.dayOfWeek);
    case "clock":
      return "unknown";
    case "firstPurchase":
      if (unknown.includes("firstPurchase")) return "unknown";
      return facts.firstPurchase ? "true" : "false";
    case "historyCount":
      if (unknown.includes("lifetimeOrderCount")) return "unknown";
      return ownerBoundsTruth(owner, facts.lifetimeOrderCount);
    case "historyAmount":
      if (unknown.includes("lifetimeSpend")) return "unknown";
      if (owner.currency?.id && owner.currency.id !== facts.currency) return "false";
      return ownerBoundsTruth(owner, facts.lifetimeSpendMinor);
    case "cartAmount":
      if (unknown.includes("cartSubtotal")) return "unknown";
      if (owner.currency?.id && owner.currency.id !== facts.currency) return "false";
      return ownerBoundsTruth(owner, facts.cartSubtotalMinor);
    case "cartLines":
      if (unknown.includes("itemCount")) return "unknown";
      return ownerBoundsTruth(owner, facts.itemCount);
    case "cartQuantity":
      if (unknown.includes("quantity")) return "unknown";
      return ownerBoundsTruth(owner, facts.quantity);
    case "cartWeight":
      return "unknown";
    case "shipping":
      if (unknown.includes("shippingMethod")) return "unknown";
      return ownerSelectionTruth(owner, facts.shippingMethod);
    case "payment":
      if (unknown.includes("paymentMethod")) return "unknown";
      return ownerSelectionTruth(owner, facts.paymentMethod);
    case "market":
      if (unknown.includes("market")) return "unknown";
      return ownerSelectionTruth(owner, facts.market);
    case "currency":
      if (unknown.includes("currency")) return "unknown";
      return ownerSelectionTruth(owner, facts.currency);
    case "qualifyingQuantity": {
      if (unknown.includes("quantity")) return "unknown";
      if (!Array.isArray(owner.productQuantities) || !facts.scopeOfferIds) return "unknown";
      const rows = owner.productQuantities;
      const scopedLines = (facts.lines ?? []).filter(line => facts.scopeOfferIds!.includes(line.offerId));
      let allMet = true;
      for (const row of rows) {
        if (!row || !row.productId || typeof row.quantity !== "number" || !Number.isSafeInteger(row.quantity) || row.quantity < 1) return "unknown";
        const purchased = scopedLines.filter(line => (line.productId ?? "product-" + line.offerId) === row.productId)
          .reduce((sum, line) => sum + line.quantity, 0);
        if (purchased < row.quantity) { allMet = false; }
      }
      return allMet ? "true" : "false";
    }
    default:
      return "unknown"; // item-identifying predicates belong to the Items scope, never to eligibility conditions
  }
}

function evaluateRulesTree(node: PreviewConditionNode, facts: PreviewFacts): PreviewTreeEvaluation {
  if (previewTreeIssues(node).length > 0) return { matched: false, truth: "false", evidence: [] };
  return evaluateRulesNode(node, facts);
}

function evaluateRulesNode(node: PreviewConditionNode, facts: PreviewFacts): PreviewTreeEvaluation {
  if (node.kind === "predicate") {
    if (node.ownerCondition) {
      const truth = previewEvaluateOwnerCondition(node.ownerCondition, facts);
      return { matched: truth === "true", truth, evidence: [{ nodeId: node.id, field: node.field, matched: truth === "true", truth }] };
    }
    const truth = previewEvaluateScopedPredicate(node, facts);
    return { matched: truth === "true", truth, evidence: [{ nodeId: node.id, field: node.field, matched: truth === "true", truth }] };
  }
  if (node.children.length === 0) return { matched: false, truth: "false", evidence: [] };
  if (node.operator === "not") {
    if (node.children.length !== 1) return { matched: false, truth: "false", evidence: [] };
    const inner = evaluateRulesNode(node.children[0]!, facts);
    const truth = previewNegate(inner.truth);
    return { matched: truth === "true", truth, evidence: inner.evidence };
  }
  const parts = node.children.map((child) => evaluateRulesNode(child, facts));
  const evidence = parts.flatMap((part) => part.evidence);
  const truth = node.operator === "all"
    ? previewAll(parts.map((part) => part.truth))
    : previewAny(parts.map((part) => part.truth));
  return { matched: truth === "true", truth, evidence };
}

/** New rules model: eligibility-only owner conditions and legacy predicate shapes evaluate over scoped facts. */
export function previewEvaluateRuleTree(node: PreviewConditionNode, facts: PreviewFacts): PreviewTreeEvaluation {
  return evaluateRulesTree(node, facts);
}

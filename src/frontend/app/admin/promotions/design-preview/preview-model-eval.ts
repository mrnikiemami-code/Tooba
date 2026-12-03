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
};

export type PreviewLineFacts = {
  offerId: string;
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

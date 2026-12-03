/** Owner-approved UI authoring contract only; never a production evaluation contract. */
import type { PreviewFactField, PreviewPredicate } from "./preview-model-conditions.ts";

export const OWNER_CONDITIONS = [
  ["offer", "offerId", "پیشنهاد فروش", "Offer", "reference"],
  ["variant", "variantId", "وارینت", "Variant", "reference"],
  ["brand", "brandId", "برند", "Brand", "reference"],
  ["category", "categoryId", "دسته‌بندی", "Category", "reference"],
  ["seller", "sellerPartyId", "فروشنده", "Seller", "reference"],
  ["market", "market", "بازار", "Market", "reference"],
  ["currency", "currency", "ارز", "Currency", "reference"],
  ["firstPurchase", "firstPurchase", "خرید اول", "First purchase", "first"],
  ["historyCount", "lifetimeOrderCount", "تعداد سفارش‌های گذشته", "Past order count", "history"],
  ["historyAmount", "lifetimeSpend", "مجموع مبلغ خرید گذشته", "Past purchase amount", "history"],
  ["cartAmount", "cartSubtotal", "مبلغ سبد خرید", "Cart amount", "cart"],
  ["cartLines", "itemCount", "تعداد ردیف سبد خرید", "Cart line count", "cart"],
  ["cartQuantity", "quantity", "تعداد کل اقلام سبد خرید", "Cart total quantity", "cart"],
  ["cartWeight", "quantity", "وزن سبد خرید", "Cart weight", "cart"],
  ["shipping", "shippingMethod", "روش ارسال", "Shipping method", "reference"],
  ["payment", "paymentMethod", "روش پرداخت", "Payment method", "reference"],
  ["weekday", "dayOfWeek", "روز هفته", "Weekday", "reference"],
  ["clock", "dayOfWeek", "بازه ساعت", "Time range", "clock"],
  ["qualifyingQuantity", "quantity", "تعداد خرید از کالاهای مشمول قانون", "Qualifying purchase quantity", "quantity"],
] as const satisfies readonly (readonly [string, PreviewFactField, string, string, string])[];

export type OwnerConditionType = typeof OWNER_CONDITIONS[number][0];
export type OwnerOperator = "eq" | "ne" | "any" | "all" | "none" | "gt" | "gte" | "lt" | "lte" | "between";
export type ReferenceKind = "offer" | "variant" | "product" | "brand" | "category" | "seller" | "market" | "currency" | "shipping" | "payment" | "weekday" | "attribute";
export type OwnerRef = { id: string; label: string; source: "reference" | "sample" };
export type Scope = "store" | "seller";
export type SelectorField = "product" | "variant" | "brand" | "category" | "seller" | "market" | "currency" | "attribute" | "salePrice";
export type SelectorLeaf = { id: string; kind: "leaf"; field: SelectorField; operator: OwnerOperator; refs: OwnerRef[]; from: string; to: string; currency: OwnerRef | null };
export type SelectorGroup = { id: string; kind: "group"; operator: "all" | "any" | "not"; children: SelectorNode[] };
export type SelectorNode = SelectorGroup | SelectorLeaf;
export type OwnerCondition = {
  type: OwnerConditionType;
  operator: OwnerOperator;
  refs: OwnerRef[];
  mode: "direct" | "dynamic";
  selector: SelectorGroup;
  includeDescendants: boolean;
  scope: Scope;
  seller: OwnerRef | null;
  history: "all" | "days" | "dates";
  days: string;
  dateFrom: string;
  dateTo: string;
  from: string;
  to: string;
  currency: OwnerRef | null;
  weightUnit: "g" | "kg";
  itemKind: "product" | "variant";
  startTime: string;
  endTime: string;
};

export const SELECTION_OPERATORS = ["eq", "ne", "any", "none"] as const;
export const NUMERIC_OPERATORS = ["eq", "ne", "gt", "gte", "lt", "lte", "between"] as const;
export const OFFER_OPERATORS = ["any", "all", "none"] as const;
export const ownerMeta = (type: OwnerConditionType) => OWNER_CONDITIONS.find(row => row[0] === type)!;
export const ownerConditionLabel = (type: OwnerConditionType, locale: "fa" | "en") => ownerMeta(type)[locale === "fa" ? 2 : 3];
export function ownerOperators(type: OwnerConditionType): readonly OwnerOperator[] {
  const family = ownerMeta(type)[4];
  if (type === "offer") return OFFER_OPERATORS;
  if (family === "reference") return SELECTION_OPERATORS;
  if (family === "history" || family === "cart" || family === "quantity") return NUMERIC_OPERATORS;
  return [];
}
export function ownerHasScope(type: OwnerConditionType) {
  const family = ownerMeta(type)[4];
  return family === "history" || family === "cart" || type === "firstPurchase" || type === "shipping";
}
export function ownerNewCondition(type: OwnerConditionType): OwnerCondition {
  return { type, operator: ownerOperators(type)[0] ?? "eq", refs: [], mode: "direct",
    selector: { id: "selector-root", kind: "group", operator: "all", children: [] }, includeDescendants: false,
    scope: "store", seller: null, history: "all", days: "", dateFrom: "", dateTo: "",
    from: "", to: "", currency: null, weightUnit: "kg", itemKind: "product", startTime: "", endTime: "" };
}
export function ownerNewPredicate(type: OwnerConditionType, id: string): PreviewPredicate {
  // Legacy fields remain for compatibility with the existing preview fixtures. New
  // authorship is exclusively in ownerCondition; old evaluator must not interpret it.
  return { kind: "predicate", id, field: ownerMeta(type)[1], operator: "in",
    value: { kind: "set", values: [] }, ownerCondition: ownerNewCondition(type) };
}

export function ownerSelectorFields(type: "offer" | "variant"): readonly SelectorField[] {
  return type === "offer" ? ["product", "variant", "brand", "category", "seller", "salePrice", "market", "currency"] : ["product", "attribute"];
}
export function ownerNewSelectorLeaf(field: SelectorField, id = "selector-leaf"): SelectorLeaf {
  return { id, kind: "leaf", field, operator: "eq", refs: [], from: "", to: "", currency: null };
}
export function ownerNextSelectorId(group: SelectorGroup): string {
  const ids = new Set(group.children.map(child => child.id));
  let index = 1;
  while (ids.has("s-" + index)) index += 1;
  return "s-" + index;
}
export const ownerIsSingle = (operator: OwnerOperator) => operator === "eq" || operator === "ne";
const validRef = (ref: OwnerRef | null) => Boolean(ref?.id.trim() && ref?.label.trim());
const validRefs = (refs: readonly OwnerRef[], single: boolean) =>
  refs.length > 0 && (!single || refs.length === 1) && refs.every(validRef) && new Set(refs.map(r => r.id)).size === refs.length;
const decimal = /^\d+(?:\.\d+)?$/;
const integer = /^\d+$/;
function compareDecimal(a: string, b: string): number {
  const [ai = "", af = ""] = a.split(".");
  const [bi = "", bf = ""] = b.split(".");
  const x = ai.replace(/^0+(?=\d)/, ""), y = bi.replace(/^0+(?=\d)/, "");
  if (x.length !== y.length) return x.length - y.length;
  if (x !== y) return x < y ? -1 : 1;
  const n = Math.max(af.length, bf.length);
  const u = af.padEnd(n, "0"), v = bf.padEnd(n, "0");
  return u === v ? 0 : u < v ? -1 : 1;
}
export function ownerNumericValid(operator: OwnerOperator, from: string, to: string, whole = false): boolean {
  const pattern = whole ? integer : decimal;
  return (NUMERIC_OPERATORS as readonly OwnerOperator[]).includes(operator) && pattern.test(from) &&
    (operator !== "between" || (pattern.test(to) && compareDecimal(from, to) <= 0));
}
function dateValid(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const date = new Date(value + "T00:00:00Z");
  return Number.isFinite(date.getTime()) && date.toISOString().slice(0, 10) === value;
}
export function ownerSelectorStats(node: SelectorNode): { count: number; depth: number } {
  if (node.kind === "leaf") return { count: 1, depth: 1 };
  const stats = node.children.map(ownerSelectorStats);
  return { count: 1 + stats.reduce((a, x) => a + x.count, 0), depth: 1 + Math.max(0, ...stats.map(x => x.depth)) };
}
function selectorValid(node: SelectorNode, type: "offer" | "variant"): boolean {
  if (node.kind === "group") return node.children.length > 0 &&
    (node.operator !== "not" || node.children.length === 1) &&
    node.children.every(child => selectorValid(child, type));
  if (!ownerSelectorFields(type).includes(node.field)) return false;
  return node.field === "salePrice"
    ? validRef(node.currency) && ownerNumericValid(node.operator, node.from, node.to)
    : (SELECTION_OPERATORS as readonly OwnerOperator[]).includes(node.operator) && validRefs(node.refs, ownerIsSingle(node.operator));
}
export function ownerConditionValid(value: OwnerCondition): boolean {
  const family = ownerMeta(value.type)[4];
  if (ownerHasScope(value.type) && value.scope === "seller" && !validRef(value.seller)) return false;
  if (family === "first") return true;
  if (family === "clock") return /^([01]\d|2[0-3]):[0-5]\d$/.test(value.startTime) && /^([01]\d|2[0-3]):[0-5]\d$/.test(value.endTime);
  if (!ownerOperators(value.type).includes(value.operator)) return false;
  if (family === "reference") {
    if ((value.type === "offer" || value.type === "variant") && value.mode === "dynamic") return selectorValid(value.selector, value.type);
    return validRefs(value.refs, ownerIsSingle(value.operator));
  }
  if (family === "history") {
    if (value.history === "days" && (!integer.test(value.days) || !/[1-9]/.test(value.days))) return false;
    if (value.history === "dates" && (!dateValid(value.dateFrom) || !dateValid(value.dateTo) || value.dateFrom > value.dateTo)) return false;
  }
  if ((value.type === "historyAmount" || value.type === "cartAmount") && !validRef(value.currency)) return false;
  if (family === "quantity" && !validRefs(value.refs, false)) return false;
  return ownerNumericValid(value.operator, value.from, value.to, value.type === "historyCount" || value.type === "cartLines");
}
export function ownerConditionClone(value: OwnerCondition): OwnerCondition {
  return structuredClone(value);
}
export function ownerConditionSummary(value: OwnerCondition, locale: "fa" | "en"): string {
  const label = ownerConditionLabel(value.type, locale);
  const fa = locale === "fa";
  if (value.mode === "dynamic" && (value.type === "offer" || value.type === "variant")) return label + (fa ? " — انتخاب پویا" : " — Dynamic selection");
  if (value.refs.length) return label + " — " + value.refs.length.toLocaleString(fa ? "fa-IR" : "en-US") + (fa ? " انتخاب" : " selected");
  if (value.type === "clock") return label + " — " + [value.startTime, value.endTime].filter(Boolean).join(" – ");
  if (value.from) return label + " — " + value.from + (value.operator === "between" ? " – " + value.to : "");
  return label;
}

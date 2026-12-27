/** Owner-approved UI authoring contract only; never a production evaluation contract. */
import { previewCulture } from "./preview-model-language.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import type { PreviewFactField, PreviewPredicate } from "./preview-model-conditions.ts";

export const OWNER_CONDITIONS = [
  ["offer", "offerId", promotionPreviewOwnerText("fa", "conditionLabelOffer"), promotionPreviewOwnerText("en", "conditionLabelOffer"), "reference"],
  ["variant", "variantId", promotionPreviewOwnerText("fa", "conditionLabelVariant"), promotionPreviewOwnerText("en", "conditionLabelVariant"), "reference"],
  ["brand", "brandId", promotionPreviewOwnerText("fa", "conditionLabelBrand"), promotionPreviewOwnerText("en", "conditionLabelBrand"), "reference"],
  ["category", "categoryId", promotionPreviewOwnerText("fa", "conditionLabelCategory"), promotionPreviewOwnerText("en", "conditionLabelCategory"), "reference"],
  ["seller", "sellerPartyId", promotionPreviewOwnerText("fa", "conditionLabelSeller"), promotionPreviewOwnerText("en", "conditionLabelSeller"), "reference"],
  ["market", "market", promotionPreviewOwnerText("fa", "conditionLabelMarket"), promotionPreviewOwnerText("en", "conditionLabelMarket"), "reference"],
  ["currency", "currency", promotionPreviewOwnerText("fa", "conditionLabelCurrency"), promotionPreviewOwnerText("en", "conditionLabelCurrency"), "reference"],
  ["firstPurchase", "firstPurchase", promotionPreviewOwnerText("fa", "conditionLabelFirstPurchase"), promotionPreviewOwnerText("en", "conditionLabelFirstPurchase"), "first"],
  ["historyCount", "lifetimeOrderCount", promotionPreviewOwnerText("fa", "conditionLabelHistoryCount"), promotionPreviewOwnerText("en", "conditionLabelHistoryCount"), "history"],
  ["historyAmount", "lifetimeSpend", promotionPreviewOwnerText("fa", "conditionLabelHistoryAmount"), promotionPreviewOwnerText("en", "conditionLabelHistoryAmount"), "history"],
  ["cartAmount", "cartSubtotal", promotionPreviewOwnerText("fa", "conditionLabelCartAmount"), promotionPreviewOwnerText("en", "conditionLabelCartAmount"), "cart"],
  ["cartLines", "itemCount", promotionPreviewOwnerText("fa", "conditionLabelCartLines"), promotionPreviewOwnerText("en", "conditionLabelCartLines"), "cart"],
  ["cartQuantity", "quantity", promotionPreviewOwnerText("fa", "conditionLabelCartQuantity"), promotionPreviewOwnerText("en", "conditionLabelCartQuantity"), "cart"],
  ["cartWeight", "quantity", promotionPreviewOwnerText("fa", "conditionLabelCartWeight"), promotionPreviewOwnerText("en", "conditionLabelCartWeight"), "cart"],
  ["shipping", "shippingMethod", promotionPreviewOwnerText("fa", "conditionLabelShipping"), promotionPreviewOwnerText("en", "conditionLabelShipping"), "reference"],
  ["payment", "paymentMethod", promotionPreviewOwnerText("fa", "conditionLabelPayment"), promotionPreviewOwnerText("en", "conditionLabelPayment"), "reference"],
  ["weekday", "dayOfWeek", promotionPreviewOwnerText("fa", "conditionLabelWeekday"), promotionPreviewOwnerText("en", "conditionLabelWeekday"), "reference"],
  ["clock", "dayOfWeek", promotionPreviewOwnerText("fa", "conditionLabelClock"), promotionPreviewOwnerText("en", "conditionLabelClock"), "clock"],
  ["qualifyingQuantity", "quantity", promotionPreviewOwnerText("fa", "conditionLabelQualifyingQuantity"), promotionPreviewOwnerText("en", "conditionLabelQualifyingQuantity"), "quantity"],
] as const satisfies readonly (readonly [string, PreviewFactField, string, string, string])[];

export type OwnerConditionType = typeof OWNER_CONDITIONS[number][0];
export type OwnerOperator = "eq" | "ne" | "any" | "all" | "none" | "gt" | "gte" | "lt" | "lte" | "between";
export type ReferenceKind = "offer" | "variant" | "product" | "brand" | "category" | "seller" | "market" | "currency" | "shipping" | "payment" | "weekday" | "attribute" | "bundle";
export type OwnerRef = {
  id: string;
  label: string;
  source: "reference" | "sample" | "unavailable";
  /** Offer-owned price snapshot carried by the reference read; never inferred by preview code. */
  price?: { amount: number | null; currency: string; sellerId: string };
  offer?: { productTitle?: string; variantLabel?: string; sellerLabel?: string; sellerSku?: string };
};
export type Scope = "store" | "seller";
export type SelectorField = "product" | "variant" | "brand" | "category" | "seller" | "market" | "currency" | "attribute" | "salePrice";
export type SelectorLeaf = { id: string; kind: "leaf"; field: SelectorField; operator: OwnerOperator; refs: OwnerRef[]; from: string; to: string; currency: OwnerRef | null; attributeDefinition?: OwnerRef | null; attributeSourceProduct?: OwnerRef | null };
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
  /** Legacy aggregate qualifying-quantity marker; preserved for explicit repair, never silently converted. */
  usesItemScope?: boolean;
  /** U09 per-product required quantities keyed by stable product identity for this rule. */
  productQuantities?: OwnerProductQuantity[] | null;
};

export type OwnerProductQuantity = { productId: string; productName: string; quantity: number | null };

export const SELECTION_OPERATORS = ["eq", "ne", "any", "none"] as const;
export const NUMERIC_OPERATORS = ["eq", "ne", "gt", "gte", "lt", "lte", "between"] as const;
export const OFFER_OPERATORS = ["any", "all", "none"] as const;
export const ownerMeta = (type: OwnerConditionType) => OWNER_CONDITIONS.find(row => row[0] === type)!;
const conditionLabelKeys = { offer: "conditionLabelOffer", variant: "conditionLabelVariant", brand: "conditionLabelBrand", category: "conditionLabelCategory", seller: "conditionLabelSeller", market: "conditionLabelMarket", currency: "conditionLabelCurrency", firstPurchase: "conditionLabelFirstPurchase", historyCount: "conditionLabelHistoryCount", historyAmount: "conditionLabelHistoryAmount", cartAmount: "conditionLabelCartAmount", cartLines: "conditionLabelCartLines", cartQuantity: "conditionLabelCartQuantity", cartWeight: "conditionLabelCartWeight", shipping: "conditionLabelShipping", payment: "conditionLabelPayment", weekday: "conditionLabelWeekday", clock: "conditionLabelClock", qualifyingQuantity: "conditionLabelQualifyingQuantity" } as const;
export const ownerConditionLabel = (type: OwnerConditionType, locale: string) => promotionPreviewOwnerText(locale, conditionLabelKeys[type]);
export function ownerOperators(type: OwnerConditionType): readonly OwnerOperator[] {
  const family = ownerMeta(type)[4];
  if (type === "qualifyingQuantity") return ["gte"];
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
const validRef = (ref: OwnerRef | null, allowSample = false) => Boolean(ref && (ref.source === "reference" || (allowSample && ref.source === "sample")) && ref.id.trim() && ref.label.trim());
const validRefs = (refs: readonly OwnerRef[], single: boolean, allowSample = false) =>
  refs.length > 0 && (!single || refs.length === 1) && refs.every(ref => validRef(ref, allowSample)) && new Set(refs.map(r => r.id)).size === refs.length;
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
function selectorValid(node: SelectorNode, type: "offer" | "variant", allowSample = false): boolean {
  if (node.kind === "group") return node.children.length > 0 &&
    (node.operator !== "not" || node.children.length === 1) &&
    node.children.every(child => selectorValid(child, type, allowSample));
  if (!ownerSelectorFields(type).includes(node.field)) return false;
  if (node.field === "attribute" && (!validRef(node.attributeDefinition ?? null, allowSample) || !validRef(node.attributeSourceProduct ?? null, allowSample))) return false;
  return node.field === "salePrice"
    ? validRef(node.currency, allowSample) && /^[A-Z]{3}$/.test(node.currency?.id ?? "")
      && node.refs.length === 0 && !node.attributeDefinition && !node.attributeSourceProduct
      && /^\d{1,15}(?:\.\d{1,4})?$/.test(node.from)
      && (node.operator === "between" ? /^\d{1,15}(?:\.\d{1,4})?$/.test(node.to) : node.to === "")
      && ownerNumericValid(node.operator, node.from, node.to)
    : (SELECTION_OPERATORS as readonly OwnerOperator[]).includes(node.operator) && validRefs(node.refs, ownerIsSingle(node.operator), allowSample);
}
export function ownerSelectorValid(node: SelectorNode, type: "offer" | "variant" = "offer", allowSample = false): boolean {
  const stats = ownerSelectorStats(node);
  return stats.depth <= 8 && stats.count <= 256 && selectorValid(node, type, allowSample);
}
export const OWNER_PRODUCT_QUANTITY_LIMIT = 40;
export const OWNER_PRODUCT_QUANTITY_PAGE_SIZE = 10;
export const OWNER_PRODUCT_QUANTITY_MAX_VALUE = 2147483647;

export function ownerProductQuantitiesValid(rows: readonly OwnerProductQuantity[] | null | undefined): boolean {
  if (!Array.isArray(rows) || rows.length < 1 || rows.length > OWNER_PRODUCT_QUANTITY_LIMIT) return false;
  const seen = new Set<string>();
  for (const row of rows) {
    if (!row || typeof row.productId !== "string" || !row.productId.trim() || seen.has(row.productId)) return false;
    seen.add(row.productId);
    if (typeof row.quantity !== "number" || !Number.isSafeInteger(row.quantity) || row.quantity < 1 || row.quantity > OWNER_PRODUCT_QUANTITY_MAX_VALUE) return false;
  }
  return true;
}

export function ownerQuantityConditionNeedsRepair(value: OwnerCondition): boolean {
  return value.type === "qualifyingQuantity" && !Array.isArray(value.productQuantities);
}

export function ownerConditionValid(value: OwnerCondition): boolean {
  const family = ownerMeta(value.type)[4];
  if (ownerHasScope(value.type) && value.scope === "seller" && !validRef(value.seller)) return false;
  if (family === "first") return true;
  if (family === "clock") return /^([01]\d|2[0-3]):[0-5]\d$/.test(value.startTime) && /^([01]\d|2[0-3]):[0-5]\d$/.test(value.endTime);
  if (!ownerOperators(value.type).includes(value.operator)) return false;
  if (family === "reference") {
    if ((value.type === "offer" || value.type === "variant") && value.mode === "dynamic") {
      return ownerSelectorValid(value.selector, value.type, false);
    }
    return validRefs(value.refs, ownerIsSingle(value.operator), value.type==="offer");
  }
  if (family === "history") {
    if (value.history === "days" && (!integer.test(value.days) || !/[1-9]/.test(value.days))) return false;
    if (value.history === "dates" && (!dateValid(value.dateFrom) || !dateValid(value.dateTo) || value.dateFrom > value.dateTo)) return false;
  }
  if ((value.type === "historyAmount" || value.type === "cartAmount") && !validRef(value.currency)) return false;
  if (value.type === "qualifyingQuantity") return ownerProductQuantitiesValid(value.productQuantities);
  if (family === "quantity" && !validRefs(value.refs, false)) return false;
  return ownerNumericValid(value.operator, value.from, value.to, value.type === "historyCount" || value.type === "cartLines");
}
export function ownerConditionClone(value: OwnerCondition): OwnerCondition {
  return structuredClone(value);
}
const opSummaryKeys = { eq: "operatorSummaryEq", ne: "operatorSummaryNe", any: "operatorSummaryAny", all: "operatorSummaryAll", none: "operatorSummaryNone", gt: "operatorSummaryGt", gte: "operatorSummaryGte", lt: "operatorSummaryLt", lte: "operatorSummaryLte", between: "operatorSummaryBetween" } as const;
/** Historical attribute selectors carry original reference identities; labels are display only. */
export function ownerSelectorHasAttribute(node: SelectorNode): boolean {
  return node.kind === "leaf" ? node.field === "attribute" : node.children.some(ownerSelectorHasAttribute);
}
export function ownerSelectorSummary(node:SelectorNode,locale: string):string {

  if(node.kind==="group") return (node.operator==="all"?"AND":node.operator==="any"?"OR":"NOT")+" ("+node.children.map(child=>ownerSelectorSummary(child,locale)).join("؛ ")+")";
  const fieldsKeys = { product: "selectorSummaryProduct", variant: "selectorSummaryVariant", brand: "selectorSummaryBrand", category: "selectorSummaryCategory", seller: "selectorSummarySeller", market: "selectorSummaryMarket", currency: "selectorSummaryCurrency", attribute: "selectorSummaryAttribute", salePrice: "selectorSummarySalePrice" } as const;
  if (node.field === "attribute") {
    const label = (ref: OwnerRef | null | undefined) => ref?.label
      && !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(ref.label)
      ? ref.label : promotionPreviewOwnerText(locale, "unknownValue");
    return [promotionPreviewOwnerText(locale, fieldsKeys.attribute), label(node.attributeSourceProduct),
      label(node.attributeDefinition), promotionPreviewOwnerText(locale, opSummaryKeys[node.operator]),
      node.refs.map(label).join("؛ ")].filter(Boolean).join(" ");
  }
  return [promotionPreviewOwnerText(locale, fieldsKeys[node.field]),promotionPreviewOwnerText(locale, opSummaryKeys[node.operator]),node.field==="salePrice"?[node.from,node.operator==="between"?node.to:"",node.currency?.label].filter(Boolean).join(" – "):referenceSummary(node.refs,locale)].filter(Boolean).join(" ");
}
function referenceSummary(refs:readonly OwnerRef[],locale: string):string {
  const n=refs.length;
  if(n<=2)return refs.map(row=>row.label).join("؛ ");
  return refs.slice(0,2).map(row=>row.label).join("؛ ")+" + "+(n-2).toLocaleString(previewCulture(locale));
}
export function ownerConditionSummary(value: OwnerCondition, locale: string): string {
  const label = ownerConditionLabel(value.type, locale);

  const family=ownerMeta(value.type)[4];
  const scope=ownerHasScope(value.type)?value.scope==="seller"?(value.seller?.label??(promotionPreviewOwnerText(locale, "sellerUnspecified"))):(promotionPreviewOwnerText(locale, "entireStorePlatform")):"";
  const operator=ownerOperators(value.type).length?promotionPreviewOwnerText(locale, opSummaryKeys[value.operator]):"";
  const history=family==="history"?value.history==="all"?(promotionPreviewOwnerText(locale, "allHistory")):value.history==="days"?value.days+(promotionPreviewOwnerText(locale, "pastDays")):[value.dateFrom,value.dateTo].join(" – "):"";
  const quantityKind=family==="quantity"?(value.type==="qualifyingQuantity"
    ? (Array.isArray(value.productQuantities)
      ? value.productQuantities.map(row => `${row.productName || promotionPreviewOwnerText(locale, "unknownValue")}: ${row.quantity ?? (promotionPreviewOwnerText(locale, "unknownValue"))}`).join(" · ")
      : [promotionPreviewOwnerText(locale, "needsRepairLegacyCondition"),
          promotionPreviewOwnerText(locale, value.itemKind === "variant" ? "variant2" : "product")].join(" · "))
    : (value.itemKind==="product"?(promotionPreviewOwnerText(locale, "product")):(promotionPreviewOwnerText(locale, "variant2")))):"";
  const references=referenceSummary(value.refs,locale);
  let detail="";
  if(value.mode==="dynamic"&&(value.type==="offer"||value.type==="variant")) detail=ownerSelectorSummary(value.selector,locale);
  else if(value.type==="clock") detail=[value.startTime,value.endTime].filter(Boolean).join(" – ");
  else if(family==="reference") detail=references;
  else if((value.type!=="qualifyingQuantity"||!Array.isArray(value.productQuantities))&&value.from) detail=[value.from,value.operator==="between"?value.to:"",value.currency?.label,value.type==="cartWeight"?value.weightUnit:""].filter(Boolean).join(" – ");
  const descendants=value.type==="category"&&value.includeDescendants?(promotionPreviewOwnerText(locale, "includingDescendants")):"";
  return [label,scope,history,quantityKind,family==="quantity"&&!value.usesItemScope?references:"",operator,detail,descendants].filter(Boolean).join(" · ");
}

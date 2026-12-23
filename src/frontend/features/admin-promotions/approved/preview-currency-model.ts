/** One base currency for preview authorship; no conversion or runtime evaluation. */
import { previewCampaignRules, type PreviewCampaign } from "./preview-model-campaign.ts";
import { previewFieldMeta, type PreviewConditionNode } from "./preview-model-conditions.ts";
import { ownerNewCondition, type OwnerCondition, type OwnerConditionType, type OwnerRef, type SelectorLeaf, type SelectorNode } from "./preview-owner-conditions.ts";

export const previewCurrencyRef = (code: string): OwnerRef | null => code ? { id: code, label: code, source: "reference" } : null;
export function previewNewConditionInCurrency(type: OwnerConditionType, code: string): OwnerCondition {
  return previewAlignConditionCurrency(ownerNewCondition(type), code);
}
export function previewAlignConditionCurrency(value: OwnerCondition, code: string): OwnerCondition {
  const ref = previewCurrencyRef(code);
  if (value.type === "currency") return { ...value, operator: "eq", refs: ref ? [ref] : [] };
  if (value.type === "historyAmount" || value.type === "cartAmount") {
    // Different units must never silently reinterpret an authored amount.
    return { ...value, currency: ref, ...(value.currency?.id !== code ? { from: "", to: "" } : {}) };
  }
  return value;
}
export function previewAlignSelectorCurrency(value: SelectorLeaf, code: string): SelectorLeaf {
  const ref = previewCurrencyRef(code);
  if (value.field === "currency") return { ...value, operator: "eq", refs: ref ? [ref] : [] };
  if (value.field === "salePrice") return { ...value, currency: ref, ...(value.currency?.id !== code ? { from: "", to: "" } : {}) };
  return value;
}
export function previewOwnerCurrencyMismatch(value: OwnerCondition, code: string): boolean {
  if (value.type === "currency") return !code || value.operator !== "eq" || value.refs.length !== 1 || value.refs[0]?.id !== code;
  if (value.type === "historyAmount" || value.type === "cartAmount") return !code || value.currency?.id !== code;
  return false;
}
export function previewSelectorCurrencyMismatch(value: SelectorNode, code: string): boolean {
  if (value.kind === "group") return value.children.some(child => previewSelectorCurrencyMismatch(child, code));
  if (value.field === "currency") return !code || value.operator !== "eq" || value.refs.length !== 1 || value.refs[0]?.id !== code;
  if (value.field === "salePrice") return !code || value.currency?.id !== code;
  return false;
}
function selectorUsesCurrency(value: SelectorNode): boolean {
  return value.kind === "group" ? value.children.some(selectorUsesCurrency) : value.field === "currency" || value.field === "salePrice";
}
export function previewConditionUsesCurrency(node: PreviewConditionNode): boolean {
  if (node.kind === "group") return node.children.some(previewConditionUsesCurrency);
  if (!node.ownerCondition) return node.field === "currency" || previewFieldMeta(node.field).unit === "money";
  const value = node.ownerCondition;
  return value.type === "currency" || value.type === "historyAmount" || value.type === "cartAmount"
    || ((value.type === "offer" || value.type === "variant") && value.mode === "dynamic" && selectorUsesCurrency(value.selector));
}
export function previewConditionCurrencyMismatch(node: PreviewConditionNode, code: string): boolean {
  if (node.kind === "group") return node.children.some(child => previewConditionCurrencyMismatch(child, code));
  if (node.ownerCondition) {
    const value = node.ownerCondition;
    return previewOwnerCurrencyMismatch(value, code)
      || ((value.type === "offer" || value.type === "variant") && value.mode === "dynamic" && previewSelectorCurrencyMismatch(value.selector, code));
  }
  if (node.field !== "currency") return false;
  return !code || node.operator !== "eq" || node.value.kind !== "enum" || node.value.value !== code;
}
export function previewCampaignCurrencyLocked(campaign: PreviewCampaign): boolean {
  return Boolean(campaign.currencyCode ?? "IRR") && previewCampaignRules(campaign).some(rule => previewConditionUsesCurrency(rule.condition));
}
export function previewCampaignCurrencyMismatch(campaign: PreviewCampaign): boolean {
  return previewCampaignRules(campaign).some(rule => previewConditionCurrencyMismatch(rule.condition, campaign.currencyCode ?? "IRR"));
}

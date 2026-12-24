import type { PreviewConditionNode, PreviewLocale } from "./preview-model.ts";
import { legacyApprovedCatalog } from "./catalog.ts";
import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import { ownerConditionSummary } from "./preview-owner-conditions.ts";
import { previewFactLabel, previewOperatorLabel, previewOptionLabel, type PreviewMessages } from "./preview-i18n.ts";

export function describeCondition(node: PreviewConditionNode, locale: PreviewLocale, messages: PreviewMessages, catalog: ApprovedCatalogSnapshot = legacyApprovedCatalog()): string {
  const { previewFieldOptions } = catalog;
  if (node.kind === "predicate") {
    if(node.ownerCondition)return ownerConditionSummary(node.ownerCondition,locale);
    const field = previewFactLabel(node.field, locale);
    const operator = previewOperatorLabel(node.operator, locale);
    const value = node.value;
    if (value.kind === "set") {
      const labels = value.values.map((item) => {
        const option = previewFieldOptions(node.field).find((row) => row.id === item);
        return option ? previewOptionLabel(option.labels, locale) : messages.dash;
      });
      return `${field} ${operator} ${labels.length > 0 ? labels.slice(0,3).join("، ") + (labels.length > 3 ? " …" : "") : messages.dash}`;
    }
    if (value.kind === "number") {
      return `${field} ${operator} ${value.from ?? messages.dash}${value.to === null ? "" : ` … ${value.to}`}`;
    }
    if (value.kind === "boolean") return `${field} ${operator} ${value.value ? messages.yes : messages.no}`;
    const option = previewFieldOptions(node.field).find((row) => row.id === value.value);
    return `${field} ${operator} ${option ? previewOptionLabel(option.labels, locale) : messages.dash}`;
  }
  if (node.children.length === 0) return `${messages[node.operator === "all" ? "opAll" : node.operator === "any" ? "opAny" : "opNot"]} (${messages.dash})`;
  const parts = node.children.map((child) => describeCondition(child, locale, messages, catalog));
  if (node.operator === "not") return `${messages.opNot} (${parts[0]})`;
  return `${messages[node.operator === "all" ? "opAll" : node.operator === "any" ? "opAny" : "opNot"]} (${parts.join(node.operator === "all" ? " ∧ " : " ∨ ")})`;
}

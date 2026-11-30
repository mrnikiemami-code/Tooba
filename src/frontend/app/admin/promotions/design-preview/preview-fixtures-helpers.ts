/**
 * TOOBA-PROMOTION-P0 — کمک‌سازنده‌های داخلی fixture (shared بین campaigns/templates).
 * این ماژول عمومی نیست و از barrel دوباره صادر نمی‌شود.
 */
import type {
  PreviewConditionNode,
  PreviewFactField,
  PreviewFundingSplit,
  PreviewPredicate,
  PreviewReward,
} from "./preview-model.ts";

export const predicate = (
  id: string,
  field: PreviewFactField,
  operator: PreviewPredicate["operator"],
  value: PreviewPredicate["value"],
): PreviewPredicate => ({ kind: "predicate", id, field, operator, value });

export const allOf = (id: string, children: PreviewConditionNode[]): PreviewConditionNode => ({
  kind: "group",
  id,
  operator: "all",
  children,
});

export const setValue = (values: string[]): PreviewPredicate["value"] => ({ kind: "set", values });
export const numberValue = (from: number | null, to: number | null = null): PreviewPredicate["value"] => ({
  kind: "number",
  from,
  to,
});
export const enumValue = (value: string): PreviewPredicate["value"] => ({ kind: "enum", value });

/** Omit توزیعی روی union؛ بدون آن، فیلدهای اختصاصی هر variant از بین می‌روند. */
export type DistributiveOmit<T, K extends PropertyKey> = T extends unknown ? Omit<T, K> : never;

export const reward = (
  base: DistributiveOmit<PreviewReward, "funding"> & { id: string; funding: PreviewFundingSplit },
): PreviewReward => base as PreviewReward;

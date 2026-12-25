import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

const SAMPLE_SHIPPING_METHODS = [
  { id: "express", labels: { "lang-fa": "پست پیشتاز", "lang-en": "Express post", "lang-ru": "Экспресс-почта" } },
  { id: "standard", labels: { "lang-fa": "پست عادی", "lang-en": "Standard post", "lang-ru": "Обычная почта" } },
  { id: "pickup", labels: { "lang-fa": "تحویل حضوری", "lang-en": "Pickup", "lang-ru": "Самовывоз" } },
];

/** The explicit preview is the sole consumer of the sample shipping methods. */
export function previewShippingMethodEntries(catalog: ApprovedCatalogSnapshot) {
  return catalog.operational ? catalog.previewFieldOptions("shippingMethod") : SAMPLE_SHIPPING_METHODS;
}

export function operationalShippingSelectionValid(reward: Extract<PreviewReward, { kind: "shipping" }>, catalog: ApprovedCatalogSnapshot): boolean {
  if (!catalog.operational) return true;
  const mode = reward.design?.methodMode ?? (reward.targetMethods.length ? "selected" : "all");
  if (mode === "all") return true;
  const available = new Set(previewShippingMethodEntries(catalog).map(row => row.id));
  return reward.targetMethods.length > 0 && reward.targetMethods.every(id => available.has(id));
}

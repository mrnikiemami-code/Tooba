/** Isolated DESIGN PREVIEW data. No catalog ID, authorization, stock, valuation or funding claim. */
import { createGiftHarnessSelectionAdapter, previewGiftOfferKey, previewGiftBundleKey, type PreviewGiftCandidate, type PreviewGiftOfferCandidate } from "./preview-gift-candidates.ts";

const names = [
  ["شامپو", "Shampoo", "Шампунь"],
  ["صابون", "Soap", "Мыло"],
  ["مسواک", "Toothbrush", "Зубная щётка"],
  ["حوله", "Towel", "Полотенце"],
  ["کرم دست", "Hand cream", "Крем для рук"],
  ["چای", "Tea", "Чай"],
  ["دفتر یادداشت", "Notebook", "Блокнот"],
  ["خودکار", "Pen", "Ручка"],
] as const;
const bundleNames = [
  ["بسته بهداشتی", "Personal care bundle", "Набор ухода"],
  ["بسته پذیرایی", "Refreshment bundle", "Подарочный чайный набор"],
  ["بسته نوشت‌افزار", "Stationery bundle", "Канцелярский набор"],
] as const;

export function createGiftDesignSampleAdapter(culture: string) {
  const language = culture.toLowerCase().startsWith("fa") ? 0 : culture.toLowerCase().startsWith("ru") ? 2 : 1;
  const fmt = new Intl.NumberFormat(language === 0 ? "fa-IR" : culture, {useGrouping:false});
  const sample = ["نمونه", "Sample", "Пример"][language]!;
  const seller = ["تأمین‌کننده نمونه", "Sample supplier", "Учебный поставщик"][language]!;
  const variant = ["مدل", "Variant", "Вариант"][language]!;
  const weighted = ["وزنی (کیلوگرم)", "By weight (kg)", "Весовой (кг)"][language]!;
  const offers: PreviewGiftOfferCandidate[] = Array.from({ length: 32 }, (_, i) => {
    const offerId = "design-sample-offer-" + (i + 1);
    return {
      kind: "offer", key: previewGiftOfferKey(offerId), offerId,
      productTitle: sample + " — " + names[i % names.length]![language],
      variantLabel: (i % names.length === 5 ? weighted : variant) + " " + fmt.format(Math.floor(i / names.length) + 1),
      sellerId: "design-sample-supplier-" + (i % 3 + 1), sellerName: seller + " " + fmt.format(i % 3 + 1),
      capability: "gift-only", authorization: "authorized", availability: "unknown", quantityPrecision: i % names.length === 5 ? 2 : 0,
    };
  });
  const bundles: PreviewGiftCandidate[] = Array.from({ length: 24 }, (_, i) => {
    const bundleId = "design-sample-bundle-" + (i + 1);
    return {
      kind: "bundle", key: previewGiftBundleKey(bundleId, 1), bundleId, bundleRevision: 1,
      productTitle: sample + " — " + bundleNames[i % bundleNames.length]![language] + " " + fmt.format(Math.floor(i / bundleNames.length) + 1),
      sellerId: "design-sample-supplier-1", sellerName: seller + " " + fmt.format(1),
      capability: "gift-only", authorization: "authorized", availability: "unknown",
      components: [0, 1].map(offset => ({ offerId: offers[(i + offset) % offers.length]!.offerId, quantity: 1, availability: "unknown" as const })),
    };
  });
  // The existing harness marks EVERY item. Normal benefit save/review/evaluation reject that marker.
  return createGiftHarnessSelectionAdapter([...offers, ...bundles]);
}

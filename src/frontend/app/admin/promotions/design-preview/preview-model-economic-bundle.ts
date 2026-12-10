/**
 * TOOBA-S11-A — مدل «بستهٔ اقتصادی پرداختی» (P14) برای پیش‌نمایش طراحی.
 *
 * این مدل از پک هدیه (GiftBundle) و از بستهٔ SKU کاتالوگ جدا است: قیمت مجموعه به
 * چند Offer با مقدار و واحد، شکل همه/انتخاب N، تکرار و سیاست‌های باز مالک.
 * محاسبه صرفاً پیش‌نمایش است؛ هیچ ذخیره، رزرو، مالیات یا اجرای مالی ندارد.
 */
import { previewAllocate } from "./preview-model-money.ts";

export const PREVIEW_BUNDLE_CURRENCY = "IRR";
export const PREVIEW_BUNDLE_UNITS = ["piece", "kg"] as const;
export type PreviewBundleUnit = (typeof PREVIEW_BUNDLE_UNITS)[number];

export type PreviewBundleAvailability = "available" | "unavailable" | "unknown";

export type PreviewBundleComponent = {
  id: string;
  offerId: string;
  quantity: number;
  unit: PreviewBundleUnit;
  unitPriceMinor: number;
  /** مقدار حاضر در سبد نمونه برای نمایش تکرار/ناقص‌بودن؛ نه دادهٔ واقعی. */
  cartQuantity: number;
  availability: PreviewBundleAvailability;
};

export type PreviewEconomicBundle = {
  id: string;
  currency: typeof PREVIEW_BUNDLE_CURRENCY;
  components: PreviewBundleComponent[];
  priceMinor: number;
  completeness: "all-of" | "choose-n";
  chooseCount: number | null;
  repeatMode: "once" | "per-set";
  repeatCap: number | null;
  /** عنوان نمایشی مشتری‌رو، کلید = شناسهٔ پایدار زبان در رجیستری؛ فیلدهای اقتصادی ترجمه نمی‌شوند. */
  displayTitles: Record<string, string>;
  /** اجزایی که در بستهٔ فعال دیگری هم هستند (نمونهٔ تصمیم باز). */
  overlappingOfferIds: string[];
};

export type PreviewBundleIssueCode =
  | "no-components" | "duplicate-offer" | "invalid-quantity" | "invalid-price" | "price-not-lower"
  | "incomplete" | "unavailable-component" | "choose-invalid" | "overlap" | "mixed-seller"
  | "repeat-cap-invalid" | "choose-repeat-unresolved";

export type PreviewBundleIssue = { code: PreviewBundleIssueCode; componentId?: string };

export type PreviewBundleEvaluation = {
  normalTotalMinor: number;
  priceMinor: number;
  perSetDiscountMinor: number;
  complete: boolean;
  matchedComponents: number;
  requiredComponents: number;
  appliedSets: number;
  totalDiscountMinor: number;
  allocations: Array<{ componentId: string; offerId: string; amountMinor: number }>;
  sellers: string[];
  issues: PreviewBundleIssue[];
};

export function previewDefaultEconomicBundle(): PreviewEconomicBundle {
  return {
    id: "bundle-sample",
    currency: PREVIEW_BUNDLE_CURRENCY,
    components: [
      // نمونهٔ توضیحی: ۱۰۰٬۰۰۰ + ۵۰٬۰۰۰ + ۸۰٬۰۰۰ = ۲۳۰٬۰۰۰ → بسته ۱۸۰٬۰۰۰ → تخفیف ۵۰٬۰۰۰
      { id: "c-1", offerId: "offer-1", quantity: 1, unit: "piece", unitPriceMinor: 100_000, cartQuantity: 1, availability: "available" },
      { id: "c-2", offerId: "offer-3", quantity: 1, unit: "piece", unitPriceMinor: 50_000, cartQuantity: 1, availability: "available" },
      { id: "c-3", offerId: "offer-5", quantity: 1, unit: "kg", unitPriceMinor: 80_000, cartQuantity: 1, availability: "available" },
    ],
    priceMinor: 180_000,
    completeness: "all-of",
    chooseCount: null,
    repeatMode: "once",
    repeatCap: null,
    displayTitles: {},
    overlappingOfferIds: [],
  };
}

export function previewNewBundleComponent(index: number, offerId = "offer-1"): PreviewBundleComponent {
  return { id: `c-${index}`, offerId, quantity: 1, unit: "piece", unitPriceMinor: 0, cartQuantity: 1, availability: "available" };
}

/** ارزیابی صرفاً طراحی؛ `sellers` از کاتالوگ نمونهٔ داده‌شده خوانده می‌شود. */
export function previewEvaluateEconomicBundle(
  bundle: PreviewEconomicBundle,
  offerSellers: Readonly<Record<string, string>> = {},
): PreviewBundleEvaluation {
  const issues: PreviewBundleIssue[] = [];
  const components = bundle.components;
  const normalTotalMinor = components.reduce((sum, item) => sum + Math.max(0, item.quantity) * Math.max(0, item.unitPriceMinor), 0);
  const perSetDiscountMinor = Math.max(0, normalTotalMinor - bundle.priceMinor);
  const distinctOffers = new Set(components.map((item) => item.offerId).filter(Boolean));

  if (components.length === 0) issues.push({ code: "no-components" });
  if (components.some((item) => !Number.isFinite(item.quantity) || item.quantity <= 0)) issues.push({ code: "invalid-quantity" });
  if (!Number.isFinite(bundle.priceMinor) || bundle.priceMinor < 0) issues.push({ code: "invalid-price" });
  if (normalTotalMinor > 0 && perSetDiscountMinor === 0) issues.push({ code: "price-not-lower" });
  if (distinctOffers.size !== components.filter((item) => item.offerId).length) issues.push({ code: "duplicate-offer" });
  if (bundle.repeatMode === "per-set" && bundle.repeatCap !== null && (!Number.isInteger(bundle.repeatCap) || bundle.repeatCap < 1))
    issues.push({ code: "repeat-cap-invalid" });

  const matched = components.filter((item) => item.cartQuantity >= item.quantity && item.quantity > 0);
  const complete = bundle.completeness === "all-of"
    ? components.length > 0 && matched.length === components.length
    : components.length > 0 && bundle.chooseCount !== null && Number.isInteger(bundle.chooseCount)
      && bundle.chooseCount >= 1 && bundle.chooseCount <= distinctOffers.size && matched.length >= bundle.chooseCount;
  if (bundle.completeness === "choose-n" && !complete && components.length > 0) issues.push({ code: "choose-invalid" });
  if (components.length > 0 && !complete) issues.push({ code: "incomplete" });
  if (components.some((item) => item.availability !== "available")) issues.push({ code: "unavailable-component" });
  if (components.some((item) => bundle.overlappingOfferIds.includes(item.offerId))) issues.push({ code: "overlap" });

  const sellers = [...new Set(components.map((item) => offerSellers[item.offerId]).filter((value): value is string => Boolean(value)))];
  if (sellers.length > 1) issues.push({ code: "mixed-seller" });

  let appliedSets = 0;
  if (complete) {
    if (bundle.repeatMode === "once") appliedSets = 1;
    else if (bundle.completeness === "choose-n") {
      // مقدار و تکرار در حالت انتخاب N هنوز تصمیم مالک است؛ تکرار ادعا نمی‌شود.
      appliedSets = 1;
      issues.push({ code: "choose-repeat-unresolved" });
    } else {
      appliedSets = Math.min(...components.map((item) => Math.floor(item.cartQuantity / item.quantity)));
      if (bundle.repeatCap !== null && bundle.repeatCap >= 1) appliedSets = Math.min(appliedSets, bundle.repeatCap);
    }
  }

  const allocationParts = previewAllocate(perSetDiscountMinor, components.map((item) => Math.max(0, item.quantity) * Math.max(0, item.unitPriceMinor)));
  const allocations = components.map((item, index) => ({ componentId: item.id, offerId: item.offerId, amountMinor: allocationParts[index] ?? 0 }));

  return {
    normalTotalMinor,
    priceMinor: bundle.priceMinor,
    perSetDiscountMinor,
    complete,
    matchedComponents: matched.length,
    requiredComponents: bundle.completeness === "choose-n" ? bundle.chooseCount ?? 0 : components.length,
    appliedSets: complete ? appliedSets : 0,
    totalDiscountMinor: complete ? perSetDiscountMinor * appliedSets : 0,
    allocations,
    sellers,
    issues,
  };
}

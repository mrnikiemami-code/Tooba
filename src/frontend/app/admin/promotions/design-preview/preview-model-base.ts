/**
 * TOOBA-PROMOTION-P0 — پایه‌های مشترک مدل ناب پیش‌نمایش (واحد پول، قلاب مقیاس، متن localized).
 * داده و کمک‌تابع ناب؛ بدون UI، شبکه یا ذخیره‌سازی.
 */

/** ارز نمونه از context فروشگاه؛ در پیش‌نمایش قابل ویرایش نیست. */
export const PREVIEW_STORE_CURRENCY = "IRR";

/** ساعت مرجع ثابت برای شبیه‌سازی؛ هیچ `new Date()` در مدل نیست تا نتیجه تکرارپذیر بماند. */
export const PREVIEW_NOW_ISO = "2026-11-30T12:00:00Z";

/**
 * قلاب‌های مقیاس (فقط طراحی). این اعداد سقف منطقی دامنه‌اند و هیچ کاتالوگ واقعی
 * در پیش‌نمایش ساخته نمی‌شود؛ انتخاب‌گر باید صفحه‌ای/محدود بماند.
 */
export const PREVIEW_SCALE = {
  sellers: 1_000,
  distinctProducts: 500_000,
  campaignTargets: 500_000,
  storefrontBatch: 40,
  checkoutMaxLines: 20,
  defaultChoiceLimit: 20,
  maxChoiceLimit: 50,
  adminPageSizes: [25, 50, 100],
} as const;

/** صفحهٔ محدود انتخاب‌گر؛ هرگز کل کاتالوگ را در حافظه نمی‌آورد. */
export type PreviewBoundedChoicePage<T> = {
  items: T[];
  /** تعداد منطقی کل (ممکن است بزرگ‌تر از items باشد و materialize نشود). */
  totalLogical: number;
  offset: number;
  limit: number;
  truncated: boolean;
};

export function previewBoundedChoicePage<T>(
  source: readonly T[],
  offset: number,
  limit: number,
  totalLogical = source.length,
): PreviewBoundedChoicePage<T> {
  const safeLimit = Math.max(0, Math.min(Math.trunc(limit), PREVIEW_SCALE.maxChoiceLimit));
  const safeOffset = Math.max(0, Math.trunc(offset));
  const items = source.slice(safeOffset, safeOffset + safeLimit);
  return {
    items,
    totalLogical: Math.max(source.length, totalLogical),
    offset: safeOffset,
    limit: safeLimit,
    truncated: safeOffset + items.length < Math.max(source.length, totalLogical),
  };
}

export type PreviewLocalizedText = Readonly<Record<string, string>>;

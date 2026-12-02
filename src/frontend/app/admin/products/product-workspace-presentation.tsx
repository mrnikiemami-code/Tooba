import type { ProductTranslationView, ProductWorkspaceView } from "../workspace-model";
import { formatQuantityDisplay } from "../../../lib/quantity-display";
import { formatOptionalDecimal } from "../product-physical-specification";

export function money(amount: number | undefined, currency: string | undefined): string {
  if (amount == null) {
    return "—";
  }
  const digits = new Intl.NumberFormat("fa-IR").format(amount);
  return currency === "IRR" ? `${digits} ریال` : `${digits} ${currency ?? ""}`.trim();
}

export function statusTone(status: string): "success" | "warning" | "neutral" | "danger" {
  if (status === "Published" || status === "Active") return "success";
  if (status === "Draft") return "warning";
  if (status === "Archived") return "neutral";
  return "neutral";
}

export function sortedMedia(media: ProductWorkspaceView["media"]) {
  return [...media].sort((a, b) => {
    if (a.primary !== b.primary) return a.primary ? -1 : 1;
    return (a.displayOrder ?? 0) - (b.displayOrder ?? 0);
  });
}

export function categoryLabel(view: ProductWorkspaceView): string {
  return view.categoryPath || view.categoryNames.join(" › ") || "بدون دسته";
}

export function resolveTranslation(
  view: ProductWorkspaceView,
  locale: string,
): ProductTranslationView | undefined {
  const list = view.translations ?? [];
  return (
    list.find((t) => t.locale === locale) ??
    list.find((t) => t.locale.startsWith(locale.split("-")[0] ?? locale))
  );
}

export interface GeneralDraft {
  slug: string;
  categoryId: string | null;
  brandId: string | null;
  slugTouched: boolean;
  unitOfMeasureId: string;
  quantityDecimalPlaces: string;
  quantityStep: string;
  weightGrams: string;
  lengthCentimeters: string;
  widthCentimeters: string;
  heightCentimeters: string;
}

export function draftFromView(view: ProductWorkspaceView): GeneralDraft {
  return {
    slug: view.slug ?? view.seo.slugSeam ?? "",
    categoryId: view.primaryCategoryId ?? null,
    brandId: view.brandId ?? null,
    slugTouched: true,
    unitOfMeasureId: view.unitOfMeasureId ?? view.units?.[0]?.unitOfMeasureId ?? "",
    quantityDecimalPlaces: String(view.quantityDecimalPlaces ?? 0),
    quantityStep: view.quantityStep == null ? "" : formatQuantityDisplay(view.quantityStep, 6),
    weightGrams: formatOptionalDecimal(view.weightGrams),
    lengthCentimeters: formatOptionalDecimal(view.lengthCentimeters),
    widthCentimeters: formatOptionalDecimal(view.widthCentimeters),
    heightCentimeters: formatOptionalDecimal(view.heightCentimeters),
  };
}

export function formatReadinessWarningFa(item: string): string {
  switch (item) {
    case "seo-incomplete":
      return "عنوان جستجو یا نشانی صفحه ناقص است";
    case "no-price":
      return "قیمت فروشنده ثبت نشده است";
    case "no-inventory":
      return "موجودی قابل‌فروش وجود ندارد";
    case "no-active-offer":
      return "پیشنهاد فروشندهٔ فعالی ثبت نشده است";
    default:
      return item;
  }
}
export function SummaryCard({ label, value, ltr }: { label: string; value: string; ltr?: boolean }) {
  return (
    <div className="rounded-ds border border-border bg-surface p-3">
      <p className="text-sm text-muted">{label}</p>
      <p className="mt-1 text-base font-semibold" dir={ltr ? "ltr" : undefined}>
        {value}
      </p>
    </div>
  );
}


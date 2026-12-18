/**
 * TOOBA-PROMOTION-P0 — کاتالوگ هدف‌ها و انتخاب‌گرهای صفحه‌ای پیش‌نمایش.
 */
import { PREVIEW_SCALE, previewBoundedChoicePage } from "./preview-model-base.ts";
import type { PreviewBoundedChoicePage, PreviewLocalizedText } from "./preview-model-base.ts";
import type { PreviewFactField } from "./preview-model-conditions.ts";

/* ————————————————————— کاتالوگ هدف‌ها (انتخاب‌گرهای درخت شرط) ————————————————————— */

export type PreviewCatalogEntry = {
  id: string;
  labels: PreviewLocalizedText;
};

export const PREVIEW_SELLERS: readonly PreviewCatalogEntry[] = [
  { id: "seller-1", labels: { "lang-fa": "دیجی‌کالای نمونه", "lang-en": "Sample Marketplace Seller" } },
  { id: "seller-2", labels: { "lang-fa": "فروشگاه آفتاب", "lang-en": "Aftab Store" } },
];

export const PREVIEW_MEMBERSHIP_LEVELS: readonly PreviewCatalogEntry[] = [
  { id: "bronze", labels: { "lang-fa": "برنز", "lang-en": "Bronze" } },
  { id: "silver", labels: { "lang-fa": "نقره‌ای", "lang-en": "Silver" } },
  { id: "gold", labels: { "lang-fa": "طلایی", "lang-en": "Gold" } },
];

export const PREVIEW_CUSTOMER_GROUPS: readonly PreviewCatalogEntry[] = [
  { id: "retail", labels: { "lang-fa": "خرده‌فروشی", "lang-en": "Retail" } },
  { id: "wholesale", labels: { "lang-fa": "عمده‌فروشی", "lang-en": "Wholesale" } },
  { id: "vip", labels: { "lang-fa": "مشتریان ویژه", "lang-en": "VIP customers" } },
];

export const PREVIEW_CATEGORIES: readonly PreviewCatalogEntry[] = [
  { id: "cat-fashion", labels: { "lang-fa": "مد و پوشاک", "lang-en": "Fashion" } },
  { id: "cat-digital", labels: { "lang-fa": "کالای دیجیتال", "lang-en": "Digital goods" } },
  { id: "cat-books", labels: { "lang-fa": "کتاب و لوازم‌التحریر", "lang-en": "Books & stationery" } },
  { id: "cat-office", labels: { "lang-fa": "تجهیزات اداری", "lang-en": "Office equipment" } },
];

export const PREVIEW_BRANDS: readonly PreviewCatalogEntry[] = [
  { id: "brand-a", labels: { "lang-fa": "آرمان", "lang-en": "Arman" } },
  { id: "brand-b", labels: { "lang-fa": "بهار", "lang-en": "Bahar" } },
  { id: "brand-c", labels: { "lang-fa": "چاپ‌گستر", "lang-en": "Chapgostar" } },
  { id: "brand-d", labels: { "lang-fa": "دانش", "lang-en": "Danesh" } },
  { id: "brand-e", labels: { "lang-fa": "کاغذ پارس", "lang-en": "Pars Paper" } },
];

export type PreviewOfferEntry = PreviewCatalogEntry & {
  categoryId: string;
  brandId: string;
  sellerPartyId: string;
  unitPriceMinor: number;
};

export const PREVIEW_OFFERS: readonly PreviewOfferEntry[] = [
  {
    id: "offer-1",
    labels: { "lang-fa": "کفش ورزشی آرمان مدل ۲۱", "lang-en": "Arman Sport Shoe 21" },
    categoryId: "cat-fashion",
    brandId: "brand-a",
    sellerPartyId: "seller-1",
    unitPriceMinor: 4_900_000,
  },
  {
    id: "offer-2",
    labels: { "lang-fa": "هدفون بی‌سیم بهار", "lang-en": "Bahar Wireless Headphones" },
    categoryId: "cat-digital",
    brandId: "brand-b",
    sellerPartyId: "seller-2",
    unitPriceMinor: 3_200_000,
  },
  {
    id: "offer-3",
    labels: { "lang-fa": "پرینتر لیزری چاپ‌گستر", "lang-en": "Chapgostar Laser Printer" },
    categoryId: "cat-digital",
    brandId: "brand-c",
    sellerPartyId: "seller-1",
    unitPriceMinor: 2_400_000,
  },
  {
    id: "offer-4",
    labels: { "lang-fa": "کتاب مبانی طراحی", "lang-en": "Book: Design Foundations" },
    categoryId: "cat-books",
    brandId: "brand-d",
    sellerPartyId: "seller-2",
    unitPriceMinor: 400_000,
  },
  {
    id: "offer-5",
    labels: { "lang-fa": "کاغذ A4 بستهٔ ۵۰۰ برگ", "lang-en": "A4 Paper, 500 sheets" },
    categoryId: "cat-office",
    brandId: "brand-e",
    sellerPartyId: "seller-1",
    unitPriceMinor: 300_000,
  },
];

export const PREVIEW_ORGANIZATIONS: readonly PreviewCatalogEntry[] = [
  { id: "org-1", labels: { "lang-fa": "شرکت راه‌سازان", "lang-en": "Rahsazan Co." } },
  { id: "org-2", labels: { "lang-fa": "ادارهٔ نمونه", "lang-en": "Sample Public Office" } },
];

/** گزینه‌های پایدار هر فیلد درخت شرط؛ کلید = شناسهٔ فیلد، برچسب = fa/en. */
export const PREVIEW_FIELD_OPTIONS: Partial<Record<PreviewFactField, readonly PreviewCatalogEntry[]>> = {
  offerId: PREVIEW_OFFERS,
  variantId: [
    { id: "variant-1", labels: { "lang-fa": "سایز ۴۰", "lang-en": "Size 40" } },
    { id: "variant-2", labels: { "lang-fa": "سایز ۴۲", "lang-en": "Size 42" } },
    { id: "variant-3", labels: { "lang-fa": "رنگ مشکی", "lang-en": "Black" } },
  ],
  categoryId: PREVIEW_CATEGORIES,
  brandId: PREVIEW_BRANDS,
  sellerPartyId: PREVIEW_SELLERS,
  organizationPartyId: PREVIEW_ORGANIZATIONS,
  couponCode: [
    { id: "TOOBA15", labels: { "lang-fa": "TOOBA15", "lang-en": "TOOBA15" } },
    { id: "TOOBA10", labels: { "lang-fa": "TOOBA10", "lang-en": "TOOBA10" } },
    { id: "FREESHIP", labels: { "lang-fa": "FREESHIP", "lang-en": "FREESHIP" } },
    { id: "WELCOME", labels: { "lang-fa": "WELCOME", "lang-en": "WELCOME" } },
  ],
  market: [
    { id: "iran", labels: { "lang-fa": "ایران", "lang-en": "Iran" } },
    { id: "uae", labels: { "lang-fa": "امارات", "lang-en": "UAE" } },
  ],
  salesChannel: [
    { id: "web", labels: { "lang-fa": "وب", "lang-en": "Web" } },
    { id: "app", labels: { "lang-fa": "اپلیکیشن", "lang-en": "Mobile app" } },
    { id: "pos", labels: { "lang-fa": "فروش حضوری", "lang-en": "In-store" } },
  ],
  currency: [
    { id: "IRR", labels: { "lang-fa": "ریال", "lang-en": "IRR" } },
    { id: "AED", labels: { "lang-fa": "درهم", "lang-en": "AED" } },
  ],
  customerSegment: [
    { id: "new", labels: { "lang-fa": "مشتری تازه", "lang-en": "New customer" } },
    { id: "returning", labels: { "lang-fa": "مشتری بازگشتی", "lang-en": "Returning" } },
    { id: "vip", labels: { "lang-fa": "مشتری ویژه", "lang-en": "VIP" } },
    { id: "b2b", labels: { "lang-fa": "خرید سازمانی", "lang-en": "B2B" } },
  ],
  membershipTier: [
    { id: "basic", labels: { "lang-fa": "عضو پایه", "lang-en": "Basic member" } },
    { id: "silver", labels: { "lang-fa": "عضو نقره‌ای", "lang-en": "Silver member" } },
    { id: "gold", labels: { "lang-fa": "عضو طلایی", "lang-en": "Gold member" } },
  ],
  shippingMethod: [
    { id: "express", labels: { "lang-fa": "پست پیشتاز", "lang-en": "Express post" } },
    { id: "standard", labels: { "lang-fa": "پست عادی", "lang-en": "Standard post" } },
    { id: "pickup", labels: { "lang-fa": "تحویل حضوری", "lang-en": "Pickup" } },
  ],
  paymentMethod: [
    { id: "wallet", labels: { "lang-fa": "کیف پول", "lang-en": "Wallet" } },
    { id: "online", labels: { "lang-fa": "پرداخت اینترنتی", "lang-en": "Online gateway" } },
    { id: "bank-transfer", labels: { "lang-fa": "حوالهٔ بانکی", "lang-en": "Bank transfer" } },
    { id: "cod", labels: { "lang-fa": "پرداخت در محل", "lang-en": "Cash on delivery" } },
  ],
  dayOfWeek: [
    { id: "sat", labels: { "lang-fa": "شنبه", "lang-en": "Saturday" } },
    { id: "sun", labels: { "lang-fa": "یکشنبه", "lang-en": "Sunday" } },
    { id: "mon", labels: { "lang-fa": "دوشنبه", "lang-en": "Monday" } },
    { id: "tue", labels: { "lang-fa": "سه‌شنبه", "lang-en": "Tuesday" } },
    { id: "wed", labels: { "lang-fa": "چهارشنبه", "lang-en": "Wednesday" } },
    { id: "thu", labels: { "lang-fa": "پنجشنبه", "lang-en": "Thursday" } },
    { id: "fri", labels: { "lang-fa": "جمعه", "lang-en": "Friday" } },
  ],
};

export function previewFieldOptions(field: PreviewFactField): readonly PreviewCatalogEntry[] {
  return PREVIEW_FIELD_OPTIONS[field] ?? [];
}

export function previewOffer(offerId: string): PreviewOfferEntry | undefined {
  return PREVIEW_OFFERS.find((offer) => offer.id === offerId);
}

function previewMatchesLabel(entry: PreviewCatalogEntry, query: string): boolean {
  const needle = query.trim().toLowerCase();
  if (needle.length === 0) return true;
  return (
    entry.id.toLowerCase().includes(needle) ||
    (entry.labels["lang-fa"] ?? "").toLowerCase().includes(needle) ||
    (entry.labels["lang-en"] ?? "").toLowerCase().includes(needle)
  );
}

/**
 * صفحهٔ جستجوی محدود برای انتخاب‌گرهای پرشمار. کل فهرست هرگز materialize نمی‌شود؛
 * `totalLogical` می‌تواند عدد بزرگ طراحی (۵۰۰٬۰۰۰ محصول) باشد.
 */
export function previewSearchChoicePage(
  source: readonly PreviewCatalogEntry[],
  query: string,
  offset = 0,
  limit: number = PREVIEW_SCALE.defaultChoiceLimit,
  totalLogical?: number,
): PreviewBoundedChoicePage<PreviewCatalogEntry> {
  const matches = source.filter((entry) => previewMatchesLabel(entry, query));
  return previewBoundedChoicePage(matches, offset, limit, totalLogical ?? matches.length);
}

/** صفحهٔ محدود Offers برای انتخاب‌گر مشترک؛ شمارش منطقی از قلاب مقیاس می‌آید. */
export function previewOfferChoicePage(
  query: string,
  offset = 0,
  limit: number = PREVIEW_SCALE.defaultChoiceLimit,
): PreviewBoundedChoicePage<PreviewOfferEntry> {
  const matches = PREVIEW_OFFERS.filter((entry) => previewMatchesLabel(entry, query));
  return previewBoundedChoicePage(matches, offset, limit, PREVIEW_SCALE.distinctProducts);
}

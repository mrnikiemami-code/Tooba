"use client";

/**
 * Bounded, local-only Offer selector fixtures for the promotion design preview.
 * These rows deliberately do not call Offer/Catalog/Pricing APIs.
 */
import { previewLanguage } from "./preview-model-language.ts";
import type { OwnerRef, SelectorField } from "./preview-owner-conditions.ts";

export type PreviewOfferRow = OwnerRef & {
  productTitle: string;
  variantLabel: string;
  sellerName: string;
  sellerSku: string;
  marketLabel: string;
  priceLabel: string;
  statusLabel: string;
};

const OFFER_DATA = [
  {
    id: "sample-offer-1001",
    product: ["شامپو ضدریزش آوید", "Avid anti-hair-loss shampoo"],
    variant: ["۴۰۰ میلی‌لیتر", "400 ml"],
    seller: ["سلامت‌کالا", "Salamat Kala"],
    sku: "AVD-SH-400",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۲۴۹٬۰۰۰ ریال", "IRR 249,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1002",
    product: ["شامپو ضدریزش آوید", "Avid anti-hair-loss shampoo"],
    variant: ["۸۰۰ میلی‌لیتر", "800 ml"],
    seller: ["سلامت‌کالا", "Salamat Kala"],
    sku: "AVD-SH-800",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۴۲۵٬۰۰۰ ریال", "IRR 425,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1003",
    product: ["شامپو ضدریزش آوید", "Avid anti-hair-loss shampoo"],
    variant: ["۴۰۰ میلی‌لیتر", "400 ml"],
    seller: ["بازار سبز", "Green Market"],
    sku: "GRN-AVD-400",
    market: ["ایران · عمده‌فروشی", "Iran · Wholesale"],
    price: ["۲۳۵٬۰۰۰ ریال", "IRR 235,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1004",
    product: ["نرم‌کننده مو سی‌گل", "Seagull hair conditioner"],
    variant: ["۲۵۰ میلی‌لیتر", "250 ml"],
    seller: ["سلامت‌کالا", "Salamat Kala"],
    sku: "SG-CO-250",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۱۸۹٬۰۰۰ ریال", "IRR 189,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1005",
    product: ["مایع دستشویی درماکلین", "Dermaclean hand wash"],
    variant: ["۵۰۰ میلی‌لیتر", "500 ml"],
    seller: ["خانه و زندگی", "Home & Life"],
    sku: "DRM-HW-500",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۱۱۵٬۰۰۰ ریال", "IRR 115,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1006",
    product: ["مسواک برقی پالس", "Pulse electric toothbrush"],
    variant: ["مدل سفید", "White edition"],
    seller: ["تجهیزات سلامت", "Health Devices"],
    sku: "PLS-EB-WHT",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۱٬۲۹۰٬۰۰۰ ریال", "IRR 1,290,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1007",
    product: ["کفش ورزشی آرمان", "Arman sports shoe"],
    variant: ["سایز ۴۲ · مشکی", "Size 42 · Black"],
    seller: ["اسپرت‌لند", "Sportland"],
    sku: "ARM-SP-42-BK",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۳٬۸۵۰٬۰۰۰ ریال", "IRR 3,850,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1008",
    product: ["کفش ورزشی آرمان", "Arman sports shoe"],
    variant: ["سایز ۴۳ · مشکی", "Size 43 · Black"],
    seller: ["اسپرت‌لند", "Sportland"],
    sku: "ARM-SP-43-BK",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۳٬۹۹۰٬۰۰۰ ریال", "IRR 3,990,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1009",
    product: ["کرم مرطوب‌کننده درما", "Derma moisturizing cream"],
    variant: ["۷۵ میلی‌لیتر", "75 ml"],
    seller: ["خانه و زندگی", "Home & Life"],
    sku: "DRM-MC-075",
    market: ["امارات · خرده‌فروشی", "UAE · Retail"],
    price: ["AED 32", "AED 32"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1010",
    product: ["صابون گیاهی بهار", "Bahar herbal soap"],
    variant: ["بسته ۶ عددی", "Pack of 6"],
    seller: ["بازار سبز", "Green Market"],
    sku: "BHR-SOAP-6",
    market: ["ایران · عمده‌فروشی", "Iran · Wholesale"],
    price: ["۳۶۰٬۰۰۰ ریال", "IRR 360,000"],
    status: ["فعال", "Active"],
  },
  {
    id: "sample-offer-1011",
    product: ["شامپو ضدریزش آوید", "Avid anti-hair-loss shampoo"],
    variant: ["۴۰۰ میلی‌لیتر", "400 ml"],
    seller: ["تخفیف‌مارکت", "Discount Market"],
    sku: "DMC-AVD-400",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۲۵۵٬۰۰۰ ریال", "IRR 255,000"],
    status: ["غیرفعال", "Inactive"],
  },
  {
    id: "sample-offer-1012",
    product: ["خمیردندان لبخند", "Labkhand toothpaste"],
    variant: ["۱۰۰ گرم", "100 g"],
    seller: ["سلامت‌کالا", "Salamat Kala"],
    sku: "LBK-TP-100",
    market: ["ایران · خرده‌فروشی", "Iran · Retail"],
    price: ["۹۵٬۰۰۰ ریال", "IRR 95,000"],
    status: ["فعال", "Active"],
  },
] as const;

export function previewOfferRows(locale: string): PreviewOfferRow[] {
  const fa = previewLanguage(locale) === "fa";
  return OFFER_DATA.map((row) => ({
    id: row.id,
    label: [row.product[fa ? 0 : 1], row.variant[fa ? 0 : 1], row.seller[fa ? 0 : 1], row.sku].join(" · "),
    source: "sample" as const,
    productTitle: row.product[fa ? 0 : 1],
    variantLabel: row.variant[fa ? 0 : 1],
    sellerName: row.seller[fa ? 0 : 1],
    sellerSku: row.sku,
    marketLabel: row.market[fa ? 0 : 1],
    priceLabel: row.price[fa ? 0 : 1],
    statusLabel: row.status[fa ? 0 : 1],
  }));
}

const SELECTOR_OPTIONS: Record<SelectorField, readonly { id: string; fa: string; en: string }[]> = {
  product: [
    { id: "sample-product-shampoo", fa: "شامپو ضدریزش آوید", en: "Avid anti-hair-loss shampoo" },
    { id: "sample-product-conditioner", fa: "نرم‌کننده مو سی‌گل", en: "Seagull hair conditioner" },
    { id: "sample-product-shoe", fa: "کفش ورزشی آرمان", en: "Arman sports shoe" },
    { id: "sample-product-soap", fa: "صابون گیاهی بهار", en: "Bahar herbal soap" },
  ],
  variant: [
    { id: "sample-variant-400", fa: "۴۰۰ میلی‌لیتر", en: "400 ml" },
    { id: "sample-variant-800", fa: "۸۰۰ میلی‌لیتر", en: "800 ml" },
    { id: "sample-variant-42", fa: "سایز ۴۲ · مشکی", en: "Size 42 · Black" },
    { id: "sample-variant-pack6", fa: "بسته ۶ عددی", en: "Pack of 6" },
  ],
  brand: [
    { id: "sample-brand-avid", fa: "آوید", en: "Avid" },
    { id: "sample-brand-seagull", fa: "سی‌گل", en: "Seagull" },
    { id: "sample-brand-arman", fa: "آرمان", en: "Arman" },
    { id: "sample-brand-bahar", fa: "بهار", en: "Bahar" },
  ],
  category: [
    { id: "sample-category-hair", fa: "مراقبت مو", en: "Hair care" },
    { id: "sample-category-personal", fa: "بهداشت شخصی", en: "Personal care" },
    { id: "sample-category-sports", fa: "ورزش و پوشاک", en: "Sports & apparel" },
  ],
  seller: [
    { id: "sample-seller-health", fa: "سلامت‌کالا", en: "Salamat Kala" },
    { id: "sample-seller-green", fa: "بازار سبز", en: "Green Market" },
    { id: "sample-seller-sport", fa: "اسپرت‌لند", en: "Sportland" },
  ],
  market: [
    { id: "sample-market-ir-retail", fa: "ایران · خرده‌فروشی", en: "Iran · Retail" },
    { id: "sample-market-ir-wholesale", fa: "ایران · عمده‌فروشی", en: "Iran · Wholesale" },
    { id: "sample-market-ae-retail", fa: "امارات · خرده‌فروشی", en: "UAE · Retail" },
  ],
  currency: [
    { id: "IRR", fa: "ریال ایران · IRR", en: "Iranian rial · IRR" },
    { id: "USD", fa: "دلار آمریکا · USD", en: "US dollar · USD" },
    { id: "AED", fa: "درهم امارات · AED", en: "UAE dirham · AED" },
    { id: "EUR", fa: "یورو · EUR", en: "Euro · EUR" },
  ],
  attribute: [],
  salePrice: [],
};

export function previewOfferSelectorOptions(field: SelectorField, locale: string): OwnerRef[] {
  const fa = previewLanguage(locale) === "fa";
  return SELECTOR_OPTIONS[field].map((row) => ({
    id: row.id,
    label: row[fa ? "fa" : "en"],
    source: "sample" as const,
  }));
}

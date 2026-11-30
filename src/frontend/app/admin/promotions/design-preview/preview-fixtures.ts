/**
 * TOOBA-PROMOTION-P0 — دادهٔ نمونهٔ پیش‌نمایش «مدیریت کمپین تخفیف».
 *
 * همهٔ محتوا صریح و درون‌حافظه است: هیچ ردیف واقعی فروشگاه، هیچ سند و هیچ فراخوانی شبکه‌ای
 * اینجا نیست. این فایل فقط الگوهای ۳۵‌گانه، کاتالوگ انتخاب‌گرها، سبدهای نمونه و کمپین‌های
 * نمونه را می‌سازد. برچسب‌های محتوایی (نام کالا/دسته/کمپین) دو‌زبانه‌اند؛ متن رابط در
 * `preview-i18n.ts` است.
 */

import {
  PREVIEW_FULL_PLATFORM_FUNDING,
  PREVIEW_FULL_SELLER_FUNDING,
  PREVIEW_PATTERNS,
  PREVIEW_SHARED_FUNDING,
  previewCampaignFromTemplate,
  previewEmptyLimits,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewConditionNode,
  type PreviewFactField,
  type PreviewFundingSplit,
  type PreviewLocalizedText,
  type PreviewPredicate,
  type PreviewReward,
  type PreviewTemplateConfig,
} from "./preview-model.ts";

/* ————————————————————— کاتالوگ هدف‌ها (انتخاب‌گرهای درخت شرط) ————————————————————— */

export type PreviewCatalogEntry = {
  id: string;
  labels: PreviewLocalizedText;
};

export const PREVIEW_SELLERS: readonly PreviewCatalogEntry[] = [
  { id: "seller-1", labels: { "lang-fa": "دیجی‌کالای نمونه", "lang-en": "Sample Marketplace Seller" } },
  { id: "seller-2", labels: { "lang-fa": "فروشگاه آفتاب", "lang-en": "Aftab Store" } },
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

/* ————————————————————— سبدهای نمونه ————————————————————— */

export const PREVIEW_CARTS: readonly PreviewCartFixture[] = [
  {
    id: "cart-single",
    titles: { "lang-fa": "سبد تک‌کالا — یک کفش ورزشی", "lang-en": "Single-item cart — one sport shoe" },
    lines: [
      {
        id: "line-1",
        offerId: "offer-1",
        variantId: "variant-2",
        categoryId: "cat-fashion",
        brandId: "brand-a",
        sellerPartyId: "seller-1",
        unitPriceMinor: 4_900_000,
        quantity: 1,
        titles: { "lang-fa": "کفش ورزشی آرمان مدل ۲۱ — سایز ۴۲", "lang-en": "Arman Sport Shoe 21 — size 42" },
      },
    ],
    shippingCostMinor: 450_000,
    shippingMethod: "express",
    paymentMethod: "wallet",
    market: "iran",
    salesChannel: "web",
    customerSegment: "new",
    membershipTier: "basic",
    firstPurchase: true,
    lifetimeOrderCount: 0,
    lifetimeSpendMinor: 0,
    dayOfWeek: "mon",
    organizationPartyIds: [],
    couponCode: null,
  },
  {
    id: "cart-basket",
    titles: { "lang-fa": "سبد سه‌خطی — دو فروشنده", "lang-en": "Three-line cart — two sellers" },
    lines: [
      {
        id: "line-1",
        offerId: "offer-1",
        variantId: "variant-2",
        categoryId: "cat-fashion",
        brandId: "brand-a",
        sellerPartyId: "seller-1",
        unitPriceMinor: 4_900_000,
        quantity: 2,
        titles: { "lang-fa": "کفش ورزشی آرمان مدل ۲۱ — سایز ۴۲", "lang-en": "Arman Sport Shoe 21 — size 42" },
      },
      {
        id: "line-2",
        offerId: "offer-2",
        variantId: "variant-3",
        categoryId: "cat-digital",
        brandId: "brand-b",
        sellerPartyId: "seller-2",
        unitPriceMinor: 3_200_000,
        quantity: 1,
        titles: { "lang-fa": "هدفون بی‌سیم بهار", "lang-en": "Bahar Wireless Headphones" },
      },
      {
        id: "line-3",
        offerId: "offer-4",
        variantId: "variant-1",
        categoryId: "cat-books",
        brandId: "brand-d",
        sellerPartyId: "seller-2",
        unitPriceMinor: 400_000,
        quantity: 2,
        titles: { "lang-fa": "کتاب مبانی طراحی", "lang-en": "Book: Design Foundations" },
      },
    ],
    shippingCostMinor: 450_000,
    shippingMethod: "express",
    paymentMethod: "online",
    market: "iran",
    salesChannel: "app",
    customerSegment: "returning",
    membershipTier: "silver",
    firstPurchase: false,
    lifetimeOrderCount: 7,
    lifetimeSpendMinor: 61_000_000,
    dayOfWeek: "thu",
    organizationPartyIds: [],
    couponCode: null,
  },
  {
    id: "cart-b2b",
    titles: { "lang-fa": "سبد سازمانی — پرینتر و کاغذ", "lang-en": "B2B cart — printers and paper" },
    lines: [
      {
        id: "line-1",
        offerId: "offer-3",
        variantId: "variant-1",
        categoryId: "cat-digital",
        brandId: "brand-c",
        sellerPartyId: "seller-1",
        unitPriceMinor: 2_400_000,
        quantity: 5,
        titles: { "lang-fa": "پرینتر لیزری چاپ‌گستر", "lang-en": "Chapgostar Laser Printer" },
      },
      {
        id: "line-2",
        offerId: "offer-5",
        variantId: "variant-2",
        categoryId: "cat-office",
        brandId: "brand-e",
        sellerPartyId: "seller-1",
        unitPriceMinor: 300_000,
        quantity: 10,
        titles: { "lang-fa": "کاغذ A4 بستهٔ ۵۰۰ برگ", "lang-en": "A4 Paper, 500 sheets" },
      },
    ],
    shippingCostMinor: 1_200_000,
    shippingMethod: "standard",
    paymentMethod: "bank-transfer",
    market: "iran",
    salesChannel: "web",
    customerSegment: "b2b",
    membershipTier: "gold",
    firstPurchase: false,
    lifetimeOrderCount: 24,
    lifetimeSpendMinor: 480_000_000,
    dayOfWeek: "tue",
    organizationPartyIds: ["org-1"],
    couponCode: null,
  },
];

export function previewCart(cartId: string): PreviewCartFixture {
  return PREVIEW_CARTS.find((cart) => cart.id === cartId) ?? PREVIEW_CARTS[0]!;
}

/* ————————————————————— کمپین‌های نمونه (همهٔ خانواده‌های الگو) ————————————————————— */

const predicate = (
  id: string,
  field: PreviewFactField,
  operator: PreviewPredicate["operator"],
  value: PreviewPredicate["value"],
): PreviewPredicate => ({ kind: "predicate", id, field, operator, value });

const allOf = (id: string, children: PreviewConditionNode[]): PreviewConditionNode => ({
  kind: "group",
  id,
  operator: "all",
  children,
});

const setValue = (values: string[]): PreviewPredicate["value"] => ({ kind: "set", values });
const numberValue = (from: number | null, to: number | null = null): PreviewPredicate["value"] => ({
  kind: "number",
  from,
  to,
});
const enumValue = (value: string): PreviewPredicate["value"] => ({ kind: "enum", value });

/** Omit توزیعی روی union؛ بدون آن، فیلدهای اختصاصی هر variant از بین می‌روند. */
type DistributiveOmit<T, K extends PropertyKey> = T extends unknown ? Omit<T, K> : never;

const reward = (
  base: DistributiveOmit<PreviewReward, "funding"> & { id: string; funding: PreviewFundingSplit },
): PreviewReward => base as PreviewReward;

export const PREVIEW_CAMPAIGNS: readonly PreviewCampaign[] = [
  {
    id: "campaign-offer-20",
    version: 3,
    names: { "lang-fa": "۲۰٪ روی کفش ورزشی آرمان", "lang-en": "20% off Arman sport shoes" },
    patternId: "P01",
    status: "active",
    validFrom: "2026-11-01T00:00:00Z",
    validTo: "2026-12-31T23:59:59Z",
    condition: allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-1"]))]),
    rewards: [
      reward({
        id: "r-1",
        kind: "line-percentage",
        percentageBps: 2000,
        capMinor: 1_500_000,
        target: { kind: "offer", ids: ["offer-1"] },
        funding: PREVIEW_FULL_PLATFORM_FUNDING,
      }),
    ],
    stacking: "stackable",
    priority: 100,
    exclusiveGroup: null,
    limits: { ...previewEmptyLimits(), totalRedemptionsCap: 5_000, usedTotal: 1_240 },
    claimPolicy: "auto",
    couponCode: null,
  },
  {
    id: "campaign-digital-10",
    version: 2,
    names: { "lang-fa": "۱۰٪ روی کالای دیجیتال (تأمین فروشنده)", "lang-en": "10% off digital goods (seller funded)" },
    patternId: "P04",
    status: "active",
    validFrom: "2026-11-10T00:00:00Z",
    validTo: "2026-12-20T23:59:59Z",
    condition: allOf("g-1", [
      predicate("p-1", "categoryId", "in", setValue(["cat-digital"])),
      predicate("p-2", "sellerPartyId", "in", setValue(["seller-2"])),
    ]),
    rewards: [
      reward({
        id: "r-1",
        kind: "line-percentage",
        percentageBps: 1000,
        capMinor: null,
        target: { kind: "category", ids: ["cat-digital"] },
        funding: PREVIEW_FULL_SELLER_FUNDING,
      }),
    ],
    stacking: "stackable",
    priority: 90,
    exclusiveGroup: null,
    limits: { ...previewEmptyLimits(), perCustomerCap: 2, usedByCustomer: 0 },
    claimPolicy: "auto",
    couponCode: null,
  },
  {
    id: "campaign-spend-tier",
    version: 1,
    names: { "lang-fa": "پلهٔ مبلغ خرید ۵ و ۱۰ میلیون", "lang-en": "Spend tiers at 5M and 10M" },
    patternId: "P10",
    status: "active",
    validFrom: "2026-11-15T00:00:00Z",
    validTo: "2026-12-15T23:59:59Z",
    condition: allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(5_000_000))]),
    rewards: [
      reward({
        id: "r-1",
        kind: "spend-tier",
        tiers: [
          { id: "t-1", minQuantity: null, minSubtotalMinor: 5_000_000, maxQuantity: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 500, fixedAmountMinor: null },
          { id: "t-2", minQuantity: null, minSubtotalMinor: 10_000_000, maxQuantity: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 800, fixedAmountMinor: null },
        ],
        funding: PREVIEW_SHARED_FUNDING,
      }),
    ],
    stacking: "group-exclusive",
    priority: 80,
    exclusiveGroup: "cart-level",
    limits: { ...previewEmptyLimits(), budgetMinor: 30_000_000, consumedMinor: 17_450_000 },
    claimPolicy: "auto",
    couponCode: null,
  },
  {
    id: "campaign-free-shipping",
    version: 4,
    names: { "lang-fa": "ارسال رایگان بالای ۳ میلیون", "lang-en": "Free shipping above 3M" },
    patternId: "P16",
    status: "active",
    validFrom: "2026-11-01T00:00:00Z",
    validTo: "2026-12-31T23:59:59Z",
    condition: allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(3_000_000))]),
    rewards: [
      reward({
        id: "r-1",
        kind: "shipping",
        mode: "free",
        percentageBps: null,
        amountMinor: null,
        targetMethods: ["express", "standard"],
        funding: PREVIEW_FULL_PLATFORM_FUNDING,
      }),
    ],
    stacking: "group-exclusive",
    priority: 70,
    exclusiveGroup: "cart-level",
    limits: { ...previewEmptyLimits(), totalRedemptionsCap: 10_000, usedTotal: 6_310 },
    claimPolicy: "auto",
    couponCode: null,
  },
  {
    id: "campaign-coupon-15",
    version: 5,
    names: { "lang-fa": "کوپن TOOBA15 — ۱۵٪ با سقف", "lang-en": "Coupon TOOBA15 — 15% capped" },
    patternId: "P21",
    status: "active",
    validFrom: "2026-11-20T00:00:00Z",
    validTo: "2026-12-05T23:59:59Z",
    condition: allOf("g-1", [
      predicate("p-1", "couponCode", "in", setValue(["TOOBA15"])),
      predicate("p-2", "cartSubtotal", "gte", numberValue(2_000_000)),
    ]),
    rewards: [
      reward({
        id: "r-1",
        kind: "cart-percentage",
        percentageBps: 1500,
        capMinor: 1_000_000,
        minSubtotalMinor: 2_000_000,
        funding: PREVIEW_FULL_PLATFORM_FUNDING,
      }),
    ],
    stacking: "stackable",
    priority: 60,
    exclusiveGroup: null,
    limits: {
      ...previewEmptyLimits(),
      totalRedemptionsCap: 500,
      usedTotal: 412,
      perCustomerCap: 3,
      usedByCustomer: 1,
      budgetMinor: 50_000_000,
      consumedMinor: 49_900_000,
    },
    claimPolicy: "code",
    couponCode: "TOOBA15",
  },
  {
    id: "campaign-flash-bogo",
    version: 1,
    names: { "lang-fa": "خرید ۳ هدیه ۱ — زمان‌دار", "lang-en": "Buy 3 get 1 — scheduled flash" },
    patternId: "P12",
    status: "scheduled",
    validFrom: "2026-12-01T00:00:00Z",
    validTo: "2026-12-03T23:59:59Z",
    condition: allOf("g-1", [predicate("p-1", "quantity", "gte", numberValue(3))]),
    rewards: [
      reward({
        id: "r-1",
        kind: "gift-line",
        triggerQty: 3,
        giftVariantId: "variant-gift-sample",
        giftQty: 1,
        giftUnitPriceMinor: 350_000,
        inventoryPolicy: "reserve",
        target: { kind: "all" },
        funding: PREVIEW_FULL_SELLER_FUNDING,
      }),
    ],
    stacking: "stackable",
    priority: 50,
    exclusiveGroup: null,
    limits: { ...previewEmptyLimits(), totalRedemptionsCap: 300, usedTotal: 0 },
    claimPolicy: "auto",
    couponCode: null,
  },
  {
    id: "campaign-draft-bundle",
    version: 1,
    names: { "lang-fa": "پیش‌نویس بستهٔ هدفون + کتاب", "lang-en": "Draft bundle: headphones + book" },
    patternId: "P14",
    status: "draft",
    validFrom: "2026-12-01T00:00:00Z",
    validTo: "2027-01-31T23:59:59Z",
    condition: allOf("g-1", [
      predicate("p-1", "offerId", "in", setValue(["offer-2", "offer-4"])),
    ]),
    rewards: [
      reward({
        id: "r-1",
        kind: "bundle-price",
        bundleOfferIds: ["offer-2", "offer-4"],
        priceMinor: 3_000_000,
        completeness: "all-of",
        chooseCount: null,
        funding: PREVIEW_SHARED_FUNDING,
      }),
    ],
    stacking: "exclusive",
    priority: 40,
    exclusiveGroup: null,
    limits: { ...previewEmptyLimits(), budgetMinor: 20_000_000, consumedMinor: 0 },
    claimPolicy: "auto",
    couponCode: null,
  },
  {
    id: "campaign-summer-expired",
    version: 9,
    names: { "lang-fa": "تخفیف تابستانهٔ ۱۴۰۵", "lang-en": "Summer 2026 sale" },
    patternId: "P02",
    status: "expired",
    validFrom: "2026-06-01T00:00:00Z",
    validTo: "2026-09-30T23:59:59Z",
    condition: allOf("g-1", [predicate("p-1", "categoryId", "in", setValue(["cat-fashion"]))]),
    rewards: [
      reward({
        id: "r-1",
        kind: "line-percentage",
        percentageBps: 2500,
        capMinor: null,
        target: { kind: "category", ids: ["cat-fashion"] },
        funding: PREVIEW_FULL_PLATFORM_FUNDING,
      }),
    ],
    stacking: "stackable",
    priority: 10,
    exclusiveGroup: null,
    limits: { ...previewEmptyLimits(), totalRedemptionsCap: 1_000, usedTotal: 1_000 },
    claimPolicy: "auto",
    couponCode: null,
  },
];

/** هر ۳۵ الگو یک پیکربندی شروع صریح دارد؛ هیچ الگویی بدون reward ساخته نمی‌شود. */
const shared = PREVIEW_SHARED_FUNDING;
const platform = PREVIEW_FULL_PLATFORM_FUNDING;
const seller = PREVIEW_FULL_SELLER_FUNDING;

/** شرط «همهٔ سبدها»: یک leaf همیشه‌درست، تا گروه خالیِ نامعتبر ساخته نشود. */
const anyCart = (): PreviewConditionNode =>
  allOf("g-1", [predicate("p-0", "currency", "eq", enumValue("IRR"))]);

function config(
  condition: PreviewConditionNode,
  rewards: PreviewReward[],
  extra: Partial<PreviewTemplateConfig> = {},
): PreviewTemplateConfig {
  return {
    condition,
    rewards,
    stacking: "stackable",
    priority: 100,
    exclusiveGroup: null,
    limits: previewEmptyLimits(),
    claimPolicy: "auto",
    couponCode: null,
    ...extra,
  };
}

export const PREVIEW_TEMPLATE_CONFIGS: Readonly<Record<string, PreviewTemplateConfig>> = {
  "P01": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-1"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 2000, capMinor: null, target: { kind: "offer", ids: ["offer-1"] }, funding: platform }),
  ]),
  "P02": config(allOf("g-1", [predicate("p-1", "categoryId", "in", setValue(["cat-fashion"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1500, capMinor: null, target: { kind: "category", ids: ["cat-fashion"] }, funding: platform }),
  ]),
  "P03": config(allOf("g-1", [predicate("p-1", "brandId", "in", setValue(["brand-b"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1000, capMinor: null, target: { kind: "brand", ids: ["brand-b"] }, funding: platform }),
  ]),
  "P04": config(allOf("g-1", [predicate("p-1", "sellerPartyId", "in", setValue(["seller-1"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1200, capMinor: null, target: { kind: "seller", ids: ["seller-1"] }, funding: seller }),
  ]),
  "P05": config(anyCart(), [
    reward({ id: "r-1", kind: "line-fixed", amountMinor: 200_000, target: { kind: "all" }, funding: platform }),
  ]),
  "P06": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(10_000_000))]), [
    reward({ id: "r-1", kind: "cart-fixed", amountMinor: 1_000_000, minSubtotalMinor: 10_000_000, funding: platform }),
  ]),
  "P07": config(anyCart(), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 3000, capMinor: 1_500_000, target: { kind: "all" }, funding: platform }),
  ]),
  "P08": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-3"]))]), [
    reward({ id: "r-1", kind: "line-target-price", priceMinor: 1_900_000, target: { kind: "offer", ids: ["offer-3"] }, funding: seller }),
  ]),
  "P09": config(allOf("g-1", [predicate("p-1", "quantity", "gte", numberValue(3))]), [
    reward({
      id: "r-1",
      kind: "quantity-tier",
      target: { kind: "all" },
      tiers: [
        { id: "t-1", minQuantity: 3, minSubtotalMinor: null, maxQuantity: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 1000, fixedAmountMinor: null },
        { id: "t-2", minQuantity: 6, minSubtotalMinor: null, maxQuantity: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 1500, fixedAmountMinor: null },
      ],
      funding: seller,
    }),
  ]),
  "P10": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(5_000_000))]), [
    reward({
      id: "r-1",
      kind: "spend-tier",
      tiers: [
        { id: "t-1", minQuantity: null, minSubtotalMinor: 5_000_000, maxQuantity: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 500, fixedAmountMinor: null },
        { id: "t-2", minQuantity: null, minSubtotalMinor: 10_000_000, maxQuantity: null, maxSubtotalMinor: null, includeMax: false, percentageBps: 800, fixedAmountMinor: null },
      ],
      funding: shared,
    }),
  ]),
  "P11": config(allOf("g-1", [predicate("p-1", "itemCount", "gte", numberValue(3))]), [
    reward({ id: "r-1", kind: "nth-item", n: 2, selector: "cheapest", percentageBps: 10000, target: { kind: "all" }, funding: platform }),
  ]),
  "P12": config(allOf("g-1", [predicate("p-1", "quantity", "gte", numberValue(3))]), [
    reward({ id: "r-1", kind: "gift-line", triggerQty: 3, giftVariantId: "variant-gift-sample", giftQty: 1, giftUnitPriceMinor: 350_000, inventoryPolicy: "reserve", target: { kind: "all" }, funding: seller }),
  ]),
  "P13": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-2"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 5000, capMinor: null, target: { kind: "offer", ids: ["offer-4"] }, funding: seller }),
  ]),
  "P14": config(allOf("g-1", [predicate("p-1", "offerId", "in", setValue(["offer-2", "offer-4"]))]), [
    reward({ id: "r-1", kind: "bundle-price", bundleOfferIds: ["offer-2", "offer-4"], priceMinor: 3_000_000, completeness: "all-of", chooseCount: null, funding: shared }),
  ]),
  "P15": config(allOf("g-1", [predicate("p-1", "itemCount", "gte", numberValue(2))]), [
    reward({ id: "r-1", kind: "bundle-price", bundleOfferIds: ["offer-1", "offer-2", "offer-4"], priceMinor: 5_500_000, completeness: "choose-n", chooseCount: 2, funding: shared }),
  ]),
  "P16": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(3_000_000))]), [
    reward({ id: "r-1", kind: "shipping", mode: "free", percentageBps: null, amountMinor: null, targetMethods: [], funding: platform }),
  ]),
  "P17": config(allOf("g-1", [predicate("p-1", "categoryId", "in", setValue(["cat-digital"]))]), [
    reward({ id: "r-1", kind: "shipping", mode: "free", percentageBps: null, amountMinor: null, targetMethods: ["standard"], funding: seller }),
  ]),
  "P18": config(anyCart(), [
    reward({ id: "r-1", kind: "shipping", mode: "percentage", percentageBps: 5000, amountMinor: null, targetMethods: [], funding: shared }),
  ]),
  "P19": config(allOf("g-1", [predicate("p-1", "couponCode", "in", setValue(["FREESHIP"]))]), [
    reward({ id: "r-1", kind: "shipping", mode: "free", percentageBps: null, amountMinor: null, targetMethods: [], funding: platform }),
  ], { claimPolicy: "code", couponCode: "FREESHIP", limits: { ...previewEmptyLimits(), totalRedemptionsCap: 1_000, usedTotal: 0 } }),
  "P20": config(allOf("g-1", [predicate("p-1", "couponCode", "in", setValue(["TOOBA10"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1000, capMinor: null, target: { kind: "all" }, funding: platform }),
  ], { claimPolicy: "code", couponCode: "TOOBA10", limits: { ...previewEmptyLimits(), totalRedemptionsCap: 1, usedTotal: 0 } }),
  "P21": config(allOf("g-1", [predicate("p-1", "couponCode", "in", setValue(["TOOBA15"]))]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1500, capMinor: 1_000_000, minSubtotalMinor: null, funding: platform }),
  ], { claimPolicy: "code", couponCode: "TOOBA15", limits: { ...previewEmptyLimits(), totalRedemptionsCap: 500, usedTotal: 0, budgetMinor: 50_000_000, consumedMinor: 0 } }),
  "P22": config(allOf("g-1", [predicate("p-1", "couponCode", "in", setValue(["TOOBA15"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1000, capMinor: null, target: { kind: "all" }, funding: platform }),
  ], { claimPolicy: "code", couponCode: "TOOBA15", limits: { ...previewEmptyLimits(), perCustomerCap: 2, usedByCustomer: 0 } }),
  "P23": config(allOf("g-1", [predicate("p-1", "firstPurchase", "isTrue", { kind: "boolean", value: true })]), [
    reward({ id: "r-1", kind: "cart-fixed", amountMinor: 300_000, minSubtotalMinor: null, funding: platform }),
  ], { claimPolicy: "code", couponCode: "WELCOME", limits: { ...previewEmptyLimits(), perCustomerCap: 1, usedByCustomer: 0 } }),
  "P24": config(allOf("g-1", [
    predicate("p-1", "couponCode", "in", setValue(["TOOBA15"])),
    predicate("p-2", "cartSubtotal", "gte", numberValue(5_000_000)),
  ]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1000, capMinor: 800_000, minSubtotalMinor: 5_000_000, funding: shared }),
  ], { claimPolicy: "code", couponCode: "TOOBA15", stacking: "stackable" }),
  "P25": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(8_000_000))]), [
    reward({ id: "r-1", kind: "gift-line", triggerQty: 1, giftVariantId: "variant-gift-sample", giftQty: 1, giftUnitPriceMinor: 350_000, inventoryPolicy: "skip-if-unavailable", target: { kind: "all" }, funding: platform }),
  ]),
  "P26": config(allOf("g-1", [predicate("p-1", "cartSubtotal", "gte", numberValue(5_000_000))]), [
    reward({ id: "r-1", kind: "deferred-credit", mode: "amount", amountMinor: 200_000, percentageBps: null, destination: "wallet", funding: platform }),
  ]),
  "P27": config(allOf("g-1", [predicate("p-1", "membershipTier", "eq", enumValue("gold"))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 800, capMinor: null, target: { kind: "all" }, funding: platform }),
    reward({ id: "r-2", kind: "loyalty-points", mode: "multiplier", multiplier: 2, fixedPoints: 0, funding: platform }),
  ]),
  "P28": config(allOf("g-1", [predicate("p-1", "firstPurchase", "isTrue", { kind: "boolean", value: true })]), [
    reward({ id: "r-1", kind: "referral", referrerAmountMinor: 100_000, refereeAmountMinor: 150_000, funding: platform }),
  ], { claimPolicy: "code", couponCode: "WELCOME" }),
  "P29": config(allOf("g-1", [predicate("p-1", "sellerPartyId", "in", setValue(["seller-1"]))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 1200, capMinor: null, target: { kind: "seller", ids: ["seller-1"] }, funding: shared }),
  ]),
  "P30": config(anyCart(), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 800, capMinor: 2_000_000, minSubtotalMinor: null, funding: platform }),
  ]),
  "P31": config(anyCart(), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 2500, capMinor: null, target: { kind: "all" }, funding: platform }),
  ], { stacking: "best-of" }),
  "P32": config(anyCart(), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 2000, capMinor: 750_000, target: { kind: "all" }, funding: shared }),
  ], { limits: { ...previewEmptyLimits(), totalRedemptionsCap: 2_000, usedTotal: 1_870, budgetMinor: 50_000_000, consumedMinor: 41_000_000 } }),
  "P33": config(allOf("g-1", [predicate("p-1", "dayOfWeek", "in", setValue(["thu", "fri"]))]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1200, capMinor: 1_200_000, minSubtotalMinor: null, funding: platform }),
  ]),
  "P34": config(allOf("g-1", [
    predicate("p-1", "organizationPartyId", "in", setValue(["org-1"])),
    predicate("p-2", "customerSegment", "eq", enumValue("b2b")),
  ]), [
    reward({ id: "r-1", kind: "cart-percentage", percentageBps: 1000, capMinor: 3_000_000, minSubtotalMinor: null, funding: shared }),
  ]),
  "P35": config(allOf("g-1", [predicate("p-1", "paymentMethod", "eq", enumValue("wallet"))]), [
    reward({ id: "r-1", kind: "line-percentage", percentageBps: 500, capMinor: null, target: { kind: "all" }, funding: platform }),
  ]),
};

/** ساخت کمپین نمونه از یک الگو؛ نام الگو از فهرست پایدار `PREVIEW_PATTERNS` می‌آید. */
export function previewTemplateSeed(patternId: string, campaignId: string): PreviewCampaign | null {
  const pattern = PREVIEW_PATTERNS.find((row) => row.id === patternId);
  const templateConfig = PREVIEW_TEMPLATE_CONFIGS[patternId];
  if (!pattern || !templateConfig) return null;
  return previewCampaignFromTemplate(campaignId, pattern.titles, patternId, templateConfig);
}

/** پیش‌نویس تازه با شرط خالی — شروع Rule Builder برای آفرِ یک پیشنهاد. */
export function previewEmptyCondition(id: string): PreviewConditionNode {
  return { kind: "group", id, operator: "all", children: [] };
}

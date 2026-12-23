import type { PreviewLocalizedText } from "./preview-model-base.ts";

/* ————————————————————— الگوها (۳۵ مورد) ————————————————————— */

export type PreviewPatternFamily =
  | "core-discount"
  | "quantity-bundle"
  | "shipping"
  | "coupon"
  | "gift-loyalty"
  | "funding"
  | "conflict-guard"
  | "audience-time";

export const PREVIEW_PATTERN_FAMILIES: readonly PreviewPatternFamily[] = [
  "core-discount",
  "quantity-bundle",
  "shipping",
  "coupon",
  "gift-loyalty",
  "funding",
  "conflict-guard",
  "audience-time",
];

export type PreviewPattern = {
  id: string;
  family: PreviewPatternFamily;
  titles: PreviewLocalizedText;
  /** محورهای T/C/R/S/F/L/X که این الگو تمرین می‌کند (برچسب کوتاه برای نمایش). */
  axes: string;
};

export const PREVIEW_PATTERNS: readonly PreviewPattern[] = [
  { id: "P01", family: "core-discount", axes: "PercentageOff", titles: { "lang-fa": "درصدی", "lang-en": "Percentage discount" } },
  { id: "P02", family: "core-discount", axes: "FixedAmountOff", titles: { "lang-fa": "مبلغ ثابت", "lang-en": "Fixed amount off" } },
  { id: "P03", family: "core-discount", axes: "SetPrice", titles: { "lang-fa": "قیمت ویژه", "lang-en": "Set price" } },
  { id: "P04", family: "quantity-bundle", axes: "quantity threshold + benefit", titles: { "lang-fa": "حجمی", "lang-en": "Quantity threshold benefit" } },
  { id: "P05", family: "quantity-bundle", axes: "TierSchedule Quantity · AllUnits", titles: { "lang-fa": "پلکانی تعدادی", "lang-en": "Quantity tier (all-units)" } },
  { id: "P06", family: "quantity-bundle", axes: "TierSchedule Subtotal · AllUnits", titles: { "lang-fa": "پلکانی مبلغی", "lang-en": "Subtotal tier" } },
  { id: "P07", family: "quantity-bundle", axes: "TierSchedule Subtotal · Marginal", titles: { "lang-fa": "پلکانی تجمعی", "lang-en": "Marginal tier" } },
  { id: "P08", family: "gift-loyalty", axes: "GiftProduct · same Offer", titles: { "lang-fa": "هدیه مشابه", "lang-en": "Same-offer gift" } },
  { id: "P09", family: "gift-loyalty", axes: "GiftProduct · distinct Offer", titles: { "lang-fa": "هدیه متفاوت", "lang-en": "Distinct gift offer" } },
  { id: "P10", family: "gift-loyalty", axes: "GiftBundle", titles: { "lang-fa": "پک هدیه", "lang-en": "Gift bundle" } },
  { id: "P11", family: "gift-loyalty", axes: "GiftChoice · limited selection", titles: { "lang-fa": "انتخاب هدیه", "lang-en": "Gift choice" } },
  { id: "P12", family: "quantity-bundle", axes: "TierSchedule Repetition + cap", titles: { "lang-fa": "تکرارشونده", "lang-en": "Repetition with cap" } },
  { id: "P13", family: "quantity-bundle", axes: "distinct qualifying groups · line.All", titles: { "lang-fa": "خرید ترکیبی", "lang-en": "Mixed purchase groups" } },
  { id: "P14", family: "quantity-bundle", axes: "SetPrice · bundle selector", titles: { "lang-fa": "قیمت ویژه بسته", "lang-en": "Bundle set price" } },
  { id: "P15", family: "quantity-bundle", axes: "RewardSelector · lowest eligible unit", titles: { "lang-fa": "ارزان‌ترین رایگان", "lang-en": "Cheapest eligible free" } },
  { id: "P16", family: "quantity-bundle", axes: "RewardSelector · nth unit", titles: { "lang-fa": "محصول دوم", "lang-en": "Nth eligible unit" } },
  { id: "P17", family: "audience-time", axes: "History · first order", titles: { "lang-fa": "خرید اول", "lang-en": "First order" } },
  { id: "P18", family: "audience-time", axes: "History · order count", titles: { "lang-fa": "خرید چندم", "lang-en": "Nth order" } },
  { id: "P19", family: "gift-loyalty", axes: "Party · membership tier", titles: { "lang-fa": "وفاداری", "lang-en": "Loyalty tier" } },
  { id: "P20", family: "audience-time", axes: "History · last eligible purchase", titles: { "lang-fa": "مشتری غیرفعال", "lang-en": "Inactive customer" } },
  { id: "P21", family: "audience-time", axes: "History · paid net spend window", titles: { "lang-fa": "سابقه خرید", "lang-en": "Paid net spend history" } },
  { id: "P22", family: "funding", axes: "FundingShare · seller + platform", titles: { "lang-fa": "مشارکتی", "lang-en": "Co-funded" } },
  { id: "P23", family: "coupon", axes: "Trigger · coupon + limits", titles: { "lang-fa": "کد تخفیف", "lang-en": "Coupon trigger" } },
  { id: "P24", family: "shipping", axes: "ShippingDiscount 100%", titles: { "lang-fa": "ارسال رایگان", "lang-en": "Free shipping" } },
  { id: "P25", family: "shipping", axes: "ShippingDiscount rate/amount", titles: { "lang-fa": "تخفیف ارسال", "lang-en": "Shipping discount" } },
  { id: "P26", family: "audience-time", axes: "Time · window", titles: { "lang-fa": "زمانی", "lang-en": "Scheduled window" } },
  { id: "P27", family: "audience-time", axes: "window + unit quota + reservation", titles: { "lang-fa": "فروش لحظه‌ای", "lang-en": "Flash sale with quota" } },
  { id: "P28", family: "audience-time", axes: "Geography · verified destination", titles: { "lang-fa": "جغرافیایی", "lang-en": "Verified destination" } },
  { id: "P29", family: "audience-time", axes: "Context · channel", titles: { "lang-fa": "کانال فروش", "lang-en": "Sales channel" } },
  { id: "P30", family: "audience-time", axes: "Payment · verified method", titles: { "lang-fa": "روش پرداخت", "lang-en": "Payment method" } },
  { id: "P31", family: "audience-time", axes: "Party · customer/group selector", titles: { "lang-fa": "اختصاصی", "lang-en": "Targeted customer or group" } },
  { id: "P32", family: "gift-loyalty", axes: "deferred Wallet obligation", titles: { "lang-fa": "Cashback", "lang-en": "Cashback" } },
  { id: "P33", family: "gift-loyalty", axes: "deferred points obligation", titles: { "lang-fa": "امتیاز وفاداری", "lang-en": "Loyalty points" } },
  { id: "P34", family: "gift-loyalty", axes: "referral eligibility + benefit", titles: { "lang-fa": "معرفی مشتری", "lang-en": "Referral" } },
  { id: "P35", family: "conflict-guard", axes: "multiple benefits + stacking/funding", titles: { "lang-fa": "ترکیبی", "lang-en": "Combined benefits" } },
];

export function previewPattern(patternId: string): PreviewPattern | undefined {
  return PREVIEW_PATTERNS.find((pattern) => pattern.id === patternId);
}

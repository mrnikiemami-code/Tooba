/**
 * TOOBA-PROMOTION-P0 — واژه‌نامهٔ پیش‌نمایش (fa/en) و قالب‌بندی locale-aware.
 *
 * فقط کلیدهای همین پیش‌نمایش؛ هیچ فرهنگ لغت سراسری، هیچ رجیستری زبان موازی و هیچ پیام Backend
 * تغییر نمی‌کند. `fa` پیش‌فرض است و `en` دقیقاً همان کلیدها را دارد (تست برابری کلیدها را می‌سنجد).
 * عدد/پول/درصد/تاریخ با قواعد locale فرمت می‌شوند و واحد پول از context نمونه می‌آید.
 */

import {
  PREVIEW_STORE_CURRENCY,
  previewLocaleLanguageId,
  previewTextFor,
  type PreviewCampaignStatus,
  type PreviewFactField,
  type PreviewLocale,
  type PreviewPatternFamily,
  type PreviewPredicateOperator,
  type PreviewRejectionReason,
  type PreviewRewardKind,
  type PreviewStackingPolicy,
} from "./preview-model.ts";


import {
  promotionPreviewLegacyMessagesFor, previewMessagesFa, previewMessagesEn,
  type PreviewLegacyMessages,
} from "../../../../lib/i18n/promotion-preview-legacy-messages.ts";
import { previewCulture, previewLanguage } from "./preview-model-language.ts";

export { previewMessagesFa, previewMessagesEn };
export type PreviewMessages = PreviewLegacyMessages;

const STATUS_KEYS: Readonly<Record<PreviewCampaignStatus, keyof PreviewMessages>> = {
  draft: "statusDraft",
  scheduled: "statusScheduled",
  active: "statusActive",
  paused: "statusPaused",
  expired: "statusExpired",
};

const STACKING_KEYS: Readonly<Record<PreviewStackingPolicy, keyof PreviewMessages>> = {
  stackable: "stackStackable",
  exclusive: "stackExclusive",
  "best-of": "stackBestOf",
  "group-exclusive": "stackGroupExclusive",
  priority: "stackPriority",
};

const FAMILY_KEYS: Readonly<Record<PreviewPatternFamily, keyof PreviewMessages>> = {
  "core-discount": "familyCoreDiscount",
  "quantity-bundle": "familyQuantityBundle",
  shipping: "familyShipping",
  coupon: "familyCoupon",
  "gift-loyalty": "familyGiftLoyalty",
  funding: "familyFunding",
  "conflict-guard": "familyConflictGuard",
  "audience-time": "familyAudienceTime",
};

const OPERATOR_KEYS: Readonly<Record<PreviewPredicateOperator, keyof PreviewMessages>> = {
  in: "cmpIn",
  notIn: "cmpNotIn",
  gte: "cmpGte",
  lte: "cmpLte",
  between: "cmpBetween",
  eq: "cmpEq",
  notEq: "cmpNotEq",
  isTrue: "cmpIsTrue",
  isFalse: "cmpIsFalse",
};

const FACT_KEYS: Readonly<Record<PreviewFactField, keyof PreviewMessages>> = {
  offerId: "factOfferId",
  variantId: "factVariantId",
  categoryId: "factCategoryId",
  brandId: "factBrandId",
  sellerPartyId: "factSellerPartyId",
  market: "factMarket",
  salesChannel: "factSalesChannel",
  currency: "factCurrency",
  customerSegment: "factCustomerSegment",
  membershipTier: "factMembershipTier",
  organizationPartyId: "factOrganizationPartyId",
  firstPurchase: "factFirstPurchase",
  lifetimeOrderCount: "factLifetimeOrderCount",
  lifetimeSpend: "factLifetimeSpend",
  cartSubtotal: "factCartSubtotal",
  itemCount: "factItemCount",
  quantity: "factQuantity",
  shippingMethod: "factShippingMethod",
  paymentMethod: "factPaymentMethod",
  couponCode: "factCouponCode",
  dayOfWeek: "factDayOfWeek",
};

const REWARD_KEYS: Readonly<Record<PreviewRewardKind, keyof PreviewMessages>> = {
  "line-percentage": "kindLinePercentage",
  "line-fixed": "kindLineFixed",
  "line-target-price": "kindLineTargetPrice",
  "cart-fixed": "kindCartFixed",
  "cart-percentage": "kindCartPercentage",
  "quantity-tier": "kindQuantityTier",
  "spend-tier": "kindSpendTier",
  "nth-item": "kindNthItem",
  "gift-line": "kindGiftLine",
  "bundle-price": "kindBundlePrice",
  shipping: "kindShipping",
  "deferred-credit": "kindDeferredCredit",
  "loyalty-points": "kindLoyaltyPoints",
  referral: "kindReferral",
};

const REJECTION_KEYS: Readonly<Record<PreviewRejectionReason, keyof PreviewMessages>> = {
  "not-active": "rejectNotActive",
  "outside-validity": "rejectOutsideValidity",
  "condition-not-met": "rejectConditionNotMet",
  "no-benefit": "rejectNoBenefit",
  "budget-exhausted": "rejectBudgetExhausted",
  "total-limit": "rejectTotalLimit",
  "customer-limit": "rejectCustomerLimit",
  "exclusive-lost": "rejectExclusiveLost",
  "best-of-lost": "rejectBestOfLost",
  "conflict-fail-closed": "rejectConflictFailClosed",
  "min-price-floor": "rejectMinPriceFloor",
};

export function previewMessages(locale: PreviewLocale): PreviewMessages {
  return promotionPreviewLegacyMessagesFor(previewCulture(locale));
}

export function previewFormat(template: string, values: Record<string, string | number>): string {
  return template.replace(/\{(\w+)\}/g, (match, key: string) =>
    key in values ? String(values[key]) : match,
  );
}

const numericLocale = previewCulture;

export function formatPreviewNumber(value: number, locale: PreviewLocale, fractionDigits = 0): string {
  if (!Number.isFinite(value)) return previewMessages(locale).dash;
  return new Intl.NumberFormat(numericLocale(locale), {
    maximumFractionDigits: fractionDigits,
    minimumFractionDigits: 0,
  }).format(value);
}

/** مبلغ از واحد صحیح (ریال)؛ واحد نمایش فقط برچسب است و هیچ تبدیل ارزی انجام نمی‌شود. */
export function formatPreviewMoney(amountMinor: number, locale: PreviewLocale, currency = PREVIEW_STORE_CURRENCY): string {
  const digits = formatPreviewNumber(amountMinor, locale, 0);
  const unit = previewLanguage(locale) === "fa" ? (currency === "IRR" ? "ریال" : currency) : currency;
  return previewLanguage(locale) === "fa" ? `${digits} ${unit}` : `${unit} ${digits}`;
}

/** درصد از basis point؛ ۱۵۰۰ ⇒ ۱۵٪. */
export function formatPreviewPercent(bps: number, locale: PreviewLocale): string {
  const value = formatPreviewNumber(bps / 100, locale, 2);
  return `${value}${previewMessages(locale).percentUnit}`;
}

/** سهم تأمین خوانا: «پلتفرم ۶۰٪ · فروشنده ۴۰٪». */
export function formatPreviewFundingSplit(
  split: { platformBps: number; sellerBps: number; partnerBps: number },
  locale: PreviewLocale,
): string {
  const messages = previewMessages(locale);
  const parts: string[] = [];
  if (split.platformBps > 0) parts.push(`${messages.platform} ${formatPreviewPercent(split.platformBps, locale)}`);
  if (split.sellerBps > 0) parts.push(`${messages.seller} ${formatPreviewPercent(split.sellerBps, locale)}`);
  if (split.partnerBps > 0) parts.push(`${messages.partner} ${formatPreviewPercent(split.partnerBps, locale)}`);
  return parts.length > 0 ? parts.join(" · ") : messages.dash;
}

export function formatPreviewDate(iso: string, locale: PreviewLocale): string {
  const time = Date.parse(iso);
  if (!Number.isFinite(time)) return previewMessages(locale).dash;
  return new Intl.DateTimeFormat(previewCulture(locale) === "en-US" ? "en-GB" : previewCulture(locale), { dateStyle: "medium" }).format(time);
}

export function formatPreviewDateRange(fromIso: string, toIso: string, locale: PreviewLocale): string {
  const separator = previewLanguage(locale) === "fa" ? " تا " : " – ";
  return `${formatPreviewDate(fromIso, locale)}${separator}${formatPreviewDate(toIso, locale)}`;
}

/** برچسب یک گزینهٔ کاتالوگ با شناسهٔ زبان رجیستری DB (نه کد کوتاه). */
export function previewOptionLabel(labels: Readonly<Record<string, string>>, locale: PreviewLocale): string {
  return previewTextFor(labels, previewLocaleLanguageId(locale));
}

export function previewStatusLabel(status: PreviewCampaignStatus, locale: PreviewLocale): string {
  return previewMessages(locale)[STATUS_KEYS[status]];
}

export function previewStatusTone(status: PreviewCampaignStatus): "success" | "info" | "warning" | "neutral" | "danger" {
  if (status === "active") return "success";
  if (status === "scheduled") return "info";
  if (status === "draft") return "neutral";
  if (status === "paused") return "warning";
  return "danger";
}

export function previewStackingLabel(policy: PreviewStackingPolicy, locale: PreviewLocale): string {
  return previewMessages(locale)[STACKING_KEYS[policy]];
}

export function previewFamilyLabel(family: PreviewPatternFamily, locale: PreviewLocale): string {
  return previewMessages(locale)[FAMILY_KEYS[family]];
}

export function previewOperatorLabel(operator: PreviewPredicateOperator, locale: PreviewLocale): string {
  return previewMessages(locale)[OPERATOR_KEYS[operator]];
}

export function previewFactLabel(field: PreviewFactField, locale: PreviewLocale): string {
  return previewMessages(locale)[FACT_KEYS[field]];
}

export function previewRewardKindLabel(kind: PreviewRewardKind, locale: PreviewLocale): string {
  return previewMessages(locale)[REWARD_KEYS[kind]];
}

export function previewRejectionLabel(reason: PreviewRejectionReason, locale: PreviewLocale): string {
  return previewMessages(locale)[REJECTION_KEYS[reason]];
}

/** کلیدهای برچسب برای سنجش پوشش در تست؛ هیچ رشتهٔ ترجمه‌شده‌ای در کامپوننت‌ها هاردکد نمی‌شود. */
export const PREVIEW_LABEL_KEYS = {
  status: STATUS_KEYS,
  stacking: STACKING_KEYS,
  family: FAMILY_KEYS,
  operator: OPERATOR_KEYS,
  fact: FACT_KEYS,
  reward: REWARD_KEYS,
  rejection: REJECTION_KEYS,
} as const;

/**
 * ترجمهٔ کد شاهد موتور به متن خوانا. کدهای پارامتری با پیشوند شناخته می‌شوند
 * (`tier:…`, `inventory:…`, `shipping:…`, `deferred:…`, `points:…`, `nth-line:…`).
 */
export function previewEvidenceLabel(code: string, locale: PreviewLocale): string {
  const messages = previewMessages(locale);
  if (code.startsWith("tier:")) return previewFormat(messages.evTierSelected, { detail: code.slice(5) });
  if (code.startsWith("nth-line:")) return previewFormat(messages.evNthLine, { detail: code.slice(9) });
  if (code.startsWith("inventory:")) return previewFormat(messages.evInventory, { detail: code.slice(10) });
  if (code.startsWith("shipping:")) return previewFormat(messages.evShippingMode, { detail: code.slice(9) });
  if (code.startsWith("deferred:")) return previewFormat(messages.evDeferredDestination, { detail: code.slice(9) });
  if (code.startsWith("points:")) return previewFormat(messages.evPointsMode, { detail: code.slice(7) });
  const fixed: Readonly<Record<string, keyof PreviewMessages>> = {
    "cap-applied": "evCapApplied",
    "no-target-lines": "evNoTargetLines",
    "min-subtotal-not-met": "evMinSubtotalNotMet",
    "min-subtotal-met": "evMinSubtotalMet",
    "target-price-not-lower": "evTargetPriceNotLower",
    "no-tier": "evNoTier",
    "not-enough-items": "evNotEnoughItems",
    "trigger-quantity-not-met": "evTriggerQuantityNotMet",
    "gift-line": "evGiftLine",
    "bundle-incomplete": "evBundleIncomplete",
    "bundle-complete": "evBundleComplete",
    "bundle-not-cheaper": "evBundleNotCheaper",
    "shipping-method-not-targeted": "evShippingMethodNotTargeted",
    "referral:two-recipients": "evReferral",
    "post-order": "evPostOrder",
    "zero-benefit": "evZeroBenefit",
    "floor-applied": "evFloorApplied",
    "budget-partial": "evBudgetPartial",
  };
  const key = fixed[code];
  return key ? messages[key] : code;
}
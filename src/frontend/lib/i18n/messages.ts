import { resolvePromotionResources } from "./promotion-resource-resolver.ts";
import type { Locale } from "./locale.ts";

/**
 * رشته‌های chrome مشترک fa/en.
 * سبک کلید هم‌راستا با design-system/workspace/messages.ts (retry/empty/error).
 */
export type ChromeMessages = {
  localeFa: string;
  localeEn: string;
  localeSwitcherLabel: string;
  empty: string;
  error: string;
  retry: string;
  notFound: string;
};

export const faChromeMessages: ChromeMessages = {
  localeFa: "فا",
  localeEn: "EN",
  localeSwitcherLabel: "زبان",
  empty: "موردی نیست",
  error: "خطا",
  retry: "تلاش دوباره",
  notFound: "یافت نشد",
};

export const enChromeMessages: ChromeMessages = {
  localeFa: "FA",
  localeEn: "EN",
  localeSwitcherLabel: "Language",
  empty: "Nothing here",
  error: "Error",
  retry: "Retry",
  notFound: "Not found",
};

export function chromeMessagesFor(locale: Locale): ChromeMessages {
  return locale === "en" ? enChromeMessages : faChromeMessages;
}

/** برچسب‌های سطح تحویل ویترین که روی کارت/نوبت لمس‌شده‌اند (TB-243). */
export type ShippingDeliveryMessages = {
  deliveryHourLegend: string;
  deliveryHourAria: string;
  pickOneHour: string;
  deliveryDay: string;
  pickDateFirst: string;
  /** TB-251: روز انتخاب‌شده نوبت قابل‌انتخاب ندارد (تهی/نامعتبر/غایب). */
  slotsUnavailable: string;
  /** TB-251: شکل نوبت‌های همان روز از سرور قابل اعتماد نیست. */
  slotsMalformed: string;
  yourChoice: string;
  hourNotChosen: string;
  nearest: string;
  groupDeliveryTime: string;
  notChosenYet: string;
  pickGroupDate: string;
  freightUnknown: string;
  freightPrefix: string;
  packagingPrefix: string;
  goodsAmountUnknown: string;
  typeUnset: string;
  beforeMinimum: string;
};

export const faShippingDeliveryMessages: ShippingDeliveryMessages = {
  deliveryHourLegend: "ساعت تحویل",
  deliveryHourAria: "ساعت تحویل",
  pickOneHour: "یکی از ساعت‌های بالا را انتخاب کنید.",
  deliveryDay: "روز تحویل",
  pickDateFirst: "ابتدا یکی از روزهای بالا را انتخاب کنید.",
  slotsUnavailable: "برای این روز ساعت تحویل مجاز اعلام نشده است؛ روش یا مقصد این گروه را بررسی کنید.",
  slotsMalformed: "ساعت‌های تحویل این روز قابل تأیید نیست؛ صفحه را تازه کنید یا روش دیگری را انتخاب کنید.",
  yourChoice: "انتخاب شما:",
  hourNotChosen: "هنوز ساعت تحویل انتخاب نشده",
  nearest: "نزدیک‌ترین",
  groupDeliveryTime: "زمان تحویل این گروه:",
  notChosenYet: "هنوز انتخاب نشده",
  pickGroupDate: "برای این گروه یکی از تاریخ‌های هر روش را انتخاب کنید.",
  freightUnknown: "کرایه نامشخص",
  freightPrefix: "کرایه",
  packagingPrefix: "بسته‌بندی",
  goodsAmountUnknown: "مبلغ کالا نامشخص",
  typeUnset: "نوع ارسال تعیین‌نشده",
  beforeMinimum: "قبل از حداقل زمان فروشگاه مجاز نیست",
};

export const enShippingDeliveryMessages: ShippingDeliveryMessages = {
  deliveryHourLegend: "Delivery time",
  deliveryHourAria: "Delivery time",
  pickOneHour: "Choose one of the times above.",
  deliveryDay: "Delivery day",
  pickDateFirst: "Choose one of the days above first.",
  slotsUnavailable: "No lawful delivery times were published for this day; check this group's method or destination.",
  slotsMalformed: "Delivery times for this day could not be verified; refresh or choose another method.",
  yourChoice: "Your choice:",
  hourNotChosen: "Delivery time not selected yet",
  nearest: "Earliest",
  groupDeliveryTime: "Delivery time for this group:",
  notChosenYet: "Not selected yet",
  pickGroupDate: "Choose a delivery date for one of the methods in this group.",
  freightUnknown: "Freight unknown",
  freightPrefix: "Freight",
  packagingPrefix: "Packaging",
  goodsAmountUnknown: "Goods amount unknown",
  typeUnset: "Shipping type unset",
  beforeMinimum: "Not allowed before the store minimum",
};

export function shippingDeliveryMessagesFor(locale: Locale): ShippingDeliveryMessages {
  return locale === "en" ? enShippingDeliveryMessages : faShippingDeliveryMessages;
}


/** Payment method admin resource strings; locale authority remains the central provider. */
const faPaymentMethodMessages = {
  "denied": "دسترسی به مرجع روش‌های پرداخت مجاز نیست.",
  "loadFailed": "بارگذاری روش‌های پرداخت ناموفق بود.",
  "dependencies": "این روش سابقهٔ پرداخت دارد؛ به‌جای حذف آن را غیرفعال کنید.",
  "deleteFailed": "حذف روش پرداخت ناموفق بود.",
  "deleted": "روش پرداخت حذف شد.",
  "nameRequired": "نام روش پرداخت الزامی است.",
  "codeRequired": "کد روش پرداخت الزامی است.",
  "duplicate": "این کد روش پرداخت قبلاً استفاده شده است.",
  "concurrency": "این روش توسط اپراتور دیگری تغییر کرده است؛ لیست را دوباره بارگذاری کنید.",
  "saveFailed": "ذخیرهٔ روش پرداخت ناموفق بود.",
  "created": "روش پرداخت ایجاد شد.",
  "updated": "تغییرات روش پرداخت ذخیره شد.",
  "name": "نام روش",
  "code": "کد",
  "accounting": "کد حساب",
  "status": "وضعیت",
  "active": "فعال",
  "inactive": "غیرفعال",
  "sort": "ترتیب",
  "actions": "عملیات",
  "title": "روش‌های پرداخت",
  "hint": "مرجع روش‌های پرداخت. تعریف روش جدید به‌تنهایی آن را در تسویه آنلاین قابل اجرا نمی‌کند.",
  "refresh": "بازخوانی",
  "newMethod": "روش جدید",
  "newTitle": "روش پرداخت جدید",
  "editTitle": "ویرایش روش پرداخت",
  "close": "بستن",
  "codeLabel": "کد پایدار (غیرقابل تغییر پس از ایجاد)",
  "nameLabel": "نام نمایشی *",
  "accountingLabel": "کد حساب (اختیاری)",
  "activeLabel": "فعال در مرجع روش‌های پرداخت",
  "translationHint": "نام‌های محلی‌شده (اختیاری؛ در صورت خالی بودن نام نمایشی استفاده می‌شود)",
  "registryUnavailable": "زبان فعالی از رجیستری Localization دریافت نشد.",
  "cancel": "انصراف",
  "saving": "در حال ذخیره…",
  "save": "ذخیره",
  "edit": "ویرایش",
  "view": "مشاهده",
  "viewTitle": "مشاهده روش پرداخت",
  "remove": "حذف",
  "systemProtected": "روش پرداخت سیستمی قابل حذف نیست؛ آن را غیرفعال کنید.",
  "deleteTitle": "حذف روش پرداخت",
  "deleteConfirm": "آیا روش پرداخت زیر حذف شود؟ روش‌های دارای وابستگی قابل حذف نیستند.",
  "deleteUnavailable": "این روش در جایی استفاده شده یا هویت سیستمی است و قابل حذف نیست؛ آن را غیرفعال کنید."
};
const enPaymentMethodMessages: typeof faPaymentMethodMessages = {
  "denied": "Access to payment methods is denied.",
  "loadFailed": "Could not load payment methods.",
  "dependencies": "This method has payment history; deactivate it instead.",
  "deleteFailed": "Could not delete payment method.",
  "deleted": "Payment method deleted.",
  "nameRequired": "Payment method name is required.",
  "codeRequired": "Payment method code is required.",
  "duplicate": "This payment method code already exists.",
  "concurrency": "This method was changed by another operator; reload the list.",
  "saveFailed": "Could not save payment method.",
  "created": "Payment method created.",
  "updated": "Payment method updated.",
  "name": "Name",
  "code": "Code",
  "accounting": "Accounting code",
  "status": "Status",
  "active": "Active",
  "inactive": "Inactive",
  "sort": "Sort order",
  "actions": "Actions",
  "title": "Payment methods",
  "hint": "Payment method reference. Defining a method does not by itself enable online checkout execution.",
  "refresh": "Refresh",
  "newMethod": "New method",
  "newTitle": "New payment method",
  "editTitle": "Edit payment method",
  "close": "Close",
  "codeLabel": "Stable code (immutable after creation)",
  "nameLabel": "Display name *",
  "accountingLabel": "Accounting code (optional)",
  "activeLabel": "Active in the payment method reference",
  "translationHint": "Localized names (optional; display name is used as fallback)",
  "registryUnavailable": "Active language registry unavailable; saving is disabled.",
  "cancel": "Cancel",
  "saving": "Saving…",
  "save": "Save",
  "edit": "Edit",
  "view": "View",
  "viewTitle": "View payment method",
  "remove": "Delete",
  "systemProtected": "Built-in payment methods cannot be deleted; deactivate them instead.",
  "deleteTitle": "Delete payment method",
  "deleteConfirm": "Delete this payment method? Methods with dependencies cannot be deleted.",
  "deleteUnavailable": "This method is in use or is a system identity and cannot be deleted; deactivate it instead."
};
export function paymentMethodMessagesFor(locale: Locale) { return locale === "en" ? enPaymentMethodMessages : faPaymentMethodMessages; }


/** Promotion reference-picker resources. Registry culture is authoritative; shipped text resources may fall back to English. */
const faPromotionReferenceMessages = {
  refColumn: "نام / کد",
  refInvalidPage: "اندازه صفحه نامعتبر است.",
  refRefineSearch: "نتایج زیاد است؛ جستجو را دقیق‌تر کنید.",
  refMarketUnavailable: "مرجع بازارهای تعریف‌شده هنوز در دسترس نیست.",
  refLoadFailed: "دریافت مرجع ناموفق بود.",
  refUnavailablePrefix: "مرجع دیگر در دسترس نیست: ",
  refSelectedSuffix: " انتخاب‌شده",
  refSelect: "انتخاب…",
  refMarketScope: "بازارهای مجاز فروشگاه جاری؛ بازارهای سایر محیط‌ها در دسترس نیستند.",
  refInvalid: "مرجع نامعتبر است؛ انتخاب را اصلاح کنید.",
  refDescription: "جستجو بر اساس نام یا کد؛ انتخاب‌ها در صفحات مختلف حفظ می‌شوند.",
  refAll: "همه موارد",
  refSelectAll: "انتخاب همه",
  refDeselectAll: "لغو انتخاب همه",
  refSelectVisible: "انتخاب همه موارد نمایش‌داده‌شده",
  refDeselectVisible: "لغو انتخاب موارد نمایش‌داده‌شده",
  refSelected: "انتخاب‌شده‌ها",
  refConfirm: "تأیید انتخاب",
  refCancel: "انصراف",
  refEmpty: "موردی انتخاب نشده است.",
  refClear: "پاک کردن انتخاب",
  refFix: "انتخاب نامعتبر را حذف یا اصلاح کنید.",
  refRowNoun: "مورد",
  refNameColumn: "نام کالا / بسته",
  refSellerColumn: "فروشنده",
  refPriceColumn: "قیمت معتبر",
  refCurrencyColumn: "ارز",
  refComponentsColumn: "اجزای بسته",
  refOfferInvalid: "فقط آفر فعال و دارای قابلیت هدیه با قیمت و ارز معتبر قابل انتخاب است.",
  refSaleInvalid: "فقط آفر فعال و دارای قابلیت فروش با قیمت و ارز معتبر قابل انتخاب است.",
  refBundleInvalid: "فقط بسته قابل انتشار با ارز هم‌سان کمپین قابل انتخاب است.",
  refReferenceOfferInvalid: "یک آفر عضو همین بسته را به‌عنوان آفر مرجع انتخاب کنید.",
  refSelectedCount: "انتخاب‌شده: {count} از {limit}",
  refPageStatus: "صفحه {page} از {pages}",
  refPagePrev: "صفحه قبل",
  refPageNext: "صفحه بعد",
  refGiftEmpty: "هنوز هدیه‌ای انتخاب نشده است.",
  refDash: "—",
};
const enPromotionReferenceMessages: typeof faPromotionReferenceMessages = {
  refColumn: "Name / code",
  refInvalidPage: "Invalid page size.",
  refRefineSearch: "Too many matches; refine your search.",
  refMarketUnavailable: "Configured market reference is unavailable.",
  refLoadFailed: "Reference loading failed.",
  refUnavailablePrefix: "Reference no longer available: ",
  refSelectedSuffix: " selected",
  refSelect: "Select…",
  refMarketScope: "Allowed markets of this store; other environments are not selectable.",
  refInvalid: "Invalid reference; replace the selection.",
  refDescription: "Search by name or code; selections are retained across pages.",
  refAll: "All items",
  refSelectAll: "Select all",
  refDeselectAll: "Deselect all",
  refSelectVisible: "Select all displayed items",
  refDeselectVisible: "Deselect displayed items",
  refSelected: "Selected",
  refConfirm: "Confirm selection",
  refCancel: "Cancel",
  refEmpty: "No selection.",
  refClear: "Clear selection",
  refFix: "Remove or replace invalid selections.",
  refRowNoun: "items",
  refNameColumn: "Product / bundle name",
  refSellerColumn: "Seller",
  refPriceColumn: "Valid price",
  refCurrencyColumn: "Currency",
  refComponentsColumn: "Bundle components",
  refOfferInvalid: "Only active gift-capable Offers with a valid price and currency can be selected.",
  refSaleInvalid: "Only active sale-capable Offers with a valid price and currency can be selected.",
  refBundleInvalid: "Only publishable bundles with the campaign currency can be selected.",
  refReferenceOfferInvalid: "Select a member Offer of this bundle as the reference Offer.",
  refSelectedCount: "Selected: {count} / {limit}",
  refPageStatus: "Page {page} of {pages}",
  refPagePrev: "Previous page",
  refPageNext: "Next page",
  refGiftEmpty: "No gift selected yet.",
  refDash: "—",
};
const promotionReferenceResources: Readonly<Record<string, typeof faPromotionReferenceMessages>> = {
  fa: faPromotionReferenceMessages,
  en: enPromotionReferenceMessages,
};
export function promotionReferenceMessagesFor(culture: string) {
  return resolvePromotionResources(culture, "reference", promotionReferenceResources, enPromotionReferenceMessages);
}

/** Shared UI defaults. Active registry culture selects the resource; unknown cultures fall back to English. */
const faSharedUiMessages = {
  okAction: "باشه",
  customerFallbackName: "مشتری توبا",
  customerShortFallbackName: "مشتری",
};
const enSharedUiMessages: typeof faSharedUiMessages = {
  okAction: "OK",
  customerFallbackName: "Tooba customer",
  customerShortFallbackName: "Customer",
};
const ruSharedUiMessages: typeof faSharedUiMessages = {
  okAction: "ОК",
  customerFallbackName: "Клиент Tooba",
  customerShortFallbackName: "Клиент",
};
const sharedUiResources: Readonly<Record<string, typeof faSharedUiMessages>> = {
  fa: faSharedUiMessages,
  en: enSharedUiMessages,
  ru: ruSharedUiMessages,
};
export type SharedUiMessages = typeof faSharedUiMessages;
export function sharedUiMessagesFor(culture = "fa-IR"): SharedUiMessages {
  return resolvePromotionResources(culture, "sharedUi", sharedUiResources, enSharedUiMessages);
}
export function customerDisplayName(
  value: string | null | undefined,
  culture = "fa-IR",
  fallback: "full" | "short" = "full",
): string {
  const display = value?.trim();
  if (display) return display;
  const messages = sharedUiMessagesFor(culture);
  return fallback === "short" ? messages.customerShortFallbackName : messages.customerFallbackName;
}
